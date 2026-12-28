using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nest {
    internal static class DisplayDpi {
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int mode);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int mode,out uint x,out uint y);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr x,IntPtr y);
        internal static bool EarlyPerMonitorV2;
        internal static void Initialize(){
            try{
                EarlyPerMonitorV2=AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(),new IntPtr(-4));
                if(EarlyPerMonitorV2)return;
            }catch(EntryPointNotFoundException){}
            try{if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return;}
            catch(EntryPointNotFoundException){}
            try{if(SetProcessDpiAwareness(2)==0)return;}
            catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            SetProcessDPIAware();
        }
        internal static float At(Screen screen){
            var a=screen.Bounds;
            try{
                uint x,y;
                IntPtr m=MonitorFromPoint(new Point(a.Left+a.Width/2,a.Top+a.Height/2),2);
                if(m!=IntPtr.Zero&&GetDpiForMonitor(m,0,out x,out y)==0&&x>=72&&x<=960)return x/96f;
            }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            using(var g=Graphics.FromHwnd(IntPtr.Zero))return g.DpiX/96f;
        }
        internal static float ForWindow(IntPtr handle){
            try{uint d=GetDpiForWindow(handle);if(d>0)return d/96f;}
            catch(EntryPointNotFoundException){}
            return At(Screen.FromHandle(handle));
        }
        internal static int Body(int logical,float factor,Rectangle area){
            return Math.Max(36,(int)Math.Min(logical*factor,Math.Min(area.Width/3.55,area.Height/2.1)));
        }
        internal static Point Grip(Point cursor,Point down,Point start,int oldHeight,int newHeight){
            double ratio=(double)newHeight/Math.Max(1,oldHeight);
            return new Point(cursor.X+(int)Math.Round((start.X-down.X)*ratio),
                             cursor.Y+(int)Math.Round((start.Y-down.Y)*ratio));
        }
    }

    // Use the system frame for dragging, accessible caption buttons and high contrast.
    internal abstract class PaperForm:Form {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attr,ref int value,int bytes);
        internal bool CaptionApplied { get; private set; }
        internal int CaptionResult { get; private set; }
        bool restoring;
        protected override bool ShowWithoutActivation { get{return restoring;} }
        internal void RestorePanel(){
            restoring=true;try{Show();}finally{restoring=false;}
        }
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);SetCaption();
        }
        protected override void OnSystemColorsChanged(EventArgs e){
            base.OnSystemColorsChanged(e);if(IsHandleCreated)SetCaption();
        }
        void SetCaption(){
            CaptionApplied=false;CaptionResult=-1;
            try{
                int color=SystemInformation.HighContrast?-1:ColorTranslator.ToWin32(BackColor);
                int ink=SystemInformation.HighContrast?-1:ColorTranslator.ToWin32(Color.FromArgb(43,43,75));
                CaptionResult=DwmSetWindowAttribute(Handle,35,ref color,4);
                if(CaptionResult!=0)return;
                CaptionApplied=!SystemInformation.HighContrast;
                DwmSetWindowAttribute(Handle,36,ref ink,4);
            }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        protected float zoom;
        Size design;
        bool ready,scaling;
        readonly Dictionary<Control,Rectangle> fixedBoxes=new Dictionary<Control,Rectangle>();
        protected void Canvas(int width,int height){
            design=new Size(width,height);
            var screen=Screen.FromPoint(Cursor.Position);
            zoom=Fit(screen.WorkingArea,DisplayDpi.At(screen));
            ClientSize=Pixels();
        }
        protected void PlaceControl(Control button,int x,int y,int w,int h){
            fixedBoxes[button]=new Rectangle(x,y,w,h);
            button.Bounds=Pixels(fixedBoxes[button]);
        }
        protected void LayoutReady(){ready=true;}
        protected virtual void LayoutTiles(){}
        float Fit(Rectangle a,float dpi){
            return Math.Max(.45f,Math.Min(dpi,Math.Min((a.Width-44f)/design.Width,(a.Height-88f)/design.Height)));
        }
        int Unit(int size){return (int)Math.Round(zoom*size);}
        Size Pixels(){return new Size(Unit(design.Width),Unit(design.Height));}
        Rectangle Pixels(Rectangle logical){
            return Rectangle.FromLTRB(Unit(logical.Left),Unit(logical.Top),Unit(logical.Right),Unit(logical.Bottom));
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeBox {public int L,T,R,B;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x02E0&&ready&&!scaling&&m.LParam!=IntPtr.Zero){
                var r=(NativeBox)Marshal.PtrToStructure(m.LParam,typeof(NativeBox));
                var area=Screen.FromRectangle(Rectangle.FromLTRB(r.L,r.T,r.R,r.B)).WorkingArea;
                Reflow(area,(m.WParam.ToInt64()&65535)/96f,new Point(r.L,r.T));
                m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
        }
        internal void Reflow(Rectangle area,float scale,Point suggested){
            scaling=true;SuspendLayout();
            try{
                zoom=Fit(area,scale);
                ClientSize=Pixels();
                Location=new Point(Math.Max(area.Left,Math.Min(suggested.X,area.Right-Width)),
                    Math.Max(area.Top,Math.Min(suggested.Y,area.Bottom-Height)));
                foreach(var pair in fixedBoxes)pair.Key.Bounds=Pixels(pair.Value);
                LayoutTiles();
            }finally{ResumeLayout(false);scaling=false;}
            Invalidate(true);
        }
    }
}
