using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Nest {
    // Direct local read only. No Observer HTTP requests, credentials, prompts or project names.
    internal sealed partial class AntiActivity {
        const string Library="winsqlite3.dll";
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_open_v2(byte[] file,out IntPtr db,int flags,IntPtr vfs);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int bytes,out IntPtr statement,IntPtr tail);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_step(IntPtr statement);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern long sqlite3_column_int64(IntPtr statement,int i);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr sqlite3_column_text16(IntPtr statement,int i);
        static string Text(IntPtr s,int i){return Marshal.PtrToStringUni(sqlite3_column_text16(s,i))??"";}
        static void Rows(IntPtr db,string sql,Action<IntPtr> row){
            IntPtr s=IntPtr.Zero;
            try{
                if(sqlite3_prepare16_v2(db,sql,-1,out s,IntPtr.Zero)!=0)throw new InvalidDataException();
                int code;
                while((code=sqlite3_step(s))==100)if(row!=null)row(s);
                if(code!=101)throw new InvalidDataException();
            }finally{if(s!=IntPtr.Zero)sqlite3_finalize(s);}
        }

        sealed class Summary {
            internal DateTime Time;
            internal string Status,Id,Session,Source,Root;
            internal string Key {get{return Session+"."+Start;}}
            internal bool Wait,Children;
            internal long Count,Start;
            internal bool Active {get{return Status=="CASCADE_RUN_STATUS_RUNNING"||Status=="CASCADE_RUN_STATUS_BUSY"||
                (Wait&&Status=="CASCADE_RUN_STATUS_IDLE");}}
        }
        // Rowids can change when the client rewrites a summary. Keep a local correlation
        // token for the same conversation and user turn, never its GUID in the work signal.
        static string Token(Guid id,bool cli){
            ulong n=14695981039346656037UL;
            foreach(byte b in id.ToByteArray())n=unchecked((n^b)*1099511628211UL);
            return (cli?"ac.":"ag.")+n.ToString("x16");
        }
        static List<Summary> Query(IntPtr db,string root,bool cli){
            var results=new List<Summary>();
            var cols=new HashSet<string>();
            Rows(db,"PRAGMA table_info(conversation_summaries)",s=>cols.Add(Text(s,1)));
            // Scan only top-level metadata in the freshness window. Many newer idle
            // summaries must never displace an older active conversation.
            string wait=cols.Contains("has_waiting_steps")?"has_waiting_steps":"0";
            string query=@"SELECT conversation_id,status,last_modified_time,step_count,last_user_input_step_index,
                       not_fully_idle,"+wait+@"
                FROM conversation_summaries
                WHERE parent_conversation_id='' AND nesting_depth=0 AND killed=0 AND status<>'' "
                +(cols.Contains("non_top_level")?" AND non_top_level=0 ":"")
                +(cols.Contains("spawner_conversation_id")?" AND spawner_conversation_id='' ":"")
                +@" AND (julianday(last_modified_time)>=julianday('now','-1 day')
                      OR (julianday(last_modified_time) IS NULL AND
                          (status IN ('CASCADE_RUN_STATUS_RUNNING','CASCADE_RUN_STATUS_BUSY')
                           OR not_fully_idle<>0 OR "+wait+"<>0)))";
            Rows(db,query,s=>{
                Guid id;DateTimeOffset stamp;
                if(!Guid.TryParseExact(Text(s,0),"D",out id)||
                   !DateTimeOffset.TryParse(Text(s,2),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out stamp)){
                    // A malformed sibling is an incomplete sample, not a reason to drop healthy jobs.
                    results.Add(null);return;
                }
                long start=sqlite3_column_int64(s,4);
                results.Add(new Summary{
                    Root=root,Id=id.ToString("D"),Status=Text(s,1),Time=stamp.UtcDateTime,
                    Count=sqlite3_column_int64(s,3),Start=start,Session=Token(id,cli),
                    Children=sqlite3_column_int64(s,5)!=0,Wait=sqlite3_column_int64(s,6)!=0,
                    Source=cli?"AG 命令行":"AG 桌面端"
                });
            });
            return results;
        }
        static List<Summary> Summaries(string root,bool cli){
            var file=Path.Combine(root,"conversation_summaries.db");
            try{File.GetAttributes(file);}
            catch(FileNotFoundException){return null;}
            catch(DirectoryNotFoundException){return null;}
            var wal=new FileInfo(file+"-wal");
            bool cold=!wal.Exists||wal.Length==0;
            if((!cold&&!File.Exists(file+"-shm"))||File.Exists(file+"-journal"))throw new IOException();
            // SQLite can create a coordination file even with OPEN_READONLY. Use immutable only
            // while there is no live WAL, and discard the sample if a writer appeared mid-query.
            var writeTime=File.GetLastWriteTimeUtc(file);
            string uri=new Uri(file).AbsoluteUri+"?mode=ro"+(cold?"&immutable=1":"");
            IntPtr db=IntPtr.Zero;
            List<Summary> results;
            try{
                if(sqlite3_open_v2(Encoding.UTF8.GetBytes(uri+"\0"),out db,0x41,IntPtr.Zero)!=0)throw new IOException();
                Rows(db,"PRAGMA query_only=ON",null);
                Rows(db,"PRAGMA trusted_schema=OFF",null);
                results=Query(db,root,cli);
            }finally{if(db!=IntPtr.Zero)sqlite3_close_v2(db);}
            wal.Refresh();
            if(!File.Exists(file)||File.Exists(file+"-journal")||cold==(wal.Exists&&wal.Length!=0)||
               (cold&&File.GetLastWriteTimeUtc(file)!=writeTime))throw new IOException();
            return results;
        }

        // The last newline-terminated step alone can confirm a final answer. Read a bounded byte
        // buffer. Skip arbitrary content, tool arguments and nested strings without decoding them.
        sealed class Step {
            internal int Index=-1;
            internal string Type="",Status="";
            internal bool Tools,Question;
        }
        sealed class Metadata {
            readonly byte[] data;
            int p;
            Metadata(byte[] b,int i){data=b;p=i;}
            bool Take(char c){
                while(p<data.Length&&data[p]<=32)p++;
                if(p>=data.Length||data[p]!=c)return false;
                p++;return true;
            }
            void Need(char c){if(!Take(c))throw new InvalidDataException();}
            string Word(bool decode){
                Need('"');int start=p;
                while(p<data.Length){
                    byte c=data[p++];
                    if(c=='\\'){p++;decode=false;}
                    else if(c=='"')return decode&&p-start<=64?Encoding.ASCII.GetString(data,start,p-start-1):"";
                }
                throw new InvalidDataException();
            }
            void Skip(){
                // Ignore whole JSON values. Strings are never searched for status words.
                int depth=0,orig=p;
                while(p<data.Length){
                    byte c=data[p];
                    if(c=='"'){Word(false);if(depth==0)return;continue;}
                    if(depth==0&&(c==','||c=='}'||c==']'))break;
                    if(c=='{'||c=='[')depth++;
                    if(c=='}'||c==']')depth--;
                    p++;
                }
                if(orig==p||depth!=0)throw new InvalidDataException();
            }
            int Number(){
                int n=0,len=0;
                while(p<data.Length&&data[p]<=32)p++;
                while(p<data.Length&&data[p]>='0'&&data[p]<='9'){
                    if(++len>9)throw new InvalidDataException();
                    n=n*10+data[p++]-'0';
                }
                if(len==0)throw new InvalidDataException();
                return n;
            }
            void Fields(Step step,bool tool){
                Need('{');if(Take('}'))return;
                do{
                    string k=Word(true);Need(':');
                    if(tool){
                        if(k=="name")step.Question|=Word(true)=="ask_question";
                        else Skip();
                    }else if(k=="step_index")step.Index=Number();
                    else if(k=="type")step.Type=Word(true);
                    else if(k=="status")step.Status=Word(true);
                    else if(k=="tool_calls"){
                        Need('[');if(Take(']'))continue;
                        step.Tools=true;
                        do{Fields(step,true);}while(Take(','));
                        Need(']');
                    }else Skip();
                }while(Take(','));
                Need('}');
            }
            internal static Step Last(byte[] b,bool cut){
                int n=b.Length;
                if(n<2||b[n-1]!='\n')return null;
                int start=n-2;
                while(start>0&&b[start-1]!='\n')start--;
                if(cut&&start==0)return null;
                try{
                    var parser=new Metadata(b,start);var step=new Step();
                    parser.Fields(step,false);
                    while(parser.p<b.Length&&b[parser.p]<=32)parser.p++;
                    return parser.p==b.Length&&step.Index>=0?step:null;
                }catch(InvalidDataException){return null;}
            }
        }
        static Step Latest(Summary r){
            string path=Path.Combine(r.Root,"brain",r.Id,".system_generated","logs","transcript.jsonl");
            try{
                using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    long length=f.Length;
                    var buffer=new byte[(int)Math.Min(131072L,length)];
                    f.Position=length-buffer.Length;
                    int filled=0;
                    while(filled<buffer.Length){
                        int n=f.Read(buffer,filled,buffer.Length-filled);
                        if(n==0)return null;
                        filled+=n;
                    }
                    return length==f.Length?Metadata.Last(buffer,length>buffer.Length):null;
                }
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
        static JobState Decode(Summary r,Step last){
            bool current=last!=null&&last.Index+1==r.Count&&last.Index>r.Start;
            if(r.Active){
                if(r.Wait||current&&last.Type=="PLANNER_RESPONSE"&&last.Status=="DONE"&&last.Question)
                    return JobState.Waiting;
                return JobState.Running;
            }
            if(r.Status=="CASCADE_RUN_STATUS_CANCELED")return JobState.Cancelled;
            if(r.Status=="CASCADE_RUN_STATUS_FAILED"||r.Status=="CASCADE_RUN_STATUS_ERROR")return JobState.Failed;
            if(r.Status!="CASCADE_RUN_STATUS_IDLE"||r.Children||r.Wait||!current)return JobState.Unknown;
            if(last.Status=="CANCELED"||last.Status=="CANCELLED")return JobState.Cancelled;
            if(last.Type=="ERROR_MESSAGE"||last.Type=="PLANNER_RESPONSE"&&last.Status=="ERROR")return JobState.Failed;
            if(last.Type=="PLANNER_RESPONSE"&&last.Status=="DONE"&&!last.Tools)return JobState.Done;
            return JobState.Unknown;
        }
        readonly WorkBatch batch=new WorkBatch();
        // A vanished row or source is not a completion. Retain just its token and
        // original expiry; a missing row cannot renew itself on successive polls.
        readonly Dictionary<string,DateTime> pending=new Dictionary<string,DateTime>();
        WorkSignal Sample(Func<bool,List<Summary>> read,Func<Summary,Step> latest,DateTime now){
            var signals=new List<WorkSignal>();
            Summary newest=null;
            var settling=new List<Summary>();
            bool incomplete=false;
            for(int i=0;i<2;i++){
                List<Summary> rows;
                try{rows=read(i==1);}
                catch(Exception){incomplete=true;continue;}
                if(rows==null)continue;
                foreach(var r in rows){
                    if(r==null||r.Time>now.AddSeconds(10)){incomplete=true;continue;}
                    bool fresh=now-r.Time<=TimeSpan.FromMinutes(45);
                    if(r.Active){
                        if(!fresh)continue;
                        var action=Decode(r,r.Wait?null:latest(r));
                        signals.Add(new WorkSignal(action,r.Time,r.Key,r.Source));
                        pending[r.Session]=r.Time.AddMinutes(45);
                    }else{
                        if(fresh&&r.Children&&r.Status=="CASCADE_RUN_STATUS_IDLE"){
                            pending[r.Session]=r.Time.AddMinutes(45);
                            continue;
                        }
                        if(pending.ContainsKey(r.Session))settling.Add(r);
                        if(newest==null||r.Time>newest.Time)newest=r;
                    }
                }
            }
            // An older busy row can switch to IDLE before its last step is committed.
            // Confirm only previously observed tasks plus the newest result, never every idle log.
            var confirmed=JobState.Unknown;
            if(pending.Count>0){
                var expired=new List<string>();
                foreach(var entry in pending)if(now>entry.Value)expired.Add(entry.Key);
                foreach(var token in expired)pending.Remove(token);
                if(signals.Count==0&&!incomplete)foreach(var r in settling){
                    DateTime until;
                    if(!pending.TryGetValue(r.Session,out until)||r.Time.AddMinutes(45)<until)continue;
                    var result=Decode(r,r.Status=="CASCADE_RUN_STATUS_IDLE"?latest(r):null);
                    if(result==JobState.Unknown)continue;
                    pending.Remove(r.Session);
                    if(r==newest)confirmed=result;
                }
                if(signals.Count==0&&pending.Count>0)incomplete=true;
            }
            if(signals.Count==0&&!incomplete&&newest!=null){
                var state=confirmed!=JobState.Unknown?confirmed:
                    Decode(newest,newest.Status=="CASCADE_RUN_STATUS_IDLE"?latest(newest):null);
                if(state!=JobState.Unknown)
                    signals.Add(new WorkSignal(state,newest.Time,newest.Key+"."+newest.Count,newest.Source));
            }
            return batch.Select(signals,now,incomplete,incomplete?"AG 工作记录待确认":
                newest==null?"暂无近期 AG 任务":"AG 暂无明确结果");
        }
        internal WorkSignal Read(){
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Sample(cli=>Summaries(Path.Combine(home,".gemini",cli?"antigravity-cli":"antigravity"),cli),
                Latest,DateTime.UtcNow);
        }

        internal static void SelfTest(){
            Func<string,Step> parse=json=>Metadata.Last(Encoding.UTF8.GetBytes(json+"\n"),false);
            const string head=@"{""step_index"":9,""type"":""PLANNER_RESPONSE"",""status"":""DONE"",";
            var final=parse(head+@"""content"":""\""tool_calls\"":[], { }""}");
            var question=parse(head+@"""tool_calls"":[{""name"":""ask_question"",""args"":{""x"":[{""q"":""yes""}]}}]}");
            var call=parse(head+@"""tool_calls"":[{""name"":""run_command"",""args"":{""name"":""ask_question""}}]}");
            var r=new Summary{Count=10,Start=4,Status="CASCADE_RUN_STATUS_IDLE"};
            if(Decode(r,final)!=JobState.Done||Decode(r,call)!=JobState.Unknown||Decode(r,null)!=JobState.Unknown||
               Decode(r,parse(@"{""step_index"":9,""type"":""GENERIC"",""status"":""ERROR""}"))!=JobState.Unknown||
               Decode(r,parse(@"{""step_index"":9,""type"":""PLANNER_RESPONSE"",""status"":""CANCELED""}"))!=JobState.Cancelled||
               Decode(r,parse(@"{""step_index"":9,""type"":""ERROR_MESSAGE"",""status"":""DONE""}"))!=JobState.Failed||
               Metadata.Last(Encoding.UTF8.GetBytes(head),false)!=null)
                throw new InvalidOperationException("Antigravity terminal metadata");
            r.Count++;if(Decode(r,final)!=JobState.Unknown)throw new InvalidOperationException("Antigravity stale turn");
            r.Count--;r.Status="CASCADE_RUN_STATUS_RUNNING";
            if(Decode(r,question)!=JobState.Waiting||Decode(r,call)!=JobState.Running||Decode(r,final)!=JobState.Running)
                throw new InvalidOperationException("Antigravity active turn");
            r.Wait=true;
            if(Decode(r,null)!=JobState.Waiting)throw new InvalidOperationException("Antigravity waiting flag");
        }
    }
}
