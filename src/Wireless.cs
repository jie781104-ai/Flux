using System;
using System.IO;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Linq;
namespace Flux {
class WirelessReport {
    // Not serialized. A repair is valid only for the link that was diagnosed.
    internal string pathKey="",interfaceId="";
    public string code="unknown", stamp="", adapter="", ip="", gateway="", dns="";
    public bool link, gatewayReply, route, tested, https, changed, siteRestricted;
    public int tcp, resolved, web, httpsCount;
    public string device="",driver="";
    public string band="",roaming="",apsd="",scan="",stream="";
    public int acSaving=-1;
    public bool otherRoute;
    public string action{get{return Wireless.RepairPlan(this);}}
    public bool neighborChecked,neighbor,suggest;
    public int disconnects=-1,switches;
    internal void Decide(){
        if(changed){code="changed";return;}
        if(!link){code="offline";return;}
        if(ip==""){code="address";return;}
        if(gateway==""){code="gateway";return;}
        if(!route){code="other";return;}
        if(!tested){code="timeout";return;}
        if(web==2){code="portal";return;}
        if(siteRestricted&&!https&&web!=1){code="restricted";return;}
        if(resolved==0&&tcp>0&&!https&&web!=1){code="dns";return;}
        if(https||web==1){
            code=resolved<2?"partial":!https?"secure":web!=1?"probe":"ok";return;
        }
        if(tcp>0){code="web";return;}
        code=gatewayReply?"upstream":"unclear";
    }
}
static partial class Wireless {
    [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint dest,out uint index);
    static bool DefaultFor(string ip,int iface){
        uint route;
        return GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse(ip).GetAddressBytes(),0),out route)==0&&route==iface;
    }
    static bool V4(IPAddress address){
        return address.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(address)&&!address.Equals(IPAddress.Any);
    }
    static string PathInfo(WirelessReport r){
        var wireless=NetworkInterface.GetAllNetworkInterfaces()
          .Where(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211&&n.OperationalStatus==OperationalStatus.Up)
          .Select(n=>new{nic=n,props=n.GetIPProperties(),idx=n.Supports(NetworkInterfaceComponent.IPv4)?n.GetIPProperties().GetIPv4Properties().Index:-1})
          .OrderByDescending(n=>DefaultFor("1.1.1.1",n.idx)).ThenByDescending(n=>n.props.GatewayAddresses.Count).FirstOrDefault();
        if(wireless==null)return "";
        var p=wireless.props;
        r.link=true;r.adapter=wireless.nic.Name;r.interfaceId=wireless.nic.Id;
        r.ip=p.UnicastAddresses.Select(u=>u.Address).Where(a=>V4(a)&&!a.ToString().StartsWith("169.254.")).Select(a=>a.ToString()).FirstOrDefault()??"";
        r.gateway=p.GatewayAddresses.Select(g=>g.Address).Where(V4).Select(a=>a.ToString()).FirstOrDefault()??"";
        r.dns=String.Join(" · ",p.DnsAddresses.Select(d=>d.ToString()).Take(3));
        r.route=DefaultFor("1.1.1.1",wireless.idx)&&DefaultFor("8.8.8.8",wireless.idx);
        if(!r.route){
            uint idx;
            r.otherRoute=GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(),0),out idx)==0&&idx!=wireless.idx;
        }
        return wireless.nic.Id+"|"+r.ip+"|"+r.gateway+"|"+r.dns+"|"+r.route;
    }
    static async Task<bool> Gateway(string ip){
        try{using(var ping=new Ping()){
            for(int i=0;i<2;i++)if((await ping.SendPingAsync(ip,850).ConfigureAwait(false)).Status==IPStatus.Success)return true;
        }}catch{}
        return false;
    }
    static async Task<bool> Tcp(string ip,string local){
        try{using(var c=new TcpClient(new IPEndPoint(IPAddress.Parse(local),0))){
            var task=c.ConnectAsync(IPAddress.Parse(ip),443);
            if(await Task.WhenAny(task,Task.Delay(2800)).ConfigureAwait(false)!=task)return false;
            await task.ConfigureAwait(false);return c.Connected;
        }}catch{return false;}
    }
    static async Task<bool> Names(string host){
        try{
            var t=Dns.GetHostAddressesAsync(host);
            if(await Task.WhenAny(t,Task.Delay(3600)).ConfigureAwait(false)!=t)return false;
            return (await t.ConfigureAwait(false)).Any(a=>!IPAddress.IsLoopback(a)&&!a.Equals(IPAddress.Any)&&!a.Equals(IPAddress.IPv6Any));
        }catch{return false;}
    }
    // Never follow a login redirect, send cookies, or render the returned body.
    // A portal is an indication only. An HTTP failure alone is not an outage.
    static int Web(bool secure,bool alternate=false){
        try{
            if(secure && (int)ServicePointManager.SecurityProtocol!=0 && (ServicePointManager.SecurityProtocol&SecurityProtocolType.Tls12)==0)
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(secure?(alternate?"https://example.com/":"https://www.microsoft.com/"):"http://www.msftconnecttest.com/connecttest.txt");
            req.UserAgent="Flux/14.0 (Windows)";req.Method=secure?"HEAD":"GET";req.Timeout=3700;req.ReadWriteTimeout=1300;
            req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.KeepAlive=false;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var resp=(HttpWebResponse)req.GetResponse()){
                int status=(int)resp.StatusCode;
                if(secure)return status>=200&&status<400?1:0;
                if(status>=300&&status<400)return 2;
                if(status!=200)return 0;
                using(var reader=new StreamReader(resp.GetResponseStream())){
                    var buf=new char[128];
                    int n=reader.ReadBlock(buf,0,buf.Length);
                    return new String(buf,0,n).Trim()=="Microsoft Connect Test"?1:2;
                }
            }
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(!secure&&response!=null&&(int)response.StatusCode==511)return 2;
                if(secure&&response!=null&&(int)response.StatusCode>=400&&(int)response.StatusCode!=407)return 3;
#if TESTLINK
                Console.WriteLine(ServicePointManager.SecurityProtocol+" "+ex.Status+" "+ex.GetBaseException().Message);
#endif
            }
        }catch{}
        return 0;
    }
    static async Task<WirelessReport> Inspect(){
        var r=new WirelessReport();var key=PathInfo(r);r.pathKey=key;
        var detail=new WirelessReport{link=r.link,interfaceId=r.interfaceId,route=r.route,ip=r.ip,gateway=r.gateway};
        var local=Task.Run(()=>InspectLocal(detail));
        if(r.link&&r.ip!=""&&r.gateway!=""&&r.route){
            var gw=Gateway(r.gateway);
            var a=Tcp("1.1.1.1",r.ip);var b=Tcp("8.8.8.8",r.ip);
            var x=Names("www.msftconnecttest.com");var y=Names("example.com");
            var web=Task.Run(()=>Web(false));var secure=Task.Run(()=>Web(true));var other=Task.Run(()=>Web(true,true));
            await Task.WhenAll(gw,a,b,x,y,web,secure,other).ConfigureAwait(false);
            r.gatewayReply=gw.Result;r.tcp=(a.Result?1:0)+(b.Result?1:0);
            r.resolved=(x.Result?1:0)+(y.Result?1:0);
            r.web=web.Result;r.httpsCount=(secure.Result==1?1:0)+(other.Result==1?1:0);r.https=r.httpsCount>0;r.siteRestricted=secure.Result==3||other.Result==3;r.tested=true;
        }
        if(await Task.WhenAny(local,Task.Delay(2200)).ConfigureAwait(false)==local&&!local.IsFaulted){
            r.acSaving=detail.acSaving;r.scan=detail.scan;r.stream=detail.stream;
            r.band=detail.band;r.roaming=detail.roaming;r.apsd=detail.apsd;
            r.device=detail.device;r.driver=detail.driver;r.neighbor=detail.neighbor;r.neighborChecked=detail.neighborChecked;
            r.disconnects=detail.disconnects;r.switches=detail.switches;r.suggest=detail.suggest;
        }
        r.changed=key!=PathInfo(new WirelessReport());
        r.Decide();return r;
    }
    public static async Task<WirelessReport> Check(){
        var result=new WirelessReport{code="timeout"};
        try{
            var t=Task.Run(()=>Inspect());
            if(await Task.WhenAny(t,Task.Delay(7500)).ConfigureAwait(false)==t)result=await t.ConfigureAwait(false);
        }catch{result.code="unknown";}
        result.stamp=DateTime.Now.ToString("HH:mm:ss");
        return result;
    }
    // Passive Windows connectivity signal. No additional web request.
    public static bool LocalOnly(){
        object o=null;
        try{
            o=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
            return !(bool)o.GetType().InvokeMember("IsConnectedToInternet",System.Reflection.BindingFlags.GetProperty,null,o,null);
        }catch{return false;}
        finally{if(o!=null)Marshal.ReleaseComObject(o);}
    }
}
partial class Desktop {
    WirelessReport wirelessReport;
    bool testingWifi, wifiSuspect, wifiLocal, checkingNlm, wifiAuto;
    int misses;
    DateTime nextNlm, nextWifi;
    string wifiLink="";
    async void CheckWireless(bool automatic=false){
        if(testingWifi||closing)return;
        if(extreme||Sensors.Running(Sensors.Game)){
            if(!automatic)Note(englishUI?"Run full Wi-Fi diagnostics outside play.":"请在游戏和极限模式结束后再做完整无线检测。");
            return;
        }
        if(QuietMatch){Note(englishUI?"End network comparison first.":"网络对照中，结束后可检测。");return;}
        testingWifi=true;repairResult=wifiComparison="";nextWifi=DateTime.UtcNow.AddMinutes(3);
        Publish();
        var origin=wifiLink;
        var result=await Wireless.Check();
        if(closing)return;
        if(origin!=wifiLink){result.changed=true;result.Decide();}
        wirelessReport=result;testingWifi=false;
        if(automatic&&autoRecover&&wifiAuto&&Wireless.CanAuto(result)&&DateTime.UtcNow>=nextRecovery&&!UpdateBlocked()){
            nextRecovery=DateTime.UtcNow.AddMinutes(20);RepairWireless(true);
        }
        Publish();
    }
    async void WatchWireless(Sample s){
        var link=s.Id+"|"+s.Gateway;
        if(wifiLink!=link){
            wifiLink=link;misses=0;wifiSuspect=wifiLocal=false;
            wirelessReport=null;repairResult=wifiComparison="";nextNlm=nextWifi=DateTime.MinValue;
        }
        if(s.Target==""||(!s.Wifi&&s.Id!="")){wifiSuspect=false;misses=0;return;}
        misses=s.Net<0&&s.Alt<0?Math.Min(4,misses+1):0;
        if(s.Game||extreme){wifiSuspect=misses>=3;return;}
        if(!checkingNlm&&DateTime.UtcNow>=nextNlm){
            checkingNlm=true;nextNlm=DateTime.UtcNow.AddSeconds(8);
            var only=await Task.Run(()=>Wireless.LocalOnly());checkingNlm=false;
            if(link!=wifiLink||closing||target=="")return;
            wifiLocal=only;
        }
        wifiSuspect=wifiLocal||misses>=3;
        if(wifiAuto&&!s.Game&&!extreme&&wifiSuspect&&DateTime.UtcNow>=nextWifi)CheckWireless(true);
    }
}
}
