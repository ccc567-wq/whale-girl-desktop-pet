using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

internal sealed partial class Whale {
    // Only immutable palette values are shared. Animated brushes remain private to their owner.
    static class Palette {
        static readonly Dictionary<string,SolidColorBrush> colors=new Dictionary<string,SolidColorBrush>(StringComparer.Ordinal);
        public static SolidColorBrush Get(string hex){
            lock(colors){
                SolidColorBrush color;
                if(!colors.TryGetValue(hex,out color)){
                    color=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                    color.Freeze();colors.Add(hex,color);
                }
                return color;
            }
        }
    }
    static SolidColorBrush B(string hex){return Palette.Get(hex);}
    static readonly FontFamily uiFont=new FontFamily("Microsoft YaHei UI, Segoe UI");
    static void BuildTrack(Track track,bool dark){
        if(track.Thumb!=null)return;
        // Keep standard mouse wheel, thumb drag and page commands. Transparent hit area is wider than the visible thumb.
        var thumb=new Thumb{MinHeight=28,Cursor=System.Windows.Input.Cursors.Hand,Focusable=false,
            Background=B(dark?"#6D8AAC":"#8BAECF")};
        var grip=new FrameworkElementFactory(typeof(Border));
        grip.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        grip.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
        grip.SetValue(Border.MarginProperty,new Thickness(3,1,2,1));
        thumb.Template=new ControlTemplate(typeof(Thumb)){VisualTree=grip};
        thumb.MouseEnter+=delegate{thumb.Background=B(dark?"#A6C9EC":"#3873A7");};
        thumb.MouseLeave+=delegate{thumb.Background=B(dark?"#6D8AAC":"#8BAECF");};
        track.Thumb=thumb;
        track.DecreaseRepeatButton=PageArea(ScrollBar.PageUpCommand);
        track.IncreaseRepeatButton=PageArea(ScrollBar.PageDownCommand);
    }
    static void ScrollStyle(ScrollViewer viewer,bool dark=false){
        var track=new FrameworkElementFactory(typeof(Track),"PART_Track");
        track.SetValue(System.Windows.Controls.Primitives.Track.OrientationProperty,Orientation.Vertical);
        track.SetValue(System.Windows.Controls.Primitives.Track.IsDirectionReversedProperty,true);
        track.AddHandler(FrameworkElement.LoadedEvent,new RoutedEventHandler((o,e)=>BuildTrack((Track)o,dark)));
        var style=new Style(typeof(ScrollBar));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty,12d));
        style.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(ScrollBar)){VisualTree=track}));
        viewer.Resources[typeof(ScrollBar)]=style;
        viewer.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        viewer.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        viewer.PanningMode=PanningMode.VerticalOnly;
    }
    static RepeatButton PageArea(System.Windows.Input.ICommand command){
        var block=new FrameworkElementFactory(typeof(Border));
        block.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        return new RepeatButton{Focusable=false,Command=command,Template=new ControlTemplate(typeof(RepeatButton)){VisualTree=block}};
    }
}
