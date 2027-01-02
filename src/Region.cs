using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;
namespace Flux {
static class Region {
    // Only constant installer URLs and ISO codes cross the process boundary.
    // Hashes checked against the WinGet manifests for the specified x64 packages.
    public static readonly string[] Countries={"US","CA","GB","HK","FR","DE","NL","CH","NO","RO"};
    public static readonly string[] Links={"https://hide.me/downloads/Hide.me-Setup-3.9.1.exe","https://github.com/Windscribe/Desktop-App/releases/download/v2.26.9/Windscribe_2.26.9_amd64.exe"};
    static readonly string[] Pins={"BE9A9405D457AB9455B4B59BB0F5662ECF8A3E466F81E856B331B54CB22A5848","1ACB21F4E458D455FDDBEFCB2F5EEB7469290D42E2CFE2640A6EFA9AF09CB362"};
    public static string FileAt(int index){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FluxDesktop","Providers",Path.GetFileName(Links[index]));
    }
    public static bool Verified(int index,Stream source){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(source)).Replace("-","")==Pins[index];
    }
    public static void Fetch(int index){
        var path=FileAt(index);
        if(File.Exists(path)){
            using(var f=File.OpenRead(path))if(Verified(index,f))return;
            throw new InvalidDataException();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string stage=path+"."+Guid.NewGuid().ToString("N")+".pending";
        if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create(Links[index]);
        req.Timeout=req.ReadWriteTimeout=30000;
        req.UserAgent="Flux/"+Updater.CurrentVersion;
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var read=res.GetResponseStream())
        using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            if(res.ResponseUri.Scheme!="https")throw new InvalidDataException();
            byte[] buf=new byte[65536];int n;
            while((n=read.Read(buf,0,buf.Length))>0){
                if(output.Length>250000000||Sensors.Running(Sensors.Game))throw new OperationCanceledException();
                output.Write(buf,0,n);
            }
        }
        using(var f=File.OpenRead(stage))if(!Verified(index,f))throw new InvalidDataException();
        File.Move(stage,path);
    }
    public static string Program(string relative){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),relative);
    }
    public static readonly string Cli=Program(@"Windscribe\windscribe-cli.exe");
    public static string Command(int n){
        if(n==-1)return "status";
        if(n==-2)return "disconnect";
        if(n<0||n>=Countries.Length)throw new ArgumentException();
        return "connect "+Countries[n];
    }
    public static string State(string response){
        if(response.Split('\n').Any(x=>x.Trim().StartsWith("Login:")&&x.Contains("Logged out")))return "login";
        var s=response.Split('\n').Select(x=>x.Trim()).FirstOrDefault(x=>x.StartsWith("Connection:",StringComparison.OrdinalIgnoreCase));
        if(s==null)return "unknown";
        s=s.Substring(s.IndexOf(':')+1).Trim();
        if(s=="Disconnected")return "off";
        if(s.StartsWith("Connected to ")&&!s.Contains("("))return "on";
        return "pending";
    }
    public static volatile string Usage="";
    public static volatile int Best=-1,Available=-1;
    internal static void ReadLocations(string text){
        var labels=new[]{"US ","Canada ","United Kingdom","Hong Kong","France","Germany","Netherlands","Switzerland","Norway","Romania"};
        var lines=text.Split('\n').Select(x=>x.Trim()).Where(x=>x.Contains(" - ")&&!x.Contains("(Pro)")&&!x.Contains("(Disabled)")).ToArray();
        var preferred=lines.FirstOrDefault(x=>x.StartsWith("Best Location - "));
        int mask=0,best=-1;
        foreach(var line in lines){
            int index=Array.FindIndex(labels,l=>line.StartsWith(l,StringComparison.Ordinal));
            if(index<0)continue;
            mask|=1<<index;
            if(preferred!=null&&line.EndsWith(preferred.Substring(13),StringComparison.Ordinal))best=index;
        }
        Available=mask==0?-1:mask;Best=best;
    }
    public static string Run(int n){
        if(!File.Exists(Cli)||Sensors.Running(Sensors.Game))return "unknown";
        using(var p=new Process{StartInfo=new ProcessStartInfo(Cli,n==-3?"locations":Command(n)){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                WorkingDirectory=Path.GetDirectoryName(Cli)}}){
            p.Start();var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(35000))return "pending";
            if(!Task.WaitAll(new Task[]{stdout,stderr},2000))return "pending";
            if(n==-3){ReadLocations(stdout.Result);return "list";}
            if(n==-1){
                var usage=stdout.Result.Split('\n').FirstOrDefault(x=>x.StartsWith("Data usage:"));
                Usage=usage==null||usage.Length>80?"":usage.Substring(11).Trim();
            }
            return n==-1?State(stdout.Result):p.ExitCode==0?"pending":"failed";
        }
    }
    internal static string Change(int code,Func<int,string> invoke,Func<bool> blocked,Action wait){
        if(code< -2||code>=Countries.Length||blocked())return "blocked";
        var current=invoke(-1);
        if(code==-1||blocked())return current;
        if((code==-2&&current!="on")||(current!="off"&&current!="on"))return current;
        // Connect directly to the target even when switching. Never force a
        // disconnect first or modify the provider's firewall preferences.
        var result=invoke(code);
        for(int j=0;j<6;j++){
            if(blocked())return "blocked";
            var after=invoke(-1);
            if(after=="login"||after=="off"&&code==-2||after=="on"&&code>=0&&result!="failed")return after;
            if(result=="failed")return after=="on"?"stillOn":"failed";
            wait();
        }
        return "unknown";
    }
    public static string ExitCode(string trace){
        foreach(var line in trace.Split('\n')){
            string s=line.Trim();
            if(s.Length==6&&s.StartsWith("loc=")&&s.Skip(4).All(c=>c>='A'&&c<='Z'))return s.Substring(4);
        }
        throw new InvalidDataException();
    }
    public static string Check(){
        if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create("https://www.cloudflare.com/cdn-cgi/trace");
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        req.KeepAlive=false;req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=6500;
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var r=new StreamReader(res.GetResponseStream()))return ExitCode(r.ReadToEnd());
    }
}
partial class Desktop {
    bool regionBusy;
    string providerStatus="",country="";
    bool RegionBlocked{get{return session.Active||finishing||closing||ReadOnlyMode||demo||Sensors.Running(Sensors.Game);}}
    bool warnedVpn;
    void CheckGameTunnel(Sample sample){
        if(!sample.Game){warnedVpn=false;return;}
        if(warnedVpn||ReadOnlyMode||demo||!sample.Tunnel)return;
        warnedVpn=true;
        var note=englishUI?"VPN route detected. Disconnect outside the game.":"检测到 VPN 隧道，请在游戏外断开，避免切换线路导致掉线。";
        if(tray!=null&&tray.Visible)try{tray.ShowBalloonTip(5000,"Flux",note,System.Windows.Forms.ToolTipIcon.Info);}catch{}
        else Tell("Flux · VPN",note,true);
    }
    int targetRegion=-1,requestMs;
    readonly Stopwatch connectedTime=new Stopwatch();
    string VerifyRegion(){
        var timer=Stopwatch.StartNew();
        var value=Region.Check();requestMs=(int)timer.ElapsedMilliseconds;
        return value;
    }
    object RegionView(){
        return new{busy=regionBusy,status=providerStatus,country,cli=File.Exists(Region.Cli),target=targetRegion,usage=Region.Usage,best=Region.Best,available=Region.Available,seconds=(long)connectedTime.Elapsed.TotalSeconds,requestMs};
    }
    async void RegionCommand(int code){
        if(regionBusy||RegionBlocked)return;
#if QA
        return;
#else
        regionBusy=true;
        if(code>=0&&code<Region.Countries.Length)targetRegion=code;
        if(code!=-1){country="";requestMs=0;}
        Publish();
        try{
            if(code==21&&!File.Exists(Region.Cli)){
                await Task.Run(()=>Region.Fetch(1));if(RegionBlocked)return;
                string file=Region.FileAt(1);
                using(var h=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(!Region.Verified(1,h))throw new InvalidDataException();
                    using(var p=Process.Start(new ProcessStartInfo(file,"-silent -no-auto-start"){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden})){
                        if(!await Task.Run(()=>p.WaitForExit(120000))||p.ExitCode!=0)throw new IOException();
                    }
                }
                code=-1;
            }
            if(!File.Exists(Region.Cli)){providerStatus="missing";return;}
            if(code==24){country=await Task.Run(()=>VerifyRegion());return;}
            if(RegionBlocked)return;
            providerStatus=await Task.Run(()=>Region.Change(code,Region.Run,()=>Sensors.Running(Sensors.Game),()=>System.Threading.Thread.Sleep(900)));
            if(providerStatus=="off"||providerStatus=="login"){country="";targetRegion=-1;connectedTime.Reset();}
            if(code==-1&&providerStatus!="login"&&!RegionBlocked)await Task.Run(()=>Region.Run(-3));
            if(code==-1&&providerStatus=="on"&&!RegionBlocked){
                country="";requestMs=0;
                if(targetRegion>=0)try{country=await Task.Run(()=>VerifyRegion());}catch{}
            }
            if(providerStatus=="on"&&code>=0)connectedTime.Restart();
            if((providerStatus=="on"||providerStatus=="stillOn")&&code>=0){
                for(int attempt=0;attempt<3&&!RegionBlocked;attempt++){
                    try{country=await Task.Run(()=>VerifyRegion());}catch{country="";}
                    if(country==Region.Countries[code])break;
                    if(attempt<2)await Task.Delay(1200);
                }
            }
        }catch{if(code==24)country="??";else providerStatus="failed";}
        finally{regionBusy=false;if(!closing)Publish();}
#endif
    }
    const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string StartupCmd{get{return "\""+typeof(Desktop).Assembly.Location+"\" --tray";}}
    static bool LaunchAtLogin(){
        try{using(var k=Registry.CurrentUser.OpenSubKey(StartupKey))return k!=null&&String.Equals(k.GetValue("FluxDesktop") as string,StartupCmd,StringComparison.OrdinalIgnoreCase);}
        catch{return false;}
    }
    void SetLaunch(bool yes){
#if !QA
        if(!SignedUpdate.Installed()||demo||ReadOnlyMode)return;
        using(var k=Registry.CurrentUser.CreateSubKey(StartupKey)){
            if(k.GetValue("FluxDesktop")!=null&&!LaunchAtLogin())throw new InvalidOperationException("FluxDesktop startup conflict");
            if(yes)k.SetValue("FluxDesktop",StartupCmd);else k.DeleteValue("FluxDesktop",false);
        }
#endif
    }
}
}
