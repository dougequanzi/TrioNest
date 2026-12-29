using System;
using System.Collections.Generic;
using System.Linq;

namespace Nest {
    internal sealed partial class Room {
        // Local observation time counts only while the roommate is present. An old result is never an edge.
        sealed class Shift {
            internal JobState State;
            internal string Key="";
            internal double Since,Started=-1000,Finished=-1000,Hold;
            internal bool Ready;
            internal bool Busy {get{return State==JobState.Running||State==JobState.Waiting;}}
            internal void Reset(){
                Ready=false;State=JobState.Unknown;Key="";Started=Finished=-1000;Since=Hold=0;
            }
            internal void Observe(WorkSignal s,bool edge,double at){
                if(s==ActivityHub.Starting){Reset();return;}
                Ready=true;
                if(State==s.State&&Key==s.Key)return;
                bool resumed=State==JobState.Waiting;
                if(Busy&&s.State==JobState.Unknown)Hold=at+30;
                State=s.State;Key=s.Key;Since=at;
                Finished=edge&&State==JobState.Done?at:-1000;
                Started=edge&&State==JobState.Running&&!resumed?at:-1000;
            }
        }
        static bool CareKind(string key){return key=="delivery"||key=="peek"||key=="relay"||key=="after";}
        bool Caring {get{return CareKind(scene);}}
        bool CareEnabled {get{return state.WorkCare&&state.LinkActivity&&state.Social&&!Focused&&!state.Hidden&&!state.Ghost&&!away;}}
        readonly Shift[] shifts={new Shift(),new Shift(),new Shift()};
        // These keys exist only for deduplication in the current process. They never enter home.json.
        readonly Queue<string> seenCare=new Queue<string>();
        double nextCare,scanCare;
        int careLine;
        string leadTask,otherTask;
        bool InStudio {get{return studio!=null&&!studio.IsDisposed&&studio.Visible;}}
        void ResetCare(){
            if(Caring)CancelScene();
            foreach(var s in shifts)s.Reset();
            scanCare=now;
        }
        void SetCare(bool on){
            state.WorkCare=on;ResetCare();Save();Draw();
            if(book!=null&&!book.IsDisposed)book.Pulse(true);
        }
        void WatchCare(int id,WorkSignal signal,bool edge){
            if(!CareEnabled||!Shown(pets[id]))shifts[id].Reset();
            else shifts[id].Observe(signal,edge,now);
        }
        bool NeedsAttention(){
            if(!state.LinkActivity)return false;
            foreach(var p in pets){
                if(!Shown(p))continue;
                var t=tracks[p.Id];
                if((t.Signal!=null&&t.Signal.State==JobState.Waiting)||t.Acting(now)==JobState.Failed)return true;
            }
            return false;
        }
        bool OffDuty(Pet p){
            if(!state.LinkActivity)return true;
            var t=tracks[p.Id];
            return (t.Signal==null||!t.Signal.Active)&&t.Acting(now)==JobState.Unknown;
        }
        bool CanJoinPlay(Pet p){return Available(p)&&OffDuty(p)&&!Watching(p);}
        void RespectWork(){
            if(!automaticScene||scene==null)return;
            if(Caring){
                if(!CareValid())CancelScene();
            }else if(NeedsAttention()||(players!=null?players.Any(p=>!OffDuty(p)):pets.Any(p=>!OffDuty(p))))
                CancelScene();
        }
        bool ReadyForCare(Pet p){
            if(!Shown(p)||Watching(p)||!shifts[p.Id].Ready||p.SettleAfter>=0||now<p.ProtectedUntil||
               p.Held||p.Bedtime||p.Life.Urgent||now<shifts[p.Id].Hold)return false;
            return p.Free||p.Act=="work";
        }
        string Token(string purpose,Pet p){
            return purpose+"."+p.Id+"."+shifts[p.Id].Key;
        }
        void Claim(string purpose,Pet p){
            seenCare.Enqueue(Token(purpose,p));
            if(seenCare.Count>40)seenCare.Dequeue();
        }
        bool Unclaimed(string purpose,Pet p){return !seenCare.Contains(Token(purpose,p));}
        bool NewlyFree(Pet p){
            var s=shifts[p.Id];
            return s.State==JobState.Done&&now-s.Finished>=6&&now-s.Finished<=110&&Unclaimed("done",p);
        }
        void ConsiderCare(ref Chance best,string kind,Pet a,Pet b,double score){
            double until;
            if(cooling.TryGetValue(kind,out until)&&now<until)return;
            score+=a.Pref.Habits.FriendBias(b.Id)*7+b.Pref.Habits.FriendBias(a.Id)*4;
            score-=Math.Abs(a.X-b.X)/a.BodyHeight*2;
            if(PairKey(a,b)==lastPair)score-=3;
            if(best==null||score>best.Weight)best=new Chance{From=a,To=b,Kind=kind,Weight=score};
        }
        Chance CareChoice(){
            Chance best=null;
            foreach(var b in pets){
                if(!ReadyForCare(b)||b.Life.Energy<22)continue;
                var s=shifts[b.Id];
                bool running=s.State==JobState.Running;
                bool done=NewlyFree(b);
                if(!running&&!done)continue;
                double minutes=(now-s.Since)/60;
                foreach(var a in pets){
                    if(a==b||!ReadyForCare(a)||!a.Free||!OffDuty(a)||a.Life.RestNeeded||
                        !Nearby(a,b)||Math.Abs(a.Y-b.Y)>1.3*a.BodyHeight)continue;
                    // A recent start and a recent completion, on different tools, can share a symbolic shift star.
                    if(running&&NewlyFree(a)&&Math.Abs(shifts[a.Id].Finished-s.Started)<=45&&
                       now-s.Started<=75&&Unclaimed("start",b))
                        ConsiderCare(ref best,"relay",a,b,500);
                    if(running&&a.Life.Food>=38&&minutes>=.75&&b.Life.Food<=(minutes>=1.5?80:65)&&Unclaimed("meal",b))
                        ConsiderCare(ref best,"delivery",a,b,300+(a.Id==1?26:0)+(85-b.Life.Food)*.55);
                    if(running&&minutes>=3&&!b.Life.RestNeeded&&Unclaimed("watch",b))
                        ConsiderCare(ref best,"peek",a,b,160+(a.Id==2?25:0)+(100-b.Life.Company)*.35);
                    // Allow time for a second tool to start and for the solo celebration to finish.
                    if(done&&now-s.Finished>=20&&!b.Life.RestNeeded&&b.Free&&OffDuty(b))
                        ConsiderCare(ref best,"after",a,b,220+(a.Id==2?19:0)+(100-a.Life.Fun)*.18+
                            7*a.Pref.Habits.StarBias+5*b.Pref.Habits.StarBias);
                }
            }
            return best;
        }
        bool TryCare(){
            if(!CareEnabled||now<nextCare||now<scanCare||InStudio||tip.Visible||NeedsAttention())return false;
            scanCare=now+.8;
            var pick=CareChoice();
            if(pick==null)return false;
            BeginPlay(pick.Kind,new List<Pet>{pick.From,pick.To},true,false);
            return true;
        }
        void StartCare(Pet a,Pet b){
            leadTask=shifts[a.Id].Key;otherTask=shifts[b.Id].Key;careLine=0;
            if(scene=="relay"){Claim("done",a);Claim("start",b);}
            else if(scene=="after"){
                Claim("done",b);
                if(NewlyFree(a))Claim("done",a);
            }else Claim(scene=="delivery"?"meal":"watch",b);
            EndHover();
        }
        bool CareValid(){
            if(!CareEnabled||players==null||players.Count!=2||NeedsAttention())return false;
            var a=players[0];var b=players[1];var sa=shifts[a.Id];var sb=shifts[b.Id];
            if(!Shown(a)||!Shown(b)||!sa.Ready||!sb.Ready||sa.Busy||a.Held||b.Held||
                !Nearby(a,b)||a.Life.Urgent||b.Life.Urgent||otherTask!=sb.Key)return false;
            if(scene=="relay"&&(leadTask!=sa.Key||sa.State!=JobState.Done))return false;
            if(scene=="after")return sb.State==JobState.Done;
            return sb.State==JobState.Running;
        }
        void ChatCare(Pet a,Pet b,double t){
            if(state.Mode!=Mode.Playful||speaker>=0||menu.Visible||tip.Visible||InStudio)return;
            int line=t<3.6?0:1;
            if(line<careLine)return;
            var who=line==0?a:b;
            Say(who.Id,CareWords(scene,who.Id,line==1));careLine=line+1;
            lineEnd=now+3.1;
        }
    }
}
