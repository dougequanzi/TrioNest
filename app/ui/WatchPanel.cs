using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Nest {
    // The panel can only read a value snapshot. Opening it never requests access
    // to a window, and closing it must not change the user's viewing session.
    internal sealed class WatchPanel : PaperForm {
        static readonly Color violet=Color.FromArgb(96,79,152);
        static readonly Color[] tones={
            Color.FromArgb(227,137,45), Color.FromArgb(80,133,205),
            Color.FromArgb(207,87,136), Color.FromArgb(214,94,76),
            Color.FromArgb(133,111,182), Color.FromArgb(44,155,137)
        };
        static readonly string[] axes={"愉悦","好奇","兴奋","紧张","低落","安心"};
        readonly Art art;
        readonly Func<WatchSnapshot> read;
        readonly Timer pulse=new Timer{Interval=400};
        readonly WorkButton main,finish;
        WatchSnapshot current;
        bool invoking;

        internal WatchPanel(Art art,Func<WatchSnapshot> read,Action primary,Action end){
            this.art=art;this.read=read;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=ShowIcon=false;
            BackColor=LedgerPaint.Paper;
            DoubleBuffered=true;
            Text="三小只同居屋    陪看观察";
            Canvas(510,590);
            main=Key("选择窗口…",367,127,primary,true);
            finish=Key("结束陪看",249,110,end,false);
            pulse.Tick+=delegate{Reload();};
            VisibleChanged+=delegate{SetPolling();};
            Resize+=delegate{SetPolling();};
            LayoutReady();
        }
        WorkButton Key(string label,int x,int width,Action run,bool primary){
            var button=new WorkButton{Text=label,BackColor=BackColor,Strong=primary,Cursor=Cursors.Hand};
            PlaceControl(button,x,536,width,38);
            button.Click+=delegate{
                // A user may have changed the session from the tray between ticks.
                if(current==null||invoking)return;
                var before=current.Phase;
                Reload();
                if(current==null||!button.Visible||!button.Enabled)return;
                if(primary&&before!=current.Phase&&!(CanPause(before)&&CanPause(current.Phase)))return;
                invoking=true;
                pulse.Stop();
                try{run();}
                finally{invoking=false;SetPolling();}
            };
            Controls.Add(button);
            return button;
        }
        static bool CanPause(WatchPhase phase){return phase==WatchPhase.Starting||phase==WatchPhase.Live;}
        bool ShouldPoll {get{return !IsDisposed&&!Disposing&&Visible&&WindowState!=FormWindowState.Minimized;}}
        void SetPolling(){
            if(IsDisposed||Disposing)return;
            if(!ShouldPoll){pulse.Stop();current=null;return;}
            if(!invoking){Reload();if(ShouldPoll)pulse.Start();}
        }
        internal void Reload(){
            if(!ShouldPoll||invoking)return;
            var previous=current;
            current=read();
            if(current==null){Hide();return;}
            bool off=current.Phase==WatchPhase.Off,paused=current.Phase==WatchPhase.Paused;
            main.Text=off?"选择窗口…":paused?"恢复陪看…":"暂停陪看";
            main.Enabled=!current.Blocked||CanPause(current.Phase);
            finish.Visible=!off;
            if(previous!=null&&previous.Phase==current.Phase&&(off||paused)&&
                previous.Blocked==current.Blocked&&previous.Status==current.Status)return;
            Invalidate();
        }
        protected override void Dispose(bool disposing){
            if(disposing){pulse.Dispose();current=null;}
            base.Dispose(disposing);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            if(keyData==Keys.Escape){Close();return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
        static string Clock(double seconds){
            var t=TimeSpan.FromSeconds(Math.Max(0,seconds));
            return (t.TotalHours>=1?((int)t.TotalHours).ToString("00")+":":"")+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");
        }
        static string Age(double seconds){
            if(seconds<3)return "刚刚";
            if(seconds<60)return (int)seconds+" 秒前";
            if(seconds<3600)return (int)(seconds/60)+" 分钟前";
            return (int)(seconds/3600)+" 小时前";
        }
        static void Card(Graphics g,int y,int h){
            LedgerPaint.Fill(g,Color.FromArgb(230,233,245),16,y+2,478,h,25);
            LedgerPaint.Fill(g,Color.White,16,y,478,h,25);
        }
        static void Header(Graphics g,WatchSnapshot data){
            LedgerPaint.Fill(g,violet,18,14,29,28,11);
            using(var pen=new Pen(Color.White,1.7f)){
                g.DrawBezier(pen,23,28,28,19,37,19,42,28);
                g.DrawBezier(pen,23,28,28,37,37,37,42,28);
            }
            LedgerPaint.Fill(g,Color.White,29,24.5f,7,7,7);
            LedgerPaint.Label(g,"陪看观察",21,LedgerPaint.Ink,55,7,137,40,true);
            bool live=data.Phase==WatchPhase.Live,paused=data.Phase==WatchPhase.Paused;
            var color=live?LedgerPaint.Good:paused?LedgerPaint.Alert:LedgerPaint.Muted;
            if(live||data.Phase==WatchPhase.Starting){
                int invited=0,watching=0;
                foreach(var a in data.Actors){if(a.Invited)invited++;if(a.Watching)watching++;}
                LedgerPaint.Right(g,Clock(data.Seconds),14,LedgerPaint.Muted,146,14,94,28,true);
                LedgerPaint.Fill(g,Color.FromArgb(210,215,233),252,20,1,16,1);
                string seats="已邀 "+invited+" 位"+(live?"  ·  "+watching+" 位在看":"");
                LedgerPaint.Mid(g,seats,13,LedgerPaint.Muted,258,14,135,28);
            }
            string status=data.Status??"等待更新";
            int w=Math.Min(183,Math.Max(94,38+14*status.Length)),x=493-w;
            LedgerPaint.Fill(g,LedgerPaint.Tint(color,.09),x,14,w,28,28);
            LedgerPaint.Fill(g,color,x+13,25,6,6,6);
            LedgerPaint.Mid(g,status,13,color,x+21,14,w-29,28,true);
        }
        static void Statistic(Graphics g,int x,string label,string value){
            LedgerPaint.Label(g,label,12.5f,LedgerPaint.Muted,x,99,33,25);
            LedgerPaint.Right(g,value,12.5f,LedgerPaint.Ink,x+30,99,47,25,true);
        }
        static string Percent(double x){
            return Math.Round(100*Math.Max(0,Math.Min(1,x)))+"%";
        }
        static void Signal(Graphics g,WatchSnapshot data){
            Card(g,55,78);
            bool live=data.Phase==WatchPhase.Live;
            if(live&&data.Hz>0&&data.Direction!=0){
                int sign=Math.Sign(data.Direction);
                using(var p=new Pen(violet,2.4f)){
                    p.StartCap=p.EndCap=LineCap.Round;
                    g.DrawLine(p,44-10*sign,79,44+10*sign,79);
                    g.DrawLines(p,new[]{new Point(44+3*sign,72),new Point(44+10*sign,79),new Point(44+3*sign,86)});
                }
            }else for(int i=0;i<5;i++){
                int height=i==2?19:i==1?11:i==3?14:6;
                LedgerPaint.Fill(g,violet,32+i*5,79-height*.5f,3,height,3);
            }
            if(!live){
                LedgerPaint.Label(g,data.HasSample?"正在适应画面":"等画面传过来",17,LedgerPaint.Ink,64,62,395,33,true);
                LedgerPaint.Label(g,data.HasSample?"先观察约两秒，熟悉亮度和色彩，再判断后续变化。":
                    "还没收到画面，请让所选窗口保持可见。",13.5f,LedgerPaint.Muted,31,97,448,28);
                return;
            }
            string label=data.Hz<=0?"暂无新帧":data.Signal??"观察中";
            if(label=="画面移动"&&data.Direction!=0)label=data.Direction>0?"画面向右移动":"画面向左移动";
            LedgerPaint.Label(g,label,17,LedgerPaint.Ink,64,62,207,33,true);
            LedgerPaint.Right(g,"采样  "+data.Hz.ToString("0.0",CultureInfo.InvariantCulture)+"  帧 / 秒",13.5f,violet,299,63,179,31,true);
            if(data.Hz<=0){
                LedgerPaint.Label(g,"画面静止时系统可能不发新帧。画面变化后，陪看会继续。",13.5f,LedgerPaint.Muted,31,97,448,28);
                return;
            }
            Statistic(g,31,"亮度",Percent(data.Brightness));
            Statistic(g,124,"运动",Percent(data.Motion));
            Statistic(g,217,"突变",Percent(data.Suddenness));
            Statistic(g,310,"饱和",Percent(data.Saturation));
            Statistic(g,403,"色调",data.Warmth>.14?"偏暖":data.Warmth<-.14?"偏冷":"中性");
        }
        static void Meters(Graphics g,WatchActor actor,int y){
            for(int i=0;i<6;i++){
                int x=122+61*i;
                int value=(int)Math.Round(Math.Max(0,Math.Min(100,actor.Levels[i])));
                LedgerPaint.Label(g,axes[i],12.5f,LedgerPaint.Muted,x-1,y,32,22);
                LedgerPaint.Right(g,value.ToString(),12.5f,LedgerPaint.Ink,x+24,y,30,22,true);
                LedgerPaint.Fill(g,LedgerPaint.Track,x,y+25,51,5,5);
                if(value>0)LedgerPaint.Fill(g,tones[i],x,y+25,Math.Max(2,.51f*value),5,5);
            }
        }
        static void Badge(Graphics g,int y,Color color,string text){
            LedgerPaint.Fill(g,LedgerPaint.Tint(color,.09),342,y+11,136,24,24);
            LedgerPaint.Mid(g,text,13,color,346,y+11,128,24,true);
        }
        void Roommate(Graphics g,int id,int y,WatchActor actor,bool live){
            Card(g,y,121);
            var color=Art.Accent[id];
            bool present=live&&actor.Watching;
            LedgerPaint.Fill(g,LedgerPaint.Tint(color,present?.09:.045),26,y+10,85,101,22);
            string pose=String.IsNullOrEmpty(actor.Pose)?"sit":actor.Pose;
            float h=80,top=art.Height(id,pose,h);
            if(top>89)h*=89/top;
            float feet=y+61+art.Height(id,pose,h)*.5f;
            art.Draw(g,id,pose,68.5f,feet,h);
            if(present&&!String.IsNullOrEmpty(actor.Cloud)&&art.CanShowCloud(id,pose))
                art.Prop(g,actor.Cloud,100,feet-.64f*h,19);
            LedgerPaint.Label(g,Art.Names[id],16.5f,color,121,y+8,76,28,true);
            if(!present){
                string caption=!actor.Invited?"未受邀":live?"已受邀  ·  暂离":"已受邀  ·  等待中";
                Badge(g,y,actor.Invited?LedgerPaint.Alert:LedgerPaint.Muted,caption);
                string reason=actor.Reason??"准备入座";
                if(!actor.Invited)reason="这次她在忙自己的事";
                else if(!live)reason="等画面准备好";
                LedgerPaint.Label(g,reason,15,LedgerPaint.Ink,121,y+45,357,28,true);
                LedgerPaint.Label(g,!actor.Invited?"想邀请她？先暂停陪看，再在恢复时勾选她。":"入座后，这里会显示她的视线和心情。",13,
                    LedgerPaint.Muted,121,y+78,357,26);
                return;
            }
            LedgerPaint.Label(g,actor.Action,14.5f,LedgerPaint.Ink,196,y+9,143,27,true);
            Badge(g,y,color,String.IsNullOrEmpty(actor.Focus)?"刚入座":"关注  ·  "+actor.Focus);
            Meters(g,actor,y+42);
            using(var p=new Pen(LedgerPaint.Muted,1.25f)){
                g.DrawEllipse(p,123,y+91,12,12);
                g.DrawLines(p,new[]{new PointF(129,y+93.5f),new PointF(129,y+97),new PointF(132,y+99)});
            }
            string last=actor.Ago<0||String.IsNullOrEmpty(actor.Last)?"还没有明显反应":Age(actor.Ago)+"  "+actor.Last;
            LedgerPaint.Label(g,last,13,LedgerPaint.Muted,142,y+84,212,26);
            LedgerPaint.Right(g,actor.Reason,13,color,354,y+84,125,26);
        }
        static void Tip(Graphics g,int y,string number,string title,string detail){
            LedgerPaint.Fill(g,LedgerPaint.Tint(violet,.10),35,y+5,30,30,30);
            LedgerPaint.Mid(g,number,13,violet,35,y+5,30,30,true);
            LedgerPaint.Label(g,title,15,LedgerPaint.Ink,77,y-4,397,25,true);
            LedgerPaint.Label(g,detail,13,LedgerPaint.Muted,77,y+20,397,24);
        }
        void Idle(Graphics g,bool paused){
            Card(g,55,231);
            var rect=new Rectangle(16,55,478,231);
            using(var path=Art.Round(rect,26))
            using(var sky=new LinearGradientBrush(rect,paused?Color.FromArgb(255,235,217):Color.FromArgb(224,231,255),
                                                  Color.FromArgb(249,240,251),76)){
                var state=g.Save();g.SetClip(path,CombineMode.Intersect);g.FillPath(sky,path);
                using(var mist=new SolidBrush(Color.FromArgb(147,Color.White)))g.FillEllipse(mist,-41,238,606,119);
                g.Restore(state);
            }
            LedgerPaint.Star(g,Color.White,54,110,10);
            LedgerPaint.Star(g,LedgerPaint.Tint(violet,.37),74,95,5);
            LedgerPaint.Star(g,Color.FromArgb(235,157,73),445,143,8);
            LedgerPaint.Star(g,Color.White,459,124,5);
            LedgerPaint.Mid(g,paused?"陪看已暂停":"今天想和谁一起看？",21,LedgerPaint.Ink,60,73,390,35,true);
            LedgerPaint.Mid(g,paused?"已停止采集，重新确认后才会继续。":"选择一个窗口，邀请同屏的室友坐下来。",13.5f,
                LedgerPaint.Muted,66,110,378,26);
            for(int i=0;i<3;i++){
                int x=117+i*138;
                using(var shadow=new SolidBrush(Color.FromArgb(19,50,53,107)))g.FillEllipse(shadow,x-55,254,110,14);
                string pose=paused?"relief":i==0?"look_right":i==1?"watch_up":"look_left";
                float h=116,rise=art.Height(i,pose,h);
                art.Draw(g,i,pose,x,262,rise>122?h*122/rise:h);
                if(art.CanShowCloud(i,pose))art.Prop(g,paused?"prop_cloud_sleepy":"prop_cloud_curious",x+48,188,27);
            }
            Card(g,298,225);
            if(paused){
                Tip(g,315,"1","让她们歇一歇","刚才的画面和短期情绪已清空，恢复后会重新观察。");
                Tip(g,385,"2","继续看原窗口","让原窗口恢复可见。点「恢复陪看」还能重新选室友。");
                Tip(g,455,"3","想换个窗口？","先结束这次陪看，再选择新的窗口和室友。");
            }else{
                Tip(g,315,"1","只看选中的窗口","整个窗口都在范围内，包括切换后的标签页。");
                Tip(g,385,"2","留意她们的反应","看看谁在看画面，谁在瞄室友，六种心情又怎么变。");
                Tip(g,455,"3","随时暂停或结束","暂停播放后仍会观察。点「暂停陪看」可停止采集。");
            }
            LedgerPaint.Fill(g,LedgerPaint.Track,78,373,394,1,1);
            LedgerPaint.Fill(g,LedgerPaint.Track,78,443,394,1,1);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(current==null)return;
            var g=e.Graphics;
            LedgerPaint.Prepare(g,zoom);
            Header(g,current);
            bool off=current.Phase==WatchPhase.Off,paused=current.Phase==WatchPhase.Paused;
            if(off||paused)Idle(g,paused);
            else{
                Signal(g,current);
                for(int i=0;i<3;i++)Roommate(g,i,143+129*i,current.Actors[i],current.Phase==WatchPhase.Live);
            }
            string foot=off?"仅本地处理，不保存或上传画面。":paused?"关闭面板后仍然暂停。":"关闭面板不会结束陪看。";
            if(current.Phase==WatchPhase.Live&&!Array.Exists(current.Actors,a=>a.Watching))
                foot="暂时没人陪看，窗口仍在采集。";
            LedgerPaint.Label(g,foot,12.5f,LedgerPaint.Muted,18,536,off?338:226,37);
        }
    }
}
