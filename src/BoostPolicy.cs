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
    public bool HasSnapshot{get{return saved.Count>0;}}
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
            if(Power.WriteCpu(plan,i,aim))result.Add(label+" "+old+" → "+aim);
            else result.Add(label+"未写入或未验证");
        }
        if(saved.Count>0&&Power.Plan()==plan&&!Power.Switch(plan))result.Add("计划刷新未确认");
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
            if(n>=18&&tightened.Contains(name))return Array.IndexOf(Allowed,name);
            if(n>=30&&z>=15){release=true;return Array.IndexOf(Allowed,name);}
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
                if(ok){Applied.Remove(name);attempted.Remove(name);windows.Remove(name);}
            }else{
                var opt=Options(key);
                ok=UploadLimit.Policy("Set-NetQosPolicy"+opt+" -Confirm:$false -ThrottleRateActionBitsPerSecond 1000000 | Out-Null; $r=Get-NetQosPolicy"+opt+"; if(!$r -or $r.ThrottleRateAction -ne 1000000){exit 1}");
            }
        }catch{}
        if(ok){tightened.Remove(name);steady[name]=quiet[name]=0;}
        else Failed.Add(name);
        return ok;
    }
    public int Detect(List<Flow> rows,bool loss=false){
        int match=-1;double high=0;
        for(int i=0;i<Allowed.Length;i++){
            var name=Allowed[i];
            if(pinned.Contains(name)||name=="chrome"||name=="msedge"||tightened.Contains(name))continue;
            if(attempted.Contains(name)&&(!loss||!Applied.Contains(name)))continue;
            Queue<double> q;
            if(!windows.TryGetValue(name,out q))windows[name]=q=new Queue<double>();
            var row=rows.FirstOrDefault(x=>String.Equals(name,x.App,StringComparison.OrdinalIgnoreCase));
            q.Enqueue(row==null?0:row.Up);
            if(q.Count>4)q.Dequeue();
            // Volume alone is not congestion. Never start a policy process solely for a busy download.
            if(loss&&q.Count==4&&q.Count(v=>v>.2)>=2&&q.Average()>=.75&&q.Average()>high){
                match=i;high=q.Average();
            }
        }
        return match;
    }
    static string Options(string name){return " -PolicyStore ActiveStore -Name '"+name+"'";}
    public bool Apply(int i,bool loss=false){
        string app=Allowed[i];
        bool first=attempted.Add(app);
        if(!first&&(!loss||!Applied.Contains(app)))return false;
        if(loss&&!tightened.Add(app))return false;
        steady[app]=quiet[app]=0;
        if(first)policies[app]="FluxGame-"+Guid.NewGuid().ToString("N");
        string key=policies[app];
        string rate=loss?"512000":"1000000";
        bool good=false;
        try{
            var options=Options(key);
            string cmd=first?"New-NetQosPolicy"+options+" -AppPathNameMatchCondition '"+app+".exe'":"Set-NetQosPolicy"+options+" -Confirm:$false";
            good=UploadLimit.Policy(cmd+" -ThrottleRateActionBitsPerSecond "+rate+" | Out-Null; $r=Get-NetQosPolicy"+options+"; if(!$r -or $r.ThrottleRateAction -ne "+rate+"){exit 1}");
        }catch{}
        if(good){if(first)Applied.Add(app);}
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