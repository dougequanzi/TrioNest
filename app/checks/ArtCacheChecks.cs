using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckArtCache(){
            var pack=new CustomContent(testDir);
            var sample=new Art(pack);
            using(var canvas=Art.New(220,220))
            using(var g=Art.PenBoard(canvas)){
                using(sample){
                    using(var view=new Gallery(sample,0)){
                        view.Show();
                        using(var page=Art.New(view.Width,view.Height)){
                            var rect=new Rectangle(Point.Empty,view.Size);
                            var buttons=view.Controls.OfType<Button>().ToArray();
                            Action repaint=delegate{
                                view.DrawToBitmap(page,rect);
                                int loaded=sample.DecodeCount;
                                view.DrawToBitmap(page,rect);
                                Require(sample.DecodeCount==loaded,"repainting a full gallery page needs no PNG decodes");
                            };
                            for(int i=0;i<3;i++){
                                // Switching actors keeps the selected chapter.
                                view.SelectPet(i);
                                repaint();
                                string chapter=i%2==0?"陪看与互动":"日常";
                                buttons.Single(b=>b.Text.StartsWith(chapter)).PerformClick();
                                repaint();
                            }
                            view.SelectPet(3);
                            repaint();
                        }
                    }
                    int total=Art.PoseKeys.Length*3+Art.PropKeys.Length;
                    Require(sample.DecodeCount==total&&sample.CachedFrames<total&&sample.CachedBytes>0&&
                        sample.PeakBytes<=Art.CacheLimit,"every gallery asset decoded once, cold frames released within budget");
                    report.AppendLine("INFO  gallery images "+sample.DecodeCount+", retained "+sample.CachedFrames+
                        ", evicted "+(sample.DecodeCount-sample.CachedFrames)+", peak decoded pixel bytes "+
                        sample.PeakBytes+" / "+Art.CacheLimit);
                    g.Clear(Color.Transparent);
                    sample.Draw(g,0,"idle",110,194,156);
                    Require(sample.DecodeCount==total+1&&canvas.GetPixel(110,110).A>0,"cold pose re-decodes after eviction");
                    bool reused=true;
                    foreach(string pose in Art.PoseKeys){
                        sample.Draw(g,1,pose,110,194,156);
                        int loaded=sample.DecodeCount;
                        sample.Draw(g,0,"idle",110,194,156);
                        reused&=sample.DecodeCount==loaded;
                    }
                    Require(reused&&sample.DecodeCount>total+sample.CachedFrames,"a frequently reused pose survives LRU pressure");
                }
                sample.Dispose();
                bool closed=false;
                try{sample.Draw(g,0,"idle",110,194,156);}
                catch(ObjectDisposedException){closed=true;}
                Require(closed&&sample.CachedBytes==0&&sample.CachedFrames==0,"disposing art twice releases all pixels and prevents reloading");
                CheckLegacyReload(pack,canvas,g);
            }
        }

        void CheckLegacyReload(CustomContent pack,Bitmap canvas,Graphics g){
            string root=Path.Combine(testDir,"custom"),sprites=Path.Combine(root,"sprites"),folder=Path.Combine(sprites,"feilong");
            string skin=Path.Combine(root,"skin_manifest.json"),idle=Path.Combine(folder,"01_idle.png"),sit=Path.Combine(folder,"06_sit.png");
            Directory.CreateDirectory(folder);
            try{
                File.WriteAllText(skin,LegacyManifest(Art.Read("skin_manifest.json")));
                using(var source=Art.New(512,512))
                using(var pen=Graphics.FromImage(source)){
                    pen.Clear(Color.Lime);source.Save(idle,ImageFormat.Png);
                    pen.Clear(Color.Cyan);source.Save(sit,ImageFormat.Png);
                }
                using(var legacy=new Art(pack)){
                    Require(!legacy.CanWatchBlink(0,"watch_up"),"custom seated fallback has no built-in eyelids");
                    var hand=legacy.StarHand(0,110,194,156,false);
                    for(int id=1;id<3;id++)foreach(string pose in Art.PoseKeys.Take(24))
                        legacy.Draw(g,id,pose,110,194,156);
                    int before=legacy.DecodeCount;
                    g.Clear(Color.Transparent);
                    legacy.Draw(g,0,"look_right",110,194,156);
                    bool seated=canvas.GetPixel(110,110).ToArgb()==Color.Cyan.ToArgb();
                    g.Clear(Color.Transparent);
                    legacy.Draw(g,0,"pass_left",110,194,156);
                    Require(seated&&canvas.GetPixel(110,110).ToArgb()==Color.Lime.ToArgb()&&
                        hand==legacy.StarHand(0,110,194,156,false)&&legacy.DecodeCount==before+2,
                        "evicted v0.2 seat, standing override and hand position survive re-decode");
                }
            }finally{
                File.Delete(sit);File.Delete(idle);File.Delete(skin);
                Directory.Delete(folder,false);Directory.Delete(sprites,false);Directory.Delete(root,false);
            }
        }
    }
}
