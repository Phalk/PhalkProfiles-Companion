using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    // Despite the historical type name, this is an embedded page, not a top-level window.
    sealed class LocalAchievementsWindow : UserControl
    {
        internal event Action BackRequested;
        readonly TrayApplication app;
        readonly LocalAchievementConfig config;
        readonly ListBox games = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 44 };
        readonly TextBox appId = new TextBox { Dock = DockStyle.Top }, state = new TextBox { Dock = DockStyle.Fill }, definitions = new TextBox { Dock = DockStyle.Fill };
        readonly Label selectedGame = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 48, TextAlign = ContentAlignment.MiddleLeft };
        sealed class Choice { public Game Game; public override string ToString() { string store = Game.Id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase) ? "Steam shortcut" : Game.Platform ?? "Steam"; return Game.Name + "  ·  " + store; } }

        public LocalAchievementsWindow(TrayApplication app, LocalAchievementConfig config)
        {
            this.app = app; this.config = config;
            Dock = DockStyle.Fill; BackColor = AppTheme.Background; ForeColor = AppTheme.Text; Font = new Font("Segoe UI", 9F);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AppTheme.Background, Padding = new Padding(0, 0, 0, 4) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = AppTheme.Background, Margin = new Padding(0, 0, 0, 14) };
            var back = AppTheme.Button(Localization.Format("← Voltar", "← Back")); back.Click += delegate { if (BackRequested != null) BackRequested(); };
            var note = AppTheme.Label(Localization.Format("Selecione um jogo na lista para configurar seus arquivos de conquistas.", "Select a game from the list to configure its achievement files."), 10, AppTheme.Muted);
            note.Margin = new Padding(8, 10, 0, 0); header.Controls.Add(back); header.Controls.Add(note); layout.Controls.Add(header, 0, 0);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AppTheme.Background };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 285)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var left = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(14), Margin = new Padding(0, 0, 14, 0), Tag = "save-card" };
            var leftTitle = AppTheme.Label(Localization.Format("JOGOS", "GAMES"), 9, AppTheme.Accent, true); leftTitle.Dock = DockStyle.Top;
            games.BackColor = AppTheme.Surface; games.ForeColor = AppTheme.Text; games.Font = new Font("Segoe UI", 9F);
            left.Controls.Add(games); left.Controls.Add(leftTitle); split.Controls.Add(left, 0, 0);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(20), Tag = "save-card", AutoScroll = true, ColumnCount = 1, RowCount = 5 };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            selectedGame.Font = new Font("Segoe UI", 15F, FontStyle.Bold); selectedGame.ForeColor = AppTheme.Text;
            selectedGame.Margin = new Padding(0, 0, 0, 10);
            var sectionTitle = AppTheme.Label(Localization.Format("ARQUIVOS DE CONQUISTAS", "ACHIEVEMENT FILES"), 9, AppTheme.Accent, true); sectionTitle.Margin = new Padding(0, 0, 0, 6);
            var description = AppTheme.Label(Localization.Format("Informe os arquivos que contêm o progresso e os nomes das conquistas.", "Choose the files that contain progress and achievement names."), 9, AppTheme.Muted); description.MaximumSize = new Size(600, 0); description.Margin = new Padding(0, 0, 0, 4);
            right.Controls.Add(sectionTitle, 0, 0); right.Controls.Add(selectedGame, 0, 1); right.Controls.Add(description, 0, 2); right.Controls.Add(BuildFields(), 0, 3);
            split.Controls.Add(right, 1, 0); layout.Controls.Add(split, 0, 1); Controls.Add(layout);

            games.DrawItem += DrawGame;
            games.SelectedIndexChanged += delegate { LoadSelected(); };
            foreach (var game in app.GamesForDisplay().OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)) games.Items.Add(new Choice { Game = game });
            if (games.Items.Count > 0) games.SelectedIndex = 0;
            var actions = Actions(); actions.Dock = DockStyle.Fill; right.Controls.Add(actions, 0, 4);
            AppTheme.Apply(this); Localization.Apply(this);
        }

        Control BuildFields()
        {
            var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 5, BackColor = AppTheme.Surface, Padding = new Padding(0, 12, 0, 0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddField(fields, 0, Localization.Format("Steam App ID (opcional)", "Steam App ID (optional)"), appId);
            AddField(fields, 1, Localization.Format("Arquivo de progresso", "Progress file"), PathRow(state));
            AddField(fields, 2, Localization.Format("Arquivo de definições", "Definitions file"), PathRow(definitions));
            var hint = AppTheme.Label(Localization.Format("Deixe o progresso vazio para procurar nos locais conhecidos.", "Leave progress blank to search known locations."), 9, AppTheme.Muted); hint.Margin = new Padding(0, 5, 0, 12); fields.Controls.Add(hint, 0, 3);
            var formats = AppTheme.Label(Localization.Format("Definições: achievements.json em steam_settings ou tenoke.ini do jogo. Apenas conquistas desbloqueadas com definição são enviadas.", "Definitions: achievements.json in steam_settings or the game's tenoke.ini. Only unlocked achievements with definitions are sent."), 9, AppTheme.Muted); formats.MaximumSize = new Size(600, 0); fields.Controls.Add(formats, 0, 4);
            return fields;
        }

        Control Actions()
        {
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, BackColor = AppTheme.Surface, Padding = new Padding(0, 16, 0, 0) };
            var preview = AppTheme.Button(Localization.Format("Verificar arquivos", "Check files"));
            var save = AppTheme.Button(Localization.Format("Salvar configuração", "Save settings"), true);
            preview.Click += delegate {
                try {
                    var c = games.SelectedItem as Choice; if (c == null) throw new InvalidOperationException(Localization.Format("Selecione um jogo na lista.", "Select a game from the list."));
                    var test = new LocalAchievementConfig(); test.Games[c.Game.Id] = Read(); var data = new System.Collections.Generic.Dictionary<string, object>();
                    int count = LocalAchievements.AddToPayload(test, c.Game.Id, data);
                    Localization.Show(this, Localization.Format("Foram encontradas {0} conquista(s) desbloqueada(s) com definição local.", "Found {0} unlocked achievement(s) with local definitions.", count), Localization.Format("Verificar arquivos", "Check files"));
                } catch (Exception ex) { Localization.Show(this, ex.Message, Localization.Format("Verificar arquivos", "Check files"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            save.Click += delegate {
                try {
                    var c = games.SelectedItem as Choice; if (c == null) throw new InvalidOperationException(Localization.Format("Selecione um jogo na lista.", "Select a game from the list."));
                    uint id; if (!String.IsNullOrWhiteSpace(appId.Text) && (!UInt32.TryParse(appId.Text.Trim(), out id) || id == 0)) throw new InvalidOperationException(Localization.Format("Informe um Steam App ID numérico válido.", "Enter a valid numeric Steam App ID."));
                    if (!String.IsNullOrWhiteSpace(state.Text) && !File.Exists(state.Text)) throw new InvalidOperationException(Localization.Format("O arquivo de progresso não foi encontrado.", "The progress file was not found."));
                    if (!String.IsNullOrWhiteSpace(definitions.Text) && !File.Exists(definitions.Text)) throw new InvalidOperationException(Localization.Format("O arquivo de definições não foi encontrado.", "The definitions file was not found."));
                    var selected = Read(); selected.Name = c.Game.Name; var latest = app.LocalAchievementSettings(); latest.Games[c.Game.Id] = selected; app.SaveLocalAchievementSettings(latest); config.Games[c.Game.Id] = selected;
                    Localization.Show(this, "Configuração do jogo salva.", Localization.Format("Conquistas locais", "Local achievements"));
                } catch (Exception ex) { Localization.Show(this, ex.Message, Localization.Format("Conquistas locais", "Local achievements"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            actions.Controls.Add(save); actions.Controls.Add(preview); return actions;
        }

        void LoadSelected()
        {
            var c = games.SelectedItem as Choice; if (c == null) return;
            LocalAchievementGame g;
            if (!config.Games.TryGetValue(c.Game.Id, out g) || LocalAchievements.IsUnconfigured(g)) {
                g = new LocalAchievementGame { AppId = c.Game.Platform == null && !c.Game.Id.StartsWith("steamshortcut_") ? c.Game.Id : "" };
                string dir = !String.IsNullOrWhiteSpace(c.Game.Executable) ? Path.GetDirectoryName(c.Game.Executable) : c.Game.Location;
                for (int i = 0; i < 3 && !String.IsNullOrEmpty(dir); i++) {
                    string marker = Path.Combine(dir, "steam_appid.txt"); uint value;
                    if (String.IsNullOrEmpty(g.AppId) && File.Exists(marker) && UInt32.TryParse(File.ReadAllText(marker).Trim(), out value) && value != 0) g.AppId = value.ToString();
                    string metadata = Path.Combine(dir, "steam_settings", "achievements.json"); if (String.IsNullOrEmpty(g.DefinitionsFile) && File.Exists(metadata)) g.DefinitionsFile = metadata;
                    string stats = Path.Combine(dir, "SteamData", "user_stats.ini"); if (String.IsNullOrEmpty(g.StateFile) && File.Exists(stats)) g.StateFile = stats;
                    foreach (var location in new[] { new[] { "3DMGAME", "stats", "achievements.ini" }, new[] { "Profile", "Stats", "Achievements.Bin" } }) {
                        string profiles = Path.Combine(dir, location[0]); if (!String.IsNullOrEmpty(g.StateFile) || !Directory.Exists(profiles)) continue;
                        try { var matches = Directory.GetDirectories(profiles).Select(profile => Path.Combine(profile, location[1], location[2])).Where(File.Exists).Take(2).ToArray(); if (matches.Length == 1) g.StateFile = matches[0]; }
                        catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            selectedGame.Text = c.Game.Name + "  ·  " + (c.Game.Platform ?? (c.Game.Id.StartsWith("steamshortcut_") ? "Steam shortcut" : "Steam"));
            appId.Text = g.AppId ?? ""; state.Text = g.StateFile ?? ""; definitions.Text = g.DefinitionsFile ?? "";
        }

        void DrawGame(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground(); if (e.Index < 0) return;
            var choice = games.Items[e.Index] as Choice; if (choice == null) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var bounds = e.Bounds; var background = selected ? Color.FromArgb(250, 235, 236) : AppTheme.Surface;
            using (var brush = new SolidBrush(background)) e.Graphics.FillRectangle(brush, bounds);
            if (selected) using (var brush = new SolidBrush(AppTheme.Accent)) e.Graphics.FillRectangle(brush, bounds.Left, bounds.Top + 5, 3, bounds.Height - 10);
            string store = choice.Game.Id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase) ? "Steam shortcut" : choice.Game.Platform ?? "Steam";
            using (var titleFont = new Font("Segoe UI", 9, FontStyle.Bold)) using (var storeFont = new Font("Segoe UI", 8)) {
                TextRenderer.DrawText(e.Graphics, choice.Game.Name, titleFont, new Rectangle(bounds.Left + 12, bounds.Top + 5, bounds.Width - 18, 18), AppTheme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(e.Graphics, store, storeFont, new Rectangle(bounds.Left + 12, bounds.Top + 23, bounds.Width - 18, 16), AppTheme.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
            e.DrawFocusRectangle();
        }

        static void AddField(TableLayoutPanel fields, int row, string label, Control editor)
        {
            var block = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2, BackColor = AppTheme.Surface, Margin = new Padding(0, 0, 0, 12) };
            var caption = AppTheme.Label(label, 9, AppTheme.Text, true); caption.Margin = new Padding(0, 0, 0, 5); block.Controls.Add(caption, 0, 0); block.Controls.Add(editor, 0, 1); fields.Controls.Add(block, 0, row);
        }
        Control PathRow(TextBox input)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = 38, ColumnCount = 2, BackColor = AppTheme.Surface };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var browse = AppTheme.Button(Localization.Format("Procurar...", "Browse...")); browse.MinimumSize = new Size(95, 34);
            browse.Click += delegate {
                using (var dialog = new OpenFileDialog { Filter = Localization.Format("Arquivos de conquistas|*.json;*.ini;*.cfg;*.bin;*.db|Todos os arquivos|*.*", "Achievement files|*.json;*.ini;*.cfg;*.bin;*.db|All files|*.*"), CheckFileExists = true })
                    if (dialog.ShowDialog(FindForm()) == DialogResult.OK) input.Text = dialog.FileName;
            };
            row.Controls.Add(input, 0, 0); row.Controls.Add(browse, 1, 0); return row;
        }
        LocalAchievementGame Read() { return new LocalAchievementGame { AppId = appId.Text.Trim(), StateFile = state.Text.Trim(), DefinitionsFile = definitions.Text.Trim() }; }
    }
}
