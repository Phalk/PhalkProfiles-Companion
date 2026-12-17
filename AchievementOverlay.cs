using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    static class AchievementGameIcon
    {
        public static int Tier(double? percentage) {
            if (percentage.HasValue && percentage.Value <= 10) return 3;
            if (percentage.HasValue && percentage.Value <= 30) return 2;
            return 1;
        }
        public static Color ColorFor(double? percentage, bool unlocked) {
            if (!unlocked) return Color.FromArgb(180, 180, 180);
            switch (Tier(percentage)) {
                case 3: return Color.FromArgb(255, 208, 83);
                case 2: return Color.FromArgb(200, 218, 232);
                default: return Color.FromArgb(218, 153, 101);
            }
        }
        static Bitmap FromPath(string path) {
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            try {
                string extension = Path.GetExtension(path);
                if (extension.Equals(".ico", StringComparison.OrdinalIgnoreCase)) {
                    using (var icon = new Icon(path, 128, 128)) return icon.ToBitmap();
                }
                if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)) {
                    using (var extracted = Icon.ExtractAssociatedIcon(path)) {
                        if (extracted == null) return null;
                        using (var icon = new Icon(extracted, new Size(128, 128))) return icon.ToBitmap();
                    }
                }
                using (var image = Image.FromFile(path)) return new Bitmap(image);
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is ExternalException || ex is OutOfMemoryException) { return null; }
        }
        public static Bitmap Load(Game game) {
            if (game != null) {
                var icon = FromPath(game.IconPath) ?? FromPath(game.Executable);
                if (icon != null) return icon;
                try {
                    if (Directory.Exists(game.Location)) {
                        var files = Directory.EnumerateFiles(game.Location, "*.exe").Take(100).Where(p => !new[] { "unins", "setup", "redist", "crash", "update" }.Any(x => Path.GetFileName(p).StartsWith(x, StringComparison.OrdinalIgnoreCase))).ToList();
                        foreach (var file in files.OrderByDescending(p => String.Equals(Path.GetFileNameWithoutExtension(p), game.Name, StringComparison.OrdinalIgnoreCase))) {
                            icon = FromPath(file); if (icon != null) return icon;
                        }
                    }
                } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return FromPath(Application.ExecutablePath) ?? SystemIcons.Application.ToBitmap();
        }
        public static Bitmap Tint(Image source, Color color, int size) {
            var output = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            float r = color.R / 255f, g = color.G / 255f, b = color.B / 255f;
            var matrix = new ColorMatrix(new[] {
                new[] { .299f*r, .299f*g, .299f*b, 0f, 0f },
                new[] { .587f*r, .587f*g, .587f*b, 0f, 0f },
                new[] { .114f*r, .114f*g, .114f*b, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
            using (var graphics = Graphics.FromImage(output))
            using (var attributes = new ImageAttributes()) {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                attributes.SetColorMatrix(matrix);
                float scale = Math.Min((float)size/source.Width, (float)size/source.Height);
                int w = Math.Max(1, (int)Math.Round(source.Width*scale)), h = Math.Max(1, (int)Math.Round(source.Height*scale));
                graphics.DrawImage(source, new Rectangle((size-w)/2,(size-h)/2,w,h),0,0,source.Width,source.Height,GraphicsUnit.Pixel,attributes);
            }
            return output;
        }
        public static Bitmap Resize(Image source, int size) {
            var output = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(output)) {
                graphics.Clear(Color.Transparent); graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = SmoothingMode.HighQuality; graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float scale = Math.Min((float)size / source.Width, (float)size / source.Height);
                int w = Math.Max(1, (int)Math.Round(source.Width * scale)), h = Math.Max(1, (int)Math.Round(source.Height * scale));
                graphics.DrawImage(source, new Rectangle((size - w) / 2, (size - h) / 2, w, h));
            }
            return output;
        }
    }

    // A separate, non-activating window works without the Explorer notification area.
    sealed class AchievementOverlay : Form
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        static SoundPlayer sound;
        readonly string game, achievement;
        readonly Bitmap gameIcon;
        readonly Color achievementColor;
        readonly bool isNotice;
        readonly bool compactNotice;
        readonly string noticeTitle, noticeMessage;
        readonly Action noticeAction;
        int remaining;
        readonly Timer lifetime = new Timer { Interval = 6000 };
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x00000080; if (noticeAction == null) p.ExStyle |= 0x00000020; return p; }
        }
        public AchievementOverlay(string game, string achievement, Bitmap icon = null, double? percentage = null)
        {
            this.game = game ?? ""; this.achievement = achievement ?? "";
            achievementColor = AchievementGameIcon.ColorFor(percentage, true);
            if (icon != null) using (icon) gameIcon = AchievementGameIcon.Resize(icon, 72);
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; ClientSize = new Size(440, 124);
            BackColor = Color.FromArgb(250, 252, 251); DoubleBuffered = true;
            var foreground = GetForegroundWindow();
            var area = (foreground == IntPtr.Zero ? Screen.PrimaryScreen : Screen.FromHandle(foreground)).Bounds;
            Location = new Point(area.Right - Width - 28, area.Bottom - Height - 36);
            lifetime.Tick += CloseAfterLifetime; lifetime.Start();
        }
        public AchievementOverlay(string title, string message, int timeout, Action action, bool compact = false) : this("", "")
        {
            isNotice = true; compactNotice = compact; noticeTitle = title ?? ""; noticeMessage = message ?? ""; noticeAction = action;
            remaining = Math.Max(1000, timeout); lifetime.Stop(); lifetime.Tick -= CloseAfterLifetime; lifetime.Interval = 50;
            lifetime.Tick += FadeNotice; lifetime.Start();
            if (action != null) { Cursor = Cursors.Hand; Click += delegate { Close(); action(); }; }
            var area = Screen.FromPoint(Location).Bounds;
            int width = compactNotice ? 420 : 440, messageHeight;
            using (var messageFont = new Font("Segoe UI", 9)) messageHeight = TextRenderer.MeasureText(noticeMessage, messageFont, new Size(width - 40, 500), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
            int height = compactNotice ? Math.Max(68, 8 + 20 + 4 + messageHeight + 10) : 13 + 22 + 5 + messageHeight + (action == null ? 14 : 52);
            height = Math.Min(height, Math.Max(110, area.Height - 40));
            ClientSize = new Size(width, height);
            Location = new Point(area.Right - Width - 28, area.Bottom - Height - 36);
        }
        void CloseAfterLifetime(object sender, EventArgs e) { Close(); }
        void FadeNotice(object sender, EventArgs e)
        {
            remaining -= lifetime.Interval;
            if (remaining <= 0) Close();
            else if (remaining < 800) Opacity = remaining / 800.0;
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (isNotice) return;
            try {
                if (sound == null) {
                    var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PhalkProfiles.Achievement.wav");
                    if (stream != null) { sound = new SoundPlayer(stream); sound.Load(); }
                }
                if (sound != null) sound.Play();
            } catch (Exception ex) when (ex is System.IO.IOException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var border = new Pen(Color.FromArgb(199, 203, 200))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using (var accent = new SolidBrush(isNotice ? Color.FromArgb(231, 0, 20) : achievementColor)) {
                g.FillRectangle(accent, 0, 0, 4, Height);
            }
            using (var iconFont = new Font("Segoe UI Symbol", 22, FontStyle.Regular))
            using (var titleFont = new Font("Segoe UI", 9, FontStyle.Bold))
            using (var nameFont = new Font("Segoe UI", 12, FontStyle.Bold))
            using (var gameFont = new Font("Segoe UI", 9)) {
                if (isNotice) {
                    if (compactNotice) {
                        TextRenderer.DrawText(g, noticeTitle, titleFont, new Rectangle(17, 9, Width - 32, 20), Color.FromArgb(201, 0, 17), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                        TextRenderer.DrawText(g, noticeMessage, gameFont, new Rectangle(17, 32, Width - 32, Height - 40), Color.FromArgb(48, 58, 52), TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                        return;
                    }
                    TextRenderer.DrawText(g, noticeTitle, titleFont, new Rectangle(20, 13, Width - 40, 22), Color.FromArgb(201, 0, 17), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                    int messageBottom = noticeAction == null ? Height - 12 : Height - 50;
                    TextRenderer.DrawText(g, noticeMessage, gameFont, new Rectangle(20, 40, Width - 40, Math.Max(20, messageBottom - 40)), Color.FromArgb(48, 58, 52), TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                    if (noticeAction != null) {
                        int buttonTop = Height - 40;
                        using (var button = new SolidBrush(Color.FromArgb(231, 0, 20))) g.FillRectangle(button, 20, buttonTop, 210, 28);
                        using (var buttonFont = new Font("Segoe UI", 9, FontStyle.Bold)) TextRenderer.DrawText(g, Localization.T("Revisar saves e continuar →"), buttonFont, new Rectangle(27, buttonTop + 1, 196, 26), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                    }
                    return;
                }
                if (gameIcon != null) g.DrawImageUnscaled(gameIcon, 18, 26);
                else TextRenderer.DrawText(g, "★", iconFont, new Rectangle(18, 26, 72, 72), achievementColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Localization.T("Conquista desbloqueada!"), titleFont, new Rectangle(104, 17, Width - 122, 22), Color.FromArgb(201, 0, 17), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, achievement, nameFont, new Rectangle(104, 43, Width - 122, 30), Color.FromArgb(48, 58, 52), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, game, gameFont, new Rectangle(104, 80, Width - 122, 23), Color.FromArgb(102, 115, 108), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) { lifetime.Dispose(); if (gameIcon != null) gameIcon.Dispose(); } base.Dispose(disposing); }
    }
}
