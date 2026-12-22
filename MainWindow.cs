using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    static class AppTheme
    {
        public static readonly Color Background = Color.FromArgb(242, 245, 243), Sidebar = Color.FromArgb(231, 236, 233), Surface = Color.White, Border = Color.FromArgb(199, 203, 200), Text = Color.FromArgb(48, 58, 52), Muted = Color.FromArgb(102, 115, 108), Accent = Color.FromArgb(231, 0, 20);
        public static Button Button(string text, bool primary = false)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(110, 38), Padding = new Padding(13, 5, 13, 5), FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Surface, ForeColor = primary ? Color.White : Text, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 10, 8) };
            b.FlatAppearance.BorderColor = primary ? Accent : Border; b.FlatAppearance.BorderSize = 1; return b;
        }
        public static Label Label(string text, float size, Color color, bool bold = false)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = color, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 0, 0, 8) };
        }
        public static void Apply(Control root)
        {
            if (root is Form || root is Panel || root is TabPage || root is TableLayoutPanel || root is FlowLayoutPanel || root is GroupBox) { root.BackColor = (root.Tag as string) == "save-card" ? Surface : Background; root.ForeColor = Text; }
            if (root is Label || root is CheckBox || root is RadioButton) root.ForeColor = (root.Tag as string) == "save-heading" || (root.Tag as string) == "save-status" ? Accent : (root.Tag as string) == "save-subtitle" || (root.Tag as string) == "save-muted" ? Muted : Text;
            if (root is TextBox || root is ListBox || root is ComboBox || root is ListView) { root.BackColor = Surface; root.ForeColor = Text; }
            var button = root as Button;
            if (button != null) { button.FlatStyle = FlatStyle.Flat; button.BackColor = Surface; button.ForeColor = Text; button.FlatAppearance.BorderColor = Border; }
            foreach (Control child in root.Controls) Apply(child);
        }
    }

    sealed class MainWindow : Form
    {
        readonly TrayApplication app;
        readonly Panel content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 20, 28, 20), AutoScroll = true, BackColor = AppTheme.Background };
        readonly Dictionary<string, Button> navigation = new Dictionary<string, Button>();
        readonly Timer update = new Timer { Interval = 1000 };
        Label sessionGame, sessionTime, syncState, reviewState, detectionState;
        SavesWindow currentSaves;
        ListBox saveGameSelector;
        TextBox settingsName, settingsPassword;
        CheckBox settingsStartup;
        CheckBox settingsStartMinimized;
        Label footer;
        string page = "inicio";
        public MainWindow(TrayApplication app)
        {
            this.app = app; Text = "PhalkProfiles-Companion"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen; Size = new Size(1270, 800); MinimumSize = new Size(980, 650);
            BackColor = AppTheme.Background; ForeColor = AppTheme.Text; Font = new Font("Segoe UI", 9F);
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 218, BackColor = AppTheme.Sidebar, Padding = new Padding(16, 22, 16, 16) };
            var brand = new Panel { Dock = DockStyle.Top, Height = 90, BackColor = AppTheme.Sidebar };
            var mark = AppTheme.Label("P /", 19, AppTheme.Accent, true); mark.Location = new Point(1, 0); brand.Controls.Add(mark);
            var brandName = AppTheme.Label("PHALK PROFILES", 10, AppTheme.Text, true); brandName.Location = new Point(1, 43); brand.Controls.Add(brandName);
            var menu = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = AppTheme.Sidebar };
            AddNav(menu, "inicio", "Visão geral"); AddNav(menu, "jogos", "Jogos detectados"); AddNav(menu, "saves", "Saves e backups"); AddNav(menu, "conquistas", "Conquistas"); AddNav(menu, "conquistas-locais", "Conquistas locais"); AddNav(menu, "sincronizacao", "Sincronização"); AddNav(menu, "configuracoes", "Configurações");
            footer = AppTheme.Label("Executando em segundo plano", 8, AppTheme.Muted); footer.Dock = DockStyle.Bottom; footer.AutoSize = false; footer.Height = 40; footer.TextAlign = ContentAlignment.BottomLeft;
            sidebar.Controls.Add(menu); sidebar.Controls.Add(footer); sidebar.Controls.Add(brand);
            Controls.Add(content); Controls.Add(sidebar);
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
            RefreshNavigation(); update.Tick += delegate { RefreshLiveStatus(); }; update.Start();
        }
        void RefreshNavigation()
        {
            var labels = new Dictionary<string, string> { { "inicio", "Visão geral" }, { "jogos", "Jogos detectados" }, { "saves", "Saves e backups" }, { "conquistas", "Conquistas" }, { "conquistas-locais", "Conquistas locais" }, { "sincronizacao", "Sincronização" }, { "configuracoes", "Configurações" } };
            foreach (var pair in labels) navigation[pair.Key].Text = "   " + Localization.T(pair.Value);
            footer.Text = Localization.T("Executando em segundo plano");
        }
        void AddNav(FlowLayoutPanel container, string key, string text)
        {
            var button = new Button { Text = "   " + text, Width = 185, Height = 46, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AppTheme.Muted, BackColor = AppTheme.Sidebar, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 0, 5) };
            button.FlatAppearance.BorderSize = 0; button.Click += delegate { Navigate(key); }; navigation[key] = button; container.Controls.Add(button);
        }
        public void Navigate(string target)
        {
            if (currentSaves != null && !currentSaves.IsDisposed && !currentSaves.CanLeave()) return;
            currentSaves = null;
            page = target; sessionGame = null; sessionTime = null; syncState = null; reviewState = null; detectionState = null; saveGameSelector = null;
            foreach (var pair in navigation) { bool selected = pair.Key == target || target == "conquistas-configurar" && pair.Key == "conquistas" || target == "destino-backup" && pair.Key == "saves"; pair.Value.BackColor = selected ? AppTheme.Surface : AppTheme.Sidebar; pair.Value.ForeColor = selected ? AppTheme.Accent : AppTheme.Muted; }
            foreach (Control old in content.Controls.Cast<Control>().ToArray()) { content.Controls.Remove(old); old.Dispose(); }
            if (target == "jogos") BuildGames(); else if (target == "saves") BuildSaves(); else if (target == "destino-backup") BuildBackupDestination(); else if (target == "conquistas") BuildAchievements(); else if (target == "conquistas-locais") BuildLocalAchievements(); else if (target == "conquistas-configurar") BuildLocalAchievementEditor(); else if (target == "sincronizacao") BuildSync(); else if (target == "configuracoes") BuildSettings(); else BuildOverview();
            Localization.Apply(content);
            RefreshLiveStatus();
        }
        Panel Page(string title, string subtitle)
        {
            var body = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Background, AutoScroll = true };
            var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 100, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = AppTheme.Background };
            header.Controls.Add(AppTheme.Label(title, 21, AppTheme.Text, true)); header.Controls.Add(AppTheme.Label(subtitle, 10, AppTheme.Muted));
            content.Controls.Add(body); content.Controls.Add(header); return body;
        }
        static Panel Card(int height)
        {
            var card = new Panel { Dock = DockStyle.Top, Height = height, BackColor = AppTheme.Surface, Padding = new Padding(20), Margin = new Padding(0, 0, 0, 14) };
            return card;
        }
        static FlowLayoutPanel CardContent(Panel card)
        {
            var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = AppTheme.Surface, AutoScroll = true };
            card.Controls.Add(p); return p;
        }
        static FlowLayoutPanel Actions()
        {
            return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 10, 0, 0), BackColor = AppTheme.Surface };
        }
        void BuildOverview()
        {
            var body = Page("Visão geral", "Sua atividade, seus jogos e seus backups em um só lugar.");
            var session = Card(205); var s = CardContent(session); s.Controls.Add(AppTheme.Label("SESSÃO ATUAL", 9, AppTheme.Accent, true)); sessionGame = AppTheme.Label("", 17, AppTheme.Text, true); s.Controls.Add(sessionGame); sessionTime = AppTheme.Label("", 12, AppTheme.Muted); s.Controls.Add(sessionTime); detectionState = AppTheme.Label("", 9, AppTheme.Muted); s.Controls.Add(detectionState);
            var gap = new Panel { Dock = DockStyle.Top, Height = 16, BackColor = AppTheme.Background };
            var quick = Card(200); var q = CardContent(quick); q.Controls.Add(AppTheme.Label("Acesso rápido", 13, AppTheme.Text, true)); q.Controls.Add(AppTheme.Label("Configure seus saves, revise detecções ou atualize seu perfil.", 9, AppTheme.Muted));
            var actions = Actions(); var saves = AppTheme.Button("Gerenciar saves", true); saves.Click += delegate { Navigate("saves"); }; actions.Controls.Add(saves);
            var games = AppTheme.Button("Ver jogos"); games.Click += delegate { Navigate("jogos"); }; actions.Controls.Add(games);
            var reviews = AppTheme.Button("Revisar saves detectados"); reviews.Click += delegate { app.TriggerReview(); RefreshLiveStatus(); }; actions.Controls.Add(reviews); q.Controls.Add(actions);
            var notification = AppTheme.Button("Testar notificação"); notification.Click += delegate { app.TestNotification(); }; actions.Controls.Add(notification);
            reviewState = AppTheme.Label("", 9, AppTheme.Muted); q.Controls.Add(reviewState);
            body.Controls.Add(quick); body.Controls.Add(gap); body.Controls.Add(session);
        }
        void BuildGames()
        {
            var body = Page("Jogos detectados", "Jogos instalados, atalhos da Steam e jogos adicionados manualmente.");
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 57, BackColor = AppTheme.Background };
            var search = new TextBox { Width = 300, Height = 30, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 7, 12, 0) };
            var refresh = AppTheme.Button("Atualizar lista"); var add = AppTheme.Button("Adicionar jogo...", true);
            var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, BorderStyle = BorderStyle.FixedSingle };
            list.Columns.Add("Jogo", 290); list.Columns.Add("Origem", 130); list.Columns.Add("Localização", 450);
            var count = AppTheme.Label("", 9, AppTheme.Muted); count.AutoSize = false; count.Dock = DockStyle.Bottom; count.Height = 28;
            var data = new List<Game>();
            Action render = delegate {
                list.BeginUpdate(); list.Items.Clear(); string filter = search.Text.Trim();
                foreach (var game in data.Where(g => String.IsNullOrEmpty(filter) || g.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0)) {
                    var row = new ListViewItem(new[] { game.Name, game.Platform ?? (game.Id.StartsWith("steamshortcut_") ? Localization.T("Atalho Steam") : "Steam"), game.Location ?? game.Executable ?? "" }); row.Tag = game; list.Items.Add(row);
                }
                count.Text = Localization.Format("{0} de {1} jogos", "{0} of {1} games", list.Items.Count, data.Count); list.EndUpdate();
            };
            Action load = delegate { try { data = app.GamesForDisplay(); render(); } catch (Exception ex) { Localization.Show(this, ex.Message, "Jogos detectados", MessageBoxButtons.OK, MessageBoxIcon.Error); } };
            search.TextChanged += delegate { render(); }; refresh.Click += delegate { load(); }; add.Click += delegate { AddManualGame(load); };
            tools.Controls.Add(new Label { Text = "Pesquisar", AutoSize = true, ForeColor = AppTheme.Muted, Margin = new Padding(0, 11, 8, 0) }); tools.Controls.Add(search); tools.Controls.Add(refresh); tools.Controls.Add(add); body.Controls.Add(list); body.Controls.Add(count); body.Controls.Add(tools); load();
        }
        void AddManualGame(Action reload)
        {
            using (var picker = new OpenFileDialog { Filter = Localization.T("Executáveis (*.exe)|*.exe"), Title = Localization.T("Escolha o executável do jogo") }) {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                using (var dialog = new Form { Text = "Adicionar jogo", Width = 470, Height = 200, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = AppTheme.Background, ForeColor = AppTheme.Text }) {
                    var label = AppTheme.Label("Nome do jogo", 10, AppTheme.Text); label.Location = new Point(20, 18);
                    var input = new TextBox { Left = 20, Top = 47, Width = 410, Text = System.IO.Path.GetFileNameWithoutExtension(picker.FileName), BackColor = AppTheme.Surface, ForeColor = AppTheme.Text };
                    var save = AppTheme.Button("Adicionar", true); save.Location = new Point(20, 90); save.DialogResult = DialogResult.OK;
                    dialog.Controls.Add(label); dialog.Controls.Add(input); dialog.Controls.Add(save); dialog.AcceptButton = save; Localization.Apply(dialog);
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try { ManualGames.Add(input.Text, picker.FileName); reload(); } catch (Exception ex) { Localization.Show(this, ex.Message, "Adicionar jogo", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }
            }
        }
        void BuildSaves()
        {
            var body = Page("Saves e backups", "Configure o destino e escolha um jogo para gerenciar seus saves.");
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 55, Padding = new Padding(0, 5, 0, 0), WrapContents = false, BackColor = AppTheme.Surface, AutoScroll = true, Tag = "save-card" };
            var select = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 44, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text };
            saveGameSelector = select;
            var refresh = AppTheme.Button("Atualizar jogos"); var review = AppTheme.Button("Revisar detecções");
            var host = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Background, AutoScroll = true };
            var gamePane = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(12), Margin = new Padding(0, 0, 14, 0), Tag = "save-card" };
            var gameTitle = AppTheme.Label("JOGOS", 9, AppTheme.Accent, true); gameTitle.Dock = DockStyle.Top; gamePane.Controls.Add(select); gamePane.Controls.Add(gameTitle);
            var mainArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AppTheme.Background, Padding = new Padding(0, 4, 0, 0) };
            mainArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 265)); mainArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); mainArea.Controls.Add(gamePane, 0, 0); mainArea.Controls.Add(host, 1, 0);
            bool suppressSelection = false; int previousSelection = -1; var configuredSaves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action renderSelection = delegate {
                foreach (Control old in host.Controls.Cast<Control>().ToArray()) { host.Controls.Remove(old); old.Dispose(); }
                currentSaves = null;
                var choice = select.SelectedItem as GameChoice;
                if (choice == null) { host.Controls.Add(new Label { Text = Localization.Format("Selecione um jogo na lista para configurar ou gerenciar seus saves.", "Select a game from the list to set up or manage its saves."), ForeColor = AppTheme.Muted, Dock = DockStyle.Top, Height = 50, TextAlign = ContentAlignment.MiddleLeft }); return; }
                try {
                    var view = new SavesWindow(app.SavesForDisplay(), choice.Game, app.GameIsRunning) { TopLevel = false, FormBorderStyle = FormBorderStyle.None, MinimumSize = Size.Empty, Dock = DockStyle.Fill };
                    view.BackupRemoved += delegate { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if (!IsDisposed && page == "saves") Navigate("saves"); }); };
                    view.ConfigurationSaved += delegate { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if (!IsDisposed && page == "saves") { Navigate("saves"); SelectSaveGame(choice.Game.Id); } }); };
                    AppTheme.Apply(view); Localization.Apply(view); host.Controls.Add(view); currentSaves = view; view.Show();
                } catch (Exception ex) { Localization.Show(this, ex.Message, "Saves e backups", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            Action load = delegate {
                if (currentSaves != null && !currentSaves.IsDisposed && !currentSaves.CanLeave()) return;
                string selectedId = select.SelectedItem is GameChoice ? ((GameChoice)select.SelectedItem).Game.Id : null;
                try {
                    var manager = app.SavesForDisplay();
                    var detected = app.GamesForDisplay();
                    var allGames = detected.Concat(manager.ConfiguredGames(detected)).Where(g => g != null).GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                    configuredSaves = new HashSet<string>(allGames.Where(manager.HasConfiguredSaves).Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
                    var games = allGames.OrderByDescending(g => configuredSaves.Contains(g.Id)).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                    suppressSelection = true;
                    select.Items.Clear(); foreach (var game in games) select.Items.Add(new GameChoice(game));
                    int found = -1; for (int i = 0; i < select.Items.Count; i++) if (((GameChoice)select.Items[i]).Game.Id == selectedId) found = i;
                    if (found < 0) { found = games.FindIndex(g => configuredSaves.Contains(g.Id)); if (found < 0 && select.Items.Count > 0) found = 0; }
                    select.SelectedIndex = found;
                    previousSelection = select.SelectedIndex; suppressSelection = false; renderSelection();
                } catch (Exception ex) { Localization.Show(this, ex.Message, "Saves e backups", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                finally { suppressSelection = false; }
            };
            select.DrawItem += delegate(object sender, DrawItemEventArgs e) {
                e.DrawBackground(); if (e.Index < 0) return; var choice = select.Items[e.Index] as GameChoice; if (choice == null) return;
                bool selected = (e.State & DrawItemState.Selected) != 0; using (var bg = new SolidBrush(selected ? Color.FromArgb(250, 235, 236) : AppTheme.Surface)) e.Graphics.FillRectangle(bg, e.Bounds);
                if (selected) using (var marker = new SolidBrush(AppTheme.Accent)) e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top + 5, 3, e.Bounds.Height - 10);
                using (var titleFont = new Font("Segoe UI", 9, FontStyle.Bold)) using (var storeFont = new Font("Segoe UI", 8)) {
                    Color titleColor = configuredSaves.Contains(choice.Game.Id) ? Color.FromArgb(48, 126, 78) : AppTheme.Text;
                    TextRenderer.DrawText(e.Graphics, choice.Game.Name, titleFont, new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 5, e.Bounds.Width - 18, 18), titleColor, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                    TextRenderer.DrawText(e.Graphics, choice.Game.Id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase) ? "Steam shortcut" : choice.Game.Platform ?? "Steam", storeFont, new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 23, e.Bounds.Width - 18, 16), AppTheme.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                }
                e.DrawFocusRectangle();
            };
            select.SelectedIndexChanged += delegate {
                if (suppressSelection) return;
                if (currentSaves != null && !currentSaves.IsDisposed && !currentSaves.CanLeave()) { suppressSelection = true; select.SelectedIndex = previousSelection; suppressSelection = false; return; }
                previousSelection = select.SelectedIndex; renderSelection();
            };
            refresh.Click += delegate { load(); }; review.Click += delegate { if (currentSaves != null && !currentSaves.CanLeave()) return; app.TriggerReview(); load(); };
            var managerGlobal = app.SavesForDisplay();
            var destination = new Panel { Dock = DockStyle.Top, Height = 160, Padding = new Padding(18, 8, 18, 8), BackColor = AppTheme.Surface, Tag = "save-card" };
            var destinationTitle = AppTheme.Label("DESTINO DO BACKUP", 10, AppTheme.Accent, true); destinationTitle.Location = new Point(18, 7); destinationTitle.Tag = "save-heading";
            var destinationHelp = AppTheme.Label("O destino vale para todos os jogos.", 9, AppTheme.Muted); destinationHelp.Location = new Point(18, 30); destinationHelp.Tag = "save-muted";
            var destinationStatus = AppTheme.Label("", 9, AppTheme.Accent); destinationStatus.Location = new Point(18, 52); destinationStatus.Tag = "save-status";
            Action refreshDestination = delegate { string value = managerGlobal.Destination; destinationStatus.Text = Localization.Format("Destino: {0}   |   Backups pendentes: {1}", "Destination: {0}   |   Pending backups: {1}", value == "Local folder" ? Localization.Format("Pasta local — {0}", "Local folder — {0}", managerGlobal.LocalFolder) : value == "Not configured" ? Localization.Format("não configurado", "not configured") : value, managerGlobal.PendingCount); };
            var chooseDestination = AppTheme.Button("Configure Backup"); var retry = AppTheme.Button("Reenviar backups pendentes");
            chooseDestination.Click += delegate { Navigate("destino-backup"); };
            retry.Click += async delegate { retry.Enabled = false; try { await Task.Run(delegate { managerGlobal.Retry(); }); Localization.Show(this, Localization.Format("Backups pendentes: {0}", "Pending backups: {0}", managerGlobal.PendingCount), "Saves e backups"); } catch (Exception ex) { Localization.Show(this, ex.Message, "Saves e backups", MessageBoxButtons.OK, MessageBoxIcon.Error); } finally { if (!destination.IsDisposed) { retry.Enabled = true; refreshDestination(); } } };
            EventHandler cloudChanged = delegate { if (!destination.IsDisposed && destination.IsHandleCreated) try { destination.BeginInvoke((MethodInvoker)delegate { if (!destination.IsDisposed) refreshDestination(); }); } catch (InvalidOperationException) { } };
            managerGlobal.CloudChanged += cloudChanged; destination.Disposed += delegate { managerGlobal.CloudChanged -= cloudChanged; };
            destination.Controls.Add(toolbar); destination.Controls.Add(destinationTitle); destination.Controls.Add(destinationHelp); destination.Controls.Add(destinationStatus); refreshDestination();
            CloudUsageView usage = null;
            if (managerGlobal.Destination == "Phalk Profiles Cloud Saves") { usage = new CloudUsageView(managerGlobal); toolbar.Controls.Add(usage.RefreshButton); }
            toolbar.Controls.Add(chooseDestination); toolbar.Controls.Add(retry); toolbar.Controls.Add(refresh); toolbar.Controls.Add(review);
            body.Controls.Add(mainArea); body.Controls.Add(destination); if (usage != null) body.Controls.Add(usage); load();
        }
        void BuildBackupDestination()
        {
            var body = Page(Localization.Format("Escolher destino", "Choose destination"), Localization.Format("Defina onde os backups de save serão armazenados.", "Set where your save backups are stored."));
            var editor = new BackupDestinationView(app.SavesForDisplay()) { Dock = DockStyle.Fill };
            editor.BackRequested += delegate { Navigate("saves"); };
            editor.Saved += delegate { Navigate("saves"); };
            body.Controls.Add(editor);
        }
        sealed class GameChoice { public Game Game; public GameChoice(Game game) { Game = game; } public override string ToString() { string store = Game.Id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase) ? "Steam shortcut" : Game.Platform ?? "Steam"; return Game.Name + "  ·  " + store; } }
        void RefreshSaveConfiguration(string gameId) { Navigate("saves"); SelectSaveGame(gameId); }
        public bool SelectSaveGame(string id)
        {
            if (page != "saves" || saveGameSelector == null || saveGameSelector.IsDisposed) return false;
            for (int i = 0; i < saveGameSelector.Items.Count; i++) {
                var choice = saveGameSelector.Items[i] as GameChoice;
                if (choice != null && choice.Game.Id == id) { saveGameSelector.SelectedIndex = i; return saveGameSelector.SelectedItem == choice; }
            }
            var game = app.GamesForDisplay().FirstOrDefault(g => g.Id == id);
            if (game != null) {
                if (currentSaves != null && !currentSaves.IsDisposed && !currentSaves.CanLeave()) return false;
                int index = saveGameSelector.Items.Add(new GameChoice(game));
                saveGameSelector.SelectedIndex = index;
                return saveGameSelector.SelectedItem is GameChoice && ((GameChoice)saveGameSelector.SelectedItem).Game.Id == id;
            }
            Localization.Show(this, "O jogo não está mais na lista de jogos detectados. Atualize a lista ou adicione-o manualmente.", "Saves e backups");
            return false;
        }
        void BuildAchievements()
        {
            var body = Page("Conquistas", "Configure o envio de conquistas para o Phalk Profiles.");
            var card = Card(820); var p = CardContent(card);
            p.Controls.Add(AppTheme.Label("Steam", 14, AppTheme.Text, true));
            var enabled = new CheckBox { Text = "Enviar conquistas da Steam junto com o tempo de jogo", AutoSize = true, Checked = app.SteamAchievementsEnabled, ForeColor = AppTheme.Text, Margin = new Padding(0, 4, 0, 12) };
            p.Controls.Add(enabled);
            p.Controls.Add(AppTheme.Label("Usa os dados locais da conta Steam ativa, sem chave da Steam Web API.", 9, AppTheme.Muted));
            p.Controls.Add(AppTheme.Label("Algumas conquistas podem não estar disponíveis no cache da Steam.", 9, AppTheme.Muted));
            p.Controls.Add(AppTheme.Label("GOG Galaxy", 14, AppTheme.Text, true));
            var gog = new CheckBox { Text = "Enviar conquistas do GOG Galaxy", AutoSize = true, Checked = app.GogAchievementsEnabled, ForeColor = AppTheme.Text, Margin = new Padding(0, 4, 0, 12) };
            p.Controls.Add(gog);
            p.Controls.Add(AppTheme.Label("Usa o banco local do GOG Galaxy e jogos GOG detectados neste PC.", 9, AppTheme.Muted));
            var local = app.LocalAchievementSettings();
            var localEnabled = new CheckBox { Text = "Enviar conquistas locais de emuladores", AutoSize = true, Checked = local.Enabled, ForeColor = AppTheme.Text, Margin = new Padding(0, 4, 0, 12) };
            p.Controls.Add(localEnabled);
            var localNotifications = new CheckBox { Text = "Exibir notificações de conquistas locais", AutoSize = true, Checked = local.NotificationsEnabled, ForeColor = AppTheme.Text, Margin = new Padding(0, 0, 0, 12) };
            p.Controls.Add(localNotifications);
            var testOverlay = AppTheme.Button("Testar notificação de conquista"); p.Controls.Add(testOverlay);
            testOverlay.Click += delegate { app.TestAchievementNotification(); };
            p.Controls.Add(AppTheme.Label("O overlay aparece sobre jogos em janela sem bordas (windowed fullscreen); não funciona em tela cheia exclusiva.", 9, AppTheme.Muted));
            var discover = AppTheme.Button("Detectar e revisar associações..."); p.Controls.Add(discover);
            discover.Click += async delegate {
                discover.Enabled = false;
                try {
                    var result = await app.DiscoverLocalAchievements();
                    if (IsDisposed) return;
                    if (result == null) { Localization.Show(this, "A detecção já está em andamento. Tente novamente em instantes.", "Conquistas locais"); return; }
                    if (result.Ambiguous.Count > 0) ReviewLocalAssociations(result.Ambiguous);
                    else if (result.Automatic.Count > result.Applied) Localization.Show(this, "A sincronização está em andamento. A detecção será aplicada automaticamente em instantes.", "Conquistas locais");
                    else Localization.Show(this, Localization.Format("{0} jogo(s) configurado(s) automaticamente. Nenhuma associação precisa de revisão.", "{0} game(s) configured automatically. No matches need review.", result.Applied), "Conquistas locais");
                } catch (Exception ex) { if (!IsDisposed) Localization.Show(this, ex.Message, "Conquistas locais", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                finally { if (!discover.IsDisposed) discover.Enabled = true; }
            };
            var configure = AppTheme.Button("Configurar jogos e arquivos locais..."); p.Controls.Add(configure);
            configure.Click += delegate { Navigate("conquistas-configurar"); };
            var viewLocal = AppTheme.Button("Ver conquistas locais"); p.Controls.Add(viewLocal); viewLocal.Click += delegate { Navigate("conquistas-locais"); };
            p.Controls.Add(AppTheme.Label("Jogos compatíveis são identificados automaticamente; associações duvidosas pedem confirmação.", 9, AppTheme.Muted));
            var save = AppTheme.Button("Salvar configurações", true); p.Controls.Add(save);
            save.Click += delegate { try { app.SetSteamAchievements(enabled.Checked); app.SetGogAchievements(gog.Checked); var updated = app.LocalAchievementSettings(); updated.Enabled = localEnabled.Checked; updated.NotificationsEnabled = localNotifications.Checked; app.SaveLocalAchievementSettings(updated); Localization.Show(this, "Configurações salvas.", Text); } catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); } };
            body.Controls.Add(card);
        }
        sealed class LocalAchievementChoice {
            public string Id, Name; public LocalAchievementGame Config; public Game Game;
            public override string ToString() { return Name; }
        }
        void BuildLocalAchievements()
        {
            var body = Page("Conquistas locais", "Veja as conquistas encontradas nos arquivos locais dos jogos.");
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, WrapContents = false, AutoScroll = true, BackColor = AppTheme.Background };
            var games = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 44, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text };
            var filter = new ComboBox { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, Margin = new Padding(0, 7, 12, 0) };
            filter.Items.AddRange(new object[] { Localization.T("Todas"), Localization.T("Desbloqueadas"), Localization.T("Bloqueadas"), Localization.T("Não informado") }); filter.SelectedIndex = 0;
            var reload = AppTheme.Button("Atualizar lista"); tools.Controls.Add(filter); tools.Controls.Add(reload);
            var source = new Label { Dock = DockStyle.Top, Height = 62, ForeColor = AppTheme.Muted, AutoEllipsis = true, Padding = new Padding(0, 4, 0, 0) };
            var summary = new Label { Dock = DockStyle.Bottom, Height = 35, ForeColor = AppTheme.Muted, TextAlign = ContentAlignment.MiddleLeft };
            var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, BorderStyle = BorderStyle.FixedSingle };
            list.Columns.Add(Localization.T("Conquista"), 220); list.Columns.Add(Localization.T("Estado"), 135); list.Columns.Add(Localization.T("Desbloqueada em"), 145); list.Columns.Add(Localization.T("Descrição"), 440);
            var gamePane = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(12), Margin = new Padding(0, 0, 14, 0), Tag = "save-card" };
            var gameTitle = AppTheme.Label("JOGOS", 9, AppTheme.Accent, true); gameTitle.Dock = DockStyle.Top; gamePane.Controls.Add(games); gamePane.Controls.Add(gameTitle);
            var resultsPane = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = AppTheme.Background, ColumnCount = 1, RowCount = 4 };
            resultsPane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); resultsPane.RowStyles.Add(new RowStyle(SizeType.AutoSize)); resultsPane.RowStyles.Add(new RowStyle(SizeType.AutoSize)); resultsPane.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); resultsPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            resultsPane.Controls.Add(tools, 0, 0); resultsPane.Controls.Add(source, 0, 1); resultsPane.Controls.Add(list, 0, 2); resultsPane.Controls.Add(summary, 0, 3);
            var mainArea = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = AppTheme.Background, ColumnCount = 2, RowCount = 1 };
            mainArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 265)); mainArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); mainArea.Controls.Add(gamePane, 0, 0); mainArea.Controls.Add(resultsPane, 1, 0);
            var images = new ImageList { ImageSize = new Size(32, 32), ColorDepth = ColorDepth.Depth32Bit }; list.SmallImageList = images; var imageHandle = images.Handle;
            body.Disposed += delegate { images.Dispose(); };
            LocalAchievementViewData data = null; int generation = 0; bool loading = false, suppress = false; string lastVersion = null, settingsVersion = null;
            Action render = delegate {
                if (list.IsDisposed) return;
                list.BeginUpdate(); list.Items.Clear(); images.Images.Clear();
                var choice = games.SelectedItem as LocalAchievementChoice;
                using (var icon = AchievementGameIcon.Load(choice == null ? null : choice.Game)) {
                    foreach (var tier in new double?[] { null, 100, 30, 10 }) {
                        using (var tinted = AchievementGameIcon.Tint(icon, AchievementGameIcon.ColorFor(tier, tier.HasValue), 32)) images.Images.Add(tinted);
                    }
                }
                if (data != null) foreach (var item in data.Items.OrderByDescending(x => x.Unlocked == true).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)) {
                    if (filter.SelectedIndex == 1 && item.Unlocked != true || filter.SelectedIndex == 2 && item.Unlocked != false || filter.SelectedIndex == 3 && item.Unlocked != null) continue;
                    string state = item.Unlocked == true ? Localization.T("Desbloqueada") : item.Unlocked == false ? Localization.T("Bloqueada") : Localization.T("Não informado");
                    string name = item.Name + (item.HasDefinition ? "" : "  " + Localization.T("(sem definição)"));
                    var row = new ListViewItem(new[] { name, state, item.UnlockTimeUtc.HasValue ? item.UnlockTimeUtc.Value.ToLocalTime().ToString("g") : "—", item.Description ?? "" });
                    row.ImageIndex = item.Unlocked != true ? 0 : AchievementGameIcon.Tier(item.Percentage);
                    if (item.Unlocked == true) row.ForeColor = AchievementGameIcon.ColorFor(item.Percentage, true); list.Items.Add(row);
                }
                if (data != null) summary.Text = Localization.Format("{0} exibida(s) • {1} desbloqueada(s) • {2} com estado não informado", "{0} shown • {1} unlocked • {2} with unknown state", list.Items.Count, data.Items.Count(x => x.Unlocked == true), data.Items.Count(x => x.Unlocked == null));
                list.EndUpdate();
            };
            Action<bool> read = async delegate(bool force) {
                var choice = games.SelectedItem as LocalAchievementChoice; if (choice == null || list.IsDisposed) return;
                string version;
                try { version = LocalAchievements.ObservationVersion(choice.Config); } catch (Exception ex) { summary.Text = ex.Message; return; }
                if (!force && (loading || version == lastVersion)) return;
                int request = ++generation; loading = true; summary.Text = Localization.T("Lendo conquistas locais...");
                try {
                    var loaded = await Task.Run(delegate { return LocalAchievements.ReadView(choice.Config); });
                    if (list.IsDisposed || request != generation) return;
                    data = loaded; lastVersion = version;
                    string progress = loaded.Ambiguous ? Localization.T("Mais de um arquivo encontrado; confirme a associação em Conquistas.") : loaded.ProgressFiles.Count == 0 ? Localization.T("Nenhum arquivo de progresso encontrado") : String.Join("; ", loaded.ProgressFiles);
                    string definitions = loaded.MissingDefinitions ? Localization.T("Não encontradas") : choice.Config.DefinitionsFile;
                    source.Text = Localization.Format("Progresso: {0}\nDefinições: {1}", "Progress: {0}\nDefinitions: {1}", progress, definitions);
                    render();
                } catch (Exception ex) { if (!list.IsDisposed && request == generation) { data = null; list.Items.Clear(); source.Text = ""; summary.Text = Localization.Format("Não foi possível ler as conquistas: {0}", "Could not read achievements: {0}", ex.Message); } }
                finally { if (request == generation) loading = false; }
            };
            Action loadGames = delegate {
                string previous = games.SelectedItem is LocalAchievementChoice ? ((LocalAchievementChoice)games.SelectedItem).Id : null;
                try {
                    string before = LocalAchievements.SettingsVersion(); var config = app.LocalAchievementSettings(); string after = LocalAchievements.SettingsVersion(); settingsVersion = before == after ? after : null; var names = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    var detected = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
                    try { foreach (var game in app.GamesForDisplay()) { names[game.Id] = game.Name; detected[game.Id] = game; } } catch { }
                    config = LocalAchievements.UniqueSources(config, names.Keys);
                    var choices = new List<LocalAchievementChoice>();
                    foreach (var pair in config.Games) {
                        if (LocalAchievements.IsUnconfigured(pair.Value)) continue;
                        string name; if (!names.TryGetValue(pair.Key, out name)) name = pair.Value.Name;
                        if (String.IsNullOrWhiteSpace(name)) name = String.IsNullOrWhiteSpace(pair.Value.AppId) ? pair.Key : pair.Value.AppId;
                        Game game; detected.TryGetValue(pair.Key, out game);
                        choices.Add(new LocalAchievementChoice { Id=pair.Key, Name=name, Config=pair.Value, Game=game });
                    }
                    suppress = true; games.Items.Clear(); foreach (var choice in choices.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)) games.Items.Add(choice);
                    int index = -1; for (int i=0;i<games.Items.Count;i++) if (((LocalAchievementChoice)games.Items[i]).Id == previous) index=i;
                    games.SelectedIndex = index >= 0 ? index : games.Items.Count > 0 ? 0 : -1; suppress = false;
                    generation++; loading = false; data = null; lastVersion = null; list.Items.Clear(); source.Text = "";
                    if (games.SelectedIndex < 0) summary.Text = Localization.T("Nenhum jogo com conquistas locais detectado. Aguarde a detecção ou revise as associações em Conquistas."); else read(true);
                } catch (Exception ex) { suppress = false; summary.Text = ex.Message; }
            };
            games.DrawItem += delegate(object sender, DrawItemEventArgs e) {
                e.DrawBackground(); if (e.Index < 0) return; var choice = games.Items[e.Index] as LocalAchievementChoice; if (choice == null) return;
                bool selected = (e.State & DrawItemState.Selected) != 0; using (var bg = new SolidBrush(selected ? Color.FromArgb(250, 235, 236) : AppTheme.Surface)) e.Graphics.FillRectangle(bg, e.Bounds);
                if (selected) using (var marker = new SolidBrush(AppTheme.Accent)) e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top + 5, 3, e.Bounds.Height - 10);
                string store = choice.Game == null ? Localization.T("Conquistas locais") : choice.Game.Id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase) ? "Steam shortcut" : choice.Game.Platform ?? "Steam";
                using (var titleFont = new Font("Segoe UI", 9, FontStyle.Bold)) using (var storeFont = new Font("Segoe UI", 8)) {
                    TextRenderer.DrawText(e.Graphics, choice.Name, titleFont, new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 5, e.Bounds.Width - 18, 18), AppTheme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                    TextRenderer.DrawText(e.Graphics, store, storeFont, new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 23, e.Bounds.Width - 18, 16), AppTheme.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                }
                e.DrawFocusRectangle();
            };
            games.SelectedIndexChanged += delegate { if (!suppress) { generation++; loading = false; data = null; lastVersion = null; list.Items.Clear(); source.Text = ""; read(true); } };
            filter.SelectedIndexChanged += delegate { render(); }; reload.Click += delegate { loadGames(); };
            var watcher = new Timer { Interval = 5000 }; watcher.Tick += delegate { try { if (LocalAchievements.SettingsVersion() != settingsVersion) loadGames(); else read(false); } catch (Exception ex) { if (!summary.IsDisposed) summary.Text = ex.Message; } }; watcher.Start(); body.Disposed += delegate { watcher.Stop(); watcher.Dispose(); generation++; };
            body.Controls.Add(mainArea); loadGames();
        }
        void BuildLocalAchievementEditor()
        {
            var body = Page("Conquistas locais", "Associe arquivos de progresso e definições aos jogos.");
            var editor = new LocalAchievementsWindow(app, app.LocalAchievementSettings()) { Dock = DockStyle.Fill };
            editor.BackRequested += delegate { Navigate("conquistas"); };
            body.Controls.Add(editor);
        }
        sealed class LocalDiscoveryChoice {
            public LocalDiscoveryOption Option;
            public override string ToString() { return Option.Game.Name + "  |  App ID: " + (Option.Config.AppId ?? "") + "  |  " + (String.IsNullOrEmpty(Option.Config.StateFile) ? Localization.T("Arquivo ainda não encontrado") : Option.Config.StateFile) + "  |  " + Option.Config.DefinitionsFile; }
        }
        void ReviewLocalAssociations(List<LocalDiscoveryOption> options)
        {
            using (var dialog = new Form { Text = Localization.T("Revisar associações de conquistas"), Width = 900, Height = 510, StartPosition = FormStartPosition.CenterParent, BackColor = AppTheme.Background, ForeColor = AppTheme.Text }) {
                var info = new Label { Dock = DockStyle.Top, Height = 70, Padding = new Padding(14, 12, 14, 0), Text = Localization.T("Algumas associações precisam de confirmação. Selecione um jogo e confira os arquivos antes de confirmar.") };
                var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text };
                foreach (var option in options.OrderBy(x => x.Game.Name, StringComparer.CurrentCultureIgnoreCase)) list.Items.Add(new LocalDiscoveryChoice { Option = option });
                var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(10, 6, 0, 0), BackColor = AppTheme.Background };
                var confirm = AppTheme.Button("Confirmar associação", true); confirm.Enabled = false; var close = AppTheme.Button("Fechar");
                list.SelectedIndexChanged += delegate { confirm.Enabled = list.SelectedItem != null; };
                confirm.Click += delegate {
                    var choice = list.SelectedItem as LocalDiscoveryChoice; if (choice == null) return;
                    string prompt = Localization.Format("Associar as conquistas a {0}?\n\nProgresso: {1}\n\nDefinições: {2}", "Associate achievements with {0}?\n\nProgress: {1}\n\nDefinitions: {2}", choice.Option.Game.Name, String.IsNullOrEmpty(choice.Option.Config.StateFile) ? Localization.T("Arquivo ainda não encontrado") : choice.Option.Config.StateFile, choice.Option.Config.DefinitionsFile);
                    if (Localization.Show(dialog, prompt, "Confirmar associação", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try { app.ConfirmLocalAchievement(choice.Option); for (int i = list.Items.Count - 1; i >= 0; i--) if (((LocalDiscoveryChoice)list.Items[i]).Option.Game.Id == choice.Option.Game.Id) list.Items.RemoveAt(i); if (list.Items.Count == 0) dialog.Close(); }
                    catch (Exception ex) { Localization.Show(dialog, ex.Message, "Conquistas locais", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };
                close.Click += delegate { dialog.Close(); }; actions.Controls.Add(confirm); actions.Controls.Add(close); dialog.Controls.Add(list); dialog.Controls.Add(actions); dialog.Controls.Add(info); AppTheme.Apply(dialog); Localization.Apply(dialog); dialog.ShowDialog(this);
            }
        }
        void BuildSync()
        {
            var body = Page("Sincronização", "Envie seus jogos e acompanhe a atividade no Phalk Profiles.");
            var card = Card(245); var p = CardContent(card); p.Controls.Add(AppTheme.Label("Sincronizar perfil", 14, AppTheme.Text, true));
            p.Controls.Add(AppTheme.Label("Envia jogos e tempos detectados para a conta configurada.", 10, AppTheme.Muted)); syncState = AppTheme.Label("", 10, AppTheme.Accent); p.Controls.Add(syncState);
            var a = Actions(); var sync = AppTheme.Button("Sincronizar agora", true); sync.Click += delegate { app.TriggerSync(); RefreshLiveStatus(); }; a.Controls.Add(sync);
            var open = AppTheme.Button("Abrir meu perfil"); open.Click += delegate { System.Diagnostics.Process.Start("https://www.phalk.net/profiles/"); }; a.Controls.Add(open); p.Controls.Add(a);
            var gap = new Panel { Dock = DockStyle.Top, Height = 16, BackColor = AppTheme.Background };
            var reverse = Card(190); var r = CardContent(reverse); r.Controls.Add(AppTheme.Label("Restaurar tempo na Steam", 14, AppTheme.Text, true)); r.Controls.Add(AppTheme.Label("Aplica aos atalhos Steam os tempos maiores encontrados no perfil. Feche a Steam antes de continuar.", 10, AppTheme.Muted));
            var restore = AppTheme.Button("Aplicar tempo aos atalhos"); restore.Click += delegate { app.TriggerReverseSync(); }; r.Controls.Add(restore);
            body.Controls.Add(reverse); body.Controls.Add(gap); body.Controls.Add(card);
        }
        void BuildSettings()
        {
            var body = Page("Configurações", "Gerencie sua conta e o início automático do aplicativo.");
            var card = Card(570); var p = CardContent(card); p.Controls.Add(AppTheme.Label("Conta Phalk Profiles", 14, AppTheme.Text, true)); p.Controls.Add(AppTheme.Label("A senha é protegida pela conta do Windows.", 9, AppTheme.Muted));
            p.Controls.Add(AppTheme.Label("Usuário", 9, AppTheme.Text, true)); var name = new TextBox { Text = app.Username, Width = 350, BackColor = AppTheme.Background, ForeColor = AppTheme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, 14) }; settingsName = name; p.Controls.Add(name);
            p.Controls.Add(AppTheme.Label("Senha", 9, AppTheme.Text, true)); var password = new TextBox { Text = app.Password, Width = 350, UseSystemPasswordChar = true, BackColor = AppTheme.Background, ForeColor = AppTheme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, 14) }; settingsPassword = password; p.Controls.Add(password);
            var startupOptions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 0, 0, 12), BackColor = AppTheme.Surface };
            var startup = new CheckBox { Text = "Iniciar junto com o Windows", AutoSize = true, Checked = app.StartupEnabled, ForeColor = AppTheme.Text, Margin = new Padding(0, 0, 18, 0) };
            var minimized = new CheckBox { Text = "Iniciar minimizado na bandeja", AutoSize = true, Checked = app.StartMinimized, ForeColor = AppTheme.Text, Margin = new Padding(0) };
            settingsStartup = startup; settingsStartMinimized = minimized; startupOptions.Controls.Add(startup); startupOptions.Controls.Add(minimized); p.Controls.Add(startupOptions);
            var actions = Actions(); var save = AppTheme.Button("Salvar configurações", true); var test = AppTheme.Button("Testar conexão"); actions.Controls.Add(save); actions.Controls.Add(test); p.Controls.Add(actions);
            save.Click += delegate { try { app.SaveCredentials(name.Text, password.Text, startup.Checked, minimized.Checked); Localization.Show(this, "Configurações salvas.", Text); } catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); } };
            test.Click += async delegate {
                string user = name.Text.Trim(), secret = password.Text; test.Enabled = false;
                try { await Task.Run(delegate { app.TestCredentials(user, secret); }); Localization.Show(this, "Conexão e autenticação confirmadas.", Text); }
                catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                finally { if (!test.IsDisposed) test.Enabled = true; }
            };
            p.Controls.Add(AppTheme.Label("Idioma", 12, AppTheme.Text, true));
            var language = new ComboBox { Width = 350, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = AppTheme.Background, ForeColor = AppTheme.Text, Margin = new Padding(0, 0, 0, 10) };
            language.Items.AddRange(new object[] { Localization.T("Idioma do sistema / System language"), "Português (Brasil)", "English" });
            language.SelectedIndex = Localization.Preference == "pt-BR" ? 1 : Localization.Preference == "en" ? 2 : 0; p.Controls.Add(language);
            var applyLanguage = AppTheme.Button("Aplicar idioma"); p.Controls.Add(applyLanguage);
            applyLanguage.Click += delegate {
                string draftName = name.Text, draftPassword = password.Text; bool draftStartup = startup.Checked, draftMinimized = minimized.Checked;
                try {
                    Localization.Set(language.SelectedIndex == 1 ? "pt-BR" : language.SelectedIndex == 2 ? "en" : "system");
                    app.RefreshLanguage(); RefreshNavigation(); Navigate("configuracoes");
                    settingsName.Text = draftName; settingsPassword.Text = draftPassword; settingsStartup.Checked = draftStartup;
                    settingsStartMinimized.Checked = draftMinimized;
                } catch (Exception ex) { Localization.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            body.Controls.Add(card);
        }
        void RefreshLiveStatus()
        {
            if (sessionGame != null && !sessionGame.IsDisposed) sessionGame.Text = app.CurrentGame;
            if (sessionTime != null && !sessionTime.IsDisposed) sessionTime.Text = Localization.Format("Tempo de sessão  {0}", "Session time  {0}", app.CurrentDuration);
            if (syncState != null && !syncState.IsDisposed) syncState.Text = app.SyncBusy ? Localization.Format("Sincronização em andamento...", "Synchronization in progress...") : app.SyncMessage;
            if (reviewState != null && !reviewState.IsDisposed) reviewState.Text = Localization.Format("{0} revisão(ões) aguardando", "{0} review(s) pending", app.ReviewsPending);
            if (detectionState != null && !detectionState.IsDisposed) detectionState.Text = app.SaveDetectionStatus;
        }
    }
}
