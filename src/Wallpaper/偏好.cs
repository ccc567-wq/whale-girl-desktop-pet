using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Globalization;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal static partial class Daily {
    // All network search terms come from this finite vocabulary. File names, arbitrary
    // captions and Workshop descriptions never become queries, commands or links.
    internal sealed class Topic {
        internal readonly string Key,Name,Term,Pattern;
        internal Topic(string key,string name,string term,string pattern){
            Key=key;Name=name;Term=term;Pattern=pattern;
        }
        internal bool Matches(string s){return Regex.IsMatch(s,Pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(120));}
    }
    static readonly Topic[] Topics={
        new Topic("lake","山湖","mountain lake", @"\blakes?(?:ide)?\b|\blakeside\b|湖|倒影"),
        new Topic("snow","雪峰","snowy mountains", @"snow|snowy|glacier|winter|雪|冰川|冰山"),
        new Topic("aurora","极光","aurora borealis", @"aurora|northern lights|极光"),
        new Topic("light","晨昏","sunset landscape", @"sunset|sunrise|twilight|dawn|dusk|golden hour|黄昏|朝霞|晚霞|日落|日出|晨曦"),
        new Topic("valley","群山","mountains landscape", @"mountain|valley|\balps\b|canyon|\bpeaks?\b|群峰|山|峡谷"),
        new Topic("water","海岸","ocean landscape", @"ocean|\bsea\b|seaside|beach|coast|island|海|湾|岛"),
        new Topic("stars","星空","starry night landscape", @"starry|\bstars?\b|galaxy|meteor|milky way|星空|流星|银河"),
        new Topic("forest","森林","forest landscape", @"forest|woods|jungle|森林|树林"),
        new Topic("whale","鲸与海","whale fantasy", @"whales?|鲸"),
        new Topic("moon","月夜","moon landscape", @"moon|月光|明月|月夜"),
        new Topic("sky","云海","clouds landscape", @"\bclouds?(?:y|scape)?\b|floating|sky islands|云|浮岛"),
        new Topic("rain","雨雾","misty landscape", @"\b(?:mist(?:y)?|fog(?:gy)?|rain(?:y|fall|ing)?)\b|雨|雾"),
        new Topic("planet","星球","planet landscape", @"planet|space station|outer space|spaceship|太空|星球|飞船"),
        new Topic("city","城市","futuristic city", @"\bcit(?:y|ies)(?:scape)?\b|skyline|metropolis|\burban\b|城市|都市"),
        new Topic("neon","霓虹","cyberpunk city", @"cyberpunk|neon|赛博|霓虹"),
        new Topic("scifi","科幻远景","sci-fi landscape", @"sci[- ]?fi|futuristic|未来|科幻"),
        new Topic("magic","幻想风景","fantasy landscape", @"fantasy|dreamland|surreal|奇幻|幻想"),
        new Topic("nature","自然风光","nature landscape", @"nature|national park|公园|自然")
    };
    static string SceneOnly(string caption){
        // A photographer handle such as "sara_winter" is not a snow label.
        string s=(caption??"").Split('©','®')[0];
        int by=s.IndexOf(" (",StringComparison.Ordinal);
        if(by>0)s=s.Substring(0,by);
        return s;
    }
    static int Tags(string text){
        string s=(text??"");
        if(s.Length>1600)s=s.Substring(0,1600);
        int bits=0;
        for(int i=0;i<Topics.Length;i++)if(Topics[i].Matches(s))bits|=1<<i;
        return bits;
    }
    static int CountBits(int n){int k=0;while(n>0){n&=n-1;k++;}return k;}
    static int ByKey(string key){return Array.FindIndex(Topics,t=>t.Key==key);}
    static string Labels(int bits,int max){
        return String.Join(" · ",Topics.Where((t,i)=>(bits&(1<<i))!=0).Take(max).Select(t=>t.Name));
    }
    static int Common(int k){return ByKey(k==0?"scifi":k==1?"nature":"magic");}
    static int[] ThemeOrder(int k){
        string[] words=k==0?new[]{"scifi","city","planet","neon","stars","sky"}:
            k==1?new[]{"lake","snow","aurora","valley","water","stars","forest","rain","light","nature"}:
            new[]{"magic","whale","sky","moon","valley","water","forest","stars","lake","light"};
        return words.Select(ByKey).ToArray();
    }
    internal sealed class Feature {
        public string Hash,Id,Digest;
        public int K=-1,Bits;
        public double L,S,Detail,LocalDetail;
        public readonly double[] Hue=new double[14],Space=new double[12];
        public readonly int[] Swatch=new int[5];
        internal Feature ForSource(string id,Source source){
            // Arrays are read-only once extraction is complete. Do not let a
            // different source with identical bytes mutate an earlier Pick.
            var result=(Feature)MemberwiseClone();
            result.Id=id;
            result.K=source==null?-1:source.K;
            result.Bits=source==null?0:source.Bits;
            return result;
        }
        public static Feature Of(Bitmap b,double tx,double ty,double tw,double th) {
            var f=new Feature();var hash=new StringBuilder();
            // Lock once instead of making 5,760 native calls. Preserve GDI+ RGB
            // conversion and the exact scan order of the original features.
            var pixels=new byte[96*60*3];
            var data=b.LockBits(new Rectangle(0,0,96,60),System.Drawing.Imaging.ImageLockMode.ReadOnly,
                                System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try{
                for(int y=0;y<60;y++)System.Runtime.InteropServices.Marshal.Copy(
                    IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*288,288);
            }finally{b.UnlockBits(data);}
            var values=new double[96];
            double left=0;
            var bins=new Dictionary<int,long[]>();int center=0;
            for(int j=0;j<60;j++)for(int i=0;i<96;i++){
                int offset=3*(j*96+i);
                Color c=Color.FromArgb(pixels[offset+2],pixels[offset+1],pixels[offset]);
                double l=c.GetBrightness(),s=c.GetSaturation();
                int hue=s<.14||l<.055||l>.945?(l<.5?12:13):((int)((c.GetHue()+15)/30)%12);
                f.Hue[hue]++;
                f.Space[(j/20)*4+i/24]+=l/480;
                f.L+=l;f.S+=s;
                int bin=hue*5+Math.Min(4,(int)(l*5));
                long[] rgb;
                if(!bins.TryGetValue(bin,out rgb))bins[bin]=rgb=new long[4];
                rgb[0]++;rgb[1]+=c.R;rgb[2]+=c.G;rgb[3]+=c.B;
                double d=(i==0?0:Math.Abs(l-left))+(j==0?0:Math.Abs(l-values[i]));
                left=values[i]=l;
                if(j<56&&j%7==3&&i%12==11)hash.Append(values[i-5]>l?'1':'0');
                f.Detail+=d;
                if(Math.Abs(i-tx)<.145*tw&&Math.Abs(j-ty)<.20*th){center++;f.LocalDetail+=d;}
            }
            f.Hash=hash.ToString(); f.L/=5760; f.S/=5760; f.Detail/=5760; f.LocalDetail/=Math.Max(1,center);
            for(int i=0;i<f.Hue.Length;i++)f.Hue[i]/=5760;
            int index=0;
            foreach(var p in bins.Values.OrderByDescending(a=>a[0]).Take(5))
                f.Swatch[index++]=Color.FromArgb((int)(p[1]/p[0]),(int)(p[2]/p[0]),(int)(p[3]/p[0])).ToArgb();
            return f;
        }
        public static double Similarity(Feature a,Feature b){
            double hue=0,space=0;
            for(int i=0;i<a.Hue.Length;i++)hue+=Math.Sqrt(a.Hue[i]*b.Hue[i]);
            for(int i=0;i<a.Space.Length;i++)space+=Math.Abs(a.Space[i]-b.Space[i])/12;
            return .36*hue+.16*Math.Exp(-4*Math.Abs(a.L-b.L))+.13*Math.Exp(-3*Math.Abs(a.S-b.S))+
                   .15*Math.Exp(-14*Math.Abs(a.Detail-b.Detail))+.20*Math.Exp(-4*space);
        }
        public string Style {
            get{
                string[] names={"绯红","琥珀","明黄","黄绿","草绿","青绿","青蓝","湖蓝","靛蓝","蓝紫","紫红","玫红","灰黑","银白"};
                int index=Enumerable.Range(0,Hue.Length).OrderByDescending(i=>Hue[i]).First();
                if(index>=12&&Hue[12]+Hue[13]<.56)index=Enumerable.Range(0,12).OrderByDescending(i=>Hue[i]).First();
                return names[index]+" · "+(L<.34?"低光":L>.61?"明亮":"柔光")+" · "+(S<.25?"低饱和":S<.55?"自然色":"高饱和");
            }
        }
        public double Clarity {get{return Detail+.24*S-.22*Math.Abs(L-.43)-1.6*LocalDetail;}}
        // Only numeric aggregates are retained. The cache key is the hash of the
        // current file bytes, never its name. Removing a favorite removes its vote.
        public string Serialize(){
            return Digest+"\t"+Hash+"\t"+String.Join(",",new[]{L,S,Detail}.Concat(Hue).Concat(Space)
                .Select(n=>n.ToString("R",CultureInfo.InvariantCulture)))+"\t"+String.Join(",",Swatch);
        }
        public static Feature Parse(string row){
            string[] a=row.Split('\t');
            if(a.Length!=4||!Regex.IsMatch(a[0],@"\A[0-9A-F]{64}\z")||!Regex.IsMatch(a[1],@"\A[01]{64}\z"))return null;
            double[] ns=a[2].Split(',').Select(v=>Double.Parse(v,CultureInfo.InvariantCulture)).ToArray();
            if(ns.Length!=29||ns.Any(v=>!(v>=0&&v<=2)))return null;
            var f=new Feature{Digest=a[0],Hash=a[1],L=ns[0],S=ns[1],Detail=ns[2]};
            Array.Copy(ns,3,f.Hue,0,14);Array.Copy(ns,17,f.Space,0,12);
            if(Math.Abs(f.Hue.Sum()-1)>.0001)return null;
            int[] sw=a[3].Split(',').Select(v=>Int32.Parse(v,CultureInfo.InvariantCulture)).ToArray();
            if(sw.Length!=5)return null;
            Array.Copy(sw,f.Swatch,5);return f;
        }
    }
    internal sealed class Taste {
        internal readonly List<Feature> Samples=new List<Feature>();
        internal readonly int[] Votes=new int[Topics.Length],Groups=new int[3];
        // A real lake is evidence for nature, not for a lake in a fantasy setting.
        readonly int[,] byCategory=new int[3,Topics.Length];
        internal int Support(int category,int topic){return byCategory[category,topic];}
        internal int Unreadable,Duplicates;
        internal readonly HashSet<string> Digests=new HashSet<string>(StringComparer.Ordinal);
        internal string Signature {
            get{return Digest(Encoding.UTF8.GetBytes(String.Join("|",Samples.Select(f=>f.Digest).OrderBy(s=>s,StringComparer.Ordinal))));}
        }
        internal bool Changed {
            get{return Count>0&&CachedRows("上次检索.txt").FirstOrDefault()!=Signature;}
        }
        internal void Remember(){
            try{if(Count>0)SaveRows(Data("上次检索.txt"),new[]{Signature});}
            catch(Exception){Note("检索记录未写入，下次重新比较");}
        }
        internal int Count {get{return Samples.Count;}}
        internal void Add(Feature f){
            if(!Digests.Add(f.Digest)||Samples.Any(s=>Distance(s.Hash,f.Hash)<=2&&Feature.Similarity(s,f)>.965)){Duplicates++;return;}
            Samples.Add(f);
            if(f.K>=0&&f.K<3)Groups[f.K]++;
            for(int i=0;i<Votes.Length;i++)if((f.Bits&(1<<i))!=0){
                Votes[i]++;
                if(f.K>=0&&f.K<3)byCategory[f.K,i]++;
            }
        }
        internal double Match(Feature f){
            if(Count==0)return 0;
            // Blend the closest visual style and the distribution across favorites.
            // This retains e.g. night cities AND light mountain lakes instead of
            // converging on their average color. A small sample only nudges ranking.
            double best=0,total=0;
            foreach(var s in Samples){
                double topic=CountBits(f.Bits&s.Bits)/Math.Max(1.0,Math.Sqrt(CountBits(f.Bits)*CountBits(s.Bits)));
                double value=.58*Feature.Similarity(s,f)+.23*topic+((f.K>=0&&s.K==f.K)?.19:0);
                best=Math.Max(best,value);total+=value;
            }
            return (.52*best+.48*total/Count)*Math.Min(1,.50+Count*.095);
        }
        internal int Category(int turn,int prev,int proposed){
            if(Count==0||Groups.Sum()==0)return proposed;
            // Weighted round robin, independent of wall clock. One in five turns
            // explores, giving preference to an underrepresented category.
            if(turn%5==4)return Enumerable.Range(0,3).OrderBy(i=>Groups[i]).ThenBy(i=>(i-proposed+3)%3).First();
            int[] recent=new int[3];
            foreach(int k in History.Select(h=>h.K).Reverse().Take(6))recent[k]++;
            return Enumerable.Range(0,3).OrderByDescending(i=>
                (Groups[i]+.65)/(Groups.Sum()+1.95)*(recent.Sum()+1)-recent[i]-(i==prev?.28:0))
                .ThenBy(i=>(i-proposed+3)%3).First();
        }
        internal int Intent(int k,int offset,bool explore){
            var ordered=ThemeOrder(k);
            if(explore||Count==0)return ordered[offset%ordered.Length];
            var supported=ordered.Where(i=>Support(k,i)>0).OrderByDescending(i=>Support(k,i)).ToArray();
            if(supported.Length==0){
                // Unknown local imports still guide searches via their lighting.
                if(Samples.Average(s=>s.L)<.32)return ByKey("stars");
                if(ordered.Contains(ByKey("light"))&&Samples.Average(s=>s.Hue[0]+s.Hue[1])>.4)return ByKey("light");
                return Common(k);
            }
            var specific=supported.Where(i=>i!=Common(k)).ToArray();
            if(specific.Length>0)supported=specific;
            var weighted=supported.SelectMany(i=>Enumerable.Repeat(i,Math.Min(5,Support(k,i)))).ToList();
            return weighted[offset%weighted.Count];
        }
        // Immediately after saving, give that specific subject a chance. Future
        // daily updates still cover all subjects and reserve exploration turns.
        internal int FreshTopic(string id,ref int k,int fallback){
            var fresh=Samples.FirstOrDefault(s=>s.Id==id&&s.K>=0);
            if(fresh==null)return fallback;
            k=fresh.K;
            int common=Common(fresh.K);
            return ThemeOrder(k).Where(i=>(fresh.Bits&(1<<i))!=0)
                .OrderBy(i=>i==common?1:0).ThenByDescending(i=>Support(fresh.K,i)).DefaultIfEmpty(common).First();
        }
        internal string Summary {
            get{
                var top=Enumerable.Range(0,Votes.Length).Where(i=>Votes[i]>0)
                    .OrderByDescending(i=>Votes[i]).ThenBy(i=>i==ByKey("nature")?1:0).Take(4).Select(i=>Topics[i].Name);
                return !top.Any()?(Count==0?"收藏后开始学习":"按色彩和构图选图"):String.Join(" · ",top);
            }
        }
        internal int[] Colors {
            get{
                return Samples.SelectMany(f=>f.Swatch.Take(2)).Where(i=>i!=0).Distinct().Take(6).ToArray();
            }
        }
        internal string Visual {
            get{
                if(Count==0)return "还没有可用的收藏";
                var avg=new Feature{L=Samples.Average(s=>s.L),S=Samples.Average(s=>s.S)};
                for(int j=0;j<avg.Hue.Length;j++)avg.Hue[j]=Samples.Average(s=>s.Hue[j]);
                return avg.Style;
            }
        }
    }

    static Taste ReadTaste(){
        var pref=new Taste();
        if(!SafeDir("收藏"))return pref;
        var cache=new Dictionary<string,Feature>();
        foreach(string line in CachedRows("特征-v1.tsv"))try{
            var f=Feature.Parse(line);
            if(f!=null)cache[f.Digest]=f;
        }catch(FormatException){}catch(OverflowException){}
        var jobs=Directory.EnumerateFiles("收藏").Where(IsJpegName)
            .OrderByDescending(f=>Sources.ContainsKey(Path.GetFileNameWithoutExtension(f))).ThenByDescending(File.GetLastWriteTimeUtc)
            .Select(path=>new ImageRead(path));
        foreach(var job in ReadBatch(jobs,cache)){
            CheckStopped();
            if(job.Error!=null){pref.Unreadable++;continue;}
            string file=job.Path,digest=job.Result.Digest;
            if(pref.Digests.Contains(digest)){pref.Duplicates++;continue;}
            cache[digest]=job.Result;
            try{
                string id=Path.GetFileNameWithoutExtension(file);
                if(!ValidId(id))id=Regex.Replace(id,@"-\d{8}-\d{9}$","");
                Source src;
                if(!Sources.TryGetValue(id,out src)||(src.Sha!=null&&src.Sha!=digest))src=Sources.Values.FirstOrDefault(t=>t.Sha==digest);
                if(src!=null&&src.Sha==null&&Ordinary(ImageFile(src.Id))&&FileDigest(ImageFile(src.Id))!=digest)src=null;
                pref.Add(job.Result.ForSource(id,src));
            }catch(OperationCanceledException){throw;}
            catch(Exception){pref.Unreadable++;}
        }
        try{
            SaveRows(Data("特征-v1.tsv"),pref.Samples.Select(f=>f.Serialize()));
            SaveRows(Data("收藏偏好.txt"),new[]{
                "有效收藏 "+pref.Count+" 张，重复 "+pref.Duplicates+" 张，未读入 "+pref.Unreadable+" 张。",
                "主题线索　"+pref.Summary,"整体色调　"+pref.Visual,
                "主题计数　"+String.Join("　",Topics.Select((t,i)=>new {t.Name,N=pref.Votes[i]}).Where(t=>t.N>0)
                    .OrderByDescending(t=>t.N).Select(t=>t.Name+" "+t.N)),
                String.Join("　",Kinds.Select((name,i)=>name+" "+pref.Groups[i])),
                "主题来自本地来源记录和标签，颜色、光线、纹理、构图来自像素。删除收藏后，下次刷新即重新计算。",
                "联网只使用预设风景词和类型，不发送图片、路径、收藏清单或账户信息。"
            });
        }catch(Exception){Note("偏好缓存未写入，使用本次结果");}
        return pref;
    }
}
