using System;
using System.Diagnostics;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // This optional test never enumerates windows. The child publishes its
        // own HWND on a private channel. The parent verifies the creator PID.
        const string FixturePrefix=@"Local\TrioNest-Watch-";
        const int OwnerOffset=0,HandleOffset=8,CommandOffset=16,AckOffset=20;
        const int ReadyFixture=1,CoverFixture=2,ResizeFixture=3,MinimizeFixture=4,RestoreFixture=5,RenameFixture=6,FreezeFixture=7,ContinueFixture=8,FullFixture=9,NormalFixture=10,BlackFixture=11,ExitFixture=99;
        [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]
        static extern uint FixtureOwner(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll",EntryPoint="ShowWindow")]
        static extern bool ShowFixture(IntPtr hwnd,int action);

        sealed class FixtureForm : Form {
            internal FixtureForm(Rectangle bounds,Color color){
                FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
                ShowInTaskbar=false;BackColor=color;Bounds=bounds;DoubleBuffered=true;
                Text="三小只 · 陪看自测";
            }
            protected override bool ShowWithoutActivation { get{return true;} }
        }

        internal static int WatchFixture(string key){
            Guid id;
            if(!Guid.TryParseExact(key,"N",out id))return 2;
            try{
                var area=Screen.PrimaryScreen.WorkingArea;
                var region=new Rectangle(area.Left+32,area.Top+40,268,170);
                var blue=Color.FromArgb(30,112,220);
                using(var memory=MemoryMappedFile.OpenExisting(FixturePrefix+id.ToString("N")))
                using(var channel=memory.CreateViewAccessor(0,32))
                using(var target=new FixtureForm(region,blue))
                using(var cover=new FixtureForm(Rectangle.Inflate(region,14,14),Color.FromArgb(55,148,55)))
                using(var pulse=new System.Windows.Forms.Timer{Interval=40}){
                    var lifetime=Stopwatch.StartNew();
                    int last=0,x=0;
                    target.Paint+=delegate(object sender,PaintEventArgs e){
                        // A tiny pulse keeps redrawing the test surface without
                        // crossing the detector's deliberate motion threshold.
                        e.Graphics.FillRectangle(Brushes.White,x,14,3,3);
                    };
                    pulse.Tick+=delegate{
                        int cmd=channel.ReadInt32(CommandOffset);
                        if(cmd==ExitFixture||lifetime.ElapsedMilliseconds>105000){target.Close();return;}
                        if(cmd!=last){
                            switch(cmd){
                                case ReadyFixture:
                                    using(var self=Process.GetCurrentProcess())channel.Write(OwnerOffset,self.Id);
                                    channel.Write(HandleOffset,target.Handle.ToInt64());
                                    break;
                                case ContinueFixture: target.BackColor=blue;break;
                                case FullFixture:
                                    target.SendToBack();target.Bounds=Screen.PrimaryScreen.Bounds;break;
                                case NormalFixture: target.Bounds=region;target.BackColor=blue;break;
                                case BlackFixture: target.BackColor=Color.Black;break;
                                case CoverFixture:
                                    cover.TopMost=true;cover.Show();
                                    if(!cover.Visible||!cover.Bounds.Contains(target.Bounds))return;
                                    target.BackColor=Color.FromArgb(225,82,35);break;
                                case ResizeFixture:
                                    target.ClientSize=new Size(184,128);target.BackColor=Color.FromArgb(225,82,35);break;
                                case MinimizeFixture:
                                    cover.Hide();target.BackColor=blue;ShowFixture(target.Handle,7);break; // SW_SHOWMINNOACTIVE
                                case RenameFixture: target.Text="三小只 · 已切换内容";break;
                                case RestoreFixture:
                                    ShowFixture(target.Handle,4);break; // SW_SHOWNOACTIVATE
                            }
                            last=cmd;channel.Write(AckOffset,last);
                        }
                        if(cmd!=FreezeFixture){x=(x+4)%(target.ClientSize.Width+1);target.Invalidate();}
                    };
                    target.Shown+=delegate{pulse.Start();};
                    Application.Run(target);
                    return 0;
                }
            }catch(Exception){return 2;}
        }

        bool FixtureWait(Func<bool> ready,int timeout){
            var t=Stopwatch.StartNew();
            do{
                Application.DoEvents();
                if(watchTarget!=null||watchFeed!=null)WatchTick();
                if(ready())return true;
                Thread.Sleep(38);
            }while(t.ElapsedMilliseconds<timeout);
            return false;
        }
        WatchCue ExpectFixtureColor(WatchFeed feed,int sign,string check){
            WatchCue cue=null;
            bool read=FixtureWait(delegate{
                cue=feed.Latest;
                return feed.Finished||(cue!=null&&cue.Warmth*sign>.32);
            },6000);
            Require(read&&cue!=null&&feed==watchFeed&&!feed.Finished&&feed.Status==WatchStatus.Active,check+" ("+feed.Status+")");
            return cue;
        }

        void CheckWatchCapture(){
            bool running=timer.Enabled;timer.Stop();
            try{RunWatchCapture();}finally{if(running)timer.Start();}
        }
        void RunWatchCapture(){
            CareFixture();
            var area=Screen.PrimaryScreen.WorkingArea;
            foreach(var p in pets)p.Place(area.Left+area.Width/2+(p.Id-1)*1.17f*h,area.Bottom-4,area,h,false);
            string key=Guid.NewGuid().ToString("N");
            var start=new ProcessStartInfo(Application.ExecutablePath,"--watch-fixture "+key){
                CreateNoWindow=true,UseShellExecute=false
            };
            using(var memory=MemoryMappedFile.CreateNew(FixturePrefix+key,32))
            using(var channel=memory.CreateViewAccessor(0,32))
            using(var child=Process.Start(start)){
                try{
                    Action<int> send=delegate(int cmd){
                        channel.Write(CommandOffset,cmd);
                        Require(FixtureWait(()=>channel.ReadInt32(AckOffset)==cmd,cmd==ReadyFixture?6000:2000),
                            "dedicated WGC fixture acknowledged step "+cmd);
                    };
                    send(ReadyFixture);
                    IntPtr hwnd=new IntPtr(channel.ReadInt64(HandleOffset));
                    uint pid;
                    Require(!child.HasExited&&channel.ReadInt32(OwnerOffset)==child.Id&&
                        FixtureOwner(hwnd,out pid)!=0&&pid==(uint)child.Id,"capture only the private test child");
                    HandlePoint("WGC before first capture",true);
                    // Use only our private fixture. A lone viewer may be carried
                    // across a seam without a second authorization or new reader.
                    using(var only=WatchWindow.Inspect(hwnd)){
                        Require(only!=null&&StartAuthorized(only,new[]{false,false,true}),
                            "single viewer can start the fixture");
                        var feed=watchFeed;var life=watchLife;var cat=pets[2];
                        Require(FixtureWait(()=>watchFeed==feed&&Watching(cat)&&ReadWatchSnapshot().Phase==WatchPhase.Live,6000),
                            "lone viewer sees the test window ("+feed.Status+", "+ReadWatchSnapshot().Status+")");
                        var drop=new Point(area.Left+area.Width/2,area.Top+area.Height/2);
                        HoldOver(cat,drop);
                        cat.WorkArea=new Rectangle(area.Left-area.Width,area.Top,area.Width,area.Height);
                        WatchTick();
                        var held=ReadWatchSnapshot().Actors[2];
                        Require(cat.Held&&watchFeed==feed&&held.Invited&&!held.Watching&&held.Reason.Contains("跨屏"),
                            "crossing a monitor boundary with the last viewer keeps the live reader");
                        Release(false);WatchTick();
                        Require(watchFeed==feed&&watchLife==life&&Watching(cat),"cancel preserves reader and mood engine");
                        HoldOver(cat,drop);Release(true);WatchTick();
                        Require(watchFeed==feed&&Watching(cat)&&watchLife==life&&cat.ProtectedUntil>now,
                            "same-screen release resumes on the original feed without a cooldown");
                        HoldOver(cat,GoldStar());
                        Require(cat.Held&&AcceptsDrop(GoldStar()),"fixture drop is over the villa entrance");
                        Release(true);
                        Require(cat.Pref.Inside&&watchTarget==null&&watchInvited==null&&watchFeed==null,
                            "last viewer entering home clears consent");
                        Require(FixtureWait(()=>feed.Finished,2500),"last viewer entering home releases the worker");
                        CallOutside(cat);cat.Stop(now);cat.Place(area.Left+area.Width/2+1.17f*h,area.Bottom-4,area,h,false);
                    }
                    using(var target=WatchWindow.Inspect(hwnd)){
                        Rectangle before,after;
                        var invite=new[]{true,true,true};
                        Require(target!=null,"test window passes normal authorization checks");
                        Require(target.Check(out before)==WatchCondition.Ready,"fixture is visible");
                        Require(StartAuthorized(target,invite)&&watchFeed!=null,"start authorized WGC session");
                        var first=watchFeed;
                        ExpectFixtureColor(first,-1,"cool WGC sample");
                        HandlePoint("WGC active",false);
                        Require(FixtureWait(delegate{
                            var cue=first.Latest;
                            return cue!=null&&cue.Kind==WatchKind.Still;
                        },4500),"real WGC baseline completes warmup");
                        send(CoverFixture);
                        var cut=ExpectFixtureColor(first,1,"warm sample from target behind a green cover");
                        WatchTick();
                        Require(cut.Kind==WatchKind.Cut&&watchLife!=null&&
                            watchLife.Hops(0)==0&&watchLife.Hops(2)<0&&watchLife.Hops(1)<0,
                            "the captured cut reaches the dragon first");
                        Require(FixtureWait(()=>watchLife!=null&&watchLife.Hops(2)==1&&watchLife.Hops(1)==2,1800),
                            "the cat and whale react to the actual window cut through two social hops");
                        var snapshot=ReadWatchSnapshot();
                        Require(snapshot.Phase==WatchPhase.Live&&snapshot.HasSample&&snapshot.Hz>0&&snapshot.Hz<=4&&
                            snapshot.Actors.All(a=>a.Watching&&a.Invited&&a.Action!=null&&a.Focus!=null)&&
                            snapshot.Actors[0].Ago>=0,"the observer shows real feed measurements and reactions");
                        snapshot.Actors[0].Levels[0]=-123;
                        Require(ReadWatchSnapshot().Actors[0].Levels[0]>=0,"panel values are detached from the live model");
                        send(BlackFixture);
                        Require(FixtureWait(()=>first.Latest!=null&&!first.Latest.HasSample,1200)&&watchFeed==first,
                            "one black transition discards pixels without retiring the WGC reader");
                        send(ResizeFixture);
                        ExpectFixtureColor(first,1,"resizing after one black frame restores the same reader");
                        send(NormalFixture);
                        ExpectFixtureColor(first,-1,"normal geometry after resizing");
                        send(CoverFixture);
                        ExpectFixtureColor(first,1,"warm color again after resize");
                        send(FreezeFixture);
                        var seats=watchLife;
                        var idle=Stopwatch.StartNew();
                        Require(!FixtureWait(()=>watchFeed!=first||watchLife!=seats||!pets.All(Watching),32200)&&
                            idle.ElapsedMilliseconds>=32000&&first.Status==WatchStatus.Active&&first.Latest!=null&&
                            first.Latest.Kind==WatchKind.Still&&first.Latest.Duration>=30,
                            "32 seconds without invalidations preserve the same session, all viewers and a calm cue");
                        Require(ReadWatchSnapshot().Phase==WatchPhase.Live&&ReadWatchSnapshot().Status=="画面平静",
                            "quiet window remains live in the observer");
                        OpenWatchPanel();watchPanel.Reload();watchPanel.Close();
                        Require(watchFeed==first&&watchLife==seats&&watchTarget==target,
                            "opening and closing the observer never swaps or ends the live session");
                        send(ContinueFixture);
                        var continued=ExpectFixtureColor(first,-1,"same WGC session sees playback resume after the long pause");
                        Require(continued.Kind==WatchKind.Cut&&watchFeed==first,"no new authorization or warmup for a still window");
                        send(ResizeFixture);
                        ExpectFixtureColor(first,1,"fresh warm sample after resize");
                        Require(target.Check(out after)==WatchCondition.Ready&&before.Size!=after.Size,
                            "capture survives target size change");
                        send(MinimizeFixture);
                        Require(FixtureWait(()=>watchFeed==null&&first.Finished,2500)&&
                            first.Latest==null&&watchTarget==target&&target.Check(out after)==WatchCondition.Pause,
                            "minimize pauses capture and releases samples");
                        snapshot=ReadWatchSnapshot();
                        Require(snapshot.Phase==WatchPhase.Paused&&!snapshot.HasSample&&snapshot.Hz==0&&viewedCue==null&&
                            highlight==null&&snapshot.Actors.All(a=>!a.Watching&&a.Ago<0&&a.Levels.All(n=>n==0)),
                            "pause clears the observer, expression and signal");
                        send(RestoreFixture);
                        Require(FixtureWait(()=>target.Check(out after)==WatchCondition.Ready,2500)&&
                            !FixtureWait(()=>watchFeed!=null||watchTarget!=target,650),
                            "restoring the window never silently restarts capture");
                        // A resume dialog may look up the original child only. Even after it
                        // opens, a change to the consent text requires a new confirmation.
                        using(var resume=new WatchPicker(art,target,invite)){
                            resume.SetAvailability(SeatIssue);resume.Show();
                            var buttons=resume.Controls.OfType<Button>();
                            var ok=buttons.Single(b=>b.Text=="确认恢复陪看");
                            Require(ok.Enabled&&watchFeed==null,"reviewing the original does not resume capture");
                            send(RenameFixture);ok.PerformClick();
                            Require(!ok.Enabled&&resume.Target==null&&watchFeed==null,"changed consent text requires a fresh selection");
                            buttons.Single(b=>b.Text=="刷新").PerformClick();
                            ok.PerformClick();
                            Require(resume.Target==target&&resume.Invited.SequenceEqual(invite)&&watchFeed==null,
                                "resume confirmation grants the reviewed target only");
                            resume.Close();
                        }
                        // Only exercise the fixture HWND. Do not take over the user's foreground.
                        Require(StartAuthorized(target,invite,true),"explicit same-window fullscreen grant");
                        var allowed=watchFeed;
                        ExpectFixtureColor(allowed,-1,"windowed baseline before fullscreen");
                        send(FullFixture);
                        Require(FixtureWait(()=>target.Check(out after)==WatchCondition.Fullscreen&&
                            target.Check(out after,true)==WatchCondition.Ready&&after.Size==Screen.PrimaryScreen.Bounds.Size,3000),
                            "dedicated fixture actually covers the display");
                        Require(!FixtureWait(()=>watchFeed!=allowed,800),"fullscreen retains the authorized capture");
                        ExpectFixtureColor(allowed,-1,"same WGC item delivers fullscreen frames");
                        send(NormalFixture);
                        Require(!FixtureWait(()=>watchFeed!=allowed,500),"leaving fullscreen retains the reader");
                        ExpectFixtureColor(allowed,-1,"same item after leaving fullscreen");
                        PauseWatch("手动暂停");
                        Require(StartAuthorized(target,invite),"new confirmation defaults to windowed only");
                        send(FullFixture);
                        Require(FixtureWait(()=>watchFeed==null&&watchTarget==target,3000)&&watchPause=="未授权全屏陪看",
                            "unconfirmed fullscreen pauses the next session");
                        send(NormalFixture);
                        Require(FixtureWait(()=>target.Check(out after)==WatchCondition.Ready,2500)&&watchFeed==null,
                            "leaving fullscreen cannot resume without approval");
                        var warm=HandlePoint("WGC after warmup",true);
                        for(int i=0;i<7;i++){
                            Require(StartAuthorized(target,invite)&&watchFeed!=null,"explicit restart "+(i+1));
                            var active=watchFeed;
                            ExpectFixtureColor(active,-1,"resumed feed reads the original target");
                            if(i<6){
                                string reason=new[]{"manual","focus","room hidden","fullscreen","simulated session lock","simulated suspend"}[i];
                                Require(tray.Text.Contains("陪看中")&&markedIcon!=null,"ongoing tray indicator before "+reason);
                                switch(i){
                                    case 0:
                                        LeaveInvite(1);WatchTick();
                                        Require(watchFeed==active&&!watchInvited[1]&&pets[1].WatchPose==null,
                                            "one actor can leave without interrupting the other invitees");
                                        Require(!ReadWatchSnapshot().Actors[1].Invited,"observer follows individual departure");
                                        HoldOver(pets[0],new Point(area.Left+area.Width/2,area.Top+area.Height/2));
                                        WatchPanelAction();Release(false);WatchTick();
                                        Require(watchFeed==null&&watchLife==null&&watchTarget==target,
                                            "cancel during a manual pause never restarts collection");
                                        break;
                                    case 1: ChangeMode(Mode.Focus);ChangeMode(Mode.Quiet);break;
                                    case 2: SetHidden(true);SetHidden(false);break;
                                    case 3: PollForeground(true,1);SetAway(false);break;
                                    case 4: WatchSwitch(this,new Microsoft.Win32.SessionSwitchEventArgs(
                                        Microsoft.Win32.SessionSwitchReason.SessionLock));break;
                                    case 5: WatchPower(this,new Microsoft.Win32.PowerModeChangedEventArgs(
                                        Microsoft.Win32.PowerModes.Suspend));break;
                                }
                                Require(FixtureWait(()=>active.Finished&&watchFeed==null,2500)&&active.Latest==null&&
                                    watchLife==null&&watchTarget==target&&tray.Text.Contains("已暂停"),
                                    reason+" clears the reader, last cue, and expressions until reconfirmed");
                                var released=HandlePoint("WGC release "+(i+1),false);
                                if(i==5)Require(released[0]-warm[0]<=5&&released[1]-warm[1]<=5&&released[2]-warm[2]<=20,
                                    "WGC repeated stops release native resources without forced collection");
                            }else{
                                channel.Write(CommandOffset,ExitFixture);
                                bool closed=FixtureWait(()=>child.HasExited&&watchFeed==null&&watchTarget==null&&active.Finished,4000);
                                Require(closed,"closing fixture retires the reader and consent (child exited="+child.HasExited+
                                    ", feed released="+(watchFeed==null)+", target released="+(watchTarget==null)+
                                    ", worker finished="+active.Finished+")");
                                Require(active.Latest==null&&target.Check(out after)==WatchCondition.Ended,
                                    "closed fixture releases the last frame and target identity");
                                Require(watchInvited==null&&markedIcon==null&&tray.Text==normalTray,
                                    "closed fixture clears invitations and the tray indicator");
                                Require(ReadWatchSnapshot().Phase==WatchPhase.Off&&viewedCue==null&&highlight==null,
                                    "closed fixture leaves the observer empty");
                            }
                        }
                    }
                }finally{
                    HandlePoint("WGC final",true);
                    channel.Write(CommandOffset,ExitFixture);
                    EndWatch();child.WaitForExit(1800);Fresh();
                }
            }
        }
    }
}
