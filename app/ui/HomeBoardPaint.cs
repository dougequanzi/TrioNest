using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Nest {
    internal sealed partial class HomeBoard {
        static readonly Color Paper=Color.FromArgb(250,247,242),Ink=Color.FromArgb(59,64,96),
            Secondary=Color.FromArgb(95,100,128),Divider=Color.FromArgb(229,218,204),
            Violet=Color.FromArgb(90,66,183),Pale=Color.FromArgb(237,231,251),
            Amber=Color.FromArgb(161,95,42);
        static readonly string[] Chapters={"客厅","生活手账","工作手账","陪看观察","动作图鉴","偏好设置"};
        static readonly string[] Destinations={"living","journal","work","watch","gallery","settings"};
        static readonly string[] NeedNames={"体力","饱腹","娱乐","社交"};
        static readonly Color[] NeedColors={Color.FromArgb(76,158,138),Color.FromArgb(232,154,68),
            Color.FromArgb(146,117,205),Color.FromArgb(209,104,151)};

        bool Register(string action,int id,float x,float y,float w,float h){
            string key=action+"-"+id.ToString(CultureInfo.InvariantCulture)+"-"+hits.Count.ToString(CultureInfo.InvariantCulture);
            hits.Add(new Hit{Action=action,Id=id,Key=key,Box=new RectangleF(x,y,w,h)});
            return key==hover;
        }
        static void Rule(Graphics g,float x,float y,float w){
            using(var pen=new Pen(Divider,1))g.DrawLine(pen,x,y,x+w,y);
        }
        void Pill(Graphics g,string label,string action,int id,float x,float y,float w,float h,bool solid,bool enabled=true){
            bool over=enabled&&Register(action,id,x,y,w,h);
            Color ink=enabled?(solid?Color.White:Violet):Secondary;
            Color paper=!enabled?Color.FromArgb(235,231,226):solid?(over?Ink:Violet):(over?Color.FromArgb(222,212,251):Pale);
            LedgerPaint.Fill(g,paper,x,y,w,h,h);
            LedgerPaint.Mid(g,label,15,ink,x+4,y,w-8,h,true);
        }
        void PaintHouse(Graphics g,BoardLayout l){
            var b=l.Room;
            using(var background=new LinearGradientBrush(new Rectangle(Point.Empty,page.Size),Color.FromArgb(252,249,245),Paper,90))
                g.FillRectangle(background,0,0,page.Width,page.Height);
            var area=RectangleF.Inflate(b,b.Width*.26f,b.Height*.24f);
            using(var path=new GraphicsPath()){
                path.AddEllipse(area);
                using(var light=new PathGradientBrush(path)){
                    light.CenterPoint=new PointF(b.Left+b.Width*.41f,b.Top+b.Height*.49f);
                    light.CenterColor=Color.FromArgb(205,255,226,180);
                    light.SurroundColors=new[]{Color.FromArgb(0,255,229,191)};
                    g.FillPath(light,path);
                }
            }
            if(scene==null)return;
            using(var ellipse=new GraphicsPath()){
                ellipse.AddEllipse(b.Left+b.Width*.04f,b.Bottom-b.Height*.06f,b.Width*.92f,b.Height*.082f);
                using(var shadow=new PathGradientBrush(ellipse)){
                    shadow.CenterColor=Color.FromArgb(62,74,50,90);
                    shadow.SurroundColors=new[]{Color.FromArgb(0,74,50,90)};
                    g.FillPath(shadow,ellipse);
                }
            }
            g.DrawImage(scene,b);
        }
        void Header(Graphics g,BoardLayout l){
            using(var b=new SolidBrush(Color.FromArgb(255,252,248)))g.FillRectangle(b,0,0,l.W,l.Bar);
            Rule(g,0,l.Bar-1,l.W);
            float x=l.Left,c=l.Bar*.5f;
            float h=l.Narrow?37:45;
            g.DrawImage(badge,new RectangleF(x,c-h/2,h,h));
            LedgerPaint.Label(g,"三小只同居屋",l.Narrow?19:22,Ink,x+h+10,c-20,l.Narrow?126:159,40,true);
            float closeWidth=l.Narrow?112:141;
            float closeX=l.Right-closeWidth;
            LedgerPaint.Fill(g,Register("close",selected,closeX,c-20,closeWidth,40)?Color.FromArgb(222,212,251):Pale,
                closeX,c-20,closeWidth,40,40);
            using(var p=new Pen(Violet,1.55f)){
                float a=closeX+(l.Narrow?15:24);
                g.DrawLine(p,a,c+4,a+9,c-5);
                g.DrawLines(p,new[]{new PointF(a,c-2),new PointF(a,c+4),new PointF(a+6,c+4)});
            }
            LedgerPaint.Mid(g,"回到桌面",15,Violet,closeX+18,c-19,closeWidth-18,38,true);
            float trayX=closeX-(l.Narrow?101:120);
            bool fold=Register("sidebar",selected,trayX,c-20,96,40);
            if(fold)LedgerPaint.Fill(g,Pale,trayX,c-20,96,40,40);
            using(var p=new Pen(fold?Violet:Secondary,1.4f)){
                g.DrawRectangle(p,trayX+6,c-6,16,12);
                g.DrawLine(p,trayX+16,c-6,trayX+16,c+6);
            }
            LedgerPaint.Mid(g,sidebar?"收起侧栏":"展开侧栏",14,fold?Violet:Secondary,trayX+24,c-20,70,40);
            float start=l.Left+(l.Narrow?182:228);
            float navWidth=Math.Min(l.Narrow?91:98,(trayX-start-6)/5.63f);
            for(int i=0;i<Chapters.Length;i++){
                float w=navWidth*(i==0?.63f:1);
                bool hot=Register(Destinations[i],selected,start,c-23,w-2,46);
                if(hot)LedgerPaint.Fill(g,Pale,start,c-19,w-2,38,38);
                LedgerPaint.Mid(g,Chapters[i],l.Narrow?15:17,i==0||hot?Violet:Secondary,start,c-22,w-2,44,i==0);
                if(i==0)LedgerPaint.Fill(g,Color.FromArgb(141,115,229),start+w/2-13,l.Bar-5,26,4,4);
                start+=w;
            }
        }
        static void Arrow(Graphics g,float x,float y,bool left,Color c){
            using(var p=new Pen(c,1.55f)){
                float dx=left?-4:4;
                g.DrawLines(p,new[]{new PointF(x-dx*.5f,y-5),new PointF(x+dx*.5f,y),new PointF(x-dx*.5f,y+5)});
            }
        }
        void Avatar(Graphics g,int id,float x,float y,float side){
            var accent=hidden[id]?Secondary:Art.Accent[id];
            LedgerPaint.Fill(g,LedgerPaint.Tint(accent,.14),x,y,side,side,side);
            var save=g.Save();
            using(var ellipse=new GraphicsPath()){
                ellipse.AddEllipse(x,y,side,side);
                g.SetClip(ellipse,CombineMode.Intersect);
                art.Draw(g,id,hidden[id]?"idle":pose[id]??"idle",x+side*.5f,y+side*.98f,side*.93f);
            }
            g.Restore(save);
        }
        string Place(int id){
            if(hidden[id])return "已隐藏";
            return inside[id]?"在家":"桌面";
        }
        string Current(int id){
            if(hidden[id])return inside[id]?"留在屋里":"留在桌面";
            string s=mood[id]??"";
            if(s.StartsWith("在家 · ",StringComparison.Ordinal))s=s.Substring("在家 · ".Length);
            return s.Length==0?"休息中":s;
        }
        void Residents(Graphics g,BoardLayout l){
            float x=l.Panel,w=l.PanelW,y=l.BodyY,h=l.BodyH;
            bool shortView=h<492;
            int n=0,available=0,shown=0;
            for(int i=0;i<3;i++){
                if(inside[i])n++;
                if(!hidden[i]){available++;if(inside[i])shown++;}
            }
            string title=n==3?"都到家啦":n==2?"两位室友在家":n==1?"一位室友在家":"客厅空着呢";
            string description=available<3?"在家 "+n+" 位，暂时隐藏 "+(3-available)+" 位":
                n==3?"屋里亮着灯，三个位置都坐满了。":
                n==0?"把室友拖到蓝门前，接她回家。":
                "还有"+(3-shown)+"位在桌面。点头像看看她吧。";
            LedgerPaint.Label(g,title,shortView?26:30,Ink,x,y,w,40,true);
            LedgerPaint.Label(g,description,15,Secondary,x,y+39,w,27);
            float first=y+72,section=y+h*.71f;
            float row=(section-first-13)/3;
            float size=Math.Min(68,row-12);
            for(int i=0;i<3;i++){
                float top=first+row*i,cy=top+row/2;
                bool hot=Register("select",i,x-8,top,w+12,row);
                if(hot)LedgerPaint.Fill(g,LedgerPaint.Tint(Art.Accent[i],.08),x-8,top+3,w+12,row-6,27);
                Avatar(g,i,x,cy-size/2,size);
                float text=x+size+16,space=w-size-16;
                LedgerPaint.Label(g,Art.Names[i],18,Ink,text,cy-29,space-84,29,true);
                var c=hidden[i]?Secondary:inside[i]?Art.Accent[i]:Secondary;
                float tab=hidden[i]?63:51;
                LedgerPaint.Fill(g,LedgerPaint.Tint(c,.10),x+w-tab-21,cy-26,tab,24,24);
                LedgerPaint.Mid(g,Place(i),13,c,x+w-tab-21,cy-26,tab,24,true);
                LedgerPaint.Label(g,Current(i),15,Secondary,text,cy+1,space-19,27);
                Arrow(g,x+w-6,cy,false,hot?Violet:Secondary);
                if(i!=2)Rule(g,x,top+row,w);
            }
            Rule(g,x,section,w);
            LedgerPaint.Label(g,"最近的小事",19,Ink,x,section+10,w-98,36,true);
            bool over=Register("journal",selected,x+w-88,section+9,88,38);
            if(over)LedgerPaint.Fill(g,Pale,x+w-88,section+12,88,32,32);
            LedgerPaint.Mid(g,"翻手账",14,Violet,x+w-85,section+10,68,36);
            Arrow(g,x+w-10,section+28,false,Violet);
            float line=(h*.29f-47)/3;
            if(notes.Count==0){
                LedgerPaint.Label(g,"还没有记录",16,Secondary,x,section+48,w,29,true);
                LedgerPaint.Label(g,"一起玩过的小事会留在这里。",14,Secondary,x,section+76,w,26);
            }
            for(int j=0;j<Math.Min(notes.Count,3);j++){
                var note=notes[j];
                float top=section+47+j*line;
                string stamp=note.Time==DateTime.MinValue?"·":note.Time.ToString(note.Time.Date==minute.Date?"HH:mm":"MM/dd",CultureInfo.InvariantCulture);
                bool hot=Register("note",note.Id,x,top,w,line);
                if(hot)LedgerPaint.Fill(g,Pale,x-4,top,w+6,line,line);
                LedgerPaint.Label(g,stamp,13,Amber,x,top,48,line);
                LedgerPaint.Label(g,(note.Text.Contains(Art.Names[note.Id])?note.Text:Art.Names[note.Id]+note.Text),14,Ink,x+51,top,w-51,line);
            }
        }
        void Details(Graphics g,BoardLayout l){
            int id=selected;
            float x=l.Panel,w=l.PanelW,y=l.BodyY,h=l.BodyH;
            bool back=Register("living",id,x,y,112,36);
            if(back)LedgerPaint.Fill(g,Pale,x,y,112,36,36);
            Arrow(g,x+10,y+18,true,Violet);
            LedgerPaint.Label(g,"所有室友",16,Violet,x+23,y,88,36,true);
            for(int i=0;i<3;i++){
                float ax=x+w-124+43*i;
                bool hot=Register("switch",i,ax-1,y-1,40,40);
                if(hot||i==id)LedgerPaint.Fill(g,Art.Accent[i],ax-1,y-1,40,40,40);
                Avatar(g,i,ax+1,y+1,36);
            }
            float av=Math.Min(94,h*.166f),top=y+53;
            Avatar(g,id,x,top,av);
            float text=x+av+15;
            LedgerPaint.Label(g,Art.Names[id],24,Ink,text,top+av*.5f-34,w-av-15,36,true);
            LedgerPaint.Label(g,Place(id)+"  ·  "+Current(id),15,Secondary,text,top+av*.5f+4,w-av-15,28);
            float metrics=top+av+18;
            Rule(g,x,metrics,w);
            float buttonY=y+h-139,line=(buttonY-metrics-42)/4;
            for(int i=0;i<4;i++){
                float cy=metrics+21+line*(i+.5f);
                int n=levels[id,i];
                LedgerPaint.Label(g,NeedNames[i],15,Secondary,x,cy-15,47,30);
                LedgerPaint.Fill(g,Color.FromArgb(233,227,225),x+49,cy-4,w-100,8,8);
                LedgerPaint.Fill(g,NeedColors[i],x+49,cy-4,(w-100)*n/100f,8,8);
                LedgerPaint.Right(g,n.ToString(CultureInfo.InvariantCulture),15,Ink,x+w-47,cy-16,46,32,true);
            }
            Pill(g,hidden[id]?"显示"+Art.Names[id]:inside[id]?"叫她出来":"送她回家",hidden[id]?"show":"home",id,x,buttonY,w,41,true);
            float half=(w-10)*.5f;
            Pill(g,"打招呼","greet",id,x,buttonY+52,half,38,false,!hidden[id]);
            Pill(g,"请吃饭","eat",id,x+half+10,buttonY+52,half,38,false,!hidden[id]);
            Pill(g,"生活手账","journal",id,x,buttonY+100,half,38,false);
            Pill(g,"室友互动","visit",id,x+half+10,buttonY+100,half,38,false,!hidden[id]);
        }
        void Footer(Graphics g,BoardLayout l){
            float y=l.H-39,x=l.Left+14;
            bool night=minute.Hour>=18||minute.Hour<6;
            if(night){
                using(var b=new SolidBrush(Color.FromArgb(230,152,59)))g.FillEllipse(b,x,y-8,16,16);
                using(var b=new SolidBrush(Paper))g.FillEllipse(b,x+6,y-10,16,17);
            }else{
                using(var b=new SolidBrush(Color.FromArgb(235,165,61)))g.FillEllipse(b,x+1,y-7,14,14);
                using(var p=new Pen(Color.FromArgb(220,152,59),1.6f))for(int i=0;i<8;i++){
                    float a=(float)Math.Cos(i*Math.PI/4),b=(float)Math.Sin(i*Math.PI/4);
                    g.DrawLine(p,x+8+a*9,y+b*9,x+8+a*12,y+b*12);
                }
            }
            LedgerPaint.Label(g,minute.ToString("HH:mm",CultureInfo.InvariantCulture),16,Ink,x+29,y-18,62,36,true);
            int count=0,home=0,first=-1;
            for(int i=0;i<3;i++)if(!hidden[i]){count++;if(inside[i]){if(first<0)first=i;home++;}}
            string hint=count==0?"从室友名单里恢复显示。":home==0?"把桌上的室友拖到蓝门前就能回家。":"轻点摸头，拖出客厅就能回到桌面。";
            LedgerPaint.Label(g,hint,15,Secondary,x+98,y-18,l.W-490,36);
            int who=inside[selected]&&!hidden[selected]?selected:first<0?selected:first;
            if(!details||!sidebar)Pill(g,"室友互动","visit",who,l.Right-250,y-20,119,40,false,home>0);
            Pill(g,home>0?"全部出来":"全部回家","all",selected,l.Right-119,y-20,119,40,true,count>0);
        }
    }
}
