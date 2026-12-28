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
        int revision=-1;
        readonly WorkButton[] more=new WorkButton[3];
        readonly int[] page=new int[3];
        readonly QuotaHub.View[] current=new QuotaHub.View[3];
        long painted=-1;
        internal WorkBook(Art assets,QuotaHub feed,ActivityHub activityFeed,Action<bool> toggle,Action<bool> setActivity,Func<bool> showCare,Func<bool> canInteract,Action<bool> changeCare,Func<string> getCaption,Action openStudio,Action openJournal,bool sample){
            art=assets;hub=feed;demo=sample;jobs=activityFeed;
            careEnabled=showCare;canSocial=canInteract;sceneCaption=getCaption;
            Text="三小只同居屋    工作手账";BackColor=LedgerPaint.Paper;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=ShowIcon=false;
            DoubleBuffered=true;Canvas(918,690);
            Key("生活手账",168,19,105,34,openJournal,false);
            Key("互动彩排",282,19,105,34,openStudio,false);
            care=Key("室友关照 · 开",395,18,120,36,delegate{changeCare(!careEnabled());Pulse(true);},false);
            activity=Key("状态联动 · 开",523,18,123,36,delegate{setActivity(!jobs.Enabled);Pulse(true);},false);
            link=Key("额度联动 · 开",654,18,123,36,delegate{toggle(!hub.Enabled);Pulse(true);},false);
            refresh=Key("刷新全部",786,18,110,36,RefreshAll,true);
            for(int i=0;i<3;i++){
                int id=i;
                more[i]=Key("下一页",210+i*296,597,79,27,delegate{
                    var data=hub.Get(id).Data;
                    if(data!=null&&data.Windows.Count>4)page[id]=(page[id]+1)%((data.Windows.Count+3)/4);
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
        void RefreshAll(){
            hub.RequestAll(true);jobs.RequestAll(true);Pulse(true);
        }
        internal void Pulse(bool force){
            if(!Visible||IsDisposed)return;
            if(hub.Enabled)hub.RequestAll(false);
            if(jobs.Enabled)jobs.RequestAll(false);
            int latest=jobs.Revision;
            if(latest!=revision){revision=latest;force=true;}
            long tick=DateTime.UtcNow.Ticks/TimeSpan.TicksPerSecond;
            bool redraw=force||tick!=painted,loading=false;
            for(int i=0;i<3;i++){
                var view=hub.Get(i);
                if(view!=current[i]){redraw=true;current[i]=view;}
                loading|=view.Busy;
                int count=view.Data==null?0:view.Data.Windows.Count;
                if(4*page[i]>=count)page[i]=0;
                more[i].Visible=count>4;
                if(count>4){
                    more[i].Text=(page[i]+1)+" / "+((count+3)/4)+"  ›";
                    more[i].AccessibleName=QuotaText.Services[i]+" 下一页额度";
                }
            }
            refresh.Enabled=(hub.Enabled||jobs.Enabled)&&!loading;
            refresh.Text=loading?"读取中…":"刷新全部";
            link.Text=hub.Enabled?"额度联动 · 开":"额度联动 · 关";
            care.Enabled=jobs.Enabled&&canSocial();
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
            for(int i=0;i<3;i++)LedgerPaint.Card(g,art,i,22+296*i,hub.Get(i),hub.Enabled,page[i],utc,jobs.Enabled?jobs.Get(i):null);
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
