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
        // Freezing a decoder frame does not detach its thread-affine WIC decoder.
        // Decode to a private back buffer, then freeze the independent bitmap.
        // No full-size managed BGRA array, and no second copy on the UI thread.
        static BitmapSource DecodeSheet(string name){
            BitmapSource image=Load(name);
            if(image.Format!=PixelFormats.Bgra32)
                image=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
            int w=image.PixelWidth,h=image.PixelHeight;
            var pixels=new WriteableBitmap(w,h,image.DpiX,image.DpiY,PixelFormats.Bgra32,null);
            var rect=new System.Windows.Int32Rect(0,0,w,h);
            pixels.Lock();
            try{
                int stride=pixels.BackBufferStride;
                image.CopyPixels(rect,pixels.BackBuffer,checked(stride*h),stride);
                pixels.AddDirtyRect(rect);
            }finally{pixels.Unlock();}
            pixels.Freeze();
            return pixels;
        }
        readonly Dictionary<string,Task<BitmapSource>> preparing=new Dictionary<string,Task<BitmapSource>>();
        long expires;
        public void TrimPrefetch(long now){
            if(preparing.Count!=0&&now>=expires)preparing.Clear();
        }
        void Prefetch(string name){
            // A hover without a gesture must not pin a decoded sheet indefinitely.
            expires=Slot.Time()+45000;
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
            Task<BitmapSource> pending;
            if(preparing.TryGetValue(name,out pending)){
                preparing.Remove(name);
                // No waits on the dispatcher. If a gesture arrived immediately
                // after opening a menu, use the same synchronous path as cold start.
                if(pending.Status==TaskStatus.RanToCompletion&&pending.Result!=null)return pending.Result;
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
