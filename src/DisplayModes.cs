using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Linq;
namespace Flux {
// Read the current PRIMARY desktop mode from USER32. WMI adapter order does
// not track the desktop in hybrid graphics systems. No EDID, names, serial
// numbers, display changes, custom timings or game configuration writes.
sealed class DisplayModes {
    [StructLayout(LayoutKind.Explicit,Size=220)]
    struct Mode {
        [FieldOffset(68)]internal short Size;
        [FieldOffset(168)]internal int Bpp;
        [FieldOffset(172)]internal int Width;
        [FieldOffset(176)]internal int Height;
        [FieldOffset(180)]internal int Flags;
        [FieldOffset(184)]internal int Hz;
        internal bool Valid{get{return Bpp>=16&&Width>0&&Height>0&&Hz>=20&&Hz<=2000;}}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool EnumDisplaySettingsW(string device,int index,ref Mode mode);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
    static readonly object gate=new object();
    internal readonly int Width,Height,Current,Max;
    internal bool Higher{get{return Max>=Current+5;}}
    internal string Line{get{return Width+" × "+Height+"   ·   "+Current+" Hz";}}
    internal string Tip(bool en){
        if(!Higher)return en?"Primary desktop. Check the game display separately. Refresh rate and rendered FPS differ.":"当前为主屏桌面读数。游戏可能使用另一种显示模式，刷新率与渲染帧率分别统计。";
        return en?"Windows also lists "+Max+" Hz at this desktop resolution. Check Advanced Display outside a game. A higher refresh rate can display more frames, without raising rendered FPS.":
            "主屏同分辨率下 Windows 还列出了 "+Max+" Hz。游戏外可在「高级显示」核对。更高刷新率能显示更多画面，不会直接增加游戏渲染帧数。";
    }
    internal DisplayModes(int x,int y,int hz,int max){Width=x;Height=y;Current=hz;Max=max;}
    internal static bool Comparable(int x,int y,int bits,int flags,int hz,int width,int height,int bpp){
        return x==width&&y==height&&bits==bpp&&(flags&2)==0&&hz>=20&&hz<=2000;
    }
    internal static DisplayModes Read(){
        lock(gate)try{
            if(GetSystemMetrics(0x1000)!=0)return null;
            Mode current=new Mode{Size=220};
            if(!EnumDisplaySettingsW(null,-1,ref current)||!current.Valid)return null;
            int max=current.Hz;
            for(int i=0;i<4096;i++){
                Mode m=new Mode{Size=220};
                if(!EnumDisplaySettingsW(null,i,ref m))break;
                if(Comparable(m.Width,m.Height,m.Bpp,m.Flags,m.Hz,current.Width,current.Height,current.Bpp))
                    max=Math.Max(max,m.Hz);
            }
            Mode check=new Mode{Size=220};
            if(!EnumDisplaySettingsW(null,-1,ref check)||check.Width!=current.Width||check.Height!=current.Height||
                check.Hz!=current.Hz||check.Bpp!=current.Bpp)return null;
            return new DisplayModes(current.Width,current.Height,current.Hz,max);
        }catch(Exception){return null;}
    }
}
partial class Desktop {
    bool displayBusy,watchDisplay;
    async void ReadDesktopMode(){
        if(!watchDisplay||closing||!loadedUI||!W.IsVisible||displayBusy||extreme||samples.Any()&&samples.Last().Game)return;
        displayBusy=true;
        try{
            var result=await Task.Run(()=>DisplayModes.Read());
            if(closing||!watchDisplay||!loadedUI||result==null||extreme||!W.IsVisible||samples.Any()&&samples.Last().Game)return;
            hw.Modes=result;hw.Video=result.Line;Publish();
        }finally{displayBusy=false;}
    }
}
}