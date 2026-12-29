using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        sealed class PointerScreen {
            internal string Device;
            internal Rectangle Bounds,Area;
            internal float Scale;
            internal PointerScreen(Screen screen){
                Device=screen.DeviceName;Bounds=screen.Bounds;
                Area=screen.WorkingArea;Scale=DisplayDpi.At(screen);
            }
            internal bool Matches(Screen screen){
                return screen.DeviceName==Device&&screen.Bounds==Bounds&&
                    screen.WorkingArea==Area&&Scale==DisplayDpi.At(screen);
            }
        }
        PointerScreen[] pressDisplays;
        double checkGuard;
        float boardDownScale;
        void RememberDisplays(){
            pressDisplays=Screen.AllScreens.Select(s=>new PointerScreen(s)).ToArray();
            checkGuard=HouseTime+.16;
        }
        bool SameDisplays(){
            var current=Screen.AllScreens;
            return pressDisplays==null||pressDisplays.Length==current.Length&&
                pressDisplays.All(previous=>current.Any(previous.Matches));
        }
        bool PointerSafe(){
            return (testing||!EscapeDown()&&WatchFeed.Interactive())&&!OwnerChanged()&&SameDisplays();
        }
        bool AbortPointer(){
            if(grabbed==null&&!movingHouse&&!boardPointer)return false;
            CancelGrabs();Draw();return true;
        }
        void GuardPointer(){
            if(testing||grabbed==null&&!movingHouse||HouseTime<checkGuard)return;
            checkGuard=HouseTime+.16;
            if(!PointerSafe()){AbortPointer();CheckDisplays();}
        }
        Point BoardSill(){
            if(boardArt!=null&&parlorSpec!=null)
                return RoomPixel(parlorSpec.Sill[0],parlorSpec.Sill[1]);
            return new Point(board.Left+board.Width/2,board.Bottom);
        }
        void SetHouseTop(bool enabled){
            if(state.HouseOnTop==enabled)return;
            CancelGrabs();
            state.HouseOnTop=enabled;house.TopMost=enabled;
            if(house.IsHandleCreated)SetWindowPos(house.Handle,new IntPtr(enabled?-1:-2),0,0,0,0,0x01|0x02|0x10|0x200);
            DrawHouse();Save();
        }
        // Recover a detached window without repositioning a board spanning two screens.
        void CheckBoardDisplay(){
            if(!BoardVisible||testing||board.WindowState!=FormWindowState.Normal)return;
            var r=board.Bounds;
            var title=new Rectangle(r.Left,r.Top,r.Width,Math.Min(34,r.Height));
            if(Screen.AllScreens.Any(s=>Rectangle.Intersect(s.WorkingArea,title).Width>=72))return;
            var a=Screen.PrimaryScreen.WorkingArea;
            int w=Math.Min(r.Width,a.Width),h=Math.Min(r.Height,a.Height);
            board.MinimumSize=new Size(Math.Min(a.Width,748),Math.Min(a.Height,524));
            board.Bounds=new Rectangle(a.Left+(a.Width-w)/2,a.Top+(a.Height-h)/2,w,h);
        }
    }
}
