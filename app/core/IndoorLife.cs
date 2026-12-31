namespace Nest {
    internal sealed partial class Room {
        // Only an exposed, interactive room can ask for a bedtime response.
        bool IndoorNightVisible(Pet p){
            if(!RoomOnScreen||state.Ghost||Focused||!RoomAvailable(p)||p.Pref.Paused||
               !OffDuty(p)||InVisit(p)||menu.Visible||houseMenu.Visible||boardMenu.Visible||
               roomUnavailable||parlorSpec==null||grabbed!=null||carried!=null)return false;
            if(testing)return true;
            var s=parlorSpec.Seats[SeatId(p)];
            var head=RoomPixel(s[0],RoomSeats.Feet(s,p.Id,IndoorPose(p))-s[2]*2/3);
            return WindowFromPoint(head)==(BoardVisible?board.Handle:house.Handle);
        }
        void AnswerIndoorNight(Pet p){
            p.Life.EndNight(true,LocalDay);p.Bedtime=false;
            p.Start("goodnight",now,1.22);p.Life.Reward("pat");Save();
        }
        void StopIndoorWait(){
            foreach(var p in pets)if(p.Pref.Inside&&p.Bedtime)p.Stop(now);
        }
        void IndoorStep(Pet p,double dt){
            if(!Present(p)||!p.Pref.Inside||away)return;
            if(p.Bedtime&&!IndoorNightVisible(p))p.Stop(now);
            if(Focused){
                // Pause needs in focus mode, but let requested short poses end.
                if(!p.Asleep&&p.Act!="idle"&&now>=p.Until)p.Stop(now);
                return;
            }
            p.Life.Advance(p.Id,dt,p.Asleep);
            if(p.Act=="sleep")return; // Manual sleep lasts until woken.
            if(p.Act!="idle"){
                if(now<p.Until)return;
                if(p.Bedtime||p.Act=="goodnight"){
                    if(p.Bedtime){p.Life.EndNight(false);p.Bedtime=false;Save();}
                    p.Start("nap",now,55+10*p.Id);return;
                }
                if(p.Act=="eat"||p.Act=="nap")p.Life.Reward(p.Act);
                p.Stop(now);
            }
            if(!p.Life.Urgent){
                if(now>=p.NextNight&&p.Free&&p.Life.NightDue(LocalDay)&&IndoorNightVisible(p)&&
                   p.Life.BeginNight(LocalDay)){
                    p.Bedtime=true;p.Start("sleepy",now,p.Life.Waiting?5:3.5);Save();
                }
                return;
            }
            if(p.Life.Food<12)p.Start("eat",now,6);
            else p.Start("nap",now,55+10*p.Id);
        }
    }
}
