using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Flux {
sealed partial class PlayLog {
    // Confirmations only. Never call back into tuning from this report.
    internal sealed class Change { public long Tick; public int Scene; public string Kind; public bool Practice; }
    readonly List<Change> changes=new List<Change>();
    public void Mark(string kind,long tick=0){
        if(kind!="cpu"&&kind!="background"&&kind!="upload"&&kind!="ease"&&kind!="wifi"&&kind!="download")return;
        changes.Add(new Change{Kind=kind,Practice=Live&&Practice,Scene=Live&&!Practice?SceneId:-1,Tick=tick==0?Stopwatch.GetTimestamp():tick});
    }
    static bool NetPair(List<Sample> samples,Change c,out double before,out double after){
        before=after=-1;
        long hz=Stopwatch.Frequency;
        var items=samples.Where(x=>x.Scene!=null&&x.Scene.Ready&&x.Scene.Id==c.Scene&&x.Target!=""&&
            Math.Abs(x.Tick-c.Tick)<=12*hz).ToList();
        if(items.Count==0||items.Any(x=>x.Link!=items[0].Link||x.Net<0||x.Alt<0||x.Lan<0||x.Errors>0))return false;
        var a=items.Where(x=>x.Tick<=c.Tick-2*hz).ToArray();
        var b=items.Where(x=>x.Tick>=c.Tick+2*hz).ToArray();
        if(a.Length<8||b.Length<8||Math.Abs(LinkWatch.Median(a.Select(x=>x.Lan))-LinkWatch.Median(b.Select(x=>x.Lan)))>=10)return false;
        before=LinkWatch.Median(a.Select(x=>Math.Min(x.Net,x.Alt)));
        after=LinkWatch.Median(b.Select(x=>Math.Min(x.Net,x.Alt)));
        return true;
    }
    public string Audit(bool en,int scene=-1){
        string heading=en?"Flux impact review":"Flux 赛后核对";
        var frames=Coach.Samples.Where(x=>scene<0||x.Scene==scene).ToList();
        var events=changes.Where(x=>x.Scene>=0&&(scene<0||x.Scene==scene)).ToList();
        long hz=Stopwatch.Frequency;
        int checkedFrames=0,slow=0,checkedNet=0,high=0;
        int cpuFlags=0,backgroundFlags=0;
        string frameExample="",netExample="";
        for(int i=0;i<events.Count;i++){
            var c=events[i];
            bool network=c.Kind=="upload"||c.Kind=="ease"||c.Kind=="wifi"||c.Kind=="download";
            long span=(network?12:28)*hz;
            if((i>0&&c.Tick-events[i-1].Tick<span)||(i+1<events.Count&&events[i+1].Tick-c.Tick<span))continue;
            if(network){
                double a,b;
                if(Quiet||!NetPair(During,c,out a,out b))continue;
                checkedNet++;
                if(b>a+Math.Max(20,a*.5)){
                    high++;
                    netExample=String.Format(en?" · public RTT {0:0} → {1:0} ms":" · 双公网较低 RTT 中位数 {0:0} → {1:0} ms",a,b);
                }
            }else{
                var prior=frames.LastOrDefault(x=>x.Scene==c.Scene&&x.End<=c.Tick&&c.Tick-x.End<=10*hz);
                if(prior==null||prior.Kind=="温度限频"||prior.Low<=0)continue;
                var next=frames.Where(x=>x.Scene==c.Scene&&x.Start>=c.Tick&&x.End<=c.Tick+span).Take(2).ToArray();
                if(next.Length!=2||next[0].Start-c.Tick>10*hz||Math.Abs(next[1].Start-next[0].End)>hz/2||
                    next.Any(x=>x.Kind=="温度限频"||x.Low<=0||!x.Similar(prior)))continue;
                checkedFrames++;
                if(next.All(x=>x.Low<prior.Low*.80&&x.Severe>=prior.Severe+.3)){
                    slow++;if(c.Kind=="cpu")cpuFlags++;else backgroundFlags++;
                    frameExample=String.Format(" · 1% Low {0:0.0} → {1:0.0} / {2:0.0} FPS",prior.Low,next[0].Low,next[1].Low);
                }
            }
        }
        var sb=new StringBuilder(heading);
        if(scene<0){
            int practice=changes.Count(x=>x.Practice),other=changes.Count(x=>x.Scene<0&&!x.Practice);
            sb.AppendFormat(en?" · session changes {0} (practice {1}, outside play {2})":" · 本次会话确认调整 {0} 次（训练场 {1}，地图外 {2}）",changes.Count,practice,other);
            sb.AppendLine();
        }
        sb.AppendFormat(en?" · confirmed changes during play {0} (CPU {1}, background {2}, upload {3})":" · 实战确认调整 {0} 次（处理器 {1}，后台 {2}，上传 {3}）",
            events.Count,events.Count(x=>x.Kind=="cpu"),events.Count(x=>x.Kind=="background"),events.Count(x=>x.Kind=="upload"||x.Kind=="ease"));
        sb.AppendFormat(en?" · Wi-Fi {0}":" · 无线 {0}",events.Count(x=>x.Kind=="wifi"));
        sb.AppendFormat(en?" · downloads {0}":" · 下载 {0}",events.Count(x=>x.Kind=="download"));
        sb.AppendLine();
        if(!Quiet){
            string comparison=GamePath.Comparison(events,During,en);
            if(comparison!="")sb.AppendLine(comparison);
        }
        int carried=CarriedPauses.Where(p=>scene<0||p.Key==scene).Select(p=>p.Value).DefaultIfEmpty(0).Max();
        if(carried>0)sb.AppendLine(String.Format(en?"Already paused on match entry (peak) {0}. Excluded from new actions.":"进入实战时已有临时暂停，最多 {0} 个进程，未计入新增调整。",carried));
        sb.AppendFormat(en?"Comparable changes · frames {0}, sustained drops {1}{2} · network {3}, higher latency {4}{5}.":"可比调整 · 帧率 {0} 次，持续恶化 {1} 次{2} · 网络 {3} 次，延迟升高 {4} 次{5}。",checkedFrames,slow,frameExample,checkedNet,high,netExample);
        sb.AppendLine();
        if(scene<0){
            if(CpuChecked!="")sb.AppendLine(CpuChecked);
            if(!Quiet&&events.All(x=>x.Kind!="upload"&&x.Kind!="ease"))
                sb.AppendLine(!UploadEnabled?(en?"Upload guard off.":"未开启自动上传保护。"):
                    !MeterReady?(en?"Traffic monitor unavailable.":"未确认应用流量监测就绪。"):
                    !PressureSeen?(en?"No qualifying congestion during play.":"实战未出现符合条件的上传拥塞，保留带宽。"):
                    (en?"Congestion seen. No confirmed limit.":"出现过拥塞信号，未确认下载器限速生效。"));
            if(SyncResult!="")sb.AppendLine(SyncResult);
        }
        if(slow>0)sb.AppendFormat(en?"Flags near CPU changes {0}, background changes {1}. ":"处理器调整后异常 {0} 次，后台调整后异常 {1} 次。",cpuFlags,backgroundFlags);
        if(slow+high>0)sb.Append(en?"Possible association. Repeat the same route with the indicated feature off.":"调整后出现异常，可能相关。建议在相同路线关闭对应功能对照。");
        else if(checkedFrames+checkedNet==0)sb.Append(en?"Insufficient matched data to assess Flux.":"缺少可比样本，无法判定 Flux 是否影响表现。");
        else sb.Append(en?"No sustained worsening in tested pairs.":"可比样本未见持续恶化。");
        sb.Append(en?" Startup settings and unpaired intervals are untested. Timing alone cannot prove cause.":"启动时的基础设置与未配对区间无法判断。时间先后不能证明因果。");
        if(scene<0&&Rounds.Count>0){
            var latest=Rounds.Last();
            sb.AppendFormat(en?"\nEngine · {0} rounds · latest {1:0.0} FPS · frame {2:0.00} ms · GPU {3:0.00} ms":
                "\n引擎实测 · 共 {0} 个有效回合 · 最近 {1:0.0} FPS · 帧时间 {2:0.00} ms · GPU {3:0.00} ms",Rounds.Count,latest.Fps,latest.FrameMs,latest.GpuMs);
        }
        return sb.ToString();
    }
}
}
