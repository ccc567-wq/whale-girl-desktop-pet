using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
internal sealed partial class Whale {
    [System.Runtime.InteropServices.DllImport("shell32.dll")]static extern int SHQueryUserNotificationState(out int state);
    bool fullscreen,previousFullscreen,previousSilent,previousFocus,previousMuted;
    // A full-screen application owns the display. Focus still needs a way to resume.
    // Never hide the external mascot or the user's independent work document.
    void SyncSurfaces(){
        if(closed||ending)return;
        if(!active||fullscreen){
            if(tray.IsVisible)tray.Hide();
            if(bar.IsVisible)bar.Hide();
            if(localPet!=null&&localPet.IsVisible)localPet.Hide();
            sleepyEyes.Stop();anchor=null;
            return;
        }
        if(localMode&&localPet!=null){
            if(!localPet.IsVisible)localPet.Show();
            if(!sleepyEyes.IsEnabled&&!inWater)sleepyEyes.Start();
        }
        if(!bar.IsVisible)bar.Show();
        if(!Silent&&playful)art.PrepareInteraction();
    }
    bool Silent {get{return fullscreen||fun.Focus;}}
    // QUNS_APP (7) can be a normal window. Check the physical display,
    // not the working area: a maximized window leaves the taskbar free.
    static bool CoversDisplay(Bounds b,System.Drawing.Rectangle display){
        return display.Width>0&&display.Height>0&&b.l<=display.Left+1&&b.t<=display.Top+1&&
            b.r>=display.Right-1&&b.b>=display.Bottom-1;
    }
    static bool StoreAppFullscreen(){
        var window=GetForegroundWindow();
        Bounds b;
        if(window==IntPtr.Zero||OwnWindow(window)||!IsWindowVisible(window)||IsIconic(window)||!GetWindowRect(window,out b))return false;
        return CoversDisplay(b,System.Windows.Forms.Screen.FromHandle(window).Bounds);
    }
    static bool PauseForShell(int state,bool covers){
        return state==1||state==2||state==3||state==4||state==7&&covers;
    }
    void CheckFullscreen(){
        int result;
        fullscreen=SHQueryUserNotificationState(out result)==0&&PauseForShell(result,result==7&&StoreAppFullscreen());
        ApplySilence();
    }
    void ApplySilence(){
        RefreshRail();
        if(previousMuted!=Muted){
            previousMuted=Muted;
            CancelTalk();Later();audio.Stop();
            if(Muted){
                if(!ReadingCaption)EndLine();
                if(art.pose==Pose.Typing||ResultPose(art.pose))Quiet();
                foreach(var entry in modules.All)if(entry.Item.Id=="drama"||entry.Item.Id=="apron")modules.Halt(entry);
                signs.Clear();
            }
            LightState();Publish();
        }
        if(previousFullscreen!=fullscreen){
            previousFullscreen=fullscreen;
            if(fullscreen){
                if(localMoving&&localPet!=null){EndLocalDrag(localGesture);localPet.ReleaseMouseCapture();}
                dragging=localMoving=false;paddlePending=false;
                positionEpoch++;DisarmRight();HideVoiceHint();HideHub();StopSurf();
            }else if(active)Place(petX,petY);
            if(options!=null)options.Topmost=top&&!fullscreen;
            SyncSurfaces();Publish();
        }
        if(previousFocus!=fun.Focus){
            previousFocus=fun.Focus;
            if(fun.Focus){
                tray.Hide();
            }
            ColorButtons();
        }
        if(Silent==previousSilent)return;
        previousSilent=Silent;CancelTalk();
        if(Silent){
            HideHub();tray.Hide();
            ResetWork();
            if(captionTheme=="故事"&&speech.IsVisible)ReopenPage();
            EndLine();DisarmRight();StopSurf();audio.Stop();signs.Clear();Quiet();
            if(localMode&&localFace!=null){eyesClosed=false;localFace.Source=art.Still(false);}
            modules.Suspend();render.Stop();art.rig.Reset();art.InvalidateVisual();if(art.pose==Pose.Idle)reaction.Hide();
        }else{
            Later();nextRead=0;
            SyncSurfaces();
            if(ready&&!testing){Track();if(active)RefreshInbox(true);}
        }
        LightState();Publish();
    }
}
