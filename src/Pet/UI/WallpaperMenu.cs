using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

internal sealed partial class Whale {
    Button nextWallKey,saveWallKey;
    TextBlock nextWallLabel,saveWallLabel;
    const string NextTip="换一张壁纸 · 按每日壁纸的联网偏好取图";
    const string SaveTip="收藏当前壁纸 · 保存原图并更新推荐偏好";
    bool wallpaperPending,savingWall;
    double wallAfter,savedAfter;
    readonly Slot wallFeedback=new Slot{Interval=TimeSpan.FromSeconds(4)};
    enum WallPhase{Idle,Pending,Success,Failed}
    // Each status is recognizable without a label or relying on color when an expanded rail fits only icons.
    sealed class WallpaperIndicator:Canvas {
        readonly bool save;
        readonly System.Windows.Shapes.Path symbol;
        readonly System.Windows.Shapes.Ellipse sun;
        internal WallPhase Phase{get;private set;}
        static readonly Geometry heart=ShapeOf("M8,14 Q1,9 1,5 C1,0.6 6.1,0.4 8,4 C10,0.4 15,0.6 15,5 Q15,9 8,14 Z");
        static readonly Geometry scene=ShapeOf("M3,1.5 H13 Q15,1.5 15,3.5 V12.5 Q15,14.5 13,14.5 H3 Q1,14.5 1,12.5 V3.5 Q1,1.5 3,1.5 Z M1,11.5 L5.5,7 9,10.5 11,8.5 15,12.5");
        static readonly Geometry pending=ShapeOf("M8,1 A7,7 0 1 0 8.01,1 M8,4 V8 L11,10");
        static readonly Geometry check=ShapeOf("M1.5,8.5 L6,13 14.5,3.5");
        static readonly Geometry warning=ShapeOf("M8,1 A7,7 0 1 0 8.01,1 M8,4 V8 M8,11.5 L8,11.7");
        public WallpaperIndicator(bool favorite){
            save=favorite;Width=Height=16;
            symbol=Put(this,new System.Windows.Shapes.Path{StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,
                StrokeEndLineCap=PenLineCap.Round,StrokeThickness=1.6},0,0);
            sun=Put(this,new System.Windows.Shapes.Ellipse{Fill=B("#FFE199"),Width=2.8,Height=2.8},9.5,3.6);
            Set(WallPhase.Idle);
        }
        public void Set(WallPhase phase){
            Phase=phase;
            sun.Visibility=phase==WallPhase.Idle&&!save?Visibility.Visible:Visibility.Collapsed;
            symbol.Data=phase==WallPhase.Pending?pending:phase==WallPhase.Failed?warning:save?heart:phase==WallPhase.Success?check:scene;
            symbol.Fill=save&&phase==WallPhase.Success?B(pink):null;
            symbol.Stroke=B(phase==WallPhase.Pending||phase==WallPhase.Failed?amber:save?pink:phase==WallPhase.Success?mint:"#A3E3FF");
        }
    }
    WallpaperIndicator nextIndicator,saveIndicator;
    Button WallpaperKey(bool save,out TextBlock label){
        var strip=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center};
        var icon=new WallpaperIndicator(save);
        if(save)saveIndicator=icon;else nextIndicator=icon;
        strip.Children.Add(icon);
        label=LabelOf(save?"收藏":"换壁纸",12,ink,true);label.Margin=new Thickness(4,0,0,0);
        strip.Children.Add(label);
        return Surface(strip,save?SaveTip:NextTip,()=>ExecuteCard(save?"wall.favorite":"wall.next"),save?57:69,32,
            "#0013273A",true);
    }
    void AddWallpaperKeys(StackPanel row){
        nextWallKey=WallpaperKey(false,out nextWallLabel);saveWallKey=WallpaperKey(true,out saveWallLabel);
        row.Children.Add(nextWallKey);row.Children.Add(saveWallKey);
        wallFeedback.Tick+=ResetWallpaperKeys;
    }
    void WallSize(bool icons){
        nextWallLabel.Visibility=saveWallLabel.Visibility=icons?Visibility.Collapsed:Visibility.Visible;
        // Size the immediate child of the rail too. The nested presenter may still
        // have a cached DesiredSize until WPF processes the next layout pass.
        nextWallKey.Width=((Border)nextWallKey.Content).Width=icons?34:69;
        saveWallKey.Width=((Border)saveWallKey.Content).Width=icons?34:57;
    }
    void WallStatus(bool save,string text,string hint,WallPhase phase){
        Button b=save?saveWallKey:nextWallKey;
        TextBlock label=save?saveWallLabel:nextWallLabel;
        label.Text=text;
        label.Foreground=B(phase==WallPhase.Idle?ink:phase==WallPhase.Success?mint:amber);
        (save?saveIndicator:nextIndicator).Set(phase);
        b.ToolTip=hint;AutomationProperties.SetName(b,hint);
    }
    void ResetWallpaperKeys(){
        wallFeedback.Stop();
        WallStatus(false,"换壁纸",NextTip,WallPhase.Idle);WallStatus(true,"收藏",SaveTip,WallPhase.Idle);
    }
#if VERIFY
    Func<bool,Task<int>> wallpaperTest;
    string openedFavorites;
#endif
    void OpenFavorites(){
        if(closed||ending||!active||Silent)return;
        HideHub();tray.Hide();
#if VERIFY
        if(testing){openedFavorites=WallpaperService.Favorites;return;}
#endif
        try{
            string folder=WallpaperService.Favorites;
            if(!Directory.Exists(folder)){NotifyUser("还没有收藏夹。先收藏一张图库壁纸吧。");return;}
            using(Process.Start(new ProcessStartInfo(folder){UseShellExecute=true,Verb="open"})){}
        }catch(Exception){NotifyUser("暂时打不开收藏夹，请检查目录。");}
    }
    Task<int> RunWallpaper(bool save){
#if VERIFY
        if(testing){
            if(wallpaperTest==null)throw new InvalidOperationException("未提供壁纸样本");
            return wallpaperTest(save);
        }
#endif
        return WallpaperService.Run(WallpaperService.Folder,save);
    }
    async void WallpaperAction(bool favorite){
        if(ending||closed||!active||Silent)return;
        if(wallpaperPending){NotifyUser(savingWall?"正在保存原图，请稍等。":"正在换图，换好后再收藏吧。");return;}
        if(Now<(favorite?savedAfter:wallAfter))return;
        HideHub();tray.Hide();
        wallpaperPending=true;savingWall=favorite;ResetWallpaperKeys();
        WallStatus(favorite,favorite?"保存":"换图中",favorite?"正在收藏原图":"正在换壁纸，稍等一下",WallPhase.Pending);
        int code=-1;
        string message;
        using(var delay=new CancellationTokenSource()){
            try{
                var work=RunWallpaper(favorite);
                if(!favorite&&await Task.WhenAny(work,Task.Delay(1400,delay.Token))!=work)
                    NotifyUser("正在找新壁纸，换好后会告诉你。");
                code=await work;
                message=WallpaperService.Message(code,favorite);
            }catch(FileNotFoundException){message="找不到每日壁纸工具，请检查安装目录。";}
            catch(TimeoutException){message="壁纸工具还没返回结果，请稍后再看。";}
            catch(Exception){message="每日壁纸工具暂时不可用。";}
            finally{delay.Cancel();wallpaperPending=false;}
        }
        if(ending||closed||Dispatcher.HasShutdownStarted)return;
        if(favorite)savedAfter=Now+600;else{wallAfter=Now+750;if(code==0||code==9)savedAfter=0;}
        bool ok=code==0||code==6;
        string tag=ok?(favorite?"已存":"已切换"):code==9?"已换图":code==2?"忙碌":code==3?"无新图":favorite?"未存":"未更换";
        WallStatus(favorite,tag,message,ok?WallPhase.Success:WallPhase.Failed);
        wallFeedback.Start();NotifyUser(message);
    }
}
