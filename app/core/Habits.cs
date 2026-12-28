using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace Nest {
    // Each member owns three independent notebooks. Only a completed user choice
    // is recorded. The day key prevents retries and survives a restart.
    public sealed class Habits {
        public sealed class Pick {
            public int Value {get;set;}
            public string Screen {get;set;}
            internal bool Matches(Pick other) {
                return Value==other.Value && string.Equals(Screen,other.Screen,StringComparison.OrdinalIgnoreCase);
            }
        }
        public sealed class History {
            public int LastDay {get;set;}
            // Newest first. The only time kept is the deduplication key, not a timeline.
            public List<Pick> Days {get;set;}
            public History(){ Days=new List<Pick>(); }
            internal bool Add(DateTime when,int value,string screen=null) {
                int date=when.Year*10000+when.Month*100+when.Day;
                if(date<=LastDay)return false;
                LastDay=date;
                Days.Insert(0,new Pick{Value=value,Screen=screen});
                if(Days.Count>7)Days.RemoveAt(7);
                return true;
            }
            internal static History Clean(History data,Func<Pick,bool> valid) {
                if(data==null || data.Days==null || data.LastDay<0 || data.LastDay>99991231)return new History();
                if(data.LastDay!=0) {
                    int y=data.LastDay/10000,m=data.LastDay/100%100,d=data.LastDay%100;
                    if(y<1 || m<1 || m>12 || d<1 || d>DateTime.DaysInMonth(y,m))return new History();
                }
                // Invalid samples must not shift older evidence into the active window.
                if(data.LastDay==0 || data.Days.Count>7 || data.Days.Any(p=>p==null || !valid(p)))data.Days.Clear();
                return data;
            }
        }
        public History Rest {get;set;}
        public History Stars {get;set;}
        public History Friends {get;set;}
        int owner=-1;

        public Habits() {
            Rest=new History(); Stars=new History(); Friends=new History();
        }
        static bool Area(string screen,int zone) {
            return !string.IsNullOrWhiteSpace(screen) && screen.Length<=128 && zone>=0 && zone<=2;
        }
        bool Buddy(int id){ return id>=0 && id<3 && id!=owner; }
        internal void Normalize(int id) {
            owner=id;
            Rest=History.Clean(Rest,p=>Area(p.Screen,p.Value));
            Stars=History.Clean(Stars,p=>p.Screen==null && (p.Value==0 || p.Value==1));
            Friends=History.Clean(Friends,p=>p.Screen==null && Buddy(p.Value));
        }
        internal bool RecordRest(DateTime when,string screen,int zone) {
            return Area(screen,zone) && Rest.Add(when,zone,screen);
        }
        internal bool RecordStar(DateTime when){return Stars.Add(when,1);}
        internal bool RecordOtherPlay(DateTime when) {
            return Stars.Days.Any(p=>p.Value==1) && Stars.Add(when,0);
        }
        internal bool RecordFriend(DateTime when,int buddy) {
            return Buddy(buddy) && Friends.Add(when,buddy);
        }
        internal bool Recorded(int key, DateTime when) {
            History h=key==1 ? Rest : key==2 ? Stars : key==3 ? Friends : null;
            if(h==null || h.Days==null || h.Days.Count==0)return false;
            int today=when.Year*10000+when.Month*100+when.Day;
            // A competing play choice reserves the date but is not a star game.
            return h.LastDay==today && (key!=2 || h.Days[0].Value==1);
        }
        internal void Forget(int key) {
            // Retain only the date guard. No old entry can be reused.
            if(key==1)Rest.Days.Clear();
            if(key==2)Stars.Days.Clear();
            if(key==3)Friends.Days.Clear();
        }

        struct Preference {
            internal Pick Target;
            internal int Short,Long;
            internal double Bias {get{return Long>=5 ? 1.0 : Short>=3 ? .45 : 0;}}
        }
        Preference Best(int key) {
            var days=(key==1?Rest:key==2?Stars:Friends).Days;
            var best=new Preference();
            // A 5/7 winner is always also the unique 3/5 winner. For observations
            // below threshold, a tie simply shows the most recent choice.
            for(int i=0;i<days.Count && i<5;i++){
                var pick=days[i];
                if(key==2 && pick.Value!=1)continue;
                int recent=0,total=0;
                for(int j=0;j<days.Count;j++){
                    if(!days[j].Matches(pick))continue;
                    if(j<5)recent++;
                    total++;
                }
                if(recent>best.Short)best=new Preference{Target=pick,Short=recent,Long=total};
            }
            return best;
        }
        internal double RestBias {get{return Best(1).Bias;}}
        internal int RestZone(string screen) {
            var p=Best(1);
            return p.Bias>0 && string.Equals(p.Target.Screen,screen,StringComparison.OrdinalIgnoreCase) ? p.Target.Value : -1;
        }
        internal double StarBias {get{return Best(2).Bias;}}
        internal double FriendBias(int other) {
            var p=Best(3);
            return p.Target!=null && p.Target.Value==other ? p.Bias : 0;
        }

        internal string Summary(int key) {
            Preference p=Best(key);
            string name;
            if(key==1)name=p.Target==null ? "休息区" : new[]{"靠左休息","在中间休息","靠右休息"}[p.Target.Value];
            else if(key==2)name="传星星";
            else name=p.Target==null ? "常找的玩伴" : "找"+Art.Names[p.Target.Value]+"玩";
            if(p.Long>=5)return "已养成 · "+name+" "+p.Long+"/7 天";
            if(p.Short>=3)return "试探中 · "+name+" "+p.Long+"/5 天";
            return "观察中 · "+name+" "+p.Short+"/3 天";
        }
        internal string Detail(int key) {
            var preference=Best(key);
            if(preference.Long>=5){
                string outcome=key==1?"在附近休息时，会试着走回熟悉的区域。":
                               key==2?"想玩的时候，她会更常提议传星星。":
                               "想找人玩时，她会优先考虑"+Art.Names[preference.Target.Value]+"。";
                return "最近 "+(key==1?Rest:key==2?Stars:Friends).Days.Count+" 个有效日中，有 "+preference.Long+" 天做了相同选择。\n"+outcome;
            }
            string text=key==1 ? "拖到同一屏下沿同一区，等 8 秒或摸头。" :
                        key==2 ? "手动玩完传星星，换别的玩法会冲淡偏好。" :
                                 "选「邀请室友」，和同一位玩伴玩到结束。";
            return text+"\n每天只记首次主动选择，"+(preference.Short>=3 ?
                "近7次中选5次会养成。" : "近5次中选3次会试探。");
        }

        static void Check(bool valid,string step) {
            if(!valid)throw new InvalidOperationException("Habits: "+step);
        }
        internal static void SelfTest() {
            var h=new Habits();
            h.Normalize(0);
            var start=new DateTime(2026,12,30,23,0,0);
            Check(!h.RecordRest(start,"",1) && !h.RecordRest(start,"A",3) &&
                  !h.RecordFriend(start,0) && !h.RecordOtherPlay(start),"invalid input or no star history");
            for(int i=0;i<5;i++) {
                var now=start.AddDays(i==0 ? 0 : i+80);
                Check(h.RecordRest(now,"A",2) && h.RecordFriend(now,1) && h.RecordStar(now),"three independent choices");
                for(int n=0;n<100;n++)
                    Check(!h.RecordRest(now,"B",0) && !h.RecordFriend(now,2) && !h.RecordOtherPlay(now),"one per day");
                double bias=i<2?0:i==4?1:.45;
                Check(h.RestBias==bias && h.FriendBias(1)==bias && h.StarBias==bias &&
                      h.RestZone("a")== (bias>0?2:-1) && h.RestZone("B")==-1,"trial and formation");
            }
            var json=new JavaScriptSerializer();
            string saved=json.Serialize(h);
            Check(!saved.Contains("Bias") && !saved.Contains("owner"),"no derived state");
            h=json.Deserialize<Habits>(saved);
            h.Normalize(0);
            Check(!h.RecordFriend(start.AddDays(84),2) && h.FriendBias(1)==1 && h.StarBias==1,"restart");
            for(int i=85;i<88;i++) {
                var now=start.AddDays(i);
                Check(h.RecordRest(now,"B",0) && h.RecordFriend(now,2) && h.RecordOtherPlay(now),"changed choices");
            }
            Check(h.Rest.Days.Count==7 && h.RestZone("A")==-1 && h.RestZone("B")==0 &&
                  h.FriendBias(2)==.45 && h.FriendBias(1)==0 && h.StarBias==0,"replace and cool down");
            h.Forget(3);
            Check(!h.RecordFriend(start.AddDays(87),2) && h.FriendBias(2)==0 &&
                  h.RestBias==.45 && h.Stars.Days.Count==7,"forget only requested habit");
            h.Forget(1);h.Forget(2);
            h.Rest=null; h.Stars.Days=null; h.Friends.Days.Add(new Pick{Value=0});
            h.Normalize(0);
            Check(h.RestZone("B")==-1 && h.StarBias==0 && h.Friends.Days.Count==0,"load incomplete or malformed records");
        }
    }
}
