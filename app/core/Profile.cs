using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Web.Script.Serialization;

namespace Nest {
    public enum Mode { Quiet, Playful, Focus }

    public sealed class Member {
        public int X { get; set; }
        public int Y { get; set; }
        public bool Placed { get; set; }
        public bool Hidden { get; set; }
        public bool Pinned { get; set; }
        public bool Paused { get; set; }
        public Life Life { get; set; }
        public Habits Habits { get; set; }
        // Keep the old head field in place; save only its two predecessors alongside it.
        string recent="";
        string[] earlier=new string[0];
        static bool ValidEntry(string value){
            return !String.IsNullOrWhiteSpace(value)&&value.Length<=80&&!value.Any(char.IsControl);
        }
        public string Recent {
            get{return recent;}
            set{
                recent=ValidEntry(value)?value:"";
                if(recent=="")earlier=new string[0];
            }
        }
        public string[] Earlier {
            get{return earlier;}
            set{earlier=value==null?new string[0]:value.Where(ValidEntry).Take(2).ToArray();}
        }
        public Member(){ Life = new Life(); Habits = new Habits(); }
        internal string[] Entries(){
            return recent==""?new string[0]:new[]{recent}.Concat(earlier).ToArray();
        }
        internal void Remember(string line){
            if(!ValidEntry(line))return;
            Earlier=Entries();
            Recent=line;
        }
        internal bool Recorded(int key,DateTime when){
            return key==0 ? Life.RecordedNight(when) : Habits.Recorded(key,when);
        }

        static void Check(bool ok,string message){
            if(!ok)throw new InvalidOperationException("Member: "+message);
        }
        internal static void SelfTest(){
            var json=new JavaScriptSerializer();
            var profile=json.Deserialize<Profile>(@"{""Social"":false,""Pets"":[{""Recent"":""first"",""Life"":{""LastNight"":20261231,""Observations"":""1""}},{},{}]}");
            var d=profile.Pets[0];
            var night=new DateTime(2026,12,31,23,59,59);
            Check(profile.AvoidFullscreen&&!profile.Social&&d.Entries().SequenceEqual(new[]{"first"})&&!d.Recorded(0,night),"legacy line without invented night mark");
            d.Remember("second");d.Remember("third");d.Remember("fourth");
            d.Remember(null);d.Remember(new string('x',81));d.Remember("bad\nline");
            profile.AvoidFullscreen=false;
            profile=json.Deserialize<Profile>(json.Serialize(profile));
            d=profile.Pets[0];
            Check(!profile.AvoidFullscreen&&d.Earlier.Length==2&&d.Entries().SequenceEqual(new[]{"fourth","third","second"}),"three newest events survive reload");
            d.Recent="";
            Check(d.Entries().Length==0&&profile.Pets[1].Entries().Length==0,"independent history");
            d.Life=new Life();
            Check(d.Life.BeginNight(night)&&!d.Recorded(0,night),"reserved night");
            var morning=night.AddSeconds(2);
            d.Life.EndNight(true,morning);
            d=json.Deserialize<Member>(json.Serialize(d));
            Check(d.Recorded(0,morning)&&d.Recorded(0,morning.AddHours(10))&&!d.Life.BeginNight(morning)&&!d.Recorded(0,morning.AddHours(22)),"after-midnight response persists until next evening");
            d.Life.BeginNight(night.AddDays(1));d.Life.CancelNight();d.Life.EndNight(true);
            Check(!d.Recorded(0,night.AddDays(1))&&!d.Recorded(0,morning.AddDays(1)),"canceled night");
            d.Life.BeginNight(night.AddDays(2));d.Life.EndNight(false);
            Check(!d.Recorded(0,night.AddDays(2)),"unanswered night");
            d.Life.BeginNight(night.AddDays(3));d.Life.EndNight(true);
            Check(d.Recorded(0,morning.AddDays(3))&&!d.Recorded(0,morning.AddDays(3).Date.AddHours(3)),"evening response spans midnight");
            d.Life.Forget();
            Check(!d.Recorded(0,morning.AddDays(3)),"forget night");
            d.Habits.Normalize(0);
            d.Habits.RecordRest(night,"A",2);d.Habits.RecordStar(night);d.Habits.RecordFriend(night,1);
            Check(d.Recorded(1,night)&&d.Recorded(2,night)&&d.Recorded(3,night),"three independent daily marks");
            d.Habits.Forget(1);
            Check(!d.Recorded(1,night)&&d.Recorded(3,night)&&!d.Recorded(3,morning),"forget one habit and change date");
            d.Habits.RecordOtherPlay(morning);
            Check(!d.Recorded(2,morning)&&!d.Habits.RecordStar(morning),"another choice is not a successful pass");
        }
    }

    public sealed class Profile {
        public Mode Mode { get; set; }
        public int SizeIndex { get; set; }
        public bool Ghost { get; set; }
        public bool Roam { get; set; }
        public bool Social { get; set; }
        public bool AvoidFullscreen { get; set; }
        public bool LinkQuota { get; set; }
        public bool LinkActivity { get; set; }
        public bool WorkCare { get; set; }
        public bool HoverQuota { get; set; }
        public bool Hidden { get; set; }
        public Member[] Pets { get; set; }
        // Missing in older saves = original mapping. Invalid or duplicate entries stay offline.
        int[] sources={0,1,2};
        public int[] Sources {
            get{return sources;}
            set{
                var next=new[]{-1,-1,-1};
                if(value!=null&&value.Length==next.Length){
                    for(int i=0;i<next.Length;i++){
                        int source=value[i];
                        if(source>=0&&source<3&&Array.IndexOf(next,source)<0)next[i]=source;
                    }
                }
                sources=next;
            }
        }
        public Profile() {
            SizeIndex=1; Roam=Social=AvoidFullscreen=WorkCare=LinkActivity=LinkQuota=HoverQuota=true;
            Pets=new []{new Member(),new Member(),new Member()};
        }
    }

    internal sealed class Store {
        readonly string path;
        readonly JavaScriptSerializer serializer=new JavaScriptSerializer();
        internal string Error;
        internal Store(string dir){path=Path.Combine(dir,"home.json");}
        Profile Read(string source){
            if(!File.Exists(source))return null;
            try{
                var p=serializer.Deserialize<Profile>(File.ReadAllText(source,Encoding.UTF8));
                if(p!=null && p.SizeIndex>=0 && p.SizeIndex<=2 && Enum.IsDefined(typeof(Mode),p.Mode)
                      && p.Pets!=null && p.Pets.Length==3 && p.Pets.All(m=>m!=null&&m.Life!=null)){
                    for(int i=0;i<p.Pets.Length;i++){
                        var member=p.Pets[i];
                        if(member.Habits==null)member.Habits=new Habits();
                        member.Habits.Normalize(i);
                        member.Life.Normalize();
                        if(member.Recent=="")member.Earlier=null;
                    }
                    return p;
                }
            }catch(Exception e){Error=e.Message;}
            return null;
        }
        internal Profile Load(){
            Profile p=Read(path)??Read(path+".bak");
            if(p!=null)return p;
            p=new Profile();
            for(int i=0;i<3;i++)p.Pets[i].Habits.Normalize(i);
            return p;
        }
        internal bool Save(Profile p,bool purge=false){
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temp=path+".tmp";
                File.WriteAllText(temp,serializer.Serialize(p),new UTF8Encoding(false));
                // A forgotten habit must not reappear if the next load needs the backup.
                if(purge){
                    var copy=path+".bak.tmp";
                    File.Copy(temp,copy,true);
                    if(File.Exists(path+".bak"))File.Replace(copy,path+".bak",null);
                    else File.Move(copy,path+".bak");
                }
                if(File.Exists(path))File.Replace(temp,path,purge||Read(path)==null?null:path+".bak");
                else File.Move(temp,path);
                Error=null;
                return true;
            }catch(Exception e){ Error=e.Message; return false; }
        }
    }
}
