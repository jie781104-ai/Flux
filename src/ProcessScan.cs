using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Flux {
// Use the x64 SystemProcessInformation layout already required by ThreadMeter.
// Never retain per-process metadata. Reject a format we can't verify and use .NET.
sealed class ProcessScan {
    [DllImport("ntdll.dll")]static extern int NtQuerySystemInformation(int kind,IntPtr buffer,int size,out int used);
    [DllImport("kernel32.dll")]static extern int GetCurrentProcessId();
    [DllImport("kernel32.dll")]static extern bool ProcessIdToSessionId(int id,out int session);
    byte[] snapshot;
    public void Release(){snapshot=null;}
    public int Find(string exe){
        int session,self=GetCurrentProcessId();
        if(IntPtr.Size!=8||!ProcessIdToSessionId(self,out session))return -1;
        if(snapshot==null)snapshot=new byte[1024*1024];
        int used=0;
        for(int attempt=0;attempt<3;attempt++){
            var pin=GCHandle.Alloc(snapshot,GCHandleType.Pinned);
            try{
                var addr=pin.AddrOfPinnedObject();
                int status=NtQuerySystemInformation(5,addr,snapshot.Length,out used);
                if(status==0&&used>=256&&used<=snapshot.Length){
                    int result=0;bool verified=false;
                    for(int at=0;;){
                        if(at<0||at>used-256)return -1;
                        int jump=BitConverter.ToInt32(snapshot,at);
                        int size=jump==0?used-at:jump;
                        if(size<256||size>used-at)return -1;
                        if(BitConverter.ToInt32(snapshot,at+100)==session){
                            int id=BitConverter.ToInt32(snapshot,at+80);
                            if(id==self)verified=true;
                            int len=BitConverter.ToUInt16(snapshot,at+56);
                            if(len==exe.Length*2){
                                long offset=BitConverter.ToInt64(snapshot,at+64)-addr.ToInt64();
                                if(offset<at||offset>at+size-len)return -1;
                                int j=0;
                                for(;j<exe.Length;j++)if(Char.ToUpperInvariant((char)BitConverter.ToUInt16(snapshot,(int)offset+2*j))!=Char.ToUpperInvariant(exe[j]))break;
                                if(j==exe.Length)result=id;
                            }
                        }
                        if(jump==0)break;
                        at+=jump;
                    }
                    return verified?result:-1;
                }
                if(status!=unchecked((int)0xc0000004)||used<0||used>15*1024*1024)return -1;
            }finally{pin.Free();}
            snapshot=new byte[Math.Min(16*1024*1024,Math.Max(snapshot.Length*2,used+262144))];
        }
        return -1;
    }
}
}