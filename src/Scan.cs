using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.IO;

namespace Flux {
class Finding {
    public string Title,Detail,Link;
    public bool Check;
    public Finding(string title,string detail,bool check=false,string link=null){Title=title;Detail=detail;Check=check;Link=link;}
}
class Audit {
    static string Val(string[] lines,string property){
        var entry=lines.LastOrDefault(l=>l.StartsWith(property+"=",StringComparison.OrdinalIgnoreCase));
        return entry==null?"":entry.Substring(property.Length+1).Trim();
    }
    static Finding RenderSettings(){
        const string title="大幅转向与多线程渲染";
        try{
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"VALORANT\Saved\Config");
            if(Directory.Exists(root)){
                var files=Directory.GetDirectories(root).Take(60)
                    .SelectMany(p=>new[]{Path.Combine(p,"Windows"),Path.Combine(p,"WindowsClient"),p})
                    .Concat(new[]{root}).Select(p=>new FileInfo(Path.Combine(p,"RiotUserSettings.ini")))
                    .Where(f=>f.Exists&&f.Length<=1024*1024).OrderByDescending(f=>f.LastWriteTime);
                var latest=files.FirstOrDefault();
                if(latest!=null){
                    var ini=File.ReadAllLines(latest.FullName);
                    bool enabled;
                    if(Boolean.TryParse(Val(ini,"EAresBoolSettingName::MultithreadedRenderingEnabled"),out enabled)){
                        string note=enabled?"多线程渲染已开。可在训练场分别测试走动、原地转身和边走边转。":"多线程渲染已关。若游戏支持，先在「视频 → 图像质量」开启，再走相同路线对比 1% Low。";
                        bool capped;
                        if(Boolean.TryParse(Val(ini,"EAresBoolSettingName::LimitFramerateAlways"),out capped)&&capped)
                            note+=" 已启用始终限帧，目标 "+Val(ini,"EAresFloatSettingName::MaxFramerateAlways")+" FPS。";
                        return new Finding(title,note+"  最近保存于 "+latest.LastWriteTime.ToString("MM/dd HH:mm")+"，以游戏内为准。",!enabled,"capture");
                    }
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new Finding(title,"未读到明确开关。请在游戏内核对多线程渲染，比较静止与转向时的帧时间。",false,"capture");
    }
    static Finding Settings(){
        try{
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"VALORANT\Saved\Config");
            if(Directory.Exists(path)) {
                var list=new List<FileInfo>();
                foreach(var d in new[]{path}.Concat(Directory.GetDirectories(path).Take(60)))
                    foreach(var sub in new[]{"WindowsClient","Windows"}){
                        var file=new FileInfo(Path.Combine(d,sub,"GameUserSettings.ini"));
                        if(file.Exists&&file.Length<1024*1024)list.Add(file);
                    }
                if(list.Count>0){
                    var ini=list.OrderByDescending(f=>f.LastWriteTime).First();
                    string[] lines=File.ReadAllLines(ini.FullName);
                    double cap;bool capped=Double.TryParse(Val(lines,"FrameRateLimit"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out cap)&&cap>0;
                    bool sync=Val(lines,"bUseVSync").Equals("True",StringComparison.OrdinalIgnoreCase);
                    string x=Val(lines,"ResolutionSizeX"),y=Val(lines,"ResolutionSizeY");
                    var info=new List<string>();
                    if(x!=""&&y!="")info.Add(x+" × "+y);
                    if(ini.IsReadOnly)info.Add("文件只读");
                    if(sync)info.Add("垂直同步已开");
                    if(capped)info.Add("配置帧率限制 "+cap);
                    info.Add("最近修改的本机配置，实际以游戏内视频设置为准");
                    return new Finding("游戏画面与帧率限制",String.Join("  ·  ",info),sync||capped);
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new Finding("游戏画面与帧率限制","本地未找到可读配置。请在游戏内核对「始终限制 FPS」、垂直同步和多线程渲染。");
    }
    public static List<Finding> Run(Hardware hw,List<Sample> data,FrameReport report,bool skipProbes=false){
        var result=new List<Finding>();var s=data.LastOrDefault()??new Sample();
        var link=data.AsEnumerable().Reverse().TakeWhile(x=>x.Link==s.Link).Reverse().ToList();
        var game=data.Where(x=>x.Game).ToList();
        if(skipProbes||s.Target==""){
            result.Add(new Finding("网络稳定性","主动探测已暂停，未评估公网延迟或丢包。请对照游戏内 RTT 抖动与收发丢包。"));
        }else{
            var net=new Summary(link.Select(x=>x.Net));var lan=new Summary(link.Select(x=>x.Lan));
            bool netIssue=net.N>=6&&net.Good>0&&(net.Loss>=3||net.Jitter>=8||net.Avg>85);
            result.Add(new Finding("网络稳定性",Summary.Read(link)+"。游戏内可同时打开「数据统计」中的 RTT 和丢包曲线。公网节点不等于游戏服务器。",netIssue,"tune"));
            var loss=new PacketHealth(link);
            var diagnostic=new LinkWatch(link);
            result.Add(new Finding("延迟尖峰与拥塞",diagnostic.State+"   "+diagnostic.Metrics+"。"+diagnostic.Advice,diagnostic.Warning,"tune"));
            result.Add(new Finding("丢包与上传拥塞",loss.Message+"  "+loss.Details,loss.Common>=2||loss.Errors>0,"tune"));
            result.Add(new Finding("本地链路",s.Adapter+"   ·   "+(lan.Good<3?"网关有效回包不足":("网关 P95 "+Plot.F(lan.P95)+" ms"))+"。"+(s.Wifi?"Wi-Fi 波动时，可在同一位置对比网线或不同频段。":"请核对当前路由是否经过 VPN 或虚拟网卡。"),s.Wifi&&lan.P95>15,"tune"));
        }
        double up=skipProbes?-1:link.Select(x=>x.Up).DefaultIfEmpty(-1).Max();
        result.Add(new Finding("上传占用",up<0?"暂无上传数据。":"网卡上传峰值 "+TrafficPlot.Rate(up)+"。若延迟尖峰与上传重合，试暂停下载器再复测。",false,"tune"));
        result.Add(new Finding("电源状态",Power.AC?"已接电源。若负载高时掉帧，可比较专注前后的 1% Low。":"未确认接入交流电。笔记本建议先接电，再测试帧率。",!Power.AC,"ms-settings:powersleep"));
        var bars=Session.Read(2);var rec=Session.Read(0);var cap=Session.Read(1);
        result.Add(new Finding("Windows 游戏模式",bars==0?"检测到显式关闭，可以在专注设置选择临时开启。":bars==1?"已检测到启用偏好。":"遵循系统默认设置，请在 Windows 设置中核实。",bars==0,"ms-settings:gaming-gamemode"));
        result.Add(new Finding("游戏录制",rec==0||cap==0?"检测到录制或捕获已关闭。":"未明确禁用捕获。无需录制时可在专注期间临时关闭，保留原值。",rec==1&&cap==1,"ms-settings:gaming-gamedvr"));
        result.Add(RenderSettings());result.Add(Settings());
        var overlays=new[]{"NVIDIA Overlay","obs64","GameBar","Discord","Overwolf","Medal","RTSS"}.Where(Sensors.Running).ToArray();
        result.Add(new Finding("叠加层与录制工具",overlays.Length==0?"未检测到已知的录制或叠加层进程。":String.Join("、",overlays)+" 正在运行。进程存在不代表已开启录制，可手动暂停后对比。"));
        bool tight=s.Free>=0&&(s.Free<1.5||s.Mem>=90);
        result.Add(new Finding("内存压力",s.Free<0?"可用内存数据不足。":("可用 "+Plot.F(s.Free,"0.0")+" / "+Plot.F(s.Total,"0.0")+" GB。"+(tight?"先保存工作并关闭不需要的大型程序。":"暂未发现明显的内存压力。")),tight));
        result.Add(new Finding("内存布局",hw.Memory+"。"+(hw.Sticks==1?"仅识别到一条物理内存，升级前请核对主板插槽、板载内存和设备规格。":"不根据条数推断通道模式。")));
        var cpu=new Summary(game.Select(x=>x.Cpu));var gpu=new Summary(game.Select(x=>x.Gpu));
        result.Add(new Finding("游戏运行时的 CPU 负载",cpu.Good<5?"请运行游戏至少 5 秒后重新体检。":"整机 CPU P95 为 "+Plot.F(cpu.P95)+"%。"+(cpu.P95>90?"排查高占用后台程序。":"总负载正常时，单个核心仍可能满载。"),cpu.P95>90));
        result.Add(new Finding("游戏实际用卡与瓶颈",GameLoad.Explain(game),game.Any(x=>x.GameGpu>=93||x.Thermal==1),"ms-settings:display-advancedgraphics"));
        result.Add(new Finding("游戏运行时的 GPU 负载",gpu.Good<5?"游戏样本不足或驱动不提供 3D 计数器。":"整机最忙 3D 引擎 P95 为 "+Plot.F(gpu.P95)+"%。"+(gpu.P95>94?"尝试降低抗锯齿和材质细节。":"可对比不同分辨率下的帧率。"),gpu.P95>94,"ms-settings:display-advancedgraphics"));
        result.Add(new Finding("显卡和驱动",hw.Driver+" 如果有多张显卡，请在图形设置中确认游戏使用高性能 GPU。",false,"ms-settings:display-advancedgraphics"));
        result.Add(new Finding("显示输出",hw.Video+"。"+(hw.Modes==null?"核对游戏所在屏幕的刷新率，屏幕刷新率和渲染帧率分别统计。":hw.Modes.Tip(false)),hw.Modes!=null&&hw.Modes.Higher,"ms-settings:display-advanced"));
        bool tested=report!=null&&report.Count>=100;
        result.Add(new Finding("帧时间稳定性",tested?"最近采样平均 "+Plot.F(report.Fps)+" FPS，1% Low "+Plot.F(report.Low)+" FPS。请在同一地图和分辨率下复测。":"在训练场或实战中采集 60 秒，查看平均、1% Low 和一秒峰值。",tested&&report.Low<report.Fps*.6,"capture"));
        return result.OrderByDescending(x=>x.Check).ToList();
    }
}

partial class Desktop {

    TextBlock auditState,estimate,estimateHint;
    Button scanBtn;
    double personalBest=-1;
    void PeakHistory(FrameReport result){
        if(result.Seconds>=10)personalBest=Math.Max(personalBest,result.Peak);
    }
    StackPanel evidence;
    List<Finding> flagged=new List<Finding>();

    void RefreshRecommendDetails(){
        if(evidence==null||fast==null)return;
        evidence.Children.Clear();
        checks.Clear();
        var plan=Power.Plan();var mode=Power.ReadACMode();
        var last=samples.LastOrDefault();
        bool ac=Power.AC,onWifi=last!=null&&last.Wifi;
        int wifi=Power.ReadWifi(plan);
        bool best=mode==Power.Best||plan==Power.High;
        Action<string,string,string,bool,bool> row=(name,now,target,enabled,met)=>checks.Add(new{name,now,target,enabled,met});
        row("插电电源能效",!ac?"未确认接电":best?"最佳性能 / 高性能":mode==Power.Eco?"能效节能":mode==Guid.Empty?"平衡默认":"厂商当前电源方案","高性能",ac&&(extreme||fast.IsChecked==true),best);
        double timerMs=demo?0.50:ExtremeKernel.CurrentTimerMs();
        row("内核时钟调度精度",Plot.F(timerMs,"0.00")+" ms","0.50 ms 极限时钟",true,timerMs<=0.55||session.TimerBoosted);
        int asp=Power.ReadPcieAspm(plan);
        row("PCIe 链路节能 (ASPM)",asp<0?"系统未公开":asp==0?"已关闭 (零省电直通)":asp==1?"中等省电":"最大省电","关闭",ac&&extreme&&asp>=0&&asp<=2,asp==0);
        row("无线网卡节能策略",!onWifi?"当前非 Wi-Fi 连接":!ac?"未确认接电":wifi<0||wifi>3?"驱动未公开":new[]{"最高性能","低节能","中等节能","高节能"}[wifi],"最高性能",ac&&onWifi&&(extreme||wireless.IsChecked==true)&&wifi>=0&&wifi<=3,wifi==0||!onWifi);
        for(int i=2;i>=0;i--){
            var pref=Session.Read(i);
            row(new[]{"游戏录像","应用捕获","Windows 游戏模式"}[i],pref==-1?"系统默认":pref==1?"开启":pref==0?"关闭":"非标准值",i==2?"开启":"关闭",(extreme||(i==2?gaming:dvr).IsChecked==true)&&pref>=-1&&pref<=1,pref==(i==2?1:0));
        }
        row("系统防休眠锁定",session.Awake?"已锁定防休眠":"未锁定","专注期间开启",true,session.Awake);

    }
    string PlanLabel(){
        var names=new List<string>();
        if(ExtremeKernel.CurrentTimerMs()>0.55)names.Add("0.50ms 极限内核时钟");
        if(fast.IsChecked==true&&Power.AC&&Power.ReadACMode()!=Power.Best&&Power.Plan()!=Power.High)names.Add("插电最佳性能");
        if(wireless.IsChecked==true&&Power.AC&&samples.Count>0&&samples.Last().Wifi&&Power.ReadWifi(Power.Plan())>0)names.Add("无线最高性能");
        if(gaming.IsChecked==true&&Session.Read(2)!=1&&Session.Read(2)>=-1&&Session.Read(2)<=1)names.Add("Windows 游戏模式");
        if(dvr.IsChecked==true&&(Session.Read(0)!=0||Session.Read(1)!=0))names.Add("关闭游戏录制捕获");
        return names.Count==0?"核心系统项已处于最优状态；点击一键优化可开启防休眠与 0.50ms 极限时钟锁定。":"本次可自动优化  ·  "+String.Join("、",names)+"（同时锁定防休眠，退游自动恢复）。";
    }

    void InitScan(){
        scanBtn=Btn("开始体检",Scan);estimate=T("");estimateHint=T("");auditState=T("尚未体检");
        optimize=Btn("一键优化",OptimizeScan);optimize.IsEnabled=false;
        batchResult=T("");evidence=V();InitBackground();
    }
    void Explain(){
        Info(englishUI
            ?"Enter the Practice Range, disable in-game FPS caps and V-Sync, keep graphics settings identical, click FPS Sample, and switch back to VALORANT. Only foreground game frames are counted.\n\n1s Peak reflects burst ceiling; Best 5s reflects short-term sustained throughput; Avg FPS and 1% Low best represent match smoothness (1% Low is computed from the slowest 1% frame times).\n\nMonitor Hz is display refresh rate, measured independently from rendered game FPS."
            :"建议进入训练场，关闭游戏内限帧和垂直同步，保持同一画质，点击测上限后回到游戏。采样只统计游戏在前台时的帧，切回后略过半秒。先站定，再只走动，最后快速转身。重复三轮，另测实战。\n\n最高 1 秒是本次观察到的瞬时上限，最佳 5 秒反映能短暂维持的水平。平均和 1% Low 更适合判断实战流畅度。低帧按最慢 1% 帧的平均耗时折算。\n\n这些都是游戏呈现数据。显示器 Hz 是屏幕刷新率。配置型号本身无法推算绝对最高 FPS。");
    }
    void EstimateUI(){
        if(report!=null&&report.Count>0&&report.Peak<0){
            estimate.Text="本局平均   "+N(report.Fps," FPS","0.0");
            estimateHint.Text="1% Low "+N(report.Low," FPS","0.0")+"    ·    前台有效 "+N(report.Seconds," 秒","0.0")+"    ·    "+report.Count+" 帧";
            return;
        }
        bool valid=report!=null&&report.Peak>=0;
        estimate.Text=valid?"最高一秒   "+Plot.F(report.Peak)+" FPS":"等待游戏采样";
        estimateHint.Text=valid?"最佳 5 秒 "+N(report.BestFive," FPS")+"    平均 "+N(report.Fps," FPS")+"    1% Low "+N(report.Low," FPS")+"\n本次启动内最高 "+N(personalBest," FPS")+"（单轮至少 10 秒）":hw.Cpu+"\n"+hw.Gpu+"\n进入训练场后采样。显示器刷新率和游戏 FPS 分开计算。";
    }
    async void Scan(){
        if(!scanBtn.IsEnabled||demo)return;
        LockList(true);optimize.IsEnabled=false;scanBtn.Content="正在深度扫描…";auditState.Text="正在检测系统内核参数、游戏配置与隐藏驻留…";
        try{
            var hist=WindowData(60);var saved=report;
            var worker=Task.Run(()=>Occupant.Discover(hist.Count>0&&hist.Last().Mem>=80));
            var fresh=await Task.Run(()=>Hardware.Detect());
            var rows=await Task.Run(()=>Audit.Run(fresh,hist,saved));
            RenderApps(await worker);hw=fresh;HardwareUI();EstimateUI();ShowResults(rows);
            lastScan=DateTime.Now;
            batchResult.Text=extreme?"性能与网络当前由极限游戏模式统一接管。":PlanLabel();
            optimize.Content=extreme?"极限模式已接管":"一键优化检测项";optimize.IsEnabled=!extreme;
            if(!session.Active&&Session.Pending)batchResult.Text="上次专注有待恢复的设置，请先前往设置点击立即恢复。";
            Tell("智能体检完成  ·  "+auditState.Text,batchResult.Text,!session.Active&&Session.Pending);
        }catch(Exception e){auditState.Text="未能完成体检";Note(e.Message);}
        finally{scanBtn.Content="重新全面体检";LockList(false);}
    }
    void ShowResults(List<Finding> rows){
        detected=rows;
        flagged=rows.Where(x=>x.Check).ToList();RefreshRecommendDetails();
        auditState.Text=rows.Count+" 项检查  ·  "+rows.Count(x=>x.Check)+" 项需关注  ·  "+DateTime.Now.ToString("HH:mm");
    }
}
}

