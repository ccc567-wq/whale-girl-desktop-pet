using System;
using System.IO;
using System.Text;

// The destination always contains an entire old or new generation.
// Place the unique staging file beside it so the rename stays on one volume.
internal static class AtomicFile {
    public static string[] Lines(string path){
        var file=new FileInfo(path);
        if(!file.Exists||file.Length>4096)return null;
        return File.ReadAllLines(path,Encoding.UTF8);
    }
    public static void Text(string path,string[] lines,string backup=null){
        Write(path,new UTF8Encoding(false).GetBytes(string.Join(Environment.NewLine,lines)+Environment.NewLine),backup);
    }
    public static void Write(string path,byte[] bytes,string backup=null){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool created=false;
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;stream.Write(bytes,0,bytes.Length);stream.Flush(true);
            }
            if(File.Exists(path))File.Replace(temp,path,backup);else File.Move(temp,path);
            created=false;
        }finally{if(created)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}
