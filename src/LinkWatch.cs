using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
namespace Flux {
// Read only signal strength for the active interface. No scan, network name or BSSID.
static partial class Radio {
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
    public bool Pressure,Calm,Warning,QueueRisk;
    // Passive bufferbloat evidence. Use a quiet 90th-percentile envelope rather
    // than a throughput test. Do not send any extra traffic to estimate capacity.
    static bool Queueing(List<Sample> data,int from,double local){
        int n=data.Count;
        if(n-from<16||local<0||data[n-1].Tunnel)return false;
        for(int i=n-4;i<n;i++){
            var x=data[i];
            if(x.Up<1||x.Down<0||x.Down>=5||x.Lan<0||x.Lan>=local+6||x.Errors!=0||
               x.Net<0||x.Alt<0||x.Wifi&&(x.Signal>=0||x.Signal< -70)||
               x.Tick<=data[i-1].Tick||x.Tick-data[i-1].Tick>Stopwatch.Frequency*3/2)return false;
        }
        double[] one=scratchOne,two=scratchTwo;int count=0;
        for(int i=from;i<n-4;i++){
            var x=data[i];
            if(x.Up<0||x.Up>=.4||x.Down<0||x.Down>=2||x.Net<0||x.Alt<0||x.Lan<0||x.Lan>=local+6||x.Errors!=0||x.Tunnel)continue;
            one[count]=x.Net;two[count++]=x.Alt;
        }
        if(count<12)return false;
        Array.Sort(one,0,count);Array.Sort(two,0,count);
        int p=(int)Math.Ceiling(.9*count)-1;
        for(int i=n-4;i<n;i++)if(data[i].Net<one[p]+12||data[i].Alt<two[p]+12)return false;
        return true;
    }
    public double Base=-1,Delay=-1,Jitter=-1;
    public int Spikes,Misses;
    public static double Median(IEnumerable<double> raw){
        var a=raw.Where(x=>x>=0).OrderBy(x=>x).ToArray();
        return a.Length==0?-1:(a[(a.Length-1)/2]+a[a.Length/2])/2;
    }
    // Per-worker numeric scratch. Retains no Sample or user data. Short foreground
    // slices must never be joined to the previous map even on the same network.
    [ThreadStatic]static double[] scratchOne,scratchTwo;
    static double Baseline(List<Sample> a,int from,Func<Sample,double> f){
        var value=scratchOne;int n=0,quiet=0;
        for(int i=from;i<a.Count;i++){
            var s=a[i];
            if(s.Up<0||s.Up>=.5||s.Down<0||s.Down>=2||s.Net<0||s.Alt<0)continue;
            quiet++;double v=f(s);if(v>=0)value[n++]=v;
        }
        if(quiet>=6){
            if(n<6)return -1;
            Array.Sort(value,0,n);
            return (value[(n-1)/2]+value[n/2])*.5;
        }
        n=0;
        for(int i=from;i<a.Count-6;i++){double v=f(a[i]);if(v>=0)value[n++]=v;}
        if(n<6)return -1;
        Array.Sort(value,0,n);return value[n/4];
    }
    public LinkWatch(List<Sample> history,int scene=-1,bool lightweight=false){
        int end=history.Count;
        if(end==0)return;
        var now=history[end-1];
        if(now.Id==""){State="本地网络断开";Warning=true;Advice="未找到 IPv4 出口。检查连接，恢复后自动重新建立基线。";return;}
        if(now.Target==""){State="主动探测已关闭";Advice="在系统调优中选择公网节点即可恢复分析。";return;}
        if(scratchOne==null){scratchOne=new double[90];scratchTwo=new double[90];}
        int from=end;long prev=now.Tick;
        while(from>0&&end-from<90){
            var t=history[from-1];
            if(t.Id!=now.Id||t.Gateway!=now.Gateway||t.Target!=now.Target||t.Alt< -1||prev-t.Tick>4*Stopwatch.Frequency||
                scene>=0&&(t.Scene==null||!t.Scene.Ready||t.Scene.Id!=scene))break;
            from--;prev=t.Tick;
        }
        if(from==end)return;
        Base=Baseline(history,from,t=>t.Net);
        double alt=Baseline(history,from,t=>t.Alt),local=Baseline(history,from,t=>t.Lan);
        int tail=Math.Max(from,end-8),n=end-tail,ok=0,valid=0,diffs=0,up=0,dl=0,unstableN=0,weakN=0;
        double prior=-1,delta=0,peak=-1;
        bool localOverlap=false,burst=Base>=0&&alt>=0&&end-from>=12;
        for(int i=tail;i<end;i++){
            var t=history[i];
            if(t.Net>=0){if(prior>=0){diffs++;delta+=Math.Abs(t.Net-prior);}valid++;peak=Math.Max(peak,t.Net);}
            prior=t.Net;
            bool high=t.Net>=Base+20&&t.Alt>=alt+20;
            if(Base>=0&&alt>=0&&high){Spikes++;if(t.Up>=.6)up++;if(t.Down>=5)dl++;}
            if(t.Net<0&&t.Alt<0)Misses++;
            if(t.Net>=0&&t.Alt>=0)ok++;
            if(t.Lan>=local+12)unstableN++;
            if(t.Signal<=-75)weakN++;
            if(local>=0&&(t.Lan>=local+12||t.Lan<0)&&((t.Net<0&&t.Alt<0)||high))localOverlap=true;
            if(i>=end-2&&!(t.Up>=2&&t.Net>=Base+35&&t.Alt>=alt+35&&t.Lan>=0&&t.Lan<local+8&&t.Errors==0))burst=false;
        }
        // For at most 8 values the nearest-rank P95 equals the observed maximum.
        if(diffs>0)Jitter=delta/diffs;
        if(Base>=0&&alt>=0&&valid>=4)Delay=Math.Max(0,peak-Base);
        bool ready=ok>=4,both=ready&&Spikes>=3,uploading=both&&up>=2,downloading=both&&dl>=2;
        bool missing=Misses>0;
        for(int i=Math.Max(from,end-12);!missing&&i<end-8;i++)missing=history[i].Net<0&&history[i].Alt<0;
        var loss=missing?new PacketHealth(history.GetRange(from,end-from)):null;
        bool unstable=local>=0&&unstableN>=2,weak=now.Wifi&&weakN>=3;
        bool down=Misses>=2&&now.Net<0&&now.Alt<0&&history[end-2].Net<0&&history[end-2].Alt<0;
        if(down){down=false;for(int i=from;i<end;i++)if(history[i].Net>=0&&history[i].Alt>=0){down=true;break;}}
        bool rough=Jitter>=9&&valid>=5;
        burst=burst&&now.Tick>history[end-2].Tick&&now.Tick-history[end-2].Tick<Stopwatch.Frequency*2;
        QueueRisk=Queueing(history,from,local);
        Pressure=(loss!=null&&loss.Pressure||uploading||burst||QueueRisk)&&local>=0&&now.Lan>=0&&now.Lan<local+10&&now.Errors<=0&&
            !now.Tunnel&&now.Up>=.6&&!localOverlap&&!unstable&&!weak&&!down;
        Calm=Base>=0&&alt>=0&&n==8&&ok==8&&Spikes==0&&!unstable&&!rough&&!Pressure;
        if(!lightweight||!Calm||weak)Metrics=(now.Wifi?"Wi-Fi "+(now.Signal==0?"信号未提供":now.Signal+" dBm"):"有线或虚拟网络")+"    ·    参考 "+Plot.F(Base)+" ms    ·    P95 超出 "+Plot.F(Delay)+" ms    ·    抖动 "+Plot.F(Jitter,"0.0")+" ms    ·    双节点尖峰 "+Spikes+"/"+n;
        if(down){State="两条探测同时中断";Advice=now.Lan>=0?"网关仍有响应，请核对外网和游戏内收发丢包。":"检查本地连接。不会在对局中重启网卡或更改路由。";}
        else if(Pressure){State=loss!=null&&loss.Pressure?"上传与丢包风险重合":QueueRisk?"持续上传时公网排队风险":"上传时延迟升高";Advice="仅在极限模式中对持续抢上传的已知下载器加强限制。实际调整见下方执行记录。";}
        else if(unstable||weak){State=weak?"Wi-Fi 信号偏弱":"网关延迟波动";Advice=now.Wifi?"靠近路由器或接网线对比。有线稳定时，优先排查无线干扰。":"检查本地路由负载、网线和接口。";}
        else if(downloading){State="下载时延迟升高";Advice="检查下方下载排行。请在下载器内暂停或限制下载，上传保护无法限制下行。";}
        else if(Misses>0){State="双节点同步缺失";Advice=loss.Message;}
        else if(both){State="外网持续升高";Advice="未发现足够的本机上传相关性。对照同网其他设备负载和游戏区服。";}
        else if(Spikes>0||rough){State=Spikes>0?"短时延迟尖峰":"延迟抖动";Advice="暂不扩大限速。对照游戏内 RTT 抖动和网络缓冲设置。";}
        else if(end-from>=12&&!ready){State="探测响应不足";Advice="节点可能限制 ICMP，切换主节点复核。";}
        else if(Base<0||alt<0){State="建立参考延迟中";Advice="用本条链路的低负载样本对比，切换网络后重新统计。";return;}
        else {State="未见持续拥塞";Advice="比较最近 8 次探测。单个节点偶发超时不会触发加强限速。";return;}
        Warning=true;
    }
}
}
