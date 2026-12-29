using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace Flux {
partial class Desktop {
    Border banner;
    TextBlock bannerTitle,bannerBody;
    Button tuningFocus;

    void Tell(string title,string body,bool caution=false){
        noticeId++;noticeCaution=caution;
        bannerTitle.Text=title;bannerTitle.SetResourceReference(TextBlock.ForegroundProperty,caution?"Amber":"Mint");
        bannerBody.Text=body;banner.Visibility=Visibility.Visible;
        if(!demo&&SystemParameters.ClientAreaAnimation)
            banner.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(200)));
        Note(title+"    "+DateTime.Now.ToString("HH:mm:ss"));
    }
    void SyncFocus(){
        bool on=session.Active&&!netOnly;
        foreach(var b in new[]{burst,burstTune}){
            b.Content=Label(extreme?"back":"spark",extreme?Finish:Launch,"White");
            System.Windows.Automation.AutomationProperties.SetName(b,extreme?Finish:Launch);
        }
        tuningFocus.Visibility=extreme?Visibility.Collapsed:Visibility.Visible;
        foreach(var b in new[]{focus,tuningFocus}){
            string label=on?"结束专注":"开启高性能专注";
            b.Content=Label(on?"back":"spark",label,"White");
            System.Windows.Automation.AutomationProperties.SetName(b,label);
            b.ToolTip=on?"结束本次专注并恢复先前设置":"临时调整电源、无线与游戏模式，退游后恢复。";
        }
    }
}
}
