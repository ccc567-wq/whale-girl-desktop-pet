using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

internal sealed partial class Whale {
    string HealthSummary{
        get{return health.Count==0?"查看状态":health.Count+" 项待处理";}
    }
    void StatusPage(){
        Explain("鲸鱼娘桌宠  "+Version.Substring(0,Version.LastIndexOf('.')));
        Explain(localMode?(CodexEnabled&&fun.Follow?"正在本机陪伴。等 Codex 角色出现后，工具栏会跟过去。":"正在本机陪伴。左键拖动鲸鱼娘，右键可与她互动。"):
            "工具栏正跟随 Codex 的角色位置。可在「外观与工具栏」关闭跟随，恢复本机手势。");
        if(health.Count==0)Explain("当前没有记录到运行错误。");
        else{
            foreach(var scope in health.Issues.OrderBy(x=>x).ToArray()){
                var halted=modules.All.Find(e=>e.Item.Title==scope&&e.Errors>=3);
                if(halted!=null){
                    string id=halted.Item.Id=="fishball"?"fun.ballEnabled":"fun."+halted.Item.Id;
                    Row(id,scope,()=>ExecuteCard(id,true),"重新开启");continue;
                }
                string hint;
                switch(scope){
                case "玩法设置":hint=funState==LoadState.CorruptOrDecryptFailed?"原件无法读取，已保留。本次更改暂不写入。":"保存失败，会自动重试。";break;
                case "习惯统计":hint=habitState==LoadState.CorruptOrDecryptFailed?"原件无法读取，已保留。":"暂未写入，请检查文件是否被占用。";break;
                case "密钥配置":hint="请在搭话与隐私中检查密钥设置。";break;
                case "目标画板":case "画板刷新":hint="可重新打开画板，已保存的进度会保留。";break;
                case "本机位置":case "外观设置":hint="保存失败。会自动重试，也可以立即重试。";break;
                case "桌宠同步":hint="请检查 Codex 角色是否可见，稍后会自动重连。";break;
                case "任务数据":case "最近对话":hint="暂未读到数据。连接恢复后会继续刷新。";break;
                case "搭话":case "故事":hint="上次没有完成，可在陪我中重试。";break;
                default:hint="最近一次操作未完成。";break;
                }
                if(scope=="目标画板"||scope=="画板刷新"){
                    if(!cards.ContainsKey("tool.board"))Row("tool.board","重新打开目标画板",OpenBoard);
                }else Explain(scope+" · "+hint);
            }
        }
        if(lastNotice!=""&&Now-noticeAt<300000)Explain("最近提示 · "+lastNotice);
        if(funState==LoadState.CorruptOrDecryptFailed)
            Row("recover","恢复玩法设置",()=>{recoveryMessage="";GoToPage("recovery");},"保留原件");
        if(WaitingToSave&&health.Count>0&&funState!=LoadState.CorruptOrDecryptFailed)
            Row("retry","重试保存",()=>{RetrySaves();RedrawHub();});
        if(wallpaperPending)Explain(savingWall?"正在保存壁纸原图。":"每日壁纸正在找新图。");
        if(pendingTalk)Row("cancel","停止等待回复",()=>{StopWaiting();RedrawHub();});
        Row("talk.options","搭话与隐私",()=>ExecuteCard("talk.options"),prefs.Online?"可联网":"本地");
        LinkPage("games","互动与声音",modules.All.Count(e=>modules.Enabled(e))+" 项开启");
        Row("refresh","刷新状态",delegate{
            RetrySaves();nextWorkPoll=nextRead=0;
            if(!testing){Track();RefreshInbox(true);PollWork();}
            RedrawHub();
        });
        Row("exit","退出鲸鱼娘",()=>{saveWarning=false;GoToPage("exit");},"需确认");
    }
    string lastNotice="";
    double noticeAt;
    void NotifyUser(string line){
        if(closed||ending||string.IsNullOrEmpty(line))return;
        lastNotice=line;noticeAt=Now;
        if(Silent||!active||Dispatcher.HasShutdownStarted)return;
        if(speech.IsVisible&&(ReadingCaption||shown!=null||awaitingCaption||captionTheme!=null)||HubOpen||tray.IsVisible||pendingTalk){
            welcome.ToolTip="陪我 · "+line;
            return;
        }
        Say(line,null,true);
    }
}
