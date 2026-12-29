using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    // The playhead is the only clock. Every seek starts from the same plan, including
    // departures, without a reference to a real roommate, capture source or profile.
    internal sealed partial class EmotionStudio : PaperForm {
        readonly Art art;
        readonly EmotionPlan plan = new EmotionPlan();
        readonly Stopwatch watch = new Stopwatch();
        readonly Timer timer = new Timer { Interval=33 };
        readonly WorkButton[] tabs = new WorkButton[EmotionPlan.Scenes.Length],
            invited = new WorkButton[3], profiles = new WorkButton[3];
        readonly WorkButton lines, style, play, focus, busy, leave, near, pair;
        readonly Dial energy, fun, strength, interval;
        readonly ContextMenuStrip targets = new ContextMenuStrip();
        static readonly RectangleF screen = new RectangleF(20,110,600,270);
        const int trackStart=42, trackEnd=474, trackY=402;
        bool ready, playing=true, subtitles=true, classic, scrubbing, dragging;
        double origin;
        int selected, held=-1;
        PointF down, pointer;

        internal EmotionPlan Plan { get { return plan; } }
        internal double Position { get { return Math.Min(plan.Length,origin+watch.Elapsed.TotalSeconds); } }
        internal bool Playing { get { return playing; } }

        internal EmotionStudio(Art art){
            this.art=art;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=MinimizeBox=ShowIcon=false;
            BackColor=LedgerPaint.Paper;
            Text="三小只同居屋    情绪彩排";
            DoubleBuffered=true;
            Canvas(948,650);

            for(int i=0;i<tabs.Length;i++){
                int index=i;
                tabs[i]=Key(EmotionPlan.Scenes[i],20+i*114,60,110,36,delegate{ OpenScene(index,true); });
            }
            for(int i=0;i<3;i++){
                int id=i;
                invited[i]=Key(Art.Names[i],369+i*79,13,74,34,delegate{
                    plan.Invited[id]=!plan.Invited[id];
                    plan.LeaveAt[id]=double.PositiveInfinity;
                    SelectActor(id);
                });
                profiles[i]=Key(Art.Names[i],650+i*90,125,84,34,delegate{ SelectActor(id); },true);
            }
            lines=Key("",625,13,92,34,delegate{ subtitles=!subtitles; RefreshControls(); });
            style=Key("",723,13,98,34,delegate{ classic=!classic; RefreshControls(); });
            Key("重置本场",827,13,101,34,delegate{ OpenScene(plan.Scene,false); });

            play=Key("",39,428,86,36,Toggle,true);
            Key("前半秒",132,428,72,36,delegate{ Step(-.5); },true);
            Key("后半秒",211,428,72,36,delegate{ Step(.5); },true);
            Key("重播",290,428,75,36,delegate{ SetTime(0,true); },true);
            focus=Key("",151,510,139,34,PickTarget,true);
            busy=Key("",297,510,112,34,delegate{
                plan.Busy[selected]=!plan.Busy[selected]; RefreshControls();
            },true);
            leave=Key("",416,510,105,34,delegate{
                SetDeparture(selected,double.IsInfinity(plan.LeaveAt[selected])?Position:double.PositiveInfinity);
            },true);
            near=Key("",665,510,114,34,delegate{ plan.Near=!plan.Near; RefreshControls(); },true);
            pair=Key("",786,510,123,34,delegate{ plan.AllowPair=!plan.AllowPair; RefreshControls(); },true);
            energy=Slider("体力",38,554,231,0,100,delegate(int n){ plan.Energy[selected]=n; });
            fun=Slider("娱乐",289,554,231,0,100,delegate(int n){ plan.Fun[selected]=n; });
            strength=Slider("刺激强度",570,554,160,10,80,delegate(int n){ plan.Strength=n; });
            interval=Slider("重复间隔",749,554,160,1,8,delegate(int n){ plan.Interval=n; }," 秒");
            timer.Tick+=delegate{
                if(Position>=plan.Length) SetTime(plan.Length,false);
                else RedrawStage();
            };
            LayoutReady();
            ready=true;
            OpenScene(plan.Scene,true);
        }

        WorkButton Key(string caption,int x,int y,int w,int h,Action click,bool card=false){
            var b=new WorkButton{Text=caption,BackColor=card?Color.White:BackColor,Cursor=Cursors.Hand};
            PlaceControl(b,x,y,w,h);
            b.Click+=delegate{ click(); };
            Controls.Add(b);
            return b;
        }
        Dial Slider(string label,int x,int y,int w,int min,int max,Action<int> callback,string unit=""){
            var slider=new Dial(label,w,min,max,unit,delegate(int n){ callback(n); RedrawStage(); });
            PlaceControl(slider,x,y,w,56); Controls.Add(slider);
            return slider;
        }
        static void Mark(WorkButton b,string text,bool active){
            b.Text=text;
            b.AccessibleName=text+(active?"，已选中":"");
            b.Strong=active; b.Invalidate();
        }
        string TargetName(int index){
            if(index==0)return "看屏幕";
            if(index==4)return "做自己的事";
            if(index==5)return "休息";
            return "看"+Art.Names[index-1];
        }
        void PickTarget(){
            for(int i=targets.Items.Count-1;i>=0;i--)targets.Items[i].Dispose();
            targets.Items.Clear();
            for(int i=0;i<6;i++){
                if(i==selected+1)continue;
                int index=i;
                var item=new ToolStripMenuItem(TargetName(i)){Checked=plan.Focus[selected]==i};
                item.Click+=delegate{ plan.Focus[selected]=index; RefreshControls(); };
                targets.Items.Add(item);
            }
            targets.Show(focus,new Point(0,focus.Height));
        }
        void RefreshControls(){
            for(int i=0;i<tabs.Length;i++)Mark(tabs[i],EmotionPlan.Scenes[i],plan.Scene==i);
            for(int i=0;i<3;i++){
                Mark(invited[i],(plan.Invited[i]?"✓  ":"")+Art.Names[i],plan.Invited[i]);
                Mark(profiles[i],Art.Names[i],selected==i);
            }
            Mark(lines,subtitles?"对白 · 开":"对白 · 关",subtitles);
            Mark(style,classic?"旧版动作":"新版动作",false);
            style.AccessibleDescription="切换新旧动作，同一时刻对照";
            Mark(focus,TargetName(plan.Focus[selected])+"   ▾",false);
            Mark(busy,plan.Busy[selected]?"工作中":"工作 · 关",plan.Busy[selected]);
            bool away=!double.IsInfinity(plan.LeaveAt[selected]);
            Mark(leave,away?"撤销拎走":"模拟拎走",away);
            Mark(near,plan.Near?"距离 · 近":"距离 · 远",false);
            Mark(pair,plan.AllowPair?"允许合演":"禁止合演",plan.AllowPair);
            energy.Set(plan.Energy[selected]); fun.Set(plan.Fun[selected]);
            strength.Set(plan.Strength); interval.Set(plan.Interval);
            interval.Enabled=plan.Scene==3;
            energy.Enabled=fun.Enabled=focus.Enabled=busy.Enabled=leave.Enabled=plan.Invited[selected];
            Invalidate();
        }
        internal void SelectActor(int id){
            selected=id;
            RefreshControls();
        }
        internal void SetDeparture(int id,double at){
            plan.LeaveAt[id]=Math.Max(0,at);
            RefreshControls();
        }
        void RedrawStage(){
            Invalidate(new Rectangle(0,(int)(108*zoom),ClientSize.Width,(int)Math.Ceiling(380*zoom)));
        }
        void SyncPlayback(){
            if(!ready)return;
            if(Visible&&WindowState!=FormWindowState.Minimized&&playing&&!scrubbing&&held==-1){
                watch.Start(); timer.Start();
            }else{
                watch.Stop(); timer.Stop();
            }
            Mark(play,playing?"暂停":Position>=plan.Length?"播放":"继续",true);
            RedrawStage();
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e); SyncPlayback();
        }
        protected override void OnResize(EventArgs e){
            base.OnResize(e); SyncPlayback();
        }
        protected override void Dispose(bool disposing){
            if(disposing&&ready){
                ready=false;
                timer.Dispose(); targets.Dispose(); watch.Stop();
            }
            base.Dispose(disposing);
        }
        void SetTime(double time,bool run){
            watch.Reset();
            origin=Math.Max(0,Math.Min(time,plan.Length));
            playing=run&&origin<plan.Length;
            SyncPlayback();
        }
        void OpenScene(int index,bool run){
            plan.Reset(index); RefreshControls(); SetTime(0,run);
        }
        internal void Seek(int index,double seconds){
            if(plan.Scene!=index)plan.Reset(index);
            RefreshControls();
            SetTime(seconds,false);
        }
        void Step(double delta){ SetTime(Position+delta,false); }
        void Toggle(){ SetTime(Position>=plan.Length?0:Position,!playing); }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){
                if(scrubbing||held!=-1) EndGesture(); else Close();
                return true;
            }
            if(scrubbing||held!=-1)return base.ProcessCmdKey(ref m,key);
            if(key==Keys.Space){Toggle();return true;}
            if((key==Keys.Left||key==Keys.Right)&&!(ActiveControl is Dial)){
                Step(key==Keys.Left?-.5:.5);return true;
            }
            return base.ProcessCmdKey(ref m,key);
        }
        float ActorX(int slot){ return 320+(slot-1)*(plan.Near?163:216); }
        int ActorAt(PointF point){
            if(point.Y<168||point.Y>370)return -1;
            for(int slot=0;slot<3;slot++)
                if(Math.Abs(ActorX(slot)-point.X)<78)return plan.Order[slot];
            return -1;
        }
        static bool OnTrack(PointF point){
            return point.X>=trackStart-8&&point.X<=trackEnd+8&&Math.Abs(point.Y-trackY)<15;
        }
        void Scrub(float x){SetTime((x-trackStart)/(trackEnd-trackStart)*plan.Length,false);}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            pointer=down=new PointF(e.X/zoom,e.Y/zoom);
            if(OnTrack(pointer)){
                scrubbing=true; Capture=true; Scrub(pointer.X);
                return;
            }
            int id=ActorAt(pointer);
            if(id<0)return;
            SelectActor(id);
            if(!plan.Present(id,Position))return;
            held=id; Capture=true; SyncPlayback();
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            pointer=new PointF(e.X/zoom,e.Y/zoom);
            if(scrubbing){Scrub(pointer.X);return;}
            if(held!=-1){
                dragging|=Math.Abs(pointer.X-down.X)>5||Math.Abs(pointer.Y-down.Y)>5;
                if(dragging){Cursor=Cursors.SizeAll; RedrawStage();}
                return;
            }
            Cursor=OnTrack(pointer)||ActorAt(pointer)>=0?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            if(e.Button!=MouseButtons.Left)return;
            if(scrubbing)Scrub(e.X/zoom);
            if(held!=-1&&dragging&&!screen.Contains(e.X/zoom,e.Y/zoom))SetDeparture(held,Position);
            EndGesture();
        }
        void EndGesture(){
            if(!scrubbing&&held==-1)return;
            held=-1; scrubbing=dragging=false;
            Capture=false; Cursor=Cursors.Default; SyncPlayback();
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            base.OnMouseCaptureChanged(e);
            if(ready&&!Capture)EndGesture();
        }
    }
}
