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
    const string Launch="开启极限游戏模式",Finish="结束并恢复";
    Guard guard;
    PlayLog run;
    TextBlock coreStatus,heatStatus,guardState,netGuard,activity,loadInfo,topUp,topDown,gameReady;
    CheckBox quietNet,smartLimit,allowSync,yieldApps,scanLease;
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
                k.SetValue("ScanTrial",scanLease.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("AutoLimit",smartLimit.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("YieldApps",yieldApps.IsChecked==true?1:0,RegistryValueKind.DWord);
                k.SetValue("PauseClients",allowSync.IsChecked==true?1:0,RegistryValueKind.DWord);
            }
        }catch{Note("未保存偏好，本次仍有效。");}
#endif
    }
    void LoadAuto(){
#if !QA
        if(!demo)try{
            using(var k=Registry.CurrentUser.OpenSubKey(Preferences)){
                Func<string,bool,bool> choiceFor=(id,fallback)=>k==null||k.GetValue(id)==null?fallback:Object.Equals(k.GetValue(id),1);
                auto.IsChecked=choiceFor("AutoUltimate",false);
                wifiAuto=choiceFor("DetectOffline",false);
                autoRecover=choiceFor("RecoverOffline",false);
                quietNet.IsChecked=k!=null&&Object.Equals(k.GetValue("QuietNetwork"),1);
                scanLease.IsChecked=k!=null&&Object.Equals(k.GetValue("ScanTrial"),1);
                smartLimit.IsChecked=choiceFor("AutoLimit",true);
                yieldApps.IsChecked=choiceFor("YieldApps",true);
                allowSync.IsChecked=choiceFor("PauseClients",false);
            }
        }catch{}
#endif
        foreach(var box in new[]{quietNet,smartLimit,allowSync,yieldApps,scanLease}){box.Checked+=(o,e)=>RememberOptions();box.Unchecked+=(o,e)=>RememberOptions();}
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
            case 'R':
                var flows=new List<Flow>();
                foreach(var item in body.Split(';')){
                    var col=item.Split('|');long up,down;
                    if(col.Length==3&&long.TryParse(col[1],out up)&&long.TryParse(col[2],out down))flows.Add(new Flow{App=col[0],Up=up/1e6,Down=down/1e6});
                }
                log.Track(flows);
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
                log.SceneTrace.Push(us,tick,log.During,false,parts[2],match);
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
        guard=new Guard{AllowYield=yieldApps.IsChecked==true,QuietNetwork=log.Quiet};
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
        Tell("基础性能设置仍生效",reason+"。应用流量、自动限速、处理器增强和自动测帧不可用。",true);
    }
    void SetBusy(bool active){
        foreach(var control in new Control[]{record,networkOptimize,limitApp,limitButton,limitOnOptimize,quietNet,scanLease,smartLimit,allowSync,yieldApps,compareButton,choice})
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
        log.UploadEnabled=!log.Quiet&&smartLimit.IsChecked==true;
        log.Before.AddRange(WindowData(30).AsEnumerable().Reverse().TakeWhile(x=>s!=null&&x.Link==s.Link).Reverse());
        bool playing=Sensors.Running(Sensors.Game);
        log.Seen=playing;
        var settings=session.Start(false,false,false,false,playing);
        settings+="\n保留原有电源方案、无线策略、游戏优先级、时钟、PCIe、游戏模式与录制设置。";
        settings+="\n先采集本局基线，再按负载决定是否介入。";
        report=null;recent.Clear();EstimateUI();
        if(s!=null&&s.Tunnel)settings+="\n检测到隧道出口，已禁用本次网络调优。请在游戏外断开 VPN。";
        if(log.Quiet)settings+="\n网络对照中，不探测公网、不调整无线策略或应用限速。";
        else{
            settings+="\n开启网关与双公网对照。"+(smartLimit.IsChecked==true?"仅持续争抢上传并伴随外网波动时才限制已知下载器。":"自动限速已关闭。");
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
    void TryWallpaper(PlayLog log){
        if(manualResume||wallpaperChecked)return;
#if QA
        wallpaperChecked=true;return;
#else
        var note=PauseWallpaper();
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
        bool inFront=run.Live&&s.Game&&YieldGroup.InFront();
        run.Bursts.Tick(s,inFront&&!s.Tunnel&&!run.Quiet&&!ReadOnlyMode&&!demo);
        string radioNote=gameRadio.Step(s,scanLease.IsChecked==true&&!s.Tunnel&&inFront&&!run.Quiet&&!ReadOnlyMode&&s.Target!=""&&Power.AC);
        if(radioNote!=""){run.Log(radioNote);AddReceipt(radioNote);}
        if(!s.Game&&relief.Count>0)ReleaseHelpers();
        if(s.Game){
            if(!run.Seen){run.Seen=true;checkNext=DateTime.UtcNow;}
            run.During.Add(s);
            run.Checkpoint(previousScene!=run.SceneId);
            if(run.Quiet){
                run.passive.Observe(s);
            }else if(s.Tunnel||!inFront){
                pressureOn=false;
                if(guard!=null){guard.Pressure(false);guard.Calm(true);}
            }else if(run.Live)CheckPressure(s);
            ProtectFight(run,s,inFront);
            if(run.Live&&DateTime.UtcNow>=checkNext&&!inspecting&&!YieldGroup.InFront()){
                checkNext=DateTime.UtcNow.AddSeconds(30);
                AutoInspect(run,false);
            }
        }
        if(W.IsActive)UpdateSummary();
    }
    void CheckPressure(Sample s){
        int n=Math.Min(89,run.During.Count-1);
        var slice=new List<Sample>(n+1);
        for(int j=run.During.Count-2;j>=run.During.Count-1-n;j--){
            var h=run.During[j];if(h.Scene==null||!h.Scene.Ready||h.Scene.Id!=run.SceneId)break;
            slice.Add(h);
        }
        slice.Reverse();
        slice.Add(s);
        var health=new LinkWatch(slice);
        if(health.Spikes>0||health.Jitter>=9)run.HighDelaySamples++;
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
        if(run.Bursts.Pressure(s)){health.Pressure=true;if(guard!=null)guard.Calm(false);}
        if(pressureOn!=health.Pressure){
            pressureOn=health.Pressure;if(pressureOn)run.PressureSeen=true;
            if(guard!=null)guard.Pressure(pressureOn);
            if(pressureOn)run.Log(smartLimit.IsChecked==true?"网络异常伴随上传，开始核对下载器流量。":"网络异常伴随上传，自动限速已关闭。");
        }
    }
}
}
