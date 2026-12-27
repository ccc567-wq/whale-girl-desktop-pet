using System;
using System.Linq;
using System.IO;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

internal static partial class Daily {
    static readonly string[] Genres={"Sci-Fi","Nature","Fantasy","Landscape"};
    const string SteamBase="https://steamcommunity.com/workshop/browse/?appid=431960&requiredtags%5B%5D=Scene&requiredtags%5B%5D=Approved&requiredtags%5B%5D=Everyone&requiredtags%5B%5D=";
    const string BingBase="https://www.bing.com";
    const string WallBase="https://wallhaven.cc/api/v1/";
    static readonly Random Rng=new Random();
    static readonly Stopwatch NetworkTime=new Stopwatch();
    static int Requests;
    static string SteamList(int genre){
        return SteamBase+Genres[genre]+"&browsesort=toprated&l=english";
    }
    static string SteamPage(string id){
        if(id==null||!Regex.IsMatch(id,@"\A[1-9][0-9]{6,11}\z"))throw new ArgumentException();
        return "https://steamcommunity.com/sharedfiles/filedetails/?id="+id;
    }
    static string FullImage(string id){
        if(id==null||!Regex.IsMatch(id,@"\A[a-z0-9]{6}\z"))throw new ArgumentException();
        return "https://w.wallhaven.cc/full/"+id.Substring(0,2)+"/wallhaven-"+id+".jpg";
    }
    static bool Allowed(string address,bool jpeg){
        Uri u;
        if(String.IsNullOrEmpty(address)||address.Length>480||address.Contains("\\")||
           !Uri.TryCreate(address,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||
           u.UserInfo!=""||u.Fragment!=""||address!=u.AbsoluteUri)return false;
        if(jpeg)return Regex.IsMatch(address,@"\Ahttps://w\.wallhaven\.cc/full/([a-z0-9]{2})/wallhaven-\1[a-z0-9]{4}\.jpg\z")||
           Regex.IsMatch(address,@"\Ahttps://www\.bing\.com/th\?id=OHR\.[A-Za-z0-9_-]{1,128}_UHD\.jpg\z");
        return Enumerable.Range(0,4).Any(i=>address==SteamList(i))||
          address==BingBase+"/HPImageArchive.aspx?format=js&idx=0&n=8&mkt=zh-CN"||
          Regex.IsMatch(address,@"\Ahttps://wallhaven\.cc/api/v1/w/[a-z0-9]{6}\z")||
          Regex.IsMatch(address,@"\Ahttps://wallhaven\.cc/api/v1/search\?q=(?:[A-Za-z0-9-]|%20){1,90}&categories=110&purity=100&atleast=2560x1440&sorting=(?:toplist|random|relevance)\z");
    }
    static bool Mime(string mime,bool jpeg,bool steam){
        string type=(mime??"").Split(';')[0].Trim().ToLowerInvariant();
        return jpeg?type=="image/jpeg":steam?type=="text/html":type=="application/json"||type=="text/json"||type=="text/javascript";
    }
#if !ISOLATED
    static byte[] Request(string address,bool jpeg){
        CheckStopped();
        if(!Allowed(address,jpeg)||!Settings.Online)throw new InvalidOperationException("来源未授权");
        bool steam=address.StartsWith(SteamBase,StringComparison.Ordinal);
        if(steam&&!Settings.Steam)throw new InvalidOperationException();
        if(!NetworkTime.IsRunning)NetworkTime.Start();
        int left=100000-(int)NetworkTime.ElapsedMilliseconds;
        if(++Requests>17||left<1000)throw new TimeoutException();
        int cap=jpeg?MaxFile:steam?4*1024*1024:1024*1024;
        var request=(HttpWebRequest)WebRequest.Create(address);
        request.Method="GET";request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
        request.CookieContainer=null;request.Referer=null;request.MaximumResponseHeadersLength=64;
        request.UserAgent="WhaleDaily/3.0";request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        request.Timeout=Math.Min(left,jpeg?24000:steam?12000:13500);request.ReadWriteTimeout=9500;
        using(Cancellation.Register(request.Abort))
        using(var response=(HttpWebResponse)request.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK||response.ResponseUri.AbsoluteUri!=address||
               response.ContentLength>cap||!Mime(response.ContentType,jpeg,steam))
                throw new InvalidDataException("HTTP 状态、地址、类型或长度不符");
            using(var input=response.GetResponseStream())using(var ms=new MemoryStream()){
                byte[] buffer=new byte[65536];int count;
                while((count=input.Read(buffer,0,buffer.Length))>0){
                    if(ms.Length+count>cap||NetworkTime.ElapsedMilliseconds>100000)throw new InvalidDataException("超过限制");
                    ms.Write(buffer,0,count);
                }
                if(ms.Length<10)throw new InvalidDataException("空响应");
                return ms.ToArray();
            }
        }
    }
#endif
    static T Json<T>(byte[] data){
        using(var ms=new MemoryStream(data,false)){
            var format=new DataContractJsonSerializer(typeof(T),new DataContractJsonSerializerSettings{MaxItemsInObjectGraph=80000});
            return (T)format.ReadObject(ms);
        }
    }
    // Data-only deserialization into explicit contracts. No browser, script engine,
    // file/preview URL, workshop client, cookie, API key or download of a project.
    [DataContract] sealed class Context { [DataMember] public string queryData {get;set;} }
    [DataContract] sealed class Page { [DataMember] public Context renderContext {get;set;} }
    [DataContract] sealed class ItemTag { [DataMember] public string tag {get;set;} }
    [DataContract] sealed class WorkshopItem {
        [DataMember] public string publishedfileid {get;set;} [DataMember] public string title {get;set;} [DataMember] public string short_description {get;set;}
        [DataMember] public int consumer_appid {get;set;}
        [DataMember] public int? file_type {get;set;}
        [DataMember] public bool? banned {get;set;}
        [DataMember] public int[] content_descriptorids {get;set;}
        [DataMember] public ItemTag[] tags {get;set;}
    }
    internal sealed class Idea {
        public string Code,Title;
        public int Genre,TopicIndex;
        public long Time;
        public string Name{get{return Topics[TopicIndex].Name;}}
        public string Url{get{return SteamPage(Code);}}
        public string Row{get{return Time+"\t"+Genre+"\t"+Code+"\t"+Topics[TopicIndex].Key+"\t"+ShortTitle(Title);}}
    }
    // Workshop titles are display-only. No mark-up, arbitrary links, control
    // characters, authors or project descriptions reach the UI or search query.
    static string ShortTitle(string value){
        if(String.IsNullOrWhiteSpace(value)||value.Length>180||
           Regex.IsMatch(value,@"(?i)(https?|www\.|discord|\.com\b|[\\/@<>]|\p{C}|加群|下载|扫码|脚本|成人|nsfw)"))return "";
        string t=Regex.Replace(value,@"[^\p{L}\p{Nd} \-·，、：()\[\]（）]"," ");
        t=Regex.Replace(t,@"\s+"," ").Trim();
        return t.Length<2?"":t.Substring(0,Math.Min(54,t.Length)).Trim();
    }
    static Idea ParseIdea(string line){
        string[] p=line.Split('\t'); long stamp;int genre;
        if((p.Length!=4&&p.Length!=5)||!Int64.TryParse(p[0],out stamp)||stamp<DateTime.UtcNow.AddDays(-7).Ticks||
           stamp>DateTime.UtcNow.AddMinutes(5).Ticks||!Int32.TryParse(p[1],out genre)||genre<0||genre>3||
           !Regex.IsMatch(p[2],@"\A[1-9][0-9]{6,11}\z")||ByKey(p[3])<0)return null;
        return new Idea{Code=p[2],Title=p.Length==5?ShortTitle(p[4]):"",Genre=genre,TopicIndex=ByKey(p[3]),Time=stamp};
    }
    static List<Idea> CachedIdeas(){
        return CachedRows("小红车灵感.tsv").Take(160).Select(ParseIdea).Where(i=>i!=null).ToList();
    }
    // Only parse the results array. Other query states can contain dictionaries,
    // numeric scalars or unrelated, untrusted application state.
    static string ResultsArray(string json){
        if(json==null||json.Length>4*1024*1024)throw new InvalidDataException();
        int start=json.IndexOf("\"results\":[{\"publishedfileid\":",StringComparison.Ordinal);
        if(start<0)throw new InvalidDataException("创意工坊数据格式有变化");
        start+=10;
        int depth=0;bool quoted=false;
        for(int p=start;p<json.Length;p++){
            char c=json[p];
            if(c=='\\'&&quoted){p++;continue;}
            if(c=='"'){quoted=!quoted;continue;}
            if(quoted)continue;
            if(c=='['&&++depth>32)break;
            if(c==']'&&--depth==0)return json.Substring(start,p-start+1);
        }
        throw new InvalidDataException("不完整的列表");
    }
    static List<Idea> ParseWorkshop(string html,int genre){
        const string marker="<script type=\"application/json\" id=\"valve-ssr-data\"";
        int pos=html.IndexOf(marker,StringComparison.Ordinal);
        int start=pos<0?-1:html.IndexOf('>',pos);
        int end=start<0?-1:html.IndexOf("</script>",start,StringComparison.Ordinal);
        if(end<=start||start<0)throw new InvalidDataException("未找到官方数据");
        var page=Json<Page>(Encoding.UTF8.GetBytes(html.Substring(start+1,end-start-1)));
        if(page==null||page.renderContext==null)throw new InvalidDataException();
        string json=ResultsArray(page.renderContext.queryData);
        var list=new List<Idea>();
        foreach(var item in Json<WorkshopItem[]>(Encoding.UTF8.GetBytes(json)).Take(50)){
            if(item==null||item.consumer_appid!=431960||item.file_type!=0||item.banned!=false||
               item.tags==null||item.content_descriptorids==null||item.content_descriptorids.Length!=0||
               !Regex.IsMatch(item.publishedfileid??"",@"\A[1-9][0-9]{6,11}\z"))continue;
            var tags=new HashSet<string>(item.tags.Where(t=>t!=null).Select(t=>t.tag),StringComparer.OrdinalIgnoreCase);
            if(!new[]{"Scene","Wallpaper","Everyone","Approved",Genres[genre]}.All(tags.Contains)||
                tags.Overlaps(new[]{"Application","App","Web","Video","Game","Script","Mature","Questionable","Girls","Guys","User Shortcut","Asset Pack","Anime","MMD"}))continue;
            int title=Tags(item.title),any=Tags((item.title??"")+" "+item.short_description);
            var matches=Enumerable.Range(0,Topics.Length).Where(i=>(any&(1<<i))!=0)
                .OrderByDescending(i=>(title&(1<<i))!=0).ThenBy(i=>i).ToList();
            foreach(int i in matches.Take(2))if(!list.Any(a=>a.TopicIndex==i))
                list.Add(new Idea{Genre=genre,Code=item.publishedfileid,Title=ShortTitle(item.title),TopicIndex=i,Time=DateTime.UtcNow.Ticks});
        }
        return list;
    }
    static Idea Rotate(List<Idea> ideas,Taste taste,int k,Idea previous){
        if(ideas.Count==0)return null;
        var ranked=ideas.OrderByDescending(i=>(Settings.Learn?taste.Votes[i.TopicIndex]:0)*3+
            (k<3&&ThemeOrder(k).Contains(i.TopicIndex)?1:0)-(i.TopicIndex==ByKey("nature")?1:0)).GroupBy(i=>i.TopicIndex).Select(g=>g.First()).ToList();
        int index=previous==null?-1:ranked.FindIndex(i=>i.TopicIndex==previous.TopicIndex);
        return ranked[(index+1)%ranked.Count];
    }
    static Idea Inspiration(Taste taste,int k,Idea previous){
        if(!Settings.Steam||!Settings.Online)return null;
        var ideas=CachedIdeas();
        var current=ideas.Where(i=>i.Genre==k).ToList();
        if(!current.Any(i=>i.Time>=DateTime.UtcNow.AddHours(-24).Ticks)){
            try{
                var incoming=ParseWorkshop(Encoding.UTF8.GetString(Request(SteamList(k),false)),k);
                if(incoming.Count>0){
                    current=incoming;ideas.RemoveAll(i=>i.Genre==k);ideas.AddRange(incoming);
                    SaveRows(Data("小红车灵感.tsv"),ideas.Select(i=>i.Row));Note("Steam 主题更新 "+Genres[k]+" "+incoming.Count);
                }
            }catch(Exception e){Note("Steam 公开列表暂不可用 "+Issue(e));}
        }
        CheckStopped();
        var pool=current.Count>0?current:ideas;
        if(pool.Count==0)return null;
        return Rotate(pool,taste,k,previous);
    }

    [DataContract] sealed class Api {
        [DataMember] public Record[] data {get;set;} [DataMember] public Record[] images {get;set;}
    }
    [DataContract] sealed class Detail { [DataMember] public Record data {get;set;} }
    [DataContract] sealed class WallTag { [DataMember] public string name {get;set;} [DataMember] public string purity {get;set;} }
    [DataContract] sealed class Record {
        [DataMember] public string id {get;set;} [DataMember] public string path {get;set;} [DataMember] public string purity {get;set;} [DataMember] public string urlbase {get;set;} [DataMember] public string copyright {get;set;} [DataMember] public string file_type {get;set;}
        [DataMember] public int dimension_x {get;set;} [DataMember] public int dimension_y {get;set;} [DataMember] public int file_size {get;set;}
        [DataMember] public bool wp {get;set;}
        [DataMember] public WallTag[] tags {get;set;}
    }
    static bool Landscape(string[] tags){
        if(tags.Any(t=>Regex.IsMatch(t,@"(?i)warcraft|blizzard|magic: the gathering|video game|game art|mmorpg|character|poster|advertis|promotional|typography|watermark|logo|portrait|collage|\b(text|lettering|women|girls|men|cosplay|blood elves|nsfw|banner|slogan|font|elf|elves|gore|nude)\b")))return false;
        return tags.Any(t=>Regex.IsMatch(t,"(?i)landscape|scenery|environment|sky|city|cityscape|architecture|buildings|island|mountain|ocean|sea|space|cloud|planet|forest|nature|horizon|stars|valley|underwater|lake|river|sunset"));
    }
    static int Mask(params string[] keys){return keys.Aggregate(0,(mask,key)=>mask|(1<<ByKey(key)));}
    static bool Usable(Record r){
        return r!=null&&r.purity=="sfw"&&r.dimension_x>=2560&&r.dimension_y>=1440&&r.file_size>0&&r.file_size<=20000000&&
            r.dimension_x/(double)r.dimension_y>=1.43&&r.dimension_x/(double)r.dimension_y<=2.02&&
            (long)r.dimension_x*r.dimension_y<=36000000&&r.file_type=="image/jpeg"&&
            Regex.IsMatch(r.id??"",@"\A[a-z0-9]{6}\z")&&r.path==FullImage(r.id);
    }
    static IEnumerable<Source> Search(int k,int topic,bool bing,bool popular){
        string term=Topics[topic].Term;
        string url=bing?BingBase+"/HPImageArchive.aspx?format=js&idx=0&n=8&mkt=zh-CN":
            WallBase+"search?q="+Uri.EscapeDataString(term)+"&categories=110&purity=100&atleast=2560x1440&sorting="+(popular?"toplist":"random");
        var data=Json<Api>(Request(url,false));
        if(data==null)yield break;
        int details=0;
        foreach(var r in ((bing?data.images:data.data)??new Record[0]).Where(r=>r!=null)
                .OrderByDescending(r=>bing&&Topics[topic].Matches(SceneOnly(r.copyright))).ThenBy(r=>popular?0:Rng.Next()).Take(24)){
            string id,path,text;
            if(bing){
                if(!r.wp||!Regex.IsMatch(r.urlbase??"",@"\A/th\?id=OHR\.[A-Za-z0-9_-]{1,128}\z")||
                    !Regex.IsMatch(SceneOnly(r.copyright),"山|海|湖|湾|岛|极光|夜空|河|冰|峡谷|沙漠|瀑布|星空|火山|森林|日落|云雾|海岸|群峰|日出"))continue;
                id=r.urlbase.Substring("/th?id=OHR.".Length).Split('_')[0];path=BingBase+r.urlbase+"_UHD.jpg";
                if(!ValidId(id)||Used(id))continue;
                text=SceneOnly(r.copyright);
            }else{
                CheckStopped();
                if(!Usable(r)||Used(r.id))continue;
                if(++details>6)yield break;
                id=r.id;path=r.path;
                string[] tags;
                try{
                    var meta=Json<Detail>(Request(WallBase+"w/"+id,false)).data;
                    if(meta==null||meta.id!=id||meta.purity!="sfw"||meta.tags==null||meta.tags.Length>150||
                       meta.tags.Any(t=>t==null||t.purity!="sfw"||String.IsNullOrEmpty(t.name)))continue;
                    tags=meta.tags.Select(t=>t.name).ToArray();
                    if(!Landscape(tags))continue;
                }catch(Exception e){Note("标签校验失败 "+Issue(e));continue;}
                text=String.Join(" ",tags);
            }
            int bits=Tags(text);
            // A weak search result must not be promoted to a specific subject
            // simply because that subject was present in our own request.
            if(!bing&&(bits&(1<<topic))==0){
                // Broad genres still require independent evidence in the source tags.
                if(topic==ByKey("nature")&&(bits&Mask("lake","snow","water","forest","valley","aurora"))!=0)bits|=1<<topic;
                else if(topic==ByKey("scifi")&&(bits&Mask("planet","neon"))!=0)bits|=1<<topic;
                else if(topic==ByKey("magic")&&Regex.IsMatch(text,@"(?i)magic|floating island|dreamscape|otherworld|fairy tale"))bits|=1<<topic;
                else continue;
            }
            yield return new Source{K=k,Id=id,Url=path,Bits=bits,Text=bing?"Bing 风景":"Wallhaven "+term};
        }
    }
    static int Supply(int k,int topic,bool bing,int limit,bool popular){
        if(!Settings.Online||Requests>=17||NetworkTime.ElapsedMilliseconds>=99000)return 0;
        int accepted=0;
        Note("查找 "+(bing?"Bing 风景":Topics[topic].Name));
        try{
            foreach(var src in Search(k,topic,bing,popular).Take(3)){
                try{
                    byte[] bytes=Normalize(Request(src.Url,true));
                    var f=Describe(bytes,true);src.Sha=Digest(bytes);
                    if(Rejected(f)||Sources.Values.Any(s=>s.Sha==src.Sha))continue;
                    CheckStopped();
                    string target=ImageFile(src.Id);
                    SaveImage(target,bytes);
                    try{
                        SaveRows(SourceFile,ReadRows(SourceFile).Concat(new[]{src.Row}));
                    }catch{
                        if(Ordinary(target)&&FileDigest(target)==src.Sha)File.Delete(target);
                        throw;
                    }
                    Sources[src.Id]=src;
                    f.Digest=src.Sha;Scenes.Remember(f);
                    Note("已验证静态图 "+src.Id+" "+Labels(src.Bits,3));
                    if(++accepted>=limit)break;
                }catch(ProtectionException){throw;}
                catch(OperationCanceledException){throw;}
                catch(Exception e){Note("候选未通过 "+Issue(e));}
            }
        }catch(ProtectionException){throw;}
        catch(OperationCanceledException){throw;}
        catch(Exception e){Note("图源不可用 "+Issue(e));}
        CheckStopped();return accepted;
    }
}
