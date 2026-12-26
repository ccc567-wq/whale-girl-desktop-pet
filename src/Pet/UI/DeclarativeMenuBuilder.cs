using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed partial class Whale {
    MenuItem Materialize(CommandNode node){
        var item=new MenuItem{Tag=node.Id,Header=node.Header,IsCheckable=node.IsCheckable,
            IsChecked=node.IsChecked,IsEnabled=node.IsEnabled,Padding=new Thickness(8,5,14,5)};
        if(!string.IsNullOrEmpty(node.InputGestureText))item.InputGestureText=node.InputGestureText;
        if(node.Run!=null)item.Click+=delegate(object sender,RoutedEventArgs e){
            if(e.OriginalSource==item){e.Handled=true;InvokeCommand(node);}
        };
        FillMenu(item,node);
        return item;
    }
    void FillMenu(ItemsControl target,CommandNode source){
        foreach(var child in source.Items)
            if(child==null)target.Items.Add(new Separator());else target.Items.Add(Materialize(child));
    }
    ContextMenu CommandMenu(){
        var menu=new ContextMenu{FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13};
        FillMenu(menu,Catalog());return menu;
    }
#if VERIFY
    MenuItem InteractionMenu(){return Materialize(Catalog().Find("core.actions"));}
#endif
    ContextMenu ShowMenu(){
        var menu=CommandMenu();
        menu.PlacementTarget=bar;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen=true;return menu;
    }
}
