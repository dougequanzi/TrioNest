using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    // The room owns residence and actions. Keep a copy of the last painted
    // values so callers may reuse their arrays between refreshes.
    internal sealed class DoorCard : Layer {
        internal Action<int> Chosen;
        internal const int All=-1;
        const int CloseCard=-2,None=-3;
        internal bool SendsHome {get;private set;}
        internal static string GroupLabel(bool inside){return inside?"全部回家":"全部出来";}
        const int W=292,H=278;
        static readonly Color Violet=Color.FromArgb(94,80,166);
        static readonly RectangleF CloseBox=new RectangleF(246,10,28,28);
        static readonly RectangleF AllBox=new RectangleF(170,235,98,30);
        static RectangleF RowBox(int id){return new RectangleF(206,61+59*id,62,30);}
        readonly string[] mood=new string[3],names=new string[3];
        readonly bool[] home=new bool[3],allowed=new bool[3];
        Art source;
        Bitmap image;
        float zoom;
        Point previous;
        int hover=None,down=None,atHome;
        bool canCall,dirty;

        internal DoorCard(){Text="三小只同居屋　室友名单";}
        internal Bitmap Snapshot(){return image==null?null:(Bitmap)image.Clone();}

        // Prefer the side facing the middle of the monitor. On a narrow
        // display, open above or below before reducing the requested DPI.
        static Rectangle Position(Rectangle door,Rectangle area,ref float scale){
            int left=door.Left-area.Left,right=area.Right-door.Right;
            int top=door.Top-area.Top,bottom=area.Bottom-door.Bottom;
            float beside=Math.Min(Math.Max(left,right)/(float)W,area.Height/(float)H);
            float stacked=Math.Min(Math.Max(top,bottom)/(float)H,area.Width/(float)W);
            bool side=beside>=scale||beside>=stacked;
            scale=Math.Min(scale,side?beside:stacked);
            if(scale<=0)return Rectangle.Empty;
            int w=(int)Math.Round(W*scale),h=(int)Math.Round(H*scale);
            int x=side?(right>=left?door.Right:door.Left-w):door.Left+(door.Width-w)/2;
            int y=side?door.Top+(door.Height-h)/2:(bottom>=top?door.Bottom:door.Top-h);
            return new Rectangle(Math.Max(area.Left,Math.Min(x,area.Right-w)),
                                 Math.Max(area.Top,Math.Min(y,area.Bottom-h)),w,h);
        }

        internal void RefreshAt(Art art,Rectangle door,Rectangle area,float scale,string[] moods,bool[] inside,bool[] enabled,bool sendHome){
            Rectangle spot=Position(door,area,ref scale);
            if(spot.Width<1||spot.Height<1){Hide();return;}
            bool moved=spot.Location!=previous;
            if(image==null||image.Size!=spot.Size){
                if(image!=null)image.Dispose();
                image=Art.New(spot.Width,spot.Height);
                dirty=true;
            }
            dirty|=source!=art||zoom!=scale;
            source=art;zoom=scale;
            if(SendsHome!=sendHome){down=None;dirty=true;SendsHome=sendHome;}
            atHome=0;canCall=false;
            for(int i=0;i<3;i++){
                if(home[i]!=inside[i]||allowed[i]!=enabled[i]){
                    // Never apply a press to an action which changed under the pointer.
                    down=None;dirty=true;
                }
                dirty|=mood[i]!=moods[i]||names[i]!=Art.Names[i];
                mood[i]=moods[i];names[i]=Art.Names[i];
                home[i]=inside[i];allowed[i]=enabled[i];
                if(home[i])atHome++;
                canCall|=allowed[i]&&home[i]!=SendsHome;
            }
            if(!dirty&&!moved&&Visible)return;
            previous=spot.Location;
            if(moved)down=None;
            if(hover!=None&&(moved||!Usable(hover))){
                hover=None;Cursor=Cursors.Default;dirty=true;
            }
            if(dirty)Render();
            Present(image,spot.X,spot.Y);
            if(!Visible)Show();
        }
        bool Usable(int key){
            return key==CloseCard||key==All&&canCall||key>=0&&key<3&&allowed[key];
        }
        int ButtonAt(Point location){
            if(image==null||Ghost)return None;
            float x=location.X/zoom,y=location.Y/zoom;
            if(CloseBox.Contains(x,y))return CloseCard;
            if(canCall&&AllBox.Contains(x,y))return All;
            for(int i=0;i<3;i++)if(allowed[i]&&RowBox(i).Contains(x,y))return i;
            return None;
        }
        void Hover(int key){
            if(hover==key||!Visible||image==null)return;
            hover=key;
            Cursor=key==None?Cursors.Default:Cursors.Hand;
            Render();Present(image,previous.X,previous.Y);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);Hover(ButtonAt(e.Location));
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hover(None);}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            down=e.Button==MouseButtons.Left?ButtonAt(e.Location):None;
        }
        protected override void OnMouseUp(MouseEventArgs e){
            int key=down;down=None;
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left&&Visible&&Usable(key)&&ButtonAt(e.Location)==key&&Chosen!=null)
                Chosen(key);
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            if(!Capture)down=None;
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnVisibleChanged(EventArgs e){
            if(!Visible){down=None;dirty|=hover!=None;hover=None;Cursor=Cursors.Default;}
            base.OnVisibleChanged(e);
        }
        protected override void WndProc(ref Message msg){
            if(msg.Msg==0x84&&!Capture&&image!=null){
                long pos=msg.LParam.ToInt64();
                var p=PointToClient(new Point((short)pos,(short)(pos>>16)));
                if(Ghost||p.X<0||p.Y<0||p.X>=image.Width||p.Y>=image.Height||image.GetPixel(p.X,p.Y).A<128){
                    msg.Result=new IntPtr(-1);return;
                }
            }
            base.WndProc(ref msg);
        }

        void Button(Graphics g,int key,RectangleF box,string text,Color accent,bool solid){
            bool on=Usable(key);
            Color fill=!on?LedgerPaint.Track:solid?(hover==key?LedgerPaint.Ink:accent):
                LedgerPaint.Tint(accent,hover==key?.23:.11);
            Color ink=!on?Color.FromArgb(125,130,153):solid?Color.White:accent;
            LedgerPaint.Fill(g,fill,box.X,box.Y,box.Width,box.Height,box.Height);
            LedgerPaint.Mid(g,text,13,ink,box.X,box.Y,box.Width,box.Height,true);
        }
        void Render(){
            using(var g=Art.PenBoard(image)){
                g.Clear(Color.Transparent);LedgerPaint.Prepare(g,zoom);
                LedgerPaint.Fill(g,Color.FromArgb(32,46,40,97),2,4,W-4,H-5,31);
                LedgerPaint.Fill(g,Color.FromArgb(210,210,237),2,1,W-4,H-6,31);
                LedgerPaint.Fill(g,LedgerPaint.Paper,3,2,W-6,H-8,30);
                source.Prop(g,"prop_star_gold",28,25,21);
                LedgerPaint.Label(g,"三小只同居屋",16,LedgerPaint.Ink,44,9,190,31,true);
                if(hover==CloseCard)LedgerPaint.Fill(g,LedgerPaint.Track,246,10,28,28,28);
                using(var pen=new Pen(hover==CloseCard?Violet:LedgerPaint.Muted,1.7f)){
                    g.DrawLine(pen,255,19,265,29);g.DrawLine(pen,265,19,255,29);
                }
                for(int i=0;i<3;i++){
                    int y=49+i*59;
                    Color accent=allowed[i]?Art.Accent[i]:LedgerPaint.Muted;
                    LedgerPaint.Fill(g,Color.White,12,y,268,54,21);
                    LedgerPaint.Fill(g,LedgerPaint.Tint(accent,.108),21,y+5,44,44,44);
                    string pose=mood[i]=="工作中"||mood[i]=="陪你工作"?"work_1":mood[i]=="吃饭"?"eat_1":
                        mood[i]=="打招呼"?"wave_greet":mood[i]=="睡觉"?"sleep":
                        mood[i]==Gallery.Signature[i]?"signature_idle":home[i]?"sit":"idle";
                    source.Draw(g,i,pose,43,y+50,46);
                    LedgerPaint.Label(g,names[i],15,accent,74,y+4,126,24,true);
                    string status=home[i]?"在家":"桌面";
                    if(!string.IsNullOrWhiteSpace(mood[i]))status+="　"+mood[i];
                    LedgerPaint.Label(g,status,12,LedgerPaint.Muted,74,y+26,126,23);
                    Button(g,i,RowBox(i),home[i]?"出来":"回家",accent,home[i]);
                }
                LedgerPaint.Label(g,"在家 "+atHome+" / 3",13,LedgerPaint.Muted,22,235,135,30,true);
                Button(g,All,AllBox,GroupLabel(SendsHome),Violet,true);
            }
            dirty=false;
        }
        protected override void Dispose(bool disposing){
            if(disposing&&image!=null){image.Dispose();image=null;}
            base.Dispose(disposing);
        }
    }
}
