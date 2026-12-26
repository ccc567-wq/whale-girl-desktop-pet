using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;

internal sealed partial class Whale {
    bool existingSettings;
    Window hub;
    StackPanel rail,deck;
    Button welcome,stateKey,resumeKey,foldKey;
    System.Windows.Shapes.Path foldIcon;
    void ToggleRail(){
        if(Silent||closed)return;
        if(narrowRail){ToggleHub("menu");return;}
        HideHub();tray.Hide();
        fun.CompactRail=!fun.CompactRail;
        SaveLayout();
    }
    string sheet="";
    readonly Dictionary<string,Button> cards=new Dictionary<string,Button>();
    CommandNode commands;
    bool HubOpen{get{return hub!=null&&hub.IsVisible;}}
    double RailTop(double y,double width){return DockTop(y,width)-(localMode?WhiteBase:0);}
    static void MakePassive(Window window){
        window.ShowActivated=false;
        window.SourceInitialized+=delegate{
            var h=new WindowInteropHelper(window).Handle;
            SetStyle(h,-20,ReadStyle(h,-20)|0x08000080);
            HwndSource.FromHwnd(h).AddHook(NoActivate);
        };
    }
    static TextBlock LabelOf(string text,double size,string color,bool bold=false){
        return new TextBlock{Text=text,FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,FontFamily=uiFont};
    }
    Button Surface(UIElement child,string name,Action click,double w,double h,string color,bool dark=false){
        var box=new Border{Background=B(color),Child=child,CornerRadius=new CornerRadius(dark?11:10),Width=w,Height=h};
        var btn=Plain(box,name,click);btn.Focusable=false;btn.ToolTip=name;
        btn.MouseEnter+=delegate{box.Background=B(dark?"#38648A":"#D6EEFF");};
        btn.MouseLeave+=delegate{box.Background=B(color);};return btn;
    }
    Button RailButton(string text,string name,double width,Action click){
        var label=LabelOf(text,12,ink,true);label.HorizontalAlignment=HorizontalAlignment.Center;
        return Surface(label,name,click,width,32,text=="陪我"?"#215573":"#233D5D",true);
    }
    void InitHub(){
        if(!fun.LayoutSet){fun.Pinned=existingSettings;fun.CompactRail=true;}
        hub=new Window{Title="鲸鱼娘 · 陪我",Width=300,SizeToContent=SizeToContent.Height,ShowInTaskbar=false,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,Topmost=top,Background=Brushes.Transparent,
            ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,UseLayoutRounding=true};
        MakePassive(hub);
        hub.Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){if(!closed&&!ending){e.Cancel=true;HideHub();}};
        hub.MouseRightButtonUp+=delegate{HideHub();};
        RefreshRail();
    }
    void SaveLayout(){fun.LayoutSet=true;SaveFun();RefreshRail();}
    void SetMode(int mode){
        HideHub();
        fun.Focus=mode==2;
        prefs.QuietUntil=mode==1?DateTime.UtcNow.AddHours(1).Ticks:0;
        fun.Quiet=prefs.QuietUntil;ApplySilence();SaveFun();Publish();
    }
    void HideHub(){
        if(sheet=="authors"&&speech.IsVisible)ResumeCaption();
        if(HubOpen)hub.Hide();
        sheet="";cards.Clear();commands=null;visits.Clear();hubScroll=null;
    }
    void DismissOutside(){
        if(testing||(!HubOpen&&!tray.IsVisible)||bar.IsMouseOver)return;
        if(Mouse.LeftButton!=MouseButtonState.Pressed&&Mouse.RightButton!=MouseButtonState.Pressed)return;
        if(HubOpen&&!hub.IsMouseOver)HideHub();
        if(tray.IsVisible&&!tray.IsMouseOver)tray.Hide();
    }
    void OpenMenu(){
        if(fun.Focus||fullscreen)return;
        if(fun.Classic){HideHub();ShowMenu();}else ToggleHub("menu");
    }
    void ToggleHub(string key){
        if(HubOpen&&key==sheet)HideHub();else ShowHub(key);
    }
    void ExecuteCard(string id,bool stay=false){
        if(!active||closed||Silent)return;
        var item=Catalog().Find(id);
        if(item==null||!item.IsEnabled){RedrawHub();return;}
        if(!stay)HideHub();
        InvokeCommand(item);
        if(stay)RedrawHub();
    }
    Button Tile(string id,UIElement child,string help,Action run,double width,double height,string fill){
        var b=Surface(child,help,run,width,height,fill);b.Tag=id;cards.Add(id,b);return b;
    }
    void Row(string id,string text,Action run,string note="",bool selected=false){
        var content=new Grid{Margin=new Thickness(12,0,12,0)};
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        content.Children.Add(LabelOf(text,13,"#203E62",true));
        var end=LabelOf(note==""?"›":note,note==""?18:12,selected?"#007C70":"#537395",selected);
        end.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(end,1);end.Margin=new Thickness(6,0,0,0);content.Children.Add(end);
        var btn=Tile(id,content,text+" "+note,run,268,36,selected?"#DDF7F2":"#EDF5FC");
        btn.Margin=new Thickness(0,3,0,3);deck.Children.Add(btn);
    }
    void Pref(string id,string text=null){
        var item=commands.Find(id);
        if(item==null)return;
        string flag=item.IsCheckable?(item.IsChecked?"已开":"已关"):"";
        if(id.StartsWith("level."))flag=item.IsChecked?"当前":" ";
        Row(id,text??item.Header.ToString(),()=>ExecuteCard(id,true),flag,item.IsChecked);
    }
    void LinkPage(string key,string text,string detail=""){
        Row(key,text,()=>GoToPage(key),detail);
    }
    void Explain(string text){
        var t=LabelOf(text,12,"#506987");t.TextWrapping=TextWrapping.Wrap;t.LineHeight=20;t.Margin=new Thickness(5,5,5,8);deck.Children.Add(t);
    }
    static readonly string[] marks={"M6 17H5Q2 17 2 14V7Q2 4 5 4H19Q22 4 22 7V14Q22 17 19 17H12L6 21Z M7 9H17 M7 12.5H13",
        "M12 6Q7 3 2 5V19Q7 17 12 20Q17 17 22 19V5Q17 3 12 6V20",
        "M12 2V22 M3.34 7L20.66 17 M3.34 17L20.66 7 M9 4L12 7L15 4 M9 20L12 17L15 20 M3 10L7 9L6 5 M18 19L17 15L21 14 M3 14L7 15L6 19 M18 5L17 9L21 10",
        "M12 21S2 15 2 8.8C2 3 9 2 12 7C15 2 22 3 22 8.8Q22 14 12 21Z",
        "M5 6H10V12Q10 17 4 19M4 6V12H10 M15 6H20V12Q20 17 14 19M14 6V12H20",
        "M3 12Q10 2 17 10L22 6V18L17 14Q10 22 3 12Z M8 11V11.4 M14 8Q12 12 14 16"};
    void Home(){
        string story=writingStory?"构思中…":currentStory==null?(StoryOnline?"新故事":"故事 · 未开启"):readingStory==currentStory?"续听 "+readingPage+"/"+Pages:"听故事";
        string[] ids={"talk.chat","talk.story","talk.joke","talk.boost","talk.random","play"};
        string[] captions={"聊聊",story,"冷笑话","打打气","名言","玩一玩"};
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Rows=2};deck.Children.Add(grid);
        for(int i=0;i<6;i++){
            string id=ids[i],text=captions[i];
            var block=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse(marks[i]),Width=24,Height=24,
                Stroke=B(new[]{"#207F95","#536ABD","#287DC1","#D45B79","#8550B4","#00847B"}[i]),
                StrokeThickness=1.65,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            var t=LabelOf(text,text.Length>=6?11:12.5,"#203C62",true);
            t.Margin=new Thickness(0,5,0,0);t.HorizontalAlignment=HorizontalAlignment.Center;
            block.Children.Add(icon);block.Children.Add(t);
            var button=Tile(id,block,text,delegate{
                if(id=="play")GoToPage("play");
                else if(pendingTalk&&(id=="talk.chat"||id=="talk.story"))GoToPage("waiting");
                else if(id=="talk.story"&&currentStory==null)GoToPage("story");
                else ExecuteCard(id);
            },83,69,new[]{"#DCF5FA","#E7EEFF","#E4F3FF","#FFEDF1","#F3EDFF","#DCF7F1"}[i]);
            button.Margin=new Thickness(0,3,0,3);grid.Children.Add(button);
        }
        var foot=new DockPanel{Margin=new Thickness(3,10,3,0),LastChildFill=false};deck.Children.Add(foot);
        foreach(var k in new[]{"settings","tools"}){
            string key=k,txt=k=="tools"?"工具":"设置";
            var lab=LabelOf(txt,12,"#315784",true);lab.HorizontalAlignment=HorizontalAlignment.Center;
            var b=Tile(key,lab,txt,()=>GoToPage(key),50,32,"#EAF2FA");DockPanel.SetDock(b,Dock.Right);b.Margin=new Thickness(6,0,0,0);foot.Children.Add(b);
        }
        if(pendingTalk){
            var label=LabelOf("停止等待",12,"#904731");label.HorizontalAlignment=HorizontalAlignment.Center;
            foot.Children.Add(Tile("cancel",label,"停止等待这次回复",()=>{StopWaiting();ShowHub("home");},84,32,"#FCECE6"));
        }else if(currentStory!=null){
            var lab=LabelOf("换新故事",12,"#305F91");lab.HorizontalAlignment=HorizontalAlignment.Center;
            foot.Children.Add(Tile("story",lab,"换新故事",()=>GoToPage("story"),84,32,"#EDF6FF"));
        }else foot.Children.Add(LabelOf(localMode?"本机陪伴":"跟随 Codex",12,"#527498"));
    }
    void RenderHub(string key,double offset){
        if(sheet=="authors"&&key!="authors")ResumeCaption();
        if(key=="authors")vanish.Stop();
        tray.Hide();commands=Catalog();cards.Clear();sheet=key;
        var titles=new Dictionary<string,string>{{"home","今天想做什么？"},{"mode","陪伴状态"},{"play","玩一玩"},{"menu","快捷菜单"},
            {"boardError","目标画板"},{"settings","设置"},{"looks","外观与工具栏"},{"games","互动与声音"},{"tools","工具"},{"authors","名言 · 选人物"},
            {"help","怎么玩"},{"poses","全部动作"},{"level","自发动作频率"},{"story","新的故事"},{"waiting","稍等一下"},{"status","运行状态"},{"recovery","恢复玩法设置"},{"exit","退出鲸鱼娘？"}};
        deck=new StackPanel{Width=268};
        var header=new Grid{Height=36,Margin=new Thickness(0,0,0,6)};
        if(visits.Count>0){
            var arrow=LabelOf("‹",24,"#326087");arrow.HorizontalAlignment=HorizontalAlignment.Center;
            var prev=Tile("back",arrow,"返回",BackPage,32,32,"#EAF3FD");
            prev.HorizontalAlignment=HorizontalAlignment.Left;header.Children.Add(prev);
        }
        var title=LabelOf(titles[key],15.5,"#17385B",true);title.Margin=new Thickness(header.Children.Count==0?4:41,0,0,0);
        header.Children.Add(title);
        var cross=LabelOf("×",18,"#466A8C");cross.HorizontalAlignment=HorizontalAlignment.Center;
        var close=Tile("close",cross,"收起",HideHub,32,32,"#EAF3FD");close.HorizontalAlignment=HorizontalAlignment.Right;
        header.Children.Add(close);
        switch(key){
        case "menu":
            Row("wall.next","换一张壁纸",()=>ExecuteCard("wall.next"),"↻");
            Row("wall.favorite","收藏当前壁纸",()=>ExecuteCard("wall.favorite"),"♡");
            Row("wall.folder","打开收藏夹",()=>ExecuteCard("wall.folder"),"壁纸");
            LinkPage("home","陪我",pendingTalk?"正在准备":"");LinkPage("play","玩一玩");
            if(bell.Visibility!=Visibility.Visible)Row("inbox","最近对话",ToggleInbox,inboxStale?"待刷新":badge.Text==""?"查看":badge.Text+" 未读");
            LinkPage("tools","工具");LinkPage("mode","陪伴状态",Muted?"安静":"正常");LinkPage("settings","设置");break;
        case "home":
            Home();
            if(lastNotice!=""&&Now-noticeAt<20000)Explain(lastNotice);
            break;
        case "status":StatusPage();break;
        case "recovery":RecoveryPage();break;
        case "exit":ExitPage();break;
        case "waiting":
            if(pendingTalk){
                Explain(writingStory?"我还在写故事。你可以先看本地短笺，写好后在「陪我」里打开。":"正在准备回复。你可以停止等待，或点播一条本地短笺。");
                Row("talk.joke","先听个冷笑话",()=>ExecuteCard("talk.joke"),"本机");
                Row("cancel","停止等待",()=>{StopWaiting();ShowHub("home");});
                Explain("停止等待会取消本机请求。已发送的请求仍可能计费。");
            }else{Explain("没有等待中的回复。");Row("home","回到陪我",()=>ShowHub("home"));}
            break;
        case "story":
            Explain(StoryOnline?"新故事由 DeepSeek 联网创作，可能产生 API 费用。翻页和续听都在本机完成。":"故事还没开启。你可以在搭话设置里开启在线服务并配置密钥。新故事会联网，可能产生 API 费用。");
            if(StoryOnline){string cmd=currentStory==null?"talk.story":"talk.new";Row("write","开始写新故事",()=>ExecuteCard(cmd),"联网",true);}
            else Row("talk.options","搭话与隐私",()=>ExecuteCard("talk.options"));
            break;
        case "mode":
            Row("normal","正常",()=>SetMode(0),Muted?"恢复陪伴":"当前",!Muted);
            Row("quiet","安静一小时",()=>SetMode(1),Muted?"重新计时":"可手动点播",Muted);
            Row("focus","专注",()=>SetMode(2),"保留语音提示和恢复");
            Explain("安静时暂停主动搭话、自发动画和声音，仍可点播。专注时只留语音提示和恢复按钮，故事页码会保留。");break;
        case "play":
            if(!playful)Row("core.play","互动已关闭",()=>ExecuteCard("core.play",true),"点击开启",true);
            else{
                art.PrepareToys(true);
                bool ok=modules.Enabled("fishball"),wood=modules.Enabled("woodfish");
                if(ok)Row("fun.fishball","甩出弹球",()=>ExecuteCard("fun.fishball"),"大肥鱼",true);
                else Row("fun.ballEnabled","弹球已关闭",()=>ExecuteCard("fun.ballEnabled",true),"点击开启");
                Row("fun.woodfish",wood?"收起木鱼":"敲木鱼",()=>ExecuteCard("fun.woodfish"),wood?"点一下敲 · 拖动移位":"白饭祈愿",wood);
                Row("pose.Fish","变成鱼",()=>ExecuteCard("pose.Fish"));
                LinkPage("poses","全部动作");}
            LinkPage("help","怎么玩");break;
        case "poses":
            for(int i=0;i<choices.Length;i++){
                if(choices[i]==Pose.Fish)continue;
                string id="pose."+choices[i];Row(id,names[i],()=>ExecuteCard(id),hints[i]);
            }break;
        case "help":
            if(!localMode)Explain("跟随时请用「全部动作」点播。关闭「外观与工具栏」中的跟随后，可以直接对鲸鱼娘使用手势。");
            var map=new Canvas{Width=268,Height=156};
            Put(map,new Image{Source=art.Still(false),Width=140,Height=152},0,2);
            for(int j=0;j<3;j++){
                double spot=new[]{23d,82d,105d}[j];
                Put(map,new System.Windows.Shapes.Ellipse{Width=9,Height=9,Fill=B("#00A799"),Stroke=Brushes.White,StrokeThickness=1.5},66,spot-4);
                Put(map,new System.Windows.Shapes.Line{X1=0,X2=66,Y1=0,Y2=0,Stroke=B("#239B9E"),StrokeThickness=1.4},75,spot);
                Put(map,LabelOf(new[]{"头顶 · 横抚","领结 · 听故事","围裙 · 变成鱼"}[j],12,"#234E74",true),146,spot-9);
            }
            deck.Children.Add(map);
            Explain("左键拖动角色。右键轻拽呆毛会回弹，继续上拉就能提起她。\n右键按住围裙，等箭头亮起再横向甩出。原地松开就取消。");break;
        case "authors":
            Row("talk.random","全部随机",()=>ExecuteCard("talk.random"),quoteAuthor==null?"当前":"90 条",quoteAuthor==null);
            foreach(string author in quoteShelf.Select(q=>q[0]).Distinct()){
                string id="talk.quote."+author;Row(id,author,()=>ExecuteCard(id),author==quoteAuthor?"当前":"10 条",author==quoteAuthor);
            }break;
        case "boardError":
            Explain("暂时无法打开画板。若独立画板正在启动，请稍后再试。");
            Row("tool.board","重新打开",OpenBoard);break;
        case "tools":
            Row("tool.board","工作",OpenBoard,"目标画板");
            Row("tool.netpanel","网络维护",()=>ExecuteCard("tool.netpanel"),"国内 / 国外",true);
            Row("tool.net","打开 v2rayN",()=>ExecuteCard("tool.net"),"主窗口");
            Row("tool.task","任务管理器",()=>ExecuteCard("tool.task"),"Argus");
            Row("wall.next","换一张壁纸",()=>ExecuteCard("wall.next"),"换图");
            Row("wall.favorite","收藏当前壁纸",()=>ExecuteCard("wall.favorite"),"原图");
            Row("wall.folder","打开收藏夹",()=>ExecuteCard("wall.folder"),"壁纸");
            Pref("ui.wallpaper");Pref("ui.pin");break;
        case "settings":
            LinkPage("looks","外观与工具栏");LinkPage("games","互动与声音");
            Row("talk.options","搭话与隐私",()=>ExecuteCard("talk.options"),prefs.Online?"联网":"本机");
            Pref("ui.classic");
            LinkPage("status","运行状态",HealthSummary);break;
        case "looks":
            Pref("core.top");Pref("core.light");Pref("core.follow");
            Pref("ui.wallpaper");Pref("ui.pin");
            Explain("点工具栏右端的双箭头，展开后可换壁纸、收藏原图。右键点工具栏可打开收藏夹。");
            Explain("本机陪伴支持拖动和右键互动。开启跟随后，工具栏按 Codex 角色的位置移动。角色关闭时自动回到本机。");
            Explain("先点输入框，再点麦克风开始微信语音输入，再点一次结束。桌宠运行时会自动收起微信输入法悬浮状态栏。");break;
        case "games":
            Pref("core.play");Pref("fun.sound");LinkPage("level","自发动作频率",new[]{"关闭","自然","活泼","整活"}[fun.Level]);
            foreach(var e in modules.All){
                string id=e.Item.Id;if(id=="woodfish")continue;
                if(id=="fishball")Pref("fun.ballEnabled","允许弹球");else Pref("fun."+id);
            }break;
        case "level":
            for(int j=0;j<4;j++)Pref("level."+j,new[]{"关闭","自然","活泼","整活"}[j]);
            Explain("这里只调整自发动作。主动搭话在「搭话与隐私」中单独设置。");break;
        }
        var stack=new StackPanel();stack.Children.Add(header);
        deck.Measure(new Size(268,double.PositiveInfinity));
        double height=Math.Min(470,deck.DesiredSize.Height);
        var scroll=hubScroll=new ScrollViewer{MaxHeight=height,Content=deck};
        ScrollStyle(scroll);stack.Children.Add(scroll);
        // Width reserves a thumb even when only the compact viewport needs it.
        double width=314;
        var skin=new Border{Background=new LinearGradientBrush(B("#FFFFFF").Color,B("#F3F8FF").Color,90),
            BorderBrush=B("#95BEDC"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),
            Padding=new Thickness(14,11,14,12),Child=stack};
        hub.Content=skin;
        FitPopup(hub,skin,scroll,width,Math.Ceiling(height)+68,67);
        if(!HubOpen)hub.Show();
        hub.UpdateLayout();
        if(offset>0){scroll.ScrollToVerticalOffset(offset);hub.UpdateLayout();}
        if(top)SetWindowPos(new WindowInteropHelper(hub).Handle,new IntPtr(-1),0,0,0,0,0x13);
    }
}
