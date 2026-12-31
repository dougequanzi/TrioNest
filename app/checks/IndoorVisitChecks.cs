using System;
using System.IO;
using System.Linq;

namespace Nest {
    internal sealed partial class Room {
        void ResetVisitFixture(){
            CancelVisit();
            scanVisit=nextVisit=0;
            lastVisit=null;
            Array.Clear(visitCooldown,0,visitCooldown.Length);
            foreach(var p in pets){p.Pref.Inside=false;p.Pref.Hidden=false;p.Pref.Seat=p.Id;}
            CareFixture();
            foreach(var p in pets){p.Pref.Inside=true;p.Hide();}
            state.WorkCare=state.LinkActivity=state.Social=true;
        }
        void CheckIndoorVisits(){
            if(!testing)throw new InvalidOperationException("Use an isolated profile for indoor fixtures");
            var d=pets[0];var f=pets[1];var c=pets[2];
            bool care=state.WorkCare,social=state.Social,activity=state.LinkActivity;
            var slots=pets.Select(p=>p.Pref.Seat).ToArray();
            var inside=pets.Select(p=>p.Pref.Inside).ToArray();
            try{
                ResetVisitFixture();
                Require(!CanVisit("star",0,0)&&!CanVisit("star",-1,0)&&!CanVisit("care",0,3)&&!CanVisit("other",0,1),
                    "indoor invites reject invalid residents and unknown scripts");
                d.Pref.Inside=false;
                Require(!CanVisit("meal",1,0)&&!CanVisit("star",0,2),"indoor gestures cannot cross a wall");
                d.Pref.Inside=true;
                f.Start("eat",now,6);
                Require(!CanVisit("meal",1,0)&&!CanVisit("star",0,1),"a diner cannot simultaneously serve or catch");
                f.Stop(now);d.Start("sleep",now,0);
                Require(!CanVisit("star",2,1)&&CanVisit("care",2,1),"quiet company only while another resident sleeps");
                d.Stop(now);state.Social=false;VisitTick();
                Require(!Visiting&&InviteInside("star",2,0)&&!InviteInside("meal",1,0)&&!InVisit(f),
                    "manual invitation works with autonomy off and reserves exactly two actors");
                CheckIndoorFlight();
                double fun=d.Life.Fun;
                f.Pref.Hidden=true;now=visit.Started+visit.Duration;VisitTick();VisitTick();
                Require(!Visiting&&d.Life.Fun>fun&&d.Pref.Entries().Length==1&&c.Pref.Entries().Length==1&&
                    f.Pref.Recent==""&&store.Load().Pets[0].Recent==d.Pref.Recent,
                    "an uninvolved hidden resident never blocks or receives an indoor result");
                Require(c.Pref.Recorded(2,LocalDay)&&d.Pref.Recorded(2,LocalDay)&&c.Pref.Recorded(3,LocalDay)&&
                    c.Pref.Habits.Friends.Days[0].Value==0&&!d.Pref.Recorded(3,LocalDay)&&Blank(f),
                    "chosen indoor stars teach both players and only the inviter learns a friend");
                Require(InviteInside("star",2,0),"same pair may play again on the same day");
                now+=10;VisitTick();
                Require(c.Pref.Habits.Stars.Days.Count==1&&d.Pref.Habits.Stars.Days.Count==1&&
                    c.Pref.Habits.Friends.Days.Count==1,"daily evidence shared across repeated games");

                ResetVisitFixture();
                InviteInside("star",2,0);RevokeVisitTraining(2,0);RevokeVisitTraining(0,2);
                now+=10;VisitTick();
                Require(!Visiting&&pets.All(Blank)&&d.Pref.Recent!="","learning paused or forgotten mid-game cannot return at settlement");
                ResetVisitFixture();
                InviteInside("care",1,0);f.Pref.Seat=2;now+=8;VisitTick();
                Require(!Visiting&&pets.All(p=>p.Pref.Recent==""&&Blank(p)),"losing a reserved seat cancels an indoor visit");
                f.Pref.Seat=1;
                Require(InviteInside("star",2,0),"valid seat restored after cancellation");
                d.Pref.Inside=false;now+=12;VisitTick();d.Pref.Inside=true;
                Require(!Visiting&&pets.All(p=>p.Pref.Recent==""&&Blank(p)),"departing before the last tick never completes a pass");
                InviteInside("meal",1,0);d.Pref.Hidden=true;now+=9;VisitTick();d.Pref.Hidden=false;
                Require(!Visiting&&pets.All(p=>p.Pref.Recent==""),"hidden target invalidates a meal before commitment");
                InviteInside("care",1,0);state.Mode=Mode.Focus;now+=8;VisitTick();state.Mode=Mode.Quiet;
                Require(!Visiting&&pets.All(p=>p.Pref.Recent==""),"focus cancels a visit even when time skips to its end");
                InviteInside("care",1,0);double company=f.Life.Company;
                now+=8;VisitTick();
                Require(!Visiting&&f.Life.Company>company&&f.Pref.Recorded(3,LocalDay)&&!d.Pref.Recorded(3,LocalDay)&&
                    f.Pref.Recent!=""&&d.Pref.Recent!="","requested quiet visit settles both journals and the initiator's choice");

                ResetVisitFixture();
                d.Life.Food=40;
                Job(SourceOf(0),JobState.Running,"indoor-delivery");
                double began=tracks[0].Began;
                Require(!CanVisit("star",2,0)&&!CanVisit("meal",0,1)&&CanVisit("meal",1,0),
                    "busy resident can receive food but cannot lead or play");
                now+=50;VisitTick();
                Require(Visiting&&visit.Kind=="meal"&&visit.From==f&&visit.To==d&&!visit.Manual&&visit.Working,
                    "hungry worker at home receives an automatic meal from the whale");
                var seats=ExampleStations();var poses=new[]{"work_1","sit","sit"};
                now+=3.6;ApplyVisit(seats,poses);
                var bowl=VisitBowl(visit,3.6,seats);
                Require(poses[0]=="work_1"&&bowl!=null&&bowl.X>=115&&bowl.X<=121&&Math.Abs(bowl.Y+bowl.Size*84/184-298)<.1&&seats[1][0]<parlorSpec.Seats[1][0]&&
                    tracks[0].Began==began&&f.Pref.Seat==1,"visitor walks over with one bowl without replacing the typing clock or saved seat");
                var late=VisitBowl(visit,6.89,seats);
                Require(late!=null&&late.Size<bowl.Size&&late.X==bowl.X&&
                    Math.Abs(late.Y+late.Size*84/184-298)<.1&&VisitBowl(visit,7.1,seats)==null,
                    "bowl rests on the right edge of the desktop through its last frame");
                now+=6;VisitTick();VisitTick();
                Require(!Visiting&&pets.All(Blank)&&d.Life.Food==74&&f.Pref.Entries().Length==1&&d.Pref.Entries().Length==1&&
                    !File.ReadAllText(Path.Combine(testDir,"home.json")).Contains("indoor-delivery"),
                    "automatic meal credits one reward, two safe entries and no training or task data");
                d.Life.Food=38;now+=170;
                var next=IndoorChoice();
                Require(next!=null&&next.Kind=="care"&&next.To==d,"same task avoids a second meal and allows prolonged-work company");
                VisitTick();
                Require(Visiting&&visit.Kind=="care","automatic quiet company for the worker");
                Job(SourceOf(0),JobState.Running,"replacement");now+=9;VisitTick();
                Require(!Visiting&&d.Pref.Entries().Length==1,"a changed work identity cancels old care");

                ResetVisitFixture();
                Require(InviteInside("meal",1,0),"manual meal can be offered offline");
                now+=3.2;seats=ExampleStations();poses=new[]{"sit","sit","sit"};
                ApplyVisit(seats,poses);
                Require(poses[0].StartsWith("eat_")&&VisitBowl(visit,3.2,seats)==null,"eating sprite takes over without a duplicate bowl");
                CancelVisit();
                BeginVisit("star",c,d,false);
                Require(visit.Third==f&&InVisit(f),"third free housemate joins a spontaneous rally");
                now+=12;VisitTick();
                Require(!Visiting&&pets.All(p=>p.Pref.Entries().Length==1&&Blank(p)),"three-way rally has three entries and zero learned choices");
            }finally{
                ResetVisitFixture();
                state.WorkCare=care;state.Social=social;state.LinkActivity=activity;
                for(int i=0;i<pets.Length;i++){pets[i].Pref.Inside=inside[i];pets[i].Pref.Seat=slots[i];}
                Fresh();Draw();
            }
        }
        int[][] ExampleStations(){
            return parlorSpec.Seats.Select(s=>(int[])s.Clone()).ToArray();
        }
        void CheckIndoorFlight(){
            var v=visit;
            int first=VisitFrame;
            now=v.Started+1.6;
            var seats=ExampleStations();
            string[] poses={"sit","sit","sit"};
            ApplyVisit(seats,poses);
            var start=Rally(v,1.6,seats,null,art);
            var send=PalmCenter(art,seats,2,false,start.Size);
            Require(VisitFrame!=first&&poses[2]=="pass_left"&&Math.Abs(start.X-send.X)<.1&&Math.Abs(start.Y-send.Y)<.1,
                "right-hand resident sends left from her actual inward palm");
            now=v.Started+2.89;
            seats=ExampleStations();ApplyVisit(seats,poses);
            var end=Rally(v,2.89,seats,null,art);
            var receive=PalmCenter(art,seats,0,true,end.Size);
            Require(poses[0]=="pass_right"&&Math.Abs(end.X-receive.X)<.1&&Math.Abs(end.Y-receive.Y)<.1,
                "left-hand resident catches on the right, not beyond her seat");
            using(var b=Art.New(560,380))
            using(var g=Art.PenBoard(b))DrawVisit(g,art,seats,poses);
            Require(SameCatchHand(v,seats),"changing direction keeps the same hand through the catch");
        }
        bool SameCatchHand(IndoorVisit v,int[][] seats){
            var a=Rally(v,2.929,seats,null,art);
            var b=Rally(v,2.931,seats,null,art);
            return Math.Abs(a.X-b.X)<.01&&Math.Abs(a.Y-b.Y)<.01;
        }
    }
}
