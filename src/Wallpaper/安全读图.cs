using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal static partial class Daily {
    const int MaxFile=20*1024*1024;
    const string DataRoot="推荐数据";
    static readonly Encoding Utf8=new UTF8Encoding(true);
    static string Data(string name){return Path.Combine(DataRoot,name);}
    static bool SafeDir(string dir){
        return Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0;
    }
    static void Ensure(string dir){
        Directory.CreateDirectory(dir);
        if(!SafeDir(dir))throw new IOException("目录不允许重定向");
    }
    static bool Ordinary(string file){
        return File.Exists(file)&&(File.GetAttributes(file)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0;
    }
    static string[] ReadRows(string file){
        if(!File.Exists(file))return new string[0];
        if(!Ordinary(file)||new FileInfo(file).Length>16*1024*1024)throw new InvalidDataException("数据文件异常");
        return File.ReadAllLines(file,Encoding.UTF8);
    }
    static string[] CachedRows(string name){
        try{return ReadRows(Data(name));}
        catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}
        Note("跳过不可用的缓存 "+name);return new string[0];
    }
    static void SaveRows(string file,IEnumerable<string> rows){
        var text=String.Join("\r\n",rows)+"\r\n";
        if(File.Exists(file)){
            if(!Ordinary(file))throw new IOException("文件不允许重定向");
            if(new FileInfo(file).Length<=16*1024*1024&&File.ReadAllText(file)==text)return;
        }
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var w=new StreamWriter(fs,Utf8)){w.Write(text);w.Flush();fs.Flush(true);}
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static void SaveImage(string file,byte[] bytes){
        if(File.Exists(file))throw new IOException("不覆盖旧图");
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                fs.Write(bytes,0,bytes.Length);fs.Flush(true);
            }
            File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static string Digest(byte[] bytes){
        using(var alg=SHA256.Create())return BitConverter.ToString(alg.ComputeHash(bytes)).Replace("-","");
    }
    static bool ValidId(string id){
        return !String.IsNullOrEmpty(id)&&Regex.IsMatch(id,@"\A[A-Za-z0-9]{1,96}\z")&&
            !Regex.IsMatch(id,@"(?i)\A(con|prn|aux|nul|com[0-9]|lpt[0-9])\z");
    }
    static string ImageFile(string id){
        if(!ValidId(id))throw new InvalidDataException("无效图片编号");
        return Path.Combine("图库",id+".jpg");
    }
    static bool IsJpegName(string file){
        string ext=Path.GetExtension(file);
        return String.Equals(ext,".jpg",StringComparison.OrdinalIgnoreCase)||String.Equals(ext,".jpeg",StringComparison.OrdinalIgnoreCase);
    }
    static byte[] LocalBytes(string file){
        if(!Ordinary(file)||!IsJpegName(file))
            throw new InvalidDataException("仅支持普通 JPG 文件");
        using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(fs.Length>MaxFile||fs.Length<128)throw new InvalidDataException("图片长度异常");
            var bytes=new byte[(int)fs.Length];
            for(int n=0;n<bytes.Length;){
                int read=fs.Read(bytes,n,bytes.Length-n);
                if(read<=0)throw new EndOfStreamException();
                n+=read;
            }
            return bytes;
        }
    }
    // Reject oversized dimensions before allocating a decoder surface. Only
    // 8-bit gray/RGB baseline or progressive JPEG, with EOI at the exact end.
    static Size Header(byte[] b,bool wallpaper){
        if(b==null||b.Length<128||b.Length>MaxFile||b[0]!=255||b[1]!=216)throw new InvalidDataException("不是 JPEG");
        int p=2,w=0,h=0,segments=0;bool inScan=false,hasScan=false;
        while(p<b.Length){
            if(inScan){p=Array.IndexOf(b,(byte)255,p);if(p<0)break;}
            if(b[p++]!=255)break;
            while(p<b.Length&&b[p]==255)p++;
            if(p==b.Length)break;
            int tag=b[p++];
            if(inScan&&(tag==0||(tag>=208&&tag<=215)))continue;
            inScan=false;
            if(tag==217){
                if(!hasScan||p!=b.Length)break;
                if(wallpaper&&(w<2560||h<1440||w/(double)h<1.43||w/(double)h>2.02))break;
                return new Size(w,h);
            }
            if(p+2>b.Length||++segments>2048)break;
            int n=256*b[p]+b[p+1];if(n<2||p+n>b.Length)break;
            if(tag==192||tag==194){
                if(w!=0||n<11||b[p+2]!=8||(b[p+7]!=1&&b[p+7]!=3)||n!=8+3*b[p+7])break;
                h=256*b[p+3]+b[p+4];w=256*b[p+5]+b[p+6];
                if(w<32||h<32||w>10000||h>8000||(long)w*h>36000000)break;
            }else if(tag==218){
                if(w==0||n<8)break;
                hasScan=inScan=true;
            }else if(!(tag==196||tag==219||tag==221||tag==254||(tag>=224&&tag<=239)))break;
            p+=n;
        }
        throw new InvalidDataException("JPEG 结构、尺寸或尾部不符合要求");
    }
    static Bitmap Resize(Image src,int w,int h){
        var canvas=new Bitmap(w,h,PixelFormat.Format24bppRgb);
        try{
            using(var g=Graphics.FromImage(canvas)){
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(src,new Rectangle(0,0,w,h),0,0,src.Width,src.Height,GraphicsUnit.Pixel);
            }
            return canvas;
        }catch{canvas.Dispose();throw;}
    }
    static T Decode<T>(byte[] bytes,bool wall,Func<Image,T> use){
        Size expected=Header(bytes,wall);
        using(var stream=new MemoryStream(bytes,false))
        using(var image=Image.FromStream(stream,false,true)){
            if(image.RawFormat.Guid!=ImageFormat.Jpeg.Guid||image.Size!=expected)throw new InvalidDataException("解码结果不一致");
            return use(image);
        }
    }
    static Feature Describe(byte[] bytes){
        return Decode(bytes,false,delegate(Image image){
            double tw=Math.Min(96,96d*W*image.Height/H/image.Width);
            double th=Math.Min(60,60d*H*image.Width/W/image.Height);
            using(var b=Resize(image,96,60))return Feature.Of(b,48+(X-.5)*tw,30+(Y-.5)*th,tw,th);
        });
    }
    static byte[] Thumbnail(string path,string sha){
        byte[] bytes=LocalBytes(path);
        if(!String.IsNullOrEmpty(sha)&&Digest(bytes)!=sha)throw new InvalidDataException("缩略图校验失败");
        return Decode(bytes,false,delegate(Image image){
            using(var b=Resize(image,1120,Math.Max(1,Math.Min(1024,1120*image.Height/image.Width))))
            using(var ms=new MemoryStream()){b.Save(ms,ImageFormat.Png);return ms.ToArray();}
        });
    }
    // Network bytes are never used as wallpaper. Decode only after a local
    // antimalware check. Repaint in RGB and re-encode to drop all original metadata.
    static byte[] Normalize(byte[] bytes){
        Header(bytes,true);
        CheckStopped();CheckDownload(bytes);CheckStopped();
        return Reencode(bytes);
    }
    // Physical DPI is independent of the decoded pixels. DrawImageUnscaled
    // can crop 72 dpi artwork and leave a black canvas around a 300 dpi photo.
    static byte[] Reencode(byte[] bytes){
        var result=Decode(bytes,true,delegate(Image image){
            using(var canvas=new Bitmap(image.Width,image.Height,PixelFormat.Format24bppRgb))
            using(var g=Graphics.FromImage(canvas))
            using(var ms=new MemoryStream())
            using(var quality=new EncoderParameters(1)){
                g.PageUnit=GraphicsUnit.Pixel;
                g.DrawImage(image,new Rectangle(0,0,canvas.Width,canvas.Height),
                    0,0,image.Width,image.Height,GraphicsUnit.Pixel);
                quality.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,94L);
                canvas.Save(ms,ImageCodecInfo.GetImageEncoders().First(c=>c.FormatID==ImageFormat.Jpeg.Guid),quality);
                return ms.ToArray();
            }
        });
        if(Header(result,true)!=Header(bytes,true)||result.Length>MaxFile)throw new InvalidDataException("转码尺寸错误");
        return result;
    }
    internal sealed class ProtectionException:IOException {
        public ProtectionException():base("系统安全检查未通过或不可用"){}
    }
    static bool CleanScan(string output){
        if(String.IsNullOrEmpty(output))return false;
        return Regex.IsMatch(output,@"(?im)(found no threats\.?|未发现(任何)?威胁[。.]?|未检测到(任何)?威胁[。.]?)\s*\z");
    }
#if !ISOLATED
    static void CheckDownload(byte[] bytes){
        string temp=Path.GetFullPath(Data("scan-"+Guid.NewGuid().ToString("N")+".jpg"));
        try{
            SaveImage(temp,bytes);
            string scanner=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Windows Defender","MpCmdRun.exe");
            if(!File.Exists(scanner))throw new ProtectionException();
            var start=new ProcessStartInfo(scanner,"-Scan -ScanType 3 -File \""+temp+"\""){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(scanner),
                WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true
            };
            using(var p=Process.Start(start)){
                if(p==null)throw new ProtectionException();
                var report=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(30000)||!report.Wait(2000)||p.ExitCode!=0||!CleanScan(report.Result)||!Ordinary(temp)||
                    new FileInfo(temp).Length!=bytes.Length||Digest(File.ReadAllBytes(temp))!=Digest(bytes))throw new ProtectionException();
            }
        }catch(Exception){throw new ProtectionException();}
        finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
#endif
}
