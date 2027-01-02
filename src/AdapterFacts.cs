using System;
using System.Linq;
using Microsoft.Win32;
namespace Flux {
// Only public driver options under Ndi\Params on the exact active interface.
// Never write vendor values or infer support from a missing/hidden key.
static class AdapterFacts {
    public static void Read(WirelessReport r){
        Guid wanted;
        if(!Guid.TryParse(r.interfaceId,out wanted))return;
        try{
            r.acSaving=Power.ReadWifi(Power.Plan());
            string[] fields=RadioLease.StateOf(r.interfaceId).Split('/');
            if(fields.Length==3){r.scan=fields[1];r.stream=fields[2];}
        }catch{}
        try{
            using(var root=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}")){
                if(root==null)return;
                foreach(var child in root.GetSubKeyNames()){
                    int number;
                    if(!Int32.TryParse(child,out number))continue;
                    using(var entry=root.OpenSubKey(child)){
                        Guid actual;
                        if(entry==null||!Guid.TryParse(Convert.ToString(entry.GetValue("NetCfgInstanceId")),out actual)||actual!=wanted)continue;
                        using(var options=entry.OpenSubKey(@"Ndi\Params")){
                            if(options==null)return;
                            foreach(var option in options.GetSubKeyNames()){
                                string name=option.ToLowerInvariant().Replace("*","").Replace("-","").Replace("_","");
                                bool isBand=name=="preferband"||name=="preferredband";
                                bool isRoam=name=="regroamlevel"||name=="roamingaggressiveness";
                                bool isPower=name.Contains("uapsd");
                                if(!isBand&&!isRoam&&!isPower)continue;
                                var raw=Convert.ToString(entry.GetValue(option));
                                if(String.IsNullOrEmpty(raw))continue;
                                using(var list=options.OpenSubKey(option+@"\enum")){
                                    string label=list==null?"":Convert.ToString(list.GetValue(raw));
                                    if(label.Length==0||label.Length>56||label.Any(Char.IsControl)||label.StartsWith("@"))continue;
                                    if(isBand)r.band=label;if(isRoam)r.roaming=label;if(isPower)r.apsd=label;
                                }
                            }
                        }
                        break;
                    }
                }
            }
        }catch{}
    }
}
}
