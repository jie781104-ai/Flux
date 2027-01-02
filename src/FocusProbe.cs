using System;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Collections.Generic;
namespace Flux {
// Diagnostic samples are independent of the normal frame stream. Never append them to
// the match histogram or relabel GPU use percentage as per-frame GPU time.
sealed class GpuSlice {
    struct Row {internal double Busy,Ms;internal long At;}
    readonly Dictionary<string,List<Row>> rows=new Dictionary<string,List<Row>>();
    int owner,count,id,chain,qpc,ms,busy,need;
    bool header,invalid,sawHeader;
    long start,end;
    internal GpuSlice(int pid,long a,long b){owner=pid;start=a;end=b;}
    internal void Add(string raw){
        if(String.IsNullOrEmpty(raw)||raw.Length>4096||invalid)return;
        string[] cells=raw.Split(',');
        if(raw.IndexOf("MsBetweenPresents",StringComparison.OrdinalIgnoreCase)>=0){
            if(sawHeader){invalid=true;return;}sawHeader=true;
            var names=cells.Select(x=>x.Trim().ToLowerInvariant()).ToList();
            id=names.IndexOf("processid");chain=names.IndexOf("swapchainaddress");qpc=names.IndexOf("qpctime");
            busy=names.IndexOf("msgpuactive");ms=names.IndexOf("msbetweenpresents");
            need=new[]{id,chain,qpc,busy,ms}.Max();
            header=Math.Min(Math.Min(id,chain),Math.Min(qpc,Math.Min(busy,ms)))>=0;return;
        }
        if(!header||cells.Length<=need)return;
        int pid;long tick;double frame,gpu;
        if(!Int32.TryParse(cells[id],out pid)||pid!=owner||!Int64.TryParse(cells[qpc],out tick)||tick<start||tick>end||
            !Double.TryParse(cells[ms],NumberStyles.Float,CultureInfo.InvariantCulture,out frame)||!(frame>0&&frame<1000))return;
        // A GPU field can be missing on a perfectly valid present. Keep that present
        // in the denominator and swap-chain vote, never report a fabricated zero.
        if(!Double.TryParse(cells[busy],NumberStyles.Float,CultureInfo.InvariantCulture,out gpu)||!(gpu>0&&gpu<1000))gpu=-1;
        string key=cells[chain];if(key.Length==0||key.Length>40)return;
        if(count>=12000){invalid=true;return;}
        List<Row> bucket;
        if(!rows.TryGetValue(key,out bucket)){
            if(rows.Count>31){invalid=true;return;}
            rows[key]=bucket=new List<Row>();
        }
        if(bucket.Count>0&&tick<=bucket[bucket.Count-1].At){invalid=true;return;}
        bucket.Add(new Row{At=tick,Busy=gpu,Ms=frame});count++;
    }
    internal string Summary(){
        var ordered=rows.Values.OrderByDescending(l=>l.Count).Take(2).ToArray();
        if(!sawHeader)return "GPU 短测未收到呈现记录，未采用。";
        if(!header)return "GPU 短测缺少逐帧字段，未采用。";
        if(invalid)return "GPU 短测记录顺序或范围异常，未采用。";
        if(ordered.Length==0||ordered[0].Count<120)return "GPU 短测可匹配的呈现记录不足 120 帧，未采用。";
        if(ordered.Length>1&&ordered[1].Count*2>=ordered[0].Count)return "GPU 短测主交换链不明确，未采用。";
        var main=ordered[0];
        var a=main.Where(v=>v.Busy>0).Select(v=>v.Busy).OrderBy(v=>v).ToArray();
        if(a.Length<120||a.Length*4<main.Count*3||main[main.Count-1].At-main[0].At<Stopwatch.Frequency)
            return "GPU 短测可用时间不足或缺失过多，未采用。";
        var slow=main.Where(r=>r.Ms>8.333&&r.Busy>0).Select(r=>r.Busy).ToArray();
        return String.Format(CultureInfo.InvariantCulture,"逐帧 GPU 忙碌 · 有效 {0}/{5} 帧 · 中位 {1:0.00} ms · P95 {2:0.00} ms · 同行帧间隔超过 8.33 ms 共 {3} 个，GPU 忙碌均值 {4} ms。只看时间对应，不将两者相减。",
            a.Length,(a[(a.Length-1)/2]+a[a.Length/2])*.5,a[(int)Math.Ceiling(a.Length*.95)-1],slow.Length,slow.Length==0?"—":slow.Average().ToString("0.00",CultureInfo.InvariantCulture),main.Count);
    }
    public static string Run(int pid,Func<bool> active){
        if(!active()||pid<=0||!Session.Admin)return "GPU 短测未授权或前台已变化。";
        string name="FluxGpu-"+Guid.NewGuid().ToString("N");
        var info=Capture.StartInfo("--session_name "+name+" --process_id "+pid+
          " --output_stdout --v1_metrics --qpc_time --no_console_stats --no_track_input --timed 8 --terminate_on_proc_exit --terminate_after_timed");
        info.RedirectStandardOutput=info.RedirectStandardError=true;
        long start=Stopwatch.GetTimestamp();
        var data=new GpuSlice(pid,start,start+10*Stopwatch.Frequency);
        using(var p=new Process{StartInfo=info}){
            p.OutputDataReceived+=(o,e)=>{if(e.Data!=null)data.Add(e.Data);};
            p.ErrorDataReceived+=(o,e)=>{};
            p.Start();Capture.YieldSampler(p);
            p.BeginOutputReadLine();p.BeginErrorReadLine();
            bool valid=true;
            while(!p.WaitForExit(160)){
                if(!active()||Stopwatch.GetTimestamp()-start>11*Stopwatch.Frequency){
                    valid=false;
                    try{using(var close=Process.Start(Capture.StartInfo("--session_name "+name+" --terminate_existing_session")))close.WaitForExit(1500);}catch{}
                    break;
                }
            }
            if(!valid||!active())return "GPU 短测被打断，未采用。";
            p.WaitForExit();
            return p.ExitCode==0?data.Summary():"GPU 短测不可用，PresentMon "+p.ExitCode+"。";
        }
    }
}
sealed class FocusProbe {
    volatile bool cancelled;
    volatile string result;
    Thread worker;
    public bool Started {get{return worker!=null;}}
    internal void Start(int mode,int pid,Func<bool> live){
        if(Started||pid<=0||(mode!=1&&mode!=2))return;
        worker=new Thread(()=>{
            try{
                Func<bool> ok=()=>!cancelled&&live()&&YieldGroup.ForegroundGame()==pid&&Power.AC;
                result=mode==1?new SchedulerSlice().Run(pid,ok):GpuSlice.Run(pid,ok);
            }catch{result="短测不可用，日常监测继续。";}
        }){IsBackground=true,Priority=ThreadPriority.BelowNormal};
        worker.Start();
    }
    internal string Take(){
        var text=result;if(text==null)return "";result=null;return text;
    }
    internal void Cancel(){cancelled=true;}
    internal bool End(){
        Cancel();return worker==null||!worker.IsAlive||worker.Join(3700);
    }
}
}
