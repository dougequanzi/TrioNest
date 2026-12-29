using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckResident(){
            Fresh();
            var d=pets[0];var f=pets[1];var c=pets[2];
            if(Environment.OSVersion.Version.Build>=15063)
                Require(DisplayDpi.EarlyPerMonitorV2,"PerMonitorV2 set by manifest before DPI initialization");
            Require(Screen.AllScreens.Length>=1,"display count "+Screen.AllScreens.Length+"; primary DPI "+d.ScaleFactor);
            Require(Math.Abs(DisplayDpi.ForWindow(d.Handle)-d.ScaleFactor)<.01f,"layer DPI matches primary monitor");
            report.AppendLine("INFO  foreground fullscreen at test time="+FullScreen.Active());
            using(var probe=new Layer()){
                probe.Ghost=true;probe.Bounds=Screen.PrimaryScreen.Bounds;probe.Show();
                Require(FullScreen.ProbeOwnWindow(probe.Handle),"real borderless HWND covers primary monitor");
                probe.Bounds=new Rectangle(probe.Left,probe.Top,probe.Width-180,probe.Height-100);
                Require(!FullScreen.ProbeOwnWindow(probe.Handle),"resized HWND no longer covers monitor");
                probe.Close();
            }
            var left=new Rectangle(-2560,-240,2560,1400);
            var right=new Rectangle(0,0,1920,1040);
            int small=DisplayDpi.Body(138,1,right),large=DisplayDpi.Body(138,1.5f,left);
            var projected=DisplayDpi.Grip(new Point(-600,350),new Point(480,400),new Point(504,510),small,large);
            Require(small==138&&large==207&&projected==new Point(-564,515),"100% to 150% grip in negative coordinates");
            var returned=DisplayDpi.Grip(new Point(480,400),new Point(-600,350),projected,large,small);
            Require(returned==new Point(504,510)&&DisplayDpi.Body(138,2,left)==276,"150% to 100% round trip and 200% body");
            var seam=DisplayDpi.Grip(new Point(-1,440),new Point(480,400),new Point(504,510),small,large);
            d.Held=true;d.DragAt(seam);
            Require(d.Feet==seam&&d.X>left.Right,"no clamping at internal seam before release");
            d.Held=false;d.Place(seam.X,seam.Y,left,large,false);
            Require(left.Contains(d.Feet)&&d.X<=left.Right-large*Pet.HalfSpan,"release clamps on cursor display");
            var start=new Point(d.Pref.X,d.Pref.Y);
            d.Place(-2530,-200,left,large,false);
            Require(left.Contains(d.Feet)&&d.X>=left.Left+large*Pet.HalfSpan&&d.Y>=left.Top+large&&d.Pref.X==start.X,"work area clamp without moving saved position");
            d.Place(start.X,start.Y,d.WorkArea,d.BodyHeight,false);
            Summon();foreach(var p in pets)p.Stop(now);
            current=2;BuildMenu();
            var prefs=menu.Items.OfType<ToolStripMenuItem>().First(x=>x.Text=="偏好设置");
            Require(menu.Items.OfType<ToolStripMenuItem>().Count()==14&&menu.Items.OfType<ToolStripMenuItem>().Any(x=>x.Text.StartsWith("同居屋"))&&menu.Items.OfType<ToolStripMenuItem>().Any(x=>x.Text=="陪看观察面板")&&
                menu.Items.OfType<ToolStripMenuItem>().Any(x=>x.Text.StartsWith("陪我一起看"))&&prefs.DropDownItems.OfType<ToolStripMenuItem>()
                .Any(x=>x.Text=="全屏自动避让"&&x.Checked),"short menu, fullscreen enabled by default");
            var full=prefs.DropDownItems.OfType<ToolStripMenuItem>().First(x=>x.Text=="全屏自动避让");
            full.PerformClick();Require(!store.Load().AvoidFullscreen,"fullscreen preference stored");
            full.PerformClick();
            var day=DateTime.Today;
            simulatedDay=day.AddHours(14);Invite(2,0,"read");FinishScene();
            simulatedDay=day.AddHours(15);Invite(2,1,"share");FinishScene();
            simulatedDay=day.AddHours(16);Invite(2,0,"tease");FinishScene();
            simulatedDay=day.AddHours(17);Invite(2,1,"pass");FinishScene();
            var member=store.Load().Pets[2];
            Require(member.Entries().Length==3&&member.Entries()[0].Contains("传了两轮")&&member.Entries()[1].Contains("逗了逗")
                &&member.Entries()[2].Contains("分了半碗")&&member.Recorded(2,LocalDay)&&member.Recorded(3,LocalDay),"real events, three newest retained across reload");
            Notebook();journal.SelectHabit(2);
            var buttons=journal.Controls.OfType<Button>().ToArray();
            Require(buttons.Count(x=>x.AccessibleName!=null&&x.AccessibleName.Contains("今日已记"))==2,"two valid daily markers visible");
            CaptureJournal("today.png");
            Require(buttons.First(x=>x.Text=="传星星").AccessibleName.Contains("今日已记"),"star confirmation marked");
            Forget(2,2);journal.SelectHabit(2);
            Require(!buttons.First(x=>x.Text=="传星星").AccessibleName.Contains("今日已记"),"forget clears only its mark");
            var show=buttons.First(x=>x.Text=="来段小剧场");
            show.PerformClick();Require(scene=="chat"&&balloon.Visible,"journal starts theatre");
            ChangeMode(Mode.Focus);journal.SelectPet(2);Require(!show.Enabled,"theatre unavailable in focus");
            ChangeMode(Mode.Quiet);Solo(0,"sleep");journal.SelectPet(2);Require(!show.Enabled,"theatre never wakes a sleeper");
            Solo(0,"greet");OpenGallery();
            foreach(PaperForm form in new PaperForm[]{journal,gallery}){
                string name=form.GetType().Name;
                report.AppendLine("INFO  "+name+" DWM caption HRESULT "+form.CaptionResult.ToString("X8")+
                                  (form.CaptionApplied?" #F6F7FD":" system fallback"));
                Require(form.BackColor==Color.FromArgb(246,247,253)&&
                    (SystemInformation.HighContrast||Environment.OSVersion.Version.Build<22000||form.CaptionApplied),name+" paper and native caption");
                float dpi=DisplayDpi.ForWindow(form.Handle);
                var area=Screen.FromHandle(form.Handle).WorkingArea;var origin=form.Location;
                foreach(float factor in new[]{1f,1.25f,1.5f,2f,dpi}){
                    form.Reflow(area,factor,origin);
                    Require(form.Controls.Cast<Control>().Where(b=>b.Visible).All(x=>form.ClientRectangle.Contains(x.Bounds)),
                           name+" control layout within "+factor+"x");
                }
            }
            SetVisible(0,false);GhostMode(true);c.Pref.Pinned=true;
            Invite(2,1,"pass");Require(Playing&&star.Visible,"game before auto-hide");
            var prev=c.Feet;
            PollForeground(true,1);
            Require(away&&pets.All(p=>!p.Visible)&&!Playing&&!star.Visible&&!balloon.Visible&&!journal.Visible&&!gallery.Visible,
                    "fullscreen hides pets, panels and props");
            var backup=store.Load();
            Require(!backup.Hidden&&backup.Ghost&&backup.Pets[0].Hidden,"temporary hide does not change saved visibility");
            PollForeground(false,1.35);PollForeground(true,1.7);PollForeground(false,2.1);
            Require(away,"short foreground transitions do not flicker");
            PollForeground(false,2.82);
            Require(!away&&!d.Visible&&f.Visible&&c.Visible&&c.Ghost&&c.Pref.Pinned&&prev==c.Feet&&journal.Visible&&gallery.Visible,
                    "restore exactly the previous visible windows and settings");
            journal.Close();gallery.Close();SetHidden(true);SetAway(true);SetAvoid(false);
            Require(!away&&state.Hidden&&!pets.Any(p=>p.Visible),"manual hide survives disabling auto-avoid");
            Fresh();d.Stop(now);
            StartNight(d,day.AddHours(23));SetAway(true);SetAway(false);
            Require(!d.Bedtime&&d.Life.Misses==0&&d.Life.Observations==""&&!d.Pref.Recorded(0,day.AddHours(23)),
                    "fullscreen during bedtime causes neither miss nor evidence");
        }
        void CaptureJournal(string name){
            using(var image=Art.New(journal.Width,journal.Height)){
                journal.DrawToBitmap(image,new Rectangle(Point.Empty,journal.Size));
                image.Save(name,ImageFormat.Png);
            }
        }
    }
}
