using System;
using System.Globalization;
using System.IO;
using System.Windows;

internal sealed partial class Whale {
    // Read only the three surviving flags from old installations. Never write the v1 file.
    sealed class Appearance {
        public bool Top,Light,Play;
        static bool Flag(string s){return s=="on"||s=="off";}
        public static Appearance Parse(string[] lines){
            if(lines==null)return null;
            if(lines.Length==4&&lines[0]=="companion-v2"&&Flag(lines[1])&&Flag(lines[2])&&Flag(lines[3]))
                return new Appearance{Top=lines[1]=="on",Light=lines[2]=="on",Play=lines[3]=="on"};
            if(lines.Length>=7&&lines.Length<=11&&(lines[3]=="1"||lines[3]=="0")&&Flag(lines[6])&&
                (lines.Length<11||Flag(lines[10])))
                return new Appearance{Top=lines[3]=="1",Light=lines[6]=="on",Play=lines.Length<11||lines[10]=="on"};
            return null;
        }
        public static Appearance Load(string path){
            try{return Parse(AtomicFile.Lines(path));}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
    }
    bool safeToRotate,appearancePending,positionPending;
    double retrySettings;
    Point? localHome;
    string PositionFile{get{return Path.Combine(Path.GetDirectoryName(settings),"local-position-v1.txt");}}
    static Point? ParsePosition(string[] f){
        double x,y;
        if(f==null||f.Length!=2||!double.TryParse(f[0],NumberStyles.Float,ci,out x)||
           !double.TryParse(f[1],NumberStyles.Float,ci,out y)||!(Math.Abs(x)<100000&&Math.Abs(y)<100000))return null;
        return new Point(x,y);
    }
    bool OwnsSettings{
        get{
#if VERIFY
            return testing&&appearanceTestActive&&fixture!=null&&testRoot!=null&&
                Path.GetDirectoryName(fixture)==testRoot&&Path.GetDirectoryName(Path.GetFullPath(settings))==fixture;
#else
            return !testing;
#endif
        }
    }
    void ReadSettings(){
        if(!OwnsSettings)return;
        try{localHome=ParsePosition(AtomicFile.Lines(PositionFile));}catch(IOException){}catch(UnauthorizedAccessException){}
        var p=Appearance.Load(settings);
        safeToRotate=p!=null;
        if(p==null)p=Appearance.Load(settings+".bak");
        if(p==null){
            string legacy=Path.Combine(Path.GetDirectoryName(settings),"panel-v1.txt");
            p=Appearance.Load(legacy)??Appearance.Load(legacy+".bak");
        }
        if(p==null)return;
        existingSettings=true;shimmer=p.Light;playful=p.Play;top=p.Top;
    }
    void SaveAppearance(){
        if(!OwnsSettings)return;
        try{
            string[] lines={"companion-v2",top?"on":"off",shimmer?"on":"off",playful?"on":"off"};
            string backup=safeToRotate?settings+".bak":settings+".unreadable";
            AtomicFile.Text(settings,lines,backup);
            appearancePending=false;safeToRotate=true;health.Ok("外观设置");
        }catch(Exception e){appearancePending=true;retrySettings=Now+12000;Fault("外观设置",e);}
    }
    void RememberLocal(){
        if(!localMode||closed||!active)return;
        localHome=new Point(petX,petY);
        SaveLocal();
    }
    void SaveLocal(){
        if(!OwnsSettings||!localHome.HasValue)return;
        try{
            Point pos=localHome.Value;
            AtomicFile.Text(PositionFile,new[]{pos.X.ToString("R",ci),pos.Y.ToString("R",ci)});
            positionPending=false;health.Ok("本机位置");
        }catch(Exception e){positionPending=true;retrySettings=Now+12000;Fault("本机位置",e);}
    }
    void RetrySettings(){
        if(Now<retrySettings||dragging||closed)return;
        if(appearancePending)SaveAppearance();
        if(positionPending)SaveLocal();
    }
}
