using System;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Nest {
    // Local wall time owns the repeating interval. Absolute time owns short manual overrides.
    public sealed class HomePlan {
        public const int Manual=0, Hint=1, Tired=2, Daily=3;
        public int Mode {get;set;}
        public int ReturnAt {get;set;}
        public int LeaveAt {get;set;}
        public bool Overtime {get;set;}
        public long HoldUntil {get;set;}
        public HomePlan(){ReturnAt=22*60+30;LeaveAt=8*60;}
        internal static HomePlan Read(Map map){
            var plan=new HomePlan();
            if(map==null)return plan;
            object value;
            if(map.TryGetValue("HoldUntil",out value)&&value is long)plan.HoldUntil=(long)value;
            if(!map.TryGetValue("Mode",out value)||!(value is int)||(int)value<Manual||(int)value>Daily)return plan;
            int mode=(int)value;
            if(!map.TryGetValue("ReturnAt",out value)||!(value is int))return plan;
            int a=(int)value;
            if(!map.TryGetValue("LeaveAt",out value)||!(value is int))return plan;
            int b=(int)value;
            if(a<0||a>=1440||b<0||b>=1440||a==b)return plan;
            plan.Mode=mode;plan.ReturnAt=a;plan.LeaveAt=b;
            plan.Overtime=map.TryGetValue("Overtime",out value)&&value is bool&&(bool)value;
            return plan;
        }
        internal bool HomeAt(DateTime local){
            int minute=local.Hour*60+local.Minute;
            return ReturnAt<LeaveAt?minute>=ReturnAt&&minute<LeaveAt:minute>=ReturnAt||minute<LeaveAt;
        }
        internal bool Held(DateTime utc){
            return HoldUntil>utc.Ticks&&HoldUntil-utc.Ticks<=TimeSpan.TicksPerMinute*15;
        }
        internal bool Due(bool inside,DateTime local,double energy,bool overtime){
            if(Mode==Daily)return HomeAt(local)!=inside;
            return !inside&&(Mode==Hint||Mode==Tired)&&
                (energy<=30||local.Hour>=22||local.Hour<3||(Mode==Tired&&overtime));
        }
    }
}
