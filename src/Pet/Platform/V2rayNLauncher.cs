using System;
using System.IO;
using System.Diagnostics;

internal sealed partial class Whale {
    static readonly string InstalledClient=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"v2rayN","v2rayN.exe");
    static ProcessStartInfo ClientStart(string path){
        if(!string.Equals(path,InstalledClient,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("网络工具路径与安装位置不符");
        return new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false};
    }
    void OpenClient(){
        if(testing){checkedPath=File.Exists(InstalledClient)?InstalledClient:"missing";return;}
        try{
            if(!File.Exists(InstalledClient))throw new FileNotFoundException();
            using(var process=Process.Start(ClientStart(InstalledClient))){}
        }catch(Exception e){
            NotifyUser(e is FileNotFoundException?"未找到 v2rayN，请检查安装路径":"未能打开 v2rayN，请检查托盘图标。");
        }
    }
}
