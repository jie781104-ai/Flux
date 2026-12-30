using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Linq;
namespace Flux {
static class Ranked {
    static void Require(bool ok,string why){if(!ok)throw new Exception(why);Console.WriteLine("PASS "+why);}
    static void Helper(){
        var relief=new MatchRelief();int n;
        var source=new ThreadMeter();
        using(var me=Process.GetCurrentProcess())
        using(var p=Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FluxWindowFixture.exe")){CreateNoWindow=true,UseShellExecute=false})){
            try{
                Thread.Sleep(200);p.PriorityClass=ProcessPriorityClass.Normal;
                source.Read(me.Id);
                Thread.Sleep(710);var w=source.Read(me.Id);
                Require(w!=null&&w.Helpers!=null&&w.Helpers.Any(x=>x.Pid==p.Id&&x.Created==p.StartTime.ToFileTimeUtc()),"PID and creation from real CPU snapshot");
                relief.Step(w,1,true,true,false,out n);p.Refresh();
                Require(n==0&&p.PriorityClass==ProcessPriorityClass.Normal,"no action on one hot sample");
                Thread.Sleep(710);w=source.Read(me.Id);
                Console.WriteLine(relief.Step(w,1,true,true,false,out n));p.Refresh();
                Require(n==1&&p.PriorityClass==ProcessPriorityClass.BelowNormal,"priority yielded on second sample");
                relief.Step(null,-1,false,false,false,out n);p.Refresh();
                Require(relief.Count==0&&p.PriorityClass==ProcessPriorityClass.Normal,"foreground exit restores original");
                var x1=w.Helpers.Single(x=>x.Pid==p.Id);x1.Cpu=0;x1.Read=25;
                long hz=Stopwatch.Frequency;
                Action<int,bool> advance=(map,pressure)=>{w.Start=w.End;w.End+=hz;relief.Step(w,map,true,true,pressure,out n);};
                advance(3,false);advance(3,false);
                Require(relief.Count==0,"I/O alone cannot trigger");
                x1.Created+=10;advance(3,true);advance(3,true);Require(relief.Count==0,"reject reused PID");
                x1.Created-=10;advance(4,true);Require(relief.Count==0,"scene boundary isolates pressure");
                advance(4,true);p.Refresh();Require(relief.Count==1&&p.PriorityClass==ProcessPriorityClass.BelowNormal,"memory pressure with sustained reads");
                p.PriorityClass=ProcessPriorityClass.AboveNormal;
                relief.Step(null,-1,false,false,false,out n);p.Refresh();Require(p.PriorityClass==ProcessPriorityClass.AboveNormal,"preserve external priority change");
                p.PriorityClass=ProcessPriorityClass.Normal;
                string msg=Capture.YieldSampler(p);p.Refresh();
                Require(msg.Contains("低于正常")&&p.PriorityClass==ProcessPriorityClass.BelowNormal,"own capture process yields CPU");
            }finally{relief.Step(null,-1,false,false,false,out n);p.WaitForExit(5500);}
        }
    }
    sealed class SplitRead:StringReader {
        int size;
        public SplitRead(string a,int n):base(a){size=n;}
        public override int Read(char[] buf,int at,int count){return base.Read(buf,at,Math.Min(size,count));}
    }
    static void Pipe(){
        string h="Application,ProcessID,SwapChainAddress,PresentMode,Dropped,QPCTime,MsBetweenPresents";
        string s=h+"\r\nAres,543,foo,Unknown,0,100,7.321\r\n"+new string('V',12400)+",543,d,Flip,1,110,4.12345\nbad\n"+h+"\ngame,23,d,Flip,0,300,1.235e1";
        foreach(int len in new[]{1,2,7,256,8192}){
            var cap=new Capture();
            cap.ReadFrames(new SplitRead(s,len));
            var rows=(List<Frame>)typeof(Capture).GetField("frames",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(cap);
            Require(rows.Count==3&&rows[0].Dropped==-1&&rows[1].Chain=="543|d"&&rows[1].Dropped==1&&rows[1].Ms==4.12345&&rows[2].Ms==12.35&&rows[2].Dropped==0,"split records, size "+len);
        }
    }
    static int Main(){
        var log=new PlayLog{Live=true,Practice=true,SceneId=3,CpuChecked="CPU 性能偏好原为 0",UploadEnabled=true,MeterReady=true};
        log.Mark("background");log.Practice=false;log.SceneId++;
        log.CarriedPauses[4]=1;
        var a=log.Audit(false);
        Require(a.Contains("最多 1 个进程")&&!log.Audit(false,5).Contains("最多 1 个进程"),"carried protection without double counting");
        Require(a.Contains("会话确认调整 1")&&a.Contains("训练场 1")&&a.Contains("实战确认调整 0")&&a.Contains("偏好原为 0")&&a.Contains("保留带宽"),"session vs non-practice changes and no-ops");
        Require(!log.Audit(false,4).Contains("会话确认"),"separate map scope");
        Pipe();Helper();return 0;
    }
}
}
