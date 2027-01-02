using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace Flux {
partial class Desktop {
    Plot net=new Plot(true),sys=new Plot(false);
    Button focus,record,window,netWindow,replay,purgeBtn;
    bool reviewing;
    List<Sample> recent=new List<Sample>();
    TextBlock netState,sysState,netValue,sysValue,netNote,sysNote,subtitle,netFooter,sysFooter,netStats,sysStats;
    int period=60;


    void TogglePeriod(){
        period=period==60?300:60;
        string lbl=period==60?"最近 60 秒":"最近 5 分钟";
        if(window!=null)window.Content=lbl;
        if(netWindow!=null)netWindow.Content=lbl;
        Refresh();
    }

    async void CleanMemoryNow(){
        if(demo)return;
        if(ReadOnlyMode||session.Active||extreme||capture!=null||Sensors.Running(Sensors.Game)){
            Tell("已保留游戏缓存","游戏、专注或采集期间不清理内存，避免重新读取资源。");return;
        }
        purgeBtn.IsEnabled=false;
        purgeBtn.Content="净化中…";
        try{
            bool sb=false;
            int freed=await Task.Run(()=>ExtremeKernel.PurgeMemory(out sb));
            string msg=freed>0
                ?String.Format("物理内存已净化，立即释放 +{0} MB 可用空间{1}",freed,sb?"（含系统备用缓存清理）":"（后台工作集压缩）")
                :"当前物理内存工作集已处于紧凑状态，无需额外回收";
            Tell("内存净化完成",msg);
        }finally{
            purgeBtn.IsEnabled=true;
            purgeBtn.Content="净化内存";
        }
    }

    void InitHome(){
        purgeBtn=Btn("整理内存",CleanMemoryNow);record=Btn("帧率采样",Record);focus=Btn("开启专注",Focus);burst=Btn(Launch,Extreme);
        reports=Btn("对局报告",OpenReports);window=Btn("60 秒",TogglePeriod);
        replay=Btn("回看采样",()=>{reviewing=!reviewing;Refresh();});replay.Visibility=Visibility.Collapsed;
        quality=T("");subtitle=T("");gameReady=T("");notice=T("");sessionState=T("");
        quietNet=Toggle("网络对照",false);scanLease=Toggle("无线扫描对照",false);streamGuard=Toggle("Wi-Fi 对局保护",true);smartLimit=Toggle("上传保护");downloadGuard=Toggle("后台下载保护",false);yieldApps=Toggle("后台让出 CPU",true);memoryYield=Toggle("内存优先让路",true);ecoYield=Toggle("后台节能调度",false);allowSync=Toggle("对局内暂停同步");
        auto=Toggle("自动专注");fast=Toggle("高性能电源",true);wireless=Toggle("无线优先",true);gaming=Toggle("游戏模式",true);dvr=Toggle("关闭录像");
        LoadAuto();burstTune=burst;tuningFocus=focus;
        sysValue=T("");sysState=T("");sysNote=T("");sysStats=T("");sysFooter=T("");
        coreStatus=T("");heatStatus=T("");activity=T("");loadInfo=T("");
    }
    List<Sample> WindowData(int span){
        if(samples.Count==0)return new List<Sample>();
        long start=samples.Last().Tick-(long)span*System.Diagnostics.Stopwatch.Frequency;
        return samples.Where(x=>x.Tick>=start).ToList();
    }
    static string N(double v,string units,string fmt="0"){return v<0?"—":Plot.F(v,fmt)+units;}
    static string Load(Sample s){
        if(s.Free>=0&&(s.Free<1.5||s.Mem>=90))return "可用内存紧张";
        if(s.Cpu>90)return "CPU 负载较高";
        if(s.Gpu>94)return "GPU 接近满载";
        if(s.Cpu<0)return "等待有效数据";
        return s.Game?"对局进程运行中":"当前未运行游戏";
    }

    void Refresh(){
        if(samples.Count==0)return;
        if(recent.Count<2)reviewing=false;
        var hist=reviewing?recent:WindowData(period);
        Sample s=hist.Last();
        replay.Visibility=recent.Count>1&&capture==null?Visibility.Visible:Visibility.Collapsed;
        replay.Content=reviewing?"返回实时":"回看采样";
        net.Replay=sys.Replay=reviewing;
        window.Visibility=reviewing?Visibility.Collapsed:Visibility.Visible;
        if(netWindow!=null)netWindow.Visibility=window.Visibility;
        var view=hist.AsEnumerable().Reverse().TakeWhile(x=>x.Link==s.Link).Reverse().ToList();
        var a=new Summary(view.Select(x=>x.Net));
        string result=Summary.Read(view);
        netState.Text=result;sysState.Text=reviewing?"采样期间的设备负载":Load(s);
        HardwareCards(samples.Last());
        netValue.Text=N(reviewing?a.Avg:s.Net," ms");
        netNote.Text=(reviewing?"平均延迟":"公网延迟")+" · "+(s.Target==""?"暂停":s.Target)+"    薄荷绿为网关";
        netStats.Text="抖动 "+N(a.Jitter," ms","0.0")+"   ·   P95 "+N(a.P95," ms")+"   ·   未响应 "+(s.Target==""||s.Id==""?"—":(a.N-a.Good)+"/"+a.N);
        netFooter.Text="网关 "+N(s.Lan," ms")+"    ↑ "+TrafficPlot.Rate(s.Up)+"    ↓ "+TrafficPlot.Rate(s.Down);
        netFooter.ToolTip=netFooter.Text+"  "+s.Gateway;
        bool show=report!=null&&report.Fps>0,frame=hist.Any(i=>i.Worst>=0);
        sysValue.Text=show?N(report.Fps," FPS"):N(s.Cpu,"% CPU");
        sysNote.Text=frame?"每秒最慢帧  ·  薄荷绿为平均帧时间":"CPU 负载  ·  薄荷绿为 GPU 3D";
        sysStats.Text=show?"1% Low "+N(report.Low," FPS")+"    ·    峰值 "+N(report.Peak," FPS"):"GPU 3D "+N(s.Gpu,"%")+"    ·    内存 "+N(s.Mem,"%");
        sysFooter.Text=show?(capture==null?"上次采样均值":"正在采样")+"   ·   最佳 5 秒 "+N(report.BestFive," FPS"):hw.Video+"   ·   进入游戏后测帧";
        if(run!=null&&!reviewing){
            var f=run.Frames;
            sysState.Text=run.Seen?run.Source:"等待无畏契约";
            if(f.Count>0){
                sysValue.Text=N(f.Average," FPS","0.0");
                sysStats.Text="1% Low "+N(f.Low," FPS","0.0")+"   ·   最慢帧 "+N(f.Worst/1000.0," ms","0.0");
                sysFooter.Text="本局前台均值   ·   超过 8.33 ms 有 "+f.Slow+" 帧";
            }
        }else if(show&&report.Peak<0){
            sysStats.Text="1% Low "+N(report.Low," FPS")+"   ·   共 "+report.Count+" 帧";
            sysFooter.Text="上局前台平均帧率   ·   详见游戏报告";
        }
        foreach(var t in new[]{sysNote,netNote,sysFooter,netState,sysState})t.ToolTip=t.Text;
        net.Data=view;sys.Data=hist;
        net.Span=sys.Span=hist.Count<2?10:Math.Min(reviewing?90:period,Math.Max(10,10*(int)Math.Ceiling((hist.Last().Tick-hist.First().Tick)/(10.0*System.Diagnostics.Stopwatch.Frequency))));
        TrafficData(view,s);PaintLoss(view);net.InvalidateVisual();sys.InvalidateVisual();
        modeText.Text=samples.Last().Game?"无畏契约运行中":"未检测到游戏";
        subtitle.Text=reviewing?"采样回看    /    "+hist.First().Time.ToString("HH:mm:ss")+" – "+s.Time.ToString("HH:mm:ss")+(demo?"    /    示例数据":"    /    后台仍在监测"):(netOnly?"网络优化中   ·   ":extreme?"极限游戏模式运行中   ·   ":session.Active?"高性能专注中   ·   ":"")+s.Time.ToString("HH:mm:ss")+"   /   "+(s.Wifi?"Wi-Fi":s.Adapter==""?"离线":s.Adapter)+"   /   "+(demo?"示例数据":Power.AC?"已接交流电源":"电池供电");
        if(reviewing) {
            var worst=hist.Where(x=>x.Worst>0).OrderByDescending(x=>x.Worst).FirstOrDefault();
            if(worst!=null){
                string finding="最慢帧 "+N(worst.Worst," ms","0.0")+"   ·   "+worst.Time.ToString("HH:mm:ss")+" 同秒公网 "+N(worst.Net," ms")+"  /  网关 "+N(worst.Lan," ms")+"  /  上传 "+TrafficPlot.Rate(worst.Up);
                Note(finding+"   ·   同时出现不等于因果关系");
            }
            return;
        }
        quality.Text=result+"    ·    "+view.Count+" 次采样     "+(s.Target==""?"":s.Target);
    }

    void HardwareUI(){
        deviceText.Text=hw.Model;
        cpuText.Text=hw.Cpu.Replace("(R)","").Replace("(TM)","").Replace(" Processor","");
        gpuText.Text=hw.Gpu.Replace("NVIDIA GeForce ","").Replace(" Laptop GPU","");
        ramText.Text=hw.Memory;
        foreach(var t in new[]{deviceText,cpuText,gpuText,ramText})t.ToolTip=t.Text;
    }
}
}
