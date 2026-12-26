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
    sealed class ComedyDramaAndTheaterModule:Module{
        double patAt=-10000,relax,change,shiver,showUntil,ground;
        bool qualified;StageFx show;
        public ComedyDramaAndTheaterModule(Whale owner):base(owner,"drama","变鱼、摸头与任务动画"){}
        public override void Stop(){
            r.Fx=show=0;r.Speed=1;r.Shake=r.Drop=0;r.Guard=r.Shield=false;
            relax=change=shiver=showUntil=ground=0;patAt=-10000;
        }
        public int Stage;
        void Fish(double now){
            Stage=(w.emotion.Count("fish",now,30000,true)-1)%4+1;
            w.emotion.Feel(Feeling.Guilty,-7);r.Shield=false;change=shiver=0;
            if(Stage==2||Stage==3){
                r.Shield=true;shiver=now+1200;
                c.Act(Pose.Grumpy,1600,Priority.UserGesture);
                if(Stage==2)c.Line("这个按钮今天维修。");
                else change=now+680;
                w.RenderFor(now+1500);return;
            }
            c.Act(Pose.Fish,5100,Priority.UserGesture);
            c.Line(Stage==1?"刚刚那个不算，你眼花了。":"这次是我自己想变的。");
        }
        public override void OnSignal(ref Signal s){
            double at=s.At;var a=c.State;
            switch(s.Kind){
            case Cue.Fish:Fish(at);s.Handled=true;break;
            case Cue.Head:
                w.emotion.Feel(Feeling.Close,2);patAt=at;
                if(w.art.pose==Pose.Fish){s.Handled=true;c.Line("当鱼的时候摸的是哪儿啊？");break;}
                int n=w.emotion.Count("trick",at,45000,false);
                if(n>=3){s.Handled=true;c.Act(Pose.Hop,1400,Priority.UserGesture);c.Line("不用你提，我会。");}
                else if(n>=2){r.Guard=true;r.GuardLeft=1900;ground=relax=at+1900;w.RenderFor(at+2150);}
                break;
            case Cue.Lift:
                if(at-patAt<5500&&patAt>=0){
                    int tricks=w.emotion.Count("trick",at,45000,true);patAt=-10000;
                    if(tricks>=3)c.Line("果然！");
                    w.emotion.Feel(Feeling.Defiant,-10);
                }
                relax=ground=0;r.Guard=false;r.Droop=0;break;
            case Cue.Data:
                if(w.Muted||w.HubOpen||w.ballLive||w.dragging||w.art.pose==Pose.Prayer)break;
                bool good=a.Done>=3&&a.Failed==0;
                if(good&&!qualified)w.emotion.Feel(Feeling.Proud,6);
                qualified=good;
                if(w.fun.Level==0)break;
                if(w.art.pose==Pose.Typing||a.Busy>0)w.RenderFor(at+1900);
                break;
            case Cue.Result:
                show=s.X==0?StageFx.Patch:s.Y>0?StageFx.Slump:0;showUntil=at+4400;r.Fx=show;
                if(show==StageFx.Slump)c.Line("勾到了，我晚点起来。");
                w.RenderFor(at+4550);break;
            case Cue.Frame:
                if(change>0&&at>=change){
                    change=0;r.Shield=false;
                    if(w.art.pose==Pose.Grumpy){c.Act(Pose.Fish,5100,Priority.UserGesture);c.Line("……维修失败。");}
                }
                r.Shake=shiver>at?Math.Sin(at*(Stage==2?.018:.047))*1.7:0;
                if(shiver<=at)r.Shield=false;
                if(ground>at){r.Droop=12;r.GuardLeft=ground-at;}
                if(relax>0&&at>=relax){
                    relax=0;r.Guard=false;r.Droop=0;
                    if(w.art.pose==Pose.Pat)c.Line("这次……真的只是摸头啊。");
                }
                r.Fx=at<showUntil&&(show==StageFx.Slump&&w.art.pose==Pose.Success||
                    show==StageFx.Patch&&w.art.pose==Pose.Failure)?show:0;
                r.Speed=1;
                if(w.art.pose==Pose.Typing&&a.Level!=0){
                    r.Speed=a.Busy>=3?1.65:a.Busy==2?1.3:1;
                    r.Fx|=a.Busy>=3?StageFx.Rush:a.Busy==2?StageFx.Assist:0;
                }
                r.Drop=(r.Fx&StageFx.Slump)!=0?45*Math.Max(0,1-w.art.age/2100):0;
                break;
            }
        }
    }
}
