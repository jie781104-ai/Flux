using System;
using System.Diagnostics;
using System.Linq;
using System.Globalization;
namespace Flux {
class Probe15 {
    static void Need(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Main(){
        long h=Stopwatch.Frequency;
        var p=new ReadyPairs();
        for(int i=0;i<100;i++){
            long at=h*(i+1);
            p.Feed(at,i%2==0?50:1);
            p.Feed(at+h/1000,36);
            p.Feed(at+3*h/1000,0);
        }
        Need(p.Count==100&&p.Sum==100*(h/1000)&&p.Max==h/1000&&p.Format(100).Contains("1.000"),"ready pairs");
        p.Feed(h,50);Need(p.Format(1).Contains("不足"),"misorder rejected");
        Console.WriteLine("PASS wake, preempt, on CPU and out of order");
        const string header="Application,ProcessID,SwapChainAddress,msBetweenPresents,msGPUActive,QPCTime";
        for(int mode=0;mode<12;mode++){
            var gpu=new GpuSlice(12,h,20*h);
            gpu.Add(mode==1?header.Replace("msGPUActive","GPUBusy"):header);
            for(int i=0;i<200;i++){
                string row="game,12,X,10.25,2.75,"+(h+i*h/100);
                if(mode==2)row=row.Replace("game,12","game,11");
                if(mode==3)row=row.Replace("2.75","NA");
                if(mode==4)row=row.Replace("2.75","0");
                if(mode==8&&i<51||mode==11&&i<50)row=row.Replace("2.75","NA");
                    if(mode==9)row="game,12,X,10.25,2.75,"+(h+i*h/500);
                    if(mode==10)gpu.Add(row.Replace(",X,",",Y,").Replace("2.75","NA"));
                    if(mode==5)row=row.Replace("2.75","NaN");
                gpu.Add(row);
                if(mode==6)gpu.Add(row.Replace(",X,",",Y,"));
                if(mode==7)gpu.Add(row);
            }
            string result=gpu.Summary();
            Need((result.Contains("200")&&result.Contains("2.75"))==(mode==0||mode==11),"GPU "+mode+" "+result);
        }
        Console.WriteLine("PASS 12 cases including 75% coverage and missing values, frame fields, PID, no data, invalid GPU, mixed chain, duplicates");
        Need(new SchedulerSlice().Run(0,()=>false).Contains("未授权")&&GpuSlice.Run(0,()=>false).Contains("未授权"),"disabled");
        var slot=new FocusProbe();slot.Start(0,8,()=>true);
        Need(!slot.Started&&slot.End()&&slot.Take()=="","no extra tracing");
        Console.WriteLine("PASS foreground, one-shot default disabled and fallback");
    }
}
}