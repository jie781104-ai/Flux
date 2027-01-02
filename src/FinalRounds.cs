using System;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
namespace Flux {
sealed partial class PlayLog {
    // The helper can observe process exit before the final regular poll. Reconcile
    // the tail, using in-session timestamps only. Never replay commands or phase flags.
    internal static RoundPerf[] EndRecords(DateTime from,DateTime until,string file){
        var reader=new MatchReader();
        long hz=Stopwatch.Frequency;
        var info=new FileInfo(file);
        if(!info.Exists||info.LastWriteTimeUtc<from.AddSeconds(-2)||info.Length==0)return new RoundPerf[0];
        using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,32768,FileOptions.SequentialScan)){
            const int Max=24*1024*1024;
            if(fs.Length>Max)fs.Seek(-Max,SeekOrigin.End);
            long mark=fs.Position;
            using(var input=new StreamReader(fs)){
                if(mark>0)input.ReadLine();
                string l;int count=0;
                while(++count<=250000&&(l=input.ReadLine())!=null){
                    if(l.Length>1024)continue;
                    // Map-ready can predate Flux, so allow pre-roll for context, then
                    // filter complete stats again by the exact start / stop of this log.
                    reader.Parse(l,hz,from.AddHours(-3),until);
                }
            }
        }
        return reader.Snapshot(hz).Completed.Where(r=>r.When>=from.Ticks&&r.When<=until.Ticks).ToArray();
    }
    internal static RoundPerf[] Reconcile(DateTime from,DateTime until){
        try{
            string dir=Path.GetDirectoryName(MatchReader.FileName);
            if(!Directory.Exists(dir))return new RoundPerf[0];
            var found=new List<RoundPerf>();
            foreach(var f in new DirectoryInfo(dir).EnumerateFiles("ShooterGame*.log")
                .Where(x=>x.LastWriteTimeUtc>=from.AddSeconds(-2)&&
                 (x.FullName==MatchReader.FileName||x.Name.StartsWith("ShooterGame-backup-",StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(x=>x.LastWriteTimeUtc).Take(3)){
                try{found.AddRange(EndRecords(from,until,f.FullName));}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return found.OrderBy(r=>r.When).ToArray();
        }catch{return new RoundPerf[0];}
    }
    internal int Recover(RoundPerf[] results,DateTime until){
        int saved=0;long from=Start.ToUniversalTime().Ticks;
        foreach(var r in results){
            if(r.When<from||r.When>until.Ticks||Rounds.Any(x=>x.When==r.When))continue;
            // Epoch numbers are scoped to readers. Map by observed game time, not by
            // a coincidentally identical counter from a second reader.
            var nearest=During.LastOrDefault(s=>s.Scene!=null&&s.Scene.Ready&&!s.Scene.Practice&&s.Scene.Map==r.Map&&
                s.Time.ToUniversalTime().Ticks<=r.When&&r.When-s.Time.ToUniversalTime().Ticks<20L*TimeSpan.TicksPerSecond);
            r.Scene=nearest==null?-1:nearest.Scene.Id;
            Rounds.Add(r);saved++;
        }
        if(saved!=0){
            Rounds.Sort((a,b)=>a.When.CompareTo(b.When));
            Log("退出时补齐 "+saved+" 个完整回合，仅用于统计。");
        }
        return saved;
    }
    public string RoundLine(bool en){
        if(Rounds.Count==0)return "";
        var r=Rounds[Rounds.Count-1];
        return String.Format(en?"{0} · Round {1} · {2:N0} engine frames · below 120 FPS, game thread {3:N0} / GPU {4:N0} · avg {5:0.00} ms":
            "{0} · Round {1} · 引擎 {2:N0} 帧 · 低于 120 档，游戏线程 {3:N0} / GPU {4:N0} 帧 · 平均帧时间 {5:0.00} ms",
            MatchKind.Label(r.Map,en),r.Number,r.Frames,r.ThreadBelow120,r.GpuBelow120,r.FrameMs);
    }
}
}
