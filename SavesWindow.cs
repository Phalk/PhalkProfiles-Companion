using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using PlayniteCloudSaves;

namespace PhalkProfilesStandalone
{
    sealed class SavesWindow : Form
    {
        readonly SaveManager manager;
        readonly Game game;
        readonly Func<Game, bool> isRunning;
        Profile profile;
        bool dirty;
        readonly ListBox paths = new ListBox { Dock = DockStyle.Fill };
        readonly Label emptyPaths = new Label { Dock = DockStyle.Fill, Text = "Nenhum save selecionado. Use a detecção automática ou adicione um arquivo ou pasta.", ForeColor = AppTheme.Muted, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, Tag = "save-muted" };
        readonly CheckBox automatic = new CheckBox { Text = "Fazer backup automaticamente ao fechar o jogo", AutoSize = true };
        readonly CheckBox excludeDetection = new CheckBox { Text = "Não sugerir detecção automática para este jogo", AutoSize = true };
        readonly Label status = new Label { AutoSize = true };
        readonly Label sizeInfo = new Label { AutoSize = true, ForeColor = AppTheme.Muted, Margin = new Padding(0, 8, 12, 0), Tag = "save-muted" };
        readonly Button openSavePage;
        System.Threading.CancellationTokenSource sizeRequest;
        public event EventHandler BackupRemoved;
        public SavesWindow(SaveManager manager, Game game, Func<Game, bool> isRunning)
        {
            this.manager = manager; this.game = game; this.isRunning = isRunning; profile = manager.Get(game);
            Text = "Saves e backups — " + game.Name; Width = 950; Height = 610; MinimumSize = new System.Drawing.Size(800, 500); StartPosition = FormStartPosition.CenterParent;
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = AppTheme.Background };
            var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = false, Height = 800, ColumnCount = 1, RowCount = 4, BackColor = AppTheme.Background };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 145)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 305));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 125)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 225));
            var destination = Section("DESTINO DO BACKUP", "Escolha onde suas cópias serão guardadas. O destino vale para todos os jogos.");
            status.AutoSize = false; status.Height = 25; status.Dock = DockStyle.Top; status.ForeColor = AppTheme.Accent; status.Tag = "save-status";
            var destinationActions = ActionsRow();
            destinationActions.Controls.Add(Button("Escolher destino...", delegate { DestinationSettings(); }));
            destinationActions.Controls.Add(Button("Reenviar backups pendentes", async delegate { await Run(delegate { manager.Retry(); return "Backups pendentes: " + manager.PendingCount; }); }));
            destination.Controls.Add(destinationActions); destination.Controls.Add(status); ArrangeSection(destination); layout.Controls.Add(destination, 0, 0);
            var files = Section("ARQUIVOS DE SAVE", "Selecione o que deve ser incluído no backup deste jogo.");
            var sizeRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, WrapContents = false, BackColor = AppTheme.Surface, Tag = "save-card" };
            var updateSize = Button("Atualizar tamanho", delegate { RefreshSize(); });
            updateSize.MinimumSize = new System.Drawing.Size(0, 30); updateSize.Padding = new Padding(8, 2, 8, 2);
            sizeRow.Controls.Add(sizeInfo); sizeRow.Controls.Add(updateSize);
            var pathActions = ActionsRow(true);
            pathActions.Controls.Add(Button("Detectar Save Automaticamente", async delegate { await FindKnownLocations(); }));
            pathActions.Controls.Add(Button("Monitorar alterações...", async delegate { await Detect(); }));
            pathActions.Controls.Add(Button("Adicionar arquivo...", delegate { AddFile(); }));
            pathActions.Controls.Add(Button("Adicionar pasta...", delegate { AddFolder(); }));
            pathActions.Controls.Add(Button("Remover selecionado", delegate { if (paths.SelectedIndex >= 0) { profile.Entries.RemoveAt(paths.SelectedIndex); dirty = true; RefreshPaths(); } }));
            paths.HorizontalScrollbar = true; paths.Dock = DockStyle.Fill; paths.BorderStyle = BorderStyle.FixedSingle;
            files.Controls.Add(paths); files.Controls.Add(emptyPaths); files.Controls.Add(pathActions); files.Controls.Add(sizeRow); ArrangeSection(files); files.Controls.SetChildIndex(sizeRow, files.Controls.Count - 3); layout.Controls.Add(files, 0, 1);
            var options = Section("AUTOMAÇÃO", "Configure o comportamento para este jogo.");
            var optionList = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = AppTheme.Surface, Tag = "save-card" };
            optionList.Controls.Add(automatic); optionList.Controls.Add(excludeDetection); options.Controls.Add(optionList); ArrangeSection(options); layout.Controls.Add(options, 0, 2);
            var actionsCard = Section("BACKUP E RESTAURAÇÃO", "Salve a configuração e crie uma cópia. Para restaurar, feche o jogo primeiro.");
            var actions = ActionsRow(true);
            actions.Height = 145;
            actions.Controls.Add(Button("Salvar configuração", delegate { try { SavePaths(); Localization.Show(this, "Configuração salva.", Text); } catch (Exception ex) { Localization.Show(this, ex.Message, Text); } }));
            actions.Controls.Add(Button("Fazer backup agora", async delegate { try { SavePaths(); await Run(delegate { return manager.Backup(game); }); } catch (Exception ex) { Localization.Show(this, ex.Message, Text); } }));
            actions.Controls.Add(Button("Histórico e restauração...", async delegate { await History(false); }));
            actions.Controls.Add(Button("Vincular histórico de outro PC...", async delegate { await History(true); }));
            actions.Controls.Add(Button("Remover backup deste jogo...", async delegate { await RemoveBackup(); }));
            openSavePage = Button("Abrir página do save", delegate { try { System.Diagnostics.Process.Start("https://www.phalk.net/profiles/cloud_saves.php"); } catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); } });
            new ToolTip().SetToolTip(openSavePage, Localization.T("Abre a lista de Cloud Saves no site; entre na sua conta se necessário.")); actions.Controls.Add(openSavePage);
            actionsCard.Controls.Add(actions); ArrangeSection(actionsCard); layout.Controls.Add(actionsCard, 0, 3); scroll.Controls.Add(layout); Controls.Add(scroll);
            automatic.Checked = profile.Auto; excludeDetection.Checked = manager.DetectionDisabled(game); RefreshPaths(); RefreshStatus();
            Disposed += delegate { if (sizeRequest != null) sizeRequest.Cancel(); };
            automatic.CheckedChanged += delegate { try { if (manager.HasConfiguredSaves(game)) manager.SetAutoBackup(game, automatic.Checked); else dirty = true; } catch (Exception ex) { dirty = true; Localization.Show(this, ex.Message, Text); } }; excludeDetection.CheckedChanged += delegate { dirty = true; };
        }
        public bool CanLeave()
        {
            return !dirty || Localization.Show(this, "Há alterações nos caminhos ou nas opções deste jogo que ainda não foram salvas. Descartar as alterações?", "Saves e backups", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }
        static Panel Section(string title, string description)
        {
            var card = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10), Padding = new Padding(16, 10, 16, 10), BackColor = AppTheme.Surface, Tag = "save-card" };
            var subtitle = new Label { Text = description, Dock = DockStyle.Top, Height = 25, ForeColor = AppTheme.Muted, AutoEllipsis = true, Tag = "save-subtitle" };
            var heading = new Label { Text = title, Dock = DockStyle.Top, Height = 23, ForeColor = AppTheme.Accent, Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold), Tag = "save-heading" };
            card.Controls.Add(subtitle); card.Controls.Add(heading); return card;
        }
        static void ArrangeSection(Panel card) { var heading = card.Controls.Cast<Control>().First(c => (string)c.Tag == "save-heading"); var subtitle = card.Controls.Cast<Control>().First(c => (string)c.Tag == "save-subtitle"); card.Controls.SetChildIndex(heading, card.Controls.Count - 1); card.Controls.SetChildIndex(subtitle, card.Controls.Count - 2); }
        static FlowLayoutPanel ActionsRow(bool wrap = false) { return new FlowLayoutPanel { Dock = DockStyle.Top, Height = wrap ? 100 : 50, WrapContents = wrap, AutoScroll = true, BackColor = AppTheme.Surface, Tag = "save-card" }; }
        static Button Button(string text, EventHandler click) { var button = AppTheme.Button(text); button.Click += click; return button; }
        void RefreshStatus() { string destination = manager.Destination; status.Text = Localization.Format("Destino: {0}   |   Backups pendentes: {1}", "Destination: {0}   |   Pending backups: {1}", destination == "Local folder" ? Localization.Format("Pasta local — {0}", "Local folder — {0}", manager.LocalFolder) : destination == "Not configured" ? Localization.Format("não configurado", "not configured") : destination, manager.PendingCount); }
        void RefreshPaths()
        {
            paths.Items.Clear();
            foreach (var entry in profile.Entries) {
                string location; try { location = manager.Resolve(game, entry); } catch { location = entry.ToString() + Localization.Format(" (mapeamento necessário)", " (mapping required)"); }
                paths.Items.Add(Localization.T(entry.Folder ? "Pasta" : "Arquivo") + "   ·   " + location);
            }
            emptyPaths.Visible = profile.Entries.Count == 0; paths.Visible = profile.Entries.Count > 0;
            if (openSavePage != null) openSavePage.Enabled = manager.HasConfiguredSaves(game);
            RefreshSize();
        }
        static string FormatSize(long bytes) {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1048576) return (bytes / 1024.0).ToString("N2") + " KB";
            if (bytes < 1073741824) return (bytes / 1048576.0).ToString("N2") + " MB";
            return (bytes / 1073741824.0).ToString("N2") + " GB";
        }
        async void RefreshSize()
        {
            if (sizeRequest != null) sizeRequest.Cancel();
            if (profile.Entries.Count == 0) { sizeInfo.Text = Localization.T("Tamanho dos saves: nenhum arquivo selecionado"); return; }
            var request = new System.Threading.CancellationTokenSource(); sizeRequest = request;
            var snapshot = Util.Clone(profile); sizeInfo.Text = Localization.T("Calculando tamanho dos saves...");
            try {
                var result = await Task.Run(delegate { return manager.Measure(game, snapshot, request.Token); });
                if (!IsDisposed && !request.IsCancellationRequested) sizeInfo.Text = Localization.Format("Tamanho dos saves: {0} ({1} arquivo(s), antes da compressão)", "Save size: {0} ({1} file(s), before compression)", FormatSize(result.Bytes), result.Files);
            } catch (OperationCanceledException) { }
            catch (Exception ex) { if (!IsDisposed && !request.IsCancellationRequested) { sizeInfo.Text = Localization.T("Não foi possível calcular o tamanho dos saves."); new ToolTip().SetToolTip(sizeInfo, ex.Message); } }
            finally { if (ReferenceEquals(sizeRequest, request)) sizeRequest = null; request.Dispose(); }
        }
        void SavePaths() { profile.Auto = automatic.Checked; manager.Set(game, profile); manager.SetDetectionDisabled(game, excludeDetection.Checked); dirty = false; openSavePage.Enabled = manager.HasConfiguredSaves(game); RefreshSize(); }
        async Task RemoveBackup()
        {
            if (!manager.HasConfiguredSaves(game)) { Localization.Show(this, "Este jogo não possui um backup configurado.", Text); return; }
            string prompt = Localization.Format("Remover o backup de {0}?\n\nA configuração e os envios pendentes deste jogo serão removidos. O backup automático e a detecção automática serão desativados.\n\nOs arquivos originais e as cópias já enviadas serão mantidos.", "Remove the backup for {0}?\n\nThis game's configuration and pending uploads will be removed. Automatic backup and detection will be disabled.\n\nOriginal files and existing uploaded copies will be kept.", game.Name);
            if (Localization.Show(this, prompt, "Remover backup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Enabled = false;
            try { await Task.Run(delegate { manager.RemoveBackup(game); }); }
            catch (Exception ex) { if (!IsDisposed) Localization.Show(this, ex.Message, "Remover backup", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { if (!IsDisposed) Enabled = true; }
            if (IsDisposed || manager.HasConfiguredSaves(game)) return;
            dirty = false;
            var handler = BackupRemoved; if (handler != null) handler(this, EventArgs.Empty);
        }
        void AddPath(string path, bool folder)
        {
            try {
                var entry = manager.Entry(game, path, folder);
                foreach (var existing in profile.Entries) if (String.Equals(manager.Resolve(game, existing), path, StringComparison.OrdinalIgnoreCase)) return;
                profile.Entries.Add(entry); dirty = true; RefreshPaths();
            } catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
        void AddFile() { using (var dialog = new OpenFileDialog { Title = Localization.T("Escolha os arquivos de save"), Multiselect = true }) if (dialog.ShowDialog(this) == DialogResult.OK) foreach (string file in dialog.FileNames) AddPath(file, false); }
        void AddFolder() { using (var dialog = new FolderBrowserDialog { Description = Localization.T("Escolha a pasta dos saves") }) if (dialog.ShowDialog(this) == DialogResult.OK) AddPath(dialog.SelectedPath, true); }
        async Task FindKnownLocations()
        {
            Enabled = false;
            SaveLocationLookup lookup;
            try { lookup = await Task.Run(delegate { return manager.LookupKnownLocations(game); }); }
            catch (Exception ex) { if (!IsDisposed) Localization.Show(this, ex.Message, "Locais conhecidos", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
            finally { if (!IsDisposed) Enabled = true; }
            if (IsDisposed) return;
            if (lookup.NoExactMatch && lookup.SimilarGames.Count == 0) { Localization.Show(this, "Não encontramos um jogo exato ou semelhante no catálogo. Você pode monitorar alterações ou adicionar os caminhos manualmente.", "Locais conhecidos"); return; }
            if (lookup.SimilarGames.Count > 0) {
                string selected = ConfirmSimilarGame(lookup.SimilarGames);
                if (selected == null) return;
                Enabled = false;
                try { lookup = await Task.Run(delegate { return manager.LookupKnownLocations(game, selected); }); }
                catch (Exception ex) { if (!IsDisposed) Localization.Show(this, ex.Message, "Locais conhecidos", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                finally { if (!IsDisposed) Enabled = true; }
                if (IsDisposed) return;
            }
            var candidates = lookup.Candidates;
            if (candidates.Count == 0) { Localization.Show(this, "Nenhum local conhecido existente foi encontrado para este jogo. Você pode detectar alterações ou adicionar caminhos manualmente.", "Locais conhecidos"); return; }
            foreach (var candidate in ReviewCandidates(this, game.Name, candidates, "")) AddPath(candidate.Path, candidate.Folder);
        }
        string ConfirmSimilarGame(List<string> suggestions)
        {
            using (var dialog = new Form { Text = Localization.T("Confirmar jogo"), Width = 720, Height = 430, MinimumSize = new System.Drawing.Size(600, 350), StartPosition = FormStartPosition.CenterParent, BackColor = AppTheme.Background, ForeColor = AppTheme.Text }) {
                var explanation = new Label { Dock = DockStyle.Top, Height = 82, Padding = new Padding(16, 12, 16, 0), Text = Localization.Format("Não encontramos o nome exato de “{0}”. Selecione o jogo correspondente no catálogo e confirme.", "We could not find an exact match for “{0}”. Select the matching game in the catalog and confirm.", game.Name) };
                var list = new ListBox { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, BorderStyle = BorderStyle.FixedSingle, HorizontalScrollbar = true };
                foreach (string suggestion in suggestions) list.Items.Add(suggestion);
                var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 65, Padding = new Padding(12, 8, 0, 0), BackColor = AppTheme.Background };
                var confirm = AppTheme.Button("Sim, é este jogo", true); confirm.Enabled = false;
                var cancel = AppTheme.Button("Cancelar"); cancel.DialogResult = DialogResult.Cancel;
                list.SelectedIndexChanged += delegate { confirm.Enabled = list.SelectedIndex >= 0; };
                confirm.Click += delegate { if (list.SelectedItem != null) { dialog.DialogResult = DialogResult.OK; dialog.Close(); } };
                footer.Controls.Add(confirm); footer.Controls.Add(cancel); dialog.Controls.Add(list); dialog.Controls.Add(footer); dialog.Controls.Add(explanation); dialog.AcceptButton = confirm; dialog.CancelButton = cancel;
                AppTheme.Apply(dialog); Localization.Apply(dialog);
                return dialog.ShowDialog(this) == DialogResult.OK ? list.SelectedItem as string : null;
            }
        }
        async Task Detect()
        {
            using (var detection = manager.DetectionFor(game)) {
                Enabled = false;
                try { await Task.Run(delegate { detection.Start(); }); }
                catch (Exception ex) { Localization.Show(this, ex.Message, Text); return; }
                finally { Enabled = true; }
                using (var dialog = new Form { Text = "Detectar saves", Width = 560, Height = 180, StartPosition = FormStartPosition.CenterParent }) {
                    var label = new Label { Text = "Os drives disponíveis estão sendo monitorados. Abra o jogo, salve seu progresso e clique em Finalizar detecção.", Dock = DockStyle.Top, Height = 65 };
                    var finish = new Button { Text = "Finalizar detecção", Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.OK };
                    dialog.Controls.Add(label); dialog.Controls.Add(finish);
                    AppTheme.Apply(dialog); Localization.Apply(dialog);
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                }
                Enabled = false;
                List<Candidate> candidates;
                try { candidates = await Task.Run(delegate { return detection.Finish(); }); }
                catch (Exception ex) { Localization.Show(this, ex.Message, Text); return; }
                finally { Enabled = true; }
                foreach (var candidate in ReviewCandidates(this, game.Name, candidates, detection.Problems)) AddPath(candidate.Path, candidate.Folder);
            }
        }
        public static List<Candidate> ReviewCandidates(IWin32Window owner, string name, List<Candidate> candidates, string problems)
        {
            var chosen = new List<Candidate>();
            using (var dialog = new Form { Text = "Revisar saves detectados — " + name, Width = 900, Height = 560, StartPosition = FormStartPosition.CenterParent }) {
                var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
                foreach (var candidate in candidates) list.Items.Add(new CandidateChoice(candidate));
            var info = new Label { Dock = DockStyle.Top, Height = 72, Text = Localization.T(candidates.Count == 0 ? "Nenhum arquivo com aparência de save foi alterado durante a detecção. Você pode adicioná-lo manualmente. " : "Marque apenas os saves deste jogo. O catálogo pode estar desatualizado; sugestões da comunidade não são verificadas. ") + (String.IsNullOrEmpty(problems) ? "" : Localization.T("Alguns locais não puderam ser monitorados: ") + Localization.TranslateDynamic(problems)) };
                var ok = new Button { Text = "Adicionar selecionados", Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.OK };
                dialog.Controls.Add(list); dialog.Controls.Add(info); dialog.Controls.Add(ok);
                AppTheme.Apply(dialog); Localization.Apply(dialog);
                if (dialog.ShowDialog(owner) == DialogResult.OK) foreach (var item in list.CheckedItems) chosen.Add(((CandidateChoice)item).Candidate);
            }
            return chosen;
        }
        sealed class CandidateChoice
        {
            public readonly Candidate Candidate;
            public CandidateChoice(Candidate candidate) { Candidate = candidate; }
            public override string ToString() { return Candidate.Time.ToLocalTime().ToString("HH:mm:ss") + " | " + Localization.Reason(Candidate.Reason) + " | " + Candidate.Path; }
        }
        async Task Run(Func<string> work)
        {
            Enabled = false;
            try { string result = await Task.Run(work); Localization.Show(this, result, Text); }
            catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { if (!IsDisposed) { Enabled = true; RefreshStatus(); } }
        }
        void DestinationSettings()
        {
            using (var dialog = new Form { Text = "Destino dos backups", Width = 680, Height = 530, MinimumSize = new System.Drawing.Size(650, 500), StartPosition = FormStartPosition.CenterParent }) {
                var tabs = new TabControl { Dock = DockStyle.Fill };
                var local = new TabPage("Pasta local"); var ftp = new TabPage("FTP / FTPS"); var phalk = new TabPage("Phalk Profiles"); tabs.TabPages.Add(local); tabs.TabPages.Add(ftp); tabs.TabPages.Add(phalk);
                var cloudInfo = new Label { Text = "Usa a conta configurada no aplicativo.\n\nO servidor mantém somente o backup mais recente de cada jogo.\nO limite total é de 200 MB por conta.", Dock = DockStyle.Top, Height = 95, Padding = new Padding(14, 10, 0, 0) };
                phalk.Controls.Add(cloudInfo);
                var cloudUsage = new CloudUsageView(manager); phalk.Controls.Add(cloudUsage);
                if (manager.Destination == "Phalk Profiles Cloud Saves") tabs.SelectedTab = phalk; else if (manager.Destination == "FTP" || manager.Destination == "FTPS") tabs.SelectedTab = ftp;
                var localPath = new TextBox { Left = 12, Top = 38, Width = 360, Text = manager.LocalFolder };
                var browse = new Button { Text = "Procurar...", Left = 380, Top = 36, Width = 100 };
                browse.Click += delegate { using (var picker = new FolderBrowserDialog()) if (picker.ShowDialog(dialog) == DialogResult.OK) localPath.Text = picker.SelectedPath; };
                local.Controls.Add(new Label { Text = "Pasta de destino", Left = 12, Top = 15, Width = 300 }); local.Controls.Add(localPath); local.Controls.Add(browse);
                var settings = manager.FtpSettings;
                string[] labels = { "Servidor", "Porta", "Pasta", "Usuário", "Senha" };
                string[] values = { settings.Host, settings.Port.ToString(), settings.Directory, settings.Username, settings.Password };
                var fields = new TextBox[labels.Length];
                for (int i = 0; i < labels.Length; i++) { ftp.Controls.Add(new Label { Text = labels[i], Left = 12, Top = 18 + i * 32, Width = 90 }); fields[i] = new TextBox { Left = 110, Top = 15 + i * 32, Width = 260, Text = values[i] }; ftp.Controls.Add(fields[i]); }
                fields[4].UseSystemPasswordChar = true;
                var tls = new CheckBox { Text = "Usar FTPS explícito", Left = 110, Top = 180, Width = 160, Checked = settings.Tls };
                var passive = new CheckBox { Text = "Modo passivo", Left = 280, Top = 180, Width = 130, Checked = settings.Passive }; ftp.Controls.Add(tls); ftp.Controls.Add(passive);
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 118, Padding = new Padding(12, 8, 12, 8), FlowDirection = FlowDirection.TopDown, WrapContents = false };
                var detect = new CheckBox { Text = "Detectar saves automaticamente", AutoSize = true, Checked = manager.AutoDetect };
                var versions = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 }; versions.Items.AddRange(new object[] { "5", "10", "20", Localization.T("Ilimitado") }); versions.SelectedIndex = manager.MaxVersions == 10 ? 1 : manager.MaxVersions == 20 ? 2 : manager.MaxVersions == 0 ? 3 : 0;
                var settingsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false }; settingsRow.Controls.Add(new Label { Text = "Versões por jogo:", AutoSize = true, Margin = new Padding(0, 8, 8, 0) }); settingsRow.Controls.Add(versions); settingsRow.Controls.Add(detect); bar.Controls.Add(settingsRow);
                var use = Button("Testar e usar", async delegate {
                    int limit = versions.SelectedIndex == 3 ? 0 : Int32.Parse(Convert.ToString(versions.SelectedItem));
                    bool isLocal = tabs.SelectedTab == local, isFtp = tabs.SelectedTab == ftp; string folder = localPath.Text.Trim(); bool autoDetect = detect.Checked; int port;
                    if (isFtp && !Int32.TryParse(fields[1].Text, out port)) { Localization.Show(dialog, "Porta inválida."); return; }
                    port = isFtp ? Int32.Parse(fields[1].Text) : 21;
                    var config = new FtpSettings { Host = fields[0].Text.Trim(), Port = port, Directory = fields[2].Text.Trim(), Username = fields[3].Text, Password = fields[4].Text, Tls = tls.Checked, Passive = passive.Checked };
                    if (isFtp && !config.Tls && Localization.Show(dialog, "FTP sem TLS não criptografa a senha nem os arquivos. Continuar?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    if (manager.PendingCount > 0 && Localization.Show(dialog, "Os backups pendentes serão enviados para este destino. Continuar?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                    dialog.Enabled = false;
                    try { await Task.Run(delegate { if (isLocal) manager.UseLocal(folder, limit); else if (isFtp) manager.UseFtp(config, limit); else manager.UsePhalk(); manager.SetAutoDetect(autoDetect); manager.Retry(); }); dialog.DialogResult = DialogResult.OK; dialog.Close(); }
                    catch (Exception ex) { Localization.Show(dialog, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    finally { if (!dialog.IsDisposed) dialog.Enabled = true; }
                });
                tabs.SelectedIndexChanged += delegate { versions.Enabled = tabs.SelectedTab != phalk; };
                versions.Enabled = tabs.SelectedTab != phalk;
                bar.Controls.Add(use); dialog.Controls.Add(tabs); dialog.Controls.Add(bar); AppTheme.Apply(dialog); Localization.Apply(dialog); dialog.ShowDialog(this); if (!IsDisposed) RefreshStatus();
            }
        }
        async Task History(bool link)
        {
            List<RemoteVersion> versions;
            Enabled = false;
            try { versions = await Task.Run(delegate { return manager.History(link ? null : profile.History); }); }
            catch (Exception ex) { Localization.Show(this, ex.Message, Text); return; }
            finally { if (!IsDisposed) Enabled = true; }
            if (IsDisposed) return;
            using (var dialog = new Form { Text = link ? "Vincular histórico existente" : "Histórico e restauração", Width = 750, Height = 450, StartPosition = FormStartPosition.CenterParent }) {
                var list = new ListBox { Dock = DockStyle.Fill }; foreach (var version in versions) list.Items.Add(version);
                var ok = new Button { Text = link ? "Vincular histórico selecionado" : "Revisar versão selecionada", Dock = DockStyle.Bottom, Height = 36 };
                var help = new Label { Dock = DockStyle.Top, Height = 58, Padding = new Padding(12, 10, 12, 0), Text = versions.Count == 0 ? "Nenhum backup disponível neste destino." : link ? "Escolha o backup de outro computador para vincular este jogo. Nenhum arquivo será restaurado ainda." : "Escolha uma cópia para revisar os arquivos e os locais de restauração." };
                ok.Enabled = versions.Count > 0;
                dialog.Controls.Add(list); dialog.Controls.Add(ok); dialog.Controls.Add(help);
                ok.Click += async delegate {
                    var selected = list.SelectedItem as RemoteVersion; if (selected == null) return;
                    string archive = Path.Combine(manager.DirectoryPath, "download-" + Guid.NewGuid().ToString("N") + ".zip");
                    dialog.Enabled = false;
                    try {
                        var manifest = await Task.Run(delegate { return manager.Download(selected, archive); });
                        if (link) {
                            if (Localization.Show(dialog, Localization.Format("Vincular o histórico de {0} a {1}? Os caminhos configurados serão substituídos. Nenhum arquivo será restaurado agora.", "Link {0}'s history to {1}? Configured paths will be replaced. No files will be restored yet.", selected.Game, game.Name), Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                            profile = manifest.Profile; profile.Name = game.Name; profile.Auto = false; manager.Set(game, profile); automatic.Checked = false; dirty = false; RefreshPaths(); dialog.Close(); return;
                        }
                        if (isRunning(game)) throw new InvalidOperationException("Feche o jogo antes de restaurar os saves.");
                        Dictionary<string, string> locations;
                        using (var mapping = new RestoreMappingDialog(manager, game, manifest)) {
                            if (mapping.ShowDialog(dialog) != DialogResult.OK) return;
                            locations = new Dictionary<string, string>(mapping.Changes);
                        }
                        if (!RestoreMappingDialog.ConfirmFiles(dialog, manager, game, manifest, locations)) return;
                        if (isRunning(game)) throw new InvalidOperationException("O jogo está em execução. Feche-o antes de restaurar os saves.");
                        await Task.Run(delegate { manager.Restore(game, archive, manifest, locations); });
                        if (locations.Count > 0) {
                            try { manager.SaveLocations(game, manifest.Profile, locations); }
                            catch (Exception ex) { Localization.Show(dialog, "A restauração foi concluída, mas os novos locais não puderam ser salvos para futuros backups: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                        }
                        RefreshPaths();
                        Localization.Show(dialog, "Restauração concluída. As cópias de segurança ficam em " + Path.Combine(manager.DirectoryPath, "safety"), Text); dialog.Close();
                    } catch (Exception ex) { Localization.Show(dialog, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    finally { if (File.Exists(archive)) File.Delete(archive); if (!dialog.IsDisposed) dialog.Enabled = true; }
                };
                AppTheme.Apply(dialog); Localization.Apply(dialog); dialog.ShowDialog(this);
            }
        }
    }
}
