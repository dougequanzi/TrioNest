using System;
using System.Drawing;

namespace Nest {
    // All locations are screen pixels except for the 560 x 380 artwork coordinates.
    // The pinned villa is always the input, even after clamping on a small display.
    internal sealed class ParlorLayout {
        internal const int Width=560,Height=380;
        internal readonly Rectangle Bounds;
        internal readonly Point Start,End;
        internal readonly float Scale;

        internal ParlorLayout(Rectangle door,Rectangle work,float scale,PointF sill){
            Start=new Point(door.Left+door.Width/2,door.Top+(int)(door.Height*HouseLayer.SillY));
            if(work.Width<=0||work.Height<=0||door.Width<=0||door.Height<=0){
                Bounds=Rectangle.Empty;Scale=1;End=Start;
                return;
            }
            if(!(scale>0)||float.IsInfinity(scale))scale=1;
            Scale=Math.Min(scale,Math.Min(work.Width/(float)Width,work.Height/(float)Height));
            int w=Math.Max(1,(int)Math.Round(Width*Scale));
            int h=Math.Max(1,(int)Math.Round(Height*Scale));
            int dx=Offset(sill.X,Width,w),dy=Offset(sill.Y,Height,h);
            int left=Math.Max(work.Left,Math.Min(Start.X-dx,work.Right-w));
            int top=Math.Max(work.Top,Math.Min(Start.Y-dy,work.Bottom-h));
            Bounds=new Rectangle(left,top,w,h);
            End=new Point(left+dx,top+dy);
        }
        int Offset(float value,int logical,int pixels){
            int rounded=(int)Math.Round(value*Scale);
            // Interior points must still hit the last pixel on very small displays.
            return value>=0&&value<logical?Math.Min(rounded,pixels-1):rounded;
        }
        internal Point Map(PointF logical){
            if(Bounds.IsEmpty)return Point.Empty;
            return new Point(Bounds.Left+Offset(logical.X,Width,Bounds.Width),
                             Bounds.Top+Offset(logical.Y,Height,Bounds.Height));
        }
        internal PointF Local(Point screen){
            return new PointF((screen.X-Bounds.Left)/Scale,(screen.Y-Bounds.Top)/Scale);
        }
        internal Point Anchor(double progress){
            if(!(progress>0))return Start;
            if(progress>=1)return End;
            double t=progress*progress*(3-2*progress);
            return new Point(Start.X+(int)Math.Round((End.X-Start.X)*t),
                             Start.Y+(int)Math.Round((End.Y-Start.Y)*t));
        }
    }
}
