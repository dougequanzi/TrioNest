using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckWatchPanel(){
            var data=new WatchSnapshot{Phase=WatchPhase.Off,Status="未开启"};
            int reads=0,actions=0,ends=0;
            using(var panel=new WatchPanel(art,delegate{reads++;return data;},delegate{actions++;},delegate{ends++;})){
                // Use a detached child control: DrawToBitmap exercises the actual renderer
                // without opening a desktop window, picker, or real capture session.
                panel.TopLevel=false;
                panel.Reload();
                Require(reads==0,"hidden observer does not read a snapshot");
                panel.RestorePanel();
                var buttons=panel.Controls.OfType<Button>();
                Func<string,Button> key=label=>buttons.Single(b=>b.Text==label);
                var primary=key("选择窗口…");
                var end=key("结束陪看");
                float initialScale=panel.ClientSize.Width/510f;
                Require(reads>0&&actions==0&&ends==0&&!end.Visible,"opening the observer cannot grant consent");
                SavePanel(panel,"watch-panel-ready.png");
                data=new WatchSnapshot{Phase=WatchPhase.Off,Status="专注模式",Blocked=true};
                panel.Reload();
                primary.PerformClick();
                Require(!primary.Enabled&&actions==0,"observer respects unavailable invitation");
                data=new WatchSnapshot{Phase=WatchPhase.Off,Status="未开启"};
                panel.Reload();
                primary.PerformClick();
                Require(actions==1,"invitation routed to consent callback exactly once");
                data=new WatchSnapshot{Phase=WatchPhase.Starting,Status="等待首帧",Signal="观察中"};
                data.Actors[0].Invited=true;
                primary.PerformClick();
                Require(actions==1&&primary.Text=="暂停陪看"&&end.Visible,"stale invitation click cannot pause a new session");
                panel.Refresh();
                data.HasSample=true;data.Status="建立基准";
                panel.Reload();panel.Refresh();
                data=new WatchSnapshot{Phase=WatchPhase.Live,Status="陪看中",Signal="画面移动",Direction=1,HasSample=true,
                    Hz=3.5,Seconds=163,Brightness=.58,Motion=.35,Suddenness=.12,Saturation=.47,Warmth=.23};
                data.Actors[0]=new WatchActor{Watching=true,Invited=true,Pose="watch_left",Action=Gallery.PoseLabel("watch_left"),Focus="画面中央",
                    Cloud="prop_cloud_happy",Reason="等下个镜头",Last="追着画面看",Ago=23,Levels=new double[]{39,64,22,17,0,52}};
                data.Actors[1]=new WatchActor{Watching=true,Invited=true,Pose="watch_left",Action=Gallery.PoseLabel("watch_left"),Focus="画面左上",
                    Reason="跟随猫猫看",Last="注意到猫猫",Ago=5,Levels=new double[]{30,73,45,26,8,39}};
                data.Actors[2]=new WatchActor{Watching=true,Invited=true,Pose="point_left",Action=Gallery.PoseLabel("point_left"),Focus="画面左上",
                    Reason="追踪局部动作",Last="指向画面",Ago=2,Levels=new double[]{14,52,32,76,15,20}};
                panel.Reload();
                SavePanel(panel,"watch-panel.png");
                foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
                    panel.Reflow(new Rectangle(0,0,1920,1300),scale,Point.Empty);
                    Require(buttons.All(b=>panel.ClientRectangle.Contains(b.Bounds))&&!primary.Bounds.IntersectsWith(end.Bounds),
                        "observer buttons fit at scale "+scale);
                    panel.Refresh();
                }
                panel.Reflow(new Rectangle(0,0,1024,640),1.5f,Point.Empty);
                Require(buttons.All(b=>panel.ClientRectangle.Contains(b.Bounds))&&panel.Height<=640,"observer fits small work area");
                panel.Reflow(new Rectangle(0,0,4096,4096),initialScale,Point.Empty);
                data.Hz=0;data.Status="画面平静";
                data.Actors[0]=new WatchActor{Invited=true,Pose="work_1",Reason="还有工作在手上"};
                data.Actors[1]=new WatchActor{Invited=true,Pose="sleep",Reason="正在休息"};
                data.Actors[2]=new WatchActor{Reason="未受邀"};
                panel.Reload();
                SavePanel(panel,"watch-panel-away.png");
                primary.PerformClick();
                Require(actions==2&&ends==0,"observer can pause even without an active viewer or new frames");
                data=new WatchSnapshot{Phase=WatchPhase.Starting,Status="等待首帧"};
                panel.Reload();
                data=new WatchSnapshot{Phase=WatchPhase.Live,Status="陪看中",HasSample=true};
                primary.PerformClick();
                Require(actions==3,"pause still applies if the first frame arrives between refresh and click");
                data=new WatchSnapshot{Phase=WatchPhase.Paused,Status="手动暂停"};
                panel.Reload();
                SavePanel(panel,"watch-panel-paused.png");
                Require(primary.Text=="恢复陪看…"&&end.Visible,"paused observer offers fresh consent or end");
                primary.PerformClick();
                end.PerformClick();
                Require(actions==4&&ends==1,"resume and end dispatch independently");
                panel.Hide();
                int prior=reads;
                panel.Reload();
                Require(reads==prior,"hidden observer stops reading");
                panel.RestorePanel();
                Require(reads>prior&&actions==4,"restore refreshes observer without resuming capture");
            }
            Require(actions==4&&ends==1,"disposing observer cannot affect session");
        }
    }
}
