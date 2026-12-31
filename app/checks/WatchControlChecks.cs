using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckWatchControl(){
            CareFixture();BuildMenu();
            var screenArea=new Rectangle(0,0,1920,1080);
            var viewport=new Rectangle(0,0,1920,1040);
            Require(WatchWindow.Geometry(screenArea,screenArea,screenArea,false)==WatchCondition.Fullscreen&&
                WatchWindow.Geometry(screenArea,screenArea,screenArea,true)==WatchCondition.Ready&&
                WatchWindow.Geometry(viewport,viewport,screenArea,false)==WatchCondition.Ready,
                "only opted-in fullscreen and normal maximized clients pass geometry");
            Require(WatchWindow.Geometry(Rectangle.Empty,screenArea,screenArea,true)==WatchCondition.Adjusting&&
                WatchWindow.Geometry(viewport,Rectangle.Empty,screenArea,false)==WatchCondition.Adjusting,
                "incomplete drag geometry is never accepted as a usable frame");
            Require(SameWatchDisplay(viewport,screenArea)&&!SameWatchDisplay(Rectangle.Empty,screenArea)&&
                !SameWatchDisplay(new Rectangle(-1920,0,1920,1080),screenArea),
                "a taskbar change is not a monitor crossing, adjacent monitors stay distinct");
            var player=new IntPtr(41);
            Require(WatchExempt(player,player,true)&&!WatchExempt(player,player,false)&&
                !WatchExempt(new IntPtr(42),player,true)&&!WatchExempt(IntPtr.Zero,IntPtr.Zero,true),
                "fullscreen exemption cannot transfer to another window");
            var gate=new WatchContinuity(0);
            Require(gate.Sample(4,false,false,false)==WatchStatus.NoSignal&&
                new WatchContinuity(0).Sample(.2,true,false,true)==WatchStatus.Blank,"cold black or missing first frame is not accepted");
            gate=new WatchContinuity(0);
            Require(gate.Sample(.1,true,false,false)==WatchStatus.Active&&gate.Sample(63,false,false,false)==WatchStatus.Active&&
                gate.Sample(64,true,false,true)==WatchStatus.Active&&gate.Sample(64.5,false,false,false)==WatchStatus.Active&&
                gate.Sample(65,true,false,false)==WatchStatus.Active,"verified still and a brief black transition preserve consent");
            Require(gate.Sample(66,true,false,true)==WatchStatus.Active&&gate.Sample(67.5,false,false,false)==WatchStatus.Blank,
                "sustained blank times out even if no further frames arrive");
            gate=new WatchContinuity(0);
            Require(gate.Sample(1,false,true,false)==WatchStatus.Active&&gate.Sample(4,false,true,false)==WatchStatus.Active&&
                gate.Sample(7,true,false,false)==WatchStatus.Active&&gate.Sample(25,false,false,false)==WatchStatus.Active,
                "successfully resized source has no static timeout");
            gate=new WatchContinuity(0);
            for(int i=1;i<=15;i++)gate.Sample(i,false,true,false);
            Require(gate.Sample(16,false,true,false)==WatchStatus.ResizeTimeout,"endless resize is bounded");
            var rate=new WatchRate();
            var mark=new WatchCue{HasSample=true};
            for(int i=0;i<8;i++)rate.Stamp(mark,.25*i,true);
            Require(mark.Hz==4,"sample rate counts only successful reads over two seconds");
            rate.Stamp(mark,2,false);
            Require(mark.Hz==3.5,"stale frames expire and heartbeats do not count");
            rate.Stamp(mark,4,false);
            Require(mark.Hz==0&&mark.HasSample,"zero new frames does not end a verified source");
            rate.Stamp(mark,5,true);
            rate.Stamp(new WatchCue(),5.25,false);
            rate.Stamp(mark,5.5,true);
            Require(mark.Hz==.5,"resize clears the previous sample rate");
            var invite=new[]{true,true,true};
            var dragon=pets[0];
            var screen=dragon.WorkArea;
            Require(WatchExclusion(dragon,invite,screen)==null&&
                WatchExclusion(dragon,invite,Rectangle.Empty).Contains("屏幕"),"observer distinguishes a different monitor");
            dragon.Life.Energy=22;
            Require(WatchExclusion(dragon,invite,screen).Contains("歇"),"observer explains low energy");
            dragon.Life.Energy=80;
            state.LinkActivity=true;
            Job(0,JobState.Running,"watch-session");
            Require(WatchExclusion(dragon,invite,screen).Contains("工作"),"observer explains active work");
            CareFixture();
            OpenWatchPanel();
            Require(ReadWatchSnapshot().Phase==WatchPhase.Off&&!watchOpening&&watchPanel.Visible,
                "opening the observer does not request a window or start capture");
            SetAway(true);
            Require(!watchPanel.Visible,"fullscreen hides the observer");
            SetAway(false);
            Require(watchPanel.Visible&&watchFeed==null&&watchTarget==null,"observer restores without consent");
            watchPanel.Close();BuildMenu();
            Require(watchFeed==null&&watchTarget==null&&watchLife==null&&
                menu.Items.Cast<ToolStripItem>().Any(x=>x.Text.StartsWith("陪我一起看")),"watch stays off at startup and on menu open");
            Require(!StartAuthorized(null,new[]{true,true,true})&&watchFeed==null,"no target means no reader");
            using(var live=MarkWatch(true))
            using(var paused=MarkWatch(false)){
                Require(live.Width==32&&paused.Height==32,"tray has live and paused indicators");
            }
            ChangeMode(Mode.Focus);BuildMenu();
            Require(ReadWatchSnapshot().Blocked,"observer honors focus mode");
            Require(!menu.Items.Cast<ToolStripItem>().First(x=>x.Text.StartsWith("陪我一起看")).Enabled,
                "focus blocks new consent");
            ChangeMode(Mode.Quiet);
            SetHidden(true);BuildMenu();
            Require(!menu.Items.Cast<ToolStripItem>().First(x=>x.Text.StartsWith("陪我一起看")).Enabled,
                "hidden room blocks new consent");
            SetHidden(false);Fresh();
        }
    }
}
