using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckHomeRoutes(){
            var demo=new Profile().Pets;int saves=0;
            using(var form=new HomeRoutes(art,demo,i=>new[]{"桌面","在家","留在陪看席"}[i],()=>saves++)){
                form.TopLevel=false;form.RestorePanel();
                var modes=form.Controls.OfType<Button>().Where(c=>c.Text.Contains("听我安排")).ToArray();
                var clocks=form.Controls.OfType<DateTimePicker>().OrderBy(c=>c.Top).ThenBy(c=>c.Left).ToArray();
                var extras=form.Controls.OfType<CheckBox>().OrderBy(c=>c.Top).ToArray();
                Require(modes.Length==3&&clocks.Length==6&&clocks.All(c=>!c.Enabled&&!c.Visible)&&extras.All(c=>!c.Enabled),
                    "three independent routes default to manual");
                form.Choose(0,HomePlan.Daily);form.Choose(1,HomePlan.Tired);
                form.Choose(2,HomePlan.Hint);extras[0].Checked=true;
                Require(clocks.Take(2).All(c=>c.Visible&&c.Enabled)&&clocks.Skip(2).All(c=>!c.Visible&&!c.Enabled)&&
                    extras.Count(c=>c.Enabled)==2,"only the scheduled resident shows time controls");
                form.Choose(1,HomePlan.Daily);
                clocks[2].Value=DateTime.Today.AddHours(21);
                form.Choose(1,HomePlan.Hint);
                Require(!clocks[2].Visible&&!clocks[3].Visible,"switching to reminders hides both time fields");
                form.Choose(1,HomePlan.Daily);
                Require(clocks[2].Visible&&clocks[3].Visible&&clocks[2].Value.Hour==21,"switching back restores edited times");
                form.Choose(1,HomePlan.Tired);
                clocks[1].Value=clocks[0].Value;
                Require(!form.Apply()&&saves==0&&demo.All(m=>m.Travel.Mode==0),"same-minute error leaves all plans intact");
                clocks[1].Value=DateTime.Today.AddHours(8);
                Require(form.Apply()&&saves==1&&demo[0].Travel.Overtime&&demo[0].Travel.LeaveAt==480&&
                    demo[1].Travel.Mode==HomePlan.Tired&&demo[2].Travel.Mode==HomePlan.Hint,"one save commits the three edited plans");
                form.Reflow(new Rectangle(0,0,1920,1080),1,Point.Empty);
                SavePanel(form,"home-routes.png");
                form.Reflow(new Rectangle(-1920,0,1920,1080),1.5f,new Point(-1700,20));
                Require(form.Controls.Cast<Control>().All(c=>form.ClientRectangle.Contains(c.Bounds))&&
                    clocks[0].Right<clocks[1].Left,"route controls stay inside the canvas at 150 percent on a negative display");
                SavePanel(form,"home-routes-150.png");
            }
        }
        void CheckHomeTravel(){
            CheckHomeRoutes();
            CareFixture();EndHover();CloseDoorCard();
            var prior=state.House;
            state.House=new HousePosition();LocateHouse();Draw();
            var d=pets[0];
            foreach(var p in pets)p.Pref.Travel=new HomePlan();
            var plan=d.Pref.Travel;
            var night=simulatedDay.Date.AddHours(22.5);
            foreach(int mode in new[]{HomePlan.Hint,HomePlan.Tired}){
                var fixedNight=new HomePlan{Mode=mode,ReturnAt=12*60,LeaveAt=14*60};
                var start=night.Date.AddHours(22);
                Require(!fixedNight.Due(false,start.AddMinutes(-1),31,false)&&fixedNight.Due(false,start,31,false)&&
                    fixedNight.Due(false,start.AddMinutes(299),31,false)&&!fixedNight.Due(false,start.AddHours(5),31,false)&&
                    !fixedNight.Due(false,night.Date.AddHours(13),31,false)&&fixedNight.Due(false,night.Date.AddHours(13),30,false),
                    "fixed night and low energy ignore the saved daily interval for mode "+mode);
            }
            simulatedDay=night;
            nextTravel=0;TravelTick(LocalDay);
            Require(trip==null&&!d.Pref.Inside&&!plan.Due(false,night,5,false),"manual means manual even late at night");
            plan.Mode=HomePlan.Daily;
            Require(!plan.HomeAt(night.AddMinutes(-1))&&plan.HomeAt(night)&&plan.HomeAt(night.Date.AddDays(1))&&
                plan.HomeAt(night.Date.AddHours(7).AddMinutes(59))&&!plan.HomeAt(night.Date.AddHours(8)),
                "local overnight window includes bedtime and excludes the exact departure minute");
            var day=new HomePlan{Mode=HomePlan.Daily,ReturnAt=8*60,LeaveAt=19*60};
            Require(day.HomeAt(night.Date.AddHours(8))&&!day.HomeAt(night.Date.AddHours(19))&&!day.HomeAt(night.Date),
                "daytime interval and missed transitions use the current period");
            HoldTravel(d);Save();
            var copy=store.Load().Pets[0].Travel;
            Require(copy.Mode==HomePlan.Daily&&copy.Held(TravelUtc.AddSeconds(899))&&!copy.Held(TravelUtc.AddMinutes(15))&&
                !copy.Held(TravelUtc.AddHours(-1)),"manual hold survives restart and expires after 15 minutes without a clock rollback lock");
            nextTravel=0;TravelTick(LocalDay);
            Require(trip==null,"fresh manual placement wins over bedtime");
            simulatedDay=night.AddMinutes(16);
            watchInvited=new[]{true,false,false};nextTravel=0;TravelTick(LocalDay);
            Require(trip==null&&watchInvited[0]&&d.WatchPose==null,"invitation alone protects a paused or briefly unavailable viewer");
            watchInvited=null;
            state.Roam=false;Require(TravelBlock(d,true,false)!=null,"no travel without roaming");state.Roam=true;
            d.Pref.Pinned=true;Require(TravelBlock(d,true,false)!=null,"pinned resident stays put");d.Pref.Pinned=false;
            state.Mode=Mode.Focus;Require(TravelBlock(d,true,false)!=null,"focus defers travel");state.Mode=Mode.Quiet;
            state.Ghost=true;Require(TravelBlock(d,true,false)!=null,"passthrough defers travel");state.Ghost=false;
            state.HouseHidden=true;Require(TravelBlock(d,true,false)!=null,"hidden house defers travel");state.HouseHidden=false;
            var area=d.WorkArea;d.WorkArea=Rectangle.Empty;
            Require(TravelBlock(d,true,false)!=null,"no cross-monitor shortcut");d.WorkArea=area;
            d.Start("sleep",now,0);Require(TravelBlock(d,true,false)!=null,"scheduled trip cannot wake a sleeping pet");d.Stop(now);
            d.Life.Food=9;Require(TravelBlock(d,true,false)!=null,"urgent food outranks the trip");d.Life.Food=70;
            testMotion=true;
            var anchor=d.Feet;int sx=d.Pref.X,sy=d.Pref.Y;
            nextTravel=0;TravelTick(LocalDay);
            Require(trip!=null&&trip.Home&&d.Act=="journey"&&!d.Pref.Inside,"walking to a door does not commit an arrival");
            now+=trip.Duration*.5;TravelTick(LocalDay);Draw();
            Require(d.Feet==anchor&&d.DisplayFeet!=anchor&&area.Contains(d.DisplayFeet)&&d.Pose.StartsWith("move_"),
                "travel renders moving feet without changing the saved desktop anchor");
            now=trip.Began+trip.Duration-.07;TravelTick(LocalDay);Draw();
            Require(ShownHeight(d)<d.BodyHeight&&area.Contains(d.DisplayFeet),"shrink at the threshold without changing desktop size");
            watchInvited=new[]{true,false,false};now+=5;TravelTick(LocalDay);
            Require(trip==null&&watchInvited[0]&&!d.Pref.Inside&&d.DisplayFeet==anchor&&d.Pref.Recent=="",
                "even a last-frame invitation cancels entry without losing consent or logging a visit");
            watchInvited=null;
            nextTravel=0;TravelTick(LocalDay);now+=5;TravelTick(LocalDay);Draw();
            Require(trip==null&&d.Pref.Inside&&!d.Visible&&d.Pref.X==sx&&d.Pref.Y==sy&&house.Pulsing(now)&&!Viewing&&
                d.Pref.Recent.Contains("按作息")&&Blank(d)&&store.Load().Pets[0].Inside,
                "one quiet arrival, closed house stays closed, no learned evidence");
            simulatedDay=night.Date.AddDays(1).AddHours(8);
            now+=6;TravelTick(LocalDay);Draw();
            Require(trip!=null&&!trip.Home&&!d.Pref.Inside&&d.Visible&&d.DisplayFeet!=d.Feet&&ShownHeight(d)<d.BodyHeight,"morning starts at the threshold");
            now+=6;TravelTick(LocalDay);
            Require(trip==null&&d.Feet==anchor&&d.Pref.Entries().Length==2&&d.Pref.Recent.Contains("出门"),
                "morning restores a free desktop anchor and records one departure");
            d.Stop(now);ComeHome(d);now+=20;TravelTick(LocalDay);
            Require(d.Pref.Inside&&trip==null&&plan.Held(TravelUtc),"manual return blocks a scheduled departure");
            CallOutside(d);simulatedDay=night.AddDays(1);now+=30;Animate(d,.1,LocalDay);TravelTick(LocalDay);
            Require(!d.Pref.Inside&&plan.Held(TravelUtc)==false&&trip!=null,"expired manual override permits the next evening");
            TakeTraveler(d);
            Require(trip==null&&plan.Held(TravelUtc)&&d.Free,"taking a walker interrupts her trip");
            plan.HoldUntil=0;plan.Mode=HomePlan.Hint;nextTravel=0;TravelTick(LocalDay);
            Require(!d.Pref.Inside&&d.Act=="homeHint"&&speaker<0&&house.Pulsing(now),"quiet hint never moves the resident or speaks");
            d.Stop(now);now+=12;TravelTick(LocalDay);
            Require(d.Act=="idle","at most one hint per resident per hour");
            plan.Mode=HomePlan.Tired;simulatedDay=night.Date.AddDays(2).AddHours(12);testMotion=false;
            Require(!plan.Due(false,LocalDay,60,false)&&plan.Due(false,LocalDay,30,false)&&
                !plan.Due(true,LocalDay,25,false),"tired mode is one-way and works during daytime");
            d.Life.Energy=28;nextTravel=0;TravelTick(LocalDay);
            Require(d.Pref.Inside&&d.Asleep&&trip==null&&d.Pref.Recent.Contains("休息"),"reduced motion settles a tired resident in one step");
            d.Stop(now);d.Life.Energy=75;CallOutside(d);d.Stop(now);plan.HoldUntil=0;
            Job(0,JobState.Running,"late-work");var began=tracks[0].Began;
            now+=1201;
            Require(TravelBlock(d,true,false)!=null&&!Overtime(d),"busy actor never travels by default");
            plan.Overtime=true;
            Require(Overtime(d)&&TravelBlock(d,false,false)!=null,"overtime is opt-in and inbound only");
            nextTravel=0;TravelTick(LocalDay);
            Require(d.Pref.Inside&&tracks[0].Began==began&&tracks[0].Acting(now)==JobState.Running&&
                IndoorPose(d).StartsWith("work")&&d.Pref.Recent.Contains("工作"),"overtime arrival keeps work duration, pose and home history");
            Job(0,JobState.Waiting,"need-input");
            Require(!Overtime(d)&&TravelBlock(d,true,false)!=null,"approval never qualifies as overtime");
            plan.Mode=HomePlan.Manual;CallOutside(d);CareFixture();
            foreach(var p in pets){p.Pref.Travel=new HomePlan{Mode=HomePlan.Daily};p.Stop(now);}
            simulatedDay=night;testMotion=true;nextTravel=0;TravelTick(LocalDay);
            Require(trip!=null&&pets.Count(p=>p.Act=="journey")==1,"only one resident is on the doorstep");
            SetAway(true);SetAway(false);
            Require(trip==null&&pets.All(p=>!p.Pref.Inside&&p.Act!="journey"),"fullscreen cancels an uncommitted trip");
            testMotion=false;StartFold(true);
            foreach(var p in pets){p.Stop(now);p.Pref.Travel.Mode=HomePlan.Manual;}
            var fish=pets[1];fish.Pref.Travel.Mode=HomePlan.Daily;
            watchInvited=new[]{true,false,false};
            nextTravel=0;TravelTick(LocalDay);Draw();
            Require(Viewing&&fish.Pref.Inside&&occupants[1]!=null&&watchInvited[0]&&!d.Pref.Inside,
                "an uninvited resident can enter the expanded parlor without clearing her roommate's invitation");
            watchInvited=null;
            int storedX=fish.Pref.X;fish.WorkArea=Rectangle.Empty;CheckDisplays();
            Require(fish.WorkArea==houseArea&&fish.Pref.X==storedX&&fish.Pref.Inside,
                "indoor display refresh preserves the saved desktop anchor");
            StartFold(false);
            var occupied=fish.Feet;
            d.Place(occupied.X,occupied.Y,area,d.BodyHeight,true);
            simulatedDay=night.AddHours(12);nextTravel=0;TravelTick(LocalDay);
            Require(!fish.Pref.Inside&&fish.Feet!=occupied&&FreeLanding(fish,fish.Feet)&&d.Feet==occupied,
                "an occupied morning position selects a free doorstep without moving its owner");
            foreach(var p in pets)p.Pref.Travel=new HomePlan();
            testMotion=null;state.House=prior;LocateHouse();CareFixture();Draw();
        }
    }
}
