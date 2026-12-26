using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

internal sealed partial class Whale {
    // The stored layout and its presentation on a particular display are independent.
    // Always keep work, voice and access to the companion. Never persist a temporary fit.
    bool narrowRail,railFits;
    double lastRailRoom;
    int railState=-1;
    void RefreshRail(){
        if(closed||ending)return;
        if(lastNotice!=""&&Now-noticeAt>=20000&&welcome.ToolTip as string!="打开陪我")welcome.ToolTip="打开陪我";
        double before=bar.Width;
        FitRail(areaCache.Width>0?areaCache.Width:SystemParameters.WorkArea.Width);
        if(active&&bar.IsVisible&&Math.Abs(before-bar.Width)>.01)Place(petX,petY);
    }
    void FitRail(double width){
        double room=Math.Max(1,Math.Floor(width)-5);
        int minutes=Muted?Math.Max(1,(int)Math.Ceiling((prefs.QuietUntil-DateTime.UtcNow.Ticks)/(double)TimeSpan.TicksPerMinute)):0;
        int mode=(minutes<<6)|(fun.Focus?1:0)|(fun.CompactRail?2:0)|(fun.Pinned?4:0)|(fun.HideWallpaper?8:0);
        if(railFits&&lastRailRoom==room&&railState==mode)return;
        lastRailRoom=room;railState=mode;railFits=true;
        var stateText=(TextBlock)((Border)stateKey.Content).Child;
        stateText.Text=minutes>0?"安静 "+minutes+"分":"正常  ▾";
        stateText.Foreground=B(minutes>0?amber:mint);
        AutomationProperties.SetName(stateKey,minutes>0?"安静还剩 "+minutes+" 分钟，选择陪伴状态":"正常，选择陪伴状态");
        bool pin=fun.Pinned,brief=fun.CompactRail,wall=!fun.HideWallpaper,icons=false;
        bool status=true,messages=true;
        double wanted;
        while(true){
            WallSize(icons);
            foreach(UIElement child in rail.Children){
                bool show=child==voiceKey||(fun.Focus?child==resumeKey:
                    child==foldKey||child==welcome||child==actions[0]||
                    !brief&&(wall&&(child==nextWallKey||child==saveWallKey)||status&&child==stateKey||messages&&child==bell||pin&&(child==actions[1]||child==actions[2])));
                child.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            }
            rail.InvalidateMeasure();rail.Measure(new Size(double.PositiveInfinity,32));
            wanted=10+Math.Ceiling(rail.DesiredSize.Width);
            if(wanted<=room||brief||fun.Focus)break;
            if(pin)pin=false;
            else if(wall&&!icons)icons=true;
            // The wallpaper pair is the main reason to unfold. Move the status
            // and inbox to the existing menu before giving up either button.
            else if(status)status=false;
            else if(wall&&messages)messages=false;
            else brief=true;
        }
        // A pair of 34 DIP icon keys (or the 72 DIP inbox) plus side margins.
        // If even that row cannot fit, the first click should open More directly.
        narrowRail=brief&&!fun.Focus&&(!fun.CompactRail||room<wanted+(wall?72:74));
        string tip=narrowRail?"当前屏幕较窄，打开更多功能":brief?(fun.HideWallpaper?"展开工具栏":"展开工具栏 · 换壁纸和收藏"):"收起工具栏";
        if(!brief&&!fun.Focus){
            if(!status)tip+=messages?" · 右键切换陪伴状态":" · 右键可查看消息和陪伴状态";
            else if(pin!=fun.Pinned)tip+="（部分固定工具已临时收起）";
        }
        foldKey.ToolTip=tip;AutomationProperties.SetName(foldKey,tip);
        foldIcon.Data=Geometry.Parse(narrowRail?"M1,6 L2,6 M6,6 L7,6 M11,6 L12,6":
            brief?"M1,1 L6,6 1,11 M7,1 L12,6 7,11":"M6,1 L1,6 6,11 M12,1 L7,6 12,11");
        double size=Math.Min(1,room/wanted);
        var body=(Border)bar.Content;
        body.LayoutTransform=size<1?(Transform)new ScaleTransform(size,size):Transform.Identity;
        bar.Width=Math.Min(room,wanted);bar.Height=Math.Ceiling(42*size);
    }
}
