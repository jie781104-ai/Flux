using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Flux {
partial class Desktop {
    bool demo,busy,closing,blockAuto,recordPending;
    DateTime? absent;
    DateTime begun;
    List<Sample> samples=new List<Sample>();
    Hardware hw=new Hardware();
    Sensors sensor=new Sensors();
    Session session=new Session();
    Capture capture;
    FrameReport report;
    DispatcherTimer timer;
    Forms.NotifyIcon tray;
    internal bool realExit;
    void Quit(){realExit=true;W.Close();}
    void Start(){
        timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(o,e)=>Poll();
        W.Loaded+=async (o,e)=>{
            if(!ReadOnlyMode&&Session.Pending){
                auto.IsChecked=false;
                if(Confirm("发现上一次未完成的专注快照，是否恢复之前的配置？"))Restore();
                else Note("保留了未结束的快照，请到设置点击立即恢复。");
            }
            timer.Start();Poll();
            try{
                hw=await Task.Run(()=>Hardware.Detect());HardwareUI();EstimateUI();ShowTrials();
                var last=await Task.Run(()=>TraceStore.Recent(""));
                if(!closing&&study==null&&last!=null)PresentStudy(last,true);
                if(!ReadOnlyMode)AutoCheckUpdateOnce();
            }
            catch(Exception ex){Note(ex.Message);}
        };
        W.Closing+=(o,e)=>{
#if !QA
            if(!realExit&&!ReadOnlyMode&&!demo&&!installBusy&&(loadedUI||openedBefore)&&W.IsVisible&&W.WindowState!=WindowState.Minimized){
                e.Cancel=true;
                W.Dispatcher.BeginInvoke(new Action(()=>{if(!closing)W.WindowState=WindowState.Minimized;}));return;
            }
#endif
            if(run!=null||finishing){
                e.Cancel=true;exitSoon=true;
                if(!finishing)Restore();
                return;
            }
            closing=true;timer.Stop();ReleaseHelpers();gameDownloads.Release();gameRadio.Dispose();pauses.Release();
            if(session.Active)Restore();else EndLimit();
            if(capture!=null)capture.Stop();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
        };
        W.StateChanged+=(o,e)=>{
            if(W.WindowState==WindowState.Minimized){
                try{
                    if(tray==null){
                        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text="Flux · 双击还原窗口"};
                        tray.DoubleClick+=(s,a)=>ShowWindow();
                        var menu=new Forms.ContextMenuStrip();
                        menu.Items.Add("打开 Flux",null,(s,a)=>ShowWindow());
                        menu.Items.Add("结束专注并退出",null,(s,a)=>Quit());tray.ContextMenuStrip=menu;
                    }
                    tray.Visible=true;W.Hide();
                }catch{W.Show();}
            }
        };
    }
    public void ShowWindow(){trayOnlyLaunch=false;W.Show();EnsureLiquid();if(W.WindowState==WindowState.Minimized)W.WindowState=fullscreen?WindowState.Maximized:WindowState.Normal;W.Activate();if(tray!=null)tray.Visible=false;}
    bool yieldedToGame;
    long nextInactivePaint;
    void YieldToMatch(bool front){
        if(yieldedToGame==front||demo||ReadOnlyMode)return;
        try{
            using(var p=Process.GetCurrentProcess()){
                if(front&&p.PriorityClass!=ProcessPriorityClass.Normal)return;
                if(front||p.PriorityClass==ProcessPriorityClass.BelowNormal)
                    p.PriorityClass=front?ProcessPriorityClass.BelowNormal:ProcessPriorityClass.Normal;
                yieldedToGame=front;
            }
        }catch{}
    }
    long nextTrayPoll;
    bool IdleTray(){
        return !W.IsVisible&&!session.Active&&!extreme&&capture==null&&!recordPending&&!finishing&&
            trial==null&&!pauses.Pending&&limit==null&&!starting&&!repairingWifi&&!blockAuto&&!demo&&!ReadOnlyMode;
    }
    async void Poll(){
        if(busy||closing)return;
        busy=true;
        try{
            bool idle=IdleTray();
            // A foreground game wakes the full pipeline immediately. Hidden starts are picked
            // up by the bounded fallback even if no window has been created yet.
            if(idle&&Stopwatch.GetTimestamp()<nextTrayPoll&&!YieldGroup.InFront())return;
            nextTrayPoll=idle?Stopwatch.GetTimestamp()+4*Stopwatch.Frequency:0;
            var targetNow=target;
            bool quiet=QuietMatch;
            bool quietEntry=!extreme&&!ReadOnlyMode&&!blockAuto&&auto.IsChecked==true&&quietNet.IsChecked==true&&trial==null&&!session.Active;
            bool profile=extreme&&!ReadOnlyMode;
            var s=await Task.Run(()=>sensor.Read(quiet?"":targetNow,quietEntry,profile,idle));
            if(closing||targetNow!=target||quiet!=QuietMatch)return;
            if(limit!=null&&!starting&&!limit.Active){
                limitInfo.Text=limit.ExitCode==0?"临时上传策略已撤销。":"策略未运行或撤销未确认。若仍限速，请重启 Windows 以清除临时策略。";
                limit=null;limitApp.IsEnabled=true;limitButton.Content="临时限速";
            }
#if QA
            if(simulateEntry)s.Game=true;
            if(simulateExit)s.Game=false;
#endif
            if(finishing)return;
            CheckGameTunnel(s);
            bool gameInFront=s.Game&&!W.IsActive&&YieldGroup.InFront();
            YieldToMatch(gameInFront);
            CoverTick(gameInFront&&!demo&&!ReadOnlyMode&&CoverCheck.ByGame(W,s.GameId),Stopwatch.GetTimestamp());
            if(!idle||s.Game)VitalTick(s);
            if(pauses.Pending){
                int before=pauses.ActiveCount;
                var delta=pauses.Update(s.Game);
                if(run!=null&&pauses.ActiveCount>before)run.Mark("background");
                if(delta!=null){if(run!=null)run.Log(delta);PauseReceipt(delta);}
            }
            if(s.Game){
                absent=null;
                if(session.Active){session.Seen=true;if(netOnly&&auto.IsChecked==true&&!blockAuto)BeginUltimate(true);}
                else if(!ReadOnlyMode&&auto.IsChecked==true&&!blockAuto&&!Session.Pending&&trial==null)BeginUltimate(true);
                if(recordPending&&capture==null){recordPending=false;_Record();}
            }else{
                if(!absent.HasValue)absent=DateTime.UtcNow;
                if((DateTime.UtcNow-absent.Value).TotalSeconds>=4)blockAuto=false;
                if(session.Active&&session.Seen&&(DateTime.UtcNow-absent.Value).TotalSeconds>=4)Restore();
            }
            if(finishing)return;
            if(extreme)UltimateTick(s);
            s.Focus=session.Active;
            samples.Add(s);WatchWireless(s);if(!idle||s.Game){AutoCompare();ReviewTick();}
            if(samples.Count>330)samples.RemoveRange(0,samples.Count-330);
            if(capture!=null&&(!s.Game||W.IsActive)){
                var cap=capture;
                var stats=await Task.Run(()=>cap.Report());
                if(capture==cap){if(stats.Count>1){report=stats;report.Align(samples);EstimateUI();}record.Content="采样中  "+Math.Max(0,60-(int)(DateTime.UtcNow-begun).TotalSeconds)+" s";}
            }
            // Background collection stays at the same rate. Don't recompose the glass dashboard
            // while playing, and coalesce ticks while another desktop app is in front.
            if(W.IsVisible&&(W.IsActive||(!s.Game&&s.Tick>=nextInactivePaint))){
                nextInactivePaint=s.Tick+2L*Stopwatch.Frequency;
                Refresh();Publish();
            }
        }catch(Exception e){Note("读取失败    "+e.Message);}
        finally{busy=false;}
    }
    System.Windows.Controls.Button burst,burstTune;
    bool extreme,wallpaperChecked;
    const string ExtremeHint="采集前台帧时间，按本局负载调整后台与插电性能偏好。对局中保持开启，赛后核对影响。";
    void Extreme(){BeginUltimate();}
    string PauseWallpaper(int targetPid=0,long targetBorn=0){
        wallpaperChecked=true;
        var list=new List<ProcMember>();
        using(var me=Process.GetCurrentProcess())
        foreach(var name in new[]{"wallpaper32","wallpaper64"})
            foreach(var p in Process.GetProcessesByName(name))using(p)try{
                if((targetPid==0||targetPid==p.Id&&targetBorn==p.StartTime.ToFileTimeUtc())&&p.SessionId==me.SessionId&&!pauses.Has(p.Id)&&GamePause.Candidate(p))
                    list.Add(new ProcMember{Id=p.Id,Name=p.ProcessName,Boot=p.StartTime,CanPause=true});
            }catch{}
        if(list.Count==0)return "没有可新增暂停的动态壁纸。";
        if(!YieldGroup.InFront()||!Sensors.Running(Sensors.Game))return "游戏已退出或切出，未暂停壁纸。";
        pauses.Queue(list);
        int before=pauses.ActiveCount;
        var receipt=pauses.Update(true);
        if(run!=null&&pauses.ActiveCount>before)run.Mark("background");
        PauseReceipt(receipt);
        return receipt;
    }
    void OptimizeScan(){
        if(demo||lastScan==DateTime.MinValue)return;
        if(trial!=null){Note("请先完成校准。");return;}
        if(!session.Active&&Session.Pending){batchResult.Text="请先在设置中恢复旧快照。";Tell("需要先恢复上次设置",batchResult.Text,true);return;}
        var s=samples.LastOrDefault();
        if(extreme||finishing){Tell("极限游戏模式运行中","性能与网络已统一管理，结束后可再应用普通选项。");return;}
        netOnly=false;
        string result=session.Start(fast.IsChecked==true,s!=null&&s.Wifi&&wireless.IsChecked==true,dvr.IsChecked==true,gaming.IsChecked==true,s!=null&&s.Game);
        if(Session.Read(0)==0&&Session.Read(1)==0&&dvr.IsChecked!=true)result+="\n游戏录像、应用捕获均已关闭，无需调整。";
        else if(dvr.IsChecked!=true)result+="\n未改动录像与应用捕获。可在极限游戏分区勾选临时关闭。";
        FocusDisplay(result,true);
    }
    void FocusDisplay(string details,bool batch=false){
        StartReceipt(details,extreme?run:null);
        SyncFocus();RefreshRecommendDetails();
        string title=extreme?"基础设置已核对，正在启动管理员增强":batch?"一键优化完成":"高性能专注已开启";
        if(session.Incomplete)title=extreme?"极限专注已开启，部分设置未应用":batch?"优化部分完成，请查看未应用项":"专注已开启，部分设置未应用";
        else if(!extreme)title+="，可以开始游戏了";
        string count=session.Changes==0?"本次无需重复修改":"本次应用 "+session.Changes+" 项";
        notice.Text=details;
        sessionState.Text=(extreme?"极限游戏模式中":"专注中")+"  ·  退游或手动结束后恢复";
        batchResult.Text=count+"\n"+details;
        optimize.Content=batch?"重新优化":"一键优化检测项";
        Tell(title,count+"    ·    "+DateTime.Now.ToString("HH:mm:ss")+"\n"+details,session.Incomplete);
        if(W.IsVisible)Refresh();
    }
    void Focus(){
        if(demo||finishing)return;
        if(trial!=null){Note("请先完成校准。");return;}
        reviewing=false;
        if(session.Active&&!netOnly){Restore();return;}
        if(!session.Active&&Session.Pending){Info("上次的快照尚未完成恢复，请在设置中选择「立即恢复」。");return;}
        var s=samples.LastOrDefault();
        string details=session.Start(fast.IsChecked==true,s!=null&&s.Wifi&&wireless.IsChecked==true,dvr.IsChecked==true,gaming.IsChecked==true,s!=null&&s.Game);
        netOnly=false;FocusDisplay(details);
    }
    async void Restore(){
        if(finishing)return;
        if(trial!=null)CancelTrial("已结束专注，本轮未完成。");
        var log=run;var worker=guard;
        ReleaseHelpers();
        var freed=gameDownloads.Release();
        if(freed!=""&&log!=null)log.Log(freed);
        bool releaseRadio=gameRadio.Active;
        gameRadio.Step(null,false);
        if(log!=null)log.WifiTime.Observe(System.Diagnostics.Stopwatch.GetTimestamp(),false,false,false);
        if(releaseRadio&&log!=null){
            string msg=gameRadio.Released?"已释放临时无线保护。":"请核对无线保护释放状态。";
            log.Log(msg);AddReceipt(msg);
        }
        Task<string> wifiEvents=null;
        DateTime stoppedAt=DateTime.UtcNow;
        Task<RoundPerf[]> tail=null;
        if(log!=null&&log.Seen&&log.During.Any(v=>v.GameId>0)){
            DateTime from=log.Start.ToUniversalTime();
            tail=Task.Run(()=>PlayLog.Reconcile(from,stoppedAt));
        }
        if(log!=null&&log.Quiet&&log.Seen&&log.During.Any(x=>x.Wifi)){
            DateTime begin=log.During[0].Time,until=DateTime.Now;
            wifiEvents=Task.Run(()=>PassiveLink.Disconnects(begin,until));
        }
        if(log!=null){
            finishing=true;blockAuto=true;burst.IsEnabled=burstTune.IsEnabled=focus.IsEnabled=tuningFocus.IsEnabled=false;
            gameReady.Text="正在撤回临时设置并核对结果…";
            var release=pauses.Release();
            if(release!=null){log.Log(release);PauseReceipt(release);}
            if(worker!=null){
                worker.Stop();
                var completed=await Task.WhenAny(worker.Job,Task.Delay(18000));
                int status=completed==worker.Job?await worker.Job:-1;
                log.Warn=status!=0&&status!=1223;
                if(log.Warn)log.Log("管理员模块未完成核对   "+status);
            }
        }
        try{
            extreme=false;wallpaperChecked=false;
            blockAuto=true;ResetComparison();EndLimit();netOnly=false;retestAfter=DateTime.MinValue;
            var released=pauses.Release();PauseReceipt(released);
            bool wasAwake=session.Awake;
            var text=session.Restore()+(released==null?"":"\n"+released);
            if(wasAwake)text="已解除防休眠请求。  "+text;
            if(log!=null&&log.Stopped&&!log.Warn)text+="  已停止测帧并核对临时策略。";
            if(log!=null){
                if(tail!=null){
                if(await Task.WhenAny(tail,Task.Delay(2500))==tail)log.Recover(await tail,stoppedAt);
                else log.Log("退出日志仍在写入，保留实时捕获的完整回合。");
            }
            log.AlignHot();
            receiptReview=log.Audit(englishUI)+"\n"+log.RecoverySummary(englishUI);
            if(log.Rounds.Count>0)AddReceipt(log.RoundLine(englishUI));
                if(!decisionShown)AddReceipt("未完成可比基线，无法核对帧率变化。");
                AddReceipt(log.PacketSummary(englishUI));AddReceipt(PressureReport.Describe(log,englishUI));AddReceipt(log.Low.Detail);AddReceipt(ThreadMeter.Describe(log,englishUI));AddReceipt(Adaptive.Correlate(log.During,log.Trace));
            }
            receiptState="专注结束"+
                (Session.Pending||log!=null&&log.Warn?" · 撤销待核对":" · 恢复流程已完成");
            AddReceipt(receiptState+"\n"+text);receiptRevision++;
            notice.Text=text;Note(text);netResult.Text=batchResult.Text=text;
            SyncFocus();RefreshRecommendDetails();optimize.Content="一键优化检测项";optimize.IsEnabled=lastScan!=DateTime.MinValue;
            Tell(Session.Pending?"专注已结束，部分设置有待恢复":"专注已结束",text,Session.Pending);
            sessionState.Text="下一次专注时应用，退游或关闭 Flux 时自动恢复。";
            if(wifiEvents!=null){
                var finished=await Task.WhenAny(wifiEvents,Task.Delay(350));
                log.wirelessHistory=finished==wifiEvents?await wifiEvents:"本次未及时取得系统无线事件。";
            }
            if(log!=null)FinishLog(log,text);
            Refresh();
        }catch(Exception e){SyncFocus();Tell("恢复未完成",e.Message,true);}
        finally{
            if(log!=null){
                finishing=false;guard=null;run=null;SetBusy(false);ProfileUI();
                burst.IsEnabled=burstTune.IsEnabled=focus.IsEnabled=tuningFocus.IsEnabled=true;
                if(exitSoon)QueueClose();
            }
        }
    }
    void QueueClose(){W.Dispatcher.BeginInvoke(new Action(()=>W.Close()));}
    void FinishLog(PlayLog log,string text){
        var caution=Session.Pending||log.Warn;
        var recovery=text+(log.Warn?"  ·  管理员策略撤销未确认，请检查临时限速和快照。":"");
        string summary=log.MeasuredFrames();
        if(log.Seen){
            try{
                reportPath=log.Save(recovery);log.CompleteJournal();
                reports.Content="本局报告";
                gameReady.Text="报告已保存   ·   "+log.Delta();
            }catch(Exception ex){caution=true;gameReady.Text="报告写入失败   "+ex.Message;}
        }else gameReady.Text="已结束等待   ·   未检测到游戏";
        netResult.Text=log.Network();
        lastLinkEvidence=log.Seen?log.RecoverySummary(englishUI)+"\n"+log.Audit(englishUI)+"\n"+log.PacketSummary(englishUI)+"\n"+PressureReport.Describe(log,englishUI)+"\n"+netResult.Text:"";
        guardState.Text=log.Stopped?"本次应用监测已停止。":recovery;
        topUp.Text=topDown.Text="监测已结束";
        loadInfo.Text="";activity.Text=log.Seen?summary:"没有进行中的游戏";
        netGuard.Text=log.Warn?"请核对 Windows 临时限速状态":"本局限速已结束";
        limitInfo.Text=netGuard.Text;
        var recentGame=log.During.Skip(Math.Max(0,log.During.Count-60)).ToList();
        if(log.Trace.Bins.Count>0){
            log.Trace.Profile=log.Authorized&&!log.Warn&&!session.Incomplete?(log.Quiet?"isolated":"extreme"):"partial";log.Trace.Hint=GameLoad.Explain(log.During);previousTrace=log.Trace;CacheStudy(log.Trace,"game");PresentStudy(log.Trace,true);ShareFinished(log);
        }
        if(log.Frames.Count>0){
            recent=recentGame;
            report=new FrameReport(new List<Frame>()){Count=log.Frames.Count,Low=log.Frames.Low,Fps=log.Frames.Average,Seconds=log.Frames.Duration/1e6};
            EstimateUI();
        }
        Tell(caution?"本局结束，请核对恢复状态":"极限游戏模式已结束",recovery+(log.Seen?"\n"+summary:""),caution);
    }
    void Elevate(){
        if(session.Active||capture!=null||starting){Info(englishUI?"Please stop active Focus and FPS sampling first.":"请先结束专注和帧率采样。");return;}
        if(!Confirm(englishUI?"Relaunch Flux as Administrator? Active in-memory charts and temporary comparisons will reset.":"仅在帧率采样或电源设置遇到权限限制时使用。重启应用会清空本次内存中的曲线、比较数据与选项。继续吗？"))return;
        try{
            using(var p=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--elevated"){UseShellExecute=true,Verb="runas"})){
                if(p!=null)Quit();
            }
        }catch{Note(englishUI?"UAC declined; continuing as standard user.":"未获得管理员权限，继续以普通用户运行。");}
    }
    void Record(){
        if(demo||extreme||finishing){if(extreme)Note(englishUI?"Foreground FPS is captured automatically by Extreme Mode.":"本局帧率由极限游戏模式自动采集。");return;}
        Switch(0);
        if(capture!=null){capture.Stop();return;}
        if(recordPending){recordPending=false;record.Content=Label("perf","帧率采样","Ink");Note(englishUI?"Cancelled wait":"已取消等待");return;}
        if(!Sensors.Running(Sensors.Game)){
            if(Confirm(englishUI?"VALORANT is not running yet. Automatically start a 60-second capture once the game launches?\n\n(Tip: sampling after entering the Practice Range avoids menu/loading frames.)":"尚未检测到无畏契约。是否在检测到游戏进程时自动开始采样 60 秒？\n\n启动阶段可能包含加载和菜单。建议进入训练场后再手动采样。")){
                recordPending=true;record.Content="取消等待";Note(englishUI?"Waiting for VALORANT to launch…":"正在等待无畏契约启动");
            }return;
        }
        _Record();
    }
    async void _Record(){
        reviewing=false;recent.Clear();report=null;
        record.Content="正在采样";begun=DateTime.UtcNow;
        Note("采样 60 秒   ·   再次点击可提前停止   ·   保持同一地图、分辨率和画质，避免切出游戏");
        var cap=capture=new Capture();
        try{
            cap.Track();
            var data=await Task.Run(()=>cap.Run());
            if(closing)return;
            if(data.Count==0&&cap.NeedPrivilege&&!Session.Admin) {
                if(!Confirm("Windows 拒绝了普通用户的帧时间采样请求。是否只为这次 60 秒采样申请管理员权限？\n\n主窗口保留普通权限。只向 Flux 返回指定游戏的呈现数据。")){
                    Tell("已取消采样","系统和网络监测继续运行");return;
                }
                begun=DateTime.UtcNow;
                data=await Task.Run(()=>cap.Elevated());
                if(closing)return;
            }
            if(data.Count<2){
                report=null;
                Info("没有采集到前台游戏帧。点击采样后请切回无畏契约并保持前台，必要时以管理员身份重启 Flux 后再试。\n"+cap.Error);
                Note("没有可用的游戏样本");
            }else{
                report=data;data.Align(samples);PeakHistory(data);
                long hz=Stopwatch.Frequency;
                recent=samples.Where(i=>i.Tick>=data.Main.First().Tick-hz/2&&i.Tick<=data.Main.Last().Tick+hz/2).ToList();
                string summary=String.Format("前台有效 {0:0.0} 秒    ·    {1} 帧    ·    平均 {2:0} FPS    ·    1% Low {3}    ·    一秒峰值 {4}",data.Seconds,data.Count,data.Fps,Plot.F(data.Low),Plot.F(data.Peak));
                if(trial!=null)FinishTrial(Trace.From(data,samples,Trial.Names[profile],true));
                else{var saved=Trace.From(data,samples,"手动采样",false);saved.Profile=session.Active?"custom":"baseline";CacheStudy(saved,"manual");PresentStudy(saved,true);Tell("帧率采样完成",summary+"\n详细曲线已保存到「回放」。");}
                if(data.Seconds<10)Note(summary+"   ·   时间太短，建议重新采样");
            }
        }catch(System.ComponentModel.Win32Exception ex){Note("未能启动采样    "+ex.Message);}
        catch(Exception e){Note("采样不可用，请检查同目录 Intel PresentMon。"+e.Message);}
        finally{
            if(trial!=null)CancelTrial("未取得有效数据，本轮未保存。");
            cap.EndTracking();capture=null;record.Content=Label("perf","帧率采样","Ink");EstimateUI();Refresh();
        }
    }
}
static class Program {
    static string handshake;
    public static void SignalReady(){
        if(handshake==null)return;
        try{using(var e=EventWaitHandle.OpenExisting(@"Local\FluxReady"+handshake))e.Set();}catch{}
        handshake=null;
    }
    [STAThread] public static int Main(string[] args) {
        if(args.Length==1&&args[0]=="--private-memory-test")return MemoryTrial.Measure();
        if(args.Length>0&&args[0]=="--guard")return Guard.Serve(args);
        if(args.Length>0&&args[0]=="--frames")return Capture.Serve(args);
        if(args.Length>0&&args[0]=="--limit")return UploadLimit.Serve(args);
        if(args.Length==2&&args[0]=="--updated"){
            Guid g;if(!Guid.TryParseExact(args[1],"N",out g))return 2;
            handshake=g.ToString("N");
        }
        Desktop.ReadOnlyMode=args.Contains("--preview");
        using(var mutex=new Mutex(false,Desktop.ReadOnlyMode?@"Local\Flux.Liquid.Eight.View":@"Local\Flux.Performance.Desktop.v1")) {
            bool owns=false;
            try{
                try{owns=mutex.WaitOne(args.Length>0&&args[0]=="--elevated"?6000:0);}catch(AbandonedMutexException){owns=true;}
                string activate=Desktop.ReadOnlyMode?@"Local\Flux.Liquid.Eight.View.Show":@"Local\Flux.Liquid.Show";
                if(!owns){
                    try{using(var signal=EventWaitHandle.OpenExisting(activate))signal.Set();}
                    catch{MessageBox.Show("另一版本的 Flux 正在运行。请从托盘退出它再打开新版，或使用只读预览。","Flux");}
                    return 0;
                }
                var app=new Application();
                var desktop=new Desktop(false,args.Contains("--tray"));
                app.SessionEnding+=(s,e)=>desktop.realExit=true;
                if(args.Contains("--tray")){
                    // WPF rejects a first non-activating Show on a maximized window.
                    // Let Loaded initialize the monitor, then use the usual tray path.
                    desktop.W.WindowState=WindowState.Normal;
                    desktop.W.ShowActivated=false;
                    desktop.W.Opacity=0;
                    desktop.W.Loaded+=(o,e)=>{
                        desktop.W.WindowState=WindowState.Minimized;
                        desktop.W.ShowActivated=true;
                        desktop.W.Opacity=1;
                    };
                }
                using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,activate)){
                    var reg=ThreadPool.RegisterWaitForSingleObject(signal,(o,timeout)=>{
                        if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(desktop.ShowWindow));
                    },null,-1,false);
                    try{return app.Run(desktop.W);}
                    finally{reg.Unregister(null);}
                }
            }catch(Exception e){MessageBox.Show(e.GetBaseException().Message,"Flux");return 1;}
            finally{if(owns)mutex.ReleaseMutex();}
        }
    }
}
}
