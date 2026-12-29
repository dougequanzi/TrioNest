using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nest {
    // dsh writes Zstd frames containing JSONL events. Only read headers of turn, step and
    // approval events. Never deserialize messages, tool arguments, prompts or response bodies.
    internal sealed partial class DshActivity {
        const int MaxInput=768*1024, MaxOutput=24*1024*1024;
        static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        static readonly Regex Header=new Regex(
            "^\\{\"type\":\"(turn/start|turn/end|step/start|step/end|approval/asked|approval/decided)\",\"seq\":[0-9]+,\"time\":([0-9]{13}),\"data\":\\{",
            RegexOptions.CultureInvariant);
        static readonly Regex Reason=new Regex(
            "^\"turn\":[0-9]+,\"reason\":\\{\"kind\":\"([A-Za-z_-]+)\"(?:,\"reason\":\\{\"kind\":\"([A-Za-z_-]+)\")?",
            RegexOptions.CultureInvariant);

        sealed class Cursor {
            internal long Length;
            internal int Tail;
            internal bool Subagent,Unclear;
            internal int Waiting;
            internal WorkSignal Signal;
            internal Cursor Copy(){return (Cursor)MemberwiseClone();}
            internal void Event(string line,string source){
                if(Subagent)return;
                var head=Header.Match(line);
                if(!head.Success){Unclear=true;Signal=null;return;}
                long ms=Int64.Parse(head.Groups[2].Value,CultureInfo.InvariantCulture);
                DateTime utc=Epoch.AddMilliseconds(ms);
                string kind=head.Groups[1].Value;
                JobState state;
                switch(kind){
                    case "turn/start":Waiting=0;state=JobState.Running;break;
                    case "step/start":
                    case "step/end":
                        // A step boundary is not a turn result. An open approval takes precedence.
                        if(Waiting>0)return;
                        if(Signal!=null&&Signal.State==JobState.Running){
                            Signal=new WorkSignal(JobState.Running,utc,Signal.Key,source);
                            return;
                        }
                        if(kind=="step/end")return;
                        state=JobState.Running;break;
                    case "approval/asked":
                        if(Waiting++>0)return;
                        state=JobState.Waiting;break;
                    case "approval/decided":
                        if(Waiting<=0||--Waiting>0)return;
                        state=JobState.Running;break;
                    case "turn/end":
                        Waiting=0;
                        var end=Reason.Match(line.Substring(head.Length));
                        string why=end.Groups[1].Value,detail=end.Groups[2].Value;
                        if(why=="completed")state=JobState.Done;
                        else if(why=="interrupted"||why=="cancelled"||why=="canceled"||
                                (why=="aborted"&&detail=="user"))state=JobState.Cancelled;
                        else if(why=="error"||why=="failed"||(why=="aborted"&&(detail=="error"||detail=="failed")))
                            state=JobState.Failed;
                        else{Unclear=true;Signal=null;return;}
                        break;
                    default:return;
                }
                Unclear=false;
                Signal=new WorkSignal(state,utc,"d."+head.Groups[2].Value,source);
            }
        }
        static bool Is(byte[] line,int count,int start,string text){
            if(start+text.Length>count)return false;
            for(int i=0;i<text.Length;i++)if(line[start+i]!=text[i])return false;
            return true;
        }
        static void ProcessLine(byte[] line,int count,Cursor cursor,string source){
            const string session="{\"type\":\"session\",",depth=",\"delegationDepth\":";
            if(Is(line,count,0,session)){
                for(int i=session.Length-1;i+depth.Length<count;i++){
                    if(line[i]!=','||!Is(line,count,i,depth))continue;
                    var digit=line[i+depth.Length];
                    if(digit>='1'&&digit<='9'){cursor.Subagent=true;cursor.Signal=null;}
                    break;
                }
                return;
            }
            if(!Is(line,count,0,"{\"type\":\"")||cursor.Subagent)return;
            bool terminal=Is(line,count,9,"turn/end\"");
            if(!terminal&&!Is(line,count,9,"turn/start\"")&&!Is(line,count,9,"step/start\"")&&
                !Is(line,count,9,"step/end\"")&&!Is(line,count,9,"approval/asked\"")&&
                !Is(line,count,9,"approval/decided\""))return;
            int brace=Array.IndexOf<byte>(line,123,9,count-9);
            if(brace<0)return;
            // Only terminal events need a short reason code from the data object.
            int limit=terminal?Math.Min(count,brace+88):brace+1;
            cursor.Event(Encoding.ASCII.GetString(line,0,limit),source);
        }
        // Keep at most a small prefix of a line, even for a very large attached file.
        // Match only the top-level event prefix. Quoted JSON inside a message cannot trigger a cue.
        static void Metadata(Stream stream,Cursor cursor,string source){
            byte[] block=new byte[32768],prefix=new byte[512];
            int n,total=0,used=0;
            while((n=stream.Read(block,0,block.Length))!=0){
                if((total+=n)>MaxOutput)throw new InvalidDataException();
                for(int pos=0;pos<n;){
                    int end=Array.IndexOf<byte>(block,10,pos,n-pos);
                    int count=Math.Min((end<0?n:end)-pos,prefix.Length-used);
                    if(count>0){Buffer.BlockCopy(block,pos,prefix,used,count);used+=count;}
                    if(end<0)break;
                    ProcessLine(prefix,used,cursor,source);
                    used=0;pos=end+1;
                }
            }
            if(used!=0)throw new InvalidDataException();
        }
        static string Decoder(){
            // Do not search PATH or load any executable from a project/session directory.
            string program=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string drive=Path.GetPathRoot(Environment.SystemDirectory);
            return new[]{Path.Combine(drive,@"w64devkit\bin\zstd.exe"),
                Path.Combine(program,@"zstd\zstd.exe"),Path.Combine(program,@"Git\mingw64\bin\zstd.exe")}
                .FirstOrDefault(f=>Path.IsPathRooted(f)&&File.Exists(f));
        }
        static void Decode(string exe,byte[] compressed,Cursor result,string source){
            var info=new ProcessStartInfo(exe,"-dqc -M32MB"){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe),
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
            };
            using(var child=new Process{StartInfo=info})
                DecodePipes(child,compressed,result,source,1400);
        }
        static void DecodePipes(Process child,byte[] compressed,Cursor result,string source,int timeout){
            Task send=null,read=null;
            try{
                using(var job=new ChildJob(child)){
                    child.BeginErrorReadLine();
                    var input=child.StandardInput.BaseStream;
                    var output=child.StandardOutput.BaseStream;
                    send=ChildJob.Observe(Task.Run(delegate{
                        using(input)input.Write(compressed,0,compressed.Length);
                    }));
                    read=ChildJob.Observe(Task.Run(delegate{
                        using(output)Metadata(output,result,source);
                    }));
                    if(!child.WaitForExit(timeout))throw new TimeoutException();
                    if(!Task.WaitAll(new[]{send,read},250)||child.ExitCode!=0)throw new InvalidDataException();
                }
            }finally{
                // Closing the job unblocks both pipes. Bound the drain even when
                // only one task started, and leave the observer on any late fault.
                foreach(var pipe in new[]{send,read}){
                    if(pipe==null||pipe.IsCompleted)continue;
                    try{pipe.Wait(125);}catch(AggregateException){}
                }
            }
        }
        static byte[] Take(FileStream f,long pos,int count){
            f.Position=pos;
            byte[] data=new byte[count];
            int done=0;
            while(done<count){
                int n=f.Read(data,done,count-done);
                if(n<=0)throw new EndOfStreamException();
                done+=n;
            }
            return data;
        }
        // Cheap change detector for the previous append boundary. The stream can also be replaced.
        static int Marker(FileStream f,long pos){
            int h=17,n=(int)Math.Min(pos,48);
            foreach(byte b in Take(f,pos-n,n))h=unchecked(31*h+b);
            return h;
        }
        static int Frame(byte[] data,int from){
            for(int i=from;i+3<data.Length;i++)
                if(data[i]==0x28&&data[i+1]==0xb5&&data[i+2]==0x2f&&data[i+3]==0xfd)return i;
            return -1;
        }
        static byte[] Recent(FileStream f,long length){
            if(length<=MaxInput)return Take(f,0,(int)length);
            // Retain the session header to recognize subagents. Skip old, whole frames.
            byte[] first=Take(f,0,4096),tail=Take(f,length-MaxInput,MaxInput);
            int header=Frame(first,4),start=Frame(tail,0);
            if(header<0||start<0)throw new InvalidDataException();
            byte[] data=new byte[header+tail.Length-start];
            Buffer.BlockCopy(first,0,data,0,header);
            Buffer.BlockCopy(tail,start,data,header,data.Length-header);
            return data;
        }
        static Cursor Update(Input file,string decoder,Cursor prior){
            Cursor next;
            byte[] payload;
            using(var f=new FileStream(file.Name,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long length=f.Length;
                if(length!=file.Length||length<4)throw new IOException();
                if(prior!=null&&prior.Length<length&&length-prior.Length<=MaxInput&&
                   Marker(f,prior.Length)==prior.Tail&&Frame(Take(f,prior.Length,4),0)==0){
                    next=prior.Copy();
                    payload=Take(f,prior.Length,(int)(length-prior.Length));
                }else{
                    next=new Cursor();
                    payload=Recent(f,length);
                }
                next.Length=length;next.Tail=Marker(f,length);
            }
            Decode(decoder,payload,next,file.Source);
            if(next.Signal==null||next.Signal.Terminal){
                var check=new FileInfo(file.Name);
                if(!check.Exists||check.Length!=file.Length||check.LastWriteTimeUtc!=file.Written)throw new IOException();
            }
            return next;
        }
        static bool Plain(FileSystemInfo f){return (f.Attributes&FileAttributes.ReparsePoint)==0;}
        sealed class Folder {
            internal DateTime Written;
            internal FileInfo[] Files;
        }
        readonly Dictionary<string,Folder> index=new Dictionary<string,Folder>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<FileInfo> RecentFiles(string root,DateTime since){
            var top=new DirectoryInfo(root);
            if(!top.Exists||!Plain(top))yield break;
            foreach(var project in top.EnumerateDirectories().Where(Plain)){
                foreach(var session in project.EnumerateDirectories().Where(Plain)){
                    Folder folder;
                    if(!index.TryGetValue(session.FullName,out folder)||folder.Written!=session.LastWriteTimeUtc){
                        folder=new Folder{Written=session.LastWriteTimeUtc,Files=session.GetFiles("session*.jsonl.zstd")};
                        index[session.FullName]=folder;
                    }else foreach(var f in folder.Files)f.Refresh();
                    foreach(var file in folder.Files){
                        if(file.Exists&&Plain(file)&&file.Name.StartsWith("session.",StringComparison.OrdinalIgnoreCase)&&
                           file.LastWriteTimeUtc>=since)yield return file;
                    }
                }
            }
        }

        // A session may contain an old stream and its compacted replacement. Read changed
        // streams, then choose by event time within the session, not by filesystem recency.
        sealed class Input {
            internal string Name,Folder,Source;
            internal long Length;
            internal DateTime Written;
            internal Slot Slot;
        }
        sealed class Slot {
            internal long Order,Length;
            internal DateTime Written,Retry;
            internal Cursor Current;
        }
        readonly Dictionary<string,Slot> streams=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);
        sealed class Session {
            internal long Id;
            internal DateTime LastActive;
        }
        readonly Dictionary<string,Session> known=new Dictionary<string,Session>(StringComparer.OrdinalIgnoreCase);
        readonly WorkBatch batch=new WorkBatch();
        long serial;
        WorkSignal Sample(List<Input> files,DateTime now,bool incomplete,Func<Input,Cursor,Cursor> read,int budget){
            var watch=Stopwatch.StartNew();
            var keep=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var file in files.OrderByDescending(f=>f.Written)){
                keep.Add(file.Name);
                Slot slot;
                if(!streams.TryGetValue(file.Name,out slot)){
                    slot=new Slot{Length=-1};
                    streams.Add(file.Name,slot);
                }
                file.Slot=slot;
                if(slot.Length==file.Length&&slot.Written==file.Written)continue;
                slot.Length=file.Length;slot.Written=file.Written;
                slot.Retry=default(DateTime);
                // Preserve a pending stream's place even if it changes again while queued.
                if(slot.Order==0)slot.Order=++serial;
            }
            foreach(var name in streams.Keys.Where(k=>!keep.Contains(k)).ToArray())streams.Remove(name);
            foreach(var file in files.Where(f=>f.Slot.Order!=0&&now>=f.Slot.Retry).OrderBy(f=>f.Slot.Order)){
                if(budget--<=0||watch.ElapsedMilliseconds>1500)break;
                var slot=file.Slot;
                try{
                    slot.Current=read(file,slot.Current);
                    slot.Order=0;
                }catch(Exception){
                    // New data bypasses the backoff. Never replay a stale completion on failure.
                    slot.Order=++serial;
                    slot.Retry=now-file.Written>TimeSpan.FromMinutes(45)?DateTime.MaxValue:now.AddSeconds(8);
                }
            }
            var sessions=new Dictionary<string,WorkSignal>(StringComparer.OrdinalIgnoreCase);
            foreach(var file in files){
                var slot=file.Slot;
                if(slot.Order!=0||slot.Current.Unclear){
                    // An unread stream could still be working. Once past the same 45-minute
                    // activity window, a damaged historical file cannot block all future results.
                    if((slot.Order!=0&&slot.Retry==default(DateTime))||now-file.Written<=TimeSpan.FromMinutes(45))
                        incomplete=true;
                    continue;
                }
                var signal=slot.Current.Signal;
                if(signal==null)continue;
                if(signal.Utc>now.AddSeconds(10)){incomplete=true;continue;}
                WorkSignal prev;
                if(!sessions.TryGetValue(file.Folder,out prev)||signal.Utc>prev.Utc||
                   (signal.Utc==prev.Utc&&signal.Terminal&&prev.Active)){
                    sessions[file.Folder]=signal;
                }
            }
            // Compaction can rename a stream. Correlate by session, and never promote
            // a peer's completion just because the active file temporarily vanished.
            var signals=new List<WorkSignal>();
            foreach(var pair in sessions){
                Session session;
                if(!known.TryGetValue(pair.Key,out session))
                    known[pair.Key]=session=new Session{Id=++serial};
                var s=pair.Value;
                if(s.Utc<session.LastActive&&now-session.LastActive<=TimeSpan.FromMinutes(45)){
                    incomplete=true;continue;
                }
                session.LastActive=s.Active?s.Utc:DateTime.MinValue;
                string key=s.Key+"."+session.Id.ToString(CultureInfo.InvariantCulture);
                signals.Add(new WorkSignal(s.State,s.Utc,key,s.Via));
            }
            foreach(var folder in known.Keys.Where(k=>!sessions.ContainsKey(k)).ToArray()){
                if(now-known[folder].LastActive<=TimeSpan.FromMinutes(45))incomplete=true;
                else known.Remove(folder);
            }
            return batch.Select(signals,now,incomplete,
                incomplete?"dsh 事件尚未读全":"近一天没有 dsh 任务记录");
        }
        internal WorkSignal Read(){
            string decoder=Decoder();
            if(decoder==null)return WorkSignal.Unknown("未找到本机 zstd");
            var roots=new[]{
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"dsh-desktop","harness","sessions"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dsh","sessions")};
            DateTime now=DateTime.UtcNow;
            bool incomplete=false;
            if(index.Count>1024)index.Clear();
            var files=new List<Input>();
            for(int i=0;i<roots.Length;i++){
                try{
                    foreach(var file in RecentFiles(roots[i],now.AddHours(-25))){
                        files.Add(new Input{Name=file.FullName,Folder=file.DirectoryName,Length=file.Length,
                            Written=file.LastWriteTimeUtc,Source=i==0?"dsh 桌面端":"dsh 命令行"});
                    }
                }catch(Exception){incomplete=true;}
            }
            return Sample(files,now,incomplete,(f,prior)=>Update(f,decoder,prior),12);
        }
        static void Check(bool ok){if(!ok)throw new InvalidDataException("dsh events");}
        internal static void SelfTest(){
            var t=new Cursor();
            long stamp=1700000000000L;
            Action<string,string> emit=(kind,data)=>t.Event("{\"type\":\""+kind+"\",\"seq\":3,\"time\":"+
                (++stamp).ToString(CultureInfo.InvariantCulture)+",\"data\":{"+data+"}}","dsh");
            Action<string> end=reason=>emit("turn/end","\"turn\":1,\"reason\":{\"kind\":\""+reason+"\"}");
            emit("turn/start","\"turn\":1");
            string key=t.Signal.Key;
            emit("step/end","\"turn\":1,\"step\":1");
            Check(t.Signal.State==JobState.Running&&t.Signal.Key==key);
            emit("approval/asked","");emit("approval/asked","");emit("approval/decided","");
            Check(t.Signal.State==JobState.Waiting);
            emit("approval/decided","");Check(t.Signal.State==JobState.Running);
            end("completed");Check(t.Signal.State==JobState.Done&&t.Signal.Utc==Epoch.AddMilliseconds(stamp));
            end("interrupted");Check(t.Signal.State==JobState.Cancelled);
            emit("turn/end","\"turn\":1,\"reason\":{\"kind\":\"aborted\",\"reason\":{\"kind\":\"user\"}}");
            Check(t.Signal.State==JobState.Cancelled);
            end("failed");Check(t.Signal.State==JobState.Failed);
            end("unspecified");Check(t.Signal==null);
            using(var test=new MemoryStream(Encoding.ASCII.GetBytes(
                "{\"type\":\"turn/start\",\"seq\":1,\"time\":1700000000001,\"data\":{\"turn\":1}}\n"+
                "{\"type\":\"user/message\",\"seq\":2,\"time\":1700000000002,\"data\":{\"type\":\"approval/asked\"}}\n"))){
                Metadata(test,t,"dsh");
            }
            Check(t.Signal.State==JobState.Running);
            var child=Encoding.ASCII.GetBytes("{\"type\":\"session\",\"delegationDepth\":1}");
            ProcessLine(child,child.Length,t,"dsh");
            end("completed");Check(t.Signal==null);
        }
    }
}
