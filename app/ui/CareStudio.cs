using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Nest {
    // A local timeline with no reference to the active Room, actors, event readers or profile.
    internal sealed class CareStudio : PaperForm {
        static readonly string[] kinds={"delivery","peek","relay","after"};
        static readonly string[] names={"送饭","围观加班","交接班","收工后一起玩"};
        static readonly int[] first={1,2,0,2}, second={0,0,1,1};
        static readonly double[] lengths={8.8,7.8,7.2,9.6};
        static readonly Color[] sky={
            Color.FromArgb(255,233,203),Color.FromArgb(220,223,254),
            Color.FromArgb(255,222,225),Color.FromArgb(203,229,252)
        };
        static readonly Color[] gleam={
            Color.FromArgb(235,166,78),Color.FromArgb(137,126,213),
            Color.FromArgb(225,127,143),Color.FromArgb(92,154,215)
        };
        static readonly Color violet=Color.FromArgb(96,79,152);
        readonly Art art;
        readonly WorkButton[] tabs=new WorkButton[4];
        readonly WorkButton pause;
        readonly Timer timer=new Timer{Interval=33};
        readonly Stopwatch watch=new Stopwatch();
        int scene;
        double origin;
        bool playing=true,ready,swapped;
        double Position {get{return Math.Min(lengths[scene],origin+watch.Elapsed.TotalSeconds);}}

        internal CareStudio(Art art){
            this.art=art;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=ShowIcon=false;
            BackColor=LedgerPaint.Paper;Text="三小只同居屋    互动彩排";
            DoubleBuffered=true;Canvas(644,536);
            for(int i=0;i<4;i++){
                int index=i;
                tabs[i]=Key(names[i],21+i*152,62,146,38,delegate{Play(index);},i==0);
            }
            Key("换位",174,18,70,31,delegate{swapped=!swapped;Invalidate();},false);
            pause=Key("暂停",438,472,88,38,Toggle,true);
            Key("重播",535,472,88,38,delegate{Play(scene);},false);
            LayoutReady();
            timer.Tick+=delegate{
                if(Position>=lengths[scene])Seek(scene,lengths[scene]);
                else Invalidate();
            };
            ready=true;
        }
        WorkButton Key(string text,int x,int y,int width,int height,Action click,bool strong){
            var button=new WorkButton{Text=text,BackColor=BackColor,Cursor=Cursors.Hand,Strong=strong};
            PlaceControl(button,x,y,width,height);
            button.Click+=delegate{click();};
            Controls.Add(button);return button;
        }
        void SyncPlayback(){
            if(!ready)return;
            if(Visible&&playing){watch.Start();timer.Start();}
            else{timer.Stop();watch.Stop();}
            pause.Text=playing?"暂停":Position>=lengths[scene]?"播放":"继续";
            Invalidate();
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);SyncPlayback();
        }
        void SetTime(int index,double t,bool run){
            if(index<0||index>=kinds.Length)throw new ArgumentOutOfRangeException("index");
            watch.Reset();scene=index;
            origin=Math.Max(0,Math.Min(t,lengths[index]));
            playing=run&&origin<lengths[index];
            for(int i=0;i<tabs.Length;i++){
                tabs[i].Strong=scene==i;
                tabs[i].AccessibleName=names[i]+(scene==i?"，已选中":"");
                tabs[i].Invalidate();
            }
            SyncPlayback();
        }
        internal void Seek(int index,double seconds){SetTime(index,seconds,false);}
        void Play(int index){SetTime(index,0,true);}
        void Toggle(){
            if(!playing&&Position>=lengths[scene])Play(scene);
            else{playing=!playing;SyncPlayback();}
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){Close();return true;}
            if(key==Keys.Left||key==Keys.Right){
                Seek(scene,Position+(key==Keys.Left?-.5:.5));return true;
            }
            if(key==Keys.Space){Toggle();return true;}
            return base.ProcessCmdKey(ref m,key);
        }
        bool OverTrack(MouseEventArgs e){
            float x=e.X/zoom,y=e.Y/zoom;
            return x>=26&&x<=404&&y>=488&&y<=514;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);Cursor=OverTrack(e)?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left&&OverTrack(e))
                SetTime(scene,(e.X/zoom-26)/378*lengths[scene],playing);
        }
        protected override void Dispose(bool disposing){
            if(disposing&&ready){ready=false;timer.Dispose();watch.Stop();}
            base.Dispose(disposing);
        }
        static void Shadow(Graphics g,float x,float feet){
            using(var brush=new SolidBrush(Color.FromArgb(23,89,78,136)))
                g.FillEllipse(brush,x-64,feet-7,128,15);
        }
        void Backdrop(Graphics g){
            var box=new RectangleF(21,113,602,336);
            var tint=sky[scene];var spark=gleam[scene];
            LedgerPaint.Fill(g,Color.FromArgb(229,232,244),box.X,box.Y+3,box.Width,box.Height,36);
            using(var path=Art.Round(box,36))
            using(var skyBrush=new LinearGradientBrush(box,tint,Color.White,90f)){
                g.FillPath(skyBrush,path);
                var clip=g.Save();g.SetClip(path);
                using(var ground=new SolidBrush(Color.FromArgb(105,tint)))
                    g.FillEllipse(ground,-115,366,874,205);
                g.Restore(clip);
            }
            LedgerPaint.Star(g,spark,65,231,9);
            LedgerPaint.Star(g,Color.White,87,213,6);
            LedgerPaint.Star(g,Color.White,565,258,10);
            LedgerPaint.Star(g,spark,580,275,6);
            LedgerPaint.Star(g,Color.White,71,333,5);
            LedgerPaint.Star(g,Color.White,530,195,5);
        }
        static void ActorId(Graphics g,int id,float x){
            LedgerPaint.Mid(g,Art.Names[id],14,Art.Accent[id],x-60,410,120,29,true);
        }
        void Speech(Graphics g,int id,bool reply,float feetX){
            string line=Room.CareWords(kinds[scene],id,reply);
            Color ink=Art.Accent[id];
            float width=Math.Min(440,Math.Max(210,82+line.Length*15));
            float x=Math.Max(38,Math.Min(feetX-width*.5f,606-width));
            LedgerPaint.Fill(g,Color.FromArgb(20,ink),x,131,width,40,27);
            LedgerPaint.Fill(g,Color.White,x,129,width,40,27);
            g.FillPolygon(Brushes.White,new[]{new PointF(feetX-9,168),new PointF(feetX,177),new PointF(feetX+9,168)});
            LedgerPaint.Fill(g,LedgerPaint.Tint(ink,.095),x+9,136,45,26,18);
            LedgerPaint.Mid(g,Art.Names[id],12.5f,ink,x+9,136,45,26,true);
            LedgerPaint.Label(g,line,14.4f,LedgerPaint.Ink,x+60,129,width-69,40);
        }
        internal void Stage(Graphics g,double t){
            const float feet=399;
            float ax=swapped?449:195,bx=swapped?195:449;
            const int height=147;
            int a=first[scene],b=second[scene];
            // Retain the final pose while stopped at the end, before the desktop releases the actors.
            var frame=Room.WorkStage(art,kinds[scene],a,b,Math.Min(t,lengths[scene]-.001),ax,feet,bx,feet,height,175);
            Backdrop(g);Shadow(g,ax,feet);Shadow(g,bx,feet);
            art.Draw(g,a,frame.A,ax,feet,height);
            art.Draw(g,b,frame.B,bx,feet,height);
            art.PassCloud(g,a,frame.A,ax,feet,height);
            art.PassCloud(g,b,frame.B,bx,feet,height);
            if(frame.Prop!=null&&frame.Size>0){
                var state=g.Save();
                g.TranslateTransform(frame.X,frame.Y);
                g.RotateTransform((float)(frame.Spin*168));
                art.Prop(g,frame.Prop,0,0,frame.Size);
                g.Restore(state);
            }
            ActorId(g,a,ax);ActorId(g,b,bx);
            bool reply=t>=3.6;
            Speech(g,reply?b:a,reply,reply?bx:ax);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(!ready)return;
            var g=e.Graphics;LedgerPaint.Prepare(g,zoom);
            LedgerPaint.Fill(g,violet,24,18,30,30,10);
            g.FillPolygon(Brushes.White,new[]{new PointF(35,26),new PointF(46,33),new PointF(35,40)});
            LedgerPaint.Label(g,"互动彩排",21,LedgerPaint.Ink,60,12,140,42,true);
            LedgerPaint.Right(g,"仅供彩排，不影响生活和存档",13,LedgerPaint.Muted,250,15,371,38);
            double t=Position;
            Stage(g,t);
            LedgerPaint.Label(g,names[scene],13.8f,LedgerPaint.Ink,23,463,195,25,true);
            string stamp=String.Format(CultureInfo.InvariantCulture,"{0:0.0} / {1:0.0} 秒",t,lengths[scene]);
            LedgerPaint.Right(g,stamp,12.5f,LedgerPaint.Muted,218,463,190,25);
            float played=(float)(378*t/lengths[scene]);
            LedgerPaint.Fill(g,LedgerPaint.Track,26,498,378,6,6);
            LedgerPaint.Fill(g,violet,26,498,played,6,6);
            LedgerPaint.Fill(g,violet,19+played,494,14,14,14);
            LedgerPaint.Fill(g,Color.White,23+played,498,6,6,6);
        }
    }
}
