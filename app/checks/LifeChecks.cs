using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void Fresh(){
            CancelScene();
            state.Mode=Mode.Quiet; state.Roam=state.Social=true;state.SizeIndex=1;
            now+=12;
            Summon();
            foreach(var p in pets){
                p.Stop(now);p.Pref.Recent="";
                p.Pref.Life=new Life();p.Pref.Habits=new Habits();p.Pref.Habits.Normalize(p.Id);
                p.Pref.Pinned=p.Pref.Paused=false;p.NextPersonal=now+15;p.NextNight=now+10+p.Id*12;
                p.Jump=-10;p.Love=-10;p.WantsPlay=0;
            }
            lastPair=-1;lastKind=null;cooling.Clear();nextSocial=now+32;
            simulatedDay=new DateTime(2027,3,1,12,0,0);
        }
        void FinishScene(){
            for(int i=0;i<100&&Playing;i++){now+=.25;TickScene();}
            if(Playing)throw new InvalidOperationException("Play not released: "+scene);
        }
        static bool Blank(Pet p){
            var h=p.Pref.Habits;
            return h.Friends.Days.Count+h.Rest.Days.Count+h.Stars.Days.Count==0&&!p.Life.Observations.Contains("1")&&!p.Life.Waiting;
        }
        void Settle(Pet p,bool click){
            // Repeat a vertical drag from the body. A horizontal offset per day
            // can cross a third of the display, and the cursor must stay on it.
            grabbed=p;origin=p.Feet;
            press=new Point(origin.X,origin.Y-p.BodyHeight/2);
            Drag(new Point(press.X,press.Y+(int)Math.Ceiling(8*p.ScaleFactor)));
            Release(click);
        }
        void CheckHouse(){
            var d=pets[0];var f=pets[1];var c=pets[2];
            var path=Path.Combine(testDir,"home.json");
            File.WriteAllText(path,@"{""Roam"":false,""Pets"":[{""Life"":{""Stage"":1,""Observations"":""111""},""Pinned"":true},{},{}]}");
            var legacy=store.Load();
            Require(legacy.WorkCare&&legacy.LinkActivity&&legacy.LinkQuota&&legacy.HoverQuota&&legacy.Social&&!legacy.Roam&&legacy.Pets[0].Pinned&&legacy.Pets[0].Life.Waiting&&legacy.Pets.All(m=>m.Habits!=null),"pre-2.1 save retains settings and sleep habit");
            Fresh();
            d.Life.Food=3;d.Next=d.NextPersonal=now;
            f.Life.Energy=3;f.Next=f.NextPersonal=now;
            Require(Invitations().All(x=>x.From==c&&x.To==null),"hungry and tired roommates decline");
            Decide(.1,LocalDay);
            Require(d.Act=="eat"&&f.SleepCue,"critical needs precede hobbies");
            Fresh();Solo(0,"sit");
            Require(!Available(d)&&!Invitations().Any(x=>x.From==d||x.To==d),"manual rest has priority");
            d.Start("sleep",now,0);
            var home=d.Area;
            d.Place(home.Left+h*.65f,home.Top+h*1.15f,home,h,false);
            Require(Invitations().Any(x=>x.Kind=="pass"&&x.From==c&&x.To==f),"distant sleeper does not block nearby pair");
            f.Start("work",now,12);
            Require(Invitations().Any(x=>x.Kind=="pass"&&x.From==c&&x.To==null),"busy roommate leaves a solo option");
            Fresh();SetSocial(false);nextSocial=now;
            SocialStep();Require(!Playing&&!store.Load().Social,"roommate switch stored and respected");
            SetSocial(true);now+=14;SocialStep();
            Require(Playing&&automaticScene&&!balloon.Visible&&players.Count==2,"autonomous pair in quiet mode");
            SetSocial(false);Require(scene==null&&!star.Visible&&pets.All(Blank),"switch cancels invitation, no preferences");
            SetSocial(true);ChangeMode(Mode.Focus);nextSocial=now;SocialStep();Invite(0,1,"pass");
            Require(!Playing&&pets.All(p=>p.Pose=="focus_quiet"),"no social actions while focused");
            Fresh();Invite(1,0,"share");now+=1.25;TickScene();Draw();
            Require(star.Visible&&star.Ghost&&scene=="share","separate rice bowl on screen");
            grabbed=f;origin=press=f.Feet;Drag(new Point(press.X-21,press.Y-44));
            Require(scene==null&&!star.Visible&&d.Free&&f.Held&&pets.All(Blank),"dragging ends sharing without reward");
            Release(true);
            Invite(2,0,"tease");now+=2;TickScene();Draw();
            Require(c.Pose==StarToss.Pose(HandRight(c))&&d.Pose=="confused"&&star.Visible,"cat teases dragon");
            SetVisible(0,false);Require(!star.Visible&&scene==null&&pets.All(Blank),"hide cancels tease");
            Fresh();Invite(0,1,"read");f.Stop(now);TickScene();
            Require(scene==null&&d.Free&&pets.All(Blank),"participant lost, no stale scene");
            Invite(2,1,"pass");Interrupted();Require(!star.Visible&&!Playing&&pets.All(Blank),"long system stall cancels pending play");
            Invite(2,1,"read");Pause(2,true);Pause(2,false);FinishScene();
            Require(c.Pref.Habits.Friends.Days.Count==0,"pausing mid-invitation invalidates pending choice");
            Invite(2,1,"pass");Forget(2,3);FinishScene();
            Require(c.Pref.Habits.Friends.Days.Count==0&&c.Pref.Habits.Stars.Days.Count==1,"mid-game forget only invalidates that habit");
            Fresh();d.Start("sleep",now,0);f.Start("work",now,15);
            nextSocial=now;SocialStep();
            Require(scene=="light"&&players[0]==c&&players[1]==d,"cat autonomously chooses night light over solo play");
            now+=2.8;TickScene();Draw();
            Require(star.Visible&&d.Asleep&&d.Pose=="sleep","light beside sleeper");
            FinishScene();Require(d.Asleep&&d.Pref.Recent==""&&c.Pref.Recent.Contains("晚安星")&&!star.Visible&&pets.All(Blank),"sleep undisturbed and no self-training");
            Fresh();d.Place(home.Left+h*.65f,d.Y,home,h,true);
            f.Place(d.X+2*h,d.Y,home,h,true);d.Pref.Pinned=true;
            float start=d.X;
            Invite(0,1,"read");FinishScene();
            Require(d.X==start,"pin wins over visiting");
            d.Pref.Pinned=false;Invite(0,1,"read");Require(visitor==d,"walk to a neighbour");
            FinishScene();Require(d.X>start&&d.Pref.X==(int)Math.Round(start)&&f.X-d.X>=h*.85,"short visit preserves home and clearance");
            Fresh();Settle(d,false);now+=9;Animate(d,0,LocalDay);
            Require(Blank(d),"lost mouse capture is not a resting choice");
            Settle(d,true);now+=7;Animate(d,0,LocalDay);
            Require(Blank(d)&&!Available(d),"unconfirmed placement protected");
            Forget(0,1);now+=2;Animate(d,0,LocalDay);
            Require(Blank(d),"forget clears an unsettled drop");
            Settle(d,true);now+=8.1;Animate(d,0,LocalDay);
            Require(d.Pref.Habits.Rest.Days.Count==1,"settled edge counts once");
            Settle(d,true);Pat(d);Require(d.Pref.Habits.Rest.Days.Count==1,"another drop same day ignored");
            Fresh();CheckLearning();CheckAutomatic();CheckSwitches();SocialPreview();
        }
        void CheckLearning(){
            var d=pets[0];var f=pets[1];var c=pets[2];
            var evening=DateTime.Today.AddDays(-4).AddHours(19);
            var initial=Invitations().First(x=>x.Kind=="pass"&&x.From==c&&x.To==f).Weight;
            for(int day=0;day<5;day++){
                simulatedDay=evening.AddDays(day);
                Settle(d,true);Pat(d);
                Invite(2,1,"pass");FinishScene();
                foreach(var p in pets){
                    p.Stop(now);
                    if(!StartNight(p,LocalDay.AddHours(4)))throw new InvalidOperationException("Expected eligible night");
                }
                now+=1.6;Draw();
                if(day==4)Require(d.Pose=="sit"&&f.Pose=="drowsy"&&c.Pose=="sit"&&pets.All(p=>p.WaitingCue),"distinct sleep signals for same habit");
                foreach(var p in pets){Pat(p);p.Stop(now);}
            }
            var memory=store.Load().Pets;
            Require(memory.All(m=>m.Life.Stage==2)&&memory[2].Habits.StarBias==1&&memory[2].Habits.FriendBias(1)==1&&memory[1].Habits.FriendBias(2)==0,"five dates, asymmetric named invitations, reload");
            Require(memory[0].Habits.RestBias==1&&memory[0].Habits.RestZone(Display(d))==Zone(d)&&
                memory[0].Habits.StarBias==0,"five consistent rest choices specific to actor and display");
            cooling.Clear();lastKind=null;lastPair=-1;
            Require(Invitations().First(x=>x.Kind=="pass"&&x.From==c&&x.To==f).Weight>initial*3,"learned play and companion affect later scores");
            ShowLearned();
            d.Place(d.X-h*.55f,d.Y,d.Area,h,false);
            state.Roam=false;Require(!ReturnToRest(d,"sit"),"roaming switch overrides learned area");
            state.Roam=true;
            Require(ReturnToRest(d,"sit")&&d.Target>d.X&&d.AfterWalk=="sit","return toward preferred edge");
            d.Stop(now);
            GhostMode(true);Require(!StartNight(d,evening.AddDays(5).AddHours(4)),"no observation in mouse passthrough");
            GhostMode(false);StartNight(d,evening.AddDays(5).AddHours(4));GhostMode(true);
            Require(!d.Bedtime&&d.Life.Misses==0,"passthrough mid-night is not a miss");
            GhostMode(false);StartNight(d,evening.AddDays(6).AddHours(4));Interrupted();
            Require(!d.Bedtime&&d.Life.Misses==0,"suspension is not a miss");
            Forget(2,3);File.WriteAllText(Path.Combine(testDir,"home.json"),"{corrupt");
            memory=store.Load().Pets;
            Require(memory[2].Habits.Friends.Days.Count==0&&memory[2].Habits.StarBias==1&&memory[1].Life.Waiting,"backup recovery cannot resurrect forgotten buddy");
            Forget(0);Require(!store.Load().Pets[0].Life.Waiting&&store.Load().Pets[0].Habits.RestBias==1&&f.Life.Waiting,"forget sleep leaves all other preferences");
            Fresh();
        }

        void CheckAutomatic(){
            var kinds=new HashSet<string>();
            int started=0;
            double lastStart=-500;
            bool respectsCooldown=true;
            for(int day=0;day<8;day++){
                simulatedDay=simulatedDay.Date.AddDays(1).AddHours(12);
                for(int i=0;i<490;i++){
                    if(i==354)simulatedDay=simulatedDay.Date.AddHours(22);
                    bool before=Playing;
                    now++;simulatedDay=simulatedDay.AddSeconds(1);Decide(1,LocalDay);
                    if(!before&&Playing){
                        if(!automaticScene||now-lastStart<100)respectsCooldown=false;
                        started++;lastStart=now;kinds.Add(scene);
                    }
                    foreach(var p in pets)RequireInBounds(p);
                    if(balloon.Visible)throw new InvalidOperationException("Unexpected quiet-mode speech");
                }
            }
            Require(started>=8&&kinds.Count>=3&&respectsCooldown,"8 simulated days, "+started+" quiet activities with cooldown: "+String.Join(", ",kinds));
            Require(pets.All(Blank)&&store.Load().Pets.All(m=>m.Habits.Friends.Days.Count==0&&m.Habits.Stars.Days.Count==0&&!m.Life.Waiting),"autonomous activity never trains human preferences");
            Require(pets.All(p=>p.Life.Observations=="0000000"&&p.Pref.Recent.Length>0),"all three get nights and recent events");
        }
        void ShowLearned(){
            current=2;Notebook();journal.SelectHabit(3);journal.Refresh();
            using(var image=Art.New(journal.Width,journal.Height)){
                journal.DrawToBitmap(image,new Rectangle(Point.Empty,journal.Size));
                image.Save("habits.png",ImageFormat.Png);
            }
            Require(journal.Controls.OfType<Button>().Any(b=>b.Text=="常找的玩伴"&&b.AccessibleDescription.Contains("肥鱼")),"journal shows learned buddy and evidence");
            journal.Close();
        }
        void CheckSwitches(){
            Fresh();
            var d=pets[0];var f=pets[1];var c=pets[2];
            state.Mode=Mode.Playful;nextAutoChat=now;Decide(.01,LocalDay);
            Require(scene=="chat"&&automaticScene&&nextAutoChat>=now+1200,"playful theatre uses shared twenty minute cooldown");
            SetSocial(false);
            Require(scene==null&&!balloon.Visible,"automatic theatre stops with roommate switch");
            SetSocial(true);ChangeMode(Mode.Quiet);
            SetVisible(1,false);SetVisible(0,false);c.Stop(now);
            nextSocial=now;SocialStep();
            Require(players!=null&&players.Count==1&&players[0]==c&&star.Visible,"cat alone plays without waking hidden pets");
            FinishScene();Require(Blank(c)&&!d.Visible&&!f.Visible,"solo outcome respects visibility");
            Fresh();
            current=2;BuildMenu();
            var invite=menu.Items.OfType<ToolStripMenuItem>().First(x=>x.Text=="邀请室友");
            invite.DropDownItems.OfType<ToolStripMenuItem>().First(x=>x.Text=="分一碗饭给肥鱼").PerformClick();
            Require(scene=="share"&&players[0]==c&&players[1]==f,"context menu sends the selected invitation");
            FinishScene();
            Require(c.Pref.Recent.Contains("分了半碗饭")&&f.Pref.Recent.Contains("猫猫")&&c.Pref.Habits.Friends.Days.Count==1&&d.Pref.Recent=="","completed meal records both perspectives and only intended evidence");
        }
        void SocialPreview(){
            Fresh();
            string[] keys={"share","tease","read","light"};
            string[] titles={"给你留了半碗饭","猜猜星星在哪儿","翻到同一页","悄悄放一颗晚安星"};
            int[] one={1,2,0,2},two={0,0,1,1};
            double[] time={1.51,2.05,3,3};
            int w=(int)(2.52*h),height=(int)(1.66*h),gap=(int)(.11*h);
            int width=w*2+3*gap;
            using(var page=Art.New(width,height*2+gap*3))
            using(var g=Art.PenBoard(page)){
                g.Clear(Color.FromArgb(242,241,250));
                for(int i=0;i<4;i++){
                    var a=pets[one[i]];var b=pets[two[i]];
                    int left=gap+(w+gap)*(i%2),top=gap+(height+gap)*(i/2);
                    var origin=new Point(a.Area.Right-w,a.Area.Bottom-height);
                    a.Place(origin.X+.73f*h,a.Area.Bottom-.12f*h,a.Area,h,true);
                    b.Place(origin.X+1.79f*h,a.Area.Bottom-.12f*h,a.Area,h,true);
                    foreach(var q in pets){q.Stop(now);q.Jump=-10;if(q!=a&&q!=b){q.Pref.Hidden=true;q.Hide();}else q.Pref.Hidden=false;}
                    if(keys[i]=="light")b.Start("sleep",now,0);
                    BeginPlay(keys[i],new List<Pet>{a,b},true,false);
                    now+=time[i];TickScene();Draw();
                    using(var shape=Art.Round(new RectangleF(left,top,w,height),gap*1.5f))
                    using(var brush=new SolidBrush(new[]{Color.FromArgb(255,249,239),Color.FromArgb(253,240,248),Color.FromArgb(235,245,254),Color.FromArgb(50,54,91)}[i])){
                        g.FillPath(brush,shape);
                        var pos=new Point(origin.X-left,origin.Y-top);
                        Art.Word(g,titles[i],h*.124f,i==3?Color.White:Color.FromArgb(54,52,86),new RectangleF(left,top+h*.07f,w,h*.24f),true);
                        a.DrawPreview(g,pos);b.DrawPreview(g,pos);
                        if(star.Visible)star.DrawPreview(g,pos);
                    }
                    CancelScene();
                }
                page.Save("neighbors.png",ImageFormat.Png);
            }
        }
    }
}
