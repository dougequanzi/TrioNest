using System;

namespace Nest {
    internal sealed partial class Room {
        // One visit belongs to the household clock. Both views only read it.
        // Seat reservations and work clocks stay intact while the actors move.
        sealed class IndoorVisit {
            internal string Kind,Task;
            internal Pet From,To,Third;
            internal int FromSeat,ToSeat,ThirdSeat;
            internal double Started,Duration;
            internal bool Manual,Working,LearnFrom,LearnTo,Friend;
            internal string Label;
        }
        IndoorVisit visit;
        double scanVisit,nextVisit;
        string lastVisit;
        readonly double[] visitCooldown=new double[3];
        bool Visiting {get{return visit!=null;}}
        string VisitLabel {get{return visit==null?"":visit.Label;}}
        int VisitFrame {get{return visit==null?0:1+(int)(20*Math.Max(0,now-visit.Started));}}
        bool InVisit(Pet p){return visit!=null&&p!=null&&(p==visit.From||p==visit.To||p==visit.Third);}
        bool VisitWorker(Pet p){
            return p.Act=="work"||state.LinkActivity&&tracks[p.Id].Acting(now)==JobState.Running;
        }
        bool VisitReady(Pet p){
            return RoomAvailable(p)&&p.Free&&!p.Life.RestNeeded&&OffDuty(p);
        }
        bool VisitPair(string kind,Pet from,Pet to){
            if(Focused||away||state.Hidden||state.Ghost||from==to||!VisitReady(from)||
               !RoomAvailable(to)||to.Bedtime||to.Life.Urgent||SeatId(from)==SeatId(to))return false;
            if(kind=="star"){
                if(!VisitReady(to))return false;
                foreach(var p in pets)if(RoomAvailable(p)&&(p.Asleep||p.Bedtime))return false;
                return true;
            }
            if(kind!="meal"&&kind!="care")return false;
            if(!to.Free&&to.Act!="work")return false;
            if(!OffDuty(to)&&(!state.LinkActivity||tracks[to.Id].Acting(now)!=JobState.Running))return false;
            return true;
        }
        bool CanVisit(string kind,int from,int to){
            return !Visiting&&from>=0&&from<pets.Length&&to>=0&&to<pets.Length&&VisitPair(kind,pets[from],pets[to]);
        }
        bool InviteInside(string kind,int from,int to){
            if(!CanVisit(kind,from,to))return false;
            BeginVisit(kind,pets[from],pets[to],true);
            return true;
        }
        string VisitTask(Pet p){
            if(!state.LinkActivity)return null;
            var track=tracks[p.Id];
            return track.Acting(now)==JobState.Running?track.Signal.Key:null;
        }
        void BeginVisit(string kind,Pet from,Pet to,bool manual){
            var v=new IndoorVisit{
                From=from,To=to,FromSeat=SeatId(from),ToSeat=SeatId(to),Kind=kind,Started=now,
                Duration=kind=="star"?9.6:kind=="meal"?8.4:7.6,Manual=manual,
                Working=VisitWorker(to),Task=VisitTask(to),
                LearnFrom=manual&&!from.Pref.Paused,LearnTo=manual&&!to.Pref.Paused,
                Friend=manual&&!from.Pref.Paused
            };
            // An explicit invitation is for the selected pair only.
            if(!manual&&kind=="star"){
                var spare=pets[3-from.Id-to.Id];
                if(VisitReady(spare)&&spare.Life.Fun<65){
                    v.Third=spare;v.ThirdSeat=SeatId(spare);v.Duration=11.6;
                }
            }
            string a=Art.Names[from.Id],b=Art.Names[to.Id];
            v.Label=kind=="meal"?a+"给"+b+"送饭":kind=="care"?a+"陪"+b+(v.Working?"加班":"坐一会儿"):
                v.Third!=null?"三只在地毯上传星星":a+"和"+b+"在传星星";
            visit=v;
        }
        // A pause or a forget operation also revokes evidence still in flight.
        void RevokeVisitTraining(int id,int key){
            if(!Visiting)return;
            if(key==0||key==2){
                if(visit.From.Id==id)visit.LearnFrom=false;
                if(visit.To.Id==id)visit.LearnTo=false;
            }
            if((key==0||key==3)&&visit.From.Id==id)visit.Friend=false;
        }
        bool ValidVisit(){
            var v=visit;
            return v!=null&&(v.Manual||state.Social&&(!v.Working||state.WorkCare))&&
                VisitPair(v.Kind,v.From,v.To)&&SeatId(v.From)==v.FromSeat&&SeatId(v.To)==v.ToSeat&&
                v.Working==VisitWorker(v.To)&&v.Task==VisitTask(v.To)&&
                (v.Third==null||SeatId(v.Third)==v.ThirdSeat&&VisitReady(v.Third));
        }
        void CancelVisit(){
            if(visit==null)return;
            visit=null;nextVisit=now+20;
        }
        static int VisitIndex(string kind){return kind=="meal"?0:kind=="care"?1:2;}
        void RecordVisit(IndoorVisit v,Pet p,DateTime day){
            bool lead=p==v.From;
            var mate=lead?v.To:v.From;
            string other=Art.Names[mate.Id],line;
            if(v.Kind=="meal"){
                p.Life.Reward(lead?"bring":"receive");
                line=lead?"给"+other+"送了一碗热饭":v.Working?other+"在桌边留了一碗热饭":"吃到了"+other+"送来的热饭";
            }else if(v.Kind=="care"){
                p.Life.Reward("peek");
                line=v.Working?LifeMoment("peek",other,lead):"和"+other+"在客厅坐了一会儿";
            }else{
                p.Life.Reward("star");
                line=v.Third==null?"和"+other+"在地毯上传了两轮星星":"和大家在地毯上传了两轮星星";
            }
            if(v.Manual&&!p.Pref.Paused){
                if(lead?v.LearnFrom:v.LearnTo){
                    if(v.Kind=="star")p.Pref.Habits.RecordStar(day);
                    else p.Pref.Habits.RecordOtherPlay(day);
                }
                if(lead&&v.Friend)p.Pref.Habits.RecordFriend(day,mate.Id);
            }
            p.Pref.Remember(day.ToString("MM/dd HH:mm")+"  "+line);
        }
        string VisitToken(string kind,Pet to,string task){
            return (kind=="meal"?"meal.":"watch.")+to.Id+"."+task;
        }
        void FinishVisit(){
            // Revalidate at the same boundary that commits both journal entries.
            if(!ValidVisit()){CancelVisit();return;}
            var v=visit;
            visit=null;
            DateTime day=LocalDay;
            RecordVisit(v,v.From,day);RecordVisit(v,v.To,day);
            if(v.Third!=null)RecordVisit(v,v.Third,day);
            if(v.Task!=null){
                // Share the desktop deduplication queue, never serialize its task keys.
                seenCare.Enqueue(VisitToken(v.Kind,v.To,v.Task));
                if(seenCare.Count>40)seenCare.Dequeue();
            }
            lastVisit=v.Kind;
            nextVisit=now+(state.Mode==Mode.Playful?44:80);
            visitCooldown[VisitIndex(v.Kind)]=now+(v.Kind=="star"?150:120);
            Save();
        }
        void OfferVisit(ref Chance best,string kind,Pet a,Pet b,double weight){
            if(now<visitCooldown[VisitIndex(kind)]||!VisitPair(kind,a,b))return;
            if(kind==lastVisit)weight*=.74;
            weight+=a.Pref.Habits.FriendBias(b.Id)*18;
            if(kind=="star")weight+=(a.Pref.Habits.StarBias+b.Pref.Habits.StarBias)*14;
            if(best==null||best.Weight<weight)best=new Chance{Kind=kind,From=a,To=b,Weight=weight};
        }
        Chance IndoorChoice(){
            Chance best=null;
            foreach(var b in pets){
                if(!RoomAvailable(b)||b.Asleep||b.Bedtime)continue;
                bool busy=VisitWorker(b);
                string task=VisitTask(b);
                double elapsed=busy&&task!=null?now-tracks[b.Id].Began:0;
                if(busy&&(!state.WorkCare||elapsed<45))continue;
                foreach(var a in pets){
                    if(a==b||!VisitReady(a))continue;
                    if(a.Life.Food>=38&&b.Life.Food<(busy?75:49)&&
                       (task==null||!seenCare.Contains(VisitToken("meal",b,task))))
                        OfferVisit(ref best,"meal",a,b,140-b.Life.Food+(a.Id==1?42:0)+(busy?55:0));
                    if((busy?elapsed>=120:b.Life.Company<55||b.Life.Energy<38)&&
                       (task==null||!seenCare.Contains(VisitToken("care",b,task))))
                        OfferVisit(ref best,"care",a,b,74-b.Life.Company*.6+(busy?55:0)+(a.Id==1?10:0));
                    if(!RoomOnScreen||busy)continue;
                    var track=tracks[b.Id];
                    bool finished=state.WorkCare&&state.LinkActivity&&track.Signal!=null&&
                        track.Signal.State==JobState.Done&&track.End>0&&now>=track.End&&now-track.End<75;
                    double fun=Math.Min(a.Life.Fun,b.Life.Fun);
                    if(fun<63||finished)
                        OfferVisit(ref best,"star",a,b,75-fun*.7+(a.Id==2?26:0)+(finished?65:0));
                }
            }
            return best;
        }
        void VisitTick(){
            if(Visiting){
                if(!ValidVisit())CancelVisit();
                else if(now>=visit.Started+visit.Duration)FinishVisit();
                return;
            }
            if(now<scanVisit||now<nextVisit||!state.Social||Focused||away||state.Hidden||state.Ghost||
               grabbed!=null||carried!=null||menu.Visible||boardMenu.Visible||houseMenu.Visible||InStudio||BusyDoor)return;
            scanVisit=now+2;
            int count=0;
            foreach(var p in pets)if(RoomAvailable(p))count++;
            if(count<2){nextVisit=now+12;return;}
            var pick=IndoorChoice();
            if(pick!=null)BeginVisit(pick.Kind,pick.From,pick.To,false);
        }
    }
}
