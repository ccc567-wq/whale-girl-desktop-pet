using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal sealed partial class Whale {
    public sealed class ChatPrefs {
        public string Secret="",Generation;
        public bool Online=false,Auto=true,Remember=true;
        public long QuietUntil;
    }
    public sealed class Tide {
        public int Day,Pat,Lift;
        public bool Parallel,Night;
    }
    readonly Random dice=new Random();
    readonly Slot talkClock=new Slot(),vanish=new Slot();
    readonly List<string> lastLines=new List<string>();
    ChatPrefs prefs=new ChatPrefs();
    List<Tide> tides=new List<Tide>();
    Window speech,options;
    TextBlock words;
    DateTime nextTalk,manualAfter,episode,lastWrite;
    bool dirtyTide;
    string mood="",chatInfo="本地台词";
    static DateTime Beijing(DateTime utc){return DateTime.SpecifyKind(utc.AddHours(8),DateTimeKind.Unspecified);}
    static DateTime BJ {get{return Beijing(DateTime.UtcNow);}}
    static int DayNo(DateTime at){return (int)(at.Date-new DateTime(2000,1,1)).TotalDays;}
    bool TrimDays(int today){
        return tides.RemoveAll(x=>x==null||x.Day<=today-30||x.Day>today)>0;
    }
    void FlushTide(){
        if(!dirtyTide||testing||habitState==LoadState.CorruptOrDecryptFailed)return;
        lastWrite=DateTime.UtcNow;
        if(StoreChat("habits",tides))dirtyTide=false;
    }
    void Notice(string action,int count){
        if(testing||!active||!prefs.Remember)return;
        var now=BJ;int day=DayNo(now);
        if(TrimDays(day))dirtyTide=true;
        bool night=now.Hour<5&&count>0&&Inactive()<120000;
        if(count>1)previousParallel=DateTime.UtcNow;
        if(count<2&&!night&&action=="")return;
        var item=tides.Find(d=>d.Day==day);
        if(item==null){item=new Tide{Day=day};tides.Add(item);}
        if(count>1&&!item.Parallel){item.Parallel=true;dirtyTide=true;}
        if(night&&!item.Night){item.Night=true;dirtyTide=true;}
        if(action!=""){
            if(action=="摸头"){if(item.Pat<int.MaxValue)item.Pat++;}else if(item.Lift<int.MaxValue)item.Lift++;
            RememberGesture(action);mood=action;episode=DateTime.UtcNow;dirtyTide=true;
        }
    }
    string HabitText(){
        if(!prefs.Remember)return "未启用";
        if(TrimDays(DayNo(BJ)))dirtyTide=true;
        var traits=new List<string>();
        if(tides.Count(d=>d.Parallel)>=3)traits.Add("常同时开几个任务");
        if(tides.Count(d=>d.Night)>=3)traits.Add("有时深夜工作");
        long p=tides.Sum(d=>(long)d.Pat),l=tides.Sum(d=>(long)d.Lift);
        if(p+l>=4)traits.Add(p>l?"常给我摸头":p<l?"爱提起我晃悠":"爱逗我玩");
        return traits.Count>0?string.Join("，",traits):"还在熟悉彼此";
    }
    string RecentTouch(){
        return prefs.Remember&&DateTime.UtcNow-episode<TimeSpan.FromMinutes(12)?mood:"";
    }
    string Summary(WorkSample jobs,DateTime at){
        string work=jobs==null?"状态未知":"运行"+jobs.busy+"个，近一小时完成"+jobs.done+"个、失败"+jobs.errors+"个";
        return "北京时间"+at.ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture)+"。Agent "+work+
            "。习惯："+HabitText()+"。近期互动："+(RecentTouch()==""?"无":RecentTouch())+"。";
    }
    DateTime previousParallel;
    string lastGesture="",gestureCue="";
    DateTime gestureAt;
    void RememberGesture(string what){
        if(!prefs.Remember)return;
        bool close=DateTime.UtcNow-gestureAt<TimeSpan.FromMinutes(6);
        if(!close||lastGesture!=what||gestureCue==""){
            gestureCue=close&&what=="摸头"&&(lastGesture=="提起"||lastGesture=="生气"||lastGesture=="戳脸")?"和好":
                     close&&lastGesture=="摸头"&&what=="提起"?"骗我":what;
        }else if(what=="摸头"&&gestureCue!="和好")gestureCue="再摸";
        lastGesture=what;gestureAt=DateTime.UtcNow;
    }
    string Moment(){
        return prefs.Remember&&DateTime.UtcNow-gestureAt<TimeSpan.FromMinutes(8)?gestureCue:"";
    }
    readonly List<string> recentThemes=new List<string>();
    int turnsSinceStory;
    static HashSet<string> Pairs(string line){
        var s=new string(line.Where(c=>char.IsLetter(c)).ToArray());
        var pairs=new HashSet<string>();
        for(int i=1;i<s.Length;i++)pairs.Add(s.Substring(i-1,2));
        return pairs;
    }
    bool Repeated(string line){
        var a=Pairs(line);
        return lastLines.Any(old=>{
            if(old==line)return true;
            var b=Pairs(old);
            int count=a.Count(b.Contains);
            return count>=3&&count*4>=a.Count+b.Count;
        });
    }
    void Deliver(string line,string theme){
        Say(line,theme);KeepLine(line,theme);
    }
    void KeepLine(string line,string theme){
        lastLines.Add(line);if(lastLines.Count>16)lastLines.RemoveAt(0);
        recentThemes.Insert(0,theme);if(recentThemes.Count>5)recentThemes.RemoveAt(5);
        turnsSinceStory=theme=="故事"?0:turnsSinceStory+1;
    }
    string Pick(string theme){
        var pool=notes[theme].Where(t=>!Repeated(t)).ToList();
        if(pool.Count==0)return null;
        return pool[dice.Next(pool.Count)];
    }
    string OfflineLine(WorkSample jobs,DateTime at){
        return Pick("闲聊")??notes["闲聊"].First(t=>!lastLines.Contains(t));
    }
    string PlanLine(WorkSample jobs,DateTime at,out string theme,bool automatic=false){
        theme=Moment();
        string line=null;
        if(theme!=""){
            gestureCue="";
            line=Pick(theme);
            if(line!=null)return line;
        }
        var options=new List<string>();
        if(jobs!=null){
            if(jobs.latestBad<600)options.Add(jobs.latestGood<jobs.latestBad?"回稳":"出错");
            if(prefs.Remember&&jobs.busy==0&&jobs.latestGood<900&&previousParallel>DateTime.UtcNow.AddMinutes(-10))options.Add("收工");
            if(prefs.Remember&&!string.IsNullOrEmpty(jobs.topic)&&notes.ContainsKey(jobs.topic))options.Add(jobs.topic);
            if(jobs.busy>1)options.Add(HabitText().Contains("同时")?"习惯":"并行");
            if(jobs.latestGood<900)options.Add("完成");
            if(jobs.busy==1)options.Add("进行");
        }
        if(options.Count>0&&options[0]=="出错"&&!recentThemes.Contains("出错")){
            line=Pick("出错");if(line!=null){theme="出错";return line;}
        }
        if(automatic&&currentStory==null&&turnsSinceStory>=3&&!ballLive){
            theme="短笺";return null;
        }

        if(at.Hour==12||at.Hour==18)options.Add("饭点");
        if(at.Hour<5)options.Add("夜里");
        if(HabitText().Contains("摸头"))options.Add("熟人");
        foreach(string key in options){
            if(recentThemes.Contains(key))continue;
            if(recentThemes.Count>0&&recentThemes[0]!="闲聊"&&recentThemes[0]!="故事")break;
            line=Pick(key);
            if(line!=null){theme=key;return line;}
        }
        theme="闲聊";return OfflineLine(jobs,at);
    }
    void Later(){nextTalk=DateTime.UtcNow.AddMinutes(dice.Next(30,61));}
    bool Muted {get{return prefs.QuietUntil>DateTime.UtcNow.Ticks;}}
    void TalkTick(){
        if(closed)return;
        if(prefs.Remember&&TrimDays(DayNo(BJ)))dirtyTide=true;
        if(dirtyTide&&DateTime.UtcNow-lastWrite>TimeSpan.FromSeconds(20))FlushTide();
        if(Silent||HubOpen||ballLive||!active||dragging||rightHeld||tray.IsVisible||options!=null||pendingTalk)return;
        if(speech.IsVisible||!prefs.Auto||Muted||(!testing&&Inactive()>120000)||DateTime.UtcNow<nextTalk)return;
        if(art.pose!=Pose.Idle&&art.pose!=Pose.Typing)return;
        Speak(false);
    }
    bool CanDeliver(int id,bool manual){
        if(closed||ending||Silent||!active||id!=revision||dragging||rightHeld||options!=null)return false;
        return manual||(!HubOpen&&!ballLive&&!Muted&&prefs.Auto&&(testing||Inactive()<=120000));
    }
    async void Speak(bool manual,string previous=null,string previousTheme=null){
        bool followUp=previous!=null;
        if(Silent||closed||ending||!active||pendingTalk||(!manual&&!followUp&&DateTime.UtcNow<manualAfter))return;
        int original=captionNumber;if(followUp)AwaitCaption(true);
        var ticket=BeginTalk();int id=revision;Later();
        try{
            if(!manual&&!followUp&&!speech.IsVisible&&QuoteDue()){
                ReadQuote();return;
            }
            bool topics=prefs.Remember;var jobs=followUp?null:await Task.Run(()=>ReadWork(true,topics));
            if(!CanDeliver(id,manual))return;
            DateTime at=BJ;
            string theme=previousTheme,local,line=null;
            if(followUp){
                local=Pick(theme);
                if(local==null&&theme!="闲聊"){
                    // A local thread stays local even after all its replies have been heard.
                    var candidates=notes[theme].Where(s=>s!=previous);
                    local=candidates.OrderBy(s=>lastLines.LastIndexOf(s)).FirstOrDefault();
                }
                if(local==null)local=OfflineLine(null,at);
            }else local=PlanLine(jobs,at,out theme,!manual);
            if(theme=="短笺"){ShortRead(boostNext,jobs);boostNext=!boostNext;return;}

            chatInfo="本地台词";
            received=null;
            if(CloudAllowed(followUp,theme,previousTheme)&&!testing&&prefs.Online&&!string.IsNullOrWhiteSpace(prefs.Secret)){

                try{
                    using(var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
                        Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=65536}){
                        var response=followUp?SendChat(http,prefs.Secret,ContinuePayload(previous),ticket.Token)
                            :SendChat(http,prefs.Secret,Payload(Summary(jobs,at)),ticket.Token);
                        if(manual&&!followUp&&await Task.WhenAny(response,Task.Delay(1400,ticket.Token))!=response&&CanDeliver(id,true))
                            Say("嗯……");
                        string raw=await response;
                        if(!CanDeliver(id,manual))return;
                        if(followUp)line=DecodeLine(raw);
                        else{received=ParseDialogue(ChatText(raw));line=received==null?null:received.line;}
                    }
                    chatInfo=line==null?"回复不合适，已用本地台词":"DeepSeek 已回复";
                }catch(WebException e){if(id!=revision)return;chatInfo="接口返回 "+e.Message+"，已用本地台词";}
                catch{if(id!=revision)return;chatInfo="连接未成功，已用本地台词";}
            }
            if(!CanDeliver(id,manual))return;
            if(sheet=="waiting"&&HubOpen)HideHub();
            if(followUp&&(original!=captionNumber||!speech.IsVisible||dragging||rightHeld||options!=null))return;
            if(line==null||Repeated(line)){
                if(line!=null)chatInfo="回复重复，已用本地台词";
                line=local;
                if(!followUp&&theme=="闲聊"&&canRun&&modules.Enabled("banter")){
                    var pool=BanterBubbleUpgrade.Library.Where(x=>!Repeated(x.line)).ToArray();
                    if(pool.Length>0)line=pool[dice.Next(pool.Length)].line;
                }
            }
            health.Ok("搭话");Deliver(line,theme);
        }catch(Exception e){if(CanDeliver(id,manual)){Fault("搭话",e);Say("我刚刚冒了个泡，思路也跟着游走了。");}}
        finally{if(id==revision)manualAfter=DateTime.UtcNow.AddSeconds(3);CompleteTalk(ticket);}
    }
    void InitTalk(){
        angle=dice.Next(angles.Length);if(!testing){
            LoadProfile();
            if(prefs.Online)chatInfo="已启用，等待首次搭话";
        }
        BuildCaption();
        speech.SourceInitialized+=delegate{WireCaption();};
        speech.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!ending&&!closed){e.Cancel=true;EndLine();}};
        vanish.Interval=TimeSpan.FromSeconds(8);vanish.Tick+=delegate{if(captionTheme=="故事")ReopenPage();EndLine();};
        Later();talkClock.Interval=TimeSpan.FromSeconds(12);talkClock.Tick+=delegate{TalkTick();};
        if(!testing)talkClock.Start();
    }
    void StopTalk(){
        CancelTalk();talkClock.Stop();lips.Stop();vanish.Stop();FlushTide();
    }
    void TalkMenu(CommandNode m){
        Option(m,"talk.chat","陪我聊聊",delegate{if(pendingTalk)ShowHub("waiting");else Speak(true);});
        Option(m,"talk.quiet",Muted?"恢复主动搭话":"安静一小时",delegate{
            SetMode(Muted?0:1);
        });
        Option(m,"talk.options","搭话设置与密钥",delegate{ShowTalkSettings();});
        var shortMenu=m.Group("talk.short","冷笑话、鼓励与名言");
        Option(shortMenu,"talk.joke","讲个冷笑话",delegate{ShortRead(false,null);});
        Option(shortMenu,"talk.boost","给我打打气",delegate{ShortRead(true,previousWork);});
        var byName=shortMenu.Group("talk.quotes","听句名言");
        Option(byName,"talk.random","随机来一句",delegate{ReadQuote();});
        byName.Divide();
        foreach(string person in quoteShelf.Select(x=>x[0]).Distinct()){
            string name=person;
            Option(byName,"talk.quote."+name,name,delegate{ReadQuote(name);});
        }
        Option(m,"talk.story",StoryLabel(),delegate{TellStory();}).InputGestureText="右键点领结";
        if(pendingTalk)Option(m,"talk.cancel","停止等待",StopWaiting);
        if(currentStory!=null&&StoryOnline&&!writingStory)Option(m,"talk.new","换个新故事 · 联网计费",delegate{TellStory(true);});
    }
}
