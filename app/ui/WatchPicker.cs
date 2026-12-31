using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed class WatchPicker : PaperForm {
        static readonly Color Violet=Color.FromArgb(96,79,152);
        readonly Art art;
        readonly WatchWindow resume;
        readonly List<WatchChoice> examples;
        readonly ChoiceButton[] rows=new ChoiceButton[3], people=new ChoiceButton[3];
        readonly WorkButton previous,next,confirm;
        readonly ToolTip descriptions=new ToolTip();
        readonly FullscreenChoice fullscreen=new FullscreenChoice();
        internal bool AllowFullscreen {get;private set;}
        readonly bool[] checkedPeople=new bool[3];
        Func<int,Rectangle,string> availability;
        internal void SetAvailability(Func<int,Rectangle,string> check){availability=check;RefreshSelection();}
        List<WatchChoice> choices;
        int first,selected=-1;
        string notice;
        internal WatchWindow Target {get;private set;}
        internal bool[] Invited {get;private set;}

        internal WatchPicker(Art art,WatchWindow resumeTarget,bool[] invited)
            :this(art,resumeTarget,invited,null){}

        // Test rows have no HWND, cannot authorize a watch, and never enumerate
        // windows, even if a test presses Refresh.
        internal WatchPicker(Art art,WatchWindow resumeTarget,bool[] invited,List<WatchChoice> samples){
            this.art=art;resume=resumeTarget;examples=samples;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=ShowIcon=false;
            StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;
            BackColor=LedgerPaint.Paper;Text="三小只同居屋    陪我一起看";
            DoubleBuffered=true;Canvas(656,638);
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            Location=new Point(area.Left+Math.Max(0,(area.Width-Width)/2),area.Top+Math.Max(0,(area.Height-Height)/2));
            previous=Key("上一页",404,76,72,31,delegate{ Page(first-rows.Length); });
            next=Key("下一页",481,76,72,31,delegate{ Page(first+rows.Length); });
            Key("刷新",558,76,60,31,Reload);
            for(int i=0;i<rows.Length;i++){
                int index=i;
                rows[i]=Option(-1,38,116+54*i,580,50,delegate{ SelectWindow(index); });
            }
            for(int i=0;i<3;i++){
                int id=i;
                checkedPeople[i]=invited==null||(i<invited.Length&&invited[i]);
                var b=people[i]=Option(i,38+i*196,350,188,83,delegate{
                    checkedPeople[id]=!checkedPeople[id];notice=null;RefreshSelection();
                });
                b.Text=Art.Names[i];
            }
            CancelButton=Key("取消",370,581,89,39,delegate{DialogResult=DialogResult.Cancel;});
            confirm=Key(resume==null?"授权并开始陪看":"确认恢复陪看",467,581,168,39,Confirm);
            confirm.Strong=true;
            Controls.Add(fullscreen);PlaceControl(fullscreen,386,466,235,30);
            try{LayoutReady();Reload();}
            catch{Dispose();throw;}
        }

        WorkButton Key(string text,int x,int y,int w,int h,Action action){
            var b=new WorkButton{Text=text,Cursor=Cursors.Hand,BackColor=y<500?Color.White:BackColor};
            PlaceControl(b,x,y,w,h);b.Click+=delegate{action();};Controls.Add(b);return b;
        }
        ChoiceButton Option(int actor,int x,int y,int w,int h,Action action){
            var b=new ChoiceButton(this,actor);
            PlaceControl(b,x,y,w,h);b.Click+=delegate{action();};Controls.Add(b);return b;
        }
        void ClearChoices(){
            descriptions.RemoveAll();
            if(choices!=null){
                foreach(var c in choices)
                    if(c.Window!=null&&c.Window!=resume&&c.Window!=Target)c.Window.Dispose();
                choices=null;
            }
            foreach(var b in rows)if(b!=null){
                b.Text=b.AccessibleName=b.Detail=String.Empty;
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                try{if(choices!=null)ClearChoices();}
                finally{descriptions.Dispose();}
            }
            base.Dispose(disposing);
        }
        void Reload(){
            ClearChoices();
            choices=examples??WatchWindow.Choices(resume);
            notice=null;
            Page(0);
            if(resume!=null&&choices.Count==1)SelectWindow(0);
        }
        void Page(int start){
            first=Math.Max(0,start);selected=-1;fullscreen.Checked=false;
            previous.Enabled=first>0;next.Enabled=first+rows.Length<choices.Count;
            for(int i=0;i<rows.Length;i++){
                int index=first+i;
                var b=rows[i];b.Visible=index<choices.Count;
                if(index>=choices.Count){b.Text=b.Detail="";descriptions.SetToolTip(b,null);continue;}
                var item=choices[index];
                b.Text=item.Caption;
                Rectangle r=item.Bounds;
                b.Detail=String.Format("{0} × {1} 像素     ·     左上角  ({2}, {3})",r.Width,r.Height,r.Left,r.Top);
                descriptions.SetToolTip(b,item.Caption);
            }
            RefreshSelection();
        }
        bool Ambiguous(WatchChoice row){
            foreach(var other in choices)
                if(other!=row&&other.Caption==row.Caption&&other.Bounds==row.Bounds)return true;
            return false;
        }
        void SelectWindow(int index){
            int offset=first+index;
            if(offset<0||offset>=choices.Count)return;
            var row=choices[offset];
            if(Ambiguous(row)){
                selected=-1;notice="同名窗口完全重叠，请移开其中一个后刷新。";RefreshSelection();return;
            }
            if(examples==null&& !row.Window.Bind()){
                Unavailable();return;
            }
            if(selected!=offset)fullscreen.Checked=false;
            selected=offset;notice=null;RefreshSelection();
        }
        void Unavailable(){
            selected=-1;notice="窗口已变化或暂不可用，请刷新后重新确认。";RefreshSelection();
        }
        void RefreshSelection(){
            for(int i=0;i<rows.Length;i++)rows[i].Mark(first+i==selected);
            bool any=false;
            for(int i=0;i<3;i++){
                var who=people[i];
                who.Detail=availability!=null&&selected>=0?availability(i,choices[selected].Bounds):null;
                who.Enabled=who.Detail==null;
                who.Mark(checkedPeople[i]&&who.Enabled);
                any|=checkedPeople[i]&&who.Enabled;
            }
            fullscreen.Enabled=selected>=0;
            if(selected<0)fullscreen.Checked=false;
            confirm.Enabled=selected>=0&&any;
            Invalidate();
        }
        void Confirm(){
            if(!confirm.Enabled||selected<0||examples!=null)return;
            var choice=choices[selected];
            var current=choice.Window.Describe();
            // Dynamic app titles can change while the picker is open. Require a
            // fresh choice if the consent text no longer matches the window.
            if(current==null||current.Caption!=choice.Caption||current.Bounds!=choice.Bounds||
               (resume!=null&&resume!=choice.Window)){Unavailable();return;}
            Target=choice.Window;AllowFullscreen=fullscreen.Checked;
            Invited=(bool[])checkedPeople.Clone();
            for(int i=0;i<3;i++)Invited[i]&=people[i].Enabled;
            DialogResult=DialogResult.OK;
        }
        void Section(Graphics g,int y,int h,string number,string caption){
            LedgerPaint.Fill(g,LedgerPaint.Track,20,y+2,616,h,30);
            LedgerPaint.Fill(g,Color.White,20,y,616,h,30);
            LedgerPaint.Fill(g,LedgerPaint.Tint(Violet,.105),38,y+13,24,24,18);
            LedgerPaint.Mid(g,number,13,Violet,38,y+13,24,24,true);
            LedgerPaint.Label(g,caption,16,LedgerPaint.Ink,70,y+10,232,30,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(choices==null)return;
            var g=e.Graphics;LedgerPaint.Prepare(g,zoom);
            LedgerPaint.Fill(g,Violet,22,19,30,28,10);
            g.FillPolygon(Brushes.White,new[]{new PointF(33,25),new PointF(44,33),new PointF(33,41)});
            LedgerPaint.Label(g,resume==null?"陪我一起看":"恢复陪看",22,LedgerPaint.Ink,61,12,198,41,true);
            LedgerPaint.Fill(g,LedgerPaint.Tint(LedgerPaint.Good,.09),485,19,150,28,26);
            LedgerPaint.Fill(g,LedgerPaint.Good,497,30,6,6,6);
            LedgerPaint.Mid(g,"本地处理  ·  仅本次",12.8f,LedgerPaint.Good,504,19,127,28,true);
            Section(g,66,224,"1",resume==null?"选择一个窗口":"核对原窗口");
            if(choices.Count==0){
                LedgerPaint.Mid(g,resume==null?"没有可选的应用窗口":"原窗口暂不可用",16,LedgerPaint.Ink,38,157,580,31,true);
                LedgerPaint.Mid(g,"请让目标窗口保持可见并退出全屏，然后点「刷新」。",13.5f,LedgerPaint.Muted,38,192,580,29);
            }else{
                LedgerPaint.Right(g,(first/3+1)+" / "+((choices.Count+2)/3)+" 页",13,LedgerPaint.Muted,278,76,115,31);
                if(resume!=null)LedgerPaint.Label(g,"继续前请核对上方窗口和下方室友。要换窗口，请结束本次陪看。",13,LedgerPaint.Muted,44,184,560,56);
            }
            Section(g,302,147,"2","邀请室友");
            LedgerPaint.Right(g,"同屏换座继续看，跨屏放下或进屋退出",13,LedgerPaint.Muted,276,312,340,30);
            LedgerPaint.Fill(g,LedgerPaint.Tint(Violet,.07),20,462,616,104,25);
            LedgerPaint.Label(g,"授权范围",14,Violet,38,469,565,24,true);
            LedgerPaint.Label(g,"只看所选窗口的画面，包括窗口内切换的标签页和可能出现的私人信息。",13,LedgerPaint.Ink,38,493,585,21);
            LedgerPaint.Label(g,"不取声音、不读剪贴板、不识别文字。画面仅在内存中处理，不保存、不上传。",13,LedgerPaint.Ink,38,514,585,21);
            LedgerPaint.Label(g,"未勾选时全屏暂停。最小化、锁屏或其他应用全屏仍暂停，恢复需重新确认。",13,LedgerPaint.Ink,38,535,585,21);
            string hint=notice??(selected<0?"请选择一个窗口。":!confirm.Enabled?"请至少邀请一位同屏且已显示的室友。":"确认后开始，仅本次有效。");
            LedgerPaint.Label(g,hint,13,notice==null?LedgerPaint.Muted:LedgerPaint.Alert,23,581,343,39);
        }

        sealed class FullscreenChoice:CheckBox {
            internal FullscreenChoice(){
                Text="本窗口全屏也陪看";AccessibleName=Text+"，仅这次授权";
                Cursor=Cursors.Hand;DoubleBuffered=true;
            }
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;g.Clear(LedgerPaint.Tint(Violet,.07));
                LedgerPaint.Prepare(g,Height/30f);
                var ink=Enabled?Violet:LedgerPaint.Muted;
                LedgerPaint.Fill(g,Checked?ink:LedgerPaint.Tint(ink,.4),49,7,16,16,6);
                if(!Checked)LedgerPaint.Fill(g,Color.White,50.5f,8.5f,13,13,4);
                else using(var pen=new Pen(Color.White,2))g.DrawLines(pen,new[]{new Point(52,15),new Point(56,19),new Point(62,11)});
                LedgerPaint.Label(g,Text,14,ink,71,0,164,30,true);
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(44,2,184,26));
            }
        }

        sealed class ChoiceButton : Button {
            readonly WatchPicker parent;
            readonly int actor;
            bool over,chosen;
            internal string Detail;
            internal ChoiceButton(WatchPicker owner,int actor){
                parent=owner;this.actor=actor;
                FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
                DoubleBuffered=true;Cursor=Cursors.Hand;BackColor=Color.White;UseMnemonic=false;
            }
            internal void Mark(bool selected){
                chosen=selected;
                AccessibleName=Text+" "+Detail+(chosen?"，已选中":"");
                Invalidate();
            }
            protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
            protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;g.Clear(BackColor);LedgerPaint.Prepare(g,parent.zoom);
                float w=Width/parent.zoom,h=Height/parent.zoom;
                Color c=actor<0?Violet:Art.Accent[actor];
                LedgerPaint.Fill(g,LedgerPaint.Tint(c,chosen?(over?.17:.12):over?.08:.035),1,1,w-2,h-2,18);
                if(chosen||Focused){
                    using(var border=new Pen(LedgerPaint.Tint(c,chosen?.8:.5),1.35f))
                    using(var path=Art.Round(new RectangleF(1,1,w-2,h-2),18))g.DrawPath(border,path);
                }
                if(actor<0){
                    LedgerPaint.Label(g,Text,14,LedgerPaint.Ink,43,3,w-60,23,chosen);
                    LedgerPaint.Label(g,Detail,12.4f,LedgerPaint.Muted,43,24,w-60,22);
                }else{
                    parent.art.Draw(g,actor,"watch_up",44,74,68);
                    LedgerPaint.Label(g,Text,16,chosen?c:LedgerPaint.Ink,84,13,76,32,true);
                    LedgerPaint.Label(g,Detail??(chosen?"已邀请":"不参加"),12.5f,LedgerPaint.Muted,84,41,75,25);
                }
                float x=actor<0?22:w-22,y=h*.5f;
                LedgerPaint.Fill(g,chosen?c:LedgerPaint.Tint(c,.25),x-9,y-9,18,18,18);
                if(!chosen)LedgerPaint.Fill(g,Color.White,x-7.5f,y-7.5f,15,15,15);
                else if(actor<0)LedgerPaint.Fill(g,Color.White,x-4,y-4,8,8,8);
                else using(var pen=new Pen(Color.White,2))g.DrawLines(pen,new[]{new PointF(x-4.5f,y),new PointF(x-1,y+3.3f),new PointF(x+5,y-3.5f)});
            }
        }
    }
}
