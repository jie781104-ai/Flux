using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
namespace Flux {
// Natural load only. Never fill a player's line to find an artificial limit.
// All rates in Mbps. Use BOTH Internet references and a stable first hop.
sealed class LoadWindow {
    readonly Queue<Sample> baseline=new Queue<Sample>(60);
    long previous,stamp,lastFlow;
    int epoch=-1,ups,downs,kind,pid;
    bool paused;
    double floor=-1,first,second;
    string link="",name="";
    public string Source="";
    public bool Upload,Download;
    // Independent path for contention on the local Wi-Fi hop. Elevated gateway
    // latency intentionally disqualifies the existing WAN-queue rule.
    string radioLeader="";
    int radioDirection,radioRun,recentSpikes;
    long radioFlow;
    internal int LocalWindows;
    internal bool LocalBusy;
    void ClearRadio(){
        radioLeader="";radioDirection=radioRun=recentSpikes=0;radioFlow=0;
    }
    bool Local(Sample s,bool gap,List<Flow> apps,long at){
        if(!s.Wifi||floor<0||s.Signal< -65||s.Dpc>=5||s.Interrupt>=5||apps==null||
           at<=0||Math.Abs(at-s.Tick)>Stopwatch.Frequency*3/2){
            ClearRadio();return false;
        }
        bool up=s.Up>=1.5&&s.Down<3;
        bool down=s.Down>=8&&s.Up<Math.Max(.6,s.Down*.055);
        if(!up&&!down){ClearRadio();return false;}
        int dir=up?1:2;
        double demand=up?s.Up:s.Down;
        Flow leader=null;
        double peak=0;
        foreach(var row in apps){
            double value=up?row.Up:row.Down;
            if(value>peak){peak=value;leader=row;}
        }
        if(leader==null||peak<demand*.65||peak>demand*1.6||
            (up?leader.StaleUp||!GameQos.AutoCandidate(leader.App):leader.StaleDown||!DownloadLease.Known(leader.App))){
            ClearRadio();return false;
        }
        if(radioDirection!=dir||!String.Equals(radioLeader,leader.App,StringComparison.OrdinalIgnoreCase)||
           at<radioFlow||at-radioFlow>Stopwatch.Frequency*5/2)ClearRadio();
        if(at==radioFlow)return false;
        radioDirection=dir;radioFlow=at;radioLeader=leader.App;
        radioRun=Math.Min(radioRun+1,4);
        bool spike=s.Lan>=floor+12&&s.Net>=first+12&&s.Alt>=second+12;
        recentSpikes=((recentSpikes<<1)|(spike?1:0))&15;
        if(!spike||radioRun<3)return false;
        int count=0;
        for(int v=recentSpikes;v>0;v>>=1)count+=v&1;
        if(count<(gap?2:3))return false;
        LocalWindows++;LocalBusy=true;Upload=up;Download=down;Source=leader.App;
        return true;
    }
    internal readonly BurstUpload Pulses=new BurstUpload();
    public bool CheckPulses(Sample s,bool enabled,List<Sample> samples,List<Flow> apps,long batchEnd){
        if(!enabled||s==null||s.Tick!=previous||s.Scene==null||s.Scene.Id!=epoch||!s.Scene.Ready||
            s.Scene.Practice||s.Tunnel||s.Wifi&&(s.Signal< -65||s.Signal>=0)||s.Lan<0||s.Net<0||s.Alt<0||s.Errors!=0){
            Pulses.Clear();return false;
        }
        if(!Pulses.Observe(s,samples,apps,batchEnd,floor,first,second))return false;
        Upload=true;Source=Pulses.ActiveName;return true;
    }
    public int UpSeconds,DownSeconds,MixedSeconds,FloorSamples;
    public double PeakUp,PeakDown;
    public string UpClass="",DownClass="";
    public static string Category(string app){
        switch((app??"").ToLowerInvariant()){
            case "onedrive":case "dropbox":case "googledrivefs":case "icloudservices":case "baidunetdisk":return "sync";
            case "chrome":case "msedge":case "firefox":case "brave":case "opera":return "browser";
            case "steam":case "epicgameslauncher":case "steamwebhelper":return "store";
            case "vlc":case "netflix":case "spotify":case "mpv":return "media";
            case "qbittorrent":case "bittorrent":case "utorrent":case "thunder":case "fdm":case "idman":return "download";
#if QA
            case "fluxwindowfixture":return "download";
#endif
            default:return "";
        }
    }
    void Clear(){
        ClearRadio();Pulses.Clear();baseline.Clear();previous=stamp=lastFlow=0;floor=-1;epoch=-1;link=name="";ups=downs=kind=0;
    }
    static double Quiet(IEnumerable<double> values,int n){
        var a=values.ToArray();Array.Sort(a);return a[(n*9+9)/10-1];
    }
    public void Observe(Sample s,bool eligible,bool rx,List<Flow> apps,long flowAt,bool allowBreak=false){
        LocalBusy=Upload=Download=false;Source="";
        bool valid=eligible&&s!=null&&s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice&&s.Game&&s.Id!=""&&
            s.Gateway!=""&&s.Target!=""&&!s.Tunnel&&s.Errors==0&&s.Lan>=0&&s.Net>=0&&s.Alt>=0&&s.Up>=0&&s.Down>=0&&
            (!s.Wifi||s.Signal>=-70&&s.Signal<0);
        // Keep the quiet floor through short confirmed round breaks, but
        // discard all pending actions and application attribution.
        bool same=previous>0&&s!=null&&s.Scene!=null&&s.Scene.Id==epoch&&pid==s.GameId&&
            s.Link==link&&s.Tick>previous&&s.Tick-previous<=6L*Stopwatch.Frequency;
        if(allowBreak&&same&&s.Game&&!s.Scene.Practice&&!s.Tunnel&&!s.Scene.Ready&&s.Scene.Intermission&&
           s.Errors==0&&(!s.Wifi||s.Signal>=-70&&s.Signal<0)){
            ClearRadio();ups=downs=kind=0;name="";paused=true;return;
        }
        if(valid&&same&&paused)previous=s.Tick-Stopwatch.Frequency;
        paused=false;
        if(!valid||pid!=s.GameId||previous>=s.Tick||s.Tick-previous>Stopwatch.Frequency*5/2||epoch!=s.Scene.Id||s.Link!=link)Clear();
        if(!valid)return;
        previous=s.Tick;link=s.Link;epoch=s.Scene.Id;pid=s.GameId;
        if(stamp!=0&&s.Tick-stamp>120L*Stopwatch.Frequency){baseline.Clear();floor=-1;stamp=0;}
        if(s.Up<.25&&s.Down<1.5){
            if(floor<0||s.Lan<floor+8&&s.Net<first+12&&s.Alt<second+12){
                if(baseline.Count==60)baseline.Dequeue();
                baseline.Enqueue(s);stamp=s.Tick;FloorSamples++;
                int n=baseline.Count;
                if(n>=12&&(n==12||FloorSamples%4==0)){
                    first=Quiet(baseline.Select(x=>x.Net),n);second=Quiet(baseline.Select(x=>x.Alt),n);
                    floor=LinkWatch.Median(baseline.Select(x=>x.Lan));
                }
            }
        }
        if(Local(s,rx,apps,flowAt)){
            ups=downs=kind=0;name="";return;
        }
        double extra=Math.Min(s.Net-first,s.Alt-second);
        bool sustained=floor>=0&&s.Lan<floor+6&&extra>=(rx?9:14);
        bool upload=sustained&&s.Up>=.35&&s.Down<4.0;
        bool download=sustained&&s.Down>=4.0&&s.Up<Math.Max(.6,s.Down*.055);
        if(sustained&&!upload&&!download&&s.Down>=4.0&&s.Up>=.35)MixedSeconds++;
        ups=upload?ups+1:0;downs=download?downs+1:0;
        if(ups==0&&downs==0){kind=0;name="";return;}
        int direction=upload?1:2;
        if(UploadsReady(ups,rx)){UpSeconds++;PeakUp=Math.Max(PeakUp,s.Up);}
        if(downs>=3){DownSeconds++;PeakDown=Math.Max(PeakDown,s.Down);}
        if(flowAt<=0||Math.Abs(flowAt-s.Tick)>Stopwatch.Frequency*2||apps==null){kind=0;name="";return;}
        if(flowAt<=lastFlow)return;
        lastFlow=flowAt;
        double best=0;string leader="";
        foreach(Flow f in apps){
            if(upload?f.StaleUp:f.StaleDown)continue;
            double v=upload?f.Up:f.Down;
            if(v>best){best=v;leader=f.App;}
        }
        double total=upload?s.Up:s.Down;
        if(best<total*.48||best>total*2.2||Category(leader)==""){kind=0;name="";return;}
        if(!String.Equals(leader,name,StringComparison.OrdinalIgnoreCase)||direction!=kind){name=leader;kind=direction;return;}
        if(upload&&UploadsReady(ups,rx)){
            UpClass=Category(leader);
            Upload=GameQos.AutoCandidate(leader);
        }
        if(download&&downs>=3){
            DownClass=Category(leader);
            Download=DownloadLease.Known(leader);
        }
        if(Upload||Download)Source=leader;
    }
    static bool UploadsReady(int n,bool gap){return n>=(gap?2:3);}
    static string Label(string value,bool en){
        switch(value){
            case "download":return en?"download client":"下载器";
            case "store":return en?"store / launcher":"商店或启动器";
            case "media":return en?"media app":"影音应用";
            case "browser":return en?"browser":"浏览器";
            case "sync":return en?"cloud sync":"云同步";
            default:return en?"unconfirmed":"未确认";
        }
    }
    public string Report(bool en){
        if(FloorSamples<12)return en?"Queue assessment · insufficient quiet samples":"排队延迟 · 空闲基线样本不足";
        var line=String.Format(en?"Load-related delay · upload {0} samples ({1}, peak {2:0.00} Mbps) · download {3} ({4}, peak {5:0.00} Mbps) · mixed {6}":
            "网关稳定时双公网随负载上升 · 上传 {0} 个采样点（{1}，峰值 {2:0.00} Mbps）· 下载 {3} 个（{4}，峰值 {5:0.00} Mbps）· 混合负载 {6} 个",
            UpSeconds,Label(UpClass,en),PeakUp,DownSeconds,Label(DownClass,en),PeakDown,MixedSeconds);
        if(Pulses.Requests>0)line+=String.Format(en?" · repeated upload reviews {0}":" · 间歇上传拥塞复核 {0} 次",Pulses.Requests);
        if(LocalWindows>0)line+=String.Format(en?" · {0} Wi-Fi contention samples with a dominant transfer":" · 已知程序持续占用时三路同时升高 {0} 个采样点",LocalWindows);
        if(UpSeconds+DownSeconds>=6)line+=en?" · Compare router SQM under the same load. Router unchanged.":" · 建议在相同负载下对比路由器的智能队列管理（SQM），Flux 没有更改路由器。";
        return line;
    }
}
sealed partial class PlayLog {
    public long FlowAt;
    public readonly LoadWindow QueueLoad=new LoadWindow();
}
}
