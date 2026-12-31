using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Nest {
    internal sealed partial class Room {
        // All inputs are synthetic. The checks exercise the real overlay without
        // asking the operating system for a captured window or persisting any cue.
        void WatchPreview(){
            int width=(int)(4.3*h),gap=h/10,row=(int)(1.55*h);
            var area=pets[0].WorkArea;
            var bounds=new Rectangle(area.Left+16,area.Top+8,area.Width-32,area.Height/3);
            var all=new[]{true,true,true};
            string[] headers={"同一幕，三种反应","小蓝云一抖，猫猫就注意到了","猫猫转向肥龙，肥鱼也看了过来"};
            using(var sheet=Art.New(width,3*row+4*gap))
            using(var g=Art.PenBoard(sheet)){
                g.Clear(Color.FromArgb(246,247,253));
                for(int i=0;i<3;i++){
                    state.Social=i>0;
                    if(i<2){
                        BeginWatchLife();
                        WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true},all,bounds,2);
                    }
                    var still=new WatchCue{Kind=WatchKind.Still,Duration=1};
                    if(i==2)WatchLifeTick(still,all,bounds,3);
                    WatchLifeTick(still,all,bounds,i==0?2.3:i==1?2.6:3.45);
                    Draw();
                    int y=gap+i*(row+gap);
                    using(var path=Art.Round(new RectangleF(gap,y,width-2*gap,row),gap*2)){
                        using(var fill=new SolidBrush(i==0?Color.FromArgb(236,230,251):
                             i==1?Color.FromArgb(226,239,255):Color.FromArgb(252,233,243)))g.FillPath(fill,path);
                        Art.Word(g,headers[i],.125f*h,Color.FromArgb(52,51,86),
                            new RectangleF(0,y+.05f*h,width,.24f*h),true);
                        var origin=new Point(pets[1].Feet.X-width/2,pets[1].Feet.Y-y-row+gap);
                        foreach(var p in pets)p.DrawPreview(g,origin);
                    }
                }
                sheet.Save("watch-life.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            ClearWatchLife();
        }
        void CheckWatchSeats(){
            // A negative-origin 1080p monitor, standard size at 150%, with a
            // taskbar. Three 232px boxes cannot fit in two 192px side margins.
            var screen=new Rectangle(-1920,-60,1920,1008);
            var full=new Rectangle(screen.Location,new Size(1920,1080));
            var centre=new Rectangle(screen.Left+480,screen.Top,960,screen.Height);
            var plan=new WatchSeats();
            for(int i=0;i<3;i++){
                plan.Home[i]=new Point(screen.Left+720+i*240,screen.Bottom-6);
                plan.Height[i]=207;
            }
            plan.Arrange(screen,full,7,7);
            var row=plan.At.Select(p=>WatchFootprint(p,207)).OrderBy(box=>box.Left).ToArray();
            Require(plan.At[0].X<plan.At[1].X&&plan.At[1].X<plan.At[2].X&&
                row.All(box=>screen.Contains(box)&&screen.Bottom-box.Bottom<=8&&!box.IntersectsWith(centre))&&
                row[0].Right<=row[1].Left&&row[1].Right<=row[2].Left&&
                row[0].Left-screen.Left<=8&&screen.Right-row[2].Right<=8,
                "three 150% viewers share the lower corners, clear of the centre, on a negative-origin display");
            var held=plan.At.ToArray();
            Require(!plan.Arrange(screen,full,7,7)&&plan.At.SequenceEqual(held),"stable watch layout reuses its seats");
            var film=new Rectangle(screen.Left+480,screen.Top,960,screen.Height);
            Require(plan.Arrange(screen,film,7,7)&&plan.At.All(p=>!WatchFootprint(p,207).IntersectsWith(
                new Rectangle(film.Left+96,film.Top+756,768,252))),"window changes restore full caption clearance when possible");
            plan.Home[0]=new Point(screen.Left+122,screen.Bottom-6);
            Require(plan.Arrange(screen,full,7,6)&&plan.At[0]==plan.Home[0]&&
                plan.At.Skip(1).All(p=>!WatchFootprint(p,207).IntersectsWith(WatchFootprint(plan.At[0],207))),
                "fixed roommate gets priority over both displaced viewers");
            plan.Home[0]=new Point(screen.Left+130,screen.Top+300);
            Require(!plan.Arrange(screen,full,7,6)&&plan.At[0]==plan.Home[0],
                "an unrelated bystander moving clear of the seats causes no jitter");
            plan.Home[0]=plan.At[1];
            Require(plan.Arrange(screen,full,7,6)&&plan.At[0]==plan.Home[0]&&
                !WatchFootprint(plan.At[1],207).IntersectsWith(WatchFootprint(plan.At[0],207)),
                "a bystander entering a cached seat triggers a new collision-free allocation");
            for(int i=0;i<3;i++)plan.Home[i]=new Point(screen.Left+740+i*217,screen.Bottom-6);
            var small=new Rectangle(screen.Left+400,screen.Top+20,1000,420);
            Require(plan.Arrange(screen,small,7,7)&&plan.At.SequenceEqual(plan.Home),
                "a small window leaves close, subtitle-safe neighbours in their original places");
            for(int i=0;i<3;i++)
                plan.Home[i]=new Point(screen.Right-(int)Math.Round(207*(.62+(2-i)*1.05)),screen.Bottom-6);
            plan.Arrange(screen,screen,7,7);
            var defaults=plan.At.ToArray();
            var narrower=screen;narrower.Width-=1;
            plan.Arrange(screen,narrower,7,7);
            Require(defaults.SequenceEqual(plan.At)&&defaults.All(at=>screen.Bottom-at.Y<=8&&
                !WatchFootprint(at,207).IntersectsWith(centre)),
                "default lower-right cluster stays on the floor during a one-pixel window change");
            var tiny=new Rectangle(-210,-190,210,190);
            plan.Home[0]=new Point(-100,-5);
            Require(plan.Arrange(tiny,tiny,1,1)&&plan.At[0]==plan.Home[0]&&!plan.Arrange(tiny,tiny,1,1),
                "an impossibly small work area keeps the original anchor without retrying every tick");
        }
        void CheckWatchPress(){
            CareFixture();state.Social=false;
            var area=pets[0].WorkArea;
            var small=new Rectangle(area.Left,area.Top,area.Width,area.Height/3);
            var steady=new WatchCue{Kind=WatchKind.Still,Duration=1};
            var all=watchInvited=new[]{true,true,true};
            var cat=pets[2];
            try{
                foreach(var p in pets){
                    p.Pref.Pinned=false;
                    p.Place(area.Left+area.Width/2+(p.Id-1)*1.17f*h,area.Bottom-5,area,h,false);
                }
                BeginWatchLife();
                WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true},all,area,2);
                var initial=pets.Select(p=>p.DisplayFeet).ToArray();
                Require(cat.DisplayFeet!=cat.Feet&&pets.All(Watching),"press fixture has a displaced viewer and two roommates");
                // Use the real movement threshold without taking desktop mouse capture.
                grabbed=cat;press=origin=cat.DisplayFeet;
                Drag(new Point(press.X+Math.Max(1,(int)(4*cat.ScaleFactor)),press.Y));
                var second=new WatchCue{Kind=WatchKind.Cut,Strength=60,Fresh=true};
                WatchLifeTick(second,all,area,2.5);
                Require(!cat.Held&&all[2]&&watchLife.Received(2)==40&&
                    !watchSeats.Arrange(area,area,7,7)&&pets.Select(p=>p.DisplayFeet).SequenceEqual(initial),
                    "subthreshold press preserves the group layout cache and the viewer's mood");
                WatchLifeTick(steady,all,small,2.7);
                Require(pets.Select(p=>p.DisplayFeet).SequenceEqual(initial),
                    "a pending click defers even a window resize without moving neighbouring viewers");
                Release(false);WatchLifeTick(steady,all,small,2.8);
                Require(pets.All(p=>p.DisplayFeet==p.Feet)&&watchLife.Received(2)==40,
                    "cancelled press applies pending geometry without replaying a cue");
                WatchLifeTick(steady,all,area,3);
                grabbed=cat;press=origin=cat.DisplayFeet;
                WatchLifeTick(steady,all,area,3.1);
                Release(true);WatchLifeTick(steady,all,small,3.2);
                Require(cat.Act=="pat"&&all[2]&&!Watching(cat)&&Watching(pets[0])&&Watching(pets[1]),
                    "click becomes a pat on release and keeps the invitation");
                cat.Stop(now);WatchLifeTick(steady,all,area,3.4);
                grabbed=cat;press=origin=cat.DisplayFeet;
                Drag(new Point(press.X-(int)Math.Ceiling(6*cat.ScaleFactor),press.Y));
                WatchLifeTick(steady,all,small,3.5);
                Require(cat.Held&&all[2]&&!Watching(cat)&&pets.Take(2).All(p=>Watching(p)&&p.DisplayFeet==initial[p.Id]),
                    "lifting a viewer suspends her pose without dropping the invitation or reseating neighbours");
                Release(false);WatchLifeTick(steady,all,area,3.6);
                Require(pets.All(Watching)&&all[2]&&cat.DisplayFeet==initial[2],
                    "cancel returns to the original subtitle-safe seat");
                all[0]=all[1]=false;
                WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=44,Fresh=true},all,small,5);
                var before=cat.Feet;
                var single=watchLife;
                var middle=new Point(area.Left+area.Width/2,area.Top+area.Height/2);
                var other=new Rectangle(area.Left-area.Width,area.Top,area.Width,area.Height);
                HoldOver(cat,middle);
                Require(cat.Held&&watchLife.Received(2)==44&&HasInvitedOnScreen(area),
                    "the only viewer retains her invitation and mood while held");
                cat.WorkArea=other;
                WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=88,Fresh=true},all,small,7.5);
                Require(HasInvitedOnScreen(area)&&!HasInvitedOnScreen(other)&&
                    watchLife.Received(2)==44&&WatchExclusion(cat,all,area).Contains("跨屏"),
                    "temporary crossing keeps the original viewer and ignores new cues");
                Release(false);WatchLifeTick(steady,all,small,7.6);
                Require(cat.Feet==before&&Watching(cat)&&watchLife==single&&watchLife.Received(2)==44&&all[2],
                    "cancel across the seam resumes without losing the previous mood");
                HoldOver(cat,middle);cat.WorkArea=other;
                Drag(new Point(middle.X+12,middle.Y));Release(true);
                WatchLifeTick(steady,all,small,7.9);
                Require(all[2]&&Watching(cat)&&cat.Feet!=before&&cat.ProtectedUntil>now&&watchLife==single,
                    "crossing back before drop reseats the last viewer on the next tick");
                HoldOver(cat,new Point(middle.X,area.Bottom-6));Release(true);
                WatchLifeTick(steady,all,small,8.3);
                Require(cat.Act=="sit"&&cat.SettleAfter>now&&all[2]&&Watching(cat)&&watchLife.Received(2)==44,
                    "taskbar drop resumes immediately while retaining the normal rest timer");
                cat.Life.Energy=22;WatchLifeTick(steady,all,small,8.4);
                Require(!Watching(cat)&&all[2],"reseating never overrides fatigue");
                cat.Life.Energy=82;cat.Stop(now);WatchLifeTick(steady,all,small,8.5);
                HoldOver(cat,middle);cat.WorkArea=other;
                Require(!FinishWatchMove(cat)&&!all[2]&&!HasInvitedOnScreen(area),
                    "committing on another monitor withdraws the last invitation");
                Release(false);
                all[2]=true;WatchLifeTick(steady,all,small,8.6);
                HoldOver(cat,GoldStar());Release(true);
                Require(cat.Pref.Inside&&!all[2]&&cat.WatchPose==null,
                    "actual doorway drop withdraws an invitation even on the same screen");
                CallOutside(cat);
            }finally{
                Release(false);watchInvited=null;ClearWatchLife();Fresh();
            }
        }
        void CheckWatchLife(){
            CheckWatchSeats();CheckWatchPress();CheckWatchActing();
            CareFixture();
            var d=pets[0];var f=pets[1];var c=pets[2];
            var area=d.WorkArea;
            foreach(var p in pets)
                p.Place(area.Left+area.Width/2+(p.Id-1)*1.17f*h,area.Bottom-4,area,h,false);
            var bounds=new Rectangle(area.Left+16,area.Top+8,area.Width-32,area.Height/3);
            var all=new[]{true,true,true};
            var screenOnly=new[]{false,false,true};
            var cut=new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true};
            var steady=new WatchCue{Kind=WatchKind.Still,Duration=1};
            var before=File.ReadAllText(Path.Combine(testDir,"home.json"));
            WatchPreview();
            BeginWatchLife();
            WatchLifeTick(null,all,bounds,0);
            WatchLifeTick(cut,all,bounds,2);Draw();
            Require(pets.All(Watching)&&d.Pose=="watch_up"&&d.WatchCloud=="prop_cloud_scared"&&
                watchLife.Hops(0)==0&&watchLife.Hops(1)<0&&watchLife.Hops(2)<0,
                "live watch only the dragon saw the cut; the others watched their roommates");
            WatchLifeTick(cut,all,bounds,2.2);
            Require(watchLife.Received(0)==40&&watchLife.Hops(2)<0,"repainting one cue never reapplies it");
            WatchLifeTick(steady,all,bounds,2.5);
            Require(watchLife.Hops(2)==1&&Math.Abs(watchLife.Received(2)-23*.35)<.001&&watchLife.Hops(1)<0,
                "live first observer responds to visible expression only");
            WatchLifeTick(steady,all,bounds,3);
            Require(watchLife.Hops(1)==2&&Math.Abs(watchLife.Received(1)-23*.12)<.001,
                "live second observer sees 12 percent without creating a loop");
            WatchLifeTick(steady,all,bounds,3.4);Draw();
            Require(d.Pose=="look_right"&&c.Pose=="look_left"&&Invitations().Count==0,
                "live pair faces actual positions and spontaneous games yield");
            WatchLifeTick(steady,all,bounds,4.4);Draw();
            Require(c.Pose=="look_left"&&c.WatchLift>.01&&c.WatchLift<.02,
                "left support at a distance faces left and gives a small nod");
            WatchLifeTick(steady,all,bounds,4.9);
            Require(c.WatchLift==0,"the left support nod settles without a loop");
            LeaveWatchLife(2);all[2]=false;
            WatchLifeTick(steady,all,bounds,5);Draw();
            Require(!Watching(c)&&!StarToss.Holding(c.Pose)&&d.Pose!="look_right"&&!star.Visible,
                "withdrawal immediately cancels the pair and clears visual overlays");
            ClearWatchLife();Draw();
            Require(pets.All(p=>!Watching(p)&&p.WatchCloud==null&&p.DisplayFeet==p.Feet&&Blank(p))&&
                before==File.ReadAllText(Path.Combine(testDir,"home.json")),"ending watch clears transient state without learning or writes");

            all[2]=true;state.Social=false;BeginWatchLife();
            WatchLifeTick(new WatchCue{Kind=WatchKind.Color,Strength=24,Warmth=-.55,Fresh=true},all,bounds,2);
            Require(d.WatchPose=="watch_right"&&f.WatchPose=="lean_in"&&c.WatchPose=="watch_left",
                "cool tint attracts the whale without assigning a story or alarm");
            WatchLifeTick(cut,all,bounds,3);Draw();
            Require(d.Pose=="watch_up"&&f.Pose=="lean_in"&&c.Pose=="startled"&&pets.All(p=>watchLife.Hops(p.Id)==0),
                "all three watching a cut show different direct reactions even with social disabled");
            ClearWatchLife();state.Social=true;BeginWatchLife();
            WatchLifeTick(cut,screenOnly,bounds,2);Draw();
            Require(!Watching(d)&&!Watching(f)&&c.Pose=="startled","sole invited cat reacts with her own temperament");
            WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true},screenOnly,bounds,4);
            Require(watchLife.Received(2)==24&&c.WatchPose=="peek","short repeats adapt without a second jump");
            WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true},screenOnly,bounds,6);
            Require(watchLife.Received(2)==12,"live third shock is reduced to 30 percent");
            WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true},screenOnly,bounds,8);
            Require(watchLife.Received(2)==6,"live fourth shock is reduced to 15 percent");
            double tension=watchLife.TensionOf(2);
            WatchLifeTick(new WatchCue{Kind=WatchKind.Still,Duration=16},screenOnly,bounds,24);
            Require(Watching(c)&&c.WatchPose=="watch_left"&&watchLife.Received(2)==6&&
                watchLife.TensionOf(2)>10&&watchLife.TensionOf(2)<tension,
                "long stillness retains the viewer and lets tension decay without resetting the seat");
            var motion=new WatchCue{Kind=WatchKind.Motion,Strength=36,Direction=-1,Motion=.28,Fresh=true};
            WatchLifeTick(motion,screenOnly,bounds,25);
            Require(Watching(c)&&c.WatchPose=="watch_left","renewed motion retains spatial attention");
            ClearWatchLife();

            BeginWatchLife();
            c.Start("sleep",now,0);d.Life.Food=5;
            WatchLifeTick(cut,all,bounds,2);
            Require(!Watching(d)&&Watching(f)&&!Watching(c),"hunger and sleep outrank invitation");
            c.Stop(now);d.Life.Food=75;
            WatchLifeTick(steady,all,bounds,2.6);
            Require(watchLife.Hops(0)<0&&watchLife.Hops(2)<0,"newly available viewers receive no missed events");
            Job(0,JobState.Running,"watch-work");
            Job(1,JobState.Waiting,"watch-wait");
            WatchLifeTick(cut,all,bounds,4);Draw();
            Require(!Watching(d)&&!Watching(f)&&d.OnDuty==JobState.Running&&f.OnDuty==JobState.Waiting,
                "work and approval stay in control of their real actors");
            ClearWatchLife();CareFixture();
            c.Place(area.Left+area.Width/2,area.Bottom-5,area,h,false);
            var home=c.Feet;
            var saved=new Point(c.Pref.X,c.Pref.Y);
            c.Pref.Pinned=true;
            BeginWatchLife();WatchLifeTick(steady,screenOnly,area,1);
            Require(c.DisplayFeet==home,"watch leaves pinned positions untouched");
            c.Pref.Pinned=false;
            WatchLifeTick(steady,screenOnly,area,1.25);
            Require(c.DisplayFeet!=home&&c.Feet==home&&new Point(c.Pref.X,c.Pref.Y)==saved,
                "subtitle avoidance only offsets the rendered actor");
            Point parked=c.DisplayFeet;
            var still=new WatchCue{Kind=WatchKind.Still,Duration=14};
            WatchLifeTick(still,screenOnly,area,15.25);
            Require(c.DisplayFeet==parked&&Watching(c)&&c.WatchPose==(parked.X<area.Left+area.Width/2?"watch_right":"watch_left")&&c.WatchLift==0,
                "reaching fourteen still seconds does not move a viewer over the captions");
            state.Roam=false;
            WatchLifeTick(still,screenOnly,area,16);
            Require(Watching(c)&&c.DisplayFeet==home,"disabling roaming immediately removes temporary displacement");
            state.Roam=true;
            WatchLifeTick(still,screenOnly,area,17);
            Require(c.DisplayFeet==parked&&c.Feet==home&&new Point(c.Pref.X,c.Pref.Y)==saved,
                "restoring roaming only restores a display offset");
            c.Start("sleep",now,0);
            WatchLifeTick(still,screenOnly,area,18);
            Require(!Watching(c)&&c.DisplayFeet==home,"sleep still interrupts a quiet watch");
            c.Stop(now);
            WatchLifeTick(still,screenOnly,area,19);
            WatchLifeTick(new WatchCue{Kind=WatchKind.Invalid},screenOnly,area,20);
            Require(!Watching(c)&&c.DisplayFeet==home,"invalid signal removes offsets and emotions");
            Fresh();
        }
    }
}
