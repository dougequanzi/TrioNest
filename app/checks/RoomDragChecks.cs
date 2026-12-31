using System;
using System.Drawing;
using System.Linq;
using System.IO;

namespace Nest {
    internal sealed partial class Room {
        Point PickAt(Pet p){
            var s=parlorSpec.Seats[SeatId(p)];
            return RoomPixel(s[0],RoomSeats.Feet(s,p.Id,IndoorPose(p))-70);
        }
        void LiftResident(Pet p,Point pt){
            var start=PickAt(p);
            var s=picture.Seats[p.Id];
            var feet=RoomPixel(s[0],RoomSeats.Feet(s,p.Id,occupants[p.Id]));
            BeginMoveHouse(start);
            MoveHouse(pt);
            Require(carryFrom==feet,"carry starts at the displayed feet "+p.Id);
            Require(carried==p&&hand.Visible&&!p.Visible&&occupants[p.Id]==null&&p.Pref.Inside,
                "one drag image with old seat reserved for "+p.Id);
        }
        void CheckRoomDrag(){
            CareFixture();testMotion=false;
            foreach(var p in pets)p.Pref.Seat=-1;
            StartFold(true);MoveGroup(true);
            var cat=pets[2];var dragon=pets[0];var fish=pets[1];
            var path=Path.Combine(testDir,"home.json");
            Point other=PickAt(dragon);
            var saved=File.ReadAllBytes(path);
            LiftResident(cat,other);
            Require(picture.Blocked&&carrySeat==0,"occupied desk rejects a second resident");
            EndMoveHouse(true);
            Require(cat.Pref.Seat==2&&cat.Pref.Inside&&!hand.Visible&&saved.SequenceEqual(File.ReadAllBytes(path)),
                "seat conflict returns without changing stable profile");
            CallOutside(dragon);
            LiftResident(cat,other);EndMoveHouse(true);
            Require(SeatId(cat)==0&&store.Load().Pets[2].Seat==0&&DoorHit(PickAt(cat))==cat.Id,
                "manual seat preference survives reload and controls follow the new resident");
            Require(picture.Seats[2][1]==parlorSpec.Seats[0][1],"desk support replaces the sofa when the cat changes seats");
            ComeHome(dragon);
            Require(pets.Select(SeatId).Distinct().Count()==3&&SeatId(dragon)==2,
                "returning resident never steals an occupied chair");
            var leg=RoomPixel(54,310);
            LiftResident(cat,leg);EndMoveHouse(true);
            Require(cat.Pref.Seat==0&&cat.Pref.Inside,"dropping on non-seat furniture preserves the reserved seat");
            var outside=new Point(houseArea.Left+houseArea.Width/5,houseArea.Bottom-houseArea.Height/5);
            if(layout.Bounds.Contains(outside))outside=new Point(houseArea.Left+1,houseArea.Top+2);
            saved=File.ReadAllBytes(path);
            testMotion=true;
            LiftResident(fish,outside);now+=.075;CarryTo(outside);
            var height=heldScale.At(now);MoveHouse(PickAt(fish));
            Require(heldScale.At(now)==height,"reversal starts at current height");
            EndMoveHouse(false);
            Require(fish.Pref.Inside&&!hand.Visible&&!marker.Visible&&saved.SequenceEqual(File.ReadAllBytes(path)),
                "canceled carry restores original slot and does not save");
            LiftResident(fish,outside);SetAway(true);
            Require(carried==null&&!marker.Visible&&!hand.Visible&&!movingHouse&&fish.Pref.Inside,
                "fullscreen cancels a room drag and releases capture");
            SetAway(false);
            foreach(int size in new[]{0,2,1}){
                SetSize(size);
                var at=PickAt(cat);var old=cat.Pref.Seat;
                LiftResident(cat,outside);
                Require(marker.Visible&&carryOutside,"outside pointer shows landing guide");
                var spot=marker.Last;
                EndMoveHouse(true);
                Require(!cat.Pref.Inside&&cat.Visible&&cat.Feet==spot&&cat.Area.Contains(cat.Feet)&&
                    cat.SettleAfter<0&&Blank(cat)&&!store.Load().Pets[2].Inside,"early release settles at the preview without learning "+size);
                now+=.16;Draw();
                Require(ShownHeight(cat)==DisplayDpi.Body(sizes[size],cat.ScaleFactor,cat.WorkArea),"returns at chosen desktop size "+size);
                ComeHome(cat);
                Require(PickAt(cat)==at&&SeatId(cat)==old&&cat.Pref.Inside&&!cat.Visible,"remembered seat on return "+size);
            }
            var rows=new[]{new Member{Inside=true,Seat=0},new Member{Inside=true,Seat=0},new Member{Inside=true,Seat=37}};
            RoomSeats.Repair(rows);
            Require(rows.Select(m=>m.Seat).Distinct().Count()==3&&rows.All(m=>m.Inside&&RoomSeats.Valid(m.Seat)),
                "conflicting and missing seats are repaired without losing residents");
            var scale=new GripScale();scale.Reset(138);
            scale.Aim(276,10,true);int half=scale.Aim(98,10.075,true);
            Require(Math.Abs(half-207)<=1&&scale.At(10.24)==98&&
                DisplayDpi.Grip(new Point(-30,90),new Point(200,200),new Point(210,260),138,276)==new Point(-10,210),
                "mixed scale reversal and grip offsets survive a negative screen");
            testMotion=false;StartFold(false);MoveGroup(false);
            foreach(var p in pets)p.Pref.Seat=-1;
            testMotion=null;CareFixture();Draw();
        }
    }
}
