using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed partial class Whale {
    sealed partial class Scene {
        // The dispatcher owns this list. Workers decode only immutable embedded
        // bytes, never a control, a live transform or the user's file system.
        // BitmapFrame.Freeze does not detach its WPF decoder from the creator
        // thread. Pass only the decoded pixels, and create the UI source here.
        sealed class Pixels {
            internal int width,height;
            internal double dpiX,dpiY;
            internal byte[] data;
            internal BitmapSource ToSource(){
                var result=BitmapSource.Create(width,height,dpiX,dpiY,PixelFormats.Bgra32,null,data,width*4);
                result.Freeze();return result;
            }
        }
        static Pixels DecodeSheet(string name){
            BitmapSource image=Load(name);
            if(image.Format!=PixelFormats.Bgra32)
                image=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
            int w=image.PixelWidth,h=image.PixelHeight;
            var bytes=new byte[checked(w*h*4)];
            image.CopyPixels(bytes,w*4,0);
            return new Pixels{width=w,height=h,dpiX=image.DpiX,dpiY=image.DpiY,data=bytes};
        }
        readonly Dictionary<string,Task<Pixels>> preparing=new Dictionary<string,Task<Pixels>>();
        void Prefetch(string name){
            if(preparing.ContainsKey(name))return;
            preparing[name]=Task.Run(delegate{
                try{return DecodeSheet(name);}
                catch(IOException){return null;}
                catch(FormatException){return null;}
                catch(NotSupportedException){return null;}
                catch(InvalidOperationException){return null;}
            });
        }
        BitmapSource TakeSheet(string name){
            Task<Pixels> pending;
            if(preparing.TryGetValue(name,out pending)){
                preparing.Remove(name);
                // No waits on the dispatcher. If a gesture arrived immediately
                // after opening a menu, use the same synchronous path as cold start.
                if(pending.Status==TaskStatus.RanToCompletion&&pending.Result!=null)return pending.Result.ToSource();
            }
            return Load(name);
        }
        public void PrepareInteraction(){
            if(frames[0]==null)Prefetch("poses.png");
        }
        public void PrepareToys(bool includePrayer){
            if(frames[16]==null)Prefetch("fish.png");
            if(includePrayer&&prayerCels==null)Prefetch("rice.png");
        }
        public void PrepareJob(){
            if(seat==null)Prefetch("flurry.png");
            if(frames[19]==null)Prefetch("work.png");
        }
        public void PrepareWalk(){
            if(strip==null&&bakedSteps<32)Prefetch("swim.png");
        }
    }
}
