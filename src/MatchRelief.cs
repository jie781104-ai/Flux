using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Flux {
// Consume the same OS snapshot as the frame monitor. Never infer that a hidden
// process should yield from its name or from the machine-wide CPU percentage.
sealed class HelperSample {
    public int Pid;
    public long Created;
    public string Name;
    public double Cpu,Read;
    public bool Hot(bool memory){
        return Cpu>=12 || (memory&&Read>=16);
    }
}
sealed class MatchRelief {
    sealed class Lease {
        public long Born;
        public string Name;
        public int Quiet;
        public bool PriorityOwned;
        public readonly HelperPolicy Hints=new HelperPolicy();
    }
    readonly Dictionary<int,Lease> applied=new Dictionary<int,Lease>();
    internal bool UseEco,UseMemory=true;
    internal int EcoActions,MemoryActions;
    void Adjust(Process p,Lease state,HelperSample item,bool memory,List<string> notes){
        if(item==null)return;
        bool eco=UseEco&&item.Cpu>=12;
        bool ram=UseMemory&&memory&&!state.Hints.MemoryAttempted&&(item.Read>=16||HelperPolicy.Resident(p.Handle)>=64L*1024*1024);
        string detail=state.Hints.Engage(p,eco,ram);
        if(detail.Length==0)return;
        if(detail.Contains("EcoQoS"))EcoActions++;
        if(detail.Contains("内存"))MemoryActions++;
        notes.Add(state.Name+" 已核实"+detail);
    }
    List<HelperSample> prior,twoBack,threeBack;
    internal int BurstActions,Misses;
    static double Same(List<HelperSample> items,HelperSample wanted){
        if(items!=null)foreach(var p in items)
            if(p.Pid==wanted.Pid&&p.Created==wanted.Created&&p.Name==wanted.Name)return p.Cpu;
        return 0;
    }
    // A busy launcher can present as short periodic bursts, without ever reaching
    // the two consecutive 12% samples. Require 3/4 including now, never a single spike.
    bool Repeated(HelperSample p){
        if(p.Cpu<6||threeBack==null&&twoBack==null)return false;
        int count=1;double total=Math.Min(40,p.Cpu);
        double a=Same(prior,p),b=Same(twoBack,p),c=Same(threeBack,p);
        if(a>=6){count++;total+=Math.Min(40,a);}
        if(b>=6){count++;total+=Math.Min(40,b);}
        if(c>=6){count++;total+=Math.Min(40,c);}
        return count>=3&&total>=27;
    }
    int scene=-1;
    long stamp;
    public int Count {get{return applied.Count;}}
    static bool Trusted(Process p,string name){
        if(p.MainWindowHandle!=IntPtr.Zero||!p.ProcessName.Equals(name,StringComparison.OrdinalIgnoreCase))return false;
        using(var me=Process.GetCurrentProcess())if(p.SessionId!=me.SessionId)return false;
        string file=p.MainModule.FileName;
#if QA
        return file.Equals(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FluxWindowFixture.exe"),StringComparison.OrdinalIgnoreCase);
#else
        string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string x86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        switch(name.ToLowerInvariant()){
            case "wallpaperui":
            case "webwallpaper32":
                string relative=@"Steam\steamapps\common\wallpaper_engine\bin\"+name+".exe";
                return file.Equals(Path.Combine(x86,relative),StringComparison.OrdinalIgnoreCase)||
                    file.Equals(Path.Combine(pf,relative),StringComparison.OrdinalIgnoreCase);
            case "radeonsoftware":
                return file.StartsWith(pf+@"\WindowsApps\AdvancedMicroDevicesInc-2.AMDRadeonSoftware_",StringComparison.OrdinalIgnoreCase)
                    &&file.EndsWith(@"__0a9344xs7nr4m\radeonsoftware\RadeonSoftware.exe",StringComparison.OrdinalIgnoreCase);
            case "nvidia app":
                return file.StartsWith(pf+@"\NVIDIA Corporation\NVIDIA app\",StringComparison.OrdinalIgnoreCase);
            case "steamwebhelper":
                return file.StartsWith(x86+@"\Steam\bin\cef\",StringComparison.OrdinalIgnoreCase)||
                    file.StartsWith(pf+@"\Steam\bin\cef\",StringComparison.OrdinalIgnoreCase);
            case "epicwebhelper":
                return file.StartsWith(pf+@"\Epic Games\Launcher\Engine\Binaries\",StringComparison.OrdinalIgnoreCase)||
                    file.StartsWith(x86+@"\Epic Games\Launcher\Engine\Binaries\",StringComparison.OrdinalIgnoreCase);
            default:return false;
        }
#endif
    }
    int foreground;
    long lastReady;
    bool held;
    internal int FasterStarts,Breaks;
    bool priorPressure;
    // Intermission pauses capture by design. Never open a new lease during a
    // break. Carry only the same still-hidden PIDs until the first fresh pair.
    internal bool Bridge(Sample s,bool enabled,bool valid){
        var m=s!=null?s.Scene:null;
        bool match=enabled&&m!=null&&s.Game&&s.GameId>0&&m.Id>=0&&!m.Practice&&s.Thermal!=1;
        if(enabled&&valid&&m!=null&&m.Practice){
            // Preserve the ordinary same-scene helper policy in training, without
            // carrying any active match or pause evidence into it.
            if(held||foreground!=0){prior=twoBack=threeBack=null;stamp=0;}
            foreground=0;lastReady=0;held=false;return false;
        }
        bool same=match&&foreground==s.GameId&&scene==m.Id&&lastReady>0&&s.Tick>lastReady&&
            s.Tick-lastReady<=6L*Stopwatch.Frequency;
        if(same&&applied.Count!=0&&(m.Intermission&&!m.Ready||held&&m.Ready&&!valid&&s.Work==null)){
            prior=twoBack=threeBack=null;priorPressure=false;
            foreach(var pair in applied){
                try{
                    using(var p=Process.GetProcessById(pair.Key)){
                        if(p.StartTime.ToFileTimeUtc()!=pair.Value.Born||p.MainWindowHandle!=IntPtr.Zero||
                           p.PriorityClass!=ProcessPriorityClass.BelowNormal)return false;
                    }
                }catch{return false;}
            }
            if(!held)Breaks++;
            return held=true;
        }
        if(held&&same&&valid&&m.Ready&&s.Work!=null&&s.Work.Start>=m.From){
            stamp=s.Work.Start;
            prior=twoBack=threeBack=null;priorPressure=false;
        }else if(!same){stamp=0;prior=twoBack=threeBack=null;}
        held=false;
        foreground=match&&valid?s.GameId:0;
        lastReady=match&&valid?s.Tick:0;
        return false;
    }
    // Compare two consecutive samples of the same process, in the same scene.
    public string Step(ThreadWindow w,int map,bool enabled,bool pressure,bool memory,out int changed){
        changed=0;
        var notes=new List<string>();
        bool live=enabled&&w!=null&&w.End>w.Start&&w.End-w.Start<=Stopwatch.Frequency*5/2&&map>=0;
        bool continuous=live&&map==scene&&stamp==w.Start;
        if(!continuous){prior=twoBack=threeBack=null;priorPressure=false;}
        if(applied.Count!=0)foreach(var kv in applied.ToArray()){
            int id=kv.Key;var state=kv.Value;
            try{
                using(var p=Process.GetProcessById(id)){
                    if(p.StartTime.ToFileTimeUtc()==state.Born){
                        bool ours=state.PriorityOwned&&p.PriorityClass==ProcessPriorityClass.BelowNormal;
                        if(continuous&&ours&&p.MainWindowHandle==IntPtr.Zero){
                            var current=pressure&&w.Helpers!=null?w.Helpers.Find(x=>x.Pid==id&&x.Created==state.Born&&x.Name==state.Name):null;
                            if(current!=null&&(current.Cpu>=5||current.Hot(memory))){
                                state.Quiet=0;Adjust(p,state,current,memory,notes);
                            }else state.Quiet++;
                            if(state.Quiet<10)continue;
                        }
                        bool clean=state.Hints.Release(p);
                        if(ours){p.PriorityClass=ProcessPriorityClass.Normal;p.Refresh();clean&=p.PriorityClass==ProcessPriorityClass.Normal;}
                        state.PriorityOwned=false;
                        if(!clean){notes.Add(state.Name+" 资源策略释放待核对");continue;}
                        notes.Add(state.Name+(ours?" 已释放后台策略，已恢复正常优先级":" 已释放后台策略，保留外部优先级"));
                    }
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
            catch{notes.Add(state.Name+" 优先级恢复待确认");continue;}
            applied.Remove(id);
        }
        if(live&&pressure&&w.Helpers!=null&&(prior!=null||w.ReleaseWindow)){
            // Several small helper processes can jointly compete with a hot game thread.
            double shared=0;
            foreach(var item in w.Helpers){
                var prev=prior==null?null:prior.Find(x=>x.Pid==item.Pid&&x.Created==item.Created&&x.Name==item.Name);
                if(prev!=null)shared+=Math.Min(prev.Cpu,item.Cpu);
            }
            double floor=shared>=20?5:12;
            foreach(var item in w.Helpers.OrderByDescending(x=>x.Cpu)){
                if(applied.Count>=4||applied.ContainsKey(item.Pid))continue;
                bool normal=prior!=null&&(item.Cpu>=floor||item.Hot(memory))&&
                    prior.Any(x=>x.Pid==item.Pid&&x.Created==item.Created&&x.Name==item.Name&&(x.Cpu>=floor||x.Hot(memory)));
                if(!normal&&!(w.ReleaseWindow&&Repeated(item)))continue;
                try{
                    using(var p=Process.GetProcessById(item.Pid)){
                        if(p.StartTime.ToFileTimeUtc()!=item.Created||p.PriorityClass!=ProcessPriorityClass.Normal||
                            !Trusted(p,item.Name)){Misses++;continue;}
                        p.PriorityClass=ProcessPriorityClass.BelowNormal;
                        var lease=applied[item.Pid]=new Lease{Born=item.Created,Name=item.Name,PriorityOwned=true};
                        p.Refresh();
                        if(p.PriorityClass==ProcessPriorityClass.BelowNormal){
                            if(!priorPressure)FasterStarts++;
                            if(!normal){BurstActions++;notes.Add("同一游戏线程持续繁忙 · 隐藏辅助程序多次短时抢占");}
                            changed++;notes.Add(String.Format("{0} 持续争用，已降低后台优先级 · 单核 {1:0.0}% · 读取 {2:0.0} MiB/s",item.Name,item.Cpu,item.Read));
                            Adjust(p,lease,item,memory,notes);
                        }
                    }
                }catch{notes.Add(item.Name+" 已变化或无权限，未确认调整");}
            }
        }
        scene=live?map:-1;stamp=live?w.End:0;
        // A quiet game second is still valid evidence that a helper was
        // already busy. Act on the first pressure tick only if both samples match.
        threeBack=live?twoBack:null;twoBack=live?prior:null;
        prior=live?w.Helpers:null;priorPressure=live&&pressure;
        if(!live){foreground=0;lastReady=0;held=false;}
        return String.Join("  ",notes);
    }
}
partial class Desktop {
    readonly MatchRelief relief=new MatchRelief();
    void ReleaseHelpers(){
        int n;
        var note=relief.Step(null,-1,false,false,false,out n);
        if(note!=""){if(run!=null)run.Log(note);AddReceipt(note);}
    }
}
}
