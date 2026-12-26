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
    sealed class DizzyAndAhogeModule:Module{
        struct Arc{public double Time,Angle;}
        readonly Queue<Arc> arcs=new Queue<Arc>();
        double last,sum,lastTime,dizzyUntil,direction,reverse,release,velocity,stretch,lastStep;
        bool tracking;
        public DizzyAndAhogeModule(Whale owner):base(owner,"dizzy","画圈转晕与心形呆毛"){}
        public override void Stop(){arcs.Clear();tracking=false;release=sum=dizzyUntil=stretch=velocity=reverse=r.Hair=r.Lean=0;r.Stars=0;}
        public int Circle(double x,double y,double now){
            double len=x*x+y*y;
            if(len<400||len>32400){tracking=false;sum=reverse=0;arcs.Clear();return 0;}
            double angle=Math.Atan2(y,x);
            double delta=tracking&&now-lastTime<=400?Math.IEEERemainder(angle-last,Math.PI*2):0;
            last=angle;lastTime=now;tracking=true;
            if(now<dizzyUntil){
                reverse=Math.Max(0,reverse-delta*direction);
                if(reverse>=Math.PI-1e-6){dizzyUntil=reverse=0;return -1;}return 0;
            }
            while(arcs.Count>0&&now-arcs.Peek().Time>1800)sum-=arcs.Dequeue().Angle;
            arcs.Enqueue(new Arc{Time=now,Angle=delta});sum+=delta;
            if(Math.Abs(sum)<3*Math.PI-1e-6)return 0;
            direction=Math.Sign(sum);arcs.Clear();reverse=sum=0;dizzyUntil=now+2000;return 1;
        }
        public static void Spring(ref double x,ref double v,double dt){
            while(dt>0){
                double h=Math.Min(dt,.008);v+=(-430*x-11*v)*h;x+=h*v;dt-=h;
            }
        }
        public override void OnSignal(ref Signal s){
            double at=s.At;
            if(s.Kind==Cue.Pointer&&w.art.pose!=Pose.Prayer&&!w.Muted&&!w.HubOpen&&!w.ballLive&&!(w.ReadingCaption&&w.speech.IsVisible)&&!w.dragging&&!w.rightHeld){
                int result=Circle(s.X-w.petX-petWidth*.5,s.Y-w.petY-petWidth*NativeHeight*.5,at);
                if(result==1){
                    c.Act(Pose.Duck,2070,Priority.UserGesture);c.Line("是桌子不稳。我下盘很稳的。");w.RenderFor(at+2200);
                }else if(result<0){
                    r.Stars=r.Lean=0;c.Audio(0);c.Act(Pose.Wake,850,Priority.UserGesture);c.Line("解咒成功。我刚才只是顺着水流热身。");
                }
            }
            if(s.Kind==Cue.Lift){r.Hair=stretch=release=velocity=0;}
            if(s.Kind==Cue.Hair||s.Kind==Cue.Release){
                r.Hair=stretch=Math.Sqrt(s.X*s.X+s.Y*s.Y);r.HairAngle=Math.Atan2(s.X,-s.Y)*180/Math.PI;
                velocity=0;release=0;w.RenderFor(at+1700);
                if(s.Kind==Cue.Release){
                    release=lastStep=at;s.Handled=true;c.Audio(0);c.Act(Pose.Duck,1500,Priority.UserGesture);
                    c.Line("天线！拔了就连不上 DeepSeek 了！");
                }
            }
            if(s.Kind==Cue.Frame){
                double u=2000+at-dizzyUntil;
                r.Lean=at<dizzyUntil?17*Math.Exp(-u*.00095)*Math.Sin(u*.016):0;
                r.Stars=at<dizzyUntil?1:0;
                if(release>0){
                    Spring(ref stretch,ref velocity,Math.Min(.1,(at-lastStep)/1000));lastStep=at;
                    r.Hair=stretch;r.HairAngle=stretch*2;
                    if(at-release>1450)release=r.Hair=0;
                }else if(!w.rightHeld)r.Hair=0;
            }
        }
    }
}
