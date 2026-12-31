using System;

namespace Nest {
    // Live viewing shares personality and decay laws with the rehearsal. It
    // does not use scene numbers, scripted timelines, or the rehearsal cast.
    internal static partial class EmotionEngine {
        internal sealed partial class LiveRoom {
            sealed class Seat {
                internal readonly double[] Level=(double[])baseline.Clone();
                internal readonly Gaze Eye=new Gaze();
                internal int Focus=-1,Hops=-1,Wave=-1,Cuts,Display;
                internal bool Engaged,Fright,WaveFright;
                internal int Looks,Breaks;
                internal double PoseSince=-100,NextLook,LookUntil,NextBreak,BreakAt=-100,LastBig=-100,LastVisible=-100;
                internal string Look,Leisure,Latest,Reason;
                internal double LastCut=-100,Reacted=-100,Noticed=-100,TintUntil=-100,Signal,Received;
                internal void Add(int axis,double amount){Level[axis]=Limit(Level[axis]+amount);}
                internal void DecayFor(double elapsed,double recovery){
                    for(int axis=0;axis<Level.Length;axis++){
                        double dt=axis==Tension?elapsed*recovery:elapsed;
                        Level[axis]=Decay(axis,Level[axis],dt);
                    }
                    Engaged=EmotionEngine.Engaged(Engaged,Level[Excitement]);
                }
            }
            readonly Seat[] seats=new Seat[3];
            WatchCue last;
            int wave,eligible,leader=-1,helper=-1;
            double lastTime,started=-100,pairAt,nextPair,nextLeisure;
            bool cutWave;
            int consecutiveCuts;
            double lastEdit=-100;
            internal bool Paired{get{return leader>=0;}}
            internal int Hops(int id){return seats[id]==null?-1:seats[id].Hops;}
            internal double Received(int id){return seats[id]==null?0:seats[id].Received;}
            internal double TensionOf(int id){return seats[id]==null?0:seats[id].Level[Tension];}
            internal void Leave(int id){
                seats[id]=null;eligible&=~(1<<id);
                if(id==leader||id==helper)leader=helper=-1;
            }
            internal void Enter(int id){if(seats[id]==null)seats[id]=new Seat{NextBreak=lastTime+new[]{29,18,39}[id]};}
            bool Connected(Pet[] pets,int a,int b){
                return a>=0&&b>=0&&a!=b&&seats[a]!=null&&seats[b]!=null&&!pets[a].Held&&!pets[b].Held&&pets[a].WorkArea==pets[b].WorkArea;
            }
            bool Close(Pet[] pets,int a,int b){
                if(!Connected(pets,a,b))return false;
                var x=pets[a].DisplayFeet;var y=pets[b].DisplayFeet;
                return Math.Abs(x.X-y.X)<4.5*pets[a].BodyHeight&&Math.Abs(x.Y-y.Y)<1.4*pets[a].BodyHeight;
            }

            // Attention is chosen before a stimulus arrives. Initially the cat
            // watches the dragon's cloud and the whale watches the cat. Later
            // the cat follows movement, the dragon takes longer turns watching
            // the picture, and the whale frequently checks her neighbours.
            int Attention(Pet[] pets,int id,double t){
                var s=seats[id];
                int period=(int)(t/8)%4,round=(int)(t/32);
                double phase=t%8;
                // Keep the opening glance. Later, vary each glance's start and
                // occasionally stay absorbed in the screen for that whole turn.
                // Shared timing leaves the two-hop path open when they do look.
                if(round>0){
                    if((round+period*3)%4==0)return -1;
                    phase-=((round*5+period*3)%11)*.3;
                    if(phase<0)return -1;
                }
                if(period==0&&phase<4.5){
                    if(id==2&&Connected(pets,2,0))return 0;
                    if(id==1)return Connected(pets,1,2)?2:Connected(pets,1,0)?0:-1;
                }
                if(phase>3||s.Engaged||s.Level[Interest]>65)return -1;
                if(period==2&&id==0&&Connected(pets,0,2))return 2;
                if((period==1||period==2)&&id==1){
                    int friend=period==1?2:0;
                    if(Connected(pets,id,friend))return friend;
                }
                return -1;
            }

            void Direct(Seat s,Pet pet,WatchCue cue,double t,int number){
                var p=Temperament.Cast[pet.Id];
                double amount=cue.Strength;
                s.Wave=number;s.Hops=0;s.Received=amount;s.Signal=0;
                if(cue.Kind==WatchKind.Motion){
                    Follow(s,pet,cue,t,true);
                    return;
                }
                if(cue.Kind==WatchKind.Color){
                    double affinity=pet.Id==1?-cue.Warmth:pet.Id==0?cue.Warmth:cue.Saturation;
                    s.Add(Interest,amount*p.Curiosity*(.45+.3*affinity));
                    s.Add(Safety,4);
                    if(affinity>.12)s.TintUntil=t+1+1.5*affinity;
                    return;
                }
                if(t-s.LastCut>=12)s.Cuts=0;
                amount*=Adapt(s.LastCut,s.Cuts,t);
                s.LastCut=t;s.Cuts=Math.Min(3,s.Cuts+1);
                s.Received=amount;
                s.Add(Tension,amount*p.Surprise);
                s.Add(Interest,.65*amount*p.Curiosity);
                // Looking at a neighbour for a moment does not make a long
                // montage novel again. Keep personal perception separate from
                // the pacing of the film. Allow a first real reaction per seat.
                if(t-s.LastBig<8||amount<18||(consecutiveCuts>=3&&s.LastBig>=0)){
                    Follow(s,pet,cue,t,false);return;
                }
                s.Display=Round(s.Level[Tension]*p.Show);
                s.Signal=s.Display;s.WaveFright=s.Fright=true;s.Reacted=s.LastBig=t;
                s.BreakAt=-100;s.LookUntil=t;
            }
            void Echo(Pet[] pets,int id,double t,bool social){
                var s=seats[id];
                if(!social||(eligible&(1<<id))==0||s.Wave==wave||!Connected(pets,id,s.Focus))return;
                var source=seats[s.Focus];
                if(source.Wave!=wave||source.Hops>=2||source.Signal<=0)return;
                int hop=source.Hops+1;
                if(t-started<hop*Delay||t-started>1.6)return;
                // Only the displayed cue crosses the gap. No access to the
                // other seat's values. Original signal * .12 at the second hop.
                var p=Temperament.Cast[id];
                s.Wave=wave;s.Hops=hop;
                // A glance across the same display transmits half-strength.
                // Attenuation compounds, but a distant glance never starts touch.
                s.Signal=source.Signal*(Close(pets,id,s.Focus)?1:.5);
                s.Received=s.Signal*Fraction(hop);s.Noticed=t;
                double felt=s.Received*p.Social;
                s.Add(Interest,felt*p.Curiosity);
                if(source.WaveFright)s.Add(Tension,felt*.45);
                else{s.Add(Joy,felt*p.Share*.8);s.Add(Excitement,felt*.85);}
                s.WaveFright=source.WaveFright;
            }
            void ConsiderPair(Pet[] pets,double t,bool playful){
                if(leader>=0||t<nextPair||t-started<1.25||t-started>1.9)return;
                double best=0;
                for(int i=0;i<3;i++){
                    var s=seats[i];
                    if(s==null||s.Wave!=wave||s.Hops!=0||s.Signal<18)continue;
                    for(int j=0;j<3;j++){
                        var candidate=seats[j];
                        if(!Close(pets,i,j)||candidate.Wave!=wave||pets[j].Life.Energy<35)continue;
                        // Co-viewers may respond to a visible gesture but never
                        // receive a second dose of the same screen stimulus.
                        if(candidate.Focus!=i&&!(candidate.Hops==0&&s.Display>=70&&candidate.Display<70))continue;
                        var p=Temperament.Cast[j];
                        double distance=Math.Abs(pets[i].DisplayFeet.X-pets[j].DisplayFeet.X)/(double)pets[j].BodyHeight;
                        double score=(s.WaveFright?p.Care:p.Share)*(1+.2*pets[j].Pref.Habits.FriendBias(i))/(1+.25*distance);
                        if(score>best){best=score;leader=i;helper=j;}
                    }
                }
                if(leader<0)return;
                pairAt=t;nextPair=t+(playful?65:100);
                seats[leader].Add(Safety,14);seats[helper].Add(Joy,8);
            }

            internal void Step(Pet[] pets,WatchCue cue,double t,bool social,bool mayPair,bool playful,int pressed=-1, System.Drawing.Rectangle window=default(System.Drawing.Rectangle)){
                double dt=Math.Max(0,t-lastTime);lastTime=t;
                // Stillness quiets this tick. The seat and its decaying mood stay
                // alive until an actual interruption or the end of consent.
                bool quiet=cue.Kind==WatchKind.Still&&cue.Duration>=14;
                if(quiet)social=false;
                if(!social||!mayPair||t-pairAt>3.4||!Close(pets,leader,helper))leader=helper=-1;
                bool changed=cue!=last;
                bool cut=cue.Kind==WatchKind.Cut||cue.Kind==WatchKind.Rhythm;
                if(changed&&cut){
                    consecutiveCuts=t-lastEdit>4.5?1:Math.Min(3,consecutiveCuts+1);
                    lastEdit=t;
                }
                // Protect the short social response to a cut. A new pan just
                // after the edit must not erase the pending second hop.
                bool responding=t-started<1.9;
                bool fresh=changed&&cue.Fresh&&cue.Kind!=WatchKind.Warmup&&cue.Kind!=WatchKind.Still&&
                    (!responding||cut&&(!cutWave||t-started>1.25));
                last=cue;
                if(fresh){
                    if(cut&&leader>=0&&!seats[leader].WaveFright)leader=helper=-1;
                    cutWave=cut;wave++;started=t;eligible=0;
                    for(int i=0;i<3;i++)if(seats[i]!=null)eligible|=1<<i;
                }
                // A pending click keeps its seat and mood, without receiving
                // or replaying the cue that arrived under the pointer.
                if(pressed>=0)eligible&=~(1<<pressed);
                for(int i=0;i<3;i++){
                    var s=seats[i];if(s==null)continue;
                    s.DecayFor(dt,Temperament.Cast[i].Recovery*(i==leader?2.6:1));
                    if(i==pressed)continue;
                    if(!social||cue.Kind==WatchKind.Warmup)s.Focus=-1;
                    else if(i==leader||i==helper)s.Focus=i==leader?helper:leader;
                    else if((s.Focus>=0&&!Connected(pets,i,s.Focus))||!responding||fresh)
                        s.Focus=Attention(pets,i,t);
                    if(fresh&&s.Focus<0)Direct(s,pets[i],cue,t,wave);
                    else if(changed&&!responding&&s.Focus<0&&i!=leader&&i!=helper&&
                        (cue.Kind==WatchKind.Motion||cut))Follow(s,pets[i],cue,t,false);
                }
                foreach(var p in pets)if(seats[p.Id]!=null)Echo(pets,p.Id,t,social);
                if(social&&mayPair)ConsiderPair(pets,t,playful);
                if(mayPair&&leader<0&&pressed<0&&cue.Kind!=WatchKind.Warmup&&
                    cue.Kind!=WatchKind.Still&&t>=nextLeisure)TakeBreak(pets,t,playful);
                JointAttention(pets,cue,t,social,pressed);
                DirectEyes(pets,window.Width>0?window:pets[0].WorkArea,cue,t,dt,pressed);
                foreach(var p in pets)if(p.Id!=pressed&&seats[p.Id]!=null)Render(pets,p,t,cue,quiet);
            }
            static string Toward(Pet from,Pet to){
                int dx=to.DisplayFeet.X-from.DisplayFeet.X;
                return dx==0?"watch_up":dx>0?"look_right":"look_left";
            }
        }
    }
}
