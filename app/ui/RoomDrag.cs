using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed class CarryLayer:Layer {
        Bitmap tile;
        int previousId=-1,lastH;
        Point last;
        internal CarryLayer():base(true){Ghost=true;Text="抱起室友";}
        internal void Follow(Art art,int id,Point feet,int height){
            bool change=height!=lastH||previousId!=id;
            if(change){
                if(tile!=null)tile.Dispose();
                lastH=height;previousId=id;
                tile=Art.New((int)(height*1.6)+4,(int)(height*1.4)+5);
                using(var g=Art.PenBoard(tile))art.Draw(g,id,"drag",tile.Width*.5f,tile.Height-height*.13f,height);
            }
            if(!change&&Visible&&feet==last)return;
            last=feet;Present(tile,feet.X-tile.Width/2,feet.Y-tile.Height+(int)(height*.13f));
            if(!Visible)Show();
        }
        internal void Clear(){
            if(Visible)Hide();
            if(tile!=null){tile.Dispose();tile=null;}
            ReleaseSurface();previousId=-1;
        }
        protected override void Dispose(bool disposing){if(disposing)Clear();base.Dispose(disposing);}
    }

    internal sealed partial class Room {
        readonly CarryLayer hand=new CarryLayer();
        readonly GripScale heldScale=new GripScale();
        readonly GripScale[] releaseScale={new GripScale(),new GripScale(),new GripScale()};
        readonly double[] finishAt={-1,-1,-1};
        Pet carried;
        int carrySeat=-1,carryHeight;
        Point carryFrom,carryPoint,carryFeet;
        Rectangle carryDisplay,carrySource;
        bool carryOutside;
        Rectangle RoomRectangle {get{return BoardVisible?board.RectangleToScreen(board.RoomBounds):layout==null?Rectangle.Empty:layout.Bounds;}}
        PointF RoomLocal(Point pt){
            var rect=RoomRectangle;
            return new PointF((pt.X-rect.Left)*560f/Math.Max(1,rect.Width),(pt.Y-rect.Top)*380f/Math.Max(1,rect.Height));
        }
        Point RoomPixel(int x,int y){
            var rect=RoomRectangle;
            return new Point(rect.Left+(int)Math.Round(x*rect.Width/560.0),rect.Top+(int)Math.Round(y*rect.Height/380.0));
        }
        bool OnRoom(Point point){return BoardVisible?board.Bounds.Contains(point):house.Solid(house.PointToClient(point));}
        bool CarryAllowed(Pet p){
            return RoomOnScreen&&RoomAvailable(p)&&!roomUnavailable&&!state.Hidden;
        }
        void CarryTo(Point pt){
            if(carried==null){
                if(pressedPart<0||pressedPart>=3)return;
                var p=pets[pressedPart];
                if(!CarryAllowed(p))return;
                carried=p;carrySource=RoomRectangle;
                var seat=picture.Seats[p.Id];
                carryHeight=Math.Max(1,(int)Math.Round(seat[2]*carrySource.Width/560.0));
                carryFrom=RoomPixel(seat[0],RoomSeats.Feet(seat,p.Id,occupants[p.Id]));
                if(InVisit(p))CancelVisit();
                if(p.Bedtime)p.Stop(now);
                heldScale.Reset(carryHeight);
                carrySeat=-1;
                DrawHouse();
            }
            var display=Screen.FromPoint(pt);
            carryPoint=pt;carryDisplay=display.WorkingArea;
            var local=RoomLocal(pt);
            bool outside=!OnRoom(pt);
            bool crossing=outside||parlorSpec.Entrance(local);
            bool blocked=!outside&&(BoardVisible?boardArt.OnFurniture(local):house.OnFurniture(local));
            int next=outside||blocked?-1:RoomSeats.SeatAt(local,parlorSpec.Seats);
            if(carrySeat!=next){carrySeat=next;DrawHouse();}
            carryOutside=outside&&display.WorkingArea.Contains(pt);
            int desk=DisplayDpi.Body(sizes[state.SizeIndex],DisplayDpi.At(display),carryDisplay);
            int height=heldScale.Aim(crossing?desk:carryHeight,HouseTime,RoomMotion);
            carryFeet=DisplayDpi.Grip(pt,housePress,carryFrom,carryHeight,height);
            if(carryOutside){
                var target=DisplayDpi.Grip(pt,housePress,carryFrom,carryHeight,desk);
                Point foot=Pet.Landing(target.X,target.Y,carryDisplay,desk);
                if(!marker.Visible||marker.Last!=foot)marker.Place(foot,desk);
            }else marker.Clear();
            if(carried!=null)hand.Follow(art,carried.Id,carryFeet,height);
        }
        readonly FootMarker marker=new FootMarker();
        void EndCarry(bool commit){
            var p=carried;
            if(p==null)return;
            int target=carrySeat;
            carried=null;carrySeat=-1;hand.Clear();marker.Clear();
            bool valid=commit&&CarryAllowed(p)&&RoomRectangle==carrySource&&
                Screen.AllScreens.Any(s=>s.WorkingArea==carryDisplay)&&DragSourceValid();
            if(valid&&carryOutside){
                var screen=Screen.FromPoint(carryPoint);
                if(screen.WorkingArea==carryDisplay&&carryDisplay.Contains(carryPoint)){
                    MeasurePet(p,screen);
                    var feet=DisplayDpi.Grip(carryPoint,housePress,carryFrom,carryHeight,p.BodyHeight);
                    p.Place(feet.X,feet.Y,p.WorkArea,p.BodyHeight,true);
                    p.Pref.Inside=false;p.Stop(now);p.WantsPlay=0;p.Next=now+14;
                    if(!Focused&&tracks[p.Id].Acting(now)==JobState.Unknown)p.Start("greet",now,1.1);
                    releaseScale[p.Id].Reset(heldScale.At(HouseTime));
                    releaseScale[p.Id].Aim(p.BodyHeight,HouseTime,RoomMotion);
                    finishAt[p.Id]=HouseTime+GripScale.Duration;
                    HoldTravel(p);house.Flash(now);Save();
                }
            }else if(valid&&SeatFree(target,p)&&target!=SeatId(p)){
                p.Pref.Seat=target;HoldTravel(p);Save();
            }
            Draw();
        }
        bool DragSourceValid(){
            return BoardVisible?Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(RoomRectangle)):Screen.AllScreens.Any(s=>s.WorkingArea==houseArea&&s.WorkingArea.Contains(door));
        }
        bool ChangingSize {get{return finishAt.Any(t=>t>HouseTime);}}
        int ShownHeight(Pet p){
            if(trip!=null&&trip.Who==p&&p.Act=="journey")return trip.DrawHeight;
            return finishAt[p.Id]>HouseTime&&!p.Held?releaseScale[p.Id].At(HouseTime):p.BodyHeight;
        }
    }
    internal sealed class FootMarker:Layer {
        internal Point Last;
        Bitmap ring;
        internal FootMarker():base(true){Ghost=true;Text="落脚点";}
        internal void Place(Point feet,int h){
            int width=Math.Max(32,(int)(h*.76)),height=Math.Max(8,width/6);
            if(ring==null||ring.Width!=width){
                if(ring!=null)ring.Dispose();
                ring=Art.New(width,height);
                using(var g=Art.PenBoard(ring))
                using(var fill=new SolidBrush(Color.FromArgb(125,106,89,184)))
                using(var rim=new Pen(Color.FromArgb(230,255,250,224),Math.Max(1,width/60f))){
                    g.FillEllipse(fill,2,2,width-5,height-5);g.DrawEllipse(rim,2,2,width-5,height-5);
                }
            }
            Present(ring,feet.X-width/2,feet.Y-height+3);
            Last=feet;if(!Visible)Show();
        }
        internal void Clear(){
            if(Visible)Hide();
            ReleaseSurface();
            if(ring!=null){ring.Dispose();ring=null;}
        }
        protected override void Dispose(bool disposing){if(disposing)Clear();base.Dispose(disposing);}
    }
}
