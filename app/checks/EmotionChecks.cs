using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        static void SavePanel(Form panel,string file){
            panel.Refresh();
            using(var img=Art.New(panel.Width,panel.Height)){
                panel.DrawToBitmap(img,new Rectangle(Point.Empty,panel.Size));
                img.Save(file,ImageFormat.Png);
            }
        }
        void CheckEmotions(){
            var p=new EmotionPlan();
            p.Reset(2);
            var view=EmotionEngine.At(p,0);
            Require(view.Select(v=>v.Values[3]).SequenceEqual(new double[]{50,54,68})&&
                view.Select(v=>v.Expression).SequenceEqual(new[]{23,51,99}),"40-point surprise: feelings 50/54/68, expression 23/51/99");
            Require(view.Select(v=>v.Pose).SequenceEqual(new[]{"watch_up","lean_in","startled"})&&view[0].Cloud=="prop_cloud_scared",
                "same change, three reactions and the dragon cloud");
            Require(EmotionEngine.At(p,1.5)[2].Pose=="cover_eyes"&&EmotionEngine.At(p,2.6)[2].Pose=="peek",
                "curiosity can coexist with tension");
            Require(EmotionEngine.Decay(3,70,12)==40&&EmotionEngine.Engaged(false,60)&&!EmotionEngine.Engaged(false,59)&&
                EmotionEngine.Engaged(true,45)&&!EmotionEngine.Engaged(true,44),"emotion half-life and hysteresis");
            p.Reset(4);
            Require(EmotionEngine.At(p,.2).Count(v=>v.Hops>=0)==1&&EmotionEngine.At(p,.5).Count(v=>v.Hops>=0)==2,"watchers wait until an outward cue is visible");
            view=EmotionEngine.At(p,1);
            Require(view[0].Hops==0&&view[1].Hops==2&&view[2].Hops==1&&Math.Abs(view[2].Received-23*.35)<.001&&
                    Math.Abs(view[1].Received-23*.12)<.001,"one wave: cloud is not a second hit, 35% then 12% of original display");
            Require(EmotionEngine.At(p,2).Count(v=>v.Partner>=0)==2,"only one pair acts");
            p.LeaveAt[2]=2;view=EmotionEngine.At(p,2);
            Require(!view[2].Present&&view.All(v=>v.Partner<0)&&view[2].Line==null&&view[2].Cloud==null,"departed cat cancels pair immediately");
            Require(EmotionEngine.At(p,1.9)[2].Present&&EmotionEngine.At(p,9)[0].Pose=="watch_up","seek before departure and continue recovery without chasing");
            p.Reset(4);p.Focus[2]=0;
            Require(EmotionEngine.At(p,0)[2].Pose=="startled"&&EmotionEngine.At(p,1)[2].Hops==0,"changing gaze changes who actually sees the cut");
            view=EmotionEngine.At(p,2.4);
            Require(view[0].Supporting&&view[0].Partner==2&&view[2].Partner==0&&view[0].Reactions==1,
                "co-viewer can comfort without another dose of the same event");
            p.Reset(4);p.Invited[2]=false;
            Require(EmotionEngine.At(p,2).Count(v=>v.Hops>=0)==1,"no relay through an uninvited actor");
            p.Reset(4);p.Near=false;
            Require(EmotionEngine.At(p,3).All(v=>v.Hops<=0&&v.Partner<0),"no long-distance reactions");
            p.Reset(4);p.Focus[0]=3;
            Require(EmotionEngine.At(p,1).All(v=>v.Hops<0),"a loop of glances cannot make its own stimulus");
            p.Reset(5);view=EmotionEngine.At(p,2.6);
            Require(view[1].Pose=="comfort"&&view[1].Partner==2&&view[2].Partner==1&&view[0].Partner<0,"fish comforts cat on her right, third actor holds back");
            p.Busy[1]=true;view=EmotionEngine.At(p,2.6);
            Require(view[1].Pose=="work_1"&&view[1].Hops<0&&view[0].Partner==2,"work has priority over care");
            p.Reset(6);var helped=EmotionEngine.At(p,4);p.AllowPair=false;
            Require(helped[0].Values[3]<EmotionEngine.At(p,4)[0].Values[3]&&helped[0].Values[3]>10,"company speeds recovery without wiping out tension");
            Require(EmotionEngine.At(p,.3)[0].Cloud==null&&EmotionEngine.At(p,.3)[0].Pose=="hug","no second cloud during hug");
            p.Reset(0);p.Focus[0]=5;
            Require(EmotionEngine.At(p,1)[0].Pose=="doze"&&EmotionEngine.At(p,1)[0].Hops<0,
                "rest is not interrupted by a simulated signal");
            p.Reset(1);var moving=EmotionEngine.At(p,.2);p.Fun[2]=100;
            Require(moving[1].Pose=="rub_eyes"&&moving[1].Hops<0&&moving[2].Engaged&&
                !EmotionEngine.At(p,.2)[2].Engaged,"energy overrides viewing, entertainment changes interest");
            p.Reset(4);
            Require(EmotionEngine.At(p,3.9)[1].Line!=null&&EmotionEngine.At(p,5.5)[1].Pose=="doze",
                "the second observer can speak, then rest");
            for(int viewer=0;viewer<3;viewer++){
                p.Reset(4);p.Focus[viewer]=0;p.Focus[(viewer+1)%3]=viewer+1;p.Focus[(viewer+2)%3]=(viewer+1)%3+1;
                view=EmotionEngine.At(p,1.3);
                Require(view[viewer].Hops==0&&view[(viewer+1)%3].Hops==1&&view[(viewer+2)%3].Hops==2,
                    "each roommate can lead the attention chain "+viewer);
            }
            p.Reset(3);
            var levels=new double[]{40,24,12,6};
            for(int i=0;i<4;i++){
                view=EmotionEngine.At(p,i*3);
                Require(view.All(v=>Math.Abs(v.Received-levels[i])<.001&&v.Reactions==1),"adaptation and motion cooldown "+i);
            }
            Require(EmotionEngine.At(p,27)[0].Values[3]<EmotionEngine.At(p,9)[0].Values[3],"recovery after repeated stimuli");
            for(int i=0;i<EmotionPlan.Scenes.Length;i++){
                p.Reset(i);bool ok=true;
                for(double t=0;t<=p.Length;t+=.25){
                    view=EmotionEngine.At(p,t);
                    ok&=view.Length==3&&view.All(v=>Art.PoseKeys.Contains(v.Pose)&&Art.PoseKeys.Contains(v.Classic)&&
                        (v.Cloud==null||Art.PropKeys.Contains(v.Cloud))&&v.Values.Length==6&&v.Values.All(x=>x>=0&&x<=100)&&
                        !String.IsNullOrEmpty(v.Reason)&&!String.IsNullOrEmpty(v.Gaze))&&view.Count(v=>v.Line!=null)<=1;
                }
                var a=EmotionEngine.At(p,2.5);
                EmotionEngine.At(p,p.Length);
                var b=EmotionEngine.At(p,2.5);
                Require(ok&&a.SelectMany(x=>x.Values).SequenceEqual(b.SelectMany(x=>x.Values))&&
                        a.Select(x=>x.Pose).SequenceEqual(b.Select(x=>x.Pose)),"deterministic scrub and real art throughout scene "+i);
            }
            CheckEmotionWindow();
        }
        void CheckEmotionWindow(){
            Fresh();Save();
            var before=File.ReadAllText(Path.Combine(testDir,"home.json"));
            OpenBook();
            book.Controls.OfType<Button>().Single(b=>b.Text=="情绪彩排").PerformClick();
            Require(emotions.Visible&&emotions.Playing&&emotions.Plan.Scene==4,"open independent emotion rehearsal from work ledger");
            emotions.Seek(4,2.4);SavePanel(emotions,"emotion.png");
            emotions.SelectActor(1);emotions.Seek(4,3.9);SavePanel(emotions,"emotion-echo.png");
            emotions.SelectActor(2);emotions.Seek(2,2.6);SavePanel(emotions,"emotion-peek.png");
            emotions.SelectActor(1);emotions.Seek(5,2.6);SavePanel(emotions,"emotion-care.png");
            Action<string> click=caption=>emotions.Controls.OfType<Button>().Single(b=>b.Text==caption).PerformClick();
            click("前半秒");Require(!emotions.Playing&&Math.Abs(emotions.Position-2.1)<.001,"frame step pauses the rehearsal");
            click("模拟拎走");click("后半秒");
            Require(!emotions.Plan.Present(1,emotions.Position),"simulated pickup remains on the timeline");
            click("撤销拎走");click("对白 · 开");click("新版动作");click("工作 · 关");
            Require(emotions.Plan.Busy[1]&&emotions.Plan.Present(1,emotions.Position),"old artwork, silent mode and work override");
            click("重置本场");Require(!emotions.Plan.Busy[1]&&emotions.Position==0,"reset scenario clears temporary changes");
            foreach(string title in EmotionPlan.Scenes)click(title);
            click("重播");Require(emotions.Playing,"all eight scene buttons and replay");
            emotions.Seek(7,2.1);
            foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
                emotions.Reflow(new Rectangle(0,0,1040,720),scale,Point.Empty);
                Require(emotions.Controls.Cast<Control>().Where(c=>c.Visible).All(c=>emotions.ClientRectangle.Contains(c.Bounds)),"emotion controls fit "+scale+"x");
            }
            SetAway(true);Require(!emotions.Visible,"hide emotion window during fullscreen");
            SetAway(false);Require(emotions.Visible&&!emotions.Playing&&emotions.Position==2.1,"fullscreen preserves paused playhead");
            emotions.Close();book.Close();
            Require(before==File.ReadAllText(Path.Combine(testDir,"home.json")),"emotion rehearsal never writes to the real profile");
        }
    }
}
