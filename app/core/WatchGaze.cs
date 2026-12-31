using System;
using System.Drawing;

namespace Nest {
    internal static partial class EmotionEngine {
        internal sealed partial class LiveRoom {
            // The window stays on the UI side. A target is always expressed in
            // fractions of that window, never as a motion vector or desktop pixel.
            sealed class Gaze {
                internal double X=.5,Y=.5,LastSpot=-100,Exposed=-100,NextShare;
                internal int Side,Following=-1,Observing=-1;
                internal double WatchingSince,Until;
                internal bool Tracking,Showing;
                internal string Pose {get{return Side<0?"watch_left":Side>0?"watch_right":"watch_up";}}
                internal string Point {get{return Side<0?"point_left":Side>0?"point":"lean_in";}}
                internal string Region {
                    get{
                        if(!Tracking)return "画面中央";
                        if(Y<.36)return X<.39?"画面左上":X>.61?"画面右上":"画面上方";
                        if(Y>.63)return X<.39?"画面左下":X>.61?"画面右下":"画面下方";
                        return X<.39?"画面左侧":X>.61?"画面右侧":"画面中央";
                    }
                }
                internal void Reset(){
                    X=Y=.5;Tracking=Showing=false;Exposed=LastSpot=-100;
                    Observing=Following=-1;Side=0;
                }
                internal void Aim(Pet pet,Rectangle window,WatchCue cue,double t,double dt){
                    int id=pet.Id;
                    if(cue.Kind==WatchKind.Warmup||cue.Kind==WatchKind.Cut||cue.Kind==WatchKind.Rhythm){
                        Reset();
                    }else if(Following<0){
                        if(cue.HasSpot&&cue.Kind==WatchKind.Motion){
                            if(t-LastSpot>.6)Exposed=t;
                            LastSpot=t;
                            // The cat locks on first. The dragon favours a steady
                            // subject, and the whale takes longer to disengage.
                            if(t-Exposed>=(id==2?0:id==0?.25:.45)){
                                double gain=1-Math.Exp(-dt/(id==2?.13:id==0?.34:.5));
                                X+=(cue.SpotX-X)*gain;Y+=(cue.SpotY-Y)*gain;
                                Tracking=true;
                            }
                        }else if(t-LastSpot>(id==2?1.1:id==0?.7:.85)){
                            X=Y=.5;Tracking=false;
                        }
                    }
                    // Dead band with a smaller release threshold. Recompute from
                    // the *displayed* seat even when the frame has not changed.
                    double dx=window.Left+window.Width*X-pet.DisplayFeet.X;
                    double band=Math.Min(window.Width*.15,Math.Max(window.Width*.055,pet.BodyHeight*.32));
                    if(Math.Abs(dx)<band*(Side==Math.Sign(dx)?.56:1))Side=0;
                    else Side=Math.Sign(dx);
                }
            }

            // Read the previous visible gesture before calculating anybody's
            // next target. No order advantage, feedback loop or extra emotion.
            void JointAttention(Pet[] pets,WatchCue cue,double t,bool social,int pressed){
                for(int i=0;i<3;i++){
                    var s=seats[i];if(s==null)continue;
                    var eye=s.Eye;
                    bool free=social&&cue.Kind==WatchKind.Motion&&i!=pressed&&i!=leader&&i!=helper;
                    if(eye.Following>=0){
                        if(free&&cue.HasSpot&&eye.Following!=pressed&&t<eye.Until&&Connected(pets,i,eye.Following)){
                            var source=seats[eye.Following].Eye;
                            if(source.Showing&&t-source.LastSpot<=.55){
                                eye.X=source.X;eye.Y=source.Y;eye.LastSpot=t;
                                s.Focus=-1;continue;
                            }
                        }
                        eye.Reset();
                    }
                    int to=s.Focus;
                    if(!free||!cue.HasSpot||to<0||to==pressed||!Connected(pets,i,to)||t<eye.NextShare){
                        eye.Observing=-1;continue;
                    }
                    if(eye.Observing!=to){eye.Observing=to;eye.WatchingSince=t;continue;}
                    var model=seats[to].Eye;
                    if(!model.Showing||t-model.LastSpot>.55||t-eye.WatchingSince<(i==1?.7:1.0))continue;
                    eye.Following=to;eye.X=model.X;eye.Y=model.Y;
                    eye.Tracking=true;eye.Observing=-1;eye.LastSpot=t;
                    eye.Until=t+1.65;eye.NextShare=t+8;
                    s.Focus=-1;
                }
            }
            void DirectEyes(Pet[] pets,Rectangle window,WatchCue cue,double t,double dt,int pressed){
                for(int i=0;i<3;i++){
                    var s=seats[i];if(s==null||i==pressed)continue;
                    s.Eye.Aim(pets[i],window,cue,t,dt);
                }
            }
        }
    }
}
