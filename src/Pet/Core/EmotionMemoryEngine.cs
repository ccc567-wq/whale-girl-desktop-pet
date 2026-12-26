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
    enum Feeling{Close,Happy,Defiant,Sleepy,Curious,Proud,Guilty}
    sealed class EmotionMemoryEngine{
        public double Composure=80;
        public int Bond;
        readonly double[] dimensions=new double[7];
        readonly Dictionary<string,Queue<double>> events=new Dictionary<string,Queue<double>>();
        public double this[Feeling f]{get{return dimensions[(int)f];}}
        public int Count(string key,double now,double span,bool add){
            Queue<double> q;
            if(!events.TryGetValue(key,out q))events[key]=q=new Queue<double>();
            while(q.Count>0&&now-q.Peek()>span)q.Dequeue();
            if(add){q.Enqueue(now);if(q.Count>64)q.Dequeue();}
            return q.Count;
        }
        public void Feel(Feeling f,int dignity){
            dimensions[(int)f]=Math.Min(1,this[f]+.42);
            Composure=Math.Min(100,Math.Max(0,Composure+dignity));
            if(f==Feeling.Close||f==Feeling.Happy)Bond=Math.Min(100,Bond+1);
        }
        public void Decay(){
            for(int i=0;i<dimensions.Length;i++)dimensions[i]*=.995;
            Composure+=(80-Composure)*.001;
        }
    }
    readonly EmotionMemoryEngine emotion=new EmotionMemoryEngine();
}
