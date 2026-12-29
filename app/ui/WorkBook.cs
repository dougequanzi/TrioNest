using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed class WorkBook:PaperForm {
        readonly Art art;
        readonly QuotaHub hub;
        readonly bool demo;
        readonly WorkButton refresh,link,activity,care;
        readonly Func<bool> careEnabled,canSocial;
        readonly Func<string> sceneCaption;
        readonly ActivityHub jobs;
        readonly int[] sources;
        int BoundCount {
            get{int n=0;foreach(int source in sources)if(source>=0)n++;return n;}
        }
        static int Column(int count,int pos){return 22+(3-count)*148+pos*296;}
        int revision=-1;
        readonly WorkButton[] more=new WorkButton[3];
        readonly int[] page=new int[3];
        readonly QuotaHub.View[] current=new QuotaHub.View[3];
        long painted=-1;
        internal WorkBook(Art assets,QuotaHub feed,ActivityHub activityFeed,int[] bindings,Action<bool> toggle,Action<bool> setActivity,Func<bool> showCare,Func<bool> canInteract,Action<bool> changeCare,Func<string> getCaption,Action openStudio,Action openEmotions,Action openJournal,bool sample){
            art=assets;hub=feed;demo=sample;jobs=activityFeed;sources=bindings;
            careEnabled=showCare;canSocial=canInteract;sceneCaption=getCaption;
            Text="三小只同居屋    工作手账";BackColor=LedgerPaint.Paper;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=ShowIcon=false;
            DoubleBuffered=true;Canvas(918,690);
            Key("生活手账",161,19,91,34,openJournal,false);
            Key("互动彩排",258,19,91,34,openStudio,false);
            Key("情绪彩排",355,19,91,34,openEmotions,false);
            care=Key("室友关照 · 开",453,19,115,34,delegate{changeCare(!careEnabled());Pulse(true);},false);
            activity=Key("状态联动 · 开",574,19,115,34,delegate{setActivity(!jobs.Enabled);Pulse(true);},false);
            link=Key("额度联动 · 开",695,19,115,34,delegate{toggle(!hub.Enabled);Pulse(true);},false);
            refresh=Key("刷新全部",816,19,84,34,RefreshAll,true);
            for(int i=0;i<3;i++){
                int id=i;
                more[i]=Key("下一页",210+i*296,597,79,27,delegate{
                    int source=sources[id];
                    if(source<0)return;
                    var data=hub.Get(source).Data;
                    if(data!=null&&data.Windows.Count>4)page[source]=(page[source]+1)%((data.Windows.Count+3)/4);
                    Pulse(true);
                },false);
                more[i].Visible=false;
            }
            LayoutReady();
            Shown+=delegate{Pulse(true);};
        }
        WorkButton Key(string text,int x,int y,int width,int height,Action click,bool strong){
            var button=new WorkButton{Text=text,BackColor=BackColor,Cursor=Cursors.Hand,Strong=strong};
            PlaceControl(button,x,y,width,height);
            button.Click+=delegate{click();};
            Controls.Add(button);return button;
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);
            if(!Visible&&current!=null)Array.Clear(current,0,current.Length);
        }
        void RefreshAll(){Pulse(true,true);}
        internal void Pulse(bool force,bool refreshData=false){
            if(!Visible||IsDisposed)return;
            int latest=jobs.Revision;
            if(latest!=revision){revision=latest;force=true;}
            long tick=DateTime.UtcNow.Ticks/TimeSpan.TicksPerSecond;
            bool redraw=force||tick!=painted,loading=false;
            int bound=BoundCount,pos=0;
            for(int i=0;i<3;i++){
                int source=sources[i];
                if(source<0){more[i].Visible=false;current[i]=null;continue;}
                hub.Request(source,refreshData);jobs.Request(source,refreshData);
                int x=Column(bound,pos++);
                var view=hub.Get(source);
                if(view!=current[i]){redraw=true;current[i]=view;}
                loading|=view.Busy;
                int count=view.Data==null?0:view.Data.Windows.Count;
                if(4*page[source]>=count)page[source]=0;
                more[i].Visible=count>4;
                if(count>4){
                    PlaceControl(more[i],x+188,597,79,27);
                    more[i].Text=(page[source]+1)+" / "+((count+3)/4)+"  ›";
                    more[i].AccessibleName=QuotaText.Services[source]+" 下一页额度";
                }
            }
            refresh.Enabled=bound>0&&(hub.Enabled||jobs.Enabled)&&!loading;
            refresh.Text=loading?"读取中…":"刷新全部";
            link.Text=hub.Enabled?"额度联动 · 开":"额度联动 · 关";
            care.Enabled=bound>0&&jobs.Enabled&&canSocial();
            care.Text=care.Enabled?(careEnabled()?"室友关照 · 开":"室友关照 · 关"):"关照已暂停";
            care.AccessibleDescription="需同时启用室友主动互动与工作状态联动";
            activity.Text=jobs.Enabled?"状态联动 · 开":"状态联动 · 关";
            if(redraw){painted=tick;Invalidate();}
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;
            LedgerPaint.Prepare(g,zoom);
            var purple=Color.FromArgb(98,80,155);
            LedgerPaint.Fill(g,purple,24,20,25,29,9);
            using(var pen=new Pen(Color.FromArgb(198,Color.White),1.4f))g.DrawLine(pen,30,21,30,48);
            LedgerPaint.Star(g,Color.White,39,33,6);
            LedgerPaint.Label(g,"工作手账",21,LedgerPaint.Ink,57,14,110,40,true);
            var utc=DateTime.UtcNow;
            int bound=BoundCount,pos=0;
            if(bound==0){
                LedgerPaint.Fill(g,Color.White,72,127,774,433,36);
                for(int i=0;i<3;i++)art.Draw(g,i,"signature_idle",297+162*i,359,167);
                LedgerPaint.Mid(g,"今天，三小只都在过自己的小日子",21,LedgerPaint.Ink,72,391,774,44,true);
                LedgerPaint.Mid(g,"右键桌宠或托盘图标，打开「偏好设置 → 数据源绑定」即可重新分工。",15,LedgerPaint.Muted,72,445,774,32);
                return;
            }
            for(int i=0;i<3;i++){
                int source=sources[i];
                if(source>=0)LedgerPaint.Card(g,art,i,source,Column(bound,pos++),hub.Get(source),hub.Enabled,
                    page[source],utc,jobs.Enabled?jobs.Get(source):null);
            }
            string note=jobs.Enabled?"工作状态来自本机任务记录，待确认时请回到原软件。":"工作状态联动已关闭。";
            note+=hub.Enabled?"百分比为剩余额度。":"额度联动已关闭。";
            if(!care.Enabled&&jobs.Enabled)note="请开启室友主动互动，退出专注或鼠标穿透后再试。";
            string currentScene=sceneCaption();
            if(!String.IsNullOrEmpty(currentScene))note=currentScene+"    ·    演完后记入生活手账";
            LedgerPaint.Mid(g,(demo?"示例数据   ·   ":"")+note,12.8f,LedgerPaint.Muted,15,649,888,31);
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){Close();return true;}
            if(key==Keys.F5){if(refresh.Enabled)RefreshAll();return true;}
            return base.ProcessCmdKey(ref m,key);
        }
    }

    internal sealed class WorkButton:Button {
        internal bool Strong;
        bool hot;
        internal WorkButton(){
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            DoubleBuffered=true;UseVisualStyleBackColor=false;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);LedgerPaint.Prepare(g,1);
            var accent=Color.FromArgb(96,79,152);
            Color bg=Strong&&Enabled?LedgerPaint.Tint(accent,hot?.91:1):LedgerPaint.Tint(accent,hot&&Enabled?.15:.08);
            LedgerPaint.Fill(g,bg,1,1,Width-2,Height-2,Height*.68f);
            LedgerPaint.Mid(g,Text,Height*.38f,Enabled?(Strong?Color.White:accent):LedgerPaint.Muted,0,0,Width,Height,true);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(5,4,Width-10,Height-8));
        }
    }
}
