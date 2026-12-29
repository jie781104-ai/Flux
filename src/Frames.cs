using System;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
namespace Flux {
class Frame {
    public long Tick;
    public double Ms;
    public string Chain;public int Dropped=-1;
}
class FrameReport {
    public double Fps=-1,Low=-1,Peak=-1,BestFive=-1,Seconds;
    public int Count;
    public List<Frame> Main;
    public FrameReport(List<Frame> frames) {
        var primary=frames.GroupBy(x=>x.Chain).OrderByDescending(x=>x.Count()).FirstOrDefault();
        Main=primary==null?new List<Frame>():primary.OrderBy(x=>x.Tick).ToList();
        Count=Main.Count;
        if(Count<2)return;
        Seconds=Main.Sum(x=>x.Ms)/1000.0;
        Fps=1000/Main.Average(x=>x.Ms);
        if(Count>=100)Low=1000/Main.OrderByDescending(x=>x.Ms).Take((int)Math.Ceiling(Count*.01)).Average(x=>x.Ms);
        long hz=Stopwatch.Frequency;
        int a=0,b=0;
        for(int i=0;i<Count;i++){
            long t=Main[i].Tick;
            while(Main[a].Tick<=t-hz)a++;
            while(Main[b].Tick<=t-5*hz)b++;
            if(t-Main[0].Tick>=hz)Peak=Math.Max(Peak,i-a+1);
            if(t-Main[0].Tick>=5*hz)BestFive=Math.Max(BestFive,(i-b+1)/5.0);
        }
    }
    public void Align(List<Sample> samples) {
        int end=0;long hz=Stopwatch.Frequency;
        foreach(var s in samples) {
            long low=s.Tick-hz/2,high=s.Tick+hz/2;
            if(Main.Count==0||high<Main.First().Tick||low>Main.Last().Tick)continue;
            while(end<Main.Count&&Main[end].Tick<low)end++;
            int at=end;double total=0,worst=-1;
            while(at<Main.Count&&Main[at].Tick<high){worst=Math.Max(worst,Main[at].Ms);total+=Main[at].Ms;at++;}
            if(at>end){s.Worst=worst;s.Frame=total/(at-end);s.Fps=1000/s.Frame;}
        }
    }
}
class Capture {
    const string Hash="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
    static readonly string Tool=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PresentMon-2.6.1-x64.exe");
    readonly string session="Flux-"+Guid.NewGuid().ToString("N");
    List<Frame> frames=new List<Frame>();
    int q=-1,m=-1,c=-1,id=-1,drop=-1,mode=-1;
    volatile bool listening;
    EventWaitHandle remoteStop;
    public bool NeedPrivilege;
    public Action<string> Forward;
    public string Error="";
    public int Parsed;
    int[] starts,ends;
    string cachedChain,chainId,chainAddress;
    bool SameCell(string line,int column,string old){
        return old!=null&&ends[column]-starts[column]==old.Length&&String.CompareOrdinal(line,starts[column],old,0,old.Length)==0;
    }
    string Cell(string line,int col){return line.Substring(starts[col],ends[col]-starts[col]);}
    // Fast paths for PresentMon's ASCII QPC and fixed-decimal timings.
    // Keep the framework parser for signs, scientific notation and unusually precise inputs.
    bool TimeStamp(string text,out long ticks){
        int a=starts[q],b=ends[q];ticks=0;
        if(b<=a||b-a>18)return long.TryParse(Cell(text,q),out ticks);
        for(int i=a;i<b;i++){
            int d=text[i]-'0';
            if((uint)d>9)return long.TryParse(Cell(text,q),out ticks);
            ticks=ticks*10+d;
        }
        return true;
    }
    bool Millis(string text,out double value){
        int a=starts[m],b=ends[m],places=0;
        if(b>a&&b-a<=10){
            bool dot=false;long v=0;
            for(int i=a;i<b;i++){
                if(!dot&&text[i]=='.'){dot=true;continue;}
                int d=text[i]-'0';
                if((uint)d>9)goto fallback;
                v=v*10+d;
                if(dot&&++places>3)goto fallback;
            }
            value=v/(places==0?1.0:places==1?10.0:places==2?100.0:1000.0);
            return true;
        }
        fallback:
        return Double.TryParse(Cell(text,m),NumberStyles.Float,CultureInfo.InvariantCulture,out value);
    }
    bool UnknownMode(string text){
        int a=starts[mode],b=ends[mode];
        while(a<b&&Char.IsWhiteSpace(text[a]))a++;
        while(b>a&&Char.IsWhiteSpace(text[b-1]))b--;
        return b-a==7&&String.Compare(text,a,"Unknown",0,7,StringComparison.OrdinalIgnoreCase)==0;
    }
    public void Parse(string line) {
        if(String.IsNullOrEmpty(line))return;
        if((starts==null||line[0]=='A'||line[0]=='a'||Char.IsWhiteSpace(line[0]))&&line.IndexOf("MsBetweenPresents",StringComparison.OrdinalIgnoreCase)>=0) {
            var fields=line.Split(',').Select(x=>x.Trim().ToLowerInvariant()).ToList();
            q=fields.IndexOf("qpctime");m=fields.IndexOf("msbetweenpresents");
            c=fields.IndexOf("swapchainaddress");id=fields.IndexOf("processid");drop=fields.IndexOf("dropped");mode=fields.IndexOf("presentmode");
            starts=new int[fields.Count];ends=new int[fields.Count];return;
        }
        if(q<0||m<0||c<0||id<0)return;
        int columns=0,from=0;
        while(columns<starts.Length&&from<=line.Length){
            int to=line.IndexOf(',',from);if(to<0)to=line.Length;
            starts[columns]=from;ends[columns++]=to;from=to+1;
        }
        if(columns<=Math.Max(Math.Max(q,m),Math.Max(c,id)))return;
        long t;double ms;
        if(!TimeStamp(line,out t)||!Millis(line,out ms)||ms<=0||Double.IsInfinity(ms)||Double.IsNaN(ms))return;
        Interlocked.Increment(ref Parsed);
        int flag=-1;
        if(drop>=0&&drop<columns&&(mode<0||mode>=columns||!UnknownMode(line))){
            flag=SameCell(line,drop,"1")?1:SameCell(line,drop,"0")?0:-1;
        }
        if(!SameCell(line,id,chainId)||!SameCell(line,c,chainAddress)){
            chainId=Cell(line,id);chainAddress=Cell(line,c);cachedChain=chainId+"|"+chainAddress;
        }
        lock(frames)frames.Add(new Frame{Tick=t,Ms=ms,Chain=cachedChain,Dropped=flag});
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int id);
    // Only compare the foreground PID with the game. No mouse or key events.
    readonly List<Tuple<long,long>> foreground=new List<Tuple<long,long>>();
    long entered;
    int gamePid;
    Timer tracking;
    public void Track(){
        using(var self=Process.GetCurrentProcess())
        foreach(var p in Process.GetProcessesByName(Sensors.Game))using(p)try{
            if(p.SessionId==self.SessionId)gamePid=p.Id;
        }catch{}
        if(gamePid==0)throw new InvalidOperationException("未找到本次会话的游戏窗口。");
        tracking=new Timer(_=>CheckWindow(),null,0,150);
    }
    void CheckWindow(){
        lock(foreground){
            int id;GetWindowThreadProcessId(GetForegroundWindow(),out id);
            long now=Stopwatch.GetTimestamp();
            if(id==gamePid){
                if(entered==0)entered=now;
            }else if(entered>0){
                foreground.Add(Tuple.Create(entered,now-Stopwatch.Frequency/5));entered=0;
            }
        }
    }
    public bool GameAlive(){
        try{using(var p=Process.GetProcessById(gamePid))return !p.HasExited&&p.ProcessName.Equals(Sensors.Game,StringComparison.OrdinalIgnoreCase);}
        catch{return Sensors.Running(Sensors.Game);}
    }
    public void EndTracking(){if(tracking!=null)tracking.Dispose();}
    public static List<Frame> InGame(List<Frame> raw,List<Tuple<long,long>> spans){
        long hz=Stopwatch.Frequency;
        var kept=new List<Frame>(raw.Count);
        foreach(var frame in raw){
            long begin=frame.Tick-(long)(frame.Ms*hz/1000.0);
            for(int i=spans.Count-1;i>=0;i--){
                var span=spans[i];
                if(begin>=span.Item1+hz/2&&frame.Tick<=span.Item2){kept.Add(frame);break;}
            }
        }
        return kept;
    }
    // Drain only complete foreground intervals. Keep the final 250 ms for the next poll.
    public List<Frame> Drain(bool final){
        long now=Stopwatch.GetTimestamp(),end=now-(final?0:Stopwatch.Frequency/4);
        List<Frame> raw;
        lock(frames){
            int take=0;
            while(take<frames.Count&&frames[take].Tick<=end)take++;
            // Preserve report order if a delayed present follows a newer frame.
            int outOfOrder=take+1;
            while(outOfOrder<frames.Count&&frames[outOfOrder].Tick>end)outOfOrder++;
            if(outOfOrder>=frames.Count){
                raw=frames.GetRange(0,take);
                frames.RemoveRange(0,take);
            }else{
                raw=frames.Where(x=>x.Tick<=end).ToList();
                frames.RemoveAll(x=>x.Tick<=end);
            }
        }
        if(raw.Count==0)return raw;
        List<Tuple<long,long>> spans;
        lock(foreground){
            foreground.RemoveAll(x=>x.Item2<now-Stopwatch.Frequency*30);
            spans=foreground.ToList();
            if(entered>0)spans.Add(Tuple.Create(entered,end));
        }
        return PrimaryChain(InGame(raw,spans));
    }
    internal static List<Frame> PrimaryChain(List<Frame> rows){
        // The usual case is a single game swap chain. Keep stable tie ordering for mixed batches.
        for(int i=1;i<rows.Count;i++)if(rows[i].Chain!=rows[0].Chain)
            return rows.GroupBy(f=>f.Chain).OrderByDescending(g=>g.Count()).First().ToList();
        return rows;
    }
    public FrameReport Report(){
        List<Frame> raw;
        lock(frames)raw=new List<Frame>(frames);
        if(gamePid==0)return new FrameReport(raw);
        List<Tuple<long,long>> spans;
        lock(foreground){
            spans=foreground.ToList();
            if(entered>0)spans.Add(Tuple.Create(entered,Stopwatch.GetTimestamp()-Stopwatch.Frequency/5));
        }
        return new FrameReport(InGame(raw,spans));
    }
    static ProcessStartInfo StartInfo(string args) {
        using(var f=File.OpenRead(Tool))using(var sha=SHA256.Create())
            if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")!=Hash)throw new InvalidDataException("PresentMon 文件校验失败");
        return new ProcessStartInfo(Tool,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory};
    }
    public bool Streaming;
    public FrameReport Run(){
        var select=Streaming?" --process_id "+gamePid:" --process_name "+Sensors.Game+".exe";
        var duration=Streaming?" --terminate_on_proc_exit --timed 28800":" --timed 60";
        var info=StartInfo("--session_name "+session+select+" --output_stdout --v1_metrics --qpc_time --no_console_stats --no_track_gpu"+duration+" --terminate_after_timed");
        info.RedirectStandardOutput=info.RedirectStandardError=true;
        using(var p=new Process{StartInfo=info}) {
            p.OutputDataReceived+=(o,a)=>{
                if(Forward==null)Parse(a.Data);
                else if(a.Data!=null)try{Forward(a.Data);}catch(IOException){}
            };
            p.ErrorDataReceived+=(o,a)=>{if(!String.IsNullOrEmpty(a.Data)&&Error.Length<450)Error+=a.Data+" ";};
            try{p.Start();listening=true;p.BeginOutputReadLine();p.BeginErrorReadLine();p.WaitForExit();NeedPrivilege=p.ExitCode==6||Error.IndexOf("access denied",StringComparison.OrdinalIgnoreCase)>=0;}
            finally{listening=false;}
        }
        return Streaming?null:Report();
    }
    public FrameReport Elevated(){
        string token=Guid.NewGuid().ToString("N");
        Error="";
        using(var pipe=new NamedPipeServerStream("FluxFrame"+token,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous))
        using(var signal=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\FluxEnd"+token))
        using(var current=Process.GetCurrentProcess()){
            remoteStop=signal;
            try{
                var connecting=pipe.BeginWaitForConnection(null,null);
                var start=new ProcessStartInfo(current.MainModule.FileName,"--frames "+current.Id+" "+token){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
                using(var child=Process.Start(start)){
                    int waits=0;
                    while(!connecting.AsyncWaitHandle.WaitOne(100)){
                        if(child.HasExited||++waits>100){signal.Set();throw new IOException("未能连接采样进程");}
                    }
                    pipe.EndWaitForConnection(connecting);
                    using(var reader=new StreamReader(pipe)){
                        string row;
                        while((row=reader.ReadLine())!=null){
                            if(row.StartsWith("!"))Error=row.Substring(1);else Parse(row);
                        }
                    }
                }
            }finally{remoteStop=null;}
        }
        return Report();
    }
    public static int Serve(string[] args) {
        int id;Guid token;
        if(!Session.Admin||args.Length!=3||!Int32.TryParse(args[1],out id)||!Guid.TryParseExact(args[2],"N",out token))return 2;
        try{
            using(var parent=Process.GetProcessById(id))
            using(var end=EventWaitHandle.OpenExisting("Local\\FluxEnd"+args[2]))
            using(var pipe=new NamedPipeClientStream(".","FluxFrame"+args[2],PipeDirection.Out,PipeOptions.None,System.Security.Principal.TokenImpersonationLevel.Anonymous)){
                pipe.Connect(4000);
                using(var writer=new StreamWriter(pipe)){
                    writer.AutoFlush=true;
                    var source=new Capture{Forward=row=>writer.WriteLine(row)};
                    if(end.WaitOne(0)||parent.HasExited)return 1;
                    var work=Task.Run(()=>source.Run());
                    while(!work.Wait(200))if(parent.HasExited||end.WaitOne(0)){source.Stop();break;}
                    work.Wait();
                    if(source.Error!="")writer.WriteLine("!"+source.Error.Replace("\n"," "));
                }
            }
            return 0;
        }catch{return 3;}
    }
    public void Stop(){
        var signal=remoteStop;
        if(signal!=null){try{signal.Set();}catch(ObjectDisposedException){}return;}
        if(!listening)return;
        try{using(var p=Process.Start(StartInfo("--session_name "+session+" --terminate_existing_session")))p.WaitForExit(2000);}catch{ /* the recording is also time limited */ }
    }
}
}