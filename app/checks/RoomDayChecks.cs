using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckSeatContacts(){
            // Exercise all nine character/seat pairs in the live room path.
            // Bands mark the padded tops in the 560 x 380 background.
            int[] top={300,305,277},bottom={310,317,287},skirt={21,20,23};
            int[] saved=pets.Select(SeatId).ToArray();
            int oldKey=picture.Key();
            using(var sheet=Art.New(560,3*380))
            using(var g=Art.PenBoard(sheet)){
                try{
                    for(int shift=0;shift<3;shift++){
                        foreach(var p in pets)p.Pref.Seat=(p.Id+shift)%3;
                        DrawHouse();
                        int key=picture.Key();
                        DrawHouse();
                        Require(picture.Key()==key,"repainting cannot accumulate seating offsets "+shift);
                        foreach(var p in pets){
                            int id=p.Id,place=SeatId(p);
                            int[] s=picture.Seats[id];
                            int feet=RoomSeats.Feet(s,id,occupants[id]),hip=feet-skirt[id];
                            Require(occupants[id]=="sit"&&hip>=top[place]&&hip<=bottom[place]&&feet<=337&&
                                RoomSeats.SeatAt(new PointF(s[0],s[1]),parlorSpec.Seats)==place,
                                "hips on upholstery, feet clear of reveal clip "+id+" at "+place);
                            Require(DoorHit(RoomPixel(s[0],feet-75))==id&&DoorHit(RoomPixel(s[0],feet-3))==id&&
                                DoorHit(RoomPixel(s[0],feet-(int)Math.Ceiling(art.Height(id,"sit",s[2]))-3))!=id,
                                "head and dangling shoes follow the rendered pose "+id+" at "+place);
                            Require(RoomSeats.Feet(s,id,"work_1")==RoomSeats.Feet(s,id,"work_2")&&
                                RoomSeats.Feet(s,id,"eat_1")==RoomSeats.Feet(s,id,"eat_2")&&
                                RoomSeats.Feet(s,id,"pass_right")==s[1],
                                "working, eating and passing keep their support "+id+" at "+place);
                        }
                        using(var snap=house.Snapshot())g.DrawImage(snap,new Rectangle(0,380*shift,560,380));
                    }
                }finally{
                    foreach(var p in pets)p.Pref.Seat=saved[p.Id];
                    DrawHouse();
                }
                sheet.Save("home-seats.png",ImageFormat.Png);
            }
            Require(picture.Key()==oldKey,"rotating seats restores the original room exactly");
        }
        void CheckRoomDays(){
            testMotion=false;CareFixture();
            var d=pets[0];var f=pets[1];var c=pets[2];
            foreach(var p in pets)p.Pref.Seat=p.Id;
            StartFold(true);MoveGroup(true);Draw();
            int day=picture.Key();int fixedCount=house.ParlorCompositions;
            DrawHouse();
            Require(picture.Sky==1&&fixedCount==house.ParlorCompositions,"daytime sky remains cached");
            FurniturePress(new PointF(303,330));
            Require(boardMenu.Items.Count==6,"rug offers a directed invitation for each pair");
            boardMenu.Items[0].PerformClick();
            Require(Visiting&&visit.Manual&&visit.Kind=="star","rug invite starts without a second scheduler");
            CancelVisit();
            FurniturePress(new PointF(500,295));boardMenu.Items[0].PerformClick();
            Require(d.Asleep&&!CanVisit("star",1,2),"sofa sleep prevents noisy games");
            FurniturePress(new PointF(500,295));boardMenu.Items[0].PerformClick();
            Require(!d.Asleep&&d.Life.LastNight==0,"manual wake has no night evidence");d.Stop(now);
            Require(!parlorSpec.TableBounds.Contains(160,315)&&parlorSpec.TableBounds.Contains(248,315)&&
                house.OnFurniture(new PointF(248,315)),"the front tea table and its menu moved together");
            FurniturePress(new PointF(248,315));boardMenu.Items[0].PerformClick();
            Require(d.Act=="eat","tea table feeds the selected resident");d.Stop(now);
            Job(SourceOf(0),JobState.Running,"room-table");
            DrawHouse();
            var rim=layout.Map(new PointF(118,295));
            rim.Offset(-layout.Bounds.Left,-layout.Bounds.Top);
            int wood;
            using(var bare=house.Snapshot())wood=bare.GetPixel(rim.X,rim.Y).ToArgb();
            Require(InviteInside("meal",1,0),"food can be brought to a working resident");
            now+=3.6;DrawHouse();
            using(var shot=house.Snapshot()){
                Require(house.OnFurniture(new PointF(118,295))&&shot.GetPixel(rim.X,rim.Y).ToArgb()!=wood,
                    "the served bowl visibly overlaps the opaque wooden top, ahead of its foreground mask");
                shot.Save("home-meal.png",ImageFormat.Png);
            }
            Require(picture.Frame>1&&occupants[2]=="signature_idle","room renders props and a waiting bystander");
            Require(picture.OverDesk&&picture.Seats[2][1]==parlorSpec.Seats[2][1],
                "desk meal uses the foreground layer without shifting the star-hugging bystander");
            SetAway(true);SetAway(false);
            Require(!Visiting&&d.Pref.Recent=="","fullscreen interrupts a visit before settlement");
            ResetVisitFixture();
            simulatedDay=simulatedDay.Date.AddHours(20);
            BeginVisit("star",c,d,false);now+=2.05;DrawHouse();
            using(var shot=house.Snapshot())shot.Save("home-stars.png",ImageFormat.Png);
            Require(picture.Sky==3&&picture.Key()!=day&&visit.Third==f,"night lights and a three-player rally share the room");
            CancelVisit();DrawHouse();
            using(var shot=house.Snapshot())shot.Save("home-night.png",ImageFormat.Png);
            DrawHouse();
            Require(!picture.OverDesk&&occupants[2]=="sit"&&picture.Seats[2][1]==parlorSpec.Seats[2][1]&&
                SeatId(c)==2,"plain sofa sit keeps the support point fixed");
            CheckSeatContacts();
            foreach(var p in pets)p.Start("sleep",now,0);
            DrawHouse();
            Require(occupants.All(x=>x=="sleep"),"resting poses use the same supports");
            using(var shot=house.Snapshot())shot.Save("home-rest.png",ImageFormat.Png);
            foreach(var p in pets)p.Stop(now);
            simulatedDay=simulatedDay.Date.AddHours(23);
            d.NextNight=0;
            StartFold(false);IndoorStep(d,.1);
            Require(!d.Bedtime&&d.Life.LastNight==0,"closed room cannot ask for a goodnight response");
            StartFold(true);IndoorStep(d,.1);DrawHouse();
            Require(d.Bedtime&&occupants[0]=="drowsy","visible room waits for a bedtime pat");
            StartFold(false);now+=6;IndoorStep(d,.1);
            Require(!d.Bedtime&&String.IsNullOrEmpty(d.Life.Observations),"closing the room never counts as a missed pat");
            simulatedDay=simulatedDay.AddDays(1);
            StartFold(true);IndoorStep(d,.1);DrawHouse();
            pressedPart=0;FinishPress();
            Require(!d.Bedtime&&d.Act=="goodnight"&&d.Life.Observations=="1","one real indoor bedtime response");
            now+=2;IndoorStep(d,.1);
            Require(d.Asleep,"indoor goodnight settles into rest");
            d.Stop(now);CallOutside(d);
            LiftResident(c,RoomPixel(106,305));
            Require(carrySeat==-1,"foreground desk pixels are not a drop target");
            EndMoveHouse(true);
            Require(SeatId(c)==2,"dropping on desk keeps the previous chair");
            StartFold(false);MoveGroup(false);testMotion=null;CareFixture();Draw();
        }
    }
}
