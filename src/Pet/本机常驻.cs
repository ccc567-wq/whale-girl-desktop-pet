using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

internal sealed partial class Whale {
    Window localPet;
    Image localFace;
    volatile bool localMode;
    bool localMoving,localRight;
    Point grip;
    readonly Slot sleepyEyes=new Slot();
    bool eyesClosed;
    IntPtr LocalRightInput(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x215||msg==0x1f){
            if(localRight){localRight=false;CancelPlay();if(GetCapture()==h)ReleaseCapture();}
            return IntPtr.Zero;
        }
        if(msg!=0x204&&msg!=0x206&&(!localRight||msg!=0x200&&msg!=0x205))return IntPtr.Zero;
        int packed=unchecked((int)lp.ToInt64());
        Point p=HwndSource.FromHwnd(h).CompositionTarget.TransformFromDevice.Transform(new Point((short)packed,(short)(packed>>16)));
        double x=petX+p.X,y=petY+p.Y;
        if(msg==0x204||msg==0x206){
            if(localMoving||!CanPlayAt(x,y))return IntPtr.Zero;
            SetCapture(h);if(GetCapture()!=h)return IntPtr.Zero;
            BeginRight(x,y,Now);localRight=rightHeld;
            if(!localRight)ReleaseCapture();
        }else if(msg==0x205){
            localRight=false;FinishRight(x,y,Now);if(GetCapture()==h)ReleaseCapture();
        }else MoveRight(x,y,Now);
        handled=true;return IntPtr.Zero;
    }
    void BuildLocal(){
        localFace=new Image{Source=art.Still(false),Stretch=Stretch.Fill,VerticalAlignment=VerticalAlignment.Top};
        RenderOptions.SetBitmapScalingMode(localFace,BitmapScalingMode.HighQuality);
        var group=new Grid{Background=new SolidColorBrush(Color.FromArgb(1,255,255,255))};
        group.Children.Add(localFace);
        localPet=new Window{Title="鲸鱼娘本机陪伴",Content=group,WindowStyle=WindowStyle.None,AllowsTransparency=true,
            Background=Brushes.Transparent,Topmost=top,ShowActivated=false,ShowInTaskbar=false,Focusable=false,
            WindowStartupLocation=WindowStartupLocation.Manual,ResizeMode=ResizeMode.NoResize};
        localPet.MouseEnter+=delegate{if(!Silent&&playful)art.PrepareInteraction();};
        localPet.SourceInitialized+=delegate{
            var h=new WindowInteropHelper(localPet).Handle;
            SetStyle(h,-20,ReadStyle(h,-20)|0x08000080);
            HwndSource.FromHwnd(h).AddHook(NoActivate);
            HwndSource.FromHwnd(h).AddHook(LocalRightInput);
        };
        localPet.Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){if(!closed&&!ending)e.Cancel=true;};
        localPet.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
            if(localRight||prayerInput||!localPet.CaptureMouse())return;
            if(BeginLocalDrag(e.GetPosition(localPet))==0)localPet.ReleaseMouseCapture();
            e.Handled=true;
        };
        localPet.MouseMove+=delegate(object o,MouseEventArgs e){
            var p=e.GetPosition(localPet);
            if(localMoving){
                if(e.LeftButton==MouseButtonState.Released){localPet.ReleaseMouseCapture();return;}
                MoveLocalDrag(localGesture,LocalScreen(p));
            }else if(!localRight&&!Silent&&canRun&&!prayerInput)Emit(Cue.Pointer,petX+p.X,petY+p.Y);
        };
        localPet.MouseLeftButtonUp+=delegate(object o,MouseButtonEventArgs e){
            if(!localMoving)return;
            MoveLocalDrag(localGesture,LocalScreen(e.GetPosition(localPet)));
            EndLocalDrag(localGesture);localPet.ReleaseMouseCapture();e.Handled=true;
        };
        localPet.MouseRightButtonUp+=delegate(object o,MouseButtonEventArgs e){e.Handled=true;};
        localPet.LostMouseCapture+=delegate{EndLocalDrag(localGesture);};
        sleepyEyes.Interval=TimeSpan.FromMilliseconds(3600);
        sleepyEyes.Tick+=delegate{
            if(Silent||prayerInput)return;
            eyesClosed=!eyesClosed;localFace.Source=art.Still(eyesClosed);
            sleepyEyes.Interval=TimeSpan.FromMilliseconds(eyesClosed?125:3800);
        };
    }
    bool paddlePending;
    double paddleX,paddleY;
    void QueueLocalPaddle(double x,double y){paddlePending=true;paddleX=x;paddleY=y;}
    void FlushLocalPaddle(){
        if(!paddlePending)return;
        paddlePending=false;
        if(localMode&&localMoving&&dragging&&active&&!closed)LocalPlace(paddleX,paddleY);
    }
    void FlushPaddle(){
        FlushLocalPaddle();
    }
    void LocalPlace(double x,double y){
        double cx=x+petWidth*.5,cy=y+petWidth*NativeHeight*.5;
        var work=dragging&&areaCache.Contains(cx,cy)?areaCache:WorkAt(cx,cy);
        var rect=InsideWork(new Rect(x,y,petWidth,petWidth*NativeHeight),work,3);
        Place(rect.X,rect.Y);
    }
    void Fallback(double[] p){
        if(localMode&&active){if(!fullscreen)RefreshInbox();return;}
        if(localPet==null)BuildLocal();
        HideHub();DisarmRight();anchor=null;
        if(!localMode&&localWidth>0)petWidth=localWidth;
        ResetWork();CancelPlay();
        localMode=active=true;
        localFace.Visibility=prayerInput?Visibility.Hidden:Visibility.Visible;
        localPet.Width=petWidth;localFace.Height=petWidth*NativeHeight;localPet.Height=localFace.Height;
        localPet.Topmost=top;
        Rect a=SystemParameters.WorkArea;
        if(localHome.HasValue)LocalPlace(localHome.Value.X,localHome.Value.Y);
        else LocalPlace(p==null?a.Right-petWidth-72:p[0],p==null?a.Bottom-RailTop(0,petWidth)-bar.Height-28:p[1]);
        SyncSurfaces();ReactionState();
        RefreshInbox();
    }
    void LeaveLocal(){
        if(!localMode)return;
        if(localMoving){EndLocalDrag(localGesture);localPet.ReleaseMouseCapture();}
        HideHub();sleepyEyes.Stop();localPet.Hide();localMode=false;
        eyesClosed=false;localFace.Source=art.Still(false);
        DisarmRight();CancelPlay();ResetWork();
    }
#if VERIFY
    bool bootTest;
#else
    bool bootTest{get{return false;}}
#endif
    void StartResident(){
        // Establish the device scale before placing the first visible window.
        new WindowInteropHelper(bar).EnsureHandle();
        ReadScale();
        ready=true;
        // Never wait for Codex, its configuration or an account to show the companion.
        Fallback(null);
        sync.Interval=TimeSpan.FromMilliseconds(1200);sync.Tick+=Track;sync.Start();
        Track();
    }
    void Adopt(double[] p,bool running,bool found){
        if(found&&running&&CanFollow(p,petWidth))ApplyPetState(true,p[0],p[1]);
        else Fallback(null);
    }
}
