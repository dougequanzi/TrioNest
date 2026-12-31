using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // Only one resident uses the threshold at a time. Feet and the saved anchor
        // stay at the last committed location. JourneyFeet only drives rendering.
        sealed class Trip {
            internal Pet Who;
            internal bool Home,Expanded;
            internal Point Start,End,Door;
            internal double Began,Duration,CheckAt;
            internal int Height,DoorHeight,DrawHeight;
        }
        Trip trip;
        double nextTravel=8;
        readonly double[] nextHint=new double[3];
        int nextTraveler;
        static readonly string[] hints={"小蓝云也困了，想回窝啦。","给大家留盏灯，好不好？","沙发在叫我了，喵。"};
        DateTime TravelUtc {get{return testing?LocalDay.ToUniversalTime():DateTime.UtcNow;}}
        void HoldTravel(Pet p){
            p.Pref.Travel.HoldUntil=TravelUtc.AddMinutes(15).Ticks;
        }
        bool Overtime(Pet p){
            var t=tracks[p.Id];
            return state.LinkActivity&&p.Pref.Travel.Overtime&&t.Acting(now)==JobState.Running&&now-t.Began>=1200;
        }
        bool TravelDue(Pet p,DateTime local,bool home){
            var plan=p.Pref.Travel;
            return plan.Due(!home,local,p.Life.Energy,Overtime(p))&&
                (plan.Mode!=HomePlan.Hint||now>=nextHint[p.Id]);
        }
        string TravelBlock(Pet p,bool home,bool underway){
            if(!Present(p))return "已隐藏";
            if(Focused||away||state.Ghost)return "暂时免打扰";
            if(watchOpening||watchInvited!=null&&watchInvited[p.Id]||Watching(p))return "留在陪看席";
            if(p.Pref.Travel.Held(TravelUtc))return "听从刚才的安排";
            if(!CanMove(p))return p.Pref.Pinned?"位置已固定":"自由散步已关";
            if(state.LinkActivity&&SourceOf(p.Id)>=0&&tracks[p.Id].Signal==ActivityHub.Starting)return "读取工作状态";
            if(!OffDuty(p)&&!(home&&p.Pref.Travel.Mode>=HomePlan.Tired&&Overtime(p)))return "等工作结束";
            if(scene!=null||speaker>=0||InVisit(p)||InStudio||grabbed!=null||carried!=null||p.Held||
                menu.Visible||houseMenu.Visible||boardMenu.Visible||doorCard.Visible||BusyDoor||
                hovered==p&&tip.Visible||ChangingSize)return "等互动结束";
            if(p.Asleep)return "等她醒来";
            if((underway?p.Act!="journey":!p.Free)||p.Life.Urgent||p.SettleAfter>=0||now<p.ProtectedUntil)
                return "等她忙完";
            if(BoardOpen)return "等关闭主窗口";
            if(!DoorEnabled||!house.Visible||Viewing&&layout==null)return "等小屋出现";
            if(p.WorkArea!=houseArea||!houseArea.Contains(p.Feet))return "小屋在另一屏";
            return null;
        }
        Point Threshold(){
            return Viewing?layout.End:new Point(door.Left+door.Width/2,door.Top+(int)(door.Height*HouseLayer.SillY));
        }
        bool ClearDoor(Pet actor){
            if(testing)return true;
            if(!WatchFeed.Interactive()||EscapeDown()||(!state.AvoidFullscreen&&FullScreen.Active()))return false;
            // The villa's lit star and the blue doorway are opaque even at small sizes.
            var point=Viewing?RoomPixel(parlorSpec.Sill[0],parlorSpec.Sill[1]-14):
                new Point(door.Left+door.Width/2,door.Top+(int)(door.Height*HouseLayer.StarY));
            var window=WindowFromPoint(point);
            return window==house.Handle||actor.Act=="journey"&&window==actor.Handle;
        }
        bool FreeLanding(Pet p,Point dest){
            // The default row is spaced at 1.05 heights. Compare occupied bodies,
            // not the extra transparent margin reserved for outstretched wings.
            int h=p.BodyHeight,half=(int)(.48*h);
            var bounds=new Rectangle(dest.X-half,dest.Y-h,half*2,h);
            if(!houseArea.Contains(bounds)||bounds.IntersectsWith(Viewing?layout.Bounds:door))return false;
            foreach(var q in pets)if(q!=p&&Shown(q)){
                int w=(int)(.48*q.BodyHeight);
                if(bounds.IntersectsWith(new Rectangle(q.DisplayFeet.X-w,q.DisplayFeet.Y-q.BodyHeight,2*w,q.BodyHeight)))return false;
            }
            return true;
        }
        void TravelTick(DateTime local){
            if(trip!=null){AdvanceTrip(local);return;}
            if(now<nextTravel)return;
            nextTravel=now+2;
            if(routes!=null&&!routes.IsDisposed&&routes.Visible)return;
            for(int i=0;i<3;i++){
                var p=pets[(i+nextTraveler)%3];
                bool home=!p.Pref.Inside;
                if(!TravelDue(p,local,home)||TravelBlock(p,home,false)!=null||!ClearDoor(p))continue;
                if(p.Pref.Travel.Mode==HomePlan.Hint){
                    nextHint[p.Id]=now+3600;
                    p.Start("homeHint",now,3);house.Flash(now);
                    if(state.Mode==Mode.Playful)Say(p.Id,hints[p.Id]);
                }else if(!BeginTrip(p,home,local))continue;
                nextTraveler=(p.Id+1)%3;nextTravel=now+6;
                break;
            }
        }
        bool BeginTrip(Pet p,bool home,DateTime local){
            if(home&&ChooseSeat(p)<0)return false;
            var sill=Threshold();
            int small=Math.Min(p.BodyHeight,(int)Math.Round(Viewing?layout.Scale*88:door.Height*.58));
            small=Math.Max(1,small);
            var entry=Pet.Landing(sill.X,sill.Y,houseArea,small);
            if(!home){
                // A morning departure commits at the door. Prefer the old desktop
                // anchor. If someone moved into it, land in a free spot nearby.
                var saved=SavedFeet(p.Pref,houseArea,p.ScaleFactor);
                var dest=Pet.Landing(saved.X,saved.Y,houseArea,p.BodyHeight);
                if(!FreeLanding(p,dest))dest=FindExit(p);
                if(!FreeLanding(p,dest))return false;
                p.Pref.Inside=false;p.WantsPlay=0;
                p.Place(dest.X,dest.Y,houseArea,p.BodyHeight,true);
                NoteTrip(p,local,"出门啦，回到桌面");
            }
            var from=home?p.Feet:entry;
            var to=home?entry:p.Feet;
            double dx=to.X-from.X,dy=to.Y-from.Y;
            trip=new Trip{Who=p,Home=home,Expanded=Viewing,Start=from,End=to,Door=sill,
                Began=now,Height=p.BodyHeight,DoorHeight=small,DrawHeight=home?p.BodyHeight:small,CheckAt=now+.15,
                Duration=RoomMotion?Math.Max(.65,Math.Min(4.2,Math.Sqrt(dx*dx+dy*dy)/(p.BodyHeight*1.8))):0};
            p.Start("journey",now,trip.Duration);p.JourneyFeet=from;p.MovingLeft=to.X<from.X;
            house.Flash(now);
            if(trip.Duration==0)AdvanceTrip(local);
            return true;
        }
        void NoteTrip(Pet p,DateTime local,string line){
            p.Pref.Remember(local.ToString("MM/dd HH:mm")+"  "+Art.Names[p.Id]+line);
            Save();
        }
        void CancelTrip(){
            if(trip==null)return;
            var p=trip.Who;trip=null;
            if(p.Act=="journey")p.Stop(now);
            nextTravel=now+12;
        }
        void TakeTraveler(Pet p){
            if(trip==null||trip.Who!=p||p.Act!="journey")return;
            var point=p.DisplayFeet;
            CancelTrip();p.Place(point.X,point.Y,p.WorkArea,p.BodyHeight,false);
            HoldTravel(p);
        }
        void AdvanceTrip(DateTime local){
            var t=trip;var p=t.Who;
            bool finish=now-t.Began>=t.Duration;
            if(p.Pref.Inside||t.Height!=p.BodyHeight||Viewing!=t.Expanded||
                !TravelDue(p,local,t.Home)||TravelBlock(p,t.Home,true)!=null||
                Threshold()!=t.Door||((finish||now>=t.CheckAt)&&!ClearDoor(p))){
                CancelTrip();return;
            }
            if(now>=t.CheckAt)t.CheckAt=now+.15;
            if(!finish){
                double u=Math.Max(0,(now-t.Began)/t.Duration);
                double f=u*u*(3-2*u);
                // Near the sill, pass through the doorway at the same scale in either direction.
                double blend=Math.Min(1,(t.Home?1-u:u)*t.Duration/Math.Min(.42,t.Duration*.48));
                t.DrawHeight=t.DoorHeight+(int)Math.Round((t.Height-t.DoorHeight)*blend*blend*(3-2*blend));
                double lift=Math.Sin(Math.PI*u)*Math.Min(t.Height*.48,Math.Abs(t.End.X-t.Start.X)*.22);
                p.JourneyFeet=Pet.Landing((float)(t.Start.X+f*(t.End.X-t.Start.X)),
                    (float)(t.Start.Y+f*(t.End.Y-t.Start.Y)-lift),houseArea,t.DrawHeight);
                return;
            }
            trip=null;nextTravel=now+5;
            p.Stop(now);
            if(!t.Home){p.Start("greet",now,1.1);return;}
            bool working=Overtime(p);
            EnterHouse(p);
            if(!p.Pref.Inside)return;
            house.Flash(now);waitToLeave=true;
            if(!working&&p.Life.Energy<=30&&!p.Life.NightDue(local))p.Start("nap",now,55+10*p.Id);
            NoteTrip(p,local,working?"带着工作回了家":p.Pref.Travel.Mode==HomePlan.Daily?"按作息回家了":"困了，自己回家休息");
        }
    }
}
