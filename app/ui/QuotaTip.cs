using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace Nest {
    // Fully click-through. The card is owned by the roommate under the pointer, not by a timer callback.
    internal sealed class QuotaTip:Layer {
        Bitmap image;
        long second=-1;
        int lastId=-1;
        float lastScale;
        QuotaHub.View last;
        WorkSignal lastJob;
        bool previousQuota;
        Point previous;
        internal QuotaTip(){Ghost=true;Text="三小只同居屋  额度速览";}
        internal static Rectangle Position(Rectangle area,Point head,Point feet,Size size,int gap){
            int x=Math.Max(area.Left,Math.Min(area.Right-size.Width,head.X-size.Width/2));
            int y=head.Y-gap-size.Height;
            if(y<area.Top)y=feet.Y+gap;
            return new Rectangle(x,Math.Max(area.Top,Math.Min(area.Bottom-size.Height,y)),size.Width,size.Height);
        }
        internal void ShowFor(Pet actor,int source,QuotaHub.View view,DateTime utc,WorkSignal job=null,bool showQuota=true){
            Rectangle a=actor.Area;
            var s=view.Data;
            int rows=s==null||!s.HasValues?1:source==1?2:Math.Min(4,Math.Max(1,s.Windows.Count));
            int height=showQuota?89+rows*40+(job==null?0:96):151;
            float scale=Math.Min(actor.ScaleFactor,Math.Min(a.Width/294f,a.Height/(float)(height+6)));
            if(scale<.4f)return;
            var size=new Size((int)Math.Ceiling(288*scale),(int)Math.Ceiling(height*scale));
            var spot=Position(a,actor.Bubble,actor.Feet,size,(int)(6*scale));
            long tick=utc.Ticks/TimeSpan.TicksPerSecond;
            bool change=job!=lastJob||previousQuota!=showQuota||actor.Id!=lastId||image==null||size!=image.Size||last!=view||lastScale!=scale||tick!=second;
            if(!change&&Visible&&spot.Location==previous)return;
            if(change){
                if(image==null||image.Size!=size){
                    if(image!=null)image.Dispose();image=Art.New(size.Width,size.Height);
                }
                using(var g=Art.PenBoard(image)){
                    g.Clear(Color.Transparent);LedgerPaint.Prepare(g,scale);
                    PaintCard(g,actor.Id,source,view,utc,rows,height,job,showQuota);
                }
                last=view;lastJob=job;previousQuota=showQuota;lastScale=scale;second=tick;lastId=actor.Id;
            }
            previous=spot.Location;Present(image,spot.X,spot.Y);
            if(!Visible)Show();
        }
        static void PaintCard(Graphics g,int id,int source,QuotaHub.View view,DateTime utc,int rows,int height,WorkSignal job,bool showQuota){
            var color=Art.Accent[id];var s=view.Data;
            LedgerPaint.Fill(g,Color.FromArgb(31,41,38,79),3,4,282,height-5,27);
            LedgerPaint.Fill(g,LedgerPaint.Tint(color,.42),3,1,282,height-6,27);
            LedgerPaint.Fill(g,Color.White,4,2,280,height-8,26);
            LedgerPaint.Star(g,color,21,24,6);
            LedgerPaint.Label(g,Art.Names[id]+"   "+QuotaText.Services[source],14,color,31,9,171,29,true);
            if(job!=null){
                WorkArt.Chip(g,id,job.State,193,13,79,false,false);
                WorkArt.Detail(g,id,job,utc,14,43,260);
            }
            if(!showQuota){
                LedgerPaint.Mid(g,"额度联动已关闭  ·  右键查看工作手账",11.5f,LedgerPaint.Muted,12,110,264,26);
                return;
            }
            var frame=g.Save();
            if(job!=null){
                LedgerPaint.Label(g,source==1?"账户用量":"剩余额度",13,LedgerPaint.Muted,16,108,164,28,true);
                g.TranslateTransform(0,96);
            }
            LedgerPaint.Badge(g,QuotaText.Status(s,view.Busy,utc),193,13,79);
            if(s==null||!s.HasValues){
                LedgerPaint.Mid(g,view.Busy?"正在读取额度…":s==null?"等待数据":s.Error,13,LedgerPaint.Ink,10,45,268,35);
            }else if(source==1){
                for(int i=0;i<2;i++){
                    decimal? value=i==0?s.Balance:QuotaText.TodayValid(s,utc)?s.Today:null;
                    int y=43+i*40;
                    LedgerPaint.Label(g,i==0?"账户余额":"今日消费",13,LedgerPaint.Muted,16,y,97,33);
                    LedgerPaint.Right(g,QuotaText.Money(value,s.Currency),17,color,104,y,168,33,true);
                }
            }else{
                for(int i=0;i<rows&&i<s.Windows.Count;i++){
                    var w=s.Windows[i];int y=43+i*40;
                    var tone=w.Group=="Claude"?Color.FromArgb(186,98,40):color;
                    LedgerPaint.Label(g,QuotaText.Title(w,source),13,LedgerPaint.Ink,16,y,167,21,true);
                    LedgerPaint.Right(g,QuotaText.Percent(w,utc),15,tone,182,y,90,21,true);
                    LedgerPaint.Meter(g,w,utc,tone,18,y+27,115,5);
                    LedgerPaint.Right(g,QuotaText.Left(w,utc),11,LedgerPaint.Muted,130,y+18,142,20);
                }
            }
            g.Restore(frame);
            LedgerPaint.Fill(g,LedgerPaint.Track,16,height-42,256,1,1);
            string hint=s!=null&&s.Windows.Count>4?"全部周期见工作手账":"右键打开工作手账";
            string first=source==1?QuotaText.FirstReading(s,utc):"";
            if(first.Length>0)hint=first;
            LedgerPaint.Label(g,hint,11.5f,LedgerPaint.Muted,15,height-37,151,24);
            LedgerPaint.Right(g,(first.Length>0?"更新 ":"")+QuotaText.Stamp(s,utc),11.5f,LedgerPaint.Muted,166,height-37,106,24);
        }
        internal void Clear(){
            if(Visible)Hide();
            last=null;lastJob=null;second=-1;
            if(image!=null){image.Dispose();image=null;}
        }
        internal void DrawPreview(Graphics g,int x,int y){if(image!=null)g.DrawImageUnscaled(image,x,y);}
        internal Size DrawSize {get{return image==null?Size.Empty:image.Size;}}
        protected override void Dispose(bool disposing){if(disposing)Clear();base.Dispose(disposing);}
    }
}
