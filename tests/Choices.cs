using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
namespace Flux{
partial class Desktop{
    bool activeFixture;
    int restores;
    string FixtureRestore(){restores++;session.Active=false;return "Fixture restored";}
    object fakeChoice;
    List<string> sent=new List<string>();
    static int result=1;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    async Task Shot(string name){
        using(var stream=File.Create("preview/"+name+".png"))
            await browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
    }
    async void Exercise(){
        try{
            for(int i=0;i<100&&!loadedUI;i++)await Task.Delay(100);
            Check(loadedUI,"WebView2 ready");
            var finished=new PlayLog{Seen=true,Stopped=true,Authorized=true};
            Check(CleanExit(finished,0,false)&&!CleanExit(finished,0,true)&&!CleanExit(finished,5,false)&&!CleanExit(new PlayLog(),0,false),"guard receipt and game exit ordering");
            await Task.Delay(2300);
            timer.Stop();ReadOnlyMode=false;Publish();
            var ui=browser.CoreWebView2;
            Check(Preference(null,Receiver)==-1&&Preference("",Receiver)==0&&Preference("1:other",Receiver)==0&&Preference(null,"")==0,"unset, off, changed and missing endpoint");
            var list=Enumerable.Range(0,7200).Select(i=>new Sample{Tick=i,Id=i<7100?"a":"b"}).ToList();
            Check(RecentLink(list).SequenceEqual(list.AsEnumerable().Reverse().Take(30)),"long game window");
            list.Last().Id="c";Check(RecentLink(list).Count==1,"link change");
            list.Last().Id="b";
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<1000;i++)list.AsEnumerable().Reverse().Take(30).TakeWhile(s=>s.Link==list.Last().Link).ToList();
            Console.WriteLine("7200 rows legacy ms "+watch.Elapsed.TotalMilliseconds);watch.Restart();
            for(int i=0;i<1000;i++)RecentLink(list);
            Console.WriteLine("7200 rows new ms "+watch.Elapsed.TotalMilliseconds);
            await Task.Delay(350);
            await ui.ExecuteScriptAsync("document.querySelector('.launch').click()");
            await Task.Delay(750);
            await Shot("first91");
            Check(feedbackPrompt=="start"&&fakeChoice==null&&!eligibleSession,"manual gate before any changes");
            Check(await ui.ExecuteScriptAsync("!!document.querySelector('.choiceLine [role=switch][aria-checked=true],.choiceLine input:checked')")=="true","visible default on");
            await ui.ExecuteScriptAsync("document.querySelector('.choiceLine [role=switch],.choiceLine input').click()");
            await Task.Delay(300);
            await ui.ExecuteScriptAsync("Array.from(document.querySelectorAll('dialog button')).find(b=>/仅开启极限模式|Start without sharing/.test(b.innerText)).click()");
            await Task.Delay(380);
            Check(Object.Equals(fakeChoice,"")&&!eligibleSession,"visible off confirmation");
            BeginUltimate();BeginUltimate(true);
            Check(!eligibleSession&&feedbackPrompt=="","off persists through auto/manual start");
            fakeChoice=null;BeginUltimate(true);
            Check(!eligibleSession&&feedbackPrompt=="future","legacy unattended stays local");
            ResolvePrompt("future",1);
            Check(IsAutomatic()&&!eligibleSession,"no retroactive sharing");
            fakeChoice=null;DispatchLiquid("option:0:1");Check(feedbackPrompt=="auto","auto option gate");
            DispatchLiquid("feedbackChoice:-1:auto");Check(fakeChoice==null,"cancel");
            auto.IsChecked=false;DispatchLiquid("option:0:1");DispatchLiquid("feedbackChoice:1:auto");
            Check(auto.IsChecked==true&&IsAutomatic(),"auto choice");
            BeginUltimate(true);Check(eligibleSession,"future match authorized");
            fakeChoice=null;BeginUltimate();DispatchLiquid("feedbackChoice:1:start");
            Check(eligibleSession&&feedbackPrompt=="","manual authorization");
            var trace=new Trace();trace.Bins.Add(new Second{Index=12});
            study=trace;reportRevision=42;
            matchStats=new MatchStats{seconds=120,frames=12000,events=new[]{new Episode{at=12,worst=51,slow=2}}};
            var log=new PlayLog{Seen=true};
            ShareFinished(log);Publish();await Task.Delay(420);
            Check(pendingReport==42&&sent.Count==0,"stutter awaits optional label");
            await Shot("tag91");
            FinishPending(42,"ranked","warp");FinishPending(42,"unknown","unspecified");
            Check(sent.Count==1&&sent[0].Contains("warp")&&sent[0].Contains("ranked"),"one labeled submission");
            eligibleSession=true;ShareFinished(log);SavePreference(false);FinishPending(42,"unknown","unspecified");
            Check(sent.Count==1&&pendingReport<0,"opt-out cancels pending report");
            SavePreference(true);eligibleSession=true;ShareFinished(log);FinishPending(42,"unknown","unspecified");
            Check(sent.Count==2&&sent[1].Contains("\"auto\""),"untagged summary");
            eligibleSession=true;ShareFinished(log);ShareAction("{\"action\":\"skip\",\"revision\":42}");FinishPending(42,"unknown","unspecified");
            Check(sent.Count==2,"skip");
            eligibleSession=true;ShareFinished(log);reportRevision++;FinishPending(42,"unknown","unspecified");
            Check(sent.Count==2,"stale replay blocked");
            matchStats.events=new Episode[0];eligibleSession=true;ShareFinished(log);
            Check(sent.Count==3,"normal match auto");
            SavePreference(false);ResolvePrompt("start",1);Check(!IsAutomatic(),"stale confirm blocked");
            SavePreference(true);Publish();await Task.Delay(380);
            await ui.ExecuteScriptAsync("document.querySelector('button[aria-label=设置],button[aria-label=Settings]').click()");
            await Task.Delay(500);
            await ui.ExecuteScriptAsync("Array.from(document.querySelectorAll('[role=switch]')).find(x=>/^(赛后自动反馈|Automatic match feedback)$/.test(x.getAttribute('aria-label'))).click()");
            await Task.Delay(420);
            Check(!IsAutomatic(),"settings switch off");
            BeginUltimate(true);Check(!eligibleSession&&feedbackPrompt=="","settings off survives automatic entry");
            SavePreference(true);eligibleSession=true;reportRevision=50;
            matchStats.events=new[]{new Episode{at=12,worst=51,slow=2}};
            ShareFinished(log);await Task.Delay(30800);
            Check(sent.Count==4&&pendingReport<0,"30s expiry sends once");
            await ui.ExecuteScriptAsync("document.querySelector('dialog[open] .closeQuick')?.click()");
            await Task.Delay(420);
            StartReceipt("已应用  防休眠\n原已生效  Windows 游戏模式\n未应用  插电性能偏好",null);
            AddReceipt("CPU 性能偏好 32 → 0");Publish();await Task.Delay(450);
            Check(await ui.ExecuteScriptAsync("!document.querySelector('.runReceipt')")=="true","game focus never interrupted by receipt");
            activeFixture=true;Publish();await Task.Delay(850);
            Check(await ui.ExecuteScriptAsync("document.querySelectorAll('.runReceipt li').length===2 && document.querySelector('.runReceipt').innerText.includes('32 → 0')")=="true","foreground itemized receipt");
            await Shot("optimization10");
            await ui.ExecuteScriptAsync("document.querySelector('.runReceipt').closest('dialog').querySelector('button').click()");
            await Task.Delay(500);
            await ui.ExecuteScriptAsync("document.querySelector('button[aria-label=专注设置],button[aria-label=\"Focus Settings\"]').click()");
            await Task.Delay(500);
            await ui.ExecuteScriptAsync("Array.from(document.querySelectorAll('button')).find(x=>/查看全部|View all/.test(x.innerText)).click()");
            await Task.Delay(500);
            Check(await ui.ExecuteScriptAsync("!!document.querySelector('.runReceipt')")=="true","receipt can be reopened");
            await ui.ExecuteScriptAsync("document.querySelector('.runReceipt').closest('dialog').querySelector('button').click()");
            await Task.Delay(550);
            await ui.ExecuteScriptAsync("document.querySelector('button[aria-label=设置],button[aria-label=Settings]').click()");
            await Task.Delay(500);
            await ui.ExecuteScriptAsync("Array.from(document.querySelectorAll('button')).find(x=>/^(测试|Test)$/.test(x.innerText))?.click()");
            await Task.Delay(550);
            Check(await ui.ExecuteScriptAsync("!!document.querySelector('dialog[open] .wheelArea')")=="true","wheel test panel");
            await Shot("wheel102");
            await ui.ExecuteScriptAsync("document.querySelector('dialog[open] button')?.click()");
            await Task.Delay(500);
            Switch(1);Publish();await Task.Delay(1100);
            await ui.ExecuteScriptAsync("Array.from(document.querySelectorAll('button')).find(x=>/VPN/.test(x.innerText))?.click()");
            await Task.Delay(600);
            Check(await ui.ExecuteScriptAsync("!!document.querySelector('dialog[open] .regionStatus')")=="true","independent VPN dialog");
            await Shot("region11");
            var synthetic=run=new PlayLog{Quiet=true};
            session.Active=extreme=true;eligibleSession=true;
            synthetic.Live=true;synthetic.SceneId=3;
            Receive(synthetic,"T|cpu");Receive(synthetic,"S|帧率采样已停止");
            for(int i=0;i<8;i++)synthetic.Coach.Evaluate(new Adaptive.Window{Fps=i<2?830:150,Low=i<2?400:85,Kind="CPU 竞争风险",Hot=90,Gpu=35,Free=5});
            await Task.Delay(400);
            Check(restores==0&&eligibleSession&&extreme&&run==synthetic&&session.Active,"no automatic rollback on frame loss or stutter");
            Restore();await Task.Delay(550);
            Check(restores==1&&!extreme&&run==null&&receiptState.Contains("专注结束"),"manual restore is still available");
            result=0;
        }catch(Exception e){Console.WriteLine(e);}finally{ReadOnlyMode=true;W.Close();}
    }
    [STAThread]public static int Main(){
        Sensors.ProbeGame=true; // Use only the test fixture for simulated game exit.
        ReadOnlyMode=true;
        var app=new Application();var window=new Desktop(false);
        window.W.ShowActivated=false;window.W.ShowInTaskbar=false;
        window.W.WindowStartupLocation=WindowStartupLocation.Manual;
        window.W.Width=1050;window.W.Height=740;window.W.Left=-4000;window.W.Top=-4000;
        window.W.Loaded+=(o,e)=>window.Exercise();
        app.Run(window.W);return result;
    }
}
}
