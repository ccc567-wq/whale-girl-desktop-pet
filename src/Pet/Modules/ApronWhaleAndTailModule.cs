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
    sealed class ApronWhaleAndTailModule:Module{
        double start=-10000,next=27000,tailAt=-5000;
        int tail,variant;bool caught,answer,turn;
        public ApronWhaleAndTailModule(Whale owner):base(owner,"apron","围裙小鲸鱼与鲸尾"){}
        public override void Stop(){start=-10000;tail=0;r.Peek=r.Tail=r.Droop=0;r.Right=r.Push=r.Cookie=r.Hide=r.Nap=false;}
        public void Begin(double at,int kind){
            variant=kind;start=at;answer=false;
            if(kind==0)c.Line("今天谁都不许偷懒。");
            w.RenderFor(at+5800);
        }
        public override void OnSignal(ref Signal s){
            double at=s.At;
            if(s.Kind==Cue.Pointer){turn=s.X>w.petX+petWidth/2;return;}
            if(s.Kind==Cue.Line){
                string line=s.Text;
                int style=line.Contains("没开心")?1:line.Contains("没生气")?2:line.Contains("不困")?3:line.Contains("随便你摸")?4:0;
                if(style==0)return;
                tail=style;tailAt=at+400;caught=w.dice.Next(4)==0;w.RenderFor(at+3350);return;
            }
            if(s.Kind==Cue.Logic&&!w.Muted&&!w.HubOpen&&!w.ballLive&&at>next&&w.fun.Level>0){
                next=at+90000/w.fun.Level+w.dice.Next(25000);
                if(w.OpenBook)Begin(at,2);
                else if(w.art.pose==Pose.Idle&&!w.speech.IsVisible&&!w.dragging&&!w.rightHeld)
                    Begin(at,w.dice.Next(3));
            }
            if(s.Kind==Cue.Result&&s.X>0&&w.fun.Level>0)Begin(at,3);
            if(s.Kind!=Cue.Frame)return;
            double t=at-start;
            r.Push=t>1700&&t<2200;r.Nap=variant==0;r.Cookie=variant==1;r.Hide=variant==3;
            r.Peek=t<500||t>5600?0:t<2150?Math.Min(1,Math.Min((t-500)/280,(2150-t)/340)):
                t>=4150?Math.Min(1,Math.Min((t-4150)/280,(5600-t)/300)):0;
            if(!answer&&t>1350&&t<1800&&variant==0){answer=true;c.Line("……除了它。");}
            double u=at-tailAt;
            if(tail==0||u<0)return;
            r.Right=tail==4&&turn;
            r.Droop=tail==3?22:tail==4?-18:0;
            r.Tail=tail==1?4*Math.Sin(u*.031):tail==2?7*Math.Sin(u*.016):tail==3?-3:3;
            if(u>1700&&caught&&!w.rightHeld){
                caught=false;c.Act(Pose.Catch,1250,Priority.ModuleDrama);c.Line("你到底站哪边的？");
            }
            if(u>=2700){tail=0;r.Right=false;r.Tail=r.Droop=0;}
        }
    }
}
