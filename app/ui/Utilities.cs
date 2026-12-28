using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Nest {
    internal enum StartupState { Off, On, Conflict, Unavailable }
    internal static class Startup {
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName="TrioNest";
        internal static string Command(string path){
            // Run commands have a 260-character limit. Store only the quoted executable.
            if(String.IsNullOrWhiteSpace(path)||path.Length+2>260||
               path.Contains("\"")||path.IndexOfAny(Path.GetInvalidPathChars())>=0||!Path.IsPathRooted(path)||
               !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return null;
            return "\""+path+"\"";
        }
        internal static StartupState Classify(string command,object value){
            if(command==null)return StartupState.Unavailable;
            if(value==null)return StartupState.Off;
            return String.Equals(value as string,command,StringComparison.OrdinalIgnoreCase)?
                StartupState.On:StartupState.Conflict;
        }
        static StartupState Inspect(RegistryKey key,string command){
            if(key==null)return Classify(command,null);
            object value=key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(value==null){
                // Unsupported registry types may return the same default as an absent value.
                if(Array.Exists(key.GetValueNames(),s=>String.Equals(s,ValueName,StringComparison.OrdinalIgnoreCase)))
                    return StartupState.Conflict;
            }else if(key.GetValueKind(ValueName)!=RegistryValueKind.String)return StartupState.Conflict;
            return Classify(command,value);
        }
        internal static StartupState Read(){
            try{
                using(var key=Registry.CurrentUser.OpenSubKey(RunKey,false))
                    return Inspect(key,Command(Application.ExecutablePath));
            }catch(Exception){return StartupState.Unavailable;}
        }
        // Writes are confined to an explicit click. Recheck the command in case a different
        // installation registered the same value after the menu opened.
        internal static bool Set(bool enable){
            try{
                string command=Command(Application.ExecutablePath);
                if(command==null)return false;
                using(var key=enable?Registry.CurrentUser.CreateSubKey(RunKey):Registry.CurrentUser.OpenSubKey(RunKey,true)){
                    if(key==null)return !enable;
                    var current=Inspect(key,command);
                    if(current==StartupState.Conflict||current==StartupState.Unavailable)return false;
                    if(enable&&current==StartupState.Off)key.SetValue(ValueName,command,RegistryValueKind.String);
                    if(!enable&&current==StartupState.On)key.DeleteValue(ValueName,false);
                    return Inspect(key,command)==(enable?StartupState.On:StartupState.Off);
                }
            }catch(Exception){return false;}
        }
    }

    internal sealed partial class Room {
        void AppendUtilities(ToolStripItemCollection modes){
            modes.Add(new ToolStripSeparator());
            var status=testing?StartupState.Off:Startup.Read();
            string suffix=status==StartupState.Conflict?"   /   已有其他启动项":
                status==StartupState.Unavailable?"   /   暂不可用":"";
            Item(modes,"开机自启"+suffix,delegate{
                if(testing)return;
                if(!Startup.Set(status==StartupState.Off))
                    MessageBox.Show("无法更改开机自启，请检查当前账户权限或同名启动项。","三小只同居屋",
                        MessageBoxButtons.OK,MessageBoxIcon.Warning);
            },status==StartupState.On,!testing&&suffix=="");
            Item(modes,"复制诊断摘要",CopyDiagnostics,false,!testing);
        }
        void CopyDiagnostics(){
            if(testing)return;
            try{
                Clipboard.SetText(Diagnostics.Summary(SourceOf,quotas,jobs));
            }catch(Exception){
                MessageBox.Show("未能复制诊断摘要，请稍后重试。","三小只同居屋",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            tray.ShowBalloonTip(3000,"诊断摘要已复制","仅包含版本、DPI、角色绑定和数据源状态。",ToolTipIcon.Info);
        }
    }
}
