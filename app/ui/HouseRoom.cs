using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class HouseLayer {
        ParlorArt parlor;
        Bitmap pressed;
        internal int ParlorCompositions {get;private set;}
        internal long ParlorBytes {get{return parlor==null?0:parlor.Bytes;}}
        internal bool LooksInside {get{return parlor!=null&&shownImage==parlor.Image;}}
        internal bool OnFurniture(PointF pt){return LooksInside&&parlor.OnFurniture(pt);}
        internal int ResidentAt(Art art,PointF pt){return LooksInside?parlor.ResidentAt(art,pt):-1;}
        internal Bitmap Snapshot(){return shownImage==null?null:(Bitmap)shownImage.Clone();}
        internal void UnloadRoom(){
            if(parlor==null)return;
            if(LooksInside)shownImage=null;
            parlor.Dispose();parlor=null;
        }
        internal void SuspendHouse(){
            ClearEffects();UnloadRoom();
            if(Visible)Hide();
            shownImage=null;ReleaseSurface();
        }
        internal void PrepareRoom(ParlorSpec spec,ParlorLayout layout,int edge){
            Prepare(edge);
            if(parlor!=null&&parlor.Fits(layout))return;
            UnloadRoom();
            parlor=new ParlorArt(spec,layout);
        }
        internal void PaintRoom(Art art,string[] poses,ParlorLayout layout,bool zoom,double phase,bool light,RoomPicture picture){
            parlor.Picture=picture;
            bool changed=phase<.65||parlor.Changed(poses,light,zoom);
            if(!changed&&LooksInside&&last==layout.Bounds.Location&&Visible)return;
            if(changed){
                parlor.Paint(art,poses,light,zoom,phase,layout,lit);
                ParlorCompositions++;
            }
            last=layout.Bounds.Location;shownImage=parlor.Image;
            Present(shownImage,last.X,last.Y);Submissions++;
            if(!Visible)Show();
        }
        internal double PressStart=-1;
        internal bool Compress;
        Bitmap Compressed(){
            if(pressed==null){
                int w=lit.Width,drop=Math.Max(1,(int)Math.Round(w*.045));
                pressed=Art.New(w,w);
                using(var g=Art.PenBoard(pressed))
                    g.DrawImage(lit,new Rectangle(0,drop,w,w-drop));
            }
            return pressed;
        }
    }
}
