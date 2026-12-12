using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    sealed class LocalAchievementsWindow : Form {
        readonly TrayApplication app; readonly LocalAchievementConfig config;
        readonly ComboBox games = new ComboBox { Width = 550, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox appId = new TextBox { Width = 550 }, state = new TextBox { Width = 550 }, definitions = new TextBox { Width = 550 };
        sealed class Choice { public Game Game; public override string ToString() { return Game.Name + " · " + (Game.Platform ?? "Steam"); } }
        public LocalAchievementsWindow(TrayApplication app, LocalAchievementConfig config) {
            this.app = app; this.config = config;
            Text = "Conquistas locais"; Width = 720; Height = 620; MinimumSize = new Size(690,570); StartPosition = FormStartPosition.CenterParent; BackColor = AppTheme.Background; ForeColor = AppTheme.Text; AutoScroll = true;
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(20), BackColor = AppTheme.Background }; Controls.Add(panel);
            panel.Controls.Add(AppTheme.Label("Escolha o jogo e indique onde estão os dados locais.", 10, AppTheme.Text));
            panel.Controls.Add(AppTheme.Label("Jogo", 9, AppTheme.Text, true)); panel.Controls.Add(games);
            panel.Controls.Add(AppTheme.Label("Steam App ID (para busca automática)", 9, AppTheme.Text, true)); panel.Controls.Add(appId);
            panel.Controls.Add(AppTheme.Label("Arquivo de progresso (opcional; vazio procura pelos caminhos conhecidos)", 9, AppTheme.Text, true));
            panel.Controls.Add(Row(state, "Escolher..."));
            panel.Controls.Add(AppTheme.Label("Arquivo JSON de definições (nome e descrição das conquistas)", 9, AppTheme.Text, true));
            panel.Controls.Add(Row(definitions, "Escolher..."));
            panel.Controls.Add(AppTheme.Label("Selecione o achievements.json de definições em steam_settings, quando disponível.", 9, AppTheme.Muted));
            panel.Controls.Add(AppTheme.Label("Apenas conquistas desbloqueadas com definição local são enviadas.", 9, AppTheme.Muted));
            var actions = new FlowLayoutPanel { AutoSize = true, Width = 620, WrapContents = false, BackColor = AppTheme.Background };
            var save = AppTheme.Button("Salvar jogo", true); var preview = AppTheme.Button("Verificar arquivos"); var close = AppTheme.Button("Fechar");
            actions.Controls.Add(save); actions.Controls.Add(preview); actions.Controls.Add(close); panel.Controls.Add(actions);
            foreach (var game in app.GamesForDisplay().OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)) games.Items.Add(new Choice { Game = game });
            games.SelectedIndexChanged += delegate {
                var c = games.SelectedItem as Choice; if (c == null) return; LocalAchievementGame g;
                if (!config.Games.TryGetValue(c.Game.Id, out g) || LocalAchievements.IsUnconfigured(g)) {
                    g = new LocalAchievementGame { AppId = c.Game.Platform == null && !c.Game.Id.StartsWith("steamshortcut_") ? c.Game.Id : "" };
                    string dir = !String.IsNullOrWhiteSpace(c.Game.Executable) ? Path.GetDirectoryName(c.Game.Executable) : c.Game.Location;
                    for (int i = 0; i < 3 && !String.IsNullOrEmpty(dir); i++) {
                        string marker = Path.Combine(dir, "steam_appid.txt"); uint value;
                        if (String.IsNullOrEmpty(g.AppId) && File.Exists(marker) && UInt32.TryParse(File.ReadAllText(marker).Trim(), out value) && value != 0) g.AppId = value.ToString();
                        string metadata = Path.Combine(dir, "steam_settings", "achievements.json");
                        if (String.IsNullOrEmpty(g.DefinitionsFile) && File.Exists(metadata)) g.DefinitionsFile = metadata;
                        string stats = Path.Combine(dir, "SteamData", "user_stats.ini");
                        if (String.IsNullOrEmpty(g.StateFile) && File.Exists(stats)) g.StateFile = stats;
                        foreach (var location in new[] { new[] { "3DMGAME", "stats", "achievements.ini" }, new[] { "Profile", "Stats", "Achievements.Bin" } }) {
                            string profiles = Path.Combine(dir, location[0]);
                            if (!String.IsNullOrEmpty(g.StateFile) || !Directory.Exists(profiles)) continue;
                            try {
                                var matches = Directory.GetDirectories(profiles).Select(profile => Path.Combine(profile, location[1], location[2])).Where(File.Exists).Take(2).ToArray();
                                if (matches.Length == 1) g.StateFile = matches[0];
                            } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        }
                        dir = Path.GetDirectoryName(dir);
                    }
                }
                appId.Text = g.AppId ?? ""; state.Text = g.StateFile ?? ""; definitions.Text = g.DefinitionsFile ?? "";
            };
            save.Click += delegate { try { var c = games.SelectedItem as Choice; if (c == null) throw new InvalidOperationException("Selecione um jogo."); uint id; if (!String.IsNullOrWhiteSpace(appId.Text) && (!UInt32.TryParse(appId.Text.Trim(), out id) || id == 0)) throw new InvalidOperationException("Informe um Steam App ID numérico válido."); if (!String.IsNullOrWhiteSpace(state.Text) && !File.Exists(state.Text)) throw new InvalidOperationException("O arquivo de progresso não foi encontrado."); if (!String.IsNullOrWhiteSpace(definitions.Text) && !File.Exists(definitions.Text)) throw new InvalidOperationException("O arquivo de definições não foi encontrado."); var selected = Read(); selected.Name = c.Game.Name; var latest = app.LocalAchievementSettings(); latest.Games[c.Game.Id] = selected; app.SaveLocalAchievementSettings(latest); config.Games[c.Game.Id] = selected; MessageBox.Show(this, "Configuração do jogo salva.", Text); } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); } };
            preview.Click += delegate { try { var c = games.SelectedItem as Choice; if (c == null) throw new InvalidOperationException("Selecione um jogo."); var test = new LocalAchievementConfig(); test.Games[c.Game.Id] = Read(); var data = new System.Collections.Generic.Dictionary<string,object>(); int count = LocalAchievements.AddToPayload(test, c.Game.Id, data); MessageBox.Show(this, count + " conquista(s) desbloqueada(s) com definição local encontrada(s).", Text); } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); } };
            close.Click += delegate { Close(); }; AppTheme.Apply(this);
        }
        LocalAchievementGame Read() { return new LocalAchievementGame { AppId = appId.Text.Trim(), StateFile = state.Text.Trim(), DefinitionsFile = definitions.Text.Trim() }; }
        Control Row(TextBox input, string label) { var row = new FlowLayoutPanel { AutoSize = true, Width = 650, WrapContents = false, BackColor = AppTheme.Background }; input.Width = 500; row.Controls.Add(input); var b = AppTheme.Button(label); b.Click += delegate { using (var dialog = new OpenFileDialog { Filter = "Arquivos de conquistas|*.json;*.ini;*.cfg;*.bin;*.db|Todos os arquivos|*.*", CheckFileExists = true }) if (dialog.ShowDialog(this) == DialogResult.OK) input.Text = dialog.FileName; }; row.Controls.Add(b); return row; }
    }
}
