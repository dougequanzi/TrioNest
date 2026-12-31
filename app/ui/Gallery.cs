using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Nest {
    // The current pose is shared between roommates, so switching tabs compares
    // the same gesture. Props have their own selection. No simulation state.
    internal sealed class Gallery : PaperForm {
        static readonly Color Ink = Color.FromArgb(43, 43, 75);
        static readonly Color Muted = Color.FromArgb(88, 96, 126);
        static readonly Color Paper = Color.FromArgb(246, 247, 253);
        static readonly Color Strip = Color.FromArgb(232, 235, 247);
        static readonly string[] Poses = {
            "待机", "向右走 ①", "被拎起", "睡觉", "开心", "坐下",
            "眨眼", "向右走 ②", "向左走 ①", "向左走 ②", "犯困", "招手",
            "工作 ①", "工作 ②", "催更", "吃饭 ①", "吃饭 ②", "传星星",
            "说话", "疑惑", "害羞", "大笑", "专注", "专属日常",
            "仰看","前倾追看","受惊缩肩","松口气","看向左边","看向右边",
            "捂眼","指缝偷看","泪眼","拍手","抱紧","向右安慰",
            "抱爆米花","偷吃","指向右上","伸懒腰","揉眼睛","坐着打盹","向左抛接","向右抛接",
            "仰看左上","仰看右上","指向左上","向左安慰"
        };
        internal static string PoseLabel(string pose){
            int i=Array.IndexOf(Art.PoseKeys,pose);
            return i<0?"陪看":Poses[i];
        }
        internal static readonly string[] Signature = { "逗小蓝云", "抱鲸鱼玩偶", "抱星星" };
        static readonly string[] Props = { "金星星", "米饭", "小蓝云", "慌张的小蓝云", "笔记本电脑", "问号",
            "开心云","好奇云","害怕云","委屈云","生气云","睡着云" };

        readonly Art art;
        readonly Tile[] tabs = new Tile[4], tiles = new Tile[Art.PoseKeys.Length];
        const int PageSize=24;
        readonly WorkButton[] chapters=new WorkButton[2];
        int page, pose, prop;
        int Offset {get{return IsProp?0:pose/PageSize*PageSize;}}
        bool IsProp { get { return page == 3; } }
        int Index { get { return IsProp ? prop : pose; } }
        int Count { get { return IsProp ? Art.PropKeys.Length : Art.PoseKeys.Length; } }
        Color Accent { get { return IsProp ? Color.FromArgb(53,114,142) : Art.Accent[page]; } }

        internal Gallery(Art art, int startId) {
            this.art = art;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = MinimizeBox = ShowIcon = false;
            BackColor = Paper; Text = "三小只同居屋    动作图鉴";
            DoubleBuffered = true;
            Canvas(840,548);
            for (int i = 0; i < tabs.Length; i++) {
                int id = i;
                var tab = tabs[i] = new Tile(this, i, true);
                tab.Text = i == 3 ? "道具" : Art.Names[i];
                PlaceControl(tab,24+198*i,64,198,32);
                tab.Click += delegate { SelectPet(id); };
                Controls.Add(tab);
            }
            for (int i = 0; i < tiles.Length; i++) {
                int id = i;
                var tile = tiles[i] = new Tile(this, i, false);
                tile.Click += delegate { Choose(id); };
                Controls.Add(tile);
            }
            for(int i=0;i<chapters.Length;i++){
                int start=i*PageSize;
                var b=chapters[i]=new WorkButton{Text=i==0?"日常  01–24":"陪看与互动  25–48",BackColor=Paper,Cursor=Cursors.Hand};
                PlaceControl(b,i==0?199:324,18,i==0?119:163,32);
                b.Click+=delegate{Choose(start);};Controls.Add(b);
            }
            SelectPet(startId);LayoutReady();
        }
        protected override void LayoutTiles(){SelectPet(page);}

        int U(float d) { return (int)Math.Round(d * zoom); }
        Rectangle Box(int x, int y, int w, int h) {
            return Rectangle.FromLTRB(U(x), U(y), U(x+w), U(y+h));
        }
        string Caption(int i) {
            if (IsProp) return Props[i];
            return Art.PoseKeys[i] == "signature_idle" ? Signature[page] : Poses[i];
        }
        internal void SelectPet(int id) {
            page = Math.Max(0, Math.Min(3, id));
            SuspendLayout();
            for (int i = 0; i < tabs.Length; i++) {
                tabs[i].AccessibleName = tabs[i].Text + (page == i ? "，当前页" : "");
                tabs[i].TabStop = page == i;
                tabs[i].Invalidate();
            }
            for(int i=0;i<chapters.Length;i++){
                var b=chapters[i];b.Visible=!IsProp;b.Strong=Offset==i*PageSize;
                b.AccessibleName=b.Text+(b.Strong?"，当前页":"");b.Invalidate();
            }
            for (int i = 0; i < tiles.Length; i++) {
                var tile = tiles[i];int at=i-Offset;
                bool show=at>=0&&at<PageSize&&i<Count;
                tile.Visible=show;
                if(!show){tile.TabStop=false;continue;}
                tile.Bounds = IsProp ? Box(324 + 126*(at%4), 112 + 141*(at/4), 118, 133)
                                     : Box(324 + 84*(at%6), 112 + 106*(at/6), 76, 98);
                tile.Text = Caption(i);
                Mark(i);
            }
            ResumeLayout(false);
            Invalidate();
        }
        void Mark(int i) {
            tiles[i].TabStop = i == Index;
            tiles[i].AccessibleName = tiles[i].Text + (i == Index ? "，已选中" : "");
            tiles[i].Invalidate();
        }
        void Choose(int i) {
            int previous = Index;
            i = (i + Count) % Count;
            if (IsProp) prop = i; else pose = i;
            if(!IsProp&&previous/PageSize!=i/PageSize)SelectPet(page);
            else{Mark(previous); Mark(i);}
            tiles[i].Focus();
            Invalidate(Box(18,110,294,420));
        }

        static void Prepare(Graphics g, float scale) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(scale, scale);
        }
        static void Fill(Graphics g, Color color, RectangleF r, float d) {
            using (var path = Art.Round(r, d))
            using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
        }
        static void Star(Graphics g, float x, float y, float r, Color c) {
            float k = r * .26f;
            using (var brush = new SolidBrush(c)) g.FillPolygon(brush, new PointF[] {
                new PointF(x,y-r), new PointF(x+k,y-k), new PointF(x+r,y), new PointF(x+k,y+k),
                new PointF(x,y+r), new PointF(x-k,y+k), new PointF(x-r,y), new PointF(x-k,y-k)
            });
        }
        void DrawItem(Graphics g, int i, float x, float y, float size) {
            if (IsProp) { art.Prop(g, Art.PropKeys[i], x, y, size); return; }
            string key = Art.PoseKeys[i];
            var bounds = art.HitBounds(page, key, size);
            art.Draw(g, page, key, x - bounds.X - bounds.Width/2, y - bounds.Y - bounds.Height/2, size);
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var g = e.Graphics;
            Prepare(g, zoom);
            Color accent = Accent;
            Fill(g, accent, new RectangleF(24,20,25,29), 9);
            using (var pen = new Pen(Color.FromArgb(198, Color.White), 1.4f)) g.DrawLine(pen, 30,21,30,48);
            Star(g, 39,33,6,Color.White);
            using(var font = new Font("Microsoft YaHei UI",21,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var ink = new SolidBrush(Ink))
            using(var fmt = new StringFormat {LineAlignment=StringAlignment.Center, FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString("动作图鉴",font,ink,new RectangleF(57,14,130,40),fmt);
            Art.Word(g,(Art.PoseKeys.Length*3)+" 个动作   ·   "+Art.PropKeys.Length+" 件道具",13,Muted,new RectangleF(622,18,198,32),false);
            Fill(g, Strip, new RectangleF(20,61,800,38), 22);

            Fill(g, Strip, new RectangleF(20,114,288,416), 34);
            Fill(g, Color.White, new RectangleF(20,112,288,416), 34);
            Fill(g, Color.FromArgb(23, accent), new RectangleF(120,130,88,27), 27);
            Art.Word(g, (Index+1).ToString("00") + "   /   " + Count.ToString("00"),
                13,accent,new RectangleF(120,130,88,27),true);
            using (var b = new LinearGradientBrush(new Rectangle(42,172,244,244),
                Color.FromArgb(30,accent),Color.FromArgb(7,accent),65))
                g.FillEllipse(b,42,172,244,244);
            Star(g,64,199,8,Color.FromArgb(160,accent));
            Star(g,264,383,10,Color.FromArgb(251,183,64));
            Star(g,57,371,5,Color.FromArgb(240,163,68));
            DrawItem(g,Index,164,294,IsProp ? 178 : 233);
            Art.Word(g,Caption(Index),21,Ink,new RectangleF(28,429,272,39),true);
            Art.Word(g,"←  →  切换" + (IsProp ? "道具" : "动作") + "     ·     Esc  关闭",
                12.5f,Muted,new RectangleF(24,476,280,28),false);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            int step = IsProp ? 4 : 6;
            switch (keyData) {
                case Keys.Escape: Close(); return true;
                case Keys.Left: Choose(Index - 1); return true;
                case Keys.Right: Choose(Index + 1); return true;
                case Keys.Up: Choose(Index - step); return true;
                case Keys.Down: Choose(Index + step); return true;
                case Keys.PageUp: Choose(IsProp?0:Math.Max(0,Index-PageSize));return true;
                case Keys.PageDown: Choose(IsProp?Count-1:Math.Min(Count-1,Index+PageSize));return true;
                case Keys.Home: Choose(0); return true;
                case Keys.End: Choose(Count - 1); return true;
                case Keys.Control | Keys.Tab:
                case Keys.Control | Keys.Shift | Keys.Tab:
                    SelectPet((page + ((keyData & Keys.Shift) == 0 ? 1 : 3)) % 4);
                    tabs[page].Focus(); return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }

        sealed class Tile : Button {
            readonly Gallery gallery;
            readonly int id;
            readonly bool tab;
            bool hot;
            internal Tile(Gallery gallery, int id, bool tab) {
                this.gallery = gallery; this.id = id; this.tab = tab;
                FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
                DoubleBuffered = true; UseVisualStyleBackColor = false;
                Cursor = Cursors.Hand; BackColor = tab ? Strip : Paper;
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e) {
                var g = e.Graphics;
                g.Clear(BackColor);
                if (!tab && id >= gallery.Count) return;
                Prepare(g, gallery.zoom);
                float w = Width/gallery.zoom, h = Height/gallery.zoom;
                bool selected = id == (tab ? gallery.page : gallery.Index);
                var accent = gallery.Accent;
                var box = new RectangleF(1,1,w-2,h-2);
                Fill(g,tab && !selected && !hot ? Strip : Color.White,box,20);
                if (!tab && (selected || hot)) {
                    Fill(g,Color.FromArgb(selected ? 21 : 12,accent),box,20);
                    using (var path = Art.Round(box,20))
                    using (var pen = new Pen(Color.FromArgb(selected ? 235 : 92,accent),selected ? 1.8f : 1f))
                        g.DrawPath(pen,path);
                }
                if (tab) Art.Word(g,Text,14,selected ? accent : Muted,box,true);
                else {
                    bool prop = gallery.IsProp;
                    gallery.DrawItem(g,id,w/2,prop ? 49 : 38,prop ? 73 : 61);
                    Art.Word(g,Text,prop ? 15 : 12.5f,selected ? accent : Ink,
                        new RectangleF(0,prop ? 94 : 69,w,prop ? 31 : 24),selected);
                }
                if (Focused && ShowFocusCues) {
                    g.ResetTransform();
                    ControlPaint.DrawFocusRectangle(g,new Rectangle(5,4,Width-10,Height-8),accent,Color.White);
                }
            }
        }
    }
}
