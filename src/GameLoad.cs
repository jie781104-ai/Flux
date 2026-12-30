using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
namespace Flux {
// DXGI returns the same adapter LUID as the GPU Engine counters on WDDM systems.
sealed class AdapterMap {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Description {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Name;
        public uint Vendor,Device,Sub,Revision;
        public UIntPtr Video,Private,Shared;
        public uint Low,High;
    }
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory(ref Guid riid,out IntPtr ptr);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Next(IntPtr f,uint n,out IntPtr a);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Describe(IntPtr a,out Description d);
    static Delegate Slot(IntPtr obj,int index,Type t){return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),index*IntPtr.Size),t);}
    public readonly Dictionary<string,string> Names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public AdapterMap(){
        IntPtr factory=IntPtr.Zero;
        try{
            var id=new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
            if(CreateDXGIFactory(ref id,out factory)<0)return;
            var next=(Next)Slot(factory,7,typeof(Next));
            for(uint i=0;i<24;i++){
                IntPtr a;if(next(factory,i,out a)<0)break;
                try{
                    Description d;
                    if(((Describe)Slot(a,8,typeof(Describe)))(a,out d)>=0)
                        Names["luid_0x"+d.High.ToString("x8")+"_0x"+d.Low.ToString("x8")+"_"]=d.Name;
                }finally{Marshal.Release(a);}
            }
        }catch{}finally{if(factory!=IntPtr.Zero)Marshal.Release(factory);}
    }
    public string Lookup(string key){
        foreach(var kv in Names)if(key.StartsWith(kv.Key,StringComparison.OrdinalIgnoreCase))return kv.Value;
        return "";
    }
}
static class GameLoad {
    public static string Explain(IEnumerable<Sample> data){
        if(data==null)return "没有同期传感器记录。";
        var a=data.Where(x=>x.Game).ToArray();
        if(a.Length<5)return "等待至少 5 个游戏样本。前台测帧可同时定位长帧。";
        var gpu=new Summary(a.Select(x=>x.GameGpu));
        var busy=new Summary(a.Select(x=>x.Hot));
        string model=a.Where(x=>x.Adapter3D!=""&&x.GameGpu>0).GroupBy(x=>x.Adapter3D).OrderByDescending(g=>g.Sum(x=>x.GameGpu)).Select(g=>g.Key).FirstOrDefault();
        string label=(model??"未识别游戏显卡")+"   ·   游戏 3D P95 "+Plot.F(gpu.P95)+"%   ·   全机最忙逻辑处理器 P95 "+Plot.F(busy.P95)+"%";
        string tip;
        if(a.Any(x=>x.Thermal==1))tip="监测到显卡温度限制。先检查通风和风扇模式，再复测。";
        else if(a.Count(x=>x.Free>=0&&x.Free<1.5)>=3)tip="可用内存偏低。关闭不需要的应用后复测低帧。";
        else if(gpu.Good<5)tip="缺少足够的进程级 GPU 样本。请检查驱动或在图形设置核对游戏用卡。";
        else if(gpu.P95>=93)tip="游戏渲染负载偏高。尝试单独降低抗锯齿，观察 1% Low。";
        else if(busy.Good>=5&&busy.P95>=90&&gpu.P95<80)tip="单个逻辑处理器负载高，游戏显卡还有余量。核对多线程渲染，转向时卡顿可对比 1000 Hz 鼠标回报率。";
        else tip="未发现持续满载的证据。先核对限帧和垂直同步，再重复同一路线。";
        return label+"\n"+tip;
    }
}
// Only lower the priority of known background web helpers. Never elevate a game or touch a service.
sealed class YieldGroup {
    class Entry {
        public DateTime Start;public long Cpu,Tick;public bool Changed;public int Hot;
    }
    readonly Dictionary<int,Entry> items=new Dictionary<int,Entry>();
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    public static bool InFront(){
        int id;GetWindowThreadProcessId(GetForegroundWindow(),out id);
        try{using(var p=Process.GetProcessById(id))return p.ProcessName.Equals(Sensors.Game,StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    static bool Allowed(Process p){
        var path=p.MainModule.FileName;
#if QA
        return String.Equals(path,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FluxWindowFixture.exe"),StringComparison.OrdinalIgnoreCase);
#else
        if(p.MainWindowHandle!=IntPtr.Zero)return false;
        return (path.EndsWith(@"\steamwebhelper.exe",StringComparison.OrdinalIgnoreCase)&&path.IndexOf(@"\steam\bin\cef\",StringComparison.OrdinalIgnoreCase)>=0)
            ||(path.EndsWith(@"\EpicWebHelper.exe",StringComparison.OrdinalIgnoreCase)&&path.IndexOf(@"\Epic Games\Launcher\Engine\Binaries\",StringComparison.OrdinalIgnoreCase)>=0);
#endif
    }
    public bool Active {get{return items.Values.Any(e=>e.Changed);}}
    public string Tick(bool front){
        var lines=new List<string>();
        var seen=new HashSet<int>();
        if(front){
#if QA
            string[] names={"FluxWindowFixture"};
#else
            string[] names={"steamwebhelper","EpicWebHelper"};
#endif
            using(var self=Process.GetCurrentProcess())
            foreach(string name in names)foreach(var p in Process.GetProcessesByName(name))using(p)try{
                if(self.SessionId!=p.SessionId||!Allowed(p))continue;
                DateTime start=p.StartTime;long cpu=p.TotalProcessorTime.Ticks,stamp=Stopwatch.GetTimestamp();
                seen.Add(p.Id);
                Entry e;
                if(!items.TryGetValue(p.Id,out e)||e.Start!=start)items[p.Id]=e=new Entry{Start=start};
                if(e.Tick>0&&stamp>e.Tick&&!e.Changed){
                    double share=(cpu-e.Cpu)/1e7*Stopwatch.Frequency/(stamp-e.Tick);
                    e.Hot=share>=.15?e.Hot+1:0;
                    if(e.Hot>=2&&p.PriorityClass==ProcessPriorityClass.Normal){
                        p.PriorityClass=ProcessPriorityClass.BelowNormal;e.Changed=true;
                        lines.Add(p.ProcessName+" #"+p.Id+" 持续占用处理器，已降低后台优先级");
                    }
                }
                e.Cpu=cpu;e.Tick=stamp;
            }catch{}
        }
        foreach(int id in items.Keys.Where(k=>!seen.Contains(k)).ToList()){
            Entry e=items[id];
            if(e.Changed)try{
                using(var p=Process.GetProcessById(id)){
                    if(p.StartTime==e.Start&&p.PriorityClass==ProcessPriorityClass.BelowNormal){
                        p.PriorityClass=ProcessPriorityClass.Normal;lines.Add(p.ProcessName+" #"+id+" 已恢复原优先级");
                    }
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
            catch{lines.Add("未能恢复后台优先级 #"+id);continue;}
            items.Remove(id);
        }
        return String.Join("  ",lines);
    }
}
}
