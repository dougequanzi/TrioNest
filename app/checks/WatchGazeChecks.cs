using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace Nest {
    internal sealed partial class Room {
        static void SpotBlock(byte[] pixels,int x,int y,int width,int height){
            for(int j=y;j<y+height;j++)for(int i=x;i<x+width;i++){
                int k=(j*120+i)*4;
                pixels[k]=pixels[k+1]=pixels[k+2]=230;
            }
        }
        void CheckWatchSpots(){
            var f=new WatchFeatures();
            var baseFrame=WatchSolid(120,72,40,40,40);
            for(int i=0;i<=8;i++)f.Push(baseFrame,120,72,i*.25);
            var first=(byte[])baseFrame.Clone();SpotBlock(first,18,15,12,12);
            var second=(byte[])baseFrame.Clone();SpotBlock(second,22,15,12,12);
            Require(!f.Push(first,120,72,2.25).HasSpot,"one sample is insufficient for a target");
            var cue=f.Push(second,120,72,2.5);
            Require(cue.HasSpot&&cue.SpotX<.32&&cue.SpotY<.36,"a rightward moving block still occupies the upper left");
            // Three rows in bin 1 and nine in bin 2 for both frames.
            Require(Math.Abs(cue.SpotY-2.25/8)<.0001,"top weighting does not pull the winning subject down");
            Require(!f.Unchanged(2.75).HasSpot,"a heartbeat cannot repeat a spot");
            for(int type=0;type<7;type++){
                f.Clear();
                for(int i=0;i<=8;i++)f.Push(baseFrame,120,72,i*.25);
                bool clean=true,motion=false;
                for(int i=1;i<=8;i++){
                    var a=(byte[])baseFrame.Clone();
                    if(type==0)SpotBlock(a,12+i*4,60,46,8);
                    if(type==1)SpotBlock(a,12+i*4,16,46,2);
                    if(type==2)SpotBlock(a,12+i*4,1,46,6);
                    if(type==3){SpotBlock(a,8+i*2,24,12,10);SpotBlock(a,78+i*2,24,12,10);}
                    if(type==4)for(int x=0;x<120;x+=10)SpotBlock(a,x+i%5,0,5,72);
                    if(type==5){if(i%2==1)SpotBlock(a,21,22,24,2);SpotBlock(a,92+i,45,2,2);}
                    // Together these two scrolling lines pass the old thin-line check.
                    if(type==6){SpotBlock(a,64-i*5,9,16,4);SpotBlock(a,65-i*5,14,16,4);}
                    var signal=f.Push(a,120,72,2+.25*i);
                    motion|=signal.Kind==WatchKind.Motion;clean&=!signal.HasSpot;
                }
                Require(clean&&(type<5||motion),"reject captions, tickers, title strip, split activity, broad pans and scrolling comments "+type);
            }
            f.Clear();
            for(int i=0;i<=8;i++)f.Push(baseFrame,120,72,i*.25);
            for(int i=1;i<=8;i++){
                var a=(byte[])baseFrame.Clone();
                SpotBlock(a,92-i*4,9,12,8);
                SpotBlock(a,12+i*4,35,12,8);
                var signal=f.Push(a,120,72,2+.25*i);
                if(i>1)Require(signal.HasSpot&&signal.SpotY>.45&&signal.SpotX<.5,
                    "a moving subject below equally strong scrolling text remains in focus "+i);
            }
            f.Clear();
        }
        void CheckWatchGaze(){
            CheckWatchSpots();
            CareFixture();
            var area=pets[0].WorkArea;
            var window=new Rectangle(-1920,-120,1920,1080);
            var still=new WatchCue{Kind=WatchKind.Still,Duration=1};
            var move=new WatchCue{Kind=WatchKind.Motion,Strength=22,Direction=1,Motion=.05};
            var hot=new WatchCue{Kind=WatchKind.Motion,Strength=20,Direction=1,Motion=.08,HasSpot=true,SpotX=.19,SpotY=.26};
            try{
                var live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){
                    p.ClearWatching();p.WorkArea=window;p.DragAt(new Point(-520+p.Id*185,900));
                    live.Enter(p.Id);
                }
                live.Step(pets,move,2,false,false,false,-1,window);
                Require(pets.All(p=>p.WatchPose=="watch_left"),"right cluster faces the window during a rightward pan on a negative monitor");
                var cat=pets[2];
                cat.WatchOffset=new Size(-1500,0);
                live.Step(pets,move,2.07,false,false,false,-1,window);
                Require(cat.WatchPose=="watch_right"&&pets[1].WatchPose=="watch_left","a display offset overrides home coordinates even inside the pose hold");
                cat.WatchOffset=Size.Empty;
                live.Step(pets,move,2.12,false,false,false,-1,new Rectangle(-250,0,250,440));
                Require(pets[0].WatchPose=="watch_right","window movement reprojects a cached reaction");
                cat.DragAt(new Point(-960,900));
                live.Step(pets,still,3,false,false,false,-1,window);
                Require(cat.WatchPose=="watch_up","a centred viewer looks up");
                var neutral=new WatchActor();
                live.Describe(2,neutral,3);
                Require(String.IsNullOrEmpty(neutral.Last),"moving seats and an unfocused pan cannot manufacture a tracking reaction");
                bool stable=true;
                for(int i=0;i<10;i++){
                    cat.DragAt(new Point(-960+(i%2==0?65:-65),900));
                    live.Step(pets,still,3.2+i*.12,false,false,false,-1,window);
                    stable&=cat.WatchPose=="watch_up";
                }
                Require(stable,"small changes near the centre do not alternate head turns");
                live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){
                    p.ClearWatching();p.DragAt(new Point(-1150+190*p.Id,890));
                    live.Enter(p.Id);
                }
                var a=new WatchActor();
                live.Step(pets,hot,8,true,false,false,-1,window);
                live.Describe(2,a,8);
                Require(a.Focus=="画面左上"&&cat.WatchPose=="watch_left"&&pets[1].WatchPose=="look_right"&&pets[0].WatchPose=="watch_right",
                    "cat follows a hotspot first, whale glances at the cat, dragon favours centre");
                for(int i=1;i<=5;i++)live.Step(pets,hot,8+i*.25,true,false,false,-1,window);
                live.Describe(1,a,9.25);
                Require(a.Focus=="画面左上"&&a.Reason.Contains(Art.Names[2])&&pets[1].WatchPose=="watch_left"&&live.Hops(1)<0,
                    "whale follows a visible glance without a second dose of emotion");
                var opposite=new WatchCue{Kind=WatchKind.Motion,HasSpot=true,SpotX=.86,SpotY=.22,Motion=.06};
                live.Step(pets,opposite,9.5,true,false,false,-1,window);
                live.Step(pets,opposite,9.75,true,false,false,-1,window);
                live.Describe(1,a,9.75);
                Require(a.Focus=="画面右上"&&a.Reason.Contains(Art.Names[2])&&pets[1].WatchPose=="watch_right",
                    "joint attention follows the moving target instead of the first position");
                live.Step(pets,move,10,true,false,false,-1,window);
                live.Describe(1,a,10);
                Require(!a.Reason.Contains(Art.Names[2]),"a direction alone cannot sustain joint attention");
                live.Step(pets,still,11,false,false,false,-1,window);
                live.Describe(1,a,11);
                Require(a.Focus=="画面中央"&&!a.Reason.Contains(Art.Names[2]),"stale or disabled shared attention expires");
                live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){
                    p.ClearWatching();p.DragAt(new Point(-600+p.Id*h*2/3,900));live.Enter(p.Id);
                }
                var cut=new WatchCue{Kind=WatchKind.Cut,Fresh=true,Strength=40};
                live.Step(pets,cut,2,true,true,false,-1,window);
                foreach(double t in new[]{2.5,3,3.4,4.4})live.Step(pets,still,t,true,true,false,-1,window);
                Require(live.Paired&&cat.WatchPose=="comfort_left"&&pets[0].WatchPose=="look_right",
                    "nearby left comfort and rightward roommate gaze are still allowed at right edge");
                live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){p.ClearWatching();live.Enter(p.Id);}
                bool faces=true,points=false;
                for(int i=0;i<540;i++){
                    var motion=new WatchCue{Kind=WatchKind.Motion,Motion=.01,Strength=18,Direction=i%3==0?1:0};
                    live.Step(pets,motion,2+i*.25,false,true,false,-1,window);
                    foreach(var p in pets){
                        faces&=p.WatchPose!="watch_right"&&p.WatchPose!="look_right"&&p.WatchPose!="point";
                        points|=p.WatchPose=="point_left";
                    }
                }
                Require(faces&&points,"right edge leisure and periodic pointing respect the screen through 135 seconds");
                GazePreview();
                // Integration: use the real detector, offset player geometry
                // and repeated UI ticks between samples. No synthetic direction.
                live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){
                    p.ClearWatching();p.DragAt(new Point(-550+p.Id*160,885));live.Enter(p.Id);
                }
                var detector=new WatchFeatures();
                for(int n=0;n<=8;n++)detector.Push(WatchSolid(120,72,40,40,40),120,72,n*.25);
                int correct=0;
                for(int n=0;n<12;n++){
                    var frame=WatchSolid(120,72,40,40,40);
                    SpotBlock(frame,11+n*3,14,12,12);
                    var cue=detector.Push(frame,120,72,2.25+n*.25);
                    for(int tick=0;tick<3;tick++){
                        live.Step(pets,cue,2.25+n*.25+.08*tick,false,false,false,-1,window);
                        if(cue.HasSpot&&cue.Direction>0&&pets.All(p=>p.WatchPose=="watch_left"))correct++;
                    }
                }
                Require(correct>=24,"moving-right pixel region to the left of all three is tracked left across UI ticks");
                detector.Clear();
            }finally{
                foreach(var p in pets){p.WorkArea=area;p.ClearWatching();}
                Fresh();
            }
        }
    }
}
