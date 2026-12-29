using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace Nest {
    internal sealed partial class Room {
        void CheckCatch(Pet p,bool right){
            var palm=art.StarHand(p.Id,p.Feet.X,p.Feet.Y,p.BodyHeight,right);
            var hit=p.PointToClient(Point.Round(palm));
            // The anchor marks the top edge of the hand. Check the solid portion
            // beneath that edge even when downsampling rounds the edge to alpha <128.
            bool reachable=false;
            for(int dy=0;dy<=2;dy++)reachable|=p.Hit(new Point(hit.X,hit.Y+dy));
            var bubble=art.BubbleAnchor(p.Id,p.Pose,p.BodyHeight);
            // UpdateLayeredWindow moves the native surface without refreshing
            // the WinForms Bounds cache immediately. Sample our own rendered layer.
            var origin=star.PointToScreen(Point.Empty);
            using(var pixels=Art.New(star.SurfaceSize.Width,star.SurfaceSize.Height)){
                using(var g=Art.PenBoard(pixels))star.DrawPreview(g,origin);
                int bottom=-1;
                for(int y=pixels.Height-1;y>=0&&bottom<0;y--)
                    for(int x=pixels.Width/2-1;x<=pixels.Width/2+1;x++)
                        if(pixels.GetPixel(x,y).A>=80){bottom=y;break;}
                Require(star.Visible&&bottom>=0&&p.Pose==(right?"pass_right":"pass_left")&&
                    Math.Abs(origin.X+pixels.Width*.5-palm.X)<=1.1&&Math.Abs(origin.Y+bottom+1-palm.Y)<=2.1&&
                    reachable&&Math.Abs(p.Bubble.Y-p.Feet.Y-bubble.Y)<1&&Math.Abs(p.Bubble.X-p.Feet.X-bubble.X)<1,
                    "star tip meets painted palm, hit region and bubble agree, actor "+p.Id+" right="+right+
                    " pose="+p.Pose+" h="+p.BodyHeight+" hit="+reachable+" palm="+palm+
                    " bubble offset="+bubble+" actual="+p.Bubble+" feet="+p.Feet+
                    " visible="+star.Visible+" bottom="+bottom+" layer="+origin+
                    " tip error="+(origin.X+pixels.Width*.5-palm.X)+","+(origin.Y+bottom+1-palm.Y));
            }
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
                    now=launch+Turns*Toss+.55;TickScene();Draw();CheckCatch(d,right);
                    CancelScene();
                    Invite(2,0,"tease");now=launch+3.81;TickScene();Draw();CheckCatch(c,!right);
                    CancelScene();
                }
                sheet.Save("star-pass.png",ImageFormat.Png);
            }
            // Compare the rendered bottom tip (y 219 in a 184px visible box)
            // against the hand, independently of the centre calculation under test.
            foreach(int id in new[]{0,1,2})foreach(int sign in new[]{-1,1})foreach(int size in new[]{98,138,184}){
                int other=(id+1)%3,ax=300,bx=300+sign*215;
                var palm=art.StarHand(other,bx,238,size,sign<0);
                bool stable=true;
                foreach(string kind in new[]{"after","relay"}){
                    var turns=kind=="after"?new[]{2.22,2.30,2.40}:new[]{3.65,3.8,3.94};
                    foreach(double t in turns){
                        var f=WorkStage(art,kind,id,other,t,ax,278,bx,238,size,24);
                        stable&=f.Prop=="prop_star_gold"&&f.B==(sign<0?"pass_right":"pass_left")&&
                            Math.Abs(f.X-palm.X)<.1&&Math.Abs(f.Y+f.Size*91/184-palm.Y)<.1;
                    }
                }
                Require(stable,"handover and after-work return share actual palm, actor "+other+" side "+sign+" size "+size);
            }
            Require(StarToss.Right(30,30,0,1)&&!StarToss.Right(30,30,1,0),"aligned feet choose opposite hands");
            // Both wrists remain reachable when the two characters overlap horizontally.
            Fresh();
            d.Place(area.Left+1.25f*h,area.Top+1.14f*h,area,h,false);
            c.Place(area.Left+1.51f*h,area.Top+1.8f*h,area,h,false);
            Invite(0,2,"pass");CheckCatch(d,true);
            now=launch+.5*Toss;TickScene();Draw();
            Require(star.PointToScreen(Point.Empty).Y>=area.Top,"a throw near the ceiling shortens its arc");
            now=launch+Toss;TickScene();Draw();CheckCatch(c,false);
            // Hit-test all six hands at each desktop size, including the catch hold.
            for(int size=0;size<3;size++){
                Fresh();SetSize(size);
                for(int id=0;id<3;id++){
                    var a=pets[id];var b=pets[(id+1)%3];
                    a.Place(area.Left+.7f*h,area.Bottom-4,area,h,false);
                    b.Place(area.Left+1.9f*h,area.Bottom-4,area,h,false);
                    Invite(a.Id,b.Id,"pass");CheckCatch(a,true);
                    now=launch+Toss;TickScene();Draw();CheckCatch(b,false);
                    CancelScene();
                }
            }
            Fresh();Stars(false);
            for(int k=1;k<=Turns;k++){
                now=launch+(k-.06)*Toss;TickScene();Draw();
                var recipient=players[k%players.Count];CheckCatch(recipient,HandRight(recipient));
                var point=star.PointToScreen(Point.Empty);
                now=launch+(k+.06)*Toss;TickScene();Draw();
                Require(star.PointToScreen(Point.Empty)==point&&StarToss.Holding(recipient.Pose),"three-way relay keeps its catch through turn "+k);
            }
            CancelScene();Fresh();
        }
    }
}
