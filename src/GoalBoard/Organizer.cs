using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoalBoard {
 public partial class Desktop {
    const double ProjectHeight=42;
    readonly HashSet<string> closedGroups=new HashSet<string>();
    State undoBoard;
    int undoRevision=-1;
    // Only the last organization change may be undone, before any other writer commits.
    void ChangeBoard(int revision,Action<State> edit){
        var before=Data;
        var next=Disk.Change(s=>{
            if(s.Revision!=revision||before.Revision!=revision)
                throw new Exception("项目列表已更新。请重新打开后核对。");
            edit(s);
        });
        if(next.Revision!=revision){undoBoard=before;undoRevision=next.Revision;}
        form=null;
        ApplyState(next,null);
    }
    void UndoBoard(){
        if(undoBoard==null||InForm)return;
        var old=Store.Json().Deserialize<State>(Store.Json().Serialize(undoBoard));
        var next=Disk.Change(s=>{
            if(s.Revision!=undoRevision)throw new Exception("列表已更新，已保留最新内容。");
            // Preserve monotonic ID counters and invalidate stale project drafts.
            foreach(var p in old.Projects){
                var now=s.Projects.Find(x=>x.Id==p.Id);
                if(now==null||now.Name!=p.Name)p.Version=(now==null?p.Version:now.Version)+1;
            }
            s.Sections=old.Sections;s.Projects=old.Projects;s.Active=old.Active;s.Bindings=old.Bindings;
        });
        closedGroups.Clear();reveal=next.Active;ApplyState(next,null);
    }
    void EditGroup(string id,bool remove){
        var g=id==null?null:Data.Group(id);
        var d=new Draft{Revision=Data.Revision,Removing=remove,Header=remove?"删除分区":g==null?"新建分区":"重命名分区"};
        if(remove){
            int count=Data.Projects.Count(p=>p.SectionId==id);
            d.Fields.Children.Add(Hint("「"+g.Name+"」",Ink));
            d.Fields.Children.Add(Hint(count==0?"该分区为空。":count+" 个项目将移到「未分区」，目录和进度全部保留。"));
            d.Organize=s=>{s.RemoveSection(id);closedGroups.Remove(null);reveal=State.Inbox;};
        }else{
            d.Title=Field(d,"分区名称",g==null?"":g.Name,100);
            d.Organize=s=>{reveal=s.SaveSection(id,d.Title.Text).Id;};
        }
        ShowDraft(d);
    }
    ComboBox SectionPicker(Draft d,Project except){
        var combo=new ComboBox{MinHeight=32,FontSize=13,MaxDropDownHeight=210,Margin=Pad(0,3,0,4)};
        foreach(var g in Data.Sections.Concat(new Section[]{null})){
            var id=g==null?null:g.Id;
            if(except!=null&&except.SectionId==id)continue;
            var name=g==null?State.Inbox:g.Name;
            combo.Items.Add(new ComboBoxItem{Content=name,Tag=id,ToolTip=name,MaxWidth=Math.Max(170,Body.Width-60)});
        }
        combo.SelectedIndex=except==null?combo.Items.Count-1:0;
        d.Fields.Children.Add(combo);return combo;
    }
    void EditProject(Project item,string mode){
        var d=new Draft{Revision=Data.Revision};
        if(mode=="move"){
            d.Header="移到分区";
            d.Fields.Children.Add(Hint(item.Name,Ink));
            d.Focus=d.Destination=SectionPicker(d,item);
            d.Organize=s=>{
                var choice=(ComboBoxItem)d.Destination.SelectedItem;
                Place(s,item.Id,(string)choice.Tag,null,false);
            };
        }else if(mode=="rename"){
            d.Header="重命名项目";
            d.Title=Field(d,"项目名称",item.Name,100);
            d.Organize=s=>{
                var p=s.Match(item.Id);string name=Service.Title(d.Title.Text);
                CheckProject(s,name,p.Id);
                if(name!=p.Name){p.Name=name;p.Version++;}
                reveal=p.Id;
            };
        }else if(mode=="delete"){
            d.Header="删除项目";d.Removing=true;
            d.Fields.Children.Add(Hint("「"+item.Name+"」",Ink));
            d.Fields.Children.Add(Hint("将删除 "+item.Nodes.Count+" 个目录项及其进度，并解除项目的对话关联。原对话会保留。",Red));
            d.Organize=s=>s.RemoveProject(item.Id);
        }else throw new Exception("无效操作。");
        ShowDraft(d);
    }
    void Place(State s,string id,string group,string neighbor,bool after){
        s.PlaceProject(id,group,neighbor,after);closedGroups.Remove(group);reveal=id;
    }
    sealed class BoardRow {
        public Project Item;
        public string Group,Name;
        public int Count,Index,Members;
        public string Key {get{return Item==null?Group??State.Inbox:Item.Id;}}
    }
    ContextMenu BoardMenu(BoardRow row,List<BoardRow> all){
        var expected=Data;
        var menu=Menu();
        Action<string,Action> add=(name,go)=>menu.Items.Add(Entry(name,()=>{
            if(Data.Revision!=expected.Revision||PanelMode!="projects"||InForm||sorting)throw new Exception("请在最新列表中重新选择。");
            go();
        }));
        var p=row.Item;
        if(p==null){
            add("重命名",()=>EditGroup(row.Group,false));
            Action<int> shift=delta=>ChangeBoard(expected.Revision,s=>{s.ShiftSection(row.Group,delta);reveal=row.Group;});
            if(row.Index>0)add("上移",()=>shift(-1));
            if(row.Index+1<row.Count)add("下移",()=>shift(1));
            menu.Items.Add(Rule());
            add("删除分区…",()=>EditGroup(row.Group,true));
        }else{
            add("重命名",()=>EditProject(p,"rename"));
            if(Data.Sections.Count>0)add("移到分区…",()=>EditProject(p,"move"));
            int pos=all.IndexOf(row);
            Action<int> shift=delta=>ChangeBoard(expected.Revision,s=>Place(s,p.Id,row.Group,all[pos+delta].Item.Id,delta>0));
            if(row.Index>0)add("上移",()=>shift(-1));
            if(row.Index+1<row.Count)add("下移",()=>shift(1));
            menu.Items.Add(Rule());
            add("删除项目…",()=>EditProject(p,"delete"));
        }
        return menu;
    }
    FrameworkElement BoardLine(BoardRow row,List<BoardRow> rows){
        var p=row.Item;
        var line=new DockPanel{Height=ProjectHeight-4,Margin=Pad(0,2,0,2)};
        var wrap=new Border{Child=line,Height=ProjectHeight,CornerRadius=new CornerRadius(7),
            Background=Color(p==null?"#EEF1F5":p==P?Active:"Transparent")};
        if(p!=null||row.Group!=null){
            Button more=null;
            more=Btn(Glyph(Dots,Muted,14,14,2),()=>OpenMenu(BoardMenu(row,rows),more),
                (p==null?"管理分区 ":"管理项目 ")+row.Name,27,28);
            Add(line,more,Dock.Right);
            wrap.ContextMenu=DeferredMenu;
            wrap.ContextMenuOpening+=(o,e)=>wrap.ContextMenu=BoardMenu(row,rows);
        }
        if(p==null){
            var head=new DockPanel{Margin=Pad(6,0,8,0)};
            var count=Txt(row.Members.ToString(),11.5,Muted);
            count.Margin=Pad(6,0,0,0);Add(head,count,Dock.Right);
            bool closed=closedGroups.Contains(row.Group);
            Add(head,Glyph(closed?"M5,3 L9,7 5,11":"M3,5 L7,9 11,5",Muted));
            var name=Txt(row.Name,12.5,Ink,true);name.Margin=Pad(6,0,0,0);Add(head,name);
            Add(line,Btn(head,()=>{
                if(!closedGroups.Add(row.Group))closedGroups.Remove(row.Group);
                reveal=row.Key;Draw();
            },(closed?"展开 ":"收起 ")+row.Name,double.NaN,34,"Transparent","#E3E9F2"));
        }else{
            var grip=new Border{Width=25,Background=Brushes.Transparent,Cursor=Cursors.SizeAll,Tag="ProjectGrip",
                ToolTip="按住拖到分区或其他项目旁",Child=Glyph("M5,3 h.1 M9,3 h.1 M5,7 h.1 M9,7 h.1 M5,11 h.1 M9,11 h.1","#8491A5",14,14,2)};
            grip.MouseLeftButtonDown+=(o,e)=>{e.Handled=true;BeginSort(row,rows,e.GetPosition(viewport));};
            Add(line,grip);
            var n=p.Current();
            string detail=n==null?"尚未定位":p.PathOf(n)+"  ·  "+p.Status(n);
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            stack.Children.Add(Txt(p.Name,13,p==P?Accent:Ink,p==P));
            stack.Children.Add(Txt(detail,11,Muted));
            var pick=Btn(stack,()=>SwitchProject(p.Id),p.Name,double.NaN,38,"Transparent","#E7ECF5");
            pick.Tag="ProjectGrip";
            Point press=new Point();
            pick.PreviewMouseLeftButtonDown+=(o,e)=>press=e.GetPosition(viewport);
            pick.PreviewMouseMove+=(o,e)=>{
                if(!pick.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
                var pos=e.GetPosition(viewport);
                if(Math.Abs(pos.Y-press.Y)<SystemParameters.MinimumVerticalDragDistance&&
                   Math.Abs(pos.X-press.X)<SystemParameters.MinimumHorizontalDragDistance)return;
                BeginSort(row,rows,press);
                if(sorting){e.Handled=true;Aim(pos);}
            };
            pick.ToolTip=p.Name+"  ·  "+detail+"  ·  拖动整理";Add(line,pick);
        }
        return wrap;
    }
    void ProjectList(Panel root){
        Separator(root);
        var rows=BoardRows();
        var key=reveal??Data.Active;
        int cursor=Math.Max(0,rows.FindIndex(x=>x.Key==key));
        ScrollList(root,rows.Count,ProjectHeight,cursor,i=>BoardLine(rows[i],rows));
        BoardFooter(root);
    }
    List<BoardRow> BoardRows(){
        var rows=new List<BoardRow>();
        var groups=Data.Projects.ToLookup(x=>x.SectionId);
        foreach(var g in Data.Sections.Concat(new Section[]{null})){
            string id=g==null?null:g.Id;
            var items=groups[id].ToList();
            rows.Add(new BoardRow{Group=id,Name=g==null?State.Inbox:g.Name,Index=Data.Sections.IndexOf(g),Count=Data.Sections.Count,Members=items.Count});
            if(closedGroups.Contains(id))continue;
            for(int i=0;i<items.Count;i++)
                rows.Add(new BoardRow{Group=id,Name=items[i].Name,Item=items[i],Index=i,Count=items.Count});
        }
        return rows;
    }
    void BoardFooter(Panel root){
        var bar=new DockPanel{Height=37,Margin=Pad(7,0,12,0)};
        var undo=Tool("M5,2.5 L1.8,5.5 5,8.5 M2,5.5 H8.5 C13,5.5 13,11.5 8.5,11.5 H6","撤销上次整理",UndoBoard,26);
        if(undoBoard==null){undo.IsEnabled=false;undo.Opacity=.35;}
        Add(bar,undo,Dock.Right);
        Add(bar,TextBtn("＋ 新建分区",()=>EditGroup(null,false),"新建分区",Accent));
        Add(bar,TextBtn("＋ 新建项目",()=>BeginForm("new","root"),"新建项目",Accent));
        bar.LastChildFill=false;Separator(root);root.Children.Add(bar);
    }

    // Capture the stable viewport, not a row that virtualization can recycle.
    bool sorting;
    BoardRow sourceRow,dropRow;
    bool dropAfter;
    List<BoardRow> sortRows;
    Grid sortLayer;
    Border guide;
    Point startPoint;
    DispatcherTimer scrollTimer;
    void BeginSort(BoardRow row,List<BoardRow> rows,Point start){
        if(sorting||switching||InForm||!viewport.CaptureMouse())return;
        viewport.Focus();
        ArmSort(row,rows,start);
        scrollTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(110)};
        scrollTimer.Tick+=ScrollSort;scrollTimer.Start();
    }
    void ArmSort(BoardRow row,List<BoardRow> rows,Point start){
        sorting=true;sourceRow=row;sortRows=rows;startPoint=start;

        guide=new Border{VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false,CornerRadius=new CornerRadius(5),
            BorderBrush=Color(Accent),Background=Color("#224E78D3")};
        guide.Visibility=Visibility.Hidden;
        sortLayer.Children.Add(guide);
        viewport.PreviewMouseMove+=SortMove;
        viewport.PreviewMouseLeftButtonUp+=SortUp;
        viewport.LostMouseCapture+=SortLost;
        viewport.Cursor=Cursors.SizeAll;
    }
    void SortMove(object sender,MouseEventArgs e){
        if(e.LeftButton!=MouseButtonState.Pressed){EndSort(false);return;}
        e.Handled=true;Aim(e.GetPosition(viewport));
    }
    void SortUp(object sender,MouseButtonEventArgs e){
        e.Handled=true;Aim(e.GetPosition(viewport));RunSafe(()=>EndSort(true));
    }
    void SortLost(object sender,MouseEventArgs e){if(sorting&&!viewport.IsMouseCaptured)EndSort(false);}
    void ScrollSort(object sender,EventArgs e){
        if(Mouse.LeftButton!=MouseButtonState.Pressed){EndSort(false);return;}
        var pos=Mouse.GetPosition(viewport);
        if(pos.X<0||pos.X>viewport.ActualWidth||pos.Y<0||pos.Y>=viewport.ActualHeight||Math.Abs(pos.Y-startPoint.Y)<5){
            Aim(pos);return;
        }
        int step=pos.Y<14?-1:pos.Y>viewport.ActualHeight-14?1:0;
        if(step!=0){
            viewport.ScrollToVerticalOffset(viewport.VerticalOffset+step*ProjectHeight);
            viewport.UpdateLayout();
        }
        Aim(pos);
    }
    void Aim(Point pos){
        dropRow=null;guide.Visibility=Visibility.Hidden;
        if(pos.X<0||pos.X>=viewport.ActualWidth||pos.Y<0||pos.Y>=viewport.ActualHeight)return;
        double offset=viewport.VerticalOffset;
        double y=pos.Y+offset;
        int index=(int)(y/ProjectHeight);
        if(index>=sortRows.Count)return;
        var target=sortRows[index];
        if(target==sourceRow)return;
        dropRow=target;
        bool header=target.Item==null;
        dropAfter=!header&&y-index*ProjectHeight>=ProjectHeight/2;
        double top=index*ProjectHeight-offset;
        double a=header?top:top+(dropAfter?ProjectHeight:0)-1;
        double b=Math.Min(viewport.ActualHeight,a+(header?ProjectHeight:3));
        guide.Margin=Pad(7,viewport.Margin.Top+Math.Max(0,a),12,0);
        guide.Height=Math.Max(0,b-Math.Max(0,a));
        guide.BorderThickness=new Thickness(header?1:2);
        guide.Visibility=Visibility.Visible;
    }
    void EndSort(bool commit){
        if(!sorting)return;
        sorting=false;
        if(scrollTimer!=null){scrollTimer.Stop();scrollTimer.Tick-=ScrollSort;scrollTimer=null;}
        viewport.PreviewMouseMove-=SortMove;
        viewport.PreviewMouseLeftButtonUp-=SortUp;
        viewport.LostMouseCapture-=SortLost;
        viewport.ClearValue(FrameworkElement.CursorProperty);
        if(viewport.IsMouseCaptured)viewport.ReleaseMouseCapture();
        ((Panel)guide.Parent).Children.Remove(guide);guide=null;
        var target=dropRow;var item=sourceRow.Item;
        sortRows=null;sourceRow=null;dropRow=null;
        if(commit&&target!=null)
            ChangeBoard(Data.Revision,s=>Place(s,item.Id,target.Group,target.Item==null?null:target.Item.Id,dropAfter));
    }
 }
}
