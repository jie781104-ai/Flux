using System;
using System.Text;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace Flux {
// Only derived phase flags and inbound counters leave the reader. No log text,
// map name, URL, account identifier or key events are added to feedback.
sealed class MatchMark {
    public int Id;
    public long From;
    public bool Ready,Practice,Intermission;
    public long Inbound,Lost,Order;
    public int Connections;
    public RoundPerf Round;
    public string Map="";
    // Immutable view. A file read can include many complete rounds and a return to the menu.
    public RoundPerf[] Completed;
    public bool ThreadLimited;
    public bool Includes(long end,long us){
        return Ready&&us>0&&end-(long)(us*(Stopwatch.Frequency/1e6))>=From;
    }
}
sealed class MatchReader {
    internal static readonly string FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VALORANT","Saved","Logs","ShooterGame.log");
    readonly byte[] block=new byte[32768];
    readonly StringBuilder line=new StringBuilder(256);
    long offset,from,total,lost,order,pending=-1,dropped=-1;
    int pid,epoch,connections;
    bool betweenRounds,ready,practice,inStats,hasMatch,discard;
    DateTime born,created;
    string map="";
    readonly RoundReader rounds=new RoundReader();
    RoundPerf lastRound;
    DateTime completedAt;
    long freshUntil;
    RoundPerf[] history=new RoundPerf[0];
    string safeMap="";
    void Keep(RoundPerf result,long tick,DateTime now){
        // One immutable array published per accepted result. Metadata only, bounded to this process.
        if(history.Any(r=>r.When==result.When||r.Scene==result.Scene&&r.Number==result.Number))return;
        int copy=Math.Min(255,history.Length);
        var update=new RoundPerf[copy+1];
        Array.Copy(history,history.Length-copy,update,0,copy);update[copy]=result;history=update;
        if(result.Scene==epoch&&ready&&result.When>=now.AddSeconds(-8).Ticks&&!MatchKind.Team(result.Map)){
            lastRound=result;
            freshUntil=tick+(long)(Math.Min(8,8-(now.Ticks-result.When)/(double)TimeSpan.TicksPerSecond)*Stopwatch.Frequency);
        }
    }
    void ResetPhase(){
        betweenRounds=ready=practice=inStats=hasMatch=false;
        from=0;map=safeMap="";epoch++;rounds.Reset();lastRound=null;freshUntil=0;completedAt=DateTime.MinValue;
        offset=0;line.Clear();discard=false;
        total=lost=order=connections=0;pending=dropped=-1;
    }
    static bool Has(string text,string marker){return text.IndexOf(marker,StringComparison.Ordinal)>=0;}
    internal void Parse(string text,long tick,DateTime minUtc,DateTime now){
        if(text.Length==0)return;
        if(text[0]=='['){
            inStats=false;
            bool update=Has(text,"LogMapLoadModel: Update:");
            bool pause=Has(text,"::OnRoundEnded");
            bool stats=Has(text,"LogAresNetDriver: Printing NetDriver Stats");
            bool perf=Has(text,"LogClientPerRoundTelemetryComponent:");
            bool completed=Has(text,"LogShooterGameState: Match Ended: Completion State: 'Completed'");
            if(!perf&&rounds.Pending)rounds.Reset();
            bool startRound=perf&&Has(text,"End of Round Perf statistics");
            if(!update&&!pause&&!stats&&!startRound&&!completed)return;
            DateTime time;
            if(text.Length<25||!DateTime.TryParseExact(text.Substring(1,23),"yyyy.MM.dd-HH.mm.ss:fff",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out time)||time<minUtc||time>now.AddSeconds(5))return;
            if(completed){
                if(ready&&!practice&&hasMatch)completedAt=time;
                return;
            }
            if(startRound){
                rounds.Reset();
                // Completion time and performance time are game timestamps. A delayed read is still
                // valid for reporting, never an excuse to act on an old match.
                if(ready&&!practice&&hasMatch)rounds.Begin(time,safeMap,epoch,
                    completedAt!=DateTime.MinValue&&time>=completedAt&&(time-completedAt).TotalSeconds<=10);
                return;
            }
            if(stats){
                inStats=hasMatch&&!practice;pending=dropped=-1;hasMatch=false;
                if(ready){ready=false;epoch++;}
                return;
            }
            if(pause&&ready){betweenRounds=true;from=Math.Max(from,tick+3L*Stopwatch.Frequency);return;}
            if(!update)return;
            int a=text.IndexOf("[Map Name: ",StringComparison.Ordinal);
            int b=a<0?-1:text.IndexOf(" |",a+11,StringComparison.Ordinal);
            string name=b>a+11&&b-a<90?text.Substring(a+11,b-a-11):"";
            bool range=name.StartsWith("Range",StringComparison.OrdinalIgnoreCase);
            bool live=name.Length>0&&name!="Init"&&!name.StartsWith("MainMenu")&&!name.StartsWith("CharacterSelect")&&
                Has(text,"[Local World: TRUE |")&&Has(text,"[Match Setup: TRUE |")&&Has(text,"[Map Ready: TRUE |")&&Has(text,"[Map Complete: FALSE |");
            if(map!=name||ready!=live){
                if(map!=name)hasMatch=false;
                epoch++;betweenRounds=false;ready=live;map=name;practice=range;lastRound=null;
                safeMap=MatchKind.Safe(name);completedAt=DateTime.MinValue;freshUntil=0;
                from=tick+5L*Stopwatch.Frequency;
            }
            if(live)hasMatch=true;
            return;
        }
        if(rounds.Pending){
            var result=rounds.Feed(text);
            if(result!=null)Keep(result,tick,now);
        }
        if(!inStats)return;
        int colon=text.IndexOf(':');
        if(colon<=0||colon>40)return;
        string key=text.Substring(0,colon).Trim(' ','-','>','\t');
        int start=colon+1;
        while(start<text.Length&&text[start]==' ')start++;
        int stop=start;
        while(stop<text.Length&&Char.IsDigit(text[stop]))stop++;
        long n;
        if(!long.TryParse(text.Substring(start,stop-start),out n)||n<0||n>1000000000)return;
        if(key=="InTotalPackets")pending=n;
        if(key=="InTotalPacketsLost")dropped=n;
        if(key=="InOutOfOrderPackets"){
            if(pending>0&&dropped>=0&&dropped<=pending&&n<=pending){
                total+=pending;lost+=dropped;order+=n;connections++;
            }
            inStats=false;
        }
    }
    internal MatchMark Snapshot(long tick){
        return new MatchMark{Id=epoch,Map=safeMap,Completed=history,Round=lastRound,ThreadLimited=ready&&tick<=freshUntil&&lastRound!=null&&lastRound.ThreadLimited,Ready=ready&&tick>=from,Intermission=ready&&betweenRounds&&tick<from,Practice=practice,From=from,Inbound=total,Lost=lost,Order=order,Connections=connections};
    }
    public MatchMark Read(int current,long tick){
        if(current==0&&pid==0)return null;
        try{
            if(current>0&&current!=pid){
                ResetPhase();history=new RoundPerf[0];pid=current;created=DateTime.MinValue;
                born=DateTime.UtcNow.AddSeconds(-2);
                try{using(var p=Process.GetProcessById(pid))born=p.StartTime.ToUniversalTime().AddSeconds(-3);}catch{}
            }
            var info=new FileInfo(FileName);
            if(!info.Exists){ResetPhase();return null;}
            if(info.CreationTimeUtc!=created||info.Length<offset){
                ResetPhase();created=info.CreationTimeUtc;
            }
            if(info.Length!=offset){
                using(var f=File.Open(FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    long end=f.Length;
                    if(end-offset>8388608){ResetPhase();offset=end-8388608;discard=true;}
                    f.Position=offset;
                    DateTime now=DateTime.UtcNow;
                    while(offset<end){
                        int n=f.Read(block,0,(int)Math.Min(end-offset,block.Length));
                        if(n<=0)throw new EndOfStreamException();
                        for(int i=0;i<n;i++){
                            char ch=(char)block[i];
                            if(ch=='\n'){
                                if(!discard)Parse(line.ToString(),tick,born,now);
                                line.Clear();discard=false;
                            }else if(ch!='\r'&&!discard){
                                if(line.Length<1024)line.Append(ch);
                                else discard=true;
                            }
                        }
                        offset+=n;
                    }
                }
            }
            if(current==0)ready=false;
            return Snapshot(tick);
        }catch{ResetPhase();return null;}
        finally{if(current==0)pid=0;}
    }
}
}
