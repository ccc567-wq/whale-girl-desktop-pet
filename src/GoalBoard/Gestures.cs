using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace GoalBoard {
    // Coordinates used for layout are DIP. Keep the original on-screen position
    // in device pixels so updates never accumulate rounded deltas after a move.
    public sealed class Gestures {
        const int Left=1, Right=2, Top=4, Bottom=8;
        enum Phase { Idle, Waiting, Moving, Sizing }
        readonly Window host;
        readonly Func<bool> folded;
        readonly Action<double,double> resize;
        readonly Action save;
        Phase phase;
        Point originPx, downPx;
        Vector grab, initialScale;
        Size initialSize;
        int edges;
        bool takingCapture, changed;
        public bool Busy { get { return phase!=Phase.Idle; } }

        public Gestures(Window host, Func<bool> folded, Action<double,double> resize, Action save) {
            this.host=host; this.folded=folded; this.resize=resize; this.save=save;
            host.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(Down),true);
            host.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(Up),true);
            host.AddHandler(Mouse.PreviewMouseMoveEvent,new MouseEventHandler(Move),true);
            host.AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler(Lost),true);
            host.AddHandler(Mouse.QueryCursorEvent,new QueryCursorEventHandler(Query),true);
            host.AddHandler(Keyboard.PreviewKeyDownEvent,new KeyEventHandler(Key),true);
            host.Deactivated+=(s,e)=>Finish(false);
            host.Closed+=(s,e)=>Finish(false);
            host.MouseLeave+=(s,e)=>{if(Busy&&Mouse.Captured==null)Finish(false);};
        }
        // An apparently blank area may be a transparent part of a full-width button.
        // Buttons retain their normal click until the pointer actually moves.
        static Phase StartMode(DependencyObject d) {
            bool button=false;
            for(;d!=null;){
                var control=d as FrameworkElement;
                if(control!=null&&(object.Equals(control.Tag,"ScrollRail")||object.Equals(control.Tag,"ProjectGrip")))return Phase.Idle;
                if(d is ButtonBase)button=true;
                if(d is TextBoxBase||d is PasswordBox||d is ComboBox||d is ScrollBar||d is Thumb||
                   d is ContextMenu||d is MenuItem||d is Popup)return Phase.Idle;
                if(d is Window)break;
                if(d is Visual||d is System.Windows.Media.Media3D.Visual3D)d=VisualTreeHelper.GetParent(d);
                else if(d is FrameworkContentElement)d=((FrameworkContentElement)d).Parent;
                else d=LogicalTreeHelper.GetParent(d);
            }
            return button?Phase.Waiting:Phase.Moving;
        }
        static bool Excluded(DependencyObject d){return StartMode(d)==Phase.Idle;}
        static int Hit(Point q,Size size,bool isFolded) {
            if(isFolded||q.X<0||q.Y<0||q.X>size.Width||q.Y>size.Height)return 0;
            if(q.X>=size.Width-13&&q.Y>=size.Height-13)return Right|Bottom;
            return (q.X<=5?Left:q.X>=size.Width-5?Right:0) |
                   (q.Y<=5?Top:q.Y>=size.Height-5?Bottom:0);
        }
        static Cursor Shape(int mask) {
            if(mask==(Left|Top)||mask==(Right|Bottom))return Cursors.SizeNWSE;
            if(mask==(Left|Bottom)||mask==(Right|Top))return Cursors.SizeNESW;
            if((mask&(Left|Right))!=0)return Cursors.SizeWE;
            if((mask&(Top|Bottom))!=0)return Cursors.SizeNS;
            return null;
        }
        void Query(object sender, QueryCursorEventArgs e) {
            Cursor c=null;
            if(phase==Phase.Moving)c=Cursors.SizeAll;
            else if(phase==Phase.Sizing)c=Shape(edges);
            else if(!Busy&&!Excluded(e.OriginalSource as DependencyObject))
                c=Shape(Hit(e.GetPosition(host),host.RenderSize,folded()));
            if(c!=null){e.Cursor=c;e.Handled=true;}
        }
        Vector Scale(){
            var source=PresentationSource.FromVisual(host);
            if(source==null||source.CompositionTarget==null)return new Vector(1,1);
            var m=source.CompositionTarget.TransformToDevice;
            return new Vector(m.M11,m.M22);
        }
        void Down(object sender, MouseButtonEventArgs e) {
            if(Busy||e.ChangedButton!=MouseButton.Left||e.Handled)return;
            if(Begin(e.OriginalSource as DependencyObject,e.GetPosition(host))){
                e.Handled=true;
                NativeFallback();
            }
        }
        bool Begin(DependencyObject source,Point q){
            var next=StartMode(source);
            if(next==Phase.Idle)return false;
            initialSize=host.RenderSize; initialScale=Scale();
            if(initialSize.Width<=0||initialSize.Height<=0)return false;
            originPx=host.PointToScreen(new Point());
            downPx=host.PointToScreen(q); grab=(Vector)q;
            edges=Hit(q,initialSize,folded()); changed=false;
            if(edges!=0)next=Phase.Sizing;
            if(next==Phase.Waiting){phase=next;return false;}
            Take(next);
            return Busy;
        }
        bool Still(Point mouse) {
            return Math.Abs(mouse.X-downPx.X)<=Math.Max(3,SystemParameters.MinimumHorizontalDragDistance)*initialScale.X &&
                   Math.Abs(mouse.Y-downPx.Y)<=Math.Max(3,SystemParameters.MinimumVerticalDragDistance)*initialScale.Y;
        }
        void Take(Phase next) {
            takingCapture=true;
            phase=next;
            try{Mouse.Capture(host,CaptureMode.Element);}
            finally{takingCapture=false;}
            Mouse.UpdateCursor();
        }
        // During a genuine left press let Windows own the move if WPF cannot capture.
        void NativeFallback(){
            if(phase!=Phase.Moving||Mouse.Captured==host)return;
            try{
                if(Mouse.LeftButton==MouseButtonState.Pressed){
                    host.DragMove();
                    changed=true;
                }
            }catch(InvalidOperationException){}
            finally{Finish(false);}
        }
        static double Clamp(double x,double low,double high){return Math.Max(low,Math.Min(high,x));}
        static void Axis(double a,double len,double pointer,double grip,double lo,double hi,
                         double min,double max,bool near,bool far,out double at,out double size){
            min=Math.Min(min,hi-lo);max=Math.Min(max,hi-lo);
            if(near){
                double end=Clamp(a+len,lo+min,hi);
                size=Clamp(end-(pointer-grip),min,Math.Min(max,end-lo));
                at=end-size;
            }else{
                at=Clamp(a,lo,hi-min);
                size=Clamp(far?pointer+len-grip-at:len,min,Math.Min(max,hi-at));
            }
        }
        static Rect Bounds(Rect start,Point mouse,Vector grip,Rect work,int mask){
            if(mask==0)return new Rect(Clamp(mouse.X-grip.X,work.Left,work.Right-start.Width),
                Clamp(mouse.Y-grip.Y,work.Top,work.Bottom-start.Height),start.Width,start.Height);
            double x,y,w,h;
            Axis(start.Left,start.Width,mouse.X,grip.X,work.Left,work.Right,260,700,
                 (mask&Left)!=0,(mask&Right)!=0,out x,out w);
            Axis(start.Top,start.Height,mouse.Y,grip.Y,work.Top,work.Bottom,150,760,
                 (mask&Top)!=0,(mask&Bottom)!=0,out y,out h);
            return new Rect(x,y,w,h);
        }
        void Place(Point targetPx,Size desired,bool size){
            if(size&&(Math.Abs(host.Width-desired.Width)>.01||Math.Abs(host.Height-desired.Height)>.01)){
                changed=true;resize(desired.Width,desired.Height);
            }
            // WPF window positions are relative to the virtual desktop. Apply the
            // absolute screen offset to the live origin using the current DPI.
            var here=host.PointToScreen(new Point());
            var scale=Scale();
            var dx=targetPx.X-here.X;var dy=targetPx.Y-here.Y;
            if(Math.Abs(dx)>=.5){changed=true;host.Left+=dx/scale.X;}
            if(Math.Abs(dy)>=.5){changed=true;host.Top+=dy/scale.Y;}
        }
        void Move(object sender, MouseEventArgs e) {
            if(!Busy)return;
            if(e.LeftButton!=MouseButtonState.Pressed){Finish(false);return;}
            if(Track(host.PointToScreen(e.GetPosition(host)))){
                e.Handled=true;
                NativeFallback();
            }
        }
        bool Track(Point px){
            if(phase==Phase.Waiting){
                if(Still(px))return false;
                Take(Phase.Moving);
            }
            if(!Busy)return false;
            var scale=Scale();bool sizing=phase==Phase.Sizing;
            Point pivot=sizing?new Point(originPx.X+initialSize.Width*initialScale.X/2,
                                         originPx.Y+initialSize.Height*initialScale.Y/2):px;
            var area=Screen.FromPoint(new System.Drawing.Point((int)pivot.X,(int)pivot.Y)).WorkingArea;
            Rect work=new Rect(area.X/scale.X,area.Y/scale.Y,area.Width/scale.X,area.Height/scale.Y);
            var rect=Bounds(new Rect(new Point(originPx.X/scale.X,originPx.Y/scale.Y),initialSize),
                new Point(px.X/scale.X,px.Y/scale.Y),grab,work,sizing?edges:0);
            Place(new Point(rect.Left*scale.X,rect.Top*scale.Y),rect.Size,sizing);
            return true;
        }
        void Up(object sender, MouseButtonEventArgs e) {
            if(!Busy||e.ChangedButton!=MouseButton.Left)return;
            if(phase!=Phase.Waiting)e.Handled=true;
            Finish(false);
        }
        void Lost(object sender, MouseEventArgs e) {
            if(takingCapture||!Busy)return;
            if(phase==Phase.Waiting||e.OriginalSource==host)Finish(false);
        }
        void Key(object sender,KeyEventArgs e) {
            if(!Busy||e.Key!=System.Windows.Input.Key.Escape)return;
            e.Handled=true;
            if(phase==Phase.Waiting)Take(Phase.Moving);
            Finish(true);
        }
        void Finish(bool cancel) {
            if(!Busy)return;
            var old=phase; phase=Phase.Idle;
            if(old==Phase.Waiting)return;
            if(Mouse.Captured==host)Mouse.Capture(null);
            if(cancel&&changed&&host.IsVisible)Place(originPx,initialSize,old==Phase.Sizing);
            if(!cancel&&changed)save();
            Mouse.UpdateCursor();
        }
    }
}