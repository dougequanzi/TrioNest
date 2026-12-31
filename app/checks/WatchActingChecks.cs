using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace Nest {
    internal sealed partial class Room {
        // The whole run is virtual time, using tiny synthetic frames and the
        // actual feature detector. No capture, timers, file or model inputs.
        void CheckWatchActing(){
            CareFixture();
            var area=pets[0].WorkArea;
            try{
                var live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){
                    p.ClearWatching();p.Life.Fun=50;p.Life.Energy=75;
                    p.Place(area.Left+area.Width/2+(p.Id-1)*1.17f*h,area.Bottom-4,area,h,false);
                    live.Enter(p.Id);
                }
                const int width=40,height=24;
                var detector=new WatchFeatures();
                var pixels=new byte[width*height*4];
                for(int k=0;k<pixels.Length;k+=4){
                    pixels[k]=pixels[k+1]=pixels[k+2]=90;pixels[k+3]=255;
                }
                var poses=new HashSet<string>();
                int onsets=0,motion=0;
                var late=new int[3];
                var previous=new string[3];
                for(int i=0;i<7200;i++){
                    for(int k=0;k<pixels.Length/20;k+=4)
                        pixels[k]=pixels[k+1]=pixels[k+2]=(byte)(90+45*(i%2));
                    double t=i*.25;
                    var cue=detector.Push(pixels,width,height,t);
                    if(cue.Fresh)onsets++;
                    if(cue.Kind==WatchKind.Motion)motion++;
                    live.Step(pets,cue,t,false,true,false);
                    foreach(var p in pets){
                        poses.Add(p.WatchPose);
                        if(t>=1500&&p.WatchPose!="watch_up"&&previous[p.Id]!=p.WatchPose)late[p.Id]++;
                        previous[p.Id]=p.WatchPose;
                    }
                }
                detector.Clear();
                Require(onsets==1&&motion>7100&&late.All(n=>n>=20)&&!poses.Contains("startled"),
                    "one onset in 30 minutes of small motion still sustains each viewer in the final five minutes");
                Require(new[]{"popcorn","snack","stretch","rub_eyes","point","point_left"}.All(poses.Contains),
                    "viewers snack, stretch, rub their eyes and point over a long screening");
                var actor=new WatchActor();
                live.Describe(2,actor,1800);
                Require(actor.Focus=="画面中央"&&!String.IsNullOrEmpty(actor.Last)&&actor.Ago>=0&&actor.Ago<15&&
                    actor.Levels.All(v=>v>=0&&v<=100),"the panel can identify recent visible reactions and bounded emotions");
                actor.Levels[0]=-1;
                live.Step(pets,new WatchCue{Kind=WatchKind.Still,Duration=20},1820,true,true,false);
                var paused=new WatchActor();
                live.Describe(2,paused,1820);
                Require(pets[0].WatchPose=="watch_right"&&pets[1].WatchPose=="watch_up"&&pets[2].WatchPose=="watch_left"&&paused.Reason=="画面静止"&&
                    paused.Last==actor.Last&&Math.Abs(paused.Ago-actor.Ago-20)<.001&&paused.Levels[0]>=0,
                    "the quiet overlay keeps the last actual reaction, its age and a copy of the simulated emotions");

                var small=new WatchCue{Kind=WatchKind.Motion,Motion=.008,Strength=22,Fresh=true};
                var cut=new WatchCue{Kind=WatchKind.Cut,Strength=64,Fresh=true};
                live=new EmotionEngine.LiveRoom();
                foreach(var p in pets){p.ClearWatching();live.Enter(p.Id);}
                live.Step(pets,small,9.75,true,true,false);
                live.Step(pets,small,10.25,true,true,false);
                live.Step(pets,small,11.1,true,true,false);
                live.Step(pets,cut,12,true,true,false);
                Require(!live.Paired&&pets[2].WatchPose=="startled"&&live.Received(2)==64,
                    "a subtle movement and a glance do not steal a later major cut");
                int reactions=0,alarms=0;
                string last=pets[2].WatchPose;
                for(int i=1;i<=240;i++){
                    double t=12+i*.25;
                    live.Step(pets,new WatchCue{Kind=WatchKind.Rhythm,Strength=64,Duration=i*.25},t,false,true,false);
                    string current=pets[2].WatchPose;
                    if(current!=last){
                        if(current=="startled")alarms++;
                        if(t>=30&&current!="watch_up")reactions++;
                        last=current;
                    }
                }
                Require(alarms==0&&reactions>=4,"a minute of rapid edits has soft reactions without repeated frights");

                // Ordinary three-second edits are separate onsets, not bursts.
                // After adaptation the displayed tension can remain high even
                // when each subsequent edit has very little effect.
                live=new EmotionEngine.LiveRoom();live.Enter(2);
                pets[2].ClearWatching();last=null;alarms=0;reactions=0;
                for(int i=0;i<480;i++){
                    bool edit=i%12==0;
                    var cue=edit?new WatchCue{Kind=WatchKind.Cut,Strength=64,Fresh=true}:
                        new WatchCue{Kind=WatchKind.Motion,Strength=22,Motion=.008,Fresh=i%12==3};
                    live.Step(pets,cue,i*.25,false,true,false);
                    string current=pets[2].WatchPose;
                    if(current!=last){
                        if(current=="startled")alarms++;
                        if(i>240&&current!="watch_up")reactions++;
                        last=current;
                    }
                }
                Require(alarms==1&&reactions>=4,"normal repeated edits adapt without freezing or jumping on a timer");

                // Force a short pose change inside the jump with synthetic cues.
                // The pose guard must not hold the motion clock or re-arm itself.
                live=new EmotionEngine.LiveRoom();live.Enter(0);
                var dragon=pets[0];dragon.ClearWatching();
                var steady=new WatchCue{Kind=WatchKind.Still};
                live.Step(pets,cut,12,false,false,false);
                live.Step(pets,new WatchCue{Kind=WatchKind.Warmup},12.30,false,false,false);
                float peak=dragon.WatchLift;
                Require(peak>0&&dragon.WatchPose=="watch_up"&&dragon.WatchShake==0,
                    "a synthetic pose change lands at the peak of the jump");
                live.Step(pets,steady,12.50,false,false,false);
                live.Describe(0,actor,12.50);
                Require(dragon.WatchPose=="watch_up"&&dragon.WatchLift>0&&dragon.WatchLift<peak&&
                    dragon.WatchShake!=0&&dragon.WatchCloud=="prop_cloud_scared"&&actor.Reason=="突然转场",
                    "pose hold still updates lift, cloud, shake and observer reason");
                live.Step(pets,steady,12.68,false,false,false);
                Require(dragon.WatchPose=="watch_up"&&dragon.WatchLift==0&&dragon.WatchShake==0,
                    "lift and shake expire before the pose hold ends");
                live.Step(pets,steady,12.74,false,false,false);
                Require(dragon.WatchPose=="lean_in","held pose releases on its original deadline");

                // Same wave under three layouts. Samples after the cut must
                // leave time for both neighbours to notice the gesture.
                cut.Strength=40;
                for(int layout=0;layout<3;layout++){
                    live=new EmotionEngine.LiveRoom();
                    foreach(var p in pets){
                        p.ClearWatching();live.Enter(p.Id);
                        p.WorkArea=new Rectangle(0,0,18*h,6*h);
                        p.DragAt(new Point((1+p.Id*(layout==0?1:6))*h,5*h));
                    }
                    if(layout==2)pets[2].WorkArea=new Rectangle(18*h,0,18*h,6*h);
                    live.Step(pets,cut,2,true,true,false);
                    live.Step(pets,small,2.5,true,true,false);
                    live.Step(pets,new WatchCue{Kind=WatchKind.Color,Strength=18,Fresh=true},3,true,true,false);
                    live.Step(pets,small,3.4,true,true,false);
                    live.Describe(2,actor,3.4);
                    if(layout==0){
                        Require(live.Paired&&live.Hops(2)==1&&live.Hops(1)==2&&actor.Focus==Art.Names[0],
                            "small changes during a cut preserve two hops and a nearby expression of care");
                        // Disable social interaction just after a turn to a neighbour.
                        string held=dragon.WatchPose;
                        live.Describe(0,actor,3.4);
                        string lastSeen=actor.Last;
                        live.Step(pets,small,3.5,false,true,false);
                        live.Describe(0,actor,3.5);
                        Require(!live.Paired&&held=="look_right"&&dragon.WatchPose==held&&
                            dragon.WatchCloud=="prop_cloud_scared"&&actor.Reason=="从惊讶中平复"&&
                            actor.Last==lastSeen&&actor.Ago>.09,
                            "ending a duet updates the cloud without crediting a suppressed turn");
                    }
                    else if(layout==1)
                        Require(!live.Paired&&live.Hops(2)==1&&live.Hops(1)==2&&
                            Math.Abs(live.Received(2)-23*.35*.5)<.001&&Math.Abs(live.Received(1)-23*.12*.25)<.001&&
                            actor.Focus==Art.Names[0]&&pets.All(p=>p.WatchPose!="comfort"&&p.WatchPose!="comfort_left"),
                            "distant viewers on one screen exchange weaker glances without reaching across the screen");
                    else Require(!live.Paired&&live.Hops(2)==0&&actor.Focus=="画面中央",
                        "a cat on a separate display sees the picture but receives no social signal");
                }
            }finally{
                foreach(var p in pets){p.WorkArea=area;p.ClearWatching();}
                Fresh();
            }
        }
    }
}
