using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Reflection;

[assembly:AssemblyVersion("3.1.0.0")]
[assembly:AssemblyFileVersion("3.1.0.0")]
[assembly:AssemblyProduct("鲸鱼娘每日壁纸")]
[assembly:AssemblyDescription("收藏推荐与静态风景轮换")]
internal static partial class Daily {
    static int W=2560,H=1600;
    // A single command holds the per-session mutex. The UI can cancel during
    // selection without interrupting an atomic disk commit or a Windows SPI call.
    static CancellationToken Cancellation;
    static void CheckStopped(){Cancellation.ThrowIfCancellationRequested();}
    static double X=.75,Y=.7;
    const string SourceFile="来源.tsv",HistoryFile="历史.tsv";
    static readonly string[] Kinds={"未来科技","真实奇景","幻想世界"};
    static readonly Dictionary<string,Source> Sources=new Dictionary<string,Source>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> usedIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly List<HistoryEntry> History=new List<HistoryEntry>();
    static readonly List<string> Unchanged=new List<string>();
    static bool Banned(string id){return id=="4lkjql"||id=="po51w9";}
    static bool Poster(string hash){
        return new[]{"0011011101000111000001110010111101001101011111111001111101011111","0010111010011111110101110000000100010111111110010110101010011101"}.Any(h=>Distance(h,hash)<=9);
    }
    static int Distance(string x,string y){
        if(x==null||y==null||x.Length!=64||y.Length!=64)return 64;
        int n=0;for(int j=0;j<64;j++)if(x[j]!=y[j])n++;return n;
    }
    static bool Used(string id){
        return Banned(id)||Sources.ContainsKey(id)||usedIds.Contains(id)||File.Exists(ImageFile(id));
    }
    static bool Rejected(Feature f){
        return Poster(f.Hash)||History.Any(h=>Distance(h.Hash,f.Hash)<6);
    }
    static string Issue(Exception error){
        var web=error as WebException;
        if(web!=null){
            var response=web.Response as HttpWebResponse;
            if(response!=null)using(response)return "HTTP "+(int)response.StatusCode;
            return "网络 "+web.Status;
        }
        return error.GetType().Name;
    }
    static void Note(string s){
        try{
            const string path="运行.log";
            if(!File.Exists(path)||(Ordinary(path)&&new FileInfo(path).Length<=8*1024*1024))
                File.AppendAllText(path,DateTime.Now.ToString("s")+" "+s+Environment.NewLine,Encoding.UTF8);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal sealed class Options {
        public bool Learn=true,Steam=true,Online=true;
        public Options Copy(){return (Options)MemberwiseClone();}
        public static Options Read(){
            var p=new Options();
            string file=Data("选项.txt");
            if(!File.Exists(file))return p;
            var lines=ReadRows(file);
            p.Online=lines.Contains("联网找图=开");
            p.Steam=lines.Contains("小红车灵感=开");
            p.Learn=lines.Contains("按收藏推荐=开");
            return p;
        }
        public void Write(){
            SaveRows(Data("选项.txt"),new[]{"联网找图="+(Online?"开":"关"),"小红车灵感="+(Steam?"开":"关"),"按收藏推荐="+(Learn?"开":"关")});
        }
    }
    static Options Settings=new Options();
    internal sealed class Source {
        public string Id,Text,Url,Sha;
        public int K,Bits;
        public string Row{get{return K+"\t"+Id+"\t"+Url+"\t"+Text+"\t"+Bits+"\t"+Sha;}}
        public static Source Parse(string row){
            var s=row.Split('\t');int k,bits;
            if(s.Length<4||!Int32.TryParse(s[0],out k)||k<0||k>2||!ValidId(s[1])||Banned(s[1])||!Allowed(s[2],true))return null;
            if(s[2].StartsWith(BingBase+"/",StringComparison.Ordinal)){
                if(!s[2].StartsWith(BingBase+"/th?id=OHR."+s[1]+"_",StringComparison.Ordinal))return null;
            }else if(!Regex.IsMatch(s[1],@"\A[a-z0-9]{6}\z")||s[2]!=FullImage(s[1]))return null;
            bool legacy=s.Length==4;
            if(!legacy&&(s.Length!=6||!Regex.IsMatch(s[5],@"\A[0-9A-F]{64}\z")||
                !Int32.TryParse(s[4],out bits)||bits<0||bits>=(1<<Topics.Length)))return null;
            return new Source{K=k,Id=s[1],Url=s[2],Text=s[3],Bits=legacy?Tags(SceneOnly(s[3])):Int32.Parse(s[4]),Sha=legacy?null:s[5]};
        }
    }
    internal sealed class HistoryEntry {
        public string Day,Id,Hash;
        public int K;
        public static HistoryEntry Parse(string row){
            var s=row.Split('\t');int k;DateTime date;
            if(s.Length<4||!DateTime.TryParseExact(s[0],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)||
                !Int32.TryParse(s[1],out k)||k<0||k>2||!ValidId(s[2])||!Regex.IsMatch(s[3],@"\A[01]{64}\z"))return null;
            return new HistoryEntry{Day=s[0],Id=s[2],K=k,Hash=s[3]};
        }
    }
    static void Load(){
        Ensure(DataRoot);Ensure("图库");Ensure("收藏");
        NetworkTime.Reset();Requests=0;
        Settings=Options.Read();
        Sources.Clear();History.Clear();usedIds.Clear();Unchanged.Clear();
        foreach(string s in ReadRows(SourceFile)){var src=Source.Parse(s);if(src!=null)Sources[src.Id]=src;}
        foreach(string s in ReadRows(HistoryFile)){
            Unchanged.Add(s);
            var h=HistoryEntry.Parse(s);if(h!=null){History.Add(h);usedIds.Add(h.Id);}
        }
    }
    static string Today {get{return DateTime.Now.AddHours(-6).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}}
    static string CurrentId(){
        string file=ReadDesktop();
        if(String.IsNullOrWhiteSpace(file)||file.Length>450||!Path.IsPathRooted(file))return null;
        string id=Path.GetFileNameWithoutExtension(file);
        if(!ValidId(id)||!Sources.ContainsKey(id)||Banned(id)||
            !Path.GetFullPath(file).Equals(Path.GetFullPath(ImageFile(id)),StringComparison.OrdinalIgnoreCase)||
            !Ordinary(ImageFile(id)))return null;
        return id;
    }
    static string CheckedHash(Source src,string digest){
        if(!String.IsNullOrEmpty(src.Sha)&&src.Sha!=digest)throw new InvalidDataException("图片发生变化");
        return digest;
    }
    static byte[] Verified(Source src,out string digest){
        var bytes=LocalBytes(ImageFile(src.Id));
        digest=CheckedHash(src,Digest(bytes));
        Header(bytes,true);
        return bytes;
    }
    static int Favorite(string id){
        if(id==null)return 5;
        string hash;var bytes=Verified(Sources[id],out hash);
        string dest=Path.Combine("收藏",id+".jpg");
        foreach(string file in Directory.EnumerateFiles("收藏").Where(IsJpegName)){
            if(!Ordinary(file)||new FileInfo(file).Length!=bytes.Length)continue;
            if(FileDigest(file)==hash)return 6;
        }
        if(File.Exists(dest))dest=Path.Combine("收藏",id+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".jpg");
        SaveImage(dest,bytes);
        return 0;
    }
    internal sealed class Pick {
        internal Source Src;
        internal Feature F;
        internal double Score;
    }
    static int NextStyle(Taste taste,bool explore){
        int prev=History.Count==0?-1:History.Last().K;
        int next=(prev+1)%3;
        return explore?next:taste.Category(History.Count,prev,next);
    }
    // Explicit requests following a favorite should use the matching reserve.
    // Scheduled changes still use the user's entire set of preferences.
    static bool FollowCurrent(Taste taste,string current,ref int category,ref int topic){
        if(current==null||!taste.Samples.Any(s=>s.K>=0&&s.Id==current))return false;
        topic=taste.FreshTopic(current,ref category,topic);
        return true;
    }
    static int ReserveStyle(Taste taste,List<Pick> pool,int next){
        if(pool.Count==0||taste.Groups.Sum()==0)return next;
        int[] ready=new int[3];
        foreach(var item in pool)ready[item.Src.K]++;
        return Enumerable.Range(0,3).OrderByDescending(i=>(taste.Groups[i]+.65)/(ready[i]+1.0))
            .ThenBy(i=>(i-next+3)%3).First();
    }
    static Pick Choose(List<Pick> pool,int topic,bool similar,bool follow){
        if(similar||follow){
            var match=pool.FirstOrDefault(p=>(p.F.Bits&(1<<topic))!=0);
            if(match!=null||similar)return match;
        }
        return pool.FirstOrDefault();
    }
    static double Rank(Feature f,Taste taste,int k,int goal,bool explore){
        bool match=goal>=0&&(f.Bits&(1<<goal))!=0;
        double weight=explore||taste.Count==0?0:.78;
        return Math.Max(-.24,Math.Min(.24,f.Clarity))+
            (f.K==k?(weight==0?.55:.12):0)+weight*taste.Match(f)+(match?(explore?.06:.15):0);
    }
    // Each request owns its result slot. Parallel workers only read the two
    // caches. The controller merges results in source order after they all join.
    sealed class ImageRead {
        internal readonly string Path;
        internal readonly Source Src;
        internal Feature Result;
        internal Exception Error;
        internal ImageRead(string path,Source source=null){Path=path;Src=source;}
        internal void Read(Dictionary<string,Feature> cache){
            try{
                CheckStopped();
                using(var file=OpenJpeg(Path)){
                    string hash=Digest(file);
                    if(Src!=null)CheckedHash(Src,hash);
                    Feature found;
                    if(!cache.TryGetValue(hash,out found)){
                        CheckStopped();
                        found=DescribeStream(file,Src!=null);
                        found.Digest=hash;
                    }
                    Result=found;
                }
            }catch(OperationCanceledException){throw;}
            catch(Exception e){Error=e;}
        }
    }
    // Yield only after both workers join. The caller can update the cache
    // between chunks and a long sequence of bad files retains at most 32 errors.
    static IEnumerable<ImageRead> ReadBatch(IEnumerable<ImageRead> jobs,Dictionary<string,Feature> cache){
        var batch=new List<ImageRead>(32);
        var options=new ParallelOptions{MaxDegreeOfParallelism=2,CancellationToken=Cancellation};
        using(var input=jobs.GetEnumerator()){
            while(true){
                CheckStopped();
                batch.Clear();
                while(batch.Count<32&&input.MoveNext())batch.Add(input.Current);
                if(batch.Count==0)yield break;
                if(batch.Count==1||Environment.ProcessorCount<2){
                    foreach(var job in batch)job.Read(cache);
                }else Parallel.For(0,batch.Count,options,i=>batch[i].Read(cache));
                foreach(var job in batch)yield return job;
            }
        }
    }
    // The command mutex serializes cache updates. Never retain image bytes.
    // Only local detail depends on screen size and the companion's position.
    static class Scenes {
        static int width,height;
        static double x,y;
        const int Limit=96;
        static readonly Queue<string> order=new Queue<string>();
        static readonly Dictionary<string,Feature> data=new Dictionary<string,Feature>(StringComparer.Ordinal);
        internal static Dictionary<string,Feature> Current(){
            if(width!=W||height!=H||x!=X||y!=Y){
                data.Clear();order.Clear();width=W;height=H;x=X;y=Y;
            }
            return data;
        }
        internal static void Remember(Feature f){
            var cache=Current();
            if(cache.ContainsKey(f.Digest))return;
            if(cache.Count>=Limit)cache.Remove(order.Dequeue());
            cache.Add(f.Digest,f);order.Enqueue(f.Digest);
        }
    }
    static bool Available(Source src,string current){
        return !String.Equals(src.Id,current,StringComparison.OrdinalIgnoreCase)&&!usedIds.Contains(src.Id)&&Ordinary(ImageFile(src.Id));
    }
    static List<Pick> Pool(Taste taste,int k,int goal,bool explore,string current){
        var jobs=Sources.Values.Where(src=>Available(src,current))
            .Select(src=>new ImageRead(ImageFile(src.Id),src));
        var picks=new List<Pick>();
        foreach(var job in ReadBatch(jobs,Scenes.Current())){
            CheckStopped();
            if(job.Error!=null){Note("忽略无法校验的图库文件 "+Issue(job.Error));continue;}
            var src=job.Src;
            Scenes.Remember(job.Result);
            var f=job.Result.ForSource(src.Id,src);
            if(Rejected(f)||taste.Digests.Contains(f.Digest))continue;
            double repeat=History.Count>0&&History.Last().K==src.K?.11:0;
            picks.Add(new Pick{Src=src,F=f,Score=Rank(f,taste,k,goal,explore)-repeat});
        }
        return picks.OrderByDescending(p=>p.Score).ToList();
    }
    internal sealed class Snapshot {
        internal Options Prefs;
        internal Taste Taste;
        internal Idea Idea;
        internal string Current,NextHint,Status;
#if PANEL
        internal string Caption,SourceName;
        internal System.Windows.Media.Imaging.BitmapSource Cover;
        internal bool Saved;
#endif
        internal int Stock;
    }
    static Snapshot View(Taste taste,Idea selected,string message){
        string id=CurrentId();
        var model=Settings.Learn?taste:new Taste();
        int k=NextStyle(model,false);
        int topic=model.Intent(k,History.Count,History.Count%5==4);
        FollowCurrent(model,id,ref k,ref topic);
        var info=new Snapshot{Prefs=Settings.Copy(),Taste=taste,Current=id,Status=message,
            Stock=Sources.Values.Count(src=>Available(src,id)),
            NextHint=Topics[topic].Name,Idea=selected};
        if(Settings.Steam&&Settings.Online&&info.Idea==null){
            info.Idea=Rotate(CachedIdeas(),taste,k,null);
        }
#if PANEL
        if(id!=null){
            Source s=Sources[id];
            info.Caption=Labels(s.Bits,2);if(info.Caption=="")info.Caption=Kinds[s.K];
            info.SourceName=s.Url.StartsWith(BingBase+"/",StringComparison.Ordinal)?"Bing":"Wallhaven";
            try{
                string hash;
                info.Cover=PreviewImage(s,out hash);
                info.Saved=taste.Digests.Contains(hash);
            }catch(OperationCanceledException){throw;}
            catch(Exception){info.Status="当前图片未通过校验，已停用预览。";info.Current=null;}
        }
#endif
        return info;
    }
    static int Fill(Taste model,int k,int topic,bool steamOnly,int count){
        if(!Settings.Online)return 0;
        if(steamOnly){
            int fetched=Supply(k,topic,false,count,true);
            return fetched>0?fetched:Supply(k,topic,false,count,false);
        }
        bool photo=k==1&&(topic==Common(1)||model.Count==0);
        int firstLimit=count>=3?count-1:count;
        int n=Supply(k,topic,photo,firstLimit,false);
        if(n==0&&k==1)n=Supply(k,topic,!photo,firstLimit,true);
        // Diversify the reserve, without delaying a successful manual request
        // by fetching an extra category after it already has good results.
        if(n==0||(count>=3&&Requests<13&&NetworkTime.ElapsedMilliseconds<55000)){
            int[] order=Enumerable.Range(0,3).Where(i=>i!=k)
                .OrderByDescending(i=>model.Groups[i]).ThenBy(i=>(i-k+3)%3).ToArray();
            foreach(int other in order){
                CheckStopped();
                int alt=model.Intent(other,History.Count+1,false);
                if(alt==topic)alt=Common(other);
                int added=Supply(other,alt,other==1&&alt==Common(1),1,true);
                if(added==0&&other==1&&alt!=Common(1)&&Requests<=15)added=Supply(1,Common(1),true,1,true);
                n+=added;
                if(added>0||Requests>=15||NetworkTime.ElapsedMilliseconds>=75000)break;
            }
        }
        return n;
    }
    static int SetImage(Pick chosen,string date,bool manual,string before){
        if(chosen==null)return manual?3:0;
        if(!manual&&(Quiet()||Today!=date))return 0;
        if(CurrentId()!=before)return 2;
        string file=Path.GetFullPath(ImageFile(chosen.Src.Id));
        using(var held=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            // A candidate was decoded from these exact bytes. Recheck the locked file before SPI.
            if(!Ordinary(file)||held.Length<128||held.Length>MaxFile||
               CheckedHash(chosen.Src,Digest(held))!=chosen.F.Digest)throw new InvalidDataException();
            if(CurrentId()!=before)return 2;
            CheckStopped();
            Apply(file);
        }
        string row=date+"\t"+chosen.Src.K+"\t"+chosen.Src.Id+"\t"+chosen.F.Hash;
        try{SaveRows(HistoryFile,Unchanged.Concat(new[]{row}));}
        catch(Exception){Note("壁纸已换，历史记录未能写入");return 9;}
        History.Add(HistoryEntry.Parse(row));usedIds.Add(chosen.Src.Id);
        Note("已应用 "+Kinds[chosen.Src.K]+" "+chosen.Src.Id);
        // Only prune files from the managed gallery. Favorites are independent.
        foreach(var h in History.Take(Math.Max(0,History.Count-14))){
            if(!Sources.ContainsKey(h.Id)||h.Id==chosen.Src.Id||h.Id==before||!Ordinary(ImageFile(h.Id)))continue;
            try{
                var src=Sources[h.Id];
                if(!String.IsNullOrEmpty(src.Sha)&&src.Sha==FileDigest(ImageFile(h.Id)))File.Delete(ImageFile(h.Id));
            }catch(Exception){Note("旧图库清理跳过");}
        }
        return 0;
    }
    static string Message(string mode,int n){
        if(n==1)return "没有完成操作，请检查图库与目录权限。";
        if(n==2)return "壁纸正在更新，稍后再试。";
        if(n==3)return Settings.Online?"没有合适的新图，已保留当前壁纸。":"本地图已用完。开启联网找图后可补充。";
        if(n==5)return "当前壁纸不在鲸鱼娘图库中。";
        if(n==6)return "这张已经收藏过了，偏好不会重复计分。";
        if(n==7)return "图片安全检查未通过或不可用，已停止下载。";
        if(n==8)return "暂时读不到符合条件的 Steam 主题。";
        if(n==10)return "已取消，当前壁纸未更改。";
        if(n==11)return "系统壁纸已变化。已刷新预览，请确认后再收藏。";
        if(n==9)return "壁纸已更换，但未能写入历史记录。";
        if(mode=="favorite")return Settings.Learn?"已收藏，下一次选图会参考这张图。":"已收藏。按收藏推荐目前关闭。";
        if(mode=="next"||mode=="similar")return "已换好壁纸。";
        if(mode=="settings")return "设置已保存，手动换图和每日轮换同步生效。";
        if(mode=="discover")return "灵感来自 Steam 官方列表。只读主题，不下载作品。";
        if(mode=="stock")return "已补充图库，没有更改桌面。";
        if(mode=="prepare")return "已收藏，并备好同类候选。桌面未更换。";
        return "";
    }
    static int Execute(string mode,Options settings,Idea idea,bool wantView,out Snapshot result,CancellationToken stop=default(CancellationToken),string expected=null){
        result=null;
        using(var mutex=new Mutex(false,MutexName)){
            bool owned=false;
            try{
                try{owned=mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                if(!owned)return mode=="daily"?0:2;
                Cancellation=stop;CheckStopped();Load();
                string date=Today;
                if(mode=="daily"&&History.Any(h=>h.Day==date))return 0;
                bool auto=mode=="daily"||mode=="first";
                if(Quiet()&&auto)return 0;
                string originalDesktop=ReadDesktop();
                if(mode=="settings"&&settings!=null){settings.Write();Settings=settings.Copy();}
                string current=CurrentId();
                int n=0;
                if(mode=="favorite")n=expected!=null&&!String.Equals(current,expected,StringComparison.OrdinalIgnoreCase)?11:Favorite(current);
                if(n==0&&(mode=="favorite"||mode=="settings"))Cancellation=CancellationToken.None;
                var taste=ReadTaste();
                var model=Settings.Learn?taste:new Taste();
                int k=NextStyle(model,false);
                int topic=model.Intent(k,History.Count,History.Count%5==4);
                bool explore=History.Count%5==4;
                if(mode=="prepare"){
                    // Separate transaction: failure, cancellation or a different
                    // desktop must never roll back a completed favorite.
                    if(!Settings.Learn||!Settings.Online||String.IsNullOrEmpty(expected)||!model.Changed||
                        !String.Equals(current,expected,StringComparison.OrdinalIgnoreCase))return 3;
                    topic=model.FreshTopic(expected,ref k,topic);
                    Note("收藏后备选 "+Topics[topic].Name);
                    int found=Fill(model,k,topic,true,1);
                    CheckStopped();
                    if(found>0)model.Remember();else n=3;
                }else if(mode=="discover"){
                    idea=Inspiration(model,3,idea);
                    if(idea==null)n=8;
                }else if(mode=="stock"||mode=="bing"||mode=="first"||mode=="daily"||mode=="next"||mode=="similar"){
                    bool manual=mode=="next"||mode=="similar";
                    bool similar=mode=="similar";
                    bool follow=mode=="next"&&FollowCurrent(model,current,ref k,ref topic);
                    if(follow)explore=false;
                    var pool=Pool(model,k,topic,explore,current);
                    if(mode=="stock"){
                        k=ReserveStyle(model,pool,k);
                        topic=model.Intent(k,History.Count,explore);
                    }
                    bool need=mode=="stock"||mode=="bing"||similar||pool.Count==0||model.Changed||(!manual&&pool.Count<3);
                    if(similar&&idea!=null&&pool.Any(p=>(p.F.Bits&(1<<idea.TopicIndex))!=0)){
                        topic=idea.TopicIndex;need=false;
                        pool=Pool(model,k,topic,false,current);
                    }
                    if(similar&&(idea==null||!Settings.Steam||!Settings.Online||ParseIdea(idea.Row)==null))return 8;
                    if(mode!="first"&&need&&Settings.Online){
                        if(!similar&&!follow&&mode!="bing"&&Settings.Steam)idea=Inspiration(model,k,null);
                        if(similar){
                            topic=idea.TopicIndex;
                            k=idea.Genre<3?idea.Genre:ThemeOrder(1).Contains(topic)?1:ThemeOrder(0).Contains(topic)?0:2;
                        }
                        else if(idea!=null&&(explore||model.Count==0||
                            (model.Support(k,idea.TopicIndex)>0&&model.Support(k,idea.TopicIndex)>=model.Support(k,topic)&&idea.TopicIndex!=Common(k))))topic=idea.TopicIndex;
                        int loaded=mode=="bing"?Supply(1,Common(1),true,1,true):Fill(model,k,topic,similar,manual?2:3);
                        CheckStopped();
                        if(loaded>0&&mode!="bing"&&!similar)model.Remember();
                        if(mode=="stock"||mode=="bing")n=loaded>0?0:3;
                        pool=Pool(model,k,topic,explore,current);
                    }
                    if(mode=="stock"||mode=="bing"){if(!Settings.Online)n=3;}
                    else{
                        var chosen=mode=="first"?pool.FirstOrDefault(p=>p.Src.Id=="9oelkw"):
                            Choose(pool,topic,similar,follow);
                        n=String.Equals(originalDesktop,ReadDesktop(),StringComparison.OrdinalIgnoreCase)?SetImage(chosen,date,manual,current):2;
                    }
                }
                // Once a file or the desktop has changed, render the committed
                // result. A late cancellation must not report "unchanged".
                if(wantView){
                    if(n==9||n==0&&(mode=="favorite"||mode=="next"||mode=="similar"||mode=="settings"))
                        Cancellation=CancellationToken.None;
                    result=View(taste,idea,Message(mode,n));
                }
                else if(mode=="check"||mode=="profile")Note("可用收藏 "+taste.Count+" 方向 "+taste.Summary+" 色调 "+taste.Visual);
                return n;
            }catch(OperationCanceledException){return 10;}
            catch(ProtectionException){Note("安全检查阻止了下载");return 7;}
            catch(Exception e){Note("操作未完成 "+Issue(e));return 1;}
            finally{if(owned){Cancellation=CancellationToken.None;mutex.ReleaseMutex();}}
        }
    }
    [STAThread] static int Main(string[] args){
        string dataDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WhalePet","Wallpaper");
        Directory.CreateDirectory(dataDir);
        Directory.SetCurrentDirectory(dataDir);
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        try{
            ScreenSize();
            string mode=args.FirstOrDefault()??"open";
#if TESTS
            if(mode=="verify"||mode=="live"||mode=="preview"||mode=="trial")return Verify(mode);
#endif
            if(mode=="open")return OpenPanel();
            if(!new[]{"daily","next","favorite","first","check","profile","stock","bing","discover"}.Contains(mode))return 4;
            Snapshot ignored;
            return Execute(mode,null,null,false,out ignored);
        }catch(Exception e){Note("启动失败 "+Issue(e));return 1;}
    }
}
