using System;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
namespace Flux {
// Aggregate engine timings are local evidence. CPU and GPU are pipelined;
// frame time minus GPU time is NOT the CPU time.
sealed class RoundPerf {
    public long When;
    public int Number;
    public double FrameMs,GpuMs,Fps;
    public long Frames,ThreadBelow144,GpuBelow144;
    public bool ThreadLimited { get {return Fps<240&&GpuMs<.65*FrameMs&&ThreadBelow144>=Frames*.01&&ThreadBelow144>=4*(GpuBelow144+1);} }
    public static string Describe(List<RoundPerf> rounds){
        if(rounds.Count==0)return "未取得完整的游戏回合统计。";
        var b=new StringBuilder("游戏引擎回合统计 · 完整且可核对的回合 "+rounds.Count+" 个，游戏线程耗时偏高的回合 "+rounds.Count(r=>r.ThreadLimited)+" 个。");
        foreach(var r in rounds)b.AppendFormat("\n{0:HH:mm:ss}  第 {1} 回合 · {2:0.0} FPS · 平均帧时间 {3:0.00} ms · GPU {4:0.00} ms · 游戏线程 / GPU 低于 144 档 {5} / {6} 帧",
            new DateTime(r.When,DateTimeKind.Utc).ToLocalTime(),r.Number,r.Fps,r.FrameMs,r.GpuMs,r.ThreadBelow144,r.GpuBelow144);
        return b.ToString();
    }
}
sealed class RoundReader {
    RoundPerf item;
    long threadFrames,gpuFrames;
    double seconds;
    int lines;
    public bool Pending{get{return item!=null;}}
    public void Begin(DateTime time){
        item=new RoundPerf{When=time.Ticks};lines=0;seconds=0;threadFrames=gpuFrames=0;
    }
    public void Reset(){item=null;}
    public RoundPerf Feed(string text){
        if(item==null)return null;
        if(++lines>145){Reset();return null;}
        string s=text.Trim();
        int cut=s.LastIndexOf(':');
        if(cut<1)return null;
        string k=s.Substring(0,cut);
        if(k.StartsWith("Round ",StringComparison.Ordinal)&&k.EndsWith(" Performance",StringComparison.Ordinal)){
            int n;if(Int32.TryParse(k.Split(' ')[1],out n))item.Number=n;
            return null;
        }
        double v;
        if(!Double.TryParse(s.Substring(cut+1),NumberStyles.Float,CultureInfo.InvariantCulture,out v)||
            !(v>=0&&v<=10000000))return null;
        if(k=="Avg.Frametime (ms)")item.FrameMs=v;
        else if(k=="Total Frames")item.Frames=(long)v;
        else if(k=="Total Time(secs)")seconds=v;
        else if(k=="GPU Time(mean)")item.GpuMs=v;
        else if(k.StartsWith("Game Thread Frames ",StringComparison.Ordinal)||k.StartsWith("GPU Frames ",StringComparison.Ordinal)){
            var fields=k.Replace("fps","").TrimEnd().Split(' ');
            int threshold;
            if(Int32.TryParse(fields.Last(),out threshold)){
                if(k[1]=='P'){gpuFrames+=(long)v;if(threshold<144)item.GpuBelow144+=(long)v;}
                else{threadFrames+=(long)v;if(threshold<144)item.ThreadBelow144+=(long)v;}
            }
        }else if(k=="Runtime PSO Hitches"){
            var r=item;Reset();
            if(r.Number<1||seconds<30||r.GpuMs<=0||r.FrameMs<=0||r.Frames<=0||threadFrames!=r.Frames||gpuFrames!=r.Frames)return null;
            r.Fps=r.Frames/seconds;
            return Math.Abs(r.Fps-1000/r.FrameMs)<=1?r:null;
        }
        return null;
    }
}
}
