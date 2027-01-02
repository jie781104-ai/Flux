using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Flux {
partial class Desktop {
    // Keep the session controller, commands and rollback path shared with the native view.
    // The UI can only send a fixed verb and an optional numeric index, never paths or commands.
    public static bool ReadOnlyMode;
    const string Origin="https://flux.invalid/";
    WebView2 browser;
    bool loadedUI,noticeCaution,englishUI;
    int noticeId;
    List<Finding> detected=new List<Finding>();
    List<object> checks=new List<object>();
    readonly JavaScriptSerializer serializer=new JavaScriptSerializer();
    readonly string[] optionNames={"auto","yield","limit","sync","fast","wifi","game","dvr","both","extra","quietNet","scanLease","streamGuard","downloadGuard","memoryYield","ecoYield"};
    CheckBox[] Options {get{return new[]{auto,yieldApps,smartLimit,allowSync,fast,wireless,gaming,dvr,limitOnOptimize,extra,quietNet,scanLease,streamGuard,downloadGuard,memoryYield,ecoYield};}}
    // Hidden WebView only. Always resume on restore, including if hide/show raced suspension.
    async void SyncRenderer(){
        if(!loadedUI||closing||browser==null)return;
        try{
            var view=browser.CoreWebView2;
            if(view==null)return;
            try{
                view.MemoryUsageTargetLevel=(!W.IsActive||!W.IsVisible)?
                    CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
            }catch(NotImplementedException){}catch(System.Runtime.InteropServices.COMException){}
            if(!W.IsVisible)await view.TrySuspendAsync();
            if(!closing&&W.IsVisible&&view.IsSuspended)view.Resume();
        }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
    }
    // The native timer owns the session. A hidden renderer can keep a GPU
    // process alive even after TrySuspendAsync succeeds. Let it go once the
    // short restore window has elapsed. Drafts stay in memory, never on disk.
    bool trayOnlyLaunch,openedBefore,warmResume;
    int viewGeneration,hideSequence;
    int holdMask,receiptSeen;
    void AttachLiquid(bool trayOnly){
        trayOnlyLaunch=trayOnly;
        W.Title="Flux 15.0  ·  "+(ReadOnlyMode?"只读预览":"游戏性能中心");
        W.MinWidth=Math.Min(W.MinWidth,740);
        W.MinHeight=Math.Min(W.MinHeight,540);
        if(!ReadOnlyMode)W.WindowState=WindowState.Maximized;
        W.Closed+=(o,e)=>RetireLiquid();
        W.Loaded+=(o,e)=>{if(!trayOnlyLaunch&&W.IsVisible)EnsureLiquid();};
        W.IsVisibleChanged+=(o,e)=>{
            ++hideSequence;coveredFrom=lastCoverCheck=0;coveredSleep=false;
            if(closing)return;
            if(W.IsVisible&&W.IsLoaded&&!trayOnlyLaunch)EnsureLiquid();
            if(loadedUI)W.Dispatcher.BeginInvoke(new Action(SyncRenderer));
            if(!W.IsVisible&&browser!=null)ReleaseHidden(hideSequence);
        };
        W.Deactivated+=(o,e)=>{SyncRenderer();if(loadedUI&&!closing)Publish();};
        W.Activated+=(o,e)=>{CoverTick(false,0);SyncRenderer();YieldToMatch(false);ReadDesktopMode();if(loadedUI){Refresh();Publish();CheckWhenVisible();}};
    }
    async void ReleaseHidden(int ticket){
        await System.Threading.Tasks.Task.Delay(12000);
        if(ticket!=hideSequence||closing||W.IsVisible||holdMask!=0||browser==null)return;
        RetireLiquid();
    }
    void RetireLiquid(){
        ++viewGeneration;
        var old=browser;
        loadedUI=false;browser=null;holdMask=0;watchDisplay=false;
        if(old==null)return;
        if(!closing&&W.Content==old)W.Content=null;
        try{old.Dispose();}catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
    }
    async void EnsureLiquid(){
        if(closing||browser!=null||!W.IsVisible||trayOnlyLaunch||demo)return;
        coveredSleep=false;
        int generation=++viewGeneration;
        warmResume=openedBefore;
        browser=new WebView2{DefaultBackgroundColor=dark?System.Drawing.Color.FromArgb(23,24,27):System.Drawing.Color.FromArgb(245,246,248),AllowExternalDrop=false};
        W.Content=browser;
            try {
                var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FluxDesktop","LiquidUI-BC"+(ReadOnlyMode?"-preview":""));
                #if FILM
                dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FluxDesktop","Liquid8-record");
#endif
                var env=await CoreWebView2Environment.CreateAsync(null,dir);
                if(closing||viewGeneration!=generation)return;
                await browser.EnsureCoreWebView2Async(env);
                if(closing||viewGeneration!=generation)return;
                var view=browser.CoreWebView2;
                view.Settings.AreDevToolsEnabled=false;
                view.Settings.AreHostObjectsAllowed=false;
                view.Settings.IsStatusBarEnabled=false;
                view.Settings.AreDefaultContextMenusEnabled=false;
                view.Settings.IsZoomControlEnabled=false;
                view.Settings.AreBrowserAcceleratorKeysEnabled=false;
                view.Settings.IsGeneralAutofillEnabled=false;
                view.Settings.IsPasswordAutosaveEnabled=false;
                view.NewWindowRequested+=(s,a)=>a.Handled=true;
                view.PermissionRequested+=(s,a)=>a.State=CoreWebView2PermissionState.Deny;
                view.NavigationStarting+=(s,a)=>{a.Cancel=a.Uri!=Origin;};
                view.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                view.WebResourceRequested+=(s,a)=>{
                    var uri=a.Request.Uri;
                    string file=uri==Origin?"index.html":uri==Origin+"app.js"?"app.js":uri==Origin+"style.css"?"style.css":
                        uri==Origin+"day.png"?"day.png":uri==Origin+"night.png"?"night.png":"";
                    if(file==""){a.Response=env.CreateWebResourceResponse(null,403,"Blocked","");return;}
                    string mime=file=="app.js"?"application/javascript":file=="style.css"?"text/css":file=="index.html"?"text/html":"image/png";
                    var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(file);
                    a.Response=env.CreateWebResourceResponse(stream,200,"OK","Content-Type: "+mime+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
                };
                view.WebMessageReceived+=(s,a)=>{
                    if(closing||viewGeneration!=generation||a.Source!=Origin)return;
                    try{
                        var msg=a.TryGetWebMessageAsString();
                        if(loadedUI&&msg!=null&&msg.Length<8192&&msg.StartsWith("share:",StringComparison.Ordinal)){
                            if(!ReadOnlyMode&&!demo)ShareAction(msg.Substring(6));return;
                        }
                        if(loadedUI&&msg!=null&&msg.StartsWith("feedbackSave:",StringComparison.Ordinal)){
                            SaveFeedback(msg.Substring(13));return;
                        }
                        if(msg==null||msg.Length>72)return;
                        if(msg=="ready"){openedBefore=loadedUI=true;Program.SignalReady();SyncRenderer();}
                        else if(loadedUI)DispatchLiquid(msg);
                        Publish();
                    }catch(Exception x){Note(x.GetBaseException().Message);}
                };
                view.ProcessFailed+=(s,a)=>{
                    if(!closing&&viewGeneration==generation&&a.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited){loadedUI=false;view.Reload();}
                };
                view.Navigate(Origin);
                await System.Threading.Tasks.Task.Delay(9500);
                if(!loadedUI&&!closing&&viewGeneration==generation)Fallback("界面未完成加载。请确认 WebView2 运行时可用。");
            }catch(Exception ex){if(!closing&&viewGeneration==generation)Fallback(ex.GetBaseException().Message);}
    }
    void Fallback(string reason){
        RetireLiquid();
        MessageBox.Show(W,reason,"Flux");W.Close();
    }
    static void Click(Button b){if(b!=null&&b.IsEnabled)b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    void SaveRecovery(string name,bool value){
#if !QA
        if(!ReadOnlyMode&&!demo)using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Preferences))k.SetValue(name,value?1:0);
#endif
    }
    static readonly int[] FpsTargets={0,60,90,120,144,165,180,200,240,260,300,360};
    int fpsTarget;
    int probeNext;
    void LoadFrameTarget(){
#if !QA
        try{
            using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Preferences)){
                object o=k==null?null:k.GetValue("ReferenceFps15");
                if(o is int&&Array.IndexOf(FpsTargets,(int)o)>=0)fpsTarget=(int)o;
            }
        }catch{}
#endif
    }
    void DispatchLiquid(string msg){
        var p=msg.Split(':');int i=-1;
        if(p.Length>1&&!Int32.TryParse(p[1],out i))return;
        switch(p[0]){
            case "retain":if(i>=1&&i<=3)holdMask|=1<<i;return;
            case "release":if(i>=1&&i<=3)holdMask&=~(1<<i);return;
            case "seenReceipt":if(i>receiptSeen)receiptSeen=i;return;
            case "fpsTarget":
                if(i>=0&&i<FpsTargets.Length&&!extreme&&!finishing&&!demo&&!ReadOnlyMode){
                    fpsTarget=FpsTargets[i];
#if !QA
                    try{using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Preferences))key.SetValue("ReferenceFps15",fpsTarget);}
                    catch{Note("本次有效，无法保存慢帧参考。");}
#endif
                }
                return;
            case "probeNext":
                if(i>=0&&i<=2&&!extreme&&!finishing&&!demo&&!ReadOnlyMode)probeNext=i;
                return;
            case "displayWatch":watchDisplay=i==1;if(watchDisplay)ReadDesktopMode();return;
            case "page":if(i>=0&&i<4)Switch(i);return;
            case "lang":englishUI=(i==1);W.Title="Flux 15.0  ·  "+(ReadOnlyMode?(englishUI?"Read-Only Preview":"只读预览"):(englishUI?"Game Performance Center":"游戏性能中心"));return;
            case "theme":if(dark!=(i==1)){Colors(i==1);browser.DefaultBackgroundColor=i==1?System.Drawing.Color.FromArgb(23,24,27):System.Drawing.Color.FromArgb(245,246,248);}return;
            case "full":FullScreen();return;
            case "escape":if(fullscreen)FullScreen();return;
            case "period":if(!reviewing&&(i==60||i==300)&&period!=i)TogglePeriod();return;
            case "replay":if(replay.Visibility==Visibility.Visible)Click(replay);return;
            case "dismiss":banner.Visibility=Visibility.Collapsed;return;
            case "help":TrialHelp();return;
            case "explain":Explain();return;
            case "recent":LastStudy(i==1);return;
            case "prev":Pan(-1);return;
            case "next":Pan(1);return;
            case "slow":Jump(true);return;
            case "low":Jump(false);return;
            case "drop":
                var b=study==null?null:study.Bins.Where(x=>x.Dropped>0).OrderByDescending(x=>x.Dropped).FirstOrDefault();
                if(b!=null)timeline.Go(b.Index);else Note("本轮未记录到未显示帧。");return;
            case "range":Click(rangeButton);return;
            case "seek":timeline.Go(i);return;
            case "node":if(choice.IsEnabled&&i>=0&&i<choice.Items.Count){choice.SelectedIndex=i;Refresh();}return;
            case "compare":Click(compareButton);return;
            case "reset":ResetComparison();return;
            case "wireless":CheckWireless();return;
            case "wifiAuto":wifiAuto=i==1;SaveRecovery("DetectOffline",wifiAuto);return;
            case "recover":autoRecover=i==1;SaveRecovery("RecoverOffline",autoRecover);return;
            case "rejoin":Rejoin();return;
            case "driverPage":
                if(wirelessReport!=null&&wirelessReport.suggest)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.asus.com/laptops/for-gaming/tuf-gaming/asus-tuf-gaming-a16-2025/helpdesk_download?model2Name=FA608UH"){UseShellExecute=true});
                else Settings("ms-settings:windowsupdate-optionalupdates");
                return;
            case "scan":Click(scanBtn);return;
            case "inspect":Click(findApps);return;
            case "smart":Click(selectSmart);return;
            case "hidden":Click(selectHidden);return;
            case "pick":if(backgroundList.IsEnabled&&i>=0&&i<apps.Count&&apps[i].Pick.IsEnabled)apps[i].Pick.IsChecked=p.Length==3&&p[2]=="1";return;
        }
        if(ReadOnlyMode&&p[0]!="option"&&p[0]!="app"){Tell("当前为只读预览","退出正在运行的其他版本后，打开新版 Flux.exe 即可使用此操作。");return;}
        if(finishing)return;
        switch(p[0]){
            case "feedbackChoice":if(p.Length==3)ResolvePrompt(p[2],i);break;
            case "option":if(i==0&&p.Length==3&&p[2]=="1"&&!ReadOnlyMode&&!demo&&NeedsDecision()){
                feedbackPrompt="auto";break;
            }
            if(i>=0&&i<optionNames.Length&&Options[i].IsEnabled&&p.Length==3){
                Options[i].IsChecked=p[2]=="1";RefreshRecommendDetails();
                if(!session.Active&&lastScan!=DateTime.MinValue)batchResult.Text=PlanLabel();
            }break;
            case "app":if(limitApp.IsEnabled&&i>=0&&i<limitApp.Items.Count)limitApp.SelectedIndex=i;break;
            case "extreme":if(!extreme&&trial==null)Click(burst);break;
            case "focus":if(!extreme)Click(focus);break;
            case "restore":if(session.Active||Session.Pending)Restore();break;
            case "record":Click(record);break;
            case "report":Click(reports);break;
            case "vpn":RegionCommand(i);break;
            case "protection":
                if(session.Active||demo||Sensors.Running(Sensors.Game))break;
                quietNet.IsChecked=false;smartLimit.IsChecked=true;RememberOptions();break;
            case "quit":Quit();break;
            case "startup":SetLaunch(i==1);break;
            case "retryCapture":RetryCapture();break;
            case "memorytest":MeasureMemory();break;
            case "memory":Click(purgeBtn);break;
            case "network":Click(networkOptimize);break;
            case "dns":if(QuietMatch)Note(englishUI?"DNS testing is paused during network comparison.":"网络对照中，暂停 DNS 测速。");else Click(dnsButton);break;
            case "limit":Click(limitButton);break;
            case "optimize":Click(optimize);break;
            case "pause":Click(pauseSelectedBtn);break;
            case "resume":Click(unpause);break;
            case "closeApps":Click(clean);break;
            case "trial":Click(startTrial);break;
            case "update":Click(updateBtn);break;
            case "admin":if(!Session.Admin)Elevate();break;
            case "display":Settings("ms-settings:display-advanced");break;
            case "gpu":Settings("ms-settings:display-advancedgraphics");break;
            case "internet":Settings("ms-settings:network-status");break;
            case "fixWifi":RepairWireless();break;
            case "feedback":OpenFeedback();break;
            case "finding":
                if(i<0||i>=detected.Count)return;
                var link=detected[i].Link;
                if(link=="tune")Switch(1);
                else if(link=="capture")Click(record);
                else if(link!=null&&link.StartsWith("ms-settings:"))Settings(link);
                break;
        }
    }

    void Publish(){
        if(closing||!loadedUI||!W.IsVisible||browser==null)return;
        try{
            var history=sys.Data;
            var now=history.LastOrDefault()??new Sample();
            var last=samples.LastOrDefault()??now;
            var view=net.Data;
            var matching=new HashSet<Sample>(view);
            bool ping=(!QuietMatch||reviewing)&&now.Id!=""&&now.Target!=""&&(reviewing||target==now.Target);
            var summary=new Summary(view.Select(r=>r.Net));
            var opts=Options;
            var options=Enumerable.Range(0,opts.Length).ToDictionary(i=>optionNames[i],i=>new{value=opts[i].IsChecked==true,disabled=!opts[i].IsEnabled,index=i});
            var buttons=new Dictionary<string,Button>{
                {"extreme",burst},{"record",record},{"network",networkOptimize},{"compare",compareButton},{"limit",limitButton},
                {"memory",purgeBtn},{"dns",dnsButton},{"scan",scanBtn},{"optimize",optimize},{"inspect",findApps},{"smart",selectSmart},
                {"hidden",selectHidden},{"pause",pauseSelectedBtn},{"resume",unpause},{"closeApps",clean},{"trial",startTrial},{"update",updateBtn}
            };
            var data=new {
                decision=DecisionView(),warmResume,receiptSeen,hostActive=W.IsActive,matchStats,pacingWindow,localEvidence=study==previousTrace?lastLinkEvidence:"",reportRevision,sharing=ShareState(),stage=run==null?"":run.Stage(englishUI),quietMatch=QuietMatch,page,wirelessReport,testingWifi,wifiSuspect,wifiAuto,autoRecover,wifiComparison,canRejoin=Wireless.CanReconnect(wirelessReport),repairingWifi,repairResult,version=Updater.CurrentVersion,repo=Updater.GetRepo(),readOnly=ReadOnlyMode,fullscreen,admin=Session.Admin,ac=Power.AC,extreme,finishing,active=session.Active,netOnly,
                incomplete=session.Incomplete||(run!=null&&guardState.Text.Contains("无法")), guardGranted=run!=null&&run.Authorized, guardFailed=run!=null&&(run.Warn||run.Stopped),
                elapsed=run==null?0:Math.Max(0,(int)(DateTime.Now-run.Start).TotalSeconds),
                clockMs=now.Tick*1000.0/System.Diagnostics.Stopwatch.Frequency,
                pending=!session.Active&&Session.Pending,recording=capture!=null,recordPending,testing=trial!=null,game=last.Game,options,
                disabled=buttons.Where(k=>!k.Value.IsEnabled).Select(k=>k.Key).ToArray(),
                labels=buttons.Where(k=>k.Value.Content is string).ToDictionary(k=>k.Key,k=>k.Value.Content as string),
                status=status.Text,noticeId,caution=noticeCaution,banner=banner.Visibility==Visibility.Visible?bannerTitle.Text:"",body=bannerBody.Text,
                vpn=RegionView(),installed=SignedUpdate.Installed(),launch=LaunchAtLogin(),
                targetsFps=FpsTargets,selectedFps=Array.IndexOf(FpsTargets,fpsTarget),displayFps=hw.Modes==null?0:hw.Modes.Current,probeNext,
                networkGuard=run==null||run.Quiet?"":run.WifiTime.Report(englishUI)+" · "+run.GamePath.Live(englishUI)+(englishUI?"":" · "+run.GamePath.Media.Decision),
                radioQuality=last.Quality==null?"":last.Quality.Label(englishUI),
                recordState=run==null?"":run.CaptureState(englishUI),saveError=run!=null&&run.SaveFailed,canRetry=run!=null&&run.Warn&&!run.Authorized&&guard!=null&&guard.Job.IsCompleted,
                memoryRunning,memoryScore,model=hw.Model,cpu=cpuText.Text,gpu=gpuText.Text,ram=hw.Memory,display=hw.Video,displayInfo=hw.Modes==null?null:new{current=hw.Modes.Current,max=hw.Modes.Max,higher=hw.Modes.Higher},driver=hw.Driver,update=updateTag.Text,newVersion=offer==null?"":offer.version,updating=installBusy,updatePercent,
                wifi=last.Wifi,adapter=last.Adapter,signal=last.Signal,core=cores.Values,coreStatus=coreStatus.Text,heat=heatStatus.Text,
                gpuPower=board.Watt,gpuTemp=board.Temp,gpuClock=board.Clock,vram=board.Used,cap=board.Cap,maxW=board.Max,timer=resolutionMs,
                activity=activity.Text,load=loadInfo.Text,ready=gameReady.Text,sessionInfo=notice.Text,
                stats=new {last.Cpu,last.Gpu,last.Mem,last.Free,last.Total,last.CpuTemp},
                period,reviewing,canReplay=replay.Visibility==Visibility.Visible,frameInfo=sysStats.Text,frameValue=sysValue.Text,frameNote=sysFooter.Text,
                rows=history.Select(r=>new {t=r.Time.ToString("HH:mm:ss"),age=Math.Round((now.Tick-r.Tick)/(double)System.Diagnostics.Stopwatch.Frequency,5),
                    cpu=r.Cpu,gpu=r.Gpu,ram=r.Mem,fps=r.Fps,frame=r.Frame,worst=r.Worst,cores=r.Logical,hot=r.Hot,
                    net=ping&&matching.Contains(r)?r.Net:-2,lan=ping&&matching.Contains(r)?r.Lan:-2,alt=ping&&matching.Contains(r)?r.Alt:-2,
                    up=matching.Contains(r)?r.Up:-1,down=matching.Contains(r)?r.Down:-1}).ToArray(),
                targets=choice.Items.Cast<string>().ToArray(),node=choice.SelectedIndex,nodeLocked=!choice.IsEnabled,app=limitApp.SelectedIndex,appsList=UploadLimit.Apps,appLocked=!limitApp.IsEnabled,
                ping,summary,networkState=netState.Text,down=downDetails.Text,up=upDetails.Text,volume=totalVolumeText.Text,
                link=linkState.Text,metrics=linkMetrics.Text,advice=linkAdvice.Text,loss=lossTitle.Text,lossDetail=lossDetail.Text,lossAdvice=lossAdvice.Text,
                topUp=topUp.Text,topDown=topDown.Text,guard=guardState.Text,policy=netGuard.Text,baseline=comparison.Text,dns=dnsInfo.Text,limit=limitInfo.Text,network=netResult.Text,
                scanned=lastScan!=DateTime.MinValue,audit=auditState.Text,plan=batchResult.Text,checks,findings=detected,estimate=estimate.Text,hint=estimateHint.Text,
                tasks=page!=2?null:apps.Select(a=>new{a.Display,a.Category,a.Hidden,a.Cpu,a.Gpu,a.ProcessCount,a.ActionText,mb=a.Memory/1048576.0,
                    pick=a.Pick.IsChecked==true,disabled=!a.Pick.IsEnabled||!backgroundList.IsEnabled,a.Suggested,a.CanPause,a.CanClose}).ToArray(),
                background=cleanResult.Text,pauses=pauseLabel.Text,
                analysis=new{title=chartHeading.Text,score=score.Select(s=>s.Text).ToArray(),finding=chartFinding.Text,conclusion=conclusion.Text,
                    cursor=cursorInfo.Text,left=timeline.Left,pick=timeline.Pick,count=timeline.Count,end=timeline.End,guide=trialStatus.Text,compare=compareText.Text,
                    around=page!=3||study==null?null:study.Bins.Where(x=>Math.Abs(x.Index-timeline.Pick)<=10).ToArray(),
                    series=page!=3||study==null?null:study.Bins.Where(x=>x.Index>=timeline.Left&&x.Index<timeline.Left+timeline.Count).ToArray()}
            };
            var json=serializer.Serialize(data);
#if LOOK
            if(page==0)File.WriteAllText("tests/fixture.json",json);
#endif
            browser.CoreWebView2.PostWebMessageAsJson(json);
        }catch(Exception e){System.Diagnostics.Trace.WriteLine(e.Message);Note("刷新界面失败："+e.Message);}
    }
}
}
