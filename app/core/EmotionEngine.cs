using System;

namespace Nest {
    // A pure replay. Only stimulus boundaries, social observations and time spent
    // together affect the result. Paint frequency, wall time and seeking do not.
    internal static partial class EmotionEngine {
        const int Joy=0, Interest=1, Excitement=2, Tension=3, Sadness=4, Safety=5;
        static readonly double[] baseline={12,14,8,10,0,18}, halfLife={45,20,10,12,60,45};
        static readonly string[] who=Art.Names;
        const double Delay=.45, PairStart=1.6, PairEnd=5.0;
        internal static double Decay(int axis,double value,double elapsed){
            return baseline[axis]+(value-baseline[axis])*Math.Pow(.5,elapsed/halfLife[axis]);
        }
        internal static bool Engaged(bool was,double level){return was ? level>=45 : level>=60;}
        internal static double Adapt(double previous,int repeats,double when){
            if(repeats==0)return 1;
            double factor=repeats==1?.6:repeats==2?.3:.15;
            return factor+(1-factor)*Limit((when-previous-4)/8,0,1);
        }
        static double Limit(double v,double lo=0,double hi=100){return Math.Min(hi,Math.Max(lo,v));}
        static int Round(double value){return (int)Math.Round(Limit(value),MidpointRounding.AwayFromZero);}
        static bool Shock(int scene){return scene>=2&&scene<=6;}
        static double Fraction(int hop){return hop==0?1:hop==1?.35:.12;}

        sealed class Mood {
            internal readonly double[] Level=(double[])baseline.Clone();
            internal readonly EmotionView View=new EmotionView();
            internal double Last, PeakTime=-100, Signal, Strength;
            internal int Peak, Source=-1;
            internal void Advance(double at){
                if(at<=Last)return;
                for(int i=0;i<Level.Length;i++)Level[i]=Decay(i,Level[i],at-Last);
                Last=at;
                View.Engaged=Engaged(View.Engaged,Level[Excitement]);
            }
            internal void Add(int axis,double amount){Level[axis]=Limit(Level[axis]+amount);}
            internal void React(int visible,double t){
                View.Engaged=Engaged(View.Engaged,Level[Excitement]);
                // Small follow-up signals can update interest but do not restart a big movement.
                if(View.Reactions>0&&(t-PeakTime<8||Strength<12))return;
                Peak=visible;PeakTime=t;View.Reactions++;
            }
        }
        static void Screen(EmotionPlan plan,Mood m,int id,double t,double factor){
            var p=Temperament.Cast[id];var v=m.View;
            double amount=plan.Strength*factor;
            double appeal=Limit(1+(50-plan.Fun[id])*.008,.6,1.4);
            m.Advance(t);m.Strength=v.Received=amount;v.Hops=0;
            string title;
            switch(plan.Scene){
                case 0:
                    title="画面平静";m.Add(Safety,amount*.55);m.Add(Interest,amount*.15*p.Attention);break;
                case 1:
                    title="持续运动";m.Add(Interest,amount*p.Motion*appeal);
                    m.Add(Excitement,amount*p.Motion*.72*appeal);break;
                case 7:
                    title="节奏加快";m.Add(Joy,amount*p.Share*.9);
                    m.Add(Excitement,amount*p.Motion*appeal);m.Add(Interest,amount*.7*p.Curiosity);break;
                default:
                    title=plan.Scene==6?"彩排的余悸":"画面突变";
                    if(plan.Scene==6){
                        m.Add(Sadness,amount*.55);
                        m.Add(Safety,12);
                    }
                    m.Add(Tension,amount*p.Surprise);m.Add(Interest,amount*.65*p.Curiosity);
                    break;
            }
            m.Signal=Round((Shock(plan.Scene)?m.Level[Tension]:m.Level[Excitement])*p.Show);
            v.Stimulus=title+" · "+Round(amount)+" 点"+(factor==1?"":"（适应后 "+Round(factor*100)+"%）");
            m.React((int)m.Signal,t);
        }

        // A new wave owns its own visited mask. Observers only see the source's
        // outward signal. The second hop uses 12% of that original signal, not 12% of 35%.
        static void Wave(EmotionPlan plan,Mood[] cast,double now,double start,double factor){
            int seen=0,front=0;
            for(int i=0;i<3;i++)if(plan.Available(i,start)&&plan.Focus[i]==0){
                Screen(plan,cast[i],i,start,factor);
                seen|=1<<i;
            }
            if(!plan.Near||plan.Scene==0)return;
            front=seen;
            for(int hop=1;hop<=2;hop++){
                double at=start+Delay*hop;
                if(at>now||front==0)break;
                int next=0;
                for(int i=0;i<3;i++){
                    int from=plan.Focus[i]-1;
                    if((seen&(1<<i))!=0||from<0||from>2||(front&(1<<from))==0||
                       !plan.Available(i,at)||!plan.Available(from,at))continue;
                    var source=cast[from];
                    if(source.Signal<=0||source.PeakTime<start)continue;
                    var m=cast[i];var p=Temperament.Cast[i];var v=m.View;
                    m.Advance(at);m.Signal=source.Signal;m.Source=from;
                    m.Strength=v.Received=m.Signal*Fraction(hop);v.Hops=hop;
                    var cue=Shock(plan.Scene)?(from==0&&source.Peak<30?"小蓝云轻轻抖了一下":
                        hop==1?who[from]+"停了一下":who[from]+"收住了动作"):who[from]+"看得很投入";
                    v.Stimulus=cue+" · "+(hop==1?"35%":"12%");
                    double felt=m.Strength*p.Social;
                    m.Add(Interest,felt*p.Curiosity);
                    if(Shock(plan.Scene)){
                        m.Add(Tension,felt*.45);m.Add(Safety,2*p.Care);
                    }else{
                        m.Add(Joy,felt*p.Share*.8);m.Add(Excitement,felt*.85);
                    }
                    m.React(Round(felt*p.Show),at);
                    next|=1<<i;
                }
                seen|=next;front=next;
            }
        }

        static int Companion(EmotionPlan plan,Mood[] cast,int target){
            int best=-1;
            if(!plan.Near||!plan.AllowPair||!plan.Available(target,PairStart))return best;
            for(int i=0;i<3;i++){
                if(i==target||!plan.Available(i,PairStart)||plan.Energy[i]<35)continue;
                // A co-viewer may notice a much stronger reaction after the cut.
                // Offer company without replaying the stimulus or adding fear.
                bool shared=plan.Scene==4&&cast[i].View.Hops==0&&
                            cast[target].Peak>=70&&cast[i].Peak<70;
                if(cast[i].Source!=target&&!shared)continue;
                if(best<0||Temperament.Cast[i].Care>Temperament.Cast[best].Care)best=i;
            }
            return best;
        }

        internal static EmotionView[] At(EmotionPlan plan,double seconds){
            double t=Limit(seconds,0,plan.Length);
            var cast=new[]{new Mood(),new Mood(),new Mood()};
            var result=new EmotionView[3];
            double previous=0;
            int count=plan.Scene==3?4:1;
            for(int n=0;n<count;n++){
                double start=n*Limit(plan.Interval,1,8);
                if(start>t)break;
                Wave(plan,cast,t,start,Adapt(previous,n,start));
                previous=start;
            }
            for(int i=0;i<3;i++)cast[i].Advance(t);
            // Reserve at most one duet. An interrupted duet can have helped already,
            // but never resumes, follows a departed actor or substitutes someone else.
            if(t>=PairStart&&plan.Scene>=4){
                for(int i=0;i<3;i++){
                    if(cast[i].View.Hops!=0)continue;
                    int j=Companion(plan,cast,i);
                    if(j<0)continue;
                    double end=Math.Min(PairEnd,Math.Min(plan.LeaveAt[i],plan.LeaveAt[j]));
                    double together=Math.Min(t,end)-PairStart;
                    var lead=cast[i];var other=cast[j];
                    if(plan.Scene==7){
                        lead.Add(Joy,5*together);other.Add(Excitement,8*together);
                    }else{
                        lead.Add(Safety,7*together*Math.Pow(.5,(t-PairStart)/45));
                        other.Add(Joy,3*together);
                        lead.Level[Tension]=Decay(Tension,lead.Level[Tension],together*2.6);
                    }
                    if(t<end){lead.View.Partner=j;other.View.Partner=i;other.View.Supporting=true;}
                    break;
                }
            }
            bool speaking=false;
            for(int i=0;i<3;i++){
                var m=cast[i];var v=m.View;
                v.Present=plan.Present(i,t);v.Values=m.Level;
                v.Engaged=Engaged(v.Engaged,m.Level[Excitement]);
                v.Expression=!v.Present||v.Hops<0?0:Round((Shock(plan.Scene)?m.Level[Tension]:m.Level[Excitement])*Temperament.Cast[i].Show);
                v.Pulse=Limit(1-(t-m.PeakTime)/.58,0,1);
                Perform(plan,m,i,t);
                if(!v.Present||speaking)v.Line=null;
                if(!string.IsNullOrEmpty(v.Line))speaking=true;
                result[i]=v;
            }
            return result;
        }
    }
}
