using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed partial class Whale {
    sealed partial class Scene {
        public readonly RicePrayer prayer=new RicePrayer();
        BitmapSource[] prayerCels;
        static readonly Pen riceOutline=StrokeOf(B("#EB203668"),3.2),steamPen=StrokeOf(B("#DDFFFFFF"),1.45),
            riceTick=StrokeOf(Brushes.White,2.1);
        static readonly Brush grain=B("#FFF6CE"),riceBadge=Wash("#86F3D6","#28BB98","#0C896D"),failBadge=Wash("#FFBC9B","#F87D83","#C24A64");
        static readonly Geometry vapour=ShapeOf("M0,0 C-6,-6 6,-8 0,-14");
        void PreparePrayer(){
            if(prayerCels!=null)return;
            var sheet=TakeSheet("rice.png");
            var cells=new BitmapSource[6];
            for(int i=0;i<cells.Length;i++){
                var cel=new CroppedBitmap(sheet,new Int32Rect(512*(i%3),512*(i/3),512,512));
                cel.Freeze();cells[i]=cel;
            }
            prayerCels=cells;
        }
        void DrawPrayer(DrawingContext d){
            PreparePrayer();
            bool settle=prayer.keyboard>=0&&age<310&&prayer.hit<0&&!prayer.Eating;
            // Anticipate the seated change with a small nod. Never fade the sprite out.
            if(settle&&age<114){
                double u=Ease(age/114);
                Calf(d,10,151+3*u,.98,-5*u,false);
                d.DrawImage(TypingCel(prayer.keyboard),new Rect(3,22+7*u,186,173.52-7*u));
                Calf(d,10,151+3*u,.98,-5*u,false,true);return;
            }
            int frame=prayer.Cel(age);
            double t=age-prayer.hit,breath=Math.Sin(age*.0034);
            double impact=t>=0&&t<360?Math.Sin(t*.036)*Math.Exp(-t/114):0;
            double mealAge=age-prayer.meal,reply=age-prayer.tilted;
            double lift=0;
            if(prayer.Eating){
                // Three bites, with a short pause between them, then a thankful bow.
                impact=0;
                if(frame==5){
                    double beat=Math.Max(0,mealAge-210)%820;
                    lift=3*Ease(mealAge/200)*(1-Ease((mealAge-2450)/330))
                        -4.6*Ease(beat/215)*(1-Ease((beat-225)/305))
                        +1.1*Ease((beat-490)/90)*(1-Ease((beat-580)/150));
                }else lift=-5*Math.Sin(Math.PI*Ease((mealAge-RicePrayer.BowlDown)/(RicePrayer.MealLength-RicePrayer.BowlDown)));
            }else if(reply>=0&&reply<RicePrayer.Finish){
                lift=frame==3?4*Math.Sin(Math.PI*reply/RicePrayer.SmileAt):
                    3.6*Math.Sin((reply-RicePrayer.SmileAt)*.016)*Math.Exp(-(reply-RicePrayer.SmileAt)/420);
                impact*=.25;
            }
            double tail=5*breath+11*impact;
            Calf(d,9,164,.91,tail,false);
            // Keep the cushion fixed at the feet. The bow is drawn into the impact cel.
            double dip=settle?7*(1-Ease((age-114)/196)):0;
            double h=197+breath*.95-2.2*impact+lift-dip;
            d.DrawImage(prayerCels[frame],new Rect(-4,200-h,197,h));
            Calf(d,9,164,.91,tail,false,true);
            if(frame==5){
                // A pair of grains hops from the rim on each bite.
                for(int j=0;j<2;j++){
                    double phase=mealAge-325-65*j;
                    if(phase<0||phase>=2460)continue;
                    double u=(phase%820)/370;
                    if(u>=1)continue;
                    d.PushOpacity(Math.Sin(Math.PI*u));
                    d.DrawEllipse(grain,null,new Point(94+(j==0?-1:1)*(9+8*u),124-12*u-10*Math.Sin(Math.PI*u)),1.6,2.1);
                    d.Pop();
                }
            }else if(!prayer.Eating){
                for(int j=0;j<2;j++){
                    double u=(age/1640+j*.55)%1;
                    d.PushOpacity(.78*Math.Sin(Math.PI*u));
                    d.PushTransform(AtlasTransform.Translate(145+j*10+2*Math.Sin(u*6),155-u*15));
                    d.DrawGeometry(null,steamPen,vapour);d.Pop();d.Pop();
                }
            }
            if((frame==4&&reply>=RicePrayer.SmileAt&&reply<RicePrayer.Finish&&!prayer.Eating)||
                (prayer.Eating&&mealAge>=RicePrayer.BowlDown)){
                double u=prayer.Eating?(mealAge-RicePrayer.BowlDown)/(RicePrayer.MealLength-RicePrayer.BowlDown):
                    (reply-RicePrayer.SmileAt)/(RicePrayer.Finish-RicePrayer.SmileAt);
                FiveChannelRig.Spark(d,159,78-15*u,.82*Math.Sin(Math.PI*u));
                FiveChannelRig.Spark(d,169,88-10*u,.46*Math.Sin(Math.PI*u));
            }
            if(t>=0&&t<900&&!prayer.Eating){
                double fade=1-Ease((t-490)/410);
                d.PushOpacity(fade);
                if(prayer.word!=null){
                    double center=Math.Min(145,180-prayer.word.Bounds.Width/2);
                    d.PushTransform(AtlasTransform.Translate(center,135-24*Ease(t/900)));
                    d.DrawGeometry(null,riceOutline,prayer.word);
                    d.DrawGeometry(grain,null,prayer.word);d.Pop();
                }
                if(t<350){
                    FiveChannelRig.Spark(d,65-t*.025,167-t*.032,.64*(1-t/420));
                    FiveChannelRig.Spark(d,121+t*.022,171-t*.018,.45*(1-t/420));
                }
                d.Pop();
            }
            double elapsed=age-prayer.result;
            if(prayer.sign!=0&&elapsed>=0&&elapsed<2150){
                d.PushOpacity(Ease(elapsed/135)*(1-Ease((elapsed-1800)/350)));
                d.PushTransform(AtlasTransform.Translate(32,65+7*(1-Ease(elapsed/210))+2*breath));
                FiveChannelRig.RiceMessenger(d,age*.001);
                d.DrawLine(outline,new Point(9,0),new Point(9,-20));
                d.DrawRoundedRectangle(prayer.sign>0?riceBadge:failBadge,outline,new Rect(-4,-36,26,22),6,6);
                if(prayer.sign>0)d.DrawGeometry(null,riceTick,passMark);
                else d.DrawGeometry(null,riceTick,failMark);
                d.Pop();d.Pop();
            }
        }
        static readonly Geometry passMark=ShapeOf("M3,-25 L7,-21 15,-29"),failMark=ShapeOf("M5,-29 L13,-21 M5,-21 L13,-29");
    }
}