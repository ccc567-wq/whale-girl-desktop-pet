using System;
using System.Windows;
using System.Windows.Media;
internal sealed partial class Whale {
    static Pen StrokeOf(Brush b,double size){
        var p=new Pen(b,size){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};p.Freeze();return p;
    }
    static Geometry ShapeOf(string data){var g=Geometry.Parse(data);g.Freeze();return g;}
    static Brush Wash(string a,string b,string c){
        var g=new LinearGradientBrush(B(a).Color,B(c).Color,78);
        g.GradientStops.Add(new GradientStop(B(b).Color,.48));g.Freeze();return g;
    }
    [Flags]enum StageFx{None=0,Assist=1,Rush=2,Patch=4,Slump=8}
    sealed class FiveChannelRig{
        public double Charge,Lean,Drop,Tail,Droop,Speed=1,Age,Hair,HairAngle,Stars,Peek,Shake,GuardLeft,Header;
        public bool Right,Stunned,Guard,Heart,Hide,Cookie,Nap,Push,Shield;
        public StageFx Fx;
        public bool Overlay{get{return Charge>0||Tail!=0||Droop!=0||Peek>0||Hair!=0||Stars>0||Heart||Fx!=0||Guard||Shield;}}
        public void Reset(){
            Charge=Lean=Drop=Tail=Droop=Age=Hair=HairAngle=Stars=Peek=Shake=GuardLeft=Header=0;Speed=1;
            Right=Stunned=Guard=Heart=Hide=Cookie=Nap=Push=Shield=false;Fx=0;
        }
        static readonly Brush navy=B("#1F3566"),aqua=Wash("#F7FFFF","#8EEBFA","#319CCD"),
            paper=Wash("#FFFFFF","#FFF9EB","#F3D8BD"),sun=Wash("#FFFDF4","#FFE89E","#FFAC44"),
            rose=Wash("#FFEBC9","#FF91A1","#EB547C"),deep=Wash("#97F5FF","#498EDD","#334892"),
            badge=Wash("#B3FAE3","#3AC7AB","#148678"),
            ink=Wash("#222654","#585F9C","#212950");
        static readonly Pen edge=StrokeOf(navy,1.35),white=StrokeOf(B("#F5FFFFFF"),1.45),glint=StrokeOf(B("#ADFFFFFF"),1.2),
            gold=StrokeOf(B("#AD613F"),1.2),
            cool=StrokeOf(B("#7B4382B7"),1.25);
        static readonly Geometry star=ShapeOf("M0,-8 Q1,-1 7,0 Q1,1 0,8 Q-1,1 -7,0 Q-1,-1 0,-8Z"),
            fin=ShapeOf("M-9,1 Q-16,-12 -23,-7 Q-21,-2 -17,0 Q-25,2 -21,6 Q-14,8 -9,1Z"),
            heart=ShapeOf("M0,7 C-21,-6 -4,-13 0,-5 C6,-14 18,-4 0,7Z"),
            drop=ShapeOf("M0,-7 C2,-4 8,4 0,5 C-8,4 -2,-4 0,-7Z"),
            hair=ShapeOf("M-2,4 C-18,-5 -12,-25 0,-15 C12,-25 19,-9 1,3 C13,-8 11,-20 0,-11 C-10,-20 -13,-6 -2,4Z"),
            hairShine=ShapeOf("M-10,-10 Q-10,-15 -6,-15 M5,-16 Q8,-17 10,-14"),
            flash=ShapeOf("M-32,41 Q-37,32 -31,23 M27,32 Q34,25 31,16"),
            check=ShapeOf("M-9,0 L-3,6 9,-7");
        static void At(DrawingContext d,double x,double y){d.PushTransform(AtlasTransform.Translate(x,y));}
        public static void Spark(DrawingContext d,double x,double y,double s){
            At(d,x,y);d.PushTransform(AtlasTransform.Scale(s,s));d.DrawGeometry(sun,white,star);d.Pop();d.Pop();
        }
        static void Mini(DrawingContext d,double x,double y,bool sleep,double t){
            At(d,x,y);d.DrawGeometry(deep,edge,fin);d.DrawEllipse(deep,edge,new Point(0,0),14,10);
            d.DrawEllipse(paper,null,new Point(1,4),10,5);
            d.DrawEllipse(Brushes.White,null,new Point(-5,-6),3,1.2);
            if(sleep||t%3<.13)d.DrawLine(edge,new Point(3,-2),new Point(7,-2));
            else d.DrawEllipse(navy,null,new Point(5,-2),1.8,2.2);
            d.DrawEllipse(rose,null,new Point(9,1),2,1.1);d.Pop();
        }
        public static void RiceMessenger(DrawingContext d,double t){Mini(d,0,0,false,t);}
        public void Strand(DrawingContext d,int frame){
            if(Math.Abs(Hair)<.15)return;
            double k=Math.Min(1,Math.Abs(Hair)/8);
            At(d,frame==15?88:81,frame==15?37:20);
            d.PushTransform(AtlasTransform.Rotate(Math.Max(-36,Math.Min(36,HairAngle*.45))));
            d.PushOpacity(k);d.PushTransform(AtlasTransform.Scale(.96,Math.Min(1.19,.59+Math.Abs(Hair)*.032)));
            d.DrawGeometry(ink,null,hair);d.DrawGeometry(null,glint,hairShine);
            d.DrawEllipse(Brushes.White,null,new Point(10,-11),1.05,1.05);
            d.Pop();Spark(d,-19,-9, .53);Spark(d,17,-11,.43);Spark(d,21,-5,.28);
            d.Pop();d.Pop();d.Pop();
        }
        public static void BallFlash(DrawingContext d,double x,double y,double strength){
            At(d,x,y);d.PushOpacity(strength);d.DrawGeometry(null,white,flash);
            Spark(d,-29,34,.85);Spark(d,23,40,.57);Spark(d,34,30,.36);d.Pop();d.Pop();
        }
        static readonly Pen halo=StrokeOf(aqua,2.1);
        static readonly Geometry arrows=ShapeOf("M56,142 H71 M62,136 L56,142 L62,148 M121,142 H136 M130,136 L136,142 L130,148");
        void DrawCharge(DrawingContext d){
            var center=new Point(96,142);
            d.DrawEllipse(null,cool,center,20,20);
            if(Charge>=1){
                d.DrawEllipse(null,halo,center,20,20);
                d.DrawGeometry(null,edge,arrows);d.DrawGeometry(null,white,arrows);
                Mini(d,96,142,false,0);
            }else{
                double a=Charge*2*Math.PI;
                var path=new StreamGeometry();
                using(var line=path.Open()){
                    line.BeginFigure(new Point(96,122),false,false);
                    line.ArcTo(new Point(96+20*Math.Sin(a),142-20*Math.Cos(a)),new Size(20,20),0,Charge>.5,SweepDirection.Clockwise,true,false);
                }
                d.DrawGeometry(null,halo,path);
            }
        }
        public void Paint(DrawingContext d,Pose pose,double ms){
            if(Charge>0)DrawCharge(d);
            double t=Age*.001,q=Math.Sin(t*9);
            if(Peek>0&&pose!=Pose.Fish&&!Shield&&!Guard){
                double x=Hide?133:96,y=Hide?75:153-18*Peek;
                d.PushOpacity(Math.Min(1,Peek*2));Mini(d,x,y+2*q,Nap,t);
                if(Hide)d.DrawRoundedRectangle(badge,edge,new Rect(117,76,36,17),4,4);
                if(Cookie){
                    d.DrawEllipse(sun,gold,new Point(x+14,y+2),6,6);
                    for(int i=0;i<3;i++){
                        d.DrawEllipse(navy,null,new Point(x+12+3*i,y+1+2*(i%2)),.85,.85);
                        d.DrawEllipse(sun,null,new Point(x+12+i*3,y+9+(t*35+7*i)%24),1.6,1.6);
                    }
                }
                if(Push)d.DrawEllipse(paper,edge,new Point(x,y-6),11,6);
                d.Pop();
            }
            if(Stars>0)for(int i=0;i<3;i++){
                double a=t*6+i*2.094395;Spark(d,96+48*Math.Cos(a),22+11*Math.Sin(a),1);
            }
            if(Guard&&pose==Pose.Pat){
                At(d,146,40+q*2);d.PushTransform(AtlasTransform.Rotate(17));
                d.DrawRoundedRectangle(sun,white,new Rect(-2,-10,4,12),2,2);
                d.DrawEllipse(sun,white,new Point(0,7),2.2,2.2);d.Pop();d.Pop();
                At(d,48,57+q*2);d.DrawGeometry(aqua,white,drop);d.Pop();
            }
            if(Shield&&pose==Pose.Grumpy){
                Spark(d,76,144+q,.7);Spark(d,115,132-q,.62);Spark(d,122,143,.34);
            }
            if(Heart){At(d,140,160-4*q);d.DrawGeometry(rose,white,heart);d.Pop();}
            if((Fx&StageFx.Assist)!=0)Mini(d,39,131+6*q,false,t);
            if((Fx&StageFx.Rush)!=0)for(int i=0;i<5;i++){
                double y=154-(t*111+24*i)%122;
                d.DrawLine(white,new Point(11,y),new Point(34,y-13));
                At(d,163+q*7,y);d.PushTransform(AtlasTransform.Rotate(y*3));
                if(i%2==1)d.DrawGeometry(aqua,white,drop);else{
                    d.DrawRoundedRectangle(paper,cool,new Rect(-6,-8,12,16),2,2);
                    for(int j=-1;j<=1;j++)d.DrawLine(cool,new Point(-3,j*3),new Point(3,j*3));
                }
                d.Pop();d.Pop();
            }
            if((Fx&StageFx.Patch)!=0){
                At(d,134,137+6*q);d.PushTransform(AtlasTransform.Rotate(-26));d.DrawRoundedRectangle(paper,edge,new Rect(-25,-9,50,18),8,8);
                d.DrawRoundedRectangle(rose,null,new Rect(-7,-7,14,14),3,3);d.DrawLine(white,new Point(0,-4),new Point(0,4));
                d.DrawLine(white,new Point(-4,0),new Point(4,0));
                for(int j=-1;j<=1;j+=2)for(int k=-1;k<=1;k++)d.DrawEllipse(sun,gold,new Point(j*15,k*4),.65,.65);
                d.Pop();d.Pop();
            }
            if((Fx&StageFx.Slump)!=0){
                At(d,132,187-70*SceneEase(ms/1800));d.DrawLine(edge,new Point(0,0),new Point(0,32));
                d.DrawRoundedRectangle(badge,edge,new Rect(-18,-16,36,32),8,8);
                d.DrawGeometry(null,white,check);d.Pop();
            }
        }
        static double SceneEase(double x){x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);}
    }
}