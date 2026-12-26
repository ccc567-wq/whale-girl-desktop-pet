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
    sealed class EventBus{
        readonly System.Windows.Threading.Dispatcher ui;
        readonly Dictionary<Type,Delegate> listeners=new Dictionary<Type,Delegate>();
        public EventBus(System.Windows.Threading.Dispatcher dispatcher){ui=dispatcher;}
        sealed class Subscription:IDisposable{
            public Action detach;
            public void Dispose(){var f=System.Threading.Interlocked.Exchange(ref detach,null);if(f!=null)f();}
        }
        public IDisposable Subscribe<T>(Action<T> handler){
            Type t=typeof(T);
            lock(listeners){Delegate old;listeners.TryGetValue(t,out old);listeners[t]=Delegate.Combine(old,handler);}
            return new Subscription{detach=delegate{lock(listeners)listeners[t]=Delegate.Remove(listeners[t],handler);}};
        }
        public void Send<T>(T message){
            if(!ui.CheckAccess()){if(!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{Send(message);}));return;}
            Delegate f;lock(listeners)listeners.TryGetValue(typeof(T),out f);
            if(f!=null)((Action<T>)f)(message);
        }
    }
}
