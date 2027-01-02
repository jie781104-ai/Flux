#if QA
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Flux {
// Native x64 WLAN_STATISTICS: 3 x ULONGLONG + 2 MAC tables of 12 x
// ULONGLONG + DWORD count and alignment, followed by 18-counter PHY records.
// No BSSID/SSID, scans, packet content, credential or driver writes.
sealed class AirStats {
    public long Sent,Failed,Retry,Multiple,Ack,Received,Corrupt;
    public int Phys,Status;
    public bool Valid{get{return Status==0&&Phys>0;}}
    public static AirStats Difference(AirStats a,AirStats b){
        if(a==null||b==null||!a.Valid||!b.Valid||a.Phys!=b.Phys)return null;
        var d=new AirStats{Phys=b.Phys,Sent=b.Sent-a.Sent,Failed=b.Failed-a.Failed,
            Retry=b.Retry-a.Retry,Multiple=b.Multiple-a.Multiple,Ack=b.Ack-a.Ack,
            Received=b.Received-a.Received,Corrupt=b.Corrupt-a.Corrupt};
        if(d.Sent<0||d.Failed<0||d.Retry<0||d.Multiple<0||d.Ack<0||d.Received<0||
            d.Corrupt<0||d.Sent>4000000||d.Failed>4000000||d.Retry>d.Sent||d.Multiple>d.Retry||
            d.Received>4000000||d.Corrupt>4000000||d.Ack>8000000)return null;
        return d;
    }
}
sealed class RadioCounters:IDisposable {
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint ver,IntPtr p,out uint actual,out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr h,IntPtr p);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr data);
    [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr h,ref Guid id,int op,IntPtr p,out int bytes,out IntPtr data,out int kind);
    IntPtr handle;
    Guid adapter;
    public int Bytes;
    public static AirStats Decode(IntPtr ptr,int bytes){
        if(IntPtr.Size!=8||ptr==IntPtr.Zero||bytes<224)return new AirStats{Status=-1};
        int n=Marshal.ReadInt32(ptr,216);
        if(n<1||n>64||bytes<224+n*144)return new AirStats{Status=-2};
        var s=new AirStats{Phys=n};
        try{
            checked{
                for(int j=0;j<n;j++){
                    int at=224+j*144;
                    s.Sent+=Marshal.ReadInt64(ptr,at);
                    s.Failed+=Marshal.ReadInt64(ptr,at+16);
                    s.Retry+=Marshal.ReadInt64(ptr,at+24);
                    s.Multiple+=Marshal.ReadInt64(ptr,at+32);
                    s.Ack+=Marshal.ReadInt64(ptr,at+72);
                    s.Received+=Marshal.ReadInt64(ptr,at+80);
                    s.Corrupt+=Marshal.ReadInt64(ptr,at+136);
                }
            }
            if(s.Sent<0||s.Retry<0||s.Received<0||s.Failed<0||s.Ack<0||s.Multiple<0||s.Corrupt<0)s.Status=-4;
        }catch(OverflowException){s.Status=-3;}
        return s;
    }
    public AirStats Query(string id){
        IntPtr data=IntPtr.Zero;
        try{
            Guid key;
            if(!Guid.TryParse(id,out key))return new AirStats{Status=-5};
            if(key!=adapter)Dispose();
            adapter=key;uint v;
            if(handle==IntPtr.Zero){
                uint err=WlanOpenHandle(2,IntPtr.Zero,out v,out handle);
                if(err!=0)return new AirStats{Status=(int)err};
            }
            int kind;
            uint code=WlanQueryInterface(handle,ref adapter,0x10000101,IntPtr.Zero,out Bytes,out data,out kind);
            return code==0?Decode(data,Bytes):new AirStats{Status=(int)code};
        }catch{return new AirStats{Status=-6};}
        finally{if(data!=IntPtr.Zero)WlanFreeMemory(data);}
    }
    public void Dispose(){if(handle!=IntPtr.Zero){WlanCloseHandle(handle,IntPtr.Zero);handle=IntPtr.Zero;}}
}
}

#endif
