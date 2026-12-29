using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Nest {
    internal sealed partial class Room {
        void HousePositionChecks(){
            var home=new HousePosition();
            var left=new Rectangle(-2048,-180,2048,1128);
            var right=new Rectangle(0,0,1366,728);
            var start=home.Resolve(right,96);
            Require(right.Contains(start)&&start.Width==96&&start.Height==96&&start.Right<right.Right&&
                start.Left>right.Width*.8&&start.Top>0&&start.Top<96,"new house inset near upper right");
            var dock=new Rectangle(-1568,570,128,128);
            home.Pin("left",left,dock);
            var scaled=home.Resolve(right,192);
            Require(home.X==.25&&home.Y==.75&&scaled==new Rectangle(294,402,192,192)&&
                home.Device=="left"&&home.Resolve(left,128)==dock,"relative house survives DPI, fallback screen and negative origin");
            home.Pin("left",left,new Rectangle(-5000,3000,128,128));
            var corner=home.Resolve(left,128);
            Require(corner.Left==left.Left&&corner.Bottom==left.Bottom&&home.X==0&&home.Y==1,
                "out-of-screen house release clamps to work area");
            var tiny=new Rectangle(-12,4,23,15);
            home.Pin("tiny",tiny,new Rectangle(-12,4,23,23));
            Require(tiny.Contains(home.Resolve(tiny,128))&&home.Resolve(tiny,128).Width==15&&
                home.Resolve(Rectangle.Empty,96).IsEmpty,"tiny or unavailable display never divides by zero");
            home.X=Double.NaN;home.Y=Double.PositiveInfinity;home.Device="invalid\nname";
            Require(home.Resolve(right,96)==start&&home.Device=="","non-finite coordinates and invalid device fall back safely");

            var dir=Path.Combine(testDir,"house-position");
            var path=Path.Combine(dir,"home.json");
            var old=path+Store.RollbackSuffix;
            var files=new Store(dir);
            Directory.CreateDirectory(dir);
            try{
                const string legacy=@"{""Ghost"":true,""Sources"":[2,0,1],""Pets"":[{""X"":-99,""Y"":80,""Placed"":true,
                    ""Recent"":""night"",""Life"":{""Stage"":1,""Observations"":""111""}},{""Hidden"":true},{""Paused"":true}]}";
                File.WriteAllText(path,legacy);
                var original=File.ReadAllBytes(path);
                var p=files.Load();
                Require(!p.HouseHidden&&!p.ParlorOpen&&p.House.Resolve(right,96)==start&&p.Pets.All(m=>!m.Inside)&&
                    p.Pets[0].Placed&&p.Pets[0].X==-99&&p.Pets[0].Y==80&&p.Pets[0].Life.Waiting&&
                    p.Pets[1].Hidden&&p.Pets[2].Paused&&p.Ghost&&p.Sources.SequenceEqual(new[]{2,0,1})&&
                    !File.Exists(old),"legacy load is read-only and keeps residents on their desktop");
                p.House.Pin("left",left,dock);
                p.HouseHidden=true;p.Pets[0].Inside=true;
                Directory.CreateDirectory(old+".tmp");
                try{
                    Require(!files.Save(p)&&original.SequenceEqual(File.ReadAllBytes(path)),
                        "failed migration backup never replaces the legacy profile");
                }finally{Directory.Delete(old+".tmp",false);}
                Require(files.Save(p)&&original.SequenceEqual(File.ReadAllBytes(old))&&
                    original.SequenceEqual(File.ReadAllBytes(path+".bak")),"migration keeps original bytes before first replacement");
                p=files.Load();
                Require(p.HouseHidden&&p.House.Device=="left"&&p.House.Resolve(left,128)==dock&&
                    p.Pets[0].Inside&&p.Pets[0].X==-99&&!p.Pets[1].Inside&&p.Pets[1].Hidden&&p.Pets[0].Recent=="night",
                    "inside and house visibility persist independently from saved desktop settings");
                p.HouseHidden=false;
                Require(files.Save(p)&&original.SequenceEqual(File.ReadAllBytes(old)),"autosave rotates only the ordinary backup");
                var good=File.ReadAllBytes(path);
                Require(!files.Save(new Profile{SizeIndex=99})&&good.SequenceEqual(File.ReadAllBytes(path)),
                    "invalid temporary profile cannot replace the good save");
                File.WriteAllText(path,"{corrupt");
                p=files.Load();
                Require(p.HouseHidden&&p.Pets[0].Inside&&p.Pets[0].Life.Waiting,"normal recovery prefers the rolling house backup");
                p.Pets[0].Life.Forget();
                Require(files.Save(p,true)&&!File.ReadAllText(old).Contains(@"""House""")&&
                    !File.ReadAllText(old).Contains(@"""Inside"""),"forget also refreshes the old-format rollback copy");
                File.WriteAllText(path,"{corrupt");
                Require(!files.Load().Pets[0].Life.Waiting&&files.Load().Pets[0].Inside,"rolling backup cannot restore forgotten evidence");
                File.Copy(old,path,true);
                p=files.Load();
                Require(!p.Pets[0].Life.Waiting&&!p.Pets[0].Inside&&p.Pets[0].Recent=="night"&&p.Pets[2].Paused,
                    "rolling back keeps unrelated history without forgotten evidence");
                File.WriteAllText(path,"{corrupt");File.WriteAllText(path+".bak",legacy);File.Delete(old);
                p=files.Load();
                Require(files.Save(p)&&File.ReadAllText(old)==legacy&&p.Pets[2].Paused,
                    "damaged primary migrates from the valid legacy backup");
                File.WriteAllText(path,@"{""House"":{""Device"":5,""X"":[],""Y"":""NaN""},""HouseHidden"":[],""ParlorOpen"":[],
                    ""Pets"":[{""Inside"":""bad"",""Recent"":""safe""},{""Inside"":true},{}]}");
                p=files.Load();
                Require(!p.HouseHidden&&!p.ParlorOpen&&p.House.Device==""&&p.House.Resolve(right,96)==start&&
                    p.Pets[0].Recent=="safe"&&!p.Pets[0].Inside&&p.Pets[1].Inside,
                    "bad geometry or visibility cannot erase the rest of a profile");
            }finally{
                foreach(string name in new[]{path,path+".bak",old}){
                    File.Delete(name);File.Delete(name+".tmp");
                }
                Directory.Delete(dir,false);
            }
        }
    }
}
