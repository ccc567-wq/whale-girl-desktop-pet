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
    sealed class Snapshot{
        public readonly double X,Y,Width;
        public readonly bool Local,Active,Top,Focus,Fullscreen,Quiet,Sound,Slow;
        public readonly int Busy,Done,Failed,Unread,Level;
        public Snapshot(Whale w){
            X=w.petX;Y=w.petY;Width=petWidth;Top=w.top;Local=w.localMode;Active=w.active;
            Focus=w.fun.Focus;Fullscreen=w.fullscreen;Quiet=w.Muted;Sound=w.fun.Sound;Level=w.fun.Level;
            var jobs=w.previousWork;
            if(jobs!=null){Busy=jobs.busy;Done=jobs.done;Failed=jobs.errors;Slow=jobs.slow.Count>0;}
            if(!w.inboxStale&&w.inbox!=null)foreach(var item in w.inbox)if(item.unread)Unread++;
        }
    }
    sealed class AppStateStore{
        public Snapshot Current{get;private set;}
        public readonly EventBus Bus;
        public AppStateStore(Whale w){Bus=new EventBus(w.Dispatcher);Current=new Snapshot(w);}
        public void Commit(Whale w){Current=new Snapshot(w);Bus.Send(Current);}
    }
    AppStateStore state;
    void Publish(){if(state!=null&&!closed)state.Commit(this);}
}
