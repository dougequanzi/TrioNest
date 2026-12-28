using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Nest {
    // Windows Codex stores normalized turn metadata separately from the transcript.
    // Fetch only five integers. Do not open rollouts, decode item_json, or read messages.
    internal sealed partial class CodexActivity {
        const string Source="Codex 回合";
        const string History="thread_history_", Threads="state_", Suffix=".sqlite";

        // Compare complete decimal suffixes, not dates or filename order. Never fall back to a
        // lower-numbered DB on schema failure: it can still contain a plausible old running turn.
        static string Newest(IEnumerable<string> paths,string prefix){
            string selected=null,highest=null;
            foreach(string path in paths){
                string name=Path.GetFileName(path);
                int size=name.Length-prefix.Length-Suffix.Length;
                if(size<1||!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||
                   !name.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase))continue;
                string digits=name.Substring(prefix.Length,size);
                int i=0;
                while(i<size&&digits[i]>='0'&&digits[i]<='9')i++;
                if(i!=size)continue;
                // Avoid integer overflow. Canonical spellings win a tie (10 before 010).
                string n=digits.TrimStart('0');
                if(highest==null||n.Length>highest.Length||
                   n.Length==highest.Length&&String.CompareOrdinal(n,highest)>0||
                   n==highest&&name.Length<Path.GetFileName(selected).Length){
                    highest=n;selected=path;
                }
            }
            return selected;
        }
        static string Discover(string root,string prefix){
            return Newest(Directory.EnumerateFiles(root,prefix+"*"+Suffix,SearchOption.TopDirectoryOnly),prefix);
        }
        static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        const int Row=100,Done=101;
        // Enumerate the history index, not the desktop sidebar. A live conversation can be
        // absent from desk.threads. Only accept such a row with both root and user-item evidence.
        // An explicit archive, attachment or noninteractive source is never overridden.
        const string Indexed=@"SELECT t.rowid,
       CASE t.status WHEN 'inProgress' THEN 1 WHEN 'completed' THEN 2
                     WHEN 'interrupted' THEN 3 WHEN 'failed' THEN 4 ELSE 0 END,
       t.started_at, t.completed_at,
       CASE WHEN t.status='inProgress' THEN (
              SELECT i.created_at_ms FROM thread_items i
              WHERE i.thread_id=t.thread_id AND i.turn_id=t.turn_id
              ORDER BY i.rollout_ordinal DESC LIMIT 1) END
FROM (SELECT DISTINCT thread_id FROM thread_turns) h
CROSS JOIN thread_turns t
LEFT JOIN desk.threads d ON d.id=t.thread_id
WHERE t.rowid=(SELECT s.rowid FROM thread_turns s
               WHERE s.thread_id=h.thread_id
                 AND (s.root_turn_id IS NULL OR s.root_turn_id=s.turn_id)
               ORDER BY s.rollout_ordinal DESC LIMIT 1)
  AND (t.status='inProgress' OR t.completed_at>=strftime('%s','now')-86400)
  AND ((d.archived=0 AND d.attached_thread_parent_id IS NULL
        AND d.source IN ('cli','vscode','{""custom"":""atlas""}','{""custom"":""chatgpt""}'))";
        const string Query=Indexed+@"
    OR (d.id IS NULL AND t.root_turn_id=t.turn_id
        AND t.first_user_item_id IS NOT NULL AND t.first_user_item_id<>''
        AND EXISTS (SELECT 1 FROM thread_items u
                    WHERE u.thread_id=t.thread_id AND u.turn_id=t.turn_id
                      AND u.item_id=t.first_user_item_id AND u.item_type='userMessage')))";
        const string IndexedOnly=Indexed+")";

        readonly WorkBatch batch=new WorkBatch();
        WorkSignal Sample(IntPtr db,DateTime now,Func<bool> stable=null){
            var signals=new List<WorkSignal>();
            IntPtr s=IntPtr.Zero;
            try{
                int rc=sqlite3_prepare16_v2(db,Query,-1,out s,IntPtr.Zero);
                // Older histories lack the optional first-user-item metadata. In that case
                // only known interactive threads qualify, from this same pair of databases.
                if(rc==1)rc=sqlite3_prepare16_v2(db,IndexedOnly,-1,out s,IntPtr.Zero);
                Check(rc);
                while((rc=sqlite3_step(s))==Row){
                    var v=Normalize(sqlite3_column_int64(s,0),(int)sqlite3_column_int64(s,1),sqlite3_column_int64(s,2),
                                    sqlite3_column_int64(s,3),sqlite3_column_int64(s,4),now);
                    if(v!=null)signals.Add(v);
                }
                if(rc!=Done)Check(rc);
            }finally{if(s!=IntPtr.Zero)sqlite3_finalize(s);}
            if(stable!=null&&!stable())return WorkSignal.Unknown("回合记录更新中");
            return batch.Select(signals,now,false,"暂无近期回合");
        }

        static WorkSignal Normalize(long row,int code,long start,long end,long lastMs,DateTime now){
            long stamp=start;
            JobState state;
            switch(code){
                case 1:
                    if(end!=0)return null;
                    state=JobState.Running;stamp=Math.Max(start,lastMs/1000);break;
                case 2:state=JobState.Done;stamp=end;break;
                case 3:state=JobState.Cancelled;stamp=end;break;
                case 4:state=JobState.Failed;stamp=end;break;
                default:return null;
            }
            if(row<1||start<1||stamp<start||stamp>253402300799L)return null;
            DateTime when=Epoch.AddSeconds(stamp);
            if(when>now.AddSeconds(5)||now-when>(code==1?TimeSpan.FromMinutes(45):TimeSpan.FromHours(24)))return null;
            // The numeric key is local only. Progress timestamps can advance without replaying a greeting.
            string key=string.Format(CultureInfo.InvariantCulture,"c.{0}.{1}.{2}",row,start,code);
            return new WorkSignal(state,when,key,Source);
        }
        // Even an OPEN_READONLY connection can initialize coordination files on
        // a quiet WAL database. Preserve live WAL visibility and freeze only cold
        // files. The main DB and its attachment may be in different modes.
        sealed class SourceFile {
            readonly string path;
            readonly DateTime written;
            readonly bool cold;
            internal readonly string UriText;
            internal SourceFile(string file){
                path=file;
                written=File.GetLastWriteTimeUtc(path);
                var wal=new FileInfo(path+"-wal");
                cold=!wal.Exists||wal.Length==0;
                UriText=new Uri(path).AbsoluteUri+"?mode=ro"+(cold?"&immutable=1":"");
            }
            internal bool Stable(){
                if(!File.Exists(path)||File.Exists(path+"-journal"))return false;
                var wal=new FileInfo(path+"-wal");
                bool live=wal.Exists&&wal.Length>0;
                if(cold==live||live&&!File.Exists(path+"-shm"))return false;
                return File.GetLastWriteTimeUtc(path)==written;
            }
        }
        internal WorkSignal Read(){
            IntPtr db=IntPtr.Zero;
            try{
                string root=Environment.GetEnvironmentVariable("CODEX_HOME");
                if(string.IsNullOrWhiteSpace(root))root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
                if(!Path.IsPathRooted(root)||root.StartsWith(@"\\",StringComparison.Ordinal))return WorkSignal.Unknown("未找到本机 Codex");
                if(!Directory.Exists(root))return WorkSignal.Unknown("未找到本机 Codex");
                string history=Discover(root,History),state=Discover(root,Threads);
                if(history==null||state==null)return WorkSignal.Unknown("未找到 Codex 回合库");
                if(((File.GetAttributes(history)|File.GetAttributes(state))&FileAttributes.ReparsePoint)!=0)
                    return WorkSignal.Unknown("回合库不是本机普通文件");
                var a=new SourceFile(history);
                var b=new SourceFile(state);
                if(!a.Stable()||!b.Stable())return WorkSignal.Unknown("暂无回合状态");
                // SQLITE_OPEN_READONLY | SQLITE_OPEN_URI. The attachment is independently read-only.
                Check(sqlite3_open_v2(Encoding.UTF8.GetBytes(a.UriText+"\0"),out db,0x41,IntPtr.Zero));
                Check(sqlite3_busy_timeout(db,30));
                Run(db,"PRAGMA query_only=ON",null);
                Run(db,"PRAGMA trusted_schema=OFF",null);
                Run(db,"ATTACH DATABASE ? AS desk",b.UriText);
                if(sqlite3_db_readonly(db,"main")!=1||sqlite3_db_readonly(db,"desk")!=1)
                    return WorkSignal.Unknown("回合记录不可用");
                return Sample(db,DateTime.UtcNow,()=>a.Stable()&&b.Stable()&&
                    history==Discover(root,History)&&state==Discover(root,Threads));
            }catch(InvalidDataException){return WorkSignal.Unknown("Codex 回合库结构不兼容");}
            catch(Exception){return WorkSignal.Unknown("回合记录不可用");}
            finally{if(db!=IntPtr.Zero)sqlite3_close_v2(db);}
        }
        static void Check(int result){
            // SQLITE_ERROR (including missing schema), CORRUPT, SCHEMA, NOTADB.
            if(result==1||result==11||result==17||result==26)throw new InvalidDataException();
            if(result!=0)throw new InvalidOperationException();
        }
        static void Run(IntPtr db,string sql,string arg){
            IntPtr s=IntPtr.Zero;
            try{
                Check(sqlite3_prepare16_v2(db,sql,-1,out s,IntPtr.Zero));
                if(arg!=null)Check(sqlite3_bind_text16(s,1,arg,-1,new IntPtr(-1)));
                int rc=sqlite3_step(s);
                if(rc!=Done)Check(rc);
            }finally{if(s!=IntPtr.Zero)sqlite3_finalize(s);}
        }
        const string Lib="winsqlite3.dll";
        const CallingConvention C=CallingConvention.Cdecl;
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern int sqlite3_open_v2(byte[] uri,out IntPtr db,int flags,IntPtr vfs);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern int sqlite3_db_readonly(IntPtr db,string schema);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int bytes,out IntPtr s,IntPtr tail);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int sqlite3_bind_text16(IntPtr s,int index,string text,int bytes,IntPtr destructor);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern int sqlite3_step(IntPtr s);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern long sqlite3_column_int64(IntPtr s,int col);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern int sqlite3_finalize(IntPtr s);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Lib,CallingConvention=C)] static extern int sqlite3_close_v2(IntPtr db);

        internal static void SelfTest(){
            string[] dbs={"state_10.sqlite","state_5.sqlite","state_9.sqlite","state_010.sqlite","state_-11.sqlite",
                          "state_.sqlite","state_44.sqlite-wal","state_44.sqlite.bak","state_11.sqlite-shm",
                          "state_12.old.sqlite","thread_history_2.sqlite","thread_history_101.sqlite","thread_history_99.sqlite"};
            if(Newest(dbs,Threads)!="state_10.sqlite"||Newest(dbs,History)!="thread_history_101.sqlite"||
               Newest(new[]{"state_1.sqlite.old","state_x.sqlite","state_ 8.sqlite"},Threads)!=null||
               Newest(new[]{"state_7.sqlite","state_99999999999999999999999.sqlite"},Threads)!="state_99999999999999999999999.sqlite")
                throw new InvalidDataException("Codex numbered database discovery");
            const long t=1800000000;
            var now=Epoch.AddSeconds(t);
            var run=Normalize(5,1,t-3600,0,(t-50)*1000,now);
            var again=Normalize(5,1,t-3600,0,(t-1)*1000,now);
            var ok=Normalize(7,2,t-25,t-4,0,now);
            var stop=Normalize(8,3,t-24,t-3,0,now);
            var fail=Normalize(9,4,t-20,t-1,0,now);
            if(run==null||again==null||run.Key!=again.Key||run.State!=JobState.Running||again.Utc!=now.AddSeconds(-1)||
                ok==null||ok.State!=JobState.Done||stop==null||stop.State!=JobState.Cancelled||fail==null||fail.State!=JobState.Failed||
                Normalize(1,5,t,0,0,now)!=null||Normalize(1,2,t,0,0,now)!=null||Normalize(1,1,t-4200,0,0,now)!=null||
                Normalize(1,1,t-10,t,0,now)!=null||Normalize(1,3,t-24,t+30,0,now)!=null||Normalize(1,4,t-90000,t-89900,0,now)!=null)
                throw new InvalidDataException("Codex turn adapter");
        }
    }
}
