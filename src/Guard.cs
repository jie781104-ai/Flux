using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Globalization;
namespace Flux {
// One UAC prompt per session. Parent sends no executable names or commands.
// The helper only returns counts, sampled timings and action receipts.
sealed class Guard {
    readonly string key=Guid.NewGuid().ToString("N");
    EventWaitHandle stop,congested,steady,boost,relieve,live,shortTest;
    public int ProbeMode;
    public void RequestProbe(){
        try{if(shortTest!=null&&ProbeMode>0)shortTest.Set();}catch(ObjectDisposedException){}
    }
    public void SetLive(bool yes){
        try{if(live==null)return;if(yes)live.Set();else{live.Reset();boost.Reset();steady.Reset();congested.Reset();shortTest.Reset();}}catch(ObjectDisposedException){}
    }
    public void RequestYield(){
        try{relieve.Set();}catch(ObjectDisposedException){}
    }
    public void RequestCpu(){
        try{boost.Set();}catch(ObjectDisposedException){}
    }
    public void Calm(bool value){
        try{if(value)steady.Set();else steady.Reset();}catch(ObjectDisposedException){}
    }
    public void Pressure(bool value){
        try{if(value)congested.Set();else congested.Reset();}catch(ObjectDisposedException){}
    }
    volatile bool ended;
    public bool AllowYield,QuietNetwork;
    public Task<int> Job;
    public void Begin(Action<string> receive,bool throttle,int forced,bool cpu){
        shortTest=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\FluxProbe"+key);
        live=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxInMap"+key);
        stop=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxGStop"+key);
        relieve=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxYield"+key);
        boost=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxCpu"+key);
        steady=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxStable"+key);
        congested=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\FluxLoss"+key);
        Job=Task.Run(()=>Listen(receive,throttle,forced,cpu));
    }
    public void Stop(){ended=true;try{stop.Set();}catch(ObjectDisposedException){}}
    int Listen(Action<string> receive,bool throttle,int forced,bool cpu){
        try{
            using(var me=Process.GetCurrentProcess())
            using(var pipe=new NamedPipeServerStream("FluxGuard"+key,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous)){
                var waiting=pipe.BeginWaitForConnection(null,null);
                if(ended)return 0;
                var args="--guard "+me.Id+" "+key+" "+(throttle?1:0)+" "+forced+" "+(cpu?1:0)+" "+(AllowYield?1:0)+" "+(QuietNetwork?1:0)+" "+ProbeMode;
                var info=new ProcessStartInfo(me.MainModule.FileName,args){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden,Verb="runas"};
                using(var child=Process.Start(info)){
                    if(child==null)return 2;
                    for(int i=0;!waiting.AsyncWaitHandle.WaitOne(120);i++){
                        if(child.HasExited)return child.ExitCode;
                        if(i>120){Stop();return 3;}
                    }
                    pipe.EndWaitForConnection(waiting);
                    using(var input=new StreamReader(pipe)){
                        string line;
                        while((line=input.ReadLine())!=null)receive(line);
                    }
                    return child.WaitForExit(5000)?child.ExitCode:4;
                }
            }
        }catch(System.ComponentModel.Win32Exception ex){return ex.NativeErrorCode==1223?1223:2;}
        catch{return 3;}
        finally{shortTest.Dispose();live.Dispose();stop.Dispose();congested.Dispose();steady.Dispose();boost.Dispose();relieve.Dispose();}
    }
    public static int Serve(string[] args){
        int pid,forced,probeMode;Guid token;
        if(!Session.Admin||args.Length!=9||!int.TryParse(args[8],out probeMode)||probeMode<0||probeMode>2||!int.TryParse(args[1],out pid)||!Guid.TryParseExact(args[2],"N",out token)
            ||!int.TryParse(args[4],out forced)||forced < -1||forced>=GameQos.Allowed.Length)return 2;
        try{
            using(var parent=Process.GetProcessById(pid))
            using(var me=Process.GetCurrentProcess())
            using(var shortTest=EventWaitHandle.OpenExisting("Local\\FluxProbe"+args[2]))
            using(var live=EventWaitHandle.OpenExisting("Local\\FluxInMap"+args[2]))
            using(var stop=EventWaitHandle.OpenExisting("Local\\FluxGStop"+args[2]))
            using(var relieve=EventWaitHandle.OpenExisting("Local\\FluxYield"+args[2]))
            using(var boost=EventWaitHandle.OpenExisting("Local\\FluxCpu"+args[2]))
            using(var calm=EventWaitHandle.OpenExisting("Local\\FluxStable"+args[2]))
            using(var risk=EventWaitHandle.OpenExisting("Local\\FluxLoss"+args[2]))
            using(var pipe=new NamedPipeClientStream(".","FluxGuard"+args[2],PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Anonymous)){
                if(parent.SessionId!=me.SessionId||parent.HasExited||!String.Equals(parent.MainModule.FileName,me.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 2;
                pipe.Connect(4000);
                using(var writer=new StreamWriter(pipe)){
                    writer.AutoFlush=true;
                    if(stop.WaitOne(0))return 0;
                    return Monitor(parent,stop,live,risk,calm,boost,relieve,writer,args[3]=="1",forced,args[5]=="1",args[6]=="1",args[7]=="1",shortTest,probeMode);
                }
            }
        }catch{return 3;}
    }
    static string AppName(string s){return s.Replace("|","").Replace(";","").Replace("\r","").Replace("\n","");}
    static void Frames(Capture cap,StreamWriter output,bool final){
        var data=cap.Drain(final);
        if(data.Count<1)return;
        int begin=0;
        for(int i=1;i<=data.Count;i++){
            if(i<data.Count&&Math.Abs((data[i].Tick-data[i-1].Tick)*1000.0/Stopwatch.Frequency-data[i].Ms)<5)continue;
            output.WriteLine(FrameBatch.Encode(data,begin,i));
            begin=i;
        }
    }
    static int Monitor(Process owner,EventWaitHandle stop,EventWaitHandle live,EventWaitHandle risk,EventWaitHandle calm,EventWaitHandle boost,EventWaitHandle relieve,StreamWriter output,bool throttle,int forced,bool cpuEnabled,bool allowYield,bool quiet,EventWaitHandle shortTest,int probeMode){
        if(quiet){forced=-1;throttle=false;}
        var yield=new YieldGroup();int iteration=0,checks=0;
        var meter=new NetworkMeter();var cpu=new CpuBoost();var qos=new GameQos();
        bool net=false,seen=false,good=true,samplerReported=false;
        Capture cap=null;Task work=null;Task<bool> apply=null;int idx=-1;bool easing=false,releasing=false;
        DateTime? gone=null;
        var recovery=new SamplerRecovery();
        var detailed=new FocusProbe();
        try{
            // The capture helper should yield to the foreground game, even on the first map.
            try{using(var self=Process.GetCurrentProcess())if(self.PriorityClass==ProcessPriorityClass.Normal)self.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
            output.WriteLine("A|管理员已授权");
            bool tuned=false;
            if(quiet)output.WriteLine("N|网络对照中，已暂停应用流量监测和上传保护");
            else try{meter.Start();net=true;output.WriteLine("N|应用流量监测中");}
            catch(Exception ex){output.WriteLine("N|无法统计应用流量  "+ex.Message);}
            var waitingGame=new ProcessScan();
            var tick=Stopwatch.StartNew();
            while(!owner.HasExited&&!stop.WaitOne(0)){
                bool playing;
                if(cap!=null)playing=cap.GameAlive();
                else{
                    int pid=waitingGame.Find(Sensors.Game+".exe");
                    playing=pid>=0?pid>0:Sensors.Running(Sensors.Game);
                    if(playing)waitingGame.Release();
                }
#if QA
                playing=playing||Sensors.Running("FluxWindowFixture");
#endif
                bool inMap=playing&&live.WaitOne(0);
                int foreground=inMap?YieldGroup.ForegroundGame():0;
                bool focused=foreground>0;
                if(!focused){risk.Reset();if(detailed.Started)detailed.Cancel();}
                if(probeMode!=0&&!detailed.Started&&shortTest.WaitOne(0)){
                    if(focused&&cap!=null&&foreground==cap.TrackedPid&&Power.AC){
                        detailed.Start(probeMode,foreground,()=>!stop.WaitOne(0)&&live.WaitOne(0)&&!owner.HasExited);
                    }else output.WriteLine("I|前台或采集状态变化，取消本局短测。");
                }
                if(detailed.Started){
                    string result=detailed.Take();if(result.Length>0)output.WriteLine("I|"+result);
                }
                if(net){
                    meter.SelectGame(foreground);
                    if(focused&&meter.LossChange()>0){meter.DiscardRates();output.WriteLine("Z|loss");}
                }
                if(!tuned&&focused&&cpuEnabled&&cap!=null&&boost.WaitOne(0)&&Power.AC){
                    tuned=true;boost.Reset();
                    try{output.WriteLine("C|"+cpu.Apply());}catch{output.WriteLine("C|处理器策略不可用");}
                    if(cpu.Verified)output.WriteLine("T|cpu");
                }
                if(allowYield&&relieve.WaitOne(0)){relieve.Reset();checks=4;}
                // Take a short series on demand. Don't enumerate processes every second forever.
                if(allowYield&&(checks>0||yield.Active&&(!inMap||iteration++%3==0))){
                    bool focus=focused;
                    checks=focus?Math.Max(0,checks-1):0;
                    string detail=yield.Tick(focus);
                    if(detail!=""){output.WriteLine("Y|"+detail);if(detail.Contains("已降低后台优先级")&&yield.Active)output.WriteLine("T|background");}
                }
                if(playing){
                    gone=null;
                    seen=true;
                    if(work==null&&recovery.Ready){
                        try{
                            cap=new Capture{Streaming=true};cap.Track();
                            var owned=cap;
                            recovery.Start();
                            samplerReported=false;
                            work=Task.Run(()=>owned.Run());
                            output.WriteLine("S|等待前台游戏画面");
                        }catch{if(cap!=null)cap.EndTracking();cap=null;recovery.Later();output.WriteLine("S|正在重新等待游戏前台");}
                    }
                }else if(seen){
                    if(!gone.HasValue)gone=DateTime.UtcNow;
                    if((DateTime.UtcNow-gone.Value).TotalSeconds>5)break;
                }
                if(work!=null){
                    if(!samplerReported&&cap.SamplerNote!=""){
                        samplerReported=true;output.WriteLine("P|"+cap.SamplerNote);
                    }
                    Frames(cap,output,false);
                    if(!work.IsCompleted&&recovery.Stalled(Volatile.Read(ref cap.Parsed),focused)){
                        output.WriteLine("S|前台画面流停顿，正在恢复采样");
                        cap.Stop();
                    }
                    if(work.IsCompleted){
                        if(work.IsFaulted)GC.KeepAlive(work.Exception);
                        cap.EndTracking();Frames(cap,output,true);
                        if(playing)output.WriteLine("H|采集流中断，等待重连");
                        output.WriteLine("P|本段呈现事件 "+cap.Parsed+" 条");
                        cap=null;work=null;recovery.Later();
                    }
                }
                if(apply!=null&&apply.IsCompleted){
                    output.WriteLine("Q|"+GameQos.Allowed[idx]+(apply.Result?(easing?(releasing?" 网络稳定且上传空闲 · 已撤销限速":" 网络恢复 · 已放宽至 "+qos.Rate(idx)):" 上传策略已验证 · "+qos.Rate(idx)):" 策略调整未验证，请核对"));
                    if(apply.Result)output.WriteLine(easing?"T|ease":"T|upload");
                    apply=null;
                }
                if(net&&meter.Fault!=""){output.WriteLine("N|"+meter.Fault);net=false;}
                var rows=net?meter.Take():new List<Flow>();
                if(net){
                    string udp=meter.DrainGame();
                    if(udp.Length>0)output.WriteLine(udp);
                    string v=meter.DrainFlow();
                    if(v.Length!=0)output.WriteLine(v);
                    output.WriteLine("R|@"+meter.WindowEnd+";"+String.Join(";",rows.Take(40).Select(r=>AppName(r.App)+"|"+(long)(r.Up*1000000)+"|"+(long)(r.Down*1000000)+"|"+(r.StaleUp?"1":"0")+(r.StaleDown?"1":"0"))));
                }
                if(playing&&apply==null&&!stop.WaitOne(0)){
                    int selected=-1;bool loss=focused&&risk.WaitOne(0);easing=releasing=false;
                    if(forced>=0&&Sensors.Running(GameQos.Allowed[forced])){selected=forced;forced=-1;qos.Pin(selected);loss=false;}
                    else if(throttle&&net){
                        if(!focused||!meter.ValidRate)qos.ClearSamples();
                        selected=qos.Relax(rows,!loss&&(!focused||calm.WaitOne(0)),out releasing);
                        easing=selected>=0;
                        if(!easing&&focused&&meter.ValidRate)selected=qos.Detect(rows,loss);
                    }
#if QA
                    if(selected>=0&&GameQos.Allowed[selected]!="FluxWindowFixture")selected=-1;
#endif
                    if(selected>=0){
                        idx=selected;
                        output.WriteLine("Q|正在处理 "+GameQos.Allowed[idx]+" 上传");
                        apply=Task.Run(()=>easing?qos.Ease(selected,releasing):qos.Apply(selected,loss));
                    }
                }
                if(stop.WaitOne(Math.Max(50,1000-(int)tick.ElapsedMilliseconds)))break;
                tick.Restart();
            }
        }finally{
            try{
                if(!detailed.End())good=false;
                string summary=detailed.Take();if(summary!="")output.WriteLine("I|"+summary);
            }catch{good=false;}
            try{string changed=yield.Tick(false);if(changed.Contains("未能恢复"))good=false;if(changed!="")output.WriteLine("Y|"+changed);}catch{good=false;}
            try{if(!cpu.Reset())good=false;}catch{good=false;}
            try{meter.Dispose();if(meter.StopCode!=0)good=false;if(meter.Lost!=0)output.WriteLine("Z|"+meter.Lost);}catch{good=false;}
            try{
                if(cap!=null){
                    cap.EndTracking();
                    if(work!=null&&!work.IsCompleted){
                        for(int a=0;a<3&&!work.IsCompleted;a++){cap.Stop();work.Wait(1200);}
                        if(!work.IsCompleted)good=false;
                    }
                    Frames(cap,output,true);
                    output.WriteLine("P|游戏呈现事件 "+cap.Parsed+" 条，统计仅保留前台有效帧");
                }
            }catch{good=false;}
            try{if(apply!=null)apply.Wait();}catch{good=false;}
            try{if(!qos.Reset())good=false;}catch{good=false;}
            try{output.WriteLine("E|"+(good?"已结束监测，处理器和临时限速策略已核对":"部分撤销结果未确认，请检查快照和临时限速")+"  ·  限速 "+qos.Applied.Count+" 项"+(meter.Lost>0?"  ·  网络事件有缺失":""));}catch{}
        }
        return good?0:5;
    }
}
}
