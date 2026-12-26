using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed partial class Whale {
    sealed class WorkSample {
        public int busy,done,errors;
        public readonly HashSet<string> slow=new HashSet<string>();
        public string topic="";
        public long latestGood=long.MaxValue,latestBad=long.MaxValue,topicAge=long.MaxValue;
        public void Topic(string category,long age,bool current){
            long rank=age+(current?0:3600);
            if(category!=""&&rank<topicAge){topic=category;topicAge=rank;}
        }
        public Dictionary<string,Pose> ends=new Dictionary<string,Pose>();
        public void Add(string key,string status,bool last,long age,bool error,bool final){
            // Ignore abandoned "inProgress" records, including older turns in resumed chats.
            if(status=="inProgress"&&last&&age>=-60&&age<=1800)busy++;
            if(age>=0&&age<=3600){if(status=="completed"&&!error&&final){done++;latestGood=Math.Min(latestGood,age);}if(status=="failed"){errors++;latestBad=Math.Min(latestBad,age);}}
            if(age< -5||age>25||string.IsNullOrEmpty(key))return;
            if(status=="failed")ends[key]=Pose.Failure;
            if(status=="completed"&&!error&&final)ends[key]=Pose.Success;
        }
    }
    static class CodexStateRepository {
        static readonly SqliteReadOnlyClient.Cache<WorkSample> work=new SqliteReadOnlyClient.Cache<WorkSample>();
        static readonly SqliteReadOnlyClient.Cache<WorkSample> topical=new SqliteReadOnlyClient.Cache<WorkSample>();
        public static WorkSample Read(bool topics){
            return (topics?topical:work).Read(delegate{return QueryWork(topics);},12,
                Path.Combine(home,"state_5.sqlite"),Path.Combine(home,"thread_history_1.sqlite"));
        }
    }
    static WorkSample ReadWork(bool hour=false,bool topics=false){return CodexStateRepository.Read(hour&&topics);}
    static WorkSample QueryWork(bool topics){
        IntPtr db=IntPtr.Zero,q=IntPtr.Zero;
        try{
            string path=Path.Combine(home,"state_5.sqlite");
            string history=Path.Combine(home,"thread_history_1.sqlite");
            if(!File.Exists(history)||!SqliteReadOnlyClient.Open(path,out db))return null;

            string attach="ATTACH DATABASE '"+new Uri(history).AbsoluteUri.Replace("'","''")+"?mode=ro' AS h";
            if(sqlite3_prepare16_v2(db,attach,-1,out q,IntPtr.Zero)!=0||sqlite3_step(q)!=101)return null;
            sqlite3_finalize(q);q=IntPtr.Zero;
            // The previous turn can finish and be superseded in one polling interval.
            const string sql=@"SELECT t.id||'/'||tr.turn_id,tr.status,
  CASE WHEN tr.status='inProgress' THEN tr.rowid=(SELECT rowid FROM h.thread_turns v WHERE v.thread_id=t.id ORDER BY rollout_ordinal DESC,rowid DESC LIMIT 1) ELSE 0 END,
  CAST(strftime('%s','now') AS INTEGER)-CASE WHEN tr.status='inProgress' THEN max(tr.started_at,coalesce(t.updated_at,0)) ELSE tr.completed_at END,
  tr.error_json IS NOT NULL,tr.final_agent_item_id IS NOT NULL,coalesce(tr.completed_at-tr.started_at,0)
 FROM threads t
"+AccountScopeResolver.Join+@"
 JOIN h.thread_turns tr ON tr.thread_id=t.id AND (tr.status='inProgress' OR tr.completed_at>=CAST(strftime('%s','now') AS INTEGER)-3600)
 WHERE t.archived=0 AND t.thread_source IS NOT 'guardian_review'
   AND t.attached_thread_parent_id IS NULL AND t.agent_path IS NULL AND t.cwd NOT LIKE '%private%' AND t.cwd NOT LIKE '%私人%'
   AND tr.status IN ('inProgress','completed','failed')";
            string query=sql;
            if(topics){
                // SQLite returns a fixed local category only. No title enters the chat text or request.
                const string label="lower(substr(coalesce(nullif(trim(t.name),''),t.title,''),1,90))";
                const string kind=@",CASE
 WHEN @L LIKE '%桌宠%' OR @L LIKE '%鲸鱼娘%' THEN '桌宠'
 WHEN @L LIKE '%ppt%' OR @L LIKE '%幻灯片%' OR @L LIKE '%答辩%' THEN '演示'
 WHEN @L LIKE '%图表%' OR @L LIKE '%绘图%' OR @L LIKE '%可视化%' THEN '图表'
 WHEN @L LIKE '%论文%' OR @L LIKE '%文献%' THEN '论文'
 WHEN @L LIKE '%调试%' OR @L LIKE '%代码%' OR @L LIKE '%bug%' THEN '程序'
 WHEN @L LIKE '%复习%' OR @L LIKE '%备考%' OR @L LIKE '%学习%' THEN '学习'
 WHEN @L LIKE '%写作%' OR @L LIKE '%润色%' THEN '写作'
 ELSE '' END";
                query=query.Insert(query.IndexOf(" FROM threads t",StringComparison.Ordinal),kind.Replace("@L",label));
            }
            if(sqlite3_prepare16_v2(db,query,-1,out q,IntPtr.Zero)!=0)return null;
            var data=new WorkSample();int rc;
            while((rc=sqlite3_step(q))==100){
                long age;if(!long.TryParse(Col(q,3),out age))continue;
                string state=Col(q,1);bool last=Col(q,2)=="1",err=Col(q,4)=="1",final=Col(q,5)=="1";
                data.Add(Col(q,0),state,last,age,err,final);
                long elapsed;if(age<=25&&long.TryParse(Col(q,6),out elapsed)&&elapsed>=300)data.slow.Add(Col(q,0));
                if(topics&&age>=0&&((state=="inProgress"&&last&&age<=1800)||(state=="completed"&&!err&&final&&age<=3600)))
                    data.Topic(Col(q,7),age,state=="inProgress");
            }
            return rc==101?data:null;
        }catch{return null;}finally{if(q!=IntPtr.Zero)sqlite3_finalize(q);if(db!=IntPtr.Zero)sqlite3_close(db);}
    }
}
