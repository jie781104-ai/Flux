using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Flux {
// Each request is made on our own WLAN handle. Never change the saved profile,
// disable AutoConfig, reconnect, or change a device driver's persistent options.
sealed class RadioLease:IDisposable {
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint ver,IntPtr p,out uint actual,out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr h,IntPtr p);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr data);
    [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr h,ref Guid id,int op,IntPtr p,out int bytes,out IntPtr data,out int kind);
    [DllImport("wlanapi.dll")] static extern uint WlanSetInterface(IntPtr h,ref Guid id,int op,uint bytes,ref int value,IntPtr p);
    IntPtr handle;
    Guid adapter;
    bool scan,stream;
    public bool JustApplied {get;private set;}
    public bool MediaChecked,Existing,LostReadback;
    const int Background=2,Media=3,State=6;
    public bool Active {get{return scan||stream;}}
    public bool Released=true;
#if QA
    public bool Emulate;
    internal int fakeScan=1,fakeStream;
    internal bool DenyMedia;
#endif
    int Query(int op){
#if QA
        if(Emulate)return op==State?1:op==Background?fakeScan:fakeStream;
#endif
        int bytes,kind;IntPtr ptr=IntPtr.Zero;
        try{
            uint err=WlanQueryInterface(handle,ref adapter,op,IntPtr.Zero,out bytes,out ptr,out kind);
            return err==0&&ptr!=IntPtr.Zero&&bytes==4?Marshal.ReadInt32(ptr):-1;
        }finally{if(ptr!=IntPtr.Zero)WlanFreeMemory(ptr);}
    }
    uint Set(int op,int val){
#if QA
        if(Emulate){if(op==Background)fakeScan=val;else if(DenyMedia)return 5;else fakeStream=val;return 0;}
#endif
        return WlanSetInterface(handle,ref adapter,op,4,ref val,IntPtr.Zero);}
    public static string StateOf(string id){
        using(var test=new RadioLease()){
            if(!test.Open(id))return "unavailable";
            return test.Query(State)+"/"+test.Query(Background)+"/"+test.Query(Media);
        }
    }
    bool Open(string id){
        uint n;
#if QA
        if(Emulate){handle=new IntPtr(1);return true;}
#endif
        return Guid.TryParse(id,out adapter)&&WlanOpenHandle(2,IntPtr.Zero,out n,out handle)==0;
    }
    internal string Apply(string id,bool stopScans=true,bool streaming=true){
        JustApplied=false;
        if(handle!=IntPtr.Zero)return "";
        try{
            if(!Open(id)||Query(State)!=1){Dispose();return "Wi-Fi 未连接，跳过临时无线保护。";}
            int before=Query(Background),media=Query(Media);Existing=streaming&&media==1;
            uint a=0,b=0;
            if(stopScans&&before==1)scan=(a=Set(Background,0))==0;
            if(streaming&&media==0)stream=(b=Set(Media,1))==0;
            bool confirmedScan=scan&&Query(Background)==0,confirmedMedia=stream&&Query(Media)==1;
            if(!confirmedScan&&scan){Set(Background,1);scan=false;}
            if(!confirmedMedia&&stream){Set(Media,0);stream=false;}
            JustApplied=confirmedScan||confirmedMedia;
            string note="Wi-Fi 临时保护"+(stopScans?" · 后台扫描"+(confirmedScan?"已暂停":before==0?"原已暂停":"未确认 ("+a+")"):"")+
                (streaming?" · 媒体流模式"+(confirmedMedia?"已开启":media==1?"原已开启":"未确认 ("+b+")"):"");
            return note;
        }catch{Dispose();return "当前无线驱动未提供可用的临时保护。";}
    }
    public void Dispose(){
        if(handle==IntPtr.Zero)return;
        bool ok=true;
        try{
            if(Query(State)==1){
                if(stream&&Query(Media)!=0&&(Set(Media,0)!=0||Query(Media)!=0))ok=false;
                if(scan&&Query(Background)!=1&&(Set(Background,1)!=0||Query(Background)!=1))ok=false;
            }
        }catch{ok=false;}
        finally{
#if QA
            if(!Emulate)
#endif
            if(WlanCloseHandle(handle,IntPtr.Zero)!=0)ok=false;handle=IntPtr.Zero;scan=stream=false;Released=ok;}
    }
    string current="";
    bool tried,requested;
    int strong,scene=-1,pid;
    long lastReady,checkedAt,attemptAt;
    public bool Bridging {get;private set;}
    public bool MediaActive {get{return stream;}}
    public static bool Eligible(Sample s){
        return s!=null&&s.Game&&!s.Tunnel&&s.Scene!=null&&!s.Scene.Practice&&s.Wifi&&
            s.Id!=""&&s.Target!=""&&s.Gateway!=""&&s.Signal<0&&s.Signal>=-70;
    }
    public string Step(Sample s,bool allowed,bool mediaAllowed=false,bool trigger=false){
        JustApplied=Bridging=MediaChecked=Existing=LostReadback=false;
        // One missing RSSI report is not a roam. Only a verified media-only lease
        // may bridge a short missing read, never a weak measured signal or user opt-out.
        if(stream&&!scan&&mediaAllowed&&s!=null&&s.Signal==0&&s.Wifi&&s.Game&&!s.Tunnel&&s.Errors==0&&
           s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice&&s.GameId==pid&&s.Scene.Id==scene&&
           current==s.Link&&s.Tick>lastReady&&s.Tick-lastReady<=4L*Stopwatch.Frequency)return "";
        bool ok=(allowed||mediaAllowed)&&Eligible(s);
        bool same=ok&&current==s.Link&&s.GameId==pid&&s.Scene.Id==scene&&s.Tick>lastReady&&
            s.Tick-lastReady<=6L*Stopwatch.Frequency&&(!scan||allowed)&&(!stream||mediaAllowed);
        // A round-end marker suppresses timing samples for 3 s. It must never
        // create a new lease, extend it indefinitely or mask a map/link change.
        if(same&&s.Scene.Intermission&&!s.Scene.Ready&&s.Errors==0){
            Bridging=Active;
            return "";
        }
        bool ready=ok&&s.Scene.Ready;
        if(!ready||!same){
            bool changed=Active;
            Dispose();strong=0;tried=requested=false;checkedAt=attemptAt=lastReady=0;
            current=ready?s.Link:"";scene=ready?s.Scene.Id:-1;pid=ready?s.GameId:0;
            if(changed)return Released?"Wi-Fi 临时保护已释放，允许正常漫游。":"请核对无线保护释放状态。";
        }
        if(!ready)return "";
        lastReady=s.Tick;
        if(Active&&s.Tick-checkedAt>=10L*Stopwatch.Frequency){
            checkedAt=s.Tick;
            bool valid=false;
            try{valid=Query(State)==1&&(!stream||Query(Media)==1)&&(!scan||Query(Background)==0);}catch{}
            if(!valid){
                LostReadback=true;Dispose();tried=false;requested=true;strong=0;attemptAt=s.Tick;
                return "Wi-Fi 临时保护读回已变化，等待重新确认链路。";
            }
        }
        if(s.Signal< -65||s.Errors!=0){strong=0;return "";}
        if(++strong<3)return "";
        if(!stream&&requested&&attemptAt!=0&&s.Tick-attemptAt>=30L*Stopwatch.Frequency){
            if(!Active){Dispose();tried=false;}requested=false;attemptAt=0;
        }
        bool media=mediaAllowed&&trigger&&!requested;
        if(media){requested=true;MediaChecked=true;}
        if(allowed&&!tried){tried=true;checkedAt=attemptAt=s.Tick;return Apply(s.Id,true,media);}
        if(!media)return "";
        checkedAt=attemptAt=s.Tick;
        if(handle==IntPtr.Zero)return Apply(s.Id,false,true);
        try{
            if(Query(State)!=1)return "Wi-Fi 连接已变化，跳过媒体流模式。";
            int original=Query(Media);Existing=original==1;
            if(original!=0)return original==1?"Wi-Fi 媒体流模式原已开启。":"无线驱动未提供媒体流模式。";
            stream=Set(Media,1)==0;
            JustApplied=stream&&Query(Media)==1;
            if(stream&&!JustApplied){Set(Media,0);stream=false;}
            return JustApplied?"已临时开启 Wi-Fi 媒体流模式。":"Wi-Fi 媒体流模式未确认。";
        }catch{return "无线驱动未提供可用的临时保护。";}
    }
}
// Only verified time is accumulated. Never charge a long gap/suspend to gameplay.
sealed class LeaseTime {
    long prev,total,mediaTime;
    bool active,between,media;
    public int Bridges,Starts;
    public double Seconds {get{return total/(double)Stopwatch.Frequency;}}
    public void Observe(long tick,bool enabled,bool hold,bool streaming){
        if(active&&prev!=0&&tick>prev&&tick-prev<=Stopwatch.Frequency*6){
            total+=tick-prev;if(media)mediaTime+=tick-prev;
        }
        if(enabled&&!active)Starts++;
        if(enabled&&active&&hold&&!between)Bridges++;
        prev=tick;active=enabled;between=hold;media=streaming;
    }
    public string Report(bool en){
        return String.Format(en?"Wi-Fi guard · {0} starts · ~{1:0.0} s active · media ~{2:0.0} s · {3} round breaks held{4}":
            "Wi-Fi 对局保护 · 启用 {0} 次 · 持续约 {1:0.0} 秒 · 媒体流约 {2:0.0} 秒 · 保持过 {3} 次回合间隙{4}",
            Starts,Seconds,mediaTime/(double)Stopwatch.Frequency,Bridges,active?(en?" · active":" · 生效中"):"");
    }
}
sealed partial class PlayLog {public readonly LeaseTime WifiTime=new LeaseTime();}
}
