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
    // Transform slots are exclusive to a single live Scene. Asset baking owns its transforms.
    static class AtlasTransform{
        static readonly MatrixTransform[] transforms=new MatrixTransform[96];
        static int cursor=-1;
        public static void Begin(){cursor=0;}
        public static void End(){cursor=-1;}
        public static int Suspend(){int before=cursor;cursor=-1;return before;}
        public static void Resume(int before){cursor=before;}
        static MatrixTransform Next(Matrix m){
            if(cursor<0||cursor>=transforms.Length){var fixedTransform=new MatrixTransform(m);fixedTransform.Freeze();return fixedTransform;}
            int index=cursor++;
            var t=transforms[index];
            if(t==null)return transforms[index]=new MatrixTransform(m);
            if(t.Matrix!=m)t.Matrix=m;
            return t;
        }
        public static MatrixTransform Translate(double x,double y){Matrix m=Matrix.Identity;m.Translate(x,y);return Next(m);}
        public static MatrixTransform Rotate(double a,double x=0,double y=0){Matrix m=Matrix.Identity;m.RotateAt(a,x,y);return Next(m);}
        public static MatrixTransform Scale(double a,double b,double x=0,double y=0){Matrix m=Matrix.Identity;m.ScaleAt(a,b,x,y);return Next(m);}
    }
    sealed partial class Scene{
        public readonly FiveChannelRig rig=new FiveChannelRig();
        static readonly int[] liftFrames={4,5,7,6};
        static readonly Brush asset0=B("#66FFFFFF");
        static readonly Brush asset1=B("#6EFFFFFF");
        static readonly Pen asset2=new Pen(Brushes.White,1);
        static readonly Brush asset3=B("#FFB44F");
        static readonly Pen asset4=new Pen(Brushes.White,1.6);
        static readonly Geometry asset5=Geometry.Parse("M0,-11 Q2,-2 10,0 Q2,2 0,11 Q-2,2 -10,0 Q-2,-2 0,-11Z");
        static readonly Brush asset6=B("#FF7299");
        static readonly Pen asset7=new Pen(Brushes.White,1.5);
        static readonly Brush asset8=B("#E96558");
        static readonly Pen asset9=new Pen(B("#C6BFD4"),1.5);
        static readonly Pen asset10=new Pen(B("#0F2265"),7);
        static readonly Geometry asset11=PathOf("M938,735 C1042,797 968,1007 780,1112");
        static readonly Geometry asset12=PathOf("M118,223 L178,216 L211,216 L201,243 L132,251 Z");
        static readonly Brush asset13=B("#78788D");
        static readonly Pen asset14=new Pen(B("#34354A"),3.8);
        static readonly Pen asset15=new Pen(B("#262343"),31){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        static readonly Pen asset16=new Pen(Fade("#484876","#242042"),27){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        static readonly Brush asset17=B("#FFB942");
        static readonly Pen asset18=new Pen(Brushes.White,2);
        static readonly Geometry[] mouths=new Geometry[153],pages=new Geometry[41];
        static Scene(){FreezeFields(null,typeof(Scene));}
        // These finite, frozen shapes are only needed while speaking or reading.
        static Geometry Mouth(int i){
            if(mouths[i]!=null)return mouths[i];
            double a=(i/9)/16d,r=i%9/8d,w=1.18+a*(2.18-.93*r),h=.7+a*(1.43+.46*r);
            var s=new StreamGeometry();
            using(var g=s.Open()){
                g.BeginFigure(new Point(-w,-h*.34),true,true);
                g.BezierTo(new Point(-w,-h*1.1),new Point(w,-h*1.1),new Point(w,-h*.34),true,true);
                g.BezierTo(new Point(.87*w,h*1.42),new Point(-.87*w,h*1.42),new Point(-w,-h*.34),true,true);
            }
            s.Freeze();return mouths[i]=s;
        }
        static Geometry Leaf(int i){
            if(pages[i]!=null)return pages[i];
            double x=33*Math.Cos(Math.PI*i/40),y=-6-17*Math.Sin(Math.PI*i/40);
            var g=new StreamGeometry();
            using(var p=g.Open()){
                p.BeginFigure(new Point(0,3),true,true);
                p.QuadraticBezierTo(new Point(x*.65,y-6),new Point(x,y),true,true);
                p.LineTo(new Point(x*.95,y+24),true,true);
                p.QuadraticBezierTo(new Point(x*.6,y+22),new Point(0,31),true,true);
            }
            g.Freeze();return pages[i]=g;
        }
        static void FreezeFields(object instance,Type type){
            var flags=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|
                (instance==null?System.Reflection.BindingFlags.Static:System.Reflection.BindingFlags.Instance)|System.Reflection.BindingFlags.DeclaredOnly;
            foreach(var field in type.GetFields(flags)){
                var item=field.GetValue(instance) as Freezable;
                if(item!=null&&!item.IsFrozen)item.Freeze();
            }
        }
        void PrepareAtlas(){
            FreezeFields(this,typeof(Scene));
        }
    }
}
