using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    // A separate, non-activating window works without the Explorer notification area.
    sealed class AchievementOverlay : Form
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        static SoundPlayer sound;
        readonly string game, achievement;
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
        public AchievementOverlay(string game, string achievement)
        {
            this.game = game ?? ""; this.achievement = achievement ?? "";
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; ClientSize = new Size(400, 112);
            BackColor = Color.FromArgb(20, 28, 39); DoubleBuffered = true;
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
            if (compactNotice) ClientSize = new Size(400, 68);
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
            base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = new Pen(Color.FromArgb(66, 87, 100))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using (var accent = new SolidBrush(Color.FromArgb(104, 220, 194))) {
                g.FillRectangle(accent, 0, 0, 4, Height);
                if (!compactNotice) using (var circle = new SolidBrush(Color.FromArgb(35, 73, 72))) g.FillEllipse(circle, 19, 29, 52, 52);
            }
            using (var iconFont = new Font("Segoe UI Symbol", 22, FontStyle.Regular))
            using (var titleFont = new Font("Segoe UI", 9, FontStyle.Bold))
            using (var nameFont = new Font("Segoe UI", 12, FontStyle.Bold))
            using (var gameFont = new Font("Segoe UI", 9)) {
                if (isNotice) {
                    if (compactNotice) {
                        TextRenderer.DrawText(g, noticeTitle, titleFont, new Rectangle(17, 9, Width - 32, 20), Color.FromArgb(104, 220, 194), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                        TextRenderer.DrawText(g, noticeMessage, gameFont, new Rectangle(17, 32, Width - 32, 28), Color.FromArgb(240, 245, 249), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                        return;
                    }
                    TextRenderer.DrawText(g, "●", titleFont, new Rectangle(19, 29, 52, 52), Color.FromArgb(104, 220, 194), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    TextRenderer.DrawText(g, noticeTitle, titleFont, new Rectangle(84, 13, 300, 22), Color.FromArgb(104, 220, 194), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                    TextRenderer.DrawText(g, noticeMessage, gameFont, new Rectangle(84, 37, 300, 62), Color.FromArgb(240, 245, 249), TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                    return;
                }
                TextRenderer.DrawText(g, "★", iconFont, new Rectangle(19, 29, 52, 52), Color.FromArgb(104, 220, 194), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Localization.T("Conquista desbloqueada!"), titleFont, new Rectangle(84, 14, 300, 22), Color.FromArgb(104, 220, 194), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, achievement, nameFont, new Rectangle(84, 38, 300, 27), Color.FromArgb(240, 245, 249), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, game, gameFont, new Rectangle(84, 70, 300, 23), Color.FromArgb(160, 175, 190), TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) lifetime.Dispose(); base.Dispose(disposing); }
    }
}
