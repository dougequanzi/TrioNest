using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        readonly QuotaHub quotas;
        readonly QuotaTip tip=new QuotaTip();
        WorkBook book;
        Pet hovered;
        Point hoverPoint;
        double sinceHover,nextWorkCheck;
        bool restoreBook;

        EmotionStudio emotions;
        bool restoreEmotions;
        void OpenEmotions(){
            if(away)return;
            EndHover();
            if(emotions==null||emotions.IsDisposed){
                emotions=new EmotionStudio(art);
                var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                emotions.Location=new Point(area.Left+Math.Max(0,(area.Width-emotions.Width)/2),
                                            area.Top+Math.Max(0,(area.Height-emotions.Height)/2));
                emotions.Icon=icon;emotions.TopMost=true;
            }
            if(!emotions.Visible)emotions.Show();
            emotions.Activate();
        }
        void OpenBook(){
            EndHover();
            if(book==null||book.IsDisposed){
                book=new WorkBook(art,quotas,jobs,state.Sources,SetLink,ToggleActivity,()=>state.WorkCare,()=>state.Social&&!Focused&&!state.Ghost,SetCare,CareCaption,OpenStudio,OpenEmotions,delegate{book.Hide();Notebook();},testing);
                var a=Screen.FromPoint(Cursor.Position).WorkingArea;
                book.Location=new Point(a.Left+Math.Max(0,(a.Width-book.Width)/2),a.Top+Math.Max(0,(a.Height-book.Height)/2));
                book.Icon=icon;book.TopMost=true;
            }
            if(journal!=null&&!journal.IsDisposed&&journal.Visible)journal.Hide();
            if(!book.Visible)book.Show();
            book.Pulse(true);book.Activate();
        }
        void SetLink(bool on){
            state.LinkQuota=on;quotas.Enable(on);EndHover();
            if(book!=null&&!book.IsDisposed&&book.Visible)book.Pulse(true);
            Save();
        }
        void SetHover(bool on){
            state.HoverQuota=on;EndHover();Save();
        }
        void EndHover(){
            hovered=null;tip.Clear();
        }
        bool AllowHover {get{
            return !Focused&&!away&&!state.Hidden&&!state.Ghost&&(state.LinkQuota||state.LinkActivity)&&state.HoverQuota&&
                !InStudio&&!menu.Visible&&grabbed==null&&speaker<0&&(book==null||!book.Visible);
        }}
        void HoverAt(Pet target,Point cursor){
            if(!AllowHover||target==null||SourceOf(target.Id)<0||!Shown(target)||!target.Visible||target.Held){
                if(hovered!=null||tip.Visible)EndHover();
                return;
            }
            if(hovered!=target){
                EndHover();hovered=target;sinceHover=now;hoverPoint=cursor;return;
            }
            if(!tip.Visible&&Math.Abs(hoverPoint.X-cursor.X)+Math.Abs(hoverPoint.Y-cursor.Y)>6*target.ScaleFactor){
                hoverPoint=cursor;sinceHover=now;
            }
            if(now-sinceHover<.65)return;
            int source=SourceOf(target.Id);
            quotas.Request(source,false);
            tip.ShowFor(target,source,quotas.Get(source),DateTime.UtcNow,jobs.Enabled?jobs.Get(source):null,quotas.Enabled);
        }
        void WorkTick(double tick){
            if(tick<nextWorkCheck)return;
            nextWorkCheck=tick+.095;
            if(book!=null&&!book.IsDisposed&&book.Visible)book.Pulse(false);
            if(!AllowHover){if(hovered!=null)EndHover();return;}
            TrackPointer(Cursor.Position);
        }
        void TrackPointer(Point pt){
            Pet target=null;
            foreach(var p in pets){
                if(!Shown(p)||!p.Visible||Math.Abs(p.DisplayFeet.X-pt.X)>p.BodyHeight||
                   pt.Y>p.DisplayFeet.Y+.15*p.BodyHeight||pt.Y<p.DisplayFeet.Y-1.45*p.BodyHeight)continue;
                if(WindowFromPoint(pt)==p.Handle&&p.Hit(p.PointToClient(pt))){target=p;break;}
            }
            HoverAt(target,pt);
        }
    }
}
