using System;
using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Net;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace Flux {
static partial class Wireless {
    [DllImport("iphlpapi.dll")]
    static extern int SendARP(uint destination,uint source,byte[] mac,ref int length);
    static bool Neighbor(WirelessReport r){
        try{
            var dest=IPAddress.Parse(r.gateway);var local=IPAddress.Parse(r.ip);
            int n=8;
            return SendARP(BitConverter.ToUInt32(dest.GetAddressBytes(),0),BitConverter.ToUInt32(local.GetAddressBytes(),0),new byte[8],ref n)==0&&n>=6;
        }catch{return false;}
    }
    public static void InspectLocal(WirelessReport r){
        if(!r.link)return;
        AdapterFacts.Read(r);
        if(r.route&&r.gateway!=""&&r.ip!=""){
            r.neighborChecked=true;r.neighbor=Neighbor(r);
        }
        try{
            Guid id;
            if(!Guid.TryParse(r.interfaceId,out id))return;
            string device="";
            using(var q=new ManagementObjectSearcher("SELECT GUID,PNPDeviceID,Name FROM Win32_NetworkAdapter WHERE GUID='"+id.ToString("B")+"'"))
            using(var rows=q.Get())foreach(ManagementObject row in rows)using(row){
                device=Convert.ToString(row["PNPDeviceID"]);r.device=Convert.ToString(row["Name"]);
            }
            if(device!="")using(var q=new ManagementObjectSearcher("SELECT DeviceID,DriverVersion FROM Win32_PnPSignedDriver WHERE DeviceClass='NET'"))
            using(var rows=q.Get())foreach(ManagementObject row in rows)using(row){
                if(!String.Equals(device,Convert.ToString(row["DeviceID"]),StringComparison.OrdinalIgnoreCase))continue;
                r.driver=Convert.ToString(row["DriverVersion"]);
                Version current;
                if(device.StartsWith(@"PCI\VEN_10EC&DEV_C852&SUBSYS_56031A3B",StringComparison.OrdinalIgnoreCase)&&Version.TryParse(r.driver,out current)){
                    using(var model=new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem"))
                    using(var models=model.Get())foreach(ManagementObject pc in models)using(pc){
                        if(Convert.ToString(pc["Model"]).Contains("FA608UH_"))r.suggest=current<new Version("6001.16.174.103");
                    }
                }
                break;
            }
        }catch{}
        try{
            var query=new EventLogQuery("Microsoft-Windows-WLAN-AutoConfig/Operational",PathType.LogName,
                "*[System[(EventID=8003) and TimeCreated[timediff(@SystemTime)<=86400000]]]"){ReverseDirection=true};
            using(var reader=new EventLogReader(query)){
                r.disconnects=0;
                for(int i=0;i<100;i++)using(var item=reader.ReadEvent(TimeSpan.FromMilliseconds(120))){
                    if(item==null)break;
                    var xml=System.Xml.Linq.XElement.Parse(item.ToXml());
                    Guid nic;string reason="";
                    bool same=false;
                    foreach(var field in xml.Descendants())if(field.Name.LocalName=="Data"){
                        string key=(string)field.Attribute("Name");
                        if(key=="InterfaceGuid"&&Guid.TryParse(field.Value,out nic))same=nic.ToString("B").Equals(r.interfaceId,StringComparison.OrdinalIgnoreCase);
                        if(key=="ReasonCode")reason=field.Value;
                    }
                    if(same){r.disconnects++;if(reason=="3")r.switches++;}
                }
            }
        }catch{r.disconnects=-1;}
    }
    internal static bool CanAuto(WirelessReport r){
        return r!=null&&!r.changed&&!r.otherRoute&&!r.siteRestricted&&r.link&&r.pathKey!=""&&
            ((r.code=="dns"&&r.tcp>0&&r.resolved==0&&r.route)||r.code=="address"||r.code=="gateway");
    }
    internal static bool CanReconnect(WirelessReport r){
        return r!=null&&r.link&&!r.changed&&!r.otherRoute&&r.route&&r.tested&&r.tcp==0&&r.httpsCount==0&&
            !r.siteRestricted&&(r.code=="unclear"||r.code=="upstream");
    }
    public static string Summary(WirelessReport r){
        return r==null?"":r.code+" · TCP "+r.tcp+"/2 · DNS "+r.resolved+"/2 · HTTPS "+r.httpsCount+"/2";
    }
}
partial class Desktop {
    bool autoRecover;
    string wifiComparison="";
    DateTime nextRecovery;
    async void Rejoin(){
        var old=wirelessReport;
        if(testingWifi||ReadOnlyMode||demo||UpdateBlocked()||!Wireless.CanReconnect(old))return;
        testingWifi=repairingWifi=true;Publish();
        try{
            var live=await Wireless.Check();
            if(closing)return;
            if(!Wireless.CanReconnect(live)||live.pathKey!=old.pathKey||session.Active||Sensors.Running(Sensors.Game)){
                wirelessReport=live;repairResult="changed";return;
            }
            bool sent=await Task.Run(()=>Radio.Rejoin(live.interfaceId));
            if(sent)await Task.Delay(4000);
            wirelessReport=await Wireless.Check();
            repairResult=sent?"rejoin":"failed";
            wifiComparison=Wireless.Summary(live)+" → "+Wireless.Summary(wirelessReport);
        }finally{testingWifi=repairingWifi=false;if(!closing)Publish();}
    }
}
}