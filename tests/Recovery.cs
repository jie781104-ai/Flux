using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Threading;
namespace Flux {
static class Recovery {
    static void Ok(bool yes,string label){if(!yes)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static void Main(string[] args){
        var tick=Stopwatch.GetTimestamp();long hz=Stopwatch.Frequency;
        var watchdog=new SamplerRecovery();watchdog.Start();
        Ok(!watchdog.Check(25,true,tick)&&!watchdog.Check(25,false,tick+23*hz)&&!watchdog.Check(25,true,tick+37*hz),"inactive game is not a stall");
        Ok(watchdog.Check(25,true,tick+39*hz)&&!watchdog.Check(25,true,tick+40*hz),"stall requires sustained missing data");
        watchdog.Later();Ok(!watchdog.Ready,"retry backoff");
        var l=new PlayLog{Seen=true,SceneId=8,Live=true,Authorized=true};
        int[] frames=Enumerable.Repeat(4000,990).Concat(Enumerable.Repeat(20000,10)).ToArray();
        l.TrackSlice(frames,tick);l.Practice=true;l.TrackSlice(frames,tick);l.Practice=false;
        l.SceneId=9;l.TrackSlice(new[]{5000},tick);
        Ok(l.Matches.Count==2&&l.Matches[8].Low==50&&l.Matches[9].Count==1&&l.Matches[9].Low<0,"separate scenes and measured 1% low");
        l.Checkpoint(true);
        Ok(l.JournalReady()&&File.Exists(l.JournalPath)&&File.ReadAllText(l.JournalPath).Contains("未结算快照"),"interrupted session readable");
        l.Interruptions++;l.Checkpoint(true);
        Ok(l.JournalReady()&&File.ReadAllText(l.JournalPath).Contains("中断次数 1"),"replace existing checkpoint");
        l.CompleteJournal();
        Ok(SpinWait.SpinUntil(()=>File.Exists(l.JournalPath+".settled"),3000),"settlement takes precedence");
        var s=new Sample{Target="1.1.1.1",Gateway="192.0.2.1",Lan=2,Net=10,Alt=12,Errors=0,Up=3,Scene=new MatchMark{Ready=true,Id=1},Id="test"};
        tick=Stopwatch.GetTimestamp();var watch=new BurstWatch();watch.Tick(s,true);
        for(int i=0;i<16;i++)watch.Observe(2,10,12,false,tick);
        for(int i=0;i<5;i++)watch.Observe(49,50,51,true,tick);
        Ok(!watch.Pressure(s),"router spike is not upload congestion");
        for(int i=0;i<5;i++)watch.Observe(2,50,12,true,tick);
        Ok(!watch.Pressure(s),"single slow probe ignored");
        watch.Observe(2,50,55,true,tick);watch.Observe(2,50,55,true,tick);
        Ok(!watch.Pressure(s),"two isolated samples not enough");
        watch.Observe(2,50,55,true,tick);Ok(watch.Pressure(s),"persistent dual spike enables attribution");
        s.Errors=1;Ok(!watch.Pressure(s),"adapter errors veto short spike action");
        s.Errors=0;watch.Tick(s,false);Ok(!watch.Pressure(s),"pause clears pressure");
        Region.ReadLocations("Best Location - Victoria (10 Gbps)\nHong Kong - Hong Kong - Victoria (10 Gbps)\nCanada East - Toronto - Extra (Pro)\nGermany - Frankfurt - A (Disabled)");
        Ok(Region.Best==3&&Region.Available==8,"provider excludes paid and disabled regions");
        Ok(Region.Change(3,i=>{throw new Exception();},()=>true,()=>{})=="blocked","in-game VPN command blocked");
        Ok(Region.State("Login:     Logged out")=="login","signed out status");
        Ok(Region.Command(3)=="connect HK"&&Region.Command(-1)=="status"&&Region.Command(-2)=="disconnect","fixed provider commands");
        bool invalid=false;try{Region.Command(10);}catch(ArgumentException){invalid=true;}Ok(invalid,"unknown region rejected");
        Ok(Region.State("Login: Logged in\nConnection: Connected to Toronto\nIP: 192.0.2.1")=="on"&&Region.State("Connection: Connected to X (checking the connection)")=="pending"&&Region.State("Connection: Disconnected")=="off","verified vs pending VPN status");
        Ok(Region.ExitCode("ip=192.0.2.1\nloc=CA\n")=="CA","extract only country");
        Ok(!Region.Verified(0,new MemoryStream(new byte[]{1,2,3})),"reject different installer");
        if(args.Contains("--providers"))for(int i=0;i<2;i++)using(var f=File.OpenRead("tools/VpnQA/"+Path.GetFileName(Region.Links[i])))Ok(Region.Verified(i,f),"official installer "+i);
    }
}
}
