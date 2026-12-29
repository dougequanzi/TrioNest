using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nest
{
    internal class Layer : Form
    {
        private const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
        private const int ULW_ALPHA = 2, AC_SRC_ALPHA = 1;
        private bool ghost;
        private IntPtr dc, dib, previous, pixels;
        private Size surfaceSize;

        public Layer():this(false){}
        readonly bool passiveTopmost;
        protected Layer(bool passive)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            passiveTopmost=passive;
            if(!passive)TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                // Set WS_EX_TOPMOST at creation for transient drag overlays.
                // Form.TopMost otherwise calls SetWindowPos during CreateHandle.
                if(passiveTopmost)cp.ExStyle|=0x8;
                if (ghost) cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public bool Ghost
        {
            get { return ghost; }
            set
            {
                if (ghost == value) return;
                ghost = value;
                if (IsHandleCreated) UpdateStyles();
            }
        }

        protected override void WndProc(ref Message m){
            // The renderer owns the physical pixels and position of layered windows.
            if(m.Msg==0x02E0){m.Result=IntPtr.Zero;return;}
            base.WndProc(ref m);
        }

        // Call on the UI thread. The caller retains ownership of the bitmap.
        public void Present(Bitmap image, int screenX, int screenY)
        {
            if (image == null) throw new ArgumentNullException("image");
            if (IsDisposed || Disposing) throw new ObjectDisposedException(GetType().Name);
            IntPtr window = Handle;
            Size size = image.Size;
            if (size != surfaceSize) CreateSurface(size);

            // GDI+ copies directly into the top-down DIB and premultiplies once.
            BitmapData data = new BitmapData {
                Width = size.Width, Height = size.Height, Stride = checked(size.Width * 4),
                PixelFormat = PixelFormat.Format32bppPArgb, Scan0 = pixels
            };
            BitmapData locked = image.LockBits(new Rectangle(Point.Empty, size),
                ImageLockMode.ReadOnly | ImageLockMode.UserInputBuffer, data.PixelFormat, data);
            image.UnlockBits(locked);

            Point dest = new Point(screenX, screenY), source = Point.Empty;
            Blend blend = new Blend { SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            if (!UpdateLayeredWindow(window, IntPtr.Zero, ref dest, ref size, dc,
                                     ref source, 0, ref blend, ULW_ALPHA))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        private void CreateSurface(Size size)
        {
            ReleaseSurface();
            BitmapInfo info = new BitmapInfo {
                HeaderSize = Marshal.SizeOf(typeof(BitmapInfo)),
                Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32
            };
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                dib = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                previous = SelectObject(dc, dib);
                if (previous == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                surfaceSize = size;
            }
            catch
            {
                ReleaseSurface();
                throw;
            }
        }

        // UpdateLayeredWindow moves the HWND directly. WinForms can retain
        // the previous Bounds even when the desktop surface has already moved.
        internal Rectangle DesktopSurface {get{return new Rectangle(PointToScreen(Point.Empty),surfaceSize);}}

        protected void ReleaseSurface()
        {
            if (previous != IntPtr.Zero) SelectObject(dc, previous);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            previous = dib = dc = pixels = IntPtr.Zero;
            surfaceSize = Size.Empty;
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseSurface();
            base.Dispose(disposing);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public int HeaderSize, Width, Height;
            public ushort Planes, BitCount;
            public int Compression, ImageSize, XPelsPerMeter, YPelsPerMeter, ColorsUsed, ColorsImportant;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Blend
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr dstDC,
            ref Point dest, ref Size size, IntPtr srcDC, ref Point source, int colorKey,
            ref Blend blend, int flags);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info,
            int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);
    }
}
