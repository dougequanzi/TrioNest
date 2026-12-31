using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // This flag is deliberately not part of the profile. Visibility, focus and
        // mouse preferences survive both alt-tab and exiting while suppression is active.
        bool away,restoreJournal,restoreGallery;
        double nextPoll,clearSince=-1;
        int gripHeight;
        void SetAvoid(bool enabled){
            state.AvoidFullscreen=enabled;clearSince=-1;nextPoll=0;
            if(!enabled)SetAway(false);
            Save();
        }
        void PollForeground(bool covered,double wall){
            if(covered){
                PauseWatch("全屏避让");
                clearSince=-1;
                if(!away&&!menu.Visible&&!houseMenu.Visible)SetAway(true);
            }else if(away){
                if(clearSince<0)clearSince=wall;
                if(wall-clearSince>=.65)SetAway(false);
            }
        }
        void SetAway(bool hide){
            if(hide)PauseWatch("全屏避让");
            if(hide==away)return;
            away=hide;clearSince=-1;
            if(hide){
                CancelTrip();CancelGrabs();DrawHouse();EndHover();Interrupted();
                restoreRoutes=routes!=null&&!routes.IsDisposed&&routes.Visible;
                if(restoreRoutes)routes.Hide();
                if(BoardVisible){
                    reopenBoard=true;
                    board.Hide();UnloadBoard();
                }
                restoreWatchPanel=watchPanel!=null&&!watchPanel.IsDisposed&&watchPanel.Visible;
                if(restoreWatchPanel)watchPanel.Hide();
                restoreEmotions=emotions!=null&&!emotions.IsDisposed&&emotions.Visible;
                if(restoreEmotions)emotions.Hide();
                restoreStudio=InStudio;
                if(restoreStudio)studio.Hide();
                restoreBook=book!=null&&!book.IsDisposed&&book.Visible;
                if(restoreBook)book.Hide();
                restoreJournal=journal!=null&&!journal.IsDisposed&&journal.Visible;
                restoreGallery=gallery!=null&&!gallery.IsDisposed&&gallery.Visible;
                if(restoreJournal)journal.Hide();
                if(restoreGallery)gallery.Hide();
                foreach(var p in pets)p.Hide();
            }else{
                CheckDisplays();
                if(reopenBoard){
                    reopenBoard=false;
                    if(BoardOpen)board.RestorePanel();else OpenBoard();
                }
                if(restoreRoutes&&routes!=null&&!routes.IsDisposed)routes.RestorePanel();
                if(restoreJournal&&journal!=null&&!journal.IsDisposed&&!journal.Visible)journal.RestorePanel();
                if(restoreGallery&&gallery!=null&&!gallery.IsDisposed&&!gallery.Visible)gallery.RestorePanel();
                if(restoreBook&&book!=null&&!book.IsDisposed&&!book.Visible)book.RestorePanel();
                if(restoreStudio&&studio!=null&&!studio.IsDisposed&&!studio.Visible)studio.RestorePanel();
                if(restoreEmotions&&emotions!=null&&!emotions.IsDisposed&&!emotions.Visible)emotions.RestorePanel();
                if(restoreWatchPanel&&watchPanel!=null&&!watchPanel.IsDisposed&&!watchPanel.Visible)watchPanel.RestorePanel();
                restoreWatchPanel=restoreEmotions=restoreStudio=restoreBook=restoreJournal=restoreGallery=false;
                nextSocial=Math.Max(nextSocial,now+15);
                nextAutoChat=Math.Max(nextAutoChat,now+30);
                Draw();
            }
        }
        void MeasurePet(Pet p,Screen display){
            p.WorkArea=display.WorkingArea;
            p.ScaleFactor=DisplayDpi.At(display);
            p.BodyHeight=DisplayDpi.Body(sizes[state.SizeIndex],p.ScaleFactor,p.WorkArea);
        }
        static Screen SavedMonitor(Member m){
            string device=m.Desktop.Device;
            if(device.Length==0||!m.Desktop.X.HasValue||!m.Desktop.Y.HasValue)
                return Screen.FromPoint(new Point(m.X,m.Y));
            return Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==device)??Screen.PrimaryScreen;
        }
        static Point SavedFeet(Member m,Rectangle work,float scale){
            if(m.Desktop.Device.Length==0||!m.Desktop.X.HasValue||!m.Desktop.Y.HasValue)
                return new Point(m.X,m.Y);
            Point result=m.Desktop.Resolve(work,1).Location;
            if(work.Bottom-result.Y<=12)result.Y=work.Bottom-(int)Math.Round(4*scale);
            return result;
        }
        void ResizePets(bool reset){
            foreach(var p in pets){
                bool home=(reset&&!p.Pref.Inside)||!p.Pref.Placed;
                var display=home?Screen.PrimaryScreen:SavedMonitor(p.Pref);
                MeasurePet(p,display);
                var a=p.WorkArea;
                int height=p.BodyHeight;
                if(home)p.Place(a.Right-height*(.62f+(2-p.Id)*1.05f),a.Bottom-4*p.ScaleFactor,a,height,true);
                else{
                    var point=SavedFeet(p.Pref,a,p.ScaleFactor);
                    p.Place(point.X,point.Y,a,height,!p.Pref.Inside);
                }
            }
        }
        void CheckDisplays(){
            CheckBoardDisplay();
            LocateHouse();
            foreach(var p in pets){
                if(p.Held)continue;
                if(p.Pref.Inside){
                    // An indoor resident has no live desktop window to receive DPI changes.
                    var saved=SavedMonitor(p.Pref);
                    if(saved.WorkingArea!=p.WorkArea||p.ScaleFactor!=DisplayDpi.At(saved)){
                        MeasurePet(p,saved);
                        var anchor=SavedFeet(p.Pref,p.WorkArea,p.ScaleFactor);
                        p.Place(anchor.X,anchor.Y,p.WorkArea,p.BodyHeight,false);
                    }
                    continue;
                }
                var display=SavedMonitor(p.Pref);
                var previous=p.WorkArea;int oldHeight=p.BodyHeight;
                MeasurePet(p,display);
                var a=p.WorkArea;
                if(previous==a&&oldHeight==p.BodyHeight&&a.Contains(p.Feet)
                   &&p.Feet.Y-p.BodyHeight>=a.Top&&p.X-p.BodyHeight*Pet.HalfSpan>=a.Left-1
                   &&p.X+p.BodyHeight*Pet.HalfSpan<=a.Right+1)continue;
                CancelScene();p.Stop(now);
                var point=SavedFeet(p.Pref,a,p.ScaleFactor);
                p.Place(point.X,point.Y,a,p.BodyHeight,true);
            }
        }
        void FollowPointer(Pet p,Point point){
            var screen=Screen.FromPoint(point);
            if(screen.WorkingArea!=p.WorkArea)MeasurePet(p,screen);
            var target=DisplayDpi.Grip(point,press,origin,gripHeight,p.BodyHeight);
            // Let the sprite span the join between monitors while captured.
            // Only the release is clamped to the work area under the pointer.
            p.DragAt(target);
            p.PaintFrame(art,now,p.BodyHeight,Focused);
        }
    }
}
