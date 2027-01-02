using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Flux {
// Only used on individually validated, currently hidden helper processes.
// No game handle, affinity, working-set trim, registry or power plan change.
sealed class HelperPolicy {
    [StructLayout(LayoutKind.Sequential)]
    internal struct PowerState {
        public uint Version,Control,State;
    }
    const int MemoryClass=0,PowerClass=4;
    const uint Execution=1,Normal=5,Lower=3;
    [DllImport("kernel32.dll",EntryPoint="GetProcessInformation",SetLastError=true)]
    static extern bool ReadPower(IntPtr handle,int kind,ref PowerState info,int size);
    [DllImport("kernel32.dll",EntryPoint="SetProcessInformation",SetLastError=true)]
    static extern bool WritePower(IntPtr handle,int kind,ref PowerState info,int size);
    [DllImport("kernel32.dll",EntryPoint="GetProcessInformation",SetLastError=true)]
    static extern bool ReadMemory(IntPtr handle,int kind,out uint value,int size);
    [DllImport("kernel32.dll",EntryPoint="SetProcessInformation",SetLastError=true)]
    static extern bool WriteMemory(IntPtr handle,int kind,ref uint value,int size);
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryCounters {
        internal uint Size,Faults;
        internal UIntPtr Peak,WorkingSet,PagedPeak,Paged,NonPagedPeak,NonPaged,PageFile,PeakFile;
    }
    [DllImport("psapi.dll")]
    static extern bool GetProcessMemoryInfo(IntPtr handle,ref MemoryCounters counters,uint bytes);
    internal static long Resident(IntPtr handle){
        var counts=new MemoryCounters{Size=(uint)Marshal.SizeOf(typeof(MemoryCounters))};
        return GetProcessMemoryInfo(handle,ref counts,counts.Size)?(long)counts.WorkingSet.ToUInt64():-1;
    }
    bool ecoOwned,memoryOwned,ecoChecked,memoryChecked;
    internal bool MemoryAttempted{get{return memoryChecked;}}
    internal bool Eco,Memory;
    internal static bool Power(IntPtr h,out PowerState state){
        state=new PowerState{Version=1};
        return ReadPower(h,PowerClass,ref state,12)&&state.Version==1;
    }
    internal static uint Priority(IntPtr h){
        uint v;return ReadMemory(h,MemoryClass,out v,4)?v:0;
    }
    internal string Engage(Process p,bool cpu,bool ram){
        string change="";
        if((!cpu||ecoChecked)&&(!ram||memoryChecked))return change;
        try{
            var h=p.Handle;
            if(cpu&&!ecoChecked){
                ecoChecked=true;
                PowerState target;
                // Explicit process opt-outs and pre-existing EcoQoS are user/app owned.
                if(Power(h,out target)&&((target.Control|target.State)&Execution)==0){
                    target.Control|=Execution;target.State|=Execution;
                    ecoOwned=WritePower(h,PowerClass,ref target,12);
                    if(ecoOwned&&Power(h,out target)&&(target.Control&target.State&Execution)!=0){
                        Eco=true;change+=" · EcoQoS";
                    }
                }
            }
            if(ram&&!memoryChecked){
                memoryChecked=true;
                uint target=Lower;
                if(Priority(h)==Normal){
                    memoryOwned=WriteMemory(h,MemoryClass,ref target,4);
                    if(memoryOwned&&Priority(h)==Lower){Memory=true;change+=" · 内存优先级 5 → 3";}
                }
            }
        }catch(EntryPointNotFoundException){}catch(System.ComponentModel.Win32Exception){}
        return change;
    }
    internal bool Release(Process p){
        if(!ecoOwned&&!memoryOwned)return true;
        try{
            var h=p.Handle;
            PowerState now;
            // Restore only the bit we took over. Preserve timer-resolution settings.
            if(ecoOwned&&Power(h,out now)){
                if((now.Control&now.State&Execution)==0)ecoOwned=false;
                else{
                    now.Control&=~Execution;now.State&=~Execution;
                    if(WritePower(h,PowerClass,ref now,12)&&Power(h,out now)&&(now.Control&Execution)==0)ecoOwned=false;
                }
            }
            if(memoryOwned){
                uint original=Normal,value=Priority(h);
                if(value!=0&&value!=Lower)memoryOwned=false;
                else if(value==Lower&&WriteMemory(h,MemoryClass,ref original,4)&&Priority(h)==Normal)memoryOwned=false;
            }
        }catch(EntryPointNotFoundException){}catch(System.ComponentModel.Win32Exception){}
        return !ecoOwned&&!memoryOwned;
    }
}
}