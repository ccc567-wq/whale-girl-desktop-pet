using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal sealed partial class Whale {
    string TalkFile(string name){return Path.Combine(Path.GetDirectoryName(settings),"whale-"+name+".bin");}
    static byte[] Seal(object data){
        byte[] raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
        try{return ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(raw,0,raw.Length);}
    }
    static T OpenSeal<T>(byte[] data){
        var raw=ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser);
        try{return new JavaScriptSerializer().Deserialize<T>(Encoding.UTF8.GetString(raw));}
        finally{Array.Clear(raw,0,raw.Length);}
    }
    enum LoadState {NotFound,Loaded,CorruptOrDecryptFailed}
    LoadState keyState,habitState,funState;
    static LoadState LoadFile<T>(string path,ref T value) where T:class {
        try{
            var info=new FileInfo(path);
            if(info.Exists&&info.Length>1048576)return LoadState.CorruptOrDecryptFailed;
            T next=OpenSeal<T>(File.ReadAllBytes(path));
            if(next==null)return LoadState.CorruptOrDecryptFailed;
            value=next;return LoadState.Loaded;
        }catch(FileNotFoundException){return LoadState.NotFound;}
        catch(DirectoryNotFoundException){return LoadState.NotFound;}
        catch{return LoadState.CorruptOrDecryptFailed;}
    }
    public sealed class FunProfile{
        public long Quiet=-1,Knocks;public int Best,Level=1,Bond;
        public bool Sound,Focus,Classic,Pinned,HideWallpaper,Follow,LayoutSet,CompactRail;
        public List<string> Disabled=new List<string>{"woodfish"};
        public bool Auto,Remember,Online,HasOverrides;
        public string PrefGeneration;
    }
    FunProfile fun=new FunProfile();
    bool dirtyFun;
    bool SaveFun(){
        dirtyFun=true;
        if(funState==LoadState.CorruptOrDecryptFailed){Fault("玩法设置",null);return false;}
        if(!StoreChat("fun",fun))return false;
        dirtyFun=false;health.Ok("玩法设置");return true;
    }
    static void NormalizeFun(FunProfile fun){
        if(fun.Disabled==null)fun.Disabled=new List<string>{"woodfish"};
        fun.Disabled=fun.Disabled.Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        fun.Level=Math.Min(3,Math.Max(0,fun.Level));
        fun.Bond=Math.Min(100,Math.Max(0,fun.Bond));
        fun.Best=Math.Max(0,fun.Best);fun.Knocks=Math.Max(0,fun.Knocks);
    }
    void LoadProfile(){
        prefs=new ChatPrefs();fun=new FunProfile();tides=new List<Tide>();
        keyState=LoadFile(TalkFile("prefs"),ref prefs);
        funState=LoadFile(TalkFile("fun"),ref fun);
        NormalizeFun(fun);
        if(funState==LoadState.CorruptOrDecryptFailed)Fault("玩法设置",null);
        prefs.Secret=prefs.Secret??"";
        // An explicitly replaced key commits first. Stale secondary flags cannot restore
        // online mode after a power loss between two independent file renames.
        if(keyState==LoadState.Loaded&&prefs.Generation!=fun.PrefGeneration){
            CopyPreferences(prefs);dirtyFun=true;
        }
        if(fun.Quiet>=0)prefs.QuietUntil=fun.Quiet;
        if(fun.HasOverrides){
            prefs.Auto=fun.Auto;prefs.Remember=fun.Remember;prefs.Online=fun.Online;
        }
        if(prefs.QuietUntil<0||prefs.QuietUntil>DateTime.UtcNow.AddDays(1).Ticks)prefs.QuietUntil=0;
        // When overrides cannot be loaded, an older key file must not re-enable billing
        // or memory that the user previously disabled.
        if(funState==LoadState.CorruptOrDecryptFailed||(funState==LoadState.NotFound&&prefs.Generation!=null)){
            prefs.Online=prefs.Remember=prefs.Auto=false;
            CopyPreferences(prefs);
            chatInfo="偏好配置不可用，已暂停联网和记忆";
        }
        if(string.IsNullOrWhiteSpace(prefs.Secret))prefs.Online=false;
        if(keyState==LoadState.CorruptOrDecryptFailed){
            Fault("密钥配置",null);
            chatInfo="密钥配置不可读，原件已保留";prefs.Online=false;
        }
        habitState=LoadFile(TalkFile("habits"),ref tides);
        if(habitState==LoadState.CorruptOrDecryptFailed){Fault("习惯统计",null);chatInfo="习惯统计无法读取";}
        if(TrimDays(DayNo(BJ)))dirtyTide=true;
    }
    bool ForgetHabits(){
        recentStories.Clear();readingStory=currentStory=null;page=readingPage=0;
        tides.Clear();mood=lastGesture=gestureCue="";previousParallel=episode=gestureAt=DateTime.MinValue;
        lastLines.Clear();recentThemes.Clear();dirtyTide=false;received=null;
        try{
            if(testing){
#if VERIFY
                if(fixture==null||!string.Equals(Path.GetFullPath(fixture),Path.GetDirectoryName(Path.GetFullPath(settings)),StringComparison.OrdinalIgnoreCase))return false;
#else
                return false;
#endif
            }
            File.Delete(TalkFile("habits"));File.Delete(TalkFile("habits")+".tmp");
            habitState=LoadState.NotFound;health.Ok("习惯统计");return true;
        }catch(Exception e){Fault("习惯统计",e);return false;}
    }
    void CopyPreferences(ChatPrefs next){
        fun.Auto=next.Auto;fun.Remember=next.Remember;fun.Online=next.Online;
        fun.HasOverrides=true;fun.Quiet=next.QuietUntil;fun.PrefGeneration=next.Generation;
    }
    bool SavePreferences(ChatPrefs next,bool explicitKey){
        next.Generation=explicitKey?Guid.NewGuid().ToString("N"):prefs.Generation;
        if(explicitKey){
            if(!StoreChat("prefs",next))return false;
            keyState=LoadState.Loaded;
        }
        var before=new ChatPrefs{Auto=fun.Auto,Remember=fun.Remember,Online=fun.Online,QuietUntil=fun.Quiet,Generation=fun.PrefGeneration};
        bool hadOverrides=fun.HasOverrides,dirty=dirtyFun;
        CopyPreferences(next);
        if(SaveFun()||explicitKey)return true;
        CopyPreferences(before);fun.HasOverrides=hadOverrides;dirtyFun=dirty;return false;
    }
    bool StoreChat(string file,object obj){
        string scope=file=="prefs"?"密钥配置":file=="habits"?"习惯统计":"玩法设置";
        try{
            string path;
            if(testing){
#if VERIFY
                if(fixture==null)return false;
                path=Path.Combine(fixture,"whale-"+file+".bin");
#else
                return false;
#endif
            }else path=TalkFile(file);
            AtomicFile.Write(path,Seal(obj));
            health.Ok(scope);return true;
        }catch(Exception e){Fault(scope,e);return false;}
    }
}
