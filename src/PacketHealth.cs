using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

namespace Flux {
class PacketHealth {
    public string Message="",Details="",Status="";
    public bool Pressure;
    public int Common,Local,Streak,WithUpload;
    public long Errors;
    public static string Backup(string main){return main==""?"":main=="8.8.8.8"?"1.1.1.1":"8.8.8.8";}
    public static string Count(IEnumerable<double> series){
        var a=series.Where(v=>v>=-1).ToArray();
        int missed=a.Count(v=>v<0);
        return a.Length==0?"—":missed==a.Length?"无回包":missed+"/"+a.Length+"   "+(100.0*missed/a.Length).ToString("0.#")+"%";
    }
    public PacketHealth(List<Sample> window){
        if(window.Count==0||window.Last().Id==""){Message="等待可用网络";return;}
        var s=window.Last();
        if(s.Target==""){Message="探测已暂停";return;}
        int from=window.Count-1;
        while(from>0){
            var x=window[from-1];
            if(x.Id!=s.Id||x.Gateway!=s.Gateway||x.Target!=s.Target)break;
            from--;
        }
        var live=window.Skip(from).Where(x=>x.Alt>=-1).ToArray();
        int n=live.Length,sequence=0;
        foreach(var v in live){
            if(v.Net<0&&v.Alt<0){
                Common++;sequence++;Streak=Math.Max(Streak,sequence);
                if(v.Lan<0&&v.Gateway!="")Local++;
                if(v.Up>=.6)WithUpload++;
            }else sequence=0;
            Errors+=Math.Max(0,v.Errors);
        }
        bool lanSeen=live.Any(x=>x.Lan>=0);
        var tail=live.Reverse().Take(12).ToArray();
        bool reliable=tail.Count(x=>x.Net>=0)>=4&&tail.Count(x=>x.Alt>=0)>=4;
        Pressure=reliable&&tail.Count(x=>x.Net<0&&x.Alt<0)>=2&&tail.Any(x=>x.Up>=.6&&x.Net<0&&x.Alt<0);
        Status=Pressure?"检测到上传与丢包风险重合":n<8?"采样中":Common>0?"双节点异常":"双节点无同步缺失";
        if(n<8)Message="正在建立基线，至少需要 8 个有效探测周期。";
        else if(!live.Any(x=>x.Net>=0)||!live.Any(x=>x.Alt>=0))Message="有节点一直未回包，可能是 ICMP 受限。建议换探测节点复核。";
        else if(Local>=2&&Local*2>=Common&&lanSeen)Message=s.Wifi?"网关和两个公网节点同时缺失，优先对比网线，排查 Wi-Fi 干扰。":"本地网关和外网同时缺失，检查网线、接口或路由器。";
        else if(Common>=2&&lanSeen&&Local*2<Common)Message="多数双节点缺失时网关仍有回应。对照游戏内 RTT 抖动和收发丢包，无法仅凭公网探测定位。";
        else if(Common>0)Message="公网探测有同步缺失，暂不能定位。对照游戏内传入和传出丢包曲线。";
        else if(Errors>0)Message="网卡有错误或丢弃计数增长，请对比其他网络或网线。";
        else if(live.Any(x=>x.Net<0||x.Alt<0))Message="两个公网节点未同时缺失，个别节点可能限速。无需调整游戏路由。";
        else if(!lanSeen)Message="网关不响应，公网探测正常。无法单独判断本地链路。";
        else Message="未见两条公网探测同时中断。若游戏仍有丢包，请对照游戏内收发曲线。";
        Details="同步缺失 "+Common+"/"+n+" 次   ·   最长连续 "+Streak+" 次   ·   同时上传 "+WithUpload+" 次   ·   网卡错误或丢弃 "+(live.Any(x=>x.Errors>=0)?Errors.ToString():"—");
    }
}
sealed class LossStrip:Plot {
    public LossStrip():base(true){
        Height=94;Focusable=false;Cursor=System.Windows.Input.Cursors.Arrow;Link=v=>{};
        System.Windows.Automation.AutomationProperties.SetName(this,"网关和两个公网探测时间线，琥珀色表示未响应");
    }
    protected override void OnRender(DrawingContext d){
        if(ActualWidth<255||Data.Count==0)return;
        var last=Data.Last();double w=ActualWidth-246;
        var names=new[]{"本地网关",last.Target,PacketHealth.Backup(last.Target)};
        int steps=Math.Max(1,Math.Min(Span+1,(int)(w/3.6)));
        for(int k=0;k<3;k++){
            Func<Sample,double> val=x=>x.Id==""||x.Target==""?-2:k==0?(x.Gateway==""?-2:x.Lan):k==1?x.Net:x.Alt;
            double y=16+k*30;
            Label(d,names[k],0,y,"Ink",12);
            Label(d,PacketHealth.Count(Data.Select(val)),ActualWidth-4,y,"Ink",12,1);
            var cells=Enumerable.Repeat(-2,steps).ToArray();
            foreach(var s in Data){
                double age=(last.Tick-s.Tick)/(double)System.Diagnostics.Stopwatch.Frequency;
                int at=steps-1-(int)Math.Round(age*(steps-1)/Math.Max(Span,1));
                if(at<0||at>=steps||val(s)<-1)continue;
                if(cells[at]!=-1)cells[at]=val(s)<0?-1:1;
            }
            for(int i=0;i<steps;i++){
                double dx=w/steps;
                var key=cells[i]==-1?"Amber":cells[i]==1?"Mint":"Grid";
                double height=cells[i]==-1?20:cells[i]==1?12:6;
                d.DrawRoundedRectangle(B(key),null,new Rect(99+i*dx,y-height/2,Math.Max(1,dx-1.5),height),1.5,1.5);
            }
        }
    }
}
partial class Desktop {
    readonly LossStrip lossStrip=new LossStrip();
    TextBlock lossTitle,lossDetail,lossAdvice,linkState,linkAdvice,linkMetrics;

    void PaintLoss(List<Sample> data){
        var info=new LinkWatch(data);
        linkState.Text=info.State;linkState.SetResourceReference(TextBlock.ForegroundProperty,info.Warning?"Amber":"Mint");
        linkAdvice.Text=info.Advice;linkMetrics.Text=info.Metrics;
        var state=new PacketHealth(data);
        lossStrip.Data=data;lossStrip.Span=net.Span;lossStrip.InvalidateVisual();
        lossTitle.Text=state.Status;
        lossTitle.SetResourceReference(TextBlock.ForegroundProperty,state.Common==0&&!state.Pressure?"Mint":"Amber");
        lossDetail.Text=state.Details;lossAdvice.Text=state.Message;
    }
}
}
