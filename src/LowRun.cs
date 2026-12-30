using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace Flux {
// Independent of the launch baseline: use completed foreground seconds.
// Slow episodes are not assumed to be ranked rounds or to prove CPU saturation.
sealed class LowRun {
    int next,previous=-2,length,strikes,cooldown;
    double reference,slowRate;
    bool precedingDip;
    public int Reviews,Dips;
    public bool RecentReview{get{return cooldown>0&&previous>=cooldown-60&&previous<=cooldown-43;}}
    readonly Queue<Second> segment=new Queue<Second>();
    public int Longest,Start,Checks;
    public double Mean;
    double sum;
    public bool Watching;
    public string Detail {get{return Longest<8?"":String.Format("持续低帧 · 第 {0} 秒起 {1} 秒 · 均值 {2:0.0} FPS · 段内复查 {3} 次",Start+1,Longest,Mean,Checks);}}
    public void SceneBoundary(int start){
        next=start;previous=-2;length=strikes=cooldown=0;precedingDip=Watching=false;
        segment.Clear();sum=0;
    }
    public int Read(List<Second> bins){
        int action=0;
        while(next+1<bins.Count){
            var s=bins[next++];
            bool valid=s.Total>=800000&&s.Total<=1200000&&s.Worst<250000&&s.Frames>0;
            if(!valid||s.Index!=previous+1){
                segment.Clear();length=strikes=0;sum=0;precedingDip=false;
            }
            previous=s.Index;
            if(!valid)continue;
            if(s.Rate<200){
                length++;sum+=s.Rate;
                if(length>Longest){Longest=length;Start=s.Index-length+1;Mean=sum/length;}
            }else{length=0;sum=0;}
            segment.Enqueue(s);
            if(segment.Count<8)continue;
            var group=segment.ToArray();segment.Clear();
            double fps=group.Sum(x=>x.Frames)*1e6/group.Sum(x=>x.Total);
            double spikes=group.Sum(x=>x.Severe);
            if(group.Any(x=>x.Thermal==1)||group.Count(x=>x.Gpu>=0&&x.Gpu<85&&x.Free>=1.5)<6){
                strikes=0;precedingDip=false;continue;
            }
            // A few seconds above 200 shouldn't hide repeated slow frames in fights.
            // Require pressure across both adjacent blocks, then remeasure real helper
            // load before any action. A frame-rate dip alone cannot change a process.
            bool dip=group.Count(x=>x.Rate>=100&&x.Rate<200)>=4&&group.Sum(x=>x.Slow)>=8&&
                group.Any(x=>x.Rate<180)&&(spikes>0||group.Sum(x=>x.Slow)>=16);
            // Also catch a short cluster of genuinely long frames on fast monitors.
            bool cluster=spikes>=3&&group.Count(x=>x.Severe>0)>=2&&group.Count(x=>x.Thermal==1)==0;
            bool repeated=(dip||cluster)&&precedingDip;
            precedingDip=dip||cluster;
            if(Watching){
                Checks++;
                bool worse=fps<reference*.86&&spikes>=slowRate+2;
                strikes=worse?strikes+1:0;
                if(strikes==3)Dips++;
            }else if((repeated||length>=16)&&s.Index>=cooldown&&(cluster||group.Sum(x=>x.Slow)>=8)){
                reference=fps;slowRate=spikes;cooldown=s.Index+60;
                action=1;Reviews++;
            }
        }
        return action;
    }
}
partial class Desktop {
    bool checkingClients;
    async void CheckLowClients(PlayLog log){
        if(checkingClients||manualResume||!Power.AC||!YieldGroup.InFront()||guard==null||!log.Authorized)return;
        guard.RequestYield();
        if(allowSync.IsChecked!=true)return;
        int scene=log.SceneId;
        checkingClients=true;
        try{
            var pending=await System.Threading.Tasks.Task.Run(()=>{
                var snapshot=new List<Tuple<ProcMember,long>>();
                foreach(string name in new[]{"OneDrive","PhoneExperienceHost","YourPhone"})
                    foreach(var p in Process.GetProcessesByName(name))using(p)try{
                        if(GamePause.Candidate(p))snapshot.Add(Tuple.Create(new ProcMember{Id=p.Id,Name=p.ProcessName,Boot=p.StartTime,CanPause=true},p.TotalProcessorTime.Ticks));
                    }catch{}
                var hot=new List<ProcMember>();
                if(snapshot.Count==0)return hot;
                var clock=Stopwatch.StartNew();
                System.Threading.Thread.Sleep(2200);
                foreach(var entry in snapshot)try{
                    var m=entry.Item1;
                    using(var p=Process.GetProcessById(m.Id))
                        if(p.StartTime==m.Boot&&GamePause.Candidate(p)&&
                            (p.TotalProcessorTime.Ticks-entry.Item2)/1e7>=.08*clock.Elapsed.TotalSeconds)hot.Add(m);
                }catch{}
                return hot;
            });
            if(log!=run||!log.Live||log.SceneId!=scene||finishing||manualResume||closing||trial!=null||!Power.AC||
                allowSync.IsChecked!=true||!YieldGroup.InFront()||!Sensors.Running(Sensors.Game))return;
            pending.RemoveAll(m=>pauses.Has(m.Id));
            if(pending.Count==0)return;
            int before=pauses.ActiveCount;
            pauses.Queue(pending);
            var receipt=pauses.Update(true);
            if(receipt!=null){PauseReceipt(receipt);log.Log(receipt);}
            if(pauses.ActiveCount>before){
                log.Low.Watching=true;log.Mark("background");
                AddReceipt("低帧期间检测到高占用同步客户端，开始段内复查。");receiptRevision++;
            }
        }catch(Exception ex){if(log==run)log.Log("同步负载核对未完成 "+ex.Message);}
        finally{checkingClients=false;}
    }
}
}
