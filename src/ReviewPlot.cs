using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
namespace Flux {
sealed class ReviewPlot:Plot {
    public Trace Series;
    public int Left,Pick=-1,Count=60;
    public Action<Second> Detail;
    public ReviewPlot():base(false){
        Height=354;Link=sec=>{};
        System.Windows.Automation.AutomationProperties.SetName(this,"逐秒帧率、长帧和硬件网络负载，左右键选择时间");
        MouseMove+=(o,e)=>SelectAt(e.GetPosition(this).X);
        MouseDown+=(o,e)=>SelectAt(e.GetPosition(this).X);
        KeyDown+=(o,e)=>{
            if(e.Key==Key.Left||e.Key==Key.Right)Go(Pick+(e.Key==Key.Left?-1:1));
        };
    }
    int Visible{get{return Count==15?15:Math.Min(Count,Math.Max(15,End+1));}}
    public int End{get{return Series==null||Series.Bins.Count==0?0:Series.Bins.Last().Index;}}
    public void Go(int sec){
        if(Series==null||Series.Bins.Count==0)return;
        Pick=Math.Max(0,Math.Min(End,sec));
        if(Pick<Left||Pick>=Left+Count)Left=Math.Max(0,Math.Min(End-Count+1,Pick-Count/2));
        Detail(Series.Bins.FirstOrDefault(b=>b.Index==Pick));InvalidateVisual();
    }
    void SelectAt(double x){
        if(x>=58&&x<ActualWidth-10&&Series!=null){
            int sec=Left+(int)((x-58)*Visible/(ActualWidth-68));if(sec<=End)Go(sec);
        }
    }
    protected override void OnRender(DrawingContext d){
        double w=ActualWidth;
        if(w<250)return;
        d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,Height));
        double step=(w-68)/Visible;
        Func<int,double> x=i=>58+(i-Left+.5)*step;
        var hair=new Pen(B("Grid"),1){DashStyle=DashStyles.Dot};
        var a=Series==null?new Second[0]:Series.Bins.Where(b=>b.Index>=Left&&b.Index<Left+Count).ToArray();
        double max=a.Length>0?Math.Max(40,Math.Ceiling(a.Max(b=>b.Rate)*1.1/20)*20):0;
        double min=a.Length>0?Math.Max(0,Math.Floor(a.Min(b=>b.Rate)*.85/20)*20):0;
        double maxMs=a.Length==0?20:Math.Max(20,Math.Ceiling(a.Max(b=>b.Worst)/5000.0)*5);
        Func<double,double> fy=v=>132-106*(v-min)/Math.Max(1,max-min);
        Func<double,double> my=v=>226-v*67/maxMs;
        Label(d,"FPS",2,9,"Violet",12);Label(d,"帧耗时",2,150,"Amber",11);
        Label(d,"最忙核心",1,247);Label(d,"游戏 3D",1,266);Label(d,"公网",1,285);Label(d,"未显示",1,304);
        for(int i=0;i<=3;i++){
            double y=26+i*106/3.0;
            if(a.Length>0)Label(d,Plot.F(max-(max-min)*i/3.0),47,y,"Muted",11,1);
            d.DrawLine(hair,new Point(58,y),new Point(w-10,y));
        }
        for(int i=0;i<Visible;i+=Math.Max(1,(int)Math.Ceiling(Visible/5.0))){
            double xx=x(Left+i);
            d.DrawLine(hair,new Point(xx,20),new Point(xx,316));
            Label(d,"+"+(Left+i)+" s",xx,334,"Muted",11,.5);
        }
        foreach(double ms in new[]{8.33,16.67}){
            d.DrawLine(hair,new Point(58,my(ms)),new Point(w-10,my(ms)));
            if(maxMs<36||ms==16.67)Label(d,ms.ToString("0.00"),46,my(ms),"Muted",10,1);
        }
        if(a.Length==0){
            Label(d,"在训练场采样，或开启极限模式后进入游戏",w/2,80,"Ink",15,.5);
            Label(d,"收到前台帧后显示逐秒曲线",w/2,184,"Muted",12,.5);return;
        }
        var stroke=new Pen(B("Violet"),2.25){LineJoin=PenLineJoin.Round};
        var fade=new LinearGradientBrush(((SolidColorBrush)B("Violet")).Color,Colors.Transparent,90){Opacity=.36};
        double bar=Math.Max(2,Math.Min(14,step*.65));
        Second prev=null;int offset=0;
        foreach(var t in a){
            double xx=x(t.Index),yy=fy(t.Rate);
            if(prev!=null&&t.Index==prev.Index+1){
                Point u=new Point(x(prev.Index),fy(prev.Rate)),v=new Point(xx,yy);
                var area=new StreamGeometry();
                using(var g=area.Open()){
                    g.BeginFigure(u,true,true);g.LineTo(v,false,false);
                    g.LineTo(new Point(xx,133),false,false);g.LineTo(new Point(u.X,133),false,false);
                }
                d.DrawGeometry(fade,null,area);d.DrawLine(stroke,u,v);
            }else d.DrawEllipse(B("Violet"),null,new Point(xx,yy),2.5,2.5);
            double top=my(t.Worst/1000.0);
            d.PushOpacity(t.Slow>0?.96:.47);
            d.DrawRoundedRectangle(B(t.Slow>0?"Amber":"Third"),null,new Rect(xx-bar/2,top,bar,226-top),2,2);
            d.Pop();
            d.DrawRoundedRectangle(B("Mint"),null,new Rect(xx-bar/2,my(t.Average),bar,Math.Max(1,226-my(t.Average))),1.5,1.5);
            if(t.Severe>0)d.DrawEllipse(B("Amber"),null,new Point(xx,top-4),2.3,2.3);
            offset=0;
            foreach(var n in new[]{t.Hot,t.Gpu,t.Net}){
                d.PushOpacity(n<0?.22:.1+.9*Math.Min(1,n/(offset==2?80.0:100)));
                d.DrawRoundedRectangle(B(n<0?"Grid":offset==0?"Violet":offset==1?"Mint":"Amber"),null,new Rect(xx-step*.44,241+19*offset,step*.88,12),2,2);
                d.Pop();offset++;
            }
            d.PushOpacity(t.Known==0?.15:t.Dropped==0?.25:.43+.57*Math.Min(1.0,8.0*t.Dropped/t.Known));
            d.DrawRoundedRectangle(B(t.Known==0?"Grid":t.Dropped>0?"Amber":"Mint"),null,new Rect(xx-step*.44,298,step*.88,12),2,2);
            d.Pop();prev=t;
        }
        var lo=a.Where(b=>b.Total>=800000).OrderBy(b=>b.Rate).FirstOrDefault();
        if(lo!=null){
            double lx=x(lo.Index),ly=fy(lo.Rate);
            d.DrawEllipse(B("Amber"),null,new Point(lx,ly),3.8,3.8);
            Label(d,"低点 "+Plot.F(lo.Rate),lx,ly+14,"Amber",11,.5);
        }
        var sel=a.FirstOrDefault(t=>t.Index==Pick);
        if(sel!=null){
            double sx=x(Pick);
            d.DrawLine(new Pen(B("Ink"),1),new Point(sx,19),new Point(sx,317));
            d.DrawEllipse(B("Ink"),new Pen(B("Violet"),2),new Point(sx,fy(sel.Rate)),4,4);
            Label(d,"第 "+(Pick+1)+" 秒    "+Plot.F(sel.Rate)+" FPS",sx,8,"Ink",12,.5);
        }
    }
}
}