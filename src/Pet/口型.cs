using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading.Tasks;

internal sealed partial class Whale {
    // Match the tiny painted mouth on the native idle / blink cels.
    const double MouthY=99.5;
    sealed partial class Scene {
        public bool reading;
        public double turn;
        // A clothbound book. Each leaf pivots about the spine in the character's space.
        static readonly Geometry cover=Geometry.Parse("M-39,-5 Q-21,-9 0,1 Q21,-9 39,-5 L36,31 Q19,29 0,38 Q-19,29 -36,31Z");
        static readonly Geometry paper=Geometry.Parse("M0,1 Q18,-11 36,-7 L33,25 Q15,24 0,34Z");
        static readonly Geometry foil=Geometry.Parse("M0,-6 Q1,-1 6,0 Q1,1 0,6 Q-1,1 -6,0 Q-1,-1 0,-6Z");
        static readonly Geometry binding=Geometry.Parse("M0,5 Q16,-4 35,-3 L32,28 Q16,28 0,35Z");
        static readonly Geometry thread=Geometry.Parse("M4,6 Q16,0 32,0 L30,25 Q17,25 4,30 Z");
        static readonly Geometry mark=Geometry.Parse("M-19,30 L-19,43 -15,39 -11,44 -11,31Z");
        readonly Brush cloth=new LinearGradientBrush(B("#5377BA").Color,B("#1D315E").Color,90);
        readonly Pen bookEdge=new Pen(B("#19274D"),2),goldEdge=new Pen(B("#FFDC8F"),1.3);
        readonly Brush gold=B("#FFD98A"),leaf=B("#FFF1C9");
        void Book(DrawingContext dc){
            dc.PushTransform(AtlasTransform.Translate(96,117+1.3*Math.Sin(turn*Math.PI)));
            dc.DrawGeometry(asset8,null,mark);
            dc.DrawGeometry(cloth,bookEdge,cover);
            for(int j=0;j<2;j++){
                dc.PushTransform(AtlasTransform.Scale(j==0?-1:1,1));
                dc.DrawGeometry(leaf,goldEdge,paper);
                dc.DrawGeometry(cloth,bookEdge,binding);
                dc.DrawGeometry(null,goldEdge,thread);
                dc.PushTransform(AtlasTransform.Translate(17,13));
                dc.DrawGeometry(gold,null,foil);dc.Pop();
                dc.DrawEllipse(glove,asset9,new Point(35,14),5.2,7.1);
                dc.Pop();
            }
            dc.DrawLine(goldEdge,new Point(0,4),new Point(0,34));
            if(turn>0&&turn<1){
                dc.PushOpacity(Math.Sin(turn*Math.PI));
                dc.DrawGeometry(leaf,goldEdge,Leaf((int)Math.Round(turn*40)));dc.Pop();
            }
            dc.Pop();
        }
        public double opening,roundness,emphasis;
        public bool blink;
        public double nod,sway,finBeat;
        public int talkingCel=21;
        public int voiceSide=1;
        readonly Brush mouthFill=new LinearGradientBrush(B("#BC5A60").Color,B("#FFAEA2").Color,90);
        readonly Pen lipEdge=new Pen(B("#C36D6C"),.82);
        void SpeakMouth(DrawingContext dc){
            // Leave the original expression intact between phrases.
            if(opening<.045||talkingCel==28)return;
            double a=opening;
            dc.PushTransform(AtlasTransform.Translate(blink?95.4:talkingCel==27?96:96.2,blink?101.3:talkingCel==27?99.2:99.35));
            dc.DrawGeometry(mouthFill,lipEdge,Mouth(Math.Max(0,Math.Min(16,(int)Math.Round(a*16)))*9+Math.Max(0,Math.Min(8,(int)Math.Round(roundness*8)))));
            dc.Pop();
        }
    }
    // Each text element has one reveal time. Stops and commas close the lips.
    sealed class Beat {
        public Run glyph;
        public double at,span,stress,round,start,length;
    }
    readonly List<Beat> syllables=new List<Beat>();
    readonly Slot lips=new Slot(){Interval=TimeSpan.FromMilliseconds(30)};
    double saidAt,totalMs;
    int revealed;
    Canvas voiceCanvas;
    System.Windows.Shapes.Path balloon;
    Rect bodyBounds;
    double tipY;
    enum Inflection { Aside, Question, Delight, Soft }
    Inflection tone;
    double focusAt,blinkAt,answerAt;
    void ScoreLine(string text){
        bool soft=text.Contains("失败")||text.Contains("没事")||text.Contains("别急")||text.Contains("叉叉")||text.Contains("休息");
        tone=soft?Inflection.Soft:text.IndexOfAny(new[]{'？','?'})>=0?Inflection.Question:
          text.IndexOfAny(new[]{'！','!','啦','哈','耶','勾','～'})>=0?Inflection.Delight:Inflection.Aside;
        // Anticipate the final clause. Hold the look briefly after the last syllable.
        focusAt=totalMs*.48;answerAt=totalMs;
        foreach(var b in syllables){
            if(b.stress==0&&b.at>320&&b.at<totalMs-330)focusAt=b.at+b.span*.48;
            if(b.stress>0)answerAt=b.at+b.span;
        }
        blinkAt=Math.Max(330,Math.Min(2100,focusAt-85));
    }
    static double Curve(double x){x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);}
    static double Arch(double x,double rise,double hold,double fall){
        return Curve(x/rise)*(1-Curve((x-rise-hold)/fall));
    }
    void Acting(double ms,Beat b){
        bool ask=tone==Inflection.Question,happy=tone==Inflection.Delight,gentle=tone==Inflection.Soft;
        double dir=art.voiceSide;
        double aside=Arch(ms-focusAt+100,400,Math.Max(40,answerAt-focusAt-370),510);
        double end=Arch(ms-answerAt+180,330,ask?640:320,630);
        double beat=b==null||b.stress==0?0:Arch(ms-b.start,130,10,235)*b.stress;
        double blink=ms-blinkAt;
        double late=ms-((answerAt>3400?answerAt*.77:answerAt+1680)+180);
        double pause=ms-answerAt;
        double opening=Arch(ms,250,60,510);
        bool shut=blink>=0&&blink<125||late>=0&&late<132;
        bool half=blink>=-56&&blink<178||late>=-56&&late<189;
        art.blink=shut;
        art.talkingCel=shut?22:half?29:21;
        if(!half){
            if(!gentle&&ms-focusAt>170&&ms-focusAt<620&&pause<0)art.talkingCel=27;
            if(happy&&pause>=-105&&pause<660)art.talkingCel=pause<5||pause>=510?27:28;
            if(ask&&pause>=-150&&pause<800)art.talkingCel=27;
            if(gentle&&pause>=10&&pause<380)art.talkingCel=22;
            if(tone==Inflection.Aside&&pause>=0&&pause<440)art.talkingCel=29;
        }
        if(art.reading){
            art.turn=SystemParameters.ClientAreaAnimation?Curve(ms/490):1;
            if(art.talkingCel==27||art.talkingCel==28)art.talkingCel=21;
            if(!shut&&ms<350)art.talkingCel=29;
        }
        art.blink=art.talkingCel==22;
        art.nod=dir*(2.7*opening-3.8*aside+(ask?8:happy?-3:gentle?4:5)*end+1.05*Math.Sin(ms*.0028));
        art.sway=dir*(2.3*opening-2.4*aside+3*end);
        art.emphasis=-2.6*opening-1.4*beat+1.2*Math.Sin(ms*.0033)+(happy?-5.2:gentle?3:ask?-2:1.5)*end;
        art.finBeat=1.6*Math.Sin((ms-110)*.005)+aside*1.3+end*(happy?3.2*Math.Sin((ms-answerAt)*.022):ask?2.5:gentle?-1:1.8);
        if(!SystemParameters.ClientAreaAnimation){art.nod=art.sway=art.emphasis=art.finBeat=0;}
    }
    void StartLine(string text){
        words.Inlines.Clear();syllables.Clear();revealed=0;totalMs=0;
        var it=StringInfo.GetTextElementEnumerator(text);
        bool accent=true;
        while(it.MoveNext()){
            string s=it.GetTextElement();
            char c=s[0];
            bool stop="。！？!?.…".IndexOf(c)>=0,comma="，、：；,;:".IndexOf(c)>=0;
            bool silent=stop||comma||char.IsWhiteSpace(c)||char.IsPunctuation(c);
            int i=syllables.Count;
            double len=stop?300:comma?195:silent?65:char.IsDigit(c)?103:146+(i*17%33);
            var run=new Run(s){Foreground=Brushes.Transparent};
            words.Inlines.Add(run);
            syllables.Add(new Beat{glyph=run,at=totalMs,span=len,stress=silent?0:accent?1:.70+.09*(i%3),
                round="哦呜我不说多有鱼去游过主出做住窝五".IndexOf(c)>=0?1:(i%4)*.15});
            totalMs+=len;accent=stop||comma;
        }
        double rate=Math.Min(1,5600/Math.Max(1,totalMs));
        foreach(var beat in syllables){beat.span*=rate;beat.at*=rate;}
        totalMs*=rate;Phrases();ScoreLine(text);
        words.Width=double.NaN;
        words.Measure(new Size(220,double.PositiveInfinity));
        words.Width=ShortOpen?(shortKind==ShortKind.Quote?280:244):Math.Min(220,Math.Max(ReadingCaption?220:60,Math.Ceiling(words.DesiredSize.Width)+1));
        words.Measure(new Size(words.Width,double.PositiveInfinity));
        saidAt=playtime.Elapsed.TotalMilliseconds;
    }
    // Share one relaxed mouth motion across two or three characters.
    void Phrases(){
        for(int i=0;i<syllables.Count;){
            int end=i;
            while(end<syllables.Count&&syllables[end].stress>0)end++;
            while(i<end){
                int count=end-i==3?3:Math.Min(2,end-i);
                var first=syllables[i];var last=syllables[i+count-1];
                double len=last.at+last.span-first.at;
                double strength=first.stress;
                for(int j=i;j<i+count;j++){
                    var s=syllables[j];s.start=first.at;s.length=len;
                    s.stress=strength;s.round=first.round;
                }
                i+=count;
            }
            i++;
        }
    }
    void LipFrame(double age){
        while(revealed<syllables.Count&&age>=syllables[revealed].at)
            syllables[revealed++].glyph.Foreground=words.Foreground;
        if(art.pose==Pose.Chat){
            var beat=revealed==0?null:syllables[revealed-1];
            double phase=beat==null||beat.length<=0?1:Math.Max(0,Math.Min(1,(age-beat.start)/beat.length));
            double lift=Math.Sin(Math.PI*phase);
            art.opening=beat==null||phase>=1?0:beat.stress*lift*lift;
            art.roundness=beat==null?0:beat.round;
            Acting(age,beat);
            art.InvalidateVisual();
        }
        if(age>=Math.Max(5220,totalMs+2000))lips.Stop();
    }
    void HideCaption(bool interrupted){
        if(interrupted&&speech.IsVisible&&captionTheme=="故事")ReopenPage();
        lips.Stop();vanish.Stop();
        if(speech.IsVisible)speech.Hide();
    }
    void InterruptCaption(){
        if(speech.IsVisible&&captionTheme=="故事")ReopenPage();
        EndLine();
    }
    void EndLine(){
        HideCaption(false);
        if(art.pose!=Pose.Chat)return;
        art.pose=Pose.Idle;
        WorkPose();
        if(art.pose==Pose.Idle)Quiet();
    }
    // Only a delivered line is actionable. Progress notices never start a request.
    TextBlock folio;
    readonly Border[] shortButtons=new Border[2];
    int ShortTarget(Point p){
        for(int i=0;i<shortButtons.Length;i++){
            var b=shortButtons[i];
            if(new Rect(Canvas.GetLeft(b),Canvas.GetTop(b),b.Width,b.Height).Contains(p))return i+1;
        }
        if(shortKind==ShortKind.Quote&&p.Y>=Canvas.GetTop(shortButtons[0])-2&&p.X>=Canvas.GetLeft(folio)&&p.X<Canvas.GetLeft(shortButtons[0])-4)return 3;
        return p.Y<Canvas.GetTop(shortButtons[0])-2?1:0;
    }
    string captionTheme;
    int captionNumber,armedCaption;
    double nextCaptionTap;
    Point pressAt;
    bool revealOnPress;
    void SetCaptionAction(string theme){
        if(armedCaption!=0&&GetCapture()==new WindowInteropHelper(speech).Handle)ReleaseCapture();
        captionTheme=theme;captionNumber++;armedCaption=0;
        voiceCanvas.Cursor=theme==null?System.Windows.Input.Cursors.Arrow:System.Windows.Input.Cursors.Hand;
        var hwnd=new WindowInteropHelper(speech).Handle;
        if(hwnd==IntPtr.Zero)return;
        int style=ReadStyle(hwnd,-20)|0x08000080;
        SetStyle(hwnd,-20,theme==null?style|32:style&~32);
    }
    void WireCaption(){
        var h=new WindowInteropHelper(speech).Handle;
        HwndSource.FromHwnd(h).AddHook(CaptionInput);
        SetCaptionAction(captionTheme);
    }
    bool awaitingCaption;
    void AwaitCaption(bool waiting){
        awaitingCaption=waiting;
        if(voiceCanvas==null)return;
        voiceCanvas.Opacity=waiting?.78:1;
        voiceCanvas.Cursor=waiting?System.Windows.Input.Cursors.AppStarting:
            captionTheme==null?System.Windows.Input.Cursors.Arrow:System.Windows.Input.Cursors.Hand;
        ResumeCaption();
    }
    void ResumeCaption(){
        vanish.Stop();
        if(!awaitingCaption&&speech.IsVisible&&(captionTheme==null||!voiceCanvas.IsMouseOver))vanish.Start();
    }
    bool ReadingCaption {get{return captionTheme=="故事"||captionTheme=="短笺";}}
    bool UnfinishedPage {get{return ReadingCaption&&revealed<syllables.Count;}}
    bool ShowWholePage(){
        if(!UnfinishedPage)return false;
        saidAt=playtime.Elapsed.TotalMilliseconds-totalMs-1;
        LipFrame(totalMs+1);
        nextCaptionTap=playtime.Elapsed.TotalMilliseconds+125;
        ResumeCaption();
        return true;
    }
    IntPtr CaptionInput(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x21){handled=true;return new IntPtr(3);} // MA_NOACTIVATE
        if(msg==0x215||msg==0x1f){armedCaption=0;if(GetCapture()==h&&msg==0x1f)ReleaseCapture();return IntPtr.Zero;}
        if(msg!=0x201&&msg!=0x202&&msg!=0x203)return IntPtr.Zero;
        handled=true;
        if(!speech.IsVisible||captionTheme==null)return IntPtr.Zero;
        int packed=unchecked((int)lp.ToInt64());
        Point here=HwndSource.FromHwnd(h).CompositionTarget.TransformFromDevice.Transform(
            new Point((short)packed,(short)(packed>>16)));
        bool hit=balloon.Data.FillContains(balloon.RenderTransform.Inverse.Transform(here));
        if(msg==0x201||msg==0x203){
            armedCaption=0;
            if(hit&&!blocksCaption&&(UnfinishedPage||playtime.Elapsed.TotalMilliseconds>=nextCaptionTap||
                (ShortOpen&&here.Y>=Canvas.GetTop(shortButtons[0])))){
                pressAt=here;armedCaption=captionNumber;
                revealOnPress=UnfinishedPage&&here.Y<Canvas.GetTop(folio)-3;
                SetCapture(h);if(GetCapture()!=h)armedCaption=0;
            }
        }else{
            int choice=armedCaption;armedCaption=0;
            if(choice!=0&&GetCapture()==h)ReleaseCapture();
            if(hit&&choice==captionNumber&&(here-pressAt).Length<7&&!blocksCaption&&active&&!closed&&
               !dragging&&!rightHeld&&options==null){
                nextCaptionTap=playtime.Elapsed.TotalMilliseconds+(ReadingCaption?150:480);
                if(ShortOpen){
                    int action=ShortTarget(here);
                    if(action==ShortTarget(pressAt)){
                        if(action==3)ShowHub("authors");
                        else if(action==2)EndLine();
                        else if(action==1){
                            if(pressAt.Y<Canvas.GetTop(shortButtons[0])-2&&(revealOnPress||UnfinishedPage)){
                                ShowWholePage();return IntPtr.Zero;
                            }
                            NextShort();
                        }
                    }
                    nextCaptionTap=0;
                }else if(ReadingCaption){
                    bool footer=here.Y>=Canvas.GetTop(folio)-3;
                    if(revealOnPress){ShowWholePage();return IntPtr.Zero;}
                    if(footer){
                        int action=PageTarget(here);
                        if(action!=PageTarget(pressAt))return IntPtr.Zero;
                        if(action==1&&readingPage>1)PreviousPage();
                        if(action==2&&currentStory!=null)TellStory();
                        if(action==3){ReopenPage();EndLine();}
                    }
                    else if(!footer&&UnfinishedPage){ShowWholePage();return IntPtr.Zero;}
                    else if(currentStory==null)EndLine();
                    else TellStory();
                }else if(!ReplyAt(here))Speak(true,words.Text,captionTheme);
            }
        }
        return IntPtr.Zero;
    }

    readonly TextBlock[] turns=new TextBlock[3];
    int PageTarget(Point pt){
        foreach(var t in turns)if(t.IsVisible&&new Rect(Canvas.GetLeft(t),Canvas.GetTop(t),t.Width,t.Height).Contains(pt))
            return Array.IndexOf(turns,t)+1;
        return 0;
    }
    void Say(string line,string theme=null,bool aside=false){
        if(Silent)return;
        if(!active||closed||string.IsNullOrEmpty(line))return;
        EnsureCaption();
        // Non-final pages already have a valid resume cursor. Preserve it on failed replacement.
        if(theme!="故事"&&captionTheme=="故事"&&speech.IsVisible&&currentStory==null)ReopenPage();
        ShowReplies(null);
        if(theme!=null&&theme!="故事"&&theme!="短笺"&&theme!="翻书"&&canRun&&modules.Enabled("banter")){
            var entry=received!=null&&received.line==line?received:BanterBubbleUpgrade.Library.Find(x=>x.line==line);
            ShowReplies(entry!=null&&entry.Valid()?entry:LocalChoices(line,theme));
        }
        Emit(Cue.Line,0,0,line);
        bool canSpeak=!aside&&playful&&!rightHeld&&!dragging;
        bool story=theme=="故事"||theme=="短笺";
        if(story)Sound(4);
        if(canSpeak)Play(Pose.Chat,double.PositiveInfinity,1);
        art.reading=story||theme=="翻书";
        vanish.Interval=TimeSpan.FromSeconds(story?45:theme=="翻书"?20:8);
        folio.Visibility=story?Visibility.Visible:Visibility.Collapsed;
        bool brief=theme=="短笺";
        foreach(var button in shortButtons)button.Visibility=brief?Visibility.Visible:Visibility.Collapsed;
        foreach(var t in turns)t.Visibility=theme=="故事"?Visibility.Visible:Visibility.Collapsed;
        folio.TextAlignment=brief?TextAlignment.Left:TextAlignment.Center;
        folio.FontSize=11;
        if(brief)folio.Text=shortKind==ShortKind.Quote?shortCredit+(quoteAuthor==null?" · 随机":" · 单人")+" ▾":shortCredit;
        else if(story){
            folio.Text=readingPage+" / "+Pages;
            turns[0].Opacity=readingPage>1?1:.35;turns[1].Opacity=readingPage<Pages?1:.35;
        }
        SetCaptionAction(theme=="翻书"?null:theme);StartLine(line);
        speech.Topmost=top;PositionSpeech();
        LipFrame(0);
        if(!speech.IsVisible)speech.Show();
        if(top)SetWindowPos(new WindowInteropHelper(speech).Handle,new IntPtr(-1),0,0,0,0,0x13);
        lips.Start();ResumeCaption();
    }
    void BuildCaption(){
        speech=new Window{Title="鲸鱼娘悄悄话",ShowActivated=false,ShowInTaskbar=false,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,
            Focusable=false,WindowStartupLocation=WindowStartupLocation.Manual};
    }
    void EnsureCaption(){
        if(voiceCanvas!=null)return;
        words=new TextBlock{FontSize=14.5,FontFamily=uiFont,Foreground=B("#17385B"),
            LineHeight=22,TextWrapping=TextWrapping.Wrap,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
        voiceCanvas=new Canvas();
        balloon=new System.Windows.Shapes.Path{Fill=new LinearGradientBrush(B("#FFFFFF").Color,B("#F2FAFF").Color,90),
            Stroke=B("#94C6EA"),StrokeThickness=1.15,StrokeLineJoin=PenLineJoin.Round,
            Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=6,ShadowDepth=2,Opacity=.22,Color=B("#155481").Color}};
        voiceCanvas.Children.Add(balloon);voiceCanvas.Children.Add(words);
        folio=new TextBlock{FontSize=11,FontFamily=words.FontFamily,Foreground=B("#446B96"),TextAlignment=TextAlignment.Left,Visibility=Visibility.Collapsed};
        voiceCanvas.Children.Add(folio);
        for(int i=0;i<3;i++){
            var turn=LabelOf(new[]{"‹ 上一页","下一页 ›","收起"}[i],12,i==2?"#557294":"#185C97",true);
            turn.Width=i==2?43:56;turn.Height=26;turn.TextAlignment=TextAlignment.Center;
            turn.Padding=new Thickness(0,4,0,0);turn.Visibility=Visibility.Collapsed;
            turns[i]=turn;voiceCanvas.Children.Add(turn);
        }
        for(int i=0;i<2;i++){
            shortButtons[i]=new Border{
                CornerRadius=new CornerRadius(12),Width=i==0?60:46,Height=24,
                Visibility=Visibility.Collapsed,
                Background=i==0?Wash("#DEFAFF","#C9EEFF","#BCE3FF"):Wash("#F5F9FF","#EAF2FD","#DEEAF9"),
                Child=new TextBlock{Text=i==0?"下一句":"结束",FontSize=12,FontFamily=words.FontFamily,
                    Foreground=B(i==0?"#134D7F":"#415E81"),HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center}};
            voiceCanvas.Children.Add(shortButtons[i]);
        }
        speech.Content=voiceCanvas;
        voiceCanvas.MouseEnter+=delegate{if(captionTheme!=null)vanish.Stop();};
        voiceCanvas.MouseLeave+=delegate{if(captionTheme!=null)ResumeCaption();};
        speech.IsVisibleChanged+=delegate{if(!speech.IsVisible){vanish.Stop();if(armedCaption!=0){armedCaption=0;if(GetCapture()==new WindowInteropHelper(speech).Handle)ReleaseCapture();}}};
        lips.Tick+=delegate{LipFrame(playtime.Elapsed.TotalMilliseconds-saidAt);};
    }
    // A short comic tail stays outside the character even in a screen corner.
    static Geometry Outline(double left,double y,double w,double h,double tip){
        double r=Math.Min(20,h*.4),right=left+w,bottom=y+h;
        double join=y+h*.52;
        var g=new StreamGeometry();
        using(var c=g.Open()){
            c.BeginFigure(new Point(left+r,y),true,true);
            c.LineTo(new Point(right-r,y),true,true);
            c.QuadraticBezierTo(new Point(right,y),new Point(right,y+r),true,true);
            c.LineTo(new Point(right,bottom-r),true,true);
            c.QuadraticBezierTo(new Point(right,bottom),new Point(right-r,bottom),true,true);
            c.LineTo(new Point(left+r,bottom),true,true);
            c.QuadraticBezierTo(new Point(left,bottom),new Point(left,Math.Max(bottom-r,join+8)),true,true);
            c.LineTo(new Point(left,join+8),true,true);
            c.BezierTo(new Point(left-2,join+4),new Point(9,tip+2),new Point(6,tip),true,true);
            c.BezierTo(new Point(11,tip-1),new Point(left-2,join-3),new Point(left,join-7),true,true);
            c.LineTo(new Point(left,Math.Min(y+r,join-7)),true,true);
            c.QuadraticBezierTo(new Point(left,y),new Point(left+r,y),true,true);
        }
        g.Freeze();return g;
    }
    void PositionSpeech(){
        if(speech==null||syllables.Count==0)return;
        double k=petWidth/192, my=petY+MouthY*k;
        double extra=ShortOpen?31:ReadingCaption?30:shown==null?0:32;
        if(shown!=null)words.Width=220;
        double w=words.Width+32,h=Math.Max(ShortOpen?86:46,Math.Ceiling(words.DesiredSize.Height)+20)+extra;
        int side;
        var bounds=SpeechLayout().Floating(w,h,true,my,out side);
        double bx=bounds.Left,by=bounds.Top;
        double offset=Math.Max(-12,Math.Min(12,my-(by+h*.52)));
        double tx=side==1?bx-13:bx+w+13;
        double x=(side==1?tx:bx)-6,y=by-6;
        double width=w+25,height=h+14;
        double target=6+h*.52+offset;
        bool same=art.voiceSide==side&&Math.Abs(speech.Width-width)<.01&&Math.Abs(speech.Height-height)<.01&&
            Math.Abs(tipY-target)<.1&&Math.Abs(Canvas.GetTop(words)-(6+(h-extra-words.DesiredSize.Height)/2))<.1;
        bodyBounds=bounds;art.voiceSide=side;tipY=target;
        if(!same){
            speech.Width=width;speech.Height=height;
            balloon.Data=Outline(19,6,w,h,tipY);
            balloon.RenderTransform=AtlasTransform.Scale(side,1,width*.5,0);
            Canvas.SetLeft(words,(side==1?19:6)+16);Canvas.SetTop(words,6+(h-extra-words.DesiredSize.Height)/2);
        }
        if(shown!=null)for(int i=0;i<2;i++){Canvas.SetLeft(pills[i],Canvas.GetLeft(words)+6+i*109);Canvas.SetTop(pills[i],h-27);}
        if(ShortOpen){
            double left=Canvas.GetLeft(words);
            folio.Width=words.Width-119;Canvas.SetLeft(folio,left);Canvas.SetTop(folio,h-22);
            Canvas.SetLeft(shortButtons[0],left+words.Width-112);
            Canvas.SetLeft(shortButtons[1],left+words.Width-46);
            foreach(var button in shortButtons)Canvas.SetTop(button,h-26);
        }else if(extra==30){
            double x0=Canvas.GetLeft(words);
            folio.Width=55;Canvas.SetLeft(folio,x0+56);Canvas.SetTop(folio,h-21);
            for(int i=0;i<3;i++){Canvas.SetLeft(turns[i],x0+new[]{0,112,177}[i]);Canvas.SetTop(turns[i],h-26);}
        }
        MoveTo(speech,x,y);
    }
}
