using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.IO;
using Microsoft.Win32;

namespace Flux {
static class ExtremeKernel {
    [DllImport("ntdll.dll",SetLastError=true)] static extern int NtQueryTimerResolution(out uint min,out uint max,out uint cur);
    [DllImport("ntdll.dll",SetLastError=true)] static extern int NtSetTimerResolution(uint desired,bool set,out uint cur);
    [DllImport("psapi.dll",SetLastError=true)] static extern bool EmptyWorkingSet(IntPtr hProcess);
    [DllImport("ntdll.dll",SetLastError=true)] static extern int NtSetSystemInformation(int cls,ref int info,int len);
    [DllImport("advapi32.dll",ExactSpelling=true,SetLastError=true)] static extern bool OpenProcessToken(IntPtr proc,int access,out IntPtr token);
    [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Auto)] static extern bool LookupPrivilegeValue(string host,string name,out long luid);
    [DllImport("advapi32.dll",ExactSpelling=true,SetLastError=true)] static extern bool AdjustTokenPrivileges(IntPtr token,bool disableAll,ref TOKEN_PRIVILEGES state,int len,IntPtr prev,IntPtr ret);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential,Pack=1)] struct TOKEN_PRIVILEGES {public int Count;public long Luid;public int Attr;}
    [StructLayout(LayoutKind.Sequential)] struct MemInfo {public uint Size,Load;public ulong Total,Avail,Page,AvailPage,Virt,AvailVirt,Ext;}
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemInfo m);

    static bool timerLocked;
    static uint lockedPeriod=5000;

    public static double CurrentTimerMs(){
        uint lo,hi,cur;
        return NtQueryTimerResolution(out lo,out hi,out cur)==0?cur/10000.0:15.625;
    }

    public static bool LockExtremeTimer(out double actualMs){
        actualMs=CurrentTimerMs();
        uint lo,hi,cur;
        if(NtQueryTimerResolution(out lo,out hi,out cur)!=0)return false;
        lockedPeriod=hi>0?hi:5000;
        if(NtSetTimerResolution(lockedPeriod,true,out cur)==0){
            timerLocked=true;
            actualMs=cur/10000.0;
            return true;
        }
        return false;
    }

    public static void ReleaseExtremeTimer(){
        if(!timerLocked)return;
        uint cur;
        try{NtSetTimerResolution(lockedPeriod,false,out cur);}catch{}
        timerLocked=false;
    }

    static double FreeRamMb(){
        MemInfo m=new MemInfo{Size=(uint)Marshal.SizeOf(typeof(MemInfo))};
        return GlobalMemoryStatusEx(ref m)?m.Avail/1048576.0:-1;
    }

    static bool GrantPrivilege(string priv){
        IntPtr tok;
        if(!OpenProcessToken(Process.GetCurrentProcess().Handle,0x0028,out tok))return false;
        try{
            long luid;
            if(!LookupPrivilegeValue(null,priv,out luid))return false;
            TOKEN_PRIVILEGES tp=new TOKEN_PRIVILEGES{Count=1,Luid=luid,Attr=2};
            return AdjustTokenPrivileges(tok,false,ref tp,0,IntPtr.Zero,IntPtr.Zero);
        }finally{CloseHandle(tok);}
    }

    public static int PurgeMemory(out bool standbyPurged){
        standbyPurged=false;
        double before=FreeRamMb();
        int selfId=Process.GetCurrentProcess().Id;
        var skip=new HashSet<string>(new[]{Sensors.Game,"VALORANT","vgc","vgtray","dwm","audiodg","csrss","OneDrive","PhoneExperienceHost","YourPhone","msedgewebview2"},StringComparer.OrdinalIgnoreCase);
        foreach(var p in Process.GetProcesses())using(p)try{
            if(p.Id<=4||p.Id==selfId||skip.Contains(p.ProcessName))continue;
            EmptyWorkingSet(p.Handle);
        }catch{}

        if(Session.Admin){
            try{
                if(GrantPrivilege("SeProfileSingleProcessPrivilege")){
                    int flush=3,purge=4;
                    NtSetSystemInformation(80,ref flush,sizeof(int));
                    if(NtSetSystemInformation(80,ref purge,sizeof(int))==0)standbyPurged=true;
                }
            }catch{}
        }
        Thread.Sleep(150);
        double after=FreeRamMb();
        return (before>0&&after>before)?(int)Math.Round(after-before):0;
    }

    static int gameId;
    static DateTime gameStart;
    static ProcessPriorityClass previousClass;
    public static void BoostGamePriority(bool active){
#if !QA
        if(!active){
            if(gameId==0)return;
            try{
                using(var p=Process.GetProcessById(gameId)){
                    if(p.StartTime==gameStart&&p.PriorityClass==ProcessPriorityClass.High)
                        p.PriorityClass=previousClass;
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
            finally{gameId=0;}
            return;
        }
        if(gameId!=0)return;
        using(var self=Process.GetCurrentProcess())
        foreach(var p in Process.GetProcessesByName(Sensors.Game))using(p)try{
            if(p.SessionId!=self.SessionId||gameId!=0)continue;
            var original=p.PriorityClass;
            if(original==ProcessPriorityClass.High||original==ProcessPriorityClass.RealTime)continue;
            var started=p.StartTime;
            p.PriorityClass=ProcessPriorityClass.High;
            previousClass=original;gameStart=started;gameId=p.Id;
        }catch{}
#endif
    }

}

static class Power {
    static Guid Wifi=new Guid("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1"),Saving=new Guid("12bbebe6-58d6-4636-95bb-3217ef867c1a");
    static Guid PcieGroup=new Guid("501a4d13-42af-4429-9fd1-a8218c268e20"),PcieAspm=new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5");
    public static readonly Guid High=new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr ptr);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid id);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root,ref Guid id,ref Guid group,ref Guid item,out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root,ref Guid id,ref Guid group,ref Guid item,uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint state);
    public static readonly Guid Best=new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
    public static readonly Guid Eco=new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a");
    [DllImport("powrprof.dll")] static extern uint PowerGetUserConfiguredACPowerMode(out Guid id);
    [DllImport("powrprof.dll")] static extern uint PowerSetUserConfiguredACPowerMode(ref Guid id);
    static Guid processor=new Guid("54533251-82be-4824-96c1-47b60b740d00");
    static readonly Guid[] cpuIds={new Guid("36687f9e-e3a5-4dbf-b1dc-15eb381c6863"),new Guid("bc5038f7-23e0-4960-96da-33abaf5935ec"),new Guid("be337238-0d82-4146-a960-4f3749d470c7")};
    public static readonly string[] cpuNames={"CPU 性能偏好","CPU 状态上限","CPU 加速模式"};
    public static readonly int[] cpuTargets={0,100,2};
    public static int ReadCpu(Guid plan,int index){
        uint value;Guid id=cpuIds[index];
        return PowerReadACValueIndex(IntPtr.Zero,ref plan,ref processor,ref id,out value)==0?(int)value:-1;
    }
    public static bool WriteCpu(Guid plan,int index,int value){
        if(value<0||value>(index==2?6:100)||plan==Guid.Empty)return false;
        Guid id=cpuIds[index];
        return PowerWriteACValueIndex(IntPtr.Zero,ref plan,ref processor,ref id,(uint)value)==0&&ReadCpu(plan,index)==value;
    }
    public static Guid? ReadACMode(){
        Guid id;
        try{if(PowerGetUserConfiguredACPowerMode(out id)==0)return id;}
        catch(EntryPointNotFoundException){}return null;
    }
    public static bool SetACMode(Guid id){
        if(id!=Guid.Empty&&id!=Eco&&id!=Best)return false;
        try{return PowerSetUserConfiguredACPowerMode(ref id)==0&&ReadACMode()==id;}
        catch(EntryPointNotFoundException){return false;}
    }
    public static bool AC {get{return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online;}}
    public static Guid Plan(){
        IntPtr p;
        if(PowerGetActiveScheme(IntPtr.Zero,out p)!=0)return Guid.Empty;
        try{return (Guid)Marshal.PtrToStructure(p,typeof(Guid));}finally{LocalFree(p);}
    }
    public static bool Switch(Guid id){return PowerSetActiveScheme(IntPtr.Zero,ref id)==0&&Plan()==id;}
    public static int ReadWifi(Guid id){uint v;return PowerReadACValueIndex(IntPtr.Zero,ref id,ref Wifi,ref Saving,out v)==0?(int)v:-1;}
    public static bool SetWifi(Guid id,int value){
        if(PowerWriteACValueIndex(IntPtr.Zero,ref id,ref Wifi,ref Saving,(uint)value)!=0)return false;
        return (Plan()!=id||Switch(id))&&ReadWifi(id)==value;
    }
    public static int ReadPcieAspm(Guid id){uint v;return PowerReadACValueIndex(IntPtr.Zero,ref id,ref PcieGroup,ref PcieAspm,out v)==0?(int)v:-1;}
    public static bool SetPcieAspm(Guid id,int value){
        if(PowerWriteACValueIndex(IntPtr.Zero,ref id,ref PcieGroup,ref PcieAspm,(uint)value)!=0)return false;
        return (Plan()!=id||Switch(id))&&ReadPcieAspm(id)==value;
    }
}

class Session {
    public const string Store=@"Software\FluxDesktop\State";
    const string Dvr=@"System\GameConfigStore",Capture=@"Software\Microsoft\Windows\CurrentVersion\GameDVR",Bar=@"Software\Microsoft\GameBar";
    static string[] Keys={Dvr,Capture,Bar},Names={"GameDVR_Enabled","AppCaptureEnabled","AutoGameModeEnabled"};
    static int[] Desired={0,0,1};
    public static bool Admin {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
    public static int Read(int n) {
        using(var k=Registry.CurrentUser.OpenSubKey(Keys[n])){
            object v=k==null?null:k.GetValue(Names[n]);return v==null?-1:(v is int?(int)v:-2);
        }
    }
    static bool Set(int n,int value){
        using(var k=Registry.CurrentUser.CreateSubKey(Keys[n])) {
            if(value==-1)k.DeleteValue(Names[n],false);else k.SetValue(Names[n],value,RegistryValueKind.DWord);
        }
        return Read(n)==value;
    }
    public static bool Pending {get{using(var k=Registry.CurrentUser.OpenSubKey(Store))return k!=null&&k.GetValueNames().Length>0;}}
    internal static void Save(string key,string val) {
        using(var k=Registry.CurrentUser.CreateSubKey(Store)){if(k.GetValue(key)==null)k.SetValue(key,val);k.Flush();}
    }
    internal static void Forget(string key){using(var k=Registry.CurrentUser.OpenSubKey(Store,true))if(k!=null)k.DeleteValue(key,false);}
    public bool Active,Seen;
    public bool Awake,Incomplete,TimerBoosted;
    public int Changes;
    public readonly List<string> Applied=new List<string>(),Already=new List<string>(),Skipped=new List<string>();
    void Changed(string what){Applied.Add(what);Changes++;}
    void Failed(string what){Incomplete=true;Skipped.Add(what);}
    static string Show(string name,List<string> items){return items.Count==0?"":name+"  "+String.Join("、",items);}
    public string Receipt(){
        return String.Join("\n",new[]{Show("已应用",Applied),Show("原已生效",Already),Show("未应用",Skipped)}.Where(t=>t.Length>0));
    }
    public string Start(bool performance,bool wifi,bool dvr,bool gameMode,bool playing,bool extreme=false){
        if(!Active&&Pending)return "请先恢复上一次的设置";
        Applied.Clear();Already.Clear();Skipped.Clear();Changes=0;Incomplete=false;
        Active=true;Seen=Seen||playing;
        if(Awake)Already.Add("防休眠");
        else if(Power.SetThreadExecutionState(0x80000001)!=0){Awake=true;Changed("防休眠");}
        else Failed("防休眠请求失败");

        if(performance||extreme){
            double ms;
            if(TimerBoosted)Already.Add("0.50ms 极限内核时钟");
            else if(ExtremeKernel.LockExtremeTimer(out ms)){
                TimerBoosted=true;
#if !QA
                Applied.Add(String.Format("{0:0.00}ms 极限内核时钟",ms));
#endif
            }
            if(playing)ExtremeKernel.BoostGamePriority(true);
        }

        try{
            Guid original=Power.Plan();var mode=Power.ReadACMode();
            if(performance){
                if(!Power.AC)Skipped.Add("未接电，保留电源模式");
                else if(original==Power.High||mode==Power.Best)Already.Add("插电高性能");
                else if(mode.HasValue&&(mode==Guid.Empty||mode==Power.Eco)){
                    Save("Mode",mode.Value.ToString());
                    if(Power.SetACMode(Power.Best))Changed("插电最佳性能");
                    else Failed("插电性能偏好未验证");
                }else if(original!=Guid.Empty){
                    Save("Plan",original.ToString());
                    if(Power.Switch(Power.High))Changed("高性能电源方案");
                    else Failed("未能切换电源方案");
                }else Failed("无法读取电源方案");
            }
            if(extreme&&Power.AC){
                Guid current=Power.Plan();
                int pcie=Power.ReadPcieAspm(current);
                if(pcie==0)Already.Add("PCIe 链路节能已关");
                else if(pcie>0&&pcie<=2&&current!=Guid.Empty){
                    using(var k=Registry.CurrentUser.OpenSubKey(Store)){
                        if(k!=null&&k.GetValue("Pcie")!=null)Failed("已有 PCIe 快照，请先恢复");
                        else{
                            Save("Pcie",current+"|"+pcie);
                            if(Power.SetPcieAspm(current,0))Changed("关闭 PCIe 链路节能");else Failed("PCIe 策略未验证");
                        }
                    }
                }else Skipped.Add("系统未提供 PCIe 选项");
            }
            if(wifi){
                string w=Wireless();
                if(w=="无线性能优先已验证")Changed("Wi-Fi 最高性能");
                else if(w=="无线已处于最高性能")Already.Add("Wi-Fi 最高性能");
                else if(!Power.AC)Skipped.Add(w);else Failed(w);
            }
            for(int i=0;i<3;i++){
                if(!(i==2?gameMode:dvr))continue;
                string title=new[]{"关闭游戏录像","关闭游戏捕获","Windows 游戏模式"}[i];
                int old=Read(i);
                if(old==Desired[i]){Already.Add(title);continue;}
                if(old < -1||old>1){Failed(title+"（非标准设置）");continue;}
                Save("Game"+i,old.ToString());
                if(Set(i,Desired[i]))Changed(title);else Failed(title+"未验证");
            }
        }catch(Exception e){Failed(e.Message);}
        return Receipt();
    }
    public string Wireless(){
        if(!Power.AC)return "未接电，保留无线省电设置";
        Guid g=Power.Plan();int v=Power.ReadWifi(g);
        if(v==0)return "无线已处于最高性能";
        if(v<0||v>3||g==Guid.Empty)return "当前无线驱动或电源方案不支持此设置";
        using(var k=Registry.CurrentUser.OpenSubKey(Store)){
            if(k!=null&&k.GetValue("Wifi")!=null)return "已有无线快照，先恢复再调整";
        }
        Save("Wifi",g+"|"+v);
        return Power.SetWifi(g,0)?"无线性能优先已验证":"无线偏好未验证，请检查权限";
    }
    public static bool ExternalChange<T>(T current,T target,T original){
        return !Object.Equals(current,target)&&!Object.Equals(current,original);
    }
    public string Restore(){
        if(Awake)Power.SetThreadExecutionState(0x80000000);
        Awake=false;
        if(TimerBoosted){ExtremeKernel.ReleaseExtremeTimer();TimerBoosted=false;}
        Active=Seen=false;
        var restored=new List<string>();var warnings=new List<string>();
        try{ExtremeKernel.BoostGamePriority(false);}catch{warnings.Add("游戏进程优先级未能恢复");}
        using(var k=Registry.CurrentUser.OpenSubKey(Store)){
            if(k==null)return warnings.Count>0?String.Join("、",warnings):"专注已结束";
            foreach(var key in k.GetValueNames().OrderBy(x=>x=="Plan"?1:0)){
                try{
                    string val=(string)k.GetValue(key);bool ok=false,skip=false;
                    if(key=="Mode"){
                        var mode=Power.ReadACMode();Guid old=Guid.Parse(val);
                        if(mode.HasValue){
                            skip=ExternalChange(mode.Value,Power.Best,old);
                            ok=mode==old||(!skip&&Power.SetACMode(old));
                        }
                    }else if(key=="Plan"){
                        Guid g=Guid.Parse(val),cur=Power.Plan();
                        if(cur!=Guid.Empty){
                            skip=ExternalChange(cur,Power.High,g);
                            ok=cur==g||(!skip&&Power.Switch(g));
                        }
                    }else if(key=="Wifi"){
                        string[] v=val.Split('|');Guid g=Guid.Parse(v[0]);int old=int.Parse(v[1]);
                        int cur=Power.ReadWifi(g);skip=cur>0&&cur!=old;
                        ok=cur==old||(!skip&&cur==0&&old>=1&&old<=3&&Power.SetWifi(g,old));
                    }else if(key=="Pcie"){
                        string[] v=val.Split('|');Guid g=Guid.Parse(v[0]);int old=int.Parse(v[1]);
                        int cur=Power.ReadPcieAspm(g);skip=cur>0&&cur!=old;
                        ok=cur==old||(!skip&&cur==0&&old>=1&&old<=2&&Power.SetPcieAspm(g,old));
                    }else if(key=="Cpu0"||key=="Cpu1"||key=="Cpu2"){
                        int i=int.Parse(key.Substring(3));string[] v=val.Split('|');
                        Guid g=Guid.Parse(v[0]);int old=int.Parse(v[1]),cur=Power.ReadCpu(g,i);
                        skip=cur>=0&&ExternalChange(cur,Power.cpuTargets[i],old);
                        ok=cur==old||(!skip&&cur==Power.cpuTargets[i]&&Power.WriteCpu(g,i,old)&&(Power.Plan()!=g||Power.Switch(g)));
                    }else if(key=="Game0"||key=="Game1"||key=="Game2"){
                        int i=int.Parse(key.Substring(4));int now=Read(i),old=int.Parse(val);
                        skip=ExternalChange(now,Desired[i],old);
                        ok=now==old||(!skip&&old>=-1&&old<=1&&Set(i,old));
                    }
                    string label=key.StartsWith("Cpu")?"CPU 策略":key=="Mode"||key=="Plan"?"电源偏好":key=="Wifi"?"无线节能":key=="Pcie"?"PCIe 节能":key=="Game0"?"录像":key=="Game1"?"游戏捕获":"游戏模式";
                    if(ok)restored.Add(label);
                    if(skip)warnings.Add("保留外部改动 "+label);
                    if(ok||skip)Forget(key);else warnings.Add(key+" 待重试");
                }catch{warnings.Add(key+" 待重试");}
            }
        }
        return (restored.Count>0?"已恢复  "+String.Join("、",restored):"无需还原其他设置。")+"  "+String.Join(" · ",warnings);
    }
}

class UploadLimit {
    public static readonly string[] Apps={"steam.exe","EpicGamesLauncher.exe","BaiduNetdisk.exe","Thunder.exe","chrome.exe","msedge.exe"};
    EventWaitHandle stop,ready;
    Process helper;
    public int ExitCode {get{return helper==null?-1:helper.ExitCode;}}
    public bool Active {get{return helper!=null&&!helper.HasExited;}}
    public bool Begin(int index){
        if(index<0||index>=Apps.Length)return false;
        string token=Guid.NewGuid().ToString("N");
        stop=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxStop"+token);
        ready=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxReady"+token);
        using(var self=Process.GetCurrentProcess()){
            helper=Process.Start(new ProcessStartInfo(self.MainModule.FileName,"--limit "+self.Id+" "+index+" "+token){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden});
        }
        for(int i=0;i<80&&Active;i++)if(ready.WaitOne(150))return true;
        stop.Set();return false;
    }
    public void End(){if(stop!=null)stop.Set();}
    internal static bool Policy(string text) {
        string binary=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        string script=@"$ErrorActionPreference='Stop'; Import-Module (Join-Path $PSHOME 'Modules\NetQos\NetQos.psd1'); "+text;
        var info=new ProcessStartInfo(binary,"-NoLogo -NoProfile -NonInteractive -Command \""+script+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory};
        using(var p=Process.Start(info)){if(p==null)return false;
              // This is Flux's own short-lived PowerShell worker, never a user's shell.
              try{if(p.PriorityClass==ProcessPriorityClass.Normal)p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
              if(!p.WaitForExit(12000)){try{p.Kill();p.WaitForExit(1500);}catch{}return false;}
              return p.ExitCode==0;}
    }
    public static int Serve(string[] args){
        int parent,index; Guid token;
        if(args.Length!=4||!Session.Admin||!int.TryParse(args[1],out parent)||!int.TryParse(args[2],out index)||index<0||index>=Apps.Length||!Guid.TryParseExact(args[3],"N",out token))return 2;
        string name="FluxTemp-"+token.ToString("N"),opts=" -PolicyStore ActiveStore -Name '"+name+"'";
        try{
            using(var owner=Process.GetProcessById(parent))
            using(var stop=EventWaitHandle.OpenExisting("Local\\FluxStop"+args[3]))
            using(var ready=EventWaitHandle.OpenExisting("Local\\FluxReady"+args[3])){
                if(owner.HasExited||stop.WaitOne(0))return 2;
                try{
                    if(!Policy("New-NetQosPolicy"+opts+" -AppPathNameMatchCondition '"+Apps[index]+"' -ThrottleRateActionBitsPerSecond 1000000 | Out-Null; if(!(Get-NetQosPolicy"+opts+")){exit 1}"))return 1;
                    ready.Set();
                    for(int i=0;i<28800&&!owner.HasExited&&!stop.WaitOne(1000);i++){}
                }finally{
                    if(!Policy("Remove-NetQosPolicy"+opts+" -Confirm:$false"))throw new InvalidOperationException();
                }
            }
            return 0;
        }catch{return 3;}
    }
}
}
