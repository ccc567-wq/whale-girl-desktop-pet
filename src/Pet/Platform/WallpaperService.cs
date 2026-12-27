using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

// The existing daily tool owns the gallery, downloads, history and Windows background.
// Pass exactly one supported verb and run in its own folder, never through a shell.
internal static class WallpaperService {
    internal static string Folder {
        get{return Path.Combine(InstallPaths.Output,"Wallpaper");}
    }
    internal static string Favorites{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WhalePet","Wallpaper","收藏");}}
    internal static ProcessStartInfo Command(string dir,bool save){
        return new ProcessStartInfo(Path.Combine(dir,"每日壁纸.exe"),save?"favorite":"next"){
            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        };
    }
    internal static Task<int> Run(string dir,bool save){
        return Task.Run(delegate{
            var start=Command(dir,save);
            if(!File.Exists(start.FileName))throw new FileNotFoundException();
            using(var p=Process.Start(start)){
                if(p==null)throw new InvalidOperationException();
                // The tool may need several retries when its local stock has run out.
                // Never interrupt a copy, download or the user's ongoing system update.
                if(!p.WaitForExit(save?30000:360000))throw new TimeoutException();
                return p.ExitCode;
            }
        });
    }
    internal static string Message(int code,bool save){
        switch(code){
            case 0:return save?"已收藏原图。右键点工具栏可打开收藏夹。":"已换好壁纸。";
            case 2:return "每日壁纸正在更新，稍后再试。";
            case 3:return "暂时没有新图，已保留当前壁纸。";
            case 5:return "当前壁纸不在每日壁纸图库里，无法收藏。";
            case 6:return "这张已经收藏过了。";
            case 7:return "壁纸安全检查未通过，已停止下载。";
            case 9:return "壁纸已换好，未能写入历史记录。";
            case 10:return "已取消操作。";
            case 11:return "桌面刚刚变更，请确认当前壁纸后再收藏。";
            default:return save?"收藏未完成，请检查收藏夹。":"换图未完成，请稍后再试。";
        }
    }
}
