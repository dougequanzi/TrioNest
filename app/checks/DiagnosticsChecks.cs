using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Nest {
    internal sealed partial class Room {
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ThrowSample(){
            throw new InvalidOperationException(@"C:\Users\PrivateName\prompt.txt",new IOException("PrivateChat"));
        }
        void CheckDiagnostics(){
            const string exe=@"C:\My Apps\三小只.exe";
            string command=Startup.Command(exe);
            Require(command=="\""+exe+"\""&&Startup.Classify(command,null)==StartupState.Off&&
                Startup.Classify(command,command)==StartupState.On,"opt-in startup uses just the quoted executable");
            Require(Startup.Command("relative.exe")==null&&Startup.Command(exe+"\" --test \"x.exe")==null&&
                Startup.Command(@"C:\"+new string('a',258)+".exe")==null&&
                Startup.Classify(command,command+" --test")==StartupState.Conflict&&
                Startup.Classify(command,123)==StartupState.Conflict,"startup refuses invalid or foreign entries without registry access");

            string path=Path.Combine(testDir,Diagnostics.FileName);
            try{
                Require(Diagnostics.WriteCrash(new ArgumentException(),testDir),"create crash log in isolated folder");
                try{ThrowSample();}
                catch(InvalidOperationException error){
                    Require(Diagnostics.WriteCrash(error,testDir),"replace only the most recent crash log");
                }
                string log=File.ReadAllText(path);
                Require(log.Contains("InvalidOperationException")&&log.Contains("IOException")&&log.Contains("Room.ThrowSample")&&
                    !log.Contains("ArgumentException")&&!log.Contains("Private")&&!log.Contains(@"\")&&!log.Contains(".cs"),
                    "crash report contains exception chain and symbols without source paths or messages");
                Require(!Diagnostics.WriteCrash(new IOException(),path),"failed crash writes do not claim success");
            }finally{File.Delete(path);}

            var utc=DateTime.UtcNow;
            var wallet=new QuotaSnapshot{Balance=987654.12m,Source="PrivateAccount",Notice="PrivateChat",UpdatedUtc=utc};
            var work=new WorkSignal(JobState.Running,utc,"PrivateKey","PrivateTask");
            Require(Diagnostics.Status(new QuotaHub.View(wallet,false),work,utc)=="额度 已读取  工作 工作中"&&
                Diagnostics.Status(new QuotaHub.View(QuotaSnapshot.Missing("PrivateError"),false),
                    WorkSignal.Unknown("PrivateWork"),utc)=="额度 不可用  工作 未知",
                "clipboard fields exclude account, balance, task, key and provider error text");
            using(var q=new QuotaHub(true,null))
            using(var j=new ActivityHub(true,null)){
                Func<int,int> binding=actor=>actor==0?1:-1;
                var summary=Diagnostics.Summary(binding,q,j);
                Require(summary.Contains("TrioNest v"+Diagnostics.Version)&&summary.Contains("DPI  ")&&
                    summary.Contains("Codex  未绑定")&&summary.Contains("Antigravity  未绑定")&&
                    summary.Contains("dsh  角色 1  额度 未探测  工作 未探测")&&!q.Get(1).Busy&&!j.Busy,
                    "diagnostic summary reads only cached, bound sources and does not touch the clipboard");
                q.Enable(false);j.Enable(false);
                Require(Diagnostics.Summary(binding,q,j).Contains("额度 已关闭  工作 已关闭"),"diagnostics distinguish disabled integrations");
            }
        }
    }
}
