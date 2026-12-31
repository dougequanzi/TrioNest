using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace Nest {
    internal sealed partial class Room {
        // Offscreen examples use live poses and focus labels, driven by
        // synthetic target coordinates only. No captured window is rendered.
        void GazePreview(){
            var area=new Rectangle(0,0,900,240);
            var ink=Color.FromArgb(51,47,90);
            var muted=Color.FromArgb(108,104,144);
            var spot=new WatchCue{Kind=WatchKind.Motion,Motion=.08,Direction=1,Strength=20,HasSpot=true,SpotX=.19,SpotY=.29};
            var live=new EmotionEngine.LiveRoom();
            using(var sheet=Art.New(948,820))
            using(var g=Art.PenBoard(sheet)){
                g.Clear(Color.FromArgb(247,246,252));
                for(int row=0;row<3;row++){
                    int y=21+row*266;
                    if(row!=2){
                        live=new EmotionEngine.LiveRoom();
                        foreach(var p in pets){
                            p.ClearWatching();p.WorkArea=area;live.Enter(p.Id);
                            p.DragAt(new Point(row==0?550+p.Id*139:333+p.Id*196,210));
                        }
                    }
                    if(row==0)live.Step(pets,new WatchCue{Kind=WatchKind.Motion,Direction=1,Motion=.1},2,false,false,false,-1,area);
                    if(row==1)live.Step(pets,spot,8,true,false,false,-1,area);
                    if(row==2)for(int i=1;i<=5;i++)live.Step(pets,spot,8+i*.25,true,false,false,-1,area);
                    var save=g.Save();g.TranslateTransform(24,y);
                    using(var card=Art.Round(new RectangleF(0,0,900,246),22))
                    using(var fill=new SolidBrush(row==0?Color.FromArgb(232,238,254):row==1?Color.FromArgb(245,237,254):Color.FromArgb(232,246,246)))
                        g.FillPath(fill,card);
                    string title=row==0?"01    画面向右移动，三只仍朝窗口中心看":row==1?"02    左上角动了！猫猫先看，肥鱼回头瞧她":"03    1.25 秒后，肥鱼也顺着猫猫的视线看过去";
                    LedgerPaint.Label(g,title,18,ink,23,9,795,34,true);
                    int x=row==0?450:171,cy=row==0?120:70;
                    using(var pen=new Pen(Color.FromArgb(176,108,94,194),2))
                    using(var dot=new SolidBrush(Color.FromArgb(111,94,193))){
                        g.DrawEllipse(pen,x-13,cy-13,26,26);
                        g.FillEllipse(dot,x-5,cy-5,10,10);
                    }
                    LedgerPaint.Mid(g,row==0?"窗口中央":"局部动静",14,muted,x-49,cy+16,98,25,true);
                    for(int i=0;i<3;i++){
                        var pet=pets[i];var a=new WatchActor();
                        live.Describe(i,a,row==0?2:row==1?8:9.25);
                        int at=pet.DisplayFeet.X;
                        art.Draw(g,i,pet.WatchPose,at,210,150);
                        if(i==0&&art.CanShowCloud(i,pet.WatchPose))art.Prop(g,pet.WatchCloud,at+60,137,32);
                        LedgerPaint.Mid(g,Art.Names[i]+" · "+a.Focus,13.5f,Art.Accent[i],at-71,211,142,27,true);
                    }
                    g.Restore(save);
                }
                sheet.Save("watch-gaze.png",ImageFormat.Png);
            }
            using(var sheet=Art.New(884,660))
            using(var g=Art.PenBoard(sheet)){
                g.Clear(Color.FromArgb(247,246,252));
                string[] keys={"watch_left","watch_right","point_left","comfort_left"};
                for(int j=0;j<4;j++){
                    int x=116+217*j;
                    LedgerPaint.Mid(g,(45+j)+"   "+Gallery.PoseLabel(keys[j]),17,ink,x-100,13,200,34,true);
                    for(int i=0;i<3;i++)art.Draw(g,i,keys[j],x,239+200*i,187);
                }
                sheet.Save("watch-poses.png",ImageFormat.Png);
            }
        }
    }
}
