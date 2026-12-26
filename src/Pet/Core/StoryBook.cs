using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed partial class Whale {
    sealed class MiniStory {
        public string title {get;set;}
        public string body {get;set;}
        public string[] parts {get;set;}
    }
    MiniStory currentStory;
    int page;
    readonly Queue<MiniStory> recentStories=new Queue<MiniStory>();
#if VERIFY
    StoryMock storyTest;
#endif
    bool StoryOnline {get{return
#if VERIFY
        testing?storyTest!=null:
#endif
        prefs.Online&&!string.IsNullOrWhiteSpace(prefs.Secret);}}
    bool writingStory;
    string StoryLabel(){
        if(writingStory)return "故事构思中…";
        if(currentStory==null)return StoryOnline?"新故事 · 联网计费":"故事 · 未开启";
        string name=currentStory.title;
        if(name.Length>16)name=name.Substring(0,char.IsHighSurrogate(name[15])?15:16)+"…";
        return (readingStory==currentStory?"接着听 · ":"开始听 · ")+name;
    }
    MiniStory readingStory;
    int Pages {get{return readingStory==null?0:readingStory.parts.Length;}}
    // Rotate creative constraints independently. Never include user data or prior text.
    readonly Queue<int> settingsUsed=new Queue<int>(),voicesUsed=new Queue<int>(),wantsUsed=new Queue<int>();
    string DrawSeed(string[] pool,Queue<int> used){
        int i=dice.Next(pool.Length);
        while(used.Contains(i))i=(i+1)%pool.Length;
        used.Enqueue(i);if(used.Count>pool.Length/2)used.Dequeue();
        return pool[i];
    }
    string StoryPrompt(){
        string place=DrawSeed(new[]{"末班缆车","老澡堂的木牌","快拆掉的露天戏台","市集上的修伞摊","台风前的婚宴","水族馆的员工通道","招牌写错字的理发店","清晨第一笼包子","水下的旧货拍卖会","停电的照相馆","货轮上的洗衣房","街坊办的运动会","海港的试音室","临时改道的渡船","开在屋顶的菜园","只剩最后一排的电影院","总在漏雨的排练厅","无人认领的奖杯陈列柜","半夜开门的裁缝铺","寄宿学校的值班室","潮湿的标本室","街角的刨冰车","翻修中的旧旅馆","准备歇业的玩具厂"},settingsUsed);
        string want=DrawSeed(new[]{"想逞个能","怕当场露馅","欠人一次道歉","想让某个人再来一次","不甘心输得太难看","偷偷给人留个位置","想讨回一笔小小的人情","想替朋友保住面子","舍不得散场","想证明自己没听错","想让胆小鬼先赢一回","特别想混进去看看"},wantsUsed);
        string voice=DrawSeed(new[]{"一本正经地交代一场小闹剧，笑点靠动作升级","从一件可疑的证物讲起，让人可以凭线索猜到真相","一场温柔的合谋，两个人都假装没察觉","我替自己辩解，越辩解越好笑","只有一条荒唐的世界规则，把它的后果推到底","用两个人的短对白交锋，最后一句让人改观","先说一件离谱的后果，再倒回去讲清来龙去脉","讲一次有输有赢的冒险，结尾给出具体代价"},voicesUsed);
        return new JavaScriptSerializer().Serialize(new {
            model="deepseek-flash",thinking=new {type="enabled"},reasoning_effort="high",stream=false,
            response_format=new {type="json_object"},
            messages=new[]{
                new {role="system",content="你是住在桌角的鲸鱼娘。用第一人称给熟悉的成年朋友讲一篇完整的中文故事，像在讲自己亲历的一件事。你有点爱面子，也会注意到别人没注意的小事。先想清楚整件事的来龙去脉，再开始写。让初次听的人知道我在哪儿，身边的人跟我是什么关系，我为什么非要做这件事。写出人物的选择、碰到的麻烦和改变主意的缘由，用动作与对白把关键经过讲透。时间、地点或人物切换时给一点交代，别让听众猜代词指谁。结尾要让人知道事情到底怎么解决了，谁受到了什么影响。若有反转，提前铺好线索，把真相讲清楚。写完从没听过这件事的人的角度回读，补上漏掉的因果，删去多余的解释。灵感不合情理就改，连贯好懂最重要。只讲一件事。写成带冷幽默的小故事，或一次让人想再试一次的小经历。正文约380到560个汉字，分成10到14个自然段，每段尽量在45字内。能用几句话讲完的冷笑话就直接收在笑点上，绝不凑字。结局留足空间，全文不超过700字。不写提纲、页码、说教、未完待续或创作分析。只返回一个 JSON 对象，格式为 {\"title\":\"简短篇名\",\"body\":\"完整正文\"}。正文可以自然分段，由读者的设备负责分页。"},
                new {role="user",content="灵感起点是"+place+"。我"+want+"。这次试试"+voice+"。把灵感化进具体情节，别复述要求。"}
            }});
    }
    const int StoryPageLimit=24;
    // Reflow excessive paragraph breaks, never cut a story at the page limit.
    static string[] Paginate(string body){
        var pages=new List<string>();
        if(string.IsNullOrWhiteSpace(body))return pages.ToArray();
        foreach(string raw in body.Replace("\r","\n").Split('\n')){
            string p=raw.Trim();
            if(p.Length==0)continue;
            var ends=System.Globalization.StringInfo.ParseCombiningCharacters(p);
            const string close="”’」』》】）〕〉";
            const string stop="。！？!?…";
            const string pause="，、；：,;:— ";
            for(int start=0;start<ends.Length;){
                int limit=Math.Min(ends.Length,start+58),cut=limit;
                if(limit<ends.Length){
                    int soft=0;
                    for(int j=limit;j>start+12;j--){
                        char next=p[ends[j]],prev=p[ends[j]-1];
                        if(close.IndexOf(next)>=0||stop.IndexOf(next)>=0||pause.IndexOf(next)>=0)continue;
                        if("“‘「『《【（".IndexOf(prev)>=0)continue;
                        if(close.IndexOf(prev)>=0||stop.IndexOf(prev)>=0){cut=j;soft=0;break;}
                        if(soft==0&&pause.IndexOf(prev)>=0)soft=j;
                    }
                    if(soft>0)cut=soft;
                    while(cut<ends.Length&&(close+stop+pause).IndexOf(p[ends[cut]])>=0&&cut<limit+5)cut++;
                }
                int end=cut==ends.Length?p.Length:ends[cut];
                pages.Add(p.Substring(ends[start],end-ends[start]));start=cut;
            }
        }
        return pages.ToArray();
    }
    static bool SimilarStoryText(string a,string b){
        var x=Pairs(a);var y=Pairs(b);
        int common=x.Count(y.Contains);
        return a==b||(common>=4&&common*5>=x.Count+y.Count);
    }
    MiniStory ParseStory(string content){
        bool over;
        return ParseStory(content,out over);
    }
    MiniStory ParseStory(string content,out bool over){
        over=false;
        if(string.IsNullOrWhiteSpace(content))return null;
        MiniStory tale;
        try{tale=new JavaScriptSerializer().Deserialize<MiniStory>(content);}catch{return null;}
        if(tale==null||string.IsNullOrWhiteSpace(tale.body))return null;
        string t=tale.body.Trim().Replace('\t',' ');
        if(t.Length>4096){over=true;return null;}
        if(!t.Any(c=>c>=0x4e00&&c<=0x9fff)||t.Any(c=>char.IsControl(c)&&c!='\r'&&c!='\n')||
           t.Contains("://")||t.Contains("sk-")||t.Contains("<")||
           new[]{"这个故事告诉","未完待续","欲知后事","下回分解","作为一个AI","作为人工智能"}.Any(t.Contains))return null;
        string tail=t.TrimEnd('”','’','」','』','）',' ','\n','\r');
        if(tail.Length==0||"。！？!?….~～".IndexOf(tail[tail.Length-1])<0)return null;
        string title=(tale.title??"").Trim();
        if(title.Length==0||title.Length>80||title.Any(char.IsControl)||title.Contains("://")||title.Contains("sk-")||title.Contains("<"))title="鲸鱼娘的故事";
        tale.title=title;
        foreach(var old in recentStories)if(SimilarStoryText(old.body,t))return null;
        tale.body=t;tale.parts=Paginate(t);
        if(tale.parts.Length>16){
            var compact=Paginate(string.Concat(tale.parts));
            if(compact.Length<tale.parts.Length)tale.parts=compact;
        }
        if(tale.parts.Length>StoryPageLimit){over=true;return null;}
        return tale.parts.Length==0?null:tale;
    }
}
