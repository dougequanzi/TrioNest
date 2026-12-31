using System;
using System.Runtime.InteropServices;
using Windows.Graphics.DirectX.Direct3D11;

namespace Nest {
    // A mapped BGRA8 frame can have padded rows. Keep just two source rows
    // during sampling, and a packed thumbnail until the worker consumes it.
    internal sealed class WatchSampler {
        internal readonly int Width,Height;
        internal readonly byte[] Pixels;
        readonly int sourceHeight,rowBytes,xStep,yStep;
        readonly int[] columns;
        readonly byte[] top,bottom;

        // First of two adjacent pixels around each output cell's centre.
        // The taps coincide on an axis that is already at its target size.
        static int First(int i,int source,int target){
            return source==target?i:((2*i+1)*source-target)/(2*target);
        }
        internal WatchSampler(int w,int h){
            if(w<1||h<1||w>16384||h>16384)throw new ArgumentOutOfRangeException();
            double scale=Math.Min(1,160.0/Math.Max(w,h));
            Width=Math.Max(1,(int)Math.Round(w*scale));Height=Math.Max(1,(int)Math.Round(h*scale));
            Pixels=new byte[4*Width*Height];
            sourceHeight=h;rowBytes=4*w;
            xStep=Width==w?0:4;yStep=Height==h?0:1;
            if(xStep==0&&yStep==0)return;
            columns=new int[Width];
            for(int x=0;x<Width;x++)columns[x]=4*First(x,w,Width);
            top=new byte[rowBytes];bottom=yStep==0?top:new byte[rowBytes];
        }
        internal void Copy(IntPtr source,int pitch){
            try{
                if(source==IntPtr.Zero||pitch<rowBytes||pitch>int.MaxValue/sourceHeight)
                    throw new InvalidOperationException("Invalid frame layout");
                if(top==null){
                    for(int y=0;y<Height;y++)
                        Marshal.Copy(IntPtr.Add(source,y*pitch),Pixels,y*rowBytes,rowBytes);
                    return;
                }
                int offset=0;
                for(int y=0;y<Height;y++){
                    int row=First(y,sourceHeight,Height);
                    Marshal.Copy(IntPtr.Add(source,row*pitch),top,0,rowBytes);
                    if(yStep!=0)Marshal.Copy(IntPtr.Add(source,(row+1)*pitch),bottom,0,rowBytes);
                    for(int x=0;x<Width;x++){
                        int left=columns[x],right=left+xStep;
                        for(int c=0;c<4;c++)
                            Pixels[offset++]=(byte)((top[left+c]+top[right+c]+bottom[left+c]+bottom[right+c]+2)/4);
                    }
                }
            }catch{
                Clear();throw;
            }finally{
                if(top!=null)Array.Clear(top,0,rowBytes);
                if(yStep!=0)Array.Clear(bottom,0,rowBytes);
            }
        }
        internal void Clear(){Array.Clear(Pixels,0,Pixels.Length);}
    }

    // Only accepts an IDirect3DSurface supplied by the authorized WGC item.
    // The staging texture is reused. A desktop-sized managed bitmap is never created.
    internal sealed class WatchSurface : IDisposable {
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adapter,int driverType,IntPtr software,int flags,
            IntPtr levels,int count,int sdk,out IntPtr device,out int level,out IntPtr immediate);
        [DllImport("d3d11.dll")]
        static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr inspectable);

        [ComImport,Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDirect3DDxgiInterfaceAccess {
            void GetInterface(ref Guid iid,out IntPtr result);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Description {
            internal int Width,Height,Mips,ArraySize,Format,SampleCount,Quality,Usage,Bind,CPU,Misc;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Mapped {internal IntPtr Pixels;internal int Pitch,Depth;}
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int CreateTexture(IntPtr self,ref Description desc,IntPtr data,out IntPtr texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void CopyResource(IntPtr self,IntPtr destination,IntPtr source);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int MapResource(IntPtr self,IntPtr resource,int index,int mode,int flags,out Mapped mapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void UnmapResource(IntPtr self,IntPtr resource,int index);

        static T Method<T>(IntPtr ptr,int slot) where T:class {
            // d3d11.h ID3D11Device / ID3D11DeviceContext, including all inherited methods.
            IntPtr fn=Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),slot*IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(fn,typeof(T));
        }
        IntPtr device,context,staging;
        internal IDirect3DDevice Device {get;private set;}
        WatchSampler sampler;
        internal int Width {get{return sampler.Width;}}
        internal int Height {get{return sampler.Height;}}
        internal byte[] Pixels {get{return sampler.Pixels;}}
        CopyResource copy;
        MapResource map;
        UnmapResource unmap;
        int w,h;
        static void Release(ref IntPtr ptr){
            if(ptr!=IntPtr.Zero){Marshal.Release(ptr);ptr=IntPtr.Zero;}
        }
        internal void Initialize(){
            int level;
            // GPU, then the Windows software D3D implementation. Both still use WGC.
            int hr=D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out device,out level,out context);
            if(hr<0)Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out device,out level,out context));
            Guid iid=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            IntPtr dxgi=IntPtr.Zero,inspectable=IntPtr.Zero;
            try{
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device,ref iid,out dxgi));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out inspectable));
                Device=(IDirect3DDevice)Marshal.GetObjectForIUnknown(inspectable);
            }finally{Release(ref inspectable);Release(ref dxgi);}
            copy=Method<CopyResource>(context,47);
            map=Method<MapResource>(context,14);
            unmap=Method<UnmapResource>(context,15);
        }
        void Resize(int width,int height){
            if(width==w&&height==h&&staging!=IntPtr.Zero)return;
            Release(ref staging);Clear();
            var desc=new Description{Width=width,Height=height,Mips=1,ArraySize=1,Format=87,SampleCount=1,Usage=3,CPU=0x20000};
            Marshal.ThrowExceptionForHR(Method<CreateTexture>(device,5)(device,ref desc,IntPtr.Zero,out staging));
            w=width;h=height;
            sampler=new WatchSampler(w,h);
        }
        internal bool Read(IDirect3DSurface surface,int width,int height){
            var desc=surface.Description;
            if(desc.Width!=width||desc.Height!=height)return false;
            if((int)desc.Format!=87)
                throw new InvalidOperationException("Frame geometry changed");
            Resize(width,height);
            Guid textureId=new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
            IntPtr texture=IntPtr.Zero;
            try{
                ((IDirect3DDxgiInterfaceAccess)surface).GetInterface(ref textureId,out texture);
                copy(context,staging,texture);
            }finally{Release(ref texture);}
            Mapped data;
            Marshal.ThrowExceptionForHR(map(context,staging,0,1,0,out data));
            try{sampler.Copy(data.Pixels,data.Pitch);}
            finally{unmap(context,staging,0);}
            return true;
        }
        internal void Clear(){if(sampler!=null)sampler.Clear();}
        public void Dispose(){
            Clear();sampler=null;Release(ref staging);
            try{if(Device!=null)Device.Dispose();}
            finally{Device=null;Release(ref context);Release(ref device);}
        }
    }
}
