using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        WatchPanel watchPanel;
        bool restoreWatchPanel;
        WatchCue viewedCue;
        Rectangle watchScreen;
        string highlight;
        double highlightUntil;

        void OpenWatchPanel(){
            if(away||ended)return;
            EndHover();
            if(watchPanel==null||watchPanel.IsDisposed){
                watchPanel=new WatchPanel(art,ReadWatchSnapshot,WatchPanelAction,EndWatch);
                var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                watchPanel.Location=new Point(area.Left+Math.Max(0,(area.Width-watchPanel.Width)/2),
                                              area.Top+Math.Max(0,(area.Height-watchPanel.Height)/2));
                watchPanel.Icon=icon;watchPanel.TopMost=true;
            }
            if(!watchPanel.Visible)watchPanel.Show();
            if(watchPanel.WindowState==FormWindowState.Minimized)watchPanel.WindowState=FormWindowState.Normal;
            watchPanel.Activate();
        }
        void WatchPanelAction(){
            if(watchFeed!=null)PauseWatch("手动暂停");
            else InviteWatch(); // Always review the scope, including on resume.
        }
        // The observer and the actual invitation gate share the same decision.
        string WatchExclusion(Pet p,bool[] invited,Rectangle screen){
            if(!invited[p.Id])return "本次没有邀请她";
            if(!Shown(p))return "已隐藏";
            if(grabbed==p&&p.Held)return SameWatchDisplay(p.WorkArea,dragStartArea)?"正在换座":"跨屏松手将退出陪看";
            if(!SameWatchDisplay(p.WorkArea,screen))return "不在播放窗口所在的屏幕";
            if(grabbed==p||p.Held)return "正在和你互动";
            if(p.Asleep||p.Bedtime)return "正在休息";
            if(!OffDuty(p)){
                var job=tracks[p.Id].Signal;
                return job!=null&&job.State==JobState.Waiting?"正在等你确认工作":"还有工作在手上";
            }
            if(p.Act=="eat"||p.Life.Food<20)return "先填饱肚子";
            if(p.Life.RestNeeded)return "有点累，先歇一会儿";
            // Keep the normal rest timer and protection against roaming, but
            // allow a free viewer to look back up immediately after a seat move.
            if(p.WatchMoved&&p.Free&&p!=visitor&&!p.Life.Urgent)return null;
            if(p==visitor||p.SettleAfter>=0)return "正在挪位置";
            if(now<p.ProtectedUntil)return "刚互动过，稍后回来";
            return Available(p)?null:"还在忙别的事";
        }
        void ObserveCue(WatchCue cue,Rectangle screen,double seconds){
            watchScreen=screen;
            if(viewedCue==cue)return;
            viewedCue=cue;
            // A cut lasts one 250ms sample. Keep just its label long enough
            // to see between panel refreshes, never feed it back into Step.
            if(cue.Kind==WatchKind.Warmup){highlight=null;highlightUntil=0;}
            if(cue.Kind==WatchKind.Cut||cue.Kind==WatchKind.Rhythm||cue.Kind==WatchKind.Color){
                highlight=cue.Kind==WatchKind.Cut?"刚刚切镜":cue.Kind==WatchKind.Rhythm?"连续快切":"色调变化";
                highlightUntil=seconds+1.2;
            }
        }
        WatchSnapshot ReadWatchSnapshot(){
            string block=Focused?"请先退出专注":state.Hidden?"请先恢复显示":away?"全屏避让中":
                ReleasingWatch?"正在释放采集":watchOpening?"等待确认":null;
            var data=new WatchSnapshot{Blocked=block!=null};
            if(watchFeed==null){
                data.Phase=watchTarget==null?WatchPhase.Off:WatchPhase.Paused;
                data.Status=block??watchPause??"未开启";
                return data;
            }
            var cue=viewedCue;
            data.Seconds=watchFeed.Seconds;
            bool sample=cue!=null&&cue.HasSample;
            data.HasSample=sample;
            bool ready=sample&&cue.Kind!=WatchKind.Warmup;
            data.Phase=ready?WatchPhase.Live:WatchPhase.Starting;
            data.Status=!sample?"等待首帧":!ready?"建立基准":
                cue.Kind==WatchKind.Still&&cue.Duration>=2?"画面平静":"陪看中";
            data.Signal=sample?"正在适应画面":"等待首帧";
            if(ready){
                data.Hz=cue.Hz;
                data.Brightness=cue.Brightness;data.Motion=cue.Motion;
                data.Suddenness=cue.Suddenness;data.Saturation=cue.Saturation;
                data.Warmth=cue.Warmth;data.Direction=cue.Direction;
                data.Signal=data.Seconds<highlightUntil?highlight:cue.Kind==WatchKind.Motion?"画面移动":"画面平稳";
            }
            foreach(var p in pets){
                var a=data.Actors[p.Id];
                a.Invited=watchInvited[p.Id];
                if(!ready||!a.Invited)continue;
                a.Watching=Watching(p);
                if(!a.Watching){
                    a.Pose=p.Pose;
                    a.Reason=WatchExclusion(p,watchInvited,watchScreen)??"准备回到座位";
                    continue;
                }
                a.Pose=art.Resolve(p.Id,p.WatchPose);
                a.Cloud=art.CanShowCloud(p.Id,p.WatchPose)?p.WatchCloud:null;
                a.Action=Gallery.PoseLabel(a.Pose);
                watchLife.Describe(p.Id,a,data.Seconds);
                if(a.Pose!=p.WatchPose){a.Reason="皮肤使用替代姿势";a.Last=null;a.Ago=-1;}
            }
            return data;
        }
    }
}
