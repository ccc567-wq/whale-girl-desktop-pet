using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;

internal sealed partial class Whale {
    sealed partial class Scene {
        static Geometry PathOf(string data){var g=Geometry.Parse(data);g.Freeze();return g;}
        static Brush Fade(string top,string bottom){
            var b=new LinearGradientBrush(B(top).Color,B(bottom).Color,90);b.Freeze();return b;
        }
        static readonly Pen outline=new Pen(B("#172958"),1.45){LineJoin=PenLineJoin.Round};
        readonly BitmapSource[] homeCels=new BitmapSource[2];
        readonly BitmapSource[] hands=new BitmapSource[24];
        readonly BitmapSource[] punches=new BitmapSource[4];
        public Rect HangingBounds;

        // A: a single curved silhouette. Local (0,0) is the outer edge, x=44 tucks under the hem.
        static readonly Geometry calf=PathOf("M 0,-10 C 0,-13 1,-13 3,-11 Q 5,-10 7,-12 Q 12,-15 16,-11 Q 14,-19 19,-22 Q 22,-23 21,-26 C 23,-31 35,-15 27,-5 C 35,-1 44,-8 51,-16 L 70,-4 C 54,14 30,19 21,2 C 9,5 0,-1 0,-10 Z");
        static readonly Geometry tipShade=PathOf("M 16,-11 Q 18,-10 19,-7 Q 18,-9 15,-11 Z M 27,-5 Q 24,-2 24,0 Q 24,-4 29,-10 Z M 21,2 Q 17,-3 13,-4 Q 18,-3 21,2");
        static readonly Geometry pearl=PathOf("M 24,4 C 34,13 48,7 59,0 Q 40,20 24,4");
        static readonly Geometry rimLight=PathOf("M 3,-10 Q 11,-15 15,-12 Q 10,-13 4,-8 Z M 16,-15 Q 17,-20 21,-21 Q 17,-18 16,-15 M 28,-4 Q 35,0 44,-6 Q 34,2 28,-4");
        static readonly Geometry lobeMask=PathOf("M-4,-32 H32 V-7 Q31,4 40,14 H-4Z");
        static readonly Brush deep=Fade("#456CC5","#1D2859");
        static readonly Pen edgeA=new Pen(B("#141C46"),1.35){LineJoin=PenLineJoin.Round};
        static readonly Brush gleam=new RadialGradientBrush(B("#AD9FD8FF").Color,B("#003E6CD7").Color);
        static readonly Brush shadeA=B("#AA16234D"),lightA=B("#A4C8FF"),bellyA=Fade("#709AD6","#DADFF7");
        static Rect Calf(DrawingContext d,double x,double y,double size,double roll,bool right,bool front=false){
            var rot=AtlasTransform.Rotate(roll,43,0);
            Rect box=rot.TransformBounds(calf.GetRenderBounds(edgeA));
            var scale=AtlasTransform.Scale(right?-size:size,size);
            box=scale.TransformBounds(box);box.Offset(x,y);
            if(box.Left<4){x+=4-box.Left;box.X=4;}
            if(size<2 && box.Right>188){x-=box.Right-188;box.X=188-box.Width;}
            d.PushTransform(AtlasTransform.Translate(x,y));d.PushTransform(scale);d.PushTransform(rot);
            if(front)d.PushClip(lobeMask);
            d.DrawGeometry(deep,edgeA,calf);
            d.PushClip(calf);
            d.DrawEllipse(gleam,null,new Point(6,-8),14,10);
            d.DrawEllipse(gleam,null,new Point(21,-21),9,14);
            d.DrawEllipse(gleam,null,new Point(35,2),15,6);
            d.DrawGeometry(bellyA,null,pearl);
            d.DrawGeometry(shadeA,null,tipShade);
            d.DrawGeometry(lightA,null,rimLight);
            d.DrawEllipse(Brushes.White,null,new Point(6.4,-7.3),1.85,1.45);
            d.DrawEllipse(Brushes.White,null,new Point(20,-19),1.5,2);
            d.DrawEllipse(lightA,null,new Point(10,-6),.85,.74);
            d.Pop();if(front)d.Pop();
            d.Pop();d.Pop();d.Pop();
            return box;
        }
        public static void Tail(DrawingContext d,double phase,bool right,double offset,bool front=false){
            Calf(d,right?180:12,156+offset,1.08,phase*5,right,front);
        }
        void ReactionTail(DrawingContext d,int frame,double dx,double dy,double degrees,double height,bool front=false){
            double wave=pose==Pose.Chat?finBeat:Math.Sin(age*.0048);
            if(rig.Tail!=0)wave=rig.Tail;
            if(pose==Pose.Lift||pose==Pose.Land&&age<140){
                // Anchor both the height and the lateral swing to the rotating skirt.
                double rad=degrees*Math.PI/180, k=height/208;
                double hem=85+(frame==5?27:frame==6?41:34)*k;
                double x=96-hem*Math.Sin(rad)-87*k*Math.Cos(rad);
                double y=19+dy+hem*Math.Cos(rad)-47*k*Math.Sin(rad);
                double fold=Ease((14-x)/26);
                HangingBounds=Calf(d,Math.Max(7,x),y+12*fold,k*(1-.22*fold),
                    degrees*.52+wave*4+Math.Max(-4,Math.Min(4,tailLag*.09))-fold*19,false,front);
                return;
            }
            bool right=rig.Right||pose==Pose.Sleep||pose==Pose.Duck||pose==Pose.Catch&&side<0;
            double y0=156, x0=11,scale=1.04;
            if(pose==Pose.Sleep){x0=9;y0=126;scale=.94;}
            else if(pose==Pose.Duck||frame==15){x0=6;y0=143;scale=.91;}
            else if(pose==Pose.Catch){x0=17;y0=146;}
            else if(pose==Pose.Land&&frame==8){y0=163;x0=6;scale=.88;}
            else if(pose==Pose.Hop||frame==25)y0=frame==25?121:frame==24?144:156;
            else if(pose==Pose.Wake)y0=147;
            else if(pose==Pose.Poke){x0=10;y0=154;}
            else if(pose==Pose.Pat&&frame==10)x0=7;
            double lean=degrees*Math.PI/180;
            Calf(d,(right?192-x0:x0)+dx-(pose==Pose.Pat?-13:48)*Math.Sin(lean),
                y0+rig.Droop+dy+(right?47:-47)*Math.Sin(lean),scale,wave*4+(right?-1:1)*degrees*.42,right,front);
        }
        // Clip the original painted tails at draw time. The source cels stay intact.
        static readonly Geometry seatCrop=PathOf("M0,0 H313 V292 H0 V247 L54,247 L70,233 L63,232 L58,224 L50,220 L45,214 L41,209 L40,198 L48,191 L60,168 L59,151 L0,151 Z");
        static readonly Geometry boxerCrop=PathOf("M0,0 H302 V308 H0 V264 L118,264 L119,245 Q99,239 92,222 L91,216 L76,212 L66,207 L64,196 L69,190 L62,179 H0 Z");
        static readonly Geometry fishCrop=PathOf("M0,0 H938 V735 C1042,797 968,1007 780,1112 L900,1254 H0 Z");
        void Fish(DrawingContext d,Rect dst){
            d.PushTransform(AtlasTransform.Translate(dst.X,dst.Y));
            d.PushTransform(AtlasTransform.Scale(dst.Width/1254,dst.Height/1254));
            Calf(d,1230,751,9.2,12,true);
            d.PushClip(fishCrop);d.DrawImage(frames[16],new Rect(0,0,1254,1254));
            d.Pop();d.DrawGeometry(null,asset10,asset11);d.Pop();d.Pop();
        }

        static readonly Geometry personMask=PathOf("M0,0 H313 V155 L224,179 L196,232 L127,248 L129,292 H0 Z");
        static readonly Geometry lid=PathOf("M129,253 L197,247 L222,187 Q223,181 245,179 L306,164 L312,186 L285,261 L202,281 L129,272Z");
        static readonly Geometry bed=PathOf("M127,244 L205,220 L205,259 L129,263 Z");
        static readonly Geometry sleevePatch=PathOf("M113,206 C119,196 136,206 146,204 L169,202 Q209,194 213,222 L204,244 L130,255 Z");
        static readonly Pen dash=new Pen(B("#FFF8C8"),3.3){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        static void KeyHit(DrawingContext d,double x,double y,double p){
            if(p>=3)return;
            d.PushOpacity((3-p)/3);
            double s=3*p;
            d.DrawLine(dash,new Point(x-22-s,y-14-s),new Point(x-30-s,y-20-s));
            d.DrawLine(dash,new Point(x-25-s,y-4),new Point(x-35-s,y-6));
            d.Pop();
        }
        static void TypeFrame(DrawingContext d,BitmapSource seat,int j){
            double a=Raise(j),b=Raise(j+6);
            double rhythm=j*Math.PI/12;
            double beat=(j+12)%6;
            double nod=4*Math.Cos(beat*Math.PI/3-.42);
            // Pivot at the seat. Repaint the screen and keys in desk coordinates.
            d.PushTransform(AtlasTransform.Rotate(nod*.58+1.35*(a-b),111,246));
            d.PushTransform(AtlasTransform.Translate(1.7*(b-a),nod*.72));
            d.PushClip(personMask);d.PushClip(seatCrop);
            d.DrawImage(seat,new Rect(0,0,313,292));
            d.Pop();d.DrawGeometry(coat,null,sleevePatch);
            d.Pop();d.Pop();d.Pop();
            d.DrawGeometry(coat,null,asset12);
            d.DrawGeometry(asset13,outline,bed);
            for(int n=0;n<8;n++){
                double x=134+n*8.6,y=248-n*2.4;
                for(int r=0;r<2;r++)d.DrawLine(asset14,new Point(x+r*8,y+6*r),new Point(x+6+r*8,y+1+6*r));
            }
            Hand(d,true,b*(j<12?43:46),18*b+2*Math.Sin(rhythm));
            Hand(d,false,a*(j<12?55:48),-29*a+4*Math.Cos(rhythm));
            d.PushClip(lid);d.DrawImage(seat,new Rect(0,0,313,292));d.Pop();
            KeyHit(d,152,233,j%12);KeyHit(d,192,225,(j+6)%12);
        }
        static readonly Geometry paw=PathOf("M-18,3 C-20,-8 -10,-16 1,-15 C10,-15 20,-9 21,0 Q23,8 17,9 Q15,15 8,12 Q2,17 -4,13 Q-16,16 -18,3Z");
        static readonly Geometry fingers=PathOf("M-4,13 Q-3,7 -6,4 M8,12 Q9,6 4,2 M17,9 Q18,4 13,0");
        static readonly Brush glove=Fade("#FFFEFF","#DDDBF3"),coat=Fade("#484876","#242042");
        static readonly Pen cuffPen=new Pen(B("#E9B95C"),2.5),crease=new Pen(B("#9991BC"),1.25);
        static void Hand(DrawingContext d,bool far,double lift,double shift){
            double x=(far?194:157)+shift,y=(far?222:231)-lift;
            var root=far?new Point(186,198):new Point(118,205);
            var wrist=new Point(x-(far?5:12),y-5+lift*.27);
            d.DrawLine(asset15,root,wrist);
            d.DrawLine(asset16,root,wrist);
            d.PushTransform(AtlasTransform.Translate(x,y));
            d.PushTransform(AtlasTransform.Rotate(far?8-lift*.32:13+lift*.39));
            d.DrawEllipse(glove,cuffPen,new Point(-11,-4),15,14);
            d.DrawGeometry(glove,outline,paw);
            d.DrawGeometry(null,crease,fingers);
            d.Pop();d.Pop();
        }
        // Two strokes per hand. Contact, recoil and return have different durations.
        static double Raise(double step){
            double p=(step+12)%12;
            if(p<2)return 0;
            if(p<8)return Ease((p-2)/6);
            if(p<9)return 1;
            return Ease((12-p)/3);
        }
        static BitmapSource RenderCel(int w,int h,Action<DrawingContext> paint){
            var v=new DrawingVisual();using(var d=v.RenderOpen())paint(d);
            var pic=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);pic.Render(v);pic.Freeze();return pic;
        }
        BitmapSource seat;
        void PrepareHands(){
            if(seat!=null)return;
            var atlas=TakeSheet("flurry.png");
            var keyboard=new CroppedBitmap(atlas,new Int32Rect(0,0,313,292));keyboard.Freeze();
            for(int i=0;i<4;i++){
                punches[i]=new CroppedBitmap(atlas,new Int32Rect(314*i+4,622,302,308));
                punches[i].Freeze();
            }
            seat=keyboard;
        }
        BitmapSource TypingCel(int j){
            var cached=hands[j];
            if(cached!=null)return cached;
            PrepareHands();
            // The drawing is baked immediately. Keep its private transforms out of the
            // pool that the live scene is reusing for the current frame.
            int previous=AtlasTransform.Suspend();
            try{return hands[j]=RenderCel(313,292,delegate(DrawingContext d){TypeFrame(d,seat,j);});}
            finally{AtlasTransform.Resume(previous);}
        }
        BitmapSource BakeStill(int j){
            // Keep transforms independent from the reusable live scene.
            int previous=AtlasTransform.Suspend();
            try{
                return RenderCel(192,208,delegate(DrawingContext d){
                    double t=j==0?0:.3;
                    Tail(d,t,false,0);
                    d.DrawImage(frames[21+j],new Rect(0,0,192,208));
                    Tail(d,t,false,0,true);
                });
            }finally{AtlasTransform.Resume(previous);}
        }
        public int Stroke {get{return (int)(age*rig.Speed/40)%24;}}
        static readonly Geometry speedStar=PathOf("M-3,-4 L-2,-14 L2,-6 L10,-10 L7,-2 L15,1 L6,4 L7,11 L0,6 L-8,12 L-5,3 L-13,-1Z");
        static readonly Geometry sleeveArea=PathOf("M91,135 Q154,112 224,130 L222,188 L88,188 Z");
        void Flurry(DrawingContext d){
            PrepareHands();
            double ms=Math.Max(0,age-260);
            int n=(int)(ms/302);
            double p=(ms%302)/302;
            bool rest=age<260||n>=8;
            double hit=rest?0:Ease(p/.38)*Ease((1-p)/.46);
            int dir=n%2==0?1:-1;
            int index=rest?0:p<.14?0:p<.31?1:p<.55?2:p<.79?3:0;
            d.PushTransform(AtlasTransform.Translate(96+dir*hit*3,105-2*hit));
            d.PushTransform(AtlasTransform.Scale(.617+hit*.019,.617+hit*.019));
            d.PushTransform(AtlasTransform.Translate(-160,-154));
            d.PushClip(boxerCrop);d.DrawImage(punches[dir>0?index:0],new Rect(0,0,302,308));d.Pop();
            if(dir<0&&index>0){
                d.PushTransform(AtlasTransform.Scale(-1,1,160,150));
                d.PushClip(sleeveArea);
                d.DrawImage(punches[index],new Rect(0,0,302,308));
                d.Pop();d.Pop();
            }
            d.Pop();d.Pop();d.Pop();
            if(rest)return;
            if(p>.27&&p<.8){
                double t=(p-.27)/.53;
                d.PushOpacity(1-t*t);
                d.PushTransform(AtlasTransform.Translate(96+dir*(47+9*t),105-10*t));
                d.PushTransform(AtlasTransform.Scale(.54+t*.38,.54+t*.38));
                d.DrawGeometry(asset17,asset18,speedStar);
                d.Pop();d.Pop();d.Pop();
            }
        }
    }

}
