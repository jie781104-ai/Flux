using System;
using System.Collections.Generic;
using System.Linq;
namespace Flux {
sealed class Episode {
    public int at,slow,seconds;
    public double fps,worst,hot,gpu,free,temp,wan,lan;
    public bool thermal;
    public string clue;
}
sealed class MatchStats {
    public double fps,low,tail,worst,seconds,p95,jitter,missing,cap;
    public int severe,frames,probes;
    public string mode;
    public Episode[] events;
    static double Round(double n){return n<0||Double.IsNaN(n)||Double.IsInfinity(n)?-1:Math.Round(n,2);}
    // A second with one long frame need not be a sustained slowdown.
    // Rank clusters first and keep up to five distinct points on the time axis.
    public static MatchStats Analyze(Trace t){
        if(t==null||t.Bins.Count==0||t.Stat.Count<=0)return null;
        var good=t.Bins.Where(b=>b.Total>=900000&&b.Total<=1100000).ToList();
        var rates=good.Select(b=>b.Rate).OrderBy(x=>x).ToArray();
        var baseline=rates.Length>=10?rates[rates.Length/2]:0;
        var ranked=good.Where(b=>b.Severe>0||b.Worst>=12000&&b.Rate<baseline*.78||b.Rate<baseline*.65)
          .OrderByDescending(b=>Math.Min(b.Severe,12)*3+Math.Min(b.Worst/1000.0,60)*.32+Math.Max(0,1-b.Rate/Math.Max(1,baseline))*40);
        var peaks=new List<Episode>();
        foreach(var b in ranked){
            if(peaks.Any(x=>Math.Abs(x.at-b.Index)<=10))continue;
            var nearby=good.Where(x=>Math.Abs(x.Index-b.Index)<=1).ToArray();
            var e=new Episode{at=b.Index,worst=Round(b.Worst/1000.0),fps=Round(b.Rate),seconds=nearby.Length,slow=nearby.Sum(x=>x.Severe),
              hot=Round(nearby.Max(x=>x.Hot)),gpu=Round(nearby.Max(x=>x.Gpu)),wan=Round(nearby.Max(x=>x.Net)),lan=Round(nearby.Max(x=>x.Lan)),
              temp=Round(nearby.Max(x=>x.Temp)),thermal=nearby.Any(x=>x.Thermal==1),
              free=Round(nearby.Where(x=>x.Free>=0).Select(x=>x.Free).DefaultIfEmpty(-1).Min())};
            e.clue=e.thermal?"heat":e.free>=0&&e.free<1.5?"ram":e.gpu>=93?"gpu":e.hot>=90&&e.gpu>=0&&e.gpu<80?"cpu":e.lan>=30?"lan":e.wan>=90?"wan":"unknown";
            peaks.Add(e);if(peaks.Count==5)break;
        }
        // Use only unique active network measurements. Do not count a paused probe as a loss.
        var net=new Summary(t.Bins.Where(b=>b.Probed).Select(b=>b.Net));
        return new MatchStats{frames=t.Stat.Count,seconds=Round(t.Stat.Duration/1e6),fps=Round(t.Stat.Average),low=Round(t.Low),tail=Round(t.Tail),
          worst=Round(t.Stat.Worst/1000.0),severe=t.Stat.Severe,mode=t.Profile,events=peaks.ToArray(),
          probes=net.N,p95=Round(net.P95),missing=Round(net.Loss),jitter=Round(net.Jitter),
          cap=rates.Length<90||rates[rates.Length/10]<60||rates[rates.Length/10]>=baseline*.9?-1:Math.Floor(rates[rates.Length/10]/5)*5};
    }
}
partial class Desktop {
    MatchStats matchStats;
    object pacingWindow;
    // A continuous five-second window complements the one-frame spike list.
    // Reject partial buckets, missing foreground time and samples across task switches.
    internal static int WeakestWindow(Trace t,out double fps){
        int best=-1,runLength=0;
        long time=0,frames=0;
        fps=-1;
        if(t==null)return best;
        var bins=t.Bins;
        for(int i=0;i<bins.Count;i++){
            var b=bins[i];
            if(i>0&&bins[i-1].Index+1!=b.Index||b.Total<900000||b.Total>1100000||b.Frames<=0){
                time=frames=runLength=0;
                if(b.Total<900000||b.Total>1100000||b.Frames<=0)continue;
            }
            time+=b.Total;frames+=b.Frames;runLength++;
            if(runLength>5){var old=bins[i-5];time-=old.Total;frames-=old.Frames;}
            if(runLength<5||time<4900000||time>5100000)continue;
            double speed=frames*1e6/time;
            if(best<0||speed<fps){fps=speed;best=bins[i-4].Index;}
        }
        return best;
    }
    int reportRevision;
    Trace reportFor;
    int seenBins;
    void UpdateMatchStats(Trace t){
        if(t==reportFor&&seenBins==t.Bins.Count&&matchStats!=null&&matchStats.frames==t.Stat.Count&&matchStats.mode==t.Profile)return;
        reportFor=t;seenBins=t.Bins.Count;reportRevision++;
        matchStats=MatchStats.Analyze(t);
        double fps;int at=WeakestWindow(t,out fps);
        pacingWindow=at<0?null:new {at,rate=Math.Round(fps,1)};
    }
}
}
