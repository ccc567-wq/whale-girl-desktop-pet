using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed partial class Whale {
    WorkSample previousWork;
    readonly RefreshJob taskRead=new RefreshJob("任务刷新");
    bool working;
    double nextWorkPoll;
    readonly WorkNotifications results=new WorkNotifications();
    int workEpoch;
    void ResetWork(){
        if(previousWork!=null||taskRead.Running)workEpoch++;
        working=false;previousWork=null;results.Clear();signs.Clear();nextWorkPoll=0;
    }
    void AcceptWork(WorkSample sample,double now){
        if(sample==null){
            if(previousWork!=null&&results.IsStale(now)){
                working=false;previousWork=null;signs.Clear();Publish();
            }
            return;
        }
        results.Collect(sample,now,signs);
        previousWork=sample;working=sample.busy>0;
        if(working&&!Silent&&!Muted)art.PrepareJob();
        Notice("",sample.busy);Publish();
    }
    void PollWork(){
        if(!CodexEnabled||testing||taskRead.Running||!active||closed||Silent||!playful||Now<nextWorkPoll)return;
        int epoch=workEpoch;
        taskRead.Start(this,()=>Task.Run(()=>ReadWork()),sample=>{
            if(!active||!playful||Silent||epoch!=workEpoch)return;
            if(sample==null)Fault("任务数据",null);else health.Ok("任务数据");
            AcceptWork(sample,Now);
            nextWorkPoll=Now+(sample==null?2700:1250);
        });
    }
    static bool ResultPose(Pose pose){return pose==Pose.Success||pose==Pose.Failure;}
    void WorkPose(){
        if(wood!=null&&wood.Wanted&&!Silent&&!ballLive){
            wood.Sit();
            if(art.pose==Pose.Prayer)return;
        }
        if(art.pose==Pose.Prayer)return;
        if(Silent||Muted){signs.Clear();return;}
        if(HubOpen||ballLive||ReadingCaption&&speech.IsVisible)return;
        if(!active||!playful||closed||rightHeld||dragging||holding)return;
        if(art.pose==Pose.Sleep&&double.IsInfinity(duration)&&(working||signs.Count>0))art.pose=Pose.Idle;
        if(art.pose!=Pose.Idle&&art.pose!=Pose.Typing&&(signs.Count==0||signs.Current>=Priority.WorkResult))return;
        if(signs.Count>0){
            bool slow;var sign=signs.Dequeue(out slow);Play(sign,sign==Pose.Success?4400:5600,1);Emit(Cue.Result,sign==Pose.Success?1:0,slow?1:0);
        }else if(working&&art.pose!=Pose.Typing)Play(Pose.Typing,double.PositiveInfinity,1);
        else if(!working&&art.pose==Pose.Typing)Quiet();
    }
}
