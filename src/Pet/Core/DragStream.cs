using System;
using System.Windows;

internal sealed partial class Whale {
    // The local window is the sole source of drag coordinates. A generation
    // prevents a late move, mouse-up or follow result from crossing gestures.
    long localGesture;
    bool holding{get{return localMoving;}}
    long BeginLocalDrag(Point offset){
        if(closed||ending||fullscreen||!active||!localMode||localMoving||prayerInput)return 0;
        if(rightHeld||localRight){DisarmRight();CancelPlay();}
        grip=offset;
        localMoving=true;paddlePending=false;
        if(!Silent&&SystemParameters.ClientAreaAnimation)art.PrepareWalk();
        localGesture=++positionEpoch;
        return localGesture;
    }
    void MoveLocalDrag(long stamp,Point screen){
        if(!localMoving||stamp!=localGesture||!localMode||closed||ending||fullscreen||!active||prayerInput)return;
        double x=screen.X-grip.X,y=screen.Y-grip.Y;
        if(!dragging){
            double dx=x-petX,dy=y-petY;
            if(dx*dx+dy*dy<16)return;
            HideHub();tray.Hide();CancelPlay();lockedAbove=bar.Top<petY;dragging=true;
        }
        if(ballLive)QueueLocalPaddle(x,y);else LocalPlace(x,y);
    }
    void EndLocalDrag(long stamp){
        if(!localMoving||stamp!=localGesture)return;
        FlushLocalPaddle();
        bool moved=dragging;
        localMoving=dragging=false;localGesture=0;positionEpoch++;
        if(active&&localMode&&!closed&&!ending&&moved){
            Place(petX,petY);RememberLocal();
        }
    }
    Point LocalScreen(Point p){
        var px=localPet.PointToScreen(p);
        return new Point(px.X*scaleX,px.Y*scaleY);
    }
}
