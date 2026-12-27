using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

internal sealed partial class Whale {
    static TextBlock HintText(string text){
        return new TextBlock{Text=text,FontSize=12.5,TextWrapping=TextWrapping.Wrap,Foreground=B("#526678"),
            LineHeight=20,Margin=new Thickness(0,4,0,1)};
    }
    static StackPanel PreferenceBlock(StackPanel parent,string title){
        var panel=new StackPanel();
        parent.Children.Add(new Border{CornerRadius=new CornerRadius(12),Background=Brushes.White,BorderBrush=B("#DEE7E9"),
            BorderThickness=new Thickness(1),Padding=new Thickness(15,11,15,12),Margin=new Thickness(0,10,0,0),Child=panel});
        panel.Children.Add(LabelOf(title,15,"#183E61",true));
        return panel;
    }
    // Each setting keeps native keyboard navigation and UI Automation support.
    // Destructive, one-time changes stay as checkboxes beside the Save button.
    static class SettingSkin {
        internal static readonly ControlTemplate Toggle=MakeToggle(),Action=MakeAction();
        static void On(ControlTemplate t,DependencyProperty state,string target,DependencyProperty key,object value){
            var trigger=new Trigger{Property=state,Value=true};
            trigger.Setters.Add(new Setter(key,value,target));t.Triggers.Add(trigger);
        }
        static ControlTemplate MakeToggle(){
            var line=new FrameworkElementFactory(typeof(DockPanel),"line");
            line.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
            var track=new FrameworkElementFactory(typeof(Border),"track");
            track.SetValue(DockPanel.DockProperty,Dock.Right);
            track.SetValue(FrameworkElement.WidthProperty,32d);track.SetValue(FrameworkElement.HeightProperty,19d);
            track.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
            track.SetValue(Border.BackgroundProperty,B("#788B99"));
            track.SetValue(Border.PaddingProperty,new Thickness(2));
            track.SetValue(FrameworkElement.MarginProperty,new Thickness(10,2,0,2));
            var dot=new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse),"dot");
            dot.SetValue(System.Windows.Shapes.Shape.FillProperty,Brushes.White);dot.SetValue(FrameworkElement.WidthProperty,15d);
            dot.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
            track.AppendChild(dot);line.AppendChild(track);
            var title=new FrameworkElementFactory(typeof(ContentPresenter));
            title.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);line.AppendChild(title);
            var style=new ControlTemplate(typeof(CheckBox)){VisualTree=line};
            On(style,CheckBox.IsCheckedProperty,"track",Border.BackgroundProperty,B("#007567"));
            On(style,CheckBox.IsCheckedProperty,"dot",FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right);
            On(style,UIElement.IsMouseOverProperty,"track",UIElement.OpacityProperty,.83);
            On(style,UIElement.IsKeyboardFocusedProperty,"line",Panel.BackgroundProperty,B("#DCEFFB"));
            return style;
        }
        static ControlTemplate MakeAction(){
            var root=new FrameworkElementFactory(typeof(Border),"frame");
            root.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
            root.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            root.SetValue(Border.BorderThicknessProperty,new Thickness(2));
            var item=new FrameworkElementFactory(typeof(ContentPresenter));
            item.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            item.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            root.AppendChild(item);
            var style=new ControlTemplate(typeof(Button)){VisualTree=root};
            On(style,UIElement.IsMouseOverProperty,"frame",UIElement.OpacityProperty,.88);
            On(style,Button.IsPressedProperty,"frame",UIElement.OpacityProperty,.7);
            On(style,UIElement.IsKeyboardFocusedProperty,"frame",Border.BorderBrushProperty,B("#1582D4"));
            return style;
        }
    }
    static CheckBox Preference(StackPanel parent,string name,string title,bool? value=null){
        var box=new CheckBox{Name=name,Content=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,FontSize=13.5},
            VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(5,2,0,2),Foreground=B("#193E60"),
            IsChecked=value==true,Margin=new Thickness(0,6,0,0),MinHeight=26,Cursor=System.Windows.Input.Cursors.Hand};
        if(value.HasValue){
            box.Template=SettingSkin.Toggle;
            box.IsEnabledChanged+=delegate{box.Opacity=box.IsEnabled?1:.55;};
        }
        AutomationProperties.SetName(box,title);
        parent.Children.Add(box);
        return box;
    }
    static Button SettingAction(string label,bool primary){
        var b=new Button{Content=label,MinWidth=88,Height=36,FontWeight=FontWeights.SemiBold,
            Cursor=System.Windows.Input.Cursors.Hand,Margin=new Thickness(8,0,0,0),IsDefault=primary,IsCancel=!primary,
            Foreground=primary?Brushes.White:B("#305779"),Background=B(primary?"#105F5D":"#E1EBEE"),BorderThickness=new Thickness(0)};
        b.Template=SettingSkin.Action;
        AutomationProperties.SetName(b,label);
        return b;
    }
    void ShowTalkSettings(){
        if(options!=null){if(options.WindowState==WindowState.Minimized)options.WindowState=WindowState.Normal;options.Activate();return;}
        if(closed||ending||fullscreen)return;
        Rect area=areaCache.Width>=300?areaCache:SystemParameters.WorkArea;
        var stack=new StackPanel{Margin=new Thickness(20,17,20,16)};
        var scroll=new ScrollViewer{Background=B("#F3F6F7"),Content=stack};ScrollStyle(scroll);
        var win=options=new Window{Title="鲸鱼娘 · 搭话与隐私",Width=Math.Min(476,area.Width-16),SizeToContent=SizeToContent.Height,
            MaxHeight=Math.Max(150,area.Height-24),FontFamily=uiFont,FontSize=13,Topmost=top,ResizeMode=ResizeMode.NoResize,UseLayoutRounding=true,
            WindowStartupLocation=WindowStartupLocation.Manual,Background=B("#F3F6F7"),Content=scroll};
        win.Left=area.Left+(area.Width-win.Width)/2;
        win.Top=area.Top+12;
        win.Loaded+=delegate{win.Top=area.Top+Math.Max(12,(area.Height-win.ActualHeight)/2);};
        var heading=new DockPanel();
        var mode=LabelOf(prefs.Online?"已开启联网":"仅在本机",12.5,"#156163",true);
        mode.Name="NetworkState";
        var chip=new Border{Child=mode,Background=B("#D5F5E9"),Padding=new Thickness(10,4,10,4),CornerRadius=new CornerRadius(11)};
        DockPanel.SetDock(chip,Dock.Right);heading.Children.Add(chip);
        heading.Children.Add(LabelOf("搭话与隐私",19,"#173957",true));stack.Children.Add(heading);
        stack.Children.Add(HintText("北京时间 "+BJ.ToString("HH:mm")+"   ·   "+chatInfo));
        var local=PreferenceBlock(stack,"日常陪伴");
        var auto=Preference(local,"AutoTalk","每 30～60 分钟搭话，离开电脑时暂停",prefs.Auto);
        var learn=Preference(local,"Remember","记住最近 30 天的互动习惯",prefs.Remember);
        local.Children.Add(HintText("本机印象 · "+HabitText()));
        local.Children.Add(HintText("只记录摸头、提起次数及多任务、深夜工作天数。近期互动和一小时内的任务标题只在本机选话题，不保存标题。"));
        var forget=Preference(local,"Forget","保存时清空习惯记忆");
        Action syncForget=delegate{
            bool keep=learn.IsChecked==true;
            forget.IsEnabled=keep||!prefs.Remember;
            if(!keep&&prefs.Remember)forget.IsChecked=true;
        };
        learn.Checked+=delegate{forget.IsChecked=false;syncForget();};
        learn.Unchecked+=delegate{syncForget();};
        syncForget();
        var cloud=PreferenceBlock(stack,"DeepSeek Flash");
        var link=Preference(cloud,"Online","允许联网搭话和写故事，按 API 用量计费",prefs.Online);
        var box=new PasswordBox{Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,6,0,1),MaxLength=256,BorderBrush=B("#97AEB6")};
        AutomationProperties.SetName(box,"DeepSeek API 密钥");
        bool hasKey=!string.IsNullOrEmpty(prefs.Secret)||keyState==LoadState.CorruptOrDecryptFailed;
        cloud.Children.Add(HintText(keyState==LoadState.CorruptOrDecryptFailed?"密钥配置无法读取。留空保留原件，输入新密钥可替换。":
            hasKey?"密钥已加密保存。留空保留，输入新密钥可替换。":"API 密钥 · 留空也能使用本地台词"));
        cloud.Children.Add(box);
        var remove=Preference(cloud,"RemoveKey","移除密钥并断开联网");
        remove.Visibility=hasKey?Visibility.Visible:Visibility.Collapsed;
        RoutedEventHandler updateNetwork=delegate{
            bool drop=remove.IsChecked==true;
            link.IsEnabled=box.IsEnabled=!drop;
            bool online=!drop&&link.IsChecked==true;
            bool pending=online!=prefs.Online;
            mode.Text=online?(pending?"待开启联网":"已开启联网"):(pending?"待关闭联网":"仅在本机");
            mode.Foreground=B(pending?"#825010":"#156163");
            chip.Background=B(pending?"#FFF0D5":"#D5F5E9");
        };
        link.Checked+=updateNetwork;link.Unchecked+=updateNetwork;
        remove.Checked+=updateNetwork;remove.Unchecked+=updateNetwork;
        cloud.Children.Add(HintText("使用当前 Windows 账户加密密钥。对话、任务标题、截图和文件不会发送给 DeepSeek。"));
        var detail=new Expander{Header="查看每次会发送什么",Foreground=B("#185D89"),Margin=new Thickness(0,7,0,0),
            Content=HintText("日常搭话发送北京时间、正在运行的任务数、近一小时完成和失败数、习惯标签和近期互动类型。\n接话只附上鲸鱼娘刚说的那句闲聊。新故事每篇请求一次，只发随机创作要求。翻页和续听在本机完成。")};
        detail.Expanded+=delegate{win.Dispatcher.BeginInvoke(new Action(()=>{if(win.IsVisible){RefitOptions();scroll.ScrollToBottom();}}));};
        cloud.Children.Add(detail);
        var status=HintText("");status.Name="SettingsError";
        AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
        status.Visibility=Visibility.Collapsed;status.Foreground=B("#A13625");stack.Children.Add(status);
        var actionsRow=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0),HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=SettingAction("取消",false);var save=SettingAction("保存设置",true);
        actionsRow.Children.Add(cancel);actionsRow.Children.Add(save);stack.Children.Add(actionsRow);
        cancel.Click+=delegate{win.Close();};
        Action<string> warn=delegate(string message){
            status.Text=message;AutomationProperties.SetName(status,message);status.Visibility=Visibility.Visible;
            win.Dispatcher.BeginInvoke(new Action(()=>{if(win.IsVisible)scroll.ScrollToBottom();}));
        };
        save.Click+=delegate{
            bool drop=remove.IsChecked==true,online=!drop&&link.IsChecked==true;
            string entry=drop?"":box.Password.Trim();
            string key=drop?"":entry==""?prefs.Secret:entry;
            if(online&&string.IsNullOrWhiteSpace(key)){warn("启用联网前请先输入密钥。");box.Focus();return;}
            if((entry!=""||online)&&(key.Length<12||key.Any(c=>c<33||c>126))){warn("请检查密钥长度和空格。");box.Focus();return;}
            var next=new ChatPrefs{Secret=key,Auto=auto.IsChecked==true,Remember=learn.IsChecked==true,Online=online,QuietUntil=prefs.QuietUntil};
            if(!SavePreferences(next,drop||entry!="")){warn("设置未能保存，原有选项已保留。请检查文件是否正被占用。");return;}
            prefs=next;box.Clear();updateNetwork(null,null);CancelTalk();Later();InterruptCaption();
            if(forget.IsChecked==true&&!ForgetHabits()){warn("设置已保存，习惯文件尚未清除。关闭占用文件的程序后再保存一次。");return;}
            chatInfo=online?"已启用，等待首次搭话":"本地台词";win.Close();
        };
        win.Closed+=delegate{box.Clear();options=null;};win.Show();
    }
}
