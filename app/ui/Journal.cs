using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Nest {
    // Owns no game state. Journal interactions never enter the bedtime-pat path.
    internal sealed class Journal : PaperForm {
        static readonly Color Ink = Color.FromArgb(43, 43, 75);
        static readonly Color Muted = Color.FromArgb(88, 96, 126);
        static readonly Color Paper = Color.FromArgb(246, 247, 253);
        static readonly Color Strip = Color.FromArgb(232, 235, 247);
        static readonly string[] Kind = { "白发小龙娘", "蓝发鲸鱼女仆", "异瞳星空猫娘" };
        static readonly string[] Nature = {
            "嘴上说不饿，眼睛却盯着饭碗。",
            "总给室友留饭，偶尔忘了自己。",
            "爱捣蛋，也会把星星分给朋友。"
        };
        static readonly string[] Topics = { "睡前摸头", "休息区", "传星星", "常找的玩伴" };
        static readonly string[] Needs = { "体力", "饱腹", "娱乐", "社交" };
        static readonly Color[] MeterColors = {
            Color.FromArgb(93, 179, 155), Color.FromArgb(242, 163, 70),
            Color.FromArgb(143, 120, 206), Color.FromArgb(220, 125, 162)
        };
        readonly Art art;
        readonly Func<int, string> getMood;
        readonly Func<int, string[]> getRecent;
        readonly Func<int, int, bool> isMarked;
        readonly Func<bool> canPlay;
        readonly Func<int, int, string> getSummary, getDetail;
        readonly Func<int, Life> getVitals;
        readonly Func<int, bool> isPaused;
        readonly Action<int, bool> setPause;
        readonly Action<int, int> clearHabit;
        readonly Action<int> giveFood, sayHello;
        readonly Timer clock = new Timer();
        readonly KeyButton[] tabs = new KeyButton[3], habits = new KeyButton[4];
        readonly KeyButton hello, food, theatre, toggle, clear;
        readonly string[] latest = new string[3];
        readonly bool[] checkedToday = new bool[4];
        readonly int[] levels = new int[4];
        int pet, habit;
        DateTime day, responseEnd;
        string moodText, habitText, habitDetail, response;
        const string PlayHint = "三只都在桌面上、醒着且不在专注模式时，就能演小剧场。";
        bool paused;

        internal Journal(Art art, Func<int,string> mood, Func<int,int,string> summary,
                         Func<int,int,string> detail, Func<int,bool> paused, Action<int,bool> pause,
                         Action<int,int> forget, Action<int> feed, Action<int> greet,
                         Func<int,Life> vitals, Func<int,string[]> recent, Func<int,int,bool> marked,
                         Func<bool> canPlay, Action play, Action<int> work, int startId) {
            this.art = art; getMood = mood; getSummary = summary; getDetail = detail;
            getVitals = vitals; getRecent = recent; isPaused = paused;
            isMarked = marked; this.canPlay = canPlay;
            setPause = pause; clearHabit = forget; giveFood = feed; sayHello = greet;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false; MinimizeBox = false; ShowIcon = false;
            BackColor = Paper; Text = "三小只同居屋    生活手账";
            DoubleBuffered = true;
            Canvas(600,650);
            for (int i = 0; i < tabs.Length; i++) {
                int id = i;
                tabs[i] = Key(24 + 184*i, 64, 184, 32, Art.Names[i], Strip, delegate { SelectPet(id); });
            }
            var workTab=Key(168,19,104,32,"工作手账",Paper,delegate{work(pet);});
            workTab.Theme(Strip,Muted);
            hello = Key(224, 252, 106, 36, "打招呼", Color.White, delegate { Interact(true); });
            food = Key(338, 252, 106, 36, "请吃饭", Color.White, delegate { Interact(false); });
            theatre = Key(452, 252, 106, 36, "来段小剧场", Color.White, delegate {
                if (this.canPlay()) { response = null; play(); }
                RefreshEntry(true);
            });
            toggle = Key(448, 420, 110, 33, "暂停学习", Color.White, delegate {
                setPause(pet, !isPaused(pet)); RefreshEntry(true);
            });
            for (int i = 0; i < habits.Length; i++) {
                int index = i;
                habits[i] = Key(44 + 128*i, 467, 128, 31, Topics[i], Strip, delegate { SelectHabit(index); });
            }
            clear = Key(438, 512, 120, 32, "忘掉这项习惯", Color.White, ConfirmForget);
            SelectPet(startId);LayoutReady();
            clock.Interval = 500;
            clock.Tick += delegate { RefreshEntry(false); };
            VisibleChanged += delegate { clock.Enabled = Visible; };
        }

        void ConfirmForget() {
            int target = pet, index = habit;
            if (MessageBox.Show(this, "清除" + Art.Names[target] + "关于「" + Topics[index] +
                "」的学习记录吗？其他习惯和室友不受影响。", "忘掉这项习惯",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes) {
                clearHabit(target, index); RefreshEntry(true);
            }
        }

        KeyButton Key(int x, int y, int w, int h, string text, Color background, Action click) {
            var b = new KeyButton { Text = text, BackColor = background, Cursor = Cursors.Hand };
            PlaceControl(b,x,y,w,h);
            b.Click += delegate { click(); };
            Controls.Add(b);
            return b;
        }
        internal void SelectPet(int id) {
            pet = Math.Max(0, Math.Min(2, id));
            response = null;
            RefreshEntry(true);
        }
        internal void SelectHabit(int index) {
            habit = Math.Max(0, Math.Min(Topics.Length - 1, index));
            RefreshEntry(true);
        }
        void Interact(bool wave) {
            if (wave) sayHello(pet); else giveFood(pet);
            response = wave ? "wave_greet" : "eat_2";
            responseEnd = DateTime.UtcNow.AddSeconds(1.8);
            RefreshEntry(true);
        }
        // Refresh the meters only when a visible value has changed.
        bool Track(int i, double value) {
            int next = (int)Math.Round(Math.Max(0, Math.Min(100, value)));
            if (levels[i] == next) return false;
            levels[i] = next;
            return true;
        }
        void RefreshEntry(bool force) {
            Life life = getVitals(pet);
            bool changed = Track(0, life.Energy) | Track(1, life.Food) |
                           Track(2, life.Fun) | Track(3, life.Company);
            var m = getMood(pet);
            var h = getSummary(pet, habit);
            var d = getDetail(pet, habit);
            var r = getRecent(pet);
            // Snapshot values, not the array identity. A record can change in place.
            for (int i = 0; i < latest.Length; i++) {
                string line = r != null && i < r.Length ? r[i] : null;
                if (line != latest[i]) { latest[i] = line; changed = true; }
            }
            for (int i = 0; i < checkedToday.Length; i++) {
                bool marked = isMarked(pet, i);
                if (checkedToday[i] != marked) { checkedToday[i] = marked; changed = true; }
            }
            bool ready = canPlay();
            bool p = isPaused(pet);
            if (response != null && DateTime.UtcNow >= responseEnd) { response = null; force = true; }
            if (!force && !changed && m == moodText && h == habitText && p == paused &&
                    d == habitDetail && theatre.Enabled == ready && day == DateTime.Today) return;
            day = DateTime.Today; moodText = m; habitText = h; paused = p;
            habitDetail = d;
            var accent = Art.Accent[pet];
            var tint = Mix(accent, Color.White, .91f);
            for (int i = 0; i < tabs.Length; i++) {
                tabs[i].Theme(i == pet ? Color.White : Strip, i == pet ? accent : Muted);
                tabs[i].AccessibleName = Art.Names[i] + (i == pet ? "，当前角色" : "");
            }
            for (int i = 0; i < habits.Length; i++) {
                habits[i].Marked = checkedToday[i];
                habits[i].Theme(i == habit ? accent : Strip, i == habit ? Color.White : Muted);
                habits[i].AccessibleName = Topics[i] + (i == habit ? "，当前习惯" : "") +
                    (checkedToday[i] ? "，今日已记" : "");
                habits[i].AccessibleDescription = i == habit ? habitText + "。" + habitDetail : "";
            }
            hello.Theme(accent, Color.White);
            food.Theme(tint, accent);
            theatre.Enabled = ready;
            theatre.AccessibleDescription = ready ? "邀请三只一起演一段小剧场" : PlayHint;
            theatre.Theme(ready ? tint : Paper, ready ? accent : Mix(Muted, Color.White, .25f));
            toggle.Text = paused ? "恢复学习" : "暂停学习";
            toggle.AccessibleName = toggle.Text + "，适用于" + Art.Names[pet] + "的全部习惯";
            toggle.Theme(tint, accent);
            clear.AccessibleName = "忘掉" + Art.Names[pet] + "的习惯，" + Topics[habit];
            clear.Theme(Color.FromArgb(248, 244, 249), Color.FromArgb(126, 73, 100));
            Invalidate();
        }

        static Color Mix(Color a, Color b, float k) {
            return Color.FromArgb((int)(a.R*(1-k)+b.R*k), (int)(a.G*(1-k)+b.G*k), (int)(a.B*(1-k)+b.B*k));
        }
        static void Fill(Graphics g, Color color, RectangleF r, float d) {
            using (var path = Art.Round(r, d))
            using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
        }
        static void Label(Graphics g, string s, Color color, float size, bool bold,
                          float x, float y, float w, float h, bool center = false) {
            using (var font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var fmt = new StringFormat { Alignment = center ? StringAlignment.Center : StringAlignment.Near,
                    LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
                g.DrawString(s, font, brush, new RectangleF(x, y, w, h), fmt);
            }
        }
        static void Star(Graphics g, float x, float y, float r, Color c) {
            float k = r * .26f;
            using (var brush = new SolidBrush(c)) g.FillPolygon(brush, new PointF[] {
                new PointF(x,y-r), new PointF(x+k,y-k), new PointF(x+r,y), new PointF(x+k,y+k),
                new PointF(x,y+r), new PointF(x-k,y+k), new PointF(x-r,y), new PointF(x-k,y-k)
            });
        }
        void PaintMeter(Graphics g, int index) {
            int x = 223 + index%2*173, y = 188 + index/2*28;
            Label(g, Needs[index], Muted, 13, false, x, y, 36, 24);
            Fill(g, Strip, new RectangleF(x+41, y+8, 85, 8), 8);
            if (levels[index] > 0)
                Fill(g, MeterColors[index], new RectangleF(x+41, y+8, .85f*levels[index], 8), 8);
            Label(g, levels[index].ToString(), Ink, 12.5f, true, x+128, y, 34, 24, true);
        }
        void PaintRecent(Graphics g, Color accent) {
            using (var pen = new Pen(Strip)) g.DrawLine(pen,42,303,558,303);
            int count = 0;
            while (count < latest.Length && !string.IsNullOrWhiteSpace(latest[count])) count++;
            int top = 348 - (count - 1) * 12;
            using (var pen = new Pen(accent,1.6f)) {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen,44,340,15,15);
                g.DrawLines(pen, new[]{new PointF(51.5f,343.5f),new PointF(51.5f,348),new PointF(55,349.5f)});
            }
            Label(g, "最近", accent, 13, true, 66, 334, 40, 28);
            if (count == 0) {
                Label(g, "还没有和室友一起玩过。", Muted, 13.5f, false, 124,334,428,28);
                return;
            }
            if (count > 1)
                using (var pen = new Pen(Strip,1.5f)) g.DrawLine(pen,117,top,117,top+24*(count-1));
            for (int i=0; i<count; i++) {
                int y = top + 24*i;
                using (var dot = new SolidBrush(i==0 ? accent : Mix(accent,Color.White,.68f)))
                    g.FillEllipse(dot,114,y-3,6,6);
                string row = latest[i];
                // A legacy row without a timestamp is still useful as a single sentence.
                if (row.Length > 11 && row[2]=='/' && row[8]==':' && row[11]==' ') {
                    Label(g, row.Substring(0,11), Muted, 12.5f, false, 132,y-11,102,22);
                    Label(g, row.Substring(11).TrimStart(), i==0 ? Ink : Muted, 13.5f, false, 236,y-11,326,22);
                } else Label(g, row, i==0 ? Ink : Muted, 13.5f, false, 132,y-11,430,22);
            }
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(zoom, zoom);
            var accent = Art.Accent[pet];
            var pale = Mix(accent, Color.White, .91f);
            Fill(g, accent, new RectangleF(24,20,25,29), 9);
            using (var pen = new Pen(Color.FromArgb(198, Color.White), 1.4f)) g.DrawLine(pen,30,21,30,48);
            Star(g, 39, 33, 6, Color.White);
            Label(g, "生活手账", Ink, 21, true, 57,14,200,40);
            Label(g, day.ToString("M 月 d 日") + "    星期" + "日一二三四五六"[(int)day.DayOfWeek],
                Muted, 13, false, 422,19,156,30,true);
            Fill(g, Strip, new RectangleF(20,61,560,38), 22);
            foreach (int y in new[]{112,408}) {
                int height = y == 112 ? 282 : 204;
                Fill(g, Color.FromArgb(232,235,246), new RectangleF(20,y+2,560,height), 34);
                Fill(g, Color.White, new RectangleF(20,y,560,height), 34);
            }
            using (var b = new LinearGradientBrush(new Rectangle(32,120,179,175),pale,Mix(accent, Color.White,.965f),65))
                g.FillEllipse(b, 38, 127, 166, 166);
            Star(g, 55, 152, 7, Mix(accent, Color.White, .34f));
            Star(g, 195, 260, 9, Color.FromArgb(251, 183, 64));
            Star(g, 46, 252, 4, Color.FromArgb(240, 163, 68));
            art.Draw(g, pet, response ?? "signature_idle", 121, 286, 151);
            Label(g, Art.Names[pet], Ink, 22, true, 221,124,58,34);
            Label(g, Kind[pet], accent, 14, true, 282,127,130,34);
            Fill(g, pale, new RectangleF(426,129,132,28), 28);
            Label(g, moodText, accent, 13, true, 426,129,132,28,true);
            Label(g, Nature[pet], Muted, 13.5f, false, 222,158,335,26);
            for (int i = 0; i < 4; i++) PaintMeter(g, i);
            PaintRecent(g, accent);
            g.TranslateTransform(0, 42);

            using (var moon = new SolidBrush(accent)) g.FillEllipse(moon,43,386,18,18);
            g.FillEllipse(Brushes.White,49,382,15,15);
            Star(g, 59, 387, 4, Color.FromArgb(241, 168, 52));
            Label(g, Art.Names[pet]+"的习惯", Ink, 17, true, 68,377,101,34);
            Fill(g, paused ? Strip : pale, new RectangleF(171,382,70,25), 25);
            Label(g, paused ? "已暂停" : "学习中", paused ? Muted : accent,12, true,171,382,70,25,true);
            if (checkedToday[habit]) {
                Fill(g, Color.FromArgb(229,247,240), new RectangleF(250,382,80,25), 25);
                Label(g, "今日已记", Color.FromArgb(32,116,89), 12, true, 250,382,80,25,true);
            }
            Fill(g, Strip, new RectangleF(40,422,520,37), 21);
            Label(g, habitText, accent, 14.5f, true, 40,470,391,32);
            using (var font = new Font("Microsoft YaHei UI",13.5f,GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Muted))
                g.DrawString(habitDetail ?? "",font,brush,new RectangleF(40,507,524,56));
            Label(g, !theatre.Enabled ? PlayHint : paused ? Art.Names[pet]+"的四项习惯已暂停学习，已有记录会保留。" :
                "打招呼和请吃饭会唤回隐藏的室友。暂停学习只影响当前室友。",
                Muted, 12.5f, false, 10,574,580,32,true);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.Left || keyData == Keys.Right) {
                int direction = keyData == Keys.Left ? -1 : 1;
                if (Array.Exists(habits, b => b.Focused) || clear.Focused) {
                    SelectHabit((habit + direction + habits.Length) % habits.Length);
                    habits[habit].Focus();
                } else {
                    SelectPet((pet + direction + tabs.Length) % tabs.Length);
                    tabs[pet].Focus();
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void Dispose(bool disposing) {
            if (disposing) clock.Dispose();
            base.Dispose(disposing);
        }

        // Use real buttons for tab navigation, keyboard activation and accessibility.
        sealed class KeyButton : Button {
            Color tint, ink;
            bool hot, pressed;
            internal bool Marked;
            internal KeyButton() {
                FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
                DoubleBuffered = true; UseVisualStyleBackColor = false;
            }
            internal void Theme(Color fill, Color label) { tint = fill; ink = label; Invalidate(); }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = pressed = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e) {
                var g = e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Fill(g, Enabled && hot ? Mix(tint, ink, pressed ? .17f : .09f) : tint,
                    new RectangleF(.5f,.5f,Width-1,Height-1),Height*.52f);
                Label(g, Text, ink, Height * (Height >= Width * .26f ? .385f : .425f),
                    true, 0, 0, Width, Height,true);
                if (Marked) {
                    float size = Height * .20f;
                    using (var marker = new SolidBrush(ink == Color.White ? Color.FromArgb(145,247,213) : Color.FromArgb(25,145,108)))
                        g.FillEllipse(marker, Width - Height*.55f, (Height-size)/2, size, size);
                }
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(5,4,Width-10,Height-8),ink,tint);
            }
        }
    }
}
