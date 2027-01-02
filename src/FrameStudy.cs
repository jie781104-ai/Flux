using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Flux {
sealed class Second {
    public int Index,Frames,Slow,Severe,Worst,Dropped,Known;
    public string Missing{get{return Known==0?"—":Dropped+"/"+Known;}}
    public long Total;
    public double Hot=-1,Gpu=-1,Net=-1,Up=-1,Free=-1,Lan=-1,Temp=-1; public int Thermal=-1; public bool Probed;
    public double Rate {get{return Total<=0?-1:Frames*1e6/Total;}}
    public double Average {get{return Frames==0?-1:Total/1e3/Frames;}}
    public void Add(int us,Sample s,int drop){
        if(drop>=0){Known++;if(drop==1)Dropped++;}
        Frames++;Total+=us;Worst=Math.Max(Worst,us);
        if(us>8333)Slow++;if(us>16667)Severe++;
        if(s!=null&&!Probed){Hot=s.Hot;Gpu=s.GameGpu;Net=s.Net;Up=s.Up;Free=s.Free;Lan=s.Lan;Temp=s.GpuTemp;Thermal=s.Thermal;Probed=s.Target!=""&&s.Id!="";}
    }
    public string Text(){
        return "第 "+(Index+1)+" 秒    ·    "+Plot.F(Rate,"0.0")+" FPS    ·    最慢 "+Plot.F(Worst/1000.0,"0.00")+" ms    ·    超 8.33 / 16.67 ms   "+Slow+" / "+Severe+" 帧    ·    未显示 "+Missing+"\n最忙逻辑处理器 "+Plot.F(Hot)+"%    ·    游戏 3D "+Plot.F(Gpu)+"%    ·    公网 "+Plot.F(Net)+" ms    ·    上传 "+Plot.F(Up,"0.00")+" Mbps";
    }
}
sealed class Trace {
    public readonly List<Second> Bins=new List<Second>();
    public readonly FrameLog Stat=new FrameLog();
    public string Source="",Hint="";
    public long Origin,Last;
    // Retain only the last few severe frame spans / capture holes in QPC time.
    // A slow frame in the same *second* is weak evidence if it missed the RX stall.
    readonly long[] lateStart=new long[96],lateEnd=new long[96];
    int nextLate,lateCount;
    void AddLate(long a,long b){
        lateStart[nextLate]=a;lateEnd[nextLate]=b;
        nextLate=(nextLate+1)%lateEnd.Length;
        if(lateCount<lateEnd.Length)lateCount++;
    }
    internal bool Covered(long a,long b){
        if(Origin<=0||a<Origin||b>Last||a>b)return false;
        for(int j=0;j<lateCount;j++){
            int i=(nextLate+lateEnd.Length-1-j)%lateEnd.Length;
            if(lateEnd[i]<a)return true;
            if(lateStart[i]<=b)return false;
        }
        return lateCount<lateEnd.Length;
    }
    long probeTick;
    public int Split;
    public double SavedLow=-1,SavedTail=-1;
    public double Tail {get{return SavedTail>0?SavedTail:Stat.Tail(1000);}}
    public string Profile="unknown";
    public double Low {get{return SavedLow>0?SavedLow:Stat.Low;}}
    public bool Complete{get{return Stat.Duration>=45000000;}}
    public void Push(int[] us,long end,List<Sample> nearby,bool limit,string marks="",Sample live=null){
        if(us.Length==0)return;
        long hz=Stopwatch.Frequency,period=0;foreach(int sample in us)period+=sample;
        double scale=hz/1e6;
        long start=end-(long)(period*scale);
        if(Origin==0)Origin=start;
        if(Last>0&&start-Last>hz/2)Split++;
        if(Last>0&&start-Last>hz/50)AddLate(Last,start);
        long offset=0;int used=0;
        Sample s=null;
        foreach(int v in us){
            if(limit&&Stat.Duration+offset>=45000000)break;
            if(v<=0)continue;
            long stamp=start+(long)(offset*scale);
            if(v>16667)AddLate(stamp,stamp+(long)(v*scale));
            int sec=(int)Math.Max(0,(stamp-Origin)/hz);
            if(sec>86400)break;
            if(Bins.Count==0||Bins[Bins.Count-1].Index!=sec||s==null&&used==0){
                if(Bins.Count==0||Bins[Bins.Count-1].Index!=sec)Bins.Add(new Second{Index=sec});
                s=null;
                if(nearby!=null)for(int k=nearby.Count-1;k>=0&&nearby[k].Tick>=stamp-2*hz;k--){
                    if(nearby[k].Tick<=stamp+hz/2){s=nearby[k];break;}
                }
            }
            var bin=Bins[Bins.Count-1];
            if(s!=null&&!bin.Probed&&s.Target!=""&&s.Id!=""){
                if(s.Tick<=probeTick)s=null;
                else probeTick=s.Tick;
            }
            bin.Add(v,s,used>=marks.Length?-1:marks[used]=='1'?1:marks[used]=='0'?0:-1);
            s=null; // The same immutable sample has already been applied to this bucket.
            offset+=v;used++;
        }
        Last=start+(long)(offset*scale);
        Stat.Add(used==us.Length?us:us.Take(used).ToArray(),live);
    }
    public static Trace From(FrameReport data,List<Sample> nearby,string name,bool limit){
        var a=new Trace{Source=name};
        var chunk=new List<int>();var marks=new StringBuilder();long prev=0;
        foreach(var f in data.Main){
            int us=(int)Math.Max(1,Math.Round(f.Ms*1000));
            if(prev>0&&(Math.Abs((f.Tick-prev)*1e6/Stopwatch.Frequency-us)>5000||chunk.Count>=600)){
                a.Push(chunk.ToArray(),prev,nearby,limit,marks.ToString());chunk.Clear();marks.Clear();
                if(limit&&a.Complete)break;
            }
            chunk.Add(us);marks.Append(f.Dropped==1?'1':f.Dropped==0?'0':'?');prev=f.Tick;
        }
        if(chunk.Count>0)a.Push(chunk.ToArray(),prev,nearby,limit,marks.ToString());
        a.Hint=GameLoad.Explain(nearby==null?null:nearby.Where(t=>t.Tick>=a.Origin-Stopwatch.Frequency/2&&t.Tick<=a.Last+Stopwatch.Frequency/2));
        return a;
    }
    public string Drops{get{int n=Bins.Sum(x=>x.Known);return n==0?"标记不可用":Bins.Sum(x=>x.Dropped).ToString("N0")+" / "+n.ToString("N0");}}
    public Second Lowest {get{return Bins.Where(b=>b.Total>=800000).OrderBy(b=>b.Rate).FirstOrDefault();}}
    public Second Longest {get{return Bins.OrderByDescending(b=>b.Worst).FirstOrDefault();}}
    public double Best(int span){
        double top=-1;int n=0;long total=0;
        for(int j=0;j<Bins.Count;j++){
            var b=Bins[j];n+=b.Frames;total+=b.Total;
            if(j>=span){n-=Bins[j-span].Frames;total-=Bins[j-span].Total;}
            if(j+1<span||b.Index-Bins[j+1-span].Index!=span-1||total<span*980000L)continue;
            top=Math.Max(top,n*1e6/total);
        }
        return top;
    }
    public string Finding(){
        var lo=Lowest;var max=Longest;
        if(max==null)return "等候前台帧时间。";
        return (lo==null?"不足一秒":("第 "+(lo.Index+1)+" 秒最低 "+Plot.F(lo.Rate,"0.0")+" FPS"))+"    ·    第 "+(max.Index+1)+" 秒最慢帧 "+Plot.F(max.Worst/1000.0,"0.00")+" ms    ·    超 8.33 ms 共 "+Stat.Slow+" 帧";
    }
}
sealed class Trial {
    public double Peak,Best,Avg,Low;
    public int Mode;
    public string Key;
    public static string[] Names={"原始设置","极限模式","极限＋自选设置"};
    internal static string VideoSettings(){
        try{
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"VALORANT\Saved\Config");
            if(!Directory.Exists(root))return "";
            var files=Directory.EnumerateDirectories(root).Take(60).Concat(new[]{root})
                .SelectMany(d=>new[]{"WindowsClient","Windows"}.Select(f=>new FileInfo(Path.Combine(d,f,"GameUserSettings.ini"))));
            var ini=files.Where(f=>f.Exists&&f.Length<1048576).OrderByDescending(f=>f.LastWriteTimeUtc).FirstOrDefault();
            if(ini==null)return "";
            var keys=new[]{"resolutionsizex=","resolutionsizey=","sg.","busevsync=","frameratelimit=","fullscreenmode="};
            var lines=File.ReadLines(ini.FullName).Select(x=>x.Trim().ToLowerInvariant()).Where(x=>keys.Any(k=>x.StartsWith(k,StringComparison.Ordinal))).OrderBy(x=>x).ToArray();
            if(!lines.Any(x=>x.StartsWith(keys[0]))||!lines.Any(x=>x.StartsWith(keys[1])))return "";
            return String.Join("|",lines);
        }catch{return "";}
    }
    public static string Fingerprint(Hardware h,bool ac){
        var video=VideoSettings();
        if(video.Length==0)return "";
        string text=String.Join("|","range-local-12.0",video,h.Cpu,h.Gpu,h.Model,h.Driver,h.Video,h.Memory,ac?"ac":"dc");
        using(var hash=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");
    }
    public static Trial Make(Trace t,string key,int mode){
        if(!t.Complete||t.Split>0||t.Stat.Low<=0||t.Best(5)<=0||t.Last-t.Origin>46*Stopwatch.Frequency)return null;
        return new Trial{Avg=t.Stat.Average,Low=t.Stat.Low,Peak=t.Best(1),Best=t.Best(5),Mode=mode,Key=key};
    }
    static string Folder{get{return Path.Combine(PlayLog.Folder,"Trials");}}
    public void Save(){
        Directory.CreateDirectory(Folder);
        string file=Path.Combine(Folder,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".tsv");
        var c=CultureInfo.InvariantCulture;
        File.WriteAllText(file,String.Join("\t",Key,Mode.ToString(c),Peak.ToString("R",c),Best.ToString("R",c),Avg.ToString("R",c),Low.ToString("R",c)));
    }
    public static List<Trial> Read(string key){
        var a=new List<Trial>();
        if(String.IsNullOrEmpty(key)||!Directory.Exists(Folder))return a;
        foreach(var f in Directory.EnumerateFiles(Folder,"*.tsv").OrderByDescending(x=>x).Take(180))try{
            if(new FileInfo(f).Length>1024)continue;
            var z=File.ReadAllText(f).Trim().Split('\t');
            if(z.Length!=6||z[0]!=key)continue;
            var v=z.Skip(2).Select(x=>Double.Parse(x,CultureInfo.InvariantCulture)).ToArray();
            int mode=int.Parse(z[1]);
            if(mode<0||mode>=Names.Length||!v.All(x=>x>0&&x<10000))continue;
            a.Add(new Trial{Mode=mode,Key=key,Peak=v[0],Best=v[1],Avg=v[2],Low=v[3]});
        }catch{}
        return a;
    }
    public static string Compare(IEnumerable<Trial> values){
        var lines=new List<string>();var done=new List<Trial>();
        for(int i=0;i<Names.Length;i++){
            var a=values.Where(x=>x.Mode==i).Take(3).ToArray();
            string line=Names[i]+"   "+a.Length+"/3";
            if(a.Length>0){
                var t=new Trial{Mode=i,Peak=LinkWatch.Median(a.Select(x=>x.Peak)),Best=LinkWatch.Median(a.Select(x=>x.Best)),Avg=LinkWatch.Median(a.Select(x=>x.Avg)),Low=LinkWatch.Median(a.Select(x=>x.Low))};
                line+=String.Format("     峰值 {0:0.0}    最佳 5 秒 {1:0.0}    平均 {2:0.0}    1% Low {3:0.0}",t.Peak,t.Best,t.Avg,t.Low);
                if(a.Length==3)done.Add(t);
            }
            lines.Add(line);
        }
        string verdict="基准和极限组需各完成 3 轮有效训练场校准。";
        var before=done.FirstOrDefault(x=>x.Mode==0);
        var after=done.FirstOrDefault(x=>x.Mode==1);
        if(before!=null&&after!=null&&before.Avg>0&&before.Low>0){
            verdict=String.Format("训练场 3+3 轮中位数差值 · 平均 {0:+0.0;-0.0;0.0}% · 1% Low {1:+0.0;-0.0;0.0}%\n需保持同一路线，结果不能外推排位。",
                100*(after.Avg/before.Avg-1),100*(after.Low/before.Low-1));
        }
        return verdict+"\n"+String.Join("\n",lines);
    }
}
}
