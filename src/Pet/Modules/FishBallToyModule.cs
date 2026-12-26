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
    sealed class FishBallToyModule:Module,IWhaleToy{
        public FishBallToyModule(Whale owner):base(owner,"fishball","弹球与头球连顶"){}
        public bool Awake{get{return window!=null&&window.IsVisible;}}
        public struct Ball{
            public double X,Y,VX,VY,Squash;
            public int Combo;
            public void Step(Rect area,double dt){
                X+=VX*dt;Y+=(VY+725*dt)*dt;VY+=1450*dt;
                Squash*=Math.Exp(-18*dt);
                if(X<area.Left+30||X>area.Right-30){
                    X=Math.Max(area.Left+30,Math.Min(area.Right-30,X));VX*=-.74;
                }
                if(Y<area.Top+22){Y=area.Top+22;VY=Math.Abs(VY)*.74;}
                if(Y>=area.Bottom-22){
                    Y=area.Bottom-22;Squash=Math.Max(Squash,Math.Min(.38,Math.Abs(VY)/2300));
                    VY=VY<50?0:-.74*VY;VX*=VY==0?Math.Exp(-5*dt):.91;Combo=0;
                }
            }
            public int Hit(double cx,double top,double width,double speedX,double speedY=0){
                double u=(X-cx)/width, gap=Y+22-top-.235*width;
                // Resolve contact in the moving head's frame of reference.
                if(VY-speedY>0&&Math.Abs(u)<=.34&&gap>=0&&gap<=Math.Max(16,width*.155)){
                    VX=Math.Max(-760,Math.Min(760,VX*.32+speedX*.38+u*490));
                    VY=-Math.Max(520,Math.Min(1060,695-speedY*.38));
                    Combo++;Squash=.32;return 1;
                }
                double v=(Y-top)/width;
                if(Math.Abs(u)<.39&&v>.23&&v<.57&&VX*VX+VY*VY>360000)return 2;
                return 0;
            }
        }
        public Ball b;
        ToyWindow window;Image sprite,sparkle;TextBlock score;
        bool held,mine;
        double headX,headY;
        void TrackHead(){headX=w.petX+petWidth*.5;headY=w.petY;}
        double last,restSince,foot,freeze,allow,px,py,sample,tag;
        IntPtr handle;
        IntPtr BallInput(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){
            if(msg==0x215||msg==0x1f){if(held)w.Emit(Cue.Drop);return IntPtr.Zero;}
            if(msg!=0x201&&msg!=0x203&&(!held||msg!=0x200&&msg!=0x202))return IntPtr.Zero;
            int data=unchecked((int)lp.ToInt64());
            var local=new Point((short)data,(short)(data>>16));
            var dip=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformFromDevice.Transform(local);
            var screen=window.PointToScreen(dip);
            if(msg==0x201||msg==0x203){
                if(!new Rect(Canvas.GetLeft(sprite),Canvas.GetTop(sprite),sprite.Width,sprite.Height).Contains(dip))return IntPtr.Zero;
                SetCapture(hwnd);if(GetCapture()!=hwnd)return IntPtr.Zero;
                w.Emit(Cue.Grab,screen.X*w.scaleX,screen.Y*w.scaleY);
                if(!held&&GetCapture()==hwnd)ReleaseCapture();
            }else if(msg==0x202)w.Emit(Cue.Drop);
            else w.Emit(Cue.Drag,screen.X*w.scaleX,screen.Y*w.scaleY);
            handled=true;return IntPtr.Zero;
        }
        void Init(){
            if(window!=null)return;
            var canvas=new Canvas();
            sprite=new Image{Source=w.art.Ball,Stretch=Stretch.Fill};
            RenderOptions.SetBitmapScalingMode(sprite,BitmapScalingMode.HighQuality);
            var flash=new DrawingVisual();
            using(var dc=flash.RenderOpen())FiveChannelRig.BallFlash(dc,48,0,1);
            var bitmap=new RenderTargetBitmap(192,104,192,192,PixelFormats.Pbgra32);bitmap.Render(flash);bitmap.Freeze();
            sparkle=new Image{Width=96,Height=52,Source=bitmap,IsHitTestVisible=false};
            Canvas.SetTop(sparkle,36);canvas.Children.Add(sparkle);
            score=new TextBlock{FontSize=13,FontWeight=FontWeights.Bold,Foreground=Brushes.White,Background=Wash("#C94380AE","#CD37669F","#C91F3566"),Padding=new Thickness(6,2,6,2),IsHitTestVisible=false};
            canvas.Children.Add(sprite);canvas.Children.Add(score);
            Canvas.SetLeft(score,12);window=new ToyWindow(w,canvas,96,88);
            window.SourceInitialized+=delegate{
                handle=new WindowInteropHelper(window).Handle;
                HwndSource.FromHwnd(handle).AddHook(BallInput);
            };
        }
        void Draw(double now){
            double h=44*(1-b.Squash),width=62*(1+b.Squash);
            if(b.Squash<.001){b.Squash=0;h=44;width=62;}
            sprite.Width=width;sprite.Height=h;Canvas.SetLeft(sprite,48-width/2);Canvas.SetTop(sprite,80-h);
            sparkle.Opacity=tag==0?0:Math.Max(0,1-(now-tag+970)/270);
            score.Visibility=now<tag?Visibility.Visible:Visibility.Collapsed;
            w.MoveTo(window,b.X-48,b.Y-58);
        }
        public override void Stop(){
            if(w.ballLive){w.ballLive=false;w.PaddleClock(false);w.FlushPaddle();}
            r.Header=0;held=mine=false;restSince=-1;freeze=foot=tag=allow=0;r.Heart=r.Stunned=false;
            if(window!=null){if(handle!=IntPtr.Zero&&GetCapture()==handle)ReleaseCapture();window.Hide();}
        }
        public override void OnSignal(ref Signal s){
            double now=s.At,cx=w.petX+petWidth*.5;
            if(s.Kind==Cue.Throw){
                Init();Stop();s.Handled=true;
                b=new Ball{X=cx,Y=w.petY+petWidth*.68,VX=s.X==0?380:Math.Max(-1300,Math.Min(1300,s.X*9)),VY=s.Y==0?-780:Math.Max(-1300,Math.Min(1300,s.Y*9))};
                last=now;TrackHead();allow=now+330;Draw(now);window.Show();w.ballLive=true;if(!w.testing)w.PaddleClock(true);c.Audio(0);w.RenderFor(now+250);return;
            }
            if(!Awake)return;
            if(s.Kind==Cue.Grab){
                tag=0;
                held=true;b.Combo=0;px=s.X;py=s.Y;sample=now;restSince=-1;b.VX=b.VY=0;r.Header=0;
                if(mine){c.Act(Pose.Catch,2100,Priority.UserGesture);c.Line("那是我的备用形象，还回来。");}
                freeze=foot=0;r.Stunned=mine=r.Heart=false;
            }
            if(s.Kind==Cue.Drag&&held){
                double k=1000/Math.Max(6,now-sample);
                b.X+=s.X-px;b.Y+=s.Y-py;
                b.VX=Math.Max(-1900,Math.Min(1900,(s.X-px)*k));b.VY=Math.Max(-1900,Math.Min(1900,(s.Y-py)*k));
                px=s.X;py=s.Y;sample=now;restSince=-1;Draw(now);
            }
            if(s.Kind==Cue.Drop&&held){
                held=false;if(GetCapture()==handle)ReleaseCapture();if(now-sample>90)b.VX=b.VY=0;
                last=now;restSince=-1;TrackHead();allow=now;w.RenderFor(now+250);
            }
            if(s.Kind!=Cue.Frame)return;
            w.RenderFor(now+250);
            if(held)return;
            r.Header=tag>0?Math.Max(0,Math.Min(1,(tag-now-720)/180)):0;
            double dt=Math.Max(0,Math.Min(.12,(now-last)/1000));last=now;
            double startX=headX,startY=headY;TrackHead();
            double dx=headX-startX,dy=headY-startY;
            if(mine){
                if(now-restSince>=12000-1e-6){Stop();return;}
                double f=1-Math.Exp(-10*dt);
                b.X+=(cx+petWidth*.32-b.X)*f;b.Y+=(w.petY+petWidth*.9-b.Y)*f;Draw(now);return;
            }
            if(freeze>0){
                if(now<freeze)return;
                freeze=0;r.Stunned=false;b.VX=b.X<cx?-860:860;b.VY=-620;allow=now+430;
                if(!w.dragging&&!w.holding&&!w.OpenBook){c.Act(Pose.Grumpy,2300,Priority.UserGesture);c.Line("拿我同类砸我，你礼貌吗。");}c.Audio(2);
            }
            var area=w.areaCache;
            double vx=dx/Math.Max(.008,dt),vy=dy/Math.Max(.008,dt);
            // Bound both the time step and head travel. Fast sweeps cannot skip a small pet.
            int n=Math.Max(1,Math.Min(128,(int)Math.Ceiling(Math.Max(dt*180,Math.Max(Math.Abs(dx),Math.Abs(dy))/6))));
            for(int j=1;j<=n;j++){
                double h=dt/n;b.Step(area,h);
                if(now-dt*1000*(n-j)/n<allow)continue;
                double x=startX+dx*j/n,y=startY+dy*j/n;
                int hit=b.Hit(x,y,petWidth,vx,vy);
                if(hit==1){
                    b.Y=Math.Max(area.Top+22,y+petWidth*.235-22);r.Header=1;
                    allow=now+145;
                    if(!w.dragging&&!w.holding&&!w.OpenBook)c.Act(Pose.Hop,760,Priority.UserGesture);
                    c.Audio(0);score.Text="连顶 ×"+b.Combo;tag=now+970;
                    if(b.Combo>w.fun.Best){w.fun.Best=b.Combo;w.dirtyFun=true;}
                    break;
                }else if(hit==2){
                    freeze=now+350;r.Stunned=true;
                    if(!w.dragging&&!w.holding&&!w.OpenBook)c.Act(Pose.Duck,420,Priority.UserGesture);
                    break;
                }
            }
            bool resting=b.Y>=area.Bottom-22.01&&b.VY==0&&Math.Abs(b.VX)<8;
            if(!resting)restSince=-1;
            else if(restSince<0)restSince=now;
            else if(now-restSince>=12000-1e-6){Stop();return;}
            if(resting&&Math.Abs(b.X-cx)<petWidth*.82&&Math.Abs(b.Y-w.petY-petWidth)<petWidth*.39&&Math.Abs(b.VX)+Math.Abs(b.VY)<24){
                if(foot==0)foot=now;
                if(now-foot>=3000-1e-6){r.Heart=mine=true;if(!w.dragging&&!w.holding&&!w.OpenBook)c.Act(Pose.Catch,1800,Priority.ModuleDrama);}
            }else foot=0;
            Draw(now);
        }
    }
}
