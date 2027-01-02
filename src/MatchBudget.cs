using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
namespace Flux {
// Keep the fast path independent of the long, paired review windows. Only verified
// foreground samples may request AC preference. No affinity or game-thread writes.
sealed class MatchBudget {
    int scene=-1,consecutive;
    long previous,from,lastDip;
    int considered,hot,helpers,noHelpers,thermal,unavailable,recurring,bursts;
    int recurringRun;
    public int VerifiedBursts,EarlyWalls;
    public bool DeepDue {get{return recurringRun>=2&&lastDip>0&&previous-lastDip<=3*Stopwatch.Frequency;}}
    public bool Request,Memory,Pressured;
    public void Observe(Sample s,bool active,bool dip){
        Request=Pressured=Memory=false;
        var m=s.Scene;var w=s.Work;
        if(!active||m==null||!m.Ready||w==null||w.Start<m.From||w.End<=w.Start||
           w.End-w.Start>Stopwatch.Frequency*5/2||s.Thermal==1){
            if(active&&m!=null&&m.Ready&&!m.Practice){if(s.Thermal==1)thermal++;else unavailable++;}
            consecutive=recurringRun=0;previous=lastDip=0;return;
        }
        if(scene!=m.Id||from!=m.From||previous!=w.Start){consecutive=recurringRun=0;lastDip=0;}
        scene=m.Id;from=m.From;previous=w.End;
        if(dip)lastDip=w.End;
        bool stressed=lastDip>0&&w.End-lastDip<=3*Stopwatch.Frequency;
        Memory=w.Faults>=3||(s.Free>=0&&s.Free<Math.Max(1.5,Math.Min(3.0,s.Total*.15)));
        bool cpu=w.Peak>=82||((stressed||m.ThreadLimited)&&w.Peak>=65);
        Pressured=Memory||stressed||cpu;
        w.ReleaseWindow=!m.Practice&&w.RepeatedHot&&s.GameGpu>=0&&s.GameGpu<85&&(stressed||m.ThreadLimited||w.Peak>=94&&Memory);
        recurringRun=!m.Practice&&w.RepeatedHot?recurringRun+1:0;
        if(recurringRun>0)recurring++;
        if(w.ReleaseWindow)bursts++;
        bool eligible=!m.Practice&&s.GameGpu>=0&&s.GameGpu<85&&s.Free>=1.5&&w.Peak>=80&&
            (w.Peak>=90||stressed||m.ThreadLimited);
        consecutive=eligible?consecutive+1:0;
        Request=consecutive>=3&&(stressed||m.ThreadLimited);
        if(m.Practice)return;
        considered++;
        if(Pressured){
            hot++;
            if(w.Helpers!=null&&w.Helpers.Count>0)helpers++;else noHelpers++;
        }
    }
    public string Report(bool en){
        return String.Format(en?"Foreground evaluations {0} · pressure {1} · helper candidates {2} · no candidate {3} · thermal hold {4} · missing or transitional {5}":
            "实战前台复核 {0} 次 · 压力样本 {1} · 存在后台候选 {2} · 无候选 {3} · 温度保护 {4} · 缺样或切换 {5}。候选须连续、同一进程且隐藏才可让出 CPU。",
            considered,hot,helpers,noHelpers,thermal,unavailable)+
            String.Format(en?"\nSame hot thread {0} samples · eligible burst windows {1} · confirmed extra yields {2} · repeated renderer interventions {3}":
                "\n同一线程持续繁忙 {0} 次 · 短时争用评估 {1} 次 · 额外让路已读回 {2} 次 · 核实后提前暂停壁纸 {3} 次。",
                recurring,bursts,VerifiedBursts,EarlyWalls);
    }
}
// The game owns its limiter. Recommend a test point, never silently write config.
sealed class FrameBudget {
    readonly Dictionary<int,List<int>> rates=new Dictionary<int,List<int>>();
    long last;
    public void Add(int id,Second b,long stamp){
        if(stamp<=last||id<0||b.Total<900000||b.Total>1100000||b.Worst>=250000||b.Frames==0)return;
        last=stamp;
        List<int> a;if(!rates.TryGetValue(id,out a))rates[id]=a=new List<int>();
        a.Add((int)Math.Floor(b.Rate));
    }
    public string Describe(int id,bool en){
        List<int> a;
        if(!rates.TryGetValue(id,out a)||a.Count<90)return en?"Too few full seconds for a cap test.":"完整秒样本不足 90 个，暂不建议限帧。";
        var ordered=a.ToArray();Array.Sort(ordered);
        int p10=ordered[ordered.Length/10],med=ordered[(ordered.Length-1)/2];
        string stats=String.Format(en?"Per-second FPS · P10 {0}, median {1}. ":"逐秒 FPS · 第 10 百分位 {0}，中位数 {1}。",p10,med);
        if(p10<60||p10>=med*.9)return stats+(en?"Keep current settings.":"保留当前设置。");
        return stats+String.Format(en?"Compare your current setting with {0} FPS in the same scene. No cap applied.":"可在同一场景对比当前设置与 {0} FPS 上限，未改游戏配置。",p10/5*5);
    }
}
sealed partial class PlayLog {
    public readonly MatchBudget Budget=new MatchBudget();
    public readonly FrameBudget Caps=new FrameBudget();
    int nextBudget;
    // The frame pipe can beat its CPU sample. Retain the existing batch briefly
    // without copying it. These pairs never enter the ordinary match totals.
    struct WaitingBatch { public int[] Frames; public long End,Us; }
    readonly Queue<WaitingBatch> waiting=new Queue<WaitingBatch>(16);
    readonly Dictionary<int,FrameLog> hotFrames=new Dictionary<int,FrameLog>();
    public void TrackHot(int[] us,long tick,long duration){
        if(!Live||Practice||During.Count==0)return;
        var last=During[During.Count-1];
        long through=last.Work==null?last.Tick:last.Work.End;
        if(tick<=through||us.Length>4096||duration>3000000){PairHot(us,tick,duration);return;}
        if(waiting.Count>=16)ConsumeFirst();
        waiting.Enqueue(new WaitingBatch{Frames=us,End=tick,Us=duration});
    }
    void ConsumeFirst(){
        var item=waiting.Dequeue();
        PairHot(item.Frames,item.End,item.Us);
    }
    public void AlignHot(long through=long.MaxValue){
        while(waiting.Count>0&&waiting.Peek().End<=through)ConsumeFirst();
    }
#if QA
    internal long Aligned(int id){FrameLog f;return hotFrames.TryGetValue(id,out f)?f.Count:0;}
    internal int WaitingCount{get{return waiting.Count;}}
#endif
    void PairHot(int[] us,long tick,long duration){
        if(!Live||Practice||During.Count==0)return;
        long hz=Stopwatch.Frequency,start=tick-(long)(duration*(hz/1e6));
        int first=During.Count-1;
        while(first>0&&During[first].Tick>=start-hz*3)first--;
        int k=0;
        long elapsed=0;
        for(int j=first;j<During.Count&&k<us.Length;j++){
            var s=During[j];var w=s.Work;
            if(w==null||s.Scene==null||!s.Scene.Ready||s.Scene.Id!=SceneId||s.Scene.Practice||
                w.Start<From||w.Peak<90||w.End<=start||w.End<=w.Start||w.End-w.Start>hz*5/2||w.Start>=tick)continue;
            while(k<us.Length&&start+(long)(elapsed*(hz/1e6))<w.Start)elapsed+=us[k++];
            int begin=k;
            while(k<us.Length&&start+(long)((elapsed+us[k])*(hz/1e6))<=w.End)elapsed+=us[k++];
            if(k==begin)continue;
            FrameLog part;
            if(!hotFrames.TryGetValue(SceneId,out part))hotFrames[SceneId]=part=new FrameLog();
            part.AddRange(us,begin,k,null);
        }
    }
    internal string HotSummary(int id,bool en){
        FrameLog f;
        if(!hotFrames.TryGetValue(id,out f)||f.Duration<10000000||f.Count<1000)
            return en?"Insufficient CPU-heavy samples.":"高负载帧配对不足 10 秒或 1,000 帧。";
        return String.Format(en?"Busiest game thread ≥90% · aligned {0:0.0}s · {1:0.0} FPS · 1% Low {2:0.0} · >16.67 ms {3:0.0}/min. Not a fight label.":
            "游戏最忙线程 ≥90% · 配对 {0:0.0} 秒 · 平均 {1:0.0} FPS · 1% Low {2:0.0} · 超过 16.67 ms 每分钟 {3:0.0} 帧。高负载不一定是团战。",
            f.Duration/1e6,f.Average,f.Low,f.Severe*60000000.0/f.Duration);
    }
    public void CompleteSeconds(){
        var trace=SceneTrace;
        if(Practice)return;
        while(nextBudget+1<trace.Bins.Count){
            var b=trace.Bins[nextBudget++];
            long stamp=trace.Origin+(long)b.Index*Stopwatch.Frequency;
            if(stamp>=From)Caps.Add(SceneId,b,stamp);
        }
    }
}
}