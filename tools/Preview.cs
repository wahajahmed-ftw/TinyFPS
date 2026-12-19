using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace TinyFPS
{
    // Renders the README images with the app's real overlay drawing code.
    // Usage: Preview.exe <output folder>
    static class Preview
    {
        static readonly Color Good = Color.FromArgb(120, 230, 120);
        static readonly Color Ok = Color.FromArgb(245, 205, 80);
        static readonly Color Bad = Color.FromArgb(245, 95, 85);
        static readonly Color Label = Color.FromArgb(205, 208, 214);

        static int Main(string[] args)
        {
            string outDir = args.Length > 0 ? args[0] : ".";
            using (var overlay = new OverlayWindow())
            {
                Hero(overlay, System.IO.Path.Combine(outDir, "hero.png"));
                Variants(overlay, System.IO.Path.Combine(outDir, "variants.png"));
            }
            return 0;
        }

        static List<Seg> Badge(string fps, Color c, params string[] extras)
        {
            var list = new List<Seg> { new Seg(fps, c, true), new Seg("FPS", Label, false) };
            foreach (string e in extras) list.Add(new Seg(e, Label, false));
            return list;
        }

        // A stylised screen (abstract dusk scene, no real game) with the badge in its top-right corner.
        static void Hero(OverlayWindow overlay, string path)
        {
            const int W = 1600, H = 640;
            const float scale = 2f;
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);

                var screen = new Rectangle(0, 0, W, H);
                using (GraphicsPath frame = Rounded(screen, 28))
                {
                    g.SetClip(frame);
                    using (var sky = new LinearGradientBrush(screen, Color.FromArgb(28, 34, 66), Color.FromArgb(214, 112, 84), 90f))
                    {
                        var blend = new ColorBlend
                        {
                            Colors = new[] { Color.FromArgb(22, 26, 52), Color.FromArgb(70, 52, 104), Color.FromArgb(196, 98, 92), Color.FromArgb(240, 168, 104) },
                            Positions = new[] { 0f, 0.45f, 0.8f, 1f }
                        };
                        sky.InterpolationColors = blend;
                        g.FillRectangle(sky, screen);
                    }
                    using (var sun = new SolidBrush(Color.FromArgb(90, 255, 214, 150)))
                        g.FillEllipse(sun, 1010, 380, 260, 260);
                    Ridge(g, W, H, 0.62f, 90, Color.FromArgb(58, 40, 78), 1);
                    Ridge(g, W, H, 0.74f, 70, Color.FromArgb(38, 27, 56), 2);
                    Ridge(g, W, H, 0.86f, 50, Color.FromArgb(20, 15, 32), 3);
                    g.ResetClip();
                }

                using (Bitmap badge = overlay.Draw(Badge("144", Good), 15 * scale, scale, 140))
                    g.DrawImage(badge, W - (int)(10 * scale) - badge.Width - 16, (int)(10 * scale) + 16);

                bmp.Save(path, ImageFormat.Png);
            }
        }

        static void Ridge(Graphics g, int w, int h, float baseY, float amp, Color color, int seed)
        {
            var pts = new List<PointF> { new PointF(0, h) };
            var rnd = new Random(seed * 7919);
            for (int x = 0; x <= w; x += 40)
            {
                double y = h * baseY - amp * (0.55 * Math.Sin(x / 210.0 + seed) + 0.3 * Math.Sin(x / 83.0 + seed * 2)) - rnd.NextDouble() * amp * 0.25;
                pts.Add(new PointF(x, (float)y));
            }
            pts.Add(new PointF(w, h));
            using (var b = new SolidBrush(color)) g.FillPolygon(b, pts.ToArray());
        }

        // The three colours plus the optional extras, on a neutral strip.
        static void Variants(OverlayWindow overlay, string path)
        {
            const float scale = 2f;
            var badges = new List<Bitmap>
            {
                overlay.Draw(Badge("144", Good), 15 * scale, scale, 140),
                overlay.Draw(Badge("45", Ok), 15 * scale, scale, 140),
                overlay.Draw(Badge("24", Bad), 15 * scale, scale, 140),
                overlay.Draw(Badge("144", Good, "6.9 ms", "1% 98"), 15 * scale, scale, 140),
            };
            try
            {
                const int gap = 36, pad = 40;
                int w = pad * 2 - gap, h = 0;
                foreach (Bitmap b in badges) { w += b.Width + gap; h = Math.Max(h, b.Height); }
                h += pad * 2;
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (GraphicsPath p = Rounded(new Rectangle(0, 0, w, h), 24))
                    using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(58, 64, 78), Color.FromArgb(92, 100, 118), 0f))
                        g.FillPath(bg, p);
                    int x = pad;
                    foreach (Bitmap b in badges)
                    {
                        g.DrawImage(b, x, (h - b.Height) / 2);
                        x += b.Width + gap;
                    }
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            finally { foreach (Bitmap b in badges) b.Dispose(); }
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
