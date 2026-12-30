using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace Flux{
static class Pacing{
 static void Require(bool test,string why){if(!test)throw new Exception(why);}
 static void Benchmark(){
    const int size=100000;
    var a=new Capture();
    a.Parse("Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,Dropped,QPCTime,MsBetweenPresents,MsInPresentAPI,MsUntilRenderComplete,MsUntilDisplayed,MsBetweenDisplayChange");
    string[] rows=Enumerable.Range(0,500).Select(i=>"game.exe,4321,0x000ABC,DXGI,0,0,0,Hardware: Independent Flip,0,"+(90000000000L+40000L*i)+",4.000,0.2,2.441,1.5,3.846").ToArray();
    for(int i=0;i<500;i++)a.Parse(rows[i]);
    var watch=Stopwatch.StartNew();int start=GC.CollectionCount(0);
    for(int i=0;i<size;i++)a.Parse(rows[i%500]);
    Console.WriteLine("100k parse ms="+watch.Elapsed.TotalMilliseconds.ToString("0.0")+" gen0="+(GC.CollectionCount(0)-start));
    Require(a.Parsed==size+500,"parsed");
 }
 static bool Feed(Adaptive a,ref int t,int frame=4000,double cpu=94,double gpu=50,double free=5,int thermal=0,bool ac=true,double thread=-1){
    var v=Enumerable.Repeat(frame,1000000/frame).ToArray();
    bool fired=false;
    for(int i=0;i<8;i++){
        long tick=Stopwatch.Frequency*(long)++t;
        var s=new Sample{Tick=tick,Id="A",Hot=cpu,GameGpu=gpu,Free=free,Thermal=thermal,Game=true,Total=16};
        if(thread>=0)s.Work=new ThreadWindow{Peak=thread};
        fired|=a.Push(v,tick,s,ac);
    }
    return fired;
 }
 static Adaptive Ready(ref int t){
    var a=new Adaptive();
    Require(!Feed(a,ref t)&&Feed(a,ref t)&&a.Armed&&a.Kind=="CPU 竞争风险","two foreground windows");
    Require(!Feed(a,ref t),"grace");
    return a;
 }
 static void AdaptiveChecks(){
    int t=0;
    var a=new Adaptive();
    Feed(a,ref t);Feed(a,ref t);
    for(int i=0;i<6;i++)Require(!Feed(a,ref t,5000),"no rollback without an intervention");
    var linkEvents=new List<Sample>{new Sample{Id="A",Tick=Stopwatch.Frequency},new Sample{Id="",Tick=2*Stopwatch.Frequency}};
    var stub=new Trace{Origin=Stopwatch.Frequency};
    stub.Bins.Add(new Second{Index=2,Severe=1});
    Require(Adaptive.Correlate(linkEvents,stub).Contains("其中 1 次"),"exit loss and slow frame correlation");
    Require(Adaptive.Correlate(linkEvents,new Trace()).Contains("其中 0 次"),"missing frames are not evidence");
    a=Ready(ref t);
    Require(!Feed(a,ref t,5000)&&!Feed(a,ref t,5000)&&!Feed(a,ref t),"brief fight should recover");
    for(int i=0;i<4;i++)Require(!Feed(a,ref t,5000,95,97),"mismatched GPU");
    Require(!Feed(a,ref t,5000)&&!Feed(a,ref t,5000),"wait for sustained change");
    Require(!Feed(a,ref t,5000)&&!Feed(a,ref t,5000),"no performance rollback");
    a=new Adaptive();
    Require(!Feed(a,ref t,4000,55,96)&&Feed(a,ref t,4000,55,96)&&a.Kind.Contains("GPU"),"GPU branch");
    a=new Adaptive();
    Require(!Feed(a,ref t,4000,95,30,1)&&Feed(a,ref t,4000,95,30,1)&&a.Kind.Contains("内存"),"memory branch");
    a=new Adaptive();
    for(int i=0;i<4;i++){
        Require(!Feed(a,ref t,4000,93,-1),"missing GPU");
        Require(!Feed(a,ref t,4000,93,12,5,1),"thermal guard");
        Require(!Feed(a,ref t,4000,60,30),"stable");
        Require(!Feed(a,ref t,4000,93,20,6,0,false),"battery");
    }
    a=Ready(ref t);
    for(int i=0;i<8;i++)Require(!Feed(a,ref t,5000,93,20,6,1),"thermal signal does not end session");
    a=new Adaptive();
    var timer=Stopwatch.StartNew();
    for(int i=0;i<180;i++){Feed(a,ref t);}
    Require(a.Windows==180,"sustained sampling");
    Console.WriteLine("Adaptive checks passed. 360k synthetic frames including input generation ms="+timer.Elapsed.TotalMilliseconds.ToString("0.00"));
 }
 static void MeterChecks(){
    var meter=new ThreadMeter();
    int pid=Process.GetCurrentProcess().Id;
    Require(meter.Read(pid)==null,"first process sample needs baseline");
    var timer=Stopwatch.StartNew();
    while(timer.ElapsedMilliseconds<850)System.Threading.Thread.SpinWait(1000);
    var tick=Stopwatch.StartNew();
    var w=meter.Read(pid);
    var elapsed=tick.Elapsed.TotalMilliseconds;
    Require(w!=null&&w.Peak>=50&&w.Peak<=100&&w.Game>=w.Peak-5&&w.Faults>=0,"known busy thread");
    Console.WriteLine("thread peak="+w.Peak.ToString("0.0")+"% game="+w.Game.ToString("0.0")+"% hard faults/s="+w.Faults.ToString("0.0")+" snapshot ms="+elapsed.ToString("0.00"));
    System.Threading.Thread.Sleep(810);
    var quiet=meter.Read(pid);
    Require(quiet!=null&&quiet.Peak<30,"quiet process sample");
    Require(meter.Read(0)==null&&meter.Read(pid)==null,"no stale game baseline");
    var log=new PlayLog();
    long hz=Stopwatch.Frequency;
    log.Trace.Origin=hz;
    for(int i=1;i<=16;i++){
        var sample=new ThreadWindow{Start=i*hz,End=(i+1)*hz,Peak=i<=8?94:62,Game=305,Faults=2};
        sample.Other[2]=11;
        log.During.Add(new Sample{Work=sample});
        log.Trace.Bins.Add(new Second{Index=i-1,Total=1000000,Frames=i<=8?163:212,Worst=12000});
    }
    string report=ThreadMeter.Describe(log,true);
    Require(report.Contains("P95 94%")&&report.Contains("P95 62%")&&report.Contains("Browsers"),"two rate bands");
    log.Trace.Bins[0].Worst=300000;
    Require(!ThreadMeter.Describe(log,false).Contains("P95 94%"),"exclude stalled windows");
 }
 static void SceneChecks(){
    long hz=Stopwatch.Frequency;
    var m=new MatchReader();
    DateTime now=new DateTime(2026,1,1,2,0,0,DateTimeKind.Utc);
    Action<string,int> parse=(line,t)=>m.Parse("[2026.01.01-01.00.00:000]"+line,hz*t,now.AddHours(-2),now);
    string pattern="LogMapLoadModel: Update: [Map Name: NAME |] [Local World: TRUE |] [Match Setup: TRUE |] [Map Ready: TRUE |] [Map Complete: FALSE |]";
    var log=new PlayLog();
    foreach(string name in new[]{"MainMenuV2","Init","CharacterSelectPersistentLevel",""}){
        parse(pattern.Replace("NAME",name),1);log.SetScene(m.Snapshot(hz*30));
        Require(!log.Live&&!log.Accept(null,hz*30,1000000),"exclude menu and selection");
    }
    parse(pattern.Replace("Map Ready: TRUE","Map Ready: FALSE"),34);
    Require(!m.Snapshot(50*hz).Ready,"loading");
    parse(pattern,51);Require(!m.Snapshot(55*hz).Ready,"settling");
    var s=new Sample{Scene=m.Snapshot(56*hz),Game=true,Tick=56*hz};log.SetScene(s.Scene);
    Require(log.Live&&!log.Accept(s,56*hz,1000000)&&log.Accept(s,57*hz,1000000),"exclude cross-boundary frames");
    parse("::OnRoundEnded",58);
    Require(!m.Snapshot(60*hz).Ready&&m.Snapshot(62*hz).Ready,"round guard");
    parse(pattern.Replace("Map Complete: FALSE","Map Complete: TRUE"),65);
    parse("LogAresNetDriver: Printing NetDriver Stats",66);
    foreach(var line in new[]{"  -> InTotalPackets: 205"," -> InTotalPacketsLost: 3 (1.46%)","  -> InOutOfOrderPackets: 1"})m.Parse(line,66*hz,now,now);
    var result=m.Snapshot(67*hz);log.SetScene(result);
    Require(!log.Live&&result.Lost==3&&result.Inbound==205&&result.Order==1,"post-game totals");
    parse(pattern.Replace("NAME","RangeV2"),70);
    log.SetScene(m.Snapshot(81*hz));Require(log.Practice&&log.Live&&log.SceneTrace!=log.Trace,"practice separation");
    log=new PlayLog{SceneId=7,Live=true};
    Require(log.Audit(false).Contains("缺少可比")&&!log.Delta().Contains("%"),"no unsupported gain");
    for(int i=0;i<3;i++)log.Coach.Samples.Add(new Adaptive.Window{Scene=7,Link="A",Adapter="A",Hot=90,Gpu=45,Free=5,Low=i==0?200:130,Severe=i,Start=(2+8*i)*hz,End=(10+8*i)*hz});
    log.Mark("cpu",10*hz);
    Require(log.Audit(false).Contains("持续恶化 1")&&log.Live,"only flag paired impact after play");
    log.Coach.Samples[1].Scene=8;
    Require(log.Audit(false).Contains("缺少可比"),"do not compare maps");
    log.Mark("upload",70*hz);
    for(int i=58;i<=82;i++)log.During.Add(new Sample{Scene=new MatchMark{Ready=true,Id=7},Tick=i*hz,Id="A",Target="A",Lan=2,Net=i<70?21:88,Alt=i<70?22:92});
    Require(log.Audit(false).Contains("延迟升高 1"),"network association only");
    log.Quiet=true;
    Require(log.Audit(false).Contains("缺少可比"),"quiet sessions");
    Require(GameQos.TargetRate(.3)==512000&&GameQos.TargetRate(2)==1200000&&GameQos.TargetRate(10)==4000000,"upload bounds");
    var network=Enumerable.Range(1,30).Select(i=>new Sample{Tick=i*hz,Id="a",Gateway="g",Target="p",Lan=2,Net=i>26?70:20,Alt=i>26?72:22,Up=i>26?3:0}).ToList();
    Require(new LinkWatch(network).Pressure,"sustained upload with dual delay");
    foreach(var item in network.Skip(26))item.Lan=58;
    Require(!new LinkWatch(network).Pressure,"do not throttle overlapping LAN spike");
    foreach(var item in network)item.Lan=-1;
    Require(!new LinkWatch(network).Pressure,"missing local comparison");
    var trials=Enumerable.Range(0,6).Select(i=>new Trial{Mode=i/3,Avg=200+20*(i/3),Low=100-10*(i/3)}).ToArray();
    Require(!Trial.Compare(trials.Take(5)).Contains("差值")&&Trial.Compare(trials).Contains("+10")&&Trial.Compare(trials).Contains("-10"),"3+3 measured differences");
    Console.WriteLine("PASS phase, post-game review, upload bounds and measured comparisons");
 }
 static void Replay(){
    string file=Environment.GetEnvironmentVariable("FLUX_MATCH_REPLAY");
    if(String.IsNullOrEmpty(file))return;
    var m=new MatchReader();long hz=Stopwatch.Frequency,tick=0;
    DateTime first=DateTime.MinValue;
    int ready=0;
    foreach(string line in System.IO.File.ReadLines(file)){
        DateTime dt;
        if(line.Length>=25&&line[0]=='['&&DateTime.TryParseExact(line.Substring(1,23),"yyyy.MM.dd-HH.mm.ss:fff",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out dt)){
            tick=(long)(dt.TimeOfDay.TotalSeconds*hz);
        }
        m.Parse(line,tick,DateTime.MinValue,new DateTime(2090,1,1));
        var mark=m.Snapshot(tick);
        if(mark.Ready&&!mark.Practice&&first==DateTime.MinValue)first=DateTime.MinValue.AddSeconds(mark.From/(double)hz);
        if(mark.Ready)ready++;
    }
    var end=m.Snapshot(tick);
    Console.WriteLine("REPLAY first active UTC "+first.ToString("HH:mm:ss.fff")+" packets="+end.Inbound+" lost="+end.Lost+" reordered="+end.Order+" sessions="+end.Connections);
    Require(ready>0&&end.Inbound>0,"missing markers");
 }
 public static void Main(){
    SceneChecks();Replay();
    MeterChecks();
    AdaptiveChecks();
    var processCpu=new Adaptive();int time=0;
    Require(!Feed(processCpu,ref time,thread:30)&&!Feed(processCpu,ref time,thread:30),"unrelated busy core");
    Require(!Feed(processCpu,ref time,cpu:65,thread:95)&&Feed(processCpu,ref time,cpu:65,thread:95),"migrating hot game thread");
    var bins=new List<Second>();
    var swings=Enumerable.Range(0,17).Select(i=>new Second{Index=i,Total=1000000,Frames=i%2==0?165:224,Slow=3,Severe=0,Gpu=22,Free=3}).ToList();
    var episodes=new LowRun();
    Require(episodes.Read(swings.Take(9).ToList())==0&&episodes.Read(swings)==1&&episodes.Reviews==1,"two blocks of intermittent dips");
    swings[10].Thermal=1;
    Require(new LowRun().Read(swings)==0,"hot block excluded");
    swings[10].Thermal=0;swings[10].Worst=300000;
    Require(new LowRun().Read(swings)==0,"break between repeated dips");
    foreach(var item in swings){item.Worst=7000;item.Slow=0;}
    Require(new LowRun().Read(swings)==0,"benign frame cap");
    var checkLow=new LowRun();
    for(int i=0;i<17;i++)bins.Add(new Second{Index=i,Total=1000000,Frames=162,Slow=9,Severe=1,Gpu=16,Free=4});
    Require(checkLow.Read(bins)==1&&checkLow.Longest==16,"sustained low despite available GPU");
    checkLow.Watching=true;
    for(int i=17;i<41;i++)bins.Add(new Second{Index=i,Total=1000000,Frames=120,Slow=20,Severe=3,Gpu=16,Free=4});
    Require(checkLow.Read(bins)==0&&checkLow.Checks==3&&checkLow.Dips==1,"low load local regression");
    var batches=new Adaptive();
    var sensors=new List<Sample>();
    for(int i=1;i<=8;i++)sensors.Add(new Sample{Tick=i*Stopwatch.Frequency,Hot=92,GameGpu=15,Free=4,Game=true});
    batches.Push(Enumerable.Repeat(5000,1600).ToArray(),sensors.Last().Tick,sensors.Last(),true,sensors);
    Require(batches.Windows==1,"delayed sensor alignment");
   for(int i=0;i<5;i++)Benchmark();
#if NINE
   var read=new Capture();
   read.Parse("Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,Dropped,QPCTime,MsBetweenPresents");
   var reference=new List<double>();
   for(int i=1;i<=4000;i++){
      var val=(i*37%9999+1)/1000.0;
      string ms=val.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);
      reference.Add(double.Parse(ms,System.Globalization.CultureInfo.InvariantCulture));
      read.Parse("VALORANT-Win64-Shipping.exe,1,123,DXGI,0,0,0,"+(i%2==0?"Unknown":"Flip")+",0,"+(900000000000L+i)+","+ms);
   }
   read.Parse("game,1,123,DXGI,0,0,0,Flip,1,900000004001,1.23e-1");reference.Add(0.123);
   foreach(var bad in new[]{"-1","NaN","Infinity",".","1.2.3","0","", "bad"})
       read.Parse("game,1,123,DXGI,0,0,0,Flip,0,900000004002,"+bad);
   var parsed=read.Report().Main;
   Require(parsed.Select(x=>x.Ms).SequenceEqual(reference)&&parsed[0].Dropped==0&&parsed[1].Dropped==-1&&parsed.Last().Dropped==1&&parsed.Last().Tick==900000004001L,"timing parity");
   var traffic=new List<Flow>{new Flow{App="steam",Up=8}};
   var qos=new GameQos();
   for(int i=0;i<8;i++)Require(qos.Detect(traffic,false)==-1,"no policy on healthy connection");
   Require(qos.Detect(traffic,true)==0,"sustained transfer plus pressure");
   Require(new GameQos().Detect(traffic,true)==-1,"one sample");
   var oneChain=new List<Frame>{new Frame{Chain="one"},new Frame{Chain="one"}};
   Require(Object.ReferenceEquals(Capture.PrimaryChain(oneChain),oneChain),"single chain allocation");
   var mixed=new List<Frame>{new Frame{Chain="B"},new Frame{Chain="A"},new Frame{Chain="A"},new Frame{Chain="B"}};
   Require(Capture.PrimaryChain(mixed).SequenceEqual(new[]{mixed[0],mixed[3]}),"tie order");
   mixed.Add(new Frame{Chain="A"});
   Require(Capture.PrimaryChain(mixed).SequenceEqual(new[]{mixed[1],mixed[2],mixed[4]}),"majority chain");
   var record=new FrameLog();
   record.Add(Enumerable.Repeat(2000,1000).ToArray(),null);
   Require(record.Low==500&&record.Tail(1000)==500,"tail");
   record.Add(new[]{30000,30000},null);
   Require(record.Low<500&&Math.Abs(record.Tail(1000)-100.0/3)<.0001,"tail invalidation");
   var windows=new Trace();double rate;
   foreach(int i in new[]{0,1,2,3,6,7,8,9,10})windows.Bins.Add(new Second{Index=i,Frames=i<6?10:200,Total=1000000});
   Require(Desktop.WeakestWindow(windows,out rate)==6&&rate==200,"no joining time gaps");
   windows.Bins[7].Total=401000;
   Require(Desktop.WeakestWindow(windows,out rate)<0,"skip partial seconds");
   var pass=new PassiveLink();
   foreach(var id in new[]{"a","a","","","a","b","b"})pass.Observe(new Sample{Id=id,Errors=1});
   Require(pass.gaps==1&&pass.changes==1&&pass.errors==2,"passive route transitions");
   Require(PassiveLink.ByDefault(null)&&PassiveLink.ByDefault(1)&&!PassiveLink.ByDefault(0),"existing preference");
   Console.WriteLine("PASS quiet defaults, passive link, rolling low, swap chains and tail cache");
   var missing=new List<Sample>();
   for(int i=0;i<32;i++)missing.Add(new Sample{Id="wlan",Gateway="g",Target="p",Wifi=true,Net=-1,Alt=-1,Lan=i<2?-1:3});
   var network=new PacketHealth(missing);
   Require(network.Common==32&&network.Local==2&&!network.Message.Contains("优先对比网线"),"mixed probe misses");
   foreach(var row in missing)row.Target="";
   Require(!new LinkWatch(missing).Pressure&&new PacketHealth(missing).Common==0,"paused");
   Require(new PlayLog{Quiet=true}.Network().Contains("未计算丢包率"),"paused receipt");
   Console.WriteLine("4001 frame timings, parser rejection, healthy traffic, congestion gate and missing-probe cases PASS");
   var f=new List<Frame>{new Frame{Ms=3.5,Tick=1},new Frame{Ms=49.125,Tick=2,Dropped=1},new Frame{Ms=2.111,Tick=3,Dropped=0}};
   Require(FrameBatch.Encode(f,0,3)=="F|3|3500,49125,2111|?10","encoding");
   Require(FrameBatch.Parse("1,,3",3)==null&&FrameBatch.Parse("3500,49125,2111",3).SequenceEqual(new[]{3500,49125,2111}),"batch");
   var t=new Trace{Profile="extreme"};
   long hz=Stopwatch.Frequency;
   var nearby=new List<Sample>();
   for(int i=0;i<120;i++){
      var us=Enumerable.Repeat(4000,250).ToList();
      if(i==65||i==66){us.RemoveRange(0,15);us[0]=64000;}
      var s=new Sample{Tick=hz*(10+i),Hot=61,GameGpu=i==65?98:22,Free=5,Id="fixture",Target="fixture",Net=i==60?-1:12};
      nearby.Add(s);t.Push(us.ToArray(),hz*(11+i),nearby,false,"",s);
   }
   var m=MatchStats.Analyze(t);
   Require(m.frames==29970&&m.severe==2&&m.events.Length==1&&m.events[0].at==65&&m.events[0].clue=="gpu","cluster");
   Require(m.probes==120&&m.missing==0.83&&m.tail<m.low&&m.low<m.fps,"metrics");
   var path=TraceStore.Save(t,"trial");var restored=TraceStore.Recent("trial");
   Require(restored.Tail==t.Tail&&restored.Profile=="extreme"&&restored.Bins[0].Free==5,"v2 roundtrip");
   Console.WriteLine("Cluster / tail / missing probes / replay PASS");
   var real=TraceStore.Recent("game");
   if(real!=null){
     var data=MatchStats.Analyze(real);
     Console.WriteLine("Replay frames="+data.frames+" events="+data.events.Length+" low="+data.low+" tail="+data.tail);
   }
   int limit;BoardSensor.Read(out limit);System.Threading.Thread.Sleep(1300);
   Console.WriteLine("Driver sample: "+BoardSensor.Read(out limit)+" C, thermal="+limit);
#endif
 }
}
}
