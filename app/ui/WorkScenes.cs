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
        internal static WorkFrame WorkStage(string kind,int aId,int bId,double t,float ax,float ay,float bx,float by,int h){
            var frame=new WorkFrame();
            t=Math.Max(0,t);
            float dx=bx-ax,dy=by-ay;
            float side=dx>=0?1:-1;
            float hand=side*Math.Min(.32f*h,.35f*Math.Abs(dx));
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
                    frame.A=t<1?"happy":t<2.15?"pass_star":t<4.3?"wave_greet":t<5.4?"happy":"sit";
                    frame.B=t>=3.55&&t<4.45?"wave_greet":typing;
                    if(t<1.35||t>=6.85)break;
                    // Only the duty star changes hands. It settles beside the new worker.
                    float f=(float)Math.Max(0,Math.Min(1,(t-1.55)/2.1));
                    f=f*f*(3-2*f);
                    frame.X=ax+dx*f+hand*(1-2*f);
                    frame.Y=ay+dy*f-h*(.57f+.23f*4*f*(1-f));
                    if(t>3.65){
                        float land=(float)Math.Min(1,(t-3.65)/1.2);
                        frame.Y+=h*(.4f*land*land*(3-2*land)-.018f*(float)Math.Sin(5*(t-3.65)));
                    }
                    frame.Prop="prop_star_gold";
                    frame.Size=.245f*h*(float)Math.Min(1,(6.85-t)/.45);
                    frame.Spin=f*360/168;
                    break;
                }
                case "after":{
                    if(t>=9.6){frame.Done=true;break;}
                    if(t<.85){frame.A="wave_greet";frame.B="happy";break;}
                    if(t>=7.35){frame.A=frame.B="laugh_big";break;}
                    // Two full rallies. Each receiver reaches out just before the catch.
                    double toss=Math.Min(4,(t-.85)/1.45);
                    int leg=Math.Min(3,(int)toss);
                    float phase=(float)(toss-leg);
                    string send=phase<.28?"pass_star":leg<2?"happy":"laugh_big";
                    string receive=phase<.72?"idle":"pass_star";
                    frame.A=leg%2==0?send:receive;
                    frame.B=leg%2==0?receive:send;
                    if(t>=6.65){frame.A="pass_star";frame.B="happy";}
                    float f=leg%2==0?phase:1-phase;
                    frame.X=ax+dx*f+hand*(1-2*f);
                    frame.Y=ay+dy*f-h*(.56f+(leg<2?.68f:.81f)*4*f*(1-f));
                    frame.Prop="prop_star_gold";
                    frame.Size=.245f*h*(float)Math.Min(1,(7.35-t)/.45);
                    frame.Spin=toss*360/168;
                    break;
                }
                default:frame.Done=true;break;
            }
            if(frame.Size<2){frame.Prop=null;frame.Size=0;}
            return frame;
        }

        void ActWorkDuet(Pet a,Pet b,double t){
            var f=WorkStage(scene,a.Id,b.Id,t,a.X,a.Y,b.X,b.Y,a.BodyHeight);
            if(f.Done){FinishPlay();return;}
            a.Expression=f.A;b.Expression=f.B;
        }

        void DrawWorkDuet(Pet a,Pet b,double t){
            int h=a.BodyHeight;
            var f=WorkStage(scene,a.Id,b.Id,t,a.X,a.Y,b.X,b.Y,h);
            if(f.Prop==null){
                if(star.Visible)star.Hide();
                return;
            }
            var area=a.Area;
            int pixels=(int)f.Size;
            // Star.At uses a square 1.57 times the item size plus four transparent pixels.
            float margin=(int)(pixels*1.57)*.5f+3;
            if(scene=="after"){
                // Compress high throws near the upper edge rather than flattening their apex.
                float baseY=Math.Min(a.Y,b.Y)-.56f*h;
                float space=Math.Max(0,baseY-area.Top-margin);
                if(f.Y<baseY&&space<.81f*h)f.Y=baseY-(baseY-f.Y)*space/(.81f*h);
            }
            float x=Math.Max(area.Left+margin,Math.Min(area.Right-margin,f.X));
            float y=Math.Max(area.Top+margin,Math.Min(area.Bottom-margin,f.Y));
            star.At(art,x,y,pixels,f.Spin,f.Prop);
        }
    }
}
