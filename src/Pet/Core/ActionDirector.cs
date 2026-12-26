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
    enum Priority {Idle=0,Ambient=10,WorkTyping=20,ModuleDrama=30,Chat=40,WorkResult=50,UserGesture=60,DragLift=70}
    sealed class ActionDirector{
        struct Result{public Pose pose;public long until;public bool slow;}
        readonly Queue<Result> queue=new Queue<Result>();
        public Priority Current;
        public static Priority Rank(Pose p){
            if(p==Pose.Typing)return Priority.WorkTyping;
            if(ResultPose(p))return Priority.WorkResult;
            if(p==Pose.Lift||p==Pose.Land)return Priority.DragLift;
            if(p==Pose.Chat)return Priority.Chat;
            if(p==Pose.Idle)return Priority.Idle;
            return Priority.UserGesture;
        }
        public bool Accept(Priority next,Pose current){
            if(current!=Pose.Idle&&Current>next)return false;
            Current=next;return true;
        }
        public void Clear(){queue.Clear();}
        public void Expire(long now){while(queue.Count>0&&queue.Peek().until<=now)queue.Dequeue();}
        public int Count{get{Expire(Slot.Time());return queue.Count;}}
        public bool Contains(Pose pose){foreach(Result r in queue)if(r.pose==pose)return true;return false;}
        public void Enqueue(Pose p,bool slow=false){
            long now=Slot.Time();Expire(now);
            int n=queue.Count;
            for(int i=0;i<n;i++){
                var old=queue.Dequeue();
                if(old.pose==p)slow|=old.slow;else queue.Enqueue(old);
            }
            queue.Enqueue(new Result{pose=p,until=now+25000,slow=slow});
        }
        public Pose Dequeue(out bool slow){var item=queue.Dequeue();slow=item.slow;return item.pose;}
    }
    readonly ActionDirector signs=new ActionDirector();
}
