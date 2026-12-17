using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using PlayniteCloudSaves;

namespace PhalkProfilesStandalone
{
    sealed class BackupDestinationView : UserControl
    {
        readonly SaveManager manager;
        readonly ListBox destinations = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 50 };
        readonly Panel localPanel = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface };
        readonly Panel ftpPanel = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface };
        readonly Panel cloudPanel = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface };
        readonly TextBox localPath = new TextBox { Dock = DockStyle.Fill };
        readonly TextBox[] ftpFields = new TextBox[5];
        readonly CheckBox tls = new CheckBox(), passive = new CheckBox(), autoDetect = new CheckBox();
        readonly ComboBox versions = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        string selectedStore;
        internal event Action BackRequested;
        internal event Action Saved;

        public BackupDestinationView(SaveManager manager)
        {
            this.manager = manager; Dock = DockStyle.Fill; BackColor = AppTheme.Background; ForeColor = AppTheme.Text;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AppTheme.Background };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = AppTheme.Background, Margin = new Padding(0, 0, 0, 14) };
            var back = AppTheme.Button(Localization.Format("← Voltar", "← Back")); back.Click += delegate { if (BackRequested != null) BackRequested(); };
            var intro = AppTheme.Label(Localization.Format("Escolha onde os backups de save serão guardados.", "Choose where save backups are stored."), 10, AppTheme.Muted); intro.Margin = new Padding(8, 10, 0, 0);
            header.Controls.Add(back); header.Controls.Add(intro); layout.Controls.Add(header, 0, 0);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AppTheme.Background };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var left = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(12), Margin = new Padding(0, 0, 14, 0), Tag = "save-card" };
            var leftTitle = AppTheme.Label(Localization.Format("DESTINO", "DESTINATION"), 9, AppTheme.Accent, true); leftTitle.Dock = DockStyle.Top;
            destinations.Items.Add(Localization.Format("Pasta local", "Local folder")); destinations.Items.Add("FTP / FTPS"); destinations.Items.Add("Phalk Profiles Cloud Saves");
            destinations.DrawItem += DrawDestination; destinations.SelectedIndexChanged += delegate { SelectStore(); };
            left.Controls.Add(destinations); left.Controls.Add(leftTitle); split.Controls.Add(left, 0, 0);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = AppTheme.Surface, Padding = new Padding(20), Tag = "save-card" };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            var detailTitle = AppTheme.Label("", 16, AppTheme.Text, true); detailTitle.Dock = DockStyle.Top;
            BuildLocal(); BuildFtp(); BuildCloud();
            var settings = BuildCommonSettings();
            var pages = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface };
            pages.Controls.Add(cloudPanel); pages.Controls.Add(ftpPanel); pages.Controls.Add(localPanel);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = false, Height = 62, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = AppTheme.Surface, Padding = new Padding(0, 8, 0, 0) };
            var save = AppTheme.Button(Localization.Format("Salvar destino", "Save destination"), true); save.MinimumSize = new Size(160, 38); save.Click += async delegate { await ApplyDestination(); };
            actions.Controls.Add(save);
            right.Controls.Add(detailTitle, 0, 0); right.Controls.Add(pages, 0, 1); right.Controls.Add(settings, 0, 2); right.Controls.Add(actions, 0, 3);
            split.Controls.Add(right, 1, 0); layout.Controls.Add(split, 0, 1); Controls.Add(layout);

            int active = manager.Destination == "Phalk Profiles Cloud Saves" ? 2 : manager.Destination == "FTP" || manager.Destination == "FTPS" ? 1 : 0;
            destinations.SelectedIndex = active;
            AppTheme.Apply(this); Localization.Apply(this);
        }

        void BuildLocal()
        {
            localPath.Text = manager.LocalFolder;
            var title = AppTheme.Label(Localization.Format("PASTA DE BACKUP", "BACKUP FOLDER"), 9, AppTheme.Accent, true); title.Location = new Point(0, 4);
            var help = AppTheme.Label(Localization.Format("Os backups serão salvos nesta pasta.", "Backups will be stored in this folder."), 9, AppTheme.Muted); help.Location = new Point(0, 30);
            var row = new TableLayoutPanel { Location = new Point(0, 62), Width = 650, Height = 42, ColumnCount = 2, BackColor = AppTheme.Surface };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var browse = AppTheme.Button(Localization.Format("Procurar...", "Browse...")); browse.MinimumSize = new Size(100, 36);
            browse.Click += delegate { using (var picker = new FolderBrowserDialog()) if (picker.ShowDialog(FindForm()) == DialogResult.OK) localPath.Text = picker.SelectedPath; };
            row.Controls.Add(localPath, 0, 0); row.Controls.Add(browse, 1, 0); localPanel.Controls.Add(row); localPanel.Controls.Add(help); localPanel.Controls.Add(title);
        }

        void BuildFtp()
        {
            var old = manager.FtpSettings; string[] labels = { "Servidor", "Porta", "Pasta", "Usuário", "Senha" };
            string[] en = { "Server", "Port", "Folder", "Username", "Password" };
            string[] values = { old.Host, old.Port.ToString(), old.Directory, old.Username, old.Password };
            var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 7, BackColor = AppTheme.Surface };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < labels.Length; i++) {
                fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); fields.Controls.Add(AppTheme.Label(Localization.Format(labels[i], en[i]), 9, AppTheme.Text, true), 0, i);
                ftpFields[i] = new TextBox { Dock = DockStyle.Fill, Text = values[i], Margin = new Padding(0, 4, 0, 4) }; fields.Controls.Add(ftpFields[i], 1, i);
            }
            ftpFields[4].UseSystemPasswordChar = true;
            tls.Text = Localization.Format("Usar FTPS explícito", "Use explicit FTPS"); tls.Checked = old.Tls;
            passive.Text = Localization.Format("Modo passivo", "Passive mode"); passive.Checked = old.Passive;
            fields.Controls.Add(tls, 1, 5); fields.Controls.Add(passive, 1, 6); ftpPanel.Controls.Add(fields);
        }

        void BuildCloud()
        {
            var info = AppTheme.Label(Localization.Format("Usa a conta configurada no aplicativo.\n\nO servidor mantém somente o backup mais recente de cada jogo.\nO limite total é de 200 MB por conta.", "Uses the account configured in the app.\n\nThe server keeps only the latest backup for each game.\nThe total limit is 200 MB per account."), 10, AppTheme.Text);
            info.Dock = DockStyle.Top; info.Height = 96; cloudPanel.Controls.Add(info); cloudPanel.Controls.Add(new CloudUsageView(manager));
        }

        Control BuildCommonSettings()
        {
            var box = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 2, BackColor = AppTheme.Surface, Padding = new Padding(0, 12, 0, 0) };
            versions.Items.AddRange(new object[] { "1", "5", "10", "20", Localization.T("Ilimitado") }); versions.SelectedIndex = manager.MaxVersions == 1 ? 0 : manager.MaxVersions == 10 ? 2 : manager.MaxVersions == 20 ? 3 : manager.MaxVersions == 0 ? 4 : 1;
            autoDetect.Text = Localization.Format("Detectar saves automaticamente", "Detect saves automatically"); autoDetect.Checked = manager.AutoDetect; autoDetect.AutoSize = true;
            var versionLabel = AppTheme.Label(Localization.Format("Versões por jogo", "Versions per game"), 9, AppTheme.Text, true); versionLabel.Anchor = AnchorStyles.Left;
            box.Controls.Add(versionLabel, 0, 0); box.Controls.Add(versions, 1, 0); box.Controls.Add(autoDetect, 0, 1); box.SetColumnSpan(autoDetect, 2); return box;
        }

        void SelectStore()
        {
            if (destinations.SelectedIndex < 0) return;
            selectedStore = destinations.SelectedIndex == 0 ? "Local folder" : destinations.SelectedIndex == 1 ? "FTP" : "Phalk Profiles Cloud Saves";
            localPanel.Visible = destinations.SelectedIndex == 0; ftpPanel.Visible = destinations.SelectedIndex == 1; cloudPanel.Visible = destinations.SelectedIndex == 2;
            if (destinations.SelectedIndex == 2) versions.SelectedIndex = 0;
            versions.Enabled = destinations.SelectedIndex != 2;
        }

        void DrawDestination(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground(); if (e.Index < 0) return;
            bool active = (e.State & DrawItemState.Selected) != 0; using (var bg = new SolidBrush(active ? Color.FromArgb(250, 235, 236) : AppTheme.Surface)) e.Graphics.FillRectangle(bg, e.Bounds);
            if (active) using (var marker = new SolidBrush(AppTheme.Accent)) e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top + 5, 3, e.Bounds.Height - 10);
            using (var font = new Font("Segoe UI", 9, FontStyle.Bold)) TextRenderer.DrawText(e.Graphics, Convert.ToString(destinations.Items[e.Index]), font, new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 5, e.Bounds.Width - 18, e.Bounds.Height - 10), AppTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak);
        }

        async Task ApplyDestination()
        {
            var config = manager.FtpSettings; int port = 21;
            bool isLocal = selectedStore == "Local folder", isFtp = selectedStore == "FTP";
            if (isFtp && !Int32.TryParse(ftpFields[1].Text, out port)) { Localization.Show(this, "Porta inválida."); return; }
            if (isFtp) config = new FtpSettings { Host = ftpFields[0].Text.Trim(), Port = port, Directory = ftpFields[2].Text.Trim(), Username = ftpFields[3].Text.Trim(), Password = ftpFields[4].Text, Tls = tls.Checked, Passive = passive.Checked };
            if (isFtp && !config.Tls && Localization.Show(this, "FTP sem TLS não criptografa a senha nem os arquivos. Continuar?", "Destino dos backups", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (manager.PendingCount > 0 && Localization.Show(this, "Os backups pendentes serão enviados para este destino. Continuar?", "Destino dos backups", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Enabled = false;
            try {
                int limit = versions.SelectedIndex == 4 ? 0 : Int32.Parse(Convert.ToString(versions.SelectedItem)); bool detect = autoDetect.Checked; string folder = localPath.Text.Trim(); Exception retryError = null;
                await Task.Run(delegate { if (isLocal) manager.UseLocal(folder, limit); else if (isFtp) manager.UseFtp(config, limit); else manager.UsePhalk(); manager.SetAutoDetect(detect); });
                try { await Task.Run(delegate { manager.Retry(); }); } catch (Exception ex) { retryError = ex; }
                if (retryError != null) Localization.Show(this, Localization.Format("O destino foi salvo, mas não foi possível enviar os backups pendentes: {0}", "The destination was saved, but pending backups could not be uploaded: {0}", retryError.Message), Localization.Format("Destino salvo", "Destination saved"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (Saved != null) Saved();
            } catch (Exception ex) { Localization.Show(this, ex.Message, Localization.Format("Destino dos backups", "Backup destination"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { if (!IsDisposed) Enabled = true; }
        }
    }
}
