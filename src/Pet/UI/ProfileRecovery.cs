using System;
using System.IO;
using System.Windows;

internal sealed partial class Whale {
    string recoveryMessage="";
    void RecoveryPage(){
        if(funState!=LoadState.CorruptOrDecryptFailed){Explain("玩法设置已可用。");Row("done","返回运行状态",BackPage);return;}
        Explain("先尝试读取原来的玩法。文件能读时，可恢复已经保存的布局、玩法和次数，替换本次临时调整。");
        Explain("如果原件仍然损坏，你可以选择保留原件，用本次设置新建。两种操作都会保留当前的联网、搭话和记忆开关，不改密钥。");
        if(recoveryMessage!="")Explain(recoveryMessage);
        Row("read","恢复已保存的玩法",()=>RecoverProfile(false),"重新读取",true);
        if(recoveryMessage==RebuildHint)Row("rebuild","保留原件并新建设置",()=>RecoverProfile(true),"确认新建");
        Row("cancel","暂不处理",BackPage);
    }
    const string RebuildHint="原件仍无法正常解读。新建设置时会在同一目录保留带时间标记的原件。";
    void RecoverProfile(bool replace){
        if(closed||ending||!HubOpen||sheet!="recovery"||funState!=LoadState.CorruptOrDecryptFailed)return;
        if(replace&&recoveryMessage!=RebuildHint)return;
        if(options!=null||dragging||rightHeld||holding||localMoving||ballLive){
            recoveryMessage="请先关闭搭话设置，结束拖动或弹球。";RedrawHub();return;
        }
        var file=TalkFile("fun");
#if VERIFY
        if(!testing||testRoot==null||fixture==null||Path.GetDirectoryName(fixture)!=testRoot||Path.GetDirectoryName(file)!=fixture)
            throw new InvalidOperationException("恢复路径未隔离");
#endif
        FunProfile candidate=null;
        var loaded=LoadFile(file,ref candidate);
        if(loaded==LoadState.Loaded&&replace){
            recoveryMessage="原件已可以读取，未覆盖。请点恢复已保存的玩法。";RedrawHub();return;
        }
        try{
            if(loaded==LoadState.CorruptOrDecryptFailed){
                // A busy file is never treated as permission to replace contents.
                using(var check=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None)){}
            }
            if(loaded!=LoadState.Loaded&&!replace){recoveryMessage=RebuildHint;RedrawHub();return;}
            if(loaded!=LoadState.Loaded)candidate=fun;
            NormalizeFun(candidate);
            var original=fun;
            fun=candidate;
            try{
                CopyPreferences(prefs);
                var backup=loaded==LoadState.CorruptOrDecryptFailed?file+"."+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"."+Guid.NewGuid().ToString("N")+".unreadable":null;
                AtomicFile.Write(file,Seal(candidate),backup);
            }catch{fun=original;throw;}
        }catch(Exception e){
            Fault("玩法设置",e);
            recoveryMessage="设置文件暂时无法读写，原件已保留。请在文件解除占用后重试。";RedrawHub();return;
        }
        recoveryMessage="";health.Ok("玩法设置");funState=LoadState.Loaded;dirtyFun=false;
        modules.Suspend();emotion.Bond=fun.Bond;
        ApplySilence();RefreshRail();Publish();ReactionState();
        if(HubOpen)BackPage();
        NotifyUser(loaded==LoadState.Loaded?"已恢复保存的玩法设置。":"已用本次玩法新建设置。");
    }
}
