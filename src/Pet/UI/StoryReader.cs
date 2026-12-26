using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed partial class Whale {
    int readingPage;
    bool OpenBook {get{return speech.IsVisible&&ReadingCaption;}}
    static bool Ribbon(double u,double v){
        return Math.Abs(u-.5)<=.108&&v>=.492&&v<.60;
    }
    void TurnBook(){
        if(pendingTalk&&!ShortOpen){ShowHub("waiting");return;}
        if(OpenBook&&ShowWholePage())return;
        if(playtime.Elapsed.TotalMilliseconds<nextCaptionTap)return;
        nextCaptionTap=playtime.Elapsed.TotalMilliseconds+150;
        if(OpenBook&&(captionTheme=="短笺"||currentStory==null))EndLine();
        else if(currentStory==null)ShowHub("story");
        else TellStory();
    }
    void NextPage(){
        readingStory=currentStory;
        string line=currentStory.parts[page++];
        readingPage=page;
        if(page==currentStory.parts.Length){page=0;currentStory=null;}
        Deliver(line,"故事");
        nextCaptionTap=playtime.Elapsed.TotalMilliseconds+150;
    }
    void ReopenPage(){
        if(readingStory==null||readingPage<=0||(currentStory!=null&&readingStory!=currentStory))return;
        currentStory=readingStory;page=readingPage-1;
    }
    void PreviousPage(){
        if(readingStory==null||readingPage<=1)return;
        currentStory=readingStory;page=readingPage-2;NextPage();
    }
    bool StoryReady(int id,bool manual){
        return !Silent&&!closed&&!ending&&active&&id==revision&&!dragging&&!rightHeld&&options==null&&
               (manual||(!Muted&&prefs.Auto&&!tray.IsVisible&&Inactive()<=120000&&(art.pose==Pose.Idle||art.pose==Pose.Typing)));
    }
    async Task PresentStory(int id,bool manual,bool replace){
        if(!StoryReady(id,manual))return;
        if(!replace&&currentStory!=null){
            if((!OpenBook||captionTheme=="短笺")&&readingStory==currentStory)ReopenPage();
            NextPage();return;
        }
        if(!StoryOnline){
            if(manual)ShowHub("story");
            return;
        }
        MiniStory tale=null;
        int expected=captionNumber;
        bool over=false;
        string error="这篇没写好或有点像旧故事。再点一次换个新的吧。";
        try{
            writingStory=true;
            HttpMessageHandler handler=
#if VERIFY
            testing?(HttpMessageHandler)storyTest:
#endif
            new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
            using(var http=new HttpClient(handler,!testing){Timeout=TimeSpan.FromSeconds(150),MaxResponseContentBufferSize=2097152}){
                var task=SendChat(http,
#if VERIFY
                    testing?"fake_test_only":
#endif
                    prefs.Secret,StoryPrompt(),TalkToken);
                if(manual&&!task.IsCompleted&&StoryReady(id,true))Say("我想想怎么把这件事讲清楚，写好就来找你。","翻书");
                expected=captionNumber;
                string json=await task;
                if(closed||id!=revision)return;
                var result=new JavaScriptSerializer().Deserialize<ChatAnswer>(json);
                var first=result==null||result.choices==null?null:result.choices.FirstOrDefault();
                if(first!=null&&first.finish_reason=="length")error="这篇没写到结尾，先不讲半截。稍后再试吧。";
                if(first!=null&&first.message!=null&&first.finish_reason=="stop")tale=ParseStory(first.message.content,out over);
            }
        }catch(TaskCanceledException){error="等了好一会儿，故事还没写好。稍后再试吧。";}
        catch(WebException e){error="DeepSeek 返回 "+e.Message+"，这回没拿到故事。";}
        catch{error="这次没连上，待会儿再找我讲吧。";}
        finally{if(id==revision)writingStory=false;}
        if(closed||id!=revision)return;
        bool present=expected==captionNumber&&(!HubOpen||sheet=="waiting")&&StoryReady(id,manual);
        if(present&&sheet=="waiting")HideHub();
        if(over){
            if(present)ShortRead(false,previousWork);
            chatInfo="故事过长，已换成冷笑话";
            return;
        }
        if(tale==null){
            chatInfo=error;
            if(manual&&present)Say(error);else turnsSinceStory=0;
            return;
        }
        currentStory=tale;page=0;recentStories.Enqueue(tale);
        while(recentStories.Count>12)recentStories.Dequeue();
        health.Ok("故事");chatInfo="DeepSeek 新故事";
        if(present&&(!ballLive||manual))NextPage();
    }
    async void TellStory(bool replace=false){
        if(writingStory&&active&&!closed&&!Silent&&!dragging){ShowHub("waiting");return;}
        if(Silent||!active||closed||pendingTalk)return;
        var ticket=BeginTalk();int id=revision;
        try{Later();await PresentStory(revision,true,replace);}
        catch(Exception e){if(active&&!closed&&id==revision){Fault("故事",e);Say("这次故事没讲成。");}}
        finally{CompleteTalk(ticket);}
    }
}
