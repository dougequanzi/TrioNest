using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CareFixture(){
            Fresh();simulatedDay=DateTime.Today.AddHours(12);seenCare.Clear();nextSocial=now+1200;scanCare=nextCare=nextSpeech=0;
            Array.Clear(nextWorkVoice,0,nextWorkVoice.Length);
            foreach(var p in pets){
                mockJobs[p.Id]=WorkSignal.Unknown("暂无工作记录");
                p.Next=p.NextNight=p.NextPersonal=now+2000;
                p.Life.Food=70;p.Life.Company=52;p.Life.Fun=45;
            }
            ReadSamples();
        }
        void Job(int id,JobState status,string key){
            mockJobs[id]=ExampleJob(id,status,key);
            ReadSamples();
        }
        void SeekDelivery(){
            CareFixture();pets[0].Life.Food=47;
            Job(0,JobState.Running,"lunch");now+=47;SocialStep();
            if(scene!="delivery")throw new InvalidOperationException("delivery fixture");
        }
        void CheckCare(){
            var d=pets[0];var f=pets[1];var c=pets[2];
            CareFixture();d.Life.Food=44;
            Job(0,JobState.Running,"first");now+=36;
            Job(0,JobState.Running,"first");SocialStep();
            Require(!Playing&&shifts[0].Since==now-36,"progress refresh preserves measured work time");
            Require(!Invitations().Any(o=>o.From==d||o.To==d),"ordinary automatic play leaves workers alone");
            now+=10;Decide(0,LocalDay);
            Require(scene=="delivery"&&automaticScene&&players[0]==f&&players[1]==d&&d.OnDuty==JobState.Running,"whale chooses hungry working dragon");
            now+=1.75;TickScene();Draw();
            Require(star.Visible&&!balloon.Visible&&d.Pose.StartsWith("work_"),"quiet meal carried while working");
            now+=2.5;TickScene();Draw();
            Require(d.Pose.StartsWith("eat_")&&!star.Visible&&d.Life.Food==44,"bowl handed over with no early reward");
            FinishScene();Draw();
            Require(d.Life.Food==78&&f.Life.Food==70&&f.Life.Company==66&&d.Life.Company==66&&c.Life.Company==52,"asymmetric meal rewards only the two actors");
            Require(d.Pref.Recent.Contains("肥鱼送来")&&f.Pref.Recent.Contains("肥龙送了")&&store.Load().Pets[0].Recent==d.Pref.Recent&&pets.All(Blank),"two local journal views survive reload without automatic training");
            d.Life.Food=39;now+=50;SocialStep();
            Require(!Playing,"work social cooldown");
            now+=152;simulatedDay=LocalDay.AddMinutes(4);
            Job(0,JobState.Running,"first");SocialStep();
            Require(scene=="peek"&&players[0]==c&&players[1]==d,"cat watches sustained work rather than repeating a meal");
            for(int i=0;i<22&&visitor!=null;i++){now+=.25;TickScene();}
            now+=2.5;TickScene();Draw();
            Require(star.Visible&&c.Pose=="sit"&&d.OnDuty==JobState.Running,"curiosity prop and work remain distinct");
            FinishScene();
            Require(d.Life.Food==39&&d.Life.Company==82&&d.Pref.Recent.Contains("猫猫来陪我"),"companionship does not feed the worker");
            now+=206;nextSocial=now+600;SocialStep();Require(!Playing,"same turn cannot repeat an exhausted pair of visits");
            simulatedDay=LocalDay.AddMinutes(5);
            Job(0,JobState.Done,"first-end");now+=8;SocialStep();
            Require(!Playing,"separate finish celebration precedes play");
            now+=14;SocialStep();
            Require(scene=="after"&&players[0]==c&&players[1]==d,"fresh completion starts a playful star rally");
            now+=1.58;TickScene();Draw();Require(star.Visible,"after-work star visible in flight");
            FinishScene();Draw();
            Require(d.Life.Fun==90&&c.Life.Fun==90&&pets.All(Blank)&&d.Pref.Entries().Length==3&&
                !File.ReadAllText(Path.Combine(testDir,"home.json")).Contains("first-end"),"play restores fun; journal contains no raw task or habit evidence");
            current=0;Notebook();journal.SelectPet(0);CaptureJournal("care-journal.png");journal.Close();
            now+=190;nextSocial=now+600;Job(0,JobState.Done,"first-end");SocialStep();
            Require(!Playing,"no repeated completion from a changed timestamp");
            CareFixture();Job(0,JobState.Running,"before");now+=20;
            Job(0,JobState.Done,"finished");now+=4;Job(1,JobState.Running,"starting");
            now+=5;state.Mode=Mode.Playful;SocialStep();
            Require(scene=="relay"&&players[0]==d&&players[1]==f&&speaker==0&&balloon.Visible,"handover between two real transitions takes priority");
            now+=2.6;TickScene();Draw();Require(star.Visible&&f.OnDuty==JobState.Running,"only the duty star is passed");
            now+=1.2;TickScene();Draw();
            Require(scene=="relay"&&speaker==1&&balloon.Visible,"response follows first bubble expiry without cancelling duet");
            FinishScene();Require(!star.Visible&&!balloon.Visible&&f.Pref.Recent.Contains("接过值班星")&&d.Pref.Recent.Contains("交给了肥鱼"),"handover records both perspectives");
            now+=60;SocialStep();Require(!Playing,"handover consumes the completion once");
            CareFixture();Job(0,JobState.Running,"oldrun");now+=72;Job(1,JobState.Done,"late");now+=9;SocialStep();
            Require(!Playing,"long overlapping tasks never count as a handover");
            CareFixture();PauseWork();mockJobs[0]=ExampleJob(0,JobState.Done,"archive");ReadSamples();now+=28;SocialStep();
            Require(!Playing,"historical completion is baseline only");
            foreach(var terminal in new[]{JobState.Cancelled,JobState.Failed,JobState.Unknown}){
                CareFixture();Job(0,JobState.Running,"active");now+=16;Job(0,terminal,"other");now+=28;SocialStep();
                Require(!Playing,"no post-work celebration for "+terminal);
            }
            SeekDelivery();now+=8.7;Job(2,JobState.Waiting,"approval");now+=.3;TickScene();
            Require(!Playing&&!star.Visible&&!balloon.Visible&&d.Life.Food==47&&pets.All(p=>p.Pref.Recent=="")&&c.OnDuty==JobState.Waiting,"another pending approval preempts even at settlement");
            SeekDelivery();Job(0,JobState.Running,"new-key");
            Require(!Playing&&d.Life.Food==47,"a new task invalidates the old lunch");
            SeekDelivery();Job(1,JobState.Running,"helper-busy");Require(!Playing,"helper gets back to work");
            SeekDelivery();SetAway(true);SetAway(false);Require(!Playing&&!star.Visible&&d.Life.Food==47,"fullscreen during a visit never gives a reward");
            SeekDelivery();SetSocial(false);Require(!Playing&&pets.All(Blank),"social preference stops work duets");SetSocial(true);
            SeekDelivery();SetCare(false);Require(!Playing&&!store.Load().WorkCare&&jobs.Enabled&&d.Life.Food==47,"independent care preference without losing job state");SetCare(true);
            SeekDelivery();ToggleActivity(false);Require(!Playing&&!balloon.Visible&&d.Life.Food==47,"source off cancels work interactions");ToggleActivity(true);
            SeekDelivery();grabbed=f;origin=press=f.Feet;Drag(new Point(press.X-10,press.Y-20));Release(false);
            Require(!Playing&&!star.Visible&&pets.All(p=>p.Pref.Recent==""),"drag cancels and frees both actors without entries");
            CareFixture();f.Start("sleep",now,0);c.Life.Energy=14;d.Life.Food=55;Job(0,JobState.Running,"sleep");
            now+=50;SocialStep();Require(f.Asleep&&!Playing,"sleepers and tired helpers left alone");
            CareFixture();f.Pref.Pinned=true;d.Life.Food=41;
            f.Place(d.X+1.8f*d.BodyHeight,d.Y,d.Area,d.BodyHeight,false);
            var pin=f.Feet;Job(0,JobState.Running,"pin");now+=48;SocialStep();
            Require(scene=="delivery"&&visitor==null&&f.Feet==pin,"fixed helper stays put and sends bowl");
            CancelScene();
            CheckStudio();
        }
        void CheckStudio(){
            CareFixture();SetCare(false);
            OpenBook();
            book.Controls.OfType<Button>().First(b=>b.Text=="室友关照 · 关").PerformClick();
            Require(state.WorkCare&&store.Load().WorkCare,"ledger reenables care independently");
            book.Controls.OfType<Button>().First(b=>b.Text=="室友关照 · 开").PerformClick();
            Require(!state.WorkCare&&jobs.Enabled&&quotas.Enabled,"ledger disables only work care");
            var before=File.ReadAllText(Path.Combine(testDir,"home.json"));
            book.Controls.OfType<Button>().First(x=>x.Text=="互动彩排").PerformClick();
            Require(InStudio&&book.Visible&&studio.Controls.OfType<Button>().Count()==7,"rehearsal available even with autonomous care disabled");
            var names=new[]{"送饭","围观加班","交接班","收工后一起玩"};
            double[] timing={1.75,2.5,2.6,1.575};
            using(var image=Art.New(1276,816))
            using(var g=Art.PenBoard(image)){
                g.Clear(LedgerPaint.Paper);LedgerPaint.Prepare(g,1);
                for(int i=0;i<4;i++){
                    studio.Controls.OfType<Button>().First(b=>b.Text==names[i]).PerformClick();
                    studio.Seek(i,timing[i]);studio.Refresh();
                    Require(studio.Controls.OfType<Button>().Any(b=>b.Text=="继续")&&scene==null,"independent scene scrubbing "+i);
                    var save=g.Save();g.TranslateTransform(i%2*628+2,i/2*398-48);
                    LedgerPaint.Mid(g,names[i],21,LedgerPaint.Ink,25,59,598,48,true);
                    studio.Stage(g,timing[i]);g.Restore(save);
                }
                image.Save("companions.png",ImageFormat.Png);
            }
            studio.Seek(3,2.3);
            var swap=studio.Controls.OfType<Button>().First(b=>b.Text=="换位");
            using(var image=Art.New(1288,448))
            using(var g=Art.PenBoard(image)){
                g.Clear(LedgerPaint.Paper);
                studio.Stage(g,2.3);
                swap.PerformClick();g.TranslateTransform(644,0);studio.Stage(g,2.3);
                swap.PerformClick();image.Save("star-swap.png",ImageFormat.Png);
            }
            studio.Controls.OfType<Button>().First(b=>b.Text=="重播").PerformClick();
            Require(studio.Controls.OfType<Button>().Any(b=>b.Text=="暂停"),"replay starts a fresh timeline");
            studio.Seek(0,1.75);studio.Refresh();
            using(var img=Art.New(studio.Width,studio.Height)){
                studio.DrawToBitmap(img,new Rectangle(Point.Empty,studio.Size));img.Save("care-studio.png",ImageFormat.Png);
            }
            var origin=studio.Location;
            foreach(float z in new[]{1f,1.25f,1.5f,2f,DisplayDpi.ForWindow(studio.Handle)}){
                studio.Reflow(Screen.FromHandle(studio.Handle).WorkingArea,z,origin);
                Require(studio.Controls.Cast<Control>().Where(b=>b.Visible).All(b=>studio.ClientRectangle.Contains(b.Bounds)),"rehearsal controls fit "+z+"x");
            }
            SetAway(true);Require(!InStudio&&!book.Visible,"fullscreen hides rehearsal and ledger");SetAway(false);
            Require(InStudio&&book.Visible,"rehearsal and book restored after fullscreen");
            studio.Close();book.Close();
            Require(!Playing&&pets.All(Blank)&&pets.All(p=>p.Pref.Recent=="")&&before==File.ReadAllText(Path.Combine(testDir,"home.json")),"rehearsals never change the profile");
            SetCare(true);
        }
    }
}
