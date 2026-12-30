using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
namespace Flux {
static class FramePipe {
    const string Header="Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,Dropped,QPCTime,MsBetweenPresents,MsInPresentAPI,MsUntilRenderComplete,MsUntilDisplayed,MsBetweenDisplayChange";
    const int Count=60000;
    static string Row(int i){
        return "game.exe,4321,0x000ABC,DXGI,0,0,0,Hardware: Independent Flip,"+(i%2)+","+(90000000000L+40000L*i)+",4.000,0.2,2.441,1.5,3.846";
    }
    static void Produce(){
        using(var sw=new StreamWriter(Console.OpenStandardOutput(),new System.Text.UTF8Encoding(false),16384)){
            sw.WriteLine(Header);
            for(int i=0;i<Count;i++)sw.WriteLine(Row(i));
        }
    }
    static void Measure(bool fast,bool report){
        var cap=new Capture();
        using(var self=Process.GetCurrentProcess())
        using(var child=new Process{StartInfo=new ProcessStartInfo(self.MainModule.FileName,"emit"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true}}){
            child.OutputDataReceived+=(s,a)=>cap.Parse(a.Data);
            long start=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            var a0=self.TotalProcessorTime;
            var timer=Stopwatch.StartNew();child.Start();
#if PRIOR
            child.BeginOutputReadLine();
#else
            cap.ReadFrames(child.StandardOutput);
#endif
            child.WaitForExit();timer.Stop();
            var cpu=(self.TotalProcessorTime-a0).TotalMilliseconds;
            long bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-start;
            var rows=(List<Frame>)typeof(Capture).GetField("frames",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(cap);
            if(rows.Count!=Count||cap.Parsed!=Count)throw new Exception("missing");
            for(int i=0;i<Count;i++)if(rows[i].Tick!=90000000000L+40000L*i||rows[i].Chain!="4321|0x000ABC"||rows[i].Ms!=4||rows[i].Dropped!=i%2)throw new Exception("mismatch");
            if(report)Console.WriteLine("{0},{1:F3},{2:F4},{3},{4}",fast?"11.0.0":"line-events",timer.Elapsed.TotalMilliseconds,cpu,bytes,rows.Count);
        }
    }
    static void Main(string[] args){
        if(args.Length>0){Produce();return;}
        AppDomain.MonitoringIsEnabled=true;
        Measure(false,false);
#if PRIOR
        Measure(false,true);
#else
        Measure(true,true);
#endif
    }
}
}
