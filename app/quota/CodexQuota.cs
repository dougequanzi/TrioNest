using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Globalization;
using Microsoft.Win32.SafeHandles;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace Nest {
    // A short-lived, private stdio connection. Never open a conversation, request a login,
    // access credential files or publish raw RPC payloads, stderr or account identifiers.
    internal static class CodexQuota {
        const string Init=@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""trio_nest"",""version"":""2.3.0""},""capabilities"":{""explicitGatewayOauth"":true}}}";
        const string Ready=@"{""method"":""initialized""}";
        const string Request=@"{""id"":2,""method"":""account/rateLimits/read"",""params"":{""excludeResetCreditDetails"":true}}";
        static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        const int TimeoutMs=15000;

        // Only execute a known installation, not a similarly named file in the project.
        static string InstalledCli(){
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string program=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach(string root in new[]{Path.Combine(local,"Programs"),program,local}){
                if(!Path.IsPathRooted(root))continue;
                string file=Path.Combine(root,@"OpenAI\Codex\bin\codex.exe");
                if(File.Exists(file))return file;
            }
            return null;
        }

        // The job handle is held only by the desktop app. This also ends the private
        // server if the user exits the app in the middle of a network request.
        [StructLayout(LayoutKind.Sequential)]
        struct BasicLimits{
            public long ProcessTime,JobTime;
            public uint Flags;
            public UIntPtr MinWorkingSet,MaxWorkingSet;
            public uint ProcessCount;
            public UIntPtr Affinity;
            public uint Priority,Scheduling;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ExtendedLimits{
            public BasicLimits Limits;
            public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;
            public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref ExtendedLimits limits,int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr child);
        static void Send(Process server,string json){
            var data=Encoding.UTF8.GetBytes(json+"\n");
            // JSON lines without a BOM, independent of the machine's console codepage.
            var input=server.StandardInput.BaseStream;
            input.Write(data,0,data.Length);input.Flush();
        }
        static object Field(Json map,string key){
            object value;return map!=null&&map.TryGetValue(key,out value)?value:null;
        }
        static Json Response(Process server,Stopwatch timer,int id){
            var codec=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=48};
            while(timer.ElapsedMilliseconds<TimeoutMs){
                var pending=server.StandardOutput.ReadLineAsync();
                if(!pending.Wait(Math.Max(1,TimeoutMs-(int)timer.ElapsedMilliseconds)))break;
                string line=pending.Result;
                if(line==null)throw new EndOfStreamException();
                if(line.Length==0)continue;
                var frame=codec.DeserializeObject(line) as Json;
                if(!Object.Equals(Field(frame,"id"),id)||Field(frame,"method")!=null)continue;
                var error=Field(frame,"error") as Json;
                if(error!=null){
                    var message=(Field(error,"message") as string??"").ToLowerInvariant();
                    if(new[]{"not logged","unauthorized","requires login","requires chatgpt","not authenticated","sign in","401"}.Any(message.Contains))
                        throw new UnauthorizedAccessException();
                    throw new IOException();
                }
                var data=Field(frame,"result") as Json;
                if(data==null)throw new InvalidDataException();
                return data;
            }
            throw new TimeoutException();
        }
        internal static QuotaSnapshot Read(){
            try{
                string cli=InstalledCli();
                if(cli==null)return QuotaSnapshot.Missing("未找到 Codex CLI");
                var info=new ProcessStartInfo(cli,"app-server"){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(cli),
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                };
                using(var job=CreateJobObject(IntPtr.Zero,null))
                using(var server=new Process{StartInfo=info}){
                    var limits=new ExtendedLimits();
                    limits.Limits.Flags=0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    if(job.IsInvalid||!SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(limits)))
                        return QuotaSnapshot.Missing("无法启动独立的 Codex 额度查询");
                    var timer=Stopwatch.StartNew();
                    if(!server.Start())throw new IOException();
                    try{
                        if(!AssignProcessToJobObject(job,server.Handle))throw new IOException();
                        server.BeginErrorReadLine(); // drain diagnostics without storing them
                        Send(server,Init);Response(server,timer,1);
                        Send(server,Ready);Send(server,Request);
                        return Snapshot(Response(server,timer,2));
                    }finally{
                        try{server.StandardInput.Close();}catch(IOException){}
                        if(!server.WaitForExit(650)){
                            try{server.Kill();}catch(InvalidOperationException){}
                            server.WaitForExit(500);
                        }
                    }
                }
            }catch(TimeoutException){return QuotaSnapshot.Missing("Codex 查询超时，请稍后刷新");}
             catch(UnauthorizedAccessException){return QuotaSnapshot.Missing("请检查 Codex 的 ChatGPT 登录状态");}
             catch(Exception){return QuotaSnapshot.Missing("Codex 待同步，请检查登录和网络");}
        }

        static long? Integer(Json data,string key){
            var n=Field(data,key);
            return n is int||n is long?Convert.ToInt64(n,CultureInfo.InvariantCulture):(long?)null;
        }
        static string WindowLabel(long? minutes,string fallback){
            if(!minutes.HasValue||minutes<=0)return fallback;
            long value=minutes.Value;
            if(value==10080)return "每周";
            if(value==1440)return "每日";
            if(value%1440==0)return value/1440+" 天";
            if(value%60==0)return value/60+" 小时";
            return value+" 分钟";
        }
        static string GroupName(string id,int index){
            if(String.IsNullOrEmpty(id)||String.Equals(id,"codex",StringComparison.OrdinalIgnoreCase))return "Codex";
            if(id.IndexOf("spark",StringComparison.OrdinalIgnoreCase)>=0)return "Spark";
            // The protocol uses metered limit IDs. Never use the separate accountId field.
            if(id.Length<=22&&id.All(ch=>(ch>='a'&&ch<='z')||(ch>='A'&&ch<='Z')||(ch>='0'&&ch<='9')||"-_.".Contains(ch)))return id;
            return "额度组 "+index;
        }
        static void AddBucket(QuotaSnapshot result,Json bucket,string group){
            foreach(string key in new[]{"primary","secondary"}){
                var data=Field(bucket,key) as Json;
                if(data==null)continue;
                long? used=Integer(data,"usedPercent"),seconds=Integer(data,"resetsAt");
                var window=new QuotaWindow{Group=group,Label=WindowLabel(Integer(data,"windowDurationMins"),key=="primary"?"主额度":"次额度")};
                if(used.HasValue&&used.Value>=0)window.Remaining=Math.Max(0,100.0-used.Value);
                if(seconds.HasValue&&seconds>0&&seconds<253402300800L)window.ResetUtc=Epoch.AddSeconds(seconds.Value);
                result.Windows.Add(window);
            }
        }
        static QuotaSnapshot Snapshot(Json response){
            var result=new QuotaSnapshot{UpdatedUtc=DateTime.UtcNow,Source="Codex CLI"};
            var buckets=Field(response,"rateLimitsByLimitId") as Json;
            int index=0;
            if(buckets!=null){
                foreach(var id in buckets.Keys.OrderBy(x=>x=="codex"?0:1).ThenBy(x=>x,StringComparer.Ordinal))
                    AddBucket(result,buckets[id] as Json,GroupName(id,++index));
            }
            if(!result.HasValues){
                var old=Field(response,"rateLimits") as Json;
                result.Windows.Clear();
                AddBucket(result,old,GroupName(Field(old,"limitId") as string,1));
            }
            if(!result.HasValues)return QuotaSnapshot.Missing("Codex 尚未返回用量窗口");
            if(Object.Equals(false,Field(response,"ordinaryUsageAllowed")))result.Notice="常规额度暂不可用";
            return result;
        }
        internal static void SelfTest(){
            var json=new JavaScriptSerializer();
            Func<string,QuotaSnapshot> parse=s=>Snapshot(json.DeserializeObject(s) as Json);
            var single=parse(@"{""rateLimits"":{""primary"":{""windowDurationMins"":10080,""usedPercent"":8,""resetsAt"":1800000000}}}");
            if(single.Windows.Count!=1||single.Windows[0].Label!="每周"||single.Windows[0].Remaining!=92||
               single.Windows[0].ResetUtc!=Epoch.AddSeconds(1800000000))throw new InvalidDataException("Codex weekly");
            var multi=parse(@"{""rateLimitsByLimitId"":{""codex-spark"":{""primary"":{""usedPercent"":0}},""codex"":{""primary"":{""usedPercent"":100,""windowDurationMins"":300},""secondary"":{""usedPercent"":null}}},""rateLimits"":{""primary"":{""usedPercent"":4}}}");
            if(multi.Windows.Count!=3||multi.Windows[0].Remaining!=0||multi.Windows[0].Label!="5 小时"||
                multi.Windows[1].Remaining.HasValue||multi.Windows[2].Group!="Spark"||multi.Windows[2].Remaining!=100)
                throw new InvalidDataException("Codex buckets");
            var invalid=parse(@"{""rateLimits"":{""primary"":{""usedPercent"":""50""}}}");
            if(invalid.HasValues||String.IsNullOrWhiteSpace(invalid.Error))throw new InvalidDataException("Codex missing");
        }
    }
}
