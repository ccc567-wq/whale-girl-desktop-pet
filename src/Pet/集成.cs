using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Net;
using System.Runtime.InteropServices;
using Shape=System.Windows.Shapes;

internal sealed partial class Whale {
    bool dragging,ready,active;
    Window bar;
    Button[] actions=new Button[3];
    Border[] buttons=new Border[3];
    string[] labels={"工作","网络","任务"};
    const int NetworkPanel=3;
    readonly string[] paths={null,null,Path.Combine(InstallPaths.Output,@"Argus\argus.exe"),
        Path.Combine(InstallPaths.Output,@"Network\v2rayn-network-panel.exe")};
    string checkedPath="";
    Slot sync=new Slot();
    DateTime lastConfig;
    long positionEpoch;
    double petX,petY,scaleX=1,scaleY=1;

    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr win);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int id);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    bool ending;
    void KeepWithPet(object sender,System.ComponentModel.CancelEventArgs e){
        if(ending||closed||Dispatcher.HasShutdownStarted)return;
        e.Cancel=true;
    }
    double launchAfter,clientAfter;
    void Launch(int i){
        // The client is only an explicit tool. The rail opens the maintenance panel.
        if(i==1){
            if(!testing&&Now<clientAfter)return;
            clientAfter=Now+700;
            OpenClient();return;
        }
        string path=paths[i];
        if(testing){checkedPath=File.Exists(path)?path:"missing";return;}
        if(Now<launchAfter)return;
        launchAfter=Now+900;
        try{
            if(!File.Exists(path))throw new FileNotFoundException();
            using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){
                WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false})){}
        }catch(Exception ex){
            NotifyUser((i==NetworkPanel?"网络面板":"Argus")+(ex is FileNotFoundException?" 文件未找到":" 未能打开，请检查权限"));
        }
    }
    void ColorButtons(){
        for(int i=0;i<3;i++)buttons[i].Background=B(buttons[i].IsMouseOver?"#335265":"#0013273A");
    }
    void BuildBar(){
        rail=new StackPanel{Orientation=Orientation.Horizontal};
        var row=rail;
        welcome=RailButton("陪我","打开陪我",50,()=>ToggleHub("home"));
        row.Children.Add(welcome);
        string[] glyphs={"M4,4 V2 Q4,1 5,1 H9 Q10,1 10,2 V4 M2,4 H12 Q14,4 14,6 V12 Q14,14 12,14 H2 Q0,14 0,12 V6 Q0,4 2,4 Z M0,7 Q7,11 14,7 M7,8 V10","M0,4 Q7,-2 14,4 M3,7 Q7,3 11,7 M5.5,10 Q7,8.5 8.5,10 M7,12 L7.2,12","M1,12 V6 M6,12 V1 M11,12 V4 M0,14 H13"};
        string[] tips={"工作 · 打开目标画板","网络 · 国内直连 / 国外代理","打开 Argus 任务管理器"};
        for(int n=0;n<3;n++){
            int i=n;var c=new Canvas{Width=53,Height=32};
            Glyph(c,glyphs[i],5,9,new[]{mint,blue,"#D5C1FF"}[i]);
            Txt(c,labels[i],23,7,12,ink,30,false,true);
            var btn=new Border{Child=c,ToolTip=tips[i],Cursor=Cursors.Hand,CornerRadius=new CornerRadius(10)};
            var action=Plain(btn,tips[i],delegate{HideHub();tray.Hide();if(i==0)OpenBoard();else Launch(i==1?NetworkPanel:i);});
            action.ToolTip=tips[i];btn.MouseEnter+=delegate{ColorButtons();};btn.MouseLeave+=delegate{ColorButtons();};
            actions[i]=action;buttons[i]=btn;row.Children.Add(action);
        }
        AddWallpaperKeys(row);
        voiceKey=VoiceButton();row.Children.Add(voiceKey);
        BuildInbox(row);
        stateKey=RailButton("正常","选择陪伴状态",67,()=>ToggleHub("mode"));
        resumeKey=RailButton("专注中  ·  恢复陪伴","恢复陪伴",146,()=>SetMode(0));
        row.Children.Add(stateKey);row.Children.Add(resumeKey);
        foldIcon=new Shape.Path{Stroke=B("#BCF0F3"),StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        foldKey=Surface(foldIcon,"收起工具栏",ToggleRail,34,32,"#283F51",true);
        row.Children.Add(foldKey);
        foreach(FrameworkElement tool in row.Children)tool.Margin=new Thickness(1,0,1,0);
        bar=new Window{Title="鲸鱼娘工具栏",Width=276,Height=42,Topmost=top,WindowStyle=WindowStyle.None,AllowsTransparency=true,
            ShowActivated=false,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,UseLayoutRounding=true,
            WindowStartupLocation=WindowStartupLocation.Manual,
            Content=new Border{Background=B("#FB132739"),BorderBrush=B("#956B899E"),BorderThickness=new Thickness(1),Padding=new Thickness(4),
            CornerRadius=new CornerRadius(15),Child=row}};
        WatchDisplays();MakePassive(bar);MakePassive(tray);
        bar.IsVisibleChanged+=delegate{if(!bar.IsVisible)HideHub();};
        bar.MouseRightButtonUp+=delegate{OpenMenu();};
        bar.Closing+=KeepWithPet;
        Application.Current.SessionEnding+=delegate{ending=true;};
        ColorButtons();
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int cx,int cy,uint flags);
    readonly RefreshJob tracking=new RefreshJob("桌宠同步");
    sealed class NativeSample{
        internal DateTime Config;
        internal double Width;
        internal bool Running;
        internal double[] Position;
    }
    NativeSample ReadNative(int sessionId,bool simulation,DateTime last,double width,bool fresh){
        var sample=new NativeSample{Config=last,Width=width};
        if(!CodexEnabled)return sample;
        try{
            string cfg=Path.Combine(home,"config.toml");
            if(File.Exists(cfg)){
                DateTime date=File.GetLastWriteTimeUtc(cfg);
                if(last!=date){
                    foreach(string line in File.ReadLines(cfg)){
                        var m=System.Text.RegularExpressions.Regex.Match(line,@"^\s*avatar-overlay-mascot-width-px\s*=\s*(\d+)");
                        int size;
                        if(m.Success&&int.TryParse(m.Groups[1].Value,out size)){
                            sample.Width=Math.Max(80,Math.Min(224,size));break;
                        }
                    }
                    sample.Config=date;
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        if(!simulation)sample.Running=clientPresence.Running(sessionId);
        if(sample.Running||simulation)sample.Position=Location(fresh);
        return sample;
    }
    double localWidth;
    void Track(){
        if(!ready||closed||ending||(testing&&!bootTest))return;
        RefreshInbox();
        if(tracking.Running||FollowBusy)return;
        if(!CodexEnabled||!fun.Follow){if(!localMode)Fallback(null);return;}
        long stamp=positionEpoch;
        DateTime cfg=lastConfig;double width=lastNativeWidth;bool simulation=bootTest;
        tracking.Start(this,()=>Task.Run(()=>ReadNative(session,simulation,cfg,width,false)),sample=>{
            if(!AcceptPosition(stamp,sample.Position,sample.Running,sample.Width))return;
            lastNativeWidth=sample.Width;lastConfig=sample.Config;
            var interval=TimeSpan.FromMilliseconds(localMode?1200:400);
            if(sync.Interval!=interval)sync.Interval=interval;
        });
    }
    double lastNativeWidth=141;
    static int SessionId(){
        using(var process=System.Diagnostics.Process.GetCurrentProcess())return process.SessionId;
    }
    readonly int session=SessionId();
    void ApplyPetState(bool open,double x,double y){
        if(active&&!open)CancelTalk();
        LeaveLocal();active=open;ReactionState();
        if(!active){
            if(speech.IsVisible)InterruptCaption();
            StopSurf();LightState();tray.Hide();if(bar.IsVisible)bar.Hide();
            anchor=null;DisarmRight();return;
        }
        if(!prayerInput)Place(x,y);
        SyncSurfaces();
        if(!fullscreen)RefreshInbox();
    }

    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr GetCapture();


    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int l,t,r,b;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds box);
}
