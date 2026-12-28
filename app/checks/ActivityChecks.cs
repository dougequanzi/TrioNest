using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        readonly WorkSignal[] mockJobs=new WorkSignal[3];
        static WorkSignal ExampleJob(int id,JobState state,string key){
            return new WorkSignal(state,DateTime.UtcNow,"sample-"+id+"-"+key,new[]{"Codex 回合","dsh 任务","Antigravity 任务"}[id]);
        }
        Func<WorkSignal> SampleActivity(int id){
            return delegate{
                return mockJobs[id]??ExampleJob(id,new[]{JobState.Running,JobState.Waiting,JobState.Done}[id],"trial");
            };
        }
        internal static int VerifyActivity(){
            try{
                using(var testHub=new ActivityHub(true,ActivityHub.Provider)){
                    testHub.RequestAll(true);
                    bool ok=SpinWait.SpinUntil(()=>!testHub.Busy,15000);
                    var report=new StringBuilder();
                    for(int i=0;i<3;i++){
                        WorkSignal s=testHub.Get(i);
                        bool known=s.State!=JobState.Unknown;
                        ok&=known;
                        report.AppendLine(QuotaText.Services[i]+"  "+s.State+(known?"":"  "+s.Via));
                    }
                    File.WriteAllText("activity-check.txt",report.ToString(),Encoding.UTF8);
                    return ok?0:2;
                }
            }catch(Exception){return 1;}
        }
        void ReadSamples(){
            jobs.RequestAll(true);
            if(!SpinWait.SpinUntil(()=>!jobs.Busy,2200))throw new InvalidOperationException("Sample timeout");
            ObserveJobs(DateTime.UtcNow);WorkSpeech();Draw();
        }
        void CheckActivity(){
            CodexActivity.SelfTest();CheckCodexQueries();
            DshActivity.SelfTest();CheckDshQueries();
            AntiActivity.SelfTest();CheckAntiQueries();
            Require(state.LinkActivity&&jobs.Enabled,"activity parsers and profile defaults");
            var utc=DateTime.UtcNow;
            Require(ActivityHub.Valid(new WorkSignal(JobState.Waiting,utc.AddMinutes(-47),"",""),utc).State==JobState.Unknown&&
                ActivityHub.Valid(new WorkSignal(JobState.Done,utc.AddHours(-25),"",""),utc).State==JobState.Unknown&&
                ActivityHub.Valid(new WorkSignal(JobState.Failed,utc.AddHours(1),"",""),utc).State==JobState.Unknown,"expired and future events stay unknown");
            using(var gate=new ManualResetEvent(false))
            using(var h=new ActivityHub(true,id=>delegate{
                if(id==0)gate.WaitOne(2800);
                if(id==1)throw new InvalidDataException();
                return ExampleJob(id,JobState.Done,"late");
            })){
                h.RequestAll(false);
                Require(SpinWait.SpinUntil(()=>h.Get(2).State==JobState.Done,1700)&&h.Busy,"slow activity source cannot block other sources");
                h.Enable(false);gate.Set();
                Require(SpinWait.SpinUntil(()=>!h.Busy,2000)&&Enumerable.Range(0,3).All(i=>h.Get(i).State==JobState.Unknown),"disabled activity ignores late responses");
            }
            var track=new WorkTrack();
            track.Observe(WorkSignal.Unknown("未能同步"),1,utc,true);
            track.Observe(new WorkSignal(JobState.Done,utc.AddSeconds(-5),"previous","test"),2,utc,true);
            Require(track.Acting(2)==JobState.Unknown&&!track.HasCue,"read recovery ignores a completion before observation");
            track.Reset();
            var first=ExampleJob(0,JobState.Done,"old");
            track.Observe(first,5,utc,true);
            Require(!track.HasCue&&track.Acting(5)==JobState.Unknown,"last completion is not replayed at startup");
            var busy=ExampleJob(0,JobState.Running,"current");
            track.Observe(busy,6,DateTime.UtcNow,true);
            Require(track.HasCue&&track.Acting(7)==JobState.Running,"new active turn");
            track.HasCue=false;
            track.Observe(ExampleJob(0,JobState.Running,"current"),8,DateTime.UtcNow,true);
            Require(!track.HasCue&&track.Began==6,"progress timestamps do not restart an action");
            track.Observe(new WorkSignal(JobState.Running,utc.AddSeconds(-5),"prior","test"),8.5,utc,true);
            Require(!track.HasCue&&track.Acting(8.5)==JobState.Running,"older but active parallel task remains visible without replay");
            track.Observe(WorkSignal.Unknown("无事件"),9,utc,true);
            Require(track.Acting(9)==JobState.Unknown&&!track.HasCue,"lost data never implies success");
            Fresh();var d=pets[0];var f=pets[1];var c=pets[2];
            PauseWork();ReadSamples();
            Require(d.Pose=="work_1"&&f.Pose=="wave_greet"&&c.OnDuty==JobState.Unknown&&!balloon.Visible,"living quiet overlay and historical completion");
            d.Next=d.NextPersonal=now;Animate(d,.1,LocalDay);Draw();
            Require(d.Act=="idle"&&d.OnDuty==JobState.Running&&d.Pose=="work_1","random idle activity cannot hide active work");
            d.ProtectedUntil=now+12;Draw();
            Require(d.OnDuty==JobState.Running&&d.Pose=="work_1","an idle drop protects position without hiding work");
            d.Start("sit",now,18);d.ProtectedUntil=now+18;Draw();
            Require(d.OnDuty==JobState.Unknown&&d.Pose=="sit","deliberate sitting still overrides work");
            d.Stop(now);
            mockJobs[2]=ExampleJob(2,JobState.Done,"new");ReadSamples();
            Require(c.OnDuty==JobState.Done&&c.Pose=="wave_greet"&&speaker<0,"quiet mode shows the action with no unsolicited speech");
            now+=2.1;Draw();Require(c.Pose=="laugh_big"&&d.Pose=="work_2","completion smiles and dragon work frames alternate");
            now+=5;ReadSamples();
            Require(c.OnDuty==JobState.Unknown&&d.Act=="idle"&&f.Act=="idle","celebrate only once, never take over life state");
            mockJobs[2]=ExampleJob(2,JobState.Failed,"error");ReadSamples();
            Require(c.OnDuty==JobState.Failed&&c.Pose=="confused","failure uses confused face and question prop");
            mockJobs[1]=ExampleJob(1,JobState.Cancelled,"stop");ReadSamples();
            Require(f.Pose=="pout_shy"&&f.OnDuty==JobState.Cancelled,"interruption never celebrates");
            Solo(1,"work");Require(f.Pose=="work_1"&&f.OnDuty==JobState.Unknown,"manual work overrides a status expression");
            f.Stop(now);SetVisible(1,false);mockJobs[1]=ExampleJob(1,JobState.Done,"hidden");
            SetVisible(1,true);f.Stop(now);ObserveJobs(DateTime.UtcNow);ReadSamples();
            Require(f.OnDuty==JobState.Unknown&&!tracks[1].HasCue,"showing one roommate never replays hidden results");
            Solo(0,"eat");Require(d.Pose=="eat_1","feeding interrupts work");
            Solo(0,"sleep");Require(d.Pose=="sleep","activity never wakes sleepers");
            d.Stop(now);d.Held=true;Draw();Require(d.Pose=="drag","drag still wins");d.Held=false;
            Theatre(false);Require(pets.All(p=>p.OnDuty==JobState.Unknown)&&balloon.Visible,"local play keeps control");CancelScene();
            ChangeMode(Mode.Focus);ReadSamples();
            Require(pets.All(p=>p.Pose=="focus_quiet")&&speaker<0,"focus suppresses reactions");
            ChangeMode(Mode.Playful);ReadSamples();
            mockJobs[1]=ExampleJob(1,JobState.Waiting,"approval");
            mockJobs[2]=ExampleJob(2,JobState.Running,"new");ReadSamples();
            Require(workVoice==1&&speaker==1&&balloon.Visible&&f.Pose=="wave_greet","approval takes priority over routine work in playful mode");
            var before=tracks[1].Began;ReadSamples();
            Require(before==tracks[1].Began&&!tracks[1].HasCue,"no double speech");
            mockJobs[1]=ExampleJob(1,JobState.Running,"resume");ReadSamples();
            Require(speaker<0&&!balloon.Visible&&f.Pose.StartsWith("work_"),"decision immediately clears approval bubble");
            SetAway(true);Require(pets.All(p=>!p.Visible)&&!balloon.Visible,"real state overlays disappear with fullscreen");
            mockJobs[1]=ExampleJob(1,JobState.Done,"while-away");
            SetAway(false);ObserveJobs(DateTime.UtcNow);ReadSamples();
            Require(!balloon.Visible&&f.OnDuty==JobState.Unknown,"return after a hidden completion without replay");
            SetLink(false);
            HoverAt(d,d.Feet);now+=1;HoverAt(d,d.Feet);
            Require(tip.Visible&&tip.DrawSize.Height>0&&quotas.Get(0).Data==null,"status-only hover performs no quota query");
            ToggleActivity(false);
            Require(!store.Load().LinkActivity&&!tip.Visible&&!jobs.Enabled&&!AllowHover&&pets.All(p=>p.OnDuty==JobState.Unknown),"activity switch independent, persisted and clears current states");
            SetLink(true);OpenBook();
            var button=book.Controls.OfType<Button>().First(b=>b.Text=="状态联动 · 关");
            button.PerformClick();Require(store.Load().LinkActivity&&jobs.Enabled&&quotas.Enabled,"ledger switches activity back on");
            book.Close();ReadSamples();
            Require(pets.All(Blank)&&!File.ReadAllText(Path.Combine(testDir,"home.json")).Contains("sample-"),"no task events, identifiers or activity habits saved");
            foreach(int i in Enumerable.Range(0,3)){
                foreach(JobState s in Enum.GetValues(typeof(JobState))){
                    var v=ExampleJob(i,s,"voice");
                    if(s==JobState.Unknown)continue;
                    string text=WorkArt.Line(i,v);
                    Require(text.Length>2&&!text.Contains("sample-")&&Art.PoseKeys.Contains(WorkArt.Pose(i,s,0)),"local dialogue and real pose "+i+" "+s);
                }
            }
            CaptureActivity();
            CheckParallelActivity();
        }
        void CheckParallelActivity(){
            foreach(int id in new[]{1,2}){
                CareFixture();
                var batch=new WorkBatch();
                string service=QuotaText.Services[id];
                Func<WorkSignal[],bool,WorkSignal> pick=(set,partial)=>batch.Select(set,DateTime.UtcNow,partial,"未确认");
                Action<WorkSignal> show=s=>{mockJobs[id]=s;ReadSamples();};
                var first=ExampleJob(id,JobState.Running,"a");
                show(pick(new[]{first},false));
                var began=tracks[id].Began;
                now+=32;
                var second=ExampleJob(id,JobState.Running,"b");
                show(pick(new[]{second,first},false));now+=16;
                var completed=ExampleJob(id,JobState.Done,"a-end");
                show(pick(new[]{completed,second},false));
                Require(pets[id].OnDuty==JobState.Running&&pets[id].Pose.StartsWith("work_")&&
                    shifts[id].Since==began&&tracks[id].Began==began&&shifts[id].Finished<0,
                    service+" keeps keyboard and 48s care timer after the first conversation finishes");
                var waiting=ExampleJob(id,JobState.Waiting,"approval");
                show(pick(new[]{waiting,second,completed},false));
                Require(pets[id].OnDuty==JobState.Waiting&&NeedsAttention(),service+" shows pending approval before other work");
                show(pick(new[]{completed,second},true));
                Require(pets[id].OnDuty==JobState.Running,service+" other source still working during a partial read");
                show(pick(new[]{completed},true));
                Require(pets[id].OnDuty==JobState.Unknown&&shifts[id].Finished<0,
                    service+" does not celebrate a partial read");
                show(pick(new[]{second},false));
                var final=ExampleJob(id,JobState.Done,"b-end");
                show(pick(new[]{final},false));
                long events=tracks[id].Events;
                Require(pets[id].OnDuty==JobState.Done&&shifts[id].Finished==now,service+" celebrates the last completion");
                now+=7;show(pick(new[]{final},false));
                Require(pets[id].OnDuty==JobState.Unknown&&events==tracks[id].Events,service+" does not replay the result");
                var expired=new WorkSignal(JobState.Running,DateTime.UtcNow.AddMinutes(-46),"stale","test");
                var failed=new WorkSignal(JobState.Failed,final.Utc,"error","test");
                Require(pick(new[]{expired,failed,final},false)==failed,service+" ignores stale activity and favors a simultaneous error");
            }
        }
        // Build the preview from the same non-activating actor and speech layers used on the desktop.
        void CaptureActivity(){
            Fresh();ChangeMode(Mode.Playful);Draw();
            int unit=pets[0].BodyHeight;
            int w=(int)(unit*2.5),row=(int)(unit*2.1),top=(int)(unit*.48);
            int[] ids={0,1,2,0,1,2};
            JobState[] show={JobState.Running,JobState.Waiting,JobState.Done,JobState.Failed,JobState.Cancelled,JobState.Unknown};
            using(var img=Art.New(3*w,2*row+top+10))
            using(var g=Art.PenBoard(img)){
                g.Clear(LedgerPaint.Paper);
                LedgerPaint.Mid(g,"工作中的三小只    ·    示例事件",unit*.128f,LedgerPaint.Ink,0,0,img.Width,top,true);
                for(int n=0;n<6;n++){
                    int id=ids[n],x=n%3*w,y=top+n/3*row;
                    var p=pets[id];var s=ExampleJob(id,show[n],"trial");
                    LedgerPaint.Fill(g,Color.White,x+8,y+8,w-16,row-16,unit*.19f);
                    int foot=y+row-(int)(unit*.20);
                    p.OnDuty=show[n];p.WorkBegan=now-(show[n]==JobState.Done?2.1:0);
                    p.PaintFrame(art,now,p.BodyHeight,false,false);
                    p.DrawPreview(g,new Point(p.Feet.X-x-w/2,p.Feet.Y-foot));
                    if(show[n]!=JobState.Unknown){
                        balloon.Say(id,WorkArt.Line(id,s),p.ScaleFactor*.87f,null);
                        balloon.Follow(p.Bubble.X,p.Bubble.Y,p.Feet.Y,p.Area);
                        var b=balloon.OnDesktop;
                        balloon.DrawPreview(g,new Point(b.X-x-(w-b.Width)/2,b.Y-y-(int)(unit*.115)));
                        balloon.Hide();
                    }else LedgerPaint.Mid(g,"没有明确事件，照常生活。",unit*.095f,LedgerPaint.Muted,x,y+unit*.1f,w,unit*.35f,true);
                }
                img.Save("activity.png",ImageFormat.Png);
            }
            PauseWork();
        }
    }
}
