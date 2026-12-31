using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;

namespace Nest {
    // All WinRT resources live on one MTA worker. This interface intentionally
    // has no monitor overload. We never ask Windows to suppress its capture border.
    internal sealed class WatchCapture : IDisposable {
        [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IGraphicsCaptureItemInterop {
            void CreateForWindow(IntPtr window,ref Guid iid,out IntPtr item);
        }
        GraphicsCaptureItem item;
        Direct3D11CaptureFramePool pool;
        GraphicsCaptureSession session;
        SizeInt32 size;
        internal readonly WatchSurface Surface=new WatchSurface();
        internal volatile bool Closed;
        internal bool Resized;
        void OnClosed(GraphicsCaptureItem source,object state){Closed=true;}
        static void Validate(SizeInt32 size){
            if(size.Width<32||size.Height<32||size.Width>16384||size.Height>16384||
               (long)size.Width*size.Height>36000000)throw new InvalidOperationException("Invalid capture size");
        }
        internal void Prepare(IntPtr hwnd){
            if(hwnd==IntPtr.Zero||!GraphicsCaptureSession.IsSupported())throw new NotSupportedException();
            var interop=(IGraphicsCaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var iid=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            IntPtr handle=IntPtr.Zero;
            try{
                interop.CreateForWindow(hwnd,ref iid,out handle);
                item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(handle);
            }finally{if(handle!=IntPtr.Zero)Marshal.Release(handle);}
            item.Closed+=OnClosed;
            size=item.Size;Validate(size);
            Surface.Initialize();
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(Surface.Device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,size);
            session=pool.CreateCaptureSession(item);
            // OS-specific optional controls. Sampling is independently gated by the worker.
            Optional("IsCursorCaptureEnabled",false);
            ExcludeSecondaryWindows(session,typeof(GraphicsCaptureSession).GetProperty("IncludeSecondaryWindows"));
            Optional("MinUpdateInterval",TimeSpan.FromMilliseconds(250));
        }
        void Optional(string name,object value){
            var p=typeof(GraphicsCaptureSession).GetProperty(name);
            if(p==null||!p.CanWrite)return;
            try{p.SetValue(session,value,null);}
            catch(TargetInvocationException){} // Cursor and rate are best effort.
        }
        static bool MissingCaptureOption(Exception error){
            if(error is TargetInvocationException)error=error.InnerException;
            if(error==null||error.InnerException!=null)return false;
            return error is MissingMemberException||error is NotImplementedException||
                error is NotSupportedException||
                error.HResult==unchecked((int)0x80004002)|| // E_NOINTERFACE
                error.HResult==unchecked((int)0x80004001)|| // E_NOTIMPL
                error.HResult==unchecked((int)0x80070032);  // ERROR_NOT_SUPPORTED
        }
        internal static void ExcludeSecondaryWindows(object target,PropertyInfo option){
            // Before Windows 11 24H2 the window item has no secondary-window
            // option. On newer systems its default is false. Never retry with
            // a different capture target, or forgive a permission failure.
            if(option==null)return;
            if(!option.CanRead||option.PropertyType!=typeof(bool))
                throw new InvalidOperationException("Cannot verify capture scope");
            try{if(option.CanWrite)option.SetValue(target,false,null);}
            catch(Exception ex){if(!MissingCaptureOption(ex))throw;}
            try{
                if((bool)option.GetValue(target,null))
                    throw new InvalidOperationException("Secondary windows enabled");
            }catch(Exception ex){if(!MissingCaptureOption(ex))throw;}
        }
        internal void Start(){if(Closed)throw new InvalidOperationException();session.StartCapture();}
        internal bool TryRead(){
            Resized=false;
            using(var frame=pool.TryGetNextFrame()){
                if(frame==null)return false;
                var current=frame.ContentSize;
                if(current.Width<32||current.Height<32){
                    Resized=true;Surface.Clear();return false;
                }
                Validate(current);
                if(current.Width==size.Width&&current.Height==size.Height){
                    using(var input=frame.Surface)
                        if(Surface.Read(input,current.Width,current.Height))return true;
                    // A previous-size surface raced the new content size.
                    // Drop it and recreate the existing pool, never switch targets.
                }
                size=current;
            }
            Resized=true;Surface.Clear();
            pool.Recreate(Surface.Device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,size);
            return false;
        }
        public void Dispose(){
            if(item!=null){try{item.Closed-=OnClosed;}catch(Exception){}}
            try{if(session!=null)session.Dispose();}
            finally{
                try{if(pool!=null)pool.Dispose();}
                finally{
                    try{if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);}
                    finally{Surface.Dispose();session=null;pool=null;item=null;}
                }
            }
        }
    }
}
