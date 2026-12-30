using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
namespace Flux {
partial class Desktop {
    ReviewPlot timeline=new ReviewPlot();
    Trace study,trial,completedTrial,previousTrace;
    TextBlock reviewGuide,chartHeading,chartFinding,cursorInfo,conclusion,trialStatus,compareText;
    TextBlock[] score=new TextBlock[4];
    Button startTrial,rangeButton,profileToggle;
    CheckBox extra;
    int profile;
    string trialKey;
    int trialScene;
    bool InRange(Sample s){return s!=null&&s.Game&&s.Scene!=null&&s.Scene.Ready&&s.Scene.Practice&&s.Scene.Id==trialScene;}
    long trialStart;

    DateTime trialDeadline;
    void InitReview(){
        for(int i=0;i<score.Length;i++)score[i]=T("—");
        chartHeading=Wrap("未显示帧仅统计 PresentMon 提供的标记，高帧率时画面被替换也可能产生此记录。",13);
        chartFinding=Wrap("无需校准也可以直接使用概览中的极限模式。",14,"Ink");
        cursorInfo=Wrap("移到图上查看同一秒的帧率、长帧、硬件负载和网络变化。",13,"Ink");
        cursorInfo.MinHeight=42;
        conclusion=Wrap("未采集到的传感器以横线显示。只统计游戏前台帧，切出游戏后暂停计数。");
        trialStatus=Wrap("基准组保持专注关闭。极限组先开启极限模式。自选组可额外改变一项游戏设置，例如抗锯齿。",13);
        compareText=Wrap("等待读取本机测试记录…",13,"Ink");compareText.LineHeight=24;
        startTrial=Btn("校准一轮",StartTrial,true,"perf");
        profileToggle=Btn("开启极限模式",()=>{if(trial==null)BeginUltimate();});
        extra=Toggle("标记为极限加自选设置");
        rangeButton=Btn("放大到 15 秒",()=>{timeline.Count=timeline.Count==60?15:60;rangeButton.Content=timeline.Count==60?"放大到 15 秒":"显示 60 秒";timeline.Left=0;timeline.Go(timeline.Pick);timeline.InvalidateVisual();});
        timeline.Detail=s=>cursorInfo.Text=s==null?"这一秒没有有效前台样本。":s.Text();
        reviewGuide=Wrap("前台实测    /    无畏契约"+(demo?"    /    示例数据":""),13);
    }
    void TrialHelp(){
        Info(englishUI
            ?"For everyday play, simply enable Extreme Mode. Calibration is for benchmarking your own PC.\n\n1. Enter the Practice Range with identical resolution, FPS cap, and route. Turn Focus off, click 'Start Trial', switch to VALORANT, and move continuously for ~50s (first 45s of foreground frames are recorded).\n2. Enable Extreme Mode, approve UAC, and repeat the exact route. Run 3 trials per group.\n3. Optional 3rd group: change one in-game setting and enable the Custom tag.\n\nDropped frames reflect PresentMon flags and are not equivalent to stutter count when FPS exceeds display refresh rate."
            :"平时直接开极限模式即可。校准用于验证自己电脑的表现。\n\n1. 进训练场，保持相同的分辨率、帧率限制和路线。关闭专注后点「校准一轮」，尽快切回游戏，连续移动约 50 秒，取前 45 秒有效画面。普通采样可能需要单独确认权限。\n2. 打开极限模式，授权后重复相同操作。两组各测三次，最好交替测试。\n3. 可选第三组，在游戏内额外调整一项设置，勾选自选标记再测。三组结果分别比较 1 秒峰值、5 秒表现、平均 FPS 和 1% Low。\n\n长帧表示耗时较高。未显示取自 PresentMon 的 Dropped 标记。高于刷新率时部分画面可能被替换，不应当作卡顿次数。热力图为近似同期值，亮度随占用和延迟增加。");
    }
    void Jump(bool slow){
        if(study==null||study.Bins.Count==0){Note("采样后可定位到具体秒数。");return;}
        var b=slow?study.Longest:study.Lowest;
        if(b!=null)timeline.Go(b.Index);
    }
    void Pan(int step){
        if(study==null)return;
        timeline.Left=Math.Max(0,Math.Min(timeline.End-timeline.Count+1,timeline.Left+timeline.Count*step));
        timeline.Go(timeline.Left);
    }
    void ShowTrials(){
        if(compareText==null||demo)return;
        try{compareText.Text=Trial.Compare(Trial.Read(Trial.Fingerprint(hw,Power.AC)));}
        catch{compareText.Text="本机对比历史读取失败，当前曲线仍可查看。";}
    }
    void ProfileUI(){
        if(profileToggle==null)return;
        profileToggle.Content=extreme?"结束并恢复":"开启极限模式";
        profileToggle.IsEnabled=trial==null&&!finishing;
        if(!extreme)extra.IsChecked=false;
        extra.IsEnabled=extreme&&trial==null;
        startTrial.Content=trial==null?"校准一轮":"取消校准";
    }
    void PresentStudy(Trace t,bool reset){
        if(t==null){Note("本次启动内没有这类记录。");return;}
        study=t;timeline.Series=t;UpdateMatchStats(t);
        chartHeading.Text=t.Source+"    ·    "+(t.Stat.Duration/1e6).ToString("0.0")+" 秒有效画面    ·    "+t.Stat.Count.ToString("N0")+" 帧    ·    超 16.67 ms 共 "+t.Stat.Severe+" 帧    ·    未显示 / 有标记 "+t.Drops;
        score[0].Text=Plot.F(t.Stat.Average,"0.0");score[1].Text=Plot.F(t.Low,"0.0");
        score[2].Text=Plot.F(t.Best(5),"0.0");score[3].Text=t.Stat.Count==0?"—":Plot.F(t.Stat.Worst/1000.0,"0.00");
        chartFinding.Text=t.Finding()+"\n未显示帧取自 PresentMon，帧率高于刷新率时也可能出现，不等于卡顿次数。";
        conclusion.Text=t.Hint;
        if(reset||timeline.Pick<0){
            timeline.Left=0;timeline.Pick=-1;
            if(t.Longest!=null)timeline.Go(t.Longest.Index);
            else cursorInfo.Text="等候前台帧…";
        }
        timeline.InvalidateVisual();
    }
    void StartTrial(){
        if(demo)return;
        if(trial!=null){CancelTrial("已取消校准，本轮未计入对比。");if(capture!=null)capture.Stop();return;}
        if(finishing||recordPending||capture!=null||starting||session.Active&&!extreme){
            Tell("请先结束其他采样或普通专注","基准组关闭专注，极限组使用极限模式。",true);return;}
        if(!Sensors.Running(Sensors.Game)){Tell("先进入无畏契约训练场","进入后点「校准一轮」，切回游戏连续跑相同路线。",true);return;}
        if(hw.Cpu=="未识别"||hw.Gpu=="未识别"||hw.Memory=="读取中"){Tell("硬件信息还不完整","避免不同设备混入同组，请稍后重试。",true);return;}
        if(extreme&&(run==null||!run.Authorized||run.Warn)){Tell("请先完成极限模式授权","极限组需要自动帧时间采集。",true);return;}
        profile=extreme?(extra.IsChecked==true?2:1):0;
        var last=samples.LastOrDefault();
        trialScene=last==null||last.Scene==null?-1:last.Scene.Id;
        if(!InRange(last)||Stopwatch.GetTimestamp()-last.Tick>3L*Stopwatch.Frequency){
            Tell("等待训练场就绪","请先进入训练场并等待地图就绪。无法确认场景时不会混入校准。",true);return;
        }
        trialKey=Trial.Fingerprint(hw,Power.AC);
        if(trialKey==""){Tell("无法确认游戏分辨率","请检查游戏设置文件是否可读。未计入对比。",true);return;}
        trial=new Trace{Source=Trial.Names[profile]+"    /    校准中"};
        trialStart=Stopwatch.GetTimestamp();trialDeadline=DateTime.UtcNow.AddSeconds(extreme?80:105);
        ProfileUI();PresentStudy(trial,true);
        trialStatus.Text="请切回训练场，保持前台约 50 秒，截取前 45 秒有效画面。";
        Tell(Trial.Names[profile]+"校准已就绪","现在切回游戏，连续走相同路线约 50 秒，期间保持前台。");
        if(!extreme)_Record();
    }
    void CancelTrial(string why){
        if(trial==null)return;
        trial=null;ProfileUI();trialStatus.Text=why;
        Tell("本轮未计入对比",why,true);
    }
    void FinishTrial(Trace t){
        if(trial==null)return;
        if(trialKey!=Trial.Fingerprint(hw,Power.AC)||extreme!=(profile!=0)||profile==0&&session.Active||profile!=0&&(run==null||!run.Authorized||run.Warn)){
            CancelTrial("供电、模式或硬件条件发生变化，请重测。");return;
        }
        var valid=samples.Where(x=>x.Tick>=t.Origin-Stopwatch.Frequency&&x.Tick<=t.Last+Stopwatch.Frequency).ToArray();
        if(valid.Length<35||valid.Any(x=>!InRange(x))||valid[0].Tick-t.Origin>3L*Stopwatch.Frequency||
            t.Last-valid.Last().Tick>3L*Stopwatch.Frequency||valid.Zip(valid.Skip(1),(a,b)=>b.Tick-a.Tick).Any(dt=>dt>3L*Stopwatch.Frequency)){
            CancelTrial("训练场记录不连续，本轮不计入对照。");return;
        }
        var entry=Trial.Make(t,trialKey,profile);
        if(entry==null){CancelTrial("需要连续 45 秒前台画面。中途切出、提前停止或帧数据不足，请重测。");return;}
        t.Profile=profile==0?"baseline":profile==1?"extreme":"custom";t.Source=Trial.Names[profile]+"    /    本轮结果";
        completedTrial=t;CacheStudy(t,"trial");trial=null;ProfileUI();PresentStudy(t,true);
        try{entry.Save();ShowTrials();trialStatus.Text="本轮已记录。"+t.Finding();Tell("校准完成",trialStatus.Text);}
        catch{Tell("已完成采集，本地记录保存失败","本轮仍可在回放中查看。",true);}
    }
    void ReviewTick(){
        if(trial!=null&&!InRange(samples.LastOrDefault())){
            CancelTrial("已离开训练场或场景不可用，本轮不计入对照。");
            if(capture!=null)capture.Stop();
        }
        if(trial!=null&&DateTime.UtcNow>trialDeadline)CancelTrial("等待前台游戏帧超时，请检查管理员授权和游戏状态。");
        if(page!=3||!W.IsActive)return;
        if(trial!=null&&profile==0&&report!=null&&report.Count>0&&report.Main.Count>0){
            var live=Trace.From(report,samples,Trial.Names[0]+"    /    采集中",true);
            PresentStudy(live,false);
        }
        else if(study!=null&&(trial!=null||run!=null&&study==run.Trace))PresentStudy(study,false);
        if(trial!=null&&study!=null)trialStatus.Text="前台有效 "+Math.Min(45,study.Stat.Duration/1e6).ToString("0.0")+" / 45 秒   ·   保持游戏在前台。";
    }
}
}

