using System;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;
namespace Flux {
// Only for the selected foreground PID. Keys never leave this object. Kernel-Network
// 42/43, 58/59 v0. Canonical endpoints also work if a provider reverses RX fields.
sealed class MainFlow {
    static readonly long Hz=Stopwatch.Frequency;
    sealed class Lane {
        public ulong Token;
        public long Last;
        public readonly long[] Epoch=new long[8];
        public readonly int[] Tx=new int[8],Rx=new int[8];
        public void Reset(ulong key){Token=key;Last=0;Array.Clear(Epoch,0,8);Array.Clear(Tx,0,8);Array.Clear(Rx,0,8);}
        public void Count(long t,bool send){
            long e=t*2/Hz;int i=(int)(e&7);
            if(Epoch[i]!=e){Tx[i]=Rx[i]=0;Epoch[i]=e;}
            if(send)Tx[i]++;else Rx[i]++;Last=Math.Max(Last,t);
        }
        public int Score(long end){
            int score=0;
            for(int n=1;n<=3;n++){
                long e=end-n;int i=(int)(e&7);
                int pairs=Math.Min(Tx[i],Rx[i]);
                if(Epoch[i]!=e||pairs<10)return 0;
                score+=Math.Min(pairs,160);
            }
            return score>=48?score:0;
        }
    }
    // Bounded, no allocations on the per-packet path. Timestamps are event QPC,
    // never ETW callback arrival times. Ignore the first 20 packets after idle.
    sealed class Series {
        readonly int[] bins=new int[2001],touched=new int[2001];
        readonly long[] times=new long[20],ends=new long[96];
        readonly int[] delays=new int[96],other=new int[96];
        long last,sum;
        int p,fill,used,peak,events,intervals;
        public void Clear(){Array.Clear(bins,0,bins.Length);last=sum=0;used=peak=events=intervals=p=fill=0;}
        public void Add(long t,Series peer){
            if(t<=last)return;
            long gap=t-last;
            if(fill==20&&last-times[p]<=Hz&&gap<=2*Hz){
                int us=(int)(gap*1000000L/Hz);
                if(us>0){
                    int i=(us+999)/1000;
                    if(bins[i]++==0)touched[used++]=i;
                    intervals++;sum+=us;peak=Math.Max(peak,us);
                    if(us>=50000&&events<ends.Length){
                        ends[events]=t;delays[events]=us;
                        // Evidence of several packets in the other direction strictly
                        // inside this gap. A missing overlap does not prove a stall.
                        int count=0;
                        for(int k=0;k<peer.fill;k++)if(peer.times[k]>last&&peer.times[k]<t)count++;
                        other[events++]=count>=2?1:0;
                    }
                }
            }
            if(gap>2*Hz)p=fill=0;
            times[p]=last=t;p=(p+1)%20;if(fill<20)fill++;
        }
        public void Append(StringBuilder b){
            b.Append(intervals).Append(',').Append(sum).Append(',').Append(peak);
            for(int i=0;i<used;i++){
                int j=touched[i];b.Append(',').Append(j).Append(':').Append(bins[j]);bins[j]=0;
            }
            b.Append(';');
            for(int i=0;i<events;i++){
                if(i!=0)b.Append(',');
                b.Append(ends[i]).Append(':').Append(delays[i]).Append(':').Append(other[i]);
            }
            used=peak=events=intervals=0;sum=0;
        }
    }
    readonly Lane[] pool=new Lane[12];
    readonly Series rx=new Series(),tx=new Series();
    readonly ulong seed=unchecked((ulong)Stopwatch.GetTimestamp()^((ulong)(uint)Guid.NewGuid().GetHashCode()<<32));
    Lane chosen;
    long from,last,start,end,confirmed;
    int pid,generation;
    public MainFlow(){for(int i=0;i<pool.Length;i++)pool[i]=new Lane();}
    public void Select(int active,long now){
        if(pid==active)return;
        pid=active;from=now;chosen=null;last=start=end=confirmed=0;
        rx.Clear();tx.Clear();foreach(var lane in pool)lane.Reset(0);
    }
    static ulong Mix(ulong x,ulong y){return unchecked((x^y)*1099511628211UL);}
    ulong Token(IntPtr data,bool v6){
        int a=v6?40:16;
        ulong dest=Mix(seed,unchecked((ushort)Marshal.ReadInt16(data,a)));
        ulong src=Mix(seed,unchecked((ushort)Marshal.ReadInt16(data,a+2)));
        int length=v6?16:4;
        for(int i=8;i<8+length;i+=4){
            dest=Mix(dest,unchecked((uint)Marshal.ReadInt32(data,i)));
            src=Mix(src,unchecked((uint)Marshal.ReadInt32(data,i+length)));
        }
        return (dest<src?Mix(dest,src):Mix(src,dest))|1UL;
    }
    public void Raw(int id,long t,bool send,bool v6,IntPtr data,int size){
        if(pid<=0||id!=pid||t<from||data==IntPtr.Zero||size<(v6?44:20))return;
        Observe(id,t,send,Token(data,v6));
    }
    internal void Observe(int id,long t,bool send,ulong key){
        if(pid<=0||id!=pid||t<from||key==0||last-t>Hz)return;
        Lane flow=null,old=null;
        for(int i=0;i<pool.Length;i++){
            Lane l=pool[i];
            if(l.Token==key){flow=l;break;}
            if(l!=chosen&&(old==null||l.Last<old.Last))old=l;
        }
        if(flow==null){
            if(old==null||old.Last!=0&&t-old.Last<Hz)return;
            flow=old;flow.Reset(key);
        }
        flow.Count(t,send);last=Math.Max(last,t);
        if(flow!=chosen)return;
        if(start==0||t<start)start=t;
        end=Math.Max(end,t);
        if(send)tx.Add(t,rx);else rx.Add(t,tx);
    }
    public string Take(){
        if(pid<=0||last==0)return "";
        int best=0,runner=0;Lane winner=null;
        long epoch=last*2/Hz;
        foreach(var l in pool){
            if(l.Token==0)continue;
            int score=l.Score(epoch);
            if(score>best){runner=best;best=score;winner=l;}
            else runner=Math.Max(runner,score);
        }
        // Fail closed for two competing calls/flows. No weak vote can trigger tuning.
        if(best*10<runner*14)winner=null;
        if(winner!=null)confirmed=last;
        else if(best==0&&chosen!=null&&last-confirmed<=2*Hz&&last-chosen.Last<Hz)winner=chosen;
        string line="";
        if(chosen!=null&&start>0&&winner==chosen){
            var b=new StringBuilder(320);
            b.Append("V|").Append(start).Append('|').Append(end).Append('|');
            rx.Append(b);b.Append('|');tx.Append(b);b.Append('|').Append(generation);line=b.ToString();
        }
        if(winner!=chosen){generation++;rx.Clear();tx.Clear();chosen=winner;}
        start=end=0;return line;
    }
}
}
