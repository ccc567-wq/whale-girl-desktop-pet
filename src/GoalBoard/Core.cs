using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace GoalBoard
{
  public class Node
  {
    public string Id,Parent,Name;
    public bool Checked,Weak;
    public string Manual;
  }
  public class Link
  {
    public string Thread,Label;
  }
  public class Project
  {
    public string Id,Name,Focus,SectionId;
    public string[] Levels;
    public int Serial,Version;
    public List<Node> Nodes=new List<Node>();
    public List<Link> Links=new List<Link>();
    public Node Get(string id){
      if(id=="root"||id==null)return null;
      var n=Nodes.Find(x=>x.Id==id);
      if(n==null)throw new Exception("节点不存在。请重新查看项目。");
      return n;
    }
    public string Key(Node n){return n==null?"root":n.Id;}
    public List<Node> Children(Node n){string k=Key(n);return Nodes.Where(x=>x.Parent==k).ToList();}
    public List<Node> Trail(Node n){
      var path=new List<Node>();
      var seen=new HashSet<string>();
      for(;n!=null;n=Get(n.Parent)){if(!seen.Add(n.Id))throw new Exception("目录存在循环。");path.Add(n);}
      path.Reverse();
      return path;
    }
    public string PathOf(Node n){return string.Join(" › ",Trail(n).Select(x=>x.Name));}
    public int Depth(Node n){return Trail(n).Count;}
    // Level names describe the display, not the permitted depth of a branch.
    public string LevelName(int index){
      return index<Levels.Length?Levels[index]:"第"+(index+1)+"层";
    }
    // Older projects also store answers under question titles in ordinary layers such as “步骤”.
    public bool AnswersUnder(Node parent){
      int depth=Depth(parent);
      if(LevelName(depth).Contains("答案"))return true;
      if(parent==null)return false;
      string level=LevelName(depth-1);
      return level=="问题"||level=="题目"||level=="复习题"||parent.Name.EndsWith("？")||parent.Name.EndsWith("?");
    }
    // Keep a long answer readable and editable even after a move or a change to the labels.
    public static bool HasBody(Node n){
      return n.Name.Length>100||n.Name.Contains("\n")||n.Name.Contains("\r")||n.Name.Contains("\t");
    }
    internal static string NodeText(string value,bool answer){
      if(!answer)return Service.Title(value);
      string s=(value??"").Trim();
      if(s.Length==0||s.Length>4000||s.Any(c=>Char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t'))
        throw new Exception("答案需为 1 到 4000 个字符，可分段输入。");
      return s;
    }
    public bool IsLeaf(Node n){return n!=null&&!Nodes.Any(x=>x.Parent==n.Id);}
    void BeforeChild(Node parent){
      if(parent==null||(!parent.Checked&&!parent.Weak))return;
      parent.Manual=parent.Checked?"已完成":"欠佳";
      parent.Checked=parent.Weak=false;
    }
    void RestoreLeaf(Node parent){
      if(parent==null||parent.Manual==null||!IsLeaf(parent))return;
      parent.Checked=parent.Manual=="已完成";parent.Weak=parent.Manual=="欠佳";parent.Manual=null;
    }
    void RequireItem(Node item){
      if(item==null||!Nodes.Contains(item))throw new Exception("请选择本项目中的现有节点。");
    }
    internal static bool IsManualValue(string s){
      return s=="已完成"||s=="欠佳"||s=="未完成";
    }
    public void SetManual(Node item,string state){
      RequireItem(item);
      if(IsLeaf(item))throw new Exception("最末层请直接调整完成状态。");
      if(state!=null&&!IsManualValue(state))throw new Exception("请选择自动、已完成、欠佳或未完成。");
      item.Manual=state;
    }
    void RequireUnique(Node parent,string title,Node except){
      if(Children(parent).Any(n=>n!=except&&String.Equals(n.Name,title,StringComparison.OrdinalIgnoreCase)))
        throw new Exception("同层名称已存在");
    }
    public void Rename(Node item,string title){
      RequireItem(item);
      var parent=Get(item.Parent);
      string valid=NodeText(title,AnswersUnder(parent)||HasBody(item));
      RequireUnique(parent,valid,item);
      item.Name=valid;
    }
    public Node Append(Node parent,string name){
      if(!Add(parent,new[]{name}))throw new Exception("同层名称已存在");
      return Nodes[Nodes.Count-1];
    }
    // 展开时间不同的枝条可能交错。按当前同级顺序重新排成父节点在前的先序表。
    static void WriteBranch(ILookup<string,Node> children,string parent,List<Node> dest){
      var todo=new Stack<Node>(children[parent].Reverse());
      while(todo.Count>0){
        var child=todo.Pop();dest.Add(child);
        foreach(var sub in children[child.Id].Reverse())todo.Push(sub);
      }
    }
    void Reorder(){
      var sorted=new List<Node>(Nodes.Count);
      WriteBranch(Nodes.ToLookup(n=>n.Parent),"root",sorted);
      if(sorted.Count!=Nodes.Count)throw new Exception("节点关系异常，无法调整顺序。");
      Nodes.Clear();
      Nodes.AddRange(sorted);
    }
    public void Shift(Node item,int direction){
      RequireItem(item);
      if(direction!=-1&&direction!=1)throw new Exception("移动方向只能为 -1 或 1。");
      var siblings=Children(Get(item.Parent));
      int target=siblings.IndexOf(item)+direction;
      if(target<0||target>=siblings.Count)return;
      var other=siblings[target];
      int a=Nodes.IndexOf(item),b=Nodes.IndexOf(other);
      Nodes[a]=other;Nodes[b]=item;
      Reorder();
    }
    public void MoveTo(Node item,Node parent){
      RequireItem(item);
      if(parent!=null)RequireItem(parent);
      if(Depth(parent)+1!=Depth(item))throw new Exception("只能移到同层的其他上级。");
      if(item.Parent==Key(parent))return;
      RequireUnique(parent,item.Name,item);
      var prior=Get(item.Parent);BeforeChild(parent);
      item.Parent=Key(parent);RestoreLeaf(prior);
      // 排到目标父级的最后一个子项。子树跟随原有编号移动。
      Nodes.Remove(item);
      Nodes.Add(item);
      Reorder();
    }
    public int RemoveBranch(Node item){
      RequireItem(item);
      // 有效进度始终保证父节点先出现，单次扫描即可得到全部后代。
      var cut=new HashSet<string>{item.Id};
      foreach(var n in Nodes)if(cut.Contains(n.Parent))cut.Add(n.Id);
      if(Focus!=null&&cut.Contains(Focus))Focus=item.Parent=="root"?null:item.Parent;
      var prior=Get(item.Parent);
      int count=Nodes.RemoveAll(n=>cut.Contains(n.Id));RestoreLeaf(prior);return count;
    }
    // Flat storage is parent-first. Accumulate states in reverse order without recursion.
    Dictionary<string,string> States(){
      var states=new Dictionary<string,string>();
      for(int i=Nodes.Count-1;i>=0;i--){
        var n=Nodes[i];string value,prior;
        if(!states.TryGetValue(n.Id,out value))value=n.Checked?"已完成":n.Weak?"欠佳":"未完成";
        states[n.Id]=value=n.Manual??value;
        if(!states.TryGetValue(n.Parent,out prior)||prior=="已完成"||value=="欠佳")states[n.Parent]=value;
      }
      return states;
    }
    public bool Done(Node n){return Status(n)=="已完成";}
    public bool NeedsReview(Node n){return Status(n)=="欠佳";}
    public string Status(Node n){string s;return States().TryGetValue(Key(n),out s)?s:"未完成";}
    public void SetWeak(Node item){
      if(!IsLeaf(item))throw new Exception("只给最末层标记欠佳。");
      item.Manual=null;item.Checked=false;item.Weak=true;
    }
    public Node Current(){return Get(Focus);}
    public bool Add(Node parent,string[] names){
      if(parent!=null)RequireItem(parent);
      if(names==null||names.Length==0)throw new Exception("请提供一个或多个标题。");
      var seen=new HashSet<string>(Children(parent).Select(x=>x.Name),StringComparer.OrdinalIgnoreCase);
      bool changed=false,answer=AnswersUnder(parent);
      foreach(var raw in names){
        var name=NodeText(raw,answer);
        if(seen.Add(name)){
          if(Nodes.Count>=10000)throw new Exception("单项目已到一万个节点，请分成独立项目。");
          BeforeChild(parent);
          Nodes.Add(new Node{Id="n"+(++Serial),Parent=Key(parent),Name=name});changed=true;
        }
      }
      return changed;
    }
    public void SetDone(Node item,bool yes){
      if(!IsLeaf(item))throw new Exception("只勾选最末层。上层进度由已列出的子项汇总。");
      if(item.Manual==null&&item.Checked==yes&&!item.Weak)return;
      item.Manual=null;
      item.Weak=false;item.Checked=yes;
      if(!yes){Focus=item.Id;return;}
      if(Focus!=item.Id&&Focus!=null&&Focus!=item.Parent)return;
      var sib=Children(Get(item.Parent));
      var states=States();
      var next=sib.Skip(sib.IndexOf(item)+1).FirstOrDefault(x=>states[x.Id]!="已完成")??sib.FirstOrDefault(x=>states[x.Id]!="已完成");
      Focus=next==null?item.Id:next.Id;
    }
    public object Summary(){
      var n=Current();
      return new {id=Id,name=Name,sectionId=SectionId,version=Version,levels=Levels,focus=Focus,position=PathOf(n),
        completed=n!=null&&Done(n),status=n==null?null:Status(n),threads=Links.Count};
    }
    public object Detail(string start,bool all){
      var parent=Get(start);
      var branch=Children(parent);
      var list=all?Nodes:branch;
      var current=Current();var states=States();
      var depths=new Dictionary<string,int>{{"root",0}};
      var parents=new HashSet<string>();
      foreach(var n in Nodes){depths[n.Id]=depths[n.Parent]+1;parents.Add(n.Parent);}
      return new {project=Summary(),parent=Key(parent),path=PathOf(parent),done=branch.Count(x=>states[x.Id]=="已完成"),weak=branch.Count(x=>states[x.Id]=="欠佳"),listed=branch.Count,
        entries=list.Select(x=>new{id=x.Id,parent=x.Parent,name=x.Name,level=LevelName(depths[x.Id]-1),hasChildren=parents.Contains(x.Id),
          status=states[x.Id],current=x==current,manual=x.Manual!=null,
          state=x.Manual??(states[x.Id]!="未完成"?states[x.Id]:x==current?"当前":parents.Contains(x.Id)?"已展开":"未完成")}).ToArray()};
    }
  }
  public sealed class Section
  {
    public string Id,Name;
  }
  public class State
  {
    // Schema 1 projects have no section. Older writers must stop once groups exist.
    public int SectionSerial;
    public List<Section> Sections=new List<Section>();
    public const string Inbox="未分区";
    public Section Group(string id){
      var group=Sections.Find(x=>x.Id==id);
      if(group==null)throw new Exception("分区已变化，请重新选择。");
      return group;
    }
    public Section SaveSection(string id,string name){
      name=Service.Title(name);
      if(name==Inbox||Sections.Any(x=>x.Id!=id&&string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))
        throw new Exception("分区名已占用，请换一个名字。");
      if(id!=null){var g=Group(id);g.Name=name;return g;}
      Schema=2;
      var added=new Section{Id="s"+(++SectionSerial),Name=name};
      Sections.Add(added);return added;
    }
    public void RemoveSection(string id){
      Sections.Remove(Group(id));
      foreach(var p in Projects.Where(x=>x.SectionId==id))p.SectionId=null;
    }
    public void RemoveProject(string id){
      var p=Match(id);
      Projects.Remove(p);
      foreach(var key in Bindings.Where(x=>x.Value==p.Id).Select(x=>x.Key).ToList())Bindings.Remove(key);
      if(Active==p.Id){
        var next=Projects.Find(x=>x.SectionId==p.SectionId)??Projects.FirstOrDefault();
        Active=next==null?null:next.Id;
      }
    }
    public void PlaceProject(string id,string section,string neighbor=null,bool after=false){
      if(section!=null)Group(section);
      var p=Match(id);
      var target=neighbor==null?null:Match(neighbor);
      if(target!=null&&target.SectionId!=section)throw new Exception("目标位置已变化。");
      if(target==p)return;
      if(target==null){
        target=Projects.FindLast(x=>x.SectionId==section);
        if(target==p)return;
        after=true;
      }
      Projects.Remove(p);
      p.SectionId=section;
      Projects.Insert(target==null?Projects.Count:Projects.IndexOf(target)+(after?1:0),p);
    }
    public void ShiftSection(string id,int delta){
      var g=Group(id);int index=Sections.IndexOf(g)+delta;
      if(index<0||index>=Sections.Count)return;
      Sections.Remove(g);Sections.Insert(index,g);
    }
    public int Schema=1,Revision,Serial;
    public string Active;
    public List<Project> Projects=new List<Project>();
    public Dictionary<string,string> Bindings=new Dictionary<string,string>();
    public Project Match(string key){
      var p=Projects.Find(x=>x.Id==key)??Projects.Find(x=>string.Equals(x.Name,key,StringComparison.OrdinalIgnoreCase));
      if(p==null)throw new Exception("找不到对应项目，请先 list。");
      return p;
    }
    public string Bound(string thread){
      return !string.IsNullOrEmpty(thread)&&Bindings.ContainsKey(thread)?Bindings[thread]:null;
    }
    public void Validate(){
      if((Schema!=1&&Schema!=2)||Projects==null||Bindings==null||Sections==null)
        throw new Exception("进度格式异常，停止写入。");
      var groups=new HashSet<string>();
      var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Inbox};
      foreach(var g in Sections){
        int serial;
        if(Schema!=2||g==null||string.IsNullOrEmpty(g.Id)||g.Id[0]!='s'||!int.TryParse(g.Id.Substring(1),out serial)||
           serial<=0||serial>SectionSerial||!groups.Add(g.Id)||!names.Add(Service.Title(g.Name)))
          throw new Exception("分区信息异常，停止写入。");
      }
      if(Projects.Any(p=>p.SectionId!=null&&!groups.Contains(p.SectionId)))throw new Exception("项目所属分区不存在，停止写入。");
      if(Active!=null)Match(Active);
      foreach(var p in Projects){
        if(p.Levels==null||p.Levels.Length<1||p.Nodes==null||p.Links==null)throw new Exception("项目结构异常");
        p.Current();
        var seen=new HashSet<string>{"root"};
        foreach(var n in p.Nodes){
          if(!seen.Contains(n.Parent)||!seen.Add(n.Id)||String.IsNullOrWhiteSpace(n.Name))throw new Exception("节点关系异常");
          if(n.Weak&&n.Checked)throw new Exception("完成和欠佳标记冲突，保留原文件。");
          if(n.Manual!=null&&!Project.IsManualValue(n.Manual))throw new Exception("手动状态无效，保留原文件。");
        }
      }
    }
  }
  public class Store
  {
    public readonly string FileName;
    public static readonly string StandardDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WhalePet","GoalBoard");
    public Store():this(StandardDir){}
    public Store(string dir){FileName=Path.Combine(dir,"board.json");}
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=33554432,RecursionLimit=64};}
    public State Load(){
      if(!File.Exists(FileName)){
        if(File.Exists(FileName+".bak"))throw new Exception("主文件缺失，保留备份，停止写入。");
        return new State();
      }
      using(var f=new FileStream(FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
      using(var r=new StreamReader(f,new UTF8Encoding(false,true))){
        var data=Json().Deserialize<State>(r.ReadToEnd());if(data==null)throw new Exception("进度文件为空");
        data.Validate();return data;
      }
    }
    public State Change(Action<State> action){
      string dir=Path.GetDirectoryName(FileName);Directory.CreateDirectory(dir);
      FileStream guard=null;
      for(int i=0;i<60&&guard==null;i++){
        try{guard=new FileStream(FileName+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);}
        catch(IOException){if(i==59)throw;Thread.Sleep(50);}
      }
      using(guard){
        var data=Load();var json=Json();var before=json.Serialize(data);
        action(data);data.Validate();
        if(before==json.Serialize(data))return data;
        data.Revision++;string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
          var bytes=new UTF8Encoding(false).GetBytes(json.Serialize(data));
          using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
          if(File.Exists(FileName))File.Replace(tmp,FileName,FileName+".bak");
          else File.Move(tmp,FileName);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        var check=Load();if(check.Revision!=data.Revision)throw new Exception("写入后校验失败。");
        return check;
      }
    }
  }
  public class Service
  {
    public Store Disk;
    public string ThreadId;
    public static string ThreadKey(string raw){
      Guid id;return Guid.TryParseExact(raw,"D",out id)?id.ToString("D"):null;
    }
    public Service(Store disk,string thread){Disk=disk;ThreadId=ThreadKey(thread);}
    public static string Title(string val){
      string s=(val??"").Trim();
      if(s.Length==0||s.Length>100||s.Any(Char.IsControl))throw new Exception("标题需为 1 到 100 个字符，不能有换行。");
      return s;
    }
    public static string ChatAddress(string thread){
      var t=ThreadKey(thread);if(t==null)throw new Exception("未绑定有效对话");
      return "codex://threads/"+t;
    }
    public static void Bind(State d,Project p,string thread,string label){
      d.Active=p.Id;
      if(thread==null)return;
      d.Bindings[thread]=p.Id;
      var link=p.Links.Find(x=>x.Thread==thread);
      if(link==null){
        link=new Link{Thread=thread,Label="对话 "+(p.Links.Count+1)};
        p.Links.Add(link);
      }
      if(!string.IsNullOrWhiteSpace(label))link.Label=Title(label);
    }
    static void Args(string[] a,int min,int max){
      if(a.Length<min||a.Length>max)throw new Exception("参数不完整或多余，运行 help 查看用法。");
    }
    public object Run(string[] a){
      if(a.Length==0||a[0]=="help"||a[0]=="--help")return new {commands=new[]{
        "list | status | show PROJECT [PARENT|all]","create NAME 层名/层名 顶层项 ...",
        "use PROJECT [本对话短名]","expand PROJECT VERSION PARENT 子项 ...",
        "focus|done|weak|undo PROJECT VERSION NODE","rename PROJECT VERSION NODE|root 新名",
        "root 表示项目根。修改用最新 version，show 查看节点 ID。"}};
      var cmd=a[0];
      if(cmd=="list"||cmd=="status"||cmd=="show"){
        var d=Disk.Load();
        if(cmd=="show"){Args(a,2,3);var p=d.Match(a[1]);return p.Detail(a.Length<3||a[2]=="all"?"root":a[2],a.Length==3&&a[2]=="all");}
        Args(a,1,1);
        var bound=d.Bound(ThreadId);
        if(cmd=="status")return new{bound=bound,selected=d.Active,project=bound==null?null:d.Match(bound).Summary()};
        return new {selected=d.Active,bound=bound,sections=d.Sections.Select(g=>new{id=g.Id,name=g.Name}).ToArray(),projects=d.Projects.Select(p=>p.Summary()).ToArray()};
      }
      var result=Disk.Change(d=>{
        Project p;
        if(cmd=="create"){
          Args(a,4,1024);string name=Title(a[1]);
          if(System.Text.RegularExpressions.Regex.IsMatch(name,@"^[pP]\d+$"))throw new Exception("项目名不能与项目编号相同。");
          var levels=a[2].Split('/').Select(Title).ToArray();
          if(levels.Any(s=>s.Length>16))throw new Exception("层名限 16 字。");
          p=d.Projects.Find(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
          if(p==null){
            p=new Project{Name=name,Id="p"+(++d.Serial),Levels=levels};d.Projects.Add(p);
            p.Add(null,a.Skip(3).ToArray());p.Version=1;
          }else if(!p.Levels.SequenceEqual(levels)||!p.Children(null).Select(n=>n.Name).SequenceEqual(a.Skip(3).Select(x=>Project.NodeText(x,p.AnswersUnder(null))).Distinct(StringComparer.OrdinalIgnoreCase)))
            throw new Exception("同名项目已存在。请先查看，再用 expand 向 root 追加，或使用新名称。");
          Bind(d,p,ThreadId,null);
        }else if(cmd=="use"){
          Args(a,2,3);p=d.Match(a[1]);Bind(d,p,ThreadId,a.Length>2?a[2]:null);
        }else{
          if(!new[]{"expand","focus","done","weak","undo","rename"}.Contains(cmd))throw new Exception("未知指令");
          Args(a,cmd=="expand"||cmd=="rename"?5:4,cmd=="expand"?1024:cmd=="rename"?5:4);
          p=d.Match(a[1]);int version;
          if(!int.TryParse(a[2],out version)||p.Version!=version)throw new Exception("进度已变化，请先重新 show 确认。");
          var item=p.Get(a[3]);
          if(item==null&&cmd!="expand"&&cmd!="rename")throw new Exception("请选择具体节点。");
          string prior=Store.Json().Serialize(p);
          if(cmd=="expand")p.Add(item,a.Skip(4).ToArray());
          else if(cmd=="rename"){
            if(item==null){
              string title=Title(a[4]);
              if(d.Projects.Any(z=>z!=p&&string.Equals(z.Name,title,StringComparison.OrdinalIgnoreCase))||System.Text.RegularExpressions.Regex.IsMatch(title,@"^[pP]\d+$"))throw new Exception("名称已占用或与编号冲突。");
              p.Name=title;
            }else p.Rename(item,a[4]);
          }else if(cmd=="focus")p.Focus=item.Id;
          else if(cmd=="weak")p.SetWeak(item);
          else p.SetDone(item,cmd=="done");
          if(prior!=Store.Json().Serialize(p))p.Version++;
        }
      });
      var updated=result.Match(cmd=="create"||cmd=="use"?result.Active:cmd=="rename"&&a[3]=="root"?a[4]:a[1]);
      return new{ok=true,selected=result.Active,bound=result.Bound(ThreadId),project=updated.Summary()};
    }
  }
}
