using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

internal sealed partial class Whale {
    // Listen on an HWND owned by this process, including while its rail is hidden.
    // A single logical display change can produce many messages during docking.
    readonly Slot displayChange=new Slot{Interval=TimeSpan.FromMilliseconds(220)};
    void WatchDisplays(){
        bar.SourceInitialized+=delegate{
            HwndSource.FromHwnd(new WindowInteropHelper(bar).Handle).AddHook(ScreenMessage);
        };
        displayChange.Tick+=RefitDesktop;
    }
    IntPtr ScreenMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(!testing&&!closed&&!ending&&(message==0x7e||message==0x2e0||
            message==0x1a&&wp.ToInt64()==47||message==0x218&&(wp.ToInt64()==18||wp.ToInt64()==7)))displayChange.Start();
        return IntPtr.Zero;
    }
    void ReadScale(){
        var hwnd=new WindowInteropHelper(bar).Handle;
        var src=hwnd==IntPtr.Zero?null:HwndSource.FromHwnd(hwnd);
        if(src==null||src.CompositionTarget==null)return;
        var t=src.CompositionTarget.TransformFromDevice;
        if(t.M11>0&&t.M22>0){scaleX=t.M11;scaleY=t.M22;}
    }
    Rect WorkAt(double x,double y){
        var screen=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)Math.Round(x/scaleX),(int)Math.Round(y/scaleY)));
        var a=screen.WorkingArea;
        return new Rect(a.Left*scaleX,a.Top*scaleY,a.Width*scaleX,a.Height*scaleY);
    }
    static Rect InsideWork(Rect rect,Rect area,double pad){
        double w=Math.Min(rect.Width,Math.Max(1,area.Width-pad*2));
        double h=Math.Min(rect.Height,Math.Max(1,area.Height-pad*2));
        return new Rect(DesktopLayout.Bound(rect.Left,area.Left+pad,area.Right-w-pad),
            DesktopLayout.Bound(rect.Top,area.Top+pad,area.Bottom-h-pad),w,h);
    }
    void RefitOptions(){
        if(options==null||!options.IsVisible||options.WindowState!=WindowState.Normal)return;
        var area=WorkAt(options.Left+options.ActualWidth*.5,options.Top+options.ActualHeight*.5);
        options.Width=Math.Min(476,Math.Max(120,area.Width-16));
        options.MaxHeight=Math.Max(150,area.Height-24);
        options.UpdateLayout();
        var box=InsideWork(new Rect(options.Left,options.Top,options.Width,options.ActualHeight),area,8);
        MoveTo(options,box.X,box.Y);
    }
    void RefitDesktop(){
        if(!closed&&!ending&&(dragging||localMoving||rightHeld||armedCaption!=0))return;
        displayChange.Stop();
        if(closed||ending)return;
        ReadScale();
        if(!testing)CheckFullscreen();
        if(active){
            if(localMode)LocalPlace(petX,petY);
            else Place(petX,petY);
        }
        if(board!=null)board.Refit();
        RefitOptions();
        if(HubOpen)RedrawHub();
        if(tray.IsVisible)PositionInbox();
    }
}
