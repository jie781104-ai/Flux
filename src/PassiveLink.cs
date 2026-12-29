using System;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
namespace Flux {
// Per-session counters only. No packet capture, SSID, address or event body in a report.
sealed class PassiveLink {
    public static bool ByDefault(object raw){return !Object.Equals(raw,0);}
    Sample last;
    public int samples,gaps,changes;
    public long errors;
    public bool observedCounters;
    public string firstGap="";
    public void Observe(Sample s){
        samples++;
        if(s.Id==""){
            if(last==null||last.Id!=""){
                gaps++;
                if(firstGap=="")firstGap=s.Time.ToString("HH:mm:ss");
            }
        }else if(last!=null&&last.Id!=""){
            if(last.Id!=s.Id||last.Gateway!=s.Gateway)changes++;
            else if(s.Errors>=0){observedCounters=true;errors+=s.Errors;}
        }
        last=s;
    }
    public string Describe(){
        if(samples==0)return "没有可用的连接样本。";
        return "本地 IPv4 出口缺失 "+gaps+" 段"+(firstGap==""?"":"（首次 "+firstGap+"）")+"，网卡或网关直接切换 "+changes+
            " 次，网卡错误或丢弃增量 "+(observedCounters?errors.ToString():"—")+"。这些计数不能代表游戏丢包。";
    }
    // Read a bounded number of local disconnect timestamps once, after gameplay.
    public static string Disconnects(DateTime from,DateTime through){
        try{
            const string channel="Microsoft-Windows-WLAN-AutoConfig/Operational";
            string start=from.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
            string end=through.ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
            var query=new EventLogQuery(channel,PathType.LogName,
                "*[System[(EventID=8003) and TimeCreated[@SystemTime>='"+start+"' and @SystemTime<='"+end+"']]]");
            int count=0;
            string first="";
            using(var reader=new EventLogReader(query)){
                while(count<100){
                    using(var item=reader.ReadEvent(TimeSpan.FromMilliseconds(120))){
                        if(item==null)break;
                        if(count==0&&item.TimeCreated.HasValue)first=item.TimeCreated.Value.ToLocalTime().ToString("HH:mm:ss");
                        count++;
                    }
                }
            }
            if(count==0)return "未读到 Windows 无线断开记录，仍可能有短时抖动。";
            return "系统无线断开记录 "+count+(count>=100?"+":"")+" 次"+(first==""?"":"（首次 "+first+"）")+"。包含所有无线网卡，请核对是否切换网络。";
        }catch{return "系统无线事件不可用，无法核对断开时间。";}
    }
}
}