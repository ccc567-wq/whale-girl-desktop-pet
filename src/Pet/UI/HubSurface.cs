using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

internal sealed partial class Whale {
    // One visual tree per companion. A row belongs to a screen position, never
    // to a command. Rebinding drops the previous callback and reads live state.
    sealed class HubRow {
        internal readonly Button Control;
        internal readonly TextBlock Label,Detail;
        internal Action Click;
        internal HubRow(Whale host){
            var line=new DockPanel{Margin=new Thickness(12,0,12,0)};
            Detail=LabelOf("",12,HubSub);Detail.Margin=new Thickness(7,0,0,0);
            DockPanel.SetDock(Detail,Dock.Right);line.Children.Add(Detail);
            Label=LabelOf("",13,HubInk,true);
            Label.TextTrimming=TextTrimming.CharacterEllipsis;line.Children.Add(Label);
            Control=host.Surface(line,"",delegate{var run=Click;if(run!=null)run();},268,37,HubSoft);
            Control.Margin=new Thickness(0,2,0,2);
        }
        internal void Bind(string id,string label,string note,bool active,Action action){
            Click=action;
            Label.Text=label;
            bool next=note=="";
            Detail.Text=next?"›":note;
            Detail.FontSize=next?18:12;
            Detail.Foreground=B(active?HubAccent:HubSub);
            Detail.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            var tint=active?"#DDF5ED":id=="exit"?"#FFF3F0":HubSoft;
            Label.Foreground=B(id=="exit"?"#9C372A":HubInk);
            Control.Tag=id;
            Control.Background=B(tint);
            ((Border)Control.Content).Background=Control.IsMouseOver?B(HubHover):Control.Background;
            string help=(label+" "+note).TrimEnd();
            Control.ToolTip=help;AutomationProperties.SetName(Control,help);
        }
    }
    const string HubInk="#172E43",HubSub="#526678",HubAccent="#007468",HubSoft="#F2F6F8",HubHover="#DDEDEB";
    readonly List<HubRow> rowSlots=new List<HubRow>();
    readonly List<TextBlock> notesOnPage=new List<TextBlock>();
    int rowCursor,textCursor,slot;
    TextBlock hubTitle;
    Button hubBack,hubClose;
    Border hubFrame;
    ScrollViewer hubViewport;
    void BuildHubFrame(){
        deck=new StackPanel{Width=268};
        var header=new Grid{Height=36,Margin=new Thickness(0,0,0,6)};
        var arrow=LabelOf("‹",24,HubInk);arrow.HorizontalAlignment=HorizontalAlignment.Center;
        hubBack=Surface(arrow,"返回",BackPage,32,32,HubSoft);hubBack.Tag="back";
        hubBack.HorizontalAlignment=HorizontalAlignment.Left;header.Children.Add(hubBack);
        hubTitle=LabelOf("",16,HubInk,true);hubTitle.IsHitTestVisible=false;
        header.Children.Add(hubTitle);
        var cross=LabelOf("×",18,HubSub);cross.HorizontalAlignment=HorizontalAlignment.Center;
        hubClose=Surface(cross,"收起",HideHub,32,32,HubSoft);hubClose.Tag="close";
        hubClose.HorizontalAlignment=HorizontalAlignment.Right;header.Children.Add(hubClose);
        hubViewport=new ScrollViewer{Content=deck};ScrollStyle(hubViewport);
        var stack=new StackPanel();stack.Children.Add(header);stack.Children.Add(hubViewport);
        hubFrame=new Border{Background=Brushes.White,BorderBrush=B("#ADC4CB"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(18),Padding=new Thickness(14,11,14,12),Child=stack};
        hub.Content=hubFrame;
    }
    void ReleaseHubActions(){
        for(int i=0;i<rowCursor;i++){
            var row=rowSlots[i];row.Click=null;
            if(row.Control.IsMouseCaptured)row.Control.ReleaseMouseCapture();
        }
        rowCursor=textCursor=slot=0;
    }
    void BeginPage(string title){
        if(hubFrame==null)BuildHubFrame();
        ReleaseHubActions();
        bool back=visits.Count>0;
        hubTitle.Text=title;hubTitle.Margin=new Thickness(back?41:6,0,36,0);
        hubBack.Visibility=back?Visibility.Visible:Visibility.Collapsed;
        if(back)cards.Add("back",hubBack);
        cards.Add("close",hubClose);hubScroll=hubViewport;
    }
    void Mount(UIElement child){
        var items=deck.Children;
        if(slot>=items.Count)items.Add(child);
        else if(items[slot]!=child){
            int old=items.IndexOf(child);
            if(old>=0)items.RemoveAt(old);
            items.Insert(slot,child);
        }
        slot++;
    }
    void EndPage(double offset){
        var items=deck.Children;
        if(slot<items.Count)items.RemoveRange(slot,items.Count-slot);
        deck.Measure(new Size(268,double.PositiveInfinity));
        double height=Math.Min(470,deck.DesiredSize.Height);
        FitPopup(hub,hubFrame,hubScroll,314,Math.Ceiling(height)+68,67);
        if(!HubOpen)hub.Show();
        if(hubScroll.VerticalOffset!=0||offset>0)hubScroll.ScrollToVerticalOffset(offset);
        hub.UpdateLayout();
        if(offset>0&&Math.Abs(hubScroll.VerticalOffset-Math.Min(offset,hubScroll.ScrollableHeight))>0.5){
            hubScroll.ScrollToVerticalOffset(offset);hub.UpdateLayout();
        }
    }
    void Row(string id,string text,Action run,string note="",bool selected=false){
        if(rowSlots.Count==rowCursor)rowSlots.Add(new HubRow(this));
        var row=rowSlots[rowCursor++];
        row.Bind(id,text,note,selected,run);
        cards.Add(id,row.Control);Mount(row.Control);
    }
    void Explain(string text){
        if(notesOnPage.Count==textCursor){
            var item=LabelOf("",12,HubSub);item.TextWrapping=TextWrapping.Wrap;item.LineHeight=19;
            item.Margin=new Thickness(8,6,8,6);notesOnPage.Add(item);
        }
        var label=notesOnPage[textCursor++];label.Text=text;Mount(label);
    }
}
