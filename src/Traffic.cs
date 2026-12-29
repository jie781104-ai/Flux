using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

namespace Flux {
// High-Density Bi-Directional Upload/Download Spectrum & Catmull-Rom Spline Envelope Matrix
class TrafficPlot:Plot {
    public TrafficPlot():base(true){
        Height=225;
        System.Windows.Automation.AutomationProperties.SetName(this,"上下行双向吞吐频谱与实时流量包络矩阵。上半区下行，下半区上行，叠加公网 RTT 关联轨迹。");
    }

    public static string Rate(double value){
        if(value<0)return "—";
        if(value>=1.0)return F(value,"0.00")+" Mbps";
        double kbs=value*125.0; // 1 Mbps = 125 KB/s
        return F(kbs,kbs>=10?"0.0":"0.00")+" KB/s";
    }

    void TextEx(DrawingContext d,string str,double x,double y,string color,double size,double anchor,int weight){
        var tf=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeight.FromOpenTypeWeight(weight),FontStretches.Normal);
        var t=new FormattedText(str,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,tf,size,B(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(t,new Point(Math.Max(1,Math.Min(x-anchor*t.Width,ActualWidth-t.Width-1)),y-t.Height/2));
    }

    static StreamGeometry SmoothSpline(List<Point> pts,double baseY,bool closed){
        var g=new StreamGeometry();
        if(pts.Count==0)return g;
        using(var c=g.Open()){
            if(closed){
                c.BeginFigure(new Point(pts[0].X,baseY),true,true);
                c.LineTo(pts[0],false,true);
            }else{
                c.BeginFigure(pts[0],false,false);
            }
            for(int i=0;i<pts.Count-1;i++){
                Point p0=pts[Math.Max(0,i-1)],p1=pts[i],p2=pts[i+1],p3=pts[Math.Min(pts.Count-1,i+2)];
                Point cp1=new Point(p1.X+(p2.X-p0.X)/6.0,p1.Y+(p2.Y-p0.Y)/6.0);
                Point cp2=new Point(p2.X-(p3.X-p1.X)/6.0,p2.Y-(p3.Y-p1.Y)/6.0);
                c.BezierTo(cp1,cp2,p2,true,true);
            }
            if(closed)c.LineTo(new Point(pts[pts.Count-1].X,baseY),false,true);
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext d){
        double w=ActualWidth,h=ActualHeight;
        if(w<160||h<125)return;
        d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));

        double top=24,bottom=h-24,mid=(top+bottom)/2.0,half=(bottom-top)/2.0;
        double left=52,right=w-12,width=right-left;

        int slots=Math.Max(14,Math.Min(Span+1,(int)(width/4.3)));
        var ranges=new List<Sample>[slots];
        double step=width/slots;
        long last=Data.Count>0?Data.Last().Tick:0;
        Func<Sample,double> age=s=>(last-s.Tick)/(double)Stopwatch.Frequency;
        foreach(var s in Data){
            int k=Math.Max(0,Math.Min(slots-1,(int)((1-age(s)/(Span+1))*slots)));
            if(ranges[k]==null)ranges[k]=new List<Sample>();
            ranges[k].Add(s);
        }

        double maxDown=Data.Select(x=>x.Down).DefaultIfEmpty(0).Max();
        double maxUp=Data.Select(x=>x.Up).DefaultIfEmpty(0).Max();
        double rawMax=Math.Max(0.16,Math.Max(maxDown,maxUp*1.25));
        bool useMbps=rawMax>=1.0;
        double scaleMbps=useMbps?Math.Ceiling(rawMax*2.0)/2.0:Math.Max(0.16,Math.Ceiling(rawMax*125.0/25.0)*25.0/125.0);
        Func<double,double> norm=v=>v<=0?0:Math.Min(1.0,Math.Sqrt(v/scaleMbps));

        var gridPen=new Pen(B("Grid"),0.8){DashStyle=DashStyles.Dot};gridPen.Freeze();
        var zeroPen=new Pen(B("Track"),1.1);zeroPen.Freeze();

        foreach(double r in new[]{1.0,0.5}){
            double valMbps=scaleMbps*r*r;
            double dy=half*r;
            d.DrawLine(gridPen,new Point(left,mid-dy),new Point(right,mid-dy));
            d.DrawLine(gridPen,new Point(left,mid+dy),new Point(right,mid+dy));
            string lbl=useMbps?valMbps.ToString(valMbps>=10?"0":"0.0",CultureInfo.InvariantCulture):(valMbps*125.0).ToString("0",CultureInfo.InvariantCulture);
            TextEx(d,"↓"+lbl,left-6,mid-dy,"Mint",10.5,1,520);
            TextEx(d,"↑"+lbl,left-6,mid+dy,"Amber",10.5,1,520);
        }
        TextEx(d,useMbps?"Mbps":"KB/s",left-6,10,"Muted",10.5,1,600);
        TextEx(d,"0",left-7,mid,"Muted",10.5,1,500);

        for(int i=0;i<=8;i++){
            double tx=left+width*i/8.0;
            d.DrawLine(gridPen,new Point(tx,top),new Point(tx,bottom));
            if(i%2==0){
                string tl=i==8?(Replay?"结束":"实时"):"−"+Math.Round(Span*(8-i)/8.0)+"s";
                TextEx(d,tl,tx,h-8,"Muted",10.5,i==0?0:i==8?1:0.5,450);
            }
        }
        d.DrawLine(zeroPen,new Point(left,mid),new Point(right,mid));
        for(int t=0;t<=28;t++){
            double tx=left+width*t/28.0;
            d.DrawLine(zeroPen,new Point(tx,mid-2.2),new Point(tx,mid+2.2));
        }

        if(!Data.Any(a=>a.Up>=0||a.Down>=0)){
            TextEx(d,"正在锁定网卡双向吞吐频谱矩阵…",w*.5,mid,"Muted",13,0.5,500);
            return;
        }

        Color cMint=((SolidColorBrush)B("Mint")).Color;
        Color cAmber=((SolidColorBrush)B("Amber")).Color;
        Color cViolet=((SolidColorBrush)B("Violet")).Color;

        var downArea=new LinearGradientBrush(Color.FromArgb(124,cMint.R,cMint.G,cMint.B),Color.FromArgb(8,cMint.R,cMint.G,cMint.B),new Point(0,0),new Point(0,1));downArea.Freeze();
        var upArea=new LinearGradientBrush(Color.FromArgb(10,cAmber.R,cAmber.G,cAmber.B),Color.FromArgb(128,cAmber.R,cAmber.G,cAmber.B),new Point(0,0),new Point(0,1));upArea.Freeze();
        var downBar=new SolidColorBrush(Color.FromArgb(148,cMint.R,cMint.G,cMint.B));downBar.Freeze();
        var upBar=new SolidColorBrush(Color.FromArgb(148,cAmber.R,cAmber.G,cAmber.B));upBar.Freeze();
        var downStroke=new Pen(new SolidColorBrush(Color.FromArgb(245,cMint.R,cMint.G,cMint.B)),1.85);downStroke.Freeze();
        var upStroke=new Pen(new SolidColorBrush(Color.FromArgb(245,cAmber.R,cAmber.G,cAmber.B)),1.85);upStroke.Freeze();
        var rttPen=new Pen(new SolidColorBrush(Color.FromArgb(145,cViolet.R,cViolet.G,cViolet.B)),1.15){DashStyle=DashStyles.Dash};rttPen.Freeze();

        var downPts=new List<Point>();
        var upPts=new List<Point>();
        var rttPts=new List<Point>();
        var burstPts=new List<Point>();

        double maxRtt=Math.Max(30.0,Data.Select(x=>x.Net).DefaultIfEmpty(30).Max());
        double seenMaxD=-1,seenMaxU=-1;

        for(int k=0;k<slots;k++){
            var r=ranges[k];
            if(r==null)continue;
            double x=left+(k+0.5)*step;
            double dv=Math.Max(0,r.Max(s=>s.Down));
            double uv=Math.Max(0,r.Max(s=>s.Up));
            double nv=r.Max(s=>s.Net);

            double dy=mid-half*norm(dv);
            double uy=mid+half*norm(uv);
            double bw=Math.Max(1.7,step*0.48);

            if(dv>0){
                d.DrawRoundedRectangle(downBar,null,new Rect(x-bw/2,Math.Min(mid-1.2,dy),bw,Math.Max(1.2,mid-dy)),1.2,1.2);
                if(dv>=seenMaxD)seenMaxD=dv;
            }
            if(uv>0){
                d.DrawRoundedRectangle(upBar,null,new Rect(x-bw/2,mid,bw,Math.Max(1.2,uy-mid)),1.2,1.2);
                if(uv>=seenMaxU)seenMaxU=uv;
                if(uv>=0.35&&(nv>45||uv>scaleMbps*0.55))burstPts.Add(new Point(x,uy));
            }

            downPts.Add(new Point(x,dy));
            upPts.Add(new Point(x,uy));
            if(nv>=0){
                double ry=mid-half*0.84*Math.Min(1.0,nv/maxRtt);
                rttPts.Add(new Point(x,ry));
            }
        }

        if(downPts.Count>1){
            d.DrawGeometry(downArea,null,SmoothSpline(downPts,mid,true));
            d.DrawGeometry(null,downStroke,SmoothSpline(downPts,mid,false));
        }
        if(upPts.Count>1){
            d.DrawGeometry(upArea,null,SmoothSpline(upPts,mid,true));
            d.DrawGeometry(null,upStroke,SmoothSpline(upPts,mid,false));
        }
        if(rttPts.Count>2){
            d.DrawGeometry(null,rttPen,SmoothSpline(rttPts,mid,false));
        }

        var dAvg=new Summary(Data.Select(x=>x.Down)).Avg;
        var uAvg=new Summary(Data.Select(x=>x.Up)).Avg;
        if(dAvg>0){
            double ay=mid-half*norm(dAvg);
            d.PushOpacity(0.55);d.DrawLine(new Pen(B("Mint"),0.9){DashStyle=DashStyles.Dash},new Point(left,ay),new Point(right,ay));d.Pop();
        }
        if(uAvg>0){
            double ay=mid+half*norm(uAvg);
            d.PushOpacity(0.55);d.DrawLine(new Pen(B("Amber"),0.9){DashStyle=DashStyles.Dash},new Point(left,ay),new Point(right,ay));d.Pop();
        }

        foreach(var bp in burstPts)d.DrawEllipse(B("Amber"),new Pen(Brushes.White,0.9),bp,3.1,3.1);

        if(CursorSec<0){
            TextEx(d,"↓ 下行频谱包络 "+(seenMaxD>0?"· 峰值 "+Rate(seenMaxD):""),left+4,10,"Mint",11,0,600);
            TextEx(d,"↑ 上行镜像频谱 "+(seenMaxU>0?"· 峰值 "+Rate(seenMaxU):""),left+width*0.41,10,"Amber",11,0,600);
            TextEx(d,"┄ 公网 RTT 关联轨",right-2,10,"Violet",10.5,1,560);
        }

        if(CursorSec<0||Data.Count==0)return;
        var hover=Data.OrderBy(a=>Math.Abs(age(a)-CursorSec)).First();
        if(Math.Abs(age(hover)-CursorSec)>1.1)return;

        double cx=left+width*(1-age(hover)/(Span+1));
        double bx=Math.Max(left+2,Math.Min(w-198,cx>w/2?cx-204:cx+8));
        d.DrawLine(new Pen(B("Ink"),1.1),new Point(cx,top),new Point(cx,bottom));

        double ndy=mid-half*norm(Math.Max(0,hover.Down));
        double nuy=mid+half*norm(Math.Max(0,hover.Up));
        d.DrawEllipse(B("Mint"),new Pen(Brushes.White,1.2),new Point(cx,ndy),3.6,3.6);
        d.DrawEllipse(B("Amber"),new Pen(Brushes.White,1.2),new Point(cx,nuy),3.6,3.6);

        d.DrawRoundedRectangle(B("DropPane"),new Pen(B("GlassRim"),1),new Rect(bx,6,192,76),13,13);
        TextEx(d,hover.Time.ToString("HH:mm:ss")+"   ·   双工采样帧",bx+11,19,"Muted",10.8,0,480);
        TextEx(d,"↓ 下载   "+Rate(hover.Down),bx+11,38,"Mint",11.8,0,620);
        TextEx(d,"↑ 上传   "+Rate(hover.Up),bx+11,55,"Amber",11.8,0,620);
        TextEx(d,"公网 "+F(hover.Net)+" ms   ·   网关 "+F(hover.Lan)+" ms",bx+11,71,"Violet",10.8,0,500);
    }
}

partial class Desktop {
    TrafficPlot traffic=new TrafficPlot();
    TextBlock downNow,upNow,downDetails,upDetails,source,totalVolumeText;

    void TrafficData(List<Sample> view,Sample s){
        traffic.Data=view;traffic.Span=net.Span;traffic.Replay=reviewing;
        source.Text=(reviewing?"采样回看":"实时双工")+"   /   "+(s.Adapter==""?"离线":s.Adapter)+"   /   "+view.Count+" 帧";
        downNow.Text=TrafficPlot.Rate(s.Down);upNow.Text=TrafficPlot.Rate(s.Up);
        var ds=new Summary(view.Select(a=>a.Down));
        var us=new Summary(view.Select(a=>a.Up));
        downDetails.Text="均值 "+TrafficPlot.Rate(ds.Avg)+"   ·   峰值 "+TrafficPlot.Rate(ds.Peak)+"   ·   P95 "+TrafficPlot.Rate(ds.P95);
        upDetails.Text="均值 "+TrafficPlot.Rate(us.Avg)+"   ·   峰值 "+TrafficPlot.Rate(us.Peak)+"   ·   P95 "+TrafficPlot.Rate(us.P95);
        double downMB=view.Where(x=>x.Down>0).Sum(x=>x.Down)*0.125;
        double upMB=view.Where(x=>x.Up>0).Sum(x=>x.Up)*0.125;
        totalVolumeText.Text=String.Format("窗口累计 ↓ {0:0.00} MB  ↑ {1:0.00} MB",downMB,upMB);
        traffic.InvalidateVisual();
    }
}
}
