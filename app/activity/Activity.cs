using System;
using System.Linq;

namespace Nest {
    internal sealed partial class Room {
        readonly ActivityHub jobs;
        readonly WorkTrack[] tracks={new WorkTrack(),new WorkTrack(),new WorkTrack()};
        readonly double[] nextWorkVoice=new double[3];
        int workVoice=-1;
        double nextActivity,nextSpeech;
        static readonly int[] priority={0,1,5,2,2,4};
        void ToggleActivity(bool value){
            ResetCare();seenCare.Clear();state.LinkActivity=value;
            jobs.Enable(value);nextActivity=0;
            EndHover();SilenceWork();
            foreach(var track in tracks)track.Reset();
            if(book!=null&&!book.IsDisposed&&book.Visible)book.Pulse(true);
            Draw();Save();
        }
        void SilenceWork(){
            if(workVoice>=0&&speaker==workVoice){speaker=-1;balloon.Hide();}
            workVoice=-1;
        }
        void PauseWork(){
            ResetCare();SilenceWork();jobs.Rebase();nextActivity=0;
            foreach(var track in tracks)track.Reset();
            foreach(var pet in pets)pet.OnDuty=JobState.Unknown;
        }
        void PollActivity(double tick){
            if(!state.LinkActivity||away)return;
            if(tick<nextActivity&&jobs.Revision==observedJobs)return;
            nextActivity=tick+.16;
            bool open=book!=null&&!book.IsDisposed&&book.Visible;
            for(int i=0;i<3;i++){
                int source=SourceOf(i);
                if(source>=0&&(open||(!Focused&&Present(pets[i]))))jobs.Request(source,false);
            }
            ObserveJobs(DateTime.UtcNow);
        }
        int observedJobs=-1;
        void ObserveJobs(DateTime utc){
            observedJobs=jobs.Revision;
            for(int i=0;i<3;i++){
                var p=pets[i];var t=tracks[i];
                int source=SourceOf(i);
                var s=source<0?Offline:jobs.Get(source);
                if(workVoice==i&&t.Signal!=null&&(s.State!=t.Signal.State||s.Key!=t.Signal.Key))SilenceWork();
                long before=t.Events;
                // Keep the work clock across a trip home, but never queue a desktop
                // announcement or preempt another speaker for an indoor event.
                t.Observe(s,now,utc,state.LinkActivity&&!Focused&&!away&&Present(p));
                if(p.Pref.Inside)t.HasCue=false;
                WatchCare(i,s,t.Events!=before);
            }
            RespectWork();
        }
        // The reaction is a visual overlay. It never calls Start/Stop or trains a preference.
        JobState Reaction(Pet p){
            if(Caring&&p==players[1]&&scene!="after"&&CareEnabled&&Shown(p)&&!p.Held)return JobState.Running;
            bool busyScene=scene!=null&&!(automaticScene&&Playing&&players!=null&&!players.Contains(p));
            if(!state.LinkActivity||Focused||away||!Shown(p)||busyScene||p.Held||p==grabbed||
               p.Bedtime||p.SettleAfter>=0||(p.Act!="idle"&&now<p.ProtectedUntil)||(!p.Free&&p.Act!="work"))return JobState.Unknown;
            return tracks[p.Id].Acting(now);
        }
        void WorkSpeech(){
            if(workVoice>=0&&tracks[workVoice].Acting(now)==JobState.Running&&
               tracks.Where((t,i)=>Shown(pets[i])).Any(t=>t.HasCue&&t.Acting(now)==JobState.Waiting&&now<=t.SpeakUntil)){
                SilenceWork();nextSpeech=now;
            }
            if(workVoice>=0&&(state.Mode!=Mode.Playful||state.Ghost||menu.Visible||grabbed!=null||
                Reaction(pets[workVoice])==JobState.Unknown))SilenceWork();
            if(!state.LinkActivity||state.Mode!=Mode.Playful||away||state.Hidden||state.Ghost||
                InStudio||(book!=null&&book.Visible)||tip.Visible||menu.Visible||scene!=null||grabbed!=null||
                speaker>=0||now<nextSpeech)return;
            int best=-1,rank=0;
            for(int i=0;i<3;i++){
                var t=tracks[i];JobState job=Reaction(pets[i]);
                if(job==JobState.Unknown||!t.HasCue||now>t.SpeakUntil||priority[(int)job]<=rank)continue;
                if(now<nextWorkVoice[i]&&job!=JobState.Waiting&&job!=JobState.Failed)continue;
                rank=priority[(int)job];best=i;
            }
            if(best<0)return;
            var chosen=tracks[best];var signal=chosen.Signal;
            chosen.HasCue=false;nextSpeech=now+3.6;nextWorkVoice[best]=now+(signal.Active?3:15);
            string prop=signal.State==JobState.Failed?"prop_cloud_panic":signal.State==JobState.Waiting?"prop_question":
                signal.State==JobState.Done?"prop_star_gold":signal.State==JobState.Running?"prop_laptop":null;
            Say(best,WorkArt.Line(best,signal),prop);workVoice=best;
        }
    }
}
