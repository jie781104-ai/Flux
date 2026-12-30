using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
namespace Flux {
// Read only signal strength for the active interface. No scan, network name or BSSID.
static class Radio {
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint v,IntPtr p,out uint version,out IntPtr h);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr h,IntPtr p);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
    [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr h,ref Guid id,int op,IntPtr r,out int size,out IntPtr data,out int kind);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct ConnectArgs{
        public int Mode;
        [MarshalAs(UnmanagedType.LPWStr)] public string Profile;
        public IntPtr Ssid,Bssid;
        public int Type,Flags;
    }
    [DllImport("wlanapi.dll")] static extern uint WlanConnect(IntPtr h,ref Guid id,ref ConnectArgs args,IntPtr reserved);
    // Submit the current saved infrastructure profile without explicitly disconnecting.
    public static bool Rejoin(string name){
        Guid id;IntPtr h=IntPtr.Zero,data=IntPtr.Zero;
        if(!Guid.TryParse(name,out id))return false;
        try{
            int size,kind;uint ver;
            if(WlanOpenHandle(2,IntPtr.Zero,out ver,out h)!=0)return false;
            if(WlanQueryInterface(h,ref id,7,IntPtr.Zero,out size,out data,out kind)!=0||size<520||
                Marshal.ReadInt32(data)!=1||Marshal.ReadInt32(data,4)!=0)return false;
            string profile=Marshal.PtrToStringUni(IntPtr.Add(data,8),256).TrimEnd('\0');
            if(String.IsNullOrEmpty(profile)||Sensors.Running(Sensors.Game))return false;
            var args=new ConnectArgs{Profile=profile,Type=1};
            return WlanConnect(h,ref id,ref args,IntPtr.Zero)==0;
        }catch{return false;}finally{if(data!=IntPtr.Zero)WlanFreeMemory(data);if(h!=IntPtr.Zero)WlanCloseHandle(h,IntPtr.Zero);}
    }
    public static int Strength(string name){
        Guid id;IntPtr h=IntPtr.Zero,data=IntPtr.Zero;
        if(!Guid.TryParse(name,out id))return 0;
        try{
            int size,kind;uint ver;
            if(WlanOpenHandle(2,IntPtr.Zero,out ver,out h)!=0)return 0;
            if(WlanQueryInterface(h,ref id,0x10000102,IntPtr.Zero,out size,out data,out kind)==0&&size==4){
                int v=Marshal.ReadInt32(data);if(v>=-120&&v<0)return v;
            }
        }catch{}finally{if(data!=IntPtr.Zero)WlanFreeMemory(data);if(h!=IntPtr.Zero)WlanCloseHandle(h,IntPtr.Zero);}
        return 0;
    }
}
sealed class LinkWatch {
    public string State="等待探测",Advice="检测到可用网络后自动分析。",Metrics="";
    public bool Pressure,Calm,Warning;
    public double Base=-1,Delay=-1,Jitter=-1;
    public int Spikes,Misses;
    public static double Median(IEnumerable<double> raw){
        var a=raw.Where(x=>x>=0).OrderBy(x=>x).ToArray();
        return a.Length==0?-1:(a[(a.Length-1)/2]+a[a.Length/2])/2;
    }
    static double Baseline(Sample[] a,Func<Sample,double> f){
        var quiet=a.Where(s=>s.Up>=0&&s.Up<.5&&s.Down>=0&&s.Down<2&&s.Net>=0&&s.Alt>=0).ToArray();
        if(quiet.Length>=6)return Median(quiet.Select(f));
        var history=a.Take(Math.Max(0,a.Length-6)).Select(f).Where(v=>v>=0).OrderBy(x=>x).ToArray();
        return history.Length>=6?history[history.Length/4]:-1;
    }
    public LinkWatch(List<Sample> history){
        if(history.Count==0)return;
        var now=history.Last();
        if(now.Id==""){State="本地网络断开";Warning=true;Advice="未找到 IPv4 出口。检查连接，恢复后自动重新建立基线。";return;}
        if(now.Target==""){State="主动探测已关闭";Advice="在系统调优中选择公网节点即可恢复分析。";return;}
        var live=new List<Sample>(Math.Min(90,history.Count));long prev=now.Tick;
        for(int i=history.Count-1;i>=0&&live.Count<90;i--){
            var t=history[i];
            if(t.Id!=now.Id||t.Gateway!=now.Gateway||t.Target!=now.Target||t.Alt< -1||prev-t.Tick>4*Stopwatch.Frequency)break;
            live.Add(t);prev=t.Tick;
        }
        live.Reverse();
        var a=live.ToArray();var tail=a.Skip(Math.Max(0,a.Length-8)).ToArray();
        Base=Baseline(a,t=>t.Net);
        double alt=Baseline(a,t=>t.Alt),local=Baseline(a,t=>t.Lan);
        var recent=new Summary(tail.Select(t=>t.Net));Jitter=recent.Jitter;
        if(Base>=0&&alt>=0){
            var high=tail.Where(t=>t.Net>=Base+20&&t.Alt>=alt+20).ToArray();
            Spikes=high.Length;
            if(recent.Good>=4)Delay=Math.Max(0,recent.P95-Base);
        }
        Misses=tail.Count(t=>t.Net<0&&t.Alt<0);
        bool ready=tail.Count(t=>t.Net>=0&&t.Alt>=0)>=4;
        bool both=ready&&Spikes>=3;
        bool uploading=both&&tail.Count(t=>t.Up>=.6&&t.Net>=Base+20&&t.Alt>=alt+20)>=2;
        bool downloading=both&&tail.Count(t=>t.Down>=5&&t.Net>=Base+20&&t.Alt>=alt+20)>=2;
        var loss=new PacketHealth(a.ToList());
        bool unstable=local>=0&&tail.Count(t=>t.Lan>=local+12)>=2;
        bool weak=now.Wifi&&tail.Count(t=>t.Signal<=-75)>=3;
        bool down=tail.Length>=2&&tail.Reverse().Take(2).All(t=>t.Net<0&&t.Alt<0)&&a.Any(t=>t.Net>=0&&t.Alt>=0);
        bool rough=Jitter>=9&&recent.Good>=5;
        // A gateway spike on the same samples is not enough evidence for WAN upload throttling.
        bool localOverlap=local>=0&&tail.Any(t=>(t.Lan>=local+12||t.Lan<0)&&
            ((t.Net<0&&t.Alt<0)||(t.Net>=Base+20&&t.Alt>=alt+20)));
        // Allow an earlier response to a large upload only when two consecutive
        // independent pairs spike, last-mile latency is stable and the NIC reports no errors.
        bool burst=Base>=0&&alt>=0&&a.Length>=12&&tail.Length==8&&
            tail.Skip(6).All(x=>x.Up>=2&&x.Net>=Base+35&&x.Alt>=alt+35&&x.Lan>=0&&x.Lan<local+8&&x.Errors==0)&&
            now.Tick>tail[6].Tick&&now.Tick-tail[6].Tick<Stopwatch.Frequency*2;
        Pressure=(loss.Pressure||uploading||burst)&&local>=0&&now.Lan>=0&&!localOverlap&&!unstable&&!weak&&!down;
        Calm=Base>=0&&alt>=0&&tail.Length==8&&tail.All(t=>t.Net>=0&&t.Alt>=0)&&Spikes==0&&!unstable&&!rough&&!Pressure;
        Metrics=(now.Wifi?"Wi-Fi "+(now.Signal==0?"信号未提供":now.Signal+" dBm"):"有线或虚拟网络")+"    ·    参考 "+Plot.F(Base)+" ms    ·    P95 超出 "+Plot.F(Delay)+" ms    ·    抖动 "+Plot.F(Jitter,"0.0")+" ms    ·    双节点尖峰 "+Spikes+"/"+tail.Length;
        if(down){State="两条探测同时中断";Advice=now.Lan>=0?"网关仍有响应，请核对外网和游戏内收发丢包。":"检查本地连接。不会在对局中重启网卡或更改路由。";}
        else if(Pressure){State=loss.Pressure?"上传与丢包风险重合":"上传时延迟升高";Advice="仅在极限模式中对持续抢上传的已知下载器加强限制。实际调整见下方执行记录。";}
        else if(unstable||weak){State=weak?"Wi-Fi 信号偏弱":"网关延迟波动";Advice=now.Wifi?"靠近路由器或接网线对比。有线稳定时，优先排查无线干扰。":"检查本地路由负载、网线和接口。";}
        else if(downloading){State="下载时延迟升高";Advice="检查下方下载排行。请在下载器内暂停或限制下载，上传保护无法限制下行。";}
        else if(Misses>0){State="双节点同步缺失";Advice=loss.Message;}
        else if(both){State="外网持续升高";Advice="未发现足够的本机上传相关性。对照同网其他设备负载和游戏区服。";}
        else if(Spikes>0||rough){State=Spikes>0?"短时延迟尖峰":"延迟抖动";Advice="暂不扩大限速。对照游戏内 RTT 抖动和网络缓冲设置。";}
        else if(a.Length>=12&&!ready){State="探测响应不足";Advice="节点可能限制 ICMP，切换主节点复核。";}
        else if(Base<0||alt<0){State="建立参考延迟中";Advice="用本条链路的低负载样本对比，切换网络后重新统计。";return;}
        else {State="未见持续拥塞";Advice="比较最近 8 次探测。单个节点偶发超时不会触发加强限速。";return;}
        Warning=true;
    }
}
}
