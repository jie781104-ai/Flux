using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
namespace Flux {
class Media15 {
    static readonly long H=Stopwatch.Frequency;
    static Sample At(int i){
        return new Sample{Game=true,Tick=H*i,GameId=4,Id="unit",Target="test",Gateway="lan",Wifi=true,Signal=-45,
           Scene=new MatchMark{Id=8,Ready=true,From=H},Lan=2,Net=10,Alt=12,Up=.1,Down=.23,Errors=0,Dpc=7,Interrupt=3};
    }
    static void Need(bool ok,string title){if(!ok)throw new Exception(title);}
    static void Flow(FlowReport report,int sec,int us,int peer,int stream,bool blocked=false){
        var now=sec*H;long end=now-H/5;
        var input=(now-H+1)+"|"+now+"|1,"+us+","+us+","+(us/1000)+":1;"+end+":"+us+":"+peer+
          "|"+(blocked?"1,60000,60000,60:1;"+(end-H/10)+":60000:1":"100,1000000,10000,10:100;")+"|"+stream;
        Need(report.Read(input,H,now,8),"input");
    }
    static void Main(){
        string[] modes={"two long pauses","TX stopped","no peers","one event","slow frame simultaneous","real ISR surge","VPN","not foreground","practice","weak link","no RSSI","probe missing","link change","PID switch","ETW dropped","adapter errors","same event stream changed","much earlier slow frame","two short","three short","local pair repeated","only LAN high","local isolated spike","missing frame coverage","unknown IRQ","media already on","denied driver","spaced beyond horizon","old scene","same instant counted once","same map after interruption","delayed probe rejected","muted transition with pending data"};
        for(int mode=0;mode<modes.Length;mode++){
            var r=new FlowReport();var f=new Trace();var a=r.Media;
            using(var lease=new RadioLease{Emulate=true,DenyMedia=mode==26,fakeStream=mode==25?1:0}){
                for(int i=2;i<=(mode==27?65:29);i++){
                    var s=At(i);
                    s.LanAt=s.Tick+H/1000;s.NetAt=s.Tick+H/500;s.AltAt=s.Tick+H*3/1000;
                    if(mode==31)s.NetAt=s.Tick+H;
                    if(mode==32&&i==13)s.Tunnel=true;
                    bool gap=i==12||i==(mode==27?61:22)&&mode!=3||mode==19&&i==17;
                    if(mode==20||mode==21||mode==22){
                        if(gap&&(mode!=22||i==12)){s.Lan=22;if(mode!=21){s.Net=28;s.Alt=27;}}
                        gap=false;
                    }
                    if(mode==29){gap=i==12||i==13;}
                    if(gap)Flow(r,i,mode==18||mode==19?65000:105000,mode==2?0:1,mode==16&&i>15?2:1,mode==1);
                    int[] u=Enumerable.Repeat(5000,200).ToArray();
                    if(gap&&(mode==4||mode==17)){
                        int index=mode==4?147:40;u[index]=30000;
                        for(int j=index+1;j<=index+10;j++)u[j]=2500;
                    }
                    if(mode!=23&&mode!=32)f.Push(u,s.Tick,null,false);
                    if(mode==5&&gap)s.Interrupt=16;
                    if(mode==6)s.Tunnel=true;
                    if(mode==8)s.Scene.Practice=true;
                    if(mode==9)s.Signal=-72;
                    if(mode==10)s.Signal=0;
                    if(mode==11)s.Net=-1;
                    if(mode==12&&i>=18)s.Id="other";
                    if(mode==13&&i>=18)s.GameId=7;
                    if(mode==14)r.Incomplete=true;
                    if(mode==15&&gap)s.Errors=2;
                    if(mode==24)s.Dpc=-1;
                    if(mode==28&&i>=16)s.Scene.Id=9;
                    if(mode==30&&i==16){s.Scene.Ready=false;s.Scene.Intermission=true;}
                    bool allowed=mode!=7;
                    bool hit=a.Evaluate(s,allowed,false,f,r.Incomplete,lease.MediaActive,"disabled");
                    lease.Step(s,false,allowed,hit);
                    a.Result(lease);
                    if(mode==0&&i==22)Need(lease.MediaActive,"on second gap");
                }
                bool success=mode==0||mode==17||mode==19||mode==20;
                Need(lease.MediaActive==success&&a.Verified==(success?1:0),"mode "+mode+" "+modes[mode]+" "+a.Report(false,true));
                if(mode==25)Need(a.Already==1,"preexisting");
                if(mode==26)Need(a.Failed==1,"failed");
                if(mode==0){
                    string text=a.Report(false,true);
                    Need(text.Contains("2(+201)/10(+202)/12(+203)")&&text.Contains("近期中位")&&!text.Contains("unit"),"probe positions");
                    Console.WriteLine(text);
                }
                string counts=a.Report(true);
                Need(counts.Contains("pending ")&&counts.Contains("Reset before check "),"event counts");
                if(mode==32)Need(counts.Contains("Reset before check 1"),"cleared count");
                lease.Step(null,false);
                Need(!lease.Active&&lease.fakeStream==(mode==25?1:0)&&lease.fakeScan==1,"release "+mode);
                Console.WriteLine("PASS "+modes[mode]);
            }
        }
        using(var r=new RadioLease{Emulate=true}){
            for(int i=1;i<=5;i++)r.Step(At(i),false,true,true);
            for(int i=6;i<=9;i++){var s=At(i);s.Signal=0;r.Step(s,false,true,false);Need(r.MediaActive,"missing sample "+i);}
            var missing=At(10);missing.Signal=0;r.Step(missing,false,true,false);Need(!r.Active,"loss bound");
            for(int i=11;i<=16;i++)r.Step(At(i),false,true,true);
            Need(r.MediaActive,"resumed");r.fakeStream=0;
            for(int i=17;i<=30;i++)r.Step(At(i),false,true,true);
            Need(!r.MediaActive,"avoid immediate retry");
            for(int i=31;i<=55;i++)r.Step(At(i),false,true,true);
            Need(r.MediaActive,"retry after cooldown");
        }
        Console.WriteLine("PASS missing RSSI bounded hold, release and driver recheck");
    }
}
}
