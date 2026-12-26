using System.Collections.Generic;

internal sealed partial class Whale {
    // A missing snapshot and an empty snapshot are different. Stop displaying
    // stale activity promptly, but keep a short in-memory receipt for each result.
    sealed class WorkNotifications {
        const double Lifetime=30000;
        readonly Dictionary<string,double> seen=new Dictionary<string,double>();
        readonly List<string> expired=new List<string>();
        double lastSuccess=double.NegativeInfinity;
        public void Clear(){
            seen.Clear();expired.Clear();lastSuccess=double.NegativeInfinity;
        }
        public bool IsStale(double now){return now-lastSuccess>12000;}
        public void Collect(WorkSample sample,double now,ActionDirector queue){
            bool baseline=now<lastSuccess||now-lastSuccess>=Lifetime;
            if(baseline){Clear();queue.Clear();}
            expired.Clear();
            foreach(var pair in seen)if(pair.Value<=now)expired.Add(pair.Key);
            foreach(var key in expired)seen.Remove(key);
            expired.Clear();
            bool pass=false,fail=false,slow=false;
            foreach(var result in sample.ends){
                bool fresh=!baseline&&!seen.ContainsKey(result.Key);
                seen[result.Key]=now+Lifetime;
                if(!fresh)continue;
                if(result.Value==Pose.Failure)fail=true;
                else{pass=true;slow|=sample.slow.Contains(result.Key);}
            }
            if(fail)queue.Enqueue(Pose.Failure);
            if(pass)queue.Enqueue(Pose.Success,slow);
            lastSuccess=now;
        }
    }
}
