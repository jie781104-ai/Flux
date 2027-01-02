using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Flux {
// Microsoft WLAN_REALTIME_CONNECTION_QUALITY, opcode 19. No SSID, addresses or scans.
// Rates describe the association, not actual transfer throughput. Unknown stays unknown.
sealed class WifiQuality {
    public int RxKbps,TxKbps,Signal,Frequency,Links;
    public long At;
    internal static WifiQuality Decode(IntPtr data,int bytes){
        // DWORD header fields, then one or more links: 16 bytes + WLAN_RATE_SET (4 + 126*2).
        const int header=24,stride=272;
        if(data==IntPtr.Zero||bytes<header)return null;
        int count=Marshal.ReadInt32(data,20),rx=Marshal.ReadInt32(data,8),tx=Marshal.ReadInt32(data,12);
        if(count<1||count>16||count>(bytes-header)/stride||rx<0||tx<0||rx>100000000||tx>100000000)return null;
        var result=new WifiQuality{RxKbps=rx,TxKbps=tx,Links=count,At=Stopwatch.GetTimestamp()};
        for(int i=0;i<count;i++){
            int pos=header+i*stride;
            int freq=Marshal.ReadInt32(data,pos+4),dbm=Marshal.ReadInt32(data,pos+12);
            if(dbm>=0||dbm< -120)continue;
            // Single physical link or strongest reported link for display only.
            if(result.Signal==0||dbm>result.Signal){
                result.Signal=dbm;
                result.Frequency=freq>=2300&&freq<72000?freq:0;
            }
        }
        return result;
    }
    public string Label(bool en){
        string read=RxKbps>0?(RxKbps/1000.0).ToString("0.#"):"—",write=TxKbps>0?(TxKbps/1000.0).ToString("0.#"):"—";
        return (Frequency>0?Frequency+" MHz · ":"")+(Signal<0?Signal+" dBm · ":"")+
            (en?"RX/TX link ":"连接速率 收/发 ")+read+"/"+write+" Mbps"+(Links>1?" · MLO ×"+Links:"");
    }
}
static partial class Radio {
    public static WifiQuality Quality(string name){
        Guid id;IntPtr h=IntPtr.Zero,data=IntPtr.Zero;
        if(!Guid.TryParse(name,out id))return null;
        try{
            int size,kind;uint ver;
            if(WlanOpenHandle(2,IntPtr.Zero,out ver,out h)!=0)return null;
            if(WlanQueryInterface(h,ref id,19,IntPtr.Zero,out size,out data,out kind)!=0)return null;
            return WifiQuality.Decode(data,size);
        }catch{return null;}
        finally{if(data!=IntPtr.Zero)WlanFreeMemory(data);if(h!=IntPtr.Zero)WlanCloseHandle(h,IntPtr.Zero);}
    }
}
}
