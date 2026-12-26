using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

internal sealed partial class Whale {
    ShellWoodfishModule wood;
    // Time is relative to the seated pose. No per-click timers or queued punches.
    sealed class RicePrayer {
        public const double Wait=420,SmileAt=350,Finish=1460,MealLength=3350,BowlDown=2780;
        public double hit,tilted,meal,result,contact;
        public bool raised;
        public int keyboard;
        public int streak,sign;
        public Geometry word;
        public void Begin(int lastStroke=-1){
            keyboard=lastStroke;
            hit=tilted=result=-10000;meal=double.PositiveInfinity;
            streak=sign=0;word=null;raised=false;
        }
        public bool Eating{get{return !double.IsInfinity(meal);}}
        public void Strike(double ms,string text){
            contact=Math.Max(46,Math.Min(118,(ms-hit)*.43));
            // A run earns one reaction. While the mallet is busy, wait for a rest.
            // Once she reaches for the pot, impacts still count but never reset her pose.
            if(ms<tilted)tilted=ms+Wait;
            else if(ms>=tilted+Finish){
                streak=ms-hit<=620?streak+1:1;
                if(streak>=8){tilted=ms+Wait;streak=0;}
            }
            hit=ms;
            var label=new FormattedText(text,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,new Typeface(new FontFamily("Microsoft YaHei UI"),FontStyles.Normal,
                FontWeights.Bold,FontStretches.Normal),14,Brushes.White,1.0);
            word=label.BuildGeometry(new Point(-label.Width/2,0));word.Freeze();
        }
        public int Cel(double ms){
            if(Eating)return ms-meal<BowlDown?5:0;
            double response=ms-tilted;
            if(response>=0&&response<Finish)return response<SmileAt?3:4;
            double t=ms-hit;
            if(t>=0&&t<contact)return 2;
            if(raised||t>=0&&t<510)return 1;
            return ms<340?4:0;
        }
    }

    sealed class ShellWoodfishModule:Module,IWhaleToy{
        public ShellWoodfishModule(Whale owner):base(owner,"woodfish","白饭祈愿 · 敲木鱼"){}
        static readonly string[] Benefits={"白饭 +1","饭量 +1","Bug −1","审稿人慈悲 +1","实验成功率 +1","导师心情 +1",
            "今日不返工 +1","米缸库存 +1","焦虑 −1","头发 +1","返修 −1","功德 +1"};
        ToyWindow window;
        int last=-1;
        public bool Wanted{get;private set;}
        public bool Awake{get{return window!=null&&window.IsVisible;}}
        RicePrayer prayer{get{return w.art.prayer;}}
        bool leftDown,rightDown,moved;
        Point press;
        double originX,originY;
        IntPtr handle;
        public void Follow(){
            if(window==null)return;
            if(window.Width!=petWidth||window.Height!=petWidth*NativeHeight){
                window.Width=petWidth;window.Height=petWidth*NativeHeight;
                ((Border)window.Content).CornerRadius=new CornerRadius(petWidth*72/192);
            }
            w.MoveTo(window,w.petX,w.petY);
        }
        void EndPress(){
            if(leftDown){prayer.raised=false;w.art.InvalidateVisual();}
            leftDown=rightDown=false;
            if(handle!=IntPtr.Zero&&GetCapture()==handle)ReleaseCapture();
            if(moved){
                moved=false;w.dragging=false;
                if(!w.closed&&w.active){w.Place(w.petX,w.petY);w.RememberLocal();}
            }
        }
        void DragTo(Point point){
            double dx=(point.X-press.X)*w.scaleX,dy=(point.Y-press.Y)*w.scaleY;
            if(!moved){
                if(dx*dx+dy*dy<36)return;
                moved=true;prayer.raised=false;
                w.lockedAbove=w.bar.Top<w.petY;w.dragging=true;
                w.HideHub();w.tray.Hide();
            }
            w.LocalPlace(originX+dx,originY+dy);
        }
        IntPtr DrumInput(IntPtr h,int message,IntPtr wp,IntPtr lp,ref bool handled){
            if(message==0x1f||message==0x215){
                if(leftDown||rightDown)EndPress();
                return IntPtr.Zero;
            }
            if(!Awake||!Wanted||!w.canRun||w.art.pose!=Pose.Prayer)return IntPtr.Zero;
            if(message!=0x201&&message!=0x203&&message!=0x202&&message!=0x204&&message!=0x206&&message!=0x205&&
               (message!=0x200||!leftDown))return IntPtr.Zero;
            int xy=unchecked((int)lp.ToInt64());
            Bounds box;if(!GetWindowRect(h,out box))return IntPtr.Zero;
            var point=new Point(box.l+(short)xy,box.t+(short)(xy>>16));
            handled=true;
            switch(message){
                case 0x201:case 0x203:
                    if(leftDown||rightDown)EndPress();
                    press=point;originX=w.petX;originY=w.petY;
                    SetCapture(h);if(GetCapture()!=h)break;leftDown=true;
                    if(!prayer.Eating){prayer.raised=true;w.art.InvalidateVisual();}
                    break;
                case 0x200:
                    if((wp.ToInt64()&1)==0)EndPress();
                    else DragTo(point);
                    break;
                case 0x202:
                    if(leftDown){
                        DragTo(point);
                        bool tap=!moved;EndPress();
                        if(tap)w.Emit(Cue.Knock);
                    }
                    break;
                case 0x204:case 0x206:
                    if(!leftDown){SetCapture(h);rightDown=GetCapture()==h;press=point;}
                    break;
                case 0x205:
                    if(rightDown){
                        EndPress();
                        if((point-press).Length*w.scaleX<6){
                            w.fun.Disabled.Add(Id);Stop();w.SaveFun();w.Publish();
                        }
                    }
                    break;
            }
            return IntPtr.Zero;
        }
        void Pad(){
            if(window==null){
                var hit=new Border{Background=B("#02000000"),Cursor=Cursors.Hand};
                window=new ToyWindow(w,hit,32,24);
                window.SourceInitialized+=delegate{
                    handle=new WindowInteropHelper(window).Handle;
                    HwndSource.FromHwnd(handle).AddHook(DrumInput);
                };
            }
            Follow();
            if(!Awake){
                w.SoloPrayer(true);
                window.Show();
            }
        }
        public void Pause(){
            EndPress();
            if(Awake)window.Hide();
            w.SoloPrayer(false);
        }
        public void Sit(){
            if(!Wanted||!w.canRun||w.dragging||w.rightHeld||w.ballLive||w.holding)return;
            var pose=w.art.pose;
            if(pose!=Pose.Prayer||prayer.Eating){
                if(pose!=Pose.Idle&&pose!=Pose.Typing&&pose!=Pose.Sleep&&pose!=Pose.Prayer&&!ResultPose(pose))return;
                int stroke=pose==Pose.Typing?w.art.Stroke:-1;
                w.Play(Pose.Prayer,double.PositiveInfinity,1,Priority.UserGesture);
                if(w.art.pose!=Pose.Prayer)return;
                prayer.Begin(stroke);w.signs.Current=Priority.Chat;
                w.RenderFor(w.Now+430);
            }
            Pad();
            if(!w.Muted&&w.signs.Count>0){
                double age=Math.Max(0,w.Now-w.started);
                if(age-prayer.result>=2200){
                    bool slow;
                    prayer.sign=w.signs.Dequeue(out slow)==Pose.Success?1:-1;prayer.result=age;
                    w.RenderFor(w.Now+2180);
                }
            }
        }
        public override void Stop(){
            Wanted=false;EndPress();
            if(Awake)window.Hide();
            if(w.art.pose!=Pose.Prayer){w.SoloPrayer(false);return;}
            if(!w.canRun||!w.fun.Disabled.Contains(Id)){w.Quiet();return;}
            prayer.meal=Math.Max(0,w.Now-w.started);
            w.duration=prayer.meal+RicePrayer.MealLength;
            w.RenderFor(w.Now+RicePrayer.MealLength);w.art.InvalidateVisual();
        }
        public override void OnSignal(ref Signal s){
            if(s.Kind==Cue.Logic){
                if(!Wanted&&w.art.pose==Pose.Chat)w.InterruptCaption();
                Wanted=true;Sit();
            }else if(s.Kind==Cue.Throw&&w.ballLive&&w.art.pose==Pose.Prayer){
                Pause();w.Quiet();
            }else if(s.Kind==Cue.Knock&&Awake&&w.art.pose==Pose.Prayer&&!prayer.Eating){
                int next=w.dice.Next(Benefits.Length-(last<0?0:1));
                if(last>=0&&next>=last)next++;
                last=next;
                w.art.age=Math.Max(0,s.At-w.started);
                prayer.Strike(w.art.age,Benefits[next]);
                w.fun.Knocks++;w.dirtyFun=true;c.Audio(1);w.emotion.Feel(Feeling.Proud,1);
                w.RenderFor(Math.Max(s.At+950,w.started+prayer.tilted+RicePrayer.Finish));w.art.InvalidateVisual();s.Handled=true;
            }else if(s.Kind==Cue.Frame&&w.art.pose==Pose.Prayer){
                w.art.age=Math.Max(0,s.At-w.started);
            }
        }
    }
}