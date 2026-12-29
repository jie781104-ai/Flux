using System;
using System.IO;
using System.Windows;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
namespace Flux {
partial class Desktop {
    static int uiResult=1;
    async void CheckReplayUI(){
        try{
            for(int i=0;i<120&&!loadedUI;i++)await Task.Delay(100);
            if(!loadedUI)throw new Exception("No ready message");
            var ui=browser.CoreWebView2;
            await Task.Delay(2100);
            var trace=TraceStore.Recent("game");
            if(trace==null)throw new Exception("No replay");
            PresentStudy(trace,true);Switch(3);Publish();
            await Task.Delay(1200);
            var js=@"(()=>{const f=document.querySelector('main .feedbackBox'),button=document.querySelector('.fightList button');
                if(!f||!button)return document.body.innerText.slice(0,140);
                button.click();f.open=true;
                f.querySelector('input').click();
                return 'ok';})()";
            var result=await ui.ExecuteScriptAsync(js);
            if(result!="\"ok\"")throw new Exception(result);
            await Task.Delay(550);
            var summary=await ui.ExecuteScriptAsync(@"JSON.stringify({opening:!!document.querySelector('#opening'),peaks:document.querySelectorAll('.fightList button').length,selected:document.querySelectorAll('.fightList [aria-pressed=true]').length,form:document.querySelectorAll('main .fieldGrid select').length,sharing:document.querySelectorAll('main .sharingOpts').length,overflow:document.documentElement.scrollWidth-innerWidth})");
            File.WriteAllText("preview/result.log",summary);
            await ui.ExecuteScriptAsync("document.querySelector('.combat').scrollIntoView({block:'start',behavior:'instant'})");
            await Task.Delay(350);
            using(var stream=File.Create("preview/combat.png"))await ui.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            await ui.ExecuteScriptAsync("document.querySelector('main .feedbackBox').scrollIntoView({block:'center',behavior:'instant'})");
            await Task.Delay(350);
            using(var stream=File.Create("preview/form.png"))await ui.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            uiResult=0;
        }catch(Exception e){File.WriteAllText("preview/result.log",e.ToString());}finally{W.Close();}
    }
    [STAThread]public static int Main(){
        ReadOnlyMode=true;
        var app=new Application();var window=new Desktop(false);
        window.W.ShowActivated=false;window.W.ShowInTaskbar=false;
        window.W.WindowStartupLocation=WindowStartupLocation.Manual;
        window.W.Width=1080;window.W.Height=800;window.W.Left=-4000;window.W.Top=-4000;
        window.W.Loaded+=(o,e)=>window.CheckReplayUI();
        app.Run(window.W);return uiResult;
    }
}
}
