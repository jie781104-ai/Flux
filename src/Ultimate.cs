using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Flux {
partial class Desktop {
    const string Preferences=@"Software\FluxDesktop\Preferences";
    readonly RadioLease gameRadio=new RadioLease();
    readonly DownloadLease gameDownloads=new DownloadLease();
    const string Launch="开启极限游戏模式",Finish="结束并恢复";
    Guard guard;
    PlayLog run;
    TextBlock coreStatus,heatStatus,guardState,netGuard,activity,loadInfo,topUp,topDown,gameReady;
    CheckBox quietNet,smartLimit,allowSync,yieldApps,scanLease,streamGuard,downloadGuard,memoryYield,ecoYield;
    Button reports;
    bool finishing,exitSoon,inspecting,manualResume;
    DateTime checkNext;
    bool pressureOn;
    string reportPath="",lastLinkEvidence="";
#if QA
    bool skipGuard,simulateExit,simulateEntry;
#endif


    void OpenReports(){
        try{
            Directory.CreateDirectory(PlayLog.Folder);
            if(run!=null||reportPath==""||!File.Exists(reportPath)){
                var file=PlayLog.LatestLocal();
                if(file!=null)reportPath=file.FullName;
            }
            if(reportPath==""){Tell("还没有本机报告","开启极限游戏模式并进入游戏，结束后可在这里打开报告。");return;}
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+reportPath+"\""){UseShellExecute=false});
        }catch(Exception ex){Info(ex.Message);}
    }
    void RememberAuto(){
        if(demo||ReadOnlyMode)return;
#if QA
        return;
#else
        try{
            using(var k=Registry.CurrentUser.CreateSubKey(Preferences)){
                k.SetValue("AutoUltimate",auto.IsChecked==true?1:0,RegistryValueKind.DWord);
            }
        }catch{Note("本次有效，未能保存自动模式偏好。");}
#endif
    }
    void RememberOptions(){
#if !QA
        if(demo||ReadOnlyMode)return;
        try{
            using(var k=Registry.CurrentUser.CreateSubKey(Preferences)){
                k.SetValue("QuietNetwork",quietNet.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("DownloadGuard13",downloadGuard.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("StreamGuard12",streamGuard.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("ScanTrial",scanLease.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("AutoLimit",smartLimit.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("MemoryYield14",memoryYield.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("EcoYield14",ecoYield.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("YieldApps",yieldApps.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("PauseClients",allowSync.IsChecked==true?1:0,RegistryValueKind.DWord);
            }
        }catch{Note("未保存偏好，本次仍有效。");}
#endif
    }
    void LoadAuto(){
        LoadFrameTarget();
#if !QA
        if(!demo)try{
            using(var k=Registry.CurrentUser.OpenSubKey(Preferences)){
                Func<string,bool,bool> choiceFor=(id,fallback)=>k==null||k.GetValue(id)==null?fallback:Object.Equals(k.GetValue(id),1);
                auto.IsChecked=choiceFor("AutoUltimate",false);
                wifiAuto=choiceFor("DetectOffline",false);
                autoRecover=choiceFor("RecoverOffline",false);
                quietNet.IsChecked=k!=null&&Object.Equals(k.GetValue("QuietNetwork"),1);
                streamGuard.IsChecked=choiceFor("StreamGuard12",true);
                downloadGuard.IsChecked=choiceFor("DownloadGuard13",false);
                scanLease.IsChecked=k!=null&&Object.Equals(k.GetValue("ScanTrial"),1);
                smartLimit.IsChecked=choiceFor("AutoLimit",true);
                memoryYield.IsChecked=choiceFor("MemoryYield14",true);
                ecoYield.IsChecked=choiceFor("EcoYield14",false);
                yieldApps.IsChecked=choiceFor("YieldApps",true);
                allowSync.IsChecked=choiceFor("PauseClients",false);
            }
        }catch{}
#endif
        foreach(var box in new[]{quietNet,smartLimit,allowSync,yieldApps,scanLease,streamGuard,downloadGuard,memoryYield,ecoYield}){box.Checked+=(o,e)=>RememberOptions();box.Unchecked+=(o,e)=>RememberOptions();}
        auto.Checked+=(o,e)=>RememberAuto();auto.Unchecked+=(o,e)=>RememberAuto();
    }
    static string Rank(List<Flow> flows,bool sent){
        Func<Flow,double> rate=x=>sent?x.Up:x.Down;
        var lines=flows.Where(x=>rate(x)>0).OrderByDescending(rate).Take(4).Select((a,i)=>(i+1)+"    "+a.App+"    "+TrafficPlot.Rate(rate(a))).ToArray();
        return lines.Length==0?"当前无可归属流量":String.Join("\n",lines);
    }
    void Receive(PlayLog log,string msg){
        if(log!=run||msg.Length<2||msg[1]!='|')return;
        var body=msg.Substring(2);
        if("CQYEN".IndexOf(msg[0])>=0)AddReceipt(body);
        switch(msg[0]){
            case 'A':log.Authorized=true;guardState.Text=body;break;
            case 'T':if(!finishing)log.Mark(body);return;
            case 'C':log.CpuChecked=body;loadInfo.Text=body;notice.Text+="\n"+body;break;
            case 'I':log.ShortResult=body;log.Log(body);AddReceipt(body);receiptRevision++;return;
            case 'H':log.Interruptions++;log.Source=body;break;
            case 'S':
                log.Source=body;
                break;
            case 'N':
                if(body=="应用流量监测中")log.MeterReady=true;
                guardState.Text=log.LastNet=body;
                if(!finishing)Tell(body.Contains("无法")||session.Incomplete?"极限模式已开启，部分功能不可用":"极限游戏模式已开启，可以开始游戏了",
                    batchResult.Text+"\n"+body+"   ·   "+netGuard.Text,body.Contains("无法")||session.Incomplete);
                break;
            case 'Q':netGuard.Text=log.LastLimit=body;limitInfo.Text=body;break;
            case 'Y':
                activity.Text=body;
                if(body.Contains("已降低后台优先级")&&log.Low.RecentReview)log.Low.Watching=true;
                break;
            case 'P':break;
            case 'E':log.Stopped=true;guardState.Text=body;break;
            case 'Z':log.GamePath.Incomplete=true;return;
            case 'V':
                if(log.Live&&!log.Practice&&!log.Quiet)log.GamePath.Read(body,log.From,Stopwatch.GetTimestamp(),log.SceneId);
                return;
            case 'U':
                if(log.Live&&!log.Practice&&!log.Quiet)log.Cadence.Read(body,log.From,Stopwatch.GetTimestamp());
                return;
            case 'R':
                var flows=new List<Flow>();
                long batchEnd=0;
                if(body.StartsWith("@",StringComparison.Ordinal)){
                    int at=body.IndexOf(';');if(at<2||at>21||!long.TryParse(body.Substring(1,at-1),out batchEnd))return;
                    body=body.Substring(at+1);
                }
                foreach(var item in body.Split(';')){
                    var col=item.Split('|');long up,down;
                    if((col.Length==3||col.Length==4&&col[3].Length==2)&&long.TryParse(col[1],out up)&&long.TryParse(col[2],out down))
                        flows.Add(new Flow{App=col[0],Up=up/1e6,Down=down/1e6,StaleUp=col.Length==4&&col[3][0]!='0',StaleDown=col.Length==4&&col[3][1]!='0'});
                }
                log.Track(flows);log.TransferEnd=batchEnd;
                if(W.IsActive){topUp.Text=Rank(flows,true);topDown.Text=Rank(flows,false);}
                return;
            case 'F':
                var parts=body.Split('|');long tick;
                if(parts.Length!=3||!long.TryParse(parts[0],out tick))return;
                var us=FrameBatch.Parse(parts[1],parts[2].Length);
                if(us==null)return;
                var match=log.During.FindLast(x=>x.Tick<=tick+Stopwatch.Frequency/2);
                if(match!=null&&tick-match.Tick>Stopwatch.Frequency*2)match=null;
                long span=0;foreach(int v in us)span+=v;
                if(!log.Accept(match,tick,span))return;
                log.TrackSlice(us,tick);
                log.TrackHot(us,tick,span);
                log.SceneTrace.Push(us,tick,log.During,false,parts[2],match);
                log.CompleteSeconds();
                if(!finishing&&trial==null)Adapt(log,us,tick,match);
                if(trial!=null&&profile>0&&log.Practice&&tick>trialStart&&tick-(long)(us.Sum(v=>(long)v)*Stopwatch.Frequency/1e6)>=trialStart){
                    trial.Push(us,tick,log.During,true,parts[2]);
                    if(trial.Complete){trial.Hint=GameLoad.Explain(log.During.Where(x=>x.Tick>=trialStart));FinishTrial(trial);}
                }
                log.Source=log.Stage(false)+" "+(int)(log.SceneTrace.Stat.Duration/1e6)+" 秒";
                return;
            default:return;
        }
        log.Log(body);
        if(msg[0]=='Q'||msg[0]=='C'||msg[0]=='N')UpdateSummary();
    }
    // Preserve newest-first order without copying the entire match.
    static List<Sample> RecentLink(List<Sample> data){
        var result=new List<Sample>(30);
        if(data.Count==0)return result;
        var last=data[data.Count-1];
        for(int i=data.Count-1;i>=0&&result.Count<30;i--){
            var x=data[i];
            if(x.Id!=last.Id||x.Gateway!=last.Gateway||x.Target!=last.Target)break;
            result.Add(x);
        }
        return result;
    }
    void UpdateSummary(){
        if(run==null||finishing)return;
        gameReady.Text=(run.Seen?"游戏中":"已就绪，等待游戏")+"   ·   "+(run.Authorized?"管理员测帧":run.Warn?"基础模式":"等待授权")+"   ·   自适应监测   ·   "+(run.Source==""?"监测中":run.Source)+"   ·   "+(run.Quiet?"网络对照中":pressureOn&&smartLimit.IsChecked==true?"拥塞保护检查中":run.LastLimit!=""?run.LastLimit:run.Transfers>0?(smartLimit.IsChecked==true?"上传保护待命":"流量监测中"):"等待网络数据");
        if(run.Transfers>0){
            topUp.Text=Rank(run.Current,true);topDown.Text=Rank(run.Current,false);
        }
        if(run.Quiet){
            netResult.Text="网络对照中，仅在本机记录连接变化。";
            comparison.Text="以游戏内 RTT 抖动、收发丢包和帧时间为准。";
            return;
        }
        if(run.Seen&&run.During.Count>=10){
            var segment=RecentLink(run.During);
            var stats=new Summary(segment.Select(s=>s.Net));var prior=new Summary(run.Before.Select(s=>s.Net));
            netResult.Text=PlayLog.Describe(segment);
            comparison.Text=prior.Good>=10&&stats.Good>=10&&run.Before.Last().Link==segment.First().Link?
                "相对启动前公网 P95 "+(stats.P95-prior.P95).ToString("+0;-0;0")+" ms   ·   同一探测节点，负载可能不同。":"未取得足量同链路基线，显示当前读数。";
        }
    }
    static bool CleanExit(PlayLog log,int result,bool playing){
        return result==0&&log.Authorized&&log.Stopped&&log.Seen&&!playing;
    }
    bool QuietMatch {get{return (extreme&&run!=null&&run.Quiet);}}
    void RetryCapture(){
        if(run==null||guard==null||!guard.Job.IsCompleted||!run.Warn||run.Authorized||ReadOnlyMode||closing||finishing||demo)return;
        run.Warn=false;run.Stopped=false;run.Source="等待重新授权";StartGuard(run);
    }
    async void StartGuard(PlayLog log){
#if QA
        if(skipGuard){log.Warn=true;return;}
#endif
        int force=limitOnOptimize.IsChecked==true&&limitApp.SelectedIndex>=0?
            Array.IndexOf(GameQos.Allowed,Path.GetFileNameWithoutExtension(UploadLimit.Apps[limitApp.SelectedIndex])):-1;
        guard=new Guard{ProbeMode=log.ShortRequested?0:log.ShortTest,AllowYield=yieldApps.IsChecked==true,QuietNetwork=log.Quiet};
        guard.Begin(line=>{if(!W.Dispatcher.HasShutdownStarted)W.Dispatcher.BeginInvoke(new Action(()=>Receive(log,line)));},!log.Quiet&&smartLimit.IsChecked==true,log.Quiet?-1:force,true);
        if(log.Live)guard.SetLive(true);
        int result=await guard.Job;
        if(run!=log||finishing||closing)return;
        // The helper may finish its game-exit grace period before the next UI poll.
        if(CleanExit(log,result,Sensors.Running(Sensors.Game))){Restore();return;}
        log.Warn=true;log.Authorized=false;
        var reason=result==1223?"未获管理员授权":"管理员监测已停止（"+result+"）";
        guardState.Text=reason;netGuard.Text=log.Quiet?"仍保留网络对照，不主动探测。":"保留整机网络探测，未启用自动限速。";
        log.Log(reason);AddReceipt(reason);receiptRevision++;UpdateSummary();
        Tell("基础性能设置仍生效",reason+"。应用流量、自动限速、处理器增强和自动测帧不可用。已开启的普通权限后台让出仍可生效。",true);
    }
    void SetBusy(bool active){
        foreach(var control in new Control[]{record,networkOptimize,limitApp,limitButton,limitOnOptimize,quietNet,scanLease,streamGuard,downloadGuard,smartLimit,allowSync,yieldApps,memoryYield,ecoYield,compareButton,choice})
            if(control!=null)control.IsEnabled=!active;
        if(active)record.Content="自动测帧";
        else record.Content=Label("perf","帧率采样","Ink");
    }
    void BeginUltimate(bool fromGame=false){
        if(demo||finishing)return;
        if(extreme){Restore();return;}
        if(capture!=null||starting||limit!=null&&limit.Active){Tell("请先结束当前采样或手动限速","结束后再开启，可避免重复监测或策略冲突。",true);return;}
        if(inspecting||!findApps.IsEnabled){Tell("后台检测中","检测完成后再开启极限游戏模式。");return;}
        if(!session.Active&&Session.Pending){Tell("存在未恢复的设置","请在设置中点击立即恢复。",true);return;}
        if(quietNet.IsChecked==true&&session.Active){Tell("请先恢复当前专注设置","网络对照需要从原始设置开始。",true);return;}
        if(!ReadOnlyMode&&NeedsDecision()){
            if(!fromGame){feedbackPrompt="start";Publish();return;}
            // Existing unattended auto-starts still work offline. Never switch focus away from the game.
            feedbackPrompt="future";
        }
        CancelPendingReport();
        eligibleSession=IsAutomatic();
        var s=samples.LastOrDefault();
        recordPending=reviewing=netOnly=blockAuto=manualResume=false;
        ResetComparison();lastLinkEvidence="";extreme=true;wallpaperChecked=false;
        pressureOn=false;
        var log=run=new PlayLog{Quiet=quietNet.IsChecked==true||regionBusy||s!=null&&s.Tunnel,Device=hw.Cpu+"  ·  "+hw.Gpu+"  ·  "+hw.Memory,Screen=hw.Video};
        log.ShortTest=probeNext;probeNext=0;
        log.Low.Configure(fpsTarget,hw.Modes==null?0:hw.Modes.Current);
        log.UploadEnabled=!log.Quiet&&smartLimit.IsChecked==true;
        log.Before.AddRange(WindowData(30).AsEnumerable().Reverse().TakeWhile(x=>s!=null&&x.Link==s.Link).Reverse());
        bool playing=Sensors.Running(Sensors.Game);
        log.Seen=playing;
        var settings=session.Start(false,false,false,false,playing);
        settings+="\n保留原有电源方案、无线策略、游戏优先级、时钟、PCIe、游戏模式与录制设置。";
        settings+="\n先采集本局基线，再按负载决定是否介入。慢帧参考 "+log.Low.Target+" FPS，仅用于判断，不更改限帧。";
        if(log.ShortTest>0)settings+="\n仅本次 · "+(log.ShortTest==1?"线程调度":"逐帧 GPU")+"短测，额外采样约 8 秒。该局请独立对照。";
        report=null;recent.Clear();EstimateUI();
        if(s!=null&&s.Tunnel)settings+="\n检测到隧道出口，已禁用本次网络调优。请在游戏外断开 VPN。";
        if(log.Quiet)settings+="\n网络对照中，不探测公网、不调整无线策略或应用限速。";
        else{
            settings+="\n开启网关与双公网对照。"+(smartLimit.IsChecked==true?"仅持续争抢上传并伴随外网波动时才限制已知下载器。":"自动限速已关闭。");
            if(streamGuard.IsChecked==true)settings+="\nWi-Fi 对局保护待命，强信号下反复出现本地波动或独立收包停顿时启用。已生效的保护可跨同局回合间隙。";
            settings+=scanLease.IsChecked==true?"\n无线实验已启用，信号强且在游戏前台时尝试暂停后台扫描。":"\n保留无线扫描和驱动设置。";
        }
        log.Log(settings);SetBusy(true);ProfileUI();PresentStudy(log.Trace,true);

        FocusDisplay(settings);
        optimize.IsEnabled=false;
        optimize.Content="极限模式已接管";
        guardState.Text="正在请求 Windows 管理员授权…";loadInfo.Text="";
        activity.Text="正在核对游戏配置及后台隐藏负载…";
        netGuard.Text=log.Quiet?"网络对照中":smartLimit.IsChecked==true?"按需限速待命   ·   仅处理已知下载器":"自动限速已关闭";
        topUp.Text=topDown.Text="等待应用流量样本";
        netResult.Text=log.Quiet?"网络对照中，仅在本机记录连接变化。":"正在监测上传、网关和公网延迟。";
        comparison.Text="启动前    "+PlayLog.Describe(log.Before);
        UpdateSummary();StartGuard(log);

        checkNext=DateTime.UtcNow.AddSeconds(25);
        if(!playing||!YieldGroup.InFront())AutoInspect(log,true);
        else activity.Text="游戏前台运行中，暂缓完整后台扫描。";
    }
    void TryWallpaper(PlayLog log,int targetPid=0,long targetBorn=0){
        if(manualResume||wallpaperChecked)return;
#if QA
        wallpaperChecked=true;return;
#else
        int prior=pauses.ActiveCount;
        var note=PauseWallpaper(targetPid,targetBorn);
        if(targetPid>0&&pauses.ActiveCount>prior)log.Budget.EarlyWalls++;
        if(targetPid>0)note="持续检测到动态壁纸与高负载游戏线程并行运行 · "+note;
        activity.Text=note;log.Log(note);AddReceipt(note);
#endif
    }
    async void AutoInspect(PlayLog log,bool full){
        if(inspecting||!findApps.IsEnabled||finishing||log!=run)return;
        inspecting=true;
        var history=full?WindowData(60):null;var current=hw;
        try{
            if(full){
                LockList(true);optimize.IsEnabled=false;
                auditState.Text="正在自动体检…";
            }
            var found=await Task.Run(()=>Occupant.Discover(false));
            if(log!=run||finishing)return;
            if(full){
                var rows=await Task.Run(()=>Audit.Run(current,history,null,log.Quiet));
                if(log!=run||finishing)return;
                ShowResults(rows);lastScan=DateTime.Now;
                RenderApps(found);
                foreach(var a in rows.Where(x=>x.Check||x.Title.Contains("多线程")||x.Title.Contains("画面")))log.Log(a.Title+"   "+a.Detail);
                var attention=rows.FirstOrDefault(x=>x.Check&&x.Title.Contains("多线程"));
                if(attention!=null)Tell("极限模式已开启，请核对多线程渲染",attention.Detail,true);
            }
            var hot=found.Where(x=>x.Cpu>=1||x.Gpu>=3).OrderByDescending(x=>x.Cpu+Math.Max(0,x.Gpu)).ToList();
            string desc=found.Count+" 组驻留（"+found.Count(x=>x.Hidden)+" 组隐藏无窗口）  ·  "+(hot.Count==0?"未发现明显计算抢占":"高占用: "+String.Join("、",hot.Take(3).Select(x=>x.Display)));
            if(full)log.Log(desc);
            var allowed=found.Where(x=>x.CanPause&&((x.Suggested&&x.Key!="OneDrive"&&x.Key!="PhoneLink"&&(x.Cpu>=1||x.Gpu>=3))||(allowSync.IsChecked==true&&x.Cpu>=.5&&(x.Key=="OneDrive"||x.Key=="PhoneLink"))));
            var pending=allowed.SelectMany(x=>x.Members).Where(m=>!pauses.Has(m.Id)).ToList();
#if QA
            pending=pending.Where(m=>m.Name=="FluxWindowFixture").ToList();
#endif
            if(log.Live&&!manualResume&&Power.AC&&!log.Warn&&trial==null&&pending.Count>0&&log.Coach.Armed&&Sensors.Running(Sensors.Game)&&!YieldGroup.InFront()){
                pauses.Queue(pending);
                int before=pauses.ActiveCount;
                var detail=pauses.Update(true);
                if(pauses.ActiveCount>before)log.Mark("background");
                if(detail!=null){log.Log(detail);PauseReceipt(detail);}
            }
            activity.Text=desc+(pauses.Pending?"   ·   已有后台暂停或预约":"");
        }catch(Exception ex){log.Log("自动检测未完成  "+ex.Message);activity.Text=ex.Message;}
        finally{
            if(full){LockList(false);optimize.IsEnabled=!extreme&&lastScan!=DateTime.MinValue;}
            inspecting=false;
        }
    }
    void UltimateTick(Sample s){
        if(run==null||finishing)return;
        if(!String.IsNullOrWhiteSpace(hw.Video)){run.Device=hw.Cpu+"  ·  "+hw.Gpu+"  ·  "+hw.Memory;run.Screen=hw.Video;}

        int previousScene=run.SceneId;
        bool hadMatch=previousScene>=0&&previousScene==run.LastMatch;
        if(run.SetScene(s.Scene)){
            if(hadMatch&&s.Scene!=null&&previousScene!=run.SceneId){
                string summary=run.Audit(englishUI,previousScene);
                run.Log(summary);receiptReview=summary;AddReceipt(summary);receiptRevision++;
            }
            if(run.Live&&!run.Practice&&!run.CarriedPauses.ContainsKey(run.SceneId)&&pauses.ActiveCount>0){
                run.CarriedPauses[run.SceneId]=pauses.ActiveCount;
                string paused="进入实战时沿用 "+pauses.ActiveCount+" 个已暂停的后台进程，不重复计为新增。";
                run.Log(paused);AddReceipt(paused);
            }
            if(!run.Live&&run.CpuChecked=="")run.CpuRequested=false;
            if(guard!=null)guard.SetLive(run.Live);
            run.Log(run.Stage(false));pressureOn=false;
            if(guard!=null)guard.Pressure(false);
        }
        bool playingHere=s.Game&&s.Scene!=null&&(run.Live||s.Scene.Intermission)&&YieldGroup.InFront();
        bool inFront=run.Live&&playingHere;
        bool radioOk=!s.Tunnel&&playingHere&&!run.Practice&&!run.Quiet&&!ReadOnlyMode&&!demo&&s.Target!=""&&Power.AC&&trial==null;
        if(!radioOk||run.During.Count>0&&run.During[run.During.Count-1].Link!=s.Link)run.GamePath.Disarm();
        bool rxGap=run.GamePath.RxEvidence(s.Tick);
        run.Bursts.Tick(s,playingHere&&!s.Tunnel&&!run.Quiet&&!ReadOnlyMode&&!demo,rxGap);
        bool wifiTrigger=run.WifiRisk.Observe(s,radioOk&&streamGuard.IsChecked==true,rxGap);
        if(radioOk&&streamGuard.IsChecked==true&&run.Bursts.LocalRisk(s,rxGap))wifiTrigger=true;
        bool useMedia=radioOk&&streamGuard.IsChecked==true;
        string denied=streamGuard.IsChecked!=true?"保护开关已关闭":s.Tunnel?"检测到隧道":
            !playingHere?"游戏不在前台":run.Quiet?"网络对照已开启":!Power.AC?"当前未插电":"不满足前台策略";
        var media=run.GamePath.Media;
        bool request=media.Evaluate(s,useMedia,wifiTrigger,run.Trace,run.GamePath.Incomplete,gameRadio.MediaActive,denied);
        string radioNote=gameRadio.Step(s,radioOk&&scanLease.IsChecked==true,useMedia,request);
        media.Result(gameRadio);
        run.WifiTime.Observe(s.Tick,gameRadio.Active,gameRadio.Bridging,gameRadio.MediaActive);
        if(radioNote!=""){
            if(gameRadio.JustApplied&&!run.Practice){
                run.Mark("wifi");
                if(gameRadio.MediaActive)radioNote+=" · "+media.LastCause+"。仅试用无线保护，不能据此断定原因。";
            }
            run.Log(radioNote);AddReceipt(radioNote);receiptRevision++;
        }
        bool eligible=radioOk&&run.Authorized&&!run.Warn&&!run.GamePath.Incomplete&&inFront;
        run.QueueLoad.Observe(s,eligible,rxGap,run.Current,run.FlowAt,radioOk&&run.Authorized&&!run.Warn&&!run.GamePath.Incomplete);
        bool pulses=run.QueueLoad.CheckPulses(s,eligible&&run.UploadEnabled,run.During,run.Current,run.TransferEnd);
        if(pulses&&run.QueueLoad.Pulses.Requests==1){
            string pulse="同一下载器反复抢占上传，网关稳定、双公网同步变慢，正在复核当前上传。";
            run.Log(pulse);AddReceipt(pulse);receiptRevision++;
        }
        string downloadNote=gameDownloads.Step(s,eligible&&downloadGuard.IsChecked==true&&!manualResume,
            run.QueueLoad.Download?run.QueueLoad.Source:"");
        if(downloadNote!=""){
            if(gameDownloads.JustApplied)run.Mark("download");
            run.Log(downloadNote);AddReceipt(downloadNote);receiptRevision++;
        }
        if(!s.Game&&relief.Count>0)ReleaseHelpers();
        if(s.Game){
            if(!run.Seen){run.Seen=true;checkNext=DateTime.UtcNow;}
            run.During.Add(s);
            run.AlignHot(s.Work==null?s.Tick:s.Work.End);
            run.Checkpoint(previousScene!=run.SceneId);
            if(run.Quiet){
                run.passive.Observe(s);
            }else if(s.Tunnel||!inFront){
                pressureOn=false;
                if(guard!=null){guard.Pressure(false);guard.Calm(true);}
            }else if(run.Live)CheckPressure(s);
            ProtectFight(run,s,inFront,playingHere&&!inFront);
            if(run.Live&&DateTime.UtcNow>=checkNext&&!inspecting&&!inFront){
                checkNext=DateTime.UtcNow.AddSeconds(30);
                AutoInspect(run,false);
            }
        }
        if(W.IsActive)UpdateSummary();
    }
    void CheckPressure(Sample s){
        var health=new LinkWatch(run.During,run.SceneId,true);
        if(health.Spikes>0||health.Jitter>=9)run.HighDelaySamples++;
        if(health.QueueRisk)run.QueueSignals++;
        if(s.Id==""||health.State=="两条探测同时中断")run.OutageSamples++;
        if(run.During.Count>1&&run.During[run.During.Count-2].Link!=s.Link)run.LinkChanges++;
        if(health.State!=run.LinkState){
            if(health.Warning||run.LinkState!="")run.Log("网络   "+health.State+"    "+health.Metrics);
            run.LinkState=health.State;
        }
#if QA
        if(!simulateEntry&&guard!=null)guard.Calm(health.Calm);
#else
        if(guard!=null)guard.Calm(health.Calm);
#endif
        if(run.QueueLoad.Upload||run.Bursts.Pressure(s)){health.Pressure=true;if(guard!=null)guard.Calm(false);}
        if(s.Errors!=0||s.Lan<0||s.Tunnel||s.Wifi&&(s.Signal>=0||s.Signal< -70)||s.Id==""||s.Target==""||
            run.Practice||run.GamePath.Incomplete||s.Down>=4&&s.Up<Math.Max(.6,s.Down*.055))health.Pressure=false;
        if(guard!=null)guard.Pressure(health.Pressure&&run.UploadEnabled);
        if(run.QueueLoad.LocalBusy&&run.QueueLoad.LocalWindows==1){
            string local="Wi-Fi 网关与双公网反复同时升高，已核对主要"+(run.QueueLoad.Upload?"上传":"下载")+"来源 "+run.QueueLoad.Source+"。实际操作见执行记录。";
            run.Log(local);AddReceipt(local);receiptRevision++;
        }
        if(pressureOn!=health.Pressure){
            pressureOn=health.Pressure;if(pressureOn)run.PressureSeen=true;
            if(pressureOn)run.Log(smartLimit.IsChecked==true?"网络异常伴随上传，开始核对下载器流量。":"网络异常伴随上传，自动限速已关闭。");
        }
    }
}
}
