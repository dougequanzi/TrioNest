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
    internal sealed class Art : IDisposable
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
            "eat_1","eat_2","pass_star","talk","confused","pout_shy","laugh_big","focus_quiet","signature_idle"
        };
        internal static readonly string[] PropKeys = {
            "prop_star_gold","prop_bowl_rice","prop_cloud_spirit","prop_cloud_panic","prop_laptop","prop_question"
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

        // These property names mirror assets_v2/skin_manifest.json (v0.2).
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

            internal readonly Dictionary<string, Frame> ByName = new Dictionary<string, Frame>();
        }

        private sealed class Frame : IDisposable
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

            private Bitmap image;
            private Rectangle extent;

            // Decode only on first use. Keep a cropped, premultiplied copy, with
            // padding for bicubic interpolation. The resource stream can then close.
            private void Load(CustomContent pack)
            {
                byte[] png = pack.Png(file, canvas_w);
                if (png != null)
                {
                    try
                    {
                        using (var stream = new MemoryStream(png, false)) Decode(stream);
                        if (HasInk()) return;
                        Dispose();
                    }
                    catch (Exception) { Dispose(); } // Invalid PNGs may also cause GDI+ OutOfMemoryException.
                }
                using (var stream = Asset(file)) Decode(stream);
            }

            // An invisible custom idle sprite would make it impossible to grab the pet.
            private bool HasInk()
            {
                var area = Rectangle.Intersect(extent, new Rectangle(hit_x, hit_y, hit_w, hit_h));
                for (int y = area.Top; y < area.Bottom; y += 2)
                    for (int x = area.Left; x < area.Right; x += 2)
                        if (image.GetPixel(x - extent.X, y - extent.Y).A >= 128) return true;
                return false;
            }

            private void Decode(Stream stream)
            {
                using (var src = new Bitmap(stream))
                {
                    extent = new Rectangle(bbox_x, bbox_y, bbox_w, bbox_h);
                    if (extent.IsEmpty || extent.Width <= 0 || extent.Height <= 0 ||
                        !new Rectangle(Point.Empty, src.Size).Contains(extent))
                        throw new InvalidDataException("素材范围无效 " + file);
                    extent.Inflate(4, 4);
                    extent.Intersect(new Rectangle(Point.Empty, src.Size));
                    image = New(extent.Width, extent.Height);
                    using (var g = Graphics.FromImage(image))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        // Explicit pixel rectangles avoid implicit 96 -> 144 DPI scaling on WinForms.
                        g.DrawImage(src, new Rectangle(-extent.X,-extent.Y,src.Width,src.Height),
                            0,0,src.Width,src.Height,GraphicsUnit.Pixel);
                    }
                }
            }

            internal void Paint(CustomContent pack, Graphics g, float left, float top, float scale)
            {
                if (image == null) Load(pack);
                g.DrawImage(image, new RectangleF(left + extent.X * scale, top + extent.Y * scale,
                    extent.Width * scale, extent.Height * scale), new RectangleF(0, 0, extent.Width, extent.Height), GraphicsUnit.Pixel);
            }

            public void Dispose()
            {
                if (image != null) { image.Dispose(); image = null; }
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
        private static bool ValidFrames(Frame[] frames, Frame[] original)
        {
            if (frames == null || frames.Length != original.Length) return false;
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
                if (m == null || m.schema_version != basis.schema_version || m.canvas_spec == null ||
                    m.canvas_spec.character_canvas_px != basis.canvas_spec.character_canvas_px ||
                    m.canvas_spec.prop_canvas_px != basis.canvas_spec.prop_canvas_px ||
                    m.canvas_spec.character_baseline_y != basis.canvas_spec.character_baseline_y ||
                    m.canvas_spec.character_reference_height_px != basis.canvas_spec.character_reference_height_px ||
                    m.characters == null || m.characters.Count != Keys.Length || !ValidFrames(m.props, basis.props))
                    return basis;
                foreach (string key in Keys)
                {
                    Character actor;
                    if (!m.characters.TryGetValue(key, out actor) || actor == null ||
                        !Regex.IsMatch(actor.name ?? "", @"\A[\p{L}\p{Nd}]{1,3}\z") ||
                        !Regex.IsMatch(actor.accent_color ?? "", @"\A#[0-9a-fA-F]{6}\z") ||
                        !ValidFrames(actor.poses, basis.characters[key].poses)) return basis;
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
            }
            foreach (Frame f in m.props)
                if (available.Contains(f.file)) items.Add(f.id, f);
        }

        internal string Resolve(int id, string pose)
        {
            Character a = actors[id];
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

        // Centres of the painted glints above the three palms in 18_pass_star.png.
        static readonly Point[] glints = { new Point(124,169), new Point(135,265), new Point(101,228) };
        internal PointF StarHand(int id, float x, float y, int height, bool right)
        {
            float s = (float)height / spec.character_reference_height_px;
            float offset = (glints[id].X - Choose(id, "pass_star").anchor_x) * s;
            return new PointF(x + (right ? -offset : offset), y + (glints[id].Y - spec.character_baseline_y) * s);
        }

        internal void Draw(Graphics g, int id, string pose, float x, float y, float h, bool right=false)
        {
            var frame = Choose(id, pose);
            float s = h / spec.character_reference_height_px;
            // All caller coordinates denote feet, including drag and sit. Their
            // special manifest anchors describe the grab point and seat, not feet.
            if (right)
            {
                var saved = g.Save();
                g.TranslateTransform(x, y);
                g.ScaleTransform(-1, 1);
                frame.Paint(pack, g, -frame.anchor_x * s, -spec.character_baseline_y * s, s);
                g.Restore(saved);
            }
            else frame.Paint(pack, g, x - frame.anchor_x * s, y - spec.character_baseline_y * s, s);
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
            if (!items.TryGetValue(key, out f)) return;
            float s = size / Math.Max(f.bbox_w, f.bbox_h);
            f.Paint(pack, g, x - (f.bbox_x + .5f * f.bbox_w) * s, y - (f.bbox_y + .5f * f.bbox_h) * s, s);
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
            foreach (Character a in actors) foreach (Frame f in a.poses) f.Dispose();
            foreach (Frame f in items.Values) f.Dispose();
        }
    }
}
