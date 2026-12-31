using System;

namespace Nest {
    internal static partial class EmotionEngine {
        internal sealed partial class LiveRoom {
            // Movement has one onset and many samples. A viewer can refocus
            // periodically without starting another surprise or social chain.
            static void Follow(Seat s,Pet pet,WatchCue cue,double t,bool onset){
                if(t<s.NextLook||t-s.Reacted<3.6||t-s.BreakAt<3)return;
                int id=pet.Id;
                var p=Temperament.Cast[id];
                bool moving=cue.Kind==WatchKind.Motion;
                if(moving&&cue.Strength==0&&cue.Motion==0)return;
                double appeal=Limit(1+(50-pet.Life.Fun)*.008,.6,1.4);
                double amount=onset?cue.Strength:Limit(cue.Strength*.4,6,15);
                double interest=amount*p.Motion*appeal;
                s.Add(Interest,interest);s.Add(Excitement,.78*interest);
                s.Add(Joy,.3*amount*p.Share);
                s.Engaged=EmotionEngine.Engaged(s.Engaged,s.Level[Excitement]);
                int cycle=s.Looks++%4;
                // No per-frame randomness. Re-focus a little faster on a pan.
                double interval=id==2?6:id==1?10:8;
                if(t>30&&moving&&cue.Direction==0&&cue.Motion<.025)interval+=.9;
                s.NextLook=t+interval+((s.Looks*7+id)%13)*.22-(cue.Direction!=0?1:0);
                s.LookUntil=t+(id==0?2.7:id==1?2.2:1.9)+((s.Looks*5+id)%7-3)*.09;
                if((cue.HasSpot||cue.Direction!=0)&&(onset||cycle!=2))s.Look="track";
                else if(id==0)s.Look=cycle==1?"point":cycle==3?"relief":"lean_in";
                else if(id==1)s.Look=cycle%2==1?"relief":"lean_in";
                else s.Look=cycle%2==1?"point":"lean_in";
                // A small lean can be noticed, but never consumes the separate
                // cooldown for a visible jump. Only an actual cheer does.
                if(onset){
                    s.Signal=Math.Max(12,Math.Min(16,interest));
                    s.WaveFright=false;
                }
                if(moving&&s.Engaged&&cue.Strength>=40&&t-s.LastBig>=8&&
                    (onset||cycle==3)){
                    s.Display=Round(s.Level[Excitement]*p.Show);
                    s.Fright=false;s.Reacted=s.LastBig=t;s.LookUntil=t;
                    if(onset)s.Signal=s.Display;
                }
            }
            void TakeBreak(Pet[] pets,double t,bool playful){
                for(int id=0;id<3;id++){
                    var s=seats[id];
                    if(s==null||s.Focus>=0||t<s.NextBreak||t<s.LookUntil||t-s.Reacted<5||t-s.Noticed<1.6)continue;
                    int cycle=s.Breaks++%3;
                    s.Leisure=pets[id].Life.Energy<43?"rub_eyes":
                        id==0?(cycle==0?"stretch":cycle==1?"rub_eyes":"popcorn"):
                        id==1?(cycle==0?"popcorn":cycle==1?"stretch":"rub_eyes"):
                        cycle==0?"point":cycle==1?"popcorn":"stretch";
                    s.BreakAt=t;s.LookUntil=t;
                    s.NextBreak=t+(playful?30:38)+(s.Breaks*5+id*7)%17;
                    nextLeisure=t+8;
                    return;
                }
            }
            static string ActionText(string pose){
                switch(pose){
                    case "popcorn":return "抱起爆米花";
                    case "snack":return "偷偷吃一颗";
                    case "stretch":return "伸了个懒腰";
                    case "rub_eyes":return "揉了揉眼睛";
                    case "startled":return "被转场吓到";
                    case "cover_eyes":return "捂住眼睛";
                    case "peek":return "偷偷瞄一眼";
                    case "clap":return "兴奋地拍手";
                    case "point":case "point_left":return "指向画面";
                    case "comfort":case "comfort_left":return "伸手安慰";
                    case "lean_in":return "好奇地前倾";
                    case "relief":return "松了口气";
                    default:return null;
                }
            }
            internal void Describe(int id,WatchActor a,double t){
                var s=seats[id];
                if(s==null)return;
                Array.Copy(s.Level,a.Levels,s.Level.Length);
                int focus=id==leader?helper:id==helper?leader:s.Focus;
                a.Focus=focus<0?s.Eye.Region:who[focus];
                a.Last=s.Latest??String.Empty;
                a.Ago=s.Latest==null?-1:Math.Max(0,t-s.LastVisible);
                a.Reason=s.Reason;
            }
            void Render(Pet[] pets,Pet p,double t,WatchCue cue,bool quiet){
                int id=p.Id;var s=seats[id];
                double age=t-s.Reacted,nod=0;
                string pose="watch_up",reaction=null,reason="等下个镜头";
                var eye=s.Eye;
                bool cloud=false;
                if(cue.Kind==WatchKind.Warmup)reason="适应画面";
                else if(quiet){pose=eye.Pose;reason="画面静止";}
                else if(id==leader||id==helper){
                    var other=pets[id==leader?helper:leader];
                    pose=Toward(p,other);
                    reason=seats[leader].WaveFright?"彼此安慰":"一起庆祝";
                    if(!seats[leader].WaveFright)pose=t-pairAt<1.8?"clap":"relief";
                    else if(id==leader&&t-pairAt>2.1)pose="relief";
                    else if(id==helper&&t-pairAt>.6){
                        if(Math.Abs(other.DisplayFeet.X-p.DisplayFeet.X)<1.7*p.BodyHeight){
                            if(pose=="look_right")pose="comfort";
                            else if(pose=="look_left")pose="comfort_left";
                        }
                        if((pose=="comfort_left"||pose=="look_left")&&t-pairAt<1.4)
                            nod=.016*Math.Sin(Math.PI*(t-pairAt-.6)/.8);
                    }
                    if(pose!=p.WatchPose&&(pose=="look_left"||pose=="look_right"))reaction="转向"+who[other.Id];
                }else if(s.Focus>=0&&Connected(pets,id,s.Focus)){
                    pose=Toward(p,pets[s.Focus]);
                    bool noticed=t-s.Noticed<.65;
                    if(noticed||pose=="watch_up")pose="lean_in";
                    reason=Close(pets,id,s.Focus)?"留意室友":"远远看一眼";
                    if(pose!=p.WatchPose)reaction=(noticed?"注意到":"看向")+who[s.Focus];
                }else if(s.Fright&&age<5.2/Temperament.Cast[id].Recovery){
                    reason="从惊讶中平复";
                    if(age<1.25){
                        pose=s.Display>=70?"startled":s.Display>=30?"lean_in":"watch_up";
                        reason="突然转场";
                    }else if(id==2&&s.Display>=70)pose=age<2?"cover_eyes":"peek";
                    else if(age>3)pose="relief";
                    cloud=id==0&&age<2.9;
                }else if(!s.Fright&&age<1.8&&s.Engaged){pose="clap";reason="跟上节奏";}
                else if(eye.Following>=0){
                    pose=eye.Pose;reason="跟随"+who[eye.Following]+"看";
                }else if(t-s.BreakAt<2.9){
                    pose=s.Leisure=="popcorn"&&t-s.BreakAt>1.35?"snack":s.Leisure=="point"?eye.Point:s.Leisure;
                    reason="放松一下";
                }else if(t<s.LookUntil){
                    pose=s.Look=="track"?eye.Pose:s.Look=="point"?eye.Point:s.Look;
                    reason=eye.Tracking?"追踪局部动作":cue.Kind==WatchKind.Motion?"看向窗口中央":"轻微反应";
                    if(s.Look=="track"&&cue.Kind==WatchKind.Motion&&eye.Tracking&&pose!=p.WatchPose)reaction="追着画面看";
                }else if(cue.Kind==WatchKind.Still&&cue.Duration>7){pose="relief";reason="画面安静";}
                else if(t<s.TintUntil){pose="lean_in";reason="留意色彩";}
                else{
                    pose=eye.Pose;
                    if(eye.Tracking){
                        reason="追踪局部动作";
                        if(cue.HasSpot&&pose!=p.WatchPose)reaction="追着画面看";
                    }
                    else if(cue.Kind==WatchKind.Rhythm||t-lastEdit<4&&consecutiveCuts>=2)reason="连切适应中";
                    else reason="看向窗口中央";
                }

                // Don't flash a one-tick neutral pose between a glance and a
                // stretch. Real cuts and interrupted participation take priority.
                if(pose!=p.WatchPose){
                    // Hold only the sprite. Motion and the observer still use this tick.
                    bool stale=(p.WatchPose=="watch_left"||p.WatchPose=="point_left")&&eye.Side>=0||
                        (p.WatchPose=="watch_right"||p.WatchPose=="point")&&eye.Side<=0;
                    if(!stale&&t-s.PoseSince<.42&&p.WatchPose!=null&&age>0&&!quiet&&
                        cue.Kind!=WatchKind.Warmup&&
                        id!=leader&&id!=helper)pose=p.WatchPose;
                    else s.PoseSince=t;
                }
                if(cloud&&p.WatchCloud!="prop_cloud_scared"&&pose=="watch_up")reaction="小蓝云抖了一下";
                else if(pose==p.WatchPose)reaction=null;
                else if(reaction==null)reaction=ActionText(pose);
                if(reaction!=null){s.Latest=reaction;s.LastVisible=t;}
                eye.Showing=eye.Tracking&&eye.Following<0&&s.Focus<0&&id!=leader&&id!=helper&&
                    (pose==eye.Pose||pose=="point"||pose=="point_left");
                s.Reason=reason;
                p.WatchPose=pose;
                double pulse=age>=0&&age<.6&&!quiet?Math.Sin(Math.PI*age/.6):0;
                p.WatchLift=(float)Math.Max(nod,pulse*(s.Display>=70?.052:s.Display>=30?.018:0));
                p.WatchShake=cloud&&age<.65?(int)Math.Round(3*Math.Sin(age*35)):0;
                if(id==0)p.WatchCloud=cloud?"prop_cloud_scared":
                    s.Level[Joy]>23||pose=="relief"?"prop_cloud_happy":"prop_cloud_curious";
            }
        }
    }
}
