using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
internal sealed partial class Whale {
    public sealed class Retort{
        public string btn{get;set;}public string back{get;set;}public string react{get;set;}
    }
    public sealed class Dialogue{
        public string line{get;set;}public Retort[] replies{get;set;}
        public bool Valid(){
            if(string.IsNullOrEmpty(line)||!GoodLine(line)||replies==null||replies.Length!=2)return false;
            foreach(var r in replies)if(r==null||string.IsNullOrWhiteSpace(r.btn)||r.btn.Length>7||
                r.btn.IndexOfAny(new[]{'\r','\n','\t','<'})>=0||string.IsNullOrEmpty(r.back)||!GoodLine(r.back)||
                Array.IndexOf(new[]{"pat","hop","shy","punch","grumpy"},r.react)<0)return false;
            return replies[0].btn!=replies[1].btn;
        }
    }
    static bool CloudAllowed(bool followUp,string theme,string previousTheme){
        return followUp?previousTheme=="闲聊":theme=="闲聊";
    }
    static Dialogue ParseDialogue(string content){
        if(string.IsNullOrWhiteSpace(content))return null;
        content=content.Trim();
        if(!content.StartsWith("{"))return GoodLine(content)?new Dialogue{line=content}:null;
        try{
            var d=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dialogue>(content);
            return d!=null&&d.Valid()?d:null;
        }catch{return null;}
    }
    Dialogue received,shown;
    static Dialogue LocalChoices(string line,string theme){
        bool work=theme=="完成"||theme=="收工"||theme=="进行"||theme=="并行"||theme=="程序"||theme=="出错"||theme=="回稳";
        return new Dialogue{line=line,replies=new[]{
            new Retort{btn=work?"一起加油":"夸夸你",back=work?"嗯！你管思路，我管给你打气。":"我才没开心，尾巴它自己动的。",react="hop"},
            new Retort{btn=work?"歇一会儿":"摸摸头",back=work?"那我先把小键盘收起来，陪你歇会儿。":"随便你摸，别碰到头顶的小天线。",react="pat"}}};
    }
    readonly Border[] pills=new Border[2];
    void ShowReplies(Dialogue entry){
        if(entry==null&&shown==null)return;
        shown=entry;
        for(int i=0;i<2;i++){
            if(pills[i]==null){
                pills[i]=new Border{CornerRadius=new CornerRadius(13),Width=99,Height=25,Background=i==0?Wash("#E9F7FF","#D7EEFF","#C9E6FF"):Wash("#EBFFFC","#DAF6F3","#C7F0EF"),
                    Child=new TextBlock{FontSize=12.5,Foreground=B("#164977"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
                voiceCanvas.Children.Add(pills[i]);
            }
            pills[i].Visibility=entry==null?Visibility.Collapsed:Visibility.Visible;
            if(entry!=null)((TextBlock)pills[i].Child).Text=entry.replies[i].btn;
        }
    }
    bool ReplyAt(Point p){
        if(shown==null)return false;
        for(int i=0;i<2;i++)if(new Rect(Canvas.GetLeft(pills[i]),Canvas.GetTop(pills[i]),99,25).Contains(p)){
            Emit(Cue.Reply,i);return true;
        }
        return false;
    }
    sealed class BanterBubbleUpgrade:Module{
        public BanterBubbleUpgrade(Whale owner):base(owner,"banter","双选回嘴"){}
        public static readonly List<Dialogue> Library=BuildLibrary();
        static List<Dialogue> BuildLibrary(){
            var list=new List<Dialogue>();
            foreach(var row in @"别动，我在给桌角量海拔。|多高|刚好够我俯视一粒灰。|hop|要梯子吗|借你一根手指就够了。|shy
这块饼干裂了，我负责善后。|分我一半|你挑大的。碎屑归值班的。|pat|又偷吃|我在销毁证据，你小声点。|shy
今天我站得格外直。|在等夸吗|我才没开心，尾巴它自己动的。|hop|鞋里垫了啥|两张纸。保密。|grumpy
我的枕头昨晚游走了。|找到了吗|找到了，围裙里那位枕着呢。|pat|睡我这儿|先说好，我不负责叫早。|shy
刚才有个气泡抢我台词。|它说什么|啵。很精辟，我没接上。|hop|罚它|它已经当场消散了。|grumpy
我给尾巴放了半天假。|去哪玩|它打算去左边，我想去右边。|punch|那你呢|我留守，顺便跟过去。|shy
桌角这片海，今天归我管。|要船票吗|熟人免票，陪船长坐一会儿。|pat|船呢|你脚下这颗像素就是。|hop
有人在我围裙里打呼噜。|叫醒它|嘘，它昨晚替我值了半宿。|pat|是你吧|我不困。刚才是海风。|grumpy
我决定戒掉夜宵。|从今天起|准确说，从这口咽下去起。|shy|支持你|那你替我保管，别保管进嘴里。|punch
有件事我想了很久。|什么事|鱼打伞的时候，伞下算干的吗？|hop|明天再想|行，今天脑子先靠岸。|pat
我刚把一阵风叠好了。|送给我吗|摊开慢一点，里面有点凉。|pat|吹乱了|我没生气。你负责给我梳回来。|grumpy
我的勋章掉进缝里了。|我来捡|轻点，那枚是巧克力做的。|shy|再发一枚|你说句干得好，也算。|hop
你看见我的小扳手了吗？|尾巴下面|难怪今天转弯有点硌。|hop|修什么|修一下我这张一紧张就嘴硬的嘴。|shy
我想给这儿添把椅子。|给谁坐|你啊。站着听我说话多累。|pat|地方太小|那就挤挤，我让半个坐垫。|shy
这杯水里好像少了点什么。|放柠檬|酸得我连鳍都收起来了。|grumpy|放条鱼|别看我。我有工牌。|punch
刚才那声响是我在练鼓。|再来一段|不行，贝壳申请工伤了。|hop|肚子叫吧|听力这么好，帮我听听饭熟没。|shy
我在等一封很慢的信。|谁寄的|昨天的我，提醒今天别逞强。|pat|我替你拆|念小声点，我还要面子。|shy
别碰我的发型，刚排好队。|就一下|随便你摸。只准顺着来。|pat|乱了一根|那根是队长，它带路的。|grumpy
今天的浪才半指高。|敢冲吗|扶好杯沿，我要起飞了。|hop|怕了吧|我怕你看不清，靠近点。|punch
我给月亮留了个位子。|它来了吗|来了，在杯底坐得好好的。|pat|我能坐吗|你的位置一直在旁边。|shy
我宣布散会。|开过会吗|开了，我和尾巴意见不合。|grumpy|表决结果|两票赞成休息。难得。|hop
我在练习不回头。|背后有糖|这属于紧急情况。|hop|我走啦|等一下，带上这颗糖再走。|pat".Split('\n')){
                string[] s=row.Trim().Split('|');
                list.Add(new Dialogue{line=s[0],replies=new[]{new Retort{btn=s[1],back=s[2],react=s[3]},new Retort{btn=s[4],back=s[5],react=s[6]}}});
            }return list;
        }
        public override void Stop(){if(w.shown!=null){w.ShowReplies(null);w.PositionSpeech();}}
        public override void OnSignal(ref Signal s){
            if(s.Kind!=Cue.Reply||w.shown==null)return;
            var a=w.shown.replies[(int)s.X];
            Pose p=a.react=="pat"?Pose.Pat:a.react=="grumpy"?Pose.Grumpy:a.react=="hop"?Pose.Hop:a.react=="punch"?Pose.Punch:Pose.Duck;
            w.emotion.Feel(p==Pose.Grumpy||p==Pose.Punch?Feeling.Defiant:Feeling.Happy,p==Pose.Duck?-4:p==Pose.Grumpy?-2:3);
            c.Act(p,SpanMs(p),Priority.UserGesture);c.Line(a.back);w.LipFrame(w.totalMs+1);c.Audio(0);s.Handled=true;
            w.Emit(Cue.Line,0,0,p==Pose.Grumpy?"没生气":p==Pose.Pat?"随便你摸":"没开心");
        }
    }
}
