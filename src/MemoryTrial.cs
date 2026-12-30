using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
namespace Flux {
// Local copy throughput only. No working-set trimming, standby-list purges or
// system settings. The worker exits so buffers cannot stay in the game session.
static class MemoryTrial {
    [StructLayout(LayoutKind.Sequential)]
    struct Mem {public uint Size,Load;public ulong Total,Free,Page,AvailPage,Virtual,AvailVirtual,Extra;}
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m);
    static bool Available(){
        var m=new Mem{Size=(uint)Marshal.SizeOf(typeof(Mem))};
        return GlobalMemoryStatusEx(ref m)&&m.Free>=2147483648L&&Power.AC&&!Sensors.Running(Sensors.Game);
    }
    public static int Measure(){
        if(!Available())return 2;
        const int size=32*1024*1024,workers=4;
        try{
            var src=new byte[workers][];var dst=new byte[workers][];
            for(int t=0;t<workers;t++){
                src[t]=new byte[size];dst[t]=new byte[size];
                for(int i=0;i<size;i+=4096){src[t][i]=(byte)(31+t+(i>>12));dst[t][i]=7;}
            }
            var data=new double[5];
            for(int iteration=-1;iteration<5;iteration++){
                if(!Available())return 2;
                var timer=Stopwatch.StartNew();
                Parallel.For(0,workers,new ParallelOptions{MaxDegreeOfParallelism=workers},t=>{
                    for(int j=0;j<8;j++)Buffer.BlockCopy(src[t],0,dst[t],0,size);
                });
                timer.Stop();
                for(int t=0;t<workers;t++)for(int i=0;i<size;i+=4096)if(src[t][i]!=dst[t][i])return 3;
                if(iteration>=0)data[iteration]=size*8.0*workers/1e9/timer.Elapsed.TotalSeconds;
            }
            Array.Sort(data);
            Console.WriteLine(String.Join(" ",data.Select(v=>v.ToString("F2",CultureInfo.InvariantCulture))));
            return 0;
        }catch{return 4;}
    }
    public static string Run(){
        using(var self=Process.GetCurrentProcess())
        using(var p=Process.Start(new ProcessStartInfo(self.MainModule.FileName,"--private-memory-test"){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true})){
            if(!p.WaitForExit(13000)||p.ExitCode!=0)return "";
            var fields=p.StandardOutput.ReadToEnd().Trim().Split(' ');double v;
            if(fields.Length!=5||!double.TryParse(fields[2],NumberStyles.Float,CultureInfo.InvariantCulture,out v)||!(v>0&&v<1000))return "";
            return fields[2];
        }
    }
}
partial class Desktop {
    bool memoryRunning;
    string memoryScore="";
    async void MeasureMemory(){
        if(memoryRunning||ReadOnlyMode||demo||!Power.AC||UpdateBlocked())return;
        memoryRunning=true;Publish();
        try{
            memoryScore=await Task.Run(()=>MemoryTrial.Run());
            if(memoryScore=="")Tell("测试未完成","请插电、退出游戏并保留至少 2 GB 可用内存。",true);
        }catch{Tell("测试未启动","本次无结果。",true);}
        finally{memoryRunning=false;if(!closing)Publish();}
    }
}
}
