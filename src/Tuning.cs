using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Flux {
class DnsBench {
    public static readonly string[] Targets={"1.1.1.1","8.8.8.8","223.5.5.5","119.29.29.29"};
    static double Probe(string ip) {
        using(var udp=new UdpClient(AddressFamily.InterNetwork)){
            udp.Client.ReceiveTimeout=1200;udp.Connect(IPAddress.Parse(ip),53);
            byte[] q={0,0,1,0,0,1,0,0,0,0,0,0,12,112,108,97,121,118,97,108,111,114,97,110,116,3,99,111,109,0,0,1,0,1};
            var nonce=Guid.NewGuid().ToByteArray();q[0]=nonce[0];q[1]=nonce[1];
            var timer=Stopwatch.StartNew();udp.Send(q,q.Length);
            IPEndPoint peer=null;var answer=udp.Receive(ref peer);timer.Stop();
            if(answer.Length<q.Length||answer[0]!=q[0]||answer[1]!=q[1]||(answer[2]&128)==0||(answer[3]&15)!=0||(answer[6]+answer[7])==0)return -1;
            return timer.Elapsed.TotalMilliseconds;
        }
    }
    public static string Measure(string ip) {
        var times=new List<double>();
        for(int i=0;i<3;i++)try{var t=Probe(ip);if(t>=0)times.Add(t);}catch(SocketException){}catch(UnauthorizedAccessException){}
        times.Sort();
        return ip+"    "+(times.Count==0?"无响应":Plot.F(times.Average(),"0.0")+" ms（"+times.Count+"/3）");
    }
}

partial class Desktop {
    TextBlock quality,comparison,notice,dnsInfo,sessionState,limitInfo;
    CheckBox auto,fast,wireless,dvr,gaming;
    Button limitButton,compareButton,dnsButton;
    ComboBox choice,limitApp;
    string target=DnsBench.Targets[0];
    List<Sample> before;
    UploadLimit limit;
    bool starting,netOnly;
    TextBlock netResult;
    Button networkOptimize;
    DateTime retestAfter;
    string networkAction,networkLink;
    bool networkWarning;
    CheckBox limitOnOptimize;

    void FinishNetwork(string summary,bool warning){
        networkAction=summary;networkWarning=warning;
        string title=warning?"网络检查完成，部分设置未应用":"网络优化已就绪，可以开始游戏了";
        string note=before==null?"没有足够的优化前样本，仅显示设置结果。":"正在后台复测，约 34 秒后自动输出延迟对比。";
        netResult.Text=title+"\n"+summary+"\n"+note;
        Tell(title,summary+"\n"+note,warning);
        networkOptimize.Content="重新检查网络";
        if(before!=null){
            retestAfter=DateTime.UtcNow.AddSeconds(34);
            networkOptimize.IsEnabled=compareButton.IsEnabled=false;
            comparison.Text="之前    "+Segment(before)+"\n后台复测中…";
        }
    }

    void NetworkOptimize(){
        if(demo||starting||retestAfter!=DateTime.MinValue)return;
        if(trial!=null){Note("请先完成校准。");return;}
        if(!session.Active&&Session.Pending){Tell("请先恢复上次的设置","可在设置中点击立即恢复。",true);return;}
        if(samples.Count==0||samples.Last().Id==""){Tell("未找到可用网卡","请连接网络后重试。",true);return;}
        var s=samples.Last();
        ResetComparison();
        if(s.Target!=""&&s.Target==target)Compare();
        networkLink=s.Link;
        string result;
        try{result=s.Wifi&&wireless.IsChecked==true?session.Wireless():(s.Wifi?"Wi-Fi 性能优先开关已关闭，沿用原设置":"当前为有线/非 Wi-Fi 连接，无需无线省电干预");}
        catch(Exception e){Tell("无线优化未完成",e.Message,true);return;}
        bool warning=s.Wifi&&wireless.IsChecked==true&&result!="无线已处于最高性能"&&result!="无线性能优先已验证";
        if(result=="无线已处于最高性能")result="Wi-Fi 已是最高性能，无需重复修改";
        if(result=="无线性能优先已验证")result="已将插电时的 Wi-Fi 策略调至最高性能";
        bool running=limitApp.SelectedIndex>=0&&Sensors.Running(System.IO.Path.GetFileNameWithoutExtension(UploadLimit.Apps[limitApp.SelectedIndex]));
        bool useLimit=limitOnOptimize.IsChecked==true&&running&&(limit==null||!limit.Active);
        if(!session.Active&&(Session.Pending||useLimit)){
            session.Active=true;session.Seen=s.Game;netOnly=true;
            sessionState.Text="仅网络优化中，退游、恢复或退出 Flux 时撤回。";
        }
        if(useLimit){
            networkAction=result;networkWarning=warning;
            netResult.Text=result+"。正在请求限速权限…";
            Tell("正在应用网络优化",netResult.Text);
            ApplyLimit(true);return;
        }
        result+=limit!=null&&limit.Active?"。已有上传限速策略。":limitOnOptimize.IsChecked!=true?"。上传限速未启用。":"。所选程序未运行，跳过限速。";
        FinishNetwork(result,warning);
    }

    void AutoCompare(){
        if(retestAfter==DateTime.MinValue)return;
        if(samples.Last().Link!=networkLink){
            ResetComparison();netResult.Text="网络已切换，已停止对比。";
            Tell("已停止复测",netResult.Text,true);return;
        }
        int left=(int)Math.Ceiling((retestAfter-DateTime.UtcNow).TotalSeconds);
        if(left>0){networkOptimize.Content="复测中 "+left+" 秒";return;}
        retestAfter=DateTime.MinValue;
        networkOptimize.IsEnabled=compareButton.IsEnabled=true;
        networkOptimize.Content="重新检查网络";
        Compare();
        bool ok=comparison.Text.Contains("P95 变化");
        netResult.Text=networkAction+"\n"+(ok?"复测完成，结果见下方。":"本次有效回包不足，未得出对比结果。");
        if(page==1)Tell(ok?"网络复测完成":"复测数据不足",networkAction+"\n"+comparison.Text,!ok||networkWarning);
    }

    ComboBox Picker(string label,string[] opts) {
        var box=new ComboBox{ItemsSource=opts,SelectedIndex=0,Width=168,Height=34,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,3,9,3),Foreground=System.Windows.Media.Brushes.Black,Background=System.Windows.Media.Brushes.White};
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        return box;
    }

    void InitNetwork(){
        netWindow=Btn("60 秒",TogglePeriod);networkOptimize=Btn("优化网络",NetworkOptimize);
        netValue=T("");netState=T("");netNote=T("");netStats=T("");netFooter=T("");
        downNow=T("");upNow=T("");downDetails=T("");upDetails=T("");source=T("");totalVolumeText=T("");
        linkMetrics=T("");linkAdvice=T("");linkState=T("");lossTitle=T("");lossDetail=T("");lossAdvice=T("");
        guardState=T("极限模式下可查看应用流量。");netGuard=T("");topUp=T("");topDown=T("");
        choice=Picker("公网探测节点",DnsBench.Targets.Concat(new[]{"暂停探测"}).ToArray());
        choice.SelectionChanged+=(o,e)=>{
            target=choice.SelectedIndex==4?"":(string)choice.SelectedItem;
            ResetComparison();Note(target==""?"已暂停 ICMP 探测":"已切换探测节点，仅影响测量目标");
        };
        compareButton=Btn("记录基线",Compare,true);
        comparison=Wrap("先记录最近 30 秒基线。调整网络或限速后，在相同场景下再测 30 秒对比 P95 与抖动。");
        limitApp=Picker("限制上传的应用",UploadLimit.Apps);
        limitButton=Btn("临时限速",Limit);
        limitInfo=Wrap("对抢占带宽的后台下载器创建临时 Windows NetQos 1 Mbps 出站策略，退游或结束专注时自动移除。");
        dnsButton=Btn("并发测速",DNS);
        dnsInfo=Wrap("并发向 1.1.1.1 / 8.8.8.8 / 223.5.5.5 / 119.29.29.29 查询三次 playvalorant.com，纯测速不篡改路由。");
        netResult=Wrap("点击右上角「一键优化网络」应用无线最高性能策略并自动记录 30 秒基线，约 34 秒后输出前后延迟对比。");
        limitOnOptimize=Toggle("同时限制所选程序上传");

        netResult.Text="";
    }
    void ResetComparison(){
        if(retestAfter!=DateTime.MinValue){netResult.Text="已停止复测。"+networkAction;networkOptimize.IsEnabled=true;networkOptimize.Content="重新检查网络";compareButton.IsEnabled=true;Tell("已停止复测",netResult.Text);}
        retestAfter=DateTime.MinValue;before=null;compareButton.Content="记录基线";comparison.Text="在同一网络、同一节点上对比两段连续 30 秒的有效采样。";
    }
    static string Segment(List<Sample> rows){
        var s=new Summary(rows.Select(x=>x.Net));
        return "P95 "+N(s.P95," ms")+"   抖动 "+N(s.Jitter," ms","0.0")+"   缺失 "+(s.N-s.Good)+"/"+s.N;
    }
    void Compare(){
        var s=WindowData(30);
        if(s.Count<2||s.Last().Target==""||s.Last().Id==""){Note("需要启用公网探测并联网");return;}
        if(s.Count<26||s.Any(x=>x.Link!=s.Last().Link)||s.Count(x=>x.Net>=0)<10||
            (s.Last().Time-s.First().Time).TotalSeconds<27) {comparison.Text="请保持同一节点采样约 30 秒，并确保至少有 10 次有效回包。";return;}
        if(before==null) {
            before=s;comparison.Text="基线    "+Segment(s)+"\n调整后等待 30 秒，再点击对比。";compareButton.Content="对比结果";return;
        }
        if(before.Last().Link!=s.Last().Link){ResetComparison();Note("网络已切换，请重新记录基线");return;}
        if(before.Last().Tick>=s.First().Tick){comparison.Text="基线    "+Segment(before)+"\n两段采样不能重叠，请稍后再试。";return;}
        var a=new Summary(before.Select(x=>x.Net));var b=new Summary(s.Select(x=>x.Net));
        comparison.Text="基线    "+Segment(before)+"\n现在    "+Segment(s)+"\nP95 变化 "+(b.P95-a.P95).ToString("+0;-0;0")+" ms，仅供对照。";
    }
    async void DNS(){
        dnsButton.IsEnabled=false;dnsInfo.Text="正在并发比较四个 DNS 节点的响应耗时…";
        try{
            var times=await Task.WhenAll(DnsBench.Targets.Select(ip=>Task.Run(()=>DnsBench.Measure(ip))));
            dnsInfo.Text="有效响应均值    ·    "+String.Join("     ",times);Tell("DNS 测速完成",dnsInfo.Text);
        }catch(Exception ex){dnsInfo.Text="测速失败  "+ex.Message;}
        finally{dnsButton.IsEnabled=true;}
    }
    void Limit(){ApplyLimit(false);}
    async void ApplyLimit(bool automatic){
        if(limit!=null&&limit.Active){EndLimit();return;}
        if(!session.Active){Info("请先开启高性能专注或极限模式，再选择占用上传的后台应用。");return;}
        int idx=limitApp.SelectedIndex;
        if(idx<0||(!automatic&&!Confirm("仅为 "+UploadLimit.Apps[idx]+" 创建临时 Windows QoS 策略，限制出站速率为 1 Mbps。结束专注时自动撤销，最长 8 小时。\n\n需要管理员授权。")))return;
        starting=true;networkOptimize.IsEnabled=false;limitButton.IsEnabled=limitApp.IsEnabled=false;
        var current=limit=new UploadLimit();
        try{
            var success=await Task.Run(()=>current.Begin(idx));
            if(!session.Active||!success){current.End();limitInfo.Text="未应用限速，请核对 NetQos 支持与授权。";return;}
            limitButton.Content="撤销限速";limitInfo.Text=UploadLimit.Apps[idx]+"   ·   已创建 1 Mbps 出站策略。实际效果请复测。";
        }catch(Exception e){limitInfo.Text="限速未开启  ·  "+e.Message;}
        finally{starting=false;networkOptimize.IsEnabled=true;limitButton.IsEnabled=true;limitApp.IsEnabled=!current.Active;
            if(automatic&&session.Active)FinishNetwork(networkAction+"。"+limitInfo.Text,networkWarning||!current.Active);
            else if(session.Active)Tell(current.Active?"临时限速已启用":"限速未应用",limitInfo.Text,!current.Active);}
    }
    void EndLimit(){
        if(limit!=null){limit.End();limitButton.Content="临时限速";limitInfo.Text="已请求撤销临时策略";limitApp.IsEnabled=true;}
    }
    void Settings(string uri) {
        try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}catch(Exception e){Note(e.Message);}
    }
}
}

