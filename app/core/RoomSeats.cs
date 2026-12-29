using System;
using System.Drawing;
using System.Linq;

namespace Nest {
    // A hidden resident keeps her seat. Occupancy comes from the saved members,
    // not the bitmap, the current window or an in-flight drag.
    internal static class RoomSeats {
        internal static bool Valid(int seat){return seat>=0&&seat<3;}
        internal static void Repair(Member[] members){
            bool[] used=new bool[3];
            foreach(var p in members){
                if(!Valid(p.Seat)){p.Seat=-1;continue;}
                if(!p.Inside)continue;
                if(used[p.Seat])p.Seat=-1;
                else used[p.Seat]=true;
            }
            for(int i=0;i<members.Length;i++){
                var p=members[i];
                if(!p.Inside||Valid(p.Seat))continue;
                int available=!used[i]?i:!used[1]?1:Array.IndexOf(used,false);
                if(available<0){p.Inside=false;continue;}
                p.Seat=available;used[available]=true;
            }
        }
        internal static int SeatAt(PointF pos,int[][] stations){
            for(int i=0;i<3;i++){
                int[] s=stations[i];
                float dx=(pos.X-s[0])/(s[2]*.46f),dy=(pos.Y-s[1]+s[2]*.32f)/(s[2]*.59f);
                if(dx*dx+dy*dy<=1)return i;
            }
            return -1;
        }
    }
    internal sealed partial class Room {
        int SeatId(Pet p){return RoomSeats.Valid(p.Pref.Seat)?p.Pref.Seat:p.Id;}
        bool SeatFree(int seat,Pet except){
            return RoomSeats.Valid(seat)&&!pets.Any(q=>q!=except&&q.Pref.Inside&&SeatId(q)==seat);
        }
        int ChooseSeat(Pet p){
            int old=p.Pref.Seat;
            if(SeatFree(old,p))return old;
            if(state.LinkActivity&&tracks[p.Id].Acting(now)==JobState.Running&&SeatFree(0,p))return 0;
            foreach(int s in new[]{p.Id,1,2,0})if(SeatFree(s,p))return s;
            return -1;
        }
        readonly RoomPicture picture=new RoomPicture();
        bool RoomOnScreen {get{return !away&&!state.Hidden&&(BoardVisible||HasHouse&&Viewing&&!folding&&!state.Ghost);}}
        bool RoomAvailable(Pet p){return p.Pref.Inside&&Present(p)&&!away&&!p.Held&&carried!=p;}
        void ReadRoomPicture(){
            for(int i=0;i<3;i++){
                var p=pets[i];
                occupants[i]=p==carried?null:IndoorPose(p);
                Array.Copy(parlorSpec.Seats[SeatId(p)],picture.Seats[i],3);
            }
            ApplyVisit(picture.Seats,occupants);
            // Align the cat's plain sit with the cushion. The saved chair, star
            // pose and gestures use their original anchors. Hit testing reads this copy.
            if(occupants[2]=="sit"&&SeatId(pets[2])==2&&!InVisit(pets[2]))
                picture.Seats[2][1]+=6;
            picture.Frame=VisitFrame;
            picture.OverDesk=ServingDesk(visit);
            if(picture.DrawProps==null)picture.DrawProps=DrawVisit;
            int hour=LocalDay.Hour;
            picture.Sky=hour>=19||hour<6?(occupants.Any(s=>s!=null)?3:2):hour>=17?0:1;
            picture.Target=carrySeat;
            picture.Blocked=carrySeat>=0&&!SeatFree(carrySeat,carried);
        }
    }
    internal sealed class RoomPicture {
        internal readonly int[][] Seats={new int[3],new int[3],new int[3]};
        internal int Target=-1,Frame,Sky;
        internal Action<Graphics,Art,int[][],string[],float> DrawProps;
        internal bool Blocked,OverDesk;
        internal int Key(){
            unchecked{
                int key=((Target+1)*2+(Blocked?1:0))*4+Sky;
                key=(key*397+Frame)*2+(OverDesk?1:0);
                foreach(var seat in Seats)foreach(int n in seat)key=key*31+n;
                return key;
            }
        }
    }
    internal sealed class GripScale {
        internal const double Duration=.15;
        double from,began;
        int target;
        internal void Reset(int size){from=target=size;began=-1;}
        internal int At(double t){
            double x=Math.Max(0,Math.Min(1,(t-began)/Duration));
            return (int)Math.Round(from+(target-from)*(x*x*(3-2*x)));
        }
        internal int Aim(int next,double t,bool smooth){
            if(!smooth||target==0)Reset(next);
            if(next!=target){from=At(t);began=t;target=next;}
            return At(t);
        }
    }
}
