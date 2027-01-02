using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
namespace Flux {
sealed class FlowReport {
    sealed class Gap { public long Tick;public int Us;public bool Peer; }
    sealed class Batch {
        internal int Count,Peak;
        internal long Sum;
        internal readonly List<KeyValuePair<int,int>> Bins=new List<KeyValuePair<int,int>>(20);
        internal readonly List<Gap> Events=new List<Gap>();
        public static Batch Parse(string wire,long from,long to){
            var split=wire.Split(';');if(split.Length!=2)return null;
            string[] a=split[0].Split(',');var b=new Batch();
            if(a.Length<3||a.Length>2003||!int.TryParse(a[0],out b.Count)||b.Count<0||b.Count>250000||
                !long.TryParse(a[1],out b.Sum)||b.Sum<0||b.Sum>30000000||
                !int.TryParse(a[2],out b.Peak)||b.Peak<0||b.Peak>2000000)return null;
            int count=0,highest=0,full=0,possible=0,previous=-1;long ceiling=0;
            for(int k=3;k<a.Length;k++){
                var f=a[k].Split(':');int i,n;
                if(f.Length!=2||!int.TryParse(f[0],out i)||i<1||i>2000||!int.TryParse(f[1],out n)||n<1||n>b.Count)return null;
                count+=n;highest=Math.Max(i,highest);ceiling+=(long)i*n*1000;
                if(i>50)full+=n;if(i>=50)possible+=n;
                b.Bins.Add(new KeyValuePair<int,int>(i,n));
            }
            if(count!=b.Count||highest!=(b.Peak+999)/1000||b.Sum<b.Peak||b.Sum>ceiling||b.Sum<ceiling-count*999L)return null;
            if(split[1]!="")foreach(var item in split[1].Split(',')){
                var f=item.Split(':');long t;int v,peer;
                if(f.Length!=3||!long.TryParse(f[0],out t)||t<from||t>to||
                    !int.TryParse(f[1],out v)||v<50000||v>b.Peak||
                    !int.TryParse(f[2],out peer)||peer<0||peer>1||
                    previous>=0&&b.Events[previous].Tick>=t)return null;
                b.Events.Add(new Gap{Tick=t,Us=v,Peer=peer==1});previous++;
            }
            return b.Events.Count>=full&&b.Events.Count<=possible&&(b.Peak<50000||b.Events.Count>0)?b:null;
        }
    }
    sealed class Distribution {
        readonly long[] bins=new long[2001];
        public long Count,Duration,Long,VeryLong,WithPeer;
        public int Peak;
        public readonly List<Gap> Gaps=new List<Gap>();
        public void Add(Batch b){
            Count+=b.Count;Duration+=b.Sum;Peak=Math.Max(Peak,b.Peak);
            foreach(var p in b.Bins)bins[p.Key]+=p.Value;
            foreach(var ev in b.Events){
                Long++;if(ev.Us>=100000)VeryLong++;if(ev.Peer)WithPeer++;
                if(Gaps.Count<16000)Gaps.Add(ev);
            }
        }
        public string Percentile(int divisor){
            if(Count<divisor)return "—";
            long n=Count-Count/divisor;
            for(int i=1;i<bins.Length;i++){n-=bins[i];if(n<=0)return i.ToString();}
            return "—";
        }
        string Rate(long value){return Duration<10000000?"—":(value*60000000.0/Duration).ToString("0.00");}
        public string Row(string name,bool en){
            if(Count==0)return name+(en?" · insufficient data":" · 样本不足");
            return String.Format(en?"{0} · {1:N0} intervals / {2:0.0} s · P99/P99.9 ≤ {3}/{4} ms · peak {5:0.0} ms · ≥50/100 ms {6}/{7} ({8}/{9} per min) · opposite active {10}":
                "{0} · {1:N0} 段 / {2:0.0} 秒 · P99/P99.9 上界 {3}/{4} ms · 最长 {5:0.0} ms · ≥50/100 ms 共 {6}/{7} 次（每分钟 {8}/{9} 次）· 期间反向有流量 {10} 次",
                name,Count,Duration/1e6,Percentile(100),Percentile(1000),Peak/1e3,Long,VeryLong,Rate(Long),Rate(VeryLong),WithPeer);
        }
    }
    class Segment {
        public readonly Distribution Rx=new Distribution(),Tx=new Distribution();
    }
    readonly Dictionary<int,Segment> maps=new Dictionary<int,Segment>();
    long recent,last,txBreak;
    public readonly AdaptiveRadio Media=new AdaptiveRadio();
    int lastStream;
    readonly Queue<long> rxOnly=new Queue<long>();
    public void Disarm(){rxOnly.Clear();recent=txBreak=0;lastStream=0;Media.DisarmFlow();}
    // Three distinct RX-only stalls in 20 seconds with ongoing sends, live
    // foreground frames and no overlapping slow frames or high ISR/DPC sample.
    // Only authorizes the reversible Wi-Fi media hint. Never throttle by this.
    public bool IsolatedRx(Sample s,Trace trace,List<Sample> observations){
        long h=Stopwatch.Frequency;
        while(rxOnly.Count>0&&s.Tick-rxOnly.Peek()>20*h)rxOnly.Dequeue();
        if(Incomplete||s.Scene==null||!s.Scene.Ready||s.Scene.Practice||s.Errors!=0||
            !RadioLease.Eligible(s)||s.Signal< -65||s.Lan<0||s.Net<0||s.Alt<0||
            trace.Origin<=0||txBreak>0&&s.Tick-txBreak<4*h||rxOnly.Count<3)return false;
        int valid=0;long latest=0;
        foreach(long end in rxOnly){
            if(s.Tick<end||end<s.Scene.From||trace.Last<end)continue;
            int sec=(int)((end-trace.Origin)/h);bool frames=false,blocked=false;
            for(int i=trace.Bins.Count-1;i>=0;i--){
                var b=trace.Bins[i];if(b.Index<sec-1)break;if(b.Index>sec+1)continue;
                if(b.Index==sec&&b.Frames>=15)frames=true;
                if(b.Severe>0)blocked=true;
            }
            if(!frames||blocked)continue;
            bool clean=false;
            for(int i=observations.Count-1;i>=0;i--){
                var sample=observations[i];
                if(sample.Tick<end)break;
                if(sample.Tick-end>h*3/2)continue;
                clean=sample.Scene!=null&&sample.Scene.Ready&&sample.Scene.Id==s.Scene.Id&&s.Link==sample.Link&&
                    sample.Dpc>=0&&sample.Dpc<5&&sample.Interrupt>=0&&sample.Interrupt<5&&sample.Errors==0;
            }
            if(clean){valid++;latest=end;}
        }
        return valid>=3&&s.Tick-latest<=4*h;
    }
    sealed class Interval {
        public long First,Last,Us;
        public int Count,Gaps,Big,Stream,Map;
        public bool Match(Interval b){return Stream==b.Stream&&Map==b.Map;}
    }
    readonly List<Interval> windows=new List<Interval>();
    public string Comparison(List<PlayLog.Change> changes,List<Sample> observations,bool en){
        if(Incomplete||changes.Count==0||windows.Count==0)return "";
        long h=Stopwatch.Frequency;
        foreach(var c in changes.AsEnumerable().Reverse()){
            if(c.Kind!="wifi"&&c.Kind!="download"&&c.Kind!="upload")continue;
            if(changes.Any(d=>d!=c&&Math.Abs(d.Tick-c.Tick)<=25*h))continue;
            var relevant=observations.Where(v=>Math.Abs(v.Tick-c.Tick)<=25*h).ToList();
            if(relevant.Count<28||relevant.Any(v=>v.Scene==null||!v.Scene.Ready||v.Scene.Id!=c.Scene||v.Link!=relevant[0].Link||v.Tunnel||v.Errors!=0))continue;
            var local=windows.Where(v=>v.Map==c.Scene&&v.First>=c.Tick-25*h&&v.Last<=c.Tick+25*h).ToList();
            if(local.Count==0||local[0].Stream<=0||local.Any(v=>!local[0].Match(v)))continue;
            var a=local.Where(v=>v.Last<=c.Tick-2*h).ToList();
            var b=local.Where(v=>v.First>=c.Tick+2*h).ToList();
            double before=a.Sum(x=>x.Us)/1000000.0,after=b.Sum(x=>x.Us)/1000000.0;
            if(before<14||after<14)continue;
            double ratio=(a.Sum(x=>x.Count)/before)/(b.Sum(x=>x.Count)/after);
            if(ratio<.8||ratio>1.25)continue;
            string name=c.Kind=="wifi"?"Wi-Fi":c.Kind=="download"?(en?"Download":"下载"):(en?"Upload":"上传");
            return String.Format(en?"{0} · same flow before / after {1:0.0}/{2:0.0} s · RX gaps ≥50 ms/min {3:0.00} → {4:0.00} · ≥100 ms/min {5:0.00} → {6:0.00}. Observational only.":
                "{0} · 同一主流量调整前后各覆盖 {1:0.0}/{2:0.0} 秒 · 每分钟收包间隔 ≥50 ms {3:0.00} → {4:0.00} 次 · ≥100 ms {5:0.00} → {6:0.00} 次。仅为同期对照，不能归因为加速收益。",
                name,before,after,a.Sum(v=>v.Gaps)*60/before,b.Sum(v=>v.Gaps)*60/after,a.Sum(v=>v.Big)*60/before,b.Sum(v=>v.Big)*60/after);
        }
        return changes.Any(c=>c.Kind=="wifi"||c.Kind=="download"||c.Kind=="upload")?
            (en?"Insufficient comparable coverage for a before/after timing result.":"保护前后缺少同一主流量的可比窗口，不计算改善幅度。"):"";
    }
    public bool Incomplete;
    public long Received,Sent,DownGaps,UpGaps;
    public void ResetEvidence(){Disarm();last=0;}
    public bool RxEvidence(long tick){return !Incomplete&&recent>0&&tick>=recent&&tick-recent<=3*Stopwatch.Frequency;}
    public bool Read(string raw,long from,long now,int map){
        if(raw==null||map<0||raw.Length>32768)return false;
        string[] f=raw.Split('|');long a,z;
        int stream=0;
        if(f.Length==5&&(!int.TryParse(f[4],out stream)||stream<=0))return false;
        if((f.Length!=4&&f.Length!=5)||!long.TryParse(f[0],out a)||!long.TryParse(f[1],out z)||z<a||a<from||a<=last||
           z>now||now-z>Stopwatch.Frequency*5||z-a>Stopwatch.Frequency*15)return false;
        var rx=Batch.Parse(f[2],a,z);var tx=Batch.Parse(f[3],a,z);
        if(rx==null||tx==null){Incomplete=true;return false;}
        last=z;
        Segment s;
        if(!maps.TryGetValue(map,out s))maps.Add(map,s=new Segment());
        s.Rx.Add(rx);s.Tx.Add(tx);
        if(windows.Count<30000&&rx.Sum>0)windows.Add(new Interval{First=a,Last=z,Us=rx.Sum,Count=rx.Count,
            Gaps=rx.Events.Count,Big=rx.Events.Count(x=>x.Us>=100000),Stream=stream,Map=map});
        if(lastStream!=0&&stream!=lastStream)Disarm();
        if(tx.Events.Count>0){Disarm();txBreak=tx.Events[tx.Events.Count-1].Tick;}
        lastStream=stream;
        if(rx.Events.Count!=0&&!Incomplete)foreach(var g in rx.Events)
            Media.Event(g.Tick,g.Us,g.Peer,tx.Count>=10&&tx.Peak<50000&&tx.Events.Count==0&&g.Tick-txBreak>=Stopwatch.Frequency,map,stream);
        if(tx.Events.Count==0&&tx.Count>=10&&tx.Peak<50000)foreach(var g in rx.Events){
            if(!g.Peer||g.Tick-txBreak<Stopwatch.Frequency)continue;
            if(recent==0||g.Tick-recent>=Stopwatch.Frequency){
                rxOnly.Enqueue(g.Tick);if(rxOnly.Count>20)rxOnly.Dequeue();
            }
            recent=g.Tick;
        }
        Received+=rx.Count;Sent+=tx.Count;DownGaps+=rx.Events.Count;UpGaps+=tx.Events.Count;
        return true;
    }
    public string Live(bool en){
        if(Incomplete)return en?"Trace incomplete · timing triggers disabled":"事件记录有缺口 · 停用间隔触发";
        if(Sent==0||Received==0)return en?"Waiting for a dominant bidirectional UDP flow":"等待稳定的双向主流量";
        return String.Format(en?"Main UDP · ≥50 ms gaps · RX {0} / TX {1}":"主要 UDP · ≥50 ms 间隔 · 收 {0} / 发 {1}",DownGaps,UpGaps);
    }
    public string Report(Trace trace,bool en,List<Sample> samples=null){
        if(maps.Count==0)return Live(en);
        var b=new StringBuilder();
        if(Incomplete)b.AppendLine(Live(en));
        foreach(var pair in maps){
            var rx=pair.Value.Rx;var tx=pair.Value.Tx;
            b.AppendLine((en?"Map ":"地图段 ")+pair.Key+(en?" · dominant bidirectional UDP (inferred)":" · 推定双向主要 UDP"));
            b.AppendLine(rx.Row(en?"Receive":"收包",en));b.AppendLine(tx.Row(en?"Send":"发包",en));
            int slow=0,covered=0,idx=0,j=0,irq=0,known=0,quiet=0;
            foreach(var g in rx.Gaps){
                int sec=(int)Math.Floor((g.Tick-trace.Origin)/(double)Stopwatch.Frequency);
                while(idx<trace.Bins.Count&&trace.Bins[idx].Index<sec-1)idx++;
                bool any=false;
                for(int k=idx;k<trace.Bins.Count&&trace.Bins[k].Index<=sec+1;k++){
                    any=true;if(trace.Bins[k].Severe>0){slow++;break;}
                }
                if(any)covered++;
                if(samples==null)continue;
                while(j<samples.Count&&samples[j].Tick<g.Tick)j++;
                if(j>=samples.Count)continue;
                var s=samples[j];
                if(s.Tick-g.Tick>Stopwatch.Frequency*3/2||s.Scene==null||!s.Scene.Ready||s.Scene.Id!=pair.Key)continue;
                if(s.Dpc>=0&&s.Interrupt>=0){known++;if(s.Dpc>=5||s.Interrupt>=5)irq++;}
                if(s.Net>=0&&s.Alt>=0&&s.Lan>=0&&s.Errors==0&&g.Peer)quiet++;
            }
            b.AppendLine(String.Format(en?"Nearby frames (±1 s buckets) {0}, slow frames {1} · DPC/interrupt ≥5% on a core {2}/{3} · RX gaps with continuing TX and all probes responding {4}":
                "收包长间隔附近有前台帧 {0} 次，其中伴随慢帧 {1} 次（前后约 1 秒）· 单核 DPC 或中断占用 ≥5% 同期 {2}/{3} 次 · 发包仍在继续且三个探测均有回复 {4} 次",covered,slow,irq,known,quiet));
        }
        b.Append(en?"Interval percentiles use 1 ms buckets. Timing gaps are not packet loss, teleport counts, or proof of cause.":"按 1 ms 分桶。收发间隔不等于丢包或瞬移次数。同期慢帧、中断占用只表示时间重合。");
        return b.ToString();
    }
}
sealed partial class PlayLog {public readonly FlowReport GamePath=new FlowReport();}
}
