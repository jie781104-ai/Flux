using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
namespace Flux {
// Local, per-second summaries only. Never serialize process lists, keystrokes or game memory.
static class TraceStore {
    public static string Folder {get{return Path.Combine(PlayLog.Folder,"Replays");}}
    public static string Save(Trace trace,string kind){
        if(trace.Bins.Count==0)return "";
        Directory.CreateDirectory(Folder);
        string file=Path.Combine(Folder,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+kind+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".ftrace");
        using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new BinaryWriter(stream,Encoding.UTF8)){
            w.Write("FluxTrace2");w.Write(trace.Profile);w.Write(trace.Tail);w.Write(trace.Source);w.Write(trace.Hint??"");w.Write(trace.Low);w.Write(trace.Bins.Count);
            foreach(var b in trace.Bins){
                w.Write(b.Index);w.Write(b.Frames);w.Write(b.Slow);w.Write(b.Severe);w.Write(b.Worst);w.Write(b.Total);
                w.Write(b.Known);w.Write(b.Dropped);w.Write(b.Hot);w.Write(b.Gpu);w.Write(b.Net);w.Write(b.Up);w.Write(b.Free);w.Write(b.Lan);w.Write(b.Temp);w.Write(b.Thermal);w.Write(b.Probed);
            }
        }
        return file;
    }
    public static Trace Recent(string kind){
        try{
            if(!Directory.Exists(Folder))return null;
            foreach(string path in Directory.EnumerateFiles(Folder,kind==""?"*.ftrace":"*-"+kind+"-*.ftrace").OrderByDescending(x=>x).Take(5))try{
                if(new FileInfo(path).Length>9500000)continue;
                using(var reader=new BinaryReader(File.OpenRead(path),Encoding.UTF8)){
                    var version=reader.ReadString();
                    bool modern=version=="FluxTrace2";
                    if(!modern&&version!="FluxTrace1")continue;
                    string profile=modern?reader.ReadString():"unknown";
                    double tail=modern?reader.ReadDouble():-1;
                    var t=new Trace{Profile=profile,SavedTail=tail,Source=reader.ReadString(),Hint=reader.ReadString(),SavedLow=reader.ReadDouble()};
                    int n=reader.ReadInt32();
                    if(n<1||n>86401||t.Source.Length>300||t.Hint.Length>4096)continue;
                    for(int i=0;i<n;i++){
                        var b=new Second{Index=reader.ReadInt32(),Frames=reader.ReadInt32(),Slow=reader.ReadInt32(),Severe=reader.ReadInt32(),Worst=reader.ReadInt32(),Total=reader.ReadInt64(),
                            Known=reader.ReadInt32(),Dropped=reader.ReadInt32(),Hot=reader.ReadDouble(),Gpu=reader.ReadDouble(),Net=reader.ReadDouble(),Up=reader.ReadDouble()};
                        if(modern){b.Free=reader.ReadDouble();b.Lan=reader.ReadDouble();b.Temp=reader.ReadDouble();b.Thermal=reader.ReadInt32();b.Probed=reader.ReadBoolean();}
                        if(b.Index<0||b.Index>86400||i>0&&b.Index<=t.Bins.Last().Index||b.Frames<1||b.Frames>100000||b.Total<=0||b.Worst<1||b.Worst>b.Total||
                            b.Known<0||b.Known>b.Frames||b.Dropped<0||b.Dropped>b.Known||
                            new[]{b.Hot,b.Gpu,b.Net,b.Up}.Any(x=>Double.IsNaN(x)||Double.IsInfinity(x)))throw new InvalidDataException();
                        t.Bins.Add(b);t.Stat.Count+=b.Frames;t.Stat.Duration+=b.Total;t.Stat.Worst=Math.Max(b.Worst,t.Stat.Worst);
                        t.Stat.Slow+=b.Slow;t.Stat.Severe+=b.Severe;
                    }
                    return t;
                }
            }catch{}
        }catch{}
        return null;
    }
}
partial class Desktop {
    void CacheStudy(Trace t,string kind){
        if(demo||t.Bins.Count==0)return;
        t.Source+="    ·    "+DateTime.Now.ToString("MM-dd HH:mm");
        try{TraceStore.Save(t,kind);}catch{Note("曲线只能在本次打开期间查看，未能保存到本机。");}
    }
    void LastStudy(bool calibration){
        Trace t=calibration?completedTrial:run==null?previousTrace:run.Trace;
        if(t==null&&!demo)t=TraceStore.Recent(calibration?"trial":"game");
        PresentStudy(t,true);
    }
}
}