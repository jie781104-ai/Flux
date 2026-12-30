using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
namespace Flux {
// Local only. ICMP samples are never treated as the game's packet stream.
static class PressureReport {
    public static string Describe(PlayLog log,bool en){
        var data=log.During.Where(s=>s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice).ToList();
        if(data.Count==0)return en?"No ready match samples.":"没有已就绪的实战样本。";
        var bins=new Dictionary<int,Second>();
        foreach(var b in log.Trace.Bins)if(b.Total>=800000&&b.Total<=1200000&&b.Worst<250000)bins[b.Index]=b;
        long hz=Stopwatch.Frequency;
        var seen=new HashSet<int>();
        var lines=new List<string>();
        int flux=0,slow=0,busy=0,fault=0,other=0,both=0,paired=0,gw=0,outside=0,common=0,unknown=0,probes=0;
        string first="";
        var gateway=new Summary(data.Where(s=>s.Target!="").Select(s=>s.Lan));
        var bySegment=data.GroupBy(s=>new{s.Scene.Id,s.Link});
        foreach(var block in bySegment){
            var usable=block.Where(s=>s.Target!=""&&s.Alt>=-1).ToList();
            double local=LinkWatch.Median(usable.Select(s=>s.Lan)),net=LinkWatch.Median(usable.Select(s=>s.Net)),alt=LinkWatch.Median(usable.Select(s=>s.Alt));
            foreach(var s in block){
                bool risk=false;
                if(usable.Count>=8&&s.Target!=""&&s.Alt>=-1){
                    probes++;
                    bool lp=local>=0&&s.Lan>=local+12;
                    bool miss=s.Net<0&&s.Alt<0;
                    bool dual=net>=0&&alt>=0&&s.Net>=net+20&&s.Alt>=alt+20;
                    if(lp)gw++;
                    if(lp&&(dual||miss))common++;
                    if(!lp&&(dual||miss)){
                        if(local>=0&&s.Lan>=0)outside++;else unknown++;
                    }
                    risk=lp||dual||miss;
                }
                if(risk&&first=="")first=s.Time.ToString("HH:mm:ss");
                if(log.Trace.Origin==0)continue;
                long offset=s.Tick-log.Trace.Origin;
                if(risk&&offset>=0){
                    int sec=(int)(offset/hz);Second v;
                    for(int k=sec-1;k<=sec+1;k++)if(bins.TryGetValue(k,out v)&&v.Severe>0){both++;break;}
                }
                var w=s.Work;if(w==null||w.Start<s.Scene.From||w.End<=w.Start)continue;
                long mid=w.Start+(w.End-w.Start)/2-log.Trace.Origin;
                if(mid<0)continue;
                int index=(int)(mid/hz);
                long begin=log.Trace.Origin+index*hz;
                Second b;
                if(!bins.TryGetValue(index,out b)||Math.Min(w.End,begin+hz)-Math.Max(w.Start,begin)<Math.Max(hz,w.End-w.Start)*.5||!seen.Add(index))continue;
                paired++;
                if(b.Severe==0)continue;
                slow++;
                if(w.Peak>=90)busy++;
                if(w.Other[5]>=10)flux++;
                if(w.Faults>=1)fault++;
                if(w.Other.Take(5).Sum()>=20)other++;
            }
        }
        if(paired>0)lines.Add(String.Format(en?"{0} aligned seconds · {1} with frames over 16.7 ms. Of these: busy game thread {2}, hard faults {3}, background CPU ≥20% of one core {4}.":"配对 {0} 秒，含超过 16.7 ms 慢帧 {1} 秒。其中游戏线程 ≥90% 有 {2} 秒，硬缺页 ≥1 次/秒有 {3} 秒，已识别后台合计 ≥单核 20% 有 {4} 秒。",paired,slow,busy,fault,other));
        if(slow>0)lines.Add(String.Format(en?"Flux and PresentMon CPU ≥10% of one core in {0} of {1} slow seconds.":"慢帧时段中，Flux 与 PresentMon 合计占用达到单核 10% 的有 {0}/{1} 秒。",flux,slow));
        if(probes>0){
            lines.Add(String.Format(en?"Gateway P95 {0} ms · {1} spikes, {2} with both public targets. Public pair only {3}, gateway unknown {4}. Near slow frames (±1s) {5}.":"网关 P95 {0} ms · 网关尖峰 {1} 次，其中与双公网同时异常 {2} 次。仅双公网异常 {3} 次，网关未知 {4} 次。异常前后 1 秒有慢帧 {5} 次。",Plot.F(gateway.P95),gw,common,outside,unknown,both));
            if(first!="")lines.Add((en?"First risk ":"首次异常 ")+first+(common>0?(en?" · Compare Ethernet and Wi-Fi.":" · 优先用网线对照 Wi-Fi。"):(en?" · Check in-game jitter and processing delays.":" · 核对游戏内 RTT 抖动和处理延迟。")));
        }else lines.Add(en?"No active probe comparison. Check in-game RTT jitter.":"无主动探测对照。请核对游戏内 RTT 抖动与处理延迟。");
        lines.Add(en?"Coincidence alone does not establish cause.":"时间重合不能证明因果。");
        return String.Join("\n",lines);
    }
}
}
