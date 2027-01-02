using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Collections.Generic;
namespace Flux{
static class Updater{
 public const string CurrentVersion="15.0.0";
 static readonly string repository=ReadChannel();
 static string ReadChannel(){
  using(var reader=new StreamReader(typeof(Updater).Assembly.GetManifestResourceStream("channel"))){
    string value=reader.ReadToEnd().Trim();
    if(Regex.IsMatch(value,@"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}$"))return value;
  }
  return "";
 }
 public static string GetRepo(){return repository;}
 public static string ParseRelease(string json){
   var row=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
   var v=new Version(Convert.ToString(row["tag_name"]).TrimStart('v','V'));
   return v>new Version(CurrentVersion)?v.ToString():"";
 }

}
partial class Desktop{
 System.Windows.Controls.Button updateBtn;
 System.Windows.Controls.TextBlock updateTag;
 bool checkingUpdate;
 ReleaseInfo offer;
 bool installBusy;
 int updatePercent=-1;
 DateTime nextCheckUtc;
 void CheckWhenVisible(){
#if !LOCAL15
    if(W.IsActive && !checkingUpdate && !demo && !ReadOnlyMode && !closing && Updater.GetRepo()!="" &&
       DateTime.UtcNow>=nextCheckUtc && !UpdateBlocked())CheckChannel(false);
#endif
 }
 bool UpdateBlocked(){return closing||session.Active||extreme||finishing||capture!=null||trial!=null||repairingWifi||Session.Pending||Sensors.Running(Sensors.Game);}
 async Task InstallUpdate(ReleaseInfo picked){
   if(!SignedUpdate.Installed()){
     Info(englishUI?"Use your installed desktop shortcut without elevation.":"请使用已安装的桌面快捷方式，以普通权限启动。");return;
   }
   IProgress<int> progress=new Progress<int>(v=>{
      if(!closing&&installBusy){updatePercent=v;updateTag.Text=(englishUI?"Downloading ":"正在下载 ")+v+"%";Publish();}
   });
   installBusy=true;updatePercent=0;Publish();
   try{
     string file=await Task.Run(()=>SignedUpdate.Download(picked,progress.Report,()=>closing||Sensors.Running(Sensors.Game)));
     if(UpdateBlocked()||!SignedUpdate.Installed())throw new OperationCanceledException();
     using(var hold=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
       SignedUpdate.Validate(hold,picked);
       if(FileVersionInfo.GetVersionInfo(file).FileVersion!=picked.version+".0")throw new InvalidDataException();
       updateTag.Text=englishUI?"Verified. Restarting Flux…":"验证通过，正在重启 Flux…";Publish();
       using(var self=Process.GetCurrentProcess())
       using(var child=Process.Start(new ProcessStartInfo(file,"--upgrade "+self.Id){UseShellExecute=false})){
         if(child==null)throw new IOException();
       }
     }
     W.Close();
   }finally{installBusy=false;updatePercent=-1;}
 }
 void AutoCheckUpdateOnce(){
#if !LOCAL15
    if(Updater.GetRepo()!=""&&DateTime.UtcNow>=nextCheckUtc)CheckChannel(false);
#endif
 }
 void HandleUpdateClick(){CheckChannel(true);}
 void ChannelPage(string suffix){
  if(Updater.GetRepo()!="")Process.Start(new ProcessStartInfo("https://github.com/"+Updater.GetRepo()+suffix){UseShellExecute=true});
 }
 async void CheckChannel(bool manual){
  if(checkingUpdate||demo||ReadOnlyMode||closing)return;
  if(Updater.GetRepo()==""){
   if(manual)Info(englishUI?"Local build 15.0.0. Public releases are not connected yet.":"本地版本 15.0.0。公开发布渠道尚未启用。");
   return;
  }
  if(UpdateBlocked()){
    if(manual)Info(englishUI?"Finish gaming, capture and recovery first.":"请先结束游戏、采样及恢复任务。");
    return;
  }
  nextCheckUtc=DateTime.UtcNow.AddMinutes(5);
  checkingUpdate=true;updateBtn.IsEnabled=false;Publish();
  try{
    var selected=offer;
    offer=await Task.Run(()=>SignedUpdate.Check());
    if(closing)return;
    nextCheckUtc=DateTime.UtcNow.AddHours(4);
    if(manual&&offer!=null&&selected!=null&&selected.hash==offer.hash&&!UpdateBlocked()){
      await InstallUpdate(offer);return;
    }
    updateTag.Text=offer==null?(englishUI?"Up to date":"已是最新版本"):
        "Flux "+offer.version+" · "+(offer.size/1048576.0).ToString("0.0")+" MB";
    updateBtn.Content=Label("spark",offer==null?(englishUI?"Check for updates":"检查更新"):(englishUI?"Update now":"立即更新"),"Ink");
  }catch(OperationCanceledException){updateTag.Text=englishUI?"Deferred until idle":"已暂缓，空闲后可重新更新";}
   catch{if(!closing)updateTag.Text=englishUI?"Update unavailable or verification failed. Retry.":"网络或校验异常，保留原版，请重试。";}
  finally{checkingUpdate=false;if(!closing){updateBtn.IsEnabled=true;Publish();}}
 }
 void OpenFeedback(){ChannelPage("/issues/new/choose");}
 void SaveFeedback(string text){
  if(text.Trim().Length==0||text.Length>3000||ReadOnlyMode)return;
  var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Flux-feedback-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt",Filter="Text (*.txt)|*.txt",OverwritePrompt=true};
  if(dlg.ShowDialog(W)==true)File.WriteAllText(dlg.FileName,"Flux "+Updater.CurrentVersion+Environment.NewLine+text);
 }
}
}
