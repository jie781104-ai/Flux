using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;
using System.Globalization;
using Microsoft.Win32;
using Path=System.IO.Path;
[assembly:AssemblyTitle("Flux Setup")]
[assembly:AssemblyProduct("Flux")]
[assembly:AssemblyFileVersion("11.1.0.0")]
class Setup{
 const string Version="11.1.0";
 const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\FluxDesktop";
 static string Self=Assembly.GetExecutingAssembly().Location;
 static string Base=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","FluxDesktop");
 static string Desk=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
 static string Menu=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
 static bool check;
 static bool zh=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
 static string L(string ch,string en){return zh?ch:en;}
 static Stream Resource(string name){return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
 static string Hash(Stream s){using(s)using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");}
 static string Identity(){return Hash(Resource("payload")).Substring(0,12);}
 static string Folder{get{return Path.Combine(Base,"v"+Version+"-"+Identity());}}
 static string AppExe{get{return Path.Combine(Folder,"Flux.exe");}}
 static string Maintenance{get{return Path.Combine(Base,"Setup-"+Version+"-"+Identity()+".exe");}}
 static string Quote(string s){return "\""+s+"\"";}
 static void Running(){
   if(check)return;
   Mutex m;
   if(Mutex.TryOpenExisting(@"Local\Flux.Performance.Desktop.v1",out m)){m.Close();throw new Exception(L("请先在系统托盘退出 Flux，再继续。","Exit Flux from the system tray, then try again."));}
 }
 static void VerifyPlain(string dir){
   if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected link in installation path.");
 }
 static void Extract(bool remove){
   if(!remove)Directory.CreateDirectory(Folder);
   VerifyPlain(Base);VerifyPlain(Folder);
   using(var payload=new ZipArchive(Resource("payload"),ZipArchiveMode.Read)){
    foreach(var entry in payload.Entries){
     if(entry.Name==""||entry.Name!=Path.GetFileName(entry.Name)||entry.Name.Contains(":"))throw new IOException("Invalid package path");
     string dest=Path.Combine(Folder,entry.Name);
     if(!remove&&!File.Exists(dest)){
       using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write))using(var input=entry.Open())input.CopyTo(output);
     }
     if(!File.Exists(dest))continue;
     VerifyPlain(dest);
     bool same=Hash(entry.Open())==Hash(File.OpenRead(dest));
     if(!remove&&!same)throw new IOException(L("文件校验失败，已保留现有文件。","Verification failed. Existing files were preserved.")+" "+entry.Name);
     if(remove&&same&&!check)Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(dest,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }
   }
 }
 [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ILink{
  void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,IntPtr data,uint flags);
  void GetIDList(out IntPtr id);void SetIDList(IntPtr id);
  void GetDescription(IntPtr p,int n);void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string s);
  void GetWorkingDirectory(IntPtr p,int n);void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string s);
  void GetArguments(IntPtr p,int n);void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string s);
  void GetHotkey(out short k);void SetHotkey(short k);
  void GetShowCmd(out int n);void SetShowCmd(int n);
  void GetIconLocation(IntPtr p,int n,out int i);void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string path,int i);
  void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)]string p,int r);
  void Resolve(IntPtr h,int flags);
  void SetPath([MarshalAs(UnmanagedType.LPWStr)]string s);
 }
 static ILink Shell(){return (ILink)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));}
 static string LinkTarget(string path){
  var link=Shell();
  ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
  var s=new StringBuilder(1024);link.GetPath(s,1024,IntPtr.Zero,4);
  return s.ToString();
 }
 static void Shortcut(string root,bool remove){
   Directory.CreateDirectory(root);
   string path=Path.Combine(root,"Flux.lnk");
   string old=File.Exists(path)?LinkTarget(path):"";
   if(remove){
     if(File.Exists(path)&&String.Equals(old,AppExe,StringComparison.OrdinalIgnoreCase)&&!check)
       Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
     return;
   }
   if(File.Exists(path)&&!String.Equals(old,AppExe,StringComparison.OrdinalIgnoreCase)){
     if(!old.StartsWith(Base+@"\",StringComparison.OrdinalIgnoreCase))
       throw new IOException(L("已找到其他应用的同名快捷方式，未覆盖。","Another application already uses the Flux shortcut."));
     File.Copy(path,Path.Combine(Base,"Flux-backup-"+Guid.NewGuid().ToString("N")+".lnk"));
   }
   var item=Shell();
   item.SetPath(AppExe);item.SetIconLocation(AppExe,0);item.SetWorkingDirectory(Folder);item.SetShowCmd(3);
   item.SetDescription("Flux "+Version);
   ((System.Runtime.InteropServices.ComTypes.IPersistFile)item).Save(path,true);
   if(!String.Equals(LinkTarget(path),AppExe,StringComparison.OrdinalIgnoreCase))throw new IOException("Cannot verify shortcut");
 }
 // A side-by-side upgrade only changes future launches. Never replace a live
 // executable or stage over an unrelated or newer installation.
 static bool OlderInstall(string old,string location){
   System.Version prior;
   if(!System.Version.TryParse(old,out prior)||prior>=new System.Version(Version)||String.IsNullOrEmpty(location))return false;
   string dir=Path.GetFullPath(location);
   if(!String.Equals(Path.GetDirectoryName(dir),Base,StringComparison.OrdinalIgnoreCase)
      ||!Path.GetFileName(dir).StartsWith("v"+old+"-",StringComparison.OrdinalIgnoreCase))return false;
   string target=Path.Combine(dir,"Flux.exe");
   if(!File.Exists(target))return false;
   VerifyPlain(dir);VerifyPlain(target);
   return FileVersionInfo.GetVersionInfo(target).FileVersion==old+".0";
 }
 static void MaintainLaunch(bool enable){
   if(check)return;
   using(var app=Registry.CurrentUser.OpenSubKey(Reg))
   using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true)){
     if(app==null||key==null)return;
     var old=app.GetValue("DisplayIcon") as string;
     if(String.IsNullOrEmpty(old)||!String.Equals(key.GetValue("FluxDesktop") as string,Quote(old)+" --tray",StringComparison.OrdinalIgnoreCase))return;
     if(enable)key.SetValue("FluxDesktop",Quote(AppExe)+" --tray");
     else key.DeleteValue("FluxDesktop",false);
   }
 }
 static void Install(bool stage=false){
   if(stage){
     using(var k=Registry.CurrentUser.OpenSubKey(Reg)){
       if(k==null||!OlderInstall(k.GetValue("DisplayVersion") as string,k.GetValue("InstallLocation") as string))
         throw new IOException("No eligible earlier installation.");
     }
   }else Running();
   Extract(false);
   if(!File.Exists(AppExe)||FileVersionInfo.GetVersionInfo(AppExe).FileVersion!=Version+".0")throw new IOException("Invalid Flux version");
   if(!File.Exists(Maintenance))File.Copy(Self,Maintenance);
   if(Hash(File.OpenRead(Maintenance))!=Hash(File.OpenRead(Self)))throw new IOException("Invalid setup cache");
   Shortcut(Desk,false);Shortcut(Menu,false);MaintainLaunch(true);
   if(check)return;
   using(var k=Registry.CurrentUser.CreateSubKey(Reg)){
    k.SetValue("DisplayName","Flux");k.SetValue("DisplayVersion",Version);k.SetValue("DisplayIcon",AppExe);
    k.SetValue("InstallLocation",Folder);k.SetValue("UninstallString",Quote(Maintenance)+" --uninstall");
    k.SetValue("NoModify",1);k.SetValue("NoRepair",1);
   }
 }
 static void Uninstall(){
   Running();
   if(!check)using(var k=Registry.CurrentUser.OpenSubKey(Reg)){
    if(k==null||!String.Equals((string)k.GetValue("InstallLocation"),Folder,StringComparison.OrdinalIgnoreCase))throw new IOException("Use the current Flux uninstaller.");
   }
   MaintainLaunch(false);Shortcut(Menu,true);Shortcut(Desk,true);Extract(true);
   if(!check)Registry.CurrentUser.DeleteSubKey(Reg,false);
 }
 static int Verify(){
   check=true;
   Base=Path.Combine(Environment.CurrentDirectory,"tools","SetupQA-"+Guid.NewGuid().ToString("N"));
   Desk=Path.Combine(Base,"Desktop");Menu=Path.Combine(Base,"Programs");
   Directory.CreateDirectory(Base);
   try{
     Install();Install();Uninstall();
     File.WriteAllText(Path.Combine(Base,"verify.log"),"PASS: payload hashes, version, shortcuts, repeat install, uninstall dry run.");
     return 0;
   }catch(Exception e){File.WriteAllText(Path.Combine(Base,"verify.log"),e.ToString());return 2;}
 }

 static Brush Paint(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
 static TextBlock Text(string s,double size,string color){
  return new TextBlock{Text=s,FontSize=size,Foreground=Paint(color),TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,6,4,6)};
 }
 static Window Screen(bool remove){
  var win=new Window{Title="Flux · "+Version,Width=468,Height=460,WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI")};
  win.Background=new LinearGradientBrush(Color.FromRgb(231,241,255),Color.FromRgb(251,252,255),78);
  var stack=new StackPanel{Margin=new Thickness(30,18,30,12)};
  var mark=new BitmapImage();
  mark.BeginInit();mark.StreamSource=Resource("logo");mark.CacheOption=BitmapCacheOption.OnLoad;mark.EndInit();
  stack.Children.Add(new Image{Source=mark,Width=74,Height=74,Margin=new Thickness(0,14,0,3)});
  var title=Text("",32,"#0b1e38");title.FontWeight=FontWeights.SemiBold;stack.Children.Add(title);
  var desc=Text("",15,"#425675");desc.Height=55;stack.Children.Add(desc);
  var action=new Button{Height=49,Background=Paint("#116eea"),Foreground=Brushes.White,FontSize=17,FontWeight=FontWeights.SemiBold,BorderThickness=new Thickness(0),Margin=new Thickness(30,9,30,9),IsDefault=true,Cursor=System.Windows.Input.Cursors.Hand};
  var pill=new FrameworkElementFactory(typeof(Border));pill.SetValue(Border.CornerRadiusProperty,new CornerRadius(24));pill.SetValue(Border.BackgroundProperty,action.Background);
  var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);pill.AppendChild(content);
  action.Template=new ControlTemplate(typeof(Button)){VisualTree=pill};
  action.MouseEnter+=(o,e)=>action.Opacity=.89;action.MouseLeave+=(o,e)=>action.Opacity=1;
  stack.Children.Add(action);
  var note=Text("",12,"#627494");note.Height=44;stack.Children.Add(note);
  var language=new Button{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(10,6,10,6),Foreground=Paint("#1668d8"),HorizontalAlignment=HorizontalAlignment.Center};
  stack.Children.Add(language);
  bool done=false;
  Action update=()=>{
    language.Content=zh?"English":"简体中文";
    title.Text=done?(remove?L("已卸载","Uninstalled"):L("准备就绪","Ready to go")):remove?L("卸载 Flux","Uninstall Flux"):L("安装 Flux","Install Flux");
    desc.Text=remove?L("移除当前版本和快捷方式，保留个人设置和历史记录。","Remove this version and shortcuts. Keep your preferences and reports."):L("在同一条时间线上查看游戏帧率与网络延迟。","See frame rate and network latency on one timeline.");
    action.Content=done?(remove?L("完成","Done"):L("打开 Flux","Open Flux")):remove?L("确认卸载","Confirm uninstall"):L("一键安装","Install now");
    note.Text=remove?"Flux · "+Version:L("仅当前用户 · 自动添加桌面快捷方式\nWindows x64  /  WebView2  /  .NET Framework 4.8","Just for you · Includes a desktop shortcut\nWindows x64  /  WebView2  /  .NET Framework 4.8");
  };
  update();language.Click+=(o,e)=>{zh=!zh;update();};
  action.Click+=async (o,e)=>{
   if(done){if(!remove)Process.Start(AppExe);win.Close();return;}
   action.IsEnabled=false;language.IsEnabled=false;action.Content=L("正在处理…","Working…");
   try{
    await win.Dispatcher.InvokeAsync(()=>{if(remove)Uninstall();else Install();},System.Windows.Threading.DispatcherPriority.Background);
    done=true;
   }catch(Exception x){MessageBox.Show(win,x.Message,"Flux");}
   finally{action.IsEnabled=true;language.IsEnabled=true;update();}
  };
  win.Content=stack;
  return win;
 }
 // Run from the signed-manifest-verified package. Leave the old registration
 // and both shortcuts untouched until the installed WebView has answered.
 static int Upgrade(int pid){
   string old=null;Process next=null;
   var links=new[]{Path.Combine(Desk,"Flux.lnk"),Path.Combine(Menu,"Flux.lnk")};
   var copies=new byte[2][];
   var values=new System.Collections.Generic.Dictionary<string,object>();
   bool committing=false,exited=false;
   try{
     using(var k=Registry.CurrentUser.OpenSubKey(Reg)){
       if(k==null||!OlderInstall(k.GetValue("DisplayVersion") as string,k.GetValue("InstallLocation") as string))return 2;
       old=Path.Combine((string)k.GetValue("InstallLocation"),"Flux.exe");
       foreach(var name in k.GetValueNames())values[name]=k.GetValue(name);
     }
     try{using(var prev=Process.GetProcessById(pid)){
       if(!prev.HasExited&&(!String.Equals(prev.MainModule.FileName,old,StringComparison.OrdinalIgnoreCase)||!prev.WaitForExit(20000)))return 3;
     }}catch(ArgumentException){}catch(InvalidOperationException){}
     Running();exited=true;
     if(Process.GetProcessesByName("VALORANT-Win64-Shipping").Length>0)throw new IOException();
     Extract(false);
     if(FileVersionInfo.GetVersionInfo(AppExe).FileVersion!=Version+".0")throw new IOException();
     for(int i=0;i<2;i++)if(File.Exists(links[i])){VerifyPlain(links[i]);copies[i]=File.ReadAllBytes(links[i]);}
     string token=Guid.NewGuid().ToString("N");
     using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\FluxReady"+token)){
       next=Process.Start(new ProcessStartInfo(AppExe,"--updated "+token){UseShellExecute=false,WorkingDirectory=Folder});
       bool ok=false;
       for(int i=0;i<150&&!next.HasExited;i++)if(ready.WaitOne(200)){ok=true;break;}
       if(!ok||next.HasExited)throw new IOException("Startup check");
     }
     committing=true;
     Install(true);
     return 0;
   }catch{
     if(committing){
       for(int i=0;i<2;i++)try{if(copies[i]!=null)File.WriteAllBytes(links[i],copies[i]);}catch{}
       try{using(var k=Registry.CurrentUser.CreateSubKey(Reg))foreach(var pair in values)k.SetValue(pair.Key,pair.Value);}catch{}
     }
     if(exited)try{
       if(next!=null&&!next.HasExited){next.CloseMainWindow();next.WaitForExit(5000);}
       if(next==null||next.HasExited)Process.Start(new ProcessStartInfo(old){UseShellExecute=false});
     }catch{}
     MessageBox.Show(L("新版未通过启动或安装检查，请使用旧版快捷方式并核对版本。","Update failed. Check the original shortcut and version."),"Flux");
     return 4;
   }finally{if(next!=null)next.Dispose();}
 }
 [STAThread]static int Main(string[] a){
   if(a.Length==2&&a[0]=="--upgrade"){int pid;return int.TryParse(a[1],out pid)&&pid>0?Upgrade(pid):2;}
   if(a.Contains("--verify"))return Verify();
   if(a.Length==1&&a[0]=="--stage-current-user"){
     try{Install(true);return 0;}catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
   }
   if(a.Contains("--install-current-user")){
     try{Install();return 0;}catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
   }
   var app=new Application();
   if(a.Contains("--screenshot"))zh=true;
   var win=Screen(a.Contains("--uninstall"));
   if(a.Contains("--screenshot")){
    win.Left=-4000;win.Top=-4000;win.WindowStartupLocation=WindowStartupLocation.Manual;win.ShowActivated=false;win.ShowInTaskbar=false;
    win.ContentRendered+=(s,e)=>{
      var el=(FrameworkElement)win.Content;
      var image=new RenderTargetBitmap(936,842,192,192,PixelFormats.Pbgra32);image.Render(win);
      var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
      using(var output=File.Create("preview/setup-screen.png"))png.Save(output);
      win.Close();
    };
   }
   return app.Run(win);
 }
}
