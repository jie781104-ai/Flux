using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Linq;
namespace Flux {
// Look for overlapping resource competition before waiting for two full 8 s windows.
// The only actions allowed here are existing, reversible background interventions.
sealed class FightGate {
    [StructLayout(LayoutKind.Sequential)]
    struct Counters {public ulong Reads,Writes,Other,ReadBytes,WriteBytes,OtherBytes;}
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetProcessIoCounters(IntPtr h,out Counters c);
    internal static ulong ReadBytes(Process p){
        Counters c;
        try{return GetProcessIoCounters(p.Handle,out c)?c.ReadBytes:0;}catch{return 0;}
    }
    internal static bool Confirm(double busy,double duration,ulong before,ulong after,bool memoryPressure){
        return duration>=1.5&&duration<=4&&(busy>=duration*.08||
            (memoryPressure&&before>0&&after>=before&&(after-before)/1048576.0>=duration*12));
    }
    int scene=-1,run,sync,launch,wall;
    long stamp,checkAfter,launchAfter;
    public int Reviews;
    public const int Sync=1,Launcher=2,Wallpaper=4;
    public int Inspect(Sample s,bool foreground,bool previousCpuRound,bool recentSlow){
        long hz=Stopwatch.Frequency;
        if(!foreground||!s.Game||s.Scene==null||!s.Scene.Ready||s.Work==null||s.Thermal==1||
            s.Work.Start<s.Scene.From||s.Work.End<=s.Work.Start){
            run=sync=launch=wall=0;return 0;
        }
        if(scene!=s.Scene.Id||s.Tick<=stamp||s.Tick-stamp>hz*5/2){
            if(scene!=s.Scene.Id)checkAfter=launchAfter=0;
            scene=s.Scene.Id;run=sync=launch=wall=0;
        }
        stamp=s.Tick;
        var w=s.Work;
        bool memory=(s.Free>=0&&s.Free<2.5)||w.Faults>=3;
        bool competing=memory||recentSlow||w.Peak>=82||(previousCpuRound&&w.Peak>=65);
        run=competing?run+1:0;
        sync=w.Other[0]>=8||memory&&w.SyncReadMB>=12?sync+1:0;
        launch=w.Other[1]>=15?launch+1:0;
        wall=w.Other[4]>=3?wall+1:0;
        int mask=0;
        if(run>=2&&wall>=2)mask|=Wallpaper;
        if(run>=2&&sync>=2&&stamp>=checkAfter){mask|=Sync;checkAfter=stamp+25*hz;Reviews++;}
        if(launch>=2&&stamp>=launchAfter&&(run>=2||w.Other[1]>=18)){mask|=Launcher;launchAfter=stamp+8*hz;}
        return mask;
    }
}
partial class Desktop {
    void ProtectFight(PlayLog log,Sample s,bool front){
        var bins=log.SceneTrace.Bins;
        bool slow=false;
        if(bins.Count>1){
            var last=bins[bins.Count-2];
            var age=s.Tick-log.SceneTrace.Origin-Stopwatch.Frequency*last.Index;
            slow=age>=0&&age<=4*Stopwatch.Frequency&&last.Total>=800000&&last.Total<=1200000&&
                (last.Severe>=2||last.Slow>=6&&last.Rate<200);
        }
        bool ok=front&&Power.AC&&!manualResume&&!log.Warn&&!finishing&&!ReadOnlyMode&&trial==null&&log.Authorized&&guard!=null;
        bool valid=ok&&yieldApps.IsChecked==true&&s.Scene!=null&&s.Scene.Ready&&s.Work!=null&&s.Work.Start>=s.Scene.From&&s.Thermal!=1&&
            Math.Abs(Stopwatch.GetTimestamp()-s.Work.End)<Stopwatch.Frequency*2;
        bool memory=valid&&(s.Work.Faults>=3||(s.Free>=0&&s.Free<2.5));
        int changed;
        string outcome=relief.Step(s.Work,log.SceneId,valid,valid&&(memory||slow||s.Work.Peak>=82||s.Scene.ThreadLimited&&s.Work.Peak>=65),memory,out changed);
        if(s.Work!=null)s.Work.Helpers=null;
        if(outcome!=""){log.Log(outcome);AddReceipt(outcome);receiptRevision++;}
        for(int i=0;i<changed;i++)log.Mark("background");
        int action=log.Fight.Inspect(s,ok,s.Scene!=null&&s.Scene.ThreadLimited,slow);
        if((action&FightGate.Wallpaper)!=0&&!wallpaperChecked)TryWallpaper(log);
        // Helper decisions above already include two timed samples of the exact PID.
        if((action&FightGate.Sync)!=0&&allowSync.IsChecked==true){
            log.Log("连续检测到游戏负载与同步进程争用，复核 CPU 和读取量。");
            CheckLowClients(log,s.Work.Faults>=3||(s.Free>=0&&s.Free<2.5));
        }
    }
}
}
