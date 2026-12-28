using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Nest {
    // Poll the foreground window only. No titles, application names, pixels or hooks.
    internal static class FullScreen {
        const int StyleIndex=-16, Cloaked=14;
        const uint Child=0x40000000, Caption=0x00c00000, Frame=0x00040000;
        [StructLayout(LayoutKind.Sequential)]
        struct Rect {
            internal int Left,Top,Right,Bottom;
            internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left,Top,Right,Bottom); } }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorData {
            internal int Size;
            internal Rect Display,Work;
            internal uint Flags;
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int count);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorData data);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point point);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out int result,int size);

        static bool Eligible(string cls,bool own,bool visible,bool minimized,int cloaked){
            if(own||!visible||minimized||cloaked!=0||String.IsNullOrEmpty(cls))return false;
            switch(cls){
                case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":
                case "NotifyIconOverflowWindow":case "MultitaskingViewFrame":case "TaskSwitcherWnd":return false;
                default:return true;
            }
        }
        static bool Covers(Rectangle client,Rectangle outer,Rectangle monitor,Rectangle work,uint style,bool zoomed){
            if(style==0||(style&Child)!=0||monitor.Width<=0||monitor.Height<=0)return false;
            // Use the full monitor rather than its work area. Requiring a matching client
            // rejects captioned windows; Windows can also reserve just 1 px for the taskbar.
            if(client==work&&work!=monitor)return false;
            if(zoomed&&((style&Caption)==Caption||(style&Frame)!=0))return false;
            // A browser can retain the maximized flag after F11 but lose its frame.
            // One pixel of rounding is allowed for mixed DPI. Reject oversized ordinary
            // windows stretched over parts of two screens.
            return Fits(client,monitor)&&Fits(outer,monitor);
        }
        static bool Fits(Rectangle r,Rectangle monitor){
            return Math.Abs((long)r.Left-monitor.Left)<=1&&Math.Abs((long)r.Right-monitor.Right)<=1&&
                   Math.Abs((long)r.Top-monitor.Top)<=1&&Math.Abs((long)r.Bottom-monitor.Bottom)<=1;
        }
        internal static bool Active(){return Inspect(GetForegroundWindow(),false);}
        internal static bool ProbeOwnWindow(IntPtr window){return Inspect(window,true);}
        static bool Inspect(IntPtr window,bool probe){
            try{
                if(window==IntPtr.Zero||window==GetDesktopWindow()||window==GetShellWindow())return false;
                uint pid;
                if(GetWindowThreadProcessId(window,out pid)==0||pid==0)return false;
                bool own=pid==GetCurrentProcessId();
                if(probe!=own)return false;
                var cls=new StringBuilder(256);
                int cloak;
                if(GetClassName(window,cls,cls.Capacity)==0||
                   DwmGetWindowAttribute(window,Cloaked,out cloak,4)!=0||
                   !Eligible(cls.ToString(),own&&!probe,IsWindowVisible(window),IsIconic(window),cloak))return false;
                IntPtr monitor=MonitorFromWindow(window,0);
                var info=new MonitorData{Size=Marshal.SizeOf(typeof(MonitorData))};
                Rect outer,client;
                if(monitor==IntPtr.Zero||!GetMonitorInfo(monitor,ref info)||
                   !GetWindowRect(window,out outer)||!GetClientRect(window,out client))return false;
                var a=new Point(client.Left,client.Top);var b=new Point(client.Right,client.Bottom);
                if(!ClientToScreen(window,ref a)||!ClientToScreen(window,ref b))return false;
                var screenClient=Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
                return Covers(screenClient,outer.Bounds,info.Display.Bounds,info.Work.Bounds,
                              GetWindowLong(window,StyleIndex),IsZoomed(window))&&(probe||GetForegroundWindow()==window);
            }catch(DllNotFoundException){return false;}
             catch(EntryPointNotFoundException){return false;}
        }
        internal static void SelfTest(){
            var main=new Rectangle(0,0,1920,1080);var work=new Rectangle(0,0,1920,1040);
            var left=new Rectangle(-2560,-360,2560,1440);
            var auto=new Rectangle(0,0,1920,1079);
            const uint popup=0x90000000,normal=0x10000000|Caption|Frame;
            if(!Eligible("Video",false,true,false,0)||Eligible("WorkerW",false,true,false,0)||
               Eligible("Shell_SecondaryTrayWnd",false,true,false,0)||Eligible("App",true,true,false,0)||
               Eligible("App",false,false,false,0)||Eligible("App",false,true,true,0)||Eligible("App",false,true,false,1))
                throw new InvalidOperationException("Foreground filter failed");
            if(!Covers(main,main,main,work,popup,false)||!Covers(left,left,left,left,popup,true)||
               Covers(work,work,main,work,normal,true)||Covers(auto,auto,main,auto,popup,true)||
               Covers(main,main,main,main,normal,true)||Covers(work,main,main,work,normal,false)||
               Covers(main,main,left,left,popup,false)||Covers(main,main,main,work,popup|Child,false))
                throw new InvalidOperationException("Full-screen geometry failed");
        }
    }
}
