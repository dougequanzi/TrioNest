using System.Drawing;
using System.Drawing.Imaging;

namespace Nest {
    internal sealed partial class Room {
        void CheckWatchBreath(){
            using(var sheet=Art.New(900,570)){
                using(var g=Art.PenBoard(sheet)){
                    g.Clear(LedgerPaint.Paper);
                    for(int i=0;i<3;i++){
                        Require(art.CanWatchBlink(i,"watch_up")&&!art.CanWatchBlink(i,"lean_in")&&
                            !art.CanWatchBlink(i,"idle"),"eyelids limited to the original seated pose "+i);
                        float x=150+300*i;
                        art.Draw(g,i,"watch_up",x,275,260);
                        art.Draw(g,i,"watch_up",x,555,260);
                        art.DrawWatchBlink(g,i,x,555,260);
                        int lo=99,hi=0;
                        for(int n=0;n<80;n++){
                            int dy=Pet.Breath(.095*n,i,207);
                            if(dy<lo)lo=dy;
                            if(dy>hi)hi=dy;
                        }
                        Require(lo==0&&hi==2,"watch breathing stays within two pixels at 150% "+i);
                    }
                }
                sheet.Save("watch-blink.png",ImageFormat.Png);
            }
        }
    }
}
