using System;
using System.Drawing;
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
                if(!away&&grabbed==null&&!menu.Visible)SetAway(true);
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
                EndHover();Interrupted();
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
        void ResizePets(bool reset){
            foreach(var p in pets){
                bool home=reset||!p.Pref.Placed;
                var display=home?Screen.PrimaryScreen:Screen.FromPoint(new Point(p.Pref.X,p.Pref.Y));
                MeasurePet(p,display);
                var a=p.WorkArea;
                int height=p.BodyHeight;
                if(home)p.Place(a.Right-height*(.62f+(2-p.Id)*1.05f),a.Bottom-4*p.ScaleFactor,a,height,true);
                else p.Place(p.Pref.X,p.Pref.Y,a,height,true);
            }
        }
        void CheckDisplays(){
            foreach(var p in pets){
                if(p.Held)continue;
                var display=Screen.FromPoint(p.Feet);
                var previous=p.WorkArea;int oldHeight=p.BodyHeight;
                MeasurePet(p,display);
                var a=p.WorkArea;
                if(previous==a&&oldHeight==p.BodyHeight&&a.Contains(p.Feet)
                   &&p.Feet.Y-p.BodyHeight>=a.Top&&p.X-p.BodyHeight*Pet.HalfSpan>=a.Left-1
                   &&p.X+p.BodyHeight*Pet.HalfSpan<=a.Right+1)continue;
                CancelScene();p.Stop(now);
                // Keep pets sitting on the work-area edge when the taskbar or DPI moves.
                float y=Math.Abs(p.Pref.Y-previous.Bottom)<=12?a.Bottom-4*p.ScaleFactor:p.Pref.Y;
                p.Place(p.Pref.X,y,a,p.BodyHeight,true);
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
