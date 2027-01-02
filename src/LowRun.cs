using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace Flux {
// Independent of the launch baseline: use completed foreground seconds.
// Slow episodes are not assumed to be ranked rounds or to prove CPU saturation.
sealed class LowRun {
    int next,previous=-2,length,strikes,cooldown;
    public int Target=180; // set once from a verified display mode or the user's own target
    public void Configure(int preferred,int screen){
        Target=preferred>=60&&preferred<=600?preferred:screen>=50&&screen<=600?screen:144;
    }
    public int Blocks;
    double reference,slowRate;
    bool precedingDip;
    public int Reviews,Dips;
    public bool RecentReview{get{return cooldown>0&&previous>=cooldown-60&&previous<=cooldown-43;}}
    readonly Queue<Second> segment=new Queue<Second>();
    public int Longest,Start,Checks;
    public double Mean;
    double sum;
    public bool Watching;
    public string Detail {get{return Longest<8?"":String.Format("低于目标 {4} FPS 并伴随慢帧 · 第 {0} 秒起 {1} 秒 · 均值 {2:0.0} FPS · 共评估 {5} 个完整窗口 · 请求复核 {6} 次 · 介入后对照 {3} 个窗口",Start+1,Longest,Mean,Checks,Target,Blocks,Reviews);}}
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
            if(s.Rate<Target*.98&&(s.Severe>0||s.Slow>=2)){
                length++;sum+=s.Rate;
                if(length>Longest){Longest=length;Start=s.Index-length+1;Mean=sum/length;}
            }else{length=0;sum=0;}
            segment.Enqueue(s);
            if(segment.Count<8)continue;
            var group=segment.ToArray();segment.Clear();Blocks++;
            double fps=group.Sum(x=>x.Frames)*1e6/group.Sum(x=>x.Total);
            double spikes=group.Sum(x=>x.Severe);
            if(group.Any(x=>x.Thermal==1)||group.Count(x=>x.Gpu>=0&&x.Gpu<85&&x.Free>=1.5)<6){
                strikes=0;precedingDip=false;continue;
            }
            // A few seconds above the target shouldn't hide repeated slow frames in fights.
            // Require pressure across both adjacent blocks, then remeasure real helper
            // load before any action. A frame-rate dip alone cannot change a process.
            bool dip=group.Count(x=>x.Rate>=45&&x.Rate<Target*.98)>=4&&group.Sum(x=>x.Slow)>=8&&
                group.Any(x=>x.Rate<Target*.94)&&(spikes>0||group.Sum(x=>x.Slow)>=16);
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
    async void CheckLowClients(PlayLog log,bool memory=false){
        if(checkingClients||manualResume||ReadOnlyMode||log.Warn||!Power.AC||!YieldGroup.InFront()||guard==null||!log.Authorized)return;
        var recent=log.During.Count==0?null:log.During[log.During.Count-1].Work;
        if(recent==null)guard.RequestYield();
        // Do not enumerate the entire desktop after a low-FPS window with no sync activity.
        if(recent!=null&&recent.Other[0]<8&&(!memory||recent.SyncReadMB<12))return;
        if(allowSync.IsChecked!=true)return;
        int scene=log.SceneId;
        checkingClients=true;log.SyncChecks++;
        int candidates=0;double cpuPeak=0,readPeak=0;
        Action<string> result=msg=>{if(log!=run||finishing||closing)return;
            log.SyncResult="同步复核 · "+msg;log.Log(log.SyncResult);AddReceipt(log.SyncResult);};
        try{
            var pending=await System.Threading.Tasks.Task.Run(async ()=>{
                var snapshot=new List<Tuple<ProcMember,long,ulong>>();
                // One process snapshot for all three eligible client names.
                foreach(var p in Process.GetProcesses())using(p)try{
                        string client=p.ProcessName;
                        if(!client.Equals("OneDrive",StringComparison.OrdinalIgnoreCase)&&
                            !client.Equals("PhoneExperienceHost",StringComparison.OrdinalIgnoreCase)&&
                            !client.Equals("YourPhone",StringComparison.OrdinalIgnoreCase))continue;
                        if(GamePause.Candidate(p))snapshot.Add(Tuple.Create(new ProcMember{Id=p.Id,Name=p.ProcessName,Boot=p.StartTime,CanPause=true},p.TotalProcessorTime.Ticks,FightGate.ReadBytes(p)));
                    }catch{}
                var hot=new List<ProcMember>();
                candidates=snapshot.Count;
                if(snapshot.Count==0)return hot;
                var clock=Stopwatch.StartNew();
                await System.Threading.Tasks.Task.Delay(1650).ConfigureAwait(false);
                foreach(var entry in snapshot)try{
                    var m=entry.Item1;
                    using(var p=Process.GetProcessById(m.Id))
                        if(p.StartTime==m.Boot&&GamePause.Candidate(p)){
                            double seconds=clock.Elapsed.TotalSeconds,busy=(p.TotalProcessorTime.Ticks-entry.Item2)/1e7;
                            ulong end=FightGate.ReadBytes(p);
                            cpuPeak=Math.Max(cpuPeak,busy*100/seconds);
                            if(end>=entry.Item3&&entry.Item3>0)readPeak=Math.Max(readPeak,(end-entry.Item3)/1048576.0/seconds);
                            if(FightGate.Confirm(busy,seconds,entry.Item3,end,memory))hot.Add(m);
                        }
                }catch{}
                return hot;
            });
            if(log!=run||!log.Live||log.SceneId!=scene||finishing||manualResume||closing||trial!=null||!Power.AC||
                allowSync.IsChecked!=true||!YieldGroup.InFront()||!Sensors.Running(Sensors.Game)){
                    result("前台或场景变化，未暂停。");return;
            }
            if(pending.Count==0){
                result(candidates==0?"未找到获准且隐藏的同步进程。":String.Format("未确认持续争用，保留运行。峰值为单核 {0:0.0}%、读取 {1:0.0} MiB/s。",cpuPeak,readPeak));return;
            }
            pending.RemoveAll(m=>pauses.Has(m.Id));
            if(pending.Count==0){result("目标已暂停或已预约。");return;}
            int before=pauses.ActiveCount;
            pauses.Queue(pending);
            var receipt=pauses.Update(true);
            if(receipt!=null){PauseReceipt(receipt);result(receipt);}
            if(pauses.ActiveCount>before){
                log.Low.Watching=true;log.Mark("background");
                AddReceipt("高负载同步客户端已临时暂停，退出时恢复。");receiptRevision++;
            }
        }catch(Exception ex){if(log==run)log.Log("同步负载核对未完成 "+ex.Message);}
        finally{checkingClients=false;}
    }
}
}
