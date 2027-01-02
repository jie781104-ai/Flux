using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Linq;

namespace Flux {
sealed class Flow {
    public string App;
    public long Sent,Received,TxAt,RxAt;
    public bool StaleUp,StaleDown;
    public double Up,Down;
}
// Real-time ETW, no trace file. Only volatile flow keys for the focused PID, counts and timings.
// The application is built x64. Explicit layout keeps unused native fields opaque.
sealed class NetworkMeter:IDisposable {
    static Guid provider=new Guid("7dd42a49-5329-4832-8dfd-43d979153a88");
    [StructLayout(LayoutKind.Explicit,Size=448)] struct Log {
        [FieldOffset(8)]public IntPtr Name;
        [FieldOffset(28)]public uint Mode;
        [FieldOffset(424)]public IntPtr Callback;
    }
    [StructLayout(LayoutKind.Explicit,Size=112)] struct Record {
        [FieldOffset(16)]public long Timestamp;
        [FieldOffset(24)]public Guid Provider;
        [FieldOffset(40)]public ushort Id;
        [FieldOffset(42)]public byte Version;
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
    readonly EventRates rates=new EventRates();
    int selected;
    public long WindowEnd {get;private set;}
    public bool ValidRate {get;private set;}
    public void DiscardRates(){lock(gate){rates.Reset(Stopwatch.GetTimestamp());ValidRate=false;}}
    readonly UdpCadence cadence=new UdpCadence();
    readonly MainFlow main=new MainFlow();
    public void SelectGame(int pid){lock(gate){long t=Stopwatch.GetTimestamp();if(pid!=selected){rates.Reset(t);selected=pid;}cadence.Select(pid,t);main.Select(pid,t);}}
    public string DrainFlow(){lock(gate)return main.Take();}
    public string DrainGame(){lock(gate)return cadence.Take();}
    Consumer callback;
    Thread worker;
    public volatile string Fault="";
    public int Lost,StopCode;
#if QA
    internal int TestPid;
    long testTx,testMaxLag;
    internal long DrainRaw(out double lag){
        lock(gate){long n=testTx;lag=testMaxLag*1000.0/Stopwatch.Frequency;testTx=testMaxLag=0;return n;}
    }
    internal long Late{get{return rates.Late;}}
#endif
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
#if ISOLATED15
        if(pid!=TestPid)return;
#endif
        lock(gate){
            if(r.Id==43||r.Id==59)cadence.Receive(pid,r.Timestamp);
            if(r.Version==0&&r.Id>=42)main.Raw(pid,r.Timestamp,send,r.Id>=58,r.Data,r.Length);
#if QA
            if(send&&TestPid==pid){testTx+=size;testMaxLag=Math.Max(testMaxLag,Stopwatch.GetTimestamp()-r.Timestamp);}
#endif
            rates.Add(pid,r.Timestamp,send,size);
        }
    }
    bool sharedBuffer=true;
    int bufferKb=16;
#if QA
    internal void Configure(bool common,int size,int lag){
        sharedBuffer=common;bufferKb=size;rates.WaitSeconds=lag;
    }
#endif
    public void Start(){
        props=Marshal.AllocHGlobal(2048);
        Marshal.Copy(new byte[2048],0,props,2048);
        Marshal.WriteInt32(props,0,2048);
        Marshal.WriteInt32(props,40,1); // QPC
        Marshal.WriteInt32(props,44,0x20000); // traced GUID
        Marshal.WriteInt32(props,48,bufferKb);
        Marshal.WriteInt32(props,52,4);
        Marshal.WriteInt32(props,56,sharedBuffer?96:64);
        // The network provider is lightweight. A small shared ETW buffer
        // avoids a flush backlog on idle cores. Keep raw event QPC timestamps.
        Marshal.WriteInt32(props,64,sharedBuffer?0x10000100:0x100);
        Marshal.WriteInt32(props,68,1);
        Marshal.WriteInt32(props,116,120);
        uint err=StartTraceW(out session,name,props);
        if(err==87&&sharedBuffer){
            rates.WaitSeconds=3;
            Marshal.WriteInt32(props,48,64);Marshal.WriteInt32(props,56,64);Marshal.WriteInt32(props,64,0x100);
            err=StartTraceW(out session,name,props);
        }
        if(err!=0){session=0;throw new InvalidOperationException("StartTrace "+err);}
        err=EnableTraceEx2(session,ref provider,1,4,0x30,0,1000,IntPtr.Zero);
        if(err!=0)throw new InvalidOperationException("EnableTrace "+err);
        callback=Accept;
        logger=Marshal.StringToHGlobalUni(name);
        var log=new Log{Name=logger,Mode=0x10001100,Callback=Marshal.GetFunctionPointerForDelegate(callback)};
        reader=OpenTraceW(ref log);
        if(reader==ulong.MaxValue)throw new InvalidOperationException("OpenTrace "+Marshal.GetLastWin32Error());
        rates.Reset(Stopwatch.GetTimestamp());
        worker=new Thread(()=>{
            ulong h=reader;uint result=ProcessTrace(ref h,1,IntPtr.Zero,IntPtr.Zero);
            if(result!=0&&result!=1223)Fault="ProcessTrace "+result;
            GC.KeepAlive(callback);
        }){IsBackground=true};
        worker.Start();
    }
    public List<Flow> Take(){
        Dictionary<int,Flow> raw;
        bool valid;long start,now;
        lock(gate){now=Stopwatch.GetTimestamp();raw=rates.Drain(now,out valid,out start);ValidRate=valid;WindowEnd=valid?start+Stopwatch.Frequency:0;}
        if(raw==null)return new List<Flow>();
        var apps=new Dictionary<string,Flow>(StringComparer.OrdinalIgnoreCase);
        long threshold=DateTime.UtcNow.ToFileTimeUtc()-(long)((now-start)*1e7/Stopwatch.Frequency);
        foreach(var item in raw){
            string key=ProcessLabel.Active(item.Key,threshold);
            if(String.IsNullOrEmpty(key))continue;
            Flow app;if(!apps.TryGetValue(key,out app))apps[key]=app=new Flow{App=key};
            app.Sent+=item.Value.Sent;app.Received+=item.Value.Received;
            app.TxAt=Math.Max(app.TxAt,item.Value.TxAt);app.RxAt=Math.Max(app.RxAt,item.Value.RxAt);
        }
        foreach(var app in apps.Values){
            app.Up=8e-6*app.Sent;app.Down=8e-6*app.Received;
            app.StaleUp=app.TxAt<=0||now-app.TxAt>7L*Stopwatch.Frequency/4;
            app.StaleDown=app.RxAt<=0||now-app.RxAt>7L*Stopwatch.Frequency/4;
        }
        return apps.Values.OrderByDescending(x=>x.Up+x.Down).ToList();
    }
    int observedLoss;
    public int LossChange(){
        if(session==0)return 0;
        if(ControlTraceW(session,null,props,0)!=0)return 0;
        int count=Marshal.ReadInt32(props,88)+Marshal.ReadInt32(props,100);
        int change=Math.Max(0,count-observedLoss);observedLoss=count;return change;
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
