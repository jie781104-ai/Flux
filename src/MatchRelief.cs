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
    }
    readonly Dictionary<int,Lease> applied=new Dictionary<int,Lease>();
    List<HelperSample> prior;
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
    // Compare two consecutive samples of the same process, in the same scene.
    public string Step(ThreadWindow w,int map,bool enabled,bool pressure,bool memory,out int changed){
        changed=0;
        var notes=new List<string>();
        bool live=enabled&&w!=null&&w.End>w.Start&&w.End-w.Start<=Stopwatch.Frequency*5/2&&map>=0;
        bool continuous=live&&map==scene&&stamp==w.Start;
        if(!continuous)prior=null;
        if(applied.Count!=0)foreach(var kv in applied.ToArray()){
            int id=kv.Key;var state=kv.Value;
            try{
                using(var p=Process.GetProcessById(id)){
                    if(p.StartTime.ToFileTimeUtc()==state.Born&&p.PriorityClass==ProcessPriorityClass.BelowNormal){
                        if(continuous&&p.MainWindowHandle==IntPtr.Zero){
                            if(pressure&&w.Helpers!=null&&w.Helpers.Any(x=>x.Pid==id&&x.Created==state.Born&&x.Hot(memory)))state.Quiet=0;
                            else state.Quiet++;
                            if(state.Quiet<10)continue;
                        }
                        p.PriorityClass=ProcessPriorityClass.Normal;
                        notes.Add(state.Name+" 已恢复正常优先级");
                    }
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
            catch{notes.Add(state.Name+" 优先级恢复待确认");continue;}
            applied.Remove(id);
        }
        if(live&&pressure&&prior!=null&&w.Helpers!=null){
            foreach(var item in w.Helpers){
                if(applied.Count>=4||applied.ContainsKey(item.Pid)||!item.Hot(memory)||
                    !prior.Any(x=>x.Pid==item.Pid&&x.Created==item.Created&&x.Hot(memory)))continue;
                try{
                    using(var p=Process.GetProcessById(item.Pid)){
                        if(p.StartTime.ToFileTimeUtc()!=item.Created||p.PriorityClass!=ProcessPriorityClass.Normal||
                            !Trusted(p,item.Name))continue;
                        p.PriorityClass=ProcessPriorityClass.BelowNormal;
                        applied[item.Pid]=new Lease{Born=item.Created,Name=item.Name};
                        p.Refresh();
                        if(p.PriorityClass==ProcessPriorityClass.BelowNormal){
                            changed++;notes.Add(String.Format("{0} 持续争用，已降低后台优先级 · 单核 {1:0.0}% · 读取 {2:0.0} MiB/s",item.Name,item.Cpu,item.Read));
                        }
                    }
                }catch{notes.Add(item.Name+" 已变化或无权限，未确认调整");}
            }
        }
        scene=live?map:-1;stamp=live?w.End:0;
        prior=live&&pressure?w.Helpers:null;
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
