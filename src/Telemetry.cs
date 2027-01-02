using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
namespace Flux {
class Sample {
    public int[] Logical=new int[0];
    public DateTime Time=DateTime.Now;
    public long Tick=Stopwatch.GetTimestamp();
    public double Cpu=-1,Gpu=-1,Mem=-1,Free=-1,Total=-1,Net=-1,Lan=-1,Up=-1,Down=-1,Fps=-1,Frame=-1,Worst=-1;
    public bool Tunnel;
    public int GameId;
    public double Dpc=-1,Interrupt=-1;
    public string Adapter="",Gateway="",Target="",Id="";
    public bool Wifi,Game,Focus;
    public double Alt=-2;
    // Actual request launch times on the same QPC clock as frames and UDP.
    public long LanAt,NetAt,AltAt;
    public long Errors=-1;
    public double Hot=-1,GpuTemp=-1,CpuTemp=-1;
    public int Thermal=-1,Signal;
    public WifiQuality Quality;
    public double GameGpu=-1;
    public ThreadWindow Work;
    public MatchMark Scene;
    public string Adapter3D="";
    string cachedLink,cachedId,cachedGateway,cachedTarget;
    public string Link {
        get{
            if(cachedLink==null||Id!=cachedId||Gateway!=cachedGateway||Target!=cachedTarget){
                cachedId=Id;cachedGateway=Gateway;cachedTarget=Target;cachedLink=Id+"|"+Gateway+"|"+Target;
            }
            return cachedLink;
        }
    }
}
class Summary {
    public int N,Good;
    public double Avg=-1,P95=-1,P99=-1,Peak=-1,Jitter=-1,Loss=-1;
    public Summary(IEnumerable<double> values) {
        var times=new List<double>(); var diffs=new List<double>(); double prev=-1;
        foreach(double x in values) {
            N++;
            if(x>=0){times.Add(x);if(prev>=0)diffs.Add(Math.Abs(x-prev));}
            prev=x;
        }
        Good=times.Count;
        if(N>0)Loss=100.0*(N-Good)/N;
        if(Good==0)return;
        times.Sort(); Avg=times.Average(); Peak=times.Last(); P95=times[(int)Math.Ceiling(.95*Good)-1];
        if(Good>=100)P99=times[(int)Math.Ceiling(.99*Good)-1];
        if(diffs.Count>0)Jitter=diffs.Average();
    }
    public static string Read(List<Sample> s) {
        if(s.Count==0)return "等待采样";
        var last=s.Last();
        if(last.Id=="")return "未找到可用 IPv4 路由";
        if(last.Target=="")return "公网探测已暂停";
        if(s.Count<6)return "正在建立延迟基线";
        var a=new Summary(s.Select(i=>i.Lan));var b=new Summary(s.Select(i=>i.Net));
        if(b.Good==0)return "公网节点无响应，试换节点";
        if(b.Loss>=3)return "探测有缺失，请核对游戏丢包";
        if(a.Good>=5 && (a.Jitter>=5||a.P95>=20))return "本地波动，优先排查路由器";
        if(b.Jitter>=8||b.P95-b.Avg>20)return "公网波动，留意上传占用";
        if(b.Avg>85)return "公网往返延迟偏高";
        if(b.Peak-b.P95>=20)return "公网偶有尖峰，建议回看";
        if(a.Good==0)return "公网平稳，网关未回应";
        return "公网延迟较平稳";
    }
}
class Hardware {
    public DisplayModes Modes;
    public string Cpu="未识别",Gpu="未识别",Model="Windows PC",Memory="读取中",Video="未识别",Driver="";
    public int Sticks;
    public static string[] Query(string type,string props,Func<ManagementObject,string> fn) {
        var list=new List<string>();
        try { using(var w=new ManagementObjectSearcher("SELECT "+props+" FROM "+type)) {
            w.Options.Timeout=TimeSpan.FromSeconds(4);
            using(var rows=w.Get())foreach(ManagementObject r in rows)using(r){string s=fn(r); if(!String.IsNullOrWhiteSpace(s))list.Add(s.Trim());}
        }}catch(ManagementException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.COMException){}
        return list.ToArray();
    }
    public static Hardware Detect(){
        var h=new Hardware();
        h.Cpu=Query("Win32_Processor","Name",x=>""+x["Name"]).FirstOrDefault()??"未识别";
        h.Model=Query("Win32_ComputerSystem","Manufacturer,Model",x=>x["Manufacturer"]+" "+x["Model"]).FirstOrDefault()??"Windows PC";
        var gpus=Query("Win32_VideoController","Name,DriverVersion,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate",x=>{
            if(x["CurrentHorizontalResolution"]!=null)
                h.Video=x["CurrentHorizontalResolution"]+" × "+x["CurrentVerticalResolution"]+"   ·   "+x["CurrentRefreshRate"]+" Hz";
            h.Driver+=x["Name"]+"  "+x["DriverVersion"]+"  ";
            return ""+x["Name"];});
        if(gpus.Length>0)h.Gpu=String.Join(" / ",gpus);
        var ram=Query("Win32_PhysicalMemory","Capacity",x=>""+x["Capacity"]);
        h.Sticks=ram.Length;
        h.Memory=ram.Length>0?String.Format("{0:0.#} GB  ·  {1} 条",ram.Sum(x=>Convert.ToDouble(x))/1073741824,ram.Length):"未识别";

        h.Modes=DisplayModes.Read();if(h.Modes!=null)h.Video=h.Modes.Line;
        return h;
    }
}
class Sensors {
    [StructLayout(LayoutKind.Sequential)] struct Memory {public uint Size,Used;public ulong Physical,Free,Page,FreePage,Virtual,FreeVirtual,Extended;}
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint addr, out uint index);
    long stamp,tx,rx,lastErrors=-1;
    ulong lastIdle,lastTotal;
    NetworkInterface nic;
    string gateway="",key="";
    int count;
    Dictionary<string,long> oldGpu=new Dictionary<string,long>(); long gpuStamp;
    DateTime retryGpu;
    AdapterMap gpuNames;
    readonly CounterStream gpuCounter=new CounterStream(@"\GPU Engine(*)\Utilization Percentage");
    double GPU(Sample snapshot,int pid) {
        double all,game;string best;
        if(gpuCounter.Gpu(pid,out all,out game,out best)){
            if(game>=0){
                if(gpuNames==null)gpuNames=new AdapterMap();
                snapshot.GameGpu=game;snapshot.Adapter3D=gpuNames.Lookup(best);
            }
            return all;
        }
        if(DateTime.UtcNow<retryGpu)return -1;
        // Aggregate process counters by physical adapter and engine, then take the busiest 3D engine.
        try {
            var now=new Dictionary<string,long>();
            var engines=new Dictionary<string,double>();
            string match="pid_"+pid+"_";
            long clock=DateTime.UtcNow.Ticks;
            {
                var data=new PerformanceCounterCategory("GPU Engine").ReadCategory()["Running Time"];
                foreach(InstanceData item in data.Values) {
                    string s=item.InstanceName; int p=s.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
                    if(p<0||s.IndexOf("engtype_3D",StringComparison.OrdinalIgnoreCase)<0)continue;
                    string id=s.Substring(p);
                    now[s]=item.RawValue;
                    long prev;
                    if(!engines.ContainsKey(id))engines.Add(id,0);
                    if(oldGpu.TryGetValue(s,out prev)&&clock>gpuStamp){
                        double used=100.0*Math.Max(0,item.RawValue-prev)/(clock-gpuStamp);
                        engines[id]+=used;
                        if(pid>0&&s.StartsWith(match,StringComparison.OrdinalIgnoreCase)&&used>snapshot.GameGpu){
                            if(gpuNames==null)gpuNames=new AdapterMap();
                            snapshot.GameGpu=Math.Min(100,used);snapshot.Adapter3D=gpuNames.Lookup(id);
                        }
                    }
                }
            }
            bool valid=oldGpu.Count>0 && engines.Count>0;oldGpu=now;gpuStamp=clock;
            return valid?Math.Min(100,engines.Values.Max()):-1;
        } catch { retryGpu=DateTime.UtcNow.AddSeconds(5);return -1; }
    }
    Task<double> gpuJob;
    DateTime requested;
    async Task<double> ReadGpu(Sample snapshot,int pid) {
        // A one-time driver/counter warmup must not hold up network measurements.
        if(gpuJob!=null&&!gpuJob.IsCompleted)return -1;
        double delayed=gpuJob!=null&&(DateTime.UtcNow-requested).TotalSeconds<=2.5?gpuJob.Result:-1;
        requested=DateTime.UtcNow;
        gpuJob=Task.Run(()=>GPU(snapshot,pid));
        var result=await Task.WhenAny(gpuJob,Task.Delay(200)).ConfigureAwait(false);
        if(result!=gpuJob)return delayed;
        var v=gpuJob.Result;gpuJob=null;return v;
    }
#if QA
    public static bool ProbeGame;
#endif
    public static bool Running(string name){return FindPid(name)>0;}
    static int FindPid(string name){
#if QA
        if(ProbeGame&&name==Game)name="FluxWindowFixture";
#endif
        try {
            using(var me=Process.GetCurrentProcess()){
                int found=0;
                foreach(var p in Process.GetProcessesByName(name))using(p)try{if(p.SessionId==me.SessionId)found=p.Id;}catch{}
                return found;
            }
        }catch{return 0;}
    }
    readonly ProcessScan names=new ProcessScan();
    int knownGame;
    int GamePid(){
        if(knownGame>0)try{
            if(ProcessLabel.IsGame(knownGame))return knownGame;
        }catch{}
#if !QA
        int cheap=names.Find(Game+".exe");
        if(cheap>0)names.Release();
        if(cheap>=0)return knownGame=cheap;
#endif
        return knownGame=FindPid(Game);
    }
    public const string Game="VALORANT-Win64-Shipping";
    static async Task<double> Echo(string ip,Sample sample,int node){
        if(String.IsNullOrEmpty(ip))return -1;
        try {using(var p=new Ping()){
            var address=IPAddress.Parse(ip);
            long now=Stopwatch.GetTimestamp();
            if(node==0)sample.LanAt=now;else if(node==1)sample.NetAt=now;else sample.AltAt=now;
            var a=await p.SendPingAsync(address,800).ConfigureAwait(false);
            return a.Status==IPStatus.Success?a.RoundtripTime:-1;
        }} catch{return -1;}
    }
    void Route(string target) {
        uint idx;
        if(GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse(target==""?"1.1.1.1":target).GetAddressBytes(),0),out idx)!=0){nic=null;return;}
        if(nic!=null&&count++%5!=0&&key==target&&nic.GetIPProperties().GetIPv4Properties().Index==idx)return;
        nic=null;
        foreach(var item in NetworkInterface.GetAllNetworkInterfaces()){
            if(item.OperationalStatus!=OperationalStatus.Up||!item.Supports(NetworkInterfaceComponent.IPv4))continue;
            var props=item.GetIPProperties(); if(props.GetIPv4Properties().Index!=idx)continue;
            nic=item;key=target;
            gateway=props.GatewayAddresses.Select(v=>v.Address).Where(v=>v.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork && !v.Equals(IPAddress.Any)).Select(v=>v.ToString()).FirstOrDefault()??"";
            break;
        }
    }
    string prevNic=""; int strength;WifiQuality quality;DateTime radioAt;
    readonly MatchReader matchReader=new MatchReader();
    readonly ThreadMeter gameThreads=new ThreadMeter();
    readonly CounterStream dpc=new CounterStream(@"\Processor(*)\% DPC Time");
    readonly CounterStream interrupt=new CounterStream(@"\Processor(*)\% Interrupt Time");
    long irqLast;
    void DriverTime(Sample s){
        double[] a,b=null;
        bool acquired=dpc.Cpu(out a)&interrupt.Cpu(out b);
        if(acquired&&a!=null&&b!=null&&irqLast>0&&s.Tick-irqLast<=Stopwatch.Frequency*2){
            s.Dpc=a.Max();s.Interrupt=b.Max();
        }
        irqLast=s.Tick;
    }
    public async Task<Sample> Read(string target,bool quietOnGame=false,bool profile=false,bool idleTray=false){
        var s=new Sample{Target=target};
        ulong idle,k,u;
        if(GetSystemTimes(out idle,out k,out u)){
            if(lastTotal>0&&k+u>lastTotal)s.Cpu=Math.Max(0,Math.Min(100,100.0*(1.0-(double)(idle-lastIdle)/(k+u-lastTotal))));
            lastTotal=k+u;lastIdle=idle;
        }
        Memory m=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
        if(GlobalMemoryStatusEx(ref m)){s.Total=m.Physical/1073741824.0;s.Free=m.Free/1073741824.0;s.Mem=100*(1-s.Free/s.Total);}
        int pid=GamePid();s.GameId=pid;s.Game=pid>0;
        s.Scene=matchReader.Read(pid,s.Tick);
        s.Work=gameThreads.Read(profile&&s.Scene!=null&&s.Scene.Ready?pid:0);
        if(profile&&!quietOnGame&&target!=""&&s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice)DriverTime(s);
        // Detect an automatic quiet start before launching even the first three probes.
        if(quietOnGame&&s.Game){target="";s.Target="";}
        try {
            Route(target);
            if(nic!=null) {
                s.Tunnel=nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel||nic.NetworkInterfaceType==NetworkInterfaceType.Ppp||
                    new[]{"WireGuard","Wintun","Windscribe","hide.me","OpenVPN","TAP-Windows"}.Any(token=>(nic.Name+" "+nic.Description).IndexOf(token,StringComparison.OrdinalIgnoreCase)>=0);
                s.Id=nic.Id;s.Adapter=nic.Name;s.Gateway=gateway;s.Wifi=nic.NetworkInterfaceType==NetworkInterfaceType.Wireless80211;
                if(s.Wifi&&target!=""){
                    if(prevNic!=s.Id||DateTime.UtcNow>=radioAt){
                        quality=Radio.Quality(s.Id);
                        strength=quality!=null&&quality.Signal<0&&quality.Links==1?quality.Signal:Radio.Strength(s.Id);
                        radioAt=DateTime.UtcNow.AddSeconds(profile&&s.Game?3:5);
                    }
                    s.Quality=quality;
                    s.Signal=strength;
                }
                var st=nic.GetIPv4Statistics();
                if(prevNic==s.Id&&stamp>0&&s.Tick>stamp&&s.Tick-stamp<Stopwatch.Frequency*(idleTray?6L:4L)&&st.BytesSent>=tx&&st.BytesReceived>=rx){
                    double rate=Stopwatch.Frequency*8.0/1000000/(s.Tick-stamp);
                    s.Up=Math.Max(0,(st.BytesSent-tx)*rate);s.Down=Math.Max(0,(st.BytesReceived-rx)*rate);
                }
                try{
                    long total=st.IncomingPacketsWithErrors+st.OutgoingPacketsWithErrors+st.IncomingPacketsDiscarded+st.OutgoingPacketsDiscarded;
                    if(s.Up>=0&&lastErrors>=0&&total>=lastErrors)s.Errors=total-lastErrors;
                    lastErrors=total;
                }catch{lastErrors=-1;}
                stamp=s.Tick;tx=st.BytesSent;rx=st.BytesReceived;prevNic=s.Id;
            }
            else stamp=0;
        }catch{nic=null;stamp=0;}
        bool probe=target!=""&&s.Id!="";
        var a=probe?Echo(s.Gateway,s,0):null;var b=probe?Echo(target,s,1):null;
        var alt=probe?Echo(PacketHealth.Backup(target),s,2):null;
        if(!idleTray||s.Game){
            var snap=new Sample();
            s.Gpu=await ReadGpu(snap,pid).ConfigureAwait(false);
            if(gpuJob==null){s.GameGpu=snap.GameGpu;s.Adapter3D=snap.Adapter3D;}
        }
        if(!probe)return s;
        s.Lan=await a.ConfigureAwait(false);s.Net=await b.ConfigureAwait(false);
        if(target!=""&&s.Id!="")s.Alt=await alt.ConfigureAwait(false);
        return s;
    }
}
}
