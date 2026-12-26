using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;

internal static class Smoke {
    [STAThread] public static int Main(){
        try {
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixture-"+Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("CODEX_HOME",dir);
            Environment.SetEnvironmentVariable("WHALEPET_CODEX",null);
            Whale.CheckRelease(dir);
            Console.WriteLine("PASS 资源、画板、壁纸命令、听写组合键、消息权限与跳转");
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e);return 1; }
    }
}

internal sealed partial class Whale {
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr cb,IntPtr ctx,IntPtr err);
    static void RequirePass(bool ok,string name){if(!ok)throw new InvalidOperationException(name);}
    internal static void CheckRelease(string dir){
        var release=Assembly.ReflectionOnlyLoad(File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\dist\鲸鱼娘桌宠.exe")));
        var images=new[]{"swim","jump","wave","speaker","poses","work","flurry","fish","rice"};
        RequirePass(release.GetName().Version.ToString()==Version,"Version");
        RequirePass(release.GetManifestResourceNames().OrderBy(x=>x).SequenceEqual(images.Select(x=>x+".png").OrderBy(x=>x)),"Assets");
        var assembly=typeof(Whale).Assembly;
        foreach(var id in images){
            using(var s=assembly.GetManifestResourceStream(id+".png"))
            using(var image=System.Drawing.Image.FromStream(s,true,true))
                RequirePass(image.Width>=190&&image.Height>=190,id);
        }
        var p=new GoalBoard.Project{Name="demo",Levels=new[]{"阶段","步骤"}};
        var root=p.Append(null,"plan");
        var child=p.Append(root,"item");
        RequirePass(!p.Done(root),"Initial goal");
        p.SetDone(child,true);
        RequirePass(p.Done(root)&&p.Done(child),"Propagate goal");
        p.SetDone(child,false);
        RequirePass(!p.Done(root),"Undo goal");
        foreach(var save in new[]{false,true}){
            var command=WallpaperService.Command(dir,save);
            RequirePass(command.Arguments==(save?"favorite":"next")&&!command.UseShellExecute &&
                command.FileName==Path.Combine(dir,"每日壁纸.exe"),"Wallpaper arguments");
        }
        RequirePass(WallpaperService.Message(6,true).Contains("收藏过"),"Duplicate favorite");
        var chord=VoiceChord();
        RequirePass(chord.Select(k=>(int)k.key).SequenceEqual(new[]{162,91,160,160,91,162}) &&
            chord.Take(3).All(k=>(k.flags&2)==0)&&chord.Skip(3).All(k=>(k.flags&2)==2),"Voice chord");
        RequirePass(VoiceRelease(chord,2).Length==2,"Partial shortcut");
        home=dir; // No read of a real profile. All thread rows below are synthetic.
        var dbPath=Path.Combine(dir,"state_5.sqlite");
        Directory.CreateDirectory(dir);
        try {
            IntPtr h;
            RequirePass(sqlite3_open_v2(Encoding.UTF8.GetBytes(dbPath+"\0"),out h,6,IntPtr.Zero)==0,"Fixture open");
            var id=Guid.NewGuid().ToString();
            try {
                string sql=@"CREATE TABLE threads(id TEXT,name TEXT,title TEXT,recency_at_ms INTEGER,recency_at INTEGER,updated_at_ms INTEGER,updated_at INTEGER,archived INTEGER DEFAULT 0,thread_source TEXT,attached_thread_parent_id TEXT,agent_path TEXT,cwd TEXT DEFAULT 'sample',creator_user_id TEXT DEFAULT 'a',creator_account_id TEXT DEFAULT 'a');
                  CREATE TABLE thread_read_receipts(thread_id TEXT,first_unread_turn TEXT);
                  INSERT INTO threads(id,title,updated_at) VALUES('"+id+@"','one',5),('"+Guid.NewGuid()+@"','two',4),('invalid','bad',3);
                  INSERT INTO threads(id,cwd,updated_at) VALUES('"+Guid.NewGuid()+@"','private',10);
                  INSERT INTO threads(id,creator_account_id,updated_at) VALUES('"+Guid.NewGuid()+@"','other',2);
                  INSERT INTO thread_read_receipts VALUES('"+id+"','pending');";
                RequirePass(sqlite3_exec(h,Encoding.UTF8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)==0,"Fixture insert");
            } finally { sqlite3_close(h); }
            RequirePass(ReadEntries(true)==null,"Disabled by default");
            Environment.SetEnvironmentVariable("WHALEPET_CODEX","1");
            var entries=ReadEntries(true);
            RequirePass(entries!=null&&entries.Count==2&&entries[0].id==id,"Inbox scope");
            RequirePass(entries.Count(x=>x.unread)==1&&entries[0].unread&&entries[0].Url=="codex://threads/"+id,"Unread and route");
            Environment.SetEnvironmentVariable("WHALEPET_CODEX",null);
            RequirePass(ReadEntries()==null,"No cached titles after opt-out");
        } finally {
            if(File.Exists(dbPath))File.Delete(dbPath);
            Directory.Delete(dir,false);
        }
    }
}
