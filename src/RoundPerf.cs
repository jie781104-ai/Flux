using System;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
namespace Flux {
// Local only. The map token is never a queue id. Never infer Competitive from a shared map.
static class MatchKind {
    public static string Safe(string name){
        if(String.IsNullOrEmpty(name)||name.Length>48)return "";
        foreach(char c in name)if(!(c=='_'||c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'))return "";
        return name;
    }
    public static bool Team(string map){
        return map!=null&&map.Length>5&&map.StartsWith("HURM_",StringComparison.OrdinalIgnoreCase);
    }
    public static string Label(string map,bool en){
        string safe=Safe(map);
        string name=safe=="HURM_Bowl"?"Kasbah":safe=="HURM_Helix"?"Drift":safe;
        string title=Team(safe)?(en?"Team Deathmatch":"团队竞技"):
           safe.StartsWith("Skirmish_",StringComparison.OrdinalIgnoreCase)?(en?"Skirmish":"小队模式"):
           safe.StartsWith("Range",StringComparison.OrdinalIgnoreCase)?(en?"Practice":"训练场"):
           (en?"Match · queue unknown":"对局 · 排位身份未确认");
        return name==""?title:title+" · "+name;
    }
}
// CPU and GPU work overlap. Engine latency does not measure end-to-end input delay.
sealed class RoundPerf {
    public long When;
    public int Number=-1,Scene=-1;
    public string Map="";
    public double FrameMs,GpuMs,Fps,Seconds,EngineMs=-1,Memory=-1;
    public long Frames,ThreadBelow144,GpuBelow144,ThreadBelow120,GpuBelow120,Hitches=-1;
    public bool ThreadLimited { get {return Fps<240&&GpuMs<.65*FrameMs&&ThreadBelow144>=Frames*.01&&ThreadBelow144>=4*(GpuBelow144+1);} }
    public static string Describe(List<RoundPerf> rounds){
        if(rounds.Count==0)return "未取得完整的游戏回合统计。";
        var b=new StringBuilder("游戏引擎回合统计 · 完整且可核对的回合 "+rounds.Count+" 个，游戏线程耗时偏高的回合 "+rounds.Count(r=>r.ThreadLimited)+" 个。引擎与前台帧分别计数。");
        foreach(var r in rounds){
            b.AppendFormat("\n{0:HH:mm:ss}  {1} · 段 {2} · Round {3} · {4} 帧 / {5:0.00} 秒 · {6:0.0} FPS · 帧时间 {7:0.00} ms · GPU {8:0.00} ms",
                new DateTime(r.When,DateTimeKind.Utc).ToLocalTime(),MatchKind.Label(r.Map,false),r.Scene<0?"未配对":r.Scene.ToString(),r.Number,r.Frames,r.Seconds,r.Fps,r.FrameMs,r.GpuMs);
            b.AppendFormat("\n游戏线程 / GPU 低于 120 档 {0} / {1} 帧 · 低于 144 档 {2} / {3} 帧 · 引擎延迟 {4} ms · 系统内存 {5}% · PSO 卡顿 {6}",
                r.ThreadBelow120,r.GpuBelow120,r.ThreadBelow144,r.GpuBelow144,Plot.F(r.EngineMs,"0.00"),Plot.F(r.Memory,"0.00"),r.Hitches);
        }
        return b.ToString();
    }
}
sealed class RoundReader {
    RoundPerf item;
    long threadFrames,gpuFrames,latencyFrames;
    int lines;
    bool allowZero;
    readonly HashSet<string> seen=new HashSet<string>(StringComparer.Ordinal);
    public bool Pending{get{return item!=null;}}
    public void Begin(DateTime time,string map="",int scene=-1,bool completed=false){
        item=new RoundPerf{When=time.Ticks,Map=MatchKind.Safe(map),Scene=scene};
        allowZero=completed&&MatchKind.Team(item.Map);
        lines=0;threadFrames=gpuFrames=latencyFrames=0;seen.Clear();
    }
    public void Reset(){item=null;}
    RoundPerf Reject(){Reset();return null;}
    bool Count(string k,string prefix,double v,ref long sum,out int limit){
        limit=-1;
        string text=k.Substring(prefix.Length).Replace(" ","");
        bool under=text=="Under1fps";
        if((!under&&!text.StartsWith("Over",StringComparison.Ordinal))||!text.EndsWith("fps",StringComparison.Ordinal)||text.Length<8||v!=(long)v)return false;
        if(under)limit=0;
        else if(!Int32.TryParse(text.Substring(4,text.Length-7),NumberStyles.None,CultureInfo.InvariantCulture,out limit)||limit<1||limit>10000)return false;
        if(!seen.Add(prefix+limit.ToString(CultureInfo.InvariantCulture)))return false;
        sum+=(long)v;return sum<=10000000;
    }
    bool Complete(string prefix){
        return seen.Contains(prefix+"0")&&seen.Contains(prefix+"1")&&seen.Contains(prefix+"120")&&seen.Contains(prefix+"144");
    }
    const string Game="Game Thread Frames ",Gpu="GPU Frames ",Latency="Engine Latency Frames ";
    public RoundPerf Feed(string text){
        if(item==null)return null;
        if(++lines>155)return Reject();
        string s=text.Trim();
        int cut=s.LastIndexOf(':');
        if(cut<1)return null;
        string k=s.Substring(0,cut);
        if(k.StartsWith("Round ",StringComparison.Ordinal)){
            var parts=k.Split(' ');
            int n;
            if(item.Number!=-1||parts.Length!=3||parts[2]!="Performance"||
               !Int32.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out n)||n>1000||
               n==0&&!allowZero||n!=0&&MatchKind.Team(item.Map))return Reject();
            item.Number=n;return null;
        }
        bool game=k.StartsWith(Game,StringComparison.Ordinal),gpu=k.StartsWith(Gpu,StringComparison.Ordinal),lat=k.StartsWith(Latency,StringComparison.Ordinal);
        if(!game&&!gpu&&!lat&&k!="Avg.Frametime (ms)"&&k!="Total Frames"&&k!="Total Time(secs)"&&k!="GPU Time(mean)"&&
           k!="Avg. Engine Latency (ms)"&&k!="System Memory Util(mean)"&&k!="Runtime PSO Hitches")return null;
        double v;
        if(item.Number<0||!Double.TryParse(s.Substring(cut+1),NumberStyles.Float,CultureInfo.InvariantCulture,out v)||
           !(v>=0&&v<=10000000)||(!game&&!gpu&&!lat&&!seen.Add(k)))return Reject();
        int threshold;
        if(k=="Avg.Frametime (ms)")item.FrameMs=v;
        else if(k=="Total Frames"){if(v!=(long)v)return Reject();item.Frames=(long)v;}
        else if(k=="Total Time(secs)")item.Seconds=v;
        else if(k=="GPU Time(mean)")item.GpuMs=v;
        else if(k=="Avg. Engine Latency (ms)")item.EngineMs=v;
        else if(k=="System Memory Util(mean)"&&v<=100)item.Memory=v;
        else if(game){
            if(!Count(k,Game,v,ref threadFrames,out threshold))return Reject();
            if(threshold<144)item.ThreadBelow144+=(long)v;
            if(threshold<120)item.ThreadBelow120+=(long)v;
        }else if(gpu){
            if(!Count(k,Gpu,v,ref gpuFrames,out threshold))return Reject();
            if(threshold<144)item.GpuBelow144+=(long)v;
            if(threshold<120)item.GpuBelow120+=(long)v;
        }else if(lat){
            if(!Count(k,Latency,v,ref latencyFrames,out threshold))return Reject();
        }else if(k=="Runtime PSO Hitches"){
            var r=item;Reset();r.Hitches=(long)v;
            if(v!=(long)v||r.Number<0||r.Seconds<30||r.GpuMs<=0||r.FrameMs<=0||r.Frames<=0||
               !Complete(Game)||!Complete(Gpu)||threadFrames!=r.Frames||gpuFrames!=r.Frames||
               ((r.Number==0||latencyFrames>0||seen.Contains(Latency+"0"))&&(!Complete(Latency)||latencyFrames!=r.Frames)))return null;
            r.Fps=r.Frames/r.Seconds;
            return Math.Abs(r.Fps-1000/r.FrameMs)<=1?r:null;
        }
        return null;
    }
}
}
