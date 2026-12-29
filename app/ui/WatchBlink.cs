using System.Drawing;
using System.Drawing.Drawing2D;

namespace Nest {
    internal sealed partial class Art {
        // Eyelids are registered to the original 512px seated frame, never to
        // another pose, a replacement skin, or a mirrored character.
        internal bool CanWatchBlink(int id,string pose){
            return pose=="watch_up"&&Resolve(id,pose)==pose&&!Choose(id,pose).HasCustom(this);
        }
        internal void DrawWatchBlink(Graphics g,int id,float x,float feet,float h){
            var frame=Choose(id,"watch_up");
            float scale=h/spec.character_reference_height_px;
            var saved=g.Save();
            g.TranslateTransform(x-frame.anchor_x*scale,feet-spec.character_baseline_y*scale);
            g.ScaleTransform(scale,scale);
            if(id==0){
                Lid(g,202,237,-10,43,33,false,Color.FromArgb(89,55,75));
                Lid(g,272,229,-5,46,34,true,Color.FromArgb(89,55,75));
            }else if(id==1){
                Lid(g,178,219,-9,38,32,false,Color.FromArgb(52,42,61));
                Lid(g,245,219,8,39,32,true,Color.FromArgb(52,42,61));
            }else{
                Lid(g,207,242,-7,43,37,false,Color.FromArgb(89,34,60));
                Lid(g,283,236,2,47,38,true,Color.FromArgb(87,35,44));
            }
            g.Restore(saved);
        }
        static void Lid(Graphics g,float x,float y,float turn,float width,float height,bool right,Color ink){
            var saved=g.Save();
            g.TranslateTransform(x,y);g.RotateTransform(turn);g.ScaleTransform((right?-1:1)*width/40,height/34);
            using(var shape=new GraphicsPath())
            using(var skin=new LinearGradientBrush(new Point(0,-24),new Point(0,24),
                Color.FromArgb(255,231,216),Color.FromArgb(255,233,227)))
            using(var lash=new Pen(ink,3.8f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                shape.AddBezier(-22,0,-17,-21,9,-26,19,-8);
                shape.AddBezier(19,-8,23,0,19,17,12,17);
                shape.AddBezier(12,17,-5,21,-15,16,-22,0);
                g.FillPath(skin,shape);
                g.DrawBezier(lash,-15,1,-11,7,3,10,13,3);
                lash.Width=2.4f;
                g.DrawLine(lash,-13,4,-18,4);
            }
            g.Restore(saved);
        }
    }
}
