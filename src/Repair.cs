using System;
using System.IO;
using System.Diagnostics;
using System.Management;
using System.Threading.Tasks;
namespace Flux {
static partial class Wireless {
    public static string Plan(string code){
        switch(code){
            case "dns":case "partial":return "flush";
            case "address":case "gateway":case "unclear":case "upstream":return "lease";
            case "portal":return "login";
            default:return "";
        }
    }
    public static string RepairPlan(WirelessReport r){
        if(r==null||r.changed||r.otherRoute||r.siteRestricted&&r.code!="portal"||!r.link)return "";
        if(r.code=="upstream"||r.code=="unclear"&&r.neighbor)return "";
        if(r.code=="partial"&&r.https&&r.web==1)return "";
        return Plan(r.code);
    }
    static string Flush(){
        try{
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"ipconfig.exe"),"/flushdns"){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            };
            using(var p=Process.Start(info)){
                if(p!=null&&p.WaitForExit(4000)&&p.ExitCode==0)return "flushed";
            }
        }catch{}
        return "denied";
    }
    // Renew only the diagnosed adapter, never release an address or replace DNS.
    static string Renew(string id){
        Guid expected;
        if(!Guid.TryParse(id,out expected))return "changed";
        try{
            using(var query=new ManagementObjectSearcher("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE DHCPEnabled=True"))
            using(var rows=query.Get()){
                foreach(ManagementObject nic in rows)using(nic){
                    Guid actual;
                    if(!Guid.TryParse(Convert.ToString(nic["SettingID"]),out actual)||actual!=expected)continue;
                    using(var result=nic.InvokeMethod("RenewDHCPLease",null,new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(12)})){
                        if(result==null||result["ReturnValue"]==null)return "failed";
                        uint code=Convert.ToUInt32(result["ReturnValue"]);
                        return code==0?"renewed":code==91?"denied":"failed";
                    }
                }
            }
            return "manual";
        }catch(UnauthorizedAccessException){return "denied";}
        catch{return "failed";}
    }
    internal static string ResolveAction(WirelessReport previous,WirelessReport current,bool busy){
        if(busy)return "busy";
        if(previous==null||current==null||previous.pathKey==""||previous.pathKey!=current.pathKey||current.changed)return "changed";
        if(current.code=="ok")return "already";
        string action=RepairPlan(current);
        return action!=""&&action==RepairPlan(previous)?action:"different";
    }
    public static string Apply(WirelessReport diagnosis,string action){
        try{
            if(Sensors.Running(Sensors.Game))return "busy";
            var check=new WirelessReport();
            if(diagnosis.pathKey==""||diagnosis.pathKey!=PathInfo(check)||check.otherRoute||
                RepairPlan(diagnosis)!=action||Sensors.Running(Sensors.Game))return "changed";
            if(action=="flush")return Flush();
            if(action=="lease")return Renew(diagnosis.interfaceId);
        }catch{}
        return "failed";
    }
}
partial class Desktop {
    bool repairingWifi;
    string repairResult="";
    async void RepairWireless(bool automatic=false){
        if(ReadOnlyMode||closing||testingWifi||repairingWifi||wirelessReport==null)return;
        if(Wireless.RepairPlan(wirelessReport)==""||UpdateBlocked()||regionBusy)return;
        var old=wirelessReport;
        testingWifi=repairingWifi=true;repairResult="";Publish();
        try{
            var first=await Wireless.Check();
            if(closing)return;
            string action=Wireless.ResolveAction(old,first,session.Active||extreme||finishing||Sensors.Running(Sensors.Game));
            wirelessReport=first;
            if(regionBusy||closing)return;
            if(automatic&&(!wifiAuto||!autoRecover||!Wireless.CanAuto(first)||first.code!=old.code))return;
            if(action=="login"){
                Process.Start(new ProcessStartInfo("http://www.msftconnecttest.com/redirect"){UseShellExecute=true});
                repairResult="login";
            }else if(action=="flush"||action=="lease"){
                string outcome=await Task.Run(()=>Wireless.Apply(first,action));
                await Task.Delay(650);
                var after=await Wireless.Check();
                if(closing)return;
                wirelessReport=after;
                wifiComparison=Wireless.Summary(first)+" → "+Wireless.Summary(after);
                repairResult=after.interfaceId!=first.interfaceId||after.changed?"changed":outcome;
            }else repairResult=action;
        }catch{repairResult="failed";}
        finally{
            repairingWifi=testingWifi=false;
            nextWifi=DateTime.UtcNow.AddMinutes(3);
            if(!closing)Publish();
        }
    }
}
}
