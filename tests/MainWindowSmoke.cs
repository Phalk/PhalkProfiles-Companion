using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using PhalkProfilesStandalone;

namespace PhalkProfilesStandalone
{
    sealed class Game { public string Id, Name, Platform, Location, Executable; }
    sealed class SaveManager { public event EventHandler CloudChanged; public string Destination { get { return "Not configured"; } } public string LocalFolder { get { return ""; } } public int PendingCount { get { return 0; } } public void Retry() { } public List<Game> ConfiguredGames(IEnumerable<Game> games) { return games.Where(g => g.Id == "1").ToList(); } }
    sealed class CloudUsageView : Panel { public CloudUsageView(SaveManager manager) { Controls.Add(new Label { Text = "CLOUD_USAGE" }); } }
    sealed class SavesWindow : Form { public event EventHandler BackupRemoved; public SavesWindow(SaveManager manager, Game game, Func<Game, bool> running) { Controls.Add(new Label { Text = "SAVE_EDITOR" }); } public bool CanLeave() { return true; } public static void DestinationSettings(SaveManager manager, IWin32Window owner) { } }
    static class ManualGames { public static void Add(string name, string executable) { } }
    sealed class TrayApplication {
        public static string TestData;
        public List<Game> GamesForDisplay() { return new List<Game> { new Game { Id = "1", Name = "Jogo de teste", Platform = "Manual" }, new Game { Id = "2", Name = "Outro jogo", Platform = "Manual" } }; }
        public SaveManager SavesForDisplay() { return new SaveManager(); }
        public bool GameIsRunning(Game game) { return false; }
        public string Username { get { return "teste"; } } public string Password { get { return ""; } }
        public LocalAchievementConfig LocalAchievementSettings() { var c=new LocalAchievementConfig(); if (!String.IsNullOrEmpty(TestData)) c.Games["1"]=new LocalAchievementGame { Name="Jogo de teste", StateFile=System.IO.Path.Combine(TestData,"state.json"), DefinitionsFile=System.IO.Path.Combine(TestData,"definitions.json") }; return c; } public void SaveLocalAchievementSettings(LocalAchievementConfig config) { }
        public System.Threading.Tasks.Task<LocalDiscoveryResult> DiscoverLocalAchievements() { return System.Threading.Tasks.Task.FromResult(new LocalDiscoveryResult()); } public void ConfirmLocalAchievement(LocalDiscoveryOption option) { }
        public bool GogAchievementsEnabled { get { return false; } } public void SetGogAchievements(bool enabled) { }
        public bool SteamAchievementsEnabled { get { return false; } } public void SetSteamAchievements(bool enabled) { }
        public bool StartupEnabled { get { return false; } } public string CurrentGame { get { return "Nenhum jogo"; } }
        public string CurrentDuration { get { return "00:00:00"; } } public int ReviewsPending { get { return 0; } }
        public bool SyncBusy { get { return false; } } public string SyncMessage { get { return "Pronto"; } }
        public string SaveDetectionStatus { get { return "Aguardando jogo"; } } public void TestNotification() { } public void TestAchievementNotification() { }
        public void RefreshLanguage() { }
        public void TriggerSync() { } public void TriggerReverseSync() { } public void TriggerReview() { }
        public void TestCredentials(string user, string password) { } public void SaveCredentials(string user, string password, bool startup) { }
    }
}
static class MainWindowSmoke
{
    static IEnumerable<Control> Descendants(Control root) { foreach (Control c in root.Controls) { yield return c; foreach (var child in Descendants(c)) yield return child; } }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    [STAThread] static void Main()
    {
        string languageRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "phalk-ui-language-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(languageRoot); TrayApplication.TestData=languageRoot;
        System.IO.File.WriteAllText(System.IO.Path.Combine(languageRoot,"definitions.json"),"[{\"name\":\"a\",\"displayName\":\"Primeira\"},{\"name\":\"b\",\"displayName\":\"Segunda\"}]");
        System.IO.File.WriteAllText(System.IO.Path.Combine(languageRoot,"state.json"),"{\"a\":{\"earned\":true},\"b\":{\"earned\":false}}");
        Localization.Initialize(languageRoot, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        using (var window = new MainWindow(new TrayApplication())) {
            window.CreateControl();
            window.Navigate("jogos");
            Check(Descendants(window).OfType<ListView>().Any(), "games list missing");
            Check(!Descendants(window).Any(c => c.Text == "SAVE_EDITOR"), "save editor leaked into games section");
            window.Navigate("saves");
            Check(!Descendants(window).Any(c => c.Text == "SAVE_EDITOR"), "save editor opened without choosing a game");
            Check(Descendants(window).OfType<Button>().Any(b => b.Text == "Escolher destino..."), "global destination unavailable without a selected game");
            Check(Descendants(window).OfType<ComboBox>().First().Items.Count == 1, "unconfigured game appeared in backups");
            Check(window.SelectSaveGame("2"), "pending detection could not open an unconfigured game");
            window.Navigate("saves");
            Check(Descendants(window).OfType<ComboBox>().First().Items.Count == 1, "unconfigured draft persisted in backups list");
            var destinationButton = Descendants(window).OfType<Button>().Single(b => b.Text == "Escolher destino...");
            Descendants(window).OfType<ComboBox>().First().SelectedIndex = 0;
            Check(Descendants(window).Any(c => c.Text == "SAVE_EDITOR"), "save editor missing");
            Check(!destinationButton.IsDisposed && Descendants(window).OfType<Button>().Count(b => b.Text == "Escolher destino...") == 1, "destination tied to game selection");
            Check(!Descendants(window).OfType<ListView>().Any(), "games list leaked into saves section");
            bool pickerShowsAll = false; var pickerTimer = new Timer { Interval = 100 };
            pickerTimer.Tick += delegate {
                foreach (Form dialog in Application.OpenForms) if (dialog.Text == "Adicionar novo backup") {
                    var picker = Descendants(dialog).OfType<ComboBox>().Single(); pickerShowsAll = picker.Items.Count == 2; picker.SelectedIndex = 1;
                    Descendants(dialog).OfType<Button>().Single(b => b.Text == "Configurar backup").PerformClick(); pickerTimer.Stop(); break;
                }
            };
            pickerTimer.Start(); typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(Descendants(window).OfType<Button>().Single(b => b.Text == "Adicionar novo backup"), new object[] { EventArgs.Empty }); pickerTimer.Dispose();
            Check(pickerShowsAll && Descendants(window).OfType<ComboBox>().First().Items.Count == 2, "adding a detected game failed");
            window.Navigate("conquistas");
            Check(Descendants(window).OfType<CheckBox>().Any(c => c.Text.Contains("Steam")), "Steam achievements setting missing");
            Check(Descendants(window).OfType<CheckBox>().Any(c => c.Text.Contains("GOG Galaxy")), "GOG achievements setting missing");
            Check(Descendants(window).OfType<CheckBox>().Any(c => c.Text.Contains("locais")), "local achievements setting missing");
            Check(Descendants(window).OfType<CheckBox>().Any(c => c.Text == "Exibir notificações de conquistas locais" && c.Checked), "local unlock notifications setting missing or disabled by default");
            Check(Descendants(window).OfType<Button>().Any(c => c.Text == "Testar notificação de conquista"), "achievement notification test button missing");
            Check(Descendants(window).OfType<Button>().Any(c => c.Text.Contains("arquivos locais")), "local achievements configuration button missing");
            Check(Descendants(window).OfType<Button>().Any(c => c.Text == "Detectar e revisar associações..."), "automatic achievement discovery action missing");
            Check(Descendants(window).OfType<Label>().Any(c => c.Text.Contains("windowed fullscreen")), "overlay compatibility guidance missing");
            window.Navigate("conquistas-locais");
            var localList=Descendants(window).OfType<ListView>().Single(); var deadline=DateTime.UtcNow.AddSeconds(5);
            while(localList.Items.Count<2 && DateTime.UtcNow<deadline) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
            Check(localList.Items.Count==2 && localList.Items.Cast<ListViewItem>().Any(x=>x.SubItems[1].Text=="Desbloqueada") && localList.Items.Cast<ListViewItem>().Any(x=>x.SubItems[1].Text=="Bloqueada"), "local achievements view did not display detected states");
            System.IO.File.WriteAllText(System.IO.Path.Combine(languageRoot,"state.json"),"{\"a\":{\"earned\":true},\"b\":{\"earned\":true}}");
            System.IO.File.SetLastWriteTimeUtc(System.IO.Path.Combine(languageRoot,"state.json"),DateTime.UtcNow.AddSeconds(2));
            deadline=DateTime.UtcNow.AddSeconds(8);
            while(localList.Items.Cast<ListViewItem>().Count(x=>x.SubItems[1].Text=="Desbloqueada")<2 && DateTime.UtcNow<deadline) { Application.DoEvents(); System.Threading.Thread.Sleep(25); }
            Check(localList.Items.Cast<ListViewItem>().Count(x=>x.SubItems[1].Text=="Desbloqueada")==2, "local achievements view did not refresh after a file change");
            window.Navigate("sincronizacao");
            Check(Descendants(window).OfType<Button>().Any(c => c.Text == "Sincronizar agora"), "sync action missing");
            window.Navigate("configuracoes");
            Check(Descendants(window).OfType<TextBox>().Any(c => c.UseSystemPasswordChar), "password input missing");
            window.Navigate("inicio");
            Check(Descendants(window).Any(c => c.Text == "Nenhum jogo"), "session status missing");
            Console.WriteLine("Navigation, separate games and saves, sync, settings and overview passed.");
        }
        Localization.Initialize(languageRoot, System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        using (var window = new MainWindow(new TrayApplication())) {
            window.CreateControl(); window.Navigate("sincronizacao");
            Check(Descendants(window).OfType<Button>().Any(c => c.Text == "Sync now"), "English sync action missing");
            window.Navigate("conquistas");
            Check(Descendants(window).OfType<CheckBox>().Any(c => c.Text == "Send Steam achievements with playtime"), "English achievements setting missing");
            window.Navigate("configuracoes");
            Check(Descendants(window).OfType<Label>().Any(c => c.Text == "Language"), "language setting missing");
            Check(Descendants(window).OfType<Button>().Any(c => c.Text == "Apply language"), "language apply action missing");
            var fields = Descendants(window).OfType<TextBox>().ToArray(); fields[0].Text = "draft-user"; fields[1].Text = "draft-password";
            Descendants(window).OfType<ComboBox>().Single().SelectedIndex = 1;
            var apply = Descendants(window).OfType<Button>().Single(c => c.Text == "Apply language");
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(apply, new object[] { EventArgs.Empty });
            Check(Localization.Preference == "pt-BR" && Descendants(window).OfType<Button>().Any(c => c.Text == "Aplicar idioma"), "language change was not applied immediately");
            fields = Descendants(window).OfType<TextBox>().ToArray(); Check(fields[0].Text == "draft-user" && fields[1].Text == "draft-password", "language change lost unsaved account input");
            Console.WriteLine("English navigation, achievements and language settings passed.");
        }
        if (System.IO.Directory.Exists(languageRoot)) System.IO.Directory.Delete(languageRoot, true);
    }
}
