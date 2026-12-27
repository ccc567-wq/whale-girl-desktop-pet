using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Automation;
using ShapePath=System.Windows.Shapes.Path;

internal static partial class Daily {
    static int OpenPanel(){return new Application().Run(new PanelWindow(true));}
    internal sealed class PanelWindow:Window {
        const string Ink="#142B40",Muted="#526477",Deep="#134E55",Pale="#E5F4F1",Sea="#007567",Rule="#E0E7E9";
        readonly Brush Placeholder=new LinearGradientBrush(Color.FromRgb(29,57,85),Color.FromRgb(24,96,102),22);
        readonly TextBlock title=Text("每日壁纸",29,"White",true),sub=Text("",12,"#ECF6FA",true);
        readonly TextBlock count=Text("",12,Sea,true),subjects=Text("",17,Ink,true),colors=Text("",13,Muted);
        readonly TextBlock ideaName=Text("",18,Ink,true),ideaTip=Text("",12,Muted);
        readonly TextBlock feedback=Text("",12,Muted),stock=Text("",12,Muted);
        readonly StackPanel palette=new StackPanel{Orientation=Orientation.Horizontal};
        readonly Grid hero=new Grid{Height=244};
        readonly CheckBox learn=Opt("按收藏推荐"),steam=Opt("小红车灵感"),online=Opt("联网找图");
        readonly Button save,next,folder,refresh,find,more,link;
        readonly FrameworkElement page;
        Snapshot last;
        bool busy,leaving,closeAfter;
        CancellationTokenSource cancel;
        static readonly System.Collections.Generic.Dictionary<string,SolidColorBrush> brushes=
            new System.Collections.Generic.Dictionary<string,SolidColorBrush>(StringComparer.Ordinal);
        // Brushes and templates never contain view models or callbacks.
        static SolidColorBrush ColorOf(string hex){
            SolidColorBrush brush;
            if(!brushes.TryGetValue(hex,out brush)){
                brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();brushes.Add(hex,brush);
            }
            return brush;
        }
        static TextBlock Text(string s,double size,string color,bool bold=false){
            return new TextBlock{Text=s,FontSize=size,Foreground=ColorOf(color),
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis};
        }
        static void State(ControlTemplate template,DependencyProperty property,string part,DependencyProperty key,object value){
            var trigger=new Trigger{Property=property,Value=true};
            trigger.Setters.Add(new Setter(key,value,part));template.Triggers.Add(trigger);
        }
        static readonly ControlTemplate buttonSkin=ButtonSkin(),switchSkin=SwitchSkin();
        static ControlTemplate ButtonSkin(){
            var frame=new FrameworkElementFactory(typeof(Border),"frame");
            frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty,Brushes.Transparent);
            frame.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));
            frame.SetValue(Border.PaddingProperty,new TemplateBindingExtension(PaddingProperty));
            var content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);frame.AppendChild(content);
            var template=new ControlTemplate(typeof(Button)){VisualTree=frame};
            State(template,IsMouseOverProperty,"frame",Border.BorderBrushProperty,ColorOf("#7393AF"));
            State(template,ButtonBase.IsPressedProperty,"frame",OpacityProperty,.73);
            State(template,IsKeyboardFocusedProperty,"frame",Border.BorderBrushProperty,ColorOf("#1582D4"));
            return template;
        }
        static ControlTemplate SwitchSkin(){
            var line=new FrameworkElementFactory(typeof(StackPanel),"switch");
            line.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
            line.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
            var track=new FrameworkElementFactory(typeof(Border),"track");
            track.SetValue(WidthProperty,32d);track.SetValue(HeightProperty,19d);
            track.SetValue(Border.BackgroundProperty,ColorOf("#8492A3"));
            track.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
            track.SetValue(Border.PaddingProperty,new Thickness(2));
            var dot=new FrameworkElementFactory(typeof(Ellipse),"dot");
            dot.SetValue(Shape.FillProperty,Brushes.White);dot.SetValue(WidthProperty,15d);
            dot.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Left);
            track.AppendChild(dot);line.AppendChild(track);
            var label=new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(MarginProperty,new Thickness(8,0,0,0));
            label.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);line.AppendChild(label);
            var style=new ControlTemplate(typeof(CheckBox)){VisualTree=line};
            State(style,ToggleButton.IsCheckedProperty,"track",Border.BackgroundProperty,ColorOf(Sea));
            State(style,ToggleButton.IsCheckedProperty,"dot",HorizontalAlignmentProperty,HorizontalAlignment.Right);
            State(style,IsMouseOverProperty,"track",OpacityProperty,.83);
            State(style,IsKeyboardFocusedProperty,"switch",Panel.BackgroundProperty,ColorOf("#DCEFFB"));
            return style;
        }
        static CheckBox Opt(string name){
            var box=new CheckBox{Content=name,VerticalAlignment=VerticalAlignment.Center,MinHeight=32,
                Template=switchSkin,Cursor=Cursors.Hand,FontSize=13,Margin=new Thickness(0,0,20,0),Foreground=ColorOf(Ink)};
            AutomationProperties.SetName(box,name);
            box.IsEnabledChanged+=Disabled;
            return box;
        }
        static void Disabled(object sender,DependencyPropertyChangedEventArgs e){
            ((UIElement)sender).Opacity=(bool)e.NewValue?1:.64;
        }
        static Button Btn(string label,string fill,string ink,Action run,string hint=null){
            var b=new Button{Content=label,Template=buttonSkin,Foreground=ColorOf(ink),Background=ColorOf(fill),
                Padding=new Thickness(13,6,13,6),FontSize=13,FontWeight=FontWeights.SemiBold,
                MinHeight=34,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,ToolTip=hint};
            AutomationProperties.SetName(b,hint??label);
            b.IsEnabledChanged+=Disabled;
            b.Click+=delegate{run();};return b;
        }
        static Grid Columns(double a=1,double b=1){
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=a<0?GridLength.Auto:new GridLength(a,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=b<0?GridLength.Auto:new GridLength(b,GridUnitType.Star)});return grid;
        }
        static void Add(Grid g,UIElement child,int col=0){Grid.SetColumn(child,col);g.Children.Add(child);}
        static StackPanel Row(params FrameworkElement[] items){
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(var e in items){if(row.Children.Count!=0)e.Margin=new Thickness(9,0,0,0);row.Children.Add(e);}return row;
        }
        static ShapePath Logo(){
            return new ShapePath{Width=31,Height=26,Stretch=Stretch.Uniform,Fill=ColorOf("#95F0DA"),VerticalAlignment=VerticalAlignment.Center,
                Data=Geometry.Parse("F0 M 2,13 C 2,3 16,4 21,13 Q 26,17 28,10 C 25,10 22,7 22,3 Q 27,2 30,6 Q 32,2 37,2 Q 37,9 32,10 C 31,28 3,29 2,13 Z M 8,12 A 1.5,1.5 0 1 0 11,12 A 1.5,1.5 0 1 0 8,12 Z")};
        }
        internal PanelWindow(bool load){
            Title="鲸鱼娘 · 每日壁纸";FontFamily=new FontFamily("Microsoft YaHei UI");
            Background=Brushes.White;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            UseLayoutRounding=true;SnapsToDevicePixels=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            var area=SystemParameters.WorkArea;
            Width=Math.Min(area.Width,862);Height=Math.Min(area.Height,642);MinWidth=Math.Min(438,Width);MinHeight=Math.Min(425,Height);
            Width=Math.Max(Width,MinWidth);MaxWidth=1350;MaxHeight=920;
            var main=new StackPanel{MaxWidth=1100};
            page=main;
            var scroll=new ScrollViewer{Background=Background,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=main};
            Content=scroll;
            refresh=Btn("刷新","#B8182837","White",delegate{if(busy)CancelAction();else Run("open");},"重新分析收藏夹和当前壁纸");
            folder=Btn("打开收藏","#EEFFFFFF",Ink,()=>OpenLink(false));
            var head=Columns(1,-1);
            var subtitle=Text("每日壁纸",14,"#EBF4FF");
            Add(head,Row(Logo(),Text("鲸鱼娘",19,"White",true),subtitle));
            Add(head,Row(refresh,folder),1);head.Margin=new Thickness(26,20,26,0);
            head.VerticalAlignment=VerticalAlignment.Top;
            hero.Background=Placeholder;
            var shade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(201,6,19,33),0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(10,6,19,33),.34));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0,6,19,33),.44));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(218,6,19,33),1));
            shade.Freeze();
            hero.Children.Add(new Border{Background=shade});
            hero.Children.Add(head);
            var stripe=Columns(1,-1);stripe.Margin=new Thickness(28,0,28,24);stripe.VerticalAlignment=VerticalAlignment.Bottom;
            var tags=new StackPanel();tags.Children.Add(sub);title.Margin=new Thickness(0,4,0,0);tags.Children.Add(title);
            Add(stripe,tags);
            save=Btn("♡  收藏","#C41B2939","White",()=>Run("favorite"),"收藏当前图库原图并更新偏好");
            next=Btn("换一张  →","#95F0DA","#103B36",()=>Run("next"),"按推荐顺序更换静态壁纸");
            save.MinHeight=next.MinHeight=42;save.MinWidth=98;next.MinWidth=115;
            var buttons=Row(save,next);buttons.VerticalAlignment=VerticalAlignment.Bottom;Add(stripe,buttons,1);
            hero.Children.Add(stripe);main.Children.Add(hero);

            var cards=Columns();main.Children.Add(cards);
            var left=new StackPanel();var a=new Border{Child=left};
            left.Children.Add(Row(Text("收藏偏好",13,Muted,true),count));
            subjects.Margin=new Thickness(0,8,0,0);left.Children.Add(subjects);
            colors.Margin=new Thickness(0,5,0,15);left.Children.Add(colors);
            palette.Height=28;left.Children.Add(palette);Add(cards,a);
            var right=new StackPanel();var b=new Border{Child=right,BorderBrush=ColorOf(Rule)};
            right.Children.Add(Row(Text("小红车灵感",13,Muted,true),Text("Steam",12,Sea,true)));
            ideaName.Margin=new Thickness(0,8,0,4);right.Children.Add(ideaName);
            ideaTip.Margin=new Thickness(0,0,0,11);right.Children.Add(ideaTip);
            find=Btn("换个灵感",Pale,Deep,()=>Run("discover"),"轮换风景主题，缓存过期时更新公开列表，不更换壁纸");
            more=Btn("换同风格",Deep,"White",()=>Run("similar"),"用此主题搜索静态图片并更换壁纸");
            link=Btn("原页 ↗","#FFFFFF",Deep,()=>OpenLink(true),"浏览器打开 Steam 作品详情，不订阅");
            right.Children.Add(Row(find,more,link));Add(cards,b,1);
            var controls=Columns(1,-1);
            var opts=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var check in new[]{learn,online,steam}){
                opts.Children.Add(check);check.Click+=delegate{Run("settings");};
            }
            learn.ToolTip="按收藏风格排序。关闭后按类别轮换。";
            online.ToolTip="关闭后只使用本地图片，停止请求所有图源和 Steam。";
            steam.ToolTip="只查看 Steam 官方主题，不下载或运行创意工坊作品。";
            Add(controls,opts);Add(controls,stock,1);
            var settings=new Border{Child=controls,BorderBrush=ColorOf(Rule),BorderThickness=new Thickness(0,1,0,0),
                Padding=new Thickness(0,14,0,0)};
            main.Children.Add(settings);
            feedback.TextWrapping=TextWrapping.Wrap;
            AutomationProperties.SetLiveSetting(feedback,AutomationLiveSetting.Polite);
            main.Children.Add(feedback);
            // Reflow by the actual viewport, including the WPF scroll bar at
            // high DPI. Keep all actions clickable without sideways scrolling.
            foreach(Grid grid in new[]{cards,stripe,controls}){
                grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            }
            int layout=-1;
            scroll.SizeChanged+=delegate{
                if(scroll.ActualWidth<=0)return;
                int state=scroll.ActualWidth<590?2:scroll.ActualWidth<792?1:0;
                if(state==layout)return;
                layout=state;
                bool stack=state>0,narrow=state==2;
                double pad=narrow?20:30;
                head.Margin=new Thickness(pad,18,pad,0);
                stripe.Margin=new Thickness(pad,0,pad,narrow?20:24);
                cards.Margin=new Thickness(pad,21,pad,20);
                settings.Margin=new Thickness(pad,0,pad,0);
                feedback.Margin=new Thickness(pad,8,pad,16);
                subtitle.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;
                Grid.SetColumnSpan(a,stack?2:1);Grid.SetColumn(b,stack?0:1);Grid.SetColumnSpan(b,stack?2:1);Grid.SetRow(b,stack?1:0);
                a.Margin=stack?new Thickness():new Thickness(0,0,25,0);
                b.BorderThickness=stack?new Thickness(0,1,0,0):new Thickness(1,0,0,0);
                b.Margin=stack?new Thickness(0,18,0,0):new Thickness();
                b.Padding=stack?new Thickness(0,16,0,0):new Thickness(26,0,0,0);
                Grid.SetColumnSpan(tags,narrow?2:1);Grid.SetColumn(buttons,narrow?0:1);
                Grid.SetColumnSpan(buttons,narrow?2:1);Grid.SetRow(buttons,narrow?1:0);
                buttons.Margin=narrow?new Thickness(0,12,0,0):new Thickness();
                title.FontSize=narrow?24:30;hero.Height=stack?268:308;
                Grid.SetColumnSpan(opts,narrow?2:1);Grid.SetColumn(stock,narrow?0:1);
                Grid.SetColumnSpan(stock,narrow?2:1);Grid.SetRow(stock,narrow?1:0);
                stock.Margin=narrow?new Thickness(0,8,0,0):new Thickness();
                foreach(CheckBox check in opts.Children)check.Margin=new Thickness(0,0,narrow?12:22,0);
            };
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                if(busy){e.Cancel=true;closeAfter=true;CancelAction();}else leaving=true;
            };
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){if(busy)CancelAction();else Close();}};
            if(load)Loaded+=delegate{Run("open");};
            Say("正在本机读取收藏…");Enable(false);
        }
        internal FrameworkElement Page{get{return page;}}
        void Say(string msg){
            feedback.Text=msg;
            AutomationProperties.SetName(feedback,msg);
        }
        void Enable(bool value){
            foreach(var c in new Control[]{folder,refresh,find,more,link,save,next,learn,steam,online})c.IsEnabled=value;
            if(!value)return;
            if(last==null){find.IsEnabled=more.IsEnabled=link.IsEnabled=next.IsEnabled=save.IsEnabled=learn.IsEnabled=steam.IsEnabled=online.IsEnabled=false;return;}
            save.IsEnabled=last.Current!=null&&!last.Saved;
            steam.IsEnabled=last.Prefs.Online;find.IsEnabled=steam.IsEnabled&&last.Prefs.Steam;
            more.IsEnabled=link.IsEnabled=find.IsEnabled&&last.Idea!=null;
        }
        internal void ShowData(Snapshot vm){
            last=vm;
            if(vm.Cover!=null){
                var previous=hero.Background as ImageBrush;
                if(previous==null||previous.ImageSource!=vm.Cover){
                    var cover=new ImageBrush(vm.Cover){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
                    cover.Freeze();hero.Background=cover;
                }
            }else hero.Background=Placeholder;
            title.Text=vm.Caption??"从一张风景开始";
            sub.Text=vm.Current==null?"当前背景不在图库中":"当前壁纸    ·    "+vm.SourceName;
            save.Content=vm.Saved?"♥  已收藏":"♡  收藏";
            save.ToolTip=vm.Saved?"原图已在收藏夹":vm.Prefs.Online&&vm.Prefs.Learn?
                "保存原图并查找同类备选，不更换桌面":"保存当前图库原图";
            AutomationProperties.SetName(save,(string)save.ToolTip);
            count.Text=vm.Taste.Count+" 张";
            subjects.Text=vm.Taste.Summary;
            colors.Text=vm.Taste.Visual;
            subjects.ToolTip=String.Join("　",Topics.Select((t,i)=>new {t.Name,Value=vm.Taste.Votes[i]})
                .Where(t=>t.Value>0).OrderByDescending(t=>t.Value).Select(t=>t.Name+" "+t.Value))+
                "\n主题来自图源标签，色调和构图来自本机像素分析。每张收藏只计一次。";
            count.ToolTip="重复 "+vm.Taste.Duplicates+" 张，未读入 "+vm.Taste.Unreadable+" 张。移出收藏后点刷新即更新。";
            Swatches(vm.Taste.Colors);
            subjects.ToolTip=vm.Taste.Summary+"\n"+subjects.ToolTip;
            learn.IsChecked=vm.Prefs.Learn;steam.IsChecked=vm.Prefs.Steam;online.IsChecked=vm.Prefs.Online;
            bool available=vm.Prefs.Steam&&vm.Prefs.Online;
            find.Content=vm.Idea==null?"获取灵感":"换个灵感";
            ideaName.Text=!available?"已暂停":vm.Idea==null?"探索相近的风景":vm.Idea.Name;
            ideaTip.Text=!available?"打开联网找图和小红车灵感即可使用。":
                vm.Idea!=null&&!String.IsNullOrEmpty(vm.Idea.Title)?"灵感来自「"+vm.Idea.Title+"」":"只匹配静态图，不订阅或运行作品。";
            ideaTip.ToolTip=ideaTip.Text;
            more.ToolTip=vm.Idea==null?"先获取一个灵感":"只更换「"+vm.Idea.Name+"」相关的静态壁纸，不下载创意工坊作品";
            AutomationProperties.SetName(more,(string)more.ToolTip);
            link.ToolTip=vm.Idea==null?"仅在浏览器打开 Steam 官方作品详情":"Steam 官方作品页 · "+vm.Idea.Code+"，不自动订阅";
            stock.Text="图库剩余 "+vm.Stock+" 张";
            Say(!String.IsNullOrWhiteSpace(vm.Status)?vm.Status:
                (vm.Prefs.Learn&&vm.Taste.Count>0?"下次参考「"+vm.NextHint+"」和收藏色调。":"按类别轮换。")+
                (vm.Prefs.Online?" 联网只查预设词，收藏留在本机。":" 仅用本地图片。")+
                (vm.Taste.Unreadable>0?" 已跳过 "+vm.Taste.Unreadable+" 张无法读取的图片。":""));
            Enable(true);
        }
        int[] shownColors;
        void Swatches(int[] values){
            if(shownColors!=null&&shownColors.SequenceEqual(values))return;
            shownColors=values;palette.Children.Clear();
            foreach(int rgb in values){
                var brush=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
                brush.Freeze();
                var chip=new Border{Width=44,Height=27,Background=brush,CornerRadius=new CornerRadius(6),
                    Margin=new Thickness(0,0,4,0),ToolTip="#"+rgb.ToString("X6")};
                AutomationProperties.SetName(chip,(string)chip.ToolTip);palette.Children.Add(chip);
            }
            if(values.Length==0)palette.Children.Add(Text("收藏后显示常用色",12,Muted));
        }
        void CancelAction(){
            if(cancel==null||cancel.IsCancellationRequested)return;
            cancel.Cancel();refresh.IsEnabled=false;
            Say("正在取消…");
        }
        void RefreshMode(bool allowCancel){
            refresh.Content=allowCancel?"取消":"刷新";
            refresh.ToolTip=allowCancel?"取消当前操作":"重新分析收藏夹和当前壁纸";
            AutomationProperties.SetName(refresh,(string)refresh.ToolTip);
            refresh.IsEnabled=true;
        }
        async Task Prepare(Snapshot saved){
            Enable(false);RefreshMode(true);
            int k=0;int topic=saved.Taste.FreshTopic(saved.Current,ref k,Common(k));
            Say("已收藏。正在按「"+Topics[topic].Name+"」找备选图，取消不影响收藏。");
            try{
                Snapshot after=null;
                int rc=await Task.Run(()=>Execute("prepare",null,null,true,out after,cancel.Token,saved.Current));
                if(after!=null)ShowData(after);
                if(rc==0)Say("已收藏。已备好「"+Topics[topic].Name+"」相关的静态图，可点换一张。");
                else if(rc==7)Say("已收藏。安全检查未通过或不可用，已停止下载。");
                else if(rc==10)Say("已收藏，已取消找图。当前桌面未更改。");
                else Say("已收藏。暂未找到同类备选，下次选图会重新查找。");
            }catch(Exception){Say("已收藏。本次未补充备选图。");}
        }
        async void Run(string mode){
            if(busy||leaving)return;
            busy=true;Enable(false);
            cancel=new CancellationTokenSource();
            if(mode=="open"||mode=="next"||mode=="similar"||mode=="discover")RefreshMode(true);
            var prefs=new Options{Online=online.IsChecked==true,Steam=steam.IsChecked==true,Learn=learn.IsChecked==true};
            var selected=last==null?null:last.Idea;
            var visible=last==null?null:last.Current;
            Say(mode=="next"||mode=="similar"?"正在挑选并校验壁纸…":
                mode=="discover"?"正在读取 Steam 公开主题…":mode=="settings"?"正在保存设置…":"正在读取本地收藏…");
            try{
                Snapshot snap=null;
                int rc=await Task.Run(()=>Execute(mode,prefs,mode=="similar"||mode=="discover"?selected:null,true,out snap,cancel.Token,visible));
                if(snap!=null){
                    ShowData(snap);
                    if(mode=="favorite"&&rc==0&&!cancel.IsCancellationRequested&&snap.Current==visible&&
                        snap.Prefs.Learn&&snap.Prefs.Online&&snap.Saved)await Prepare(snap);
                }
                else{if(last!=null)ShowData(last);Say(Message(mode,rc));}
            }catch(Exception){
                if(last!=null){learn.IsChecked=last.Prefs.Learn;online.IsChecked=last.Prefs.Online;steam.IsChecked=last.Prefs.Steam;}
                Say("操作未完成，请刷新重试。");
            }
            finally{cancel.Dispose();cancel=null;busy=false;RefreshMode(false);Enable(true);if(closeAfter)Close();}
        }
        void OpenLink(bool detail){
            if(busy||leaving)return;
            try{
                if(detail&&(last==null||last.Idea==null||!last.Prefs.Online||!last.Prefs.Steam))return;
                if(!detail&&!SafeDir("收藏"))throw new IOException();
                string target=detail?last.Idea.Url:System.IO.Path.GetFullPath("收藏");
                using(Process.Start(new ProcessStartInfo(target){UseShellExecute=true,Verb="open"})){}
            }catch(Exception){Say("未能打开，请检查默认浏览器或收藏目录。");}
        }
    }
}
