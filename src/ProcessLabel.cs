using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace Flux {
// Resolve only active PIDs from this session. Never keep handles or trust a PID
// cache across samples. No game memory access and no executable paths in reports.
static class ProcessLabel {
    const uint LimitedQuery=0x1000,Synchronize=0x100000,Timeout=258;
    [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")]static extern bool ProcessIdToSessionId(uint id,out uint session);
    [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint ms);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool QueryFullProcessImageNameW(IntPtr handle,uint flags,StringBuilder value,ref int size);
    [ThreadStatic]static StringBuilder buffer;
    static readonly uint session=Current();
    static uint Current(){uint n;return ProcessIdToSessionId(GetCurrentProcessId(),out n)?n:uint.MaxValue;}
    [DllImport("kernel32.dll")]static extern bool GetProcessTimes(IntPtr handle,out long created,out long end,out long kernel,out long user);
    public static string Active(int pid,long existedBy=0){
        if(pid<=0||session==uint.MaxValue)return null;
        var handle=OpenProcess(LimitedQuery|Synchronize,false,(uint)pid);
        if(handle==IntPtr.Zero)return null;
        try{
            long created,end,kernel,user;
            if(existedBy>0&&(!GetProcessTimes(handle,out created,out end,out kernel,out user)||created>existedBy))return null;
            uint owner;
            if(!ProcessIdToSessionId((uint)pid,out owner)||owner!=session)return null;
            if(buffer==null)buffer=new StringBuilder(1024);
            int length=buffer.Capacity;
            buffer.Clear();
            if(!QueryFullProcessImageNameW(handle,0,buffer,ref length)||length==0||
                WaitForSingleObject(handle,0)!=Timeout)return null;
            return Path.GetFileNameWithoutExtension(buffer.ToString());
        }catch(ArgumentException){return null;}
        finally{CloseHandle(handle);}
    }
    public static bool IsGame(int id){
        string name=Active(id);
        if(name!=null)return name.Equals(Sensors.Game,StringComparison.OrdinalIgnoreCase);
        // A protected executable may prohibit image lookup. Retain the old
        // session and process-name comparison in that case.
        using(var p=Process.GetProcessById(id))
        using(var self=Process.GetCurrentProcess())
            return p.SessionId==self.SessionId&&!p.HasExited&&p.ProcessName.Equals(Sensors.Game,StringComparison.OrdinalIgnoreCase);
    }
}
}
