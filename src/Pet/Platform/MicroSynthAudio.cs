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
    sealed class MicroSynthAudio:IDisposable{
        [System.Runtime.InteropServices.DllImport("winmm.dll",ExactSpelling=true)]
        static extern bool PlaySoundW(IntPtr sound,IntPtr module,uint flags);
        readonly List<byte[]> waves=new List<byte[]>();
#if VERIFY
        public List<byte[]> Waves{get{Prepare();return waves;}}
#endif
        readonly List<System.Runtime.InteropServices.GCHandle> pins=new List<System.Runtime.InteropServices.GCHandle>();
        int note;
        bool playing,disposed;
        // Most users have sound disabled. Do not pin a bank of sample buffers
        // during startup. The UI dispatcher owns creation, playback and disposal.
        void Prepare(){
            if(disposed||waves.Count!=0)return;
            foreach(double hz in new[]{523.25,587.33,659.26,783.99,880,1046.5})Build(0,hz,58);
            Build(1,880,86);Build(2,155,62);Build(3,440,90);Build(4,720,48);
        }
        void Build(int id,double hz,int ms){
            const int rate=22050;
            int n=rate*ms/1000;var random=new Random(921);
            using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){
                w.Write(0x46464952);w.Write(36+n*2);w.Write(0x45564157);w.Write(0x20746d66);w.Write(16);
                w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
                w.Write(0x61746164);w.Write(2*n);
                for(int i=0;i<n;i++){
                    double t=i/(double)n,x=2*Math.PI*hz*i/rate;
                    double wave=id==4?(random.NextDouble()*2-1)*Math.Sin(9*t):
                        id==1?Math.Sin(x)+.47*Math.Sin(2.71*x):id==3?Math.Sin(x)+.25*Math.Sin(1.5*x):
                        Math.Sin(x*(1+(id==0?.29:-.32)*t));
                    w.Write((short)(10500*wave*Math.Min(1,t*34)*Math.Exp(-3*t)*(1-t)));
                }
                waves.Add(s.ToArray());
            }
        }
        #if VERIFY
        public int Calls;
        public bool Accepted{get{return Calls>0;}}
#endif
        public void Play(int id){
            if(disposed)return;
            Prepare();
#if VERIFY
            Calls++;note=(note+1)%6;
#else
            while(pins.Count<waves.Count)pins.Add(System.Runtime.InteropServices.GCHandle.Alloc(
                waves[pins.Count],System.Runtime.InteropServices.GCHandleType.Pinned));
            playing=PlaySoundW(pins[id==0?note++%6:id+5].AddrOfPinnedObject(),IntPtr.Zero,7)||playing;
#endif
        }
        public void Stop(){if(playing)PlaySoundW(IntPtr.Zero,IntPtr.Zero,0);playing=false;}
        public void Dispose(){
            if(disposed)return;
            disposed=true;Stop();foreach(var p in pins)p.Free();pins.Clear();waves.Clear();
        }
    }
    readonly MicroSynthAudio audio=new MicroSynthAudio();
    void Sound(int id){if(!Silent&&!Muted&&fun.Sound&&!closed)audio.Play(id);}
}
