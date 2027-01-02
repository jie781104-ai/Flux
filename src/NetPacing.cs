using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
namespace Flux {
// ETW callbacks are delivered in batches. Only raw event QPC ticks (never callback
// arrival times) are comparable to PresentMon QPC. No addresses or payloads.
sealed class UdpCadence {
    int pid,packets,gaps,fill,index,peak;
    long last,at,from;
    readonly long[] prior=new long[20];
    public void Select(int active,long now){
        if(active==pid)return;
        pid=active;from=now;last=0;fill=index=0;packets=gaps=peak=0;at=0;
    }
    public void Receive(int id,long tick){
        if(pid<=0||id!=pid||tick<from||tick<=last)return;
        long gap=tick-last;
        if(fill==prior.Length&&last-prior[index]<=Stopwatch.Frequency&&gap<=Stopwatch.Frequency*2){
            int us=(int)(gap*1000000L/Stopwatch.Frequency);
            if(us>=50000)gaps++;
            if(us>peak){peak=us;at=tick;}
        }
        if(gap>Stopwatch.Frequency*2)fill=index=0;
        prior[index]=tick;
        index=(index+1)%prior.Length;
        if(fill<prior.Length)fill++;
        packets++;last=tick;
    }
    public string Take(){
        if(packets==0)return "";
        string result="U|"+packets+"|"+gaps+"|"+peak+"|"+at;
        packets=gaps=peak=0;at=0;
        return result;
    }
}
sealed class NetPacing {
    long latest;
    long packets,gaps;
    int worst;
    readonly List<long> episodes=new List<long>();
    public bool Recent(long now){return latest>0&&now>=latest&&now-latest<=Stopwatch.Frequency*3;}
    public void Read(string body,long start,long now){
        string[] f=body.Split('|');int n,k,us;long tick;
        if(f.Length!=4||!int.TryParse(f[0],out n)||!int.TryParse(f[1],out k)||
            !int.TryParse(f[2],out us)||!long.TryParse(f[3],out tick)||n<=0||k<0||k>n||
            us<0||us>2000000||tick>now||us>0&&tick<start||k>0&&us<50000)return;
        packets+=n;gaps+=k;worst=Math.Max(worst,us);
        if(k>0&&tick>latest){latest=tick;if(episodes.Count<18000)episodes.Add(tick);}
    }
    public string Summary(Trace trace,bool en){
        if(packets==0)return en?"No attributable game UDP receives.":"未取得可归属的实战 UDP 收包事件。";
        int covered=0,slow=0,i=0;
        foreach(var tick in episodes){
            int sec=(int)Math.Floor((tick-trace.Origin)/(double)Stopwatch.Frequency);
            while(i<trace.Bins.Count&&trace.Bins[i].Index<sec-1)i++;
            bool any=false;
            for(int j=i;j<trace.Bins.Count&&trace.Bins[j].Index<=sec+1;j++){
                any=true;
                if(trace.Bins[j].Severe>0){slow++;break;}
            }
            if(any)covered++;
        }
        return String.Format(en?"Game UDP receives {0} · gaps ≥50 ms {1} · longest {2} ms · batches with nearby frames {3}, with slow frames {4}. Not packet loss or server RTT.":
            "游戏进程 UDP 收包 {0} 次 · 密集收包后间隔 50 ms 至 2 秒共 {1} 次 · 最长有效间隔 {2} ms · 异常批次中前后约 1 秒有帧 {3} 批，其中有慢帧 {4} 批。含游戏进程其他 UDP，不能当作丢包、服务器延迟或瞬移次数。",
            packets,gaps,worst==0?"—":(worst/1000.0).ToString("0.0"),covered,slow);
    }
}
// Never use a single ICMP miss, a single game pause or low Wi-Fi bars to drive QoS.
// Establish a moving LAN floor and require corroboration from both external nodes.
sealed class WifiEvidence {
    readonly Queue<Sample> window=new Queue<Sample>(32);
    string link="";
    int scene=-1;
    long prev;
    public bool Observe(Sample s,bool allowed,bool gap){
        if(allowed&&s!=null&&s.Game&&s.Scene!=null&&s.Scene.Intermission&&s.Scene.Id==scene&&
            s.Link==link&&s.Wifi&&!s.Tunnel&&s.Signal<0&&s.Signal>=-70&&s.Tick>prev&&s.Tick-prev<=6*Stopwatch.Frequency)
            return false;
        bool valid=allowed&&s!=null&&s.Game&&s.Wifi&&!s.Tunnel&&s.Id!=""&&s.Gateway!=""&&
            s.Target!=""&&s.Signal<0&&s.Signal>=-70&&s.Errors==0&&s.Scene!=null&&s.Scene.Ready;
        if(!valid||s.Link!=link||scene!=s.Scene.Id||s.Tick<=prev||s.Tick-prev>Stopwatch.Frequency*6){
            window.Clear();prev=0;scene=-1;link="";
        }
        if(!valid)return false;
        link=s.Link;scene=s.Scene.Id;prev=s.Tick;
        window.Enqueue(s);if(window.Count>30)window.Dequeue();
        if(window.Count<12||s.Signal< -65||s.Lan<0)return false;
        var a=window.Take(window.Count-5).Where(v=>v.Lan>=0&&v.Net>=0&&v.Alt>=0).ToArray();
        if(a.Length<7)return false;
        var g=LinkWatch.Median(a.Select(v=>v.Lan));
        if(s.Lan<g+10)return false;
        var m=LinkWatch.Median(a.Select(v=>v.Net));
        var b=LinkWatch.Median(a.Select(v=>v.Alt));
        int local=0,dual=0;
        foreach(var v in window.Skip(window.Count-5)){
            if(v.Lan<g+10)continue;
            local++;
            if(v.Net>=m+10&&v.Alt>=b+10)dual++;
        }
        return local>=2&&(dual>=2||gap&&(dual>=1||local>=3));
    }
}
sealed partial class PlayLog {
    public readonly NetPacing Cadence=new NetPacing();
    public readonly WifiEvidence WifiRisk=new WifiEvidence();
}
}