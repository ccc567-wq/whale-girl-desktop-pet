using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
namespace GoalBoard {
 public partial class Desktop {
    public bool Editing;
    public bool InForm {get{return form!=null;}}
    sealed class Snapshot {
        public string ProjectId,Json,View;
        public int Expected;
    }
    readonly List<Snapshot> history=new List<Snapshot>();
    bool CanUndo {get{return history.Count>0&&P!=null&&history.Last().ProjectId==P.Id&&history.Last().Expected==P.Version;}}
    void CheckHistory(){if(!CanUndo)history.Clear();}
    static void CheckProject(State s,string title,string except){
        if(System.Text.RegularExpressions.Regex.IsMatch(title,@"^[pP]\d+$")||
          s.Projects.Any(x=>x.Id!=except&&string.Equals(x.Name,title,StringComparison.OrdinalIgnoreCase)))
          throw new Exception("项目名已占用，请换一个名字。");
    }
    // Take the undo snapshot under the existing store lock. Never replace another session's chat links.
    void Commit(Action<State,Project> edit){
        var expected=P;Snapshot before=null;
        Disk.Change(d=>{
            var p=d.Match(expected.Id);
            if(d.Active!=p.Id||p.Version!=expected.Version)
                throw new Exception("其他窗口已修改项目。请保留输入，取消后核对最新内容。");
            var json=Store.Json();string old=json.Serialize(p);
            edit(d,p);
            if(old==json.Serialize(p))return;
            p.Version++;
            before=new Snapshot{ProjectId=p.Id,Json=old,View=View,Expected=p.Version};
        });
        if(before!=null){
            CheckHistory();history.Add(before);if(history.Count>12)history.RemoveAt(0);
        }
    }
    void TryUpdate(Action<Project> edit){
        try{Commit((d,p)=>edit(p));}finally{Refresh(true);}
    }
    public void UndoEdit(){
        if(!CanUndo||InForm)return;
        var h=history.Last();
        try{
            Disk.Change(s=>{
                var p=s.Match(h.ProjectId);
                if(s.Active!=p.Id||p.Version!=h.Expected)throw new Exception("进度已变化，已保留新内容。");
                var old=Store.Json().Deserialize<Project>(h.Json);
                CheckProject(s,old.Name,p.Id);
                p.Nodes=old.Nodes;p.Focus=old.Focus;p.Levels=old.Levels;p.Name=old.Name;
                p.Serial=Math.Max(p.Serial,old.Serial);p.Version++;
            });
            history.RemoveAt(history.Count-1);
            if(history.Count>0)history.Last().Expected=h.Expected+1;
            View=h.View;PanelMode="";
        }finally{Refresh(true);}
    }
    void Guard(Project project){
        if(P!=project||InForm)throw new Exception("画板已更新，请在当前列表中重新选择。");
    }
    public void ChooseState(string id,string state){
        if(InForm)return;
        var n=P.Get(id);
        if(!P.IsLeaf(n))TryUpdate(p=>p.SetManual(p.Get(id),state));
        else if(state==Complete||state==Pending||state==Review)SetStatus(id,state);
        else throw new Exception("请选择具体状态。");
    }
    public void ShiftItem(string id,int delta){
        reveal=id;TryUpdate(p=>p.Shift(p.Get(id),delta));
    }
    void EditMode(){
        Editing=!Editing;PanelMode="";Draw();
    }
    static Button Tool(string shape,string label,Action action,double width=24,bool on=false){
        return Btn(Glyph(shape,on?Accent:Muted,14,14,1.45),action,label,width,26,on?Active:"Transparent",on?"#DCE5F8":Hover);
    }
    const string Pencil="M2,9.8 L2,12 4.5,11.5 12,4 10,2 Z M8.4,3.6 L10.4,5.6";
    const string Dots="M2,7 h0.15 M7,7 h0.15 M12,7 h0.15";
    static void OpenMenu(ContextMenu menu,FrameworkElement target){
        menu.PlacementTarget=target;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;
    }
    ContextMenu ItemMenu(Project p,Node n,bool leaf,bool statusOnly){
        var menu=Menu();
        foreach(string s in new[]{Complete,Review,Pending}){
            string state=s;
            var entry=Entry(state,()=>{Guard(p);ChooseState(n.Id,state);},state,
                leaf?summary[n]==state:n.Manual==state);
            menu.Items.Add(entry);
        }
        if(!leaf){
            menu.Items.Add(Entry(n.Manual==null?"自动汇总":"恢复自动汇总",()=>{Guard(p);ChooseState(n.Id,null);},null,n.Manual==null));
        }
        if(statusOnly)return menu;
        menu.Items.Add(Rule());
        menu.Items.Add(Entry("重命名",()=>{Guard(p);BeginForm("rename",n.Id);}));
        menu.Items.Add(Entry("在同级新增",()=>{Guard(p);BeginForm("add",n.Parent);}));
        menu.Items.Add(Entry("新增下一级",()=>{Guard(p);BeginForm("add",n.Id);}));
        var sib=p.Children(p.Get(n.Parent));
        int k=sib.IndexOf(n);
        if(k>0)menu.Items.Add(Entry("上移",()=>{Guard(p);ShiftItem(n.Id,-1);}));
        if(k<sib.Count-1)menu.Items.Add(Entry("下移",()=>{Guard(p);ShiftItem(n.Id,1);}));
        if(n.Parent!="root")menu.Items.Add(Entry("移到其他目录…",()=>{Guard(p);BeginForm("move",n.Id);}));
        menu.Items.Add(Rule());
        var rm=Entry("删除…",()=>{Guard(p);BeginForm("delete",n.Id);});
        rm.Foreground=Color(Red);menu.Items.Add(rm);return menu;
    }
    void Controls(DockPanel row,Project p,Node n,bool leaf,bool first,bool last){
        Button more=null;
        more=Btn(Glyph(Dots,Muted,14,14,2.2),()=>OpenMenu(ItemMenu(p,n,leaf,false),more),"编辑选项 "+n.Name,24);
        Add(row,more,Dock.Right);
        if(!leaf)Add(row,Tool("M5,3 L9,7 5,11","进入 "+n.Name,()=>Browse(n.Id)),Dock.Right);
        var down=Tool("M3,5 L7,9 11,5","下移 "+n.Name,()=>ShiftItem(n.Id,1));
        var up=Tool("M3,9 L7,5 11,9","上移 "+n.Name,()=>ShiftItem(n.Id,-1));
        if(first){up.IsEnabled=false;up.Opacity=.25;}
        if(last){down.IsEnabled=false;down.Opacity=.25;}
        Add(row,down,Dock.Right);Add(row,up,Dock.Right);
    }
    void EditFoot(Panel root,Project p,Node parent){
        Separator(root);
        var bar=new DockPanel{Height=36,Margin=Pad(8,0,11,0)};
        var add=TextBtn("＋ 新增",()=>BeginForm("add",View),"新增同级项目",Accent);
        add.Background=Color(Active);Add(bar,add);
        Add(bar,TextBtn("完成编辑",EditMode,"完成编辑",Accent),Dock.Right);
        var undo=Tool("M5,2.5 L1.8,5.5 5,8.5 M2,5.5 H8.5 C13,5.5 13,11.5 8.5,11.5 H6","撤销上一步",UndoEdit,28);
        if(!CanUndo){undo.IsEnabled=false;undo.Opacity=.38;}
        undo.Margin=Pad(4,0,0,0);Add(bar,undo,Dock.Right);
        Add(bar,TextBtn("方案",()=>BeginForm("plan","root"),"编辑项目与层级名称"));
        root.Children.Add(bar);
    }
    sealed class Draft {
        public string Mode,Id,Header;
        public TextBox Title,Levels;
        public ComboBox Destination;
        public TextBlock Error;
        public StackPanel Fields=new StackPanel{Margin=Pad(13,4,13,5)};
        public FrameworkElement Focus;
        public int Revision;
        public Action<State> Organize;
        public bool Removing;
    }
    Draft form;
    static TextBlock Hint(string text,string ink=Muted){
        var block=Txt(text,11.8,ink);block.TextWrapping=TextWrapping.Wrap;block.LineHeight=18;
        block.Margin=Pad(1,2,1,3);return block;
    }
    static TextBox Field(Draft draft,string label,string start,int length){
        draft.Fields.Children.Add(Hint(label));
        var text=new TextBox{Text=start,MaxLength=length,FontSize=13,Foreground=Color(Ink),
            BorderThickness=new Thickness(0),Background=Brushes.Transparent,VerticalContentAlignment=VerticalAlignment.Center,
            Padding=Pad(8,3,8,3),AcceptsReturn=false,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,
            MinHeight=31,SelectionBrush=Color("#89B5FC"),SelectionOpacity=.52,FocusVisualStyle=null};
        if(length==0){
            // Validate on save so a long paste cannot silently lose its ending.
            text.AcceptsReturn=true;text.MinHeight=80;text.MaxHeight=210;
            text.VerticalContentAlignment=VerticalAlignment.Top;
            text.TextWrapping=TextWrapping.Wrap;
            text.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
            text.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        }
        AutomationProperties.SetName(text,label);
        var box=new Border{Child=text,BorderBrush=Color("#CDD9E7"),Background=Brushes.White,CornerRadius=new CornerRadius(8),
            BorderThickness=new Thickness(1),Margin=Pad(0,0,0,4)};
        text.GotKeyboardFocus+=(o,e)=>box.BorderBrush=Color("#527CCA");
        text.LostKeyboardFocus+=(o,e)=>box.BorderBrush=Color("#CDD9E7");
        draft.Fields.Children.Add(box);return text;
    }
    public void BeginForm(string mode,string id){
        if(InForm||Folded)return;
        var p=P;
        var n=mode=="new"?null:p.Get(id);
        var d=new Draft{Mode=mode,Id=id,Revision=Data.Revision};
        if(mode=="new"||mode=="plan"){
            bool fresh=mode=="new";
            d.Header=fresh?"新建项目":"编辑方案";
            d.Title=Field(d,"项目名称",fresh?"":p.Name,100);
            d.Levels=Field(d,"层级名称，用 / 分隔",fresh?"单元/小节":string.Join("/",p.Levels),140);
            if(fresh&&Data.Sections.Count>0){
                d.Fields.Children.Add(Hint("所属分区"));
                d.Destination=SectionPicker(d,null);
            }
            d.Fields.Children.Add(Hint(fresh?"层名只作提示，任意一项都能新增下一级。":"可增减层名，不会删除下级或改变进度。"));
        }else if(mode=="rename"){
            d.Header="重命名";
            var context=Txt(n.Parent=="root"?p.Name:p.PathOf(p.Get(n.Parent)),11.5,Muted);
            context.Margin=Pad(1,1,0,3);context.ToolTip=context.Text;
            d.Fields.Children.Add(context);
            bool answer=p.AnswersUnder(p.Get(n.Parent))||Project.HasBody(n);
            if(answer)d.Header="编辑答案";
            d.Title=Field(d,answer?"参考答案":p.LevelName(p.Depth(n)-1)+"名称",n.Name,answer?0:100);
        }else if(mode=="add"){
            bool answer=p.AnswersUnder(n);
            d.Header=answer?"新增答案":"新增"+p.LevelName(p.Depth(n));
            var path=Hint(n==null?p.Name:p.PathOf(n));path.TextWrapping=TextWrapping.NoWrap;path.ToolTip=path.Text;
            d.Fields.Children.Add(path);d.Title=Field(d,answer?"参考答案":"名称","",answer?0:100);
        }else if(mode=="move"){
            d.Header="移到其他目录";
            d.Fields.Children.Add(Hint(n.Name,Ink));
            var combo=d.Destination=new ComboBox{FontSize=12,MinHeight=30,MaxDropDownHeight=210,Margin=Pad(0,4,0,3)};
            int depth=p.Depth(n);
            foreach(var x in p.Nodes.Where(x=>x.Id!=n.Parent&&p.Depth(x)+1==depth)){
                var path=p.PathOf(x);
                var label=Txt(path,12);label.ToolTip=path;label.MaxWidth=Math.Max(180,Body.Width-70);
                combo.Items.Add(new ComboBoxItem{Content=label,Tag=x.Id,ToolTip=path});
            }
            if(combo.Items.Count==0)d.Fields.Children.Add(Hint("没有可用的同层目录。请先新增一个上级。"));
            else{
                combo.SelectedIndex=0;d.Fields.Children.Add(combo);d.Focus=combo;
                d.Fields.Children.Add(Hint("下级和进度一同移动，排在新目录末尾。"));
            }
        }else if(mode=="delete"){
            d.Header="删除目录项";
            int count=p.Nodes.Count(x=>x!=n&&p.Trail(x).Contains(n));
            d.Fields.Children.Add(Hint("「"+n.Name+"」",Ink));
            d.Fields.Children.Add(Hint(count>0?"这会一并删除 "+count+" 个下级及其进度。":"将移除此项及它的进度。",Red));
        }else throw new Exception("编辑操作无效。");
        ShowDraft(d);
    }
    void ShowDraft(Draft d){
        if(d.Focus==null)d.Focus=d.Title;
        d.Error=Hint("",Red);d.Error.Visibility=Visibility.Collapsed;
        d.Fields.Children.Add(d.Error);
        form=d;Draw();
        if(Host!=null&&d.Focus!=null)Host.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
            if(form!=d)return;
            d.Focus.Focus();if(d.Title!=null)d.Title.SelectAll();
        }));
    }
    public void CancelForm(){
        form=null;Refresh(true);
    }
    static string[] LevelsOf(Draft d){
        var levels=d.Levels.Text.Replace('／','/').Split('/').Select(Service.Title).ToArray();
        if(levels.Any(s=>s.Length>16))throw new Exception("每个层名限 16 字。");
        return levels;
    }
    public void SaveForm(){
        var d=form;if(d==null)return;
        string newView=View;string show=null;
        try{
            if(d.Organize!=null){
                ChangeBoard(d.Revision,d.Organize);
                return;
            }
            if(d.Mode=="new"){
                string title=Service.Title(d.Title.Text);var levels=LevelsOf(d);
                Disk.Change(s=>{
                    if(s.Revision!=d.Revision)throw new Exception("列表已变化。请取消后重新打开。");
                    CheckProject(s,title,null);
                    var p=new Project{Name=title,Id="p"+(++s.Serial),Levels=levels,Version=1};
                    if(d.Destination!=null)p.SectionId=(string)((ComboBoxItem)d.Destination.SelectedItem).Tag;
                    s.Projects.Add(p);s.Active=p.Id;
                });
                newView="root";Editing=true;
            }else{
                Commit((s,p)=>{
                    Node n=p.Get(d.Id);
                    switch(d.Mode){
                        case "plan":{
                            string title=Service.Title(d.Title.Text);
                            var levels=LevelsOf(d);CheckProject(s,title,p.Id);
                            p.Name=title;p.Levels=levels;break;
                        }
                        case "add":{
                            var child=p.Append(n,d.Title.Text);newView=d.Id;show=child.Id;break;
                        }
                        case "rename":p.Rename(n,d.Title.Text);show=n.Id;break;
                        case "delete":p.RemoveBranch(n);newView=n.Parent;break;
                        case "move":{
                            var target=d.Destination.SelectedItem as ComboBoxItem;
                            if(target==null)throw new Exception("请选择目标目录。");
                            newView=(string)target.Tag;p.MoveTo(n,p.Get(newView));show=n.Id;break;
                        }
                    }
                });
            }
        }catch(Exception ex){
            d.Error.Text=ex.Message;d.Error.Visibility=Visibility.Visible;
            if(viewport!=null){viewport.UpdateLayout();viewport.ScrollToEnd();}
            return;
        }
        form=null;View=newView;PanelMode="";reveal=show;
        Refresh(true);
        if(d.Mode=="new"){Editing=true;Draw();}
    }
    void DrawForm(Panel root){
        var d=form;var header=new DockPanel{Height=40,Margin=Pad(13,0,8,0)};
        bool rename=d.Mode=="rename";
        if(rename){
            Body.Background=Color("#F8FAFE");Body.BorderBrush=Color("#CCD9EC");
            Add(header,new Border{Child=Glyph(Pencil,Accent),Background=Color("#E5EEFF"),Width=24,Height=24,
                CornerRadius=new CornerRadius(7),Margin=Pad(0,0,8,0)});
        }
        Add(header,Tool("M3,3 L11,11 M3,11 L11,3","取消编辑",CancelForm),Dock.Right);
        Add(header,Txt(d.Header,13.5,Ink,true));root.Children.Add(header);if(!rename)Separator(root);
        d.Fields.Measure(new Size(Body.Width-2,double.PositiveInfinity));
        double fieldHeight=Math.Min(240,Math.Ceiling(d.Fields.DesiredSize.Height)+(rename?5:18));
        viewport=new ScrollViewer{Content=d.Fields,Height=fieldHeight,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};root.Children.Add(viewport);
        if(!rename)Separator(root);
        var bar=new DockPanel{Height=43,Margin=Pad(14,0,13,3)};
        bool remove=d.Mode=="delete"||d.Removing;
        var title=Txt(remove?"确认删除":"保存",12,Paper,true);title.HorizontalAlignment=HorizontalAlignment.Center;
        var ok=Btn(title,SaveForm,remove?"确认删除":"保存修改",remove?82:66,29,remove?Red:Accent,remove?"#A33C41":"#344A86");
        if(d.Destination!=null&&d.Destination.Items.Count==0){ok.IsEnabled=false;ok.Opacity=.4;}
        Add(bar,ok,Dock.Right);
        var cancel=TextBtn("取消",CancelForm,"取消修改");
        cancel.Width=55;cancel.Height=29;cancel.Margin=Pad(0,0,6,0);Add(bar,cancel,Dock.Right);
        Add(bar,Txt(remove||d.Destination!=null?"":d.Title!=null&&d.Title.AcceptsReturn?"Shift+回车 换行":rename?"回车保存":"Enter  保存",11,Muted));root.Children.Add(bar);
    }
 }
}
