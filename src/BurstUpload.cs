using System;
using System.Diagnostics;
using System.Collections.Generic;
namespace Flux {
// The helper batches ETW traffic. Compare a completed traffic window to the corresponding
// past NIC interval, never to the later pipe callback time. Only make an early request
// if the same transfer is still active and both WAN nodes are currently affected.
sealed class BurstUpload {
    static readonly long H=Stopwatch.Frequency;
    long end,first,latest;
    int hits;
    string source="";
    bool sawQuiet;
    public int Requests,Aligned;
    public string ActiveName="";
    public void Clear(){end=first=latest=0;hits=0;source=ActiveName="";sawQuiet=false;}
    public bool Observe(Sample now,List<Sample> samples,List<Flow> apps,long batchEnd,double floor,double a,double b){
        ActiveName="";
        if(floor<0||a<0||b<0||batchEnd<=0||apps==null||samples==null||
           now.Tick-batchEnd>4*H||batchEnd>now.Tick+H/4){Clear();return false;}
        if(end==batchEnd)return false;
        if(end>0&&(batchEnd<=end||batchEnd-end>H*3/2))Clear();
        end=batchEnd;
        Sample matched=null;long best=H/2+1;
        for(int j=samples.Count-1;j>=0;j--){
            var s=samples[j];if(s.Tick<batchEnd-H)break;
            if(s.Scene==null||!s.Scene.Ready||s.Scene.Id!=now.Scene.Id||s.GameId!=now.GameId||s.Link!=now.Link)break;
            long delta=Math.Abs(s.Tick-batchEnd);
            if(delta<best){best=delta;matched=s;}
        }
        if(matched==null||matched.Scene.Practice||matched.Tunnel||matched.Errors!=0||matched.Lan<0||
            matched.Net<0||matched.Alt<0||matched.Up<0||matched.Down<0||matched.Wifi&&(matched.Signal< -65||matched.Signal>=0)){
            Clear();return false;
        }
        Aligned++;
        if(matched.Up<.5&&matched.Lan<floor+6&&matched.Net<a+10&&matched.Alt<b+10){
            sawQuiet=true;return false;
        }
        if(matched.Lan>=floor+6||matched.Up<1.5||matched.Down>=3||
           matched.Net<a+14||matched.Alt<b+14)return false;
        Flow leader=null;double total=0;
        foreach(var r in apps)if(r.Up>0){
            total+=r.Up;
            if(leader==null||r.Up>leader.Up)leader=r;
        }
        if(leader==null||leader.StaleUp||!GameQos.AutoCandidate(leader.App)||leader.Up<.7*total||
           leader.Up<matched.Up*.65||leader.Up>matched.Up*1.6){Clear();return false;}
        if(!String.Equals(leader.App,source,StringComparison.OrdinalIgnoreCase)||first<=0||batchEnd-first>10*H){
            hits=0;first=batchEnd;source=leader.App;sawQuiet=false;
        }
        if(latest!=0&&batchEnd-latest<H*3/2)return false;
        latest=batchEnd;hits++;
        bool repeat=hits>=3&&sawQuiet&&now.Up>=1.5&&now.Down>=0&&now.Down<3&&
            now.Net>=a+12&&now.Alt>=b+12&&now.Lan>=0&&now.Lan<floor+6&&now.Errors==0;
        if(!repeat)return false;
        ActiveName=source;Requests++;return true;
    }
}
}
