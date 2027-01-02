using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Path=System.Windows.Shapes.Path;

namespace Flux {
partial class Desktop {
    public Window W;
    TextBlock status=T(""),cpuText=T(""),gpuText=T(""),ramText=T(""),deviceText=T(""),modeText=T("");
    bool dark,fullscreen;
    Button expandWindow;
    Rect savedBounds;
    double savedMax;
    WindowState savedState;
    ResizeMode savedResize;
    WindowStyle savedStyle;

    void FullScreen(){
        if(!fullscreen){
            savedState=W.WindowState;savedResize=W.ResizeMode;savedStyle=W.WindowStyle;savedMax=W.MaxHeight;
            savedBounds=W.RestoreBounds;
            W.WindowState=WindowState.Normal;W.MaxHeight=double.PositiveInfinity;
            W.WindowStyle=WindowStyle.None;W.ResizeMode=ResizeMode.NoResize;
            W.WindowState=WindowState.Maximized;fullscreen=true;
        }else{
            W.WindowState=WindowState.Normal;
            W.WindowStyle=savedStyle;W.ResizeMode=savedResize;W.MaxHeight=savedMax;
            if(!savedBounds.IsEmpty&&savedBounds.Width>0&&savedBounds.Height>0){
                W.Left=savedBounds.Left;W.Top=savedBounds.Top;W.Width=savedBounds.Width;W.Height=savedBounds.Height;
            }
            W.WindowState=savedState;fullscreen=false;
        }
        var title=fullscreen?"退出全屏":"全屏";
        expandWindow.Content=Label("screen",title+(fullscreen?"   Esc":"   F11"),"Ink");
        System.Windows.Automation.AutomationProperties.SetName(expandWindow,title);
    }

    int page;
    void Colors(bool night){
        dark=night;
        W.Background=night?Brushes.Black:Brushes.WhiteSmoke;
        W.Foreground=night?Brushes.White:Brushes.Black;
        W.Resources["Ink"]=W.Foreground;
        W.Resources["Muted"]=night?Brushes.LightGray:Brushes.DimGray;
        W.Resources["DropPane"]=W.Background;
    }
    public static TextBlock T(string text,double size=14,string color="Ink",int weight=400){
        var t=new TextBlock{Text=text,FontSize=size,FontWeight=FontWeight.FromOpenTypeWeight(weight),TextTrimming=TextTrimming.CharacterEllipsis};
        t.SetResourceReference(TextBlock.ForegroundProperty,color);return t;
    }
    static TextBlock Wrap(string s,double size=13,string color="Muted"){
        var t=T(s,size,color);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=Math.Round(size*1.58);return t;
    }
    static TItem Margin<TItem>(TItem el,double l,double t=0,double r=0,double b=0) where TItem:FrameworkElement{el.Margin=new Thickness(l,t,r,b);return el;}

    static StackPanel H(params UIElement[] children){
        var stack=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};foreach(var c in children)stack.Children.Add(c);return stack;
    }
    static StackPanel V(params UIElement[] children){
        var stack=new StackPanel();foreach(var c in children)stack.Children.Add(c);return stack;
    }
    static DockPanel Row(UIElement left,UIElement right){
        var d=new DockPanel{LastChildFill=true};DockPanel.SetDock(right,Dock.Right);d.Children.Add(right);d.Children.Add(left);return d;
    }
    // WPF command objects are retained for changes of state. No legacy page views are built.
    static string Label(string icon,string text,string key){return text;}
    static Button Btn(string text,Action action,bool primary=false,string icon=null){
        var b=new Button{Content=text,Padding=new Thickness(10,5,10,5)};
        b.Click+=(o,e)=>action();return b;
    }
    static CheckBox Toggle(string label,bool on=false){return new CheckBox{IsChecked=on,Content=label};}
    public Desktop(bool preview,bool trayOnly=false){
        demo=preview;
        W=new Window{Width=1260,Height=850,MinHeight=530,MinWidth=710,WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Microsoft YaHei UI")};
        W.MinHeight=Math.Min(W.MinHeight,SystemParameters.WorkArea.Height-12);
        W.MinWidth=Math.Min(W.MinWidth,SystemParameters.WorkArea.Width-16);
        W.MaxHeight=SystemParameters.WorkArea.Height;
        W.Width=Math.Min(W.Width,SystemParameters.WorkArea.Width-16);W.Height=Math.Min(W.Height,SystemParameters.WorkArea.Height-12);
        Colors(false);
        BitmapSource bitmap;
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("icon")){bitmap=BitmapDecoder.Create(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames.OrderByDescending(f=>f.PixelWidth).First();}
        W.Icon=bitmap;
        expandWindow=Btn("全屏",FullScreen);
        updateTag=T(Updater.GetRepo());updateBtn=Btn("检查更新",HandleUpdateClick);
        bannerTitle=T("");bannerBody=T("");banner=new Border{Visibility=Visibility.Collapsed};
        InitHome();InitNetwork();InitScan();InitReview();ProfileUI();
        if(!preview){AttachLiquid(trayOnly);Start();}
    }


    void Switch(int n) {
        if(n!=0&&n!=1&&reviewing){reviewing=false;Note("已恢复实时监测");Refresh();}
        page=n;
        if(n==3){ProfileUI();ShowTrials();if(study!=null)PresentStudy(study,false);}
        if(n==2&&lastScan!=DateTime.MinValue)RefreshRecommendDetails();
        if(n==2&&optimize!=null&&optimize.IsEnabled&&!session.Active&&!demo&&lastScan!=DateTime.MinValue)batchResult.Text=PlanLabel();
    }
    void Note(string msg) {status.Text=msg;status.ToolTip=msg;}
    bool Confirm(string msg){return !demo&&MessageBox.Show(W,msg,"Flux",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)==MessageBoxResult.OK;}
    void Info(string msg){if(!demo)MessageBox.Show(W,msg,"Flux",MessageBoxButton.OK,MessageBoxImage.Information);}
}
}
