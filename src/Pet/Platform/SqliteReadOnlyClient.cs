using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Net;
using System.Runtime.InteropServices;
using Shape=System.Windows.Shapes;

internal sealed partial class Whale {

    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] file,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int len,out IntPtr st,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr st);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr st,int col);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    static string home=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    static string file=Path.Combine(home,".codex-global-state.sqlite");
    static bool CodexEnabled{get{return Environment.GetEnvironmentVariable("WHALEPET_CODEX")=="1";}}
    static class SqliteReadOnlyClient {
        public static bool Open(string path,out IntPtr db){
            db=IntPtr.Zero;
            if(!CodexEnabled)return false;
            return sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(path+"\0"),out db,65,IntPtr.Zero)==0 &&
                sqlite3_busy_timeout(db,250)==0;
        }
        public sealed class Cache<T> where T:class {
            T last;long expires,version;
            static long Stamp(string path){
                var f=new FileInfo(path);
                return f.Exists?unchecked(f.LastWriteTimeUtc.Ticks*31+f.Length):0;
            }
            public T Read(Func<T> load,int seconds,params string[] paths){return Read(false,load,seconds,paths);}
            public T Read(bool force,Func<T> load,int seconds,params string[] paths){
                if(!CodexEnabled)return null;
                lock(this){
                    long stamp=0;
                    foreach(string path in paths)stamp=unchecked(stamp*397+Stamp(path)*23+Stamp(path+"-wal"));
                    if(!force&&last!=null&&version==stamp&&Slot.Time()<expires)return last;
                    last=null;
                    last=load();version=stamp;expires=Slot.Time()+seconds*1000L;return last;
                }
            }
        }
    }
}
