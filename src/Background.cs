using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Flux {
class AppRule {
    public string Key,Display,Category;
    public AppRule(string key,string display,string category){Key=key;Display=display;Category=category;}
}
class ProcMember {
    public int Id;
    public string Name;
    public DateTime Boot;
    public bool HasWindow,CanPause;
}
class Occupant {
    public int Id;
    public string Key="",Name="",Display="",Category="";
    public DateTime Boot;
    public long Memory;
    public double Cpu,Gpu=-1;
    public bool Suggested,Hidden,IsBrowser;
    public int ProcessCount=1;
    public List<ProcMember> Members=new List<ProcMember>();
    public List<string> RawNames=new List<string>();
    public CheckBox Pick;

    static readonly Dictionary<string,AppRule> Rules=BuildRules();
    static readonly HashSet<string> Browsers=new HashSet<string>(new[]{"chrome","msedge","firefox","brave","opera"},StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> ProtectedKeys=new HashSet<string>(new[]{"NvDriver","SyncService","CrossDevice"},StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> ProtectedNames=new HashSet<string>(new[]{
        "System","Idle","Registry","Secure System","smss","csrss","wininit","services","lsass","winlogon","fontdrvhost",
        "dwm","explorer","sihost","taskhostw","ctfmon","conhost","dllhost","svchost","WmiPrvSE","RuntimeBroker",
        "ApplicationFrameHost","SystemSettings","StartMenuExperienceHost","SearchHost","SearchIndexer","SearchProtocolHost",
        "ShellExperienceHost","ShellHost","TextInputHost","LockApp","SecurityHealthSystray","SecurityHealthService",
        "smartscreen","MsMpEng","NisSrv","MpDefenderCoreService","audiodg","spoolsv","dasHost","AggregatorHost",
        "AppActions","UserOOBEBroker","backgroundTaskHost","CompPkgSrv",
        "NVDisplay.Container","nvcontainer","atiesrxx","atieclxx","amdpmfservice","igfxCUIService","igfxEM",
        "ArmouryCrate","ArmouryCrate.Service","ArmouryCrate.UserSessionHelper","AcPowerNotification",
        "AsusOptimization","AsusOptimizationStartupTask","AsusSoftwareManager","AsusSoftwareManagerAgent",
        "AsusAppService","AsusScreenXpertHostService","AsusSystemDiagnosis","AsusSystemAnalysis","ROGLiveService","LightingService",
        "GlideXService","GlideXServiceExt","GlideXRemoteService",
        "vgc","vgtray","RiotClientServices","Riot Client","RiotClientCrashHandler","RiotClientUx","RiotClientUxRender",
        "Flux","PresentMon-2.6.1-x64","PresentMon","msedgewebview2",
        "Antigravity","language_server","language_server_windows_x64","cua-driver","codex-windows-sandbox-service","cowork-svc",
        "powershell","pwsh","cmd","windhawk"
    },StringComparer.OrdinalIgnoreCase);

    static Dictionary<string,AppRule> BuildRules(){
        var d=new Dictionary<string,AppRule>(StringComparer.OrdinalIgnoreCase);
        Action<string[],string,string,string> add=(names,key,disp,cat)=>{
            var r=new AppRule(key,disp,cat);
            foreach(var n in names)d[n]=r;
        };
        add(new[]{"PhoneExperienceHost","YourPhone"},
            "PhoneLink","手机连接 (Phone Link)","跨设备隐藏驻留");
        add(new[]{"OneDrive"},
            "OneDrive","Microsoft OneDrive 云同步","云同步隐藏驻留");
        add(new[]{"NVIDIA App"},
            "NvidiaApp","NVIDIA App 客户端后台","显卡附加后台");
        add(new[]{"RadeonSoftware","AMDRSSrcExt","AMDRSServ","cncmd"},
            "AmdApp","AMD Radeon 软件后台","显卡附加后台");
        add(new[]{"Widgets","WidgetService","WidgetBoard","MicrosoftStartFeedProvider"},
            "WinWidgets","Windows 小组件与资讯驻留","系统资讯驻留");
        add(new[]{"MCHOSE HUB","MCHOSE HUB Watcher","MCHOSE HUB Agent","MCHOSE HUB Notifier"},"MchoseHub","迈从外设驱动面板 (MCHOSE)","外设面板驻留");
        add(new[]{"Aula Hub","aula-hub-updater"},"AulaHub","狼蛛外设驱动面板 (Aula)","外设面板驻留");
        add(new[]{"lghub","lghub_agent","lghub_updater","LogiOptions","LogiOptionsMgr","LogiOverlay","logi_download_assistant"},
            "LogitechHub","罗技外设助手后台 (Logitech)","外设面板驻留");
        add(new[]{"Razer Synapse 3","RazerAppEngine","RazerCentralService","GameManagerService3"},
            "RazerHub","雷蛇外设中心后台 (Razer)","外设面板驻留");
        add(new[]{"iCUE","SteelSeriesGG","SteelSeriesEngine"},"PeripheralHub","外设灯效控制后台","外设面板驻留");
        add(new[]{"Douyin"},"Douyin","抖音桌面版及后台驻留","影音短视频");
        add(new[]{"Spotify","SpotifyLauncher"},"Spotify","Spotify 音乐及启动驻留","影音音乐");
        add(new[]{"QQMusic"},"QQMusic","QQ 音乐","影音音乐");
        add(new[]{"cloudmusic"},"NetEaseMusic","网易云音乐","影音音乐");
        add(new[]{"KuGou","Kuwo","MusicBee","foobar2000","AppleMusic"},"MusicApp","音乐播放器后台","影音音乐");
        add(new[]{"Bilibili","Youku","iQIYI","PotPlayerMini64","vlc"},"VideoApp","视频播放客户端","影音视频");
        add(new[]{"wallpaper32","wallpaper64"},"WallpaperEngine","Wallpaper Engine 动态壁纸","动态桌面渲染");
        add(new[]{"BitDock","Rainmeter","Lively","TranslucentTB",
            "CatDesktopPet","CatDesktopPetGameCompanion","CatDesktopPetHealthCompanion","CatDesktopPetStoryCompanion",
            "PurpleDesktopPet","PurpleDesktopPetCustomKeyboard","PurpleDesktopPetWhiteGoldSet","SilverDesktopPet"},
            "DesktopBeauty","桌面宠物与 Dock 美化挂件","桌面挂件驻留");
        add(new[]{"BaiduNetdisk","BaiduNetdiskHost","aliyundrive","quark","Dropbox","GoogleDriveFS","iCloudServices","iCloudDrive","NutstoreClient","wpscloudsvr"},
            "CloudDrive","第三方云盘同步驻留","云盘同步后台");
        add(new[]{"Thunder","ThunderVIP","fdm","IDMan"},"Downloader","下载工具抢网后台","下载抢网进程");
        add(new[]{"Canva","canva-updater"},"Canva","Canva 可画及后台检测代理","创作工具驻留");
        add(new[]{"CapCut","VEDetector"},"CapCut","剪映专业版及后台组件","创作工具驻留");
        add(new[]{"Adobe Desktop Service","CCXProcess","Creative Cloud","AdobeIPCBroker","CoreSync"},
            "AdobeBg","Adobe Creative Cloud 驻留组件","创作工具驻留");
        add(new[]{"McAfee.TrueKey.Service","WebAdvisor","McUICnt"},"McAfeeApp","McAfee 预装附加组件","预装驻留组件");
        add(new[]{"chrome"},"Chrome","Google Chrome 浏览器","浏览器占用");
        add(new[]{"msedge"},"Edge","Microsoft Edge 浏览器","浏览器占用");
        add(new[]{"opera"},"Opera","Opera 浏览器","浏览器占用");
        add(new[]{"firefox","brave"},"OtherBrowser","网页浏览器","浏览器占用");
        add(new[]{"steam","steamwebhelper"},"Steam","Steam 平台及内置网页进程","游戏平台后台");
        add(new[]{"EpicGamesLauncher","EpicWebHelper"},"Epic","Epic Games 平台后台","游戏平台后台");
        add(new[]{"WeGame","tgp_daemon"},"WeGame","WeGame 平台后台","游戏平台后台");
        add(new[]{"Battle.net","EADesktop","EABackgroundService","UbisoftConnect"},"GameLauncher","第三方游戏启动器后台","游戏平台后台");
        add(new[]{"WhatsApp","WhatsApp.Root"},"WhatsApp","WhatsApp 桌面后台","社交通讯驻留");
        add(new[]{"Discord"},"Discord","Discord 语音与社区","语音通讯");
        add(new[]{"WeChat","Weixin","WeChatAppEx"},"WeChat","微信及小程序驻留进程","社交通讯");
        add(new[]{"QQ"},"QQ","腾讯 QQ","社交通讯");
        add(new[]{"Telegram","Teams","ms-teams","Zoom","Feishu"},"IMApp","即时通讯与会议软件","社交通讯");
        add(new[]{"obs64","Medal","Overwolf"},"RecorderApp","录屏与第三方游戏叠加层","录屏叠加层");
        add(new[]{"NVDisplay.Container","nvcontainer"},"NvDriver","NVIDIA 核心显示驱动容器","系统核心驱动");
        add(new[]{"NVIDIA Web Helper","NVIDIA Overlay","NVIDIA Share","FvContainer"},"NvOverlay","NVIDIA 浮窗与辅助驻留","显卡附加后台");
        add(new[]{"OneDrive.Sync.Service","OneDriveStandaloneUpdater","FileCoAuth"},"SyncService","OneDrive 底层同步服务","系统级服务");
        add(new[]{"CrossDeviceService","CrossDeviceResume","MobileDevices"},"CrossDevice","跨设备底层系统服务","系统级服务");
        return d;
    }

    public bool CanPause{get{return Hidden&&Members.Count>0&&Members.All(m=>m.CanPause);}}
    public bool CanClose{get{
#if QA
        if(Name=="FluxWindowFixture"&&!Hidden)return true;
#endif
        if(Key=="PhoneLink"||Key=="OneDrive"||Members.Count==0||ProtectedKeys.Contains(Key)||Name.Equals(Sensors.Game,StringComparison.OrdinalIgnoreCase))return false;
        return true;
    }}
    public bool Eligible{get{return CanPause||CanClose;}}
    public string ActionText{get{
        if(ProtectedKeys.Contains(Key))return Key=="NvDriver"?"保护核心驱动":"保护底层服务";
        if(CanPause&&CanClose)return "可关闭 / 对局暂停";
        if(CanClose)return Hidden?"关闭隐藏驻留":"关闭释放内存";
        if(CanPause)return "游戏中暂停";
        return "仅监测";
    }}

    static bool IsSystemPath(Process p){
        try{
            string file=p.MainModule.FileName;
            if(String.IsNullOrEmpty(file))return true;
            string win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if(file.StartsWith(win,StringComparison.OrdinalIgnoreCase))return true;
            if(file.IndexOf(@"\SystemApps\",StringComparison.OrdinalIgnoreCase)>=0)return true;
            if(file.IndexOf(@"\DriverStore\",StringComparison.OrdinalIgnoreCase)>=0)return true;
            return false;
        }catch{return true;}
    }

    static Dictionary<string,long> Counters(){
        var raw=new Dictionary<string,long>();
        try{
            foreach(InstanceData d in new PerformanceCounterCategory("GPU Engine").ReadCategory()["Running Time"].Values)
                if(d.InstanceName.IndexOf("engtype_3D",StringComparison.OrdinalIgnoreCase)>=0)raw[d.InstanceName]=d.RawValue;
        }catch{}
        return raw;
    }

    class RawProc {
        public int Id;
        public string Name;
        public DateTime Boot;
        public long Memory;
        public double CpuMs,Cpu,Gpu=-1;
        public bool HasWindow,ThirdPartyUserApp,CanPause;
        public AppRule Rule;
    }

    static List<RawProc> Snapshot(){
        var items=new List<RawProc>();
        using(var me=Process.GetCurrentProcess()){
            foreach(var p in Process.GetProcesses())using(p)try{
                if(p.Id<=4||p.Id==me.Id||p.SessionId!=me.SessionId)continue;
                var name=p.ProcessName;
                if(name.Equals(Sensors.Game,StringComparison.OrdinalIgnoreCase)||(ProtectedNames.Contains(name)&&!Rules.ContainsKey(name)))continue;
                AppRule rule;
                bool known=Rules.TryGetValue(name,out rule);
                bool hasWin=p.MainWindowHandle!=IntPtr.Zero;
#if QA
                if(name=="FluxWindowFixture")known=true;
#endif
                bool thirdParty=false;
                if(!known){
                    if(IsSystemPath(p))continue;
                    thirdParty=true;
                }
                items.Add(new RawProc{
                    Id=p.Id,Name=name,Boot=p.StartTime,Memory=p.WorkingSet64,
                    CpuMs=p.TotalProcessorTime.TotalMilliseconds,HasWindow=hasWin,
                    Rule=rule,ThirdPartyUserApp=thirdParty,CanPause=known&&!hasWin&&GamePause.Candidate(p)
                });
            }catch{}
        }
        return items;
    }

    static readonly HashSet<string> AutoRecommendKeys=new HashSet<string>(new[]{
        "NvidiaApp","NvOverlay","AmdApp","WinWidgets","MchoseHub","AulaHub","LogitechHub","RazerHub","PeripheralHub",
        "Douyin","WallpaperEngine","DesktopBeauty","CloudDrive","Downloader","Canva","CapCut","AdobeBg","McAfeeApp"
    },StringComparer.OrdinalIgnoreCase);

    public static List<Occupant> Discover(bool pressure){
        var raw=Counters();var old=Snapshot().ToDictionary(x=>x.Id);var t=Stopwatch.StartNew();
        Thread.Sleep(1500);
        var now=Snapshot();var newer=Counters();double ms=Math.Max(200,t.Elapsed.TotalMilliseconds);
        var measured=new List<RawProc>();
        foreach(var app in now){
            RawProc last;
            if(old.TryGetValue(app.Id,out last)&&app.Boot==last.Boot){
                app.Cpu=Math.Max(0,(app.CpuMs-last.CpuMs)*100/(ms*Environment.ProcessorCount));
                string prefix="pid_"+app.Id+"_";
                foreach(var metric in newer)if(metric.Key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&raw.ContainsKey(metric.Key))
                    app.Gpu=Math.Max(app.Gpu,Math.Min(100,(metric.Value-raw[metric.Key])/(100*ms)));
            }
            measured.Add(app);
        }

        var groups=measured.GroupBy(x=>x.Rule!=null?x.Rule.Key:x.Name,StringComparer.OrdinalIgnoreCase);
        var results=new List<Occupant>();
        foreach(var g in groups){
            var first=g.OrderByDescending(x=>x.HasWindow).ThenByDescending(x=>x.Memory).First();
            var rule=first.Rule;
            long sumMem=g.Sum(x=>x.Memory);
            double sumCpu=g.Sum(x=>x.Cpu);
            double maxGpu=g.Max(x=>x.Gpu);
            bool anyWin=g.Any(x=>x.HasWindow);

            if(rule==null&&first.ThirdPartyUserApp&&sumMem<30L*1048576&&sumCpu<0.5&&maxGpu<1.5&&!anyWin)continue;

            var occ=new Occupant{
                Id=first.Id,
                Boot=first.Boot,
                Name=first.Name,
                Key=g.Key,
                Display=rule!=null?rule.Display:first.Name,
                Category=rule!=null?rule.Category:(anyWin?"第三方桌面应用":"第三方隐藏驻留"),
                Memory=sumMem,
                Cpu=sumCpu,
                Gpu=maxGpu,
                Hidden=!anyWin,
                IsBrowser=g.Any(x=>Browsers.Contains(x.Name)),
                ProcessCount=g.Count(),
                RawNames=g.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList()
            };
            foreach(var m in g)occ.Members.Add(new ProcMember{Id=m.Id,Name=m.Name,Boot=m.Boot,HasWindow=m.HasWindow,CanPause=m.CanPause});

            // Recommend non-essential hidden bloatware or heavy CPU/GPU background hogs automatically,
            // while leaving OneDrive & PhoneLink unchecked by default so the user can opt-in or click "全选隐藏驻留"
            occ.Suggested=!ProtectedKeys.Contains(occ.Key)
                &&occ.Key!="OneDrive"&&occ.Key!="PhoneLink"
                &&((occ.Hidden&&AutoRecommendKeys.Contains(occ.Key))||(occ.Hidden&&(sumCpu>=1.0||maxGpu>=2.5))||(pressure&&occ.Hidden&&sumMem>=120L*1048576));
            results.Add(occ);
        }

        return results
            .OrderByDescending(x=>x.Suggested)
            .ThenByDescending(x=>new[]{"PhoneLink","OneDrive","NvidiaApp","NvOverlay","WinWidgets","MchoseHub","Douyin","WallpaperEngine"}.Contains(x.Key))
            .ThenByDescending(x=>x.Hidden&&!ProtectedKeys.Contains(x.Key))
            .ThenByDescending(x=>x.Memory/1048576.0 + x.Cpu*40 + Math.Max(0,x.Gpu)*30)
            .ToList();
    }

    // Closes both foreground windows AND hidden windowless user-session background hogs immediately to free RAM!
    // Never modifies Windows boot startup entries (OneDrive & Phone Link auto-start on next boot as normal).
    public string CloseOccupant(){
        if(!CanClose)return Display+" 已保留";
        int closed=0;
        using(var me=Process.GetCurrentProcess()){
            foreach(var m in Members.Where(x=>x.HasWindow))try{
                using(var p=Process.GetProcessById(m.Id)){
                    if(p.SessionId!=me.SessionId||p.StartTime!=m.Boot||p.ProcessName!=m.Name)continue;
                    if(p.MainWindowHandle!=IntPtr.Zero&&p.Responding&&p.CloseMainWindow()){
                        closed++;p.WaitForExit(1100);
                    }
                }
            }catch{}

            foreach(var m in Members)try{
                using(var p=Process.GetProcessById(m.Id)){
                    if(p.SessionId!=me.SessionId||p.StartTime!=m.Boot||p.ProcessName!=m.Name||p.HasExited)continue;
                    if(!m.HasWindow&&!IsBrowser){
                        p.Kill();
                        closed++;
                        p.WaitForExit(800);
                    }
                }
            }catch{}
        }
        bool stillAlive=Members.Any(Alive);
        return Display+(closed==0&&stillAlive?" 未能结束（权限受限或窗口等待保存）":stillAlive?" 部分子进程仍驻留":" 已退出");
    }

    static bool Alive(ProcMember m){
        try{using(var p=Process.GetProcessById(m.Id))return p.StartTime==m.Boot&&!p.HasExited;}
        catch(ArgumentException){return false;}catch{return true;}
    }
}

partial class Desktop {
    StackPanel backgroundList;
    TextBlock batchResult,cleanResult,pauseLabel;
    Button optimize,clean,pauseSelectedBtn,findApps,unpause,expandApps,selectSmart,selectHidden;
    List<Occupant> apps=new List<Occupant>();
    DateTime lastScan=DateTime.MinValue;
    readonly GamePause pauses=new GamePause();
    bool expanded;

    void InitBackground(){
        backgroundList=V();pauseLabel=Wrap("",13,"Mint");
        cleanResult=Wrap("全面捕获前台窗口应用与无窗口隐藏驻留（如手机连接、OneDrive、NVIDIA App、小组件、外设后台等）。本次关闭立即释放内存，绝不破坏开机自启。");
        findApps=Btn("重新扫描后台",Inspect);
        selectSmart=Btn("只选推荐",()=>{foreach(var a in apps)if(a.Pick!=null)a.Pick.IsChecked=a.Suggested&&a.Pick.IsEnabled;CountPicks();});
        selectHidden=Btn("全选隐藏驻留",()=>{foreach(var a in apps)if(a.Pick!=null)a.Pick.IsChecked=a.Hidden&&a.CanClose&&a.Pick.IsEnabled;CountPicks();});
        selectSmart.IsEnabled=selectHidden.IsEnabled=false;

        unpause=Btn("取消预约 / 恢复",()=>{manualResume=true;ReleaseHelpers();var result=pauses.Release();if(run!=null&&result!=null)run.Log(result);PauseReceipt(result);});
        expandApps=Btn("展开全部",()=>{expanded=!expanded;FoldApps();});
        unpause.Visibility=expandApps.Visibility=Visibility.Collapsed;

        pauseSelectedBtn=Btn("仅对局中暂停",PauseSelectedOnly);pauseSelectedBtn.IsEnabled=false;
        pauseSelectedBtn.ToolTip="对支持内核挂起的隐藏应用（如 OneDrive、手机连接、NVIDIA App、动态壁纸）预约对局期间挂起线程，退游恢复";
        clean=Btn("关闭所选释放内存",CloseSelected,true);clean.IsEnabled=false;

    }
    void FoldApps(){
        for(int i=0;i<backgroundList.Children.Count;i++)
            backgroundList.Children[i].Visibility=expanded||i<6||apps[i].Pick.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        expandApps.Content=expanded?"收起列表":"展开全部 "+apps.Count+" 组驻留";
        expandApps.Visibility=apps.Count>6?Visibility.Visible:Visibility.Collapsed;
    }

    void PauseReceipt(string result){
        if(result==null)return;
        if(run!=null)AddReceipt(result);
        pauseLabel.Text=result;unpause.Visibility=pauses.Pending?Visibility.Visible:Visibility.Collapsed;
        foreach(var a in apps){
            bool held=a.Members.Any(m=>pauses.Has(m.Id));
            if(held)a.Pick.IsChecked=false;
            a.Pick.IsEnabled=a.Eligible&&!held;
        }
        CountPicks();
        Tell(pauses.Pending?"后台挂起预约进度":"后台恢复结果",result,result.Contains("未处理"));
    }

    void RenderApps(List<Occupant> found){
        apps=found;backgroundList.Children.Clear();
        var hidden=apps.Where(x=>x.Hidden).ToList();
        var closableHidden=hidden.Where(x=>x.CanClose).ToList();
        cleanResult.Text=String.Format("共捕获 {0} 组驻留  ·  其中隐藏无窗口 {1} 组（合计占用 {2:0} MB，可清理释放 {3:0} MB）。关闭操作仅针对本次会话，保留全部开机自启。",
            apps.Count,hidden.Count,hidden.Sum(x=>x.Memory)/1048576.0,closableHidden.Sum(x=>x.Memory)/1048576.0);
        selectSmart.IsEnabled=selectHidden.IsEnabled=apps.Count>0;
        foreach(var a in apps){
            var app=a;
            bool ready=app.Eligible&&!app.Members.Any(m=>pauses.Has(m.Id));
            var pick=app.Pick=Toggle(app.ActionText+" "+app.Display,ready&&app.Suggested);
            pick.IsEnabled=ready;
            pick.Checked+=(o,e)=>CountPicks();pick.Unchecked+=(o,e)=>CountPicks();
        }
        FoldApps();CountPicks();RefreshRecommendDetails();
    }

    void CountPicks(){
        var selected=apps.Where(x=>x.Pick!=null&&x.Pick.IsEnabled&&x.Pick.IsChecked==true).ToList();
        int n=selected.Count;
        long mb=selected.Where(x=>x.CanClose).Sum(x=>x.Memory)/1048576;
        clean.Content=n>0?String.Format("关闭所选 ({0} 组 · 约 {1} MB)",n,mb):"请勾选驻留项";
        clean.IsEnabled=n>0&&selected.Any(x=>x.CanClose)&&findApps.IsEnabled;
        if(pauseSelectedBtn!=null)pauseSelectedBtn.IsEnabled=n>0&&selected.Any(x=>x.CanPause)&&findApps.IsEnabled;
    }

    void LockList(bool busy){
        scanBtn.IsEnabled=findApps.IsEnabled=backgroundList.IsEnabled=selectSmart.IsEnabled=selectHidden.IsEnabled=!busy;
        CountPicks();
    }

    async void Inspect(){
        if(demo||!findApps.IsEnabled)return;
        LockList(true);cleanResult.Text="正在深度扫描前台与无窗口隐藏驻留的 CPU、3D 与内存占用…";
        try{RenderApps(await Task.Run(()=>Occupant.Discover(false)));}
        catch(Exception e){cleanResult.Text=e.Message;}
        finally{LockList(false);}
    }

    void PauseSelectedOnly(){
        if(demo)return;
        var pause=apps.Where(a=>a.Pick.IsEnabled&&a.Pick.IsChecked==true&&a.CanPause).ToList();
        if(pause.Count==0)return;
        if(pause.Any(a=>a.Key=="OneDrive"||a.Key=="PhoneLink")&&!Confirm("将在对局运行期间临时挂起所选同步或手机连接进程，退游自动恢复。继续吗？"))return;
        pauses.Queue(pause.SelectMany(a=>a.Members));
        PauseReceipt(pauses.Update(Sensors.Running(Sensors.Game))??pauses.Status);
    }

    async void CloseSelected(){
        if(demo||!clean.IsEnabled)return;
        var chosen=apps.Where(a=>a.Pick.IsEnabled&&a.Pick.IsChecked==true).ToList();
        var stop=chosen.Where(a=>a.CanClose).ToList();
        var pauseOnly=chosen.Where(a=>!a.CanClose&&a.CanPause).ToList();
        if(!Confirm(englishUI
            ?"About to close the following apps (unsaved work may be lost):\n"+String.Join(", ",stop.Select(a=>a.Name))+"\n"+(pauseOnly.Count>0?"Paused during match only: "+String.Join(", ",pauseOnly.Select(a=>a.Name))+"\n":"")+"Continue?"
            :"即将关闭以下应用，未保存的工作可能丢失。\n"+String.Join("、",stop.Select(a=>a.Display))+"\n"+(pauseOnly.Count>0?"以下应用仅在对局时暂停："+String.Join("、",pauseOnly.Select(a=>a.Display))+"\n":"")+"是否继续？"))return;
        LockList(true);cleanResult.Text="正在处理所选后台…";
        try{
            if(pauseOnly.Count>0){
                pauses.Queue(pauseOnly.SelectMany(a=>a.Members));
                PauseReceipt(pauses.Update(Sensors.Running(Sensors.Game))??pauses.Status);
            }
            var results=await Task.WhenAll(stop.Select(a=>Task.Run(()=>a.CloseOccupant())));
            // A close request is not consent to trim unrelated working sets or flush standby pages.
            RenderApps(await Task.Run(()=>Occupant.Discover(false)));
            if(results.Length>0){
                var detail=String.Join("  ·  ",results);
                cleanResult.Text=detail+"\n"+cleanResult.Text;
                Tell("已处理所选后台，保留系统缓存",detail+(pauseOnly.Count>0?"\n"+pauses.Status:""),results.Any(t=>!t.EndsWith("已退出")));
            }
        }catch(Exception e){Tell("后台处理未完成",e.Message,true);}
        finally{LockList(false);}
    }
}
}
