using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DovizWidget.UI
{
    public static class IconHelper
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateTrayIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                using (var bgBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Rectangle(0, 0, 32, 32),
                    System.Drawing.Color.FromArgb(255, 17, 24, 39),
                    System.Drawing.Color.FromArgb(255, 15, 23, 42),
                    45f))
                using (var path = CreateRoundedRect(new Rectangle(1, 1, 30, 30), 7))
                {
                    g.FillPath(bgBrush, path);
                    using (var borderPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(180, 245, 158, 11), 1.6f))
                    {
                        g.DrawPath(borderPen, path);
                    }
                }

                // Draw stylized gold/cyan currency emblem
                using (var font = new Font("Segoe UI", 13f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
                using (var textBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 251, 191, 36)))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("₺$", font, textBrush, new RectangleF(1, 2, 30, 28), sf);
                }

                // Small green live dot at top right
                using (var dotBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 16, 185, 129)))
                {
                    g.FillEllipse(dotBrush, 22, 4, 6, 6);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public static ImageSource CreateWpfWindowIcon()
        {
            using (Icon icon = CreateTrayIcon())
            {
                return Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
