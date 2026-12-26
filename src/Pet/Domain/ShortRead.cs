using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Whale {
    sealed class ShortDeck {
        readonly HashSet<string> used=new HashSet<string>();
        readonly Queue<string> recent=new Queue<string>();
        public string Draw(Random rng,IEnumerable<string> lines,string[] preferred=null){
            var all=lines.Distinct().ToList();
            var fresh=all.Where(s=>!used.Contains(s)).ToList();
            if(fresh.Count==0){
                used.ExceptWith(all);
                fresh=all;
            }
            var choices=fresh.Where(s=>!recent.Contains(s)).ToList();
            if(choices.Count==0)choices=fresh;
            if(preferred!=null&&choices.Any(preferred.Contains))
                choices=choices.Where(preferred.Contains).ToList();
            string line=choices[rng.Next(choices.Count)];
            used.Add(line);recent.Enqueue(line);
            if(recent.Count>16)recent.Dequeue();
            return line;
        }
    }
    readonly ShortDeck jokes=new ShortDeck(),boosts=new ShortDeck();
    string Encouragement(WorkSample jobs,bool first=true){
        var keys=new List<string>();
        if(prefs.Remember){
            if(jobs!=null){
                if(jobs.latestBad<600)keys.Add(jobs.latestGood<jobs.latestBad?"回稳":"出错");
                if(!string.IsNullOrEmpty(jobs.topic))keys.Add(jobs.topic);
                if(jobs.busy>1)keys.Add("并行");
                if(jobs.latestGood<900)keys.Add("完成");
            }
            keys.AddRange(recentThemes.Where(k=>k=="学习"||k=="程序"||k=="论文"||k=="写作"||k=="桌宠"||k=="图表"||k=="演示"));
            string habits=HabitText();
            if(habits.Contains("深夜"))keys.Add("夜里");
            if(RecentTouch()=="摸头"||habits.Contains("摸头"))keys.Add("摸头");
            if(habits.Contains("同时"))keys.Add("习惯");
            if(habits.Contains("提起"))keys.Add("提起");
        }
        keys.Add("通用");
        var eligible=keys.Distinct().Where(boostLines.ContainsKey).Select(k=>boostLines[k]).ToList();
        return boosts.Draw(dice,eligible.SelectMany(pool=>pool),first?eligible[0]:null);
    }
    readonly Dictionary<string,List<int>> quotePools=new Dictionary<string,List<int>>();
    readonly Dictionary<string,int> quotePrevious=new Dictionary<string,int>();
    string quoteAuthor;
    enum ShortKind { Joke, Boost, Quote }
    ShortKind shortKind;
    bool ShortOpen {get{return captionTheme=="短笺";}}
    void NextShort(){
        if(shortKind==ShortKind.Quote)ReadQuote(quoteAuthor);
        else ShortRead(shortKind==ShortKind.Boost,previousWork,false);
    }
    int lastQuote=-1,autoSlot,quoteSlot;
    bool lastAutoQuote,boostNext;
    bool QuoteDue(){
        if(autoSlot==0)quoteSlot=dice.Next(lastAutoQuote?1:0,5);
        lastAutoQuote=autoSlot==quoteSlot;
        autoSlot=(autoSlot+1)%5;
        return lastAutoQuote;
    }
    int DrawQuote(string author){
        string key=author??"";
        List<int> pool;
        if(!quotePools.TryGetValue(key,out pool))quotePools[key]=pool=new List<int>();
        if(pool.Count==0)
            pool.AddRange(Enumerable.Range(0,quoteShelf.Length).Where(i=>author==null||quoteShelf[i][0]==author));
        int prev;
        if(!quotePrevious.TryGetValue(key,out prev))prev=-1;
        var eligible=pool.Where(i=>i!=lastQuote&&i!=prev).ToList();
        // If the final unseen line just appeared in another mode, finish the round
        // without echoing it, then start the next shuffled round.
        if(eligible.Count==0){
            pool.Clear();
            pool.AddRange(Enumerable.Range(0,quoteShelf.Length).Where(i=>author==null||quoteShelf[i][0]==author));
            eligible=pool.Where(i=>i!=lastQuote&&i!=prev).ToList();
        }
        if(eligible.Count==0){
            if(pool.Count==0)return -1;
            eligible.AddRange(pool);
        }
        int index=eligible[dice.Next(eligible.Count)];
        pool.Remove(index);quotePrevious[key]=index;lastQuote=index;
        return index;
    }
    void ReadQuote(string author=null){
        if(Silent||closed||!active||dragging)return;
        int index=DrawQuote(author);if(index<0)return;
        var item=quoteShelf[index];
        quoteAuthor=author;
        chatInfo="本机名言";
        ShowShort("“"+item[1]+"”",item[0]+item[2],ShortKind.Quote);
    }
    string shortCredit;
    void ShowShort(string line,string credit,ShortKind kind){
        if(pendingTalk&&!writingStory)CancelTalk();
        shortKind=kind;
        shortCredit=credit;
        Later();Deliver(line,"短笺");turnsSinceStory=0;
        if(kind==ShortKind.Quote)ShowWholePage();
        nextCaptionTap=0;
    }
    void ShortRead(bool boost,WorkSample jobs,bool first=true){
        if(Silent||closed||!active||dragging)return;
        string line=boost?Encouragement(jobs,first):jokes.Draw(dice,iceJokes);
        chatInfo=boost?"本机鼓励":"本机冷笑话";
        ShowShort(line,boost?"鲸鱼娘给你打气":"鲸鱼娘的冷笑话",boost?ShortKind.Boost:ShortKind.Joke);
    }
}
