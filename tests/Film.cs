using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Web.WebView2.Core;
namespace Flux{
partial class Desktop{
    string movieFolder;
    Stopwatch time;
    CoreWebView2 movie;
    int frames;
    bool pressed;
    Point mouseAt;
    void LogMovie(string line){
        File.AppendAllText(movieFolder+"/timeline.log",(time==null?"-":time.ElapsedMilliseconds.ToString())+" "+line+"\n");
    }
    string Part(string text,string token,char stop){
        int begin=text.IndexOf(token,StringComparison.Ordinal)+token.Length;
        return text.Substring(begin,text.IndexOf(stop,begin)-begin);
    }
    void ReceiveImage(object sender,CoreWebView2DevToolsProtocolEventReceivedEventArgs e){
        try{
            string json=e.ParameterObjectAsJson;
            string id=Part(json,"\"sessionId\":",'}').Split(',')[0];
            var ack=movie.CallDevToolsProtocolMethodAsync("Page.screencastFrameAck","{\"sessionId\":"+id+"}");
            string stamp=Part(json,"\"timestamp\":",'}').Split(',')[0];
            var bytes=Convert.FromBase64String(Part(json,"\"data\":\"",'"'));
            string file=String.Format("{0:D5}.jpg",frames++);
            File.WriteAllBytes(movieFolder+"/"+file,bytes);
            File.AppendAllText(movieFolder+"/timestamps.txt",file+" "+stamp+"\n");
        }catch(Exception ex){if(frames<2)LogMovie(ex.Message);}
    }
    async Task<Point> FindPosition(string selector,double dx=.5,double dy=.5){
        var js="(()=>{const e=document.querySelector("+serializer.Serialize(selector)+"); if(!e)return null;const b=e.getBoundingClientRect();return [b.x,b.y,b.width,b.height]})()";
        var result=serializer.Deserialize<double[]>(await movie.ExecuteScriptAsync(js));
        if(result==null)throw new Exception("Missing control: "+selector);
        return new Point(result[0]+result[2]*dx,result[1]+result[3]*dy);
    }
    Task InputAt(string type, Point pos){
        mouseAt=pos;
        return movie.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            serializer.Serialize(new{type,x=pos.X,y=pos.Y,button=pressed||type=="mouseReleased"?"left":"none",
                buttons=pressed?1:0,clickCount=type=="mouseMoved"?0:1}));
    }
    async Task Hold(bool down,int ms){
        pressed=down;
        await InputAt(down?"mousePressed":"mouseReleased",mouseAt);LogMovie(down?"down":"up");
        await Task.Delay(ms);
    }
    async Task Move(Point dest,int ms,double arc=0){
        Point first=mouseAt;
        var start=Stopwatch.StartNew();
        do {
            double a=Math.Min(1,start.Elapsed.TotalMilliseconds/ms);
            double f=a*a*(3-2*a);
            await InputAt("mouseMoved",new Point(first.X+(dest.X-first.X)*f,first.Y+(dest.Y-first.Y)*f+Math.Sin(Math.PI*f)*arc));
            if(a>=1)break;
            await Task.Delay(6);
        }while(true);
    }
    async Task Hit(string selector,int wait){
        LogMovie(selector);
        await Move(await FindPosition(selector),420,-12);await Hold(true,125);await Hold(false,wait);
    }
    async Task EscapeMovie(){
        await movie.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyDown\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
        await movie.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyUp\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
        await Task.Delay(605);
    }
    async void Film(){
        movieFolder=Environment.GetEnvironmentVariable("FLUX_MOVIE_FOLDER");
        try{
            LogMovie("start");
            for(int i=0;i<100&&!loadedUI;i++)await Task.Delay(100);
            if(!loadedUI)throw new Exception("UI not ready");
            movie=browser.CoreWebView2;
            await movie.ExecuteScriptAsync("if(document.querySelector('.app')?.dataset.tone!=='orange')document.querySelector('.colorTray button')?.click()");
            await movie.ExecuteScriptAsync("if(document.documentElement.dataset.theme==='dark')document.querySelector('.theme').click()");
            int warm=Int32.Parse(Environment.GetEnvironmentVariable("FLUX_FILM_SECONDS"));
            while(samples.Count<warm)await Task.Delay(250);
            LogMovie("warm: "+samples.Count);
            await movie.ExecuteScriptAsync(@"(()=>{
              const privacy=document.createElement('style');privacy.textContent='.wifiRow:nth-of-type(2) span,.wifiRow:nth-of-type(3) span,.wifiRow:nth-of-type(5) span{filter:blur(7px)}';document.head.append(privacy);
              window.paints=[];window.lifts=[];
              const probe=t=>{window.paints.push(performance.now());requestAnimationFrame(probe)};requestAnimationFrame(probe);
              addEventListener('pointerup',()=>window.lifts.push(performance.now()),true);
              const dot=document.createElement('div');dot.style.cssText='position:fixed;left:0;top:0;pointer-events:none;z-index:999;width:13px;height:13px;border-radius:50%;border:1.35px solid white;background:#1d203c77;box-shadow:0 0 0 1px #34446659,0 2px 5px #10234142;transition:scale .14s,background .2s;translate:-50% -50%;opacity:0';
              document.body.append(dot);
              addEventListener('pointermove',e=>{dot.style.left=e.clientX+'px';dot.style.top=e.clientY+'px';dot.style.opacity=1},true);
              addEventListener('pointerdown',()=>{dot.style.scale=1.49;dot.style.background='#77aaff36'},true);
              addEventListener('pointerup',()=>{dot.style.scale=1;dot.style.background='#1d203c77'},true)
            })()");
            await movie.CallDevToolsProtocolMethodAsync("Page.enable","{}");
            if(Environment.GetEnvironmentVariable("FLUX_SMOOTH")=="1"){
                time=Stopwatch.StartNew();
                await movie.ExecuteScriptAsync(@"(()=>{
                  window.testAge=performance.now();
                  addEventListener('click',()=>window.testAge=performance.now(),true);
                  window.gaps=()=>{
                    const x=paints.map((t,i)=>i>0&&t>=testAge&&t<testAge+580?t-paints[i-1]:0).filter(Boolean).sort((a,b)=>a-b);
                    return {n:x.length,p95:Math.round(x[Math.floor(.95*x.length)]),max:Math.round(x.at(-1)),slow:x.filter(t=>t>25).length};
                  }
                })()");
                mouseAt=new Point(240,150);
                foreach(string viewMode in new[]{"window","max","full"}){
                    if(viewMode=="max")W.WindowState=WindowState.Maximized;
                    if(viewMode=="full")FullScreen();
                    await Task.Delay(860);
                    LogMovie("view "+viewMode+" "+await movie.ExecuteScriptAsync("[innerWidth,innerHeight,devicePixelRatio]"));
                    foreach(string sel in new[]{".colorKey",".colorKey",".quick button",".mast button:is([aria-label='设置'],[aria-label='Settings'])",".mast [aria-haspopup=menu]"}){
                        await Hit(sel,655);
                        LogMovie("metric "+viewMode+" "+sel.Split(' ')[0]+" "+await movie.ExecuteScriptAsync("gaps()"));
                        await EscapeMovie();
                    }
                }
                LogMovie("done motion");return;
            }
            await movie.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride","{\"width\":1240,\"height\":852,\"deviceScaleFactor\":1.0,\"mobile\":false}");
            if(Environment.GetEnvironmentVariable("FLUX_MEASURE_ONLY")=="1"){
                await Task.Delay(450);
                time=Stopwatch.StartNew();
                await movie.ExecuteScriptAsync(@"(()=>{
                  window.longFrames=[];
                  if(PerformanceObserver.supportedEntryTypes.includes('long-animation-frame')){
                    new PerformanceObserver(l=>l.getEntries().forEach(f=>longFrames.push([Math.round(f.duration),Math.round(f.blockingDuration),Math.round(f.startTime+f.duration-f.styleAndLayoutStart)]))).observe({type:'long-animation-frame'});
                  }
                })()");
                var tab=new Point[4];
                for(int i=0;i<4;i++)tab[i]=await FindPosition(".dockRow button:nth-child("+(i+1)+")");
                mouseAt=tab[0];
                if(Environment.GetEnvironmentVariable("FLUX_PANELS")=="1"){
                    await movie.ExecuteScriptAsync(@"(()=>{
                      window.entered=0;
                      document.addEventListener('click',()=>window.entered=performance.now(),true);
                      window.inspectPane=()=>{
                        const dt=paints.map((t,i)=>i&&t>=entered&&t<entered+500?t-paints[i-1]:0).filter(Boolean)
                        const panel=document.querySelector('dialog[open] .quickCard,dialog[open] .lg-modal-card,[role=menu]');
                        return [panel?.textContent.slice(0,12),Math.round(paints.find(t=>t>=entered)-entered),dt.length,Math.round(Math.max(...dt)),dt.filter(v=>v>24).map(Math.round),longFrames.splice(0)];
                      };
                    })()");
                    for(int cycle=0;cycle<3;cycle++){
                        foreach(string sel in new[]{".quick button",".mast button:is([aria-label='设置'],[aria-label='Settings'])",".mast [aria-haspopup=menu]"}){
                            await Hit(sel,620);
                            LogMovie("panel "+await movie.ExecuteScriptAsync("inspectPane()"));
                            await EscapeMovie();
                            LogMovie("closed "+await movie.ExecuteScriptAsync("!document.querySelector('dialog[open],[role=menu]')"));
                        }
                    }
                    LogMovie("done panels");return;
                }
                foreach(int i in new[]{1,0,1,0,2,0,3,0,1,0,2,3,0}){
                    await Hold(true,140);
                    await Move(new Point(tab[i].X-10,tab[i].Y),328,4);
                    await Hold(false,620);
                    LogMovie("tab "+i+" "+await movie.ExecuteScriptAsync(@"(()=>{
                      const u=lifts.at(-1);
                      const intervals=paints.map((t,i)=>i>0&&t>=u&&t<u+410?t-paints[i-1]:0).filter(Boolean);
                      return [document.querySelector('h1')?.innerText,intervals.length,Math.round(Math.max(...intervals)),longFrames.splice(0)];
                    })()"));
                }
                LogMovie("done measurements");
                return;
            }
            var source=movie.GetDevToolsProtocolEventReceiver("Page.screencastFrame");
            source.DevToolsProtocolEventReceived+=ReceiveImage;
            time=Stopwatch.StartNew();
            await movie.CallDevToolsProtocolMethodAsync("Page.startScreencast","{\"format\":\"jpeg\",\"quality\":92,\"maxWidth\":1240,\"maxHeight\":852,\"everyNthFrame\":1}");
            await Task.Delay(1500);
            var home=await FindPosition(".dockRow button",.70,.65);
            var net=await FindPosition(".dockRow button:nth-child(2)",.70,.65);
            var check=await FindPosition(".dockRow button:nth-child(3)",.70,.65);
            var end=await FindPosition(".dockRow button:nth-child(4)",.70,.65);
            mouseAt=new Point(home.X-95,home.Y-23);

            if(Environment.GetEnvironmentVariable("FLUX_PANELS")=="1"){
                await Hit(".quick button",1370);
                await Hit("dialog[open] .closeQuick",480);
                await Hit(".mast button:is([aria-label='设置'],[aria-label='Settings'])",1320);
                await Hit("dialog[open] .closeQuick",470);
                await Hit(".mast [aria-haspopup=menu]",1140);
                await EscapeMovie();
                await Hit(".colorKey",880);
                await Hit(".colorTray button:nth-child(3)",900);
                await EscapeMovie();
                await Hit(".theme",800);
                await Hit(".quick button",1240);
                await EscapeMovie();
                await Hit(".mast button:is([aria-label='设置'],[aria-label='Settings'])",1160);
                await EscapeMovie();
                await Hit(".mast [aria-haspopup=menu]",1180);
                await EscapeMovie();
                await Task.Delay(570);
                await movie.CallDevToolsProtocolMethodAsync("Page.stopScreencast","{}");
                source.DevToolsProtocolEventReceived-=ReceiveImage;
                LogMovie("done panels "+frames+" samples "+samples.Count+" readOnly "+ReadOnlyMode);
                return;
            }
            LogMovie("record "+home+" "+end);await Task.Delay(950);
            await Move(home,450);await Hold(true,440);
            await Move(end,500,-12);await Task.Delay(90);await Move(home,355,9);
            await Move(check,420,-11);await Move(new Point(net.X-17,net.Y),190,4);
            await Hold(false,1170);
            LogMovie("tab "+await movie.ExecuteScriptAsync("document.querySelector('h1').textContent"));
            await Hold(true,290);await Move(end,320,-7);await Task.Delay(140);await Move(new Point(home.X-17,home.Y),320,7);
            await Hold(false,860);
            if(warm>6){
                LogMovie("curves "+samples.Count);
                await Task.Delay(2700);
                var chart=await FindPosition(".scopePlot",.80,.40);
                await Move(chart,505,-8);await Move(await FindPosition(".scopePlot",.49,.50),850);
                await Hold(true,70);await Hold(false,1100);
                await Hit(".scopetools button",950);
                await Hit(".theme",1050);
                await Move(home,570,10);await Hold(true,460);
                await Move(end,420,-9);await Move(net,475,8);await Move(check,225,-7);await Move(new Point(home.X-15,home.Y),310,6);
                await Hold(false,870);
                await Hit(".quick button",1140);
                LogMovie("focus "+await movie.ExecuteScriptAsync("document.querySelector('.modeState')?.innerText"));
                await EscapeMovie();
                await Hit(".colorKey",990);
                await Hit(".colorTray .tints button:nth-child(3)",1650);
                await EscapeMovie();
                await Hit(".theme",880);
                await Hit(".colorKey",1070);
                await Hit(".colorTray .tints button:nth-child(2)",780);
                await Hit(".colorTray .tints button:nth-child(4)",780);
                await Hit(".colorTray .tints button:nth-child(5)",780);
                await Hit(".colorTray .tints button:nth-child(6)",780);
                await Hit(".colorTray .tints button:nth-child(7)",780);
                await Hit(".colorTray .tints button:first-child",940);
                await EscapeMovie();
                await Hit(".airCard .diagnose",730);
                for(int n=0;n<75&&testingWifi;n++)await Task.Delay(100);
                LogMovie("wifi "+(wirelessReport==null?"none":wirelessReport.code));
                await Task.Delay(2000);
                await EscapeMovie();await Move(new Point(home.X-105,home.Y),620);await Task.Delay(1300);
            }
            LogMovie("releaseMaxMs "+await movie.ExecuteScriptAsync("window.lifts.slice(0,2).map(u=>Math.max(...window.paints.map((t,i)=>i>0&&t>u&&t<u+400?t-window.paints[i-1]:0)))"));
            await movie.CallDevToolsProtocolMethodAsync("Page.stopScreencast","{}");
            source.DevToolsProtocolEventReceived-=ReceiveImage;
            LogMovie("done "+frames+" samples "+samples.Count+" readOnly "+ReadOnlyMode);
        }catch(Exception ex){LogMovie(ex.ToString());}
        finally{W.Close();}
    }
    [STAThread]public static int FilmMain(){
        ReadOnlyMode=true;
        var app=new Application();
        var host=new Desktop(false);
        host.W.ShowActivated=false;host.W.ShowInTaskbar=false;
        host.W.WindowStartupLocation=WindowStartupLocation.Manual;
        host.W.Width=1268;host.W.Height=904;
        host.W.Left=-4000;host.W.Top=-4000;
        if(Environment.GetEnvironmentVariable("FLUX_SMOOTH")=="1"){
            host.W.Width=960;host.W.Height=672;host.W.Left=65;host.W.Top=46;
        }
        host.W.Loaded+=(o,e)=>host.Film();
        return app.Run(host.W);
    }
}
class FilmCheck{
    [STAThread]public static int Main(){return Desktop.FilmMain();}
}
}
