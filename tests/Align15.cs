using System;
using System.Linq;
using System.Diagnostics;
namespace Flux {
sealed class Align15 {
    static long H=Stopwatch.Frequency;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static Sample At(MatchMark m,int i,double p){
        return new Sample{Scene=m,Tick=i*H,Work=new ThreadWindow{Start=(i-1)*H,End=i*H,Peak=p}};
    }
    static void Main(){
        var units=Enumerable.Repeat(5000,200).ToArray();
        for(int mode=0;mode<4;mode++){
            var m=new MatchMark{Id=5,From=H,Ready=true,Practice=mode==2};
            var log=new PlayLog();log.SetScene(m);log.During.Add(At(m,1,95));
            for(int j=2;j<=21;j++){
                long t=j*H;
                var next=At(m,j,mode==3&&j%2==0?45:95);
                if(mode==0)log.During.Add(next);
                log.TrackSlice(units,t);
                log.TrackHot(units,t,1000000);
                if(mode!=0)log.During.Add(next);
                log.AlignHot(next.Work.End);
                log.AlignHot(next.Work.End);
            }
            Check(log.WaitingCount==0,"pending");
            Check(log.Aligned(5)==(mode==2?0:mode==3?2000:4000),"aligned "+mode+" got "+log.Aligned(5));
            if(mode!=2)Check(log.Matches[5].Count==4000,"overall unchanged");
            if(mode==1)Console.WriteLine(log.HotSummary(5,false));
            for(int j=0;j<40;j++)log.TrackHot(units,22*H,1000000);
            Check(log.WaitingCount<=16,"bounded");
            log.SetScene(new MatchMark{Id=6,From=21*H,Ready=true});
            log.During.Add(At(new MatchMark{Id=6,Ready=true},22,100));log.AlignHot();
            Check(log.WaitingCount==0&&log.Aligned(6)==0,"cross-scene");
        }
        Console.WriteLine("PASS ordering, delayed CPU, exact-once, practice, window boundaries, mixed load, overall invariant, scene change");
    }
}
}