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
    public sealed class LayoutPrefs {
        public double WindowWidth=296,WindowHeight=0,Left,Top;
        public bool Positioned,Folded,OnTop=true;
    }
    LayoutPrefs layout=new LayoutPrefs();
    Gestures gesture;
    ScrollViewer viewport;
    StackPanel answerPanel;
    double reserved,rowUnit;
    int anchorRow=-1;
    string reveal;
    string scrollKey;
    readonly Dictionary<string,double> anchors=new Dictionary<string,double>();
    string LayoutFile { get{return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Disk.FileName),"window.json");} }
    static double Limit(double value,double low,double high){return Math.Max(low,Math.Min(value,high));}
    void LoadLayout(){
        try{
            if(File.Exists(LayoutFile)){
                var saved=Store.Json().Deserialize<LayoutPrefs>(File.ReadAllText(LayoutFile));
                if(saved!=null&&saved.WindowWidth>=260&&saved.WindowWidth<=700&&
                    (saved.WindowHeight==0||saved.WindowHeight>=150&&saved.WindowHeight<=760))layout=saved;
            }
        }catch(Exception){layout=new LayoutPrefs();}
        Top=layout.OnTop;Folded=layout.Folded;
    }
    public void SaveLayout(){
        if(Host!=null&& !double.IsNaN(Host.Left)&& !double.IsNaN(Host.Top)){
            layout.Positioned=true;layout.Left=Host.Left;layout.Top=Host.Top;
        }
        layout.Folded=Folded;layout.OnTop=Top;
        var temp=LayoutFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LayoutFile));
            File.WriteAllText(temp,Store.Json().Serialize(layout));
            if(File.Exists(LayoutFile))File.Replace(temp,LayoutFile,null);
            else File.Move(temp,LayoutFile);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        finally{try{if(File.Exists(temp))File.Delete(temp);}catch(Exception){}}
    }
    public void ResetLayout(){
        layout.WindowWidth=Width;layout.WindowHeight=0;Draw();SaveLayout();
    }
    public void SizeWindow(double w,double h){
        if(Folded)return;
        layout.WindowWidth=Limit(w,260,700);layout.WindowHeight=Limit(h,150,760);
        // Keep the same controls and text selection during interactive resize.
        Body.Width=layout.WindowWidth;Body.Height=layout.WindowHeight;
        FitView();
        if(viewport!=null&&rowUnit>0&&anchorRow>=0){
            double top=anchorRow*rowUnit,visible=viewport.Height;
            if(top<viewport.VerticalOffset||top+rowUnit>viewport.VerticalOffset+visible)
                viewport.ScrollToVerticalOffset(Math.Max(0,top-Math.Floor(visible/rowUnit/2)*rowUnit));
        }
        if(Host!=null){Host.Width=Body.Width;Host.Height=Body.Height;}
    }
    void FitView(){
        if(viewport!=null){
            if(answerPanel!=null){
                // Measure again when the width changes. Temporarily grow the answer page only.
                answerPanel.Measure(new Size(Math.Max(1,Body.Width-22),double.PositiveInfinity));
                double natural=reserved+Math.Ceiling(answerPanel.DesiredSize.Height)+8;
                double limit=Math.Max(150,Math.Min(760,SystemParameters.WorkArea.Height));
                Body.Height=Math.Min(limit,Math.Max(layout.WindowHeight,natural));
            }
            double free=Math.Max(25,Body.Height-reserved);
            double fit=rowUnit>0&&free>=rowUnit?Math.Floor(free/rowUnit)*rowUnit:free;
            viewport.Height=fit;
            double space=(free-fit)/2;
            viewport.Margin=Pad(0,space,0,space);
            if(sortLayer!=null){
                sortLayer.Height=free;
                sortLayer.ClipToBounds=true;
                ((FrameworkElement)sortLayer.Children[0]).Height=free;
            }
        }
    }
    void Remember(){
        if(viewport!=null&&scrollKey!=null&&viewport.IsArrangeValid&&viewport.ScrollableHeight>0)
            anchors[scrollKey]=viewport.VerticalOffset;
        scrollKey=null;viewport=null;answerPanel=null;sortLayer=null;rowUnit=0;anchorRow=-1;
    }
    // Only realize row controls for the visible range, with pixel-based wheel and rail offsets.
    sealed class RowList:ItemsControl {
        public Func<int,FrameworkElement> Factory;
        protected override DependencyObject GetContainerForItemOverride(){return new Border();}
        protected override void PrepareContainerForItemOverride(DependencyObject element,object item){
            ((Border)element).Child=Factory((int)item);
        }
        protected override void ClearContainerForItemOverride(DependencyObject element,object item){
            ((Border)element).Child=null;
        }
    }
    void ScrollList(Panel root,int count,double rowHeight,int selected,Func<int,FrameworkElement> factory){
        int lines=Math.Min(count,PanelMode=="projects"?8:5);
        var scroll=new FrameworkElementFactory(typeof(ScrollViewer),"PART_ScrollViewer");
        scroll.SetValue(ScrollViewer.CanContentScrollProperty,true);
        scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        var rows=new RowList{Factory=factory,Focusable=false,Margin=Pad(7,0,12,0),
            Template=new ControlTemplate(typeof(ItemsControl)){VisualTree=scroll},
            ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)))};
        VirtualizingPanel.SetIsVirtualizing(rows,true);
        VirtualizingPanel.SetVirtualizationMode(rows,VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(rows,ScrollUnit.Pixel);
        VirtualizingPanel.SetCacheLengthUnit(rows,VirtualizationCacheLengthUnit.Item);
        VirtualizingPanel.SetCacheLength(rows,new VirtualizationCacheLength(2));
        rows.ItemsSource=Enumerable.Range(0,count);
        rows.ApplyTemplate();
        var sc=(ScrollViewer)rows.Template.FindName("PART_ScrollViewer",rows);
        sc.Height=lines*rowHeight;
        sc.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        sc.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        sc.PanningMode=PanningMode.VerticalOnly;
        viewport=sc;rowUnit=rowHeight;anchorRow=selected;
        var key=PanelMode=="projects"?"projects":P.Id+"|"+PanelMode+"|"+View+"|"+(P.Focus??"");
        scrollKey=key;
        double offset=0;
        if(!anchors.TryGetValue(key,out offset)||reveal!=null||CanUndo&&Editing&&PanelMode==""){
            double available=layout.WindowHeight>0?(PanelMode=="projects"?Math.Max(202,layout.WindowHeight)-76:layout.WindowHeight-(PanelMode==""?107:43)):lines*rowHeight;
            int shown=Math.Max(1,(int)(available/rowHeight));
            offset=Math.Max(0,Math.Min(count-shown,selected-shown/2))*rowHeight;
        }
        reveal=null;
        sc.ScrollToVerticalOffset(offset);
        var rail=new Grid{Width=8,Margin=Pad(0,2,4,2),Background=Brushes.Transparent,Tag="ScrollRail",Cursor=Cursors.ScrollNS};
        var thumb=new Border{Width=3,Background=Color("#B9BCC3"),CornerRadius=new CornerRadius(2),VerticalAlignment=VerticalAlignment.Top};
        rail.Children.Add(thumb);
        Action update=()=>{
            double h=rail.ActualHeight;
            if(sc.ScrollableHeight<=0||h<=0){thumb.Visibility=Visibility.Hidden;rail.IsHitTestVisible=false;return;}
            rail.IsHitTestVisible=true;thumb.Visibility=Visibility.Visible;
            thumb.Height=Math.Min(h,Math.Max(12,h*sc.ViewportHeight/sc.ExtentHeight));
            thumb.Margin=Pad(0,Math.Max(0,h-thumb.Height)*sc.VerticalOffset/sc.ScrollableHeight,0,0);
        };
        sc.ScrollChanged+=(o,e)=>update();
        rail.SizeChanged+=(o,e)=>update();
        rail.MouseLeftButtonDown+=(o,e)=>{rail.CaptureMouse();sc.ScrollToVerticalOffset(sc.ScrollableHeight*e.GetPosition(rail).Y/rail.ActualHeight);};
        rail.MouseMove+=(o,e)=>{if(rail.IsMouseCaptured)sc.ScrollToVerticalOffset(sc.ScrollableHeight*e.GetPosition(rail).Y/rail.ActualHeight);};
        rail.MouseLeftButtonUp+=(o,e)=>rail.ReleaseMouseCapture();
        var panel=new Grid();rail.HorizontalAlignment=HorizontalAlignment.Right;
        panel.Children.Add(rows);panel.Children.Add(rail);root.Children.Add(panel);
        sortLayer=PanelMode=="projects"?panel:null;
    }
    void FitScreen(){
        if(Host==null||double.IsNaN(Host.Left))return;
        var area=SystemParameters.WorkArea;
        var display=PresentationSource.FromVisual(Host);
        if(display!=null&&display.CompositionTarget!=null){
            var m=display.CompositionTarget.TransformToDevice;
            var screen=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
                (int)((Host.Left+Host.Width/2)*m.M11),(int)((Host.Top+Host.Height/2)*m.M22))).WorkingArea;
            area=new Rect(screen.Left/m.M11,screen.Top/m.M22,screen.Width/m.M11,screen.Height/m.M22);
        }else if(Host.Left>=SystemParameters.VirtualScreenLeft&&Host.Top>=SystemParameters.VirtualScreenTop&&
            Host.Left+Host.Width<=SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth&&
            Host.Top+Host.Height<=SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight)return;
        Host.Left=Limit(Host.Left,area.Left,area.Right-Host.Width);
        Host.Top=Limit(Host.Top,area.Top,area.Bottom-Host.Height);
    }
    void Keys(object sender,KeyEventArgs e){
        if(switching||e.Handled||gesture!=null&&gesture.Busy)return;
        if(sorting){
            if(e.Key==Key.Escape){e.Handled=true;EndSort(false);}
            return;
        }
        if(InForm){
            if(e.Key==Key.Escape){e.Handled=true;CancelForm();}
            else if(e.Key==Key.Enter&&e.OriginalSource is TextBox){
                if(((TextBox)e.OriginalSource).AcceptsReturn&&Keyboard.Modifiers==ModifierKeys.Shift)return;
                e.Handled=true;SaveForm();
            }
            return;
        }
        if(e.Key==Key.Escape&&(Editing||PanelMode!="")){
            e.Handled=true;if(PanelMode!="")Switch("");else EditMode();
        }else if(PanelMode=="projects"){
            if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.Z){
                e.Handled=true;RunSafe(UndoBoard);
            }else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.N&&!Folded){
                e.Handled=true;BeginForm("new","root");
            }
        }else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.Z){
            e.Handled=true;RunSafe(UndoEdit);
        }else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.E&&P!=null&&!Folded){
            e.Handled=true;EditMode();
        }else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.N&&!Folded&&P!=null){
            e.Handled=true;BeginForm("add",View);
        }else if(e.Key==Key.F2&&P!=null&&P.Current()!=null&&!Folded){
            e.Handled=true;BeginForm("rename",P.Focus);
        }
    }
    public void Attach(){
        Host.Topmost=Top;
        var area=SystemParameters.WorkArea;
        Host.Left=layout.Positioned?layout.Left:Math.Max(area.Left,area.Right-Body.Width-20);
        Host.Top=layout.Positioned?layout.Top:area.Top+28;
        Host.SourceInitialized+=(s,e)=>FitScreen();
        Host.Closed+=(s,e)=>{detached=true;SaveLayout();};
        gesture=new Gestures(Host,()=>Folded,SizeWindow,SaveLayout);
        Host.PreviewKeyDown+=Keys;
        Host.Content=Body;
    }
 }
}
