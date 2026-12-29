using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // The simulation receives local time. Self-tests never have to change the system clock.
        DateTime simulatedDay=new DateTime(2027,1,20,15,0,0);
        DateTime LocalDay {get{return testing?simulatedDay:DateTime.Now;}}
        bool CanLearn(Pet p){return !Focused&&Shown(p)&&!p.Pref.Paused;}
        bool Available(Pet p){
            return Shown(p)&&p.Free&&now>=p.ProtectedUntil&&grabbed!=p&&!p.Life.Urgent;
        }
        bool Nearby(Pet a,Pet b){
            return a.Area==b.Area&&Math.Abs(a.X-b.X)<4.5*a.BodyHeight&&Math.Abs(a.Y-b.Y)<1.4*a.BodyHeight;
        }
        static int Zone(Pet p){
            Rectangle a=p.Area;
            return Math.Min(2,Math.Max(0,(int)(3*(p.X-a.Left)/Math.Max(1,a.Width))));
        }
        static string Display(Pet p){return Screen.FromPoint(p.Feet).DeviceName;}

        // A real mouse release arms the candidate. Dragging again, a command, a capture
        // loss, or summoning the room cannot produce a second candidate.
        void ConfirmPlace(Pet p){
            if(p.SettleAfter<0)return;
            p.SettleAfter=-1;
            if(p.Act=="sit"&&CanLearn(p)&&!state.Ghost&&p.Area.Bottom-p.Y<20*p.ScaleFactor&&
                p.Pref.Habits.RecordRest(LocalDay,Display(p),Zone(p)))Save();
        }
        void Route(Pet p,out float lo,out float hi){
            var area=p.Area;int h=p.BodyHeight;
            lo=Math.Max(area.Left+Pet.HalfSpan*h,p.Pref.X-1.55f*h);
            hi=Math.Min(area.Right-Pet.HalfSpan*h,p.Pref.X+1.55f*h);
            foreach(var q in pets){
                if(p==q||!Shown(q)||p.Area!=q.Area||Math.Abs(p.Y-q.Y)>.78*h)continue;
                if(q.X<=p.X)lo=Math.Max(lo,Math.Max(q.X,q.Target)+.88f*h);
                else hi=Math.Min(hi,Math.Min(q.X,q.Target)-.88f*h);
            }
        }
        bool StepToward(Pet p,float destination,string after){
            if(!CanMove(p)||Focused)return false;
            float lo,hi;
            Route(p,out lo,out hi);
            if(lo>hi)return false;
            float chosen=Math.Max(lo,Math.Min(hi,destination));
            if(Math.Abs(chosen-p.X)<.12*p.BodyHeight||(chosen-p.X)*(destination-p.X)<=0)return false;
            p.Target=chosen;p.MovingLeft=chosen<p.X;p.Start("walk",now,9);p.AfterWalk=after;
            return true;
        }
        bool InCorner(Pet p){
            return p.Area.Bottom-p.Y<20*p.ScaleFactor&&p.Pref.Habits.RestZone(Display(p))==Zone(p);
        }
        bool ReturnToRest(Pet p,string after){
            var memory=p.Pref.Habits;
            if(!CanMove(p)||p.Area.Bottom-p.Y>=20*p.ScaleFactor||memory.RestBias==0||p.Life.RestNeeded)return false;
            int zone=memory.RestZone(Display(p));
            if(zone<0||rng.NextDouble()>=memory.RestBias)return false;
            var a=p.Area;
            int h=p.BodyHeight;
            float third=a.Width/3f;
            float left=a.Left+third*zone,right=left+third;
            // Use the edge of a familiar area, never cross the desktop or change the saved pin.
            float inset=Math.Min(.22f*h,.25f*third);
            float dest=Math.Max(left+inset,Math.Min(right-inset,p.Pref.X));
            if(Math.Abs(dest-p.X)>1.55f*h)return false;
            float lo,hi; Route(p,out lo,out hi);
            if(lo>=right||hi<left)return false;
            return StepToward(p,dest,after);
        }
        bool MayObserve(Pet p,DateTime day){
            return !state.Ghost&&CanLearn(p)&&Available(p)&&!p.Life.RestNeeded&&p.Life.NightDue(day);
        }
        void AfterSteps(Pet p,string after,DateTime day){
            p.Start("idle",now,0);p.Next=now+rng.Next(10,25);
            if(after==null||Focused)return;
            if(after=="night"){StartNight(p,day);return;}
            if(after=="nap"){p.Start("sleepy",now,2.8);return;}
            p.Start("sit",now,InCorner(p)?19:10);
        }
        string Summary(int id,int key){
            var m=pets[id].Pref;
            return key==0?m.Life.HabitText():m.Habits.Summary(key);
        }
        string Detail(int id,int key){
            var m=pets[id].Pref;
            if(key!=0)return m.Habits.Detail(key);
            if(m.Life.Stage==3)return "连续七个有效夜晚没等到摸头。\n下次自然犯困时摸摸她，就会再试着等你。";
            if(m.Life.Waiting)return new[]{"困了会坐下来等你。","她会轻轻点头，等你说晚安。","她会在脚边放一颗星星。"}[id]+
                "\n"+(m.Life.Stage==1?"再回应 "+(2-m.Life.Confirmations)+" 晚就能养成。":"最多等五秒，没回应就自己睡。");
            return "晚十点到凌晨三点，自然犯困时摸头。\n近七个有效夜晚摸过三晚，她会试着等你。";
        }
        void Interrupted(){
            PauseWork();CancelScene();CancelVisit();
            foreach(var p in pets){
                p.SettleAfter=-1;
                if(p.Bedtime||p.AfterWalk!=null)p.Stop(now);
            }
            nextSocial=now+30;
        }
    }
}
