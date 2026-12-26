using System;
using System.Threading;

internal sealed partial class Whale {
    // Dispatcher-owned. Invalidating a request and stopping its transport are separate:
    // an old handler may return after cancellation and must never publish over a newer turn.
    CancellationTokenSource talkRequest;
    bool pendingTalk {get{return talkRequest!=null;}}
    bool blocksCaption {get{return pendingTalk&&!writingStory;}}
    int revision;
    CancellationToken TalkToken {get{return pendingTalk?talkRequest.Token:CancellationToken.None;}}
    CancellationTokenSource BeginTalk(){
        return talkRequest=new CancellationTokenSource();
    }
    void CancelTalk(){
        revision++;
        var outgoing=talkRequest;
        talkRequest=null;writingStory=false;
        if(awaitingCaption&&!closed)AwaitCaption(false);
        if(outgoing!=null){
            try{outgoing.Cancel();}catch(Exception e){Fault("取消搭话",e);}
        }
    }
    void StopWaiting(){
        if(!pendingTalk)return;
        CancelTalk();Later();
        if(!ReadingCaption&&speech.IsVisible)EndLine();
        chatInfo="已停止等待";
    }
    void CompleteTalk(CancellationTokenSource ticket){
        bool owns=ReferenceEquals(talkRequest,ticket);
        if(owns)talkRequest=null;
        ticket.Dispose();
        if(!owns||closed||ending)return;
        if(awaitingCaption)AwaitCaption(false);
        if(HubOpen&&sheet=="waiting")ShowHub("home");
    }
}
