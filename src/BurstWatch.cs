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
    long evidence,prior;
    double a,b,g;
    int warm;
    static async Task<double> Echo(string address){
        try{using(var ping=new Ping()){
            var r=await ping.SendPingAsync(IPAddress.Parse(address),225).ConfigureAwait(false);
            if(r.Status==IPStatus.Success)return r.RoundtripTime;
        }}catch{}
        return -1;
    }
    public void Tick(Sample s,bool enabled){
        enabled=enabled&&s.Target!=""&&s.Gateway!=""&&s.Id!=""&&s.Scene!=null&&s.Scene.Ready;
        lock(this){
            if(!enabled||s.Link!=path||scene!=s.Scene.Id){
                serial++;path=enabled?s.Link:"";scene=enabled?s.Scene.Id:-1;
                streak=warm=0;evidence=prior=0;
            }
            if(!enabled)return;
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
        if(local)lanHigh++;
        if(dual&&!local)paired++;
        if(local||!upload){streak=0;evidence=0;}
        else if(dual&&gateway<g+6){
            if(stamp-prior>Stopwatch.Frequency)streak=0;
            if(++streak>=3){evidence=stamp;if(streak==3)pressure++;}
            prior=stamp;
        }else streak=0;
        if(!upload&&!local&&!dual){
            g+=(gateway-g)/25;a+=(first-a)/25;b+=(second-b)/25;
        }
    }
    public bool Pressure(Sample current){
        lock(this){
            return path==current.Link&&Eligible(current)&&current.Lan<g+6&&evidence>0&&
                Stopwatch.GetTimestamp()-evidence<2*Stopwatch.Frequency;
        }
    }
    public string Report(bool en){
        lock(this){
            if(complete+incomplete==0)return en?"Short probes · no samples":"短时探测 · 无样本";
            return String.Format(en?"Short probes · {0} complete / {1} incomplete · gateway spikes {2} · dual WAN spikes {3} · upload signals {4} · not game RTT":
                "短时探测 · 完整 {0} / 不完整 {1} · 网关尖峰 {2} · 双公网共同尖峰 {3} · 上传争抢信号 {4} 次。探测值不代表游戏延迟。",complete,incomplete,lanHigh,paired,pressure);
        }
    }
}
}
