using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void TapHouse(Point at){
            HouseDown(at,MouseButtons.Left);
            EndMoveHouse(true);
        }
        void CheckFloorClearance(){
            // Inner edge of the stone lip in the room artwork. Sample the
            // leftmost and rightmost possible feet with an eight-pixel inset.
            foreach(var r in new[]{parlorSpec.Desk,parlorSpec.Table}){
                bool safe=true;
                for(int i=0;i<=30;i++){
                    double progress=i/30.0,slide=progress*progress*(3-2*progress);
                    double bottom=r[5]+r[7]+ParlorArt.TableLift((float)slide);
                    // Force both outer edges to remain on the wooden platform
                    // for every supported desktop scale, including pixel rounding.
                    foreach(double dpi in new[]{1,1.5,2}){
                        double edge=Math.Min(r[4],560-r[4]-r[6]);
                        double wood=Math.Min(357,321+.52*edge);
                        safe&=edge>=40&&Math.Round(bottom*dpi)+8*dpi<=Math.Round(wood*dpi);
                    }
                }
                Require(safe,"table feet stay inside the curved stone border through the whole slide at "+r[4]);
            }
        }
        void CheckParlor(){
            CareFixture();Draw();
            var pin=door;
            testMotion=true;
            var starAt=GoldStar();
            double limit=SystemInformation.DoubleClickTime*.001;
            Require(WithinDoubleClick(starAt,starAt,limit)&&!WithinDoubleClick(starAt,starAt,limit+.005)&&
                !WithinDoubleClick(starAt,new Point(starAt.X+SystemInformation.DoubleClickSize.Width+1,starAt.Y),.001),
                "only a second press on the same target within Windows time and distance is a double click");
            BeginMoveHouse(starAt);
            Require(house.Pressed&&house.Compress&&house.DesktopSurface==pin&&!doorCard.Visible,"instant light and eave press without moving the hit surface ");
            now+=.11;DrawHouse();
            Require(house.Pressed&&!house.Compress&&house.DesktopSurface==pin,"pressed eaves released within a tenth of a second");
            EndMoveHouse(false);
            TapHouse(starAt);
            Require(waitClick&&house.Pressed&&!Viewing&&!folding&&!doorCard.Visible,"single release leaves pending click with immediate feedback");
            now+=limit*.96;DrawHouse();
            int before=house.ParlorCompositions;
            BeginMoveHouse(starAt);now+=limit+.5;DrawHouse();
            Require(!waitClick&&!folding&&before==house.ParlorCompositions&&!Viewing,"a slow second press cancels the pending single immediately");
            EndMoveHouse(true);
            Require(BoardVisible&&!folding&&!state.ParlorOpen&&!house.Visible&&before==house.ParlorCompositions,
                "double click opens full board without painting an intermediate desktop room");
            CloseParlor();
            Require(house.DesktopSurface==pin&&!Viewing&&house.ParlorBytes==0,"leaving direct zoom goes back to the pinned villa");
            TapHouse(starAt);CancelGrabs();now+=limit+.3;DrawHouse();
            Require(!folding&&!Viewing&&!waitClick&&!house.Pressed,"interrupted pending press never opens later");
            DoorTick(door.Location);DoorTick(starAt);now+=.61;DoorTick(starAt);
            Require(doorCard.Visible,"roster remains available via hover");
            TapHouse(starAt);now+=limit+.01;DrawHouse();
            Require(folding&&!doorCard.Visible&&!store.Load().ParlorOpen&&!AcceptsDrop(starAt),"confirmed single suppresses roster and defers state commit");
            MoveGroup(true);
            Require(pets.All(Shown)&&!GroupMenu("全部回家").Enabled,"transitions reject stale tray residence commands");
            now+=.25;DrawHouse();SetAway(true);SetAway(false);
            Require(!folding&&!Viewing&&house.DesktopSurface==pin&&house.ParlorBytes==0,"fullscreen during opening returns to the villa");
            StartFold(true);before=house.Submissions;
            for(int i=0;i<720;i++){
                now+=.001;DrawHouse();
            }
            Require(!folding&&Viewing&&state.ParlorOpen&&store.Load().ParlorOpen&&
                house.Submissions-before<=20&&house.Submissions>before+10,"opening caps submissions at 30 fps and commits once when complete");
            Require(occupants.All(s=>s==null)&&house.LooksInside&&house.DesktopSurface==layout.Bounds&&
                houseArea.Contains(house.DesktopSurface)&&house.Handle!=GetForegroundWindow(),"empty room uses only indoor residents without activation");
            Require(house.Solid(Point.Subtract(layout.End,new Size(layout.Bounds.Location)))&&!house.Solid(Point.Empty),
                "star door has a hit surface and transparent corner passes through");
            if(!Runner)Require(WindowFromPoint(layout.End)==house.Handle&&WindowFromPoint(layout.Bounds.Location)!=house.Handle,
                "real expanded window accepts the threshold and passes through at transparent corners");
            using(var shot=house.Snapshot())shot.Save("parlor-empty.png",ImageFormat.Png);
            CheckFloorClearance();
            bool rejected=false;
            try{ParlorSpec.Read("{}");}catch(System.IO.InvalidDataException){rejected=true;}
            Require(rejected,"missing layers are detected before constructing a broken room");
            var doorHit=layout.Map(new PointF(374,194));
            var deskHit=layout.Map(new PointF(70,310));
            Require(AcceptsDrop(doorHit)&&AcceptsDrop(layout.Map(new PointF(360,280)))&&!AcceptsDrop(deskHit),
                "only the door and mat accept a drop in the expanded view");
            TapHouse(deskHit);now+=limit+.1;DrawHouse();
            Require(state.ParlorOpen&&!folding&&!waitClick,"furniture cannot trigger a roof action");
            var d=pets[0];HoldOver(d,doorHit);Release(true);
            Require(state.ParlorOpen&&d.Pref.Inside&&!d.Visible&&occupants[0]=="sit"&&occupants[1]==null&&occupants[2]==null,
                "drop through open door keeps room open with one resident");
            Require(DoorHit(layout.Map(new PointF(106,305)))==NoHit,"a desk in front of a resident intercepts the touch");
            var head=layout.Map(new PointF(parlorSpec.Seats[0][0],parlorSpec.Seats[0][1]-56));
            TapHouse(head);
            Require(d.Act=="pat"&&occupants[0]==d.Expression&&!waitClick&&state.ParlorOpen,"indoor touch uses a resident reaction without closing");
            CallOutside(d);
            Require(!d.Pref.Inside&&d.Visible&&occupants[0]==null,"indoor resident leaves via the same doorway");
            for(int mask=0;mask<8;mask++){
                foreach(var p in pets)if(p.Pref.Inside!=((mask&(1<<p.Id))!=0))ToggleHome(p);
                Draw();
                Require(pets.All(p=>p.Visible!=p.Pref.Inside&&p.Pref.Inside==(occupants[p.Id]!=null)),
                    "one visible copy per resident, indoor mask "+mask);
            }
            SetVisible(1,false);
            Require(occupants[1]==null&&!pets[1].Visible&&pets[1].Pref.Inside,"hidden resident retains a seat without being drawn");
            SetVisible(1,true);
            var roomSize=house.DesktopSurface.Size;
            foreach(int size in new[]{0,2,1}){
                SetSize(size);
                Require(house.DesktopSurface.Size==roomSize&&house.DesktopSurface==layout.Bounds,"room size independent of desktop size "+size);
            }
            Job(SourceOf(0),JobState.Running,"indoor-work");
            double began=tracks[0].Began;
            Solo(1,"eat");Solo(2,"personal");house.ClearEffects();DrawHouse();
            Require(occupants[0].StartsWith("work_")&&occupants[1].StartsWith("eat_")&&occupants[2]=="signature_idle",
                "live work and manual indoor actions reflect the existing timelines");
            using(var shot=house.Snapshot())shot.Save("parlor.png",ImageFormat.Png);
            ParlorPreview();
            int submitted=house.Submissions,composed=house.ParlorCompositions;
            for(int i=0;i<650;i++)DrawHouse();
            Require(submitted==house.Submissions&&composed==house.ParlorCompositions,"unchanged room skips both composition and submission");
            now+=.55;DrawHouse();
            Require(house.Submissions==submitted+1&&house.ParlorCompositions==composed+1&&tracks[0].Began==began,"changed eating frame updates without resetting work");
            var roof=layout.Map(new PointF(280,80));
            TapHouse(roof);now+=limit+.05;DrawHouse();
            Require(folding&&!opening&&state.ParlorOpen,"roof starts folding only after confirmation");
            now+=.2;DrawHouse();CancelGrabs();DrawHouse();
            Require(!folding&&state.ParlorOpen&&house.DesktopSurface==layout.Bounds&&store.Load().ParlorOpen,"cancel close restores last committed room");
            SetAway(true);Require(!house.Visible&&house.ParlorBytes==0,"fullscreen releases cached layers");
            SetAway(false);Require(house.LooksInside&&state.ParlorOpen,"restore reopens only the confirmed room");
            TapHouse(layout.Map(new PointF(ParlorArt.Zoom,ParlorArt.ControlY)));
            Require(BoardVisible&&state.ParlorOpen&&!house.Visible,"main board preserves the desktop room as return destination");
            CloseParlor();
            GhostMode(true);
            Require(!AcceptsDrop(doorHit)&&!house.Solid(new Point(100,100)),"passthrough disables room interactions");
            GhostMode(false);testMotion=false;
            TapHouse(layout.Map(new PointF(ParlorArt.Close,ParlorArt.ControlY)));
            Require(!state.ParlorOpen&&!folding&&!BoardOpen&&house.DesktopSurface==pin&&house.ParlorBytes==0&&!store.Load().ParlorOpen,
                "reduced motion returns directly to original villa and frees scaled layers");
            GroupMenu("展开小屋").PerformClick();
            Require(state.ParlorOpen&&house.LooksInside&&!folding,"menu opens directly with reduced motion");
            GroupMenu("收起客厅").PerformClick();
            Require(!Viewing&&house.DesktopSurface==pin,"menu restores pin");
            MoveGroup(false);testMotion=null;CareFixture();Draw();
            roomUnavailable=true;
            TapHouse(GoldStar());
            Require(doorCard.Visible&&!folding&&!Viewing,"unavailable parlor falls back to the usable villa roster");
            CloseDoorCard();roomUnavailable=false;
        }
        void ParlorPreview(){
            double[] moments={0,.10,.19,.28,.39,.49,.56,.65};
            using(var board=Art.New(4*400,2*300))
            using(var g=Art.PenBoard(board))
            using(var tiles=new ParlorArt(parlorSpec,layout)){
                g.Clear(Color.FromArgb(240,239,251));
                for(int i=0;i<moments.Length;i++){
                    tiles.Paint(art,occupants,false,false,moments[i],layout,house.ImageAt(door.Width,true));
                    int x=i%4*400,y=i/4*300;
                    g.DrawImage(tiles.Image,new Rectangle(x+10,y+6,380,258));
                    Art.Word(g,((int)Math.Round(moments[i]*1000))+" ms",15,LedgerPaint.Ink,new RectangleF(x,y+265,400,25),true);
                }
                board.Save("parlor-steps.png",ImageFormat.Png);
            }
        }
    }
}
