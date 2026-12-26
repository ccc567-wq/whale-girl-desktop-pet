using System;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

internal sealed partial class Whale {
    Button voiceKey;
    double voiceAfter;
    const string VoiceTip="微信输入法 · 先点输入框，再点麦克风开始或结束语音 (Ctrl + Win + Shift)";
    readonly ToolTip voiceHelp=new ToolTip { Content=VoiceTip, Placement=PlacementMode.Top, StaysOpen=true };
    readonly Slot voiceTimeout=new Slot{Interval=TimeSpan.FromSeconds(4)};
    Button VoiceButton(){
        var icon=new Canvas{Width=18,Height=20};
        Glyph(icon,"M5,4 A4,4 0 0 1 13,4 V9 A4,4 0 0 1 5,9 Z M2,9 A7,7 0 0 0 16,9 M9,16 V19 M6,19 H12",0,0,"#A0FFE0");
        var button=Surface(icon,VoiceTip,ToggleVoice,35,32,"#165557",true);
        voiceHelp.PlacementTarget=button;
        button.ToolTip=voiceHelp;
        button.IsVisibleChanged+=delegate{if(!button.IsVisible)HideVoiceHint();};
        voiceTimeout.Tick+=HideVoiceHint;
        return button;
    }
    void HideVoiceHint(){
        voiceTimeout.Stop();voiceHelp.IsOpen=false;voiceHelp.Content=VoiceTip;
    }
    // INPUT is 40 bytes on the x64 desktop build, including its native mouse union.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct VoiceInput{
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint count,VoiceInput[] inputs,int bytes);
    static VoiceInput VoiceEvent(ushort vk,bool up){
        return new VoiceInput{type=1,key=vk,flags=(vk==0x5b?1u:0u)|(up?2u:0u)};
    }
    static VoiceInput[] VoiceChord(){
        return new[]{VoiceEvent(0xa2,false),VoiceEvent(0x5b,false),VoiceEvent(0xa0,false),
            VoiceEvent(0xa0,true),VoiceEvent(0x5b,true),VoiceEvent(0xa2,true)};
    }
    static VoiceInput[] VoiceRelease(VoiceInput[] keys,int sent){
        int n=Math.Min(sent,keys.Length-sent);
        var up=new VoiceInput[n];
        Array.Copy(keys,keys.Length-n,up,0,n);
        return up;
    }
#if VERIFY
    int voiceTrials;
#endif
    void VoiceError(string text){
        voiceHelp.Content=text;voiceHelp.IsOpen=true;voiceTimeout.Start();
    }
    void ToggleVoice(){
        if(closed||ending||fullscreen||Now<voiceAfter)return;
        voiceAfter=Now+390;
        HideHub();HideVoiceHint();
        var keys=VoiceChord();
#if VERIFY
        if(testing){voiceTrials++;return;}
#endif
        var target=GetForegroundWindow();
        if(target==IntPtr.Zero||OwnWindow(target)){VoiceError("请先点一下输入框");return;}
        if(System.Windows.Input.Keyboard.Modifiers!=System.Windows.Input.ModifierKeys.None){
            VoiceError("请松开组合键再点麦克风");return;
        }
        if(GetForegroundWindow()!=target){VoiceError("请重新点一下输入框");return;}
        int size=Marshal.SizeOf(typeof(VoiceInput));
        int sent=(int)SendInput((uint)keys.Length,keys,size);
        if(sent==keys.Length)return;
        if(sent>0){
            var release=VoiceRelease(keys,sent);
            SendInput((uint)release.Length,release,size);
        }
        VoiceError("未能发送语音快捷键，请按 Ctrl + Win + Shift");
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern IntPtr FindWindowW(string className,string title);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    static void HideWeTypeBar(){
        // 只收起中英文悬浮栏，保留候选框与录音窗口。
        if(Environment.GetEnvironmentVariable("WHALEPET_HIDE_WETYPE_BAR")!="1")return;
        var status=FindWindowW("wetype.statusbar.window","StatusBarWnd");
        if(status!=IntPtr.Zero&&IsWindowVisible(status))ShowWindowAsync(status,0);
    }
}
