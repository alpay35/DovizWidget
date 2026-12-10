using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DovizWidget.Models;
using Forms = System.Windows.Forms;

namespace DovizWidget.Services
{
    public class WallpaperService
    {
        private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

        private const int SPI_GETDESKWALLPAPER = 0x0073;
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;
        private const int ENUM_CURRENT_SETTINGS = -1;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        private readonly string _appDataDir;
        private bool _useSlotA = true;

        public WallpaperService(string appDataDir)
        {
            _appDataDir = appDataDir;
            Directory.CreateDirectory(_appDataDir);
        }

        public string GetCurrentWindowsWallpaperPath()
        {
            var sb = new StringBuilder(260);
            if (SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0))
            {
                return sb.ToString().TrimEnd('\0');
            }
            return string.Empty;
        }

        public bool IsGeneratedWallpaperPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                string full = Path.GetFullPath(path);
                string dir = Path.GetFullPath(_appDataDir);
                return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase) &&
                       (full.EndsWith("wallpaper_a.png", StringComparison.OrdinalIgnoreCase) ||
                        full.EndsWith("wallpaper_b.png", StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return false;
            }
        }

        public void CaptureOriginalWallpaperIfNeeded(WallpaperSettings ws)
        {
            if (ws == null) return;
            string current = GetCurrentWindowsWallpaperPath();
            if (string.IsNullOrWhiteSpace(current) || IsGeneratedWallpaperPath(current) || !File.Exists(current))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(ws.OriginalWallpaperPath) || IsGeneratedWallpaperPath(ws.OriginalWallpaperPath))
            {
                ws.OriginalWallpaperPath = current;
            }

            if (string.IsNullOrWhiteSpace(ws.OriginalBackupFile) || !File.Exists(ws.OriginalBackupFile))
            {
                try
                {
                    string ext = Path.GetExtension(current);
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".jpg";
                    string backupPath = Path.Combine(_appDataDir, "original_wallpaper_backup" + ext);
                    File.Copy(current, backupPath, true);
                    ws.OriginalBackupFile = backupPath;
                }
                catch
                {
                    // Non-fatal if copy fails
                }
            }
        }

        public bool RestoreOriginalWallpaper(WallpaperSettings ws)
        {
            if (ws == null) return false;
            string target = null;

            if (!string.IsNullOrWhiteSpace(ws.OriginalWallpaperPath) &&
                !IsGeneratedWallpaperPath(ws.OriginalWallpaperPath) &&
                !ws.OriginalWallpaperPath.EndsWith("TranscodedWallpaper", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(ws.OriginalWallpaperPath))
            {
                target = ws.OriginalWallpaperPath;
            }
            else if (!string.IsNullOrWhiteSpace(ws.OriginalBackupFile) && File.Exists(ws.OriginalBackupFile))
            {
                target = ws.OriginalBackupFile;
            }
            else if (!string.IsNullOrWhiteSpace(ws.OriginalWallpaperPath) &&
                     !IsGeneratedWallpaperPath(ws.OriginalWallpaperPath) &&
                     File.Exists(ws.OriginalWallpaperPath))
            {
                target = ws.OriginalWallpaperPath;
            }

            if (string.IsNullOrWhiteSpace(target)) return false;

            return SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, target, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        public bool ApplyWallpaper(MarketSnapshot snapshot, WallpaperSettings ws, out string error)
        {
            error = null;
            if (ws == null)
            {
                error = "Duvar kağıdı ayarları bulunamadı.";
                return false;
            }

            try
            {
                CaptureOriginalWallpaperIfNeeded(ws);

                int physW, physH;
                Rectangle safeArea;
                GetPhysicalScreenGeometry(out physW, out physH, out safeArea);

                string outPath = Path.Combine(_appDataDir, _useSlotA ? "wallpaper_a.png" : "wallpaper_b.png");
                _useSlotA = !_useSlotA;

                using (var bmp = RenderWallpaperBitmap(snapshot, ws, physW, physH, safeArea))
                {
                    bmp.Save(outPath, ImageFormat.Png);
                }

                bool ok = SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, outPath, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
                if (!ok)
                {
                    error = "Windows duvar kağıdı API çağrısı başarısız oldu.";
                }
                return ok;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public void RenderToFile(MarketSnapshot snapshot, WallpaperSettings ws, string targetPath, int width, int height)
        {
            var safe = new Rectangle(0, 0, width, Math.Max(100, height - 48));
            using (var bmp = RenderWallpaperBitmap(snapshot, ws, width, height, safe))
            {
                bmp.Save(targetPath, ImageFormat.Png);
            }
        }

        public BitmapSource RenderPreviewImage(MarketSnapshot snapshot, WallpaperSettings ws, int previewW, int previewH)
        {
            int physW, physH;
            Rectangle safeArea;
            GetPhysicalScreenGeometry(out physW, out physH, out safeArea);

            // Render at proportional resolution for crisp preview
            int renderW = Math.Max(640, previewW * 2);
            int renderH = (int)Math.Round(renderW * ((double)physH / Math.Max(1, physW)));
            Rectangle scaledSafe = new Rectangle(
                (int)Math.Round(renderW * ((double)safeArea.X / physW)),
                (int)Math.Round(renderH * ((double)safeArea.Y / physH)),
                (int)Math.Round(renderW * ((double)safeArea.Width / physW)),
                (int)Math.Round(renderH * ((double)safeArea.Height / physH)));

            using (var bmp = RenderWallpaperBitmap(snapshot, ws, renderW, renderH, scaledSafe))
            {
                IntPtr hBitmap = bmp.GetHbitmap();
                try
                {
                    return Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(previewW, previewH));
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
        }

        private Bitmap RenderWallpaperBitmap(MarketSnapshot snapshot, WallpaperSettings ws, int width, int height, Rectangle safeArea)
        {
            ws.Normalize();
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // 1. Background
                DrawBackground(g, ws, width, height);

                // 2. Overlay Card
                DrawOverlayCard(g, snapshot, ws, width, height, safeArea);
            }

            return bmp;
        }

        private void DrawBackground(Graphics g, WallpaperSettings ws, int width, int height)
        {
            string imgPath = null;
            if (string.Equals(ws.BackgroundMode, "CustomImage", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(ws.CustomImagePath) && File.Exists(ws.CustomImagePath))
                    imgPath = ws.CustomImagePath;
            }
            else if (string.Equals(ws.BackgroundMode, "CurrentWallpaper", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(ws.OriginalBackupFile) && File.Exists(ws.OriginalBackupFile))
                    imgPath = ws.OriginalBackupFile;
                else if (!string.IsNullOrWhiteSpace(ws.OriginalWallpaperPath) &&
                         !IsGeneratedWallpaperPath(ws.OriginalWallpaperPath) &&
                         File.Exists(ws.OriginalWallpaperPath))
                    imgPath = ws.OriginalWallpaperPath;
                else
                {
                    string cur = GetCurrentWindowsWallpaperPath();
                    if (!string.IsNullOrWhiteSpace(cur) && !IsGeneratedWallpaperPath(cur) && File.Exists(cur))
                        imgPath = cur;
                }
            }

            if (!string.IsNullOrWhiteSpace(imgPath))
            {
                try
                {
                    using (var src = Image.FromFile(imgPath))
                    {
                        DrawImageCover(g, src, width, height);
                        return;
                    }
                }
                catch
                {
                    // Fallback to dark gradient if source image cannot be decoded
                }
            }

            // Sleek dark finance theme background
            using (var bgBrush = new LinearGradientBrush(
                new Rectangle(0, 0, width, height),
                Color.FromArgb(255, 10, 15, 28),
                Color.FromArgb(255, 17, 24, 39),
                35f))
            {
                g.FillRectangle(bgBrush, 0, 0, width, height);
            }

            // Subtle ambient glow circles
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(-width / 6, -height / 5, width * 2 / 3, height * 2 / 3);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(42, 56, 189, 248);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, 56, 189, 248) };
                    g.FillPath(pgb, gp);
                }
            }
            using (var gp2 = new GraphicsPath())
            {
                gp2.AddEllipse(width / 2, height / 3, width * 2 / 3, height * 2 / 3);
                using (var pgb2 = new PathGradientBrush(gp2))
                {
                    pgb2.CenterColor = Color.FromArgb(30, 245, 158, 11);
                    pgb2.SurroundColors = new[] { Color.FromArgb(0, 245, 158, 11) };
                    g.FillPath(pgb2, gp2);
                }
            }
        }

        private static void DrawImageCover(Graphics g, Image img, int targetW, int targetH)
        {
            double scale = Math.Max((double)targetW / img.Width, (double)targetH / img.Height);
            float drawW = (float)(img.Width * scale);
            float drawH = (float)(img.Height * scale);
            float x = (targetW - drawW) / 2f;
            float y = (targetH - drawH) / 2f;
            g.DrawImage(img, x, y, drawW, drawH);
        }

        private void DrawOverlayCard(Graphics g, MarketSnapshot snapshot, WallpaperSettings ws, int width, int height, Rectangle safeArea)
        {
            var assets = GetEnabledAssets(ws);
            var rows = GetEnabledSources(ws);
            var newsList = (ws.ShowNews && snapshot != null && snapshot.News != null)
                ? snapshot.News.Take(ws.NewsCount).ToList()
                : new List<NewsItem>();

            float u = (float)((height / 1080.0) * (ws.ScalePercent / 100.0));
            if (u < 0.35f) u = 0.35f;

            bool hasHero = assets.Count > 0;
            bool hasTable = rows.Count > 0 && assets.Count > 0;
            bool hasNews = ws.ShowNews && newsList.Count > 0;

            float baseW = assets.Count >= 3 ? 520f : (assets.Count == 2 ? 440f : (hasNews ? 450f : 380f));
            float cardW = Math.Min(safeArea.Width - 20f * u, baseW * u);
            float pad = 16f * u;

            // Compute exact dynamic height
            float headerH = 26f * u;
            float heroH = 0f;
            if (hasHero)
            {
                heroH = 66f * u;
                if (ws.ShowBidAsk) heroH += 16f * u;
                if (ws.ShowDayRange) heroH += 26f * u;
                heroH += 10f * u;
            }

            float tableHeaderH = hasTable ? 22f * u : 0f;
            float rowH = ws.ShowBidAsk ? 30f * u : 23f * u;
            float tableH = hasTable ? (tableHeaderH + rows.Count * rowH + 10f * u) : 0f;

            float newsHeaderH = hasNews ? 22f * u : 0f;
            float newsRowH = 22f * u;
            float newsGap = (hasNews && (hasHero || hasTable)) ? 8f * u : 0f;
            float newsH = hasNews ? (newsGap + newsHeaderH + newsList.Count * newsRowH + 8f * u) : 0f;

            float emptyH = (!hasHero && !hasTable && !hasNews) ? 44f * u : 0f;

            float cardH = pad * 2 + headerH + heroH + tableH + newsH + emptyH;
            if (cardH > safeArea.Height - 16f * u)
            {
                float shrink = (safeArea.Height - 16f * u) / cardH;
                u *= shrink;
                cardW *= shrink;
                pad *= shrink;
                headerH *= shrink;
                heroH *= shrink;
                tableHeaderH *= shrink;
                rowH *= shrink;
                tableH *= shrink;
                newsHeaderH *= shrink;
                newsRowH *= shrink;
                newsGap *= shrink;
                newsH *= shrink;
                emptyH *= shrink;
                cardH = pad * 2 + headerH + heroH + tableH + newsH + emptyH;
            }

            float margin = 20f * u;
            float availX = Math.Max(0f, safeArea.Width - 2f * margin - cardW);
            float availY = Math.Max(0f, safeArea.Height - 2f * margin - cardH);

            float cardX = safeArea.Left + margin + availX * (float)(ws.PositionXPercent / 100.0);
            float cardY = safeArea.Top + margin + availY * (float)(ws.PositionYPercent / 100.0);

            int bgAlpha = (int)Math.Round(255.0 * (ws.PanelOpacityPercent / 100.0));
            bgAlpha = Math.Max(40, Math.Min(250, bgAlpha));

            var cardRect = new RectangleF(cardX, cardY, cardW, cardH);

            // Soft drop shadow
            using (var shadowPath = CreateRoundedRectF(new RectangleF(cardX + 2f * u, cardY + 5f * u, cardW, cardH), 16f * u))
            using (var shadowBrush = new SolidBrush(Color.FromArgb(Math.Min(130, bgAlpha / 2), 0, 0, 0)))
            {
                g.FillPath(shadowBrush, shadowPath);
            }

            // Glass card background + subtle border
            using (var cardPath = CreateRoundedRectF(cardRect, 15f * u))
            using (var cardBrush = new SolidBrush(Color.FromArgb(bgAlpha, 13, 18, 30)))
            using (var borderPen = new Pen(Color.FromArgb(Math.Min(140, bgAlpha), 148, 163, 184), Math.Max(1f, 1.1f * u)))
            {
                g.FillPath(cardBrush, cardPath);
                g.DrawPath(borderPen, cardPath);
            }

            float curY = cardY + pad;
            float innerW = cardW - pad * 2f;
            float innerX = cardX + pad;

            // Header
            DrawCardHeader(g, snapshot, ws, innerX, curY, innerW, u);
            curY += headerH;

            if (!hasHero && !hasTable && !hasNews)
            {
                using (var f = new Font("Segoe UI", 11f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(Color.FromArgb(200, 148, 163, 184)))
                {
                    g.DrawString("Ayarlar sekmesinden en az bir varlık, kaynak veya haber seçin.", f, br, innerX, curY + 8f * u);
                }
                return;
            }

            // Hero Cards
            if (hasHero)
            {
                float gap = 8f * u;
                float boxW = (innerW - gap * (assets.Count - 1)) / assets.Count;
                float boxH = heroH - 10f * u;

                for (int i = 0; i < assets.Count; i++)
                {
                    float bx = innerX + i * (boxW + gap);
                    DrawHeroBox(g, snapshot, ws, assets[i], bx, curY, boxW, boxH, u, bgAlpha);
                }
                curY += heroH;
            }

            // Sources Table
            if (hasTable)
            {
                DrawSourcesTable(g, snapshot, ws, assets, rows, innerX, curY, innerW, tableHeaderH, rowH, u, bgAlpha);
                curY += tableH;
            }

            // Google Breaking News Box
            if (hasNews)
            {
                curY += newsGap;
                DrawNewsBox(g, ws, newsList, innerX, curY, innerW, newsHeaderH, newsRowH, u, bgAlpha);
            }
        }

        private void DrawCardHeader(Graphics g, MarketSnapshot snapshot, WallpaperSettings ws, float x, float y, float w, float u)
        {
            using (var dotBrush = new SolidBrush(Color.FromArgb(255, 16, 185, 129)))
            {
                float d = 7f * u;
                g.FillEllipse(dotBrush, x, y + 5f * u, d, d);
            }

            using (var titleFont = new Font("Segoe UI", 12f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var titleBrush = new SolidBrush(Color.FromArgb(245, 241, 245, 249)))
            {
                g.DrawString("CANLI DÖVİZ & ALTIN", titleFont, titleBrush, x + 13f * u, y);
            }

            if (ws.ShowTimestamp)
            {
                string ts = snapshot != null
                    ? snapshot.FetchedAt.ToString("dd.MM.yyyy HH:mm")
                    : DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                using (var tsFont = new Font("Segoe UI", 10.5f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
                using (var tsBrush = new SolidBrush(Color.FromArgb(200, 148, 163, 184)))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Far };
                    g.DrawString(ts, tsFont, tsBrush, new RectangleF(x, y + 1f * u, w, 18f * u), sf);
                }
            }
        }

        private void DrawHeroBox(Graphics g, MarketSnapshot snapshot, WallpaperSettings ws, AssetType asset, float x, float y, float w, float h, float u, int bgAlpha)
        {
            Color accent = GetAssetAccent(asset);
            var boxRect = new RectangleF(x, y, w, h);
            int boxAlpha = Math.Min(235, bgAlpha + 15);

            using (var path = CreateRoundedRectF(boxRect, 10f * u))
            using (var bg = new SolidBrush(Color.FromArgb(boxAlpha, 22, 30, 48)))
            using (var pen = new Pen(Color.FromArgb(130, accent.R, accent.G, accent.B), Math.Max(1f, 1.1f * u)))
            {
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }

            MarketQuote q = PickPrimaryQuoteForHero(snapshot, ws, asset);
            float px = x + 9f * u;
            float py = y + 7f * u;
            float pw = w - 18f * u;

            // Asset label
            string label = asset == AssetType.USD ? "USD / TL" : (asset == AssetType.EUR ? "EUR / TL" : "GRAM ALTIN");
            using (var lblFont = new Font("Segoe UI", 10f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblBrush = new SolidBrush(accent))
            {
                g.DrawString(label, lblFont, lblBrush, px, py);
            }

            // Change badge
            if (ws.ShowChangePercent && q != null && q.ChangePercent.HasValue)
            {
                decimal pct = q.ChangePercent.Value;
                Color c = pct > 0m ? Color.FromArgb(255, 16, 185, 129) : (pct < 0m ? Color.FromArgb(255, 244, 63, 94) : Color.FromArgb(255, 148, 163, 184));
                string arrow = pct > 0m ? "▲ " : (pct < 0m ? "▼ " : "");
                string txt = string.Format(TrCulture, "{0}%{1:N2}", arrow, pct);

                using (var badgeFont = new Font("Segoe UI", 9.5f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
                using (var badgeBrush = new SolidBrush(c))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Far };
                    g.DrawString(txt, badgeFont, badgeBrush, new RectangleF(px, py, pw, 15f * u), sf);
                }
            }

            // Main price
            string priceStr = (q != null && q.IsAvailable)
                ? FormatPrice(q.DisplayPrice, asset) + " ₺"
                : "--,-- ₺";

            using (var priceFont = new Font("Segoe UI", 17.5f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var priceBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252)))
            {
                g.DrawString(priceStr, priceFont, priceBrush, px, py + 17f * u);
            }

            float nextY = py + 41f * u;

            // Bid / Ask
            if (ws.ShowBidAsk)
            {
                string ba = (q != null && q.IsAvailable)
                    ? string.Format(TrCulture, "A: {0} / S: {1}", FormatPrice(q.Buy, asset), FormatPrice(q.Sell, asset))
                    : "A: -- / S: --";
                using (var baFont = new Font("Segoe UI", 9.2f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
                using (var baBrush = new SolidBrush(Color.FromArgb(215, 148, 163, 184)))
                {
                    g.DrawString(ba, baFont, baBrush, px, nextY);
                }
                nextY += 15f * u;
            }

            // Day Range Bar
            if (ws.ShowDayRange)
            {
                float barY = nextY + 3f * u;
                float barH = Math.Max(3f, 4.5f * u);
                var barRect = new RectangleF(px, barY, pw, barH);
                using (var barPath = CreateRoundedRectF(barRect, barH / 2f))
                using (var grad = new LinearGradientBrush(barRect, Color.FromArgb(220, 244, 63, 94), Color.FromArgb(220, 16, 185, 129), 0f))
                {
                    g.FillPath(grad, barPath);
                }

                double prog = (q != null && q.IsAvailable) ? q.RangeProgress : 0.5;
                float dotD = Math.Max(5f, 7.5f * u);
                float dotX = px + (float)prog * (pw - dotD);
                float dotY = barY + (barH - dotD) / 2f;
                using (var dotBrush = new SolidBrush(Color.White))
                using (var dotPen = new Pen(Color.FromArgb(255, 15, 23, 42), Math.Max(1f, 1.2f * u)))
                {
                    g.FillEllipse(dotBrush, dotX, dotY, dotD, dotD);
                    g.DrawEllipse(dotPen, dotX, dotY, dotD, dotD);
                }

                string minTxt = (q != null && q.DayLow.HasValue) ? FormatPrice(q.DayLow.Value, asset) : "--";
                string maxTxt = (q != null && q.DayHigh.HasValue) ? FormatPrice(q.DayHigh.Value, asset) : "--";
                using (var rFont = new Font("Segoe UI", 8.5f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
                using (var minBr = new SolidBrush(Color.FromArgb(220, 248, 113, 113)))
                using (var maxBr = new SolidBrush(Color.FromArgb(220, 52, 211, 153)))
                {
                    g.DrawString(minTxt, rFont, minBr, px, barY + barH + 2f * u);
                    var sfR = new StringFormat { Alignment = StringAlignment.Far };
                    g.DrawString(maxTxt, rFont, maxBr, new RectangleF(px, barY + barH + 2f * u, pw, 12f * u), sfR);
                }
            }
        }

        private void DrawSourcesTable(
            Graphics g,
            MarketSnapshot snapshot,
            WallpaperSettings ws,
            List<AssetType> assets,
            List<string> sourceIds,
            float x,
            float y,
            float w,
            float headerH,
            float rowH,
            float u,
            int bgAlpha)
        {
            float tblH = headerH + sourceIds.Count * rowH + 8f * u;
            using (var tblPath = CreateRoundedRectF(new RectangleF(x, y, w, tblH), 10f * u))
            using (var tblBrush = new SolidBrush(Color.FromArgb(Math.Min(230, bgAlpha), 17, 24, 39)))
            using (var tblPen = new Pen(Color.FromArgb(75, 148, 163, 184), Math.Max(1f, 0.8f * u)))
            {
                g.FillPath(tblBrush, tblPath);
                g.DrawPath(tblPen, tblPath);
            }

            float padX = 10f * u;
            float colNameW = w * 0.28f;
            float colDataW = (w - padX * 2f - colNameW) / assets.Count;
            float curY = y + 5f * u;

            using (var headFont = new Font("Segoe UI", 9.2f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var headBrush = new SolidBrush(Color.FromArgb(210, 148, 163, 184)))
            {
                g.DrawString("KAYNAK", headFont, headBrush, x + padX, curY);
                var sfRight = new StringFormat { Alignment = StringAlignment.Far };
                for (int i = 0; i < assets.Count; i++)
                {
                    string hLabel = assets[i] == AssetType.USD ? "USD" : (assets[i] == AssetType.EUR ? "EUR" : "GRAM ALTIN");
                    float cx = x + padX + colNameW + i * colDataW;
                    g.DrawString(hLabel, headFont, headBrush, new RectangleF(cx, curY, colDataW, headerH), sfRight);
                }
            }

            curY += headerH - 2f * u;

            using (var nameFont = new Font("Segoe UI", 10.5f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
            using (var valFont = new Font("Segoe UI", 10.2f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var subFont = new Font("Segoe UI", 8.5f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
            using (var divPen = new Pen(Color.FromArgb(35, 148, 163, 184), 1f))
            {
                var sfRight = new StringFormat { Alignment = StringAlignment.Far };

                for (int r = 0; r < sourceIds.Count; r++)
                {
                    string sid = sourceIds[r];
                    if (r > 0)
                    {
                        g.DrawLine(divPen, x + padX, curY, x + w - padX, curY);
                    }

                    string displayName = GetSourceDisplayName(sid);
                    Color tagColor = GetSourceAccent(sid);

                    using (var tagBrush = new SolidBrush(tagColor))
                    {
                        g.FillRectangle(tagBrush, x + padX, curY + 5f * u, 3f * u, 12f * u);
                    }
                    using (var nameBrush = new SolidBrush(Color.FromArgb(245, 226, 232, 240)))
                    {
                        g.DrawString(displayName, nameFont, nameBrush, x + padX + 7f * u, curY + 4f * u);
                    }

                    for (int c = 0; c < assets.Count; c++)
                    {
                        AssetType asset = assets[c];
                        MarketQuote q = FindQuote(snapshot, sid, asset);
                        float cx = x + padX + colNameW + c * colDataW;

                        if (q != null && q.IsAvailable)
                        {
                            string mainVal = FormatPrice(q.Sell > 0m ? q.Sell : q.DisplayPrice, asset);
                            if (ws.ShowChangePercent && q.ChangePercent.HasValue)
                            {
                                decimal pct = q.ChangePercent.Value;
                                string pctStr = string.Format(TrCulture, " ({0}{1:N2}%)", pct > 0m ? "+" : "", pct);
                                Color pctColor = pct > 0m ? Color.FromArgb(255, 52, 211, 153) : (pct < 0m ? Color.FromArgb(255, 251, 113, 133) : Color.FromArgb(255, 148, 163, 184));

                                // Draw price + change cleanly right-aligned
                                string fullLine = mainVal + pctStr;
                                float pctWidth = g.MeasureString(pctStr, subFont).Width;
                                using (var valBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252)))
                                using (var pctBrush = new SolidBrush(pctColor))
                                {
                                    g.DrawString(mainVal, valFont, valBrush, new RectangleF(cx, curY + 3f * u, Math.Max(10f, colDataW - pctWidth + 2f * u), 16f * u), sfRight);
                                    g.DrawString(pctStr, subFont, pctBrush, new RectangleF(cx, curY + 4.5f * u, colDataW, 15f * u), sfRight);
                                }
                            }
                            else
                            {
                                using (var valBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252)))
                                {
                                    g.DrawString(mainVal, valFont, valBrush, new RectangleF(cx, curY + 3f * u, colDataW, 16f * u), sfRight);
                                }
                            }

                            if (ws.ShowBidAsk)
                            {
                                string baLine = string.Format(TrCulture, "A: {0}  S: {1}", FormatPrice(q.Buy, asset), FormatPrice(q.Sell, asset));
                                using (var baBrush = new SolidBrush(Color.FromArgb(190, 148, 163, 184)))
                                {
                                    g.DrawString(baLine, subFont, baBrush, new RectangleF(cx, curY + 16.5f * u, colDataW, 13f * u), sfRight);
                                }
                            }
                        }
                        else
                        {
                            using (var naBrush = new SolidBrush(Color.FromArgb(130, 100, 116, 139)))
                            {
                                g.DrawString("—", valFont, naBrush, new RectangleF(cx, curY + 3f * u, colDataW, 16f * u), sfRight);
                            }
                        }
                    }

                    curY += rowH;
                }
            }
        }

        private void DrawNewsBox(
            Graphics g,
            WallpaperSettings ws,
            List<NewsItem> newsList,
            float x,
            float y,
            float w,
            float headerH,
            float rowH,
            float u,
            int bgAlpha)
        {
            float boxH = headerH + newsList.Count * rowH + 8f * u;
            using (var boxPath = CreateRoundedRectF(new RectangleF(x, y, w, boxH), 10f * u))
            using (var boxBrush = new SolidBrush(Color.FromArgb(Math.Min(230, bgAlpha), 17, 24, 39)))
            using (var boxPen = new Pen(Color.FromArgb(75, 148, 163, 184), Math.Max(1f, 0.8f * u)))
            {
                g.FillPath(boxBrush, boxPath);
                g.DrawPath(boxPen, boxPath);
            }

            float padX = 10f * u;
            float curY = y + 5f * u;
            string headTitle = NewsService.GetCategoryDisplayTitle(ws.NewsCategory);

            using (var headFont = new Font("Segoe UI", 9.2f * u, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (var headBrush = new SolidBrush(Color.FromArgb(240, 245, 158, 11)))
            {
                g.DrawString(headTitle, headFont, headBrush, x + padX, curY);
            }

            curY += headerH - 2f * u;

            using (var titleFont = new Font("Segoe UI", 10f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
            using (var metaFont = new Font("Segoe UI", 8.8f * u, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
            using (var titleBrush = new SolidBrush(Color.FromArgb(245, 226, 232, 240)))
            using (var metaBrush = new SolidBrush(Color.FromArgb(190, 148, 163, 184)))
            using (var divPen = new Pen(Color.FromArgb(30, 148, 163, 184), 1f))
            {
                var sfEllipsis = new StringFormat
                {
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = StringFormatFlags.NoWrap
                };
                var sfRight = new StringFormat
                {
                    Alignment = StringAlignment.Far,
                    FormatFlags = StringFormatFlags.NoWrap
                };

                for (int i = 0; i < newsList.Count; i++)
                {
                    var item = newsList[i];
                    if (i > 0)
                    {
                        g.DrawLine(divPen, x + padX, curY, x + w - padX, curY);
                    }

                    Color dotColor = i == 0
                        ? Color.FromArgb(255, 245, 158, 11)
                        : Color.FromArgb(255, 56, 189, 248);
                    float dotD = 5f * u;
                    using (var dotBrush = new SolidBrush(dotColor))
                    {
                        g.FillEllipse(dotBrush, x + padX, curY + (rowH - dotD) / 2f, dotD, dotD);
                    }

                    string meta = item.Source + " · " + item.TimeLabel;
                    float metaW = Math.Min(w * 0.34f, g.MeasureString(meta, metaFont).Width + 8f * u);
                    float titleX = x + padX + dotD + 7f * u;
                    float titleW = Math.Max(40f * u, w - padX * 2f - dotD - 7f * u - metaW - 6f * u);

                    g.DrawString(item.Title, titleFont, titleBrush, new RectangleF(titleX, curY + 3f * u, titleW, rowH - 2f * u), sfEllipsis);
                    g.DrawString(meta, metaFont, metaBrush, new RectangleF(x + w - padX - metaW, curY + 4f * u, metaW, rowH - 2f * u), sfRight);

                    curY += rowH;
                }
            }
        }

        private static List<AssetType> GetEnabledAssets(WallpaperSettings ws)
        {
            var list = new List<AssetType>();
            if (ws.ShowUsd) list.Add(AssetType.USD);
            if (ws.ShowEur) list.Add(AssetType.EUR);
            if (ws.ShowAltin) list.Add(AssetType.ALTIN);
            return list;
        }

        private static List<string> GetEnabledSources(WallpaperSettings ws)
        {
            var list = new List<string>();
            if (ws.ShowSerbest) list.Add("serbest");
            if (ws.ShowKapalicarsi) list.Add("kapalicarsi");
            if (ws.ShowTcmb) list.Add("tcmb");
            if (ws.ShowBanks && ws.EnabledBankIds != null)
            {
                foreach (var b in MarketDataService.DefaultBanks)
                {
                    if (ws.EnabledBankIds.Contains(b.Id))
                        list.Add(b.Id);
                }
            }
            return list;
        }

        private static MarketQuote PickPrimaryQuoteForHero(MarketSnapshot snapshot, WallpaperSettings ws, AssetType asset)
        {
            if (snapshot == null) return null;
            if (ws.ShowSerbest)
            {
                var q = FindQuote(snapshot, "serbest", asset);
                if (q != null && q.IsAvailable) return q;
            }
            if (ws.ShowKapalicarsi)
            {
                var q = FindQuote(snapshot, "kapalicarsi", asset);
                if (q != null && q.IsAvailable) return q;
            }
            if (ws.ShowTcmb)
            {
                var q = FindQuote(snapshot, "tcmb", asset);
                if (q != null && q.IsAvailable) return q;
            }
            return FindQuote(snapshot, "serbest", asset);
        }

        private static MarketQuote FindQuote(MarketSnapshot snapshot, string sourceId, AssetType asset)
        {
            if (snapshot == null || snapshot.Quotes == null) return null;
            return snapshot.Quotes.FirstOrDefault(q =>
                string.Equals(q.SourceId, sourceId, StringComparison.OrdinalIgnoreCase) && q.Asset == asset);
        }

        private static void GetPhysicalScreenGeometry(out int physW, out int physH, out Rectangle safeArea)
        {
            physW = Forms.Screen.PrimaryScreen.Bounds.Width;
            physH = Forms.Screen.PrimaryScreen.Bounds.Height;

            try
            {
                var dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmPelsWidth > 0 && dm.dmPelsHeight > 0)
                {
                    physW = dm.dmPelsWidth;
                    physH = dm.dmPelsHeight;
                }
            }
            catch
            {
                // Fallback to logical bounds
            }

            Rectangle bounds = Forms.Screen.PrimaryScreen.Bounds;
            Rectangle wa = Forms.Screen.PrimaryScreen.WorkingArea;
            if (bounds.Width > 0 && bounds.Height > 0)
            {
                int sl = (int)Math.Round(physW * ((double)(wa.Left - bounds.Left) / bounds.Width));
                int st = (int)Math.Round(physH * ((double)(wa.Top - bounds.Top) / bounds.Height));
                int sw = (int)Math.Round(physW * ((double)wa.Width / bounds.Width));
                int sh = (int)Math.Round(physH * ((double)wa.Height / bounds.Height));
                safeArea = new Rectangle(sl, st, sw, sh);
            }
            else
            {
                safeArea = new Rectangle(0, 0, physW, physH);
            }
        }

        private static GraphicsPath CreateRoundedRectF(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color GetAssetAccent(AssetType asset)
        {
            switch (asset)
            {
                case AssetType.USD: return Color.FromArgb(255, 56, 189, 248);
                case AssetType.EUR: return Color.FromArgb(255, 129, 140, 248);
                case AssetType.ALTIN: return Color.FromArgb(255, 245, 158, 11);
                default: return Color.FromArgb(255, 56, 189, 248);
            }
        }

        private static Color GetSourceAccent(string sourceId)
        {
            if (sourceId == "serbest") return Color.FromArgb(255, 56, 189, 248);
            if (sourceId == "kapalicarsi") return Color.FromArgb(255, 245, 158, 11);
            if (sourceId == "tcmb") return Color.FromArgb(255, 192, 132, 252);
            return Color.FromArgb(255, 16, 185, 129);
        }

        private static string GetSourceDisplayName(string sourceId)
        {
            if (sourceId == "serbest") return "Serbest Piyasa";
            if (sourceId == "kapalicarsi") return "Kapalıçarşı";
            if (sourceId == "tcmb") return "TCMB";
            foreach (var b in MarketDataService.DefaultBanks)
            {
                if (b.Id == sourceId) return b.DisplayName;
            }
            return sourceId;
        }

        private static string FormatPrice(decimal val, AssetType asset)
        {
            return asset == AssetType.ALTIN
                ? val.ToString("N2", TrCulture)
                : val.ToString("N4", TrCulture);
        }
    }
}
