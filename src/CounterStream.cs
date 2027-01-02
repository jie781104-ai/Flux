using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Flux {
// Keep a single PDH query per sensor. Read only the required counter, not all
// counters of every object. Retain the original category reader as fallback.
sealed class CounterStream {
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhOpenQueryW(string source,IntPtr user,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr user,out IntPtr counter);
    [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint flags,ref uint size,out uint count,IntPtr data);
    [DllImport("pdh.dll")]static extern uint PdhCloseQuery(IntPtr query);
    readonly string path;
    IntPtr query,data,counter;
    uint size,filled;
    bool failed;
    int misses;
    public CounterStream(string value){path=value;}
    ~CounterStream(){Close();}
    void Close(){
        if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;}
        if(data!=IntPtr.Zero){Marshal.FreeHGlobal(data);data=IntPtr.Zero;}
    }
    bool Disable(){failed=true;Close();return false;}
    bool Collect(out int count){
        count=0;
        if(failed)return false;
        try{
            if(query==IntPtr.Zero){
                if(IntPtr.Size!=8||PdhOpenQueryW(null,IntPtr.Zero,out query)!=0||
                    PdhAddEnglishCounterW(query,path,IntPtr.Zero,out counter)!=0||PdhCollectQueryData(query)!=0)return Disable();
                return true;
            }
            if(PdhCollectQueryData(query)!=0)return Disable();
            for(int i=0;i<3;i++){
                uint bytes=size,n;
                uint ret=PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out n,data);
                if(ret==0&&n>0&&n<=size/24){filled=Math.Min(bytes,size);count=(int)n;return true;}
                if(ret!=0x800007D2)return Disable();
                if(size>0){
                    bytes=0;
                    if(PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out n,IntPtr.Zero)!=0x800007D2)return Disable();
                }
                if(bytes==0||bytes>8388608)return Disable();
                IntPtr replacement=Marshal.AllocHGlobal((int)bytes+8192);
                if(data!=IntPtr.Zero)Marshal.FreeHGlobal(data);
                data=replacement;size=bytes+8192;
            }
        }catch{}
        return Disable();
    }
    // PDH builds fresh native rows each time. Never cache a pointer or a value.
    // Reuse immutable names only after exact, bounded comparison including NUL.
    struct EngineRow { public string Name,Key; }
    EngineRow[] previous=new EngineRow[0];
    readonly char[] check=new char[257];
    bool SameName(IntPtr pointer,string name){
        if(name==null||name.Length>=check.Length)return false;
        long at=pointer.ToInt64()-data.ToInt64();
        if(at<0||at>filled-2L*(name.Length+1))return false;
        Marshal.Copy(pointer,check,0,name.Length+1);
        if(check[name.Length]!=0)return false;
        for(int k=0;k<name.Length;k++)if(check[k]!=name[k])return false;
        return true;
    }
    string Item(int i,out double value,bool reuse=false){
        var entry=IntPtr.Add(data,i*24);
        value=-1;
        if((uint)Marshal.ReadInt32(entry,8)>1)return null;
        double v=BitConverter.Int64BitsToDouble(Marshal.ReadInt64(entry,16));
        if(Double.IsNaN(v)||Double.IsInfinity(v)||v<0)return null;
        value=Math.Min(v,100);
        IntPtr ptr=Marshal.ReadIntPtr(entry);
        if(ptr==IntPtr.Zero)return null;
        if(!reuse)return Marshal.PtrToStringUni(ptr);
        var old=previous[i].Name;
        if(SameName(ptr,old))return old;
        string name=Marshal.PtrToStringUni(ptr);
        int offset=name.IndexOf("engtype_3D",StringComparison.OrdinalIgnoreCase)<0?-1:name.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
        previous[i]=new EngineRow{Name=name,Key=offset<0?null:name.Substring(offset)};
        return name;
    }
    public bool Fallback {get{return failed;}}
    public bool Cpu(out double[] a){
        a=null;int n;
        if(!Collect(out n))return false;
        a=new double[Environment.ProcessorCount];
        for(int i=0;i<a.Length;i++)a[i]=-1;
        int hits=0;
        for(int i=0;i<n;i++){
            double v;int k;
            if(Int32.TryParse(Item(i,out v),out k)&&k>=0&&k<a.Length){a[k]=v;hits++;}
        }
        if(hits>0)misses=0;
        return hits!=0||++misses<3||Disable();
    }
    readonly Dictionary<string,double> engines=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
    public bool Gpu(int pid,out double total,out double game,out string best){
        total=game=-1;best="";int n;
        if(!Collect(out n))return false;
        bool reuse=n<=8192;
        return ReadEngines(pid,n,reuse,out total,out game,out best);
    }
#if QA
    internal int LastCount;
    internal bool TestRows(int pid,bool reuse,out double total,out double game,out string best){
        int n;if(!Collect(out n)){total=game=-1;best="";return false;}
        LastCount=n;
        return ReadEngines(pid,n,reuse,out total,out game,out best);
    }
    internal bool SameRows(int pid){
        if(LastCount<=0||LastCount>8192)return false;
        double t,g,x,y;string a,b;
        bool f=ReadEngines(pid,LastCount,false,out t,out g,out a);
        bool h=ReadEngines(pid,LastCount,true,out x,out y,out b);
        if(!f||!h||t!=x||g!=y||a!=b)return false;
        for(int i=0;i<LastCount;i++){
            string direct=Item(i,out x,false),cached=Item(i,out y,true);
            if(direct!=cached||x!=y)return false;
        }
        return true;
    }
#endif
    bool ReadEngines(int pid,int n,bool reuse,out double total,out double game,out string best){
        total=game=-1;best="";
        if(reuse&&n>previous.Length)Array.Resize(ref previous,Math.Min(n+64,8192));
        engines.Clear();string prefix="pid_"+pid+"_";
        for(int i=0;i<n;i++){
            double val,used;
            string row=Item(i,out val,reuse);
            if(row==null)continue;
            string key;
            if(reuse){
                key=previous[i].Key;
                if(key==null)continue;
            }else{
                if(row.IndexOf("engtype_3D",StringComparison.OrdinalIgnoreCase)<0)continue;
                int offset=row.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
                if(offset<0)continue;
                key=row.Substring(offset);
            }
            engines.TryGetValue(key,out used);
            engines[key]=used+val;
            total=Math.Max(total,Math.Min(100,used+val));
            if(pid>0&&val>game&&row.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){
                game=val;best=key;
            }
        }
        if(total>=0)misses=0;
        return total>=0||++misses<3||Disable();
    }
}
}
