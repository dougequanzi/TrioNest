using System;

namespace Nest {
    internal sealed partial class Room {
        internal sealed class WorkFrame {
            internal string A="idle",B="idle",Prop;
            internal float X,Y,Size;
            internal double Spin;
            internal bool Done;
        }

        // The desktop and rehearsal panel share a single clock, silhouette and prop trajectory.
        // t starts after the approach. Coordinates are feet, prop coordinates are its centre.
        internal static WorkFrame WorkStage(Art art,string kind,int aId,int bId,double t,float ax,float ay,float bx,float by,int h,float top){
            var frame=new WorkFrame();
            t=Math.Max(0,t);
            float dx=bx-ax,dy=by-ay;
            float side=dx>=0?1:-1;
            bool aRight=StarToss.Right(ax,bx,aId,bId);
            string typing=WorkArt.Pose(bId,JobState.Running,t);
            switch(kind){
                case "delivery":{
                    if(t>=8.8){frame.Done=true;break;}
                    frame.A=t<.85?"wave_greet":t<2.75?"talk":t<4?"happy":t<7?"sit":"wave_greet";
                    frame.B=t<2.75?typing:t<6?"eat_"+(1+(int)((t-2.75)*2.2)%2):t<6.95?"happy":typing;
                    if(t<.25||t>=2.75)break;
                    // Keep the bowl level. At the catch the eating pose supplies its own bowl.
                    float f=(float)Math.Max(0,Math.Min(1,(t-.75)/2));
                    f=f*f*(3-2*f);
                    float hand=side*Math.Min(.32f*h,.35f*Math.Abs(dx));
                    frame.Prop="prop_bowl_rice";frame.Size=.32f*h;
                    frame.X=ax+dx*f+hand*(1-f)-.035f*h*f;
                    frame.Y=ay+dy*f-h*(.37f-.11f*f+.18f*4*f*(1-f));
                    break;
                }
                case "peek":{
                    if(t>=7.8){frame.Done=true;break;}
                    frame.A=t<1?"idle":t<4.4?"sit":t<5.65?"happy":t<6.75?"sit":"wave_greet";
                    frame.B=t>=4.6&&t<5.4?"happy":typing;
                    if(t<1.05||t>=4.4)break;
                    // The curious roommate owns the question mark, not the worker.
                    float f=(float)((t-1.05)/3.35);
                    frame.Prop="prop_question";frame.Size=.23f*h;
                    frame.X=ax+side*h*(.39f+.055f*(float)Math.Sin(2*Math.PI*f));
                    frame.Y=ay-h*(.87f+.065f*(float)Math.Sin(3*Math.PI*f));
                    frame.Spin=.055*Math.Sin(4*Math.PI*f);
                    break;
                }
                case "relay":{
                    if(t>=7.2){frame.Done=true;break;}
                    frame.A=t<1?"happy":t<2.15?StarToss.Pose(aRight):t<4.3?"wave_greet":t<5.4?"happy":"sit";
                    frame.B=t>=3.42&&t<4.25?StarToss.Pose(!aRight):typing;
                    if(t<1.35||t>=6.85)break;
                    // Hold at both real palms before setting the duty star next to the worker.
                    frame.Prop="prop_star_gold";
                    frame.Size=StarToss.Size(h,6.85-t);
                    var from=art.StarCenter(aId,ax,ay,h,aRight,frame.Size);
                    var to=art.StarCenter(bId,bx,by,h,!aRight,frame.Size);
                    var flight=new StarToss(0,(t-1.35)/2.6,from,to,.23f*h,top+.21f*h);
                    frame.X=flight.X;frame.Y=flight.Y;frame.Spin=flight.Spin;
                    if(t>3.95){
                        float land=(float)Math.Min(1,(t-3.95)/1.2);
                        land=land*land*(3-2*land);
                        frame.Y+=(by-.22f*h-to.Y)*land;
                    }
                    break;
                }
                case "after":{
                    if(t>=9.6){frame.Done=true;break;}
                    if(t<.85){frame.A="wave_greet";frame.B="happy";break;}
                    if(t>=7.35){frame.A=frame.B="laugh_big";break;}
                    // Two full rallies. Each receiver reaches out just before the catch.
                    double toss=(t-.85)/1.45;
                    int leg=Math.Min(3,(int)toss);
                    frame.Size=StarToss.Size(h,7.35-t);
                    var a=art.StarCenter(aId,ax,ay,h,aRight,frame.Size);
                    var b=art.StarCenter(bId,bx,by,h,!aRight,frame.Size);
                    bool outbound=leg%2==0;
                    var flight=new StarToss(leg,toss-leg,outbound?a:b,outbound?b:a,(leg<2?.68f:.81f)*h,top+.21f*h);
                    string send=flight.Sending?StarToss.Pose(outbound?aRight:!aRight):leg<2?"happy":"laugh_big";
                    string receive=flight.Receiving?StarToss.Pose(outbound?!aRight:aRight):"idle";
                    frame.A=outbound?send:receive;
                    frame.B=outbound?receive:send;
                    if(t>=6.65)frame.B="happy";
                    frame.X=flight.X;frame.Y=flight.Y;
                    frame.Prop="prop_star_gold";
                    frame.Spin=flight.Spin;
                    break;
                }
                default:frame.Done=true;break;
            }
            if(frame.Size<2){frame.Prop=null;frame.Size=0;}
            return frame;
        }

        WorkFrame CurrentWorkFrame(Pet a,Pet b,double t){
            var area=a.WorkArea;
            return WorkStage(art,scene,a.Id,b.Id,t,a.Feet.X,a.Feet.Y,b.Feet.X,b.Feet.Y,a.BodyHeight,area.Top);
        }
        void ActWorkDuet(Pet a,Pet b,double t){
            var f=CurrentWorkFrame(a,b,t);
            if(f.Done){FinishPlay();return;}
            a.Expression=f.A;b.Expression=f.B;
        }

        void DrawWorkDuet(Pet a,Pet b,double t){
            var f=CurrentWorkFrame(a,b,t);
            if(f.Prop==null){
                if(star.Visible)star.Hide();
                return;
            }
            var area=a.Area;
            int pixels=(int)f.Size;
            // Star.At uses a square 1.57 times the item size plus four transparent pixels.
            float margin=(int)(pixels*1.57)*.5f+3;
            float x=Math.Max(area.Left+margin,Math.Min(area.Right-margin,f.X));
            float y=Math.Max(area.Top+margin,Math.Min(area.Bottom-margin,f.Y));
            star.At(art,x,y,pixels,f.Spin,f.Prop);
        }
    }
}
