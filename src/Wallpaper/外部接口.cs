using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

internal static partial class Daily {
    const string MutexName=@"Local\WhalePet_DailyWallpaper";
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c,string n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Bounds r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SystemParametersInfo(int a,int b,string s,int f);
    struct Bounds{public int l,t,r,b;}
    static void ScreenSize(){
        SetProcessDPIAware();W=Math.Max(320,GetSystemMetrics(0));H=Math.Max(240,GetSystemMetrics(1));
    }
    static bool Quiet(){
        int n;if(SHQueryUserNotificationState(out n)!=0)return true;
        IntPtr bar=FindWindow(null,"鲸鱼娘工具栏");Bounds r;
        bool show=IsWindowVisible(bar);
        X=.75;Y=.7;
        if(show&&GetWindowRect(bar,out r)){
            X=Math.Max(.05,Math.Min(.95,(r.l+r.r)*.5/W));
            Y=Math.Max(.08,Math.Min(.95,(r.t-2.9*(r.b-r.t))/H));
        }
        return n==1||n==2||n==3||n==4||n==7||(bar!=IntPtr.Zero&&!show)||IsWindowVisible(FindWindow(null,"鲸鱼娘 · 陪我"));
    }
    static string ReadDesktop(){return Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper","") as string;}
    static void Apply(string path){
        // Keep the existing background type if SPI fails. No registry change until success.
        if(!SystemParametersInfo(20,0,path,3))throw new IOException("系统未能应用壁纸");
        try{
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers",true)){
                if(key!=null)key.SetValue("BackgroundType",0,RegistryValueKind.DWord);
            }
        }catch(Exception){Note("系统背景模式未能同步");}
    }
}
