using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal static class LedgerPaint {
        internal static readonly Color Paper=Color.FromArgb(246,247,253),Ink=Color.FromArgb(42,43,73),
            Muted=Color.FromArgb(91,99,128),Track=Color.FromArgb(233,236,247),Good=Color.FromArgb(27,126,101),
            Alert=Color.FromArgb(159,84,28);
        internal static Color Tint(Color c,double opacity) {
            return Color.FromArgb((int)(255+(c.R-255)*opacity),(int)(255+(c.G-255)*opacity),(int)(255+(c.B-255)*opacity));
        }
        internal static void Prepare(Graphics g,float z){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.TextRenderingHint=TextRenderingHint.AntiAlias;
            g.ScaleTransform(z,z);
        }
        internal static void Fill(Graphics g,Color c,float x,float y,float w,float h,float d){
            if(w<=0||h<=0)return;
            using(var b=new SolidBrush(c))using(var path=Art.Round(new RectangleF(x,y,w,h),d))g.FillPath(b,path);
        }
        internal static void Label(Graphics g,string s,float font,Color ink,float x,float y,float w,float h,
                                   bool bold=false,StringAlignment align=StringAlignment.Near){
            if(string.IsNullOrEmpty(s))return;
            using(var f=new Font("Microsoft YaHei UI",font,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(ink))
            using(var fmt=new StringFormat{Alignment=align,LineAlignment=StringAlignment.Center,
                    FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}){
                g.DrawString(s,f,b,new RectangleF(x,y,w,h),fmt);
            }
        }
        internal static void Mid(Graphics g,string s,float font,Color c,float x,float y,float w,float h,bool bold=false){
            Label(g,s,font,c,x,y,w,h,bold,StringAlignment.Center);
        }
        internal static void Right(Graphics g,string s,float font,Color c,float x,float y,float w,float h,bool bold=false){
            Label(g,s,font,c,x,y,w,h,bold,StringAlignment.Far);
        }
        internal static void Badge(Graphics g,string status,float x,float y,float w){
            Color tone=status=="已读取"?Good:status=="旧快照"||status=="待同步"?Alert:Muted;
            Fill(g,Tint(tone,.10),x,y,w,23,23);
            Fill(g,tone,x+10,y+9,5,5,5);
            Mid(g,status,12,tone,x+14,y,w-18,23,true);
        }
        internal static void Meter(Graphics g,QuotaWindow w,DateTime now,Color color,float x,float y,float width,float thickness){
            Fill(g,Track,x,y,width,thickness,thickness);
            if(w.Expired(now)||!w.Remaining.HasValue||w.Remaining<=0||w.Remaining>100)return;
            Fill(g,color,x,y,Math.Max(thickness*.5f,width*(float)w.Remaining.Value/100f),thickness,thickness);
        }
        internal static void Star(Graphics g,Color color,float x,float y,float s){
            using(var b=new SolidBrush(color)){
                float k=s*.28f;
                g.FillPolygon(b,new[]{new PointF(x,y-s),new PointF(x+k,y-k),new PointF(x+s,y),new PointF(x+k,y+k),
                    new PointF(x,y+s),new PointF(x-k,y+k),new PointF(x-s,y),new PointF(x-k,y-k)});
            }
        }
        internal static string Hint(int id,QuotaSnapshot s,DateTime utc){
            if(QuotaText.Stale(s,utc))return "上次记录，等待来源更新";
            if(s.Windows.Any(w=>w.Expired(utc)))return "已到重置时间，等待来源更新";
            if(id==1&&s.Today.HasValue){
                string first=QuotaText.FirstReading(s,utc);
                if(first.Length>0)return "当前账本累计  ·  "+first;
            }
            if(!string.IsNullOrWhiteSpace(s.Notice))return s.Notice;
            return id==0?"仅含 Codex 用量":id==1?"按本地日期统计":"最近更新的账号快照";
        }
        internal static void Card(Graphics g,Art art,int id,int service,int x,QuotaHub.View view,bool enabled,int page,DateTime utc,WorkSignal job){
            var s=view.Data;
            var accent=Art.Accent[id];
            Fill(g,Color.FromArgb(230,233,245),x,77,282,566,34);
            Fill(g,Color.White,x,74,282,566,34);
            var clip=g.Save();
            using(var path=Art.Round(new RectangleF(x,74,282,566),34)){
                g.SetClip(path);
                using(var bg=new LinearGradientBrush(new Rectangle(x,74,282,132),Tint(accent,.13),Color.White,80))
                    g.FillRectangle(bg,x,74,282,132);
            }
            g.Restore(clip);
            Fill(g,Tint(accent,.115),x+19,88,101,101,101);
            Star(g,Tint(accent,.5),x+24,105,5.5f);
            Star(g,Color.FromArgb(243,178,68),x+113,171,6);
            var state=job==null?JobState.Unknown:job.State;
            string portrait=state==JobState.Unknown?(id==0?"idle":id==1?"eat_1":"signature_idle"):WorkArt.Pose(id,state,state==JobState.Done?2:0);
            art.Draw(g,id,portrait,x+69,186,103);
            if(state==JobState.Failed)art.Prop(g,"prop_question",x+29,108,24);
            Label(g,Art.Names[id],21,Ink,x+133,91,134,33,true);
            Label(g,QuotaText.Services[service],14,accent,x+133,123,139,25,true);
            WorkArt.Chip(g,id,state,x+135,156,90,false,job==null);
            WorkArt.Detail(g,id,job,utc,x+15,197,252);
            Label(g,service==1?"账户用量":"剩余额度",13.5f,Muted,x+17,264,154,29,true);
            Badge(g,enabled?QuotaText.Status(s,view.Busy,utc):"已关闭",x+185,267,78);
            var frame=g.Save();g.TranslateTransform(0,96);
            Fill(g,Track,x+19,202,244,1,1);
            if(!enabled||s==null||!s.HasValues){
                art.Prop(g,id==0?"prop_cloud_spirit":id==1?"prop_bowl_rice":"prop_star_gold",x+141,292,68);
                Mid(g,!enabled?"额度联动已关闭":view.Busy?"正在读取…":"等待数据",17,Ink,x+9,346,264,31,true);
                string help=!enabled?"可在右上角开启":view.Busy?"其他室友照常活动":s!=null&&!String.IsNullOrEmpty(s.Error)?s.Error:"打开来源后再刷新";
                Mid(g,help,13,Muted,x+8,386,266,27);
            }else if(service==1){
                Wallet(g,s,x+19,utc,accent);
            }else{
                var list=s.Windows.Skip(page*4).Take(4).ToArray();
                if(list.Length==1)Ring(g,service,list[0],x,utc,accent);
                else for(int k=0;k<list.Length;k++){
                    var w=list[k];bool roomy=list.Length<=2;
                    int dy=roomy?122:list.Length==3?81:63;
                    float top=roomy?223+k*dy:211+k*dy;
                    Color tone=w.Group=="Claude"?Color.FromArgb(186,98,40):accent;
                    Label(g,QuotaText.Title(w,service),roomy?15:13,Ink,x+18,top,164,23,true);
                    Right(g,QuotaText.Percent(w,utc),roomy?19:15,w.Expired(utc)?Alert:tone,x+175,top,90,23,true);
                    Meter(g,w,utc,tone,x+20,top+(roomy?34:27),242,roomy?8:5);
                    Label(g,QuotaText.Left(w,utc),12,Muted,x+18,top+(roomy?47:33),248,21);
                    if(roomy&&w.ResetUtc.HasValue&&!w.Expired(utc))
                        Label(g,w.ResetUtc.Value.ToLocalTime().ToString("M 月 d 日  HH:mm"),12,Muted,x+18,top+70,248,20);
                }
            }
            Fill(g,Track,x+19,468,244,1,1);
            string source=s==null||String.IsNullOrWhiteSpace(s.Source)?QuotaText.Sources[service]:s.Source;
            Label(g,source,12.3f,Ink,x+17,478,147,25,true);
            Right(g,s==null||!enabled?"—":QuotaText.Stamp(s,utc),12.3f,Muted,x+155,478,110,25);
            string caption=s!=null&&s.HasValues&&enabled?Hint(service,s,utc):enabled?"仅在查看时读取":"未读取额度";
            Label(g,caption,12,Muted,x+17,503,s!=null&&s.Windows.Count>4?173:249,23);
            g.Restore(frame);
        }
        static void Ring(Graphics g,int id,QuotaWindow w,int x,DateTime utc,Color color){
            const int r=72;
            int cx=x+141,cy=304;
            using(var basePen=new Pen(Track,10))g.DrawEllipse(basePen,cx-r,cy-r,2*r,2*r);
            if(!w.Expired(utc)&&w.Remaining.HasValue&&w.Remaining>0&&w.Remaining<=100){
                using(var pen=new Pen(color,10){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    g.DrawArc(pen,cx-r,cy-r,2*r,2*r,-90,(float)(3.6*w.Remaining.Value));
                }
            }
            Mid(g,QuotaText.Percent(w,utc),27,w.Expired(utc)?Alert:color,x+73,270,136,46,true);
            Mid(g,QuotaText.Title(w,id)+"剩余",13,Muted,x+80,315,122,24);
            Mid(g,QuotaText.Left(w,utc),14,Ink,x+10,395,262,26,true);
            if(w.ResetUtc.HasValue&&!w.Expired(utc))Mid(g,w.ResetUtc.Value.ToLocalTime().ToString("M 月 d 日  HH:mm"),13,Muted,x+10,423,262,26);
        }
        static void Wallet(Graphics g,QuotaSnapshot s,int x,DateTime utc,Color accent){
            Label(g,"账户余额",13,Muted,x,216,126,23);
            Right(g,s.Currency,12,Muted,x+120,216,124,23,true);
            string value=QuotaText.Money(s.Balance,s.Currency);
            Label(g,value,value.Length>12?20:27,accent,x-2,239,250,45,true);
            Fill(g,Tint(accent,.065),x,291,244,39,17);
            Label(g,"今日消费",13,Ink,x+9,291,91,39);
            Right(g,QuotaText.Money(QuotaText.TodayValid(s,utc)?s.Today:null,s.Currency),15,accent,x+90,291,144,39,true);
            Label(g,"近七日消费",12.5f,Muted,x,339,135,24,true);
            Right(g,"空白日无记录",11.5f,Muted,x+111,339,134,24);
            var date=utc.ToLocalTime().Date;
            double max=s.Days.Count>0?Math.Max(.00000001,(double)s.Days.Values.Max()):1;
            for(int j=0;j<7;j++){
                var day=date.AddDays(j-6);float pos=x+35*j;
                decimal v;
                bool found=s.Days.TryGetValue(day,out v);
                float h=found?(float)(44*(double)v/max):0;
                if(found){
                    h=Math.Max(3,h);
                    Fill(g,j==6?accent:Tint(accent,.56),pos+9,429-h,16,h,7);
                    string shortText=v==0?"0":v<.01m?"<.01":v<10?v.ToString("0.##",CultureInfo.InvariantCulture):v<1000?v.ToString("0",CultureInfo.InvariantCulture):"1k+";
                    Mid(g,shortText,10,Ink,pos-3,410-h,40,18);
                }else Mid(g,"–",12,Muted,pos,408,34,20);
                Mid(g,j==6?"今天":day.ToString("MM/dd",CultureInfo.InvariantCulture),10.5f,j==6?accent:Muted,pos-2,434,38,22,j==6);
            }
        }
    }
}
