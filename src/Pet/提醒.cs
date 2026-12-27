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

using System.Collections.Generic;
internal sealed partial class Whale {

    class Entry {
        public string id,title,time;
        public bool unread;
        public long stamp;
        public string Url {get{return "codex://threads/"+id;}}
    }
    Window tray;
    TextBlock badge,caption;
    Button bell,unreadKey,refreshInboxKey;
    TextBlock unreadLabel;
    bool unreadOnly,inboxStale;
    ScrollViewer scroll;
    StackPanel entries;
    List<Entry> inbox;
    string routed="";
    readonly RefreshJob inboxRead=new RefreshJob("消息刷新");
    double nextRead,lastInboxOK;
    void RefreshInbox(bool force=false){
        if(!CodexEnabled||testing||closed||ending||Silent||inboxRead.Running||(!force&&Now<nextRead))return;
        inboxRead.Start(this,()=>Task.Run(()=>ReadEntries(force)),items=>ApplyInbox(items,force));
    }
    void ApplyInbox(List<Entry> data,bool force){
        nextRead=Now+(tray.IsVisible?3000:9000);
        bool stale=data==null;
        if(stale)Fault("最近对话",null);
        else{health.Ok("最近对话");lastInboxOK=Now;}
        // A brief database lock must not blank the list. Never show expired titles indefinitely.
        var next=stale&&Now-lastInboxOK<30000?inbox:data;
        bool changed=next!=inbox&&(inbox==null||next==null||inbox.Count!=next.Count);
        if(next!=null&&!changed)for(int i=0;i<next.Count;i++){
            var a=inbox[i];var b=next[i];
            if(a.id!=b.id||a.title!=b.title||a.time!=b.time||a.unread!=b.unread){changed=true;break;}
        }
        bool stateChanged=stale!=inboxStale;
        inboxStale=stale;inbox=next;
        if(changed||stateChanged)Publish();
        int n=stale?0:data.FindAll(x=>x.unread).Count;
        badge.Text=stale?"·":CountLabel(n);
        bell.ToolTip=stale?"最近对话暂时无法刷新，点开重试":"最近 "+data.Count+" 条对话 · "+n+" 条未读";
        System.Windows.Automation.AutomationProperties.SetName(bell,bell.ToolTip.ToString());
        if(tray.IsVisible&&(changed||stateChanged||force))RenderInbox();
    }
    static string CountLabel(int n){return n>99?"99+":n==0?"":n.ToString();}
    static readonly ControlTemplate plainSkin=new ControlTemplate(typeof(Button)){
        VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
    Button Plain(object inner,string name,Action act){
        var b=new Button{Content=inner,Focusable=false,BorderThickness=new Thickness(0),Padding=new Thickness(0),
            Cursor=Cursors.Hand,Template=plainSkin};
        System.Windows.Automation.AutomationProperties.SetName(b,name);
        b.Click+=delegate(object sender,RoutedEventArgs e){e.Handled=true;act();};return b;
    }
    void BuildInbox(StackPanel row){
        var icon=new Canvas{Width=72,Height=32,Background=Brushes.Transparent};
        Txt(icon,"消息",21,7,12,ink,26,false,true);
        Glyph(icon,"M1,11 Q3,10 3,6 C3,0 11,0 11,6 Q11,10 13,11 Z M6,13 Q7,15 8,13 M7,0 L7,1",3,9,amber);
        badge=Txt(icon,"",47,8,10.5,amber,24,false,true);badge.TextAlignment=TextAlignment.Center;
        bell=Surface(icon,"最近对话",ToggleInbox,72,32,"#0013273A",true);bell.ToolTip="查看最近 20 条对话";
        row.Children.Add(bell);
        var all=new StackPanel();
        var header=new Canvas{Width=286,Height=38};
        caption=Txt(header,"最近对话",5,7,13,ink,122,false,true);
        unreadLabel=LabelOf("未读",12,mint,true);unreadLabel.HorizontalAlignment=HorizontalAlignment.Center;
        unreadKey=Surface(unreadLabel,"只看未读",delegate{
            unreadOnly=!unreadOnly;scroll.ScrollToTop();RenderInbox();PositionInbox();
        },67,32,"#233D5D",true);
        Put(header,unreadKey,130,0);
        var refresh=LabelOf("刷新",12,blue,true);refresh.HorizontalAlignment=HorizontalAlignment.Center;
        refreshInboxKey=Surface(refresh,"刷新最近对话",()=>RefreshInbox(true),48,32,"#233D5D",true);
        Put(header,refreshInboxKey,201,0);
        var close=LabelOf("×",18,muted);close.HorizontalAlignment=HorizontalAlignment.Center;
        Put(header,Surface(close,"收起对话",()=>tray.Hide(),32,32,"#233D5D",true),253,0);
        all.Children.Add(header);
        entries=new StackPanel();
        scroll=new ScrollViewer{Width=286,MaxHeight=282,Content=entries,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        ScrollStyle(scroll,true);all.Children.Add(scroll);
        tray=new Window{Title="鲸鱼娘最近对话",Width=304,SizeToContent=SizeToContent.Height,Topmost=top,
            FontFamily=new FontFamily("Microsoft YaHei UI"),WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowActivated=false,
            ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,UseLayoutRounding=true,
            Content=new Border{Background=B("#FC132739"),BorderBrush=B("#99799DAD"),BorderThickness=new Thickness(1),
            Padding=new Thickness(8),CornerRadius=new CornerRadius(16),Child=all}};
        tray.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!ending&&!closed){e.Cancel=true;tray.Hide();}};
        tray.Deactivated+=delegate{if(!testing&&!bell.IsMouseOver&&tray.IsVisible)tray.Hide();};
        tray.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape)tray.Hide();};
        tray.SizeChanged+=delegate{if(tray.IsVisible)PositionInbox();};
    }
    void ToggleInbox(){
        HideHub();if(fun.Focus||fullscreen)return;
        if(tray.IsVisible){tray.Hide();return;}
        if(!CodexEnabled){NotifyUser("消息未启用。设置 WHALEPET_CODEX=1 后重启桌宠。");return;}
        unreadOnly=false;scroll.ScrollToTop();RenderInbox();PositionInbox();tray.Show();PositionInbox();RefreshInbox(true);
    }
    void PositionInbox(){
        entries.Measure(new Size(273,double.PositiveInfinity));
        FitPopup(tray,(Border)tray.Content,scroll,304,56+Math.Min(282,Math.Ceiling(entries.DesiredSize.Height)),56);
    }
    void RenderInbox(){
        entries.Children.Clear();
        var list=inbox??new List<Entry>();
        int count=list.FindAll(x=>x.unread).Count;
        caption.Text=inboxStale?"最近对话 · 待刷新":"最近对话  "+list.Count;
        unreadLabel.Text=unreadOnly?"全部 "+list.Count:"未读 "+count;
        unreadLabel.Foreground=B(unreadOnly?blue:mint);
        unreadKey.ToolTip=unreadOnly?"返回全部对话":"只看未读";
        System.Windows.Automation.AutomationProperties.SetName(unreadKey,unreadKey.ToolTip.ToString());
        if(list.Count==0||unreadOnly&&count==0){
            string message=inbox==null?(inboxStale?"暂时无法读取，请点刷新重试":"正在读取…"):unreadOnly?"最近的对话都已读完":"暂无对话";
            entries.Children.Add(new TextBlock{Text=message,Foreground=B(muted),Padding=new Thickness(9,10,8,15)});
        }
        foreach(Entry item in list){
            if(unreadOnly&&!item.unread)continue;
            var c=new Canvas{Width=270,Height=53};
            Txt(c,item.title,10,5,13,ink,250,false,true);
            Txt(c,item.unread?"● 未读":"已读",10,28,11,item.unread?mint:muted,119);
            Txt(c,item.time,146,28,11,muted,112,true);
            var edge=new Border{Background=B("#20374A"),CornerRadius=new CornerRadius(9),Child=c,Margin=new Thickness(0,0,0,3),ToolTip=item.title};
            edge.MouseEnter+=delegate{edge.Background=B("#315467");};edge.MouseLeave+=delegate{edge.Background=B("#20374A");};
            entries.Children.Add(Plain(edge,item.title,delegate{
                if(testing){routed=item.Url;return;}
                try{using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.Url){UseShellExecute=true})){}tray.Hide();}
                catch{caption.Text="无法打开，请在客户端查看";}
            }));
        }
    }

}
