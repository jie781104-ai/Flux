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
 public const string CurrentVersion="10.0.0";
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
 public static string Latest(){
  // The legacy compiler can default to SSL 3.0 / TLS 1.0 before any Wi-Fi checks run.
  // Leave system defaults alone when the framework already uses them.
  var protocols=ServicePointManager.SecurityProtocol;
  if((int)protocols!=0 && (protocols&SecurityProtocolType.Tls12)==0)
    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var request=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/"+repository+"/releases/latest");
  request.UserAgent="Flux/"+CurrentVersion;request.AllowAutoRedirect=false;
  request.Timeout=request.ReadWriteTimeout=7000;
  using(var response=request.GetResponse())
  using(var sr=new StreamReader(response.GetResponseStream()))return ParseRelease(sr.ReadToEnd());
 }
}
partial class Desktop{
 System.Windows.Controls.Button updateBtn;
 System.Windows.Controls.TextBlock updateTag;
 bool checkingUpdate;
 string pendingVersion="";
 void AutoCheckUpdateOnce(){if(Updater.GetRepo()!="")CheckChannel(false);}
 void HandleUpdateClick(){CheckChannel(true);}
 void ChannelPage(string suffix){
  if(Updater.GetRepo()!="")Process.Start(new ProcessStartInfo("https://github.com/"+Updater.GetRepo()+suffix){UseShellExecute=true});
 }
 async void CheckChannel(bool manual){
  if(checkingUpdate||demo||ReadOnlyMode||closing)return;
  if(Updater.GetRepo()==""){
   if(manual)Info(englishUI?"Local build 10.0.0. Public releases are not connected yet.":"本地版本 10.0.0。公开发布渠道尚未启用。");
   return;
  }
  if(session.Active||extreme||Sensors.Running(Sensors.Game)){
    if(manual)Info(englishUI?"Check after the game or Focus ends.":"请在游戏和专注结束后检查更新。");
    return;
  }
  if(manual&&pendingVersion!=""){ChannelPage("/releases/latest");return;}
  checkingUpdate=true;updateBtn.IsEnabled=false;
  try{
   string version=await Task.Run(()=>Updater.Latest());
   if(closing)return;
   pendingVersion=version;
   updateTag.Text=version==""?(englishUI?"Up to date":"已是最新版本"):(englishUI?"Available · ":"发现更新 · ")+version;
   updateBtn.Content=Label("spark",version==""?(englishUI?"Check for updates":"检查更新"):(englishUI?"View release":"查看新版"),"Ink");
   if(version!=""&&!manual)Tell(englishUI?"Update available":"发现新版本","Flux "+version+(englishUI?" · Open Settings to view the release.":" · 在设置中查看发布详情。"));
  }catch{if(!closing)updateTag.Text=englishUI?"Could not check releases. Try later.":"无法检查更新，请稍后重试。";}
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
