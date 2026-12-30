using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Flux {
partial class Desktop {
    readonly List<string> receiptLines=new List<string>();
    int receiptRevision;
    bool autoHeld,decisionShown;
    string receiptState="";
    void AddReceipt(string line){
        if(String.IsNullOrWhiteSpace(line))return;
        receiptLines.Add(DateTime.Now.ToString("HH:mm:ss")+"   "+line.Trim());
    }
    void StartReceipt(string details,PlayLog log){
        receiptLines.Clear();decisionShown=false;
        receiptState=log==null?"本次优化":log.Coach.State;
        AddReceipt(details);
        if(log!=null){
            AddReceipt("等待前台数据。不会清空内存缓存、修改 BIOS 或开机自启。");
            if(yieldApps.IsChecked!=true)AddReceipt("后台让出处理器未启用。");
            if(allowSync.IsChecked!=true)AddReceipt("未授权自动暂停同步客户端。");
        }
        receiptRevision++;
    }
    object DecisionView(){
        return new{revision=receiptRevision,state=run==null?receiptState:run.Coach.State,
            metrics=run==null?"":run.Coach.Report,lines=receiptLines.ToArray()};
    }
    void Adapt(PlayLog log,int[] us,long tick,Sample match){
        var c=log.Coach;int count=c.Windows;
        int pressure=log.Low.Read(log.Trace.Bins);
        if(pressure<0&&c.Trip("低帧段内连续三次帧率降低且严重慢帧增加")){RollBack(log);return;}
        if(pressure>0&&trial==null&&match!=null&&Math.Abs(Stopwatch.GetTimestamp()-tick)<Stopwatch.Frequency*3)CheckLowClients(log);
        bool action=c.Push(us,tick,match,Power.AC,log.During);
        if(count!=c.Windows){
            if(c.Windows<=2||action||c.Windows%10==0)log.Log(c.Report);
            if(!decisionShown&&(c.Decided||c.Windows>=3)){
                decisionShown=true;AddReceipt(c.State+"\n"+c.Report);receiptRevision++;
            }
        }
        if(!action)return;
        if(c.Reason!=""){RollBack(log);return;}
        if(!Power.AC||guard==null||!log.Authorized||log.Warn||
            Math.Abs(Stopwatch.GetTimestamp()-tick)>Stopwatch.Frequency*3||!YieldGroup.InFront()){
            c.Armed=false;AddReceipt("前台、供电或监测条件已改变，暂缓介入。");return;
        }
        string note=c.Kind+" · "+(c.Kind=="CPU 竞争风险"?
            "请求核对插电性能偏好，保留 CPU 频率上限与加速模式。":
            "仅检查可让出的后台资源，保留 CPU 与游戏画质设置。");
        log.Log(note);AddReceipt(note);
        if(c.Kind=="CPU 竞争风险")guard.RequestCpu();
        if(c.Kind=="CPU 竞争风险"||c.Kind=="连续慢帧")guard.RequestYield();
        TryWallpaper(log);
        if(pauses.Pending)c.Changed=true;
        if(manualResume)AddReceipt("已手动恢复后台，跳过自动暂停。");
        receiptRevision++;
    }
    void RollBack(PlayLog log){
        if(autoHeld||log!=run||finishing)return;
        autoHeld=blockAuto=true;eligibleSession=false;
        string why=log.Coach.State+"。本局不再自动开启。";
        log.Log(why);AddReceipt(why);
        W.Dispatcher.BeginInvoke(new Action(()=>{
            if(run==log&&!finishing)Restore();
        }));
    }
}
}
