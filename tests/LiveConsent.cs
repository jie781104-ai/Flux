using System;
using System.Web.Script.Serialization;
namespace Flux {
partial class Desktop {
    public static int Main(){
        // Explicit test only. Submit a synthetic report with no local telemetry.
        string token=RandomCode();
        var js=new JavaScriptSerializer();
        var test=new MatchStats{frames=6200,seconds=31,low=121,tail=80,fps=200,p95=11,cap=160,jitter=1,probes=30,
            mode="extreme",worst=50,severe=1,events=new[]{new Episode{at=15,slow=1,seconds=3,fps=150,worst=50,clue="unknown"}}};
        var data=new {token,report=new{version=Updater.CurrentVersion,kind="manual",scene="ranked",problem="skills",outcome="same",note="Synthetic end-to-end QA",stats=test,hardware=new{cpu="fixture",gpu="fixture",driver="fixture",memory="fixture",display="fixture"},at=15,consent=1}};
        try{
            Post("/report",js.Serialize(data));Console.WriteLine("Native .NET synthetic upload accepted");
            System.Threading.Thread.Sleep(6000);
        }finally{
            Post("/withdraw",js.Serialize(new{token}));Console.WriteLine("Withdrawn");
        }
        return 0;
    }
}
}
