using System;
using System.Windows;

internal sealed partial class Whale {
    string ExitBlocked(){
        if(board!=null&&board.InForm)return "画板还有草稿，请先保存或取消编辑。";
        if(boardLease!=null&&(board==null||board.BusyEditing))return "正在更新画板，请稍后再试。";
        if(options!=null)return "搭话设置还开着，请先保存或取消。";
        if(dragging||localMoving||rightHeld||holding)return "请先结束当前拖动。";
        return "";
    }
    bool WaitingToSave{
        get{return appearancePending||positionPending||dirtyFun||dirtyTide;}
    }
    void RetrySaves(){
        if(closed||ending)return;
        if(appearancePending)SaveAppearance();
        if(positionPending)SaveLocal();
        if(dirtyFun&&funState!=LoadState.CorruptOrDecryptFailed)SaveFun();
        if(dirtyTide)FlushTide();
    }
    bool saveWarning;
    void ExitPage(){
        string blocked=ExitBlocked();
        if(blocked!=""){
            Explain(blocked);
            if(board!=null&&board.InForm)Row("tool.board","回到画板",OpenBoard);
            if(options!=null)Row("talk.options","回到搭话设置",()=>ExecuteCard("talk.options"));
            Row("recheck","重新检查",RedrawHub);
            Row("stay","继续陪伴",HideHub);return;
        }
        Explain(localMode?"将关闭鲸鱼娘和工具栏。下次双击「鲸鱼娘桌宠.exe」即可启动。":
            "将关闭工具栏和互动功能。Codex 及其原生角色会保留。");
        if(board!=null)Explain("内置目标画板也会关闭，已保存的内容会保留。");
        if(wallpaperPending)Explain("每日壁纸正在处理，退出桌宠后仍会继续。");
        if(pendingTalk)Explain("会停止等待本次回复。已发送的请求仍可能计费。");
        if(readingStory!=null||currentStory!=null)Explain("本次故事和页码只保留到退出前。");
        bool unsaved=saveWarning&&WaitingToSave;
        if(unsaved){
            Explain("仍有设置未能写入，退出会丢失这些改动。可先关闭占用配置文件的程序，再点重试。");
            if(funState==LoadState.CorruptOrDecryptFailed)
                Row("recover","恢复玩法设置",()=>{recoveryMessage="";GoToPage("recovery");});
            else Row("retry","重试保存",()=>{RetrySaves();RedrawHub();});
        }
        Row("stay","继续陪伴",HideHub,"取消退出",true);
        Row("confirm",unsaved?"放弃未保存的设置并退出":"确认退出",()=>FinishExit(unsaved),"退出");
    }
    void FinishExit(bool discard){
        if(!HubOpen||sheet!="exit"||closed||ending)return;
        if(ExitBlocked()!=""){RedrawHub();return;}
        RetrySaves();
        if(WaitingToSave&&!discard){saveWarning=true;RedrawHub();return;}
        ending=true;HideHub();
        Application.Current.Shutdown();
    }
}
