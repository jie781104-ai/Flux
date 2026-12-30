using System;
using System.IO;
using System.Linq;
namespace Flux {
static class Updates {
    static void Assert(bool ok,string label){if(!ok)throw new InvalidDataException(label);Console.WriteLine("PASS "+label);}
    public static void Main(string[] args){
        string json=File.ReadAllText(args.Contains("--candidate")?"dist/candidate.json":"docs/stable.json");
        var m=SignedUpdate.Verify(json);
        Assert(m.version==Updater.CurrentVersion,"pinned signature and release version");
        using(var f=File.OpenRead("delivery/site/Flux-Setup.exe"))SignedUpdate.Validate(f,m);
        bool bad=false;
        try{
            int i=json.IndexOf("payload")+16;
            SignedUpdate.Verify(json.Substring(0,i)+(json[i]=='Z'?"A":"Z")+json.Substring(i+1));
        }catch{bad=true;}
        Assert(bad,"modified envelope rejected");
        var bytes=File.ReadAllBytes("delivery/site/Flux-Setup.exe");
        bytes[100]^=1;bad=false;
        try{using(var f=new MemoryStream(bytes))SignedUpdate.Validate(f,m);}catch(InvalidDataException){bad=true;}
        Assert(bad,"modified package rejected");
        m.paused=false;m.rollout=30;
        Assert(SignedUpdate.Offer(m,29,"10.0.0")&&!SignedUpdate.Offer(m,30,"10.0.0")&&!SignedUpdate.Offer(m,0,m.version)&&!SignedUpdate.Offer(m,0,"99.0.0"),"rollout and downgrade gates");
        m.paused=true;
        Assert(!SignedUpdate.Offer(m,0,"10.0.0"),"paused release");
        if(args.Contains("--local-replay")){
            var trace=TraceStore.Recent("game");
            if(trace!=null){
                var check=new LowRun();var rows=new System.Collections.Generic.List<Second>();
                int triggers=0;
                foreach(var s in trace.Bins){rows.Add(s);if(check.Read(rows)==1)triggers++;}
                Console.WriteLine("Local replay: "+check.Detail+" checks requested="+triggers);
            }
        }
    }
}
}
