using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;

namespace Nest {
    internal sealed partial class Room {
        // One house-wide activity owns the prop and the two actors. A sleeping
        // neighbour is only a location for the night light, never an actor.
        sealed class Chance {
            internal Pet From,To;
            internal string Kind;
            internal double Weight;
        }
        readonly Dictionary<string,double> cooling=new Dictionary<string,double>();
        readonly bool[] starChoice=new bool[3];
        double nextSocial=32,lastStep;
        int friendChoice=-1,lastPair=-1;
        bool automaticScene;
        Pet visitor;
        string lastKind;
        bool Duet {get{return Caring||scene=="share"||scene=="tease"||scene=="read"||scene=="light";}}
        bool Playing {get{return scene=="pass"||Duet;}}
        static int PairKey(Pet a,Pet b){return Math.Min(a.Id,b.Id)*3+Math.Max(a.Id,b.Id);}
        static bool WillPlay(Pet p){
            return !p.Asleep&&!p.SleepCue&&!p.Held&&!p.Bedtime&&p.Act!="goodnight";
        }
        bool CanInvite(Pet a,Pet b){
            return a!=b&&!Focused&&Shown(a)&&Shown(b)&&WillPlay(a)&&WillPlay(b)&&a.Area==b.Area;
        }
        void Offer(List<Chance> list,Pet from,Pet to,string kind,double weight){
            double deadline;
            if(cooling.TryGetValue(kind,out deadline)&&now<deadline)return;
            if(kind==lastKind)weight*=.3;
            if(to!=null){
                // Preference affects which available roommate is invited, never consent.
                weight*=1+1.75*from.Pref.Habits.FriendBias(to.Id);
                if(PairKey(from,to)==lastPair)weight*=.58;
                weight/=1+.22*Math.Abs(from.X-to.X)/from.BodyHeight;
            }
            if(kind=="pass")weight*=1+1.65*from.Pref.Habits.StarBias;
            if(weight>0)list.Add(new Chance{From=from,To=to,Kind=kind,Weight=weight});
        }
        List<Chance> Invitations(){
            var list=new List<Chance>();
            foreach(var a in pets){
                if(!CanJoinPlay(a))continue;
                bool partner=false;
                foreach(var b in pets){
                    if(a==b||!Shown(b)||!Nearby(a,b))continue;
                    if(b.Asleep){
                        if(a.Id==2&&!a.Life.RestNeeded&&Math.Abs(a.Y-b.Y)<.6*a.BodyHeight)
                            Offer(list,a,b,"light",22);
                        continue;
                    }
                    if(!CanJoinPlay(b))continue;
                    partner=true;
                    double lonely=Math.Max(0,78-Math.Min(a.Life.Company,b.Life.Company));
                    double bored=Math.Max(0,76-Math.Min(a.Life.Fun,b.Life.Fun));
                    // The whale brings meals and keeps company. A hungry dragon is
                    // more likely to share a snack. The cat looks for a playmate.
                    if(a.Life.Energy>=26&&b.Life.Energy>=24&&Math.Min(a.Life.Food,b.Life.Food)<75){
                        double appetite=75-Math.Min(a.Life.Food,b.Life.Food);
                        Offer(list,a,b,"share",(a.Id==1?14:a.Id==0?7:2)+appetite*(a.Id==1?1.65:.58)
                              +(a.Id==1&&b.Id==0?9:0)+(a.Id==0&&b.Id==1?5:0));
                    }
                    if(a.Life.Food>=25&&b.Life.Food>=25)
                        Offer(list,a,b,"read",(a.Id==1?10:4)+lonely*.52+Math.Max(0,60-Math.Min(a.Life.Energy,b.Life.Energy))*.7);
                    if(a.Life.RestNeeded||b.Life.RestNeeded)continue;
                    Offer(list,a,b,"pass",(a.Id==2?16:3)+(a.Id==2&&b.Id==1?7:0)
                        +bored*(a.Id==2?1:.35)+lonely*.21+(a.WantsPlay>now?28:0));
                    if(a.Id==2&&b.Id==0&&b.Life.Energy>48&&b.Life.Food>38)
                        Offer(list,a,b,"tease",17+bored*.47);
                }
                if(!partner&&!a.Life.RestNeeded&&(a.Id==2||a.WantsPlay>now||a.Pref.Habits.StarBias>0))
                    Offer(list,a,null,"pass",6);
            }
            return list;
        }
        void SocialStep(){
            if(!state.Social||state.Hidden||Focused||scene!=null||speaker>=0||menu.Visible||grabbed!=null||away||NeedsAttention())return;
            if(watchLife!=null&&watchLife.Paired)return;
            if(TryCare()||now<nextSocial)return;
            nextSocial=now+5;
            var list=Invitations();
            if(list.Count==0)return;
            if(list.Any(x=>x.To!=null))list.RemoveAll(x=>x.To==null);
            double ticket=rng.NextDouble()*list.Sum(x=>x.Weight);
            var pick=list.FirstOrDefault(x=>(ticket-=x.Weight)<=0)??list[list.Count-1];
            BeginPlay(pick.Kind,pick.To==null?new List<Pet>{pick.From}:new List<Pet>{pick.From,pick.To},true,false);
        }
        void Invite(int from,int to,string kind){
            var a=pets[from];var b=pets[to];
            if(CanInvite(a,b))BeginPlay(kind,new List<Pet>{a,b},false,true);
        }
        void BeginPlay(string kind,List<Pet> actors,bool automatic,bool selected){
            CancelScene();
            scene=kind;automaticScene=automatic;players=actors;launch=now;lastTurn=-1;
            var lead=players[0];int h=lead.BodyHeight;
            if(Caring)StartCare(lead,players[1]);
            if(selected&&CanLearn(lead))friendChoice=lead.Id;
            foreach(var p in players){
                if(kind=="light"&&p!=lead)continue;
                starChoice[p.Id]=!automatic&&CanLearn(p);
                p.Stop(now);p.WantsPlay=0;
                p.Start(kind=="pass"?"pass":"duet",now,0);
            }
            if((kind=="share"||kind=="read"||(Caring&&kind!="after"))&&Math.Abs(lead.Y-players[1].Y)<.40*h){
                var b=players[1];
                float target=b.X+Math.Sign(lead.X-b.X)*1.05f*h;
                if(Math.Abs(lead.X-b.X)>1.48*h&&StepToward(lead,target,null)){
                    visitor=lead;lastStep=now;
                }
            }
            TickScene();Draw();
        }
        void ResetPlay(){
            if(visitor!=null){visitor.Stop(now);visitor=null;}
            if(Playing){
                nextCare=Math.Max(nextCare,now+(Caring?(state.Mode==Mode.Playful?48:75):(state.Mode==Mode.Playful?14:22)));
                if(Caring){leadTask=otherTask=null;careLine=0;}
                nextSocial=now+(state.Mode==Mode.Playful?rng.Next(65,111):rng.Next(100,161));
                cooling[scene]=now+(scene=="pass"?155:scene=="light"?300:180);
                lastKind=scene;
                lastPair=players.Count>1?PairKey(players[0],players[1]):-1;
            }
            Array.Clear(starChoice,0,starChoice.Length);
            friendChoice=-1;automaticScene=false;
        }
        bool PlayValid(){
            if(Focused||players==null||players.Count==0||(Caring&&!CareValid()))return false;
            var a=players[0];
            foreach(var p in players){
                if(!Shown(p)||p.Held)return false;
                if(scene=="light"&&p!=a){if(!p.Asleep)return false;continue;}
                if(p.Act!=(p==visitor?"walk":scene=="pass"?"pass":"duet"))return false;
            }
            return true;
        }
        void FinishPlay(){
            if(Caring){FinishCare();return;}
            var lead=players[0];var day=LocalDay;
            foreach(var p in players){
                if(scene=="light"&&p!=lead)continue;
                p.Life.Reward(scene=="pass"?"star":scene);
                if(CanLearn(p)){
                    if(starChoice[p.Id]){
                        if(scene=="pass")p.Pref.Habits.RecordStar(day);
                        else p.Pref.Habits.RecordOtherPlay(day);
                    }
                    if(friendChoice==p.Id)p.Pref.Habits.RecordFriend(day,players[1].Id);
                }
                string who=players.Count==3?"大家":players.Count==1?"":Art.Names[players[p==lead?1:0].Id];
                string text=scene=="light"?"给"+who+"留了颗晚安星":
                            scene=="share"?(p==lead?"分了半碗饭给"+who:"吃到了"+who+"分的饭"):
                            scene=="read"?"和"+who+"一起看了会儿书":
                            scene=="tease"?(p==lead?"拿星星逗了逗"+who:"被"+who+"的星星逗笑了"):
                            who==""?"自己拨了两下星星":"和"+who+"传了两轮星星";
                p.Pref.Remember(day.ToString("MM/dd HH:mm")+"  "+text);
            }
            string done=scene;CancelScene();
            if(done=="pass")lead.Start("greet",now,1.4);
            Save();
        }

        void TickDuet(){
            var a=players[0];var b=players[1];
            if(visitor!=null){
                a.Walk(Math.Max(0,Math.Min(.5,now-lastStep)),a.BodyHeight);lastStep=now;
                if(Math.Abs(a.X-a.Target)>.5&&now-launch<5){b.Expression=Caring?WorkArt.Pose(b.Id,JobState.Running,now-launch):"wave_greet";return;}
                visitor=null;a.Start("duet",now,0);b.Began=launch=now;
            }
            double t=now-launch;
            if(Caring){
                ActWorkDuet(a,b,t);
                if(Caring)ChatCare(a,b,t);
                return;
            }
            if(scene=="share"){
                if(t>=7.4){FinishPlay();return;}
                a.Expression=t<1?"wave_greet":t<2.6?"happy":"eat";
                b.Expression=t<1?"confused":t<2.6?"happy":"eat";
            }else if(scene=="read"){
                if(t>=12){FinishPlay();return;}
                a.Expression=t<1.6?"wave_greet":"focus_quiet";
                b.Expression=t<1.6?"happy":t<2.4?"sit":"focus_quiet";
            }else if(scene=="tease"){
                if(t>=6.4){FinishPlay();return;}
                a.Expression=t<1.2?"signature_idle":t<3.9?StarToss.Pose(HandRight(a)):"laugh_big";
                b.Expression=t<1.2?"idle":t<2.65?"confused":t<4.5?"pout_shy":"laugh_big";
            }else if(scene=="light"){
                if(t>=5.6){FinishPlay();return;}
                a.Expression=t<1?"signature_idle":t<2.4?StarToss.Pose(HandRight(a)):"sit";
            }
        }
        void DrawDuet(){
            if(visitor!=null)return;
            var a=players[0];var b=players[1];
            double t=now-launch;
            if(Caring){DrawWorkDuet(a,b,t);return;}
            float x=a.X,y=a.Y,dir=b.X>=a.X?1f:-1f;
            int h=a.BodyHeight;
            float size=.23f*h;double spin=0;
            string prop="prop_star_gold";
            if(scene=="share"&&t<2.6){
                float f=(float)Math.Min(1,Math.Max(0,(t-.62)/1.75));
                f=f*f*(3-2*f);
                x+=(b.X-a.X)*f+dir*h*.27f*(1-2*f);
                y+=(b.Y-a.Y)*f-h*(.31f+.32f*4*f*(1-f));
                prop="prop_bowl_rice";size=.31f*h;
            }else if(scene=="tease"&&t>=1.2&&t<3.9){
                var palm=Hand(a,(int)size);
                float f=(float)Math.Sin(Math.Min(1,Math.Max(0,(t-1.4)/2.3))*Math.PI);
                x=palm.X+(b.X-dir*h*.31f-palm.X)*f;
                y=palm.Y+(b.Y-.58f*h-palm.Y)*f-.4f*h*(float)Math.Sin(Math.PI*f);
                spin=f*360/168;
            }else if(scene=="light"&&t>=1){
                float f=(float)Math.Min(1,(t-1)/1.45);
                size=.18f*h;
                var palm=Hand(a,(int)size);
                x=palm.X+(b.X-dir*.42f*h-palm.X)*f;
                y=palm.Y+(b.Y-.12f*h-palm.Y)*f-h*.12f*4*f*(1-f);
                spin=f*360/168;
            }else{if(star.Visible)star.Hide();return;}
            var area=a.Area;
            x=Math.Max(area.Left+size*.6f,Math.Min(area.Right-size*.6f,x));
            y=Math.Max(area.Top+size*.6f,Math.Min(area.Bottom-size*.6f,y));
            star.At(art,x,y,(int)size,spin,prop);
        }
    }
}
