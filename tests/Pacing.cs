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
