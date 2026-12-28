using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Nest {
    internal static class Diagnostics {
        internal const string FileName="last-error.txt";
        internal static string Version { get{return typeof(Program).Assembly.GetName().Version.ToString(3);} }

        // Report code symbols only. Exception messages, arguments, source files and caller
        // supplied stack strings can contain account names, local paths or conversation text.
        static bool Known(Type type){
            if(type==null)return false;
            var a=type.Assembly;
            return a==typeof(Program).Assembly||a==typeof(object).Assembly||a==typeof(Uri).Assembly||
                a==typeof(Application).Assembly||a==typeof(System.Drawing.Bitmap).Assembly||
                a==typeof(System.Web.Script.Serialization.JavaScriptSerializer).Assembly;
        }
        static string CrashDetails(Exception error){
            var text=new StringBuilder("TrioNest v"+Version+"  "+DateTime.UtcNow.ToString("u",CultureInfo.InvariantCulture));
            for(int depth=0;error!=null&&depth<5;depth++,error=error.InnerException){
                var type=error.GetType();
                text.AppendLine().AppendLine(Known(type)?type.Namespace+"."+type.Name:"ExternalException");
                var trace=new StackTrace(error,false);
                for(int i=0;i<Math.Min(48,trace.FrameCount);i++){
                    var frame=trace.GetFrame(i);
                    var method=frame.GetMethod();
                    if(method==null||!Known(method.DeclaringType))continue;
                    text.Append("  at ").Append(method.DeclaringType.Name).Append('.').Append(method.Name);
                    if(frame.GetILOffset()>=0)text.Append(" +IL_").Append(frame.GetILOffset().ToString("X4"));
                    text.AppendLine();
                }
            }
            return text.ToString();
        }
        internal static bool WriteCrash(Exception error,string home){
            try{
                if(String.IsNullOrEmpty(home))return false;
                Directory.CreateDirectory(home);
                string file=Path.Combine(home,FileName);
                string pending=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    File.WriteAllText(pending,CrashDetails(error),Encoding.UTF8);
                    if(File.Exists(file))File.Replace(pending,file,null);
                    else File.Move(pending,file);
                    return true;
                }finally{if(File.Exists(pending))File.Delete(pending);}
            }catch(Exception){return false;}
        }
        static bool SaveCrash(Exception error){
            try{
                var root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return root.Length>0&&WriteCrash(error,Path.Combine(root,"TrioNest","Offline"));
            }catch(Exception){return false;}
        }
        // Fatal worker exceptions cannot reach Main's catch. Do not show UI or wait on
        // the message loop while the process is terminating.
        internal static void WatchUnhandled(){
            AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs args){
                var error=args.ExceptionObject as Exception;
                if(error!=null&&args.IsTerminating)SaveCrash(error);
            };
        }
        internal static void ReportCrash(Exception error){
            bool saved=SaveCrash(error);
            MessageBox.Show("试住版遇到了问题。\n"+(saved?
                @"脱敏详情已写入 %LOCALAPPDATA%\TrioNest\Offline\last-error.txt":"未能写入诊断文件 last-error.txt。"),
                "三小只同居屋",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }

        // Only fixed labels cross the clipboard boundary. Never format a snapshot, key or Via.
        internal static string Status(QuotaHub.View quota,WorkSignal work,DateTime utc){
            string q=quota==null?"已关闭":quota.Busy?"读取中":quota.Data==null?"未探测":
                !quota.Data.HasValues?"不可用":QuotaText.Status(quota.Data,false,utc);
            string w=work==null?"已关闭":work==ActivityHub.Starting?"未探测":
                WorkArt.Label(ActivityHub.Valid(work,utc).State);
            return "额度 "+q+"  工作 "+w;
        }
        internal static string Summary(Func<int,int> sourceOf,QuotaHub quotas,ActivityHub jobs){
            var text=new StringBuilder("TrioNest v"+Version);
            text.AppendLine().Append("DPI");
            foreach(var screen in Screen.AllScreens)
                text.Append("  ").Append((int)Math.Round(96*DisplayDpi.At(screen)));
            text.AppendLine().AppendLine("数据源（最近一次本地检测）");
            var utc=DateTime.UtcNow;
            for(int id=0;id<QuotaText.Services.Length;id++){
                text.Append(QuotaText.Services[id]).Append("  ");
                int actor=0;
                while(actor<3&&sourceOf(actor)!=id)actor++;
                if(actor==3)text.AppendLine("未绑定");
                else text.Append("角色 ").Append(actor+1).Append("  ").AppendLine(Status(
                    quotas.Enabled?quotas.Get(id):null,jobs.Enabled?jobs.Get(id):null,utc));
            }
            return text.ToString();
        }
    }
}
