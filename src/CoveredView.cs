using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
namespace Flux {
// Only geometry of the foreground game and our own HWND. No hooks, screenshots,
// overlays, activation changes or game input. DWM coordinates are physical pixels.
static class CoverCheck {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Box {
        internal int Left,Top,Right,Bottom;
        internal Box(int l,int t,int r,int b){Left=l;Top=t;Right=r;Bottom=b;}
        internal bool Valid{get{return Left<Right&&Top<Bottom;}}
    }
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Box box,int size);
    internal static bool Contains(Box top,Box bottom){
        return top.Valid&&bottom.Valid&&top.Left<=bottom.Left&&top.Top<=bottom.Top&&
            top.Right>=bottom.Right&&top.Bottom>=bottom.Bottom;
    }
    internal static bool ByGame(Window window,int game){
        if(game<=0||!window.IsVisible||window.IsActive||window.Topmost)return false;
        try{
            var top=GetForegroundWindow();var self=new WindowInteropHelper(window).Handle;
            int pid;Box front,back;
            return self!=IntPtr.Zero&&top!=IntPtr.Zero&&top!=self&&!IsIconic(top)&&
                GetWindowThreadProcessId(top,out pid)!=0&&pid==game&&
                DwmGetWindowAttribute(top,9,out front,16)==0&&DwmGetWindowAttribute(self,9,out back,16)==0&&
                GetForegroundWindow()==top&&Contains(front,back);
        }catch(EntryPointNotFoundException){return false;}catch(DllNotFoundException){return false;}
    }
}
partial class Desktop {
    long coveredFrom,lastCoverCheck;
    bool coveredSleep;
    internal void CoverTick(bool covered,long now){
        if(!covered||!W.IsVisible||closing||holdMask!=0){
            coveredFrom=lastCoverCheck=0;
            if(coveredSleep&&!closing&&W.IsVisible){
                coveredSleep=false;EnsureLiquid();
            }
            return;
        }
        if(coveredSleep||!loadedUI||browser==null)return;
        if(coveredFrom==0||now<=lastCoverCheck||now-lastCoverCheck>3L*Stopwatch.Frequency)coveredFrom=now;
        lastCoverCheck=now;
        if(now-coveredFrom>=12L*Stopwatch.Frequency){
            coveredSleep=true;RetireLiquid();
        }
    }
}
}