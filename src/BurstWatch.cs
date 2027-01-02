using System;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Threading;
namespace Flux {
// Two extra short, paired samples between the 1 Hz observations. No changes
// to the main trend, loss denominator, game packet counters, DNS or routes.
sealed class BurstWatch {
    string path="";
    int scene=-1,serial,busy;
    int complete,incomplete,lanHigh,paired,pressure,streak;
    long evidence,prior,localEvidence,priorLocal,dualLocal,pairedEvidence;
    int localCount;
    public bool LocalRisk(Sample s,bool gap){
        lock(this){
            return s!=null&&s.Scene!=null&&s.Scene.Ready&&s.Scene.Id==scene&&path==s.Link&&
                s.Errors==0&&s.Signal<0&&s.Signal>=-65&&s.Wifi&&!s.Tunnel&&
                s.Tick>=localEvidence&&localEvidence>0&&s.Tick-localEvidence<=Stopwatch.Frequency*3&&
                (gap&&localCount>=2||pairedEvidence==localEvidence);
        }
    }
    double a,b,g;
    int warm,cleanTicks,gameId,skipped,checks,held;
    long lastTick;
    bool inPause;
    internal int Checks{get{return checks;}}
    internal int Held{get{return held;}}
    internal int Warm{get{return warm;}}
    int firm;
    internal bool ShortProbeDue(Sample s){
        // Preserve short-pair coverage under load, but sample at low duty cycle
        // between steady 1 Hz observations. Never synthesize an omitted probe.
        if(warm<15||s.Up>=.6||s.Down>=5||s.Errors>0||s.Lan<0||s.Net<0||s.Alt<0||
            s.Lan>=g+7||s.Net>=a+12||s.Alt>=b+12||streak!=0){cleanTicks=0;return true;}
        if(++cleanTicks<(firm>=30?10:5))return false;
        cleanTicks=0;return true;
    }
    static async Task<double> Echo(string address){
        try{using(var ping=new Ping()){
            var r=await ping.SendPingAsync(IPAddress.Parse(address),225).ConfigureAwait(false);
            if(r.Status==IPStatus.Success)return r.RoundtripTime;
        }}catch{}
        return -1;
    }
    void ForgetSignals(){
        prior=priorLocal=localEvidence=evidence=dualLocal=pairedEvidence=0;
        localCount=streak=0;
    }
    public void Tick(Sample s,bool enabled,bool gap=false){
        enabled=enabled&&!s.Tunnel&&s.Target!=""&&s.Gateway!=""&&s.Id!=""&&s.Scene!=null;
        lock(this){
            bool continuous=enabled&&path==s.Link&&scene==s.Scene.Id&&gameId==s.GameId&&s.Tick>lastTick&&
                s.Tick-lastTick<=6L*Stopwatch.Frequency;
            if(continuous&&s.Scene.Intermission&&!s.Scene.Ready&&s.Errors==0){
                if(!inPause){serial++;held++;inPause=true;ForgetSignals();}
                return;
            }
            enabled=enabled&&s.Scene.Ready;
            if(!enabled||!continuous){
                serial++;path=enabled?s.Link:"";scene=enabled?s.Scene.Id:-1;gameId=enabled?s.GameId:0;
                firm=warm=cleanTicks=0;g=a=b=0;ForgetSignals();
            }
            inPause=false;
            if(!enabled)return;
            lastTick=s.Tick;
            bool clean=s.Errors==0&&s.Lan>=0&&s.Net>=0&&s.Alt>=0&&s.Up>=0&&s.Down>=0&&
                s.Up<.6&&s.Down<5&&s.Lan<g+7&&s.Net<a+12&&s.Alt<b+12;
            if(gap||!clean)firm=0;else if(warm>=15)firm++;
            if(warm>=15&&s.Errors==0&&s.Lan>=g+10&&s.Net>=0&&s.Alt>=0)
                Local(s.Net,s.Alt,s.Tick);
            // No blanket extra traffic on a non-responsive link. The regular
            // per-second probes still run and recover the fast path immediately.
            if(s.Lan<0||s.Net<0||s.Alt<0||s.Errors>0){cleanTicks=0;skipped++;return;}
            if(!gap&&!ShortProbeDue(s)){skipped++;return;}
            if(gap)cleanTicks=0;
            checks++;
        }
#if !QA
        if(Environment.GetEnvironmentVariable("FLUX_TEST_OFFLINE")=="1"||Interlocked.Exchange(ref busy,1)!=0)return;
        int token=serial;
        Task.Run(async ()=>{
            try{
                for(int i=0;i<2;i++){
                    await Task.Delay(285).ConfigureAwait(false);
                    if(Volatile.Read(ref serial)!=token||!YieldGroup.InFront())return;
                    var v=await Task.WhenAll(Echo(s.Gateway),Echo(s.Target),Echo(PacketHealth.Backup(s.Target))).ConfigureAwait(false);
                    lock(this){
                        if(token!=serial)return;
                        Observe(v[0],v[1],v[2],Eligible(s),Stopwatch.GetTimestamp());
                    }
                }
            }catch{}finally{Interlocked.Exchange(ref busy,0);}
        });
#endif
    }
    static bool Eligible(Sample s){
        return s.Up>=1.5&&s.Errors==0&&(!s.Wifi||s.Signal!=0&&s.Signal>-75)&&s.Lan>=0&&s.Net>=0&&s.Alt>=0;
    }
    internal void Observe(double gateway,double first,double second,bool upload,long stamp){
        if(gateway<0||first<0||second<0){incomplete++;evidence=0;streak=0;return;}
        complete++;
        if(warm<15){
            if(!upload){warm++;g+=(gateway-g)/warm;a+=(first-a)/warm;b+=(second-b)/warm;}
            return;
        }
        bool local=gateway>=g+10;
        bool dual=first>=a+28&&second>=b+28;
        if(local){
            lanHigh++;
            Local(first,second,stamp);
        }
        if(dual&&!local)paired++;
        if(local||!upload){streak=0;evidence=0;}
        else if(dual&&gateway<g+6){
            if(stamp-prior>Stopwatch.Frequency)streak=0;
            if(++streak>=3){evidence=stamp;if(streak==3)pressure++;}
            prior=stamp;
        }else {streak=0;evidence=0;}
        if(!upload&&!local&&!dual){
            g+=(gateway-g)/25;a+=(first-a)/25;b+=(second-b)/25;
        }
    }
    void Local(double first,double second,long stamp){
        // A main sample plus a distinct subsecond pair can corroborate a real
        // local stall. A duplicate/late callback cannot manufacture confirmation.
        if(stamp<=priorLocal||priorLocal>0&&stamp-priorLocal<Stopwatch.Frequency/5)return;
        if(stamp-priorLocal>5L*Stopwatch.Frequency){localCount=0;dualLocal=0;}
        priorLocal=stamp;localCount++;
        bool correlated=first>=a+10&&second>=b+10;
        if(localCount>=2&&correlated&&dualLocal>0&&stamp-dualLocal<=5L*Stopwatch.Frequency)
            pairedEvidence=localEvidence=stamp;
        if(localCount>=2)localEvidence=stamp;
        if(correlated)dualLocal=stamp;
    }
    public bool Pressure(Sample current){
        lock(this){
            return path==current.Link&&current.Scene!=null&&current.Scene.Id==scene&&Eligible(current)&&current.Lan<g+6&&evidence>0&&
                Stopwatch.GetTimestamp()-evidence<2*Stopwatch.Frequency;
        }
    }
    public string Report(bool en){
        lock(this){
            if(complete+incomplete==0&&skipped==0)return en?"Short probes · no samples":"短时探测 · 无样本";
            return String.Format(en?"Short probes · {0} complete / {1} incomplete · gateway spikes {2} · dual WAN spikes {3} · upload signals {4} · not game RTT":
                "短时探测 · 完整 {0} / 不完整 {1} · 网关尖峰 {2} · 双公网共同尖峰 {3} · 上传争抢信号 {4} 次。探测值不代表游戏延迟。",complete,incomplete,lanHigh,paired,pressure)+
                String.Format(en?" · skipped {0} cycles · kept baseline across {1} breaks":" · 省去 {0} 轮额外探测，跨回合保留基线 {1} 次",skipped,held);
        }
    }
}
}
