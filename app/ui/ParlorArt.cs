using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

namespace Nest {
    // Source rectangles are PNG pixels. Everything else is on the 560 x 380 stage.
    internal sealed class ParlorSpec {
        public int[] Canvas {get;set;}
        public int[] RoomPixels {get;set;}
        public int[] FurniturePixels {get;set;}
        public int[] Sill {get;set;}
        public int[] Drop {get;set;}
        public int[] Mat {get;set;}
        public int[] Eaves {get;set;}
        public int[] Window {get;set;}
        public int[] Floor {get;set;}
        public int[] Desk {get;set;}
        public int[] Table {get;set;}
        public int[] Lamp {get;set;}
        public int[] DeskPad {get;set;}
        public int[] Cushion {get;set;}
        public int[][] Seats {get;set;}
        public string[] Layers {get;set;}
        internal PointF Threshold {get{return new PointF(Sill[0],Sill[1]);}}
        static Rectangle Rect(int[] a,int i=0){return new Rectangle(a[i],a[i+1],a[i+2],a[i+3]);}
        internal RectangleF DeskBounds {get{return Rect(Desk,4);}}
        internal RectangleF TableBounds {get{return Rect(Table,4);}}
        internal bool Entrance(PointF pt){
            if(Rect(Mat).Contains(Point.Truncate(pt)))return true;
            var r=Rect(Drop);
            if(!r.Contains(Point.Truncate(pt)))return false;
            float dx=pt.X-r.Left-r.Width/2f,dy=Math.Min(0,pt.Y-r.Top-r.Width/2f);
            return dx*dx+dy*dy<=r.Width*r.Width*.25f;
        }
        internal bool Roof(PointF pt){
            for(int i=2;i<Eaves.Length;i+=2)if(pt.X<=Eaves[i]){
                float w=(pt.X-Eaves[i-2])/(Eaves[i]-Eaves[i-2]);
                return pt.Y<=Eaves[i-1]+(Eaves[i+1]-Eaves[i-1])*w;
            }
            return false;
        }
        internal static ParlorSpec Read(string text){
            var spec=new JavaScriptSerializer().Deserialize<ParlorSpec>(text);
            if(spec==null||spec.Canvas==null||!spec.Canvas.SequenceEqual(new[]{560,380})||
                spec.Seats==null||spec.Seats.Length!=3||spec.Seats.Any(s=>s==null||s.Length!=3||s[2]<=0)||
                spec.Sill==null||spec.Sill.Length!=2||spec.Drop==null||spec.Drop.Length!=4||spec.Mat==null||spec.Mat.Length!=4||
                spec.RoomPixels==null||spec.RoomPixels.Length!=2||spec.FurniturePixels==null||spec.FurniturePixels.Length!=2||
                new[]{spec.Eaves,spec.Window,spec.Floor}.Any(v=>v==null||v.Length<6||v.Length%2!=0)||
                new[]{spec.Desk,spec.Table,spec.Lamp,spec.DeskPad,spec.Cushion}.Any(v=>v==null||v.Length!=8||
                    !new Rectangle(0,0,spec.FurniturePixels[0],spec.FurniturePixels[1]).Contains(Rect(v))||
                    !new Rectangle(0,0,560,380).Contains(Rect(v,4)))||!spec.Entrance(spec.Threshold))
                throw new InvalidDataException("客厅锚点不完整。");
            return spec;
        }
    }

    // Target-size cutouts live only while this room is visible. The original PNG
    // streams and their large decoded bitmaps are released during construction.
    internal sealed partial class ParlorArt : IDisposable {
        internal readonly ParlorSpec Spec;
        readonly Size size;
        readonly float k;
        Bitmap shell,desk,table,lamp,deskPad,cushion,canvas,actors;
        internal Bitmap Image {get{return canvas;}}
        internal long Bytes {get{
            long n=0;
            foreach(var b in new[]{shell,desk,table,lamp,deskPad,cushion,canvas,actors})if(b!=null)n+=4L*b.Width*b.Height;
            return n;
        }}
        internal bool Fits(ParlorLayout layout){return layout.Bounds.Size==size;}
        static void ReadPng(string name,int[] expected,Action<Bitmap> use){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("house/"+name+".png")){
                if(stream==null)throw new FileNotFoundException(name);
                using(var png=new Bitmap(stream)){
                    if(png.Width!=expected[0]||png.Height!=expected[1]||!ImageHasAlpha(png))
                        throw new InvalidDataException("客厅贴图尺寸或透明通道不符。");
                    use(png);
                }
            }
        }
        static bool ImageHasAlpha(Bitmap b){return System.Drawing.Image.IsAlphaPixelFormat(b.PixelFormat);}
        int Px(float n){return (int)Math.Round(k*n);}
        static Bitmap Resample(Bitmap input,Rectangle source,int w,int h){
            var tile=Art.New(Math.Max(1,w),Math.Max(1,h));
            try{
                using(var g=Art.PenBoard(tile))
                    g.DrawImage(input,new Rectangle(0,0,tile.Width,tile.Height),source,GraphicsUnit.Pixel);
                return tile;
            }catch{tile.Dispose();throw;}
        }
        Bitmap Cut(Bitmap atlas,int[] rect){
            return Resample(atlas,new Rectangle(rect[0],rect[1],rect[2],rect[3]),Px(rect[6]),Px(rect[7]));
        }
        internal ParlorArt(ParlorSpec spec,ParlorLayout layout){
            Spec=spec;size=layout.Bounds.Size;k=layout.Scale;
            try{
                ReadPng("room",spec.RoomPixels,b=>shell=Resample(b,new Rectangle(0,0,b.Width,b.Height),size.Width,size.Height));
                ReadPng("furniture",spec.FurniturePixels,b=>{
                    desk=Cut(b,spec.Desk);table=Cut(b,spec.Table);
                    deskPad=Cut(b,spec.DeskPad);
                    lamp=Cut(b,spec.Lamp);cushion=Cut(b,spec.Cushion);
                });
                canvas=Art.New(size.Width,size.Height);
            }catch{Dispose();throw;}
        }
        internal bool Solid(Point local){
            return local.X>=0&&local.Y>=0&&local.X<size.Width&&local.Y<size.Height&&
                canvas.GetPixel(local.X,local.Y).A>=96;
        }
        // Control centers on the blue roof, clear of the dormer and chimney.
        internal const int Zoom=425,Close=458,ControlY=99;
        internal static bool OnControl(PointF pt,int x){
            float dx=pt.X-x,dy=pt.Y-ControlY;
            return dx*dx+dy*dy<=225;
        }
        void Controls(Graphics g,bool large){
            var save=g.Save();
            g.ScaleTransform(k,k);
            using(var background=new SolidBrush(Color.FromArgb(195,58,44,111)))
            using(var rim=new Pen(Color.FromArgb(176,246,235,255),1.1f))
            using(var pen=new Pen(Color.FromArgb(255,252,232),1.95f)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                foreach(int x in new[]{Zoom,Close}){
                    g.FillEllipse(background,x-13,ControlY-13,26,26);
                    g.DrawEllipse(rim,x-13,ControlY-13,26,26);
                }
                int y=ControlY;
                g.DrawLine(pen,Zoom-5,y,Zoom+5,y);
                if(!large)g.DrawLine(pen,Zoom,y-5,Zoom,y+5);
                g.DrawLines(pen,new[]{new Point(Close-5,y-2),new Point(Close,y+3),new Point(Close+5,y-2)});
            }
            g.Restore(save);
        }
        bool InFront(PointF pt,Bitmap b,int[] rect){
            int x=Px(pt.X)-Px(rect[4]),y=Px(pt.Y)-Px(rect[5]);
            return x>=0&&x<b.Width&&y>=0&&y<b.Height&&b.GetPixel(x,y).A>80;
        }
        internal RoomPicture Picture;
        internal bool Embedded;
        int pictureKey;
        int[] Station(int id){return Picture==null?Spec.Seats[id]:Picture.Seats[id];}
        void SeatLight(Graphics g){
            if(Picture==null||Picture.Target<0)return;
            var s=Spec.Seats[Picture.Target];
            var color=Picture.Blocked?Color.FromArgb(201,78,104):Color.FromArgb(74,186,137);
            using(var wash=new SolidBrush(Color.FromArgb(95,color)))
            using(var edge=new Pen(color,2)){
                g.FillEllipse(wash,s[0]-42,s[1]-10,84,20);
                g.DrawEllipse(edge,s[0]-42,s[1]-10,84,20);
            }
        }
        internal int ResidentAt(Art art,PointF point){
            if(OnFurniture(point))return -1;
            for(int id=2;id>=0;id--){
                var seat=Station(id);
                if(last[id]==null)continue;
                int feet=RoomSeats.Feet(seat,id,last[id]);
                if(Math.Abs(point.X-seat[0])<seat[2]*.43f&&point.Y<=feet&&
                    point.Y>feet-art.Height(id,last[id],seat[2]))return id;
            }
            return -1;
        }
        void Prop(Graphics g,Bitmap prop,int[] r,float angle=0){
            int x=Px(r[4]),y=Px(r[5]);
            if(angle==0){g.DrawImageUnscaled(prop,x,y);return;}
            var s=g.Save();
            g.TranslateTransform(x+prop.Width/2f,y);g.RotateTransform(angle);
            g.DrawImageUnscaled(prop,-prop.Width/2,0);
            g.Restore(s);
        }
        void Light(Graphics g,bool active){
            if(!active)return;
            var s=g.Save();g.ScaleTransform(k,k);
            var r=Spec.Drop;
            using(var path=new GraphicsPath()){
                path.AddArc(r[0],r[1],r[2],r[2],180,180);
                path.AddLine(r[0]+r[2],r[1]+r[2]/2,r[0]+r[2],r[1]+r[3]);
                path.AddLine(r[0]+r[2],r[1]+r[3],r[0],r[1]+r[3]);path.CloseFigure();
                using(var warm=new SolidBrush(Color.FromArgb(83,255,214,98)))g.FillPath(warm,path);
                using(var pen=new Pen(Color.FromArgb(255,255,233,127),3))g.DrawPath(pen,path);
            }
            g.Restore(s);
        }
        readonly string[] last=new string[3];
        bool steady,lastLight,lastLarge;
        internal bool Changed(string[] poses,bool light,bool large){
            return !steady||(Picture!=null&&pictureKey!=Picture.Key())||lastLarge!=large||lastLight!=light||poses[0]!=last[0]||poses[1]!=last[1]||poses[2]!=last[2];
        }
        static double Ease(double value){
            double u=Math.Max(0,Math.Min(1,value));return u*u*(3-2*u);
        }
        void People(Graphics g,Art art,string[] poses){
            var save=g.Save();
            g.ScaleTransform(k,k);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            SeatLight(g);
            for(int i=0;i<3;i++){
                if(poses[i]==null)continue;
                var seat=Station(i);
                // Keep the shadow under the seated weight, off the sofa front.
                float w=seat[2]*.25f;
                using(var edge=new SolidBrush(Color.FromArgb(28,66,39,88)))
                using(var core=new SolidBrush(Color.FromArgb(54,66,39,88))){
                    g.FillEllipse(edge,seat[0]-w,seat[1]-6,2*w,13);
                    g.FillEllipse(core,seat[0]-w*.78f,seat[1]-4,1.56f*w,8);
                }
                art.Draw(g,i,poses[i],seat[0],RoomSeats.Feet(seat,i,poses[i]),seat[2]);
            }
            if(Picture!=null&&Picture.DrawProps!=null&&Picture.Frame>0&&!Picture.OverDesk)
                Picture.DrawProps(g,art,Picture.Seats,poses,1);
            g.Restore(save);
        }
        internal void Paint(Art art,string[] poses,bool light,bool large,double seconds,ParlorLayout layout,Bitmap villa){
            steady=seconds>=.65;
            double people=Ease((seconds-.42)/.21);
            using(var g=Graphics.FromImage(canvas)){
                g.CompositingMode=CompositingMode.SourceCopy;
                if(seconds>=.42)g.DrawImageUnscaled(shell,0,0);
                else g.Clear(Color.Transparent);
                g.CompositingMode=CompositingMode.SourceOver;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.InterpolationMode=InterpolationMode.Bilinear;
                if(seconds<.42)Unfold(g,layout,villa,seconds);
                if(seconds>=.42){
                    WindowLight(g);
                    Light(g,light);
                    float swing=steady?0:(float)(Math.Sin(people*2*Math.PI)*10*(1-people));
                    Prop(g,lamp,Spec.Lamp,swing);
                    Prop(g,deskPad,Spec.DeskPad);
                    Prop(g,cushion,Spec.Cushion);
                    if(steady){
                        if(actors!=null){actors.Dispose();actors=null;}
                        People(g,art,poses);
                    }else if(people>0){
                        int top=Px(121);
                        if(actors==null)actors=Art.New(size.Width,Math.Max(1,Px(220)));
                        using(var a=Graphics.FromImage(actors)){
                            a.Clear(Color.Transparent);
                            a.TranslateTransform(0,-top);
                            People(a,art,poses);
                        }
                        Blit(g,actors,new Rectangle(0,top+Px((float)(10*(1-people))),actors.Width,actors.Height),
                            new Rectangle(Point.Empty,actors.Size),(float)people);
                    }
                    Prop(g,desk,Spec.Desk);
                    // A bowl on the desk belongs above its top and behind the tea table.
                    if(Picture!=null&&Picture.DrawProps!=null&&Picture.OverDesk&&people>0){
                        var save=g.Save();
                        g.ScaleTransform(k,k);
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                        Picture.DrawProps(g,art,Picture.Seats,poses,(float)people);
                        g.Restore(save);
                    }
                    Prop(g,table,Spec.Table);
                }
                if(steady&&!Embedded)Controls(g,large);
            }
            pictureKey=Picture==null?0:Picture.Key();
            lastLarge=large;lastLight=light;Array.Copy(poses,last,3);
        }
        public void Dispose(){
            foreach(var b in new[]{shell,desk,table,lamp,deskPad,cushion,canvas,actors})if(b!=null)b.Dispose();
            shell=desk=table=lamp=deskPad=cushion=canvas=actors=null;
        }
    }
}
