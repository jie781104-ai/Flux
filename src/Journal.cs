using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
namespace Flux {
sealed class SamplerRecovery {
    long retry,last;
    int fails,events;
    public bool Ready {get{return Stopwatch.GetTimestamp()>=retry;}}
    public void Start(){last=Stopwatch.GetTimestamp();events=0;}
    public void Later(){retry=Stopwatch.GetTimestamp()+Stopwatch.Frequency*(1<<Math.Min(5,++fails));}
    public bool Stalled(int count,bool active){return Check(count,active,Stopwatch.GetTimestamp());}
    internal bool Check(int count,bool active,long now){
        if(count!=events||!active){
            if(count>events&&count>=300)fails=0;
            last=now;events=count;return false;
        }
        if(now-last<Stopwatch.Frequency*15)return false;
        last=now;return true;
    }
}
sealed partial class PlayLog {
    public int Interruptions;
    public readonly BurstWatch Bursts=new BurstWatch();
    public long LastFrames;
    public readonly Dictionary<int,FrameLog> Matches=new Dictionary<int,FrameLog>();
    readonly Dictionary<int,DateTime> started=new Dictionary<int,DateTime>();
    public void TrackSlice(int[] us,long tick){
        LastFrames=tick;
        if(Practice)return;
        FrameLog part;
        if(!Matches.TryGetValue(SceneId,out part)){Matches[SceneId]=part=new FrameLog();started[SceneId]=DateTime.Now;}
        part.Add(us,null);
    }
    public string CaptureState(bool en){
        if(!Authorized)return en?"FPS not recording · permission needed":"帧率未录制 · 等待授权";
        if(!Live)return Stage(en);
        if(LastFrames==0||LastFrames<From||Stopwatch.GetTimestamp()-LastFrames>Stopwatch.Frequency*5)
            return en?"No recent foreground frames":"暂无新前台帧";
        return (en?"Recording · ":"录制中 · ")+SceneTrace.Stat.Count+(en?" frames":" 帧");
    }
    public string RecoverySummary(bool en){
        var b=new StringBuilder();
        b.AppendLine((en?"Stream breaks · ":"采集中断次数 · ")+Interruptions+(en?" · gaps excluded":" · 空缺不补帧"));
        b.AppendLine(Budget.Report(en));
        if(Rounds.Count>0)b.AppendLine(RoundLine(en));
        if(!Quiet){
            b.AppendLine(WifiTime.Report(en));
            b.AppendLine(GamePath.Media.Report(en,true));
            b.AppendLine(QueueLoad.Report(en));
            b.AppendLine(GamePath.Report(Trace,en,During));
            b.AppendLine(Cadence.Summary(Trace,en));
        }
        b.Append(Bursts.Report(en));
        foreach(var pair in Matches){
            var f=pair.Value;
            b.Append("\n").Append(SceneName(pair.Key,en)).Append(en?" · segment ":" · 段 ").Append(pair.Key);
            b.AppendFormat(en?"\n{0:HH:mm:ss} · Match · {1:0.0}s · {2:0.0} FPS · 1% Low {3} · >16.67 ms × {4}":
                "\n{0:HH:mm:ss} · 实战 · {1:0.0} 秒 · {2:0.0} FPS · 1% Low {3} · 超过 16.67 ms 共 {4} 帧",started[pair.Key],f.Duration/1e6,f.Average,Plot.F(f.Low,"0.0"),f.Severe);
            b.Append(" · 0.1% Low ").Append(Plot.F(f.Tail(1000),"0.0")).Append(" FPS");
            b.Append("\n").Append(HotSummary(pair.Key,en));
            b.Append("\n").Append(Caps.Describe(pair.Key,en));
        }
        return b.ToString();
    }
    long next;
    readonly string tag=Guid.NewGuid().ToString("N");
    volatile bool finished;
    Task pending;
    public volatile bool SaveFailed;
#if QA
    public bool JournalReady(){return pending!=null&&pending.Wait(4000)&&!SaveFailed;}
#endif
    public static string JournalFolder{get{return Path.Combine(Folder,"Checkpoints");}}
    public string JournalPath{get{return Path.Combine(JournalFolder,tag+".txt");}}
    public void Checkpoint(bool force){
        long now=Stopwatch.GetTimestamp();
        if(finished||!Seen||(!force&&now<next)||pending!=null&&!pending.IsCompleted)return;
        next=now+20*Stopwatch.Frequency;
        // Copy histograms on the dispatcher, sort only on the writer thread.
        var lines=Matches.Select(pair=>new {at=started[pair.Key],frames=pair.Value.Snapshot(),title=SceneName(pair.Key,false)}).ToArray();
        var practice=PracticeTrace.Stat.Snapshot();
        var completed=Rounds.ToList();
        string header="Flux 15 · "+Start.ToString("yyyy-MM-dd HH:mm:ss")+" → "+DateTime.Now.ToString("HH:mm:ss")+
            "\r\n未结算快照 · 只包含已收到的前台帧。中断次数 "+Interruptions+"\r\n"+CaptureState(false)+"\r\n"+Bursts.Report(false)+"\r\n"+PacketSummary(false)+(Quiet?"":"\r\n"+WifiTime.Report(false)+"\r\n"+GamePath.Live(false));
        pending=Task.Run(()=>{
            try{
                var b=new StringBuilder(header);
                foreach(var p in lines)b.AppendLine().Append(p.at.ToString("HH:mm:ss")+" "+p.title+" 实战 ").Append(p.frames.SummaryText());
                if(completed.Count>0)b.AppendLine().Append(RoundPerf.Describe(completed));
                if(practice.Count>0)b.AppendLine().Append("训练场 "+practice.SummaryText());
                if(!finished)WriteSnapshot(JournalPath,b.ToString());
                SaveFailed=false;
            }catch{SaveFailed=true;}
        });
    }
    internal static void WriteSnapshot(string file,string body){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var tmp=file+".pending";
        File.WriteAllText(tmp,body,new UTF8Encoding(true));
        for(int attempt=0;;attempt++){
            try{if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);return;}
            catch(IOException){if(attempt>=3)throw;System.Threading.Thread.Sleep(80);}
        }
    }
    public void CompleteJournal(){
        finished=true;
        var path=JournalPath;
        Action close=()=>{try{if(File.Exists(path))File.Move(path,path+".settled");}catch{}};
        if(pending!=null&&!pending.IsCompleted)pending.ContinueWith(_=>close());else close();
    }
    public static FileInfo LatestLocal(){
        return new[]{Folder,JournalFolder}.Where(Directory.Exists).SelectMany(p=>new DirectoryInfo(p).GetFiles("*.txt"))
            .Where(f=>f.Extension==".txt").OrderByDescending(f=>f.LastWriteTimeUtc).FirstOrDefault();
    }
}
}
