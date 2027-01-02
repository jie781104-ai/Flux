using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Flux {
// This optional Windows 11 state object belongs to Flux. Closing its last
// handle releases only our suspension, even if Flux exits unexpectedly.
sealed class GamePause {
    [DllImport("ntdll.dll")] static extern int NtCreateProcessStateChange(out SafeFileHandle state,uint access,IntPtr attributes,SafeFileHandle process,uint reserved);
    [DllImport("ntdll.dll")] static extern int NtChangeProcessState(SafeFileHandle state,SafeFileHandle process,int action,IntPtr data,ulong length,ulong reserved);
    [DllImport("kernel32.dll")] static extern SafeFileHandle OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string module);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr module,string name);
    static bool Available(){
        var n=GetModuleHandle("ntdll.dll");
        return n!=IntPtr.Zero&&GetProcAddress(n,"NtCreateProcessStateChange")!=IntPtr.Zero&&GetProcAddress(n,"NtChangeProcessState")!=IntPtr.Zero;
    }
    public static readonly bool Supported=Available();
    public static bool Candidate(Process p){
        if(!Supported||p.MainWindowHandle!=IntPtr.Zero)return false;
        try{
            string name=p.ProcessName.ToLowerInvariant();
            switch(name){
#if QA
            case "fluxwindowfixture":return p.MainModule.FileName==Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FluxWindowFixture.exe")||p.MainModule.FileName==Path.GetFullPath("tests/FluxWindowFixture.exe");
#endif
            case "onedrive":case "phoneexperiencehost":case "yourphone":case "nvidia app":case "wallpaper32":case "wallpaper64":break;
            default:return false;
            }
            var file=p.MainModule.FileName.ToLowerInvariant();
            var pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).ToLowerInvariant();
            var x86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).ToLowerInvariant();
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).ToLowerInvariant();
            if(name=="onedrive")return file==pf+@"\microsoft onedrive\onedrive.exe"||file==x86+@"\microsoft onedrive\onedrive.exe"||file==local+@"\microsoft\onedrive\onedrive.exe";
            if(name=="phoneexperiencehost"||name=="yourphone")return file.StartsWith(pf+@"\windowsapps\microsoft.yourphone_",StringComparison.Ordinal)&&file.Contains(@"__8wekyb3d8bbwe\");
            if(name=="nvidia app")return file.StartsWith(pf+@"\nvidia corporation\nvidia app\",StringComparison.Ordinal);
            return file.EndsWith(@"\steamapps\common\wallpaper_engine\"+name+".exe",StringComparison.Ordinal);
        }catch{return false;}
    }
    readonly bool downloadOnly;
    public GamePause(bool downloads=false){downloadOnly=downloads;}
    readonly List<ProcMember> waiting=new List<ProcMember>();
    readonly Dictionary<int,SafeFileHandle> active=new Dictionary<int,SafeFileHandle>();
    public int ActiveCount{get{return active.Count;}}
    public bool Pending{get{return waiting.Count+active.Count>0;}}
    public bool Has(int id){return active.ContainsKey(id)||waiting.Any(x=>x.Id==id);}
    public string Status="";
    public void Queue(IEnumerable<ProcMember> members){
        foreach(var m in members)if(m.CanPause&&!Has(m.Id))waiting.Add(m);
        Status="已预约 "+String.Join("、",waiting.Select(x=>x.Name).Distinct())+"，仅在本次游戏期间暂停。";
    }
    public string Update(bool playing){
        if(!playing)return active.Count>0?Release():null;
        if(waiting.Count==0)return null;
        var results=new List<string>();
        foreach(var m in waiting){
            bool ok=false;
            try{
                using(var me=Process.GetCurrentProcess())
                using(var handle=OpenProcess(0xA00,false,m.Id))
                using(var p=Process.GetProcessById(m.Id)){
                    if(!handle.IsInvalid&&p.SessionId==me.SessionId&&p.StartTime==m.Boot&&p.ProcessName==m.Name&&(downloadOnly?DownloadLease.Verify(p):Candidate(p))){
                        SafeFileHandle token;
                        int status=NtCreateProcessStateChange(out token,1,IntPtr.Zero,handle,0);
                        try{
                            if(status>=0&&!token.IsInvalid&&NtChangeProcessState(token,handle,0,IntPtr.Zero,0,0)>=0){
                                active.Add(m.Id,token);token=null;ok=true;
                            }
                        }finally{if(token!=null)token.Dispose();}
                    }
                }
            }catch(Exception){ }
            results.Add(m.Name+" #"+m.Id+(ok?" 已暂停":" 未处理（已变化、正在使用或无权限）"));
        }
        waiting.Clear();return Status=String.Join("  ·  ",results);
    }
    public string Release(){
        if(!Pending)return null;
        int count=active.Count;waiting.Clear();
        foreach(var t in active.Values)t.Dispose();
        active.Clear();return Status=count==0?"已取消后台预约。":"已解除 "+count+" 个进程的临时暂停。";
    }
}
}
