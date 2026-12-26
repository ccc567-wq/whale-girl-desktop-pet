using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

internal sealed partial class Whale {
    enum Pose { Idle, Poke, Grumpy, Lift, Land, Pat, Sleep, Wake, Catch, Duck, Fish, Typing, Success, Failure, Chat, Hop, Punch, Prayer }


    Window reaction;
    Scene art;
    readonly Slot effects=new Slot();
    readonly System.Diagnostics.Stopwatch playtime=System.Diagnostics.Stopwatch.StartNew();
    double started,duration,lastDraw,lastX,speed,omega;
    bool playful=true;
    double firstPoke,lastPoke,pokeU,pokeV,annoyedUntil;
    // Count a deliberate burst at one spot using time at mouse release.
    bool ThirdPoke(double u,double v,double now){
        double dx=u-pokeU,dy=(v-pokeV)*NativeHeight;
        if(taps==0||now<lastPoke||now-lastPoke>500||now-firstPoke>850||dx*dx+dy*dy>.14*.14){
            taps=0;firstPoke=now;pokeU=u;pokeV=v;
        }
        lastPoke=now;
        if(++taps<3)return false;
        taps=0;return true;
    }
    int taps,extraPokes;
    [StructLayout(LayoutKind.Sequential)]struct LastAction {public uint size,tick;}
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastAction info);
    static uint Inactive(){
        LastAction q=new LastAction{size=8};
        return GetLastInputInfo(ref q)?unchecked((uint)Environment.TickCount-q.tick):0;
    }
    void BuildReactions(){
        art=new Scene();
        reaction=new Window{Title="鲸鱼娘互动",WindowStyle=WindowStyle.None,ShowActivated=false,
            ShowInTaskbar=false,AllowsTransparency=true,ResizeMode=ResizeMode.NoResize,Topmost=top,
            WindowStartupLocation=WindowStartupLocation.Manual,Focusable=false,IsHitTestVisible=false,
            Background=Brushes.Transparent,Content=new System.Windows.Controls.Viewbox{Child=art,Stretch=Stretch.Fill}};
        reaction.SourceInitialized+=delegate{
            var h=new WindowInteropHelper(reaction).Handle;
            SetStyle(h,-20,ReadStyle(h,-20)|0x080000A0);
        };
        reaction.Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){
            if(!closed&&!ending){e.Cancel=true;Quiet();}
        };
        effects.Tick+=delegate{Pulse();};
    }
    void ReactionState(){
        if(!active||closed||!playful){
            if(modules!=null){modules.Suspend();art.rig.Reset();render.Stop();}effects.Stop();ResetWork();Quiet();DisarmRight();taps=0;return;
        }
        if(!testing&&art.pose!=Pose.Idle)effects.Start();
    }
    void Quiet(){
        if(art.pose==Pose.Chat)HideCaption(true);
        if(art.pose==Pose.Prayer)wood.Pause();
        art.pose=Pose.Idle;signs.Current=Priority.Idle;effects.Stop();
        if(reaction.IsVisible)reaction.Hide();
        if(canRun&&art.rig.Overlay)RenderFor(Now+150);
    }
    [DllImport("user32.dll",EntryPoint="GetWindow")]
    static extern IntPtr ZNeighbour(IntPtr w,uint command);
    // Walk only the handles above our own bubble, bounded in case the order changes.
    static bool BehindPet(IntPtr bubble,IntPtr pet){
        if(bubble==IntPtr.Zero||pet==IntPtr.Zero)return false;
        IntPtr w=bubble;
        for(int i=0;i<128;i++){
            w=ZNeighbour(w,3); // GW_HWNDPREV
            if(w==IntPtr.Zero||w==bubble)break;
            if(w==pet)return true;
        }
        return false;
    }
    bool WorkLayer(){
        return art.pose==Pose.Prayer||art.pose==Pose.Chat||working||signs.Count!=0||art.pose==Pose.Typing||ResultPose(art.pose);
    }
    void ProtectWorkLayer(){
        if(!top||!reaction.IsVisible||!WorkLayer()||!localMode||localPet==null||!localPet.IsVisible)return;
        var host=new WindowInteropHelper(localPet).Handle;
        var h=new WindowInteropHelper(reaction).Handle;
        if(!BehindPet(h,host)||!IsWindowVisible(host))return;
        // Restore just this layer. Do not activate a window or reorder another application.
        var above=ZNeighbour(host,3);
        if(above==h)return;
        if(above==IntPtr.Zero||(ReadStyle(above,-20)&8)==0)above=new IntPtr(-1);
        SetWindowPos(h,above,0,0,0,0,0x213);
    }
    void AlignReaction(){
        if(art.pose==Pose.Idle&&!art.rig.Overlay)return;
        if(reaction.Width!=petWidth){reaction.Width=petWidth;reaction.Height=petWidth*NativeHeight;}
        MoveTo(reaction,petX,petY);
    }
    static int SpanMs(Pose p){
        switch(p){
            case Pose.Pat:return 5200;
            case Pose.Hop:return 1720;
            case Pose.Poke:return 1850;
            case Pose.Grumpy:return 3200;
            case Pose.Punch:return 3350;
            case Pose.Catch:return 2200;
            case Pose.Duck:return 2050;
            case Pose.Fish:return 5100;
            case Pose.Lift:return 2500;
            case Pose.Land:return 2350;
            case Pose.Sleep:return 4700;
            case Pose.Wake:return 2600;
            default:throw new ArgumentOutOfRangeException("p");
        }
    }
    void Play(Pose p,double ms,int side,Priority? priority=null){
        if(Silent&&p!=Pose.Typing&&!ResultPose(p))return;
        if(!active||closed||!playful)return;
        if(!signs.Accept(priority??ActionDirector.Rank(p),art.pose))return;
        if(art.pose==Pose.Prayer&&p!=Pose.Prayer)wood.Pause();
        if(art.pose==Pose.Chat&&p!=Pose.Chat)HideCaption(true);
        extraPokes=0;
        if(!testing){
            if(p==Pose.Poke)RememberGesture("戳脸");
            if(p==Pose.Punch||p==Pose.Grumpy)RememberGesture("生气");
            if(p==Pose.Hop)RememberGesture("点脚");
            if(p==Pose.Fish)RememberGesture("变鱼");
        }
        if(p==Pose.Punch)annoyedUntil=playtime.Elapsed.TotalMilliseconds+7000;
        started=lastDraw=playtime.Elapsed.TotalMilliseconds;
        reaction.Title=p==Pose.Prayer?"鲸鱼娘白饭祈愿":p==Pose.Chat?"鲸鱼娘说话":p==Pose.Typing?"鲸鱼娘敲键盘":p==Pose.Success?"鲸鱼娘举勾":p==Pose.Failure?"鲸鱼娘举叉":"鲸鱼娘互动";
        art.pose=p;art.side=side;art.sulking=started<annoyedUntil;
        if(p!=Pose.Land){art.tilt=0;art.rise=12;art.tailLag=0;}
        art.Opacity=1;art.remaining=ms;art.age=omega=speed=0;lastX=petX;duration=ms;autoShake=false;
        if(p==Pose.Pat&&art.sulking){annoyedUntil=0;taps=0;duration=ms+1950;art.remaining=duration;}
        AlignReaction();
        art.InvalidateVisual();
        if(!reaction.IsVisible)reaction.Show();
        if(top)SetWindowPos(new WindowInteropHelper(reaction).Handle,new IntPtr(-1),0,0,0,0,0x13);
        if(!testing){effects.Interval=TimeSpan.FromMilliseconds(20);effects.Start();}
    }
    void TransformFish(){if(!Emit(Cue.Fish))Play(Pose.Fish,SpanMs(Pose.Fish),1);}
    void Touch(double u,double v,double now){
        if(Silent||!active||!playful||closed||dragging||!OnBody(u,v))return;
        if(Ribbon(u,v)||(OpenBook&&Math.Abs(u-.5)<=.22&&v>=.52&&v<=.755)){
            taps=0;Sound(4);TurnBook();return;
        }
        if(v<.33){
            Notice("摸头",0);Sound(3);if(Emit(Cue.Head))return;
            taps=0;
            if(art.pose==Pose.Pat){
                // Renew the end time only. Preserve the current lean and heart phase.
                duration=Math.Max(duration,playtime.Elapsed.TotalMilliseconds-started+SpanMs(Pose.Pat));
            }else Play(Pose.Pat,SpanMs(Pose.Pat),1);
            return;
        }
        if(v<.57){
            if(art.pose==Pose.Punch)return;
            if(art.pose==Pose.Grumpy){
                taps=0;
                if(++extraPokes>=2)Play(Pose.Punch,SpanMs(Pose.Punch),1);
                return;
            }
            if(ThirdPoke(u,v,now)){
                annoyedUntil=playtime.Elapsed.TotalMilliseconds+6500;
                Play(Pose.Grumpy,SpanMs(Pose.Grumpy),1);
            }else if(taps==1||art.pose!=Pose.Poke)Play(Pose.Poke,SpanMs(Pose.Poke),u<.5?1:-1);
            return;
        }
        taps=0;
        if(v>=.815&&Math.Abs(u-.5)<=.21)Play(Pose.Hop,SpanMs(Pose.Hop),u<.5?-1:1);
        else if(v>=.8)return;
        else if(u<.26)Play(Pose.Catch,SpanMs(Pose.Catch),-1);
        else if(u>.74)Play(Pose.Duck,SpanMs(Pose.Duck),1);
        else if(Math.Pow((u-.5)/.117,2)+Math.Pow((v-.679)/.075,2)<=1)TransformFish();
    }
    void DrawPose(double now){
        if(art.pose==Pose.Idle)return;
        art.age=Math.Max(0,now-started);
        art.remaining=duration-art.age;
        ProtectWorkLayer();
        if(art.age>=duration){
            if(art.pose==Pose.Lift)Play(Pose.Land,SpanMs(Pose.Land),1);
            else if(art.pose==Pose.Sleep)Play(Pose.Wake,SpanMs(Pose.Wake),1,signs.Current);
            else {
                // Reuse the same visible HWND between consecutive work and input poses.
                if(art.pose==Pose.Prayer)wood.Pause();
                art.pose=Pose.Idle;
                WorkPose();
                if(art.pose==Pose.Idle)Quiet();
            }
            return;
        }
        if(art.pose==Pose.Lift){
            if(autoShake)swingX=rightX+42*Math.Sin(art.age*.015);
            art.rise=Math.Min(19,Math.Max(8,13+(rightY-swingY)*.12));
            // Damped pendulum. Drive it by acceleration at the grip, pin the crown in place.
            double dt=Math.Min(.055,Math.Max(.004,(now-lastDraw)*.001));
            double vx=(swingX-lastX)/dt;
            omega+=Math.Max(-180,Math.Min(180,(vx-speed)*.126));
            omega+=(-108*art.tilt-7.9*omega)*dt;
            art.tilt=Math.Max(-18,Math.Min(18,art.tilt+omega*dt));
            art.tailLag+=(omega*.2-art.tailLag)*(1-Math.Exp(-10*dt));
            lastX=swingX;speed=vx;
        }
        double opacity=1;
        if(!WorkLayer()&&art.pose!=Pose.Lift&&art.pose!=Pose.Sleep){
            double fade=Math.Max(0,Math.Min(1,art.remaining/(art.pose==Pose.Pat?460:320)));
            opacity=fade*fade*(3-2*fade);
        }
        art.Opacity=WorkLayer()?1:Math.Min(opacity,art.Opacity+Math.Max(0,now-lastDraw)/180);
        lastDraw=now;art.InvalidateVisual();
    }
    void Rest(uint idle){
        if(rightHeld||dragging)return;
        if(idle>=180000&&art.pose==Pose.Idle)Play(Pose.Sleep,double.PositiveInfinity,1,Priority.Ambient);
        else if(idle<180000&&art.pose==Pose.Sleep&&double.IsInfinity(duration))Play(Pose.Wake,SpanMs(Pose.Wake),1);
    }
    void Pulse(){
        if(!active||!playful||closed){ReactionState();return;}
        double now=playtime.Elapsed.TotalMilliseconds;
        if(art.pose==Pose.Idle&&!rightHeld){effects.Stop();return;}
        if(rightHeld)MoveRight(swingX,swingY,now);
        else WorkPose();
        DrawPose(now);
        var period=TimeSpan.FromMilliseconds(rightHeld?16:art.pose==Pose.Typing?20:art.pose==Pose.Prayer?(art.prayer.Eating?24:96):
            art.pose==Pose.Chat?(lips.IsEnabled?30:85):art.pose==Pose.Sleep?130:art.pose!=Pose.Idle?24:85);
        if(effects.Interval!=period)effects.Interval=period;
    }
    static readonly Pose[] choices={Pose.Lift,Pose.Pat,Pose.Poke,Pose.Grumpy,Pose.Catch,Pose.Duck,Pose.Fish,Pose.Sleep,Pose.Wake,Pose.Land,Pose.Hop,Pose.Punch};
    static readonly string[] names={"提起摇晃再放下","摸头","戳脸摆头","鼓脸生气","抓鼠标","躲闪","变成大肥鱼","打盹再醒来","伸懒腰","落地整理头发","怕痒跳一下","气呼呼小拳拳"};
    static readonly string[] hints={"右键向上拖","右键点或横抚头顶","右键点一下脸颊","同一处快速右键三下","点左侧袖子","点右侧袖子","点围裙小鲸鱼","","","","点左脚或右脚","鼓脸时再戳两下"};

    void AddActions(CommandNode rootMenu){
        var group=rootMenu.Group("core.actions","互动动作");group.IsEnabled=playful;
        for(int k=0;k<choices.Length;k++){
            int i=k;
            var action=Option(group,"pose."+choices[i],names[i],delegate{
                if(!canRun)return;
                CancelPlay();taps=0;
                if(choices[i]==Pose.Grumpy)annoyedUntil=playtime.Elapsed.TotalMilliseconds+6500;
                rightX=swingX=petX;rightY=swingY=petY;
                art.tilt=0;art.rise=13;
                if(choices[i]==Pose.Fish)TransformFish();else Play(choices[i],SpanMs(choices[i]),choices[i]==Pose.Catch?-1:1);
                autoShake=choices[i]==Pose.Lift;
            });
            action.IsEnabled=playful;
            action.InputGestureText=hints[i];
        }
    }
}
