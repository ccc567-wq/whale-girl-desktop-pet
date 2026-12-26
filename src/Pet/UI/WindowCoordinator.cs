using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Net;
using System.Runtime.InteropServices;
using Shape=System.Windows.Shapes;

internal sealed partial class Whale {
    void MoveTo(Window w,double x,double y){
        if((dragging||w==bar||w is ToyWindow)&&w.IsVisible){
            if(Math.Abs(x-w.Left)<.35&&Math.Abs(y-w.Top)<.35)return;
            if(SetWindowPos(new WindowInteropHelper(w).Handle,IntPtr.Zero,(int)Math.Round(x/scaleX),(int)Math.Round(y/scaleY),0,0,0x15))return;
        }
        if(double.IsNaN(w.Left)||Math.Abs(x-w.Left)>.35)w.Left=x;
        if(double.IsNaN(w.Top)||Math.Abs(y-w.Top)>.35)w.Top=y;
    }
    bool lockedAbove;
    Rect areaCache;
    void Place(double x,double y){
        if(dragging)Surf(x-petX,y-petY,playtime.Elapsed.TotalMilliseconds);else if(inWater)Beach();
        petX=x;petY=y;
        if(!dragging)ReadScale();
        double centerX=x+petWidth*.5,centerY=y+petWidth*NativeHeight*.5;
        if(!dragging||!areaCache.Contains(centerX,centerY))areaCache=WorkAt(centerX,centerY);
        Rect work=areaCache;
        if(!railFits||lastRailRoom!=Math.Floor(work.Width)-5)FitRail(work.Width);
        if(localMode&&localPet!=null)MoveTo(localPet,x,y);
        if(!dragging&&active&&!localMode&&!fullscreen)PublishAnchor(x,y);
        double bx=x+(petWidth-bar.Width)/2,by=RailTop(y,petWidth);
        // Preserve the side for the entire gesture, including any edge reversals.
        if(dragging?lockedAbove:by+bar.Height>work.Bottom-2)by=y-bar.Height-Gap;
        MoveTo(bar,Math.Max(work.Left+2,Math.Min(work.Right-bar.Width-2,bx)),
            Math.Max(work.Top+2,Math.Min(work.Bottom-bar.Height-2,by)));
        AlignReaction();if(wood!=null&&wood.Awake)wood.Follow();LightState();if(!dragging)Publish();
        if(speech!=null&&speech.IsVisible)PositionSpeech();
        if(tray.IsVisible)PositionInbox();
    }
    readonly List<Window> toys=new List<Window>();
    void SyncTop(){
        foreach(var w in new Window[]{reaction,lights,tray,bar,speech,options,localPet,hub})if(w!=null)w.Topmost=top&&(w!=options||!fullscreen);
        foreach(Window w in toys)w.Topmost=top;
    }
    void ShutdownWindows(){
        if(closed)return;
        ending=closed=true;clientPresence.Dispose();SetDrift(false);DisarmRight();HideVoiceHint();anchor=null;StopSurf();PaddleClock(false);scheduler.Dispose();
        ReleaseBoard();
        modules.Dispose();audio.Dispose();
        if(dirtyFun)SaveFun();if(positionPending)SaveLocal();
        // Application.Shutdown closes the remaining windows once, in creation order.
        StopTalk();if(appearancePending)SaveAppearance();
    }
    static IntPtr NoActivate(IntPtr h,int msg,IntPtr a,IntPtr b,ref bool handled){
        if(msg==33){handled=true;return (IntPtr)3;}return IntPtr.Zero;
    }
    sealed class ToyWindow:Window{
        public ToyWindow(Whale w,UIElement face,double width,double height){
            Width=width;Height=height;Content=face;ShowInTaskbar=ShowActivated=Focusable=false;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;
            Topmost=w.top;Background=Brushes.Transparent;WindowStartupLocation=WindowStartupLocation.Manual;
            SourceInitialized+=delegate{
                var h=new WindowInteropHelper(this).Handle;SetStyle(h,-20,ReadStyle(h,-20)|0x08000080);
                HwndSource.FromHwnd(h).AddHook(NoActivate);
            };
            Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){if(!w.closed&&!w.ending){Hide();e.Cancel=true;}};
            w.toys.Add(this);
        }
    }
}
