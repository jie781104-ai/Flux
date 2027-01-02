using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
namespace Flux {
// Optional one-shot in-memory trace. Correlate one measured game thread only, not the
// busiest core. ReadyThread/CSwitch pairs yield observed wait, never wall-clock guesses.
// Neither stack traces nor process names, paths, addresses or keyboard events are retained.
sealed class ReadyPairs {
    readonly long[] waits=new long[8192];
    long ready,last,running;
    internal int Count,Rejected,Switches;
    internal long OnCpu,Sum,Max;
    internal void Feed(long tick,int kind){
        if(tick<=0||tick<last){Rejected++;ready=running=0;return;}
        last=tick;
        if(kind==50){if(ready==0&&running==0)ready=tick;return;}
        if(kind==36){
            if(ready>0&&tick>=ready){
                long ticks=tick-ready;
                if(ticks<=Stopwatch.Frequency&&Count<waits.Length){
                    waits[Count++]=ticks;Sum+=ticks;if(ticks>Max)Max=ticks;
                }else Rejected++;
            }
            ready=0;running=tick;Switches++;return;
        }
        if(running!=0&&tick>=running)OnCpu+=tick-running;
        running=0;
        // OldThreadState==Ready: preempted without a separate wake notification.
        ready=kind==1?tick:0;
    }
    internal string Format(double seconds){
        if(Count<8||Rejected>0||seconds<=0)return "调度配对不足或顺序不完整 · 不判断线程等待。";
        Array.Sort(waits,0,Count);
        double ms=1000.0/Stopwatch.Frequency;
        return String.Format(CultureInfo.InvariantCulture,"忙线程调度实测 {0:0.0} 秒 · 完整就绪配对 {1} · 等待 P95 {2:0.000} ms · 最长 {3:0.000} ms · 配对等待合计 {4:0.0} ms · 完整运行切片合计 {5:0.0} ms。线程身份按启动时负载选择，未断言主线程。",seconds,Count,waits[(int)Math.Ceiling(.95*Count)-1]*ms,Max*ms,Sum*ms,OnCpu*ms);
    }
}
sealed class SchedulerSlice {
    // x64 EVENT_TRACE_LOGFILEW and EVENT_RECORD (SYSTEM_TRACE_PROVIDER, QPC).
    [StructLayout(LayoutKind.Explicit,Size=448)]struct Log{
        [FieldOffset(8)]public IntPtr Name;
        [FieldOffset(28)]public uint Mode;
        [FieldOffset(424)]public IntPtr Callback;
    }
    [StructLayout(LayoutKind.Explicit,Size=112)]struct Record{
        [FieldOffset(16)]public long Tick;
        [FieldOffset(24)]public Guid Provider;
        [FieldOffset(42)]public byte Version;
        [FieldOffset(45)]public byte Opcode;
        [FieldOffset(86)]public ushort Length;
        [FieldOffset(96)]public IntPtr Data;
    }
    delegate void Sink(ref Record r);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint StartTraceW(out ulong handle,string name,IntPtr props);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint ControlTraceW(ulong handle,string name,IntPtr props,uint code);
    [DllImport("advapi32.dll",SetLastError=true)] static extern ulong OpenTraceW(ref Log log);
    [DllImport("advapi32.dll")] static extern uint ProcessTrace(ref ulong h,uint n,IntPtr a,IntPtr b);
    [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong h);
    readonly Guid threads=new Guid("3d6fa8d1-fe05-11d0-9dda-00c04fd7ba7c");
    readonly ReadyPairs pairs=new ReadyPairs();
    int tid;
    long start,until;
    Sink sink;
    volatile bool invalid;
    void Accept(ref Record r){
        if(r.Tick<start||r.Tick>until||r.Provider!=threads||r.Data==IntPtr.Zero)return;
        if(r.Opcode==50&&r.Length>=8&&r.Version<=4){
            if(Marshal.ReadInt32(r.Data)==tid)pairs.Feed(r.Tick,50);
        }else if(r.Opcode==36&&r.Length>=24&&r.Version>=2&&r.Version<=5){
            if(Marshal.ReadInt32(r.Data,4)==tid)pairs.Feed(r.Tick,Marshal.ReadByte(r.Data,14)==1?1:0);
            if(Marshal.ReadInt32(r.Data)==tid)pairs.Feed(r.Tick,36);
        }
    }
    internal string Run(int pid,Func<bool> active){
        if(!active()||pid<=0||IntPtr.Size!=8||!Session.Admin)return "调度短测未授权或前台已变化。";
        var meter=new ThreadMeter();meter.Read(pid);
        for(int i=0;i<6;i++){Thread.Sleep(100);if(!active())return "调度短测已取消。";}
        var window=meter.Read(pid);
        if(window==null||window.Peak<40||window.HotId<=0||window.HotBorn<=0)return "调度短测未找到稳定的繁忙线程。";
        tid=window.HotId;
        // Use a private system logger name and GUID. Never stop, claim or mutate
        // existing WPR / kernel / network sessions. Bounded real-time buffers, no file.
        const string name="Flux15.Local.GameThread.Ready";
        var guid=new Guid("67ac8f38-c435-4ae3-97ef-a763560c361a");
        var props=Marshal.AllocHGlobal(2048);
        var label=Marshal.StringToHGlobalUni(name);
        ulong session=0,reader=ulong.MaxValue;
        bool own=false;
        long hz=Stopwatch.Frequency;
        int lost=0;uint stop=0;
        Thread worker=null;
        try{
            Marshal.Copy(new byte[2048],0,props,2048);
            Marshal.Copy(guid.ToByteArray(),0,IntPtr.Add(props,24),16);
            Marshal.WriteInt32(props,0,2048);Marshal.WriteInt32(props,40,1);Marshal.WriteInt32(props,44,0x20000);
            Marshal.WriteInt32(props,48,64);
            int min=Math.Min(256,Math.Max(32,Environment.ProcessorCount*2));
            Marshal.WriteInt32(props,52,min);Marshal.WriteInt32(props,56,min+64);
            Marshal.WriteInt32(props,64,0x02000100);Marshal.WriteInt32(props,68,1);
            Marshal.WriteInt32(props,72,0x810); // CSWITCH | DISPATCHER
            Marshal.WriteInt32(props,116,120);
            uint code=StartTraceW(out session,name,props);
            if(code!=0)return "调度短测不可用 · Windows "+code+"，未占用其他跟踪会话。";
            own=true;
            sink=Accept;
            var log=new Log{Name=label,Mode=0x10001100,Callback=Marshal.GetFunctionPointerForDelegate(sink)};
            reader=OpenTraceW(ref log);
            if(reader==ulong.MaxValue)invalid=true;
            else{
                start=Stopwatch.GetTimestamp();until=start+hz*8;
                worker=new Thread(()=>{
                    ulong handle=reader;
                    uint result=ProcessTrace(ref handle,1,IntPtr.Zero,IntPtr.Zero);
                    if(result!=0&&result!=1223)invalid=true;
                    GC.KeepAlive(sink);
                }){IsBackground=true,Priority=ThreadPriority.BelowNormal};
                worker.Start();
                while(Stopwatch.GetTimestamp()<until){
                    if(invalid||!active()){invalid=true;break;}
                    Thread.Sleep(125);
                }
            }
        }finally{
            if(own){
                stop=ControlTraceW(session,null,props,1);
                if(stop!=0&&stop!=4201)stop=ControlTraceW(session,null,props,1);
                lost=Marshal.ReadInt32(props,88)|Marshal.ReadInt32(props,100);
            }
            if(worker!=null&&worker.IsAlive&&!worker.Join(1600))invalid=true;
            if(reader!=ulong.MaxValue)CloseTrace(reader);
            if(worker!=null&&worker.IsAlive&&!worker.Join(500))invalid=true;
            Marshal.FreeHGlobal(props);Marshal.FreeHGlobal(label);
            GC.KeepAlive(sink);
        }
        if(stop!=0&&stop!=4201)return "调度短测释放未确认 · Windows "+stop+"，请核对 "+name;
        if(invalid||lost!=0||!active())return "调度短测中断或存在丢失事件，未采用结果。";
        meter.Read(pid);
        if(!meter.Contains(tid,window.HotBorn))return "采样线程已改变，已排除调度短测。";
        return pairs.Format((until-start)/(double)hz);
    }
}
}
