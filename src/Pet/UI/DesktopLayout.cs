using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed partial class Whale {
    // Pure placement in WPF device-independent pixels. Negative screen origins are valid.
    // Dragging uses only the fast path. Transient windows compare the free space around
    // the actual visible rectangles for the pet, rail, speech and board.
    struct DesktopLayout {
        public Rect Work,Pet,Rail,Bubble,Board;
        public static double Bound(double v,double min,double max){return Math.Max(min,Math.Min(v,max));}
        static double Overlap(Rect a,Rect b,double gap){
            if(b.IsEmpty||b.Width<=0||b.Height<=0)return 0;
            double w=Math.Min(a.Right,b.Right+gap)-Math.Max(a.Left,b.Left-gap);
            double h=Math.Min(a.Bottom,b.Bottom+gap)-Math.Max(a.Top,b.Top-gap);
            return w>0&&h>0?w*h:0;
        }
        static int Edges(double[] xs,double[] ys,int count,Rect obstacle,double w,double h,double gap){
            if(obstacle.IsEmpty||obstacle.Width<=0||obstacle.Height<=0)return count;
            xs[count]=obstacle.Right+gap;ys[count++]=obstacle.Bottom+gap;
            xs[count]=obstacle.Left-w-gap;ys[count++]=obstacle.Top-h-gap;
            return count;
        }
        public bool Free(Rect box){
            return Overlap(box,Pet,2)==0&&Overlap(box,Rail,2)==0&&
                Overlap(box,Bubble,2)==0&&Overlap(box,Board,2)==0;
        }
        // First keep all text at its native size. When there is no such space,
        // try a slightly narrower sheet, then shorten the scrolling viewport.
        public Rect Popup(double width,double height){
            int side;
            Rect original=Floating(width,height,false,0,out side);
            if(Free(original)&&Work.Contains(original))return original;
            double min=Math.Min(132,height);
            for(double room=height;;room=Math.Max(min,room-32)){
                foreach(double scale in new[]{1d,.94,.90,.86}){
                    double w=Math.Ceiling(width*scale),h=Math.Ceiling(room*scale);
                    if(w>Work.Width-10||h>Work.Height-10)continue;
                    var r=Floating(w,h,false,0,out side);
                    if(Free(r))return r;
                }
                if(room<=min)break;
            }
            // Even if no clear slot exists (for instance with a large board),
            // never put the header or the last scrollable action off-screen.
            double fallbackScale=Math.Min(1,Math.Max(.1,Math.Min((Work.Width-12)/width,(Work.Height-12)/min)));
            double fullWidth=Math.Floor(width*fallbackScale);
            double limited=Math.Min(Work.Height-12,Math.Ceiling(height*fallbackScale));
            var fallback=Floating(fullWidth,Math.Max(1,limited),false,0,out side);
            var clean=this;clean.Board=Rect.Empty;
            if(!Board.IsEmpty&&Board.Width>0&&Board.Height>0)return clean.Popup(width,height);
            if(!clean.Bubble.IsEmpty&&clean.Bubble.Width>0&&clean.Bubble.Height>0){
                clean.Bubble=Rect.Empty;
                return clean.Popup(width,height);
            }
            return fallback;
        }
        // A speech body also needs space for its 13 DIP tail. Prefer staying on
        // the side of the pet, then minimize distance from the mouth or the rail.
        public Rect Floating(double w,double h,bool voice,double mouth,out int side){
            double edge=voice?9:5;
            double cx=voice?Pet.X+Pet.Width/2:Rail.X+Rail.Width/2;
            double idealY=voice?mouth-.63*h:Rail.Top-h-8;
            double[] xs=new double[12],ys=new double[12];
            xs[0]=cx-w*.5;ys[0]=idealY;
            xs[1]=Work.Left+edge;ys[1]=Work.Top+edge;
            xs[2]=Work.Right-w-edge;ys[2]=Work.Bottom-h-edge;
            xs[3]=Pet.Left+(Pet.Width-w)*.5;ys[3]=Rail.Bottom-h;
            int n=Edges(xs,ys,4,Pet,w,h,voice?22:10);
            n=Edges(xs,ys,n,Rail,w,h,voice?21:8);
            n=Edges(xs,ys,n,Bubble,w,h,8);
            n=Edges(xs,ys,n,Board,w,h,voice?21:8);
            double best=double.MaxValue;
            Rect choice=Rect.Empty;
            for(int i=0;i<n;i++){
                double x=Bound(xs[i],Work.Left+edge,Work.Right-w-edge);
                for(int j=0;j<n;j++){
                    double y=Bound(ys[j],Work.Top+edge,Work.Bottom-h-edge);
                    Rect body=new Rect(x,y,w,h);
                    var zone=body;
                    if(voice){
                        if(x+w*.5>=cx)zone.X-=14;
                        zone.Width+=14;
                    }
                    double score=Overlap(zone,Pet,4)*2000+Overlap(zone,Rail,4)*2200+
                        Overlap(zone,Bubble,4)*680+Overlap(zone,Board,4)*250;
                    if(voice){
                        if(x<Pet.Right+20&&x+w>Pet.Left-20)score+=60000;
                        score+=Math.Abs(x+w*.5-cx)+1.45*Math.Abs(y-idealY);
                    }else{
                        double dy=Math.Min(Math.Abs(y-idealY),Math.Abs(y-Rail.Bottom-8)+3);
                        score+=Math.Abs(x+w*.5-cx)+dy*.87;
                    }
                    if(score<best){best=score;choice=body;}
                }
            }
            side=choice.Left+w*.5>=cx?1:-1;
            return choice;
        }
    }
    DesktopLayout MapDesktop(bool includeCaption){
        var m=new DesktopLayout{Work=areaCache,Pet=new Rect(petX,petY,petWidth,petWidth*NativeHeight+(localMode?0:WhiteBase)),
            Rail=new Rect(bar.Left,bar.Top,bar.Width,bar.Height)};
        if(includeCaption&&speech!=null&&speech.IsVisible)m.Bubble=bodyBounds;
        if(board!=null&&board.Host!=null&&board.Host.IsVisible&&board.Host.WindowState==WindowState.Normal){
            var w=board.Host;
            m.Board=new Rect(w.Left,w.Top,w.Width,w.Height);
        }
        return m;
    }
    DesktopLayout SpeechLayout(){
        var area=MapDesktop(false);
        Window open=HubOpen?hub:tray.IsVisible?tray:null;
        if(open!=null&&open.ActualHeight>0){
            area.Bubble=new Rect(open.Left,open.Top,open.ActualWidth,open.ActualHeight);
            if(open==hub&&hubFrame!=null&&hubFrame.IsArrangeValid){
                var visible=hubFrame.TransformToAncestor(hub).TransformBounds(new Rect(hubFrame.RenderSize));
                visible.Offset(hub.Left,hub.Top);
                area.Bubble=visible;
            }
        }
        return area;
    }
    void FitPopup(Window popup,Border frame,ScrollViewer scroller,double width,double height,double chrome){
        var map=MapDesktop(true);
        var bounds=map.Popup(width,height);
        double scale=bounds.Width/width;
        if(Math.Abs(popup.Width-bounds.Width)>.01)popup.Width=bounds.Width;
        var t=frame.LayoutTransform as ScaleTransform;
        if(t==null||Math.Abs(t.ScaleX-scale)>.001)frame.LayoutTransform=new ScaleTransform(scale,scale);
        frame.Width=width;
        scroller.MaxHeight=Math.Max(44,Math.Floor(bounds.Height/scale-chrome));
        if(popup==hub){
            // A layered window reallocates its backing surface on every resize.
            // Keep the same surface only when the unused rows are completely
            // clear of the pet, toolbar, speech bubble, board and screen edges.
            double full=Math.Ceiling(538*scale);
            var align=VerticalAlignment.Top;
            if(full>bounds.Height){
                var up=new Rect(bounds.Left,bounds.Bottom-full,bounds.Width,full);
                var down=new Rect(bounds.Left,bounds.Top,bounds.Width,full);
                if(map.Work.Contains(up)&&map.Free(up)){bounds=up;align=VerticalAlignment.Bottom;}
                else if(map.Work.Contains(down)&&map.Free(down))bounds=down;
            }
            frame.VerticalAlignment=align;
            if(double.IsNaN(popup.Height)||Math.Abs(popup.Height-bounds.Height)>.01)popup.Height=bounds.Height;
        }
        MoveTo(popup,bounds.Left,bounds.Top);
    }
}
