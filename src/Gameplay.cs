using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
namespace Flux {
static class FrameBatch {
    public static string Encode(List<Frame> frames,int begin,int end){
        var b=new StringBuilder(30+(end-begin)*7);
        b.Append("F|").Append(frames[end-1].Tick).Append('|');
        for(int i=begin;i<end;i++){
            if(i!=begin)b.Append(',');
            int us=Math.Max(1,(int)Math.Round(frames[i].Ms*1000));
            if(us<100000){
                if(us>=10000)b.Append((char)('0'+us/10000));
                if(us>=1000)b.Append((char)('0'+us/1000%10));
                if(us>=100)b.Append((char)('0'+us/100%10));
                if(us>=10)b.Append((char)('0'+us/10%10));
                b.Append((char)('0'+us%10));
            }else b.Append(us);
        }
        b.Append('|');
        for(int i=begin;i<end;i++)b.Append(frames[i].Dropped==1?'1':frames[i].Dropped==0?'0':'?');
        return b.ToString();
    }
    public static int[] Parse(string text,int count){
        if(count<1||count>100000)return null;
        int[] values=new int[count];
        int n=0,x=0;
        for(int i=0;i<=text.Length;i++){
            if(i==text.Length||text[i]==','){
                if(n>=count||x==0)return null;
                values[n++]=x;x=0;
            }else{
                int digit=text[i]-'0';
                if(digit<0||digit>9||x>200000000)return null;
                x=x*10+digit;
            }
        }
        return n==count?values:null;
    }
}
// Read-only driver telemetry. Use only the Windows system driver and avoid
// attributing one adapter's temperature to a different GPU on multi-card rigs.
static class BoardSensor {
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device,uint sensor,out uint temp);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device,out ulong mask);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("nvml.dll")] static extern int nvmlShutdown();
    static IntPtr handle;
    static bool unavailable;
    static Task<Tuple<int,int>> job;
    static DateTime due,at,sampled;
    static int temperature=-1,thermal=-1;
    static Tuple<int,int> Probe(){
        try{
            if(handle==IntPtr.Zero){
                uint count;
                if(nvmlInit_v2()!=0)throw new InvalidOperationException();
                AppDomain.CurrentDomain.ProcessExit+=(sender,e)=>{try{nvmlShutdown();}catch{}};
                if(nvmlDeviceGetCount_v2(out count)!=0||count!=1||nvmlDeviceGetHandleByIndex_v2(0,out handle)!=0)throw new InvalidOperationException();
            }
            uint degrees;ulong mask;
            int t=nvmlDeviceGetTemperature(handle,0,out degrees)==0&&degrees>0&&degrees<150?(int)degrees:-1;
            int limited=-1;
            try{if(nvmlDeviceGetCurrentClocksThrottleReasons(handle,out mask)==0)limited=(mask&0x60)!=0?1:0;}catch(EntryPointNotFoundException){}
            return Tuple.Create(t,limited);
        }catch{unavailable=true;return Tuple.Create(-1,-1);}
    }
    public static int Read(out int limit){
        var now=DateTime.UtcNow;
        if(job!=null&&job.IsCompleted){
            temperature=job.Result.Item1;thermal=job.Result.Item2;sampled=at;job=null;
        }
        bool valid=(now-sampled).TotalSeconds<=4;
        limit=valid?thermal:-1;
        int result=valid?temperature:-1;
        if(!unavailable&&job==null&&now>=due){at=now;due=now.AddSeconds(3);job=Task.Run(()=>Probe());}
        return result;
    }
}
}
