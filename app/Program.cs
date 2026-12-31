using System;
using System.IO;
using System.Threading;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Collections.Generic;
using Timer=System.Windows.Forms.Timer;

[assembly:AssemblyTitle("三小只同居屋  室友相伴")]
[assembly:AssemblyProduct("三小只同居屋")]
[assembly:AssemblyVersion("3.2.4.0")]
namespace Nest {
    internal static class Program {
        [STAThread] static int Main(string[] args){
            if(args.Length==2&&args[0]=="--test-pipes")return DshActivity.PipeFixture(args[1]);
            if(args.Contains("--activity-check"))return Room.VerifyActivity();
            if(args.Contains("--quota-check"))return Room.VerifyQuotaSources();
            bool test=args.Contains("--test");
            try{
                if(!test)Diagnostics.WatchUnhandled();
                DisplayDpi.Initialize();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if(args.Length==2&&args[0]=="--watch-fixture")return Room.WatchFixture(args[1]);
                bool owner;
                bool open=args.Contains("--open-home");
                using(var homeRequest=new EventWaitHandle(false,EventResetMode.AutoReset,
                    test?null:@"Local\TrioNestOfflineV2_OpenHome"))
                using(var bell=new EventWaitHandle(false,EventResetMode.AutoReset,
                    test?null:@"Local\TrioNestOfflineV2_Summon",out owner)){
                    if(!owner&&!test){
                        // A shortcut only opens the board. Never signal an older
                        // instance's summon event or touch its user preferences.
                        if(open)homeRequest.Set();
                        return 0;
                    }
                    string dir=test?Path.Combine(Path.GetTempPath(),"Trio-test-"+Guid.NewGuid().ToString("N")):
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TrioNest","Offline");
                    using(var room=new Room(bell,homeRequest,dir,test)){
                        if(open&&!test)homeRequest.Set();
                        Application.Run(room);
                    }
                }
                return 0;
            }catch(Exception ex){
                if(test)File.WriteAllText("test-result.txt","FAIL\n"+ex);
                else Diagnostics.ReportCrash(ex);
                return 1;
            }
        }
    }

    internal sealed partial class Room : ApplicationContext {
        readonly Art art;
        readonly Star star=new Star();
        readonly Balloon balloon;
        readonly Pet[] pets;
        readonly Profile state;
        readonly Store store;
        readonly EventWaitHandle summon,openHome;
        readonly Icon icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        readonly NotifyIcon tray=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Random rng;
        readonly Timer timer=new Timer();
        readonly bool testing;
        static readonly int[] sizes={98,138,184};
        double now,last,saveAt=45,nextScreenCheck,nextAutoChat=1200;
        bool ended,alerted;
        Journal journal;
        Pet grabbed;
        Point press,origin;
        Rectangle dragStartArea;
        bool Focused {get{return state.Mode==Mode.Focus;}}
        bool Present(Pet who){return !state.Hidden&&!who.Pref.Hidden;}
        bool Shown(Pet who){return Present(who)&&!who.Pref.Inside;}
        bool CanMove(Pet who){return !who.Pref.Pinned&&state.Roam;}
        internal Room(EventWaitHandle signal,EventWaitHandle openSignal,string home,bool test){
            openHome=openSignal;
            testing=test;summon=signal;testDir=home;
            rng=test?new Random(4546):new Random();
            var pack=new CustomContent(home);
            art=new Art(pack);
            scripts=Stories("banter",pack);cheers=Stories("cheers",pack);
            balloon=new Balloon(art);
            store=new Store(home);state=store.Load();
            quotas=new QuotaHub(state.LinkQuota,test?(Func<int,QuotaSnapshot>)QuotaExample:QuotaHub.Read);
            jobs=new ActivityHub(state.LinkActivity,test?(Func<int,Func<WorkSignal>>)SampleActivity:ActivityHub.Provider);
            pets=state.Pets.Select((m,i)=>new Pet(i,m)).ToArray();
            foreach(var who in pets){
                who.Ghost=state.Ghost;
                who.MouseDown+=OnDown;who.MouseUp+=OnUp;
                who.MouseMove+=delegate(object o,MouseEventArgs e){if(grabbed==o)Drag(Cursor.Position);};
                who.MouseCaptureChanged+=delegate{if(grabbed==who&&!who.Capture)Release(false);};
            }
            InitHouse();ResizePets(false);
            if(!Focused)foreach(var who in pets.Where(Shown))who.Start("greet",0,1.1+.14*who.Id);
            menu.ShowImageMargin=false;menu.ShowCheckMargin=true;
            menu.Font=new Font("Microsoft YaHei UI",9.5f);
            menu.Opening+=delegate(object o,System.ComponentModel.CancelEventArgs e){BuildMenu();e.Cancel=false;};
            BuildMenu();tray.Icon=icon;tray.Text=normalTray;
            tray.ContextMenuStrip=menu;
            tray.MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)Summon();};
            tray.Visible=!test;
            timer.Tick+=Tick;timer.Interval=30;timer.Start();
            if(!testing&&state.AvoidFullscreen)PollForeground(FullScreen.Active(),0);
            Draw();
        }
        bool purgePending;
        void Save(bool purge=false){
            purgePending|=purge;
            bool saved=store.Save(state,purgePending);
            if(saved)purgePending=false;
            if(!saved&&!alerted&&!testing){
                alerted=true;tray.ShowBalloonTip(5000,"同居屋暂时无法保存","本次设置可能无法保留。"+store.Error,ToolTipIcon.Warning);
            }
            saveAt=now+45;
        }
        void Summon(){
            EndHover();CancelGrabs();CancelScene();
            if(!pets.Any(p=>p.Pref.Inside))PauseWork();
            else{SilenceWork();ResetCare();}
            state.Hidden=state.Ghost=false;
            if(pets.All(p=>p.Pref.Inside))state.HouseHidden=false;
            foreach(var p in pets){
                p.Ghost=false;
                if(p.Pref.Inside)continue;
                p.Pref.Hidden=false;
                HoldTravel(p);p.Stop(now);
                if(!Focused)p.Start("greet",now,1.4);
            }
            ResizePets(true);Draw();Save();
        }
        void OnDown(object sender,MouseEventArgs e){
            var p=(Pet)sender;EndHover();SilenceWork();
            if(e.Button==MouseButtons.Right){current=p.Id;menu.Show(Cursor.Position);return;}
            if(e.Button!=MouseButtons.Left||grabbed!=null||BusyDoor||!Shown(p)||state.Ghost||away)return;
            TakeTraveler(p);RememberDisplays();foregroundAtPress=GetForegroundWindow();
            press=Cursor.Position;origin=p.DisplayFeet;grabbed=p;p.Capture=true;
        }
        void Drag(Point point){
            var p=grabbed;if(p==null)return;
            int dx=point.X-press.X,dy=point.Y-press.Y;
            if(!p.Held) {
                if(Math.Abs(dx)+Math.Abs(dy)<5*p.ScaleFactor)return;
                gripHeight=p.BodyHeight;
                beforeDrag=p.Feet;dragStartArea=p.WorkArea;
                // Keep the invitation and mood until the user commits a destination.
                CancelScene();p.Stop(now);p.ClearWatching();p.Held=true;
            }
            // Keep capture, but let WindowFromPoint see the actual window under
            // the dragged sprite. A covered doorway cannot accept a drop.
            p.Ghost=true;
            if(grabbed!=p)return;
            FollowPointer(p,point);
            dropPointer=point;
            HighlightDoor(point);
        }
        void OnUp(object sender,MouseEventArgs e){
            if(e.Button==MouseButtons.Left&&grabbed==sender){Drag(Cursor.Position);Release(PointerSafe());}
        }
        void Release(bool click){
            var p=grabbed;if(p==null)return;
            bool throughDoor=p.Held&&click&&AcceptsDrop(dropPointer);
            grabbed=null;p.Capture=false;p.Ghost=state.Ghost;
            if(p.Held){
                p.Held=false;house.Target=false;
                // A drop belongs to the door or the desktop, never both. Do not
                // commit the transient drag position on lost capture or cancellation.
                if(!click||away||state.Hidden||state.Ghost||!Shown(p)||!DragScreenValid(p)){
                    RestoreBeforeDrag(p);Draw();return;
                }
                if(throughDoor){
                    RestoreBeforeDrag(p);ComeHome(p);return;
                }
                bool reseated=FinishWatchMove(p);
                DrawHouse();
                var a=p.WorkArea;
                bool edge=a.Bottom-p.Y<20*p.ScaleFactor;
                p.Place(p.X,edge?a.Bottom-4*p.ScaleFactor:p.Y,a,p.BodyHeight,true);
                p.Jump=now;p.Next=now+20;
                p.Start(edge?"sit":"idle",now,edge?18:0);
                p.ProtectedUntil=now+(edge?18:12);
                p.WatchMoved=reseated;HoldTravel(p);
                if(click&&edge&&CanLearn(p)&&!state.Ghost)p.SettleAfter=now+8;
                Save();
            }else if(click)Pat(p);
        }
        void Pat(Pet p){
            ConfirmPlace(p);CancelScene();
            bool sleepy=p.Bedtime||p.Act=="rehearsal"||p.Act=="goodnight";
            if(p.Bedtime){p.Life.EndNight(true,LocalDay);p.Bedtime=false;Save();}
            p.Stop(now);p.Start(sleepy?"goodnight":"pat",now,1.22);
            p.Expression=sleepy?"happy":p.Touch(now);
            if(now-p.Love>1.6)p.Life.Reward("pat");
            p.Love=p.Jump=now;
            if(state.Mode==Mode.Playful)Say(p.Id,sleepy?nightWords[p.Id]:PatLine(p));
            Draw();
        }
        void TryWalk(Pet p){
            float lo,hi;
            Route(p,out lo,out hi);
            float dest=lo+(float)rng.NextDouble()*(hi-lo);
            if(hi<lo+.24*p.BodyHeight||Math.Abs(dest-p.X)<.13*p.BodyHeight){p.Start("sit",now,8);return;}
            p.Target=dest;p.MovingLeft=dest<p.X;p.Start("walk",now,9);
        }
        bool StartNight(Pet p,DateTime day){
            if(!MayObserve(p,day)||!p.Life.BeginNight(day))return false;
            p.Bedtime=true;p.Start("sleepy",now,p.Life.Waiting?5:3.5);Save();
            return true;
        }
        void Animate(Pet p,double dt,DateTime currentTime) {
            if(!Shown(p)||p.Held||p==grabbed)return;
            if(now>p.Blink+.18)p.Blink=now+rng.Next(4,9);
            if(p.Act=="pass"||p.Act=="rush"||p.Act=="chat"||p.Act=="duet"||p==visitor)return;
            if(p.SettleAfter>=0&&now>=p.SettleAfter)ConfirmPlace(p);
            if(!Focused)p.Life.Advance(p.Id,dt,p.Asleep);
            if(p.Act=="sleep"||p.Act=="journey")return;
            if(p.Act=="walk"){
                p.Walk(dt,p.BodyHeight);
                if(Math.Abs(p.X-p.Target)<.5)p.Until=now;
            }
            if(p.Act!="idle"&&now>=p.Until){
                if(p.SleepCue||p.Act=="goodnight"){
                    if(p.Bedtime){p.Life.EndNight(false);p.Bedtime=false;Save();}
                    p.Start("nap",now,p.Act=="rehearsal"?10:55+10*p.Id);return;
                }
                if(p.Act!="pat"&&p.Act!="greet"&&p.Act!="personal")p.Life.Reward(p.Act);
                if(p.Act=="walk"&&p.AfterWalk!=null){AfterSteps(p,p.AfterWalk,currentTime);return;}
                p.Start("idle",now,0);p.Next=now+rng.Next(10,25);
            }
            if(Focused||menu.Visible||grabbed!=null||scene!=null||now<p.ProtectedUntil)return;
            if(p.Free&&p.Life.Urgent){
                if(p.Life.Food<12)p.Start("eat",now,6);
                else p.Start("sleepy",now,2.8);
                return;
            }
            if(now>=p.NextNight&&p.Free){
                p.NextNight=now+12;
                if(MayObserve(p,currentTime)&&(ReturnToRest(p,"night")||StartNight(p,currentTime)))return;
            }
            // Keep urgency, bedtime and manual choices above work. Random idle actions
            // should not temporarily replace a live keyboard or a completion gesture.
            if(p.Act!="idle"||now<p.Next||!OffDuty(p)||Watching(p))return;
            if(now>=p.NextPersonal&&!p.Life.RestNeeded){
                p.NextPersonal=now+rng.Next(75,135);
                p.Start("personal",now,5.4);return;
            }
            string act=p.Life.Choose(p.Id,rng,pets.Any(b=>b!=p&&Available(b)&&Nearby(p,b)));
            if(act=="star"){
                if(state.Social&&now>=nextSocial-8&&!p.Life.RestNeeded){
                    p.WantsPlay=now+14;p.Next=now+10;return;
                }
                act=p.Id==2?"personal":"sit";
            }
            if(act=="walk"&&!CanMove(p))act="sit";
            if((act=="nap"||act=="sit")&&ReturnToRest(p,act))return;
            if(act=="sit"&&InCorner(p)){p.Start("sit",now,19);return;}
            if(act=="walk")TryWalk(p);
            else if(act=="nap")p.Start("sleepy",now,2.8);
            else if(act=="idle")p.Next=now+rng.Next(9,17);
            else p.Start(act,now,act=="eat"?6:rng.Next(8,18));
        }
        void Draw(){
            DrawHouse();
            if(state.Hidden||away)return;
            foreach(var p in pets){
                if(!Shown(p))continue;
                p.OnDuty=Reaction(p);p.WorkBegan=tracks[p.Id].Began;
                p.PaintFrame(art,now,ShownHeight(p),Focused);
            }
            if(scene=="pass")DrawStar();
            else if(Duet)DrawDuet();
            if(speaker>=0){
                var p=pets[speaker];int h=p.BodyHeight;
                int extra=p.Pose=="confused"?(int)(.17*h):
                          p.Act=="pat"||p.Act=="goodnight"?(int)(.35*h):0;
                balloon.Follow(p.Bubble.X,p.Bubble.Y-extra,p.DisplayFeet.Y,p.Area);
            }
        }
        void Decide(double dt,DateTime local){
            if(!state.Hidden&&!away){
                TickScene();TravelTick(local);
                foreach(var p in pets){
                    if(p.Pref.Inside){if(Present(p))IndoorStep(p,dt);}
                    else Animate(p,dt,local);
                }
                VisitTick();SocialStep();
                if(state.Social&&state.Mode==Mode.Playful&&now>=nextAutoChat&&!menu.Visible&&scene==null&&grabbed==null&&speaker<0){
                    if(pets.All(p=>CanJoinPlay(p)&&!p.Life.RestNeeded)){Theatre(false);automaticScene=true;}
                    else nextAutoChat=now+60;
                }
            }
        }
        void HandleRequests(){
            if(openHome.WaitOne(0))OpenBoard();
            else if(summon.WaitOne(0))Summon();
        }
        void Tick(object sender,EventArgs e){
            double tick=clock.Elapsed.TotalSeconds,elapsed=tick-last;last=tick;
            double dt=Math.Min(.3,elapsed);
            if(testing){now+=dt;Check();return;}
            CheckHouseInput();
            if(tick>=nextPoll){
                nextPoll=tick+.35;
                PollWatchForeground(tick);
            }
            HandleRequests();
            if(elapsed>5){CancelTrip();CancelGrabs();PauseWatch("系统中断");Interrupted();}
            if(away){WatchTick();timer.Interval=360;return;}
            now+=dt;
            if(now>=nextScreenCheck){nextScreenCheck=now+4;if(grabbed==null&&!movingHouse)CheckDisplays();}
            PollActivity(tick);WatchTick();Decide(dt,LocalDay);WorkSpeech();Draw();DoorTick(Cursor.Position);WorkTick(tick);
            if(now>=saveAt&&!state.Hidden&&!Focused)Save();
            bool fast=trip!=null||house.Pulsing(now)||ChangingSize||pets.Any(p=>p.WatchLift!=0||p.WatchShake!=0)||Caring||scene=="pass"||scene=="rush"||visitor!=null||(Duet&&scene!="read"&&now-launch<4)||grabbed!=null||
                pets.Any(p=>Shown(p)&&(p.Act=="walk"||p.Act=="pat"||p.Act=="goodnight"||p.Act=="greet"||p.Jump+.55>now));
            timer.Interval=state.Hidden?450:BusyDoor?15:fast?32:Visiting&&RoomOnScreen?45:Focused?180:95;
        }
        protected override void ExitThreadCore(){
            timer.Stop();boardClosing=true;CancelGrabs();EndWatch();if(!testing)Save();tray.Visible=false;
            base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing){
            if(disposing&&!ended){
                ended=true;timer.Dispose();EndWatch();jobs.Dispose();quotas.Dispose();tip.Dispose();
                if(routes!=null&&!routes.IsDisposed)routes.Dispose();
                if(watchPanel!=null&&!watchPanel.IsDisposed)watchPanel.Dispose();
                if(emotions!=null&&!emotions.IsDisposed)emotions.Dispose();
                if(studio!=null&&!studio.IsDisposed)studio.Dispose();
                if(book!=null&&!book.IsDisposed)book.Dispose();
                tray.Visible=false;tray.Dispose();icon.Dispose();
                if(journal!=null&&!journal.IsDisposed)journal.Dispose();
                if(gallery!=null&&!gallery.IsDisposed)gallery.Dispose();
                DisposeBoard();menu.Dispose();houseMenu.Dispose();doorCard.Dispose();hand.Dispose();marker.Dispose();house.Dispose();balloon.Dispose();star.Dispose();
                foreach(var p in pets)p.Dispose();art.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
