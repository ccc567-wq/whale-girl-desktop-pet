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
    sealed partial class Scene:FrameworkElement {
        public Pose pose;
        public double age,tilt,rise,remaining,tailLag;
        static double Ease(double x){
            x=Math.Max(0,Math.Min(1,x));
            return x*x*(3-2*x);
        }
        double PetTime {get{return Math.Max(0,age-(sulking?1950:0));}}
        // The two closed-eye cels lean in opposite directions. Change at the centre,
        // with a longer rest on the second pass, then ease to a stop.
        double Cuddle(){
            double a=PetTime%4350;
            if(a<930)return Math.Sin(Math.PI*a/930);
            if(a<2060)return -Math.Sin(Math.PI*(a-930)/1130);
            if(a<3090)return Math.Sin(Math.PI*(a-2060)/1030);
            return -Math.Sin(Math.PI*(a-3090)/1260);
        }
        public int side;
        public bool sulking;
        readonly BitmapSource[] frames=new BitmapSource[30];
        readonly LinearGradientBrush sea=new LinearGradientBrush(B("#EAF9FF").Color,B("#8ACEFF").Color,82);
        readonly Pen rim=new Pen(B("#B2E5FF"),2), shine=new Pen(B("#F9FEFF"),3);
        readonly Geometry heart=Geometry.Parse("M0,5 C-14,-4 -3,-10 0,-5 C4,-11 13,-4 0,5Z");
        static BitmapSource Load(string name){
            using(var stream=typeof(Whale).Assembly.GetManifestResourceStream(name)){
                var im=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                im.Freeze();return im;
            }
        }
        public Scene(){
            PrepareAtlas();Width=192;Height=208;IsHitTestVisible=false;
            var still=Load("speaker.png");
            frames[21]=new CroppedBitmap(still,new Int32Rect(0,0,192,208));
            frames[22]=new CroppedBitmap(still,new Int32Rect(384,0,192,208));
            var wave=Load("wave.png");
            frames[27]=new CroppedBitmap(wave,new Int32Rect(192,0,192,208));
            frames[28]=new CroppedBitmap(wave,new Int32Rect(384,0,192,208));
            frames[29]=new CroppedBitmap(still,new Int32Rect(576,0,192,208));
            frames[21].Freeze();frames[22].Freeze();for(int j=27;j<=29;j++)frames[j].Freeze();
            var jump=Load("jump.png");
            for(int j=0;j<4;j++){
                frames[23+j]=new CroppedBitmap(jump,new Int32Rect(192*j,0,192,208));frames[23+j].Freeze();
            }
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
            PrepareHome();
            rim.Freeze();shine.Freeze();sea.Freeze();heart.Freeze();
        }
        // Only the small idle / speaking / jump cels are needed at startup.
        // A sheet is decoded once on first use and is shared by subsequent frames.
        BitmapSource ball;
        public BitmapSource Ball{get{
            if(ball==null)ball=Reduce(Cel(16),124);
            return ball;
        }}
        BitmapSource Cel(int index){
            if(frames[index]!=null)return frames[index];
            if(index==16)frames[16]=TakeSheet("fish.png");
            else if(index<16)PreparePoses();
            else PrepareResults();
            return frames[index];
        }
        void PreparePoses(){
            var all=TakeSheet("poses.png");
            // Hand-checked clear gutters. The ear tuft and shoes must stay in their own cel.
            int[] x={0,314,627,942,1254},y={0,314,617,938,1254};
            for(int i=0;i<16;i++){
                int c=i%4,r=i/4;
                frames[i]=new CroppedBitmap(all,new Int32Rect(x[c],y[r],x[c+1]-x[c],y[r+1]-y[r]));
                frames[i].Freeze();
            }
        }
        void PrepareResults(){
            var work=TakeSheet("work.png");
            for(int k=0;k<4;k++){
                frames[17+k]=new CroppedBitmap(work,new Int32Rect(k%2*627,k<2?0:608,627,k<2?608:646));
                frames[17+k].Freeze();if(k==3)frames[20]=Reduce(frames[20],372);
            }
        }
        // Average premultiplied pixels once. Very small sprites otherwise alias in WPF's software renderer.
        static BitmapSource Reduce(BitmapSource src,int width){
            int w=src.PixelWidth,h=src.PixelHeight,height=(int)Math.Round((double)h*width/w);
            var pixels=new byte[4*w*h];var dst=new byte[4*width*height];
            new FormatConvertedBitmap(src,PixelFormats.Pbgra32,null,0).CopyPixels(pixels,4*w,0);
            for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                int x0=x*w/width,x1=(x+1)*w/width,y0=y*h/height,y1=(y+1)*h/height;
                int count=(x1-x0)*(y1-y0);
                for(int c=0;c<4;c++){
                    int sum=0;
                    for(int j=y0;j<y1;j++)for(int i=x0;i<x1;i++)sum+=pixels[(j*w+i)*4+c];
                    dst[4*(y*width+x)+c]=(byte)((sum+count/2)/count);
                }
            }
            var bmp=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,dst,4*width);bmp.Freeze();return bmp;
        }
        public BitmapSource Still(bool shut){return homeCels[shut?1:0];}
        public int Frame(){
            if(rig.Stunned)return 8;
            if(rig.Guard&&pose==Pose.Pat)return rig.GuardLeft>460?9:29;
            if(rig.Shield&&pose==Pose.Grumpy)return 2;
            switch(pose){
                case Pose.Poke:return 0; // Only the happy, eyes-closed cheek cel.
                case Pose.Grumpy:return remaining<600?3:2;
                case Pose.Lift:return liftFrames[(int)(age/122)%4];
                case Pose.Land:return age<140?4:age<480?8:9;
                case Pose.Pat:return sulking&&age<1950?(age<1120?3:age<1740?21:22):(Cuddle()>=0?10:11);
                case Pose.Hop:return age<135?23:age<225?24:age<480?25:age<580?24:age<800?26:age<960?22:21;
                case Pose.Sleep:return 12;
                case Pose.Wake:return 13;
                case Pose.Catch:return 14;
                case Pose.Duck:return 15;
                case Pose.Fish:return 16;
                case Pose.Typing:return 27+Stroke;
                case Pose.Success:return (rig.Fx&StageFx.Slump)!=0?12:19;
                case Pose.Failure:return 20;
                case Pose.Chat:return talkingCel;
                case Pose.Idle:return 21;
                default:return 9;
            }
        }
        protected override void OnRender(DrawingContext dc){Paint(dc);}
        public void Paint(DrawingContext dc){
            AtlasTransform.Begin();
            try{
                if(pose!=Pose.Idle||rig.Tail!=0||rig.Droop!=0||rig.Hair!=0)Body(dc);
                if(pose!=Pose.Prayer)rig.Paint(dc,pose,age);
            }finally{AtlasTransform.End();}
        }
        void Body(DrawingContext dc){
            // The bubble masks the existing native sprite for just the duration of the reaction.
            var shape=new Rect(1,1,190,206);
            dc.DrawRoundedRectangle(sea,rim,shape,72,72);
            dc.DrawRoundedRectangle(null,shine,new Rect(4,4,184,200),69,69);
            dc.DrawEllipse(asset0,null,new Point(96,180),60,10);
            for(int i=0;i<6;i++){
                double x=(i%2==0?19:173)+5*Math.Sin(age*.003+i);
                double y=164-(age*.028+i*42)%121;
                double r=2+(i%3)*1.6;
                dc.DrawEllipse(asset1,asset2,new Point(x,y),r,r);
            }
            if(pose==Pose.Prayer){DrawPrayer(dc);return;}
            if(!rig.Stunned&&pose==Pose.Typing){
                Calf(dc,10,151,.98,4*Math.Sin(age*.008),false);dc.DrawImage(TypingCel(Stroke),new Rect(3,22,186,173.52));Calf(dc,10,151,.98,4*Math.Sin(age*.008),false,true);return;
            }
            if(!rig.Stunned&&pose==Pose.Punch){Calf(dc,11,151,1.12,5*Math.Sin(age*.021),false);Flurry(dc);Calf(dc,11,151,1.12,5*Math.Sin(age*.021),false,true);return;}
            double dx=0,dy=0,degrees=0,h=201,t=age*.001;
            int frame=Frame();
            switch(pose){
                case Pose.Poke:
                    double sway=side*Math.Sin(8.6*t)*Math.Exp(-1.55*t);
                    degrees=10+17*sway;dx=5*sway;dy=-2*sway*sway;h=191;break;
                case Pose.Lift:degrees=tilt;dy=-rise;h=200-2*rise;break;
                case Pose.Land:
                    if(age<140){
                        double f=1-age*age/(140*140);
                        dy=-rise*f;h=200-2*rise*f;degrees=tilt*f;
                    }else if(age<480){
                        double q=age<340?(age-140)/200:(age-340)/140;
                        dy=-(age<340?13:5)*4*q*(1-q);
                    }break;
                case Pose.Pat:
                    if(rig.Guard){degrees=2*Math.Sin(rig.Age*.009);dy=5+Math.Cos(t*5);h=190;break;}
                    double nuzzle=Cuddle()*Ease(remaining/1000);
                    if(sulking&&age<1950){
                        h=frame==3?201:208;
                        double sigh=Math.Sin(Math.PI*age/1950);
                        degrees=-3.2*sigh;dy=2*sigh;
                        break;
                    }
                    // Offset each painted lean at the crossover. Keep shoes planted.
                    dx=1.5*nuzzle;
                    degrees=(frame==10?-7.2:6.0)+8.2*nuzzle;
                    dy=-2.5*nuzzle*nuzzle+1.4*Math.Sin(PetTime*.003)*Ease(remaining/680);
                    break;
                case Pose.Grumpy:dy=-4*Ease(age/170)*Ease(remaining/520);break;
                case Pose.Wake:dy=-7*Math.Pow(Math.Sin(Math.PI*t/2.6),2);break;
                case Pose.Sleep:dy=3*Math.Sin(t*2.5);break;
                case Pose.Catch:double reach=Ease(age/430)*Ease(remaining/850);dx=side*11*reach;dy=-8*reach;h=185;break;
                case Pose.Duck:double duck=Ease(age/220)*Ease(remaining/920);dx=-side*8*duck;dy=4*duck;h=186;break;
                case Pose.Hop:
                    h=208;
                    double flight=Math.Max(0,Math.Min(1,(age-110)/510));
                    double arc=4*flight*(1-flight);
                    dx=-side*9*arc;degrees=-side*5*arc;
                    dy=age<110?2*Math.Sin(age*Math.PI/110):age<620?-2*arc:age<800?2*Math.Sin((age-620)*Math.PI/180):0;
                    break;
                case Pose.Chat:h=208;dy=emphasis;degrees=nod;dx=this.sway;break;
                case Pose.Success:
                    h=190;dy=5-13*Math.Abs(Math.Sin(9*t))*Math.Exp(-1.9*t);
                    degrees=3*Math.Sin(8*t)*Math.Exp(-1.3*t);break;
                case Pose.Failure:h=190;dy=3+4*Ease(age/730);dx=1.2*Math.Sin(22*t)*Math.Exp(-.85*t);break;
                case Pose.Fish:dy=-7+6*Math.Sin(t*2.6);h=174;break;
            }
            if(Math.Abs(rig.Hair)>.1&&pose!=Pose.Duck&&pose!=Pose.Lift){frame=21;dx=degrees=0;dy=8;h=190;}
            if(pose==Pose.Hop&&rig.Header>0){frame=25;dx=degrees=0;h=208-24*rig.Header;dy=28*rig.Header;}
            degrees+=rig.Lean+rig.Shake;dy+=rig.Drop;
            if(pose!=Pose.Fish)ReactionTail(dc,frame,dx,dy,degrees,h);
            dc.PushTransform(AtlasTransform.Translate(dx,dy));
            dc.PushTransform(AtlasTransform.Rotate(degrees,96,pose==Pose.Lift||pose==Pose.Land&&age<140?19:pose==Pose.Pat?169:105));
            if(pose==Pose.Catch&&side>0)dc.PushTransform(AtlasTransform.Scale(-1,1,96,104));
            var image=Cel(frame);
            double w=h*image.PixelWidth/image.PixelHeight;
            var dest=new Rect((192-w)*.5,(208-h)*.5,w,h);if(pose==Pose.Fish)Fish(dc,dest);else dc.DrawImage(image,dest);
            if((frame==21||frame==15)&&rig.Hair!=0)rig.Strand(dc,frame);
            if(pose==Pose.Chat){SpeakMouth(dc);if(reading)Book(dc);}
            if(pose==Pose.Catch&&side>0)dc.Pop();
            dc.Pop();dc.Pop();
            if(pose!=Pose.Fish)ReactionTail(dc,frame,dx,dy,degrees,h,true);
            if(pose==Pose.Hop&&age<730&&rig.Header==0){
                double pop=Ease(age/120)*Ease((730-age)/380);
                dc.PushOpacity(pop);
                dc.PushTransform(AtlasTransform.Translate(96+side*(31+9*pop),182-20*pop));
                dc.PushTransform(AtlasTransform.Scale(.75,.75));
                dc.DrawGeometry(asset3,asset4,asset5);
                dc.Pop();dc.Pop();dc.Pop();
            }
            if(pose==Pose.Pat&&!rig.Guard&&PetTime>0){
                double beat=PetTime%2175;
                dc.PushOpacity(Ease(beat/380)*Ease((2175-beat)/580)*Ease(remaining/680));
                dc.PushTransform(AtlasTransform.Translate(148+5*Math.Cos(beat*.0029),48-beat*.014));
                dc.DrawGeometry(asset6,asset7,heart);dc.Pop();dc.Pop();
            }
        }
    }
}
