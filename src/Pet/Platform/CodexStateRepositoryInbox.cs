using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Net;
using System.Runtime.InteropServices;
using Shape=System.Windows.Shapes;

using System.Collections.Generic;
internal sealed partial class Whale {
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    static string Col(IntPtr q,int n){return Marshal.PtrToStringUni(sqlite3_column_text16(q,n))??"";}
    static readonly SqliteReadOnlyClient.Cache<List<Entry>> inboxCache=new SqliteReadOnlyClient.Cache<List<Entry>>();
    static List<Entry> ReadEntries(bool fresh=false){return inboxCache.Read(fresh,QueryInbox,12,Path.Combine(home,"state_5.sqlite"));}
    static long SafeStamp(string raw){long stamp;return long.TryParse(raw,NumberStyles.Integer,CultureInfo.InvariantCulture,out stamp)?stamp:0;}
    static List<Entry> QueryInbox(){
        IntPtr db=IntPtr.Zero,q=IntPtr.Zero;
        try{
            var path=Path.Combine(home,"state_5.sqlite");
            if(!SqliteReadOnlyClient.Open(path,out db))return null;

            const string sql=@"WITH recent AS (
 SELECT t.id,substr(coalesce(nullif(trim(t.name),''),nullif(trim(t.title),''),'未命名对话'),1,90) AS label,
        coalesce(nullif(t.recency_at_ms,0),nullif(t.recency_at,0)*1000,t.updated_at_ms,t.updated_at*1000) AS stamp,
        r.first_unread_turn IS NOT NULL AS unread
 FROM threads t
"+AccountScopeResolver.Join+@"
 LEFT JOIN thread_read_receipts r ON t.id=r.thread_id
 WHERE t.archived=0 AND t.thread_source IS NOT 'guardian_review'
   AND t.attached_thread_parent_id IS NULL AND t.agent_path IS NULL AND t.cwd NOT LIKE '%private%' AND t.cwd NOT LIKE '%私人%'
 )
 SELECT id,label,strftime('%m-%d %H:%M',stamp/1000,'unixepoch','localtime'),unread,stamp
 FROM recent ORDER BY stamp DESC,id LIMIT 20";
            if(sqlite3_prepare16_v2(db,sql,-1,out q,IntPtr.Zero)!=0)return null;
            var rows=new List<Entry>();int rc;
            while((rc=sqlite3_step(q))==100){
                Guid id;if(!Guid.TryParseExact(Col(q,0),"D",out id))continue;
                rows.Add(new Entry{id=id.ToString(),title=Col(q,1).Replace('\n',' ').Replace('\r',' '),time=Col(q,2),
                  unread=Col(q,3)=="1",stamp=SafeStamp(Col(q,4))});
            }
            return rc==101?rows:null;
        }catch{return null;}finally{if(q!=IntPtr.Zero)sqlite3_finalize(q);if(db!=IntPtr.Zero)sqlite3_close(db);}
    }
}
