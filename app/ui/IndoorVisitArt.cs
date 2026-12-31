using System;
using System.Drawing;

namespace Nest {
    internal sealed partial class Room {
        static float VisitEase(double value){
            double u=Math.Max(0,Math.Min(1,value));
            return (float)(u*u*(3-2*u));
        }
        // Only the display copy moves. The saved seat and desktop feet are untouched.
        void Approach(IndoorVisit v,Pet p,int[] seat,string[] poses,int x,double t){
            double distance=Math.Min(t,v.Duration-t);
            if(!CanMove(p)||distance<=0)return;
            float f=VisitEase(distance/1.05);
            int dx=x-seat[0];
            // A short shuffle on a floor pad keeps the contact on its top.
            int contact=SeatId(p)<2&&Math.Abs(dx)<=24?seat[1]:319;
            seat[0]+=(int)Math.Round(dx*f);
            seat[1]+=(int)Math.Round((contact-seat[1])*f);
            seat[2]+=(int)Math.Round((121-seat[2])*f);
            if(distance>=1.05||Math.Abs(dx)<8)return;
            int step=(int)(t*4.6)%2;
            bool right=(dx>0)==(t<1.05);
            poses[p.Id]=(right?"move_right_":"move_left_")+(step+1);
            seat[1]-=(int)Math.Round(3*Math.Abs(Math.Sin(t*4.6*Math.PI)));
        }
        bool Appearing(IndoorVisit v,string[] poses){
            return v!=null&&ValidVisit()&&poses[v.From.Id]!=null&&poses[v.To.Id]!=null&&
                (v.Third==null||poses[v.Third.Id]!=null);
        }
        void ApplyVisit(int[][] seats,string[] poses){
            var v=visit;
            if(!Appearing(v,poses))return;
            double t=Math.Max(0,now-v.Started);
            int a=v.From.Id,b=v.To.Id;
            if(v.Kind=="star"){
                bool twoAlone=v.Third==null&&poses[3-a-b]==null;
                foreach(var p in pets){
                    if(!InVisit(p))continue;
                    int place=SeatId(p);
                    int mark=twoAlone?(place<SeatId(p.Id==a?v.To:v.From)?172:312):
                        place==0?153:place==1?288:413;
                    Approach(v,p,seats[p.Id],poses,mark,t);
                }
                if(t>=1.05&&v.Duration-t>=1.05)Rally(v,t,seats,poses,null);
                return;
            }
            int ax=seats[a][0],bx=seats[b][0],side=Math.Sign(bx-ax);
            int other=3-a-b;
            // Leave a lane to an uninvolved roommate. Never displace her to
            // create a shorter route or walk through her chair.
            bool between=poses[other]!=null&&Math.Abs(v.FromSeat-v.ToSeat)>1;
            int walk=Math.Min(between?10:180,Math.Max(0,Math.Abs(bx-ax)-119));
            Approach(v,v.From,seats[a],poses,ax+side*walk,t);
            if(t<1.05||t>v.Duration-1.05)return;
            bool right=side>0;
            // Waiting with a star is a visual aside, not a third participant.
            if(v.Working&&other==2&&poses[2]=="sit"&&VisitReady(pets[2]))
                poses[2]="signature_idle";
            if(v.Kind=="meal"){
                poses[a]=t<3?"talk":t<4.4?"happy":right?"look_right":"look_left";
                // Busy actors keep the actual typing clock and the desk prop.
                if(!v.Working)poses[b]=t<3?(right?"look_left":"look_right"):
                    t<6.2?((int)((t-3)*2.2)%2==0?"eat_1":"eat_2"):"happy";
            }else{
                poses[a]=t<2.2?"wave_greet":right?(t<4.2?"comfort":"look_right"):"look_left";
                if(!v.Working)poses[b]=t<3?(right?"look_left":"look_right"):t<5?"happy":"sit";
            }
        }

        // Two complete rounds in the order chosen for this session. A catch
        // uses the receiver's own pose, actual scale and annotated palm.
        static int Passer(IndoorVisit v,int turn){
            int i=turn%(v.Third==null?2:3);
            return i==0?v.From.Id:i==1?v.To.Id:v.Third.Id;
        }
        static bool PassSide(int[][] seats,int a,int b){
            return StarToss.Right(seats[a][0],seats[b][0],a,b);
        }
        static PointF PalmCenter(Art art,int[][] seats,int id,bool right,float size){
            // A throw or catch is always standing, even while the other
            // player waits seated. Keep the flight anchored to that palm.
            var s=seats[id];
            return art.StarCenter(id,s[0],s[1],s[2],right,size);
        }
        static WorkFrame Rally(IndoorVisit v,double t,int[][] seats,string[] poses,Art art){
            double flight=t-1.45;
            int count=v.Third==null?4:6;
            double legTime=v.Third==null?1.48:1.27;
            double left=legTime*count-flight;
            if(poses!=null){
                string pose=left<=0?"laugh_big":"sit";
                poses[v.From.Id]=poses[v.To.Id]=pose;
                if(v.Third!=null)poses[v.Third.Id]=pose;
            }
            if(flight<0||left<=0)return null;
            int leg=Math.Min(count-1,(int)(flight/legTime));
            double phase=flight/legTime-leg;
            int a=Passer(v,leg),b=Passer(v,leg+1);
            bool right=PassSide(seats,a,b);
            int prev=leg==0?b:Passer(v,leg-1);
            bool oldSide=PassSide(seats,a,prev);
            bool switching=oldSide!=right;
            if(poses!=null){
                poses[a]=phase<.26?StarToss.Pose(phase<.06?oldSide:right):"happy";
                poses[b]=phase>=.78?StarToss.Pose(!right):"sit";
            }
            if(art==null)return null;
            int h=Math.Min(seats[a][2],seats[b][2]);
            float size=StarToss.Size(h,Math.Min(left,flight*2.5));
            if(size<1)return null;
            PointF from=PalmCenter(art,seats,a,right,size);
            if(switching&&phase<.12){
                PointF hand=PalmCenter(art,seats,a,oldSide,size);
                float f=VisitEase(phase/.12);
                from=new PointF(hand.X+(from.X-hand.X)*f,hand.Y+(from.Y-hand.Y)*f);
            }
            PointF to=PalmCenter(art,seats,b,!right,size);
            var toss=new StarToss(leg,phase,from,to,(Math.Abs(seats[a][0]-seats[b][0])>195?.76f:.57f)*h,154);
            return new WorkFrame{Prop="prop_star_gold",Size=size,X=toss.X,Y=toss.Y,Spin=toss.Spin};
        }
        // The narrow strip of wood to the right of the books. Use the recipient's
        // reserved station: anyone can sit here, even after moving chairs.
        const float DeskMealX=118,DeskMealY=298;
        static bool ServingDesk(IndoorVisit v){
            return v!=null&&v.Kind=="meal"&&v.Working&&v.ToSeat==0;
        }
        WorkFrame VisitBowl(IndoorVisit v,double t,int[][] seats){
            // An eating pose contains the bowl. The delivery sprite ends at the
            // handoff. A working recipient instead keeps the bowl by the desk.
            if(t<.22||t>=(v.Working?7.1:3))return null;
            var a=seats[v.From.Id];var b=seats[v.To.Id];
            int dir=Math.Sign(b[0]-a[0]);
            float startX=a[0]+dir*.265f*a[2],startY=a[1]-.35f*a[2];
            float endX=b[0]-(v.Working?dir*.32f:.035f)*b[2];
            string pose=v.Working?"work_1":dir>0?"look_left":"look_right";
            float endY=RoomSeats.Feet(b,v.To.Id,pose)-(v.Working?.14f:.26f)*b[2];
            float f=VisitEase((t-1.2)/1.8);
            bool desk=ServingDesk(v);
            float size=(desk?36-6*f:36)*VisitEase((t-.22)/.34)*(v.Working?VisitEase((7.1-t)/.45):1);
            if(desk){
                // The rice prop has a 184 x 168 visible box. Keep its foot
                // planted on the wood even when the sprite scales away.
                endX=DeskMealX;endY=DeskMealY-size*84/184;
            }else if(v.Working&&parlorSpec.TableBounds.Contains(endX,endY)){
                // Stay on the recipient’s side of the foreground plant.
                endX=parlorSpec.TableBounds.Right+size*.5f;
            }
            float height=Math.Abs(startX-endX)>185?114:23;
            return new WorkFrame{Prop="prop_bowl_rice",Size=size,X=startX+(endX-startX)*f,
                Y=startY+(endY-startY)*f-height*4*f*(1-f)};
        }
        void DrawVisit(Graphics g,Art art,int[][] seats,string[] poses,float reveal=1){
            var v=visit;
            if(!Appearing(v,poses))return;
            double t=Math.Max(0,now-v.Started);
            WorkFrame frame=null;
            if(v.Kind=="star"){
                if(InVisit(pets[0]))art.PassCloud(g,0,poses[0],seats[0][0],seats[0][1],seats[0][2]);
                frame=Rally(v,t,seats,null,art);
            }else if(v.Kind=="meal")frame=VisitBowl(v,t,seats);
            else if(t>=2&&t<4.2){
                int[] s=seats[v.From.Id];
                int side=Math.Sign(seats[v.To.Id][0]-s[0]);
                art.Prop(g,"prop_question",s[0]+side*.36f*s[2],s[1]-.9f*s[2]+3*(float)Math.Sin(5*t),24);
            }
            if(frame==null||frame.Size*reveal<1)return;
            if(ServingDesk(v)){
                float contact=VisitEase((t-2.8)/.2)*reveal;
                if(contact>0)using(var shade=new SolidBrush(Color.FromArgb((int)(95*contact),100,47,28)))
                    g.FillEllipse(shade,DeskMealX-frame.Size*.34f,DeskMealY-2,frame.Size*.68f,4);
            }
            var save=g.Save();
            g.TranslateTransform(frame.X,frame.Y);
            if(frame.Spin!=0)g.RotateTransform((float)(168*frame.Spin));
            art.Prop(g,frame.Prop,0,0,frame.Size*reveal);
            g.Restore(save);
        }
    }
}
