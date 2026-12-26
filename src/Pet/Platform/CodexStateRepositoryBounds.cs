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

internal sealed partial class Whale {
    static readonly SqliteReadOnlyClient.Cache<double[]> boundsCache=new SqliteReadOnlyClient.Cache<double[]>();
    static double[] Location(bool fresh=false){return boundsCache.Read(fresh,ReadBounds,3,file);}
    static double[] ReadBounds(){
        IntPtr db=IntPtr.Zero,q=IntPtr.Zero;
        try{
            if(!SqliteReadOnlyClient.Open(file,out db))return null;
            const string sql="SELECT b.value,o.value FROM settings b,settings o WHERE b.scope='global' AND b.key='electron-avatar-overlay-bounds' AND o.scope='global' AND o.key='electron-avatar-overlay-open'";
            if(sqlite3_prepare16_v2(db,sql,-1,out q,IntPtr.Zero)!=0||sqlite3_step(q)!=100)return null;
            string json=Marshal.PtrToStringUni(sqlite3_column_text16(q,0));
            string show=Marshal.PtrToStringUni(sqlite3_column_text16(q,1));
            var obj=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,object>>(json);
            if(obj==null||!obj.ContainsKey("x")||!obj.ContainsKey("y")||obj["x"]==null||obj["y"]==null||(show!="true"&&show!="false"))return null;
            double x=Convert.ToDouble(obj["x"],CultureInfo.InvariantCulture),y=Convert.ToDouble(obj["y"],CultureInfo.InvariantCulture);
            if(!(Math.Abs(x)<100000&&Math.Abs(y)<100000))return null;
            return new[]{x,y,show=="true"?1d:0d};
        }catch{return null;}finally{if(q!=IntPtr.Zero)sqlite3_finalize(q);if(db!=IntPtr.Zero)sqlite3_close(db);}
    }
}
