using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Nest
{
    internal sealed class Balloon : Layer
    {
        private int speaker, maxWidth, lastX, lastY, lastTip;
        readonly Art art;
        private string words, sticker;
        int PaddingWidth {get{return U(sticker==null?78:111);}}
        private float zoom;
        private Size layout;
        private bool tailUp, dirty;
        private Bitmap image;

        internal Balloon(Art art) { this.art=art; Ghost = true; }

        internal void Say(int id, string message, float scale, string prop)
        {
            speaker = id;
            sticker = prop;
            words = message ?? "";
            zoom = Math.Max(.65f, scale);
            dirty = true;
        }

        private int U(float n) { return (int)Math.Round(n * zoom); }
        private static int Clamp(int v, int a, int b) { return Math.Max(a, Math.Min(v, b)); }

        private void Measure(int available)
        {
            maxWidth = available;
            using (var scratch = Art.New(1, 1))
            using (var g = Art.PenBoard(scratch))
            using (var font = new Font("Microsoft YaHei UI", 14 * zoom, GraphicsUnit.Pixel))
            {
                // Inner left inset + name tag + gap + right inset + shadow.
                int limit = Math.Max(1, Math.Min(U(244), available - PaddingWidth));
                int width = Math.Min(limit, (int)Math.Ceiling(g.MeasureString(words, font).Width) + U(2));
                int height = (int)Math.Ceiling(g.MeasureString(words, font, Math.Max(1, width)).Height);
                layout = new Size(Math.Min(available, width + PaddingWidth), Math.Max(height, U(24)) + U(30));
            }
        }

        internal void Follow(int centerX, int topY, int feetY, Rectangle area)
        {
            if (words == null || area.Width < 1 || area.Height < 1) return;
            int available = Math.Max(1, area.Width - U(8));
            if (dirty || available != maxWidth) { Measure(available); dirty = true; }
            int w = layout.Width, h = layout.Height;
            int x = Clamp(centerX - w / 2, area.Left + U(4), area.Right - w - U(4));
            int above = topY - h - U(2), below = feetY + U(2);
            bool up = above < area.Top && (area.Bottom - below) > (topY - area.Top);
            int y = Clamp(up ? below : above, area.Top, area.Bottom - h);
            int tip = Clamp(centerX - x, U(30), w - U(30));
            if (dirty || up != tailUp || Math.Abs(tip - lastTip) >= U(3))
            {
                tailUp = up;
                lastTip = tip;
                Render();
            }
            else if (Visible && x == lastX && y == lastY) return;
            Present(image, x, y);
            if (!Visible) Show();
            lastX = x;
            lastY = y;
            dirty = false;
        }

        private GraphicsPath Outline(RectangleF box)
        {
            var path = new GraphicsPath();
            float d = Math.Min(26 * zoom, Math.Min(box.Width, box.Height));
            float x = box.Left, y = box.Top, r = box.Right, b = box.Bottom, s = 7 * zoom;
            path.AddArc(x, y, d, d, 180, 90);
            if (tailUp) path.AddLines(new [] {
                new PointF(lastTip - s, y), new PointF(lastTip, y - s), new PointF(lastTip + s, y) });
            path.AddArc(r - d, y, d, d, 270, 90);
            path.AddArc(r - d, b - d, d, d, 0, 90);
            if (!tailUp) path.AddLines(new [] {
                new PointF(lastTip + s, b), new PointF(lastTip, b + s), new PointF(lastTip - s, b) });
            path.AddArc(x, b - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void Render()
        {
            if (image == null || image.Size != layout)
            {
                if (image != null) image.Dispose();
                image = Art.New(layout.Width, layout.Height);
            }
            Color accent = Art.Accent[speaker];
            var body = new RectangleF(U(5), U(tailUp ? 11 : 4), Math.Max(1, layout.Width - U(10)), layout.Height - U(17));
            var label = new RectangleF(U(13), body.Y + (body.Height - U(23)) / 2f, U(43), U(23));
            var line = new RectangleF(PaddingWidth-U(15), body.Y, Math.Max(1, layout.Width-PaddingWidth), body.Height);
            using (var g = Art.PenBoard(image))
            using (var shape = Outline(body))
            using (var stroke = new Pen(Color.FromArgb(112, accent), zoom) { LineJoin = LineJoin.Round })
            using (var shade = new SolidBrush(Color.FromArgb(28, 48, 39, 78)))
            using (var badge = Art.Round(label, U(20)))
            using (var tint = new SolidBrush(Color.FromArgb(30, accent)))
            using (var ink = new SolidBrush(Color.FromArgb(45, 42, 67)))
            using (var font = new Font("Microsoft YaHei UI", 14 * zoom, GraphicsUnit.Pixel))
            using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center })
            {
                g.Clear(Color.Transparent);
                g.TranslateTransform(0, 2 * zoom);
                g.FillPath(shade, shape);
                g.ResetTransform();
                g.FillPath(Brushes.White, shape);
                g.DrawPath(stroke, shape);
                g.FillPath(tint, badge);
                Art.Word(g, Art.Names[speaker], 12.5f * zoom, accent, label, true);
                if(sticker!=null)art.Prop(g,sticker,U(76),body.Y+body.Height/2f,U(28));
                g.DrawString(words, font, ink, line, fmt);
            }
        }

        internal Rectangle OnDesktop {get{return new Rectangle(PointToScreen(Point.Empty),layout);}}
        internal void DrawPreview(Graphics g, Point origin){var at=PointToScreen(Point.Empty);g.DrawImageUnscaled(image,at.X-origin.X,at.Y-origin.Y);}

        protected override void Dispose(bool disposing)
        {
            if (disposing && image != null) { image.Dispose(); image = null; }
            base.Dispose(disposing);
        }
    }
}
