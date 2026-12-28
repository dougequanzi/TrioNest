using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nest {
    internal sealed partial class Room {
        void CheckCustom(){
            string root=Path.Combine(testDir,"custom"),sprites=Path.Combine(root,"sprites"),dragon=Path.Combine(sprites,"feilong"),props=Path.Combine(root,"props");
            string story=Path.Combine(root,"banter.txt"),rush=Path.Combine(root,"cheers.txt"),skin=Path.Combine(root,"skin_manifest.json");
            string idle=Path.Combine(dragon,"01_idle.png"),starFile=Path.Combine(props,"prop_star_gold.png");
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
                File.Delete(skin);
                using(var sprite=Art.New(512,512))using(var g=Graphics.FromImage(sprite)){
                    g.Clear(Color.Lime);sprite.Save(idle,ImageFormat.Png);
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
                foreach(var file in new[]{story,rush,skin,idle,starFile})File.Delete(file);
                foreach(var folder in new[]{dragon,sprites,props,root})Directory.Delete(folder,false);
            }
        }
    }
}
