using System;
using System.Drawing;

namespace Nest {
    internal sealed partial class Room {
        void CheckParlorLayout(){
            var sill=new PointF(380,275);
            var work=new Rectangle(-2080,-260,1920,1080);
            foreach(float dpi in new[]{1f,1.25f,1.5f,2f}){
                int n=(int)(88*dpi);
                var villa=new Rectangle(-1110,280,n,n);
                var center=new ParlorLayout(villa,work,dpi,sill);
                var source=new Point(villa.Left+n/2,villa.Top+(int)(n*HouseLayer.SillY));
                Require(center.Bounds.Size==new Size((int)(560*dpi),(int)(380*dpi))&&
                    center.Scale==dpi&&center.Start==source&&center.End==source&&
                    center.Map(sill)==source&&center.Anchor(.5)==source,
                    "unclamped parlor aligns both sills on negative monitor at "+dpi);
                bool corners=true;
                foreach(int x in new[]{work.Left,work.Right-n})
                foreach(int y in new[]{work.Top,work.Bottom-n}){
                    var edge=new Rectangle(x,y,n,n);
                    var layout=new ParlorLayout(edge,work,dpi,sill);
                    corners&=work.Contains(layout.Bounds)&&layout.Bounds.Size==center.Bounds.Size&&
                        (x==work.Left?layout.Bounds.Left==x:layout.Bounds.Right==work.Right)&&
                        (y==work.Top?layout.Bounds.Top==y:layout.Bounds.Bottom==work.Bottom)&&
                        layout.Start!=layout.End&&layout.End==layout.Map(sill)&&
                        layout.Anchor(-1)==layout.Start&&layout.Anchor(2)==layout.End;
                    var previous=layout.Start;
                    for(int frame=0;frame<=20;frame++){
                        var at=layout.Anchor(frame/20.0);
                        corners&=work.Contains(at)&&Math.Abs(at.X-layout.End.X)<=Math.Abs(previous.X-layout.End.X)&&
                            Math.Abs(at.Y-layout.End.Y)<=Math.Abs(previous.Y-layout.End.Y);
                        previous=at;
                    }
                    corners&=previous==layout.End;
                }
                Require(corners,"four corner placements stay visible and move sills without overshoot at "+dpi);
            }
            foreach(var area in new[]{new Rectangle(-375,22,351,268),new Rectangle(123,-213,710,190),
                                      new Rectangle(-14,20,29,15),new Rectangle(-1,-1,1,1)}){
                var icon=new HousePosition().Resolve(area,176);
                var fitted=new ParlorLayout(icon,area,2,sill);
                var logical=fitted.Local(fitted.End);
                Require(area.Contains(fitted.Bounds)&&fitted.Bounds.Contains(fitted.End)&&
                    (fitted.Bounds.Width==area.Width||fitted.Bounds.Height==area.Height)&&
                    Math.Abs(fitted.Bounds.Width-560*fitted.Scale)<=.51&&Math.Abs(fitted.Bounds.Height-380*fitted.Scale)<=.51&&
                    Math.Abs(logical.X-sill.X)*fitted.Scale<1&&Math.Abs(logical.Y-sill.Y)*fitted.Scale<1&&
                    fitted.Map(logical)==fitted.End,"one scale for artwork, sill and hit test at "+area.Size);
            }
            var pin=new HousePosition{X=.97,Y=.01};
            var original=pin.Resolve(work,132);
            var baseline=new ParlorLayout(original,work,1.5f,sill);
            bool stable=true;
            for(int i=0;i<100;i++){
                var opened=new ParlorLayout(pin.Resolve(work,132),work,1.5f,sill);
                stable&=opened.Bounds==baseline.Bounds&&opened.Anchor(1)==baseline.End&&
                    opened.Anchor(0)==baseline.Start&&pin.Resolve(work,132)==original;
            }
            Require(stable&&pin.X==.97&&pin.Y==.01,"100 edge openings never re-pin the collapsed villa");
            var missing=new ParlorLayout(original,Rectangle.Empty,1.5f,sill);
            Require(missing.Bounds.IsEmpty&&missing.Anchor(.5)==missing.Start,"removed display has no room surface");
        }
    }
}
