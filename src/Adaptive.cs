using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;

namespace Flux {
// One controller per run. Only foreground PresentMon batches, never a previous match.
sealed class Adaptive {
    internal sealed class Window {
        public double Fps,Low,Tail,Severe,Hot,Gpu,Free;
        public string Link,Adapter,Kind;
        public bool Similar(Window w){
            return Link==w.Link&&Adapter==w.Adapter&&Hot>=0&&Gpu>=0&&Free>=0&&
                Math.Abs(Hot-w.Hot)<=14&&Math.Abs(Gpu-w.Gpu)<=16&&Math.Abs(Free-w.Free)<=1.5;
        }
        public string Stats(){
            return String.Format("{0:0.0} FPS · 1% {1:0.0} · 0.1% {2} · >16.7ms {3:0.0}/s",Fps,Low,Tail<0?"—":Tail.ToString("0.0"),Severe);
        }
    }
    public string State="前台采样中，等待两个连续可比窗口",Reason="",Kind="",Report="";
    public bool Armed,Decided,Changed;
    public int Windows,Compared;
    Window previous,baseline;
    int idleChecks;
    readonly List<int> frames=new List<int>(5000);
    readonly List<Sample> values=new List<Sample>();
    long last,period,seen;
    string adapter="";
    int bad,heat,grace;
    public bool Trip(string why){
        if(Reason!="")return false;
        Reason=why;State="触发自动恢复 · "+why;return true;
    }
    void Reset(bool gap){
        frames.Clear();values.Clear();period=0;adapter="";
        if(gap){bad=0;previous=null;last=0;}
    }
    static double Tail(List<int> a,int d){
        if(a.Count<d)return -1;
        int n=(a.Count+d-1)/d;long sum=0;
        for(int i=0;i<n;i++)sum+=a[a.Count-1-i];
        return 1e6*n/sum;
    }
    public bool Push(int[] us,long tick,Sample s,bool ac,List<Sample> history=null){
        if(Reason!=""||us.Length==0||tick<=last)return false;
        long delta=0;
        foreach(int v in us){
            if(v<=0||v>=250000){Reset(true);return false;}
            delta+=v;
        }
        long hz=Stopwatch.Frequency;
        if(last!=0&&Math.Abs((tick-last)*1e6/hz-delta)>450000)Reset(true);
        if(s==null||!s.Game||Math.Abs(s.Tick-tick)>2*hz||!ac){
            Reset(true);
            if(!ac)State="电池供电，保留原策略";
            return false;
        }
        // PresentMon can deliver multiple seconds together. Count distinct aligned sensor samples.
        if(history!=null&&delta>1100000){
            long start=tick-(long)(delta*(hz/1e6));
            int i=history.Count;
            while(i>0&&history[i-1].Tick>=start)i--;
            for(;i<history.Count;i++){
                var h=history[i];
                if(h.Tick<=seen||h.Tick>=s.Tick||!h.Game||h.Link!=s.Link)continue;
                if(values.Count>0&&h.Link!=values[0].Link){Reset(true);return false;}
                if(h.Adapter3D!=""){
                    if(adapter!=""&&h.Adapter3D!=adapter){Reset(true);return false;}
                    adapter=h.Adapter3D;
                }
                seen=h.Tick;values.Add(h);
            }
        }
        if(values.Count>0&&(s.Link!=values[0].Link||adapter!=""&&s.Adapter3D!=""&&s.Adapter3D!=adapter))Reset(true);
        if(s.Adapter3D!="")adapter=s.Adapter3D;
        if(s.Tick!=seen){seen=s.Tick;values.Add(s);}
        last=tick;period+=delta;frames.AddRange(us);
        if(period<8000000&&frames.Count<24000)return false;
        if(values.Count<5||period<8000000||frames.Count<100||period>12000000){
            Reset(true);return false;
        }
        frames.Sort();
        double hot=Median(values.Select(v=>v.Hot)),gpu=Median(values.Select(v=>v.GameGpu)),free=Median(values.Select(v=>v.Free));
        var w=new Window{Link=s.Link,Adapter=adapter,Hot=hot,Gpu=gpu,Free=free,
            Fps=frames.Count*1e6/period,Low=Tail(frames,100),Tail=Tail(frames,1000),
            Severe=frames.Count(v=>v>16667)*1e6/period};
        bool loaded=w.Severe>=.2||w.Low<w.Fps*.66;
        double gameThread=Median(values.Where(v=>v.Work!=null).Select(v=>v.Work.Peak));
        // A single busy logical CPU may belong to an unrelated program. When we
        // have game-thread counters, use them rather than system peaks alone.
        bool cpuPressure=gameThread>=0?gameThread>=88||(loaded&&gameThread>=80):
            hot>=88||(loaded&&values.Count(v=>v.Hot>=85)>=values.Count*.375);
        w.Kind=values.Any(v=>v.Thermal==1)?"温度限频":
            free>=0&&free<Math.Max(1.5,Math.Min(3,s.Total*.1))?"内存紧张":
            hot<0||gpu<0||free<0?"传感器样本不足":
            gpu>=92?"游戏 GPU 高负载":
            gpu<85&&cpuPressure?"CPU 竞争风险":
            w.Severe>=.2?"连续慢帧":loaded?"慢帧，瓶颈未明确":"负载平稳";
        Reset(false);
        return Evaluate(w);
    }
    double Median(IEnumerable<double> input){
        var a=input.Where(x=>x>=0).OrderBy(x=>x).ToArray();
        return a.Length*2<=values.Count?-1:a[a.Length/2];
    }
    internal bool Evaluate(Window w){
        Windows++;
        Report=w.Kind+" · "+w.Stats()+String.Format(" · CPU {0:0}% / GPU {1:0}% / RAM {2:0.0} GB",w.Hot,w.Gpu,w.Free);
        if(Changed&&baseline!=null)Armed=true;
        if(!Armed){
            State=w.Kind+" · 观察中";
            bool pair=previous!=null&&w.Kind==previous.Kind&&w.Similar(previous)&&
                Math.Abs(w.Fps/previous.Fps-1)<=.16&&Math.Abs(w.Low/previous.Low-1)<=.35;
            var a=previous;previous=w;
            if(!pair)return false;
            Decided=true;Kind=w.Kind;
            if(Kind!="CPU 竞争风险"&&Kind!="游戏 GPU 高负载"&&Kind!="内存紧张"&&Kind!="连续慢帧"){
                State=Kind+" · 保留现状";return false;
            }
            // Conservative reference reduces false positives from an unusually fast segment.
            baseline=new Window{Fps=Math.Min(a.Fps,w.Fps),Low=Math.Min(a.Low,w.Low),Tail=Math.Min(a.Tail,w.Tail),
                Severe=Math.Max(a.Severe,w.Severe),Link=w.Link,Adapter=w.Adapter,Hot=w.Hot,Gpu=w.Gpu,Free=w.Free};
            Armed=true;grace=1;State=Kind+" · 已进入验证期";
            Report+="\n回滚参考 · "+baseline.Stats();return true;
        }
        if(!Changed){
            bad=0;State=Kind+" · 暂无已确认的性能调整";
            // A later, distinct load may now justify action. Do not keep an idle reference forever.
            if(w.Kind!=Kind&&w.Kind=="CPU 竞争风险"&&++idleChecks>=2){
                Armed=false;previous=w;idleChecks=0;
            }else if(w.Kind!="CPU 竞争风险")idleChecks=0;
            return false;
        }
        if(grace>0){grace--;return false;}
        if(!w.Similar(baseline)||w.Kind=="温度限频"){
            bad=0;State="负载或出口变化，暂不比较";return false;
        }
        Compared++;
        bool severe=w.Severe>=baseline.Severe+.3&&w.Severe>=baseline.Severe*1.5;
        bool worse=w.Fps<baseline.Fps*.88||w.Low<baseline.Low*.80||
            (severe&&w.Tail>0&&baseline.Tail>0&&w.Tail<baseline.Tail*.7);
        bad=worse?bad+1:0;
        State=worse?"性能下滑 · "+bad+"/3":"持续监测 · 未触发回滚";
        if(bad>=3)return Trip("连续三个可比窗口退化 · "+baseline.Stats()+" → "+w.Stats());
        return false;
    }

    readonly Queue<double> rtt=new Queue<double>();
    string link="";
    int worseLink,missing;
    long lastPoll;
    public bool Policy;
    public bool Observe(Sample s,bool ac,bool quiet){
        if(Reason!="")return false;
        if(Changed&&baseline!=null)Armed=true;
        if(lastPoll!=0&&(s.Tick-lastPoll>Stopwatch.Frequency*4||s.Tick<=lastPoll)){
            worseLink=missing=heat=0;rtt.Clear();
        }
        lastPoll=s.Tick;
        if(Changed){
            if(!ac)return Trip("已切换电池供电");
            heat=s.Thermal==1?heat+1:0;
            if(heat>=3)return Trip("连续收到温度限频信号");
        }
        if(quiet)return false;
        if(link!=s.Link){
            if(Policy&&link!=""&&s.Id!=""&&!link.StartsWith("|"))return Trip("限速期间网络出口改变");
            link=s.Link;rtt.Clear();worseLink=0;
        }
        bool lost=s.Id==""||(s.Target!=""&&s.Net<0&&s.Alt==-1);
        missing=lost?missing+1:0;
        if(Policy&&missing>=3)return Trip("上传保护期间出口或双节点连续不可用");
        if(s.Net<0||s.Alt<0||s.Target==""){worseLink=0;return false;}
        double floor=Math.Min(s.Net,s.Alt);
        if(!Policy){
            worseLink=0;rtt.Enqueue(floor);if(rtt.Count>16)rtt.Dequeue();
        }else if(rtt.Count>=6){
            double normal=rtt.OrderBy(v=>v).ElementAt(rtt.Count/2);
            worseLink=floor>normal+Math.Max(25,normal*.65)?worseLink+1:0;
            if(worseLink>=6)return Trip("上传保护期间双节点延迟持续偏高");
        }
        return false;
    }
    // Associate adapter events with nearby slow frames. This is not game packet loss.
    public static string Correlate(List<Sample> samples,Trace trace){
        int events=0,near=0,covered=0;string first="";
        int j=0;
        for(int i=1;i<samples.Count;i++){
            var s=samples[i];var prev=samples[i-1];
            if(s.Link==prev.Link&&s.Errors<=0&&!(s.Target!=""&&s.Net<0&&s.Alt==-1))continue;
            if(first=="")first=s.Time.ToString("HH:mm:ss");
            events++;
            int t=(int)Math.Floor((s.Tick-trace.Origin)/(double)Stopwatch.Frequency);
            while(j<trace.Bins.Count&&trace.Bins[j].Index<t-1)j++;
            bool match=false;
            for(int k=j;k<trace.Bins.Count&&trace.Bins[k].Index<=t+1;k++){
                match=true;if(trace.Bins[k].Severe>0){near++;break;}
            }
            if(match)covered++;
        }
        return "出口变化、网卡错误/丢弃或双节点异常 "+events+" 个样本"+(first==""?"":"，首次 "+first)+"。前后 1 秒有帧记录 "+covered+" 次，其中 "+near+" 次出现超过 16.67 ms 的帧。时间重合不代表因果或游戏丢包。";
    }
}
}
