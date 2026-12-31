using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckHomeBoard(){
            CareFixture();testMotion=false;
            var original=door;var feet=pets.Select(p=>p.Feet).ToArray();
            GhostMode(true);HomeVisible(false);
            var path=Path.Combine(testDir,"home.json");
            var before=File.ReadAllBytes(path);
            openHome.Set();HandleRequests();
            var first=board;
            Require(BoardVisible&&state.Ghost&&state.HouseHidden&&!house.Visible&&!state.ParlorOpen&&
                feet.SequenceEqual(pets.Select(p=>p.Feet)),"dedicated open request never summons or resets desktop flags");
            openHome.Set();HandleRequests();
            Require(board==first&&boardArt!=null&&before.SequenceEqual(File.ReadAllBytes(path)),
                "single instance repeat is idempotent and opens no second room");
            BoardCommand("close",0);
            Require(!BoardOpen&&!house.Visible&&boardArt==null&&state.Ghost,"close restores hidden villa and releases board cache");
            HomeVisible(true);GhostMode(false);StartFold(true);MoveGroup(true);OpenBoard();
            board.ClientSize=new Size(1280,800);
            DrawBoard();
            using(var shot=board.Snapshot())shot.Save("home-seated.png",ImageFormat.Png);
            Job(SourceOf(0),JobState.Running,"board-fixture");
            double began=tracks[0].Began;
            Solo(1,"eat");Solo(2,"personal");
            pets[0].Pref.Remember(LocalDay.ToString("MM/dd")+" 11:22  收到了肥鱼送来的热饭。");
            pets[1].Pref.Remember(LocalDay.ToString("MM/dd")+" 11:48  和猫猫在地毯上传了星星。");
            pets[2].Pref.Remember(LocalDay.ToString("MM/dd")+" 11:54  抱着星星，给沙发腾出半边。");
            DrawBoard();
            Require(occupants.All(pose=>pose!=null)&&!house.Visible&&state.ParlorOpen&&
                board.ClientRectangle.Contains(board.RoomBounds)&&watchFeed==null,
                "full board uses three indoor residents and does not start capture");
            using(var shot=board.Snapshot())shot.Save("home-board.png",ImageFormat.Png);
            board.SelectPet(2);DrawBoard();
            Require(board.DetailsOpen&&board.SelectedPet==2,"resident detail selection stays inside the board");
            using(var shot=board.Snapshot())shot.Save("home-detail.png",ImageFormat.Png);
            board.SelectPet(-1);board.ClientSize=new Size(800,545);
            using(var small=board.Snapshot()){
                Require(small.Width==board.ClientSize.Width&&board.ClientRectangle.Contains(board.RoomBounds),
                    "compact board fits the room and summary without cropping");
                small.Save("home-compact.png",ImageFormat.Png);
            }
            var cat=pets[2];
            var head=PickAt(cat);BoardDown(head);
            MoveHouse(new Point(head.X+28,head.Y+10));
            Require(carried==cat&&boardPointer&&cat.Pref.Inside,"same carry path is available in the main window");
            EndBoardPointer(false);
            Require(!boardPointer&&!hand.Visible&&cat.Pref.Inside&&occupants[2]!=null,
                "board capture loss returns to the same chair");
            BoardCommand("home",2);
            Require(Shown(cat)&&cat.Visible&&occupants[2]==null,"sidebar can call the selected resident outside");
            BoardCommand("home",2);
            Require(!Shown(cat)&&!cat.Visible&&occupants[2]!=null,"sidebar returns the same resident to the board");
            Require(tracks[0].Began==began,"board and room handoff preserve the existing work timeline");
            SetAway(true);Require(!board.Visible&&boardArt==null,"fullscreen suspends the main window");
            SetAway(false);
            Require(BoardVisible&&!house.Visible&&pets[0].OnDuty==JobState.Unknown&&watchFeed==null,
                "board returns with work sampling reset for privacy and no capture permission");
            board.Close();
            Require(!BoardOpen&&state.ParlorOpen&&house.Visible&&house.LooksInside&&door==original&&occupants[2]!=null,
                "closing the board restores the exact previous desktop room");
            StartFold(false);MoveGroup(false);testMotion=null;CareFixture();Draw();
        }
    }
}
