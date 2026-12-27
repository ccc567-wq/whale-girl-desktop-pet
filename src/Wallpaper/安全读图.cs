using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Diagnostics;
#if PANEL
using System.Windows.Media.Imaging;
#endif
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
        try{return File.Exists(file)&&(File.GetAttributes(file)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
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
        using(var alg=new SHA256Cng())return BitConverter.ToString(alg.ComputeHash(bytes)).Replace("-","");
    }
    static string Digest(Stream input){
        using(var alg=new SHA256Cng())return BitConverter.ToString(alg.ComputeHash(input)).Replace("-","");
    }
    static string FileDigest(string path){
        using(var stream=OpenJpeg(path))return Digest(stream);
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
    static FileStream OpenJpeg(string file){
        if(!Ordinary(file)||!IsJpegName(file))throw new InvalidDataException("仅支持普通 JPG 文件");
        var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
        try{
            if(stream.Length<128||stream.Length>MaxFile)throw new InvalidDataException("图片长度异常");
            return stream;
        }catch{stream.Dispose();throw;}
    }
    static byte[] ReadImage(FileStream stream){
        stream.Position=0;
        var bytes=new byte[checked((int)stream.Length)];
        for(int n=0;n<bytes.Length;){
            int read=stream.Read(bytes,n,bytes.Length-n);
            if(read<=0)throw new EndOfStreamException();
            n+=read;
        }
        return bytes;
    }
    static byte[] LocalBytes(string file){
        using(var stream=OpenJpeg(file))return ReadImage(stream);
    }
    // Reject oversized dimensions before allocating a decoder surface. Only
    // 8-bit gray/RGB baseline or progressive JPEG, with EOI at the exact end.
    // Use one marker parser for existing files and incoming data. File validation
    // holds the same non-writable handle as hashing and decoding. Keep a 32 KiB
    // window even for progressive JPEGs with multiple scans and split markers.
    sealed class JpegReader {
        readonly Stream source;
        readonly byte[] buffer=new byte[32768];
        int begin,end;
        internal JpegReader(Stream source){this.source=source;}
        bool Fill(){
            if(begin<end)return true;
            CheckStopped();
            begin=0;end=source.Read(buffer,0,buffer.Length);
            return end!=0;
        }
        internal int Read(){
            if(!Fill())throw new InvalidDataException("JPEG 数据不完整");
            return buffer[begin++];
        }
        internal int Word(){return (Read()<<8)|Read();}
        internal void Skip(int n){
            while(n>0){
                if(!Fill())throw new InvalidDataException("JPEG 段长度异常");
                int part=Math.Min(n,end-begin);begin+=part;n-=part;
            }
        }
        internal bool AtEnd{get{return !Fill();}}
        internal int Marker(bool scan){
            if(scan){
                while(Fill()){
                    int i=Array.IndexOf(buffer,(byte)255,begin,end-begin);
                    if(i>=0){begin=i;break;}
                    begin=end;
                }
            }
            if(Read()!=255)return -1;
            int tag;do{tag=Read();}while(tag==255);
            return tag;
        }
    }
    static Size Header(byte[] b,bool wallpaper){
        if(b==null)throw new InvalidDataException("不是 JPEG");
        using(var stream=new MemoryStream(b,false))return Dimensions(stream,wallpaper);
    }
    static Size Dimensions(Stream stream,bool wallpaper){
        if(stream.Length<128||stream.Length>MaxFile)throw new InvalidDataException("图片长度异常");
        stream.Position=0;
        var input=new JpegReader(stream);
        if(input.Word()!=0xffd8)throw new InvalidDataException("不是 JPEG");
        int w=0,h=0,segments=0;bool inScan=false,hasScan=false;
        while(!input.AtEnd){
            int tag=input.Marker(inScan);
            if(tag<0)break;
            if(inScan&&(tag==0||(tag>=208&&tag<=215)))continue;
            inScan=false;
            if(tag==217){
                if(!hasScan||!input.AtEnd)break;
                if(wallpaper&&(w<2560||h<1440||w/(double)h<1.43||w/(double)h>2.02))break;
                return new Size(w,h);
            }
            if(++segments>2048)break;
            int n=input.Word()-2;
            if(n<0)break;
            if(tag==192||tag==194){
                if(w!=0||n<9||input.Read()!=8)break;
                h=input.Word();w=input.Word();int channels=input.Read();
                if((channels!=1&&channels!=3)||n!=6+3*channels)break;
                if(w<32||h<32||w>10000||h>8000||(long)w*h>36000000)break;
                n-=6;
            }else if(tag==218){
                if(w==0||n<6)break;
                hasScan=inScan=true;
            }else if(!(tag==196||tag==219||tag==221||tag==254||(tag>=224&&tag<=239)))break;
            input.Skip(n);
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
        using(var stream=new MemoryStream(bytes,false))return DecodeChecked(stream,Dimensions(stream,wall),use);
    }
    static T DecodeChecked<T>(Stream stream,Size expected,Func<Image,T> use){
        stream.Position=0;
        using(var image=Image.FromStream(stream,false,true)){
            if(image.RawFormat.Guid!=ImageFormat.Jpeg.Guid||image.Size!=expected)throw new InvalidDataException("解码结果不一致");
            return use(image);
        }
    }
    // Limit native decoder memory. Two ordinary 4K images can overlap, but
    // a larger image must have the decoder to itself. Never wait inside GDI+.
    static readonly System.Threading.ReaderWriterLockSlim decodeGate=new System.Threading.ReaderWriterLockSlim();
    static Feature Describe(byte[] bytes,bool wallpaper=false){
        using(var stream=new MemoryStream(bytes,false))return DescribeStream(stream,wallpaper);
    }
    static Feature DescribeStream(Stream stream,bool wallpaper){
        var size=Dimensions(stream,wallpaper);
        bool large=(long)size.Width*size.Height>10000000;
        if(large)decodeGate.EnterWriteLock();else decodeGate.EnterReadLock();
        try{
            CheckStopped();
            return DecodeChecked(stream,size,delegate(Image image){
                double tw=Math.Min(96,96d*W*image.Height/H/image.Width);
                double th=Math.Min(60,60d*H*image.Width/W/image.Height);
                using(var b=Resize(image,96,60))return Feature.Of(b,48+(X-.5)*tw,30+(Y-.5)*th,tw,th);
            });
        }finally{
            if(large)decodeGate.ExitWriteLock();else decodeGate.ExitReadLock();
        }
    }
#if PANEL
    // The WIC decoder downsamples directly. Hold the same read-only handle from
    // the digest through decoding. Never keep the original file open in WPF.
    static string coverKey;
    static BitmapSource coverImage;
    static BitmapSource PreviewImage(Source source,out string hash){
        using(var file=OpenJpeg(ImageFile(source.Id))){
            hash=CheckedHash(source,Digest(file));
            if(hash==coverKey&&coverImage!=null)return coverImage;
            var size=Dimensions(file,true);
            CheckStopped();
            file.Position=0;
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth=1120;
            bitmap.StreamSource=file;
            bitmap.EndInit();bitmap.Freeze();
            if(bitmap.PixelWidth!=1120||Math.Abs(bitmap.PixelHeight-1120.0*size.Height/size.Width)>1.01)
                throw new InvalidDataException("缩略图尺寸不符");
            coverKey=hash;coverImage=bitmap;
            return bitmap;
        }
    }
#endif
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
