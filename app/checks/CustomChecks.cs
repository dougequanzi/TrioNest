using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nest {
    internal sealed partial class Room {
        static string LegacyManifest(string source,int count=24){
            var json = new JavaScriptSerializer();
            var data = (Dictionary<string,object>)json.DeserializeObject(source);
            data["schema_version"]=count==44?"0.4":"0.2";
            var props=((object[])data["props"]).Take(6).ToArray();
            foreach(Dictionary<string,object> prop in props){prop.Remove("tip_x");prop.Remove("tip_y");}
            if(count==24)data["props"]=props;
            foreach(Dictionary<string,object> actor in ((Dictionary<string,object>)data["characters"]).Values){
                actor["sprite_count"]=count;
                actor["poses"]=((object[])actor["poses"]).Take(count).ToArray();
            }
            return json.Serialize(data);
        }
        void CheckCustom(){
            string root=Path.Combine(testDir,"custom"),sprites=Path.Combine(root,"sprites"),dragon=Path.Combine(sprites,"feilong"),props=Path.Combine(root,"props");
            string story=Path.Combine(root,"banter.txt"),rush=Path.Combine(root,"cheers.txt"),skin=Path.Combine(root,"skin_manifest.json");
            string idle=Path.Combine(dragon,"01_idle.png"),starFile=Path.Combine(props,"prop_star_gold.png");
            string sit=Path.Combine(dragon,"06_sit.png"),watch=Path.Combine(dragon,"25_watch_up.png");
            var pack=new CustomContent(testDir);
            Directory.CreateDirectory(dragon);Directory.CreateDirectory(props);
            try{
                string scene="0开工！@prop_laptop,1:happy|1稍等。|2来啦！";
                File.WriteAllText(story,"+\r\n"+scene);
                File.WriteAllText(rush,scene);
                var more=Stories("banter",pack);
                Require(more.Length==scripts.Length+1&&more.Last()[0].Sticker=="prop_laptop"&&more.Last()[0].Poses[1]=="happy"
                    &&Stories("cheers",pack).Length==1,"custom append and independent story replacement");
                foreach(string bad in new[]{"0啊|0嗯|2啦","0啊|1嗯|3啦","0啊@0:happy|1嗯|2啦","0啊@bad_prop|1嗯|2啦","0啊||2啦"}){
                    File.WriteAllText(story,scene+"\n"+bad);
                    Require(Stories("banter",pack).Length==scripts.Length,"malformed custom script falls back as a unit");
                }
                File.WriteAllBytes(story,new byte[128*1024+1]);
                Require(pack.Text("banter.txt")==null&&pack.Text("../home.json")==null&&pack.Png("sprites/../bad.png",512)==null,
                    "custom size limits and relative path restrictions");
                string manifest=new Regex(@"""bubble_anchor_x""\s*:\s*\d+").Replace(Art.Read("skin_manifest.json"),"\"bubble_anchor_x\": 300",1);
                File.WriteAllText(skin,manifest);
                using(var custom=new Art(pack)){
                    Require(custom.BubbleAnchor(0,"idle",412).X==44,"custom manifest adjusts anchor");
                }
                File.WriteAllText(skin,manifest.Replace("sprites/feilong/01_idle.png","../01_idle.png"));
                using(var custom=new Art(pack)){
                    Require(custom.BubbleAnchor(0,"idle",412)==art.BubbleAnchor(0,"idle",412),"custom manifest cannot redirect asset paths");
                }
                File.WriteAllText(skin,new Regex(@"""hit_x""\s*:\s*\d+").Replace(
                    new Regex(@"""hit_w""\s*:\s*\d+").Replace(manifest,"\"hit_w\": 1",1),"\"hit_x\": 0",1));
                using(var custom=new Art(pack)){
                    Require(custom.BubbleAnchor(0,"idle",412)==art.BubbleAnchor(0,"idle",412),"reject disconnected skin hit box");
                }
                File.WriteAllText(skin,new Regex(@"""palm_x""\s*:\s*\d+").Replace(manifest,"\"palm_x\": 490",1));
                using(var custom=new Art(pack)){
                    Require(custom.BubbleAnchor(0,"idle",412)==art.BubbleAnchor(0,"idle",412),"reject palm on opposite side of hand");
                }
                Require(art.CanShowCloud(0,"watch_up")&&!art.CanShowCloud(0,"hug")&&!art.CanShowCloud(0,"sit")
                    &&!art.CanShowCloud(2,"watch_up"),"independent cloud only on eligible dragon frames");
                File.WriteAllText(skin,LegacyManifest(manifest,44));
                using(var previous=new Art(pack)){
                    Require(previous.BubbleAnchor(0,"idle",412).X==44&&previous.Resolve(0,"watch_left")=="look_left"&&
                        previous.Resolve(1,"watch_right")=="look_right"&&previous.Resolve(2,"point_left")=="look_left"&&
                        previous.Resolve(0,"comfort_left")=="look_left","44-pose manifest retains anchors and directional fallback");
                }
                File.WriteAllText(skin,LegacyManifest(manifest));
                using(var sprite=Art.New(512,512))using(var g=Graphics.FromImage(sprite)){
                    g.Clear(Color.Lime);sprite.Save(idle,ImageFormat.Png);
                    g.Clear(Color.Cyan);sprite.Save(sit,ImageFormat.Png);
                }
                using(var b=Art.New(220,220))using(var g=Art.PenBoard(b)){
                    using(var legacy=new Art(pack)){
                        Require(legacy.BubbleAnchor(0,"idle",412).X==44&&legacy.Resolve(2,"watch_up")=="sit"
                            &&legacy.Resolve(2,"pass_right")=="idle","legacy 24-frame skin retains anchors and neutral poses");
                        legacy.Draw(g,0,"look_right",110,194,156);
                        Require(b.GetPixel(110,110).ToArgb()==Color.Cyan.ToArgb()&&!legacy.CanShowCloud(0,"look_left"),
                            "legacy seated reaction keeps the user's artwork without another cloud");
                        legacy.Draw(g,0,"pass_left",110,194,156);
                        var l=legacy.StarHand(0,110,194,156,false);
                        var r=legacy.StarHand(0,110,194,156,true);
                        var bound=legacy.HitBounds(0,"idle",156);
                        Require(b.GetPixel(110,110).ToArgb()==Color.Lime.ToArgb()&&l.X<110&&r.X>110
                            &&bound.Contains(l.X-110,l.Y-194)&&bound.Contains(r.X-110,r.Y-194),
                            "legacy throw uses the custom standing pose and separate visible edges");
                        g.Clear(Color.Transparent);
                        legacy.Prop(g,"prop_cloud_scared",110,110,100);
                        Require(b.GetPixel(110,110).A>0,"legacy cloud expression resolves to an available prop");
                    }
                    File.Delete(skin);
                    using(var custom=new Art(pack)){
                        Require(custom.Resolve(0,"watch_up")=="sit"&&custom.Resolve(0,"pass_left")=="idle"&&
                            custom.Resolve(1,"watch_up")=="watch_up","unlisted legacy PNG pack keeps styles local to each actor");
                    }
                    using(var sprite=Art.New(512,512))using(var dg=Graphics.FromImage(sprite)){
                        dg.Clear(Color.Orange);sprite.Save(watch,ImageFormat.Png);
                    }
                    using(var custom=new Art(pack)){
                        custom.Draw(g,0,"watch_up",110,194,156);
                        Require(b.GetPixel(110,110).ToArgb()==Color.Orange.ToArgb()&&custom.Resolve(0,"doze")=="sit",
                            "adding one watch frame keeps all missing frames on the custom seat");
                    }
                    File.Delete(watch);File.Delete(sit);
                }
                using(var prop=Art.New(256,256))using(var g=Graphics.FromImage(prop)){
                    g.Clear(Color.Red);prop.Save(starFile,ImageFormat.Png);
                }
                using(var b=Art.New(220,220))using(var g=Art.PenBoard(b)){
                    using(var custom=new Art(pack)){
                        custom.Draw(g,0,"idle",110,194,156);
                        Require(b.GetPixel(110,110).ToArgb()==Color.Lime.ToArgb(),"custom sprite without manifest");
                        custom.Prop(g,"prop_star_gold",110,110,100);
                        Require(b.GetPixel(110,110).ToArgb()==Color.Red.ToArgb(),"custom prop without manifest");
                    }
                    using(var blank=Art.New(512,512))blank.Save(idle,ImageFormat.Png);
                    using(var custom=new Art(pack)){
                        g.Clear(Color.Transparent);custom.Draw(g,0,"idle",110,194,156);
                        Require(b.GetPixel(110,110).A>0,"transparent custom idle cannot hide a roommate");
                    }
                    File.WriteAllBytes(idle,File.ReadAllBytes(idle).Take(33).ToArray());
                    Require(pack.Png("props/prop_star_gold.png",512)==null,"wrong custom canvas rejected before decoding");
                    using(var custom=new Art(pack)){
                        g.Clear(Color.Transparent);custom.Draw(g,0,"idle",110,194,156);
                        Color actual=b.GetPixel(110,110);
                        g.Clear(Color.Transparent);art.Draw(g,0,"idle",110,194,156);
                        Require(actual.A>0&&actual==b.GetPixel(110,110),"invalid custom PNG falls back to native pose");
                    }
                }
            }finally{
                foreach(var file in new[]{story,rush,skin,idle,sit,watch,starFile})File.Delete(file);
                foreach(var folder in new[]{dragon,sprites,props,root})Directory.Delete(folder,false);
            }
        }
    }
}
