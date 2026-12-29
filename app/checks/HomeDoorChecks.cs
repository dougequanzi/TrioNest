using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr SendDoorInput(IntPtr hwnd,int message,IntPtr flags,IntPtr location);
        // Use real button hit tests without moving the desktop cursor.
        IntPtr DoorPoint(int x,int y){
            float ratio=doorCard.Width/292f;
            return new IntPtr(((int)(y*ratio)<<16)|(int)(x*ratio));
        }
        void PressRow(int row){PressDoor(DoorPoint(237,76+59*row));}
        void PressDoor(IntPtr xy){
            SendDoorInput(doorCard.Handle,0x201,new IntPtr(1),xy);
            SendDoorInput(doorCard.Handle,0x202,IntPtr.Zero,xy);
        }
        void HoldOver(Pet p,Point at){
            grabbed=p;origin=p.DisplayFeet;press=new Point(origin.X,origin.Y-p.BodyHeight/2);
            Drag(at);
        }
        Point GoldStar(){
            return new Point(door.Left+door.Width/2,door.Top+(int)(door.Height*HouseLayer.StarY));
        }
        void CheckHomeDoor(){
            CareFixture();
            var d=pets[0];var f=pets[1];var c=pets[2];
            var initial=door;
            Require(HasHouse&&house.Visible&&house.TopMost&&house.Handle!=GetForegroundWindow()&&
                houseArea.Contains(door)&&AcceptsDrop(GoldStar())&&!AcceptsDrop(door.Location),
                "transparent villa hit shape and no foreground activation");
            if(!Runner)Require(WindowFromPoint(GoldStar())==house.Handle&&WindowFromPoint(door.Location)!=house.Handle,
                "real house HWND accepts its door and ignores transparent corners");
            int before=house.Submissions;
            for(int i=0;i<600;i++)DrawHouse();
            Require(before==house.Submissions,"idle house skips 600 redundant surface submissions");
            BeginMoveHouse(GoldStar());MoveHouse(houseArea.Location);EndMoveHouse(false);
            Require(door==initial&&!movingHouse&&!house.Capture,"cancel house movement rolls back without capture");
            BeginMoveHouse(GoldStar());MoveHouse(new Point(houseArea.Left+2,houseArea.Bottom-3));EndMoveHouse(true);
            Require(door.Left==houseArea.Left&&door.Bottom==houseArea.Bottom&&
                store.Load().House.Resolve(houseArea,door.Width)==door,"move house to bottom edge persists relative position");
            var feet=d.Feet;int sx=d.Pref.X,sy=d.Pref.Y;
            HoldOver(d,GoldStar());Require(d.Held&&house.Target,"drag over house illuminates the drop target");
            if(!Runner)Require(WindowFromPoint(GoldStar())==house.Handle&&GetForegroundWindow()!=house.Handle,
                "door light remains visible above the dragged pet without taking focus");
            Release(false);
            Require(!d.Pref.Inside&&d.Feet==feet&&d.Pref.X==sx&&d.Pref.Y==sy&&!house.Target&&d.SettleAfter<0,
                "loss of capture at the door restores original feet and leaves no rest choice");
            HoldOver(d,GoldStar());SetAway(true);
            Require(away&&!d.Pref.Inside&&!d.Held&&grabbed==null&&!house.Visible&&d.Feet==feet,
                "fullscreen interrupts an uncommitted drop");
            SetAway(false);Require(house.Visible&&d.Visible,"house reappears with desktop");
            GhostMode(true);Require(house.Ghost&&!AcceptsDrop(GoldStar()),"house follows mouse passthrough");
            GhostMode(false);HomeVisible(false);
            Require(!house.Visible&&!AcceptsDrop(GoldStar())&&store.Load().HouseHidden,"hidden house owns no drop target");
            HomeVisible(true);
            CareFixture();feet=d.Feet;
            int source=SourceOf(0);
            Job(source,JobState.Running,"door-work");double began=tracks[0].Began;
            Require(d.OnDuty==JobState.Running,"worker active before crossing the threshold");
            Point fish=f.Feet,cat=c.Feet;
            HoldOver(d,GoldStar());Release(true);
            Require(d.Pref.Inside&&Present(d)&&!Shown(d)&&!d.Visible&&d.Feet==feet&&d.SettleAfter<0&&
                !doorCard.Visible&&house.Pulsing(now)&&!house.Target&&store.Load().Pets[0].Inside&&Blank(d),
                "successful home drop beats taskbar snap, persists, pulses, and never auto-opens");
            now+=.6;Decide(.1,LocalDay);Draw();ObserveJobs(DateTime.UtcNow);
            Require(fish==f.Feet&&cat==c.Feet&&f.Visible&&c.Visible&&!house.Pulsing(now)&&
                tracks[0].Began==began&&InsideMood(d)=="工作中"&&Reaction(d)==JobState.Unknown,
                "one resident moves, two neighbours stay, work clock and house status continue");
            DoorTick(GoldStar());now+=.9;DoorTick(GoldStar());
            Require(!doorCard.Visible,"staying over a completed drop does not open the roster");
            DoorTick(door.Location);DoorTick(GoldStar());now+=.7;DoorTick(GoldStar());
            Require(doorCard.Visible,"returning to the doorstep can deliberately hover");
            CloseDoorCard();
            DoorTick(door.Location);DoorTick(GoldStar());now+=.61;DoorTick(GoldStar());
            Require(doorCard.Visible&&houseArea.Contains(doorCard.DesktopSurface)&&GetForegroundWindow()!=doorCard.Handle,
                "hover opens the non-activating roster within the monitor");
            DoorPreview();
            PressRow(0);
            Require(!doorCard.Visible&&d.Visible&&!d.Pref.Inside&&d.OnDuty==JobState.Running&&
                !store.Load().Pets[0].Inside&&tracks[0].Began==began&&d.Area.Contains(d.Feet)&&
                !door.Contains(d.Feet)&&f.Feet==fish&&c.Feet==cat,"call one outside next to the house without restarting work");
            OpenDoorCard();PressRow(1);
            Require(f.Pref.Inside&&!f.Visible&&!doorCard.Visible,"roster sends a desk resident home through a real button press");
            CallOutside(f);
            CareFixture();
            ComeHome(d);Stars(false);
            Require(Playing&&players.Count==2&&!players.Contains(d),"outdoor star pass has just two participants");
            Solo(0,"eat");
            Require(Playing&&star.Visible&&InsideMood(d)=="吃饭"&&!d.Visible,
                "feeding an indoor resident keeps the outdoor star pass in progress");
            Solo(0,"greet");
            Require(Playing&&InsideMood(d)=="打招呼"&&d.Pref.Inside,"greeting does not recall an indoor resident");
            SetVisible(0,false);SetVisible(0,true);
            Require(Playing&&players.Count==2&&!d.Visible,"indoor visibility changes leave outdoor play alone");
            CallOutside(d);
            Require(Playing&&players.Count==2&&d.Visible,"returning home cohort cannot join a pass halfway");
            CancelScene();
            foreach(int size in new[]{2,0,1}){
                SetSize(size);ComeHome(c);CallOutside(c);
                Require(c.Visible&&!c.Pref.Inside&&c.Area.Contains(c.Feet)&&
                    c.BodyHeight==DisplayDpi.Body(sizes[size],c.ScaleFactor,c.WorkArea),"returns in desktop size "+size);
            }
            for(int mask=0;mask<8;mask++){
                foreach(var p in pets)if(p.Pref.Inside!=((mask&(1<<p.Id))!=0))ToggleHome(p);
                var saved=store.Load();
                Require(pets.All(p=>p.Pref.Inside==((mask&(1<<p.Id))!=0)&&p.Visible==!p.Pref.Inside&&
                    saved.Pets[p.Id].Inside==p.Pref.Inside&&Blank(p)),"stable room occupancy "+mask);
            }
            Summon();
            Require(pets.All(p=>p.Pref.Inside&&!p.Visible)&&house.Visible,"desktop summon leaves the full house intact");
            SetHidden(true);Require(!house.Visible&&!doorCard.Visible,"temporary hide includes house and roster");
            SetHidden(false);SetVisible(1,false);MoveGroup(false);
            Require(d.Visible&&c.Visible&&!f.Visible&&f.Pref.Hidden&&f.Pref.Inside&&d.Feet!=c.Feet,
                "call all preserves explicit hiding and uses separate landing points");
            SetVisible(1,true);HomeVisible(false);
            GroupMenu("全部出来").PerformClick();
            Require(f.Visible&&!f.Pref.Inside&&pets.All(Shown),"tray lets the last resident out even with house hidden");
            HomeVisible(true);state.House=new HousePosition();LocateHouse();
            CheckDoorGroup();Fresh();Draw();
        }
        ToolStripMenuItem GroupMenu(string label){
            BuildMenu();
            var sub=menu.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text.StartsWith("同居屋"));
            return sub.DropDownItems.OfType<ToolStripMenuItem>().Single(m=>m.Text==label);
        }
        void CheckDoorGroup(){
            CareFixture();Draw();
            var path=Path.Combine(testDir,"home.json");
            var before=File.ReadAllBytes(path);
            OpenDoorCard();
            var button=DoorPoint(219,250);
            Require(doorCard.SendsHome&&GroupMenu("全部回家").Enabled,"empty roster and tray offer to send everyone home");
            using(var outside=doorCard.Snapshot()){
                PressDoor(button);
                Require(!doorCard.Visible&&pets.All(p=>p.Pref.Inside&&!p.Visible)&&house.Pulsing(now)&&
                    store.Load().Pets.All(p=>p.Inside),"group button sends all residents home");
                Require(before.SequenceEqual(File.ReadAllBytes(path+".bak")),"one home save preserves the entire previous desktop");
                before=File.ReadAllBytes(path);
                OpenDoorCard();
                Require(!doorCard.SendsHome&&GroupMenu("全部出来").Enabled,"full roster and tray offer to bring everyone out");
                using(var home=doorCard.Snapshot())
                using(var canvas=Art.New(outside.Width+home.Width+60,home.Height+40))
                using(var g=Art.PenBoard(canvas)){
                    g.Clear(Color.FromArgb(240,239,251));
                    g.DrawImageUnscaled(outside,20,20);
                    g.DrawImageUnscaled(home,outside.Width+40,20);
                    canvas.Save("door-batch.png",ImageFormat.Png);
                }
                PressDoor(button);
            }
            Require(!doorCard.Visible&&pets.All(p=>Shown(p)&&p.Visible)&&pets.Select(p=>p.Feet).Distinct().Count()==3&&
                store.Load().Pets.All(p=>!p.Inside),"group button brings three residents to separate landing positions");
            Require(before.SequenceEqual(File.ReadAllBytes(path+".bak")),"one exit save preserves the entire previous household");
            var stale=GroupMenu("全部回家");
            ComeHome(pets[0]);stale.PerformClick();
            Require(pets[0].Pref.Inside&&Shown(pets[1])&&Shown(pets[2]),"stale tray action cannot reverse direction");
            OpenDoorCard();PressDoor(button);
            Require(pets.All(Shown),"mixed roster calls out only the indoor resident");
            SetVisible(2,false);
            GroupMenu("全部回家").PerformClick();
            Require(pets[0].Pref.Inside&&pets[1].Pref.Inside&&!pets[2].Pref.Inside&&pets[2].Pref.Hidden,
                "tray sends home only residents who are not hidden");
            SetVisible(0,false);GroupMenu("全部出来").PerformClick();
            OpenDoorCard();PressDoor(button);
            Require(pets[0].Pref.Inside&&pets[0].Pref.Hidden&&pets[1].Pref.Inside&&!pets[2].Pref.Inside,
                "a hidden indoor resident does not block sending the last visible one home");
            SetVisible(1,false);OpenDoorCard();PressDoor(button);
            Require(doorCard.Visible&&!GroupMenu("全部回家").Enabled&&pets.All(p=>p.Pref.Hidden),
                "when all are hidden both group controls stay disabled");
            CloseDoorCard();
            foreach(var p in pets)SetVisible(p.Id,true);
            MoveGroup(false);
            CareFixture();Stars(false);
            Require(Playing,"group return fixture starts with an active star pass");
            MoveGroup(true);
            Require(!Playing&&!star.Visible&&pets.All(p=>p.Pref.Inside&&!p.Visible&&Blank(p)),
                "going home as a group stops outdoor play without training habits");
            MoveGroup(false);
        }
        void DoorPreview(){
            using(var panel=doorCard.Snapshot())
            using(var canvas=Art.New(panel.Width+316,panel.Height+116))
            using(var g=Art.PenBoard(canvas)){
                g.Clear(Color.FromArgb(240,239,251));
                var ink=Color.FromArgb(64,57,103);
                Art.Word(g,"第一次回家",24,ink,new RectangleF(0,14,canvas.Width,40),true);
                using(var sample=new HouseLayer()){
                    g.DrawImageUnscaled(sample.ImageAt(132,false),8,66+(panel.Height-132)/2);
                    g.DrawImageUnscaled(sample.ImageAt(132,true),146,66+(panel.Height-132)/2);
                }
                g.DrawImageUnscaled(panel,289,66);
                Art.Word(g,"平时",15,ink,new RectangleF(8,canvas.Height-44,132,27),false);
                Art.Word(g,"拖到门口",15,ink,new RectangleF(146,canvas.Height-44,132,27),false);
                Art.Word(g,"悬停小屋查看室友",15,ink,new RectangleF(289,canvas.Height-44,panel.Width,27),false);
                canvas.Save("door.png",ImageFormat.Png);
            }
        }
    }
}
