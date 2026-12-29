using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckHouseGuard(){
            CareFixture();testMotion=false;
            var m=new Member{X=-800,Y=450};
            var left=new Rectangle(-1600,0,1601,901);
            var large=new Rectangle(0,-300,3201,1801);
            Require(SavedFeet(m,left,1)==new Point(-800,450),"absolute coordinates remain valid before migration");
            m.Desktop.Pin("test-left",left,new Rectangle(-800,450,1,1));
            Require(SavedFeet(m,large,2)==new Point(1600,600)&&SavedMonitor(m).Primary,
                "relative feet survive a resolution change and resolve to primary after unplugging");
            m.Desktop.Pin("test-left",left,new Rectangle(-800,897,1,1));
            Require(SavedFeet(m,large,2).Y==large.Bottom-8,"taskbar offset follows new DPI");
            Save();
            var saved=store.Load().Pets[0];
            Require(saved.Desktop.Device!=""&&saved.Desktop.X.HasValue&&saved.Desktop.Y.HasValue,
                "per-resident screen and foot fractions survive a real profile round trip");
            Require(state.HouseOnTop&&house.TopMost,"villa defaults to always on top");
            SetHouseTop(false);
            Require(!store.Load().HouseOnTop&&!house.TopMost&&pets[0].TopMost,
                "house z order can be saved without changing the residents");
            SetHouseTop(true);
            RememberDisplays();
            Require(SameDisplays(),"stable monitors keep current gesture");
            pressDisplays[0].Scale+=.5f;
            Require(!SameDisplays()&&!PointerSafe(),"live DPI change cancels a pending drop");
            RememberDisplays();pressDisplays[0].Area=Rectangle.Empty;
            Require(!PointerSafe(),"removed work area blocks an in-flight commit");
            RememberDisplays();pressDisplays=new PointerScreen[0];
            Require(!PointerSafe(),"display detach or addition invalidates captured geometry");
            RememberDisplays();
            StartFold(true);MoveGroup(true);
            var p=pets[0];var chair=SeatId(p);
            LiftResident(p,RoomPixel(311,272));
            pressDisplays[0].Device="disconnected";
            EndMoveHouse(PointerSafe());RememberDisplays();
            Require(p.Pref.Inside&&SeatId(p)==chair&&!hand.Visible&&!marker.Visible&&!house.Capture,
                "a changed monitor restores the chair and releases both overlays");
            OpenBoard();
            Require(BoardSill()==RoomPixel(374,268),"main window uses the star door as monitor origin");
            Point start=PickAt(p);BoardDown(start);
            MoveHouse(new Point(start.X+41,start.Y));
            Require(board.CancelPointer()&&BoardVisible&&p.Pref.Inside&&!boardPointer&&carried==null,
                "Escape cancels a board grab before it can close the window");
            board.WindowState=FormWindowState.Minimized;
            SetAway(true);SetAway(false);
            Require(BoardOpen&&board.Visible&&!BoardVisible&&boardArt==null&&!reopenBoard,
                "minimized board keeps its taskbar entry through fullscreen suppression");
            OpenBoard();Require(BoardVisible&&boardArt!=null,"explicit request restores a minimized board");
            board.Close();StartFold(false);MoveGroup(false);
            testMotion=null;CareFixture();Draw();
        }
    }
}
