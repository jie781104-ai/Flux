using System;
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
    const int Background=2,Media=3,State=6;
    public bool Active {get{return scan||stream;}}
    public bool Released=true;
    int Query(int op){
        int bytes,kind;IntPtr ptr=IntPtr.Zero;
        try{
            uint err=WlanQueryInterface(handle,ref adapter,op,IntPtr.Zero,out bytes,out ptr,out kind);
            return err==0&&ptr!=IntPtr.Zero&&bytes==4?Marshal.ReadInt32(ptr):-1;
        }finally{if(ptr!=IntPtr.Zero)WlanFreeMemory(ptr);}
    }
    uint Set(int op,int val){return WlanSetInterface(handle,ref adapter,op,4,ref val,IntPtr.Zero);}
    public static string StateOf(string id){
        using(var test=new RadioLease()){
            if(!test.Open(id))return "unavailable";
            return test.Query(State)+"/"+test.Query(Background)+"/"+test.Query(Media);
        }
    }
    bool Open(string id){
        uint n;
        return Guid.TryParse(id,out adapter)&&WlanOpenHandle(2,IntPtr.Zero,out n,out handle)==0;
    }
    internal string Apply(string id,bool stopScans=true,bool streaming=true){
        if(handle!=IntPtr.Zero)return "";
        try{
            if(!Open(id)||Query(State)!=1){Dispose();return "Wi-Fi 未连接，跳过临时无线保护。";}
            int before=Query(Background),media=Query(Media);
            uint a=0,b=0;
            if(stopScans&&before==1)scan=(a=Set(Background,0))==0;
            if(streaming&&media==0)stream=(b=Set(Media,1))==0;
            bool confirmedScan=scan&&Query(Background)==0,confirmedMedia=stream&&Query(Media)==1;
            if(!confirmedScan&&scan){if(Set(Background,1)==0)scan=false;}
            if(!confirmedMedia&&stream){if(Set(Media,0)==0)stream=false;}
            string note="Wi-Fi 临时保护 · 后台扫描"+(confirmedScan?"已暂停":before==0?"原已暂停":"未确认 ("+a+")")+
                (streaming?" · 媒体流模式"+(confirmedMedia?"已开启":media==1?"原已开启":"未确认 ("+b+")"):"");
            return note;
        }catch{Dispose();return "当前无线驱动未提供可用的临时保护。";}
    }
    public void Dispose(){
        if(handle==IntPtr.Zero)return;
        bool ok=true;
        try{
            if(Query(State)==1){
                if(stream&&Set(Media,0)!=0)ok=false;
                if(scan&&Set(Background,1)!=0)ok=false;
            }
        }catch{ok=false;}
        finally{if(WlanCloseHandle(handle,IntPtr.Zero)!=0)ok=false;handle=IntPtr.Zero;scan=stream=false;Released=ok;}
    }
    string current="";
    bool tried;
    int strong;
    public string Step(Sample s,bool allowed){
        bool use=allowed&&s!=null&&s.Game&&s.Scene!=null&&s.Scene.Ready&&s.Wifi&&s.Id!=""&&s.Gateway!=""&&s.Signal<0&&s.Signal>=-70;
        if(!use||current!=s.Id){
            bool changed=Active;
            Dispose();strong=0;tried=false;current=use?s.Id:"";
            if(changed)return Released?"Wi-Fi 临时保护已释放，允许正常漫游。":"请核对无线保护释放状态。";
        }
        if(!use||tried||s.Signal< -65||++strong<3)return "";
        tried=true;
        return Apply(current,true,false);
    }
}
}
