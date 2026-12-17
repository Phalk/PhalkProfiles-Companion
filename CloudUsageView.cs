using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    sealed class CloudUsageView : Panel
    {
        readonly SaveManager manager;
        readonly Label detail = new Label { AutoSize = false, ForeColor = AppTheme.Muted, Height = 23 };
        readonly ProgressBar progress = new ProgressBar { Minimum = 0, Maximum = 1000, Height = 8, Style = ProgressBarStyle.Continuous };
        readonly Button refresh;
        bool loading, refreshPending;
        public CloudUsageView(SaveManager manager)
        {
            this.manager = manager; Height = 87; Dock = DockStyle.Top; Padding = new Padding(18, 8, 18, 8); BackColor = AppTheme.Surface; Tag = "save-card";
            var title = AppTheme.Label("Armazenamento Phalk Cloud", 10, AppTheme.Text, true); title.Location = new Point(18, 7);
            detail.Location = new Point(18, 34); detail.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; detail.Width = 470;
            progress.Location = new Point(18, 62); progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; progress.Width = 470;
            refresh = AppTheme.Button(Localization.Format("Atualizar armazenamento", "Refresh storage")); refresh.Click += async delegate { await RefreshUsage(); };
            Controls.Add(title); Controls.Add(detail); Controls.Add(progress);
            manager.CloudChanged += OnCloudChanged;
            Disposed += delegate { manager.CloudChanged -= OnCloudChanged; };
            Resize += delegate { detail.Width = Math.Max(80, Width - 36); progress.Width = Math.Max(80, Width - 36); };
            detail.Text = Localization.T("Carregando armazenamento...");
            ShownOnce();
        }
        public Button RefreshButton { get { return refresh; } }
        async void ShownOnce() { await RefreshUsage(); }
        void OnCloudChanged(object sender, EventArgs args) { if (!IsDisposed && IsHandleCreated) try { BeginInvoke((MethodInvoker)(async delegate { await RefreshUsage(); })); } catch (InvalidOperationException) { } }
        public async Task RefreshUsage()
        {
            if (IsDisposed) return;
            if (loading) { refreshPending = true; return; }
            if (!manager.CloudAccountAvailable) { detail.Text = Localization.T("Configure sua conta para consultar o armazenamento."); progress.Value = 0; return; }
            loading = true; refresh.Enabled = false; detail.Text = Localization.T("Consultando armazenamento...");
            try {
                var usage = await Task.Run(delegate { return manager.CloudUsage(); });
                if (IsDisposed) return;
                detail.Text = Localization.Format("{0:N2} MB usados de {1:N2} MB  •  {2:N2} MB livres  •  {3} backup(s)", "{0:N2} MB used of {1:N2} MB  •  {2:N2} MB free  •  {3} backup(s)", usage.UsedBytes / 1048576.0, usage.LimitBytes / 1048576.0, usage.AvailableBytes / 1048576.0, usage.SaveCount);
                progress.Value = (int)Math.Max(0, Math.Min(1000, 1000.0 * usage.UsedBytes / usage.LimitBytes));
            } catch (Exception ex) {
                if (!IsDisposed) { detail.Text = Localization.T("Não foi possível consultar o armazenamento. Clique em Atualizar."); progress.Value = 0; new ToolTip().SetToolTip(detail, ex.Message); }
            } finally { loading = false; if (!IsDisposed) { refresh.Enabled = true; if (refreshPending) { refreshPending = false; await RefreshUsage(); } } }
        }
    }
}
