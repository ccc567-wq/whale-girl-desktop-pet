using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media.Imaging;

internal sealed partial class Whale {
    static readonly int[] swimHeadings={1,15,12,16,2,14,11,13};
    sealed partial class Scene {
        BitmapSource[] walk;
        // Plant, pass, spring, catch. The flukes trail the body at takeoff.
        public static BitmapSource Step(BitmapSource image,int row,int col) {
            bool left=row==2||row==14||row==16;
            bool front=row==11||row==12;
            bool side=row==1||row==2;
            double dy=(side?new[]{-3,1,-12,0}:front?new[]{-7,2,-6,2}:new[]{-2,1,-8,0})[col];
            double lean=(side?new[]{-2d,2.3,5.1,1.5}:front?new[]{-3.1,-1,3.1,1}:new[]{-1.5,2.3,4.1,1})[col]*(left?-1:1);
            int ty=side?150:row==11?158:row==12?154:row<=14?149:152;
            double lag=new[]{9d,-6,-16,4}[col];
            var drawing=new DrawingVisual();
            using(var d=drawing.RenderOpen()){
                d.PushTransform(new TranslateTransform(front?new[]{-2,0,2,0}[col]:0,dy));
                d.PushTransform(new RotateTransform(lean,96,112));
                Calf(d,left?177:15,ty,1.06,lag,left);
                if(front&&col==3)d.PushTransform(new ScaleTransform(-1,1,96,0));
                d.DrawImage(image,new Rect(0,0,192,208));
                if(front&&col==3)d.Pop();
                Calf(d,left?177:15,ty,1.06,lag,left,true);
                d.Pop();d.Pop();
            }
            var bmp=new RenderTargetBitmap(192,208,96,96,PixelFormats.Pbgra32);bmp.Render(drawing);bmp.Freeze();return bmp;
        }
        public BitmapSource Walk(int swimHeading,int col){
            if(walk==null)walk=new BitmapSource[32];
            int k=swimHeading*4+col;
            if(walk[k]==null){
                if(strip==null)strip=TakeSheet("swim.png");
                var frame=new CroppedBitmap(strip,new Int32Rect(192*col,208*swimHeading,192,208));frame.Freeze();
                walk[k]=Step(frame,swimHeadings[swimHeading],col);
                if(++bakedSteps==walk.Length)strip=null;
            }
            return walk[k];
        }
        BitmapSource strip;
        int bakedSteps;
    }
    // Keep motion cues on the existing transparent light layer. Never capture input.
    sealed class Foam:FrameworkElement{
        public Foam(){froth.Freeze();blueLine.Freeze();}
        public double power,phase,finish,ux,uy;
        public bool on;
        readonly Pen froth=new Pen(B("#C0F7FEFF"),1.8),blueLine=new Pen(B("#AB68BCF1"),3.2);
        readonly Brush fill=B("#746FD4FD");
        protected override void OnRender(DrawingContext d){
            if(!on)return;
            if(finish>0){
                double t=finish;
                d.PushOpacity(Math.Pow(1-t,1.35));
                var ctr=new Point(96,192);
                d.DrawEllipse(null,blueLine,ctr,23+65*t,3+10*t);
                d.DrawEllipse(null,froth,ctr,22+65*t,3+10*t);
                for(int i=-1;i<=1;i+=2)for(int j=0;j<3;j++){
                    double f=t*(1.2+j*.18);
                    if(f<1)DrawDrop(d,96+i*(28+f*(51-j*10)),188-(37-9*j)*4*f*(1-f),4.7-j*.9);
                }
                d.Pop();return;
            }
            if(power<.04)return;
            for(int i=0;i<6;i++){
                double t=(phase+i*.382)%1;
                double offset=(i%2==0?1:-1)*(11+i*4);
                double x=96-ux*(55+35*t)-uy*offset;
                double y=133-uy*(37+17*t)+ux*offset-47*t;
                d.PushOpacity(Math.Min(1,power*1.6)*Math.Sin(Math.PI*t));
                DrawDrop(d,Math.Max(8,Math.Min(184,x)),Math.Max(9,Math.Min(197,y)),2+i%3*1.75);
                d.Pop();
            }
        }
        void DrawDrop(DrawingContext d,double x,double y,double r){
            d.DrawEllipse(fill,froth,new Point(x,y),r,r);
            d.DrawEllipse(Brushes.White,null,new Point(x-r*.3,y-r*.3),r*.28,r*.28);
        }
    }
    Foam foam=new Foam{Width=192,Height=208,IsHitTestVisible=false};
    Slot surfTimer=new Slot(){Interval=TimeSpan.FromMilliseconds(32)};
    double surfTime,stepTime,releaseAt,dist,swimX,swimY,stride;
    int swimHeading;
    bool inWater;
    void Surf(double dx,double dy,double now){
        if(prayerInput||Silent||!SystemParameters.ClientAreaAnimation||(!shimmer&&!localMode))return;
        if(!inWater){
            inWater=true;stepTime=now-17;surfTime=now;swimX=swimY=dist=stride=0;
            foam.power=0;foam.finish=0;foam.phase=0;
            if(localMode)sleepyEyes.Stop();
            if(!testing)surfTimer.Start();
        }
        double dt=Math.Max(1,Math.Min(100,now-stepTime)),len=Math.Sqrt(dx*dx+dy*dy);
        stepTime=now;dist+=len;
        double a=1-Math.Exp(-dt/56);
        swimX+=(dx/dt-swimX)*a;swimY+=(dy/dt-swimY)*a;
        if(Math.Abs(swimX)+Math.Abs(swimY)>.008){
            double angle=Math.Atan2(swimY,swimX)*4/Math.PI;
            if(dist<6||Math.Abs(Math.IEEERemainder(angle-swimHeading,8))>.63)swimHeading=((int)Math.Round(angle)+8)%8;
        }
    }
    void SurfFrame(double now){
        if(prayerInput||!active||closed||!SystemParameters.ClientAreaAnimation||(!localMode&&!shimmer)){StopSurf();return;}
        double dt=Math.Max(0,Math.Min(100,now-surfTime));surfTime=now;
        if(!inWater){
            if(now-releaseAt>=490){StopSurf();return;}
            foam.finish=Math.Max(.001,(now-releaseAt)/490);
        }else{
            double v=Math.Sqrt(swimX*swimX+swimY*swimY);
            if(v>.008){foam.ux=swimX/v;foam.uy=swimY/v;}
            double rate=Math.Min(1,v/1.35)*Math.Exp(-Math.Max(0,now-stepTime-50)/68);
            foam.power=Math.Min(1,rate*2+.26)*Math.Min(1,dist/15)*Math.Max(0,1-Math.Max(0,now-stepTime-105)/170);
            foam.phase+=dt*(.00095+rate*.00175);
            if(localMode){
                stride+=dt*(.0048+.008*rate);
                localFace.Source=now-stepTime>180?art.Still(false):art.Walk(swimHeading,(int)stride%4);
            }
        }
        foam.on=shimmer;foam.InvalidateVisual();
    }
    void Beach(){
        if(!inWater)return;
        inWater=false;releaseAt=playtime.Elapsed.TotalMilliseconds;
        if(localMode){eyesClosed=false;localFace.Source=art.Still(false);sleepyEyes.Start();}
        if(dist<22||!shimmer)StopSurf();else SurfFrame(releaseAt);
    }
    void StopSurf(){
        inWater=false;surfTimer.Stop();foam.on=false;foam.InvalidateVisual();
        if(localMode&&!fullscreen&&!closed&&!sleepyEyes.IsEnabled){eyesClosed=false;localFace.Source=art.Still(false);sleepyEyes.Start();}
    }
}
