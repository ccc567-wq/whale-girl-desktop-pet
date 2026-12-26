using System;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;

internal sealed partial class Whale {
    // Only one call can be in flight (the tracking RefreshJob). Keep a live
    // process in the same Windows session instead of enumerating the entire
    // process table on every position update. HWND selection is still independent.
    sealed class NativePresence:IDisposable {
        readonly string name;
        readonly object gate=new object();
        Process known;
        bool stopped;
        public NativePresence(string processName){name=processName;}
#if VERIFY
        internal int Enumerations;
#endif
        public bool Running(int sessionId){
            lock(gate){
                if(stopped)return false;
                if(known!=null){
                    try{if(!known.HasExited&&known.SessionId==sessionId)return true;}
                    catch(InvalidOperationException){}catch(Win32Exception){}
                    known.Dispose();known=null;
                }
            }
#if VERIFY
            Enumerations++;
#endif
            var group=Process.GetProcessesByName(name);
            Process first=null;
            try{
                foreach(var candidate in group)try{
                    if(candidate.SessionId==sessionId&&!candidate.HasExited){first=candidate;break;}
                }catch(InvalidOperationException){}catch(Win32Exception){}
                lock(gate){
                    if(stopped||first==null)return false;
                    known=first;return true;
                }
            }finally{
                foreach(var p in group)if(p!=known)p.Dispose();
            }
        }
        public void Dispose(){
            lock(gate){
                stopped=true;
                if(known!=null){known.Dispose();known=null;}
            }
        }
    }
    readonly NativePresence clientPresence=new NativePresence("ChatGPT");
}
