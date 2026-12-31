using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Nest {
    internal sealed partial class ParlorArt {
        // Keep all structural cuts in the same coordinate space as the room.
        // The cuts share original edge pixels. Once settled we can blit the
        // complete shell without seams or retaining several full-size copies.
        GraphicsPath CutPath(int[] line,bool roof){
            var path=new GraphicsPath();
            var points=new PointF[line.Length/2+(roof?2:0)];
            for(int i=0;i<line.Length;i+=2)points[i/2]=new PointF(line[i]*k,line[i+1]*k);
            if(roof){
                points[points.Length-2]=new PointF(size.Width+1,-1);
                points[points.Length-1]=new PointF(-1,-1);
            }
            path.AddPolygon(points);
            return path;
        }
        static void Blit(Graphics g,Bitmap b,Rectangle to,Rectangle from,float opacity){
            if(opacity<=0||to.Width<=0||to.Height<=0)return;
            if(opacity>=1){g.DrawImage(b,to,from,GraphicsUnit.Pixel);return;}
            using(var a=new ImageAttributes()){
                a.SetColorMatrix(new ColorMatrix{Matrix33=opacity});
                g.DrawImage(b,to,from.X,from.Y,from.Width,from.Height,GraphicsUnit.Pixel,a);
            }
        }
        void Plane(Graphics g,Region part,float dx,float dy,float amount){
            if(amount<=0)return;
            var state=g.Save();
            g.TranslateTransform(dx*k,dy*k);
            g.SetClip(part,CombineMode.Intersect);
            // Draw only the bounding box of the visible cut.
            var box=Rectangle.Intersect(Rectangle.Ceiling(g.ClipBounds),new Rectangle(Point.Empty,size));
            Blit(g,shell,box,box,amount);
            g.Restore(state);
        }
        void Unfold(Graphics g,ParlorLayout layout,Bitmap villa,double t){
            float open=(float)Ease(t/.42),lift=(float)Ease(t/.20);
            float back=(float)Ease((t-.045)/.15),floor=(float)Ease((t-.135)/.20);
            var anchor=layout.Anchor(t/.42);
            float x=anchor.X-layout.Bounds.Left,y=anchor.Y-layout.Bounds.Top;
            float scale=.14f+.86f*open;
            var saved=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
            g.TranslateTransform(layout.Bounds.Left-layout.End.X,layout.Bounds.Top-layout.End.Y);
            g.PixelOffsetMode=PixelOffsetMode.Half;
            using(var roofPath=CutPath(Spec.Eaves,true))
            using(var basePath=CutPath(Spec.Floor,false))
            using(var viewPath=CutPath(Spec.Window,false))
            using(var roof=new Region(roofPath))
            using(var boards=new Region(basePath))
            using(var view=new Region(viewPath))
            using(var left=new Region(new RectangleF(0,0,58*k,size.Height)))
            using(var right=new Region(new RectangleF(507*k,0,size.Width,size.Height)))
            using(var wall=new Region(new Rectangle(Point.Empty,size))){
                right.Intersect(new RectangleF(0,0,size.Width,220*k));
                foreach(var p in new[]{left,right,view}){p.Exclude(roof);p.Exclude(boards);}
                foreach(var p in new[]{left,right,roof,boards,view})wall.Exclude(p);
                Plane(g,wall,0,0,back);
                Plane(g,view,0,0,(float)Ease((t-.065)/.16));
                Plane(g,boards,0,-17*(1-floor),floor);
                Plane(g,left,120*(1-lift),0,lift);
                Plane(g,right,-70*(1-lift),0,lift);
                Plane(g,roof,0,0,(float)Ease(t/.13));
            }
            float furnish=(float)Ease((t-.27)/.15);
            if(furnish>0){
                Slide(g,lamp,Spec.Lamp,furnish,-9*(1-furnish));
                Slide(g,deskPad,Spec.DeskPad,furnish,8*(1-furnish));
                Slide(g,cushion,Spec.Cushion,furnish,8*(1-furnish));
                Slide(g,desk,Spec.Desk,furnish,TableLift(furnish));
                Slide(g,table,Spec.Table,furnish,TableLift(furnish));
            }
            g.Restore(saved);
            if(t<.24)Facade(g,villa,x,y,lift,t);
        }
        void Facade(Graphics g,Bitmap villa,float x,float y,float lift,double t){
            // A continuous roof, two shutters and a threshold. Only the shutters
            // translate sideways. Never split the attic window or the blue door.
            int w=villa.Width,h=villa.Height;
            int width=(int)Math.Round(w*(1+.68*lift));
            int top=(int)Math.Round(y-width*HouseLayer.SillY);
            int origin=(int)Math.Round(x-width*.5f);
            int far=Px(52*lift);
            float fade=1-(float)Ease((t-.096)/.105);
            float doorFade=1-(float)Ease((t-.135)/.105);
            var src=new Rectangle(0,0,w,h);
            var frame=new Rectangle(origin,top,width,width);
            using(var eaves=new GraphicsPath())
            using(var side=new Region(frame)){
                eaves.AddPolygon(new[]{new PointF(0,0),new PointF(1,0),new PointF(1,.56f),new PointF(.89f,.55f),
                    new PointF(.88f,.49f),new PointF(.79f,.49f),new PointF(.67f,.506f),new PointF(.5f,.465f),
                    new PointF(.33f,.506f),new PointF(.21f,.49f),new PointF(.12f,.49f),new PointF(.11f,.55f),new PointF(0,.56f)});
                using(var transform=new Matrix(width,0,0,width,origin,top))eaves.Transform(transform);
                side.Exclude(eaves);
                int mid=(int)Math.Round(.36*width);
                foreach(int d in new[]{-1,1,0}){
                    var s=g.Save();
                    bool left=d<0;
                    int dx=d*far;
                    g.TranslateTransform(dx,0);
                    g.SetClip(side,CombineMode.Replace);
                    g.SetClip(new Rectangle(d==0?origin+mid:left?origin:frame.Right-mid,top,
                        d==0?width-mid*2:mid,width),CombineMode.Intersect);
                    Blit(g,villa,frame,src,d==0?doorFade:fade);
                    g.Restore(s);
                }
                var save=g.Save();
                g.TranslateTransform(0,-Px(17*lift));
                g.SetClip(eaves);
                Blit(g,villa,frame,src,1-(float)Ease((t-.038)/.105));
                g.Restore(save);
            }
        }
        internal static float TableLift(float amount){return -9*(1-amount);}
        void Slide(Graphics g,Bitmap b,int[] rect,float amount,float dy){
            Blit(g,b,new Rectangle(Px(rect[4]),Px(rect[5]+dy),b.Width,b.Height),
                new Rectangle(0,0,b.Width,b.Height),amount);
        }
    }
}
