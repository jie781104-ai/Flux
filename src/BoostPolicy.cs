using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Win32;
namespace Flux {
sealed class CpuBoost {
    Guid plan;
    readonly Dictionary<int,int> saved=new Dictionary<int,int>();
    public bool Verified{get;private set;}
    public string Apply(){
        if(!Power.AC)return "未接电，保留处理器电源设置";
        plan=Power.Plan();
        if(plan==Guid.Empty)return "无法读取活动电源方案";
        var result=new List<string>();
        // Respect configured CPU ceilings and firmware boost policy. Only adjust AC preference.
        foreach(int i in new[]{0}){
            int old=Power.ReadCpu(plan,i),aim=Power.cpuTargets[i];
            string label=Power.cpuNames[i];
            if(old<0||old>(i==2?6:100)){result.Add(label+"不支持");continue;}
            if(old==aim){result.Add(label+"原为 "+aim);continue;}
            if(Power.Plan()!=plan||!Power.AC){result.Add(label+"供电已变，跳过");continue;}
            using(var k=Registry.CurrentUser.OpenSubKey(Session.Store)){
                if(k!=null&&k.GetValue("Cpu"+i)!=null){result.Add(label+"已有快照，跳过");continue;}
            }
            Session.Save("Cpu"+i,plan+"|"+old);
            saved[i]=old;
            if(Power.WriteCpu(plan,i,aim)){Verified=true;result.Add(label+" "+old+" → "+aim);}
            else result.Add(label+"未写入或未验证");
        }
        if(saved.Count>0&&(Power.Plan()!=plan||!Power.Switch(plan))){Verified=false;result.Add("计划刷新未确认");}
        return String.Join("  ·  ",result);
    }
    public bool Reset(){
        if(saved.Count==0)return true;
        bool good=true,write=false;
        foreach(var p in saved){
            int now=Power.ReadCpu(plan,p.Key);
            if(now<0){good=false;continue;}
            if(now==Power.cpuTargets[p.Key]){
                if(!Power.WriteCpu(plan,p.Key,p.Value)){good=false;continue;}
                write=true;
            }
            // Preserve later manual changes.
            Session.Forget("Cpu"+p.Key);
        }
        if(write&&Power.Plan()==plan&&!Power.Switch(plan))good=false;
        saved.Clear();return good;
    }
}
sealed class GameQos {
    // No input from the UI, ETW names or IPC is interpolated into PowerShell.
    // Only these compiled executable names can be passed to NetQos.
    public static readonly string[] Allowed={
        "steam","EpicGamesLauncher","BaiduNetdisk","Thunder","fdm","IDMan","qbittorrent","uTorrent","BitTorrent","chrome","msedge"
#if QA
        ,"FluxWindowFixture"
#endif
    };
    readonly Dictionary<string,Queue<double>> windows=new Dictionary<string,Queue<double>>();
    readonly Dictionary<string,string> policies=new Dictionary<string,string>();
    readonly HashSet<string> attempted=new HashSet<string>();
    public readonly List<string> Applied=new List<string>();
    public readonly List<string> Failed=new List<string>();
    readonly HashSet<string> tightened=new HashSet<string>();
    readonly Dictionary<string,int> steady=new Dictionary<string,int>(),quiet=new Dictionary<string,int>();
    readonly HashSet<string> pinned=new HashSet<string>();
    readonly Dictionary<string,long> rates=new Dictionary<string,long>();
    readonly Dictionary<string,double> demand=new Dictionary<string,double>();
    readonly Dictionary<string,int> rest=new Dictionary<string,int>();
    public static bool AutoCandidate(string app){
        return !String.Equals(app,"chrome",StringComparison.OrdinalIgnoreCase)&&!String.Equals(app,"msedge",StringComparison.OrdinalIgnoreCase)
            &&Allowed.Any(v=>String.Equals(v,app,StringComparison.OrdinalIgnoreCase));
    }
    public static long MeasuredRate(double up){
        return up>=.30&&up<.85?(long)(Math.Max(.16,up*.55)*1000000):TargetRate(up);
    }
    public static long TargetRate(double up){
        // Measured Mbps, conservative starting cap. Changes are verified against ActiveStore.
        return (long)(Math.Max(.512,Math.Min(4.0,up*.60))*1000000);
    }
    public string Rate(int i){
        long bps;return rates.TryGetValue(Allowed[i],out bps)?(bps/1e6).ToString("0.###")+" Mbps":"—";
    }
    public void Pin(int i){pinned.Add(Allowed[i]);}
    // Changes are serialized with Apply by the helper. Hold an explicit user limit.
    public int Relax(List<Flow> rows,bool calm,out bool release){
        release=false;
        foreach(string name in Applied){
            if(pinned.Contains(name)||Failed.Contains(name))continue;
            int n,z;steady.TryGetValue(name,out n);quiet.TryGetValue(name,out z);
            var row=rows.FirstOrDefault(x=>String.Equals(x.App,name,StringComparison.OrdinalIgnoreCase));
            n=steady[name]=calm?n+1:0;
            z=quiet[name]=calm&&(row==null||row.Up<.12)?z+1:0;
            if(n>=18&&tightened.Contains(name)&&rates[name]>160000)return Array.IndexOf(Allowed,name);
            if(n>=45||n>=30&&z>=15){release=true;return Array.IndexOf(Allowed,name);}
        }
        return -1;
    }
    public bool Ease(int i,bool release){
        string name=Allowed[i],key;
        if(!policies.TryGetValue(name,out key)||pinned.Contains(name))return false;
        bool ok=false;
        try{
            if(release){
                ok=Remove(name,key);
                if(ok){Applied.Remove(name);attempted.Remove(name);windows.Remove(name);rest[name]=30;rates.Remove(name);}
            }else{
                var opt=Options(key);
                long next=Math.Min(4000000,Math.Max(1000000,rates[name]*2));
                ok=UploadLimit.Policy("Set-NetQosPolicy"+opt+" -Confirm:$false -ThrottleRateActionBitsPerSecond "+next+" | Out-Null; $r=Get-NetQosPolicy"+opt+"; if(!$r -or $r.ThrottleRateAction -ne "+next+"){exit 1}");
                if(ok)rates[name]=next;
            }
        }catch{}
        if(ok){tightened.Remove(name);steady[name]=quiet[name]=0;}
        else Failed.Add(name);
        return ok;
    }
    public void ClearSamples(){if(windows.Count!=0)windows.Clear();}
    public int Detect(List<Flow> rows,bool loss=false){
        int match=-1;double high=0;
        for(int i=0;i<Allowed.Length;i++){
            var name=Allowed[i];
            int wait;if(rest.TryGetValue(name,out wait)&&wait>0){rest[name]=wait-1;continue;}
            if(pinned.Contains(name)||name=="chrome"||name=="msedge"||tightened.Contains(name))continue;
            if(attempted.Contains(name)&&(!loss||!Applied.Contains(name)))continue;
            Queue<double> q;
            if(!windows.TryGetValue(name,out q))windows[name]=q=new Queue<double>();
            var row=rows.FirstOrDefault(x=>String.Equals(name,x.App,StringComparison.OrdinalIgnoreCase));
            q.Enqueue(row==null||row.StaleUp?0:row.Up);
            if(q.Count>4)q.Dequeue();
            // Volume alone is not congestion. Never start a policy process solely for a busy download.
            // Ignore stale upload history when the uploader has already gone idle.
            if(!loss||row==null||row.StaleUp||row.Up<=.2)continue;
            // An already validated dual-WAN signal can arrive during the first four seconds.
            // Require two recent large transfers or the established four-sample rule.
            double rate=0;
            if(q.Count>=2&&row.Up>=2){
                double prior=q.ElementAt(q.Count-2);
                if(prior>=2)rate=Math.Min(prior,row.Up);
            }
            if(q.Count>=3&&row.Up>=.30&&q.Skip(q.Count-3).All(v=>v>=.30))rate=Math.Max(rate,Math.Min(row.Up,q.Skip(q.Count-3).Average()));
            if(q.Count==4&&q.Count(v=>v>.2)>=2&&q.Average()>=.75)rate=Math.Max(rate,q.Average());
            if(rate>high){match=i;high=rate;demand[name]=high;}
        }
        if(match>=0){
            // Do not apply a game-wide congestion signal to a minor uploader.
            double total=0,lead=0;
            foreach(var item in rows){
                if(item.StaleUp||item.Up<=0)continue;
                total+=item.Up;
                if(String.Equals(item.App,Allowed[match],StringComparison.OrdinalIgnoreCase))lead+=item.Up;
            }
            if(lead<.48*total)return -1;
        }
        return match;
    }
    static string Options(string name){return " -PolicyStore ActiveStore -Name '"+name+"'";}
    public bool Apply(int i,bool loss=false){
        string app=Allowed[i];
        bool first=attempted.Add(app);
        if(!first&&(!loss||!Applied.Contains(app)))return false;
        if(!first&&tightened.Contains(app))return false;
        steady[app]=quiet[app]=0;
        if(first)policies[app]="FluxGame-"+Guid.NewGuid().ToString("N");
        string key=policies[app];
        double measured;long rate=first?(loss&&demand.TryGetValue(app,out measured)?MeasuredRate(measured):1000000):Math.Max(rates[app]<512000?160000:512000,rates[app]/2);
        if(!first){tightened.Add(app);if(rate>=rates[app])return false;}
        bool good=false;
        try{
            var options=Options(key);
            string cmd=first?"New-NetQosPolicy"+options+" -AppPathNameMatchCondition '"+app+".exe'":"Set-NetQosPolicy"+options+" -Confirm:$false";
            good=UploadLimit.Policy(cmd+" -ThrottleRateActionBitsPerSecond "+rate+" | Out-Null; $r=Get-NetQosPolicy"+options+"; if(!$r -or $r.ThrottleRateAction -ne "+rate+"){exit 1}");
        }catch{}
        if(good){if(first)Applied.Add(app);rates[app]=rate;windows.Remove(app);rest[app]=8;}
        else{Failed.Add(app);if(first)Remove(app,key);}
        return good;
    }
    bool Remove(string app,string key){
        try{
            string option=Options(key);
            string test="(Get-NetQosPolicy -PolicyStore ActiveStore | Where-Object Name -eq '"+key+"')";
            if(UploadLimit.Policy("if("+test+"){Remove-NetQosPolicy"+option+" -Confirm:$false}; if("+test+"){exit 2}")){
                policies.Remove(app);return true;
            }
        }catch{}
        return false;
    }
    public bool Reset(){
        foreach(var pair in policies.ToArray())if(!Remove(pair.Key,pair.Value))Remove(pair.Key,pair.Value);
        return policies.Count==0;
    }
}
}
