using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TinyFPS
{
    class Seg
    {
        public string Text;
        public Color Color;
        public bool Big;
        public Seg(string text, Color color, bool big) { Text = text; Color = color; Big = big; }
    }

    // A borderless, always-on-top, click-through window drawn with per-pixel transparency.
    class OverlayWindow : Form
    {
        public event Action HotkeyPressed;

        bool shown;
        string lastKey;
        FontFamily family;

        public OverlayWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "TinyFPS";
            try { family = new FontFamily("Segoe UI Semibold"); }
            catch (ArgumentException) { family = new FontFamily("Segoe UI"); }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW
                              | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                if (HotkeyPressed != null) HotkeyPressed();
                return;
            }
            if (m.Msg == Native.WM_NCHITTEST)
            {
                m.Result = new IntPtr(Native.HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        public void HideOverlay()
        {
            if (!shown) return;
            Native.ShowWindow(Handle, Native.SW_HIDE);
            shown = false;
            lastKey = null;
        }

        public void ShowOverlay(List<Seg> segs, Rectangle anchor, Config cfg, float scale)
        {
            var keyParts = new List<string>();
            foreach (Seg s in segs) keyParts.Add(s.Text + "|" + s.Color.ToArgb());
            string key = string.Join(";", keyParts) + "@" + anchor + "/" + scale + "/" + cfg.Corner + "/" + cfg.Margin
                         + "/" + cfg.FontSize + "/" + cfg.BackgroundOpacity;

            // Redraw only when something changed; otherwise just keep it on top.
            if (key != lastKey || !shown)
            {
                using (Bitmap bmp = Draw(segs, cfg.FontSize * scale, scale, cfg.BackgroundOpacity))
                {
                    int margin = (int)Math.Round(cfg.Margin * scale);
                    bool right = cfg.Corner.EndsWith("right");
                    bool top = cfg.Corner.StartsWith("top");
                    int x = right ? anchor.Right - margin - bmp.Width : anchor.Left + margin;
                    int y = top ? anchor.Top + margin : anchor.Bottom - margin - bmp.Height;
                    SetBitmap(bmp, x, y);
                }
                lastKey = key;
            }
            if (!shown)
            {
                Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
                shown = true;
            }
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        internal Bitmap Draw(List<Seg> segs, float bigPx, float scale, int bgAlpha)
        {
            float smallPx = bigPx * 0.68f;
            const FontStyle style = FontStyle.Regular;
            float emHeight = family.GetEmHeight(style);
            float ascentRatio = family.GetCellAscent(style) / emHeight;
            const float capRatio = 0.70f; // Segoe UI cap/digit height as a share of the font size

            using (var big = new Font(family, bigPx, style, GraphicsUnit.Pixel))
            using (var small = new Font(family, smallPx, style, GraphicsUnit.Pixel))
            using (var measureBmp = new Bitmap(1, 1))
            using (Graphics mg = Graphics.FromImage(measureBmp))
            {
                mg.TextRenderingHint = TextRenderingHint.AntiAlias;
                StringFormat fmt = StringFormat.GenericTypographic;

                var widths = new float[segs.Count];
                float textWidth = 0;
                for (int i = 0; i < segs.Count; i++)
                {
                    widths[i] = mg.MeasureString(segs[i].Text, segs[i].Big ? big : small, PointF.Empty, fmt).Width;
                    textWidth += widths[i];
                    if (i > 0) textWidth += Gap(segs, i, scale);
                }

                float padX = 7 * scale, padY = 5 * scale;
                float capHeight = bigPx * capRatio;
                int w = (int)Math.Ceiling(textWidth + padX * 2);
                int h = (int)Math.Ceiling(capHeight + padY * 2);
                float baseline = padY + capHeight;

                var bmp = new Bitmap(Math.Max(w, 1), Math.Max(h, 1), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;

                    if (bgAlpha > 0)
                    {
                        using (GraphicsPath path = RoundedRect(new RectangleF(0, 0, w - 1, h - 1), 5 * scale))
                        using (var brush = new SolidBrush(Color.FromArgb(bgAlpha, 12, 14, 18)))
                            g.FillPath(brush, path);
                    }

                    float x = padX;
                    float shadow = Math.Max(1f, scale);
                    for (int i = 0; i < segs.Count; i++)
                    {
                        if (i > 0) x += Gap(segs, i, scale);
                        Font font = segs[i].Big ? big : small;
                        float y = baseline - font.Size * ascentRatio;
                        using (var sb = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                            g.DrawString(segs[i].Text, font, sb, x + shadow, y + shadow, fmt);
                        using (var tb = new SolidBrush(segs[i].Color))
                            g.DrawString(segs[i].Text, font, tb, x, y, fmt);
                        x += widths[i];
                    }
                }
                return bmp;
            }
        }

        static float Gap(List<Seg> segs, int i, float scale)
        {
            return (segs[i - 1].Big ? 3 : 7) * scale;
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        void SetBitmap(Bitmap bmp, int x, int y)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBitmap);
                var size = new Native.SIZE(bmp.Width, bmp.Height);
                var src = new Native.POINT(0, 0);
                var dst = new Native.POINT(x, y);
                var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBitmap != IntPtr.Zero)
                {
                    Native.SelectObject(memDc, old);
                    Native.DeleteObject(hBitmap);
                }
                Native.DeleteDC(memDc);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && family != null) family.Dispose();
            base.Dispose(disposing);
        }
    }
}
