using System;
using System.Runtime.InteropServices;
using System.Windows;

internal sealed partial class Whale {
    const double WhiteBase=52,Gap=5;
    const double NativeHeight=208d/192;
    static double DockTop(double y,double width){return y+Math.Ceiling(width*NativeHeight)+WhiteBase+Gap;}
    static readonly int ownerPid=System.Diagnostics.Process.GetCurrentProcess().Id;
    static bool OwnWindow(IntPtr h){
        int pid;return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out pid)!=0&&pid==ownerPid;
    }
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();

    // Following is optional. A position is a snapshot, never a handle to another app.
    sealed class Anchor{
        internal readonly double x,y,w;
        internal Anchor(double x,double y,double width){this.x=x;this.y=y;w=width;}
    }
    Anchor anchor;
    void PublishAnchor(double x,double y){
        if(anchor==null||anchor.x!=x||anchor.y!=y||anchor.w!=petWidth)anchor=new Anchor(x,y,petWidth);
    }
    bool CanFollow(double[] pos,double width){
        if(width<80||width>224||double.IsNaN(width)||pos==null||pos.Length<3||pos[2]!=1||!(Math.Abs(pos[0])<100000&&Math.Abs(pos[1])<100000))return false;
        double x=pos[0]+width*.5,y=pos[1]+width*NativeHeight*.5;
        return WorkAt(x,y).Contains(x,y);
    }
    void ToggleFollow(){
        if(closed||ending||dragging||localMoving||localRight)return;
        if(!CodexEnabled&&!fun.Follow){NotifyUser("跟随需要开启 WHALEPET_CODEX=1 并重启桌宠。");return;}
        fun.Follow=!fun.Follow;
        positionEpoch++;SaveFun();
        if(!fun.Follow&&!localMode&&!prayerInput&&!ballLive)Fallback(null);
        if(!testing)Track();
    }
    bool FollowBusy{get{return dragging||localMoving||localRight||prayerInput||ballLive||fullscreen||HubOpen||tray.IsVisible||options!=null;}}
    bool AcceptPosition(long stamp,double[] p,bool running,double width){
        if(stamp!=positionEpoch||!fun.Follow||closed||ending||FollowBusy)return false;
        bool found=running&&CanFollow(p,width);
        if(found){
            if(localMode)localWidth=petWidth;
            petWidth=width;
            if(!localMode&&active&&anchor!=null&&anchor.x==p[0]&&anchor.y==p[1]&&anchor.w==width)return true;
        }
        Adopt(p,running,found);
        return true;
    }
}
