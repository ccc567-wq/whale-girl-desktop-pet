using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Automation;
namespace GoalBoard {
 public partial class Desktop {
    public Store Disk;
    public State Data;
    public Window Host;
    public Border Body;
    public string View="root",PanelMode="";
    public bool Folded,Top=true;
    public string ErrorText="";
    string lastStamp;
    Project P{get{return Data==null||Data.Active==null?null:Data.Match(Data.Active);}}
    public Desktop(Store disk):this(disk,false){}
    internal Desktop(Store disk,bool prepare){
        Disk=disk;LoadLayout();
        if(prepare){
            Folded=false;
            try{lastStamp=Stamp();Data=Disk.Load();ResumeView();}
            catch(Exception ex){lastStamp=null;ErrorText="读取失败，已保留进度。"+ex.Message;}
        }else Refresh(true);
    }
    bool switching,reading,detached;
    internal bool Switching {get{return switching;}}
    // A late disk read must not displace an editor, newer state, or another project.
    internal async void Poll(){
        if(reading||switching||sorting||InForm||detached||gesture!=null&&gesture.Busy)return;
        reading=true;
        var before=Data;string stamp=null;
        try{
            var seen=lastStamp;
            var next=await System.Threading.Tasks.Task.Run(()=>{
                stamp=Stamp();return stamp==seen?null:Disk.Load();
            });
            if(next!=null&&!detached&&!sorting&&!InForm&&!switching&&Data==before&&!gesture.Busy){
                // A project switch already displayed the verified commit. Keep its row/menu identities.
                if(seen==null&&before!=null&&ErrorText==""&&before.Revision==next.Revision&&before.Active==next.Active)
                    lastStamp=stamp;
                else ApplyState(next,stamp);
            }
        }catch(Exception ex){
            if(!detached&&!sorting&&!InForm&&!switching&&Data==before)ReadError(ex);
        }finally{reading=false;}
    }
    void ReadError(Exception e){
        var msg="读取失败，已保留进度。"+e.Message;
        if(ErrorText!=msg){ErrorText=msg;lastStamp=null;Draw();}
    }
    string Stamp(){
        var info=new FileInfo(Disk.FileName);
        return info.Exists?info.LastWriteTimeUtc.Ticks.ToString()+"-"+info.Length:"none";
    }
    public void Refresh(bool force=false){
        try{
            if(sorting||switching||InForm||!force&&gesture!=null&&gesture.Busy)return;
            var stamp=Stamp();
            if(!force&&lastStamp==stamp)return;
            var next=Disk.Load();
            if(!force&&lastStamp==null&&Data!=null&&ErrorText==""&&Data.Revision==next.Revision&&Data.Active==next.Active){
                lastStamp=stamp;return;
            }
            ApplyState(next,stamp);
        }catch(Exception e){ReadError(e);}
    }
    void ApplyState(State next,string stamp){
        var old=P;
        bool organizing=PanelMode=="projects";
        Data=next;
        if(next.Revision!=undoRevision)undoBoard=null;
        if(old==null||P==null||old.Id!=P.Id){Editing=false;history.Clear();}
        CheckHistory();
        if(P==null||old==null||P.Id!=old.Id||(!Editing&&P.Focus!=old.Focus)||
           (View!="root"&&P.Nodes.All(n=>n.Id!=View))){
           ResumeView();PanelMode="";
        }else if(View!="root"&&P.IsLeaf(P.Get(View))&&!Editing)ResumeView();
        if(organizing)PanelMode="projects";
        ErrorText="";lastStamp=stamp;Draw();
    }
    public void ResumeView(){
        View="root";if(P==null||P.Focus==null)return;
        var n=P.Current();View=P.IsLeaf(n)?n.Parent:n.Id;
    }
    async void SwitchProject(string pid){
        if(switching||InForm||detached)return;
        if(P!=null&&P.Id==pid){Editing=false;Jump();return;}
        switching=true;
        var shell=Body;shell.IsEnabled=false;shell.Cursor=Cursors.Wait;
        try{
            var next=await System.Threading.Tasks.Task.Run(()=>Disk.Change(d=>{d.Active=d.Match(pid).Id;}));
            if(detached)return;
            Editing=false;PanelMode="";
            // Check the stamp on the next poll, in case another process just committed.
            ApplyState(next,null);
        }catch(Exception ex){
            if(!detached)MessageBox.Show(Host,ex.Message,"目标画板");
        }finally{switching=false;shell.IsEnabled=true;shell.ClearValue(FrameworkElement.CursorProperty);}
    }
    public void SelectProject(string pid){
        Disk.Change(d=>{d.Active=d.Match(pid).Id;});
        Editing=false;PanelMode="";Refresh(true);ResumeView();Draw();
    }
    public void Browse(string id){View=id;PanelMode="";Draw();}
    public void Focus(string id){
        TryUpdate(p=>{p.Get(id);p.Focus=id;});ResumeView();Draw();
    }
    public void Mark(string id,bool yes){TryUpdate(p=>p.SetDone(p.Get(id),yes));}
    public void Weak(string id){TryUpdate(p=>p.SetWeak(p.Get(id)));}
    void SetStatus(string id,string state){
        if(state==Review)Weak(id);
        else Mark(id,state==Complete);
    }
    public static string Instruction(Project p, Node n){
        if(p==null)return "请使用 $goal-board，把我们正在讨论的任务写入目标画板，先只列最上面一层。";
        if(n==null)return "请使用 $goal-board，继续目标画板里的「"+p.Name+"」，先告诉我上次停在哪里。";
        return "请使用 $goal-board，在「"+p.Name+"」中只把「"+p.PathOf(n)+"」拆成若干"+p.LevelName(p.Depth(n))+"，写入目标画板并定位到第一项，其他分支保持不变。";
    }
    const string Ink="#262932",Muted="#656974",Paper="#FAFAF8",LineColor="#E5E5E2",Hover="#EEEEEC",
        Active="#EAF0FC",Accent="#3956A0",Green="#247658",Red="#C34B52",Yellow="#A37000";
    const string Complete="已完成",Review="欠佳",Pending="未完成";
    const double Width=296, FoldWidth=254, Row=30;
    [ThreadStatic] static Dictionary<string,Brush> palette;
    static Brush Color(string s){
        Brush existing;
        if(palette==null)palette=new Dictionary<string,Brush>();
        if(palette.TryGetValue(s,out existing))return existing;
        var brush=(Brush)new BrushConverter().ConvertFromString(s);
        if(brush.CanFreeze)brush.Freeze();palette[s]=brush;return brush;
    }
    static Thickness Pad(double l,double t,double r,double b){return new Thickness(l,t,r,b);}
    static TextBlock Txt(string value,double size=13,string color=Ink,bool bold=false){
        var t=new TextBlock{Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
         Foreground=Color(color),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        return t;
    }
    static void Add(Panel p,UIElement child,Dock side=Dock.Left){
        DockPanel.SetDock(child,side);p.Children.Add(child);
    }
    static StackPanel Horizontal(){
        return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    }
    static FrameworkElement Glyph(string shape,string color,double w=14,double h=14,double stroke=1.5){
        var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(shape),Stroke=Color(color),StrokeThickness=stroke,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
            Width=w,Height=h,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        return path;
    }
    static FrameworkElement Icon(string state){
        var box=new Grid{Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        if(state==Complete)box.Children.Add(Glyph("M2,7 L5.3,10.4 12,3.5",Green,14,14,2));
        else{
            bool weak=state==Review;
            box.Children.Add(new Ellipse{Width=12,Height=12,Stroke=Color(weak?Yellow:Red),
                StrokeThickness=1.65,Fill=Color(weak?"#FFE173":Paper)});
            if(weak)box.Children.Add(Glyph("M5,7 L9,7",Yellow,14,14,1.65));
        }
        AutomationProperties.SetName(box,state);box.ToolTip=state;return box;
    }
    [ThreadStatic] static ControlTemplate buttonSkin;
    static Button Btn(FrameworkElement content,Action go,string hint,double width=double.NaN,
                   double height=26,string bg="Transparent",string hover=Hover){
        if(buttonSkin==null){
            var f=new FrameworkElementFactory(typeof(Border));
            f.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
            f.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            f.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            buttonSkin=new ControlTemplate(typeof(Button)){VisualTree=f};
        }
        var b=new Button{Content=content,Template=buttonSkin,Background=Color(bg),
            Width=width,Height=height,Focusable=true,Cursor=Cursors.Hand,ToolTip=hint,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        b.MouseEnter+=(o,e)=>b.Background=Color(hover);
        b.MouseLeave+=(o,e)=>b.Background=Color(bg);
        b.GotKeyboardFocus+=(o,e)=>{if(Keyboard.IsKeyDown(Key.Tab))b.Background=Color("#DFE6F9");};
        b.LostKeyboardFocus+=(o,e)=>b.Background=Color(bg);
        b.Click+=(o,e)=>RunSafe(go);
        AutomationProperties.SetName(b,hint);return b;
    }
    static void RunSafe(Action f){
        try{f();}catch(Exception err){MessageBox.Show(err.Message,"目标画板");}
    }
    static Button TextBtn(string text,Action go,string hint,string color=Muted,double size=12){
        var label=Txt(text,size,color);label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=Pad(7,0,7,0);
        return Btn(label,go,hint);
    }
    static void Separator(Panel parent){parent.Children.Add(new Border{Background=Color(LineColor),Height=1});}
    ContextMenu placeholder;
    ContextMenu DeferredMenu {get{return placeholder??(placeholder=new ContextMenu());}}
    static string MenuPath(string title){
        if(title=="重命名"||title=="编辑方案")return Pencil;
        if(title=="在同级新增"||title=="新建项目")return "M2,4 H12 M2,10 H6 M10,7 V13 M7,10 H13";
        if(title=="新增下一级")return "M2,2 V9 H6 M10,6 V12 M7,9 H13";
        if(title=="上移")return "M7,12 V2 M2.5,6.5 L7,2 11.5,6.5";
        if(title=="下移")return "M7,2 V12 M2.5,7.5 L7,12 11.5,7.5";
        if(title.StartsWith("移到"))return "M12,5 V4 H7 L5,2 H1 V12 H6 M7,9 H13 M10,6 L13,9 10,12";
        if(title.StartsWith("删除"))return "M1.5,4 H12.5 M5,4 V2 H9 V4 M3,4 L4,12 H10 L11,4 M6,6.5 V9.5 M8,6.5 V9.5";
        if(title.Contains("汇总"))return "M1.5,4 H6 V1.5 M1.7,4 A5.5,5.5 0 1 1 2,10";
        if(title=="关闭画板")return "M2.5,2.5 L11.5,11.5 M11.5,2.5 L2.5,11.5";
        if(title=="切换项目"||title=="项目与分区")return "M1,4 H12 L9,1 M13,10 H2 L5,13";
        if(title=="关联对话")return "M2,2 H12 V10 H6 L3,12 V10 H2 Z M5,6 H9";
        if(title=="回到当前任务")return "M2,7 A5,5 0 1 1 12,7 A5,5 0 1 1 2,7 M5,7 H9 M7,5 V9";
        if(title.Contains("置顶"))return "M4,2 H10 M5,2 V6 L3,9 H11 L9,6 V2 M7,9 V13";
        if(title.Contains("撤销"))return "M5,2 L1.5,5.5 5,9 M2,5.5 H9 A3.2,3.2 0 0 1 9,12 H7";
        if(title=="恢复默认尺寸")return "M1,3 H13 V11 H1 Z M1,5 H13";
        return "M1.5,4 H6 L7.5,5.5 H12.5 V12 H1.5 Z";
    }
    static MenuItem Entry(string title,Action go,string state=null,bool selected=false){
        bool danger=title.StartsWith("删除");
        string ink=danger?Red:selected?Accent:Ink;
        var content=new DockPanel{Margin=Pad(10,0,10,0)};
        var icon=state==null?Glyph(MenuPath(title),danger?Red:selected?Accent:"#62748F",14,14,1.35):Icon(state);
        icon.ToolTip=null;
        var tile=new Grid{Width=18,Margin=Pad(0,0,9,0)};tile.Children.Add(icon);Add(content,tile);
        if(selected)Add(content,Glyph("M2,7 L5.5,10.5 12,3.5",Accent,14,14,1.7),Dock.Right);
        int split=title.IndexOf("    ",StringComparison.Ordinal);
        if(split>0)Add(content,Txt(title.Substring(split).Trim(),11,Muted),Dock.Right);
        var text=Txt(split>0?title.Substring(0,split):title,12.5,ink,selected);
        text.MaxWidth=180;Add(content,text);
        var frame=new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
        frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentSourceProperty,"Header");frame.AppendChild(presenter);
        var template=new ControlTemplate(typeof(MenuItem)){VisualTree=frame};
        var highlight=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};
        highlight.Setters.Add(new Setter(Control.BackgroundProperty,Color(danger?"#FFF0EF":selected?"#DFEAFE":"#EDF3FB")));
        template.Triggers.Add(highlight);
        var m=new MenuItem{Header=content,Template=template,Height=30,MinWidth=164,Cursor=Cursors.Hand,
            Background=Color(selected?"#EBF2FE":"Transparent"),Margin=Pad(0,0,0,1)};
        AutomationProperties.SetName(m,title);
        if(selected)AutomationProperties.SetHelpText(m,"当前状态");
        if(title.Length>14)m.ToolTip=title;
        m.Click+=(o,e)=>RunSafe(go);return m;
    }
    static Separator Rule(){
        var line=new FrameworkElementFactory(typeof(Border));
        line.SetValue(Border.BackgroundProperty,Color("#E4EAF2"));
        line.SetValue(FrameworkElement.HeightProperty,1d);
        return new Separator{Template=new ControlTemplate(typeof(Separator)){VisualTree=line},Margin=Pad(9,4,9,5),Height=1};
    }
    static ContextMenu Menu(){
        var box=new FrameworkElementFactory(typeof(Border));
        box.SetValue(Border.BackgroundProperty,Brushes.White);
        box.SetValue(Border.BorderBrushProperty,Color("#D4DFEC"));
        box.SetValue(Border.BorderThicknessProperty,new Thickness(1));
        box.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
        box.SetValue(Border.PaddingProperty,new Thickness(5));
        box.SetValue(FrameworkElement.MarginProperty,new Thickness(6,5,6,8));
        box.SetValue(UIElement.EffectProperty,new System.Windows.Media.Effects.DropShadowEffect{
            Color=System.Windows.Media.Color.FromRgb(31,53,94),BlurRadius=10,ShadowDepth=2,Opacity=.18});
        var sc=new FrameworkElementFactory(typeof(ScrollViewer));
        sc.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
        sc.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);
        sc.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));box.AppendChild(sc);
        return new ContextMenu{FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),
            Background=Brushes.Transparent,HasDropShadow=false,MaxHeight=Math.Max(120,SystemParameters.WorkArea.Height-24),
            UseLayoutRounding=true,Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=box}};
    }
    void More(Button target){
        var m=Menu();
        m.Items.Add(Entry("新建项目",()=>BeginForm("new","root")));
        if(Data!=null)m.Items.Add(Entry("项目与分区",()=>Switch("projects")));
        if(P!=null){
            m.Items.Add(Entry("编辑方案",()=>BeginForm("plan","root")));
            if(CanUndo&&PanelMode!="projects")m.Items.Add(Entry("撤销上一步    Ctrl+Z",UndoEdit));
            m.Items.Add(Entry("关联对话",()=>Switch("chats")));
            if(P.Current()!=null)m.Items.Add(Entry("回到当前任务",Jump));
            m.Items.Add(Rule());
        }
        m.Items.Add(Entry(Top?"取消置顶":"窗口置顶",()=>{Top=!Top;if(Host!=null)Host.Topmost=Top;Draw();SaveLayout();}));
        m.Items.Add(Entry("恢复默认尺寸",ResetLayout));
        m.Items.Add(Entry("关闭画板",()=>{if(Host!=null)Host.Close();}));
        m.PlacementTarget=target;m.Placement=PlacementMode.Bottom;m.IsOpen=true;
    }
    void Switch(string mode){PanelMode=mode;Draw();}
    void Jump(){PanelMode="";ResumeView();Draw();}
    void Fold(){Folded=!Folded;Draw();SaveLayout();}
    DockPanel Header(Project p,Node current,List<Node> branch){
        var top=new DockPanel{Height=Folded?36:35,Margin=Pad(9,0,6,0)};
        top.Background=Brushes.Transparent;
        var collapse=Glyph(Folded?"M3,5 L7,9 11,5":"M2,7 L12,7",Muted);
        Add(top,Btn(collapse,Fold,"折叠或展开",24),Dock.Right);
        if(!Folded){
            Button tools=null;
            tools=Btn(Glyph("M2,7 h0.1 M7,7 h0.1 M12,7 h0.1",Muted,14,14,2.3),()=>More(tools),"更多选项",24);
            Add(top,tools,Dock.Right);
            if(p!=null&&PanelMode==""){
                var edit=Tool(Pencil,Editing?"退出目录编辑":"编辑目录",EditMode,26,Editing);
                edit.ToolTip=Editing?"返回浏览  ·  Ctrl+E":"编辑目录  ·  Ctrl+E";Add(top,edit,Dock.Right);
            }
        }
        if(PanelMode!=""&&!Folded){
            var back=Btn(Glyph("M9,3 L5,7 9,11",Muted),()=>Switch(""),"返回画板",23);
            Add(top,back);
            Add(top,Txt(PanelMode=="projects"?"项目与分区":"关联对话",13,Ink,true));
            return top;
        }
        if(p!=null&&branch!=null&&branch.Count>0){
            var count=Txt(branch.Count(Finished)+" / "+branch.Count,11.5,Muted,true);
            count.Margin=Pad(6,0,6,0);count.ToolTip="当前列表已完成 / 已列出";
            System.Windows.Documents.Typography.SetNumeralAlignment(count,FontNumeralAlignment.Tabular);
            Add(top,count,Dock.Right);
        }
        if(Folded&&current!=null){
            var mark=Icon(summary[current]);mark.Margin=Pad(1,0,5,0);Add(top,mark);
        }
        if(p==null){
            var name=Txt(ErrorText!=""?"进度读取失败":"目标画板",13,Ink,true);Add(top,name);
        }else if(Folded){
            var topic=current!=null&&(p.AnswersUnder(p.Get(current.Parent))||Project.HasBody(current))?p.Get(current.Parent):current;
            var s=Txt(topic==null?p.Name:topic.Name,12.5,Ink,true);
            Add(top,Btn(s,Fold,p.Name+"  "+p.PathOf(topic)));
        }else{
            var switcher=new DockPanel{Margin=Pad(3,0,4,0),HorizontalAlignment=HorizontalAlignment.Left};
            Add(switcher,Glyph("M3,5.5 L7,9 11,5.5",Muted,14,14,1.4),Dock.Right);
            var t=Txt(p.Name,13.5,Ink,true);t.Margin=Pad(0,0,5,0);Add(switcher,t);
            var b=Btn(switcher,()=>Switch("projects"),"切换项目");b.ToolTip=p.Name+"  ·  切换项目与管理分区";Add(top,b);
        }
        return top;
    }
    void Crumbs(Panel root,Project p,Node parent,bool answers){
        var path=p.Trail(parent);
        if(answers&&parent!=null)path.RemoveAt(path.Count-1);
        var line=new DockPanel{Height=27,Margin=Pad(8,0,10,0)};
        var level=Txt(answers?"复习":p.LevelName(path.Count),11.5,Muted);level.MaxWidth=55;level.ToolTip=level.Text;level.Margin=Pad(5,0,0,0);Add(line,level,Dock.Right);
        if(parent==null){
            var text=Txt("全部",11.5,Muted);text.Margin=Pad(6,0,0,0);Add(line,text);
        }else{
            if(path.Count>3)Add(line,Btn(Glyph("M9,3 L5,7 9,11",Muted),()=>Browse(parent.Parent),"上一级",21));
            var home=TextBtn("全局",()=>Browse("root"),"浏览全局",Muted,11.5);Add(line,home);
            bool shortPath=path.Count>3||Body.Width<290&&path.Count>2;
            if(shortPath){
                var extra=Btn(Txt("···",12,Muted),()=>{},"上级路径",20);
                extra.Click+=(s,e)=>{
                    var m=Menu();foreach(var a in path.Take(path.Count-2)){var n=a;m.Items.Add(Entry(n.Name,()=>Browse(n.Id)));}
                    m.PlacementTarget=extra;m.Placement=PlacementMode.Bottom;m.IsOpen=true;
                };
                Add(line,extra);
            }
            int keep=shortPath?2:path.Count;
            var parts=new Grid();
            int i=0;
            foreach(var a in path.Skip(path.Count-keep)){
                var n=a;bool last=n==parent;
                parts.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(last?1.05:1,GridUnitType.Star)});
                var part=new DockPanel();
                Add(part,Glyph("M3,3 L6.5,7 3,11","#ACAEB7",10,14,1.2));
                var label=Txt(n.Name,11.5,last?Ink:Muted,last);
                label.Margin=Pad(3,0,2,0);
                var b=Btn(label,()=>Browse(n.Id),p.PathOf(n));
                Add(part,b);Grid.SetColumn(part,i++);parts.Children.Add(part);
            }
            Add(line,parts);
        }
        root.Children.Add(line);
    }
    Project indexed;
    readonly Dictionary<Node,string> summary=new Dictionary<Node,string>();
    readonly Dictionary<string,List<Node>> childMap=new Dictionary<string,List<Node>>();
    void Index(Project p){
        if(p==indexed)return;
        indexed=p;summary.Clear();childMap.Clear();
        if(p==null)return;
        foreach(var n in p.Nodes){
            List<Node> group;
            if(!childMap.TryGetValue(n.Parent,out group))childMap[n.Parent]=group=new List<Node>();
            group.Add(n);
        }
        // Store validation guarantees parents precede descendants. A manual override wins.
        for(int i=p.Nodes.Count-1;i>=0;i--){
            var n=p.Nodes[i];List<Node> group;
            if(n.Manual!=null)summary[n]=n.Manual;
            else if(childMap.TryGetValue(n.Id,out group))
                summary[n]=group.All(Finished)?Complete:group.Any(c=>summary[c]==Review)?Review:Pending;
            else summary[n]=n.Checked?Complete:n.Weak?Review:Pending;
        }
    }
    bool Finished(Node n){return summary[n]==Complete;}
    string ChildCount(Node n){
        List<Node> group;
        if(n.Manual!=null)return "手动";
        return childMap.TryGetValue(n.Id,out group)?group.Count(Finished)+" / "+group.Count:"待展开";
    }
    void Progress(Panel root,Project p,List<Node> branch){
        var track=new Grid{Height=2,Background=Color("#E6E5E1"),Margin=Pad(13,0,13,0)};
        int done=branch.Count(Finished);
        if(done>0){
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(done,GridUnitType.Star)});
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(branch.Count-done,GridUnitType.Star)});
            track.Children.Add(new Border{Background=Color("#6779C8"),CornerRadius=new CornerRadius(1)});
        }
        track.ToolTip="本层已完成 "+done+" 项，共 "+branch.Count+" 项";
        root.Children.Add(track);
    }
    readonly HashSet<string> hiddenAnswers=new HashSet<string>();
    FrameworkElement AnswerCard(Project p,Node n,Border wrap,DockPanel row,bool leaf,bool active,string label,bool multiple){
        string key=p.Id+"|"+n.Id;
        bool open=Editing||!hiddenAnswers.Contains(key);
        var card=new StackPanel();
        wrap.Height=double.NaN;wrap.Child=card;
        wrap.Margin=Pad(3,2,3,7);wrap.CornerRadius=new CornerRadius(10);
        wrap.Background=Brushes.White;wrap.BorderThickness=new Thickness(1);
        wrap.BorderBrush=Color(active?"#C5D3ED":"#DDE2E9");
        row.Margin=Pad(4,3,5,3);row.Height=30;card.Children.Add(row);
        if(!leaf&&!Editing)Add(row,TextBtn("下一级",()=>Browse(n.Id),"查看下一级",Accent),Dock.Right);
        var header=new DockPanel{Margin=Pad(1,0,6,0)};
        if(!Editing){
            var arrow=Glyph(open?"M3,9 L7,5 11,9":"M3,5 L7,9 11,5",Accent);
            arrow.Margin=Pad(4,0,0,0);Add(header,arrow,Dock.Right);
            Add(header,Txt(open?"收起":"展开",12,Accent),Dock.Right);
            if(multiple&&active){
                var current=Txt("当前",11,Accent);current.Margin=Pad(3,0,10,0);Add(header,current,Dock.Right);
            }
        }
        Add(header,Txt(label,12.5,Accent,true));
        var toggle=Btn(header,()=>{
            if(Editing){BeginForm("rename",n.Id);return;}
            if(open)hiddenAnswers.Add(key);else hiddenAnswers.Remove(key);
            reveal=n.Id;Draw();
        },(Editing?"编辑":open?"收起":"展开")+label,double.NaN,30,"Transparent",Active);
        toggle.ToolTip=null;Add(row,toggle);
        if(open){
            card.Children.Add(new Border{Height=1,Background=Color("#E7EBF2"),Margin=Pad(13,0,13,0)});
            var text=Txt(n.Name,14.5,"#303849");
            text.TextWrapping=TextWrapping.Wrap;text.TextTrimming=TextTrimming.None;
            text.LineHeight=24;text.Margin=Pad(14,9,14,13);
            if(!Editing&&leaf&&active)card.Children.Add(text);
            else{
                var body=Btn(text,()=>{if(Editing)BeginForm("rename",n.Id);else if(leaf)Focus(n.Id);else Browse(n.Id);},
                    (Editing?"编辑":leaf?"定位到":"查看")+label,double.NaN,double.NaN,"Transparent","#F5F8FD");
                body.ToolTip=null;card.Children.Add(body);
            }
        }
        return wrap;
    }
    FrameworkElement ItemRow(Project p,Node n,bool leaf,bool active,bool first,bool last,bool wrapTitle=false,string answer=null){
        string state=summary[n];
        bool done=state==Complete;
        var row=new DockPanel{Margin=Pad(0,0,0,0),Height=Row-2};
        var wrap=new Border{Child=row,CornerRadius=new CornerRadius(6),Background=Color(active?Active:"Transparent"),
            Margin=Pad(0,1,0,1),Height=Row-2};
        var status=Icon(state);
        var name=answer??n.Name;
        if(leaf){
            var mark=Btn(status,()=>Mark(n.Id,!done),(done?"撤销完成 ":"标记完成 ")+name,29,28,"Transparent","#E5E6E9");
            status.ToolTip=null;
            mark.ToolTip=state+"  ·  "+(done?"单击撤销":"单击完成")+"，右键选择状态";
            AutomationProperties.SetHelpText(mark,state+"。右键可选欠佳");
            Add(row,mark);
        }else{
            Button parentMark=null;
            status.ToolTip=null;
            parentMark=Btn(status,()=>OpenMenu(ItemMenu(p,n,false,true),parentMark),"设置状态 "+name,29,28);
            parentMark.ToolTip=state+"  ·  "+(n.Manual==null?"自动汇总":"手动设置")+"，点击更改";
            Add(row,parentMark);
        }
        wrap.ContextMenu=DeferredMenu;
        wrap.ContextMenuOpening+=(o,e)=>{
            if(P!=p||InForm){e.Handled=true;return;}
            wrap.ContextMenu=ItemMenu(p,n,leaf,false);
        };
        if(Editing)Controls(row,p,n,leaf,first,last);
        if(answer!=null)return AnswerCard(p,n,wrap,row,leaf,active,answer,!first||!last);
        var main=new DockPanel();
        if(!leaf&&!Editing){
            var arrow=Glyph("M5,3 L9,7 5,11","#878B96",14,14,1.4);
            arrow.Margin=Pad(2,0,6,0);Add(main,arrow,Dock.Right);
            var count=Txt(ChildCount(n),11,Muted);
            count.Margin=Pad(5,0,0,0);Add(main,count,Dock.Right);
        }
        if(active&&!Editing){
            var tag=Txt("当前",11,Accent,true);tag.Margin=Pad(4,0,leaf?10:3,0);Add(main,tag,Dock.Right);
        }
        var title=Txt(n.Name,13,active?Ink:done?Muted:Ink,active);
        title.Margin=Pad(1,0,4,0);Add(main,title);
        var pick=Btn(main,()=>{if(Editing)BeginForm("rename",n.Id);else if(leaf)Focus(n.Id);else Browse(n.Id);},(Editing?"重命名 ":leaf?"定位到 ":"查看 ")+n.Name,double.NaN,28,
                     "Transparent",active?"#DEE4F7":Hover);
        pick.ToolTip=n.Name+"  ·  "+state+(Editing?"  ·  点击改名":leaf?"  ·  点击定位":"  ·  查看下一级");
        if(wrapTitle){
            wrap.Height=row.Height=pick.Height=double.NaN;pick.MinHeight=28;
            title.TextWrapping=TextWrapping.Wrap;title.TextTrimming=TextTrimming.None;
            title.Margin=Pad(2,6,5,6);title.LineHeight=20;
        }
        Add(row,pick);return wrap;
    }
    void StatusBar(Panel parent,Project p,Node node){
        var footer=new UniformGrid{Columns=3,Rows=1,Height=32,Margin=Pad(6,0,6,1)};
        string selected=node==null?null:summary[node];
        foreach(var code in new[]{Complete,Review,Pending}){
            string state=code;
            var group=Horizontal();group.HorizontalAlignment=HorizontalAlignment.Center;
            var icon=Icon(state);icon.ToolTip=null;group.Children.Add(icon);
            var desc=Txt(state==Complete?"完成":state,11.5,Muted);
            desc.Margin=Pad(4,0,0,0);group.Children.Add(desc);
            if(node==null){footer.Children.Add(group);continue;}
            var b=Btn(group,()=>SetStatus(node.Id,state),state==Complete?"完成这一步":"标为"+state,double.NaN,25,
                selected==state?"#F0EFEB":"Transparent","#E7E7E4");
            b.ToolTip="将"+(answerPanel!=null?"当前答案":"「"+node.Name+"」")+"标为"+state;
            b.Margin=Pad(3,0,3,0);footer.Children.Add(b);
        }
        parent.Children.Add(footer);
    }
    void Foot(Panel root,Project p,Node parent,Node now,bool leaf){
        Separator(root);
        if(now!=null&&p.IsLeaf(now)&&now.Parent==View){StatusBar(root,p,now);return;}
        if(now==null&&parent==null){StatusBar(root,p,null);return;}
        var bar=new DockPanel{Height=33,Margin=Pad(8,0,8,0)};
        if(parent!=null&&parent!=now)
            Add(bar,TextBtn("定位到此",()=>Focus(parent.Id),"以此处为当前进度",Accent),Dock.Right);
        if(now!=null&&now!=parent){
            bool isAnswer=p.AnswersUnder(p.Get(now.Parent))||Project.HasBody(now);
            var b=TextBtn(isAnswer?"回到当前题":"回到  "+now.Name,Jump,"回到学习位置",Accent);
            b.ToolTip=p.PathOf(isAnswer?p.Get(now.Parent):now);Add(bar,b);
        }else if(parent!=null&&now==parent){
            var next=p.Children(parent).FirstOrDefault(n=>!Finished(n));
            if(next!=null)Add(bar,TextBtn(answerPanel!=null?"定位到答案":"继续  "+next.Name,()=>Focus(next.Id),"继续下一项",Accent));
            else Add(bar,TextBtn("上一级",()=>Browse(parent.Parent),"浏览上一级",Accent));
        }else{
            var t=Txt(p.Children(parent).Count==0?"尚未展开":leaf?"选择一项开始":"点击标题展开",11.5,Muted);t.Margin=Pad(6,0,0,0);Add(bar,t);
        }
        root.Children.Add(bar);
    }
    void Route(Panel root,Project p,Node current,Node parent,List<Node> branch){
        bool answers=p.AnswersUnder(parent);
        bool readingAnswers=answers||branch.Any(Project.HasBody);
        Progress(root,p,branch);Crumbs(root,p,parent,answers);
        var trail=p.Trail(current);
        bool leaf=branch.All(n=>!childMap.ContainsKey(n.Id));
        string levelName=p.LevelName(p.Depth(parent));
        int cursor=branch.FindIndex(n=>reveal==null?trail.Contains(n):n.Id==reveal);
        if(cursor<0)cursor=0;
        if(branch.Count==0){
            var empty=new StackPanel{Margin=Pad(13,3,13,3)};
            empty.Children.Add(Hint(Editing?"点下方「新增」添加这一层的内容。":"这里还没有"+p.LevelName(p.Depth(parent))+"。"));
            if(!Editing){
                var actions=Horizontal();
                actions.Children.Add(TextBtn("＋ 自己添加",()=>BeginForm("add",View),"手动新增",Accent));
                if(parent!=null)actions.Children.Add(TextBtn("复制拆分指令",()=>Clipboard.SetText(Instruction(p,parent)),"复制给 Agent 的指令"));
                empty.Children.Add(actions);
            }
            viewport=new ScrollViewer{Content=empty,Height=Editing?36:62,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};root.Children.Add(viewport);
        }else if(readingAnswers||(!Editing&&branch.Count<=80&&levelName.Contains("问题"))){
            var rows=new StackPanel{Margin=Pad(7,0,7,0)};
            if(readingAnswers)answerPanel=rows;
            if(answers&&parent!=null){
                var question=Txt(parent.Name,15.5,Ink,true);
                question.TextTrimming=TextTrimming.None;question.LineHeight=24;
                question.TextWrapping=TextWrapping.Wrap;question.Margin=Pad(8,4,8,9);
                rows.Children.Add(question);
            }
            double top=0;
            for(int i=0;i<branch.Count;i++){
                var item=branch[i];
                string label=answers||Project.HasBody(item)?(branch.Count==1?"参考答案":"参考答案 "+(i+1)):null;
                var line=ItemRow(p,item,!childMap.ContainsKey(item.Id),trail.Contains(item),i==0,i==branch.Count-1,true,label);
                rows.Children.Add(line);
                if(!readingAnswers&&i<cursor){line.Measure(new Size(Body.Width-34,double.PositiveInfinity));top+=line.DesiredSize.Height;}
            }
            rows.Measure(new Size(Body.Width-20,double.PositiveInfinity));
            viewport=new ScrollViewer{Content=rows,Height=Math.Min(310,Math.Ceiling(rows.DesiredSize.Height)+2),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            // Earlier answers can span pages. Position from the final wrapped layout, including the scrollbar.
            if(readingAnswers&&cursor>0){
                var sc=viewport;
                var target=rows.Children[rows.Children.Count-branch.Count+cursor];
                sc.Loaded+=(o,e)=>sc.ScrollToVerticalOffset(target.TranslatePoint(new Point(),rows).Y);
            }
            scrollKey=readingAnswers?null:p.Id+"|wrapped|"+View+"|"+(p.Focus??"");
            double offset;
            if(scrollKey!=null&&reveal==null&&anchors.TryGetValue(scrollKey,out offset))top=offset;
            reveal=null;viewport.ScrollToVerticalOffset(top);root.Children.Add(viewport);
        }else ScrollList(root,branch.Count,Row,cursor,i=>ItemRow(p,branch[i],!childMap.ContainsKey(branch[i].Id),trail.Contains(branch[i]),i==0,i==branch.Count-1));
        root.Children.Add(new Border{Height=4});
        if(Editing)EditFoot(root,p,parent);else Foot(root,p,parent,current,leaf);
    }
    void Info(Panel root,string words,string instruction){
        var panel=new StackPanel{Margin=Pad(14,7,14,8)};
        var label=Txt(words,12,Muted);label.TextWrapping=TextWrapping.Wrap;label.LineHeight=19;label.MaxHeight=57;label.ToolTip=words;
        panel.Children.Add(label);
        if(instruction!=null){
            var text=Txt("复制给 Agent 的指令",12,Accent,true);text.Margin=Pad(9,0,9,0);
            var b=Btn(text,()=>{Clipboard.SetText(instruction);text.Text="已复制";},"复制指令",double.NaN,27,Active,"#DDE3F7");
            b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=Pad(0,8,0,0);panel.Children.Add(b);
        }
        root.Children.Add(panel);
    }
    FrameworkElement Choice(string title,string details,bool active,Action go){
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=Pad(10,0,10,0)};
        stack.Children.Add(Txt(title,13,active?Accent:Ink,active));
        stack.Children.Add(Txt(details,11.5,Muted));
        var b=Btn(stack,go,title,double.NaN,42,active?Active:"Transparent");b.Margin=Pad(0,1,0,1);
        b.ToolTip=title+"  ·  "+details;
        return b;
    }
    void Chooser(Panel root,Project p){
        Separator(root);
        IList<Func<FrameworkElement>> choices=new List<Func<FrameworkElement>>();
        if(p.Links.Count==0)Info(root,"在需要关联的 Codex 对话中使用这条指令。",Instruction(p,null));
        foreach(var t in p.Links){
            var chat=t;
            choices.Add(()=>Choice(chat.Label,"打开 Codex  ›  "+chat.Thread.Substring(0,Math.Min(8,chat.Thread.Length)),false,
              ()=>Process.Start(new ProcessStartInfo(Service.ChatAddress(chat.Thread)){UseShellExecute=true})));
        }
        ScrollList(root,choices.Count,44,0,i=>choices[i]());root.Children.Add(new Border{Height=5});
    }
    public void Draw(){
        if(InForm&&viewport!=null&&viewport.Content==form.Fields)return;
        Remember();
        var p=ErrorText==""?P:null;
        Index(p);
        var now=p==null?null:p.Current();
        Node parent=null;
        if(p!=null){
            if(!Folded)parent=p.Get(View);
            else if(now!=null)parent=p.Get(now.Parent);
        }
        var branch=p==null?null:p.Children(parent);
        var root=new StackPanel();
        var shell=new Grid();shell.Children.Add(root);
        Body=new Border{Width=Folded?FoldWidth:layout.WindowWidth,Child=shell,CornerRadius=new CornerRadius(Folded?16:12),
            Background=Color(Paper),BorderBrush=Color("#CCCBC7"),BorderThickness=new Thickness(1),SnapsToDevicePixels=true};
        Body.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"));
        TextOptions.SetTextFormattingMode(Body,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(Body,TextRenderingMode.Grayscale);
        if(InForm)DrawForm(root);else root.Children.Add(Header(p,now,branch));
        if(!Folded&&!InForm){
            if(ErrorText!=""){
                Info(root,ErrorText,null);root.Children.Add(TextBtn("重新读取",()=>Refresh(true),"重新读取进度",Accent));
            }else if(PanelMode=="projects"){
                ProjectList(root);
            }else if(p==null){
                Separator(root);
                var start=new StackPanel();start.Children.Add(TextBtn("＋ 新建项目",()=>BeginForm("new","root"),"新建项目",Accent));
                start.Children.Add(TextBtn("项目与分区",()=>Switch("projects"),"项目与分区",Accent));
                Info(start,"也可以在对话里说「写入目标画板」。",Instruction(null,null));
                viewport=new ScrollViewer{Content=start,Height=104,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};root.Children.Add(viewport);
            }else if(PanelMode!="")Chooser(root,p);
            else Route(root,p,now,parent,branch);
        }
        if(!Folded){
            var cue=Glyph("M4,11 L11,4 M8.5,11 L11,8.5","#A0A3AC",14,14,1.2);
            cue.IsHitTestVisible=false;cue.HorizontalAlignment=HorizontalAlignment.Right;cue.VerticalAlignment=VerticalAlignment.Bottom;
            cue.Margin=Pad(0,0,1,1);shell.Children.Add(cue);
        }
        Body.Measure(new Size(Body.Width,double.PositiveInfinity));
        var natural=Math.Ceiling(Body.DesiredSize.Height);
        reserved=natural-(viewport==null?0:viewport.Height);
        Body.Height=Folded||layout.WindowHeight==0?natural:layout.WindowHeight;
        if(InForm&&layout.WindowHeight!=0)Body.Height=Math.Max(Body.Height,Math.Min(natural,form.Destination==null?260:330));
        if(!Folded&&!InForm&&PanelMode=="projects"&&layout.WindowHeight!=0)
            Body.Height=Math.Max(Body.Height,Math.Min(natural,202));
        FitView();
        if(Host!=null){
            double right=Host.Left+Host.Width;
            Host.Content=Body;Host.Width=Body.Width;Host.Height=Body.Height;
            if(!double.IsNaN(right))Host.Left=right-Host.Width;
            FitScreen();
        }
    }
    [STAThread] public static void Main(){
       bool fresh;
       using(var one=new Mutex(true,@"Local\WhalePet_Board_Window_v1",out fresh)){
         if(!fresh){try{using(var signal=EventWaitHandle.OpenExisting(@"Local\WhalePet_Board_Show_v1"))signal.Set();}catch(WaitHandleCannotBeOpenedException){}return;}
         using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\WhalePet_Board_Show_v1")){
          var b=new Desktop(new Store());
          b.Host=new Window{Title="目标画板",Width=b.Body.Width,Height=b.Body.Height,WindowStyle=WindowStyle.None,
           ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,
           Topmost=true,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual};
          b.Attach();
          var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(750)};
          timer.Tick+=(o,e)=>{
             if(ev.WaitOne(0)&&!b.InForm&&!b.sorting&&!b.gesture.Busy){
                b.Folded=false;b.Host.Topmost=b.Top;b.Jump();
             }
             b.Refresh();
          };
          timer.Start();new Application().Run(b.Host);timer.Stop();
         }
       }
    }
 }
}
