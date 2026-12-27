using System;
using System.Windows.Interop;

internal sealed partial class Whale {
    // Only a button-down delivered to the local mascot can start an interactive gesture.
    bool rightHeld,lifted,autoShake;
    bool petting,apronPress,castReady,castLocked;
    double castX,castY;
    void ClearCast(){
        apronPress=castReady=castLocked=false;
        if(art.rig.Charge>0){art.rig.Charge=0;art.InvalidateVisual();if(canRun)RenderFor(Now+50);}
    }
    const double DragDistance=9;
    double rightX,rightY,rightU,rightV,rightTime,swingX,swingY;
    void WatchRight(){
        if(!localRight)return;
        if(localPet==null||!localPet.IsVisible||Silent||!playful||
           GetCapture()!=new WindowInteropHelper(localPet).Handle){
            DisarmRight();
            if(!closed)CancelPlay();
        }
    }
    void DisarmRight(){
        ClearCast();
        rightHeld=lifted=petting=false;
        if(!localRight)return;
        localRight=false;
        if(localPet!=null&&GetCapture()==new WindowInteropHelper(localPet).Handle)ReleaseCapture();
    }
    bool CanPlayAt(double x,double y){
        if(prayerInput||Silent||!playful||!active||closed||dragging||petWidth<=0)return false;
        double u=(x-petX)/petWidth,v=(y-petY)/(petWidth*NativeHeight);
        return OnBody(u,v);
    }
    static bool OnBody(double u,double v){
        return v>=0&&v<=.985&&Math.Abs(u-.5)<=(v<.085?.33:v>.84?.31:.425);
    }
    static bool HairSpot(double u,double v){
        return Math.Abs(u-.5)<=.07&&v>=0&&v<=.085;
    }
    static bool ShouldLift(double dx,double dy,double v){
        return v<.33?dy<=-DragDistance&&-dy>=Math.Abs(dx)*.75:dx*dx+dy*dy>=DragDistance*DragDistance;
    }
    void CancelPlay(){
        ClearCast();rightHeld=lifted=false;taps=0;
        if(art.pose!=Pose.Idle&&art.pose!=Pose.Prayer)Quiet();
    }
    void BeginRight(double x,double y,double now){
        if(!CanPlayAt(x,y))return;
        HideHub();ClearCast();art.PrepareInteraction();
        if(art.pose==Pose.Land||art.pose==Pose.Lift)CancelPlay();
        else if(art.pose!=Pose.Fish&&!WorkLayer()&&art.pose!=Pose.Pat&&art.pose!=Pose.Poke&&art.pose!=Pose.Grumpy&&art.pose!=Pose.Punch)CancelPlay();
        rightHeld=true;petting=false;rightTime=now;
        rightX=swingX=x;rightY=swingY=y;rightU=(x-petX)/petWidth;rightV=(y-petY)/(petWidth*NativeHeight);
        apronPress=!OpenBook&&Math.Abs(rightU-.5)<.12&&Math.Abs(rightV-.68)<.08&&modules.Enabled("fishball");
        if(apronPress)art.PrepareToys(false);
        if(!testing){effects.Interval=TimeSpan.FromMilliseconds(16);effects.Start();scheduler.PromptFrame();}
    }
    void MoveRight(double x,double y,double now){
        if(!rightHeld)return;
        swingX=x;swingY=y;
        if(lifted)return;
        double dx=x-rightX,dy=y-rightY;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        if(petting&&!ShouldLift(dx,dy,rightV))return;
        if(!petting&&HairSpot(rightU,rightV)&&distance<=28&&dy<0&&-dy>=Math.Abs(dx)*.75&&modules.Enabled("dizzy")){
            if(distance>=8)Emit(Cue.Hair,dx,dy);
            else if(now-rightTime>=300&&!petting){petting=true;Touch(rightU,rightV,now);}
            return;
        }
        if(apronPress){
            double t=now-rightTime;
            if(t>=320)castReady=true;
            if(castReady&&(castLocked||dy> -DragDistance||Math.Abs(dx)>=Math.Abs(dy)*.6)){
                if(Math.Abs(dx)>=22&&(castLocked||Math.Abs(dx)>=Math.Abs(dy)*.6)){
                    castLocked=true;castX=dx;castY=dy;
                }
                art.rig.Charge=1;RenderFor(Now+100);return;
            }
            if(distance<DragDistance){
                if(t>=75){art.rig.Charge=Math.Max(.01,t/320);RenderFor(Now+120);}
                return;
            }
        }
        if(!ShouldLift(dx,dy,rightV)){
            if(rightV<.33&&(Math.Abs(dx)>=10||now-rightTime>=300)){
                petting=true;Touch(rightU,rightV,now);
            }
            return;
        }
        ClearCast();lifted=true;taps=0;Notice("提起",0);Emit(Cue.Lift);
        Play(Pose.Lift,double.PositiveInfinity,1);lastX=rightX;
    }
    void FinishRight(double x,double y,double now){
        if(!rightHeld)return;
        MoveRight(x,y,now);rightHeld=false;
        bool cancel=castReady,launch=castLocked;ClearCast();
        if(launch){Emit(Cue.Throw,castX,castY);return;}
        if(cancel)return;
        if(!lifted&&!petting){
            double dx=x-rightX,dy=y-rightY,len=Math.Sqrt(dx*dx+dy*dy);
            if(HairSpot(rightU,rightV)&&dy<0&&-dy>=Math.Abs(dx)*.75&&len>=8&&len<=28&&Emit(Cue.Release,dx,dy))return;

        }
        if(lifted){
            lifted=false;
            // A flick may start and end within one frame. Keep the lift visible before falling.
            if(playtime.Elapsed.TotalMilliseconds-started<150)duration=150;
            else Play(Pose.Land,SpanMs(Pose.Land),1);
        }else if(!petting)Touch(rightU,rightV,now);
    }
}
