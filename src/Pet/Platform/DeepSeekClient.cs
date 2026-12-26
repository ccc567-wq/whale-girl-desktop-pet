using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed partial class Whale {
    sealed class ChatAnswer {
        public ChatChoice[] choices {get;set;}
    }
    sealed class ChatChoice {public string finish_reason {get;set;}public ChatMessage message {get;set;}}
    sealed class ChatMessage {public string content {get;set;}}
    static readonly string[] angles={
        "像老朋友一样抓住一件小事打趣，最后几个字才露馅。",
        "说一件你自己偷偷犯过的小糊涂，别硬扯工作。",
        "讲一个只有住在桌角才会注意到的生活细节，带一点私心。",
        "围绕眼前的事，问一个让人愿意在心里回答的小问题。",
        "说一句嘴硬的关心，像想陪人坐一会儿又不好意思承认。",
        "给一件平常东西编个出人意料的新用途，认真地讲。"
    };
    int angle;
    string Payload(string summary){
        string style=angles[angle];angle=(angle+1)%angles.Length;
        return new JavaScriptSerializer().Serialize(new {
            model="deepseek-flash",thinking=new {type="disabled"},max_tokens=220,stream=false,
            messages=new[]{
                new {role="system",content="你是鲸鱼娘，住在对方桌角，跟对方很熟。喜欢逞能，藏不住心事。用像聊天的短句，写双选对话。"+style+" 可以虚构你自己的小事，不能编造对方做过什么、在看什么。近况只作背景，不背数据，不猜任务内容或原因。若有失败就温柔一点。避开键盘、冒泡、加班、喝水、催睡和摸头续航这些老梗。不用称呼、链接、旁白。台词40字内，按钮最多7字。只输出 JSON，replies 恰好两项，react 从 pat、grumpy、hop、punch、shy 选。格式 {\"line\":\"台词\",\"replies\":[{\"btn\":\"选项一\",\"back\":\"回嘴一\",\"react\":\"hop\"},{\"btn\":\"选项二\",\"back\":\"回嘴二\",\"react\":\"pat\"}]}"},
                new {role="user",content=summary}
            }});
    }

    static string ChatText(string json){
        var r=new JavaScriptSerializer().Deserialize<ChatAnswer>(json);
        if(r==null||r.choices==null||r.choices.Length==0||r.choices[0]==null||r.choices[0].message==null)return null;
        var first=r.choices[0];
        return string.IsNullOrEmpty(first.finish_reason)||first.finish_reason=="stop"?first.message.content:null;
    }
    static string DecodeLine(string json){
        string t=(ChatText(json)??"").Trim().Trim('“','”','"');
        return GoodLine(t)?t:null;
    }
    static bool GoodLine(string t){
        return !(string.IsNullOrEmpty(t)||t.Length<2||t.Length>40||t.Any(char.IsControl)||t.Contains("://")||t.Contains("sk-")||t.Contains("<")||
            t.Count(c=>"。？！!?.".Contains(c))>2||!t.Any(c=>c>=0x4e00&&c<=0x9fff));
    }
    static async Task<string> SendChat(HttpClient http,string secret,string payload,CancellationToken stop){
        using(var req=new HttpRequestMessage(HttpMethod.Post,"https://api.deepseek.com/chat/completions")){
            req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",secret);
            req.Content=new StringContent(payload,Encoding.UTF8,"application/json");
            using(var res=await http.SendAsync(req,stop).ConfigureAwait(false)){
                if(!res.IsSuccessStatusCode)throw new WebException(((int)res.StatusCode).ToString());
                return await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }
    }
    static string ContinuePayload(string previous){
        // Only the pet's own last delivered line, never a user message or work summary.
        return new JavaScriptSerializer().Serialize(new {
            model="deepseek-flash",thinking=new {type="disabled"},max_tokens=96,stream=false,
            messages=new[]{
                new {role="system",content="你是住在桌角的鲸鱼娘，和听众很熟。下面是你自己刚说的台词，听众点了气泡想听下文。抓住上一句的具体细节往下说，补一个新发现、动作或俏皮的后半句。如果上句问了问题，可以说你自己的答案。不要复述、换话题、编造听众的回应或解释操作。只输出中文口语一两句，40字以内。"},
                new {role="assistant",content=previous},
                new {role="user",content="接着说。"}
            }});
    }
}
