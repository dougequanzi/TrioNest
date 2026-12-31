using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Nest {
    internal sealed partial class Room {
        // Never place the target, choices or reactions in Profile.
        WatchWindow watchTarget;
        WatchFeed watchFeed,retiring;
        bool[] watchInvited;
        bool watchOpening;
        string watchPause;
        Icon markedIcon;
        double nextPausedCheck;
        const string normalTray="三小只同居屋  •  单击召回，右键菜单";

        bool AllViewersHome {get{return pets.Any(Present)&&!pets.Any(Shown);}}
        void WatchMenu(ToolStripItemCollection list){
            Item(list,"陪看观察面板",OpenWatchPanel,false,!away);
            bool home=AllViewersHome;
            if(watchTarget==null){
                string suffix=Focused?"  ·  请先退出专注":state.Hidden?"  ·  请先恢复显示":away?"  ·  全屏避让中":
                    home?"  ·  请先叫室友出门":"…";
                Item(list,"陪我一起看"+suffix,InviteWatch,false,!watchOpening&&!Focused&&!state.Hidden&&!away&&!home);
                return;
            }
            if(watchFeed!=null){
                Item(list,"陪看中  ·  暂停陪看",()=>PauseWatch("手动暂停"),true);
            }else{
                Item(list,"恢复陪看…  ·  "+(home?"请先叫室友出门":watchPause),InviteWatch,false,!watchOpening&&!Focused&&!state.Hidden&&!away&&!home);
            }
            Item(list,"结束陪看",EndWatch);
        }
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
        Icon MarkWatch(bool live){
            using(var bitmap=new Bitmap(32,32))
            using(var g=Graphics.FromImage(bitmap)){
                g.DrawIcon(icon,new Rectangle(0,0,32,32));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White,12,12,20,20);
                using(var brush=new SolidBrush(live?Color.FromArgb(0,142,129):Color.FromArgb(206,128,18)))
                    g.FillEllipse(brush,14,14,16,16);
                if(live)g.FillEllipse(Brushes.White,19,19,6,6);
                else{g.FillRectangle(Brushes.White,18,18,3,8);g.FillRectangle(Brushes.White,23,18,3,8);}
                IntPtr raw=bitmap.GetHicon();
                try{return (Icon)Icon.FromHandle(raw).Clone();}
                finally{DestroyIcon(raw);}
            }
        }
        void UpdateWatchTray(){
            bool active=watchFeed!=null;
            var old=markedIcon;
            markedIcon=watchTarget==null?null:MarkWatch(active);
            tray.Text=watchTarget==null?normalTray:active?"三小只同居屋  ·  陪看中  ·  右键暂停或结束":
                "三小只同居屋  ·  陪看已暂停  ·  "+watchPause;
            tray.Icon=markedIcon??icon;
            if(old!=null)old.Dispose();
            if(!ended&&watchPanel!=null&&!watchPanel.IsDisposed)watchPanel.Reload();
        }
        void WatchNotice(string text){
            if(!testing&&!away&&!Focused&&!state.Hidden)
                tray.ShowBalloonTip(4000,"陪我一起看",text,ToolTipIcon.Info);
        }
        bool ReleasingWatch {get{return retiring!=null&&!retiring.Finished;}}
        const string releaseNotice="上一轮陪看正在释放，请稍后再试。";
        void InviteWatch(){
            if(watchOpening||Focused||away||state.Hidden||watchFeed!=null)return;
            if(AllViewersHome){WatchNotice("请先叫一位室友出门，再邀请她陪看。");return;}
            if(ReleasingWatch){WatchNotice(releaseNotice);return;}
            watchOpening=true;
            var original=watchTarget;
            try{
                EndHover();
                using(var picker=new WatchPicker(art,original,watchInvited??pets.Select(Shown).ToArray())){
                    picker.Icon=icon;
                    picker.SetAvailability(SeatIssue);
                    if(picker.ShowDialog()!=DialogResult.OK)return;
                    if(original!=watchTarget||!StartAuthorized(picker.Target,picker.Invited,picker.AllowFullscreen)){
                        if(picker.Target!=null&&picker.Target!=watchTarget)picker.Target.Dispose();
                        WatchNotice(ReleasingWatch?releaseNotice:"没有开始采集。请检查窗口是否可见、室友是否已显示，再重新邀请。");
                    }
                }
            }catch(Exception){
                EndWatch();
                WatchNotice("当前无法确认窗口范围，已结束陪看。");
            }finally{watchOpening=false;}
        }
        string SeatIssue(int id,Rectangle bounds){
            if(!Present(pets[id]))return "已隐藏";
            if(pets[id].Pref.Inside)return "在家中";
            return SameWatchDisplay(pets[id].WorkArea,Screen.FromRectangle(bounds).WorkingArea)?null:"在其他屏";
        }
        // Consent is per feed. Never exempt a different HWND, even from the same browser.
        internal static bool WatchExempt(IntPtr foreground,IntPtr target,bool optedIn){
            return optedIn&&target!=IntPtr.Zero&&foreground==target;
        }
        void PollWatchForeground(double tick){
            if(!state.AvoidFullscreen&&watchFeed==null)return;
            IntPtr front=GetForegroundWindow();
            bool exempt=watchFeed!=null&&WatchExempt(front,watchTarget.Handle,watchFeed.AllowFullscreen);
            bool other=!exempt&&FullScreen.Active();
            if(state.AvoidFullscreen)PollForeground(other,tick);
            else if(other)PauseWatch("全屏避让");
        }
        bool StartAuthorized(WatchWindow target,bool[] invited,bool allowFullscreen=false){
            if(target==null||invited==null||invited.Length!=pets.Length||ended||Focused||state.Hidden||away||
               watchFeed!=null||(watchTarget!=null&&target!=watchTarget)||ReleasingWatch)return false;
            Rectangle bounds;
            if(!WatchFeed.Interactive()||!target.Bind()||target.Check(out bounds)!=WatchCondition.Ready)return false;
            var seats=pets.Select(p=>invited[p.Id]&&SeatIssue(p.Id,bounds)==null).ToArray();
            if(!seats.Any(x=>x))return false;
            watchTarget=target;watchInvited=seats;watchPause=null;
            BeginWatchLife();
            watchFeed=new WatchFeed(target,allowFullscreen);
            SystemEvents.SessionSwitch+=WatchSwitch;
            SystemEvents.PowerModeChanged+=WatchPower;
            UpdateWatchTray();
            return true;
        }
        void WatchSwitch(object sender,SessionSwitchEventArgs e){
            if(e.Reason==SessionSwitchReason.SessionLock||e.Reason==SessionSwitchReason.ConsoleDisconnect||
               e.Reason==SessionSwitchReason.RemoteDisconnect||e.Reason==SessionSwitchReason.SessionLogoff){
                var active=watchFeed;if(active!=null)active.RequestStop();
            }
        }
        void WatchPower(object sender,PowerModeChangedEventArgs e){
            if(e.Mode==PowerModes.Suspend){var active=watchFeed;if(active!=null)active.RequestStop();}
        }
        void StopReading(){
            var feed=watchFeed;
            if(feed==null)return;
            watchFeed=null;feed.RequestStop();
            SystemEvents.SessionSwitch-=WatchSwitch;
            SystemEvents.PowerModeChanged-=WatchPower;
            feed.Dispose();retiring=feed.Finished?null:feed;
            ClearWatchLife();
        }
        void PauseWatch(string reason){
            if(watchFeed==null)return;
            StopReading();watchPause=reason;nextPausedCheck=0;
            UpdateWatchTray();
            if(!ended)Draw();
        }
        void EndWatch(){EndWatch(true);}
        void EndWatch(bool redraw){
            if(watchTarget==null)return;
            StopReading();watchTarget.Dispose();watchTarget=null;
            watchInvited=null;watchPause=null;
            UpdateWatchTray();
            if(redraw&&!ended)Draw();
        }
        void LeaveInvite(int id,bool redraw=true){
            if(watchInvited==null||!watchInvited[id])return;
            watchInvited[id]=false;LeaveWatchLife(id);
            if(!watchInvited.Any(v=>v))EndWatch(redraw);
        }
        // The start display owns a captured drag until drop. Merely crossing a
        // monitor seam must not withdraw the last invitation or pause the feed.
        // The taskbar can change the work area during F11 or player resizing
        // before the next four-second display poll. Adjacent monitors never overlap.
        internal static bool SameWatchDisplay(Rectangle a,Rectangle b){
            if(a.Width<=0||a.Height<=0||b.Width<=0||b.Height<=0)return false;
            return a==b||(a.Contains(b.Left+b.Width/2,b.Top+b.Height/2)&&
                          b.Contains(a.Left+a.Width/2,a.Top+a.Height/2));
        }
        bool HasInvitedOnScreen(Rectangle screen){
            foreach(var p in pets){
                if(!watchInvited[p.Id]||!Shown(p))continue;
                if(SameWatchDisplay(p==grabbed&&p.Held?dragStartArea:p.WorkArea,screen))return true;
            }
            return false;
        }
        bool FinishWatchMove(Pet p){
            if(watchInvited==null||!watchInvited[p.Id])return false;
            if(SameWatchDisplay(p.WorkArea,dragStartArea))return watchLife!=null;
            LeaveInvite(p.Id,false);
            return false;
        }
        void WatchTick(){
            if(retiring!=null&&retiring.Finished)retiring=null;
            if(watchTarget==null)return;
            Rectangle bounds;
            if(watchFeed==null){
                double wall=clock.Elapsed.TotalSeconds;
                if(wall>=nextPausedCheck){
                    nextPausedCheck=wall+.5;
                    if(watchTarget.Check(out bounds)==WatchCondition.Ended)EndWatch();
                }
                return;
            }
            watchFeed.Heartbeat();
            if(away||Focused||state.Hidden){PauseWatch("暂时离开");return;}
            var condition=watchTarget.Check(out bounds,watchFeed.AllowFullscreen);
            var status=watchFeed.Status;
            if(status==WatchStatus.Denied||status==WatchStatus.Closed||condition==WatchCondition.Ended){
                EndWatch();
                if(status==WatchStatus.Denied)WatchNotice("系统不支持或不允许采集这个窗口，陪看已结束。");
            }else if(status==WatchStatus.Interrupted)PauseWatch("系统中断");
            else if(status==WatchStatus.Fullscreen||condition==WatchCondition.Fullscreen)PauseWatch("未授权全屏陪看");
            else if(status==WatchStatus.NoSignal)PauseWatch("画面不可用");
            else if(status==WatchStatus.ResizeTimeout)PauseWatch("窗口调整超时");
            else if(status==WatchStatus.Blank)PauseWatch("画面持续空白");
            else if(status==WatchStatus.Minimized||condition==WatchCondition.Pause)PauseWatch("窗口暂不可用");
            else if(condition==WatchCondition.Adjusting)return;
            else if(!HasInvitedOnScreen(Screen.FromRectangle(bounds).WorkingArea))PauseWatch("没有同屏室友");
            else{
                var cue=watchFeed.Latest;
                if(cue!=null)WatchLifeTick(cue,watchInvited,bounds,watchFeed.Seconds);
            }
        }
    }
}
