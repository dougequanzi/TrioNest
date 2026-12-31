using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Nest {
    internal enum WatchCondition { Ready, Pause, Adjusting, Fullscreen, Ended }

    // A caption belongs only to a row in the consent dialog. The active target
    // does not carry a caption or an application path, and never searches by name.
    internal sealed class WatchChoice {
        internal readonly WatchWindow Window;
        internal readonly string Caption;
        internal readonly Rectangle Bounds;
        internal WatchChoice(WatchWindow window,string caption,Rectangle bounds){
            Window=window;Caption=caption;Bounds=bounds;
        }
    }

    internal sealed class WatchWindow : IDisposable {
        const uint Child=0x40000000, ToolWindow=0x80, NoActivate=0x08000000;
        const uint DestroyEvent=0x8001, LimitedQuery=0x1000;
        const int Cloaked=14, ExtendedFrame=9;
        [StructLayout(LayoutKind.Sequential)]
        struct Rect {
            internal int Left,Top,Right,Bottom;
            internal Rectangle Bounds { get{return Rectangle.FromLTRB(Left,Top,Right,Bottom);} }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Monitor {
            internal int Size;
            internal Rect Display,Work;
            internal uint Flags;
        }
        delegate bool EnumProc(IntPtr window,IntPtr arg);
        delegate void EventProc(IntPtr hook,uint kind,IntPtr window,int obj,int child,uint thread,uint tick);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr arg);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flag);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder value,int size);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flag);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref Monitor info);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point pt);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out int value,int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out Rect value,int size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint rights,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h,out long birth,out long exit,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr mod,EventProc proc,uint pid,uint tid,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

        internal readonly IntPtr Handle;
        readonly uint process,thread;
        readonly long birth;
        readonly string windowClass;
        IntPtr hook;
        volatile bool retired;
        // The callback is rooted for the lifetime of the process. Hooks are
        // installed and removed on the same WinForms thread. No in-process hook.
        static readonly EventProc notify=OnDestroy;
        static readonly Dictionary<IntPtr,WatchWindow> watching=new Dictionary<IntPtr,WatchWindow>();

        WatchWindow(IntPtr hwnd,uint pid,uint tid,long created,string cls){
            Handle=hwnd;process=pid;thread=tid;birth=created;windowClass=cls;
        }
        static long Created(uint pid){
            IntPtr h=OpenProcess(LimitedQuery,false,pid);
            if(h==IntPtr.Zero)return 0;
            try{
                long start,exit,kernel,user;
                return GetProcessTimes(h,out start,out exit,out kernel,out user)&&exit==0?start:0;
            }finally{CloseHandle(h);}
        }
        static string ClassOf(IntPtr h){
            var buf=new StringBuilder(256);
            return GetClassName(h,buf,buf.Capacity)>0?buf.ToString():null;
        }
        static bool Excluded(string cls){
            switch(cls){
                case null:case "":case "Progman":case "WorkerW":case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":case "NotifyIconOverflowWindow":case "MultitaskingViewFrame":
                case "TaskSwitcherWnd":case "Shell_InputSwitchTopLevelWindow":case "Windows.UI.Core.CoreWindow":
                case "DV2ControlHost":case "XamlExplorerHostIslandWindow":case "#32768":case "tooltips_class32":
                    return true;
                default:return false;
            }
        }
        static WatchWindow Candidate(IntPtr h){
            if(h==IntPtr.Zero||h==GetShellWindow()||h==GetDesktopWindow()||GetAncestor(h,2)!=h||
               !IsWindowVisible(h)||IsIconic(h))return null;
            uint pid;uint tid=GetWindowThreadProcessId(h,out pid);
            if(pid==0||tid==0||pid==GetCurrentProcessId())return null;
            string cls=ClassOf(h);
            if(Excluded(cls))return null;
            long started=Created(pid);
            return started>0?new WatchWindow(h,pid,tid,started,cls):null;
        }
        bool SameOwner(){
            uint pid;
            return !retired&&GetWindowThreadProcessId(Handle,out pid)==thread&&pid==process&&
                Created(pid)==birth&&ClassOf(Handle)==windowClass&&GetAncestor(Handle,2)==Handle;
        }
        static void OnDestroy(IntPtr key,uint kind,IntPtr hwnd,int obj,int child,uint tid,uint tick){
            WatchWindow item;
            if(obj==0&&child==0&&watching.TryGetValue(key,out item)&&hwnd==item.Handle)item.retired=true;
        }
        // Windows may recycle an HWND in the same process and thread. Observe
        // destruction for the selected thread only, including throughout pauses.
        internal bool Bind(){
            if(!SameOwner())return false;
            if(hook==IntPtr.Zero){
                hook=SetWinEventHook(DestroyEvent,DestroyEvent,IntPtr.Zero,notify,process,thread,0);
                if(hook==IntPtr.Zero)return false;
                watching.Add(hook,this);
            }
            Rectangle unused;
            return Check(out unused)==WatchCondition.Ready;
        }
        internal static WatchWindow Inspect(IntPtr hwnd){
            var item=Candidate(hwnd);
            if(item!=null&&!item.Bind()){item.Dispose();return null;}
            return item;
        }
        public void Dispose(){
            retired=true;
            if(hook!=IntPtr.Zero){
                watching.Remove(hook);UnhookWinEvent(hook);hook=IntPtr.Zero;
            }
        }
        static bool Covers(Rectangle client,Rectangle monitor){
            return client.Left<=monitor.Left+1&&client.Top<=monitor.Top+1&&
                client.Right>=monitor.Right-1&&client.Bottom>=monitor.Bottom-1;
        }
        WatchCondition End(){retired=true;return WatchCondition.Ended;}
        internal WatchCondition Check(out Rectangle bounds,bool allowFullscreen=false){
            bounds=Rectangle.Empty;
            if(!SameOwner()||Handle==GetDesktopWindow()||Handle==GetShellWindow())return End();
            uint style=GetWindowLong(Handle,-16),extra=GetWindowLong(Handle,-20);
            if(style==0||(style&Child)!=0||(extra&(ToolWindow|NoActivate))!=0)return End();
            uint affinity;
            // Display affinity is not queryable on every ordinary window.
            // Explicit protection always ends the watch. The capture backend
            // must still enforce OS protection and never fall back to screen pixels.
            if(GetWindowDisplayAffinity(Handle,out affinity)&&affinity!=0)return End();
            int cloak;
            if(!IsWindowVisible(Handle)||IsIconic(Handle)||
               DwmGetWindowAttribute(Handle,Cloaked,out cloak,4)!=0||cloak!=0)return WatchCondition.Pause;
            var info=new Monitor{Size=Marshal.SizeOf(typeof(Monitor))};
            Rect frame,client;
            var monitor=MonitorFromWindow(Handle,0);
            if(monitor==IntPtr.Zero||!GetMonitorInfo(monitor,ref info)||
               DwmGetWindowAttribute(Handle,ExtendedFrame,out frame,16)!=0||
               !GetClientRect(Handle,out client))return WatchCondition.Adjusting;
            Point top=client.Bounds.Location,end=new Point(client.Right,client.Bottom);
            if(!ClientToScreen(Handle,ref top)||!ClientToScreen(Handle,ref end))return WatchCondition.Adjusting;
            var viewport=Rectangle.FromLTRB(Math.Min(top.X,end.X),Math.Min(top.Y,end.Y),
                Math.Max(top.X,end.X),Math.Max(top.Y,end.Y));
            if(!SameOwner())return End();
            var result=Geometry(viewport,frame.Bounds,info.Display.Bounds,allowFullscreen);
            if(result==WatchCondition.Ready)bounds=frame.Bounds;
            return result;
        }
        internal static WatchCondition Geometry(Rectangle viewport,Rectangle frame,Rectangle display,bool allowFullscreen){
            if(viewport.Width<80||viewport.Height<60||frame.Width<80||frame.Height<60||
               !display.IntersectsWith(viewport))return WatchCondition.Adjusting;
            if(Covers(viewport,display)&&!allowFullscreen)return WatchCondition.Fullscreen;
            return WatchCondition.Ready;
        }
        internal WatchChoice Describe(){
            Rectangle region;
            if(Check(out region)!=WatchCondition.Ready)return null;
            var buf=new StringBuilder(512);
            if(GetWindowText(Handle,buf,buf.Capacity)==0||!SameOwner())return null;
            string label=buf.ToString().Trim();
            if(label.Length==0)return null;
            return new WatchChoice(this,label,region);
        }
        // Only called in response to the user's invitation or explicit refresh.
        internal static List<WatchChoice> Choices(WatchWindow resume){
            var result=new List<WatchChoice>();
            if(resume!=null){
                var saved=resume.Describe();
                if(saved!=null)result.Add(saved);
            }else{
                EnumWindows(delegate(IntPtr window,IntPtr ignored){
                    var candidate=Candidate(window);
                    if(candidate!=null){
                        var row=candidate.Describe();
                        if(row!=null)result.Add(row);
                    }
                    return true;
                },IntPtr.Zero);
            }
            return result;
        }
    }
}
