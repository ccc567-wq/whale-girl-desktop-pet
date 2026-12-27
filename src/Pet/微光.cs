using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Net;
using System.Runtime.InteropServices;
using Shape=System.Windows.Shapes;

internal sealed partial class Whale {

    Window lights;
    bool shimmer=true;
    Canvas water;
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int ReadStyle(IntPtr h,int i);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetStyle(IntPtr h,int i,int value);
    void Drift(DependencyObject target,DependencyProperty property,double from,double to,double seconds,double delay,bool reverse){
        var a=new DoubleAnimation(from,to,TimeSpan.FromSeconds(seconds)){
            AutoReverse=reverse,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromSeconds(delay),
            EasingFunction=reverse?new SineEase{EasingMode=EasingMode.EaseInOut}:null};
        // At peak speed the 15 DIP drift moves < 0.7 DIP per step.
        // Only this decorative loop is capped. Input and poses keep their own clocks.
        Timeline.SetDesiredFrameRate(a,16);
        if(target is UIElement)((UIElement)target).BeginAnimation(property,a);
        else ((TranslateTransform)target).BeginAnimation(property,a);
    }
    bool drifting;
    void SetDrift(bool enable){
        if(drifting==enable)return;
        for(int i=0;i<3;i++){
            var drop=(Canvas)water.Children[i];
            var move=(TranslateTransform)drop.RenderTransform;
            if(!enable){
                move.BeginAnimation(TranslateTransform.YProperty,null);
                move.BeginAnimation(TranslateTransform.XProperty,null);
                drop.BeginAnimation(UIElement.OpacityProperty,null);
            }else{
                Drift(move,TranslateTransform.YProperty,0,i==1?-5:-15,2.2+i*.32,0,true);
                Drift(move,TranslateTransform.XProperty,0,i==0?3:-3,1.8+i*.44,0,true);
                Drift(drop,UIElement.OpacityProperty,.1,i==1?.86:.69,1.45+i*.38,.62*i,true);
            }
        }
        drifting=enable;
    }
    void BuildLights(){
        water=new Canvas{Width=192,Height=208,IsHitTestVisible=false};
        for(int i=0;i<3;i++){
            var color=i==1?"#FFEAB2":"#91E3FF";
            double size=i==0?9:i==1?11:6;
            var drop=new Canvas{Width=24,Height=24,Opacity=.12};
            Put(water,drop,new[]{13d,147,157}[i],new[]{100d,46,124}[i]);
            var glow=new RadialGradientBrush(B(i==1?"#88FFDF98":"#7776DFFF").Color,B("#006BBFFF").Color);
            glow.Freeze();
            Put(drop,new Shape.Ellipse{Width=24,Height=24,Fill=glow},0,0);
            if(i==1)Put(drop,new Shape.Path{Data=Geometry.Parse("M6,0 Q6.5,5.5 11,6 Q6.5,6.5 6,12 Q5.5,6.5 1,6 Q5.5,5.5 6,0 Z"),Fill=B(color)},6,6);
            else{
                Put(drop,new Shape.Ellipse{Width=size,Height=size,Fill=B("#367DD9FF"),Stroke=B(color),StrokeThickness=1.25},12-size/2,12-size/2);
                Put(drop,new Shape.Ellipse{Width=2.1,Height=2.1,Fill=Brushes.White},11-size/5,11-size/5);
            }
            drop.RenderTransform=new TranslateTransform();
        }
        water.Children.Add(foam);surfTimer.Tick+=delegate{SurfFrame(playtime.Elapsed.TotalMilliseconds);};
        lights=new Window{Width=petWidth,Height=petWidth*208/192,Title="鲸鱼娘微光",ShowActivated=false,ShowInTaskbar=false,Topmost=top,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,
            IsHitTestVisible=false,Focusable=false,Content=new Viewbox{Child=water,Stretch=Stretch.Fill}};
        lights.SourceInitialized+=delegate{
            var h=new WindowInteropHelper(lights).Handle;
            SetStyle(h,-20,ReadStyle(h,-20)|0x080000A0);
        };
        lights.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!closed&&!ending){e.Cancel=true;lights.Hide();}};
    }
    void LightState(){
        bool visible=active&&!closed&&!Silent&&!Muted&&shimmer&&SystemParameters.ClientAreaAnimation;
        SetDrift(visible&&!dragging);
        if(!visible){
            if(lights.IsVisible)lights.Hide();return;
        }
        for(int i=0;i<3;i++)water.Children[i].Visibility=dragging?Visibility.Hidden:Visibility.Visible;
        lights.Width=petWidth;lights.Height=petWidth*208/192;
        MoveTo(lights,petX,petY);
        if(!lights.IsVisible)lights.Show();
    }
}
