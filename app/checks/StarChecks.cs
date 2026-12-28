using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace Nest {
    internal sealed partial class Room {
        void CheckCatch(Pet p,bool right){
            var expected=art.StarHand(p.Id,p.Feet.X,p.Feet.Y,p.BodyHeight,right);
            var centre=star.PointToScreen(new Point(star.Width/2,star.Height/2));
            Require(star.Visible&&p.Pose=="pass_star"&&Math.Abs(centre.X-expected.X)<=1.1&&
                Math.Abs(centre.Y-expected.Y)<=1.1&&p.Hit(p.PointToClient(Point.Round(expected))),
                "visible star meets painted palm and mirrored click target, actor "+p.Id+" right="+right);
        }
        void CheckStarHands(){
            Fresh();
            var d=pets[0];var c=pets[2];var area=d.Area;
            int w=(int)(2.85*h),height=(int)(1.74*h);
            var origin=new Point(area.Left+(area.Width-w)/2,area.Bottom-height);
            using(var sheet=Art.New(3*w,2*height))
            using(var g=Art.PenBoard(sheet)){
                g.Clear(LedgerPaint.Paper);
                for(int row=0;row<2;row++){
                    bool right=row==0;
                    d.Place(origin.X+(right?.69f:2.16f)*h,area.Bottom-.1f*h,area,h,false);
                    c.Place(origin.X+(right?2.16f:.69f)*h,area.Bottom-.1f*h,area,h,false);
                    Invite(0,2,"pass");
                    for(int i=0;i<3;i++){
                        now=launch+Toss*.5*i;TickScene();Draw();
                        if(i==0)CheckCatch(d,right);
                        if(i==2)CheckCatch(c,!right);
                        var pos=new Point(origin.X-i*w,origin.Y-row*height);
                        var clip=g.Save();g.SetClip(new Rectangle(i*w,row*height,w,height));
                        d.DrawPreview(g,pos);c.DrawPreview(g,pos);star.DrawPreview(g,pos);g.Restore(clip);
                    }
                    now=launch+1.085*Toss;TickScene();Draw();CheckCatch(c,!right);
                    now=launch+Turns*Toss+.25;TickScene();Draw();CheckCatch(d,right);
                    CancelScene();
                    Invite(2,0,"tease");now=launch+3.81;TickScene();Draw();CheckCatch(c,!right);
                    CancelScene();
                }
                sheet.Save("star-pass.png",ImageFormat.Png);
            }
            // Check both orders, staggered heights and a ceiling just above the dragon.
            foreach(int id in new[]{0,1,2})foreach(int sign in new[]{-1,1}){
                int other=(id+1)%3,ax=300,bx=300+sign*215;
                var palm=art.StarHand(other,bx,180,138,sign<0);
                foreach(double t in new[]{2.22,2.30,2.40}){
                    var f=WorkStage(art,"after",id,other,t,ax,230,bx,180,138,24);
                    Require(f.B=="pass_star"&&Math.Abs(f.X-palm.X)<.1&&Math.Abs(f.Y-palm.Y)<.1,
                        "after-work handoff holds the same palm across the reversal, actor "+other);
                }
            }
            // Both wrists remain reachable when the two characters overlap horizontally.
            Fresh();
            d.Place(area.Left+1.25f*h,area.Top+1.14f*h,area,h,false);
            c.Place(area.Left+1.51f*h,area.Top+1.8f*h,area,h,false);
            Invite(0,2,"pass");CheckCatch(d,false);
            now=launch+.5*Toss;TickScene();Draw();
            Require(star.Top>=area.Top,"a throw near the ceiling shortens its arc");
            now=launch+Toss;TickScene();Draw();CheckCatch(c,false);
            Fresh();Stars(false);
            for(int k=1;k<=Turns;k++){
                now=launch+(k-.06)*Toss;TickScene();Draw();
                var recipient=players[k%players.Count];CheckCatch(recipient,HandRight(recipient));
                var point=star.Location;
                now=launch+(k+.06)*Toss;TickScene();Draw();
                Require(star.Location==point&&recipient.Pose=="pass_star","three-way relay keeps its catch through turn "+k);
            }
            CancelScene();Fresh();
        }
    }
}
