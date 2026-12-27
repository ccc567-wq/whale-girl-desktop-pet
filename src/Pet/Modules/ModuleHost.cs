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
    interface IModuleContext{
        Snapshot State{get;}
        double Time{get;}
        FiveChannelRig Rig{get;}
        void Line(string s);
        void Audio(int id);
        void Act(Pose pose,int ms,Priority rank);
    }
    sealed class Context:IModuleContext{
        readonly Whale w;
        public Context(Whale owner){w=owner;}
        public Snapshot State{get{return w.state.Current;}}
        public double Time{get{return w.Now;}}
        public FiveChannelRig Rig{get{return w.art.rig;}}
        public void Line(string s){if(!w.HubOpen&&!(w.ReadingCaption&&w.speech.IsVisible))w.Say(s,null,true);}
        public void Audio(int id){w.Sound(id);}
        public void Act(Pose p,int ms,Priority rank){w.Play(p,ms,1,rank);}
    }
    interface IWhaleModule{string Id{get;}string Title{get;}void Stop();}
    interface IBehaviorModule:IWhaleModule{void OnSignal(ref Signal s);}
    interface IWhaleToy:IBehaviorModule{bool Awake{get;}}
    enum Cue{Logic,Frame,Data,Pointer,Hair,Release,Fish,Throw,Head,Lift,Line,Result,Knock,Grab,Drag,Drop,Reply}
    struct Signal{
        public Cue Kind;public double X,Y,At;public string Text;public bool Handled;
        public Signal(Cue kind,double at,double x=0,double y=0,string text=null){
            Kind=kind;At=at;X=x;Y=y;Text=text;Handled=false;
        }
    }
    abstract class Module:IBehaviorModule{
        public string Id{get;private set;}public string Title{get;private set;}
        protected readonly Whale w;
        protected readonly IModuleContext c;
        protected FiveChannelRig r{get{return c.Rig;}}
        protected Module(Whale owner,string id,string title){w=owner;c=new Context(owner);Id=id;Title=title;}
        public abstract void OnSignal(ref Signal s);
        public virtual void Stop(){}
    }
    sealed class ModuleHost:IDisposable{
        internal sealed class Entry{
            public IBehaviorModule Item;public int Errors;public double LastError;
        }
        readonly Whale w;
        readonly IDisposable subscription;
        public readonly List<Entry> All=new List<Entry>();
        public readonly Queue<string> Log=new Queue<string>();
        public ModuleHost(Whale owner,params IBehaviorModule[] items){
            w=owner;foreach(var item in items)All.Add(new Entry{Item=item});
            subscription=w.state.Bus.Subscribe<Snapshot>(delegate(Snapshot data){w.Emit(Cue.Data);});
        }
        public bool Enabled(Entry e){return e.Errors<3&&!w.fun.Disabled.Contains(e.Item.Id);}
        public bool Enabled(string id){foreach(var e in All)if(e.Item.Id==id)return Enabled(e);return false;}
        void Record(Entry e,Exception ex){
            if(Log.Count>=32)Log.Dequeue();
            Log.Enqueue(e.Item.Id+" "+ex.GetType().Name);
        }
        public void Halt(Entry e){try{e.Item.Stop();}catch(Exception ex){Record(e,ex);}}
        public void Dispatch(ref Signal s){
            foreach(var e in All){
                if(!Enabled(e))continue;
                if(e.Errors>0&&w.Now-e.LastError>30000)e.Errors=0;
                try{e.Item.OnSignal(ref s);}
                catch(Exception ex){
                    Record(e,ex);e.LastError=w.Now;
                    if(++e.Errors>=3){Halt(e);w.Fault(e.Item.Title,ex);}
                }
            }
        }
        public void Suspend(){foreach(var e in All)Halt(e);}
        public void Dispose(){subscription.Dispose();Suspend();}
    }
    ModuleHost modules;
    double Now{get{return playtime.Elapsed.TotalMilliseconds;}}
    double saveAt;
    bool canRun{get{return !Silent&&active&&playful&&!closed;}}
    bool Emit(Cue kind,double x=0,double y=0,string text=null){
        if(modules==null||!canRun)return false;
        var s=new Signal(kind,Now,x,y,text);modules.Dispatch(ref s);return s.Handled;
    }
    void InitModules(){
        emotion.Bond=fun.Bond;state=new AppStateStore(this);
        wood=new ShellWoodfishModule(this);
        modules=new ModuleHost(this,new ApronWhaleAndTailModule(this),new FishBallToyModule(this),
            new DizzyAndAhogeModule(this),wood,new BanterBubbleUpgrade(this),new ComedyDramaAndTheaterModule(this));
    }
    void RenderFor(double until){
        renderUntil=Math.Max(renderUntil,until);
        if(!testing&&!render.IsEnabled){render.Start();scheduler.PromptFrame();}
    }
    double renderUntil;
    volatile bool ballLive;
    double paddleStamp;
    void PaddleClock(bool on){
        CompositionTarget.Rendering-=PaddleFrame;
        if(on){paddleStamp=Now-20;CompositionTarget.Rendering+=PaddleFrame;}
    }
    void PaddleFrame(object sender,EventArgs args){
        if(ballLive&&canRun&&Now-paddleStamp>=9)ModuleFrame();
    }
    void ModuleFrame(){
        if(!canRun){render.Stop();return;}
        if(ballLive){
            // Let composition drive active play. The ordinary clock remains a fallback
            // if WPF suspends rendering (occlusion, remote session, display change).
            if(Now-paddleStamp<9)return;
            paddleStamp=Now;
#if VERIFY
            if(paddleSample!=null)paddleSample();
#endif
            FlushPaddle();
        }else if(Now>renderUntil)render.Stop();
        art.rig.Age=Now;Emit(Cue.Frame);
        if(art.pose!=Pose.Idle||art.rig.Overlay)art.InvalidateVisual();
        if(art.pose==Pose.Idle){
            if(art.rig.Overlay){
                AlignReaction();art.Opacity=1;if(!reaction.IsVisible)reaction.Show();
            }else if(reaction.IsVisible)reaction.Hide();
        }
    }
    void Logic(){
        ApplySilence();DismissOutside();emotion.Decay();RetrySettings();art.TrimPrefetch(Slot.Time());
        if(emotion.Bond!=fun.Bond){fun.Bond=emotion.Bond;dirtyFun=true;}
        if(dirtyFun&&!dragging&&Now>=saveAt){saveAt=Now+12000;SaveFun();}
        if(!active||!playful)return;
        PollWork();WorkPose();
        if(!canRun)return;
        if(!Muted&&!HubOpen&&!ballLive)Rest(Inactive());
        Emit(Cue.Logic);
    }
    void FunMenu(CommandNode menu){
        Option(menu,"core.focus","专注模式",delegate{SetMode(fun.Focus?0:2);},fun.Focus);
        Option(menu,"fun.sound","微音效",delegate{fun.Sound=!fun.Sound;if(!fun.Sound)audio.Stop();else Sound(0);SaveFun();},fun.Sound);
        var level=menu.Group("fun.level","自发动作频率");
        int n=0;
        foreach(string name in new[]{"关闭","自然","活泼","整活"}){
            int index=n++;Option(level,"level."+index,name,delegate{fun.Level=index;SaveFun();Publish();},fun.Level==index);
        }
        var list=menu.Group("fun","趣味玩法");
        Option(list,"fun.fishball","甩出大肥鱼弹球",delegate{Emit(Cue.Throw);}).IsEnabled=canRun&&modules.Enabled("fishball");
        foreach(var e in modules.All){
            var entry=e;string id=e.Item.Id;
            Option(list,id=="fishball"?"fun.ballEnabled":"fun."+id,e.Item.Title+(e.Errors>=3?"（暂停）":""),delegate{
                if(modules.Enabled(entry)){fun.Disabled.Add(id);modules.Halt(entry);}
                else{fun.Disabled.RemoveAll(value=>value==id);entry.Errors=0;health.Ok(entry.Item.Title);Emit(Cue.Logic);}
                SaveFun();Publish();if(canRun)RenderFor(Now+180);art.InvalidateVisual();
            },modules.Enabled(e));
        }
    }
}
