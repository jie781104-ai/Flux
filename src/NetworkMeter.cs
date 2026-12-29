using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Linq;

namespace Flux {
sealed class Flow {
    public string App;
    public long Sent,Received;
    public double Up,Down;
}
// Real-time ETW, no trace file. Only the manifest's PID and byte count are read.
// The application is built x64. Explicit layout keeps unused native fields opaque.
sealed class NetworkMeter:IDisposable {
    static Guid provider=new Guid("7dd42a49-5329-4832-8dfd-43d979153a88");
    [StructLayout(LayoutKind.Explicit,Size=448)] struct Log {
        [FieldOffset(8)]public IntPtr Name;
        [FieldOffset(28)]public uint Mode;
        [FieldOffset(424)]public IntPtr Callback;
    }
    [StructLayout(LayoutKind.Explicit,Size=112)] struct Record {
        [FieldOffset(24)]public Guid Provider;
        [FieldOffset(40)]public ushort Id;
        [FieldOffset(86)]public ushort Length;
        [FieldOffset(96)]public IntPtr Data;
    }
    delegate void Consumer(ref Record record);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern uint StartTraceW(out ulong handle,string name,IntPtr props);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern uint ControlTraceW(ulong handle,string name,IntPtr props,uint code);
    [DllImport("advapi32.dll")]static extern uint EnableTraceEx2(ulong handle,ref Guid id,uint enable,byte level,ulong any,ulong all,uint timeout,IntPtr args);
    [DllImport("advapi32.dll",SetLastError=true)]static extern ulong OpenTraceW(ref Log log);
    [DllImport("advapi32.dll")]static extern uint ProcessTrace(ref ulong handle,uint count,IntPtr from,IntPtr to);
    [DllImport("advapi32.dll")]static extern uint CloseTrace(ulong handle);
    readonly string name="FluxNet-"+Guid.NewGuid().ToString("N");
    IntPtr props,logger;
    ulong session,reader=ulong.MaxValue;
    readonly object gate=new object();
    Dictionary<int,Flow> bytes=new Dictionary<int,Flow>();
    readonly Stopwatch interval=new Stopwatch();
    Consumer callback;
    Thread worker;
    public volatile string Fault="";
    public int Lost,StopCode;
    void Accept(ref Record r){
        if(r.Provider!=provider||r.Length<8||r.Data==IntPtr.Zero)return;
        bool send;
        switch(r.Id){
            case 10:case 26:case 42:case 58:send=true;break;
            case 11:case 27:case 43:case 59:send=false;break;
            default:return;
        }
        int pid=Marshal.ReadInt32(r.Data),size=Marshal.ReadInt32(r.Data,4);
        if(pid<=0||size<=0)return;
        lock(gate){
            Flow f;
            if(!bytes.TryGetValue(pid,out f))bytes[pid]=f=new Flow();
            if(send)f.Sent+=size;else f.Received+=size;
        }
    }
    public void Start(){
        props=Marshal.AllocHGlobal(2048);
        Marshal.Copy(new byte[2048],0,props,2048);
        Marshal.WriteInt32(props,0,2048);
        Marshal.WriteInt32(props,40,1); // QPC
        Marshal.WriteInt32(props,44,0x20000); // traced GUID
        Marshal.WriteInt32(props,48,64);
        Marshal.WriteInt32(props,52,4);
        Marshal.WriteInt32(props,56,64);
        Marshal.WriteInt32(props,64,0x100); // real-time
        Marshal.WriteInt32(props,68,1);
        Marshal.WriteInt32(props,116,120);
        uint err=StartTraceW(out session,name,props);
        if(err!=0){session=0;throw new InvalidOperationException("StartTrace "+err);}
        err=EnableTraceEx2(session,ref provider,1,4,0x30,0,1000,IntPtr.Zero);
        if(err!=0)throw new InvalidOperationException("EnableTrace "+err);
        callback=Accept;
        logger=Marshal.StringToHGlobalUni(name);
        var log=new Log{Name=logger,Mode=0x10000100,Callback=Marshal.GetFunctionPointerForDelegate(callback)};
        reader=OpenTraceW(ref log);
        if(reader==ulong.MaxValue)throw new InvalidOperationException("OpenTrace "+Marshal.GetLastWin32Error());
        interval.Start();
        worker=new Thread(()=>{
            ulong h=reader;uint result=ProcessTrace(ref h,1,IntPtr.Zero,IntPtr.Zero);
            if(result!=0&&result!=1223)Fault="ProcessTrace "+result;
            GC.KeepAlive(callback);
        }){IsBackground=true};
        worker.Start();
    }
    public List<Flow> Take(){
        Dictionary<int,Flow> raw;
        double sec;
        lock(gate){raw=bytes;bytes=new Dictionary<int,Flow>();sec=Math.Max(.1,interval.Elapsed.TotalSeconds);interval.Restart();}
        var apps=new Dictionary<string,Flow>(StringComparer.OrdinalIgnoreCase);
        using(var me=Process.GetCurrentProcess())
        foreach(var item in raw)try{
            using(var p=Process.GetProcessById(item.Key)){
                if(p.SessionId!=me.SessionId||p.HasExited)continue;
                var key=p.ProcessName;
                Flow app;if(!apps.TryGetValue(key,out app))apps[key]=app=new Flow{App=key};
                app.Sent+=item.Value.Sent;app.Received+=item.Value.Received;
                app.Up=8e-6*app.Sent/sec;app.Down=8e-6*app.Received/sec;
            }
        }catch{}
        return apps.Values.OrderByDescending(x=>x.Up+x.Down).ToList();
    }
    public void Dispose(){
        if(session!=0){
            StopCode=(int)ControlTraceW(session,null,props,1);
            Lost=Marshal.ReadInt32(props,88)+Marshal.ReadInt32(props,100);
            session=0;
        }
        if(reader!=ulong.MaxValue){CloseTrace(reader);reader=ulong.MaxValue;}
        if(worker!=null&&!worker.Join(2400))return;
        if(logger!=IntPtr.Zero){Marshal.FreeHGlobal(logger);logger=IntPtr.Zero;}
        if(props!=IntPtr.Zero){Marshal.FreeHGlobal(props);props=IntPtr.Zero;}
    }
}
}