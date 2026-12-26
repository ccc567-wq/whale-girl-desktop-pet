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
    sealed class Slot{
        public event Action Tick;
        TimeSpan interval;
        public TimeSpan Interval{get{return interval;}set{interval=value;if(IsEnabled)Start();}}
        public bool IsEnabled{get;private set;}
        public long Due;
        public bool Faulted;
        public void Start(){IsEnabled=true;Due=Time()+Math.Max(1,(long)interval.TotalMilliseconds);}
        public void Stop(){IsEnabled=false;}
        public void Run(long now){if(IsEnabled&&now>=Due){Start();if(Tick!=null)Tick();}}
        static readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        public static long Time(){return elapsed.ElapsedMilliseconds;}
    }
    sealed class UnifiedScheduler:IDisposable{
        readonly System.Windows.Threading.DispatcherTimer alarm=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render);
        readonly Slot[] slots;
        readonly Whale owner;
        bool disposed;
        public UnifiedScheduler(Whale w,params Slot[] all){owner=w;slots=all;alarm.Tick+=Run;alarm.Interval=TimeSpan.FromMilliseconds(10);alarm.Start();}
        public void PromptFrame(){
            if(alarm.Interval.TotalMilliseconds>16)alarm.Interval=TimeSpan.FromMilliseconds(16);
        }
        void Run(object sender,EventArgs args){
            long now=Slot.Time(),due=now+100;
            for(int i=0;i<slots.Length&&!disposed;i++){
                Slot s=slots[i];
                if(!s.IsEnabled||s.Due>now)continue;
                try{s.Run(now);if(s.Faulted){s.Faulted=false;owner.health.Ok("定时任务 "+(i+1));}}
                catch(Exception ex){
                    if(owner.testing)throw;
                    s.Faulted=true;s.Due=now+2000;owner.Fault("定时任务 "+(i+1),ex);
                }
            }
            if(disposed)return;
            foreach(Slot s in slots)if(s.IsEnabled)due=Math.Min(due,s.Due);
            alarm.Interval=TimeSpan.FromMilliseconds(Math.Max(1,due-Slot.Time()));
        }
        public void Dispose(){disposed=true;alarm.Stop();alarm.Tick-=Run;foreach(Slot s in slots)s.Stop();}
    }
    readonly Slot logic=new Slot(),watch=new Slot(),guard=new Slot(),render=new Slot();
    UnifiedScheduler scheduler;
    void InitClock(){
        logic.Interval=TimeSpan.FromMilliseconds(100);logic.Tick+=Logic;
        watch.Interval=TimeSpan.FromMilliseconds(500);watch.Tick+=WatchRight;
        guard.Interval=TimeSpan.FromMilliseconds(950);guard.Tick+=CheckFullscreen;guard.Tick+=HideWeTypeBar;
        render.Interval=TimeSpan.FromMilliseconds(16);render.Tick+=ModuleFrame;
        if(!testing){CheckFullscreen();logic.Start();watch.Start();guard.Start();}
        scheduler=new UnifiedScheduler(this,sync,effects,talkClock,vanish,sleepyEyes,lips,surfTimer,logic,watch,guard,render,displayChange,wallFeedback,voiceTimeout);
    }
}
