using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
namespace Flux {
// A bounded local classifier. It can request only WLAN media mode. Never feeds QoS,
// scan suppression, reconnect or routing and never equates an RX interval to packet loss.
sealed class AdaptiveRadio {
    static readonly long H=Stopwatch.Frequency;
    struct Window {
        public long End;
        public int Us,Scene,Stream;
    }
    readonly Queue<Window> pending=new Queue<Window>();
    readonly Queue<Window> good=new Queue<Window>();
    readonly List<Sample> history=new List<Sample>(40);
    readonly double[] values=new double[40];
    long latest,previous,lastLocal,triggerUntil,lastEvent;
    int resetEvents;
    int local,scene=-1,pid,stream;
    string link="";
    public int Samples,EligibleSamples,MissRadio,NoFront,NotReady,MissingProbes,Incomplete;
    public int Rx,NoPeer,TxConflict,NoFrames,InterruptSpike,PacketIssue,WindowMismatch,Candidates,LocalCandidates;
    public int Attempts,Verified,Already,Failed,Rechecks,Guarded;
    public string Decision="",LastCause="",LastIssue="";
    public int Reason; // 1 paired gateway, 2 isolated RX, 3 recurring gateway
    int quality,rx=int.MaxValue,tx=int.MaxValue,weakest,channel,switches;
    long qualityAt;
    readonly List<string> detail=new List<string>();
    void Log(long tick,string message){
        if(detail.Count<64)detail.Add(String.Format("+{0:0.0}s {1}",(tick-first)/(double)H,message));
    }
    long first;
    public void DisarmFlow(){
        resetEvents+=pending.Count;
        pending.Clear();good.Clear();latest=lastEvent=0;stream=0;
        if(Reason==2){Reason=0;triggerUntil=0;}
    }
    void Reset(){
        DisarmFlow();history.Clear();Reason=local=0;
        previous=lastLocal=triggerUntil=0;link="";scene=-1;pid=0;
    }
    public void Event(long tick,int us,bool peer,bool txOk,int map,int identity){
        Rx++;
        if(!peer){NoPeer++;return;}
        if(!txOk){TxConflict++;return;}
        if(identity<=0||us<50000||us>500000||tick<=lastEvent){WindowMismatch++;return;}
        if(stream>0&&stream!=identity)DisarmFlow();
        stream=identity;lastEvent=tick;
        if(pending.Count>=32){pending.Dequeue();WindowMismatch++;}
        pending.Enqueue(new Window{End=tick,Us=us,Scene=map,Stream=identity});
    }
    // Use the *same* maximum-core statistic for a recent reference and a candidate.
    // Never infer a specific driver, and never turn missing counters into a zero.
    double Baseline(int kind,long before){
        int n=0;
        for(int j=history.Count-1;j>=0&&n<24;j--){
            var b=history[j];
            if(b.Tick>=before||before-b.Tick>H*32||b.Errors!=0)continue;
            double v=kind==0?b.Dpc:kind==1?b.Interrupt:kind==2?b.Lan:kind==3?b.Net:b.Alt;
            if(v>=0)values[n++]=v;
        }
        if(n<6)return -1;
        Array.Sort(values,0,n);return (values[(n-1)/2]+values[n/2])*.5;
    }
    bool High(Sample b){
        if(b.Dpc<0||b.Interrupt<0||b.Dpc>=20||b.Interrupt>=20)return true;
        if(b.Dpc<5&&b.Interrupt<5)return false;
        double d=Baseline(0,b.Tick-H),i=Baseline(1,b.Tick-H);
        return d<0||i<0||b.Dpc>=Math.Max(5,d+4)||b.Interrupt>=Math.Max(5,i+4);
    }
    static bool Fresh(long at,long tick){return at==0||at>=tick&&at-tick<=H/2;}
    static bool Probes(Sample s){
        return s.Errors==0&&s.Lan>=0&&s.Net>=0&&s.Alt>=0&&
            Fresh(s.LanAt,s.Tick)&&Fresh(s.NetAt,s.Tick)&&Fresh(s.AltAt,s.Tick);
    }
    static string Probe(double ms,long sent,long gap){
        if(ms<0)return "—";
        return sent==0?ms.ToString("0.#"):String.Format("{0:0.#}({1:+0;-0;0})",ms,(sent-gap)*1000.0/H);
    }
    void Explain(Window item,Sample at,string reason){
        if(detail.Count>=64)return;
        string detailText=String.Format("RX {0:0.0} ms · 发包持续 · {1}",item.Us/1e3,reason);
        if(at!=null){
            detailText+=String.Format(" · 网关/双公网 {0}/{1}/{2} · 信号 {3} dBm · DPC/中断 {4}/{5}%",
                Probe(at.Lan,at.LanAt,item.End),Probe(at.Net,at.NetAt,item.End),Probe(at.Alt,at.AltAt,item.End),
                at.Signal,at.Dpc<0?"—":at.Dpc.ToString("0.0"),at.Interrupt<0?"—":at.Interrupt.ToString("0.0"));
            double d=Baseline(0,at.Tick-H),irq=Baseline(1,at.Tick-H);
            if(d>=0&&irq>=0)detailText+=String.Format(" · 近期中位 {0:0.0}/{1:0.0}%",d,irq);
        }
        Log(item.End,detailText);
    }
    void InspectRx(Sample s,Trace trace){
        while(pending.Count>0){
            var item=pending.Peek();
            if(item.End>s.Tick)break;
            if(item.End<s.Scene.From||item.Scene!=s.Scene.Id||item.Stream!=stream||s.Tick-item.End>H*5){
                pending.Dequeue();WindowMismatch++;continue;
            }
            long a=item.End-(long)(item.Us*(H/1e6))-H/40,b=item.End+H/40;
            if(trace.Last<b&&s.Tick-item.End<4*H)break; // give PresentMon a chance to deliver
            pending.Dequeue();
            Sample at=null;
            for(int j=history.Count-1;j>=0&&history[j].Tick>=item.End;j--)at=history[j];
            if(at!=null&&(at.Tick-item.End>3*H/2||at.Scene.Id!=item.Scene||at.Link!=s.Link))at=null;
            if(!trace.Covered(a,b)){NoFrames++;Explain(item,at,"帧缺口或同期慢帧");continue;}
            if(at==null||!Probes(at)||at.Signal< -65){
                PacketIssue++;Explain(item,at,"链路或探测证据不足");continue;
            }
            if(High(at)){InterruptSpike++;Explain(item,at,"中断相对上升或读数缺失");continue;}
            if(latest!=0&&item.End-latest<2*H){WindowMismatch++;continue;}
            good.Enqueue(item);latest=item.End;Candidates++;
            Explain(item,at,"帧覆盖完整 · 符合无线试用条件");
        }
        while(good.Count>0&&s.Tick-good.Peek().End>45*H)good.Dequeue();
    }
    void ReadQuality(Sample s){
        var q=s.Quality;if(q==null||q.At==qualityAt)return;
        qualityAt=q.At;quality++;
        if(q.RxKbps>0)rx=Math.Min(rx,q.RxKbps);if(q.TxKbps>0)tx=Math.Min(tx,q.TxKbps);
        if(q.Signal<0)weakest=Math.Min(weakest,q.Signal);
        if(q.Frequency>0){if(channel!=0&&channel!=q.Frequency)switches++;channel=q.Frequency;}
    }
    public bool Evaluate(Sample s,bool allowed,bool paired,Trace trace,bool incomplete,bool active,string denied){
        if(first==0)first=s.Tick;
        LastIssue="";
        if(s.Game&&s.Scene!=null&&!s.Scene.Practice&&s.Scene.Ready){Samples++;ReadQuality(s);}
        if(!allowed||!RadioLease.Eligible(s)||s.GameId<=0){
            if(s.Game&&s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice){if(!allowed)NoFront++;else MissRadio++;}
            Decision=!allowed?denied:"无线、信号或路由条件未满足";
            if(s.Game&&s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice)LastBlock=Decision;
            Reset();return false;
        }
        bool same=previous!=0&&scene==s.Scene.Id&&pid==s.GameId&&link==s.Link&&s.Tick>previous&&s.Tick-previous<=6*H;
        if(same&&s.Scene.Intermission&&!s.Scene.Ready){
            DisarmFlow();Reason=local=0;triggerUntil=lastLocal=0;
            Decision=active?"同局间歇，保持保护":"等待继续";return false;
        }
        if(!s.Scene.Ready){Reset();Decision="尚未进入实战";return false;}
        if(!same)Reset();
        previous=s.Tick;scene=s.Scene.Id;pid=s.GameId;link=s.Link;
        if(history.Count==40)history.RemoveAt(0);history.Add(s);
        if(incomplete){Incomplete++;DisarmFlow();}
        if(s.Signal< -65||s.Errors!=0){NotReady++;Decision="信号偏弱或网卡计数异常";LastBlock=Decision;DisarmFlow();local=0;Reason=0;triggerUntil=0;return false;}
        EligibleSamples++;
        if(!incomplete)InspectRx(s,trace);
        if(active){Guarded++;Decision="媒体流保护已读回";return false;}
        if(!Probes(s)){MissingProbes++;Decision="探测不完整";LastBlock=Decision;return false;}
        if(Reason!=0&&s.Tick<=triggerUntil){LastBlock="已识别候选，等待信号稳定或驱动冷却结束";return true;}
        Reason=0;
        // Sparse paired bursts may be wider than the original five-second LAN window.
        double floor=Baseline(2,s.Tick-2*H);
        if(floor>=0&&s.Lan>=floor+10&&s.Tick-lastLocal>=2*H){
            double n=Baseline(3,s.Tick-2*H),m=Baseline(4,s.Tick-2*H);
            if(n>=0&&m>=0&&s.Net>=n+8&&s.Alt>=m+8&&!High(s)){
                local=lastLocal>0&&s.Tick-lastLocal<=24*H?local+1:1;
                lastLocal=s.Tick;LocalCandidates++;
            }
        }
        if(paired){Reason=1;Decision="网关反复抖动，其他探测或收包同步变化";}
        else if(local>=2&&s.Tick==lastLocal){Reason=3;Decision="间歇性网关与双公网抖动重复出现";}
        else if(!incomplete&&good.Count>=2&&s.Tick-latest<=5*H&&s.Tick-latest>=0){
            bool longGap=false;foreach(var ev in good)if(ev.Us>=80000)longGap=true;
            if((longGap||good.Count>=3)&&good.Peek().Stream==stream){
                Reason=2;Decision="同一主流量反复停收，发包持续且未见同期慢帧";
            }
        }
        if(Reason==0){Decision=incomplete?"流量记录中断，仅保留网关判断":"等待重复收包停顿或本地波动";LastBlock=Decision;return false;}
        LastBlock="已识别候选，等待信号稳定或驱动冷却结束";LastCause=Decision;triggerUntil=s.Tick+3*H;Log(s.Tick,"请求 · "+Decision);return true;
    }
    string LastBlock="";
    public void Result(RadioLease lease){
        if(lease.MediaChecked){
            Attempts++;
            if(lease.MediaActive)Verified++;
            else if(lease.Existing)Already++;
            else Failed++;
            LastIssue=lease.MediaActive?"已读回开启":lease.Existing?"原已开启":"驱动未确认";
            Decision=LastIssue;
        }
        if(lease.LostReadback)Rechecks++;
    }
    public string Report(bool en,bool full=false){
        var b=new StringBuilder();
        b.AppendFormat(en?"Adaptive Wi-Fi · eligible {0}/{1} · blocked {2} · link/signal {3} · incomplete probes {4} · checks {5} · verified {6} · already enabled {7} · unconfirmed {8} · changed on recheck {9}":
            "自适应无线 · 可评估 {0}/{1} 次 · 非前台或策略限制 {2} · 链路或信号不符 {3} · 探测缺失 {4} · 驱动核对 {5} 次 · 本次开启并读回 {6} 次 · 原已开启 {7} 次 · 未确认 {8} 次 · 复核变化 {9} 次",
            EligibleSamples,Samples,NoFront,MissRadio+NotReady,MissingProbes,Attempts,Verified,Already,Failed,Rechecks);
        b.AppendFormat(en?"\nRX gaps {0} · no reverse activity {1} · TX overlap {2} · stale/merged {3} · capture overlap or slow frame {4} · probes unavailable {5} · ISR/DPC spike or missing {6} · qualified {7} · local bursts {8}":
            "\n收包长间隔 {0} · 缺少反向活动 {1} · 发包也有缺口 {2} · 过期或合并 {3} · 帧数据缺口或同期慢帧 {4} · 探测不足 {5} · 中断升高或未知 {6} · 独立候选 {7} · 网关与公网同步波动 {8}",
            Rx,NoPeer,TxConflict,WindowMismatch,NoFrames,PacketIssue,InterruptSpike,Candidates,LocalCandidates);
        b.AppendFormat(en?"\nReset before check {0} · pending {1} · incomplete capture samples {2}":
            "\n条件变化已丢弃 {0} · 尚待帧对齐 {1} · 采集不完整样本 {2}",resetEvents,pending.Count,Incomplete);
        if(!en)b.Append("\n").Append(Attempts==0?"本局未向驱动申请 · "+(LastBlock==""?"缺少完整的前台条件":LastBlock):"触发依据 · "+LastCause);
        if(quality>0)b.AppendFormat(en?"\nWLAN samples {0} · min RX/TX link {1}/{2} Mbps · weakest RSSI {3} dBm · channel changes {4}":
            "\n链路取样 {0} 次 · 最低协商速率 收/发 {1}/{2} Mbps · 最弱信号 {3} dBm · 频点变化 {4} 次。协商速率不等于实际带宽。",
            quality,rx==int.MaxValue?"—":(rx/1000.0).ToString("0.#"),tx==int.MaxValue?"—":(tx/1000.0).ToString("0.#"),weakest==0?"—":weakest.ToString(),switches);
        if(full&&!en&&detail.Count>0)b.Append("\n判定摘录（相对本次监测开始，最多 64 条）\n网关和公网列为往返毫秒，括号为探测发出相对停顿结束的毫秒偏移。探测与游戏收包时刻不完全重合。\n").Append(String.Join("\n",detail));
        return b.ToString();
    }
}
}
