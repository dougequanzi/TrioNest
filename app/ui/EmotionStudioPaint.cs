using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class EmotionStudio {
        static readonly Color purple=Color.FromArgb(96,79,152);
        static readonly string[] axes={"愉悦","好奇","兴奋","紧张","低落","安心"};
        static readonly Color[] colors={
            Color.FromArgb(227,137,45),Color.FromArgb(80,133,205),Color.FromArgb(207,87,136),
            Color.FromArgb(214,94,76),Color.FromArgb(133,111,182),Color.FromArgb(44,155,137)
        };
        static readonly Color[] tints={
            Color.FromArgb(211,236,247), Color.FromArgb(202,234,255),
            Color.FromArgb(252,223,195), Color.FromArgb(233,215,249),
            Color.FromArgb(217,226,255), Color.FromArgb(255,223,234),
            Color.FromArgb(201,239,234), Color.FromArgb(255,225,192)
        };

        static void Card(Graphics g,int x,int y,int width,int height){
            LedgerPaint.Fill(g,Color.FromArgb(229,232,245),x,y+3,width,height,32);
            LedgerPaint.Fill(g,Color.White,x,y,width,height,32);
        }
        void Header(Graphics g){
            LedgerPaint.Fill(g,purple,22,16,29,28,11);
            LedgerPaint.Star(g,Color.White,36,30,9);
            LedgerPaint.Label(g,"情绪彩排",22,LedgerPaint.Ink,57,8,118,42,true);
            LedgerPaint.Fill(g,LedgerPaint.Tint(LedgerPaint.Good,.09),167,16,140,28,26);
            LedgerPaint.Fill(g,LedgerPaint.Good,180,27,6,6,6);
            LedgerPaint.Mid(g,"本地模拟 · 不读屏",12.4f,LedgerPaint.Good,185,16,118,28,true);
            LedgerPaint.Label(g,"邀请",13.5f,LedgerPaint.Muted,328,12,39,35,true);
        }
        void Settings(Graphics g){
            Card(g,20,495,520,136); Card(g,551,495,377,136);
            LedgerPaint.Label(g,Art.Names[selected],16,Art.Accent[selected],38,508,62,36,true);
            LedgerPaint.Label(g,"初始关注",12.5f,LedgerPaint.Muted,90,508,61,36);
            LedgerPaint.Label(g,"场景条件",15.5f,LedgerPaint.Ink,569,508,93,36,true);
            LedgerPaint.Label(g,"仅影响这场彩排，拖动进度条可回看。",12.2f,LedgerPaint.Muted,39,603,482,23);
            string note=plan.Scene==3?"连续四次突变，观察她们的适应过程。":"选「持续紧张」可以调整重复间隔。";
            LedgerPaint.Label(g,note,12.2f,LedgerPaint.Muted,571,603,340,23);
        }
        void Backdrop(Graphics g){
            var tint=tints[plan.Scene];
            using(var gradient=new LinearGradientBrush(screen,tint,Color.FromArgb(255,248,249),66))
                g.FillRectangle(gradient,screen);
            using(var b=new SolidBrush(Color.FromArgb(117,Color.White)))
                g.FillEllipse(b,-78,301,799,169);
            LedgerPaint.Star(g,Color.White,73,161,10);
            LedgerPaint.Star(g,LedgerPaint.Tint(purple,.43),93,146,5);
            LedgerPaint.Star(g,Color.White,45,246,5);
            LedgerPaint.Star(g,Color.FromArgb(237,175,80),562,168,8);
            LedgerPaint.Star(g,Color.White,579,153,6);
            LedgerPaint.Star(g,Color.White,598,239,6);
        }
        void Bubble(Graphics g,EmotionView[] views){
            if(!subtitles)return;
            for(int i=0;i<3;i++){
                string line=views[i].Line;
                if(string.IsNullOrEmpty(line))continue;
                Color ink=Art.Accent[i];
                float w=Math.Min(555,94+line.Length*15.5f), x=320-w*.5f;
                LedgerPaint.Fill(g,Color.FromArgb(17,ink),x,123,w,39,26);
                LedgerPaint.Fill(g,Color.White,x,120,w,39,26);
                LedgerPaint.Fill(g,LedgerPaint.Tint(ink,.1),x+7,126,56,27,17);
                LedgerPaint.Mid(g,Art.Names[i],13,ink,x+7,126,56,27,true);
                LedgerPaint.Label(g,line,14.5f,LedgerPaint.Ink,x+70,120,w-74,39);
                break;
            }
        }
        void Actor(Graphics g,int id,float x,EmotionView v,double time){
            const int feet=323,height=144;
            bool lifted=dragging&&held==id;
            Color color=Art.Accent[id];
            if(v.Present&&!lifted){
                // A visible reaction changes the pose, not the skeleton. Only strong
                // expressions leap. The cloud can tremble even when the dragon is still.
                double pulse=Math.Sin(v.Pulse*Math.PI);
                string pose=classic?v.Classic:v.Pose;
                // Reserve the top 60 pixels even when the caption is off. A taller
                // custom skin must not move or clip as dialogue comes and goes.
                float rise=art.Height(id,pose,height);
                float gap=feet-screen.Top-60;
                float drawHeight=rise>gap?height*gap/rise:height;
                float dy=Math.Min(Math.Max(0,gap-rise),(float)(pulse*(v.Expression>=70?12:v.Expression>=30?4:0)));
                float closer=v.Partner<0?0:Math.Sign(Array.IndexOf(plan.Order,v.Partner)-Array.IndexOf(plan.Order,id))*
                    (float)Math.Min(14,Math.Min(time-1.6,5-time)*34);
                x+=closer;
                using(var outer=new SolidBrush(Color.FromArgb(14,67,62,115)))
                using(var inner=new SolidBrush(Color.FromArgb(19,67,62,115))){
                    g.FillEllipse(outer,x-60,feet-7,120,15);
                    g.FillEllipse(inner,x-45,feet-5,90,11);
                }
                art.Draw(g,id,pose,x,feet-dy,drawHeight);
                if(!classic&&!string.IsNullOrEmpty(v.Cloud)&&art.CanShowCloud(id,v.Pose)){
                    float shake=(float)(4*v.Pulse*Math.Sin(43*time));
                    art.Prop(g,v.Cloud,x+56+shake,186-(float)(2*Math.Sin(3*time)),37);
                }
            }else{
                LedgerPaint.Fill(g,Color.FromArgb(133,Color.White),x-46,220,92,35,35);
                LedgerPaint.Mid(g,lifted?"拎起中":plan.Invited[id]?"已离场":"未邀请",
                    13.5f,LedgerPaint.Muted,x-46,220,92,35);
            }
            bool chosen=selected==id;
            LedgerPaint.Fill(g,chosen?color:Color.FromArgb(210,Color.White),x-64,338,128,29,26);
            LedgerPaint.Mid(g,Art.Names[id]+"  ›  "+v.Gaze,13.5f,chosen?Color.White:color,x-63,338,126,29,true);
        }
        void Stage(Graphics g,EmotionView[] views,double t){
            var clip=g.Save();
            using(var path=Art.Round(screen,32))g.SetClip(path,CombineMode.Intersect);
            Backdrop(g);
            if(!dragging)Bubble(g,views);
            for(int slot=0;slot<3;slot++){
                int id=plan.Order[slot];
                Actor(g,id,ActorX(slot),views[id],t);
            }
            if(dragging&&held>=0){
                float x=Math.Max(screen.Left+68,Math.Min(screen.Right-68,pointer.X));
                float y=Math.Max(270,Math.Min(365,pointer.Y+59));
                art.Draw(g,held,"drag",x,y,132);
                string text=screen.Contains(pointer)?"拖出舞台后松手，模拟拎走":"松手离场，按 Esc 取消";
                LedgerPaint.Fill(g,purple,200,124,240,35,30);
                LedgerPaint.Mid(g,text,14,Color.White,200,124,240,35,true);
            }
            g.Restore(clip);
        }
        void Timeline(Graphics g,double t){
            float bar=trackEnd-trackStart;
            float elapsed=(float)(bar*t/plan.Length);
            LedgerPaint.Fill(g,LedgerPaint.Track,trackStart,trackY-3,bar,6,6);
            LedgerPaint.Fill(g,purple,trackStart,trackY-3,elapsed,6,6);
            if(plan.Scene==3){
                for(int i=1;i<=3;i++){
                    float x=(float)(trackStart+bar*i*plan.Interval/plan.Length);
                    LedgerPaint.Fill(g,LedgerPaint.Tint(purple,.68),x-1,trackY-6,2,12,2);
                }
            }
            LedgerPaint.Fill(g,purple,trackStart+elapsed-8,trackY-8,16,16,16);
            LedgerPaint.Fill(g,Color.White,trackStart+elapsed-4,trackY-4,8,8,8);
            string stamp=string.Format(CultureInfo.InvariantCulture,"{0:0.0} / {1:0} 秒",t,plan.Length);
            LedgerPaint.Right(g,stamp,14,LedgerPaint.Ink,485,387,116,30,true);
            LedgerPaint.Right(g,"点选室友，拖出舞台即离场",13.3f,LedgerPaint.Muted,372,426,227,39);
        }
        static void Description(Graphics g,string label,string text,int y){
            LedgerPaint.Label(g,label,12.5f,LedgerPaint.Muted,652,y,258,23,true);
            using(var f=new Font("Microsoft YaHei UI",13.5f,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(LedgerPaint.Ink))
                g.DrawString(text??"",f,b,new RectangleF(652,y+22,260,44));
        }
        void Details(Graphics g,EmotionView v){
            Color ink=Art.Accent[selected];
            LedgerPaint.Label(g,v.Action+"  ·  "+v.Gaze,14.5f,ink,652,165,182,29,true);
            LedgerPaint.Fill(g,LedgerPaint.Tint(ink,.09),832,167,77,25,24);
            LedgerPaint.Mid(g,"外显 "+v.Expression,12.8f,ink,832,167,77,25,true);
            for(int i=0;i<axes.Length;i++){
                int y=196+i*23;
                float length=(float)(v.Values[i]*1.74);
                LedgerPaint.Label(g,axes[i],13,LedgerPaint.Muted,652,y,39,23);
                LedgerPaint.Fill(g,LedgerPaint.Track,695,y+8,174,7,7);
                LedgerPaint.Fill(g,colors[i],695,y+8,length,7,7);
                string value=Math.Round(v.Values[i],MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
                LedgerPaint.Right(g,value,13.5f,LedgerPaint.Ink,870,y,39,23,true);
            }
            LedgerPaint.Fill(g,LedgerPaint.Track,653,340,256,1,1);
            Description(g,"刚刚的刺激",v.Stimulus,347);
            if(v.Present&&v.Hops>=0){
                string path=v.Hops==0?"直接看到":"转递 "+v.Hops+" 次 · "+v.Received.ToString("0.##",CultureInfo.InvariantCulture)+" 点";
                LedgerPaint.Right(g,path,12.2f,ink,747,347,162,23,true);
            }
            Description(g,"为什么这样做",v.Reason,408);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(!ready)return;
            var g=e.Graphics;
            LedgerPaint.Prepare(g,zoom);
            if(e.ClipRectangle.Top<102*zoom)Header(g);
            if(e.ClipRectangle.Bottom>492*zoom)Settings(g);
            double t=Position;
            var views=EmotionEngine.At(plan,t);
            Card(g,20,110,600,371);
            Card(g,634,110,294,371);
            Stage(g,views,t);
            Timeline(g,t);
            Details(g,views[selected]);
        }
    }
}
