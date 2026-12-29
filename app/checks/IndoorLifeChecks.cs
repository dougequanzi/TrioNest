using System;
using System.Linq;
using System.Threading;

namespace Nest {
    internal sealed partial class Room {
        void IndoorLifeChecks(){
            var d=pets[0];var f=pets[1];
            var samples=mockJobs.ToArray();
            var inside=pets.Select(p=>p.Pref.Inside).ToArray();
            var hidden=d.Pref.Hidden;
            try{
                CareFixture();
                d.Pref.Inside=true;d.Hide();
                Require(Present(d)&&!Shown(d)&&!CanLearn(d)&&!Available(d)&&!CanTheatre()&&
                    !CanInvite(d,f)&&!CanInvite(f,d)&&Invitations().All(x=>x.From!=d&&x.To!=d),
                    "home keeps the resident but excludes desktop invitations and learning");
                BeginWatchLife();
                WatchLifeTick(new WatchCue{Kind=WatchKind.Cut,Strength=40,Fresh=true},
                    new[]{true,true,true},d.WorkArea,2);
                Require(!AllViewersHome&&SeatIssue(d.Id,d.WorkArea)=="在家中"&&!Watching(d)&&d.WatchPose==null&&Watching(f),
                    "a stale invitation cannot give a resident at home a watch seat");
                ClearWatchLife();
                f.Pref.Inside=pets[2].Pref.Inside=true;
                Require(AllViewersHome,"watch invitations are disabled when everyone is at home");
                f.Pref.Inside=pets[2].Pref.Inside=false;

                // Exercise the normal poll with the ledger closed, not RequestAll.
                int source=SourceOf(d.Id);
                mockJobs[source]=ExampleJob(source,JobState.Running,"indoor");
                jobs.Rebase(source);nextActivity=0;PollActivity(0);
                Require(SpinWait.SpinUntil(()=>!jobs.Busy,2200)&&jobs.Get(source)==mockJobs[source],
                    "home continues polling the bound work source");
                ObserveJobs(DateTime.UtcNow);
                var track=tracks[d.Id];var began=track.Began;
                now+=48;d.Life.Food=45;ObserveJobs(DateTime.UtcNow);
                Require(track.Acting(now)==JobState.Running&&track.Began==began&&!track.HasCue&&
                    Reaction(d)==JobState.Unknown&&!ReadyForCare(d)&&CareChoice()==null,
                    "indoor work keeps its clock without a desktop overlay or meal delivery");
                state.Mode=Mode.Playful;
                Job(source,JobState.Waiting,"indoor-wait");
                Require(track.Acting(now)==JobState.Waiting&&!track.HasCue&&!NeedsAttention()&&speaker<0,
                    "indoor approval cannot interrupt desktop play or speech");
                Job(source,JobState.Done,"indoor-done");
                Require(track.Acting(now)==JobState.Done&&!track.HasCue&&speaker<0,
                    "indoor completion stays on the work timeline without a desktop announcement");

                var feet=d.Feet;
                d.Life.Food=4;d.Life.Energy=5;
                IndoorStep(d,1);
                Require(d.Act=="eat"&&d.Life.Food<4,"indoor needs advance and food takes priority");
                now=d.Until;IndoorStep(d,6);
                Require(d.Act=="nap"&&d.Life.Food>50,"one meal is settled before an indoor nap");
                now=d.Until;IndoorStep(d,55);
                Require(d.Act=="idle"&&d.Life.Food<65&&d.Life.Energy>40&&d.Feet==feet&&
                    d.Life.LastNight==0&&Blank(d)&&d.Pref.Recent=="",
                    "a resident recovers at home without moving or recording a habit or scene");
                double food=d.Life.Food;
                state.Mode=Mode.Focus;IndoorStep(d,60);
                Require(d.Life.Food==food,"focus pauses indoor needs");
                d.Start("eat",now,6);now+=6;IndoorStep(d,.1);
                Require(d.Act=="idle"&&d.Life.Food==food,"short indoor animations end while focused without changing needs");
                state.Mode=Mode.Quiet;d.Pref.Hidden=true;IndoorStep(d,60);ObserveJobs(DateTime.UtcNow);
                Require(!Present(d)&&track.Signal==null&&d.Life.Food==food&&SeatIssue(d.Id,d.WorkArea)=="已隐藏",
                    "individual hiding still suspends work and needs at home");
            }finally{
                ClearWatchLife();d.Pref.Hidden=hidden;
                foreach(var p in pets)p.Pref.Inside=inside[p.Id];
                Array.Copy(samples,mockJobs,samples.Length);
                Fresh();
            }
        }
    }
}
