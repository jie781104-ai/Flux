using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.Win32;
namespace Flux {
sealed class ShareForm {
    public string action {get;set;}
    public string scene {get;set;}
    public string problem {get;set;}
    public string outcome {get;set;}
    public string note {get;set;}
    public bool consent {get;set;}
    public bool attach {get;set;}
    public int revision {get;set;}
    public int at {get;set;}
}
partial class Desktop {
#if LOCAL15
    const string Receiver="";
#else
    const string Receiver="https://flux-reports.flux-jie781104-ai.workers.dev"; // Filled by the owner build only after verifying the deployed Worker.
#endif
    const string ShareKey=@"Software\FluxDesktop\Feedback";
    string shareStatus="";
    bool shareBusy;
    string[] Receipts(){
        try{using(var k=Registry.CurrentUser.OpenSubKey(ShareKey))return k==null?new string[0]:k.GetValueNames().Where(x=>x.StartsWith("receipt-")).ToArray();}
        catch{return new string[0];}
    }
    string feedbackPrompt="";
    bool eligibleSession;
    // Absent = never asked. An empty string is the durable v9.0 opt-out.
    static int Preference(object value,string endpoint){
        if(String.IsNullOrEmpty(endpoint))return 0;
        if(value==null)return -1;
        return Object.Equals(value,"1:"+endpoint)?1:0;
    }
    int ReadPreference(){
        if(ReadOnlyMode||demo)return 0;
        try{using(var k=Registry.CurrentUser.OpenSubKey(ShareKey))
            return Preference(k==null?null:k.GetValue("Auto"),Receiver);}
        catch{return 0;}
    }
    bool IsAutomatic(){return ReadPreference()==1;}
    bool NeedsDecision(){return ReadPreference()<0;}
    void SavePreference(bool enabled){
        using(var k=Registry.CurrentUser.CreateSubKey(ShareKey))
            k.SetValue("Auto",enabled?"1:"+Receiver:"");
        if(!enabled){eligibleSession=false;CancelPendingReport();}
        feedbackPrompt="";
        shareStatus=enabled?"enabled":"disabled";
    }
    void ResolvePrompt(string source,int answer){
        if(source==""||feedbackPrompt!=source||demo||ReadOnlyMode)return;
        feedbackPrompt="";
        if(answer!=0&&answer!=1)return;
        if(!NeedsDecision())return;
        try{SavePreference(answer==1);}
        catch{shareStatus="error";Tell(englishUI?"Choice could not be saved":"无法保存反馈选择",englishUI?"Check permissions and try again.":"请检查权限后重试。",true);return;}
        if(source=="start"&&!extreme&&trial==null&&!finishing)BeginUltimate();
        if(source=="auto"&&auto.IsEnabled)auto.IsChecked=true;
    }
    static string ClipField(string s){return (s??"").Substring(0,Math.Min(200,(s??"").Length));}
    object Specs(){
        return new{cpu=ClipField(hw.Cpu),gpu=ClipField(hw.Gpu),memory=ClipField(hw.Memory),display=ClipField(hw.Video),driver=ClipField(hw.Driver)};
    }
    int receiptCount=-1;
    object ShareState(){
        if(receiptCount<0)receiptCount=Receipts().Length;
        var pref=ReadPreference();
        if(pref>=0)feedbackPrompt="";
        if(pendingReport!=reportRevision||pref!=1)CancelPendingReport();
        return new{endpoint=Receiver,automatic=pref==1,undecided=pref<0,prompt=feedbackPrompt,
            pendingReport,secondsLeft=pendingReport<0?0:(int)Math.Max(0,Math.Ceiling((reportDeadline-DateTime.UtcNow).TotalSeconds)),busy=shareBusy,status=shareStatus,receipts=receiptCount,hardware=Specs()};
    }
    static string RandomCode(){
        byte[] bytes=new byte[32];
        using(var r=RandomNumberGenerator.Create())r.GetBytes(bytes);
        return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    }
    static void Post(string path,string json){
        if(!Receiver.StartsWith("https://",StringComparison.Ordinal))throw new InvalidOperationException();
        var tls=ServicePointManager.SecurityProtocol;
        if((int)tls!=0&&(tls&SecurityProtocolType.Tls12)==0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create(Receiver+path);
        req.Timeout=req.ReadWriteTimeout=10000;
        req.UserAgent="Flux/"+Updater.CurrentVersion;req.Method="POST";req.AllowAutoRedirect=false;
        req.ContentType="application/json; charset=utf-8";
        var data=Encoding.UTF8.GetBytes(json);req.ContentLength=data.Length;
        using(var stream=req.GetRequestStream())stream.Write(data,0,data.Length);
        using(var response=(HttpWebResponse)req.GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream())){
            if(response.StatusCode!=HttpStatusCode.OK||reader.ReadToEnd()!="{\"ok\":true}")throw new IOException();
        }
    }
    static void Submit(string body){
        string token=RandomCode();
        // Persist a private deletion receipt first, even if the server response is lost.
        var receipt=ProtectedData.Protect(Encoding.UTF8.GetBytes(Receiver+"\n"+token),null,DataProtectionScope.CurrentUser);
        using(var k=Registry.CurrentUser.CreateSubKey(ShareKey))k.SetValue("receipt-"+Guid.NewGuid().ToString("N"),receipt);
        Post("/report","{\"token\":\""+token+"\",\"report\":"+body+"}");
    }
    static void Withdraw(string[] names){
        using(var k=Registry.CurrentUser.CreateSubKey(ShareKey)){
            for(int i=0;i<names.Length;i+=24){
                var batch=names.Skip(i).Take(24).ToArray();
                var tokens=new List<string>();
                foreach(var name in batch){
                    var lines=Encoding.UTF8.GetString(ProtectedData.Unprotect((byte[])k.GetValue(name),null,DataProtectionScope.CurrentUser)).Split('\n');
                    if(lines.Length!=2||lines[0]!=Receiver)throw new InvalidOperationException();
                    tokens.Add(lines[1]);
                }
                Post("/withdraw",new JavaScriptSerializer().Serialize(new{tokens}));
                foreach(var name in batch)k.DeleteValue(name,false);
            }
        }
    }
    int pendingReport=-1;
    DateTime reportDeadline;
    static bool IsSpike(MatchStats s){
        return s!=null&&s.events!=null&&s.events.Length>0&&
            (s.events[0].worst>=33.33||s.events[0].slow>=3);
    }
    void CancelPendingReport(){
        pendingReport=-1;
        if(shareStatus=="waiting")shareStatus="";
    }
    async void ShareFinished(PlayLog log){
        bool approved=eligibleSession;
        eligibleSession=false;
        if(!approved||!IsAutomatic()||closing||exitSoon||shareBusy||!log.Seen||matchStats==null||matchStats.seconds<10||Sensors.Running(Sensors.Game))return;
        if(!IsSpike(matchStats)){ShareAction("",true);return;}
        int revision=reportRevision;
        pendingReport=revision;
        shareStatus="waiting";
        reportDeadline=DateTime.UtcNow.AddSeconds(30);
        await Task.Delay(30000);
        if(pendingReport==revision)FinishPending(revision,"unknown","unspecified");
    }
    void FinishPending(int revision,string scene,string issue){
        if(revision<0||pendingReport!=revision||!IsOption(scene,"unknown ranked practice casual deathmatch custom")||
          !IsOption(issue,"unspecified fight skills duel turn warp ping other"))return;
        CancelPendingReport();
        if(revision!=reportRevision||closing||exitSoon||!IsAutomatic()||shareBusy||extreme)return;
        ShareAction("",true,scene,issue);
    }
    static bool IsOption(string x,string list){return list.Split(' ').Contains(x);}
    async void ShareAction(string json,bool automatic=false,string scene="unknown",string issue="unspecified"){
        if(ReadOnlyMode||demo||closing)return;
        try{
            bool tagged=automatic&&issue!="unspecified";
            var f=automatic?new ShareForm{action="send",scene=scene,outcome="unknown",note="",problem=issue,attach=true,revision=reportRevision,at=tagged?matchStats.events[0].at:-1,consent=IsAutomatic()}:serializer.Deserialize<ShareForm>(json);
            if(f==null)return;
            if(f.action=="skip"){if(f.revision==pendingReport)CancelPendingReport();return;}
            if(f.action=="tag"){
                if(f.consent&&f.problem!="unspecified")FinishPending(f.revision,f.scene,f.problem);
                return;
            }
            if(f.action=="disable"||f.action=="enable"||f.action=="withdraw"){
                bool enable=f.action=="enable";
                if(f.action=="withdraw"&&!f.consent)return;
                if(enable&&(!f.consent||Receiver.Length==0))return;
                SavePreference(enable);
                if(f.action!="withdraw"||shareBusy||Receiver.Length==0)return;
                shareBusy=true;shareStatus="deleting";Publish();
                try{await Task.Run(()=>Withdraw(Receipts()));shareStatus="removed";}
                finally{shareBusy=false;receiptCount=-1;}
                return;
            }
            if(shareBusy||!IsOption(f.action,"send export")||!IsOption(f.scene,"unknown ranked practice casual deathmatch custom")||
               !IsOption(f.problem,"unspecified fight skills duel turn late network warp ping crash other")||!IsOption(f.outcome,"unknown better slight same worse")||
               f.note==null||f.note.Length>600)return;
            if(f.attach&&(matchStats==null||f.revision!=reportRevision||study==null||f.at!=-1&&!study.Bins.Any(b=>b.Index==f.at))){shareStatus="stale";return;}
            var body=serializer.Serialize(new{version=Updater.CurrentVersion,kind=automatic&&!tagged?"auto":"manual",scene=f.scene,outcome=f.outcome,problem=f.problem,note=f.note,
                stats=f.attach?matchStats:null,hardware=f.attach?Specs():null,at=f.attach?f.at:-1,consent=f.action=="send"&&f.consent?1:0});
            if(f.action=="export"){
                var dlg=new SaveFileDialog{FileName="Flux-report-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json",Filter="JSON (*.json)|*.json",OverwritePrompt=true};
                if(dlg.ShowDialog(W)==true){File.WriteAllText(dlg.FileName,body,new UTF8Encoding(false));shareStatus="saved";}return;
            }
            if(!f.consent||Receiver.Length==0||automatic&&!IsAutomatic())return;
            if(Sensors.Running(Sensors.Game)){shareStatus="playing";return;}
            if(f.attach&&f.revision==pendingReport)CancelPendingReport();
            shareStatus="sending";shareBusy=true;Publish();
            try{await Task.Run(()=>Submit(body));shareStatus="sent";}
            finally{shareBusy=false;receiptCount=-1;}
        }catch{shareStatus="error";}
        finally{if(!closing)Publish();}
    }
}
}
