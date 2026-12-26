using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading;
using System.Net;
using Shape=System.Windows.Shapes;

// The application owns the companion's windows. The coordinator itself has no HWND.
internal sealed partial class Whale:DispatcherObject {
    const string ink="#EDF5FF",muted="#B2C3E1",blue="#8BC9FF",mint="#66E6CC",amber="#FFD289",pink="#FF9DAE";
    static double petWidth=141;
    bool top=true,testing,closed;
    string settings;
    static readonly CultureInfo ci=CultureInfo.InvariantCulture;
    static T Put<T>(Canvas c,T e,double x,double y)where T:UIElement{
        Canvas.SetLeft(e,x);Canvas.SetTop(e,y);c.Children.Add(e);return e;
    }
    static TextBlock Txt(Canvas c,string s,double x,double y,double size,string color,double width,bool right=false,bool strong=false){
        var t=new TextBlock{Text=s,FontSize=size,Foreground=B(color),Width=width,
            FontFamily=uiFont,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
            TextAlignment=right?TextAlignment.Right:TextAlignment.Left,TextTrimming=TextTrimming.CharacterEllipsis};
        return Put(c,t,x,y);
    }
    static void Glyph(Canvas c,string d,double x,double y,string color){
        Put(c,new Shape.Path{Data=Geometry.Parse(d),Stroke=B(color),StrokeThickness=1.55,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round},x,y);
    }
    internal Whale(bool test):this(test,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WhalePet","companion-v2.txt")){}
    internal Whale(bool test,string path){
        settings=path;
        testing=test;
        ReadSettings();BuildBar();BuildLights();BuildReactions();InitTalk();InitModules();InitHub();InitClock();
        Application.Current.MainWindow=bar;
        Application.Current.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        bar.Closed+=delegate{ShutdownWindows();};
    }
    [STAThread]public static int Main(string[] args){
        bool test=false;
#if VERIFY
        bool cold=args.Length==1&&args[0]=="--verify-login";
        bool boardTest=args.Length==1&&args[0]=="--verify-board";
        bool exitTest=args.Length==1&&args[0]=="--verify-exit";
        bool stability=args.Length==1&&args[0]=="--verify-stability";
        bool visual=args.Length==1&&args[0]=="--verify-visual";
        test=exitTest||boardTest||cold||visual||stability||args.Length==1&&args[0]=="--verify";
        if(!test||!EnterVerification())return 1;
#else
        if(args.Length!=0)return 1;
#endif
        try{
            bool created;
            string instance=@"Local\WhalePet_Desktop";
#if VERIFY
            if(test)instance=@"Local\WhalePet_Verify";
#endif
            using(var mutex=new Mutex(true,instance,out created)){
                if(!created)return test?3:0;
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
#if VERIFY
                PrepareSamples();
#endif
                var app=new Application();
                var whale=new Whale(test);
#if VERIFY
                if(test){
                    int result=exitTest?whale.VerifyExit(app):visual||stability?whale.VerifyExtra(app,visual):boardTest?whale.VerifyBoardOnly(app):whale.RunTests(app,cold);
                    File.AppendAllText(whale.TestPath("退出码.log"),DateTime.Now.ToString("s")+" "+args[0]+" "+result+Environment.NewLine);
                    return result;
                }
#endif
                app.Startup+=delegate{whale.StartResident();};
                return app.Run();
            }
        }catch(Exception ex){if(!test)throw;
#if VERIFY
            if(testRoot!=null)File.WriteAllText(Path.Combine(testRoot,"初始化失败.txt"),ex.ToString());
#endif
            return ex is IOException||ex is UnauthorizedAccessException?1:4;}
    }
}
