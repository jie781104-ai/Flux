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
    int wallId,steadyWall;
    long wallBorn;
    public int WallRequests;
    public int TargetPid {get{return wallId;}}
    public long TargetBorn {get{return wallBorn;}}
    long stamp,checkAfter,launchAfter;
    public int Reviews;
    public const int Sync=1,Launcher=2,Wallpaper=4;
    public int Inspect(Sample s,bool foreground,bool previousCpuRound,bool recentSlow){
        long hz=Stopwatch.Frequency;
        if(!foreground||!s.Game||s.Scene==null||!s.Scene.Ready||s.Work==null||s.Thermal==1||
            s.Work.Start<s.Scene.From||s.Work.End<=s.Work.Start){
            run=sync=launch=wall=steadyWall=wallId=0;wallBorn=0;return 0;
        }
        if(scene!=s.Scene.Id||s.Tick<=stamp||s.Tick-stamp>hz*5/2){
            if(scene!=s.Scene.Id)checkAfter=launchAfter=0;
            scene=s.Scene.Id;run=sync=launch=wall=steadyWall=wallId=0;wallBorn=0;
        }
        stamp=s.Tick;
        var w=s.Work;
        bool memory=(s.Free>=0&&s.Free<2.5)||w.Faults>=3;
        bool competing=memory||recentSlow||w.Peak>=82||(previousCpuRound&&w.Peak>=65);
        run=competing?run+1:0;
        sync=w.Other[0]>=8||memory&&w.SyncReadMB>=12?sync+1:0;
        launch=w.Other[1]>=15?launch+1:0;
        wall=w.Other[4]-w.WallpaperUi>=3?wall+1:0;
        int mask=0;
        // The renderer on an otherwise idle desktop often uses 1-3% of one CPU.
        // Only target the same active renderer over three adjacent samples while
        // a foreground non-practice game is hot. Never suspend the settings UI.
        bool early=!s.Scene.Practice&&w.WallPid>0&&w.WallBorn>0&&w.WallCpu>=1&&
            ((memory&&w.Peak>=80)||w.RepeatedHot&&(recentSlow||w.Peak>=90));
        steadyWall=early?(wallId==w.WallPid&&wallBorn==w.WallBorn?steadyWall+1:1):0;
        wallId=w.WallPid;wallBorn=w.WallBorn;
        if((run>=2&&wall>=2||steadyWall>=3)&&!s.Scene.Practice){
            if(steadyWall==3||wall==2)WallRequests++;
            mask|=Wallpaper;
        }
        if(run>=2&&sync>=2&&stamp>=checkAfter){mask|=Sync;checkAfter=stamp+25*hz;Reviews++;}
        if(launch>=2&&stamp>=launchAfter&&(run>=2||w.Other[1]>=18)){mask|=Launcher;launchAfter=stamp+8*hz;}
        return mask;
    }
}
partial class Desktop {
    void ProtectFight(PlayLog log,Sample s,bool front,bool foregroundDuringBreak=false){
        var bins=log.SceneTrace.Bins;
        bool slow=false;
        if(bins.Count>1){
            var last=bins[bins.Count-2];
            var age=s.Tick-log.SceneTrace.Origin-Stopwatch.Frequency*last.Index;
            slow=log.SceneTrace.Origin+Stopwatch.Frequency*last.Index>=log.From&&age>=0&&age<=4*Stopwatch.Frequency&&last.Total>=800000&&last.Total<=1200000&&
                (last.Severe>=2||last.Slow>=6&&last.Rate<log.Low.Target||last.Slow>=8&&last.Rate>=log.Low.Target&&last.Worst>=13000||last.Severe>0&&last.Worst>=25000&&last.Worst<250000);
        }
        // Ordinary-user process yield is independent of the privileged capture service.
        // The elevated path is still mandatory for EPP, pausing clients, and traffic control.
        bool local=front&&Power.AC&&!manualResume&&!finishing&&!ReadOnlyMode&&!demo&&trial==null;
        bool ok=local&&!log.Warn&&log.Authorized&&guard!=null;
        bool fresh=local&&s.Work!=null&&Math.Abs(Stopwatch.GetTimestamp()-s.Work.End)<Stopwatch.Frequency*2;
        log.Budget.Observe(s,local&&(s.Work==null||fresh),slow);
        bool valid=fresh&&yieldApps.IsChecked==true&&s.Scene!=null&&s.Scene.Ready&&s.Work.Start>=s.Scene.From&&s.Thermal!=1;
        bool memory=valid&&log.Budget.Memory;
        if(ok&&fresh&&log.Budget.Request&&!log.CpuRequested){
            log.CpuRequested=true;guard.RequestCpu();
            string why="游戏线程持续繁忙且伴随慢帧或上回合线程受限，提前核对插电性能偏好。";
            log.Log(why);AddReceipt(why);receiptRevision++;
        }
        if(ok&&fresh&&!log.Practice&&s.Thermal!=1&&log.ShortTest!=0&&!log.ShortRequested&&
            (log.ShortTest==1?log.Budget.DeepDue:slow)&&s.Tick-log.From>10*Stopwatch.Frequency){
            log.ShortRequested=true;guard.RequestProbe();
            log.Log("检测到慢帧，按本次选择请求 8 秒短测。仅在本机留存汇总。");
        }
        int changed;
        relief.UseEco=ecoYield.IsChecked==true;
        relief.UseMemory=memoryYield.IsChecked==true;
        bool allowHold=(local||foregroundDuringBreak&&Power.AC&&!manualResume&&!finishing&&!ReadOnlyMode&&!demo&&trial==null)&&yieldApps.IsChecked==true;
        int recentBursts=relief.BurstActions;
        int ecoBefore=relief.EcoActions,memBefore=relief.MemoryActions,earlyBefore=relief.FasterStarts,heldBefore=relief.Breaks;
        string outcome="";
        changed=0;
        if(!relief.Bridge(s,allowHold,valid))
            outcome=relief.Step(s.Work,log.SceneId,valid,valid&&log.Budget.Pressured,memory,out changed);
        if(!log.Practice){
            log.Budget.VerifiedBursts+=relief.BurstActions-recentBursts;
            log.Economy+=relief.EcoActions-ecoBefore;
            log.MemoryYields+=relief.MemoryActions-memBefore;
            log.EarlyYields+=relief.FasterStarts-earlyBefore;
            log.YieldBridges+=relief.Breaks-heldBefore;
        }
        if(s.Work!=null)s.Work.Helpers=null;
        if(outcome!=""){log.Log(outcome);AddReceipt(outcome);receiptRevision++;}
        for(int i=0;i<changed;i++)log.Mark("background");
        int action=log.Fight.Inspect(s,ok,s.Scene!=null&&s.Scene.ThreadLimited,slow);
        if((action&FightGate.Wallpaper)!=0&&yieldApps.IsChecked==true&&!wallpaperChecked&&log.Fight.TargetPid>0)
            TryWallpaper(log,log.Fight.TargetPid,log.Fight.TargetBorn);
        // Helper decisions above already include two timed samples of the exact PID.
        if((action&FightGate.Sync)!=0&&allowSync.IsChecked==true){
            log.Log("连续检测到游戏负载与同步进程争用，复核 CPU 和读取量。");
            CheckLowClients(log,s.Work.Faults>=3||(s.Free>=0&&s.Free<2.5));
        }
    }
}
}
