using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace Nest {
    // The artwork never changes the hit mask. The second layer is light, not
    // a second house: a pressed door and a successful drop use the same anchor.
    internal sealed partial class HouseLayer : Layer {
        readonly Bitmap source;
        Bitmap normal,lit;
        Bitmap shownImage;
        Point last;
        double pulse=-1;
        internal bool Target,Pressed;
        internal int Submissions {get;private set;}
        internal const float StarX=.5008f,StarY=.6459f,SillY=.8485f;
        internal HouseLayer(){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("house/house.png"))
            using(var input=new Bitmap(stream)){
                // Decode once. Keep a 4x master instead of a full illustration on the desktop.
                source=Art.New(352,352);
                using(var g=Art.PenBoard(source))g.DrawImage(input,new Rectangle(0,0,352,352));
            }
            Text="三小只同居屋  小屋入口";Cursor=Cursors.Hand;
        }
        static void Glow(Graphics g,float x,float y,float r,int strength){
            using(var path=new GraphicsPath()){
                path.AddEllipse(x-r,y-r,2*r,2*r);
                using(var glow=new PathGradientBrush(path)){
                    glow.CenterPoint=new PointF(x,y);
                    glow.CenterColor=Color.FromArgb(strength,255,252,184);
                    glow.SurroundColors=new[]{Color.FromArgb(0,255,165,36)};
                    g.FillPath(glow,path);
                }
            }
        }
        void Prepare(int n){
            if(normal!=null&&normal.Width==n)return;
            ReleaseImages();
            normal=Art.New(n,n);
            using(var g=Art.PenBoard(normal))g.DrawImage(source,new Rectangle(0,0,n,n));
            lit=Art.New(n,n);
            using(var g=Art.PenBoard(lit)){
                g.DrawImageUnscaled(normal,0,0);
                g.ScaleTransform(n,n);
                Glow(g,StarX,StarY,.24f,124);
                Glow(g,StarX,StarY,.075f,80);
                Glow(g,.27f,.64f,.14f,132);Glow(g,.73f,.64f,.14f,132);
                using(var pen=new Pen(Color.FromArgb(255,255,237,133),.022f)){
                    g.DrawArc(pen,.395f,.545f,.21f,.21f,180,180);
                    g.DrawLine(pen,.395f,.646f,.395f,SillY);
                    g.DrawLine(pen,.605f,.646f,.605f,SillY);
                }
            }
        }
        internal void Flash(double now){pulse=now;}
        internal bool Pulsing(double now){return pulse>=0&&now>=pulse&&now-pulse<.38;}
        internal void ClearEffects(){pulse=-1;Pressed=Target=false;}
        internal void PaintHouse(Rectangle box,double now){
            Prepare(box.Width);
            bool flash=Pulsing(now);
            var image=Compress?Compressed():Target||Pressed||flash?lit:normal;
            var pos=box.Location;
            if(flash&&SystemInformation.IsMenuAnimationEnabled)
                pos.Y-=(int)Math.Round(.045*box.Height*Math.Sin(Math.PI*(now-pulse)/.38));
            if(Visible&&image==shownImage&&pos==last)return;
            Present(image,pos.X,pos.Y);last=pos;shownImage=image;Submissions++;
            if(!Visible)Show();
        }
        internal Bitmap ImageAt(int edge,bool light){
            Prepare(edge);
            return light?lit:normal;
        }
        internal bool Solid(Point point){
            if(LooksInside)return !Ghost&&parlor.Solid(point);
            return !Ghost&&normal!=null&&point.X>=0&&point.Y>=0&&point.X<normal.Width&&point.Y<normal.Height
                &&normal.GetPixel(point.X,point.Y).A>=96;
        }
        protected override void WndProc(ref Message msg){
            if(msg.Msg==0x84&&!Capture&&normal!=null){
                long pt=msg.LParam.ToInt64();
                if(!Solid(PointToClient(new Point((short)pt,(short)(pt>>16))))){
                    msg.Result=new IntPtr(-1);return;
                }
            }
            base.WndProc(ref msg);
        }
        void ReleaseImages(){
            if(normal!=null)normal.Dispose();
            if(lit!=null)lit.Dispose();
            if(pressed!=null)pressed.Dispose();
            shownImage=normal=lit=pressed=null;
        }
        protected override void Dispose(bool disposing){
            if(disposing){UnloadRoom();ReleaseImages();source.Dispose();}
            base.Dispose(disposing);
        }
    }
}
