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
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Automation;
using ShapePath=System.Windows.Shapes.Path;

internal static partial class Daily {
    static int OpenPanel(){return new Application().Run(new PanelWindow(true));}
    internal sealed class PanelWindow:Window {
        const string Ink="#183047",Muted="#4B6372",Deep="#104A57",Pale="#E6F2F2",Sea="#146675";
        readonly TextBlock title=Text("",26,"White",true),sub=Text("",12,"#EAF4F9",true);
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
        static SolidColorBrush ColorOf(string hex){
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));brush.Freeze();return brush;
        }
        static TextBlock Text(string s,double size,string color,bool bold=false){
            return new TextBlock{Text=s,FontSize=size,Foreground=ColorOf(color),
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis};
        }
        static CheckBox Opt(string name){
            return new CheckBox{Content=name,VerticalContentAlignment=VerticalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                FontSize=13,Padding=new Thickness(5,0,0,0),Margin=new Thickness(0,0,22,0),Foreground=ColorOf(Deep)};
        }
        static Button Btn(string label,string fill,string ink,Action run,string hint=null){
            var border=new FrameworkElementFactory(typeof(Border));border.Name="frame";
            border.SetValue(Border.BackgroundProperty,ColorOf(fill));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            border.SetValue(Border.PaddingProperty,new Thickness(14,7,14,7));
            var c=new FrameworkElementFactory(typeof(ContentPresenter));c.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
            c.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(c);
            var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            foreach(var entry in new[]{new{Property=IsMouseOverProperty,Value=true,Opacity=.84},
                new{Property=ButtonBase.IsPressedProperty,Value=true,Opacity=.69},
                new{Property=IsEnabledProperty,Value=false,Opacity=.56}}){
                var trigger=new Trigger{Property=entry.Property,Value=entry.Value};
                trigger.Setters.Add(new Setter(OpacityProperty,entry.Opacity,"frame"));template.Triggers.Add(trigger);
            }
            var b=new Button{Content=label,Template=template,Foreground=ColorOf(ink),FontSize=13,FontWeight=FontWeights.SemiBold,
                MinHeight=34,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,ToolTip=hint};
            AutomationProperties.SetName(b,hint??label);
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
        static Border Card(UIElement child,string color,int pad){
            return new Border{CornerRadius=new CornerRadius(15),Background=ColorOf(color),Padding=new Thickness(pad),Child=child};
        }
        static Border Pill(TextBlock text){
            return new Border{CornerRadius=new CornerRadius(10),Background=ColorOf(Pale),Padding=new Thickness(9,3,9,3),
                VerticalAlignment=VerticalAlignment.Center,Child=text};
        }
        static ShapePath Logo(){
            return new ShapePath{Width=34,Height=28,Stretch=Stretch.Uniform,Fill=ColorOf(Sea),VerticalAlignment=VerticalAlignment.Center,
                Data=Geometry.Parse("F0 M 2,13 C 2,3 16,4 21,13 Q 26,17 28,10 C 25,10 22,7 22,3 Q 27,2 30,6 Q 32,2 37,2 Q 37,9 32,10 C 31,28 3,29 2,13 Z M 8,12 A 1.5,1.5 0 1 0 11,12 A 1.5,1.5 0 1 0 8,12 Z")};
        }
        internal PanelWindow(bool load){
            Title="鲸鱼娘 · 每日壁纸";FontFamily=new FontFamily("Microsoft YaHei UI");
            Background=ColorOf("#F1F5F6");WindowStartupLocation=WindowStartupLocation.CenterScreen;
            UseLayoutRounding=true;SnapsToDevicePixels=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            var area=SystemParameters.WorkArea;
            Width=Math.Min(area.Width,862);Height=Math.Min(area.Height,642);MinWidth=Math.Min(438,Width);MinHeight=Math.Min(425,Height);
            Width=Math.Max(Width,MinWidth);MaxWidth=1350;MaxHeight=920;
            var main=new StackPanel{Margin=new Thickness(24,15,24,18),MaxWidth=1100};
            page=main;
            var scroll=new ScrollViewer{Background=Background,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=main};
            Content=scroll;
            main.HorizontalAlignment=HorizontalAlignment.Stretch;
            refresh=Btn("刷新","#E2EBEF",Deep,delegate{if(busy)CancelAction();else Run("open");},"重新分析收藏夹和当前壁纸");
            folder=Btn("打开收藏","#FFFFFF",Deep,()=>OpenLink(false));
            var head=Columns(1,-1);
            var subtitle=Text("每日壁纸",16,Muted);
            Add(head,Row(Logo(),Text("鲸鱼娘",21,Ink,true),subtitle));
            Add(head,Row(refresh,folder),1);head.Margin=new Thickness(0,0,0,14);
            main.Children.Add(head);
            hero.Background=new LinearGradientBrush(ColorOf("#405977").Color,ColorOf("#18565D").Color,22);
            hero.SizeChanged+=delegate{hero.Clip=new RectangleGeometry(new Rect(0,0,hero.ActualWidth,hero.ActualHeight),17,17);};
            var shade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0,6,19,33),.22));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(211,6,19,33),1));
            hero.Children.Add(new Border{Background=shade});
            var stripe=Columns(1,-1);stripe.Margin=new Thickness(24,0,24,20);stripe.VerticalAlignment=VerticalAlignment.Bottom;
            var tags=new StackPanel();tags.Children.Add(sub);title.Margin=new Thickness(0,3,0,0);tags.Children.Add(title);
            Add(stripe,tags);
            save=Btn("♡  收藏","#FCE6EF","#873053",()=>Run("favorite"),"收藏当前图库原图并更新偏好");
            next=Btn("换一张  →","#BCF5EB","#0A3B40",()=>Run("next"),"按推荐顺序更换静态壁纸");
            save.MinHeight=next.MinHeight=40;save.MinWidth=98;next.MinWidth=106;
            var buttons=Row(save,next);buttons.VerticalAlignment=VerticalAlignment.Bottom;Add(stripe,buttons,1);
            hero.Children.Add(stripe);main.Children.Add(hero);
            var cards=Columns();cards.Margin=new Thickness(0,15,0,14);
            var left=new StackPanel();var a=Card(left,"#FFFFFF",18);a.Margin=new Thickness(0,0,7,0);
            left.Children.Add(Row(Text("收藏偏好",15,Ink,true),Pill(count)));
            subjects.Margin=new Thickness(0,13,0,0);left.Children.Add(subjects);
            colors.Margin=new Thickness(0,5,0,12);left.Children.Add(colors);
            palette.Height=30;left.Children.Add(palette);Add(cards,a);
            var right=new StackPanel();var b=Card(right,"#FFFFFF",18);b.Margin=new Thickness(7,0,0,0);
            right.Children.Add(Row(Text("小红车灵感",15,Ink,true),Pill(Text("Steam · 只取主题",11,Sea,true))));
            ideaName.Margin=new Thickness(0,11,0,3);right.Children.Add(ideaName);
            ideaTip.Margin=new Thickness(0,0,0,12);right.Children.Add(ideaTip);
            find=Btn("换个灵感",Pale,Deep,()=>Run("discover"),"轮换风景主题，缓存过期时更新公开列表，不更换壁纸");
            more=Btn("换同风格",Sea,"#FFFFFF",()=>Run("similar"),"用此主题搜索静态图片并更换壁纸");
            link=Btn("原页 ↗","#EFF2F7","#355077",()=>OpenLink(true),"浏览器打开 Steam 作品详情，不订阅");
            right.Children.Add(Row(find,more,link));Add(cards,b,1);main.Children.Add(cards);
            var controls=Columns(1,-1);
            var opts=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var check in new[]{learn,online,steam}){
                check.MinHeight=20;opts.Children.Add(check);check.Click+=delegate{Run("settings");};
            }
            learn.ToolTip="按当前收藏的风格排序。关闭后按类别轮换。";
            online.ToolTip="关闭后只用本地库存，停止请求所有图源和 Steam。";
            steam.ToolTip="仅访问 Steam 官方公开列表，不下载或运行创意工坊内容。";
            Add(controls,opts);Add(controls,stock,1);
            main.Children.Add(Card(controls,"#E3EEF0",15));
            feedback.Margin=new Thickness(3,13,3,0);feedback.TextWrapping=TextWrapping.Wrap;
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
                main.Margin=new Thickness(narrow?14:24,15,narrow?14:24,18);
                subtitle.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;
                Grid.SetColumnSpan(a,stack?2:1);Grid.SetColumn(b,stack?0:1);Grid.SetColumnSpan(b,stack?2:1);Grid.SetRow(b,stack?1:0);
                a.Margin=stack?new Thickness():new Thickness(0,0,7,0);
                b.Margin=stack?new Thickness(0,12,0,0):new Thickness(7,0,0,0);
                Grid.SetColumnSpan(tags,narrow?2:1);Grid.SetColumn(buttons,narrow?0:1);
                Grid.SetColumnSpan(buttons,narrow?2:1);Grid.SetRow(buttons,narrow?1:0);
                buttons.Margin=narrow?new Thickness(0,12,0,0):new Thickness();
                title.FontSize=narrow?21:26;hero.Height=stack?220:244;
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
        void Say(string msg){feedback.Text=msg;}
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
                var image=new BitmapImage();
                using(var ms=new MemoryStream(vm.Cover)){
                    image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=ms;image.EndInit();image.Freeze();
                }
                hero.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
            }else hero.Background=new LinearGradientBrush(ColorOf("#405977").Color,ColorOf("#18565D").Color,22);
            title.Text=vm.Caption??"从一张风景开始";
            sub.Text=vm.Current==null?"当前背景不在图库中":"当前壁纸   /   "+vm.SourceName;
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
            palette.Children.Clear();
            foreach(int rgb in vm.Taste.Colors){
                var brush=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
                palette.Children.Add(new Border{Width=38,Height=25,Background=brush,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,5,0),
                    ToolTip=brush.Color.ToString().Replace("#FF","#")});
            }
            if(palette.Children.Count==0)palette.Children.Add(Text("收藏后会显示常见颜色",12,Muted));
            learn.IsChecked=vm.Prefs.Learn;steam.IsChecked=vm.Prefs.Steam;online.IsChecked=vm.Prefs.Online;
            bool available=vm.Prefs.Steam&&vm.Prefs.Online;
            find.Content=vm.Idea==null?"获取灵感":"换个灵感";
            ideaName.Text=!available?"已暂停":vm.Idea==null?"探索相近的风景":vm.Idea.Name;
            ideaTip.Text=!available?"开启联网找图和小红车灵感后可用。":
                vm.Idea!=null&&!String.IsNullOrEmpty(vm.Idea.Title)?"灵感来自「"+vm.Idea.Title+"」":"只找同主题静态图，不订阅或运行作品。";
            ideaTip.ToolTip=ideaTip.Text;
            more.ToolTip=vm.Idea==null?"先获取一个灵感":"只更换「"+vm.Idea.Name+"」相关的静态壁纸，不下载创意工坊作品";
            AutomationProperties.SetName(more,(string)more.ToolTip);
            link.ToolTip=vm.Idea==null?"仅在浏览器打开 Steam 官方作品详情":"Steam 官方作品页 · "+vm.Idea.Code+"，不自动订阅";
            stock.Text="待选 "+vm.Stock+" 张";
            Say(!String.IsNullOrWhiteSpace(vm.Status)?vm.Status:
                (vm.Prefs.Learn?"选图参考「"+vm.NextHint+"」及收藏色调。":"按类别轮换。")+
                (vm.Prefs.Online?" 收藏图片留在本机，联网只用预设关键词。":" 当前只使用本地图片。")+
                (vm.Taste.Unreadable>0?" 已跳过 "+vm.Taste.Unreadable+" 张无法读取的图片。":""));
            Enable(true);
        }
        void CancelAction(){
            if(cancel==null||cancel.IsCancellationRequested)return;
            cancel.Cancel();refresh.IsEnabled=false;
            Say("正在停止，等待本次文件操作结束。");
        }
        void RefreshMode(bool allowCancel){
            refresh.Content=allowCancel?"取消":"刷新";
            refresh.ToolTip=allowCancel?"停止本次找图":"重新分析收藏夹和当前壁纸";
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
            if(mode=="next"||mode=="similar"||mode=="discover")RefreshMode(true);
            var prefs=new Options{Online=online.IsChecked==true,Steam=steam.IsChecked==true,Learn=learn.IsChecked==true};
            var selected=last==null?null:last.Idea;
            var visible=last==null?null:last.Current;
            Say(mode=="next"||mode=="similar"?"正在挑选和检查静态图片，检查通过后才会更换。":
                mode=="discover"?"正在读取 Steam 公开主题…":"正在更新本地收藏偏好…");
            try{
                Snapshot snap=null;
                int rc=await Task.Run(()=>Execute(mode,prefs,mode=="similar"||mode=="discover"?selected:null,true,out snap,cancel.Token,visible));
                if(snap!=null){
                    ShowData(snap);
                    if(mode=="favorite"&&rc==0&&!cancel.IsCancellationRequested&&snap.Current==visible&&
                        snap.Prefs.Learn&&snap.Prefs.Online&&snap.Saved)await Prepare(snap);
                }
                else{if(last!=null)ShowData(last);Say(Message(mode,rc));}
            }catch(Exception){Say("操作没有完成，可以点击刷新重试。");}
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
