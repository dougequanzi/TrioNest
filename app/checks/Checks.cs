using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;

namespace Nest {
    internal sealed partial class Room {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        // Hosted runners do not own the interactive desktop. Keep the default tests
        // against WindowFromPoint and exercise Win32 window styles in the runner suite.
        static readonly bool Runner=Environment.GetCommandLineArgs().Contains("--runner");
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowLong(IntPtr hwnd,int index);
        static bool TransparentStyle(Pet pet){return (GetWindowLong(pet.Handle,-20)&0x20)!=0;}
        readonly string testDir;
        readonly StringBuilder report=new StringBuilder();
        // Single-display preview fixtures use the first pet's size.
        int h {get{return pets[0].BodyHeight;}}
        int step;
        void Require(bool ok,string name){
            if(!ok)throw new InvalidOperationException("Step "+step+" failed: "+name+"\n"+report);
            report.AppendLine("PASS  "+name);
        }
        void Check(){
            var d=pets[0];var f=pets[1];var c=pets[2];
            timer.Interval=72;
            switch(step++){
                case 0:
                    Life.SelfTest();Habits.SelfTest();Member.SelfTest();FullScreen.SelfTest();art.SelfTest();
                    Require(Art.PoseKeys.Length==48&&Art.PropKeys.Length==12,"all 144 native poses and 12 props rendered");
                    Require(scripts.SelectMany(l=>l).All(s=>s.Poses.Count(k=>k=="talk")==1&&s.Poses[s.Who]=="talk"&&!s.Words.Contains("@")),"story cues and listener expressions");
                    Require(Art.PropKeys.Take(6).All(k=>scripts.SelectMany(l=>l).Any(s=>s.Sticker==k)),"original prop stickers assigned to matching dialogue");
                    Require(scripts.Length==28&&cheers.Length==3&&scripts.Concat(cheers).All(l=>l.Length==3&&l.Select(s=>s.Who).OrderBy(x=>x).SequenceEqual(new[]{0,1,2})),"assets, night boundaries, 28 local stories + 3 cheers");
                    Require(pets.All(p=>p.Visible&&p.IsHandleCreated&&p.TopMost&&p.Area.Contains(p.Feet)),"3 visible independent desktop windows, DPI "+pets[0].ScaleFactor);
                    Require(!pets.Any(p=>p.Handle==GetForegroundWindow()),"pets do not grab focus");
                    var probe=new Point(f.Feet.X,f.Feet.Y-h/2);
                    if(Runner)Require(!TransparentStyle(f),"runner: pet accepts pointer input by style");
                    else Require(WindowFromPoint(probe)==f.Handle&&WindowFromPoint(new Point(f.Left+4,f.Top+4))!=f.Handle,"body accepts click, transparent pixels pass through");
                    Require(f.Hit(f.PointToClient(probe))&&!f.Hit(new Point(4,4)),"manifest hit box and per-pixel check");
                    GhostMode(true);break;
                case 1:
                    if(Runner)Require(TransparentStyle(f),"runner: WS_EX_TRANSPARENT enabled");
                    else Require(WindowFromPoint(new Point(f.Feet.X,f.Feet.Y-h/2))!=f.Handle,"whole-window mouse passthrough");
                    GhostMode(false);menu.Show(d.Feet);Require(menu.Visible&&menu.Items.Count>=11,"context menu");
                    menu.Close();Summon();Theatre(false);Require(balloon.Visible&&speaker>=0&&lineIndex==1,"conversation");
                    Require(pets[speaker].Pose=="talk"&&pets.Count(p=>p.Pose=="talk")==1,"only speaker talks");break;
                case 2:
                    lineEnd=now-.1;TickScene();Draw();
                    Require(lineIndex==2&&pets.All(p=>p.Pose==lines[1].Poses[p.Id]),"dialogue turns with silent reaction");
                    lineEnd=now-.1;TickScene();Draw();
                    Require(lineIndex==3&&pets.All(p=>p.Pose==lines[2].Poses[p.Id]&&p.Pose!="idle"),"both listeners react to punchline");Theatre(true);
                    Require(pets.All(p=>p.Pose=="rush_cheer"),"three native rush poses");
                    Solo(0,"eat");Require(d.Pose=="eat_1"&&!balloon.Visible,"feed interrupts theatre");
                    Stars(false);Require(players.Count==3&&star.Visible&&star.Ghost,"three players");
                    break;
                case 3:
                    grabbed=c;origin=press=c.Feet;Drag(new Point(press.X-32,press.Y-55));
                    Require(!star.Visible&&scene==null&&c.Held&&c.Pose=="drag"&&f.Free,"drag clears star and frees participants");
                    Release(true);Require(!c.Held&&c.Pref.Y==origin.Y-55&&c.Love<0,"drop stored without pat");
                    Solo(0,"sleep");Together("personal");
                    Require(d.Asleep&&f.Pose=="signature_idle"&&c.Pose=="signature_idle","personal activities respect sleep");
                    Together("eat");
                    Require(d.Asleep&&f.Act=="eat"&&c.Act=="eat","group meal respects sleep");
                    Stars(false);
                    Require(players.Count==2&&d.Asleep,"two play while dragon sleeps");
                    SetVisible(1,false);Require(!star.Visible&&!f.Visible,"hiding cancels pass");
                    Stars(false);Require(players.Count==1&&star.Visible,"solo star");
                    launch-=3;TickScene();Require(!star.Visible&&scene==null,"solo completion");
                    SetHidden(true);Require(pets.All(p=>!p.Visible)&&!balloon.Visible,"global hide");break;
                case 4:
                    SetHidden(false);Require(!f.Visible&&c.Visible,"individual visibility retained");
                    Summon();SetSize(0);int small=h;SetSize(2);Require(h>small&&pets.All(p=>p.Area.Contains(p.Feet)),"three display sizes");
                    SetSize(1);SleepAll(true);Require(pets.All(p=>p.Pose=="sleep"),"manual sleep");
                    SleepAll(false);Pat(d);Require(d.Pose=="happy"&&d.Life.LastNight==0,"daytime pat does not train habit");
                    foreach(var p in pets){
                        if(p!=d)Pat(p);
                        var seen=new System.Collections.Generic.HashSet<string>{p.Pose};
                        for(int n=0;n<3;n++){Pat(p);seen.Add(p.Pose);}
                        Require(seen.SetEquals(new[]{"happy","pout_shy","confused","laugh_big"})&&!balloon.Visible,"quiet touch cycle "+p.Id);
                    }
                    Together("personal");
                    Require(pets.All(p=>p.Pose=="signature_idle"),"signature poses together");
                    Stars(false);ChangeMode(Mode.Focus);Require(!star.Visible&&!balloon.Visible&&pets.All(p=>p.Free&&p.Pose=="focus_quiet"),"focus cancels movement and scenes, all read");
                    d.Pref.Pinned=true;f.Pref.Paused=true;SetVisible(2,false);Save();
                    var saved=store.Load();
                    Require(saved.Pets[0].Pinned&&saved.Pets[1].Paused&&saved.Pets[2].Hidden&&saved.Mode==Mode.Focus,"persist mode, pin, pause and visibility");
                    Save();File.WriteAllText(Path.Combine(testDir,"home.json"),"{broken");
                    Require(store.Load().Pets[1].Paused,"backup recovery");
                    ChangeMode(Mode.Quiet);Summon();break;
                case 5:
                    var date=new DateTime(2026,12,31,23,0,0);
                    for(int i=0;i<5;i++){
                        d.Stop(now);
                        Require(StartNight(d,date.AddDays(i)),"night "+(i+1));
                        Pat(d);d.Until=now;Animate(d,.1,date.AddDays(i));
                        Require(d.Asleep&&!d.Life.BeginNight(date.AddDays(i).AddHours(2)),"one per night and falls asleep");
                    }
                    Require(store.Load().Pets[0].Life.Stage==2,"confirmed sleep habit after restart");
                    Pause(0,true);d.Stop(now);Require(!StartNight(d,date.AddDays(5)),"pause learning");
                    Pause(0,false);Require(StartNight(d,date.AddDays(5)),"resumed bedtime");
                    d.Until=now;Animate(d,.1,date.AddDays(5));Require(d.Asleep&&d.Life.Misses==1,"unanswered settles into nap");
                    Forget(0);Require(!store.Load().Pets[0].Life.Waiting&&store.Load().Pets[1].Paused,"per-pet forget");
                    ChangeMode(Mode.Quiet);Summon();d.Pref.Pinned=false;
                    Notebook();break;
                case 6:
                    journal.SelectPet(0);
                    using(var image=Art.New(journal.Width,journal.Height)){
                        journal.DrawToBitmap(image,new Rectangle(Point.Empty,journal.Size));
                        image.Save("journal.png",ImageFormat.Png);
                    }
                    Button[] buttons=journal.Controls.OfType<Button>().ToArray();
                    buttons.First(x=>x.Text=="猫猫").PerformClick();
                    buttons.First(x=>x.Text=="请吃饭").PerformClick();
                    Require(c.Act=="eat"&&journal.Visible,"journal tab and feed");
                    buttons.First(x=>x.Text=="暂停学习").PerformClick();
                    Require(c.Pref.Paused,"journal learning switch");
                    buttons.First(x=>x.Text=="打招呼").PerformClick();
                    Require(c.Pose=="wave_greet","journal greeting");
                    journal.Close();
                    OpenGallery();
                    var tiles=gallery.Controls.OfType<Button>().ToArray();
                    tiles.First(x=>x.Text=="逗小蓝云").PerformClick();
                    Require(gallery.Visible&&tiles.Count(x=>x.Visible)==30&&tiles.Any(x=>x.Text=="逗小蓝云"&&x.TabStop),"gallery selects pose 24");
                    using(var image=Art.New(gallery.Width,gallery.Height)){
                        gallery.DrawToBitmap(image,new Rectangle(Point.Empty,gallery.Size));
                        image.Save("gallery.png",ImageFormat.Png);
                    }
                    tiles.First(x=>x.Text=="肥鱼").PerformClick();
                    Require(tiles.Any(x=>x.Text=="抱鲸鱼玩偶"&&x.TabStop),"gallery keeps pose across pets");
                    tiles.Single(x=>x.Text.StartsWith("陪看与互动")).PerformClick();
                    Require(tiles.Count(b=>b.Visible)==30&&tiles.Single(b=>b.Text=="仰看").TabStop,"gallery second page starts at 25");
                    tiles.Single(x=>x.Text=="向右抛接").PerformClick();
                    tiles.Single(x=>x.Text=="猫猫").PerformClick();
                    Require(tiles.Single(x=>x.Text=="向右抛接").TabStop,"selection of pose 44 follows the roommate tab");
                    tiles.Single(x=>x.Text=="仰看左上").PerformClick();
                    Require(tiles.Single(x=>x.Text=="仰看左上").TabStop&&tiles.Single(x=>x.Text=="向左安慰").Visible,
                        "new directional gestures occupy the last row with native labels");
                    SavePanel(gallery,"gallery-watch.png");
                    tiles.First(x=>x.Text=="道具").PerformClick();
                    Require(tiles.Count(x=>x.Visible)==16&&tiles.Any(x=>x.Text=="睡着云"&&x.Visible),"all twelve props in gallery");
                    SavePanel(gallery,"gallery-props.png");
                    gallery.Close();
                    foreach(var p in pets){p.Stop(now);p.Next=0;}
                    c.Target=c.X-h*.45f;c.Start("walk",now,10);
                    Animate(c,.1,new DateTime(2026,6,1,10,0,0));Draw();
                    Require(c.Pose.StartsWith("move_left")&&art.Resolve(2,"move_left_2").StartsWith("move_left"),"direction preserved");
                    break;
                case 7:
                    VerifyMotion();
                    Summon();Rehearse();
                    Require(pets.All(x=>x.Pose=="drowsy"&&!x.Bedtime),"sleep rehearsal starts offline at any time");
                    int mark=d.Life.LastNight;Pat(d);Require(d.Act=="goodnight"&&d.Life.LastNight==mark&&d.Life.Observations=="","rehearsal has no evidence");
                    foreach(var p in pets){p.Until=now;Animate(p,.1,new DateTime(2026,6,1,10,0,0));}
                    Require(pets.All(p=>p.Asleep),"sleep rehearsal completes with or without response");
                    SleepAll(false);SetSize(1);
                    var stamp=new DateTime(2027,1,20,15,0,0);
                    for(int idx=0;idx<360;idx++){
                        now+=1;
                        TickScene();
                        foreach(var p in pets){
                            Animate(p,1,stamp.AddSeconds(idx));
                            RequireInBounds(p);
                        }
                    }
                    Require(pets.All(p=>!p.Bedtime&&p.Life.Observations=="")&&d.Life.LastNight==mark,"six simulated minutes of autonomous activity without learning");
                    StoryPreview();Preview();CheckHouse();CheckResident();CheckQuotas();CheckActivity();CheckCare();
                    CheckBindings();CheckDiagnostics();CheckCustom();CheckArtCache();CheckEmotions();CheckStarHands();
                    CheckWatchFeatures();CheckWatchGaze();CheckWatchWindow();CheckWatchLife();CheckWatchControl();CheckWatchPanel();CheckWatchBreath();
                    HousePositionChecks();IndoorLifeChecks();CheckHomeDoor();
                    CheckParlorLayout();CheckParlor();CheckRoomDrag();CheckHomeBoard();CheckIndoorVisits();CheckRoomDays();CheckHouseGuard();CheckLegacyHome();CheckHomeTravel();
                    if(Environment.GetCommandLineArgs().Contains("--handle-test"))CheckHandles();
                    if(Environment.GetCommandLineArgs().Contains("--parlor-bench"))CheckParlorBench();
                    if(Environment.GetCommandLineArgs().Contains("--watch-test"))CheckWatchCapture();
                    report.AppendLine("PASS  isolated profile, no external API. Assets rendered via Art.Draw");
                    File.WriteAllText("test-result.txt",report.ToString());
                    foreach(string suffix in new[]{"",".bak",".tmp",Store.RollbackSuffix})File.Delete(Path.Combine(testDir,"home.json"+suffix));
                    Directory.Delete(testDir,false);
                    ExitThread();break;
            }
        }
        static void RequireInBounds(Pet p){
            if(!p.Area.Contains(p.Feet))throw new InvalidOperationException("Pet outside work area");
        }
        // Compose a three-panel example using only the app's own transparent layers.
        void StoryPreview(){
            Summon();
            int width=(int)(h*3.72),height=(int)(h*1.76);
            int gap=Math.Max(8,h/12);
            var a=pets[0].Area;
            foreach(var p in pets)p.Jump=-10;
            using(var sheet=Art.New(width+gap*2,height*3+gap*4))
            using(var g=Art.PenBoard(sheet)){
                g.Clear(Color.FromArgb(243,241,250));
                unread.Clear();unread.Enqueue(3);Theatre(false);
                for(int turn=0;turn<3;turn++){
                    if(turn!=0){lineEnd=now;TickScene();}
                    now+=.18;Draw();
                    int top=gap+turn*(height+gap);
                    var origin=new Point(a.Right-width-gap,a.Bottom-height+(int)(h*.10)-top);
                    using(var shape=Art.Round(new RectangleF(gap,top,width,height),gap*2)){
                        using(var brush=new SolidBrush(turn==0?Color.FromArgb(230,228,247):
                            turn==1?Color.FromArgb(250,232,242):Color.FromArgb(222,238,252)))g.FillPath(brush,shape);
                        var save=g.Save();
                        g.SetClip(shape);
                        foreach(var p in pets)p.DrawPreview(g,origin);
                        balloon.DrawPreview(g,origin);
                        g.Restore(save);
                    }
                    Rectangle actual=balloon.OnDesktop;
                    Require(balloon.Visible&&a.Contains(actual)&&actual.Left<pets[speaker].Feet.X&&actual.Right>pets[speaker].Feet.X&&pets.All(p=>p.Pose==lines[turn].Poses[p.Id]),
                        "speech balloon and three actors on panel "+(turn+1));
                }
                sheet.Save("theatre.png",ImageFormat.Png);
            }
            CancelScene();
        }
        void VerifyMotion(){
            foreach(var p in pets){
                p.Stop(now);p.Next=p.NextPersonal=now;
                Animate(p,.1,new DateTime(2027,1,20,15,0,0));
                p.PaintFrame(art,now,h,false);
                Require(p.Pose=="signature_idle","autonomous signature "+p.Id);
                foreach(var key in new[]{"move_right","move_left","work","eat"}){
                    bool walk=key.StartsWith("move");
                    p.Start(walk?"walk":key,now,10);
                    p.MovingLeft=key=="move_left";
                    p.PaintFrame(art,now,h,false);
                    bool first=p.Pose==key+"_1";
                    double dt=walk?.27:key=="eat"?.52:p.Id==0?1.8:.31;
                    p.PaintFrame(art,now+dt,h,false);
                    Require(first&&p.Pose==key+"_2","two original "+key+" poses "+p.Id);
                }
            }
        }
        void Preview(){
            foreach(bool extra in new[]{false,true})
            using(var page=Art.New(1200,814))
            using(var g=Art.PenBoard(page)){
                g.Clear(Color.FromArgb(247,246,253));
                var ink=Color.FromArgb(55,54,89);
                Art.Word(g,"三小只同居屋",38,ink,new RectangleF(0,25,1200,60),true);
                Art.Word(g,extra?"肥龙、肥鱼和猫猫     /     新动作手记":"离线试住版     /     肥龙、肥鱼和猫猫的桌面日常",19,Color.FromArgb(103,98,141),new RectangleF(0,86,1200,31),false);
                string[] headings={"开工啦","一起干饭","这一球，轻一点","晚安，明天见"};
                string[][] poses={new[]{"rush_cheer","rush_cheer","rush_cheer"},new[]{"eat_1","eat_2","eat_1"},new[]{"sleep","pass_right","pass_left"},new[]{"sleep","drowsy","sleep"}};
                if(extra){
                    headings=new[]{"各忙各的","到底是谁偷吃了？","再摸一下试试","一起看会儿书"};
                    poses=new[]{new[]{"signature_idle","signature_idle","signature_idle"},new[]{"talk","pout_shy","laugh_big"},
                        new[]{"confused","laugh_big","pout_shy"},new[]{"focus_quiet","focus_quiet","focus_quiet"}};
                }
                for(int i=0;i<4;i++){
                    int x=30+(i%2)*580,y=141+(i/2)*327;
                    var bg=new RectangleF(x,y,560,305);
                    using(var path=Art.Round(bg,35))
                    using(var fill=new SolidBrush(i==3?Color.FromArgb(46,52,86):Color.White))g.FillPath(fill,path);
                    Art.Word(g,headings[i],22,i==3?Color.White:ink,new RectangleF(x,y+18,560,38),true);
                    for(int j=0;j<3;j++)art.Draw(g,j,poses[i][j],x+101+j*178,y+270,175);
                    if(i==2&&!extra)art.Prop(g,"prop_star_gold",x+369,y+80,47);
                }
                page.Save(extra?"moods.png":"play.png",ImageFormat.Png);
            }
        }
    }
}
