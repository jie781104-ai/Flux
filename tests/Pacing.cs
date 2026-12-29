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
 public static void Main(){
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
