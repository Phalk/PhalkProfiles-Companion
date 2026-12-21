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
        Control mainContent;
        readonly ListBox paths = new ListBox { Dock = DockStyle.Fill };
        readonly Label emptyPaths = new Label { Dock = DockStyle.Fill, Text = "Nenhum save selecionado. Use a detecção automática ou adicione um arquivo ou pasta.", ForeColor = AppTheme.Muted, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, Tag = "save-muted" };
        readonly CheckBox automatic = new CheckBox { Text = "Fazer backup automaticamente ao fechar o jogo", AutoSize = true };
        readonly CheckBox excludeDetection = new CheckBox { Text = "Não sugerir detecção automática para este jogo", AutoSize = true };
        readonly Label sizeInfo = new Label { AutoSize = true, ForeColor = AppTheme.Muted, Margin = new Padding(0, 8, 12, 0), Tag = "save-muted" };
        readonly Panel detectionPanel = new Panel { Dock = DockStyle.Top, Height = 0, Visible = false, BackColor = AppTheme.Surface, Tag = "save-card" };
        readonly Label detectionInfo = new Label { Dock = DockStyle.Top, Height = 42, ForeColor = AppTheme.Text };
        readonly CheckedListBox detectionCandidates = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true, Visible = false, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text };
        readonly FlowLayoutPanel detectionActions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = AppTheme.Surface };
        readonly Button finishDetection = AppTheme.Button("Finalizar detecção", true), applyDetection = AppTheme.Button("Adicionar selecionados", true), cancelDetection = AppTheme.Button("Cancelar");
        PlayniteCloudSaves.Detection activeDetection;
        System.Threading.CancellationTokenSource sizeRequest;
        public event EventHandler BackupRemoved;
        public SavesWindow(SaveManager manager, Game game, Func<Game, bool> isRunning)
        {
            this.manager = manager; this.game = game; this.isRunning = isRunning; profile = manager.Get(game);
            Text = "Saves e backups — " + game.Name; Width = 950; Height = 610; MinimumSize = new System.Drawing.Size(800, 500); StartPosition = FormStartPosition.CenterParent;
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = AppTheme.Background }; mainContent = scroll;
            var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = false, Height = 655, ColumnCount = 1, RowCount = 3, BackColor = AppTheme.Background };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 305));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 125)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 225));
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
            detectionPanel.Controls.Add(detectionCandidates); detectionPanel.Controls.Add(detectionInfo); detectionActions.Controls.Add(applyDetection); detectionActions.Controls.Add(finishDetection); detectionActions.Controls.Add(cancelDetection); detectionPanel.Controls.Add(detectionActions);
            finishDetection.Enabled = false; applyDetection.Visible = false;
            finishDetection.Click += async delegate { await FinishDetection(); }; applyDetection.Click += delegate { AddDetectionCandidates(); }; cancelDetection.Click += delegate { StopDetection(); };
            paths.HorizontalScrollbar = true; paths.Dock = DockStyle.Fill; paths.BorderStyle = BorderStyle.FixedSingle;
            files.Controls.Add(paths); files.Controls.Add(emptyPaths); files.Controls.Add(pathActions); files.Controls.Add(sizeRow); files.Controls.Add(detectionPanel); ArrangeSection(files); files.Controls.SetChildIndex(sizeRow, files.Controls.Count - 3); layout.Controls.Add(files, 0, 0);
            var options = Section("AUTOMAÇÃO", "Configure o comportamento para este jogo.");
            var optionList = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = AppTheme.Surface, Tag = "save-card" };
            optionList.Controls.Add(automatic); optionList.Controls.Add(excludeDetection); options.Controls.Add(optionList); ArrangeSection(options); layout.Controls.Add(options, 0, 1);
            var actionsCard = Section("BACKUP E RESTAURAÇÃO", "Salve a configuração e crie uma cópia. Para restaurar, feche o jogo primeiro.");
            var actions = ActionsRow(true);
            actions.Height = 100;
            actions.Controls.Add(Button("Salvar configuração", delegate { try { SavePaths(); Localization.Show(this, "Configuração salva.", Text); } catch (Exception ex) { Localization.Show(this, ex.Message, Text); } }));
            actions.Controls.Add(Button("Fazer backup agora", async delegate { try { SavePaths(); await Run(delegate { return manager.Backup(game); }); } catch (Exception ex) { Localization.Show(this, ex.Message, Text); } }));
            actions.Controls.Add(PrimaryButton(Localization.T("Restaurar"), async delegate { await History(false, false); }));
            actions.Controls.Add(PrimaryButton(Localization.T("Restaurar em uma nova pasta"), async delegate { await History(false, true); }));
            actions.Controls.Add(Button("Histórico e restauração...", async delegate { await History(false, false); }));
            actions.Controls.Add(Button("Vincular histórico de outro PC...", async delegate { await History(true); }));
            actions.Controls.Add(Button("Remover backup deste jogo...", async delegate { await RemoveBackup(); }));
            actionsCard.Controls.Add(actions); ArrangeSection(actionsCard); layout.Controls.Add(actionsCard, 0, 2); scroll.Controls.Add(layout); Controls.Add(scroll);
            automatic.Checked = profile.Auto; excludeDetection.Checked = manager.DetectionDisabled(game); RefreshPaths();
            Disposed += delegate { if (sizeRequest != null) sizeRequest.Cancel(); if (activeDetection != null) activeDetection.Dispose(); };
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
        static Button PrimaryButton(string text, EventHandler click) { var button = AppTheme.Button(text, true); button.MinimumSize = new System.Drawing.Size(150, 42); button.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold); button.Click += click; return button; }
        async Task<DialogResult> ShowEmbedded(Form page)
        {
            mainContent.Visible = false;
            page.TopLevel = false; page.FormBorderStyle = FormBorderStyle.None; page.Dock = DockStyle.Fill;
            Controls.Add(page); page.BringToFront(); page.Show();
            var completion = new TaskCompletionSource<DialogResult>();
            page.FormClosed += delegate { completion.TrySetResult(page.DialogResult); };
            var result = await completion.Task;
            if (!page.IsDisposed) page.Dispose();
            mainContent.Visible = true; mainContent.BringToFront();
            return result;
        }
        void RefreshPaths()
        {
            paths.Items.Clear();
            foreach (var entry in profile.Entries) {
                string location; try { location = manager.Resolve(game, entry); } catch { location = entry.ToString() + Localization.Format(" (mapeamento necessário)", " (mapping required)"); }
                paths.Items.Add(Localization.T(entry.Folder ? "Pasta" : "Arquivo") + "   ·   " + location);
            }
            emptyPaths.Visible = profile.Entries.Count == 0; paths.Visible = profile.Entries.Count > 0;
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
        void SavePaths() { profile.Auto = automatic.Checked; manager.Set(game, profile); manager.SetDetectionDisabled(game, excludeDetection.Checked); dirty = false; RefreshSize(); }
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
            if (activeDetection != null) return;
            activeDetection = manager.DetectionFor(game); detectionCandidates.Items.Clear(); detectionCandidates.Visible = false;
            detectionInfo.Text = Localization.Format("Iniciando monitoramento dos drives...", "Starting drive monitoring...");
            detectionPanel.Height = 92; detectionPanel.Visible = true; finishDetection.Enabled = false; finishDetection.Visible = true; applyDetection.Visible = false; cancelDetection.Visible = true;
            try {
                await Task.Run(delegate { activeDetection.Start(); });
                if (IsDisposed || activeDetection == null) return;
                detectionInfo.Text = Localization.Format("Drives sendo monitorados. Jogue e salve; depois volte aqui e finalize a detecção.", "Drives are being monitored. Play and save, then return here and finish detection.");
                finishDetection.Enabled = true;
            } catch (Exception ex) { StopDetection(); Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
        async Task FinishDetection()
        {
            var detection = activeDetection; if (detection == null) return;
            finishDetection.Enabled = false; cancelDetection.Enabled = false; detectionInfo.Text = Localization.T("Analisando alterações...");
            try {
                List<Candidate> candidates = await Task.Run(delegate { return detection.Finish(); });
                string problems = detection.Problems; detection.Dispose(); activeDetection = null;
                detectionCandidates.Items.Clear(); foreach (var candidate in candidates) detectionCandidates.Items.Add(new CandidateChoice(candidate), true);
                detectionCandidates.Visible = true; detectionPanel.Height = 235;
                detectionInfo.Text = candidates.Count == 0
                    ? Localization.T("Nenhum arquivo com aparência de save foi alterado durante a detecção. Você pode adicioná-lo manualmente.")
                    : Localization.Format("Revise os arquivos encontrados para {0} e desmarque tudo que não for um save.", "Review the files found for {0} and uncheck anything that is not a save.", game.Name)
                        + (String.IsNullOrWhiteSpace(problems) ? "" : "\n" + Localization.T("Alguns locais não puderam ser monitorados: ") + Localization.TranslateDynamic(problems));
                finishDetection.Visible = false; applyDetection.Visible = true; applyDetection.Enabled = candidates.Count > 0; cancelDetection.Enabled = true;
            } catch (Exception ex) { StopDetection(); Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
        void AddDetectionCandidates()
        {
            foreach (var item in detectionCandidates.CheckedItems) { var candidate = ((CandidateChoice)item).Candidate; AddPath(candidate.Path, candidate.Folder); }
            StopDetection();
        }
        void StopDetection()
        {
            if (activeDetection != null) { activeDetection.Dispose(); activeDetection = null; }
            detectionPanel.Visible = false; detectionPanel.Height = 0; detectionCandidates.Items.Clear(); detectionCandidates.Visible = false;
            finishDetection.Enabled = false; finishDetection.Visible = true; applyDetection.Visible = false; cancelDetection.Enabled = true;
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
            try { string result = await Task.Run(work); new AchievementOverlay(game.Name, Localization.TranslateDynamic(result), 5000, null, result.StartsWith("Saved to ", StringComparison.Ordinal)).Show(); }
            catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { if (!IsDisposed) Enabled = true; }
        }
        async Task History(bool link, bool toNewFolder = false)
        {
            List<RemoteVersion> versions;
            Enabled = false;
            try { versions = await Task.Run(delegate { return manager.History(link ? null : profile.History); }); }
            catch (Exception ex) { Localization.Show(this, ex.Message, Text); return; }
            finally { if (!IsDisposed) Enabled = true; }
            if (IsDisposed) return;
            using (var dialog = new Form { Text = link ? "Vincular histórico existente" : "Histórico e restauração", Width = 750, Height = 450, StartPosition = FormStartPosition.CenterParent }) {
                var list = new ListBox { Dock = DockStyle.Fill }; foreach (var version in versions) list.Items.Add(version);
                var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(12, 7, 12, 7), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = AppTheme.Surface };
                var ok = AppTheme.Button(link ? "Vincular histórico selecionado" : Localization.T(toNewFolder ? "Restaurar em uma nova pasta" : "Restaurar"), true); ok.MinimumSize = new System.Drawing.Size(150, 42); ok.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
                var help = new Label { Dock = DockStyle.Top, Height = 58, Padding = new Padding(12, 10, 12, 0), Text = versions.Count == 0 ? "Nenhum backup disponível neste destino." : link ? "Escolha o backup de outro computador para vincular este jogo. Nenhum arquivo será restaurado ainda." : "Escolha uma cópia para revisar os arquivos e os locais de restauração." };
                ok.Enabled = versions.Count > 0;
                actions.Controls.Add(ok); dialog.Controls.Add(list); dialog.Controls.Add(actions); dialog.Controls.Add(help);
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
                            if (toNewFolder) {
                                using (var picker = new FolderBrowserDialog { Description = Localization.T("Selecione a pasta onde os saves serão restaurados.") }) {
                                    if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                                    foreach (var entry in manifest.Profile.Entries) {
                                        string safeName = String.Join("_", (entry.Root + "_" + entry.Relative).Split(Path.GetInvalidFileNameChars()));
                                        if (String.IsNullOrWhiteSpace(safeName)) safeName = entry.Id;
                                        mapping.Changes[entry.Id] = Path.Combine(picker.SelectedPath, safeName);
                                    }
                                }
                            }
                            if (await ShowEmbedded(mapping) != DialogResult.OK) return;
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
                AppTheme.Apply(dialog); Localization.Apply(dialog); ok.BackColor = AppTheme.Accent; ok.ForeColor = System.Drawing.Color.White; ok.FlatAppearance.BorderColor = AppTheme.Accent; await ShowEmbedded(dialog);
            }
        }
    }
}
