using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
namespace Flux {
sealed class FrameLog {
    // Microsecond durations. No per-frame list is retained after each batch.
    readonly Dictionary<int,int> bins=new Dictionary<int,int>();
    public int Count,Slow,Severe,Worst;
    public long Duration;
    public double Average{get{return Count==0?-1:Count*1000000.0/Duration;}}
    public double Low {get{return Tail(100);}}
    int sortedCount=-1;
    KeyValuePair<int,int>[] longest;
    public double Tail(int divisor){
            if(Count<divisor||bins.Count==0)return -1;
            int n=(Count+divisor-1)/divisor,remaining=n;long sum=0;
            if(sortedCount!=Count){
                longest=bins.OrderByDescending(p=>p.Key).ToArray();
                sortedCount=Count;
            }
            foreach(var bin in longest){
                int k=Math.Min(remaining,bin.Value);sum+=(long)k*bin.Key;
                remaining-=k;if(remaining<=0)break;
            }
            return 1e6*n/sum;
    }
    public FrameLog Snapshot(){
        var copy=new FrameLog{Count=Count,Duration=Duration,Slow=Slow,Severe=Severe,Worst=Worst};
        foreach(var p in bins)copy.bins.Add(p.Key,p.Value);
        return copy;
    }
    public double Latest=-1,Peak=-1;
    public void Add(int[] us,Sample s){
        if(us.Length==0)return;
        long period=0;int max=0;
        foreach(int v in us){
            if(v<=0)continue;
            int qty;bins.TryGetValue(v,out qty);bins[v]=qty+1;
            Count++;period+=v;max=Math.Max(max,v);
            if(v>8333)Slow++;if(v>16667)Severe++;
        }
        if(period==0)return;
        Duration+=period;Worst=Math.Max(Worst,max);
        Latest=us.Length*1e6/period;Peak=Math.Max(Peak,Latest);
        if(s!=null){s.Fps=Latest;s.Frame=1000/Latest;s.Worst=Math.Max(s.Worst,max/1000.0);}
    }
    public string SummaryText(){
        return Count==0?"未获得前台游戏帧，无法评估帧率。":String.Format("前台有效 {0:0.0} 秒   ·   {1:N0} 帧   ·   平均 {2:0.0} FPS   ·   1% Low {3} FPS\n超过 8.33 ms  共 {4} 帧   ·   超过 16.67 ms  共 {5} 帧   ·   最慢 {6:0.00} ms",Duration/1e6,Count,Average,Plot.F(Low,"0.0"),Slow,Severe,Worst/1000.0);
    }
}
sealed partial class PlayLog {
    public readonly DateTime Start=DateTime.Now;
    public readonly Trace Trace=new Trace{Source="极限模式    /    本局前台记录"};
    public FrameLog Frames {get{return Trace.Stat;}}
    public readonly List<Sample> Before=new List<Sample>(),During=new List<Sample>();
    public readonly List<string> Actions=new List<string>();
    public string LastNet="",LastLimit="",Screen="",Device="",Source="",PathSaved="";
    public bool Warn,Authorized,Stopped,Seen,Quiet;
    public readonly LowRun Low=new LowRun();
    public readonly FightGate Fight=new FightGate();
    public string CpuChecked="",SyncResult="";
    public bool CpuRequested,UploadEnabled,MeterReady,PressureSeen;
    public int SyncChecks;
    public readonly Dictionary<int,int> CarriedPauses=new Dictionary<int,int>();
    public readonly List<RoundPerf> Rounds=new List<RoundPerf>();
    long lastRound;
    public readonly Adaptive Coach=new Adaptive();
    public MatchMark NetworkTotals;
    public bool Live,Practice;
    public int SceneId=-1,Excluded,LastMatch=-1;
    public long From;
    public Trace PracticeTrace=new Trace();
    public Trace SceneTrace{get{return Practice?PracticeTrace:Trace;}}
    public string Stage(bool en){
        if(!Live)return en?"Waiting for a ready map · sampling paused":"等待地图就绪，暂不按帧率调优";
        return Practice?(en?"Practice · separate baseline":"训练场 · 独立基线"):(en?"Match · foreground frames":"实战 · 前台采样");
    }
    public bool SetScene(MatchMark scene){
        if(scene!=null&&scene.Inbound>0)NetworkTotals=scene;
        if(scene!=null&&scene.Round!=null&&scene.Round.When>lastRound){
            lastRound=scene.Round.When;
            Rounds.Add(scene.Round);
        }
        int id=scene==null?-1:scene.Id;
        bool live=scene!=null&&scene.Ready;
        if(id==SceneId&&live==Live)return false;
        bool boundary=id!=SceneId;
        Live=live;Practice=scene!=null&&scene.Practice;SceneId=id;
        From=live?scene.From:0;
        if(boundary){
            Coach.SceneBoundary();
            if(Practice)PracticeTrace=new Trace();
            Low.SceneBoundary(SceneTrace.Bins.Count);
        }else Coach.Interrupt();
        if(live&&!Practice)LastMatch=id;
        return true;
    }
    public bool Accept(Sample match,long tick,long us){
        if(!Live||match==null||match.Scene==null||match.Scene.Id!=SceneId||
            Math.Abs(tick-match.Tick)>2L*Stopwatch.Frequency||!match.Scene.Includes(tick,us)||
            tick-(long)(us*(Stopwatch.Frequency/1e6))<From){
            Excluded++;return false;
        }
        return true;
    }
    public string PacketSummary(bool en){
        var m=NetworkTotals;
        if(m==null||m.Inbound<=0)return en?"Game packet totals unavailable":"游戏入站统计未提供";
        return String.Format(en?"Game · {0} connections · received {1:N0} · lost {2:N0} · out of order {3:N0} · no upstream or timing data":
            "游戏 · {0} 段连接 · 入站 {1:N0} · 丢失 {2:N0} · 乱序 {3:N0} · 无上行及逐包时间",m.Connections,m.Inbound,m.Lost,m.Order);
    }
    public readonly PassiveLink passive=new PassiveLink();
    public string wirelessHistory="";
    public int Transfers,HighDelaySamples,OutageSamples,LinkChanges;
    public string LinkState="";
    public List<Flow> Current=new List<Flow>();
    public readonly Dictionary<string,Flow> Peak=new Dictionary<string,Flow>(StringComparer.OrdinalIgnoreCase);
#if QA
    public static readonly string Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Reports");
#else
    public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FluxDesktop","Reports");

#endif
    public void Log(string message){
        if(message!="")Actions.Add(DateTime.Now.ToString("HH:mm:ss")+"    "+message);
    }
    public void Track(List<Flow> flows){
        Current=flows;Transfers++;
        foreach(var f in flows){
            Flow peak;if(!Peak.TryGetValue(f.App,out peak))Peak[f.App]=peak=new Flow{App=f.App};
            peak.Up=Math.Max(peak.Up,f.Up);peak.Down=Math.Max(peak.Down,f.Down);
        }
    }
    public static string Describe(List<Sample> data){
        if(data.Count==0)return "没有可用样本";
        var end=data.Last();var a=new Summary(data.Select(v=>v.Net));
        var b=new Summary(data.Select(v=>v.Lan));
        if(end.Target=="")return "公网探测已暂停";
        if(a.Good==0)return "公网无响应或离线";
        return String.Format("{0}   网关 P95 {1} ms   公网 P95 {2} ms   抖动 {3} ms   回包 {4}/{5}",end.Adapter,Plot.F(b.P95),Plot.F(a.P95),Plot.F(a.Jitter,"0.0"),a.Good,a.N);
    }
    public string Network(){
        if(Quiet)return "本局网络对照，主动探测与应用限速已暂停，未计算丢包率。\n"+passive.Describe()+(wirelessHistory==""?"":"\n"+wirelessHistory);
        if(During.Count>0&&During.Last().Target=="")return "主动探测已暂停，未计算丢包率。";
        var final=During.AsEnumerable().Reverse().TakeWhile(x=>x.Link==During.Last().Link).Reverse().ToList();
        var output=new StringBuilder();
        output.AppendLine("启动前    "+Describe(Before));
        output.AppendLine("游戏期间  "+Describe(final));
        output.AppendLine("全局统计   延迟尖峰或抖动风险 "+HighDelaySamples+" 次采样   ·   出口或双节点中断 "+OutageSamples+" 次采样   ·   链路变更 "+LinkChanges+" 次");
        var watch=new LinkWatch(final);
        output.AppendLine("结束时   "+watch.State+"    "+watch.Metrics+"\n"+watch.Advice);
        if(final.Count==0)return output.ToString();
        if(final.Count<During.Count)output.AppendLine("网络发生切换，仅统计最后一段同网卡、同目标样本。");
        var after=new Summary(final.Select(v=>v.Net));
        var prior=new Summary(Before.Select(v=>v.Net));
        if(prior.Good>=10&&after.Good>=10&&Before.Last().Link==final.Last().Link)
            output.AppendLine("同节点公网 P95 变化 "+(after.P95-prior.P95).ToString("+0;-0;0")+" ms。两段负载不同，仅供参考。");
        else output.AppendLine("同链路有效样本不足，未计算前后差值。");
        var loss=new PacketHealth(final);
        output.AppendLine("丢包监测   "+loss.Details);
        output.AppendLine("网关未响应 "+PacketHealth.Count(final.Select(v=>v.Gateway==""?-2:v.Lan))+"   主节点 "+PacketHealth.Count(final.Select(v=>v.Net))+"   对照节点 "+PacketHealth.Count(final.Select(v=>v.Alt)));
        output.AppendLine(loss.Message);
        output.AppendLine("整卡峰值   ↑ "+TrafficPlot.Rate(final.Max(x=>x.Up))+"    ↓ "+TrafficPlot.Rate(final.Max(x=>x.Down)));
        var offline=final.Last().Target=="";
        if(!offline&&after.Good>=8){
            int same=final.Count(x=>x.Net>after.Avg+15&&x.Up>=2);
            output.AppendLine("公网延迟超过均值 15 ms 且上传 ≥ 2 Mbps 的采样点共 "+same+" 个。");
            output.AppendLine(Summary.Read(final)+"。公网探测不代表游戏服务器 RTT。");
        }
        return output.ToString();
    }
    public string Delta(){
        if(Frames.Duration<10000000)return "实战地图有效前台数据不足 10 秒，不计算提升。";
        return "仅统计已就绪的非训练地图，未做配对校准，不计算提升。";
    }
    public string Text(string recovery){
        var b=new StringBuilder();
        b.AppendLine("Flux "+Updater.CurrentVersion+"    ·    "+(Seen?"游戏运行报告":"待机记录（未检测到游戏）"));
        b.AppendLine(Start.ToString("yyyy-MM-dd HH:mm:ss")+"  —  "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        b.AppendLine(Device);b.AppendLine(Screen);
        b.AppendLine("\n游戏表现");b.AppendLine(Frames.SummaryText());
        b.AppendLine(Delta());
        b.AppendLine("已过滤未就绪或跨场景批次 "+Excluded+" 个。训练场独立校准。");
        b.AppendLine(Audit(false));
        b.AppendLine(RecoverySummary(false));
        b.AppendLine(RoundPerf.Describe(Rounds));
        b.AppendLine("同步资源争用信号 "+Fight.Reviews+" 次，实际后台复核 "+SyncChecks+" 次。是否暂停见执行明细。");
        if(During.Count>0){
            b.AppendLine("最忙逻辑处理器峰值 "+Plot.F(During.Max(s=>s.Hot))+"%   ·   GPU 3D 峰值 "+Plot.F(During.Max(s=>s.Gpu))+"%");
            b.AppendLine("CPU 最高 "+Plot.F(During.Max(s=>s.CpuTemp))+" °C   ·   GPU 最高 "+Plot.F(During.Max(s=>s.GpuTemp))+" °C   ·   GPU 温度限频 "+(During.Any(x=>x.Thermal==1)?"检测到":During.Any(x=>x.Thermal==0)?"未检测到":"未提供"));
            var worst=During.OrderByDescending(x=>x.Worst).First();
            if(worst.Worst>0)b.AppendLine("长帧附近   "+worst.Time.ToString("HH:mm:ss")+"   CPU 最忙 "+Plot.F(worst.Hot)+"%   GPU "+Plot.F(worst.Gpu)+"%   上传 "+TrafficPlot.Rate(worst.Up)+"   公网 "+Plot.F(worst.Net)+" ms。同期数据不能证明因果。");
            if(During.Any(x=>x.Thermal==1))b.AppendLine("建议先检查散热和风扇模式。");
            if(Frames.Count>=100&&Frames.Low<Frames.Average*.65)b.AppendLine("低帧波动明显。请核对多线程渲染并重复相同路线。");
        }
        if(Trace.Bins.Count>0)b.AppendLine(Trace.Finding()+"    ·    未显示 / 有标记 "+Trace.Drops);
        b.AppendLine(GameLoad.Explain(During.Where(v=>v.Scene!=null&&v.Scene.Ready&&!v.Scene.Practice)));
        b.AppendLine("\n网络稳定性");b.AppendLine(PacketSummary(false));b.AppendLine(Network());
        b.AppendLine(PressureReport.Describe(this,false));
        b.AppendLine("应用流量峰值（当前用户会话 TCP / UDP，可能含本机通信）");
        if(Peak.Count==0)b.AppendLine(Quiet?"网络对照期间不采集各应用流量。":"未得到有效的应用流量样本。");
        foreach(var a in Peak.Values.OrderByDescending(f=>f.Up+f.Down).Take(8))
            b.AppendLine(a.App+"    ↑ "+TrafficPlot.Rate(a.Up)+"    ↓ "+TrafficPlot.Rate(a.Down));
        b.AppendLine("\n本局自适应核对 · "+Coach.Windows+" 个前台窗口 · "+Coach.Samples.Count+" 个非训练窗口");
        var threads=ThreadMeter.Describe(this,false);
        if(threads.Length>0)b.AppendLine(threads);
        b.AppendLine(Coach.State);if(Low.Detail!="")b.AppendLine(Low.Detail);b.AppendLine(Adaptive.Correlate(During,Trace));
        b.AppendLine("\n执行明细");b.AppendLine(String.Join("\n",Actions));
        b.AppendLine("\n恢复结果");b.AppendLine(recovery);
        b.AppendLine("— 表示设备未提供读数或样本不足。完整报告只存本机。自动反馈开关仅控制匿名摘要。");
        return b.ToString();
    }
    public string Save(string recovery){
        Directory.CreateDirectory(Folder);
        PathSaved=Path.Combine(Folder,Start.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".txt");
        File.WriteAllText(PathSaved,Text(recovery),new UTF8Encoding(true));
        return PathSaved;
    }
}
}
