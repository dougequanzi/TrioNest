using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Nest {
    internal sealed partial class Room {
        // These fixtures deliberately use earlier wire formats. Serializing a
        // new Profile here would give old homes fields they never contained.
        void CheckLegacyHome(){
            if(!testing||string.IsNullOrEmpty(testDir))
                throw new InvalidOperationException("Home migration checks need an isolated test profile");
            WithHomeFixture(CheckFreshHome);
            WithHomeFixture(CheckDesktopUpgrade);
            WithHomeFixture(CheckParlorUpgrade);
        }

        void WithHomeFixture(Action<string,string> run){
            string dir=Path.Combine(testDir,"home-upgrade-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(dir,"home.json");
            Directory.CreateDirectory(dir);
            try{run(dir,path);}
            finally{
                foreach(string suffix in new[]{"",".bak",Store.RollbackSuffix}){
                    File.Delete(path+suffix);
                    File.Delete(path+suffix+".tmp");
                }
                Directory.Delete(dir,false);
            }
        }

        void CheckFreshHome(string dir,string path){
            var files=new Store(dir);
            var p=files.Load();
            Require(!Directory.EnumerateFileSystemEntries(dir).Any()&&!p.Hidden&&!p.HouseHidden&&!p.ParlorOpen&&
                !p.House.X.HasValue&&!p.House.Y.HasValue&&p.Pets.Length==3&&
                p.Pets.All(m=>!m.Placed&&!m.Hidden&&!m.Inside&&m.Seat==-1&&m.Entries().Length==0)&&
                p.Sources.SequenceEqual(new[]{0,1,2}),"fresh home has no saved seats, room position or invented events");
            var day=new DateTime(2026,12,27);
            Require(!p.Pets[0].Habits.RecordFriend(day,0)&&p.Pets[0].Habits.RecordFriend(day,2)&&
                !p.Pets[1].Recorded(3,day),"fresh resident histories are independent and reject self-invites");
            p.Pets[1].Inside=true;p.Pets[1].Seat=2;p.ParlorOpen=true;
            Require(files.Save(p)&&File.Exists(path)&&!File.Exists(path+".bak")&&!File.Exists(path+Store.RollbackSuffix),
                "first install saves without creating migration or rolling backups");
            p=new Store(dir).Load();
            Require(p.ParlorOpen&&p.Pets[1].Inside&&p.Pets[1].Seat==2&&p.Pets[0].Recorded(3,day)&&
                !p.Pets[0].Habits.RecordFriend(day,1),"first restart preserves the furniture choice and daily invitation guard");
        }

        void CheckDesktopUpgrade(string dir,string path){
            const string v283=@"{""Mode"":1,""SizeIndex"":2,""Sources"":[2,-1,0],""LinkQuota"":false,
                ""LinkActivity"":false,""WorkCare"":false,""HoverQuota"":false,""Pets"":[
                {""Placed"":true,""X"":-540,""Y"":840,""Pinned"":true,""Recent"":""一颗星星"",
                 ""Earlier"":[""一碗饭"",""晚安""],""Life"":{""Energy"":63,""Food"":51},
                 ""Habits"":{""Stars"":{""LastDay"":20261227,""Days"":[{""Value"":1},{""Value"":0}]}}},
                {""Hidden"":true},{""Paused"":true}]}";
            File.WriteAllText(path,v283,new UTF8Encoding(true));
            var original=File.ReadAllBytes(path);
            var day=new DateTime(2026,12,27);
            var files=new Store(dir);
            var p=files.Load();
            Require(p.Mode==Mode.Playful&&p.SizeIndex==2&&!p.LinkQuota&&!p.LinkActivity&&!p.WorkCare&&!p.HoverQuota&&
                p.Sources.SequenceEqual(new[]{2,-1,0})&&p.Pets.All(m=>!m.Inside&&m.Seat==-1)&&
                p.Pets[0].Recorded(2,day)&&!p.Pets[0].Habits.RecordStar(day),
                "2.8.3 upgrade preserves offline sources, opt-outs and star history without assigning seats");
            p.ParlorOpen=true;p.Pets[0].Inside=true;p.Pets[0].Seat=1;
            string rollback=path+Store.RollbackSuffix;
            Require(files.Save(p)&&original.SequenceEqual(File.ReadAllBytes(rollback)),
                "2.8.3 first entry keeps the original UTF-8 rollback including its BOM");
            p=new Store(dir).Load();
            var d=p.Pets[0];
            Require(p.ParlorOpen&&d.Inside&&d.Seat==1&&d.Placed&&d.Pinned&&d.X==-540&&d.Y==840&&
                d.Entries().SequenceEqual(new[]{"一颗星星","一碗饭","晚安"})&&d.Life.Energy==63&&d.Life.Food==51&&
                d.Habits.Stars.Days.Select(x=>x.Value).SequenceEqual(new[]{1,0})&&p.Pets[1].Hidden&&p.Pets[2].Paused,
                "2.8.3 first indoor restart retains desktop feet, three notebook lines, needs and personal settings");
            d.Habits.Forget(2);
            Require(files.Save(p,true),"forgetting star history commits the cleaned profile and rollback");
            string desktopCopy=File.ReadAllText(rollback);
            Require(!new[]{"House","HouseHidden","HouseOnTop","ParlorOpen","Inside","Seat","Desktop"}.Any(
                name=>desktopCopy.Contains("\""+name+"\"")),
                "forgetting star history removes all post-2.8.3 room fields from the rollback copy");
            File.Copy(rollback,path,true);
            p=new Store(dir).Load();
            Require(!p.ParlorOpen&&p.Pets.All(m=>!m.Inside&&m.Seat==-1)&&p.Pets[0].Entries().Length==3&&
                !p.Pets[0].Recorded(2,day)&&!p.Pets[0].Habits.RecordStar(day),
                "old desktop restore retains the forgotten day's guard without restoring the evidence");
        }

        void CheckParlorUpgrade(string dir,string path){
            const string v291=@"{""House"":{""Device"":""left"",""X"":0.25,""Y"":0.625},
                ""HouseHidden"":false,""ParlorOpen"":true,""Pets"":[
                {""Inside"":true,""Hidden"":true},{""Inside"":false,""Placed"":true,""X"":-360,""Y"":790},
                {""Inside"":true,""Recent"":""坐在沙发上""}]}";
            string backup=path+".bak";
            File.WriteAllText(path,v291);
            var p=new Store(dir).Load();
            Require(p.ParlorOpen&&p.House.Device=="left"&&p.House.X==.25&&p.House.Y==.625&&p.Pets[0].Hidden&&
                p.Pets.Select(m=>m.Seat).SequenceEqual(new[]{0,-1,2})&&File.ReadAllText(path)==v291,
                "2.9.1 seatless home reserves hidden seats without assigning outdoor residents or rewriting the file");
            Require(new Store(dir).Save(p)&&File.ReadAllText(backup)==v291&&!File.Exists(path+Store.RollbackSuffix),
                "2.9.1 seat migration rotates its backup without creating a pre-house rollback");
            File.WriteAllText(path,"{broken");
            p=new Store(dir).Load();
            Require(p.ParlorOpen&&p.Pets[0].Inside&&p.Pets[0].Hidden&&p.Pets[2].Inside&&
                p.Pets.Select(m=>m.Seat).SequenceEqual(new[]{0,-1,2})&&p.Pets[2].Recent=="坐在沙发上",
                "seat repair also runs when only the 2.9.1 rolling backup is readable");
            p.Pets[0].Seat=2;p.Pets[2].Seat=0;
            Require(new Store(dir).Save(p)&&File.ReadAllText(backup)==v291,
                "recovering the primary never rotates corrupt input over the last valid backup");
            File.WriteAllText(backup,"{also-broken");
            p=new Store(dir).Load();
            Require(p.Pets.Select(m=>m.Seat).SequenceEqual(new[]{2,-1,0})&&p.Pets[0].Hidden&&
                p.Pets[1].X==-360&&p.Pets[1].Y==790&&p.ParlorOpen,
                "the repaired primary wins over a damaged backup and keeps manual seat assignments");
            Require(p.Pets.All(m=>m.Travel.Mode==HomePlan.Manual),"older profiles do not opt into automatic movement");
            File.WriteAllText(path,@"{""Pets"":[{""Recent"":""safe"",""Travel"":{""Mode"":3,""ReturnAt"":-8,""LeaveAt"":500}},
                {""Inside"":true,""Travel"":[]},{""Travel"":{""Mode"":3,""ReturnAt"":30,""LeaveAt"":30}}]}");
            p=new Store(dir).Load();
            Require(p.Pets.All(m=>m.Travel.Mode==HomePlan.Manual)&&p.Pets[0].Recent=="safe"&&p.Pets[1].Inside,
                "invalid travel settings cannot opt in, erase the notebook or evict a resident");
            File.WriteAllText(path,"{both-broken");
            p=new Store(dir).Load();
            Require(!p.ParlorOpen&&p.Pets.All(m=>!m.Inside&&m.Seat==-1)&&
                File.ReadAllText(path)=="{both-broken"&&File.ReadAllText(backup)=="{also-broken",
                "two unreadable files fall back to a fresh home in memory without overwriting either input");
        }
    }
}
