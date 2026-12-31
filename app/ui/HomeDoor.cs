using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        readonly HouseLayer house=new HouseLayer();
        readonly DoorCard doorCard=new DoorCard();
        readonly ContextMenuStrip houseMenu=new ContextMenuStrip();
        Rectangle door,houseArea,oldDoor;
        float houseScale;
        Point beforeDrag,dropPointer,housePress;
        bool movingHouse,houseMoved,waitToLeave;
        double hoverStart=-1,leaveAt=-1,nextCard;
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        void HighlightDoor(Point pt){
            bool over=AcceptsDrop(pt);
            if(house.Target==over)return;
            house.Target=over;
            DrawHouse();
            // The pet owns capture. Show the lit doorway above the larger sprite,
            // without activating the house or taking mouse capture away from her.
            if(over&&!BoardOpen&&state.HouseOnTop)SetWindowPos(house.Handle,new IntPtr(-1),0,0,0,0,0x01|0x02|0x10|0x200);
        }
        static bool EscapeDown(){return GetAsyncKeyState((int)Keys.Escape)<0;}
        bool HasHouse {get{return !BoardOpen&&!state.Hidden&&!state.HouseHidden&&!away;}}
        bool DoorEnabled {get{return HasHouse&&!state.Ghost&&!movingHouse;}}
        void InitHouse(){
            house.TopMost=state.HouseOnTop;
            LocateHouse();
            houseMenu.ShowImageMargin=false;houseMenu.ShowCheckMargin=true;
            houseMenu.Font=new Font("Microsoft YaHei UI",9.5f);
            houseMenu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                while(houseMenu.Items.Count>0)houseMenu.Items[0].Dispose();
                AddHomeMenu(houseMenu.Items);e.Cancel=false;
            };
            house.MouseDown+=delegate(object sender,MouseEventArgs e){
                HouseDown(Cursor.Position,e.Button);
            };
            house.MouseMove+=delegate{if(movingHouse)MoveHouse(Cursor.Position);};
            house.MouseUp+=delegate(object sender,MouseEventArgs e){
                if(!movingHouse||e.Button!=MouseButtons.Left)return;
                MoveHouse(Cursor.Position);EndMoveHouse(PointerSafe());
            };
            house.MouseCaptureChanged+=delegate{if(movingHouse&&!house.Capture)EndMoveHouse(false);};
            doorCard.Chosen=delegate(int choice){
                CloseDoorCard();
                if(!DoorEnabled||grabbed!=null)return;
                if(choice==DoorCard.All)MoveGroup(doorCard.SendsHome);
                else if(choice>=0&&choice<pets.Length)ToggleHome(pets[choice]);
            };
        }
        void LocateHouse(){
            var screen=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==state.House.Device)??Screen.PrimaryScreen;
            var prior=door;var area=houseArea;float scale=houseScale;
            houseArea=screen.WorkingArea;houseScale=DisplayDpi.At(screen);
            door=state.House.Resolve(houseArea,(int)Math.Round(88*houseScale));
            if(prior!=door||area!=houseArea||scale!=houseScale)InvalidateLayout();
        }
        bool AcceptsDrop(Point pt){
            if(BoardVisible)return !away&&!state.Ghost&&!state.Hidden&&boardArt!=null&&
                !BusyDoor&&RoomRectangle.Contains(pt)&&parlorSpec.Entrance(RoomLocal(pt))&&
                (testing||WindowFromPoint(pt)==board.Handle);
            if(!DoorEnabled||!house.Visible||folding||waitClick)return false;
            if(!testing&&(!state.HouseOnTop||grabbed!=null)&&WindowFromPoint(pt)!=house.Handle)return false;
            if(Viewing)return ValidEntrance(pt);
            return door.Contains(pt)&&house.Solid(new Point(pt.X-door.X,pt.Y-door.Y));
        }
        void MoveHouse(Point point){
            int dx=point.X-housePress.X,dy=point.Y-housePress.Y;
            if(!houseMoved&&Math.Abs(dx)+Math.Abs(dy)<5*(boardPointer?boardDownScale:houseScale))return;
            houseMoved=true;house.Pressed=false;
            if((Viewing||boardPointer)&&pressedPart>=0){CarryTo(point);return;}
            if(Viewing||pressedPart!=RoofHit)return;
            layout=null;
            var screen=Screen.FromPoint(point);houseArea=screen.WorkingArea;
            houseScale=DisplayDpi.At(screen);
            int edge=Math.Min(Math.Min(houseArea.Width,houseArea.Height),(int)Math.Round(88*houseScale));
            var grip=DisplayDpi.Grip(point,housePress,oldDoor.Location,oldDoor.Width,edge);
            door=new Rectangle(Math.Max(houseArea.Left,Math.Min(grip.X,houseArea.Right-edge)),
                Math.Max(houseArea.Top,Math.Min(grip.Y,houseArea.Bottom-edge)),edge,edge);
            DrawHouse();
        }
        void EndMoveHouse(bool commit){
            if(!movingHouse)return;
            movingHouse=false;house.Capture=false;
            if(carried!=null){
                EndCarry(commit);houseMoved=false;AbortDoor();return;
            }
            if(!commit||houseMoved||!DoorEnabled){
                pressedPart=NoHit;waitToLeave=true;
            }
            if(commit&&houseMoved&&!Viewing){
                var display=Screen.FromRectangle(door);
                if(display.WorkingArea==houseArea){
                    state.House.Pin(display.DeviceName,houseArea,door);Save();
                }
            }
            if(houseMoved&&!Viewing)LocateHouse();
            bool clicked=commit&&!houseMoved&&DoorEnabled;
            houseMoved=false;
            if(clicked)FinishPress();
            else{AbortDoor();DrawHouse();}
        }
        void CancelGrabs(){ClearGesture();Release(false);}
        static bool DragScreenValid(Pet p){
            return Screen.AllScreens.Any(s=>s.WorkingArea==p.WorkArea);
        }
        void RestoreBeforeDrag(Pet p){
            var display=Screen.AllScreens.FirstOrDefault(s=>s.Bounds.Contains(beforeDrag))??Screen.PrimaryScreen;
            MeasurePet(p,display);
            p.Place(beforeDrag.X,beforeDrag.Y,p.WorkArea,p.BodyHeight,false);
            p.SettleAfter=-1;
        }
        void ToggleHome(Pet p){if(p.Pref.Inside)CallOutside(p);else ComeHome(p);}
        bool SendGroupHome {get{return !pets.Any(p=>Present(p)&&p.Pref.Inside);}}
        void MoveGroup(bool inside){
            // A menu may have been open while the group changed. Never reverse a pending click.
            if(inside==SendGroupHome)MoveResidents(null,inside);
        }
        void ComeHome(Pet p){MoveResidents(p,true);}
        void CallOutside(Pet p){MoveResidents(p,false);}
        void MoveResidents(Pet only,bool inside){
            if(away||grabbed!=null||BusyDoor)return;
            var group=pets.Where(p=>(only==null||p==only)&&Present(p)&&!p.Held&&p.Pref.Inside!=inside).ToArray();
            if(group.Length==0)return;
            if(group.Any(InVisit))CancelVisit();
            CloseDoorCard();EndHover();
            if(inside&&(players==null||group.Any(p=>players.Contains(p)||speaker==p.Id)))CancelScene();
            foreach(var p in group){
                HoldTravel(p);
                if(inside)EnterHouse(p);
                else ExitHouse(p); // Subsequent exits see earlier landing positions.
            }
            // Leaving the pointer over the door after a drop is not a hover request.
            waitToLeave=true;
            if(HasHouse||BoardVisible)house.Flash(now);
            Save();Draw();
        }
        void EnterHouse(Pet p){
            int seat=ChooseSeat(p);
            if(seat<0)return;
            p.Pref.Seat=seat;
            LeaveInvite(p.Id,redraw:false);
            p.Stop(now);p.ClearWatching();p.WantsPlay=0;
            p.Pref.Inside=true;p.OnDuty=JobState.Unknown;tracks[p.Id].HasCue=false;
            shifts[p.Id].Reset();p.Hide();
        }
        void ExitHouse(Pet p){
            // When the user hides the house the tray still provides a safe exit.
            var display=BoardVisible?Screen.FromPoint(BoardSill()):HasHouse?Screen.FromRectangle(door):SavedMonitor(p.Pref);
            MeasurePet(p,display);
            var place=HasHouse||BoardVisible?FindExit(p):SavedFeet(p.Pref,p.WorkArea,p.ScaleFactor);
            p.Place(place.X,place.Y,p.WorkArea,p.BodyHeight,true);
            p.Pref.Inside=false;p.Stop(now);p.WantsPlay=0;
            if(!Focused&&tracks[p.Id].Acting(now)==JobState.Unknown)p.Start("greet",now,1.1);
        }
        // Look near the doorstep first, then extend along rows within the work area.
        // Score a clamped position, not a nominal one outside a corner of the screen.
        Point FindExit(Pet p){
            int h=p.BodyHeight;
            var a=p.WorkArea;
            var obstacle=BoardVisible?board.Bounds:Viewing&&layout!=null?layout.Bounds:door;
            var step=BoardVisible?BoardSill():Viewing&&layout!=null?layout.End:new Point(door.Left+door.Width/2,door.Top+(int)(door.Height*HouseLayer.SillY));
            Point best=step;
            double bestCost=double.MaxValue;
            int rows=3+obstacle.Height/h,columns=4+obstacle.Width/h;
            for(int row=-rows;row<=rows;row++){
                for(int col=-columns;col<=columns;col++){
                    int x=step.X+Math.Sign(col)*(door.Width/2+(int)((Math.Abs(col)-.5)*h*1.23)+3);
                    int y=step.Y+(int)(row*h*1.17);
                    int side=(int)Math.Ceiling(h*Pet.HalfSpan);
                    x=Math.Max(a.Left+side,Math.Min(a.Right-side,x));
                    y=Math.Max(a.Top+(int)Math.Ceiling(h*1.11)+2,Math.Min(a.Bottom-4,y));
                    var body=new Rectangle(x-side,y-(int)(1.1*h),side*2,(int)(1.1*h)+2);
                    double cost=(double)(x-step.X)*(x-step.X)+(double)(y-step.Y)*(y-step.Y);
                    if(body.IntersectsWith(obstacle))cost+=1e11;
                    foreach(var other in pets){
                        if(other==p||!Shown(other))continue;
                        var ft=other.DisplayFeet;int oh=other.BodyHeight;
                        if(body.IntersectsWith(new Rectangle(ft.X-(int)(oh*Pet.HalfSpan),ft.Y-oh,(int)(1.22*oh),oh)))cost+=1e10;
                    }
                    if(cost<bestCost){bestCost=cost;best=new Point(x,y);}
                }
            }
            return best;
        }
        string InsideMood(Pet p){
            if(InVisit(p)&&!(p==visit.To&&visit.Working))return visit.Kind=="star"?"传星星":visit.Kind=="care"?"陪伴中":visit.From==p?"送饭":"接饭";
            if(p.Bedtime)return "等晚安";
            if(p.Asleep)return "睡觉";
            if(p.Act=="eat")return "吃饭";
            if(p.Act=="greet")return "打招呼";
            if(p.Act=="personal")return Gallery.Signature[p.Id];
            if(p.Act=="sit")return "坐一会儿";
            if(p.Act=="work")return "陪你工作";
            if(Focused)return "安静休息";
            var job=state.LinkActivity?tracks[p.Id].Acting(now):JobState.Unknown;
            return job==JobState.Unknown?"休息中":WorkArt.Label(job);
        }
        void CloseDoorCard(){
            if(doorCard.Visible){doorCard.Hide();waitToLeave=true;}
            hoverStart=leaveAt=-1;
        }
        void OpenDoorCard(){
            if(!DoorEnabled||grabbed!=null||BusyDoor||Viewing)return;
            leaveAt=-1;waitToLeave=false;nextCard=now+.5;
            doorCard.RefreshAt(art,door,houseArea,houseScale,
                pets.Select(p=>Present(p)?(p.Pref.Inside?InsideMood(p):Mood(p.Id)):"已隐藏").ToArray(),
                pets.Select(p=>p.Pref.Inside).ToArray(),pets.Select(Present).ToArray(),SendGroupHome);
        }
        void DoorTick(Point pt){
            if(!DoorEnabled||BusyDoor||Viewing||grabbed!=null||menu.Visible||houseMenu.Visible){
                CloseDoorCard();return;
            }
            bool near=AcceptsDrop(pt)&&(testing||WindowFromPoint(pt)==house.Handle);
            if(!near){waitToLeave=false;hoverStart=-1;}
            if(doorCard.Visible){
                if(!testing&&EscapeDown()){CloseDoorCard();return;}
                if(near||doorCard.DesktopSurface.Contains(pt))leaveAt=-1;
                else if(leaveAt<0)leaveAt=now+.5;
                else if(now>=leaveAt){CloseDoorCard();return;}
                if(now>=nextCard){
                    double end=leaveAt;OpenDoorCard();leaveAt=end;
                }
            }else if(near&&!waitToLeave&&!Focused&&!tip.Visible){
                if(hoverStart<0)hoverStart=now;
                if(now-hoverStart>=.6)OpenDoorCard();
            }
        }
        void HomeVisible(bool show){
            CancelGrabs();state.HouseHidden=!show;CloseDoorCard();
            DrawHouse();Save();
        }
        void MoveHomeHere(){
            CancelGrabs();CloseDoorCard();
            var display=Screen.FromPoint(Cursor.Position);
            state.House=new HousePosition{Device=display.DeviceName};
            state.HouseHidden=false;LocateHouse();DrawHouse();Save();
        }
        void MenuParlor(){
            if(state.Hidden||away||folding||grabbed!=null||BoardOpen)return;
            if(state.HouseHidden)HomeVisible(true);
            if(Viewing)CloseParlor();else StartFold(true);
        }
        void AddHomeMenu(ToolStripItemCollection list){
            Item(list,"打开同居屋",OpenBoard,false,!away&&!movingHouse&&grabbed==null);
            Item(list,"回家的路…",OpenRoutes,false,!away&&!BusyDoor&&grabbed==null);
            if(!roomUnavailable&&!BoardOpen){
                bool ready=!away&&!state.Hidden&&!folding&&!movingHouse&&grabbed==null;
                Item(list,Viewing?"收起客厅":"展开小屋",MenuParlor,false,ready);
            }
            list.Add(new ToolStripSeparator());
            foreach(var p in pets){
                string text=Art.Names[p.Id]+(p.Pref.Inside?"    在家    /    叫她出来":"    桌面    /    回家");
                if(p.Pref.Hidden)text=Art.Names[p.Id]+"    已隐藏";
                Item(list,text,()=>ToggleHome(p),false,Present(p)&&!away&&!BusyDoor);
            }
            if(pets.Count(RoomAvailable)>=2)
                IndoorItems(Item(list,"室友互动",null).DropDownItems,current,"");
            bool inside=SendGroupHome;
            Item(list,DoorCard.GroupLabel(inside),()=>MoveGroup(inside),false,
                !away&&!BusyDoor&&grabbed==null&&pets.Any(Present));
            list.Add(new ToolStripSeparator());
            Item(list,state.HouseHidden?"显示小屋":"隐藏小屋",()=>HomeVisible(state.HouseHidden));
            Item(list,"小屋置顶",()=>SetHouseTop(!state.HouseOnTop),state.HouseOnTop);
            Item(list,"把小屋移到当前屏幕",MoveHomeHere);
        }
    }
}
