using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Flux {
// A sample spans the interval BETWEEN two OS snapshots. No thread or process
// identifier survives in the report. One fully occupied logical CPU is 100%.
sealed class ThreadWindow {
    public long Start,End;
    public double Peak,Game,Faults;
    public double[] Other=new double[6];
    public double SyncReadMB,WallpaperUi,PeakSwitches;
    // Ephemeral matching only. Never export OS identifiers to reports.
    internal int HotId,WallPid;
    internal long HotBorn,WallBorn;
    internal double WallCpu;
    internal bool RepeatedHot,ReleaseWindow;
    public List<HelperSample> Helpers;
    internal static string Helper(string name){
        switch(name.ToLowerInvariant()){
#if QA
            case "fluxwindowfixture.exe":return "FluxWindowFixture";
#endif
            case "wallpaperui.exe":return "wallpaperui";
            case "webwallpaper32.exe":return "webwallpaper32";
            case "steamwebhelper.exe":return "steamwebhelper";
            case "epicwebhelper.exe":return "EpicWebHelper";
            case "radeonsoftware.exe":return "RadeonSoftware";
            case "nvidia app.exe":return "NVIDIA app";
        }
        return null;
    }
}
sealed class ThreadMeter {
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind,IntPtr buffer,int size,out int used);
    const int Header=256,ThreadSize=80;
    struct Mark {public long Born,Cpu,Read;public uint Switch;public bool Wall,Classified;public int Group;public string Helper;}
    sealed class State {
        public Dictionary<long,Mark> Threads=new Dictionary<long,Mark>(),Processes=new Dictionary<long,Mark>();
        public long Tick,Created,Pid,Cpu,HotBorn; public int HotId;public double Peak;
        public uint Faults;
        public void Clear(){Tick=Created=Pid=Cpu=HotBorn=0;Peak=HotId=0;Faults=0;Threads.Clear();Processes.Clear();}
    }
    State last=new State(),next=new State();
    byte[] buffer;
    int fails;
    long idleAt;
    internal int Allocations;
    internal bool Contains(int id,long created){
        Mark entry;return id>0&&created>0&&last.Threads.TryGetValue(id,out entry)&&entry.Born==created;
    }
    static int Category(string name){
        switch(name.ToLowerInvariant()){
            case "onedrive.exe":case "onedrive.sync.service.exe":case "phoneexperiencehost.exe":case "yourphone.exe":return 0;
            case "radeonsoftware.exe":case "nvidia app.exe":case "steam.exe":case "steamwebhelper.exe":case "epicwebhelper.exe":case "epicgameslauncher.exe":return 1;
            case "chrome.exe":case "msedge.exe":case "firefox.exe":case "brave.exe":return 2;
            case "chatgpt.exe":case "discord.exe":case "teams.exe":case "ms-teams.exe":case "wechat.exe":case "weixin.exe":return 3;
            case "wallpaper32.exe":case "wallpaper64.exe":case "webwallpaper32.exe":case "wallpaperui.exe":return 4;
            case "flux.exe":case "presentmon-2.6.1-x64.exe":case "presentmon.exe":case "presentmon-x64.exe":return 5;
        }
        return -1;
    }
    long Q(int at){return BitConverter.ToInt64(buffer,at);}
    int I(int at){return BitConverter.ToInt32(buffer,at);}
    public ThreadWindow Read(int pid){
        if(pid<=0||IntPtr.Size!=8){
            if(buffer!=null){
                long now=Stopwatch.GetTimestamp();
                if(idleAt==0){last.Clear();next.Clear();idleAt=now;}
                // Never carry observations between rounds. Retain only the scratch
                // allocation through short pauses to avoid a large-object GC cycle.
                if(now-idleAt>=12L*Stopwatch.Frequency||buffer.Length>4*1024*1024)buffer=null;
            }
            fails=0;return null;
        }
        idleAt=0;
        if(fails>=3)return null;
        try{
            if(buffer==null){buffer=new byte[2*1024*1024];Allocations++;}
            for(int i=0;i<3;i++){
                int used;
                var pin=GCHandle.Alloc(buffer,GCHandleType.Pinned);
                try{
                    var addr=pin.AddrOfPinnedObject();
                    int status=NtQuerySystemInformation(5,addr,buffer.Length,out used);
                    if(status==0&&used>=Header&&used<=buffer.Length){
                        var result=Decode(pid,addr.ToInt64(),used);
                        if(next.Pid==pid){
                            var swap=next;next=last;last=swap;fails=0;
                            return result;
                        }
                        break;
                    }
                    if(status!=unchecked((int)0xc0000004)||used<0||used>15*1024*1024)break;
                }finally{pin.Free();}
                Allocations++;buffer=new byte[Math.Min(16*1024*1024,Math.Max(used+262144,buffer.Length*2))];
            }
        }catch(Exception){}
        fails++;last.Clear();return null;
    }
    ThreadWindow Decode(int pid,long addr,int used){
        next.Clear();
        long stamp=next.Tick=Stopwatch.GetTimestamp();
        double seconds=(double)(stamp-last.Tick)/Stopwatch.Frequency;
        bool paired=last.Pid==pid&&seconds>=.5&&seconds<=2.25;
        double scale=paired?1e-5/seconds:0;
        var value=new ThreadWindow{Start=last.Tick,End=stamp};
        int matched=0;
        // Native x64 SystemProcessInformation. Reject incompatible layouts
        // instead of guessing from system-wide usage or a partial snapshot.
        for(int at=0;;){
            if(at<0||at>used-Header)throw new FormatException();
            int jump=I(at),size=jump==0?used-at:jump,count=I(at+4);
            if(size<Header||size>used-at||count<0||count>(size-Header)/ThreadSize)throw new FormatException();
            long id=Q(at+80);
            var proc=new Mark{Born=Q(at+32),Cpu=Q(at+40)+Q(at+48),Read=Q(at+232)};
            Mark prev=new Mark();
            if(id==pid){
                next.Created=proc.Born;next.Pid=id;next.Cpu=proc.Cpu;
                next.Faults=BitConverter.ToUInt32(buffer,at+16);
                for(int k=0;k<count;k++){
                    int pos=at+Header+k*ThreadSize;
                    if(Q(pos+40)!=pid)throw new FormatException();
                    long tid=Q(pos+48);
                    var thread=new Mark{Born=Q(pos+16),Cpu=Q(pos)+Q(pos+8),Switch=BitConverter.ToUInt32(buffer,pos+64)};
                    next.Threads[tid]=thread;
                    if(paired&&last.Threads.TryGetValue(tid,out prev)&&prev.Born==thread.Born&&thread.Cpu>=prev.Cpu){
                        double load=(thread.Cpu-prev.Cpu)*scale;
                        if(load>value.Peak){
                            value.Peak=next.Peak=load;
                            value.HotId=next.HotId=(int)tid;value.HotBorn=next.HotBorn=thread.Born;
                            value.PeakSwitches=thread.Switch>=prev.Switch?(thread.Switch-prev.Switch)/seconds:-1;
                        }
                        matched++;
                    }
                }
            }else if(id>4){
                bool known=paired&&last.Processes.TryGetValue(id,out prev)&&prev.Born==proc.Born;
                if(known&&prev.Classified){proc.Classified=true;proc.Group=prev.Group;proc.Helper=prev.Helper;proc.Wall=prev.Wall;}
                next.Processes[id]=proc;
                if(known&&(proc.Cpu>prev.Cpu||proc.Read-prev.Read>1048576)){
                    if(prev.Classified){
                        proc.Classified=true;proc.Group=prev.Group;proc.Helper=prev.Helper;proc.Wall=prev.Wall;
                    }else{
                        int len=BitConverter.ToUInt16(buffer,at+56);
                        long pos=Q(at+64)-addr;
                        if(len>0&&len<=256&&len%2==0&&pos>=at&&pos<=at+size-len){
                            string name=System.Text.Encoding.Unicode.GetString(buffer,(int)pos,len);
                            proc.Classified=true;proc.Group=Category(name);proc.Helper=ThreadWindow.Helper(name);
                            proc.Wall=name.Equals("wallpaper64.exe",StringComparison.OrdinalIgnoreCase)||name.Equals("wallpaper32.exe",StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    if(proc.Classified){
                        next.Processes[id]=proc;
                        int group=proc.Group;
                        if(proc.Helper!=null&&proc.Cpu>=prev.Cpu){
                            double cpu=(proc.Cpu-prev.Cpu)*scale;
                            double read=proc.Read>=prev.Read&&prev.Read>=0?(proc.Read-prev.Read)/(1048576.0*seconds):0;
                            if(cpu>=5||read>=16){
                                if(value.Helpers==null)value.Helpers=new List<HelperSample>();
                                value.Helpers.Add(new HelperSample{Pid=(int)id,Name=proc.Helper,Created=proc.Born,Cpu=cpu,Read=read});
                            }
                        }
                        if(group>=0&&proc.Cpu>=prev.Cpu){
                            value.Other[group]+=(proc.Cpu-prev.Cpu)*scale;
                            if(group==4&&proc.Helper!=null)value.WallpaperUi+=(proc.Cpu-prev.Cpu)*scale;
                            if(proc.Wall&&(proc.Cpu-prev.Cpu)*scale>value.WallCpu){
                                value.WallCpu=(proc.Cpu-prev.Cpu)*scale;value.WallPid=(int)id;value.WallBorn=proc.Born;
                            }
                        }
                        // Read transfer bytes describe IO traffic, not measured DRAM bandwidth.
                        if(group==0&&proc.Read>prev.Read&&prev.Read>=0)value.SyncReadMB+=(proc.Read-prev.Read)/(1048576.0*seconds);
                    }
                }
            }
            if(jump==0)break;
            at+=jump;
        }
        if(!paired||matched==0||next.Created!=last.Created||next.Cpu<last.Cpu||next.Faults<last.Faults||value.Peak>120)return null;
        value.RepeatedHot=value.HotId>0&&value.HotId==last.HotId&&value.HotBorn>0&&value.HotBorn==last.HotBorn&&last.Peak>=82&&value.Peak>=82;
        value.Peak=Math.Min(100,value.Peak);
        value.Game=(next.Cpu-last.Cpu)*scale;
        value.Faults=(next.Faults-last.Faults)/seconds;
        return value;
    }
    static string Detail(List<ThreadWindow> list,string range,bool en){
        if(list.Count<8)return "";
        var peak=new Summary(list.Select(x=>x.Peak));
        var fault=new Summary(list.Select(x=>x.Faults));
        int top=Enumerable.Range(0,6).OrderByDescending(i=>list.Average(x=>x.Other[i])).First();
        var labels=en?new[]{"Sync / Phone","Launchers / graphics apps","Browsers","Chat","Wallpaper","Flux / PresentMon"}:
            new[]{"同步与手机连接","启动器和显卡应用","浏览器","沟通应用","动态壁纸","Flux 与 PresentMon"};
        double cpu=list.Average(x=>x.Other[top]);
        string extra=cpu<1?"":String.Format(en?" · Top tracked group {0} {1:0.0}% avg":" · 已识别后台最高组 {0} 平均 {1:0.0}%",labels[top],cpu);
        return String.Format(en?"{0} FPS · {1} samples · busiest game thread P95 {2:0}% (≥90% in {3:0}%) · game CPU {4:0.0} cores avg · hard faults P95 {5:0.0}/s":
            "{0} FPS · {1} 个样本 · 游戏最忙线程 P95 {2:0}%（≥90% 占 {3:0}%） · 游戏平均占 {4:0.0} 个逻辑核 · 硬缺页 P95 {5:0.0} 次/秒",
            range,list.Count,peak.P95,100.0*list.Count(x=>x.Peak>=90)/list.Count,list.Average(x=>x.Game)/100,fault.P95)+extra;
    }
    public static string Describe(PlayLog log,bool en){
        if(log.Trace.Origin<=0||log.Trace.Bins.Count<8)return "";
        var segments=new Dictionary<int,Second>();
        foreach(var s in log.Trace.Bins)
            if(s.Total>=800000&&s.Total<=1200000&&s.Worst<250000&&s.Frames>0)segments[s.Index]=s;
        var groups=new[]{new List<ThreadWindow>(),new List<ThreadWindow>(),new List<ThreadWindow>()};
        long hz=Stopwatch.Frequency,origin=log.Trace.Origin;
        var seen=new HashSet<int>();
        foreach(var item in log.During){
            var work=item.Work;
            if(work==null||work.End<=work.Start||item.Scene!=null&&(!item.Scene.Ready||item.Scene.Practice))continue;
            long mid=work.Start+(work.End-work.Start)/2-origin;
            if(mid<0)continue;
            int index=(int)(mid/hz);
            long start=origin+index*hz;
            long overlap=Math.Min(work.End,start+hz)-Math.Max(work.Start,start);
            Second s;
            if(!segments.TryGetValue(index,out s)||overlap<.5*hz||overlap<.5*(work.End-work.Start)||!seen.Add(index))continue;
            groups[s.Rate<100?0:s.Rate<200?1:2].Add(work);
        }
        var ranges=new[]{"<100","100–<200","≥200"};
        var lines=groups.Select((v,i)=>Detail(v,ranges[i],en)).Where(x=>x!="").ToList();
        if(lines.Count==0)return en?"Insufficient aligned game thread samples.":"游戏线程与前台帧率的有效配对样本不足。";
        lines.Add(en?"100% = one logical CPU. The busiest thread is not necessarily the main thread. Hard faults include file loads.":"100% 为一个逻辑核。最忙线程未必是主线程，硬缺页也包含读取游戏文件。");
        return String.Join("\n",lines);
    }
}
}
