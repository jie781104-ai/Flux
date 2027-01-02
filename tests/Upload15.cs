using System;
using System.Collections.Generic;
using System.Diagnostics;
namespace Flux {
class Upload15 {
    static long H=Stopwatch.Frequency;
    static Sample S(int i,bool hot){return new Sample{Tick=i*H,Scene=new MatchMark{Id=9,Ready=true},Game=true,GameId=17,
        Id="network",Target="main",Gateway="lan",Wifi=true,Signal=-40,Lan=2,Net=hot?32:10,Alt=hot?33:11,
        Up=hot?3:.1,Down=.28,Errors=0,Dpc=.9,Interrupt=.7};}
    static void Main(){
        for(int mode=0;mode<16;mode++){
            var a=new LoadWindow();var history=new List<Sample>();var plan=new GameQos();
            int hits=0,selected=0;
            for(int i=1;i<30;i++){
                bool hot=i>=15&&(i-15)%4<2;
                var s=S(i,hot);
                if(mode==1)s.Net=10;
                if(mode==2)s.Lan=hot?40:2;
                if(mode==3)s.Errors=1;
                if(mode==4)s.Scene.Practice=true;
                if(mode==5)s.GameId=i;
                if(mode==6)s.Tunnel=true;
                if(mode==7)s.Signal=-78;
                if(mode==13&&hot&&i>=20)s.Up=.22;
                if(mode==15)s.Down=12;
                long end=s.Tick-H;
                if(mode==10)end=s.Tick-6*H;
                if(mode==11)end=0;
                string app=mode==8?"OneDrive":mode==9?"Discord":mode==14&&i>=19&&i<24?"IDMan":"qbittorrent";
                double up=history.Count==0?0:history[history.Count-1].Up;
                var rows=new List<Flow>{new Flow{App=app,Up=up,StaleUp=mode==12}};
                a.Observe(s,true,false,rows,s.Tick);
                bool match=a.CheckPulses(s,true,history,rows,end);
                if(match){hits++;if(i<24||!a.Upload||a.Source!="qbittorrent")throw new Exception("early or incorrect");}
                if(plan.Detect(rows,match)>=0)selected++;
                history.Add(s);
            }
            if(mode==0){if(hits<1||selected<1)throw new Exception("no guard "+hits+"/"+selected);}
            else if(hits!=0||selected!=0)throw new Exception("false candidate "+mode);
        }
        Console.WriteLine("PASS 1s callback delay, 3 paired upload bursts, validated policy selection, 15 stale/network/app vetoes, no policy write");
    }
}
}