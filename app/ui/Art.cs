using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

namespace Nest
{
    // Asset keys are logical names ("sit", "work_1"), never sprite indices.
    internal sealed partial class Art : IDisposable
    {
        internal static readonly string[] Names = { "肥龙", "肥鱼", "猫猫" };
        internal static readonly Color[] Accent = {
            Color.FromArgb(103, 81, 148), Color.FromArgb(43, 103, 199), Color.FromArgb(162, 65, 144)
        };
        private static readonly string[] Keys = { "feilong", "feiyu", "maomao" };

        // Canonical order shared by the viewer and validation, independent of sheet layout.
        internal static readonly string[] PoseKeys = {
            "idle","move_right_1","drag","sleep","happy","sit","blink","move_right_2",
            "move_left_1","move_left_2","drowsy","wave_greet","work_1","work_2","rush_cheer",
            "eat_1","eat_2","pass_star","talk","confused","pout_shy","laugh_big","focus_quiet","signature_idle",
            "watch_up","lean_in","startled","relief","look_left","look_right",
            "cover_eyes","peek","teary","clap","hug","comfort",
            "popcorn","snack","point","stretch","rub_eyes","doze","pass_left","pass_right",
            "watch_left","watch_right","point_left","comfort_left"
        };
        internal static readonly string[] PropKeys = {
            "prop_star_gold","prop_bowl_rice","prop_cloud_spirit","prop_cloud_panic","prop_laptop","prop_question",
            "prop_cloud_happy","prop_cloud_curious","prop_cloud_scared","prop_cloud_tearful","prop_cloud_angry","prop_cloud_sleepy"
        };

        private static Stream Asset(string key)
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(key);
            if (s == null) throw new FileNotFoundException("没有找到内嵌素材 " + key);
            return s;
        }

        internal static string Read(string key)
        {
            using (var reader = new StreamReader(Asset(key))) return reader.ReadToEnd().Trim();
        }

        internal static Bitmap New(int w, int h) { return new Bitmap(w, h, PixelFormat.Format32bppPArgb); }

        internal static Graphics PenBoard(Bitmap image)
        {
            var g = Graphics.FromImage(image);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return g;
        }

        internal static GraphicsPath Round(RectangleF r, float d)
        {
            var p = new GraphicsPath();
            d = Math.Min(d, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        internal static void Word(Graphics g, string s, float size, Color color, RectangleF r, bool bold)
        {
            using (var f = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(color))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(s, f, b, r, sf);
        }

        // These property names mirror assets_v2/skin_manifest.json (v0.5, with v0.2 and v0.4 support).
        private sealed class Manifest
        {
            public string schema_version { get; set; }
            public Spec canvas_spec { get; set; }
            public Dictionary<string, Character> characters { get; set; }
            public Frame[] props { get; set; }
        }

        private sealed class Spec
        {
            public int character_canvas_px { get; set; }
            public int prop_canvas_px { get; set; }
            public int character_reference_height_px { get; set; }
            public int character_baseline_y { get; set; }
        }

        private sealed class Character
        {
            public string name { get; set; }
            public string accent_color { get; set; }
            public Dictionary<string, string> fallbacks { get; set; }
            public Frame[] poses { get; set; }

            internal bool KeepCustomStyle;
            internal readonly Dictionary<string, Frame> ByName = new Dictionary<string, Frame>();
        }

        private sealed class Frame
        {
            public string id { get; set; }
            public string file { get; set; }
            public int canvas_w { get; set; }
            public int canvas_h { get; set; }
            public int bbox_x { get; set; }
            public int bbox_y { get; set; }
            public int bbox_w { get; set; }
            public int bbox_h { get; set; }
            public int anchor_x { get; set; }
            public int hit_x { get; set; }
            public int hit_y { get; set; }
            public int hit_w { get; set; }
            public int hit_h { get; set; }
            public int bubble_anchor_x { get; set; }
            public int bubble_anchor_y { get; set; }
            public int opaque_pixels { get; set; }
            public bool baked_cloud { get; set; }
            public int palm_x { get; set; }
            public int palm_y { get; set; }
            public int tip_x { get; set; }
            public int tip_y { get; set; }

            private bool checkedPack, custom;
            private readonly Point?[] fallbackHands = new Point?[2];

            private Bitmap image;
            private Rectangle extent;
            internal LinkedListNode<Frame> Node;
            internal int Bytes { get { return extent.Width * extent.Height * 4; } }

            // Cache a negative lookup, never a second copy of the PNG. Eviction
            // resets successful overrides so a reload revalidates them as well.
            internal bool HasCustom(Art art)
            {
                lock (art.recent)
                {
                    if (checkedPack) return custom;
                    art.EnsureOpen();
                    checkedPack = true;
                    byte[] png = art.pack.Png(file, canvas_w);
                    if (png == null) return false;
                    try
                    {
                        using (var stream = new MemoryStream(png, false))
                            return custom = Decode(art, stream, true);
                    }
                    catch (Exception) { return false; } // GDI+ may also reject invalid PNGs with OutOfMemoryException.
                }
            }

            // The caller holds recent until DrawImage or the last GetPixel
            // returns. Neither a Bitmap nor a cache node escapes to the UI.
            private void Load(Art art)
            {
                art.EnsureOpen();
                if (image == null)
                {
                    if (!HasCustom(art)) using (var stream = Asset(file)) Decode(art, stream, false);
                }
                else if (art.recent.First != Node)
                {
                    art.recent.Remove(Node);
                    art.recent.AddFirst(Node);
                }
            }

            // A legacy standing sprite has no labelled hands. Pick a solid edge
            // near the waist, on the requested side, once per direction.
            internal Point NeutralEdge(Art art, bool right)
            {
                lock (art.recent)
                {
                    int slot = right ? 1 : 0;
                    if (!fallbackHands[slot].HasValue)
                    {
                        Load(art);
                        fallbackHands[slot] = FindEdge(right);
                    }
                    return fallbackHands[slot].Value;
                }
            }

            private Point FindEdge(bool right)
            {
                var box = Rectangle.Intersect(extent, new Rectangle(hit_x, hit_y, hit_w, hit_h));
                int row = box.Top + (int)(box.Height * .62);
                for (int d = 0; d < box.Height; d++)
                    for (int y = row - d; y <= row + d; y += Math.Max(1, 2*d))
                    {
                        if (y < box.Top || y >= box.Bottom) continue;
                        for (int i = 0; i < box.Width; i++)
                        {
                            int x = right ? box.Right - 1 - i : box.Left + i;
                            if (image.GetPixel(x-extent.X,y-extent.Y).A < 128) continue;
                            return new Point(x,y);
                        }
                    }
                return new Point(anchor_x, row);
            }

            internal bool Covers(int x,int y)
            {
                return x >= hit_x && x < hit_x + hit_w && y >= hit_y && y < hit_y + hit_h;
            }

            // An invisible custom idle sprite would make it impossible to grab the pet.
            private bool HasInk(Bitmap candidate)
            {
                var area = Rectangle.Intersect(extent, new Rectangle(hit_x, hit_y, hit_w, hit_h));
                for (int y = area.Top; y < area.Bottom; y += 2)
                    for (int x = area.Left; x < area.Right; x += 2)
                        if (candidate.GetPixel(x - extent.X, y - extent.Y).A >= 128) return true;
                return false;
            }

            private bool Decode(Art art, Stream stream, bool checkInk)
            {
                Bitmap candidate = null;
                try
                {
                    using (var src = new Bitmap(stream))
                    {
                        extent = new Rectangle(bbox_x, bbox_y, bbox_w, bbox_h);
                        if (extent.Width <= 0 || extent.Height <= 0 ||
                            !new Rectangle(Point.Empty, src.Size).Contains(extent))
                            throw new InvalidDataException("素材范围无效 " + file);
                        extent.Inflate(4, 4); // padding for bicubic interpolation
                        extent.Intersect(new Rectangle(Point.Empty, src.Size));
                        art.TrimTo(CacheLimit - Bytes);
                        candidate = New(extent.Width, extent.Height);
                        using (var g = Graphics.FromImage(candidate))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            // Explicit pixel rectangles avoid implicit 96 -> 144 DPI scaling on WinForms.
                            g.DrawImage(src, new Rectangle(-extent.X,-extent.Y,src.Width,src.Height),
                                0,0,src.Width,src.Height,GraphicsUnit.Pixel);
                        }
                    }
                    if (checkInk && !HasInk(candidate)) return false;
                    if (Node == null) Node = new LinkedListNode<Frame>(this);
                    art.recent.AddFirst(Node);
                    image = candidate;
                    candidate = null;
                    art.CachedBytes += Bytes;
                    art.PeakBytes = Math.Max(art.PeakBytes, art.CachedBytes);
                    art.DecodeCount++;
                    return true;
                }
                finally
                {
                    if (candidate != null) candidate.Dispose();
                }
            }

            internal void Paint(Art art, Graphics g, float left, float top, float scale)
            {
                lock (art.recent)
                {
                    Load(art);
                    g.DrawImage(image, new RectangleF(left + extent.X * scale, top + extent.Y * scale,
                        extent.Width * scale, extent.Height * scale), new RectangleF(0, 0, extent.Width, extent.Height), GraphicsUnit.Pixel);
                }
            }

            internal void Release()
            {
                image.Dispose();
                image = null;
                if (custom)
                {
                    checkedPack = custom = false;
                    fallbackHands[0] = fallbackHands[1] = null;
                }
            }
        }

        // Per skin, shared by all views. One complete built-in gallery page
        // costs up to 13.7 MiB, leaving room for active pets and their props.
        // Charge the actual padded 32bpp PARGB pixel buffer, not the PNG size.
        internal const int CacheLimit = 20 * 1024 * 1024;
        private readonly LinkedList<Frame> recent = new LinkedList<Frame>();
        private bool disposed;
        internal int CachedBytes { get; private set; }
        internal int PeakBytes { get; private set; }
        internal int DecodeCount { get; private set; }
        internal int CachedFrames { get { return recent.Count; } }

        private void EnsureOpen()
        {
            if (disposed) throw new ObjectDisposedException("Art");
        }

        private void TrimTo(int limit)
        {
            if (limit < 0) throw new InvalidDataException("素材大小超出缓存上限");
            while (CachedBytes > limit)
            {
                Frame oldest = recent.Last.Value;
                recent.RemoveLast();
                CachedBytes -= oldest.Bytes;
                oldest.Release();
            }
        }

        private readonly CustomContent pack;
        private readonly Spec spec;
        private readonly Character[] actors = new Character[Keys.Length];
        private readonly Dictionary<string, Frame> items = new Dictionary<string, Frame>();

        private static string PoseName(string id)
        {
            int p = id.IndexOf('_'), n;
            return p > 0 && int.TryParse(id.Substring(0, p), out n) ? id.Substring(p + 1) : id;
        }

        private static bool InBounds(int start, int length, int side)
        {
            return start >= 0 && length > 0 && length <= side && start <= side - length;
        }

        // The built-in manifest is also the allowlist for all IDs and relative asset paths.
        private static bool ValidFrames(Frame[] frames, Frame[] original, int count)
        {
            if (frames == null || frames.Length != count || count > original.Length) return false;
            for (int i = 0; i < frames.Length; i++)
            {
                Frame f = frames[i], basis = original[i];
                int side = basis.canvas_w;
                if (f == null || f.id != basis.id || f.file != basis.file ||
                    f.canvas_w != side || f.canvas_h != side ||
                    !InBounds(f.bbox_x, f.bbox_w, side) || !InBounds(f.bbox_y, f.bbox_h, side) ||
                    !InBounds(f.hit_x, f.hit_w, side) || !InBounds(f.hit_y, f.hit_h, side) ||
                    !InBounds(f.anchor_x, 1, side) || !InBounds(f.bubble_anchor_x, 1, side) ||
                    !InBounds(f.bubble_anchor_y, 1, side)) return false;
                f.baked_cloud = basis.baked_cloud;
                if (basis.palm_y > 0 && (!f.Covers(f.palm_x, f.palm_y) ||
                    (f.palm_x < f.anchor_x) != (basis.palm_x < basis.anchor_x) || f.palm_x == f.anchor_x)) return false;
                if (basis.tip_y > 0)
                {
                    // A v0.2 manifest predates the labelled bottom point.
                    if (f.tip_y == 0 && f.tip_x == 0)
                    {
                        f.tip_x = f.bbox_x + f.bbox_w/2;
                        f.tip_y = f.bbox_y + f.bbox_h - 1;
                    }
                    if (f.tip_x < f.bbox_x || f.tip_x >= f.bbox_x + f.bbox_w ||
                        f.tip_y < f.bbox_y || f.tip_y >= f.bbox_y + f.bbox_h) return false;
                }
            }
            return true;
        }

        private static Manifest Skin(CustomContent pack)
        {
            var json = new JavaScriptSerializer { RecursionLimit = 16 };
            Manifest basis = json.Deserialize<Manifest>(Read("skin_manifest.json"));
            string text = pack.Text("skin_manifest.json");
            if (string.IsNullOrEmpty(text)) return basis;
            try
            {
                Manifest m = json.Deserialize<Manifest>(text);
                bool legacy = m != null && m.schema_version == "0.2";
                bool previous = m != null && m.schema_version == "0.4";
                if (m == null || (!legacy && !previous && m.schema_version != basis.schema_version) || m.canvas_spec == null ||
                    m.canvas_spec.character_canvas_px != basis.canvas_spec.character_canvas_px ||
                    m.canvas_spec.prop_canvas_px != basis.canvas_spec.prop_canvas_px ||
                    m.canvas_spec.character_baseline_y != basis.canvas_spec.character_baseline_y ||
                    m.canvas_spec.character_reference_height_px != basis.canvas_spec.character_reference_height_px ||
                    m.characters == null || m.characters.Count != Keys.Length || !ValidFrames(m.props, basis.props, legacy ? 6 : PropKeys.Length))
                    return basis;
                foreach (string key in Keys)
                {
                    Character actor;
                    if (!m.characters.TryGetValue(key, out actor) || actor == null ||
                        !Regex.IsMatch(actor.name ?? "", @"\A[\p{L}\p{Nd}]{1,3}\z") ||
                        !Regex.IsMatch(actor.accent_color ?? "", @"\A#[0-9a-fA-F]{6}\z") ||
                        !ValidFrames(actor.poses, basis.characters[key].poses, legacy ? 24 : previous ? 44 : PoseKeys.Length)) return basis;
                    foreach (Frame f in actor.poses)
                    {
                        var hit = new Rectangle(f.hit_x, f.hit_y, f.hit_w, f.hit_h);
                        if (f.bbox_y >= m.canvas_spec.character_baseline_y ||
                            !hit.IntersectsWith(new Rectangle(f.bbox_x, f.bbox_y, f.bbox_w, f.bbox_h))) return basis;
                    }
                    actor.fallbacks = basis.characters[key].fallbacks;
                }
                return m;
            }
            catch (Exception) { return basis; }
        }

        internal Art(CustomContent pack)
        {
            this.pack = pack;
            var m = Skin(pack);
            spec = m.canvas_spec;
            if (spec.character_reference_height_px <= 0) throw new InvalidDataException("素材基准高度无效");
            var available = new HashSet<string>(Assembly.GetExecutingAssembly().GetManifestResourceNames());
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i] = m.characters[Keys[i]];
                Names[i] = actor.name;
                Accent[i] = ColorTranslator.FromHtml(actor.accent_color);
                foreach (Frame f in actor.poses)
                    if (available.Contains(f.file)) actor.ByName.Add(PoseName(f.id), f);
                if (!actor.ByName.ContainsKey("idle"))
                    throw new InvalidDataException("缺少待机图 " + Keys[i]);
                // A full PNG-only v0.2 pack may omit skin_manifest.json.
                // Individual overrides still replace only the supplied frames.
                actor.KeepCustomStyle = actor.ByName["idle"].HasCustom(this) && actor.ByName["sit"].HasCustom(this);
            }
            foreach (Frame f in m.props)
                if (available.Contains(f.file)) items.Add(f.id, f);
        }

        internal string Resolve(int id, string pose)
        {
            Character a = actors[id];
            int index = Array.IndexOf(PoseKeys, pose);
            if (index >= 24)
            {
                Frame requested;
                if (a.ByName.TryGetValue(pose, out requested) &&
                    (!a.KeepCustomStyle || requested.HasCustom(this))) return pose;
                // A 44-frame skin already has two seated side glances. Use
                // its correct side rather than borrowing another skin or mirroring.
                if (index >= 44)
                    return Resolve(id, pose == "watch_right" ? "look_right" : "look_left");
                string neutral = pose == "pass_left" || pose == "pass_right" ? "idle" : "sit";
                if (neutral == "sit" && !a.ByName["sit"].HasCustom(this) && a.ByName["idle"].HasCustom(this)) return "idle";
                return neutral;
            }
            if (a.ByName.ContainsKey(pose)) return pose;
            string name;
            if (a.fallbacks != null && a.fallbacks.TryGetValue(pose, out name))
            {
                name = PoseName(name);
                if (a.ByName.ContainsKey(name)) return name;
            }
            return "idle";
        }

        private Frame Choose(int id, string pose)
        {
            var frames = actors[id].ByName;
            // A missing second eating frame must not alternate standing and sitting.
            if (pose == "eat_2" && !frames.ContainsKey(pose)) pose = "eat_1";
            if (pose == "work_2" && !frames.ContainsKey(pose)) pose = "work_1";
            return frames[Resolve(id, pose)];
        }

        internal float Height(int id, string pose, float h)
        {
            return (spec.character_baseline_y - Choose(id, pose).bbox_y) * h / spec.character_reference_height_px;
        }

        internal PointF BubbleAnchor(int id,string pose,float h)
        {
            var f=Choose(id,pose);
            float s=h/spec.character_reference_height_px;
            return new PointF((f.bubble_anchor_x-f.anchor_x)*s,(f.bubble_anchor_y-spec.character_baseline_y)*s);
        }

        internal RectangleF HitBounds(int id,string pose,float h)
        {
            var f=Choose(id,pose);
            float s=h/spec.character_reference_height_px;
            return new RectangleF((f.hit_x-f.anchor_x)*s-1,(f.hit_y-spec.character_baseline_y)*s-1,
                                  f.hit_w*s+2,f.hit_h*s+2);
        }

        internal bool CanShowCloud(int id, string pose)
        {
            if (id != 0 || Array.IndexOf(PoseKeys,pose) < 24 || Resolve(id,pose) != pose) return false;
            return !Choose(id,pose).baked_cloud;
        }

        // The old idle frame already includes the cloud. The two new throw
        // poses need a separate one, clear of the star at either palm.
        internal void PassCloud(Graphics g,int id,string pose,float x,float feet,float h)
        {
            if (id != 0 || !StarToss.Holding(pose) || !CanShowCloud(id,pose)) return;
            // Stay near the position in 01_idle. When the right hand rises,
            // give the star a little room without crossing its arc.
            bool right = pose == "pass_right";
            Prop(g,"prop_cloud_happy",x+(right?.50f:.39f)*h,feet-(right?.55f:.68f)*h,.19f*h);
        }

        internal PointF StarHand(int id, float x, float y, int height, bool right)
        {
            Frame f = Choose(id,right ? "pass_right" : "pass_left");
            Point p = f.palm_y > 0 ? new Point(f.palm_x,f.palm_y) : f.NeutralEdge(this,right);
            float s = (float)height / spec.character_reference_height_px;
            return new PointF(x + (p.X - f.anchor_x)*s, y + (p.Y - spec.character_baseline_y)*s);
        }

        internal PointF StarCenter(int id, float x, float y, int height, bool right, float size)
        {
            PointF p = StarHand(id,x,y,height,right);
            Frame star = items["prop_star_gold"];
            float s = size / Math.Max(star.bbox_w,star.bbox_h);
            return new PointF(p.X - (star.tip_x-star.bbox_x-.5f*star.bbox_w)*s,
                              p.Y - (star.tip_y-star.bbox_y-.5f*star.bbox_h)*s);
        }

        internal void Draw(Graphics g, int id, string pose, float x, float y, float h)
        {
            var frame = Choose(id, pose);
            float s = h / spec.character_reference_height_px;
            // All caller coordinates denote feet, including drag and sit.
            frame.Paint(this, g, x - frame.anchor_x * s, y - spec.character_baseline_y * s, s);
            if (actors[id].ByName.ContainsKey(pose)) return;
            if (pose == "work_1" || pose == "work_2" || pose == "rush_cheer")
            {
                if (pose != "work_2" || !actors[id].ByName.ContainsKey("work_1"))
                    Prop(g, "prop_laptop", x - .069f * h, y - .166f * h, .49f * h);
            }
            else if (pose == "eat_1" || pose == "eat_2")
            {
                if (!actors[id].ByName.ContainsKey("eat_1"))
                    Prop(g, "prop_bowl_rice", x - .033f * h, y - (pose == "eat_1" ? .24f : .26f) * h, .265f * h);
            }
        }

        internal void Prop(Graphics g, string key, float x, float y, float size)
        {
            Frame f;
            if (!items.TryGetValue(key, out f))
            {
                if (!key.StartsWith("prop_cloud_",StringComparison.Ordinal)) return;
                f = items[key == "prop_cloud_scared" ? "prop_cloud_panic" : "prop_cloud_spirit"];
            }
            float s = size / Math.Max(f.bbox_w, f.bbox_h);
            f.Paint(this, g, x - (f.bbox_x + .5f * f.bbox_w) * s, y - (f.bbox_y + .5f * f.bbox_h) * s, s);
        }

        internal void SelfTest()
        {
            using (var b = New(220, 220))
            using (var g = PenBoard(b))
            {
                for (int i = 0; i < actors.Length; i++)
                {
                    foreach(var key in PoseKeys)
                        if(!actors[i].ByName.ContainsKey(key))throw new InvalidDataException("缺少原始动作 "+Keys[i]+"/"+key);
                    if (actors[i].poses.Length != actors[i].ByName.Count || actors[i].ByName.Count!=PoseKeys.Length)
                        throw new InvalidDataException("角色素材与清单不一致 " + Keys[i]);
                    foreach (var pose in actors[i].ByName.Keys)
                    {
                        g.Clear(Color.Transparent);
                        Draw(g, i, pose, 110, 194, 156);
                        // Area check catches unintended physical-DPI scaling and hard clipping.
                        int opaque = 0;
                        for(int y=0;y<b.Height;y++) for(int x=0;x<b.Width;x++)
                            if(b.GetPixel(x,y).A>90)opaque++;
                        double target=actors[i].ByName[pose].opaque_pixels*Math.Pow(156.0/spec.character_reference_height_px,2);
                        if (target>0 && (opaque<target*.82||opaque>target*1.18))
                            throw new InvalidDataException("素材显示面积异常 "+Keys[i]+" "+pose+": "+opaque+" / "+target);
                        if (Height(i, pose, 156) < 50 || b.GetPixel(1, 1).A != 0)
                            throw new InvalidDataException("姿势尺寸异常 " + pose);
                    }
                    if(actors[i].fallbacks!=null) foreach (string pose in actors[i].fallbacks.Keys)
                    {
                        if (Resolve(i, pose) == "idle") throw new InvalidDataException("无可用替代姿势 " + pose);
                        Draw(g, i, pose, 110, 194, 156);
                    }
                }
                if(items.Count!=PropKeys.Length)throw new InvalidDataException("道具清单数量不符");
                foreach(var key in PropKeys){
                    if(!items.ContainsKey(key))throw new InvalidDataException("缺少道具 "+key);
                    g.Clear(Color.Transparent);
                    Prop(g,key,110,110,100);
                    int pixels=0;
                    for(int y=59;y<=161;y+=2)for(int x=59;x<=161;x+=2)
                        if(b.GetPixel(x,y).A>=128)pixels++;
                    if(pixels<50)throw new InvalidDataException("道具未能显示 "+key);
                }
            }
        }

        public void Dispose()
        {
            lock (recent)
            {
                disposed = true;
                TrimTo(0);
            }
        }
    }
}
