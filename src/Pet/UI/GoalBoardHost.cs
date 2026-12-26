using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoalBoard {
    public partial class Desktop {
        // The shared editor owns the draft and its selection. Restoring a minimized
        // window must not rebuild that visual tree, jump rows, or discard a draft.
        internal bool BusyEditing{get{return sorting||switching||gesture.Busy;}}
        internal bool HasPlacement{get{return layout.Positioned;}}
        internal void Refit(){
            if(!detached&&Host!=null&&!sorting&&!gesture.Busy&&Host.WindowState==WindowState.Normal)FitScreen();
        }
        internal void Present(){
            if(detached||Host==null||sorting||gesture.Busy)return;
            if(Host.WindowState==WindowState.Minimized)Host.WindowState=WindowState.Normal;
            if(!InForm&&!Switching){
                Poll();
                if(Folded){Folded=false;Draw();}
            }
            Refit();
        }
    }
}

internal sealed partial class Whale {
    GoalBoard.Desktop board;
    Mutex boardLease;
    EventWaitHandle boardShow;
    DispatcherTimer boardRefresh;
    string BoardName(string part){
#if VERIFY
        if(testing)return @"Local\WhaleBoardTest_"+part+"_"+Path.GetFileName(fixture);
#endif
        return @"Local\WhalePet_Board_"+part+"_v1";
    }
    void ReleaseBoard(){
        if(boardRefresh!=null){boardRefresh.Stop();boardRefresh=null;}
        if(boardShow!=null){boardShow.Dispose();boardShow=null;}
        if(boardLease!=null){boardLease.Dispose();boardLease=null;}
        board=null;
    }
    void PlaceInitialBoard(){
        if(board.HasPlacement||areaCache.IsEmpty||areaCache.Width<1)return;
        Window w=board.Host;
        var desktop=MapDesktop(true);
        desktop.Board=Rect.Empty;
        // Default to the pet's display. Keep the usual upper corner when it is free.
        var normal=new Rect(areaCache.Right-w.Width-20,areaCache.Top+28,w.Width,w.Height);
        int side;
        var pos=areaCache.Contains(normal)&&desktop.Free(normal)?normal:
            desktop.Floating(w.Width,w.Height,false,0,out side);
        w.Left=pos.Left;w.Top=pos.Top;
    }
    bool wakingBoard;
    async System.Threading.Tasks.Task SignalBoard(){
        // The standalone program creates its mutex just before it publishes the event.
        // Wait off the dispatcher on this brief race, without starting a duplicate.
        if(wakingBoard)return;
        wakingBoard=true;
        try{
            string name=BoardName("Show");
            for(int i=0;i<8&&!closed&&!ending;i++){
                try{using(var ev=EventWaitHandle.OpenExisting(name))ev.Set();health.Ok("目标画板");return;}
                catch(WaitHandleCannotBeOpenedException){if(i==7)throw;}
                await System.Threading.Tasks.Task.Delay(60);
            }
        }finally{wakingBoard=false;}
    }
    void PresentBoard(){
        board.Present();
        var h=new WindowInteropHelper(board.Host).Handle;
        // 保留画板自己的置顶偏好，不激活编辑器。
        SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x13);
    }
    async void OpenBoard(){
        if(closed||ending||Silent||!active)return;
        HideHub();tray.Hide();
        try{
            if(board!=null){PresentBoard();return;}
            if(boardLease!=null||wakingBoard)return;
            bool fresh;
            // 与独立画板共用命名对象。只依赖对象是否存在，不在 UI 线程等待锁。
            boardLease=new Mutex(false,BoardName("Window"),out fresh);
            if(!fresh){
                ReleaseBoard();
                await SignalBoard();
                return;
            }
            boardShow=new EventWaitHandle(false,EventResetMode.AutoReset,BoardName("Show"));
            GoalBoard.Store disk;
#if VERIFY
            if(testing){
                if(string.IsNullOrEmpty(fixture))throw new InvalidOperationException();
                disk=new GoalBoard.Store(Path.Combine(fixture,"board"));
            }else
#endif
            disk=new GoalBoard.Store();
            // No WPF controls on the worker. Coalesce repeated clicks until the first tree is ready.
            var prepared=await System.Threading.Tasks.Task.Run(()=>new GoalBoard.Desktop(disk,true));
            if(closed||ending||Silent||!active){ReleaseBoard();return;}
            board=prepared;
            board.Draw();
            var w=board.Host=new Window{Title="目标画板",Width=board.Body.Width,Height=board.Body.Height,
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
                Background=Brushes.Transparent,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual};
            board.Attach();PlaceInitialBoard();
            w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args){
                if(ending||closed||board!=prepared||!prepared.InForm)return;
                args.Cancel=true;NotifyUser("画板还有草稿，请先保存或取消编辑。");
            };
            w.Closed+=delegate{if(board==prepared)ReleaseBoard();};
            boardRefresh=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(750)};
            boardRefresh.Tick+=delegate{
                if(closed||ending||board!=prepared||boardShow==null)return;
                try{
                    if(boardShow.WaitOne(0))PresentBoard();
                    else if(w.IsVisible&&w.WindowState!=WindowState.Minimized)board.Poll();
                    health.Ok("画板刷新");
                }catch(Exception e){
                    Fault("画板刷新",e);
                    if(testing)throw;
                }
            };
            w.Show();
            if(board!=prepared||closed||ending)return;
            boardRefresh.Start();health.Ok("目标画板");
        }catch(Exception e){
            Fault("目标画板",e);
            if(board==null||board.Host==null||!board.Host.IsVisible)ReleaseBoard();
            if(!closed&&!ending)ShowHub("boardError");
        }
    }
}
