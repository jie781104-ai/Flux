using System;
using System.Diagnostics;
using System.Collections.Generic;
namespace Flux {
// Event Tracing for Windows can deliver multiple buffers together. Measure
// complete 1 s QPC windows, not the time elapsed between buffer callbacks.
// A bounded delivery delay, bounded memory and no per-packet allocations.
sealed class EventRates {
    sealed class Slot {
        internal long Number=-1;
        internal readonly Dictionary<int,Flow> Bytes=new Dictionary<int,Flow>();
        internal bool Bad;
    }
    readonly Slot[] ring={new Slot(),new Slot(),new Slot(),new Slot(),new Slot(),new Slot(),new Slot(),new Slot()};
    internal int WaitSeconds=1;
    readonly long hz=Stopwatch.Frequency;
    long origin,delivered=-1;
    internal long Late,Skips;
    bool dirty;
    internal void Reset(long start){
        origin=start;delivered=-1;dirty=false;
        foreach(var slot in ring){slot.Number=-1;slot.Bytes.Clear();slot.Bad=false;}
    }
    internal void Add(int pid,long stamp,bool sent,int size){
        if(origin<=0||stamp<origin||pid<=0||size<=0)return;
        long n=(stamp-origin)/hz;
        if(n<=delivered){Late++;dirty=true;return;}
        if(n>delivered+ring.Length){dirty=true;return;}
        Slot slot=ring[n%ring.Length];
        if(slot.Number!=n){slot.Number=n;slot.Bytes.Clear();slot.Bad=false;}
        Flow value;
        if(!slot.Bytes.TryGetValue(pid,out value)){
            if(slot.Bytes.Count>=384){slot.Bad=true;return;}
            slot.Bytes[pid]=value=new Flow();
        }
        if(sent){value.Sent+=size;value.TxAt=Math.Max(value.TxAt,stamp);}
        else {value.Received+=size;value.RxAt=Math.Max(value.RxAt,stamp);}
    }
    // Never count one completed window twice. A discontinuity breaks all
    // consecutive evidence, including a missed, invalid or delayed flush.
    internal Dictionary<int,Flow> Drain(long now,out bool good,out long begin){
        good=false;begin=0;
        if(origin<=0||now<=origin)return null;
        long n=(now-origin)/hz-1-WaitSeconds;
        if(n<0||n<=delivered)return null;
        if(n>delivered+ring.Length){Skips++;Reset(now);return null;}
        bool next=n==delivered+1;
        if(!next)Skips+=n-delivered-1;
        delivered=n;begin=origin+n*hz;
        var slot=ring[n%ring.Length];
        good=next&&!dirty&&!(slot.Number==n&&slot.Bad);
        dirty=false;
        if(slot.Number!=n||!good)return null;
        var result=new Dictionary<int,Flow>(slot.Bytes.Count);
        foreach(var kv in slot.Bytes){
            // Keep the measured byte counts. For an intervention also require
            // traffic in the same direction within the last 1.75 s.
            long tx=kv.Value.TxAt,rx=kv.Value.RxAt;
            for(int offset=1;offset<=WaitSeconds+1;offset++){
                Slot recent=ring[(n+offset)%ring.Length];
                Flow data;
                if(recent.Number!=n+offset||recent.Bad||!recent.Bytes.TryGetValue(kv.Key,out data))continue;
                if(data.TxAt<=now)tx=Math.Max(tx,data.TxAt);
                if(data.RxAt<=now)rx=Math.Max(rx,data.RxAt);
            }
            kv.Value.TxAt=tx;kv.Value.RxAt=rx;
            result.Add(kv.Key,kv.Value);
        }
        slot.Bytes.Clear();
        return result;
    }
}
}