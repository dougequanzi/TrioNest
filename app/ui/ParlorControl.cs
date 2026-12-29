using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        ParlorSpec parlorSpec;
        ParlorLayout layout;
        readonly string[] occupants=new string[3];
        bool folding,opening,waitClick,secondPress,escapeHeld,roomUnavailable;
        bool? testMotion;
        bool measuringRoom;
        double foldStart,submittedAt=-1,clickStart;
        IntPtr foregroundAtPress;
        const int RoofHit=-1,ZoomHit=-2,CloseHit=-3,NoHit=-4;
        int pressedPart=NoHit;
        bool Viewing {get{return state.ParlorOpen;}}
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
        static extern bool AnimationPreference(uint action,uint size,out int enabled,uint flags);
        bool RoomMotion {get{
            if(testMotion.HasValue)return testMotion.Value;
            int enabled;
            return SystemInformation.IsMenuAnimationEnabled&&(!AnimationPreference(0x1042,0,out enabled,0)||enabled!=0);
        }}
        double HouseTime {get{return testing&&!measuringRoom?now:clock.Elapsed.TotalSeconds;}}
        bool BusyDoor {get{return movingHouse||waitClick||folding;}}
        void WakeHouse(){
            if(!testing&&!ended)timer.Interval=15;
        }
        static bool WithinDoubleClick(Point first,Point next,double elapsed){
            var size=SystemInformation.DoubleClickSize;
            return elapsed>=0&&elapsed<=SystemInformation.DoubleClickTime*.001&&
                Math.Abs(first.X-next.X)*2<=size.Width&&Math.Abs(first.Y-next.Y)*2<=size.Height;
        }
        bool OwnerChanged(){
            return !testing&&foregroundAtPress!=IntPtr.Zero&&GetForegroundWindow()!=foregroundAtPress;
        }
        void ParlorFailure(Exception e){
            AbortDoor();house.UnloadRoom();roomUnavailable=true;
            layout=null;parlorSpec=null;state.ParlorOpen=false;
            if(!testing&&!ended)tray.ShowBalloonTip(5000,"小屋仍可使用",
                "客厅素材加载失败，单击小屋可使用名单。"+e.GetType().Name,ToolTipIcon.Warning);
        }
        bool PrepareParlor(){
            if(roomUnavailable||door.IsEmpty||houseArea.IsEmpty)return false;
            try{
                if(parlorSpec==null)parlorSpec=ParlorSpec.Read(Art.Read("house/parlor.json"));
                if(layout==null)layout=new ParlorLayout(door,houseArea,houseScale,parlorSpec.Threshold);
                if(layout.Bounds.IsEmpty)return false;
                house.PrepareRoom(parlorSpec,layout,door.Width);
                return true;
            }catch(Exception ex){ParlorFailure(ex);return false;}
        }
        void AbortDoor(){
            waitClick=secondPress=folding=false;pressedPart=NoHit;
            house.Pressed=house.Compress=false;house.PressStart=-1;
            house.Target=false;waitToLeave=true;hoverStart=-1;
        }
        void InvalidateLayout(){
            AbortDoor();layout=null;
        }
        void ClearGesture(){
            if(boardPointer)EndBoardPointer(false);
            else if(movingHouse)EndMoveHouse(false);
            AbortDoor();
        }
        bool ValidEntrance(Point pt){
            return !folding&&!waitClick&&!movingHouse&&layout!=null&&parlorSpec!=null&&
                layout.Bounds.Contains(pt)&&parlorSpec.Entrance(layout.Local(pt));
        }
        int DoorHit(Point pt){
            if(!Viewing||layout==null)return RoofHit;
            var local=layout.Local(pt);
            if(ParlorArt.OnControl(local,ParlorArt.Zoom))return ZoomHit;
            if(ParlorArt.OnControl(local,ParlorArt.Close))return CloseHit;
            if(parlorSpec.Roof(local))return RoofHit;
            int id=house.ResidentAt(art,local);
            return id>=0?id:NoHit;
        }
        void HouseDown(Point pt,MouseButtons button){
            if(!DoorEnabled||grabbed!=null||folding||movingHouse)return;
            CloseDoorCard();EndHover();
            if(button==MouseButtons.Right){
                AbortDoor();DrawHouse();houseMenu.Show(pt);return;
            }
            if(button==MouseButtons.Left)BeginMoveHouse(pt);
        }
        void BeginMoveHouse(Point point){
            double time=HouseTime;
            pressedPart=DoorHit(point);
            secondPress=waitClick&&pressedPart==RoofHit&&!OwnerChanged()&&WithinDoubleClick(housePress,point,time-clickStart);
            RememberDisplays();waitClick=false;clickStart=time;foregroundAtPress=GetForegroundWindow();
            movingHouse=true;houseMoved=false;oldDoor=door;housePress=point;
            house.PressStart=time;house.Pressed=pressedPart==RoofHit;
            house.Capture=true;WakeHouse();DrawHouse();
        }
        void FinishPress(){
            int hit=pressedPart;
            pressedPart=NoHit;
            if(hit!=RoofHit){
                house.Pressed=false;waitToLeave=true;
                if(hit==CloseHit){CloseParlor();return;}
                if(hit==ZoomHit){OpenBoard();return;}
                if(hit==NoHit&&Viewing&&layout!=null)FurniturePress(layout.Local(housePress));
                if(hit>=0&&Present(pets[hit])&&pets[hit].Pref.Inside){
                    var p=pets[hit];
                    if(p.Bedtime&&IndoorNightVisible(p))AnswerIndoorNight(p);
                    else if(!InVisit(p)&&!p.Asleep&&p.Act!="eat"&&!Focused&&p.Free&&
                       (!state.LinkActivity||tracks[p.Id].Acting(now)==JobState.Unknown)){
                        p.Start("pat",now,1.15);p.Expression=p.Touch(now);
                    }else house.Flash(now);
                }
            }else if(roomUnavailable){house.Pressed=false;OpenDoorCard();}
            else if(secondPress){OpenBoard();return;}
            else{
                waitClick=true;WakeHouse();
            }
            DrawHouse();
        }
        void CloseParlor(){
            if(BoardOpen){board.Close();return;}
            if(state.ParlorOpen)StartFold(false);
        }
        void StartFold(bool open){
            if(folding||movingHouse||grabbed!=null||!HasHouse||roomUnavailable||open==state.ParlorOpen)return;
            CloseDoorCard();AbortDoor();
            foregroundAtPress=GetForegroundWindow();
            if(!PrepareParlor()){DrawHouse();return;}
            if(!open)StopIndoorWait();
            opening=open;folding=true;submittedAt=-1;
            foldStart=HouseTime-(RoomMotion?0:1);
            WakeHouse();DrawHouse();
        }
        // The stable flag is the only indoor view state in the profile. Zoom,
        // pending presses and half-open views are discarded on interruption.
        void FinishFold(){
            state.ParlorOpen=opening;folding=false;house.Pressed=false;
            Save();
        }
        bool OverParlor(Point pt){
            return house.LooksInside&&house.Visible&&house.Solid(house.PointToClient(pt))&&
                WindowFromPoint(pt)==house.Handle;
        }
        void CheckHouseInput(){
            GuardPointer();
            bool escape=EscapeDown();
            if(carried!=null){
                if(!DragSourceValid()||!Screen.AllScreens.Any(s=>s.WorkingArea==carryDisplay))CancelGrabs();
                else CarryTo(carryPoint);
            }
            if((BusyDoor&&OwnerChanged())||(escape&&!escapeHeld&&(BusyDoor||grabbed!=null))){
                CancelGrabs();DrawHouse();
            }else if(escape&&!escapeHeld&&Viewing&&DoorEnabled&&!menu.Visible&&!houseMenu.Visible&&
                     !doorCard.Visible&&OverParlor(Cursor.Position))CloseParlor();
            escapeHeld=escape;
        }
        string IndoorPose(Pet p){
            if(!p.Pref.Inside||!Present(p))return null;
            if(p.Asleep)return "sleep";
            if(p.Bedtime)return "drowsy";
            if(p.Act=="goodnight")return "happy";
            double age=Math.Max(0,now-p.Began);
            if(p.Act=="eat")return (int)(age*2.2)%2==0?"eat_1":"eat_2";
            if(p.Act=="greet")return "wave_greet";
            if(p.Act=="personal")return "signature_idle";
            if(p.Act=="pat")return p.Expression;
            if(p.Act=="work")return WorkArt.Pose(p.Id,JobState.Running,age);
            if(!Focused&&state.LinkActivity){
                var job=tracks[p.Id].Acting(now);
                if(job!=JobState.Unknown)return WorkArt.Pose(p.Id,job,Math.Max(0,now-tracks[p.Id].Began));
            }
            return "sit";
        }
        void DrawHouse(){
            if(BoardOpen){DrawBoard();return;}
            if(!HasHouse||door.IsEmpty){
                CloseDoorCard();AbortDoor();house.SuspendHouse();return;
            }
            house.Ghost=state.Ghost;
            if(state.Ghost||grabbed!=null||BusyDoor||Viewing)CloseDoorCard();
            double t=HouseTime;
            if(waitClick&&t-clickStart>SystemInformation.DoubleClickTime*.001){
                waitClick=false;house.Pressed=false;
                StartFold(!state.ParlorOpen);
                return;
            }
            if((folding||Viewing)&&PrepareParlor()){
                double phase=.65;
                if(folding){
                    if(submittedAt>=0&&t-submittedAt<1.0/30)return;
                    double elapsed=Math.Max(0,t-foldStart);
                    if(elapsed>=.65)FinishFold();
                    else phase=opening?elapsed:.65-elapsed;
                }
                if(folding||Viewing){
                    ReadRoomPicture();
                    house.PaintRoom(art,occupants,layout,false,phase,house.Target||house.Pressed||house.Pulsing(now),picture);
                    submittedAt=HouseTime;
                    return;
                }
            }
            // Use the part of the system double-click wait after the press
            // animation to prepare target-size layers without displaying them.
            if(!waitClick){house.UnloadRoom();layout=null;}
            else if(t-clickStart>.12&&house.ParlorBytes==0&&!PrepareParlor()){
                house.PaintHouse(door,now);OpenDoorCard();return;
            }
            house.Compress=house.Pressed&&RoomMotion&&t-house.PressStart<.10;
            house.PaintHouse(door,now);
        }
    }
}
