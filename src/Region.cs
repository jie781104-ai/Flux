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
        var req=(HttpWebRequest)WebRequest.Create(Links[index]);
        req.Timeout=req.ReadWriteTimeout=30000;
        req.UserAgent="Flux/11.0";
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
    public static string Client(int index){
        string[] paths=index==0?new[]{@"hide.me VPN\Hide.me.exe",@"hide.me VPN\HideMe.exe",@"hide.me VPN\hide.me VPN.exe",@"hide.me VPN\HideMeVPN.exe"}:
            new[]{@"Windscribe\Windscribe.exe"};
        return paths.Select(Program).FirstOrDefault(File.Exists);
    }
    public static string Command(int n){
        if(n==-1)return "status";
        if(n==-2)return "disconnect";
        if(n<0||n>=Countries.Length)throw new ArgumentException();
        return "connect "+Countries[n];
    }
    public static string State(string response){
        var s=response.Split('\n').Select(x=>x.Trim()).FirstOrDefault(x=>x.StartsWith("Connection:",StringComparison.OrdinalIgnoreCase));
        if(s==null)return "unknown";
        s=s.Substring(s.IndexOf(':')+1).Trim();
        if(s=="Disconnected")return "off";
        if(s.StartsWith("Connected to ")&&!s.Contains("("))return "on";
        return "pending";
    }
    public static string Run(int n){
        if(!File.Exists(Cli)||Sensors.Running(Sensors.Game))return "unknown";
        using(var p=new Process{StartInfo=new ProcessStartInfo(Cli,Command(n)){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                WorkingDirectory=Path.GetDirectoryName(Cli)}}){
            p.Start();var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(35000))return "pending";
            if(!Task.WaitAll(new Task[]{stdout,stderr},2000))return "pending";
            return n==-1?State(stdout.Result):"pending";
        }
    }
    public static string ExitCode(string trace){
        foreach(var line in trace.Split('\n')){
            string s=line.Trim();
            if(s.Length==6&&s.StartsWith("loc=")&&s.Skip(4).All(c=>c>='A'&&c<='Z'))return s.Substring(4);
        }
        throw new InvalidDataException();
    }
    public static string Check(){
        var req=(HttpWebRequest)WebRequest.Create("https://www.cloudflare.com/cdn-cgi/trace");
        req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=6500;
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var r=new StreamReader(res.GetResponseStream()))return ExitCode(r.ReadToEnd());
    }
}
partial class Desktop {
    bool regionBusy;
    string providerStatus="",country="";
    bool RegionBlocked{get{return session.Active||finishing||closing||ReadOnlyMode||demo||Sensors.Running(Sensors.Game);}}
    object RegionView(){
        return new{busy=regionBusy,status=providerStatus,country,cli=File.Exists(Region.Cli),hide=Region.Client(0)!=null,
            wind=Region.Client(1)!=null,wire=File.Exists(Region.Program(@"WireGuard\wireguard.exe"))};
    }
    async void RegionCommand(int code){
        if(regionBusy||RegionBlocked)return;
        regionBusy=true;country="";providerStatus="";Publish();
        try{
            if(code==20||code==21){
                int index=code-20;
                string file=Region.Client(index);
                if(file==null){
                    await Task.Run(()=>Region.Fetch(index));if(RegionBlocked)return;
                    file=Region.FileAt(index);
                    using(var h=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                        if(!Region.Verified(index,h))throw new InvalidDataException();
                        Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
                    }
                }else Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
                providerStatus="client";
            }else if(code==22)Settings("ms-settings:network-vpn");
            else if(code==23)Process.Start(new ProcessStartInfo(Region.Program(@"WireGuard\wireguard.exe")){UseShellExecute=true});
            else if(code==24)country=await Task.Run(()=>Region.Check());
            else if(code==25||code==26)Process.Start(new ProcessStartInfo(code==25?"https://hide.me/en/software/windows":"https://windscribe.com/download"){UseShellExecute=true});
            else if(code>=-2&&code<Region.Countries.Length){
                providerStatus=await Task.Run(()=>Region.Run(-1));
                if(RegionBlocked)return;
                if((code>=0&&providerStatus=="off")||(code==-2&&providerStatus=="on")){
                    await Task.Run(()=>Region.Run(code));
                    providerStatus=await Task.Run(()=>Region.Run(-1));
                    if(code>=0&&providerStatus=="off")providerStatus="failed";
                }
            }
        }catch{providerStatus="failed";}
        finally{regionBusy=false;if(!closing)Publish();}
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
