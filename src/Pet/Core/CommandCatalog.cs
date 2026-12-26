using System;
using System.Collections.Generic;

internal sealed partial class Whale {
    // Lightweight definition shared by the quick sheet, the classic menu and shortcuts.
    // UI controls are only materialized for the surface the user actually opens.
    sealed class CommandNode {
        public readonly string Id,Header;
        public readonly Action Run;
        public readonly bool? Check;
        public string InputGestureText;
        public bool IsEnabled=true;
        public readonly List<CommandNode> Items=new List<CommandNode>();
        public CommandNode(string id,string text,Action run=null,bool? check=null){
            Id=id;Header=text;Run=run;Check=check;
        }
        public bool IsChecked {get{return Check==true;}}
        public bool IsCheckable {get{return Check.HasValue;}}
        public CommandNode Group(string id,string label){
            var node=new CommandNode(id,label);Items.Add(node);return node;
        }
        public void Divide(){Items.Add(null);}
        public CommandNode Find(string id){
            if(id==Id)return this;
            foreach(var child in Items){
                if(child==null)continue;
                var match=child.Find(id);if(match!=null)return match;
            }
            return null;
        }
    }
    static CommandNode Option(CommandNode parent,string id,string label,Action run,bool? check=null){
        var node=new CommandNode(id,label,run,check);
        parent.Items.Add(node);return node;
    }
    bool InvokeCommand(CommandNode node){
        if(node==null||node.Run==null||!node.IsEnabled||ending||closed)return false;
        node.Run();
        if(closed||ending)return true;
        if(node.Id=="core.top"||node.Id=="core.light"||node.Id=="core.play"){
            ApplySilence();Publish();SaveAppearance();
        }
        return true;
    }
    CommandNode Catalog(){
        var menu=new CommandNode("root","鲸鱼娘");
        Option(menu,"wall.next","换一张壁纸",()=>WallpaperAction(false));
        Option(menu,"wall.favorite","收藏当前壁纸",()=>WallpaperAction(true));
        Option(menu,"wall.folder","打开壁纸收藏夹",OpenFavorites);
        menu.Divide();
        Option(menu,"core.top","保持置顶",delegate{top=!top;SyncTop();},top);
        Option(menu,"core.follow","工具栏跟随 Codex 角色",ToggleFollow,CodexEnabled&&fun.Follow);
        Option(menu,"core.light","气泡与微光",delegate{shimmer=!shimmer;LightState();},shimmer);
        Option(menu,"ui.wallpaper","展开后显示换壁纸和收藏",delegate{fun.HideWallpaper=!fun.HideWallpaper;SaveLayout();},!fun.HideWallpaper);
        menu.Divide();
        Option(menu,"core.play","鲸鱼娘互动",delegate{playful=!playful;ReactionState();},playful);
        AddActions(menu);
        Option(menu,"core.fish","变成大肥鱼",delegate{if(canRun)TransformFish();}).IsEnabled=canRun;
        TalkMenu(menu);FunMenu(menu);
        Option(menu,"ui.pin","固定网络与任务",delegate{fun.Pinned=!fun.Pinned;SaveLayout();},fun.Pinned);
        Option(menu,"ui.classic","经典右键菜单",delegate{fun.Classic=!fun.Classic;SaveLayout();},fun.Classic);
        Option(menu,"tool.board","工作 · 目标画板",OpenBoard);
        Option(menu,"tool.net","打开 v2rayN 主窗口",()=>Launch(1));
        Option(menu,"tool.netpanel","网络维护 · 国内直连 / 国外代理",()=>Launch(NetworkPanel));
        Option(menu,"tool.task","任务 · Argus",()=>Launch(2));
        if(bell.Visibility!=System.Windows.Visibility.Visible)Option(menu,"inbox","最近对话",ToggleInbox);
        Option(menu,"ui.status","运行状态",()=>ShowHub("status"));
        return menu;
    }
}
