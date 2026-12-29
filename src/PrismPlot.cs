using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Globalization;
using System.Diagnostics;

namespace Flux {
class Plot:FrameworkElement {
    public static string F(double v,string fmt="0"){return v<0?"—":v.ToString(fmt,CultureInfo.InvariantCulture);}
    public List<Sample> Data=new List<Sample>();
    public Action<int> Link;
    public int Span=60,CursorSec=-1;
    public bool Replay;
    readonly bool network;
    public Plot(bool isNetwork){
        network=isNetwork;Focusable=true;Cursor=Cursors.Cross;
        System.Windows.Automation.AutomationProperties.SetName(this,network?"公网与网关的延迟分布":"帧时间分布，未采样时显示 CPU 和 GPU 负载");
        MouseMove+=(o,e)=>PointAt(e.GetPosition(this).X);MouseDown+=(o,e)=>{Focus();PointAt(e.GetPosition(this).X);};
        MouseLeave+=(o,e)=>{if(Link!=null)Link(-1);};LostKeyboardFocus+=(o,e)=>{if(Link!=null)Link(-1);};
        KeyDown+=(o,e)=>{
            if(e.Key==Key.Left||e.Key==Key.Right){if(Link!=null)Link(Math.Max(0,Math.Min(Span,CursorSec+(e.Key==Key.Left?1:-1))));e.Handled=true;}
            if(e.Key==Key.Escape){if(Link!=null)Link(-1);}
        };
    }
    void PointAt(double x){if(Link!=null)Link((int)Math.Round(Span*Math.Min(1,Math.Max(0,(ActualWidth-9-x)/Math.Max(1,ActualWidth-48)))));}
    protected Brush B(string key){return (Brush)FindResource(key);}
    protected void Label(DrawingContext d,string str,double x,double y,string color="Muted",double size=11,double anchor=0){
        var t=new FormattedText(str,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Segoe UI, Microsoft YaHei UI"),size,B(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(t,new Point(Math.Max(1,Math.Min(x-anchor*t.Width,ActualWidth-t.Width-1)),y-t.Height/2));
    }
    protected override void OnRender(DrawingContext d){
        double w=ActualWidth,h=ActualHeight;
        if(w<130||h<95)return;
        d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
        bool frame=!network&&Data.Any(i=>i.Worst>=0);
        Func<Sample,double> primary=s=>network?s.Net:frame?s.Worst:s.Cpu;
        Func<Sample,double> secondary=s=>network?s.Lan:frame?s.Frame:s.Gpu;
        string units=network||frame?" ms":"%",ink=network?"Amber":"Violet";
        double top=22,baseline=h-25,left=39,right=w-9,width=right-left;
        int slots=Math.Max(1,Math.Min(Span+1,(int)(width/5.2)));
        var ranges=new List<Sample>[slots];double step=width/slots;
        long last=Data.Count>0?Data.Last().Tick:0;
        Func<Sample,double> age=s=>(last-s.Tick)/(double)Stopwatch.Frequency;
        foreach(var s in Data){
            int k=Math.Max(0,Math.Min(slots-1,(int)((1-age(s)/(Span+1))*slots)));
            if(ranges[k]==null)ranges[k]=new List<Sample>();ranges[k].Add(s);
        }
        double peak=Data.Select(primary).DefaultIfEmpty(-1).Max();
        double high=Math.Max(peak,Data.Select(secondary).DefaultIfEmpty(-1).Max());
        double scale=network?Math.Max(15,Math.Ceiling(high/15)*15):frame?Math.Max(6,Math.Ceiling(high/6)*6):100;
        Func<double,double> y=n=>baseline-(baseline-top)*Math.Min(1,n/scale);
        var dash=new Pen(B("Grid"),1){DashStyle=DashStyles.Dot};
        for(int i=0;i<=3;i++){
            double v=scale*i/3;
            Label(d,F(v),left-7,y(v),"Muted",11,1);
            d.DrawLine(dash,new Point(left,y(v)),new Point(right,y(v)));
        }
        Label(d,units.Trim(),left-6,9,"Muted",11,1);
        for(int i=0;i<=4;i++){
            Label(d,i==4?(Replay?"结束":"现在"):"−"+Math.Round(Span*(4-i)/4.0)+"s",left+width*i/4,h-8,"Muted",11,i==0?0:i==4?1:.5);
        }
        if(high<0){Label(d,network?"等待探测回包":"正在读取负载",w/2,h/2,"Muted",13,.5);return;}
        var c=((SolidColorBrush)B(ink)).Color;
        var liquid=new LinearGradientBrush{StartPoint=new Point(.15,0),EndPoint=new Point(.46,1)};
        liquid.GradientStops.Add(new GradientStop(Color.FromArgb(245,c.R,c.G,c.B),0));
        liquid.GradientStops.Add(new GradientStop(Color.FromArgb(165,c.R,c.G,c.B),.48));
        liquid.GradientStops.Add(new GradientStop(Color.FromArgb(28,c.R,c.G,c.B),1));
        var edge=new Pen(new SolidColorBrush(Color.FromArgb(130,c.R,c.G,c.B)),.8);
        int best=-1;
        var envPts=new List<Point>();
        for(int k=0;k<slots;k++){
            var r=ranges[k];if(r==null)continue;
            double x=left+(k+.5)*step,v=r.Max(primary),b=r.Max(secondary);
            double bw=step*.72,rad=Math.Min(bw/2,4);
            if(v>=0){
                double ty=Math.Min(baseline-2,y(v));
                d.DrawRoundedRectangle(liquid,edge,new Rect(x-bw/2,ty,bw,baseline-ty),rad,rad);
                d.DrawRoundedRectangle(B(ink),null,new Rect(x-bw*.39,ty,bw*.78,2.2),1,1);
                envPts.Add(new Point(x,ty));
                if(v==peak)best=k;
            }else if(network)d.DrawEllipse(B("Muted"),null,new Point(x,baseline),1.7,1.7);
            if(b>=0)d.DrawRoundedRectangle(B("Mint"),null,new Rect(x-bw*.44,y(b)-1.5,bw*.88,3),1.5,1.5);
        }
        if(envPts.Count>1){
            var sg=new StreamGeometry();
            using(var ctx=sg.Open()){ctx.BeginFigure(envPts[0],false,false);ctx.PolyLineTo(envPts.Skip(1).ToList(),true,true);}
            sg.Freeze();
            d.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(140,c.R,c.G,c.B)),1.25),sg);
        }
        if(best>=0&&CursorSec<0) {
            double x=left+(best+.5)*step;
            Label(d,(network?"峰值 ":frame?"最慢 ":"最高 ")+F(peak,frame?"0.0":"0")+units,Math.Max(87,Math.Min(right-42,x)),9,ink,12,.5);
        }
        if(CursorSec<0||Data.Count==0)return;
        var near=Data.OrderBy(s=>Math.Abs(age(s)-CursorSec)).First();
        if(Math.Abs(age(near)-CursorSec)>1.1)return;
        double cx=left+width*(1-age(near)/(Span+1)),bx=Math.Max(1,Math.Min(w-184,cx>w/2?cx-190:cx+6));
        d.DrawLine(new Pen(B("Ink"),1),new Point(cx,top),new Point(cx,baseline));
        d.DrawRoundedRectangle(B("DropPane"),new Pen(B("GlassRim"),1),new Rect(bx,5,180,68),13,13);
        Label(d,near.Time.ToString("HH:mm:ss"),bx+11,18);
        Label(d,network?"公网 "+F(near.Net)+"  网关 "+F(near.Lan)+" ms":frame?F(near.Fps)+" FPS  ·  最慢 "+F(near.Worst,"0.0")+" ms":"CPU "+F(near.Cpu)+"%  GPU "+F(near.Gpu)+"%",bx+11,38,ink,12);
        Label(d,network?"↓ "+TrafficPlot.Rate(near.Down)+"  ↑ "+TrafficPlot.Rate(near.Up):"内存 "+F(near.Mem)+"%",bx+11,58);
    }
}
}