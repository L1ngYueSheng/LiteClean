using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LiteClean
{
    internal static class IconFactory
    {
        public static Icon GetWindowIcon()
        {
            int size = Math.Max(32, Math.Min(64, SystemInformation.IconSize.Width));
            return CreateAppIcon(size);
        }

        public static Icon GetTrayIcon()
        {
            int size = Math.Max(16, Math.Min(32, SystemInformation.SmallIconSize.Width));
            return CreateAppIcon(size);
        }

        public static Icon CreateAppIcon(int size)
        {
            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);

                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(16, 148, 128),
                    Color.FromArgb(14, 108, 178),
                    45f))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.24f))
                {
                    g.FillPath(bgBrush, path);
                }

                // Draw clean sparkle / sweep emblem
                float cx = size * 0.50f;
                float cy = size * 0.50f;
                float rOuter = size * 0.28f;
                float rInner = size * 0.09f;

                PointF[] star = new PointF[]
                {
                    new PointF(cx, cy - rOuter),
                    new PointF(cx + rInner, cy - rInner),
                    new PointF(cx + rOuter, cy),
                    new PointF(cx + rInner, cy + rInner),
                    new PointF(cx, cy + rOuter),
                    new PointF(cx - rInner, cy + rInner),
                    new PointF(cx - rOuter, cy),
                    new PointF(cx - rInner, cy - rInner)
                };

                using (SolidBrush whiteBrush = new SolidBrush(Color.White))
                {
                    g.FillPolygon(whiteBrush, star);
                    float dotR = size * 0.06f;
                    g.FillEllipse(whiteBrush, size * 0.69f - dotR, size * 0.26f - dotR, dotR * 2f, dotR * 2f);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
