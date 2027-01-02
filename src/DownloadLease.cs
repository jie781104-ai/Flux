using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
namespace Flux {
// Separately opted in. No browser, game, voice, sync, service or launcher.
// State-change handles are temporary; no termination, startup edit or driver.
sealed class DownloadLease {
    readonly GamePause pause=new GamePause(true);
    readonly object gate=new object();
    System.Threading.Timer expiry;
    string timedNotice="";
    int revision;
#if QA
    public int ExpiryMs=25000;
#else
    const int ExpiryMs=25000;
#endif
    long until,cool;
    int scene=-1;
    string currentLink="",name="";
    public bool JustApplied;
    public bool Active{get{lock(gate)return pause.ActiveCount>0;}}
    static string Relative(string app){
        switch((app??"").ToLowerInvariant()){
            case "qbittorrent":return @"qBittorrent\qbittorrent.exe";
            case "fdm":return @"Free Download Manager\fdm.exe";
            case "idman":return @"Internet Download Manager\IDMan.exe";
#if QA
            case "fluxwindowfixture":return "FluxWindowFixture.exe";
#endif
            default:return "";
        }
    }
    public static bool Known(string app){return Relative(app).Length>0;}
    public static bool Verify(Process p){
        if(!GamePause.Supported||p.HasExited||p.MainWindowHandle!=IntPtr.Zero)return false;
        var path=p.MainModule.FileName;var relative=Relative(p.ProcessName);
        if(relative=="")return false;
#if QA
        return relative=="FluxWindowFixture.exe"&&path==Path.Combine(AppDomain.CurrentDomain.BaseDirectory,relative);
#else
        return new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}.Any(k=>{
            var root=Environment.GetFolderPath(k);
            return !String.IsNullOrEmpty(root)&&String.Equals(Path.Combine(root,relative),path,StringComparison.OrdinalIgnoreCase);
        });
#endif
    }
    public string Release(){
        lock(gate){
            string result=timedNotice;timedNotice="";
            return result+ReleaseNow();
        }
    }
    string ReleaseNow(){
        revision++;
        if(expiry!=null){expiry.Dispose();expiry=null;}
        if(!pause.Pending)return "";
        var note=pause.Release();
        return "已释放 "+name+" 的下载保护 · "+note;
    }
    public string Step(Sample s,bool allow,string app){
        lock(gate){
            string old=timedNotice;timedNotice="";
            return old+Advance(s,allow,app);
        }
    }
    string Advance(Sample s,bool allow,string app){
        JustApplied=false;
        bool live=allow&&s!=null&&s.Game&&s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice&&s.Target!=""&&s.Gateway!=""&&
            s.Id!=""&&s.Errors==0&&!s.Tunnel&&s.Lan>=0&&(!s.Wifi||s.Signal<0&&s.Signal>=-70);
        if(Active){
            if(!live||s.Tick>=until||scene!=s.Scene.Id||currentLink!=s.Link)return Release();
            return "";
        }
        if(!live||s.Tick<cool||!Known(app)||!GamePause.Supported)return "";
        cool=s.Tick+30*Stopwatch.Frequency;
        try{
            var candidates=Process.GetProcessesByName(app);
            try{
                if(candidates.Length!=1)return "";
                var p=candidates[0];
                if(!Verify(p))return "";
                var member=new ProcMember{Id=p.Id,Boot=p.StartTime,Name=p.ProcessName,CanPause=true};
                pause.Queue(new[]{member});
                pause.Update(true);
                if(!Active)return "未能暂停后台下载器，已跳过。";
                scene=s.Scene.Id;currentLink=s.Link;name=member.Name;
                until=s.Tick+25L*Stopwatch.Frequency;cool=until+45L*Stopwatch.Frequency;
                int id=++revision;
                // Independent of UI or sensor progress. The handle also closes on process exit.
                expiry=new System.Threading.Timer(delegate{
                    lock(gate)if(revision==id)timedNotice=ReleaseNow();
                },null,ExpiryMs,System.Threading.Timeout.Infinite);
                JustApplied=true;
                return "持续下载与双公网排队同时出现，已暂停隐藏的 "+name+"，最多 25 秒。";
            }finally{foreach(var p in candidates)p.Dispose();}
        }catch{Release();return "";}
    }
}
}
