using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PhalkProfilesStandalone
{
    static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            RegisterEmbeddedDependencies();
            Run(args);
        }
        internal static void RegisterEmbeddedDependencies()
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
                var name = new System.Reflection.AssemblyName(e.Name);
                if (!String.Equals(name.Name, "Newtonsoft.Json", StringComparison.Ordinal) && !String.Equals(name.Name, "YamlDotNet", StringComparison.Ordinal)) return null;
                using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("PhalkProfiles.Dependencies." + name.Name + ".dll")) {
                    if (stream == null) return null;
                    using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); return System.Reflection.Assembly.Load(buffer.ToArray()); }
                }
            };
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Run(string[] args)
        {
            bool created;
            using (var mutex = new System.Threading.Mutex(true, @"Local\PhalkProfilesStandalone", out created)) {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Localization.Initialize();
                bool silent = Array.Exists(args, delegate(string arg) { return String.Equals(arg, "-silent", StringComparison.OrdinalIgnoreCase); });
                Application.Run(new TrayApplication(silent));
            }
        }
    }

    sealed class TrayApplication : ApplicationContext
    {
        readonly NotifyIcon tray;
        readonly Timer timer;
        readonly Timer sessionTimer;
        readonly AutomaticBackupTracker automaticBackups = new AutomaticBackupTracker();
        readonly Timer displayTimer;
        readonly Timer backupRetryTimer;
        readonly Timer localAchievementTimer;
        readonly Timer localNoticeTimer;
        readonly LocalAchievementMonitor localAchievementMonitor = new LocalAchievementMonitor();
        readonly Queue<LocalAchievementNotice> localNotices = new Queue<LocalAchievementNotice>();
        AchievementOverlay achievementOverlay;
        Dictionary<string, string> localGameNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Game> localGames = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        DateTime nextGameNamesRefresh;
        bool scanningLocalAchievements;
        int localAchievementRevision;
        DateTime nextLocalDiscovery;
        bool discoveringLocalAchievements;
        string lastAmbiguousDiscovery = "";
        readonly ToolStripMenuItem gameStatus;
        readonly ToolStripMenuItem timeStatus;
        readonly Control dispatcher = new Control();
        bool exiting;
        bool steamAchievements;
        bool gogAchievements;
        bool startMinimized;
        readonly string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhalkProfilesStandalone", "settings.txt");
        readonly Dictionary<string, string> fingerprints = new Dictionary<string, string>();
        readonly Dictionary<string, long> trackedSeconds = new Dictionary<string, long>();
        readonly Dictionary<string, long> trackedLastPlayed = new Dictionary<string, long>();
        readonly object liveLock = new object();
        List<Dictionary<string, string>> liveShortcuts;
        bool readingLiveShortcuts;
        string user = "", password = "";
        volatile bool busy;
        volatile string syncMessage = "Pronto para sincronizar.";
        string runningId;
        Game runningGame;
        string detectionStatus = "Aguardando um jogo ser detectado.";
        DateTime? sessionStarted;
        long sessionBaseline;
        readonly Queue<Action> sessionQueue = new Queue<Action>();
        readonly Dictionary<string, long> remoteSessionStart = new Dictionary<string, long>();
        readonly Dictionary<string, long> localSessionStart = new Dictionary<string, long>();
        bool processingSessions;
        volatile bool retryingBackups;
        SaveManager saveManager;
        PlayniteCloudSaves.AutomaticDetection saveDetection;
        Game saveDetectionGame;
        readonly List<PendingSaveReview> pendingReviews = new List<PendingSaveReview>();
        ToolStripMenuItem reviewMenu;
        AchievementOverlay noticeOverlay;
        MainWindow mainWindow;
        public TrayApplication(bool silent)
        {
            LoadSettings();
            steamAchievements = ReadAchievementSetting("steam-achievements.enabled");
            gogAchievements = ReadAchievementSetting("gog-achievements.enabled");
            LoadTrackedSeconds();
            var menu = new ContextMenuStrip();
            gameStatus = new ToolStripMenuItem("Jogo: nenhum detectado") { Enabled = false };
            timeStatus = new ToolStripMenuItem("Sessão: 00:00:00") { Enabled = false };
            menu.Items.Add(gameStatus);
            menu.Items.Add(timeStatus);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Abrir PhalkProfiles-Companion", null, delegate { ShowMain("inicio"); });
            menu.Items.Add("Sincronizar agora", null, delegate { SyncAll(); });
            menu.Items.Add("Jogos detectados", null, delegate { ShowMain("jogos"); });
            menu.Items.Add("Saves e backups", null, delegate { ShowMain("saves"); });
            reviewMenu = new ToolStripMenuItem("Revisar saves detectados", null, delegate { ReviewPendingSaves(); }) { Enabled = false }; menu.Items.Add(reviewMenu);
            menu.Items.Add("Aplicar tempo do perfil à Steam", null, delegate { ReverseSync(); });
            menu.Items.Add("Configurações", null, delegate { ShowMain("configuracoes"); });
            menu.Items.Add("Abrir site do Phalk Profiles", null, delegate { System.Diagnostics.Process.Start("https://www.phalk.net/profiles/"); });
            menu.Items.Add("Sair", null, delegate { ExitApplication(); });
            foreach (ToolStripItem item in menu.Items) if (!(item is ToolStripSeparator)) item.Tag = item.Text;
            Localization.Apply(menu);
            tray = new NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "PhalkProfiles-Companion", ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += delegate { ShowMain("inicio"); };
            var dispatchHandle = dispatcher.Handle;
            timer = new Timer { Interval = 10000 };
            timer.Tick += delegate { RefreshLiveShortcuts(); Sync(false); };
            timer.Start();
            sessionTimer = new Timer { Interval = 5000 };
            sessionTimer.Tick += delegate { CheckSession(); };
            sessionTimer.Start();
            displayTimer = new Timer { Interval = 1000 };
            displayTimer.Tick += delegate { UpdateTrayStatus(); };
            displayTimer.Start();
            backupRetryTimer = new Timer { Interval = 120000 };
            backupRetryTimer.Tick += delegate { RetryBackups(); };
            backupRetryTimer.Start();
            localNoticeTimer = new Timer { Interval = 6000 };
            localNoticeTimer.Tick += delegate { ShowNextLocalAchievement(); };
            localAchievementTimer = new Timer { Interval = 1000 };
            localAchievementTimer.Tick += delegate { ScanLocalAchievements(); };
            localAchievementTimer.Start();
            RetryBackups();
            try { var manager = GetSaveManager(); pendingReviews.AddRange(manager.ReadReviews().FindAll(x => x != null && x.Game != null && x.Candidates != null && !manager.DetectionDisabled(x.Game))); UpdateReviewMenu(); } catch (Exception ex) { Log(ex); }
            try { var games = ReadGames(); var manager = GetSaveManager(); manager.ReconcileGameIds(games); CheckAutomaticBackups(games, manager); runningId = FindRunningGame(games); foreach (var game in games) if (game.Id == runningId) { runningGame = game; break; } } catch (Exception ex) { Log(ex); }
            if (runningGame != null) { BeginTracking(runningGame); SendSession(runningGame, true); }
            RefreshLiveShortcuts();
            ScanLocalAchievements();
            UpdateTrayStatus();
            if (!silent) ShowMain(String.IsNullOrEmpty(user) ? "configuracoes" : "inicio");
        }
        void ShowMain(string page)
        {
            if (mainWindow == null || mainWindow.IsDisposed) mainWindow = new MainWindow(this);
            mainWindow.Navigate(page); mainWindow.Show();
            if (mainWindow.WindowState == FormWindowState.Minimized) mainWindow.WindowState = FormWindowState.Normal;
            mainWindow.Activate();
        }
        internal List<Game> GamesForDisplay() { var games = ReadGames(); GetSaveManager().ReconcileGameIds(games); return games; }
        internal SaveManager SavesForDisplay() { return GetSaveManager(); }
        internal bool GameIsRunning(Game game) { return IsGameRunning(game); }
        internal string Username { get { return user; } }
        internal string Password { get { return password; } }
        internal LocalAchievementConfig LocalAchievementSettings() { return LocalAchievements.Load(); }
        internal async System.Threading.Tasks.Task<LocalDiscoveryResult> DiscoverLocalAchievements()
        {
            if (discoveringLocalAchievements) return null;
            discoveringLocalAchievements = true;
            try {
                var games = ReadGames(); var original = LocalAchievements.Load(); int revision = localAchievementRevision;
                var result = await System.Threading.Tasks.Task.Run(delegate { return LocalAchievementDiscovery.Find(games, original); });
                if (exiting || revision != localAchievementRevision) { nextLocalDiscovery = DateTime.UtcNow.AddSeconds(5); return null; }
                if (result.Automatic.Count > 0 && !busy) {
                    var updated = LocalAchievements.Load(); bool changed = false;
                    foreach (var found in result.Automatic) { LocalAchievementGame current; if (!updated.Games.TryGetValue(found.Game.Id, out current) || LocalAchievements.IsUnconfigured(current)) { updated.Games[found.Game.Id] = found.Config; changed = true; result.Applied++; } }
                    if (changed) { LocalAchievements.Save(updated); lock (fingerprints) fingerprints.Clear(); }
                } else if (result.Automatic.Count > 0) nextLocalDiscovery = DateTime.UtcNow.AddSeconds(5);
                return result;
            } finally { discoveringLocalAchievements = false; }
        }
        internal void ConfirmLocalAchievement(LocalDiscoveryOption option)
        {
            var config = LocalAchievements.Load();
            LocalAchievementGame current;
            if (config.Games.TryGetValue(option.Game.Id, out current) && !LocalAchievements.IsUnconfigured(current) && !(current.AutoDiscovered && ((String.IsNullOrWhiteSpace(current.StateFile) && LocalAchievements.ProgressFiles(current.AppId).Count > 1) || (!String.IsNullOrWhiteSpace(current.StateFile) && !File.Exists(current.StateFile) && LocalAchievements.ProgressFiles(current.AppId).Count > 0)))) throw new InvalidOperationException("Este jogo já possui uma configuração de conquistas.");
            config.Games[option.Game.Id] = option.Config; SaveLocalAchievementSettings(config);
        }
        async void DiscoverLocalAchievementsInBackground()
        {
            try {
                var result = await DiscoverLocalAchievements(); if (result == null || exiting) return;
                string key = String.Join("|", result.Ambiguous.Select(x => x.Game.Id + ":" + x.Config.AppId + ":" + x.Config.StateFile).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                if (key.Length > 0 && key != lastAmbiguousDiscovery) ShowNotice(8000, "Conquistas locais", "Há associações que precisam de confirmação em Conquistas.", ToolTipIcon.Info, delegate { ShowMain("conquistas"); });
                lastAmbiguousDiscovery = key;
            } catch (Exception ex) { Log(ex); }
        }
        internal void SaveLocalAchievementSettings(LocalAchievementConfig config) {
            if (busy) throw new InvalidOperationException("Aguarde a sincronização terminar antes de alterar as conquistas.");
            LocalAchievements.Save(config); lock (fingerprints) fingerprints.Clear();
            localAchievementRevision++; localNotices.Clear(); localNoticeTimer.Stop();
            if (achievementOverlay != null && !achievementOverlay.IsDisposed) achievementOverlay.Close();
        }
        void ScanLocalAchievements()
        {
            if (scanningLocalAchievements || exiting) return;
            if (!discoveringLocalAchievements && DateTime.UtcNow >= nextLocalDiscovery) { nextLocalDiscovery = DateTime.UtcNow.AddMinutes(2); DiscoverLocalAchievementsInBackground(); }
            if (DateTime.UtcNow >= nextGameNamesRefresh) {
                nextGameNamesRefresh = DateTime.UtcNow.AddSeconds(30);
                try { var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var foundGames = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase); foreach (var game in ReadGames()) { names[game.Id] = game.Name; foundGames[game.Id] = game; } localGameNames = names; localGames = foundGames; } catch (Exception ex) { Log(ex); }
            }
            scanningLocalAchievements = true; int revision = localAchievementRevision; var namesSnapshot = localGameNames;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                List<LocalAchievementNotice> found = null;
                try { found = localAchievementMonitor.Poll(LocalAchievements.Load(), namesSnapshot, Log); } catch (Exception ex) { Log(ex); }
                try { dispatcher.BeginInvoke((MethodInvoker)delegate {
                    scanningLocalAchievements = false;
                    if (exiting || revision != localAchievementRevision || found == null) return;
                    foreach (var notice in found) if (localNotices.Count < 100) localNotices.Enqueue(notice);
                    if (!localNoticeTimer.Enabled && localNotices.Count > 0) ShowNextLocalAchievement();
                }); } catch (InvalidOperationException) { }
            });
        }
        void ShowNextLocalAchievement()
        {
            if (exiting || localNotices.Count == 0) { localNoticeTimer.Stop(); return; }
            var notice = localNotices.Dequeue();
            if (achievementOverlay != null && !achievementOverlay.IsDisposed) achievementOverlay.Close();
            Game game; localGames.TryGetValue(notice.GameId ?? "", out game);
            achievementOverlay = new AchievementOverlay(notice.Game, notice.Name, AchievementGameIcon.Load(game), notice.Percentage); achievementOverlay.Show();
            localNoticeTimer.Start();
        }
        internal async void TestAchievementNotification() {
            try {
                var examples = await System.Threading.Tasks.Task.Run(delegate {
                    var result = new List<Tuple<LocalAchievementNotice, Game>>();
                    var detected = ReadGames().GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                    var settings = LocalAchievements.Load();
                    foreach (var pair in settings.Games) {
                        Game game; if (LocalAchievements.IsUnconfigured(pair.Value) || !detected.TryGetValue(pair.Key, out game)) continue;
                        try {
                            var view = LocalAchievements.ReadView(pair.Value);
                            foreach (var item in view.Items.Where(x => x.HasDefinition)) result.Add(Tuple.Create(new LocalAchievementNotice { Game = game.Name, GameId = game.Id, Name = item.Name, Percentage = item.Percentage }, game));
                        } catch (Exception ex) { Log(ex); }
                    }
                    return result;
                });
                int selected = examples.Count == 0 ? -1 : new Random(Guid.NewGuid().GetHashCode()).Next(examples.Count);
                var notice = selected < 0
                    ? new LocalAchievementNotice { Game = "Phalk Profiles", Percentage = 5, Name = Localization.T("Esta é uma conquista de teste") }
                    : examples[selected].Item1;
                if (selected >= 0) localGames[notice.GameId] = examples[selected].Item2;
                if (localNotices.Count < 100) localNotices.Enqueue(notice);
                if (!localNoticeTimer.Enabled) ShowNextLocalAchievement();
            } catch (Exception ex) { Log(ex); ShowNotice(5000, "Phalk Profiles", ex.Message, ToolTipIcon.Error); }
        }
        internal bool SteamAchievementsEnabled { get { return steamAchievements; } }
        bool ReadAchievementSetting(string name)
        {
            string path = Path.Combine(Path.GetDirectoryName(settingsFile), name);
            try { return !File.Exists(path) || File.ReadAllText(path).Trim() != "0"; }
            catch (IOException ex) { Log(ex); return false; }
            catch (UnauthorizedAccessException ex) { Log(ex); return false; }
        }
        internal void SetSteamAchievements(bool enabled)
        {
            if (busy) throw new InvalidOperationException("Aguarde a sincronização terminar antes de alterar as conquistas.");
            string path = Path.Combine(Path.GetDirectoryName(settingsFile), "steam-achievements.enabled");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, enabled ? "1" : "0");
            steamAchievements = enabled;
            lock (fingerprints) fingerprints.Clear();
        }
        internal bool GogAchievementsEnabled { get { return gogAchievements; } }
        internal void SetGogAchievements(bool enabled)
        {
            if (busy) throw new InvalidOperationException("Aguarde a sincroniza??o terminar antes de alterar as conquistas.");
            string path = Path.Combine(Path.GetDirectoryName(settingsFile), "gog-achievements.enabled");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, enabled ? "1" : "0");
            gogAchievements = enabled;
            lock (fingerprints) fingerprints.Clear();
        }
        internal bool StartupEnabled { get { return IsStartupEnabled(); } }
        internal bool StartMinimized { get { return startMinimized; } }
        internal string CurrentGame { get { return runningGame == null ? Localization.T("Nenhum jogo detectado") : runningGame.Name; } }
        internal string CurrentDuration { get { long seconds = sessionStarted.HasValue ? Math.Max(0, (long)(DateTime.UtcNow - sessionStarted.Value).TotalSeconds) : 0; return String.Format("{0:00}:{1:00}:{2:00}", seconds / 3600, (seconds / 60) % 60, seconds % 60); } }
        internal string SaveDetectionStatus { get { return Localization.TranslateDynamic(detectionStatus); } }
        internal void TestNotification() { ShowNotice(10000, "Phalk Profiles", "Teste de notificação: o aplicativo está em execução.", ToolTipIcon.Info); }
        void ShowNotice(int timeout, string title, string message, ToolTipIcon icon, Action action = null, bool compact = false)
        {
            if (exiting || dispatcher.IsDisposed) return;
            if (dispatcher.InvokeRequired) { try { dispatcher.BeginInvoke((MethodInvoker)delegate { ShowNotice(timeout, title, message, icon, action, compact); }); } catch (InvalidOperationException) { } return; }
            if (noticeOverlay != null && !noticeOverlay.IsDisposed) noticeOverlay.Close();
            noticeOverlay = new AchievementOverlay(Localization.TranslateDynamic(title), Localization.TranslateDynamic(message), timeout, action, compact);
            noticeOverlay.Show();
        }
        internal int ReviewsPending { get { return pendingReviews.Count; } }
        internal bool SyncBusy { get { return busy; } }
        internal string SyncMessage { get { return Localization.TranslateDynamic(syncMessage); } }
        internal void RefreshLanguage()
        {
            foreach (ToolStripItem item in tray.ContextMenuStrip.Items) if (item.Tag is string) item.Text = Localization.T((string)item.Tag);
            UpdateTrayStatus(); UpdateReviewMenu();
        }
        internal void TriggerSync() { SyncAll(); }
        internal void TriggerReverseSync() { ReverseSync(); }
        internal void TriggerReview() { ReviewPendingSaves(); }
        internal void TestCredentials(string name, string secret) { Post(name, secret, "[]"); }
        internal void SaveCredentials(string name, string secret, bool startup, bool minimized)
        {
            if (busy) throw new InvalidOperationException("Aguarde a sincronização terminar antes de alterar a conta.");
            name = (name ?? "").Trim();
            if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(secret)) throw new ArgumentException("Informe o usuário e a senha.");
            if (saveManager != null && saveManager.Destination == "Phalk Profiles Cloud Saves" && saveManager.PendingCount > 0 && !String.Equals(user, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Há backups pendentes para a conta atual. Envie-os ou altere o destino antes de trocar de conta.");
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
            File.WriteAllLines(settingsFile, new string[] { name, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser)), minimized ? "1" : "0" });
            user = name; password = secret; lock (fingerprints) fingerprints.Clear();
            startMinimized = minimized; SetStartupEnabled(startup, minimized);
        }
        void RefreshLiveShortcuts()
        {
            lock (liveLock) { if (readingLiveShortcuts) return; readingLiveShortcuts = true; }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                List<Dictionary<string, string>> result = null;
                try { result = SteamLive.ReadShortcuts(); } catch { }
                lock (liveLock) { liveShortcuts = result; readingLiveShortcuts = false; }
            });
        }
        void UpdateTrayStatus()
        {
            gameStatus.Text = runningGame == null ? Localization.T("Jogo: nenhum detectado") : Localization.Format("Jogo: {0}", "Game: {0}", runningGame.Name);
            long seconds = sessionStarted.HasValue ? Math.Max(0, (long)(DateTime.UtcNow - sessionStarted.Value).TotalSeconds) : 0;
            timeStatus.Text = Localization.Format("Sessão: {0:00}:{1:00}:{2:00}", "Session: {0:00}:{1:00}:{2:00}", seconds / 3600, (seconds / 60) % 60, seconds % 60);
        }
        void LoadSettings()
        {
            try { var lines = File.ReadAllLines(settingsFile); user = lines[0]; password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(lines[1]), null, DataProtectionScope.CurrentUser)); startMinimized = lines.Length > 2 && lines[2] == "1"; } catch { }
        }
        void Configure()
        {
            using (var form = new Form { Text = "Phalk Profiles", Width = 390, Height = 225, StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false })
            {
                var labelUser = new Label { Text = "Username:", Left = 15, Top = 20, Width = 80 };
                var inputUser = new TextBox { Left = 100, Top = 17, Width = 220, Text = user };
                var labelPassword = new Label { Text = "Password:", Left = 15, Top = 55, Width = 80 };
                var inputPassword = new TextBox { Left = 100, Top = 52, Width = 220, Text = password, UseSystemPasswordChar = true };
                var startup = new CheckBox { Text = "Start with Windows", Left = 100, Top = 90, Width = 140, Checked = IsStartupEnabled() };
                var minimized = new CheckBox { Text = "Start minimized to tray", Left = 240, Top = 90, Width = 140, Checked = startMinimized };
                var save = new Button { Text = "Save", Left = 270, Top = 130, DialogResult = DialogResult.OK };
                var test = new Button { Text = "Test connection", Left = 120, Top = 130, Width = 120 };
                test.Click += delegate {
                    test.Enabled = false; string name = inputUser.Text.Trim(), secret = inputPassword.Text;
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                        string message; try { Post(name, secret, "[]"); message = "Authentication successful."; }
                        catch (Exception ex) { Log(ex); message = "Authentication failed: " + ex.Message; }
                        try { form.BeginInvoke((MethodInvoker)delegate { test.Enabled = true; Localization.Show(form, message, "Phalk Profiles"); }); } catch (InvalidOperationException) { }
                    });
                };
                form.Controls.AddRange(new Control[] { labelUser, inputUser, labelPassword, inputPassword, startup, minimized, save, test }); form.AcceptButton = save;
                if (form.ShowDialog() != DialogResult.OK) return;
                user = inputUser.Text.Trim(); password = inputPassword.Text;
                Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
                File.WriteAllLines(settingsFile, new string[] { user, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser)), minimized.Checked ? "1" : "0" });
                startMinimized = minimized.Checked;
                try { SetStartupEnabled(startup.Checked, minimized.Checked); }
                catch (Exception ex) { Log(ex); Localization.Show("Could not update Windows startup: " + ex.Message, "Phalk Profiles", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                lock (fingerprints) fingerprints.Clear();
            }
        }
        const string StartupRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupRegistryName = "PhalkProfilesStandalone";
        static bool IsStartupEnabled()
        {
            try { using (var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath)) return key != null && key.GetValue(StartupRegistryName) != null; }
            catch (Exception ex) { Log(ex); return false; }
        }
        static void SetStartupEnabled(bool enabled, bool minimized)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(StartupRegistryPath)) {
                if (key == null) throw new InvalidOperationException("Cannot open the Windows startup registry key.");
                if (enabled) key.SetValue(StartupRegistryName, "\"" + Application.ExecutablePath + "\"" + (minimized ? " -silent" : ""), RegistryValueKind.String);
                else key.DeleteValue(StartupRegistryName, false);
            }
        }
        string SteamPath()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                return key == null ? null : key.GetValue("SteamPath") as string;
        }
        void ShowDetectedGames()
        {
            using (var form = new Form { Text = "Detected games", Width = 780, Height = 540, StartPosition = FormStartPosition.CenterScreen })
            using (var list = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill })
            {
                list.Columns.Add("Game", 300); list.Columns.Add("Platform", 120); list.Columns.Add("Location", 320);
                var refresh = new Button { Text = "Refresh", Dock = DockStyle.Bottom, Height = 36 };
                var add = new Button { Text = "Add game manually...", Dock = DockStyle.Bottom, Height = 36 };
                var saves = new Button { Text = "Cloud Saves for selected game...", Dock = DockStyle.Bottom, Height = 36 };
                var status = new Label { Dock = DockStyle.Bottom, Height = 24 };
                Action load = delegate {
                    list.Items.Clear(); var errors = new List<string>();
                    try { foreach (var game in ReadGames()) { var item = new ListViewItem(new string[] { game.Name, game.Platform ?? (game.Id.StartsWith("steamshortcut_") ? "Steam shortcut" : "Steam"), game.Location ?? game.Executable ?? "" }); item.Tag = game; list.Items.Add(item); } }
                    catch (Exception ex) { errors.Add("Games: " + ex.Message); }
                    OtherLibraries.Read(errors);
                    status.Text = list.Items.Count + " games detected" + (errors.Count == 0 ? "" : " — some libraries could not be read");
                    if (errors.Count > 0) Localization.Show(form, String.Join("\n", errors.ToArray()), "Detected games", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };
                refresh.Click += delegate { load(); };
                saves.Click += delegate {
                    if (list.SelectedItems.Count == 0) { Localization.Show(form, "Select a game first."); return; }
                    try { using (var window = new SavesWindow(GetSaveManager(), (Game)list.SelectedItems[0].Tag, delegate(Game game) { return IsGameRunning(game); })) window.ShowDialog(form); }
                    catch (Exception ex) { Log(ex); Localization.Show(form, ex.Message, "Cloud Saves", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };
                add.Click += delegate {
                    using (var picker = new OpenFileDialog { Filter = "Executables (*.exe)|*.exe", Title = "Select the game executable", CheckFileExists = true }) {
                        if (picker.ShowDialog(form) != DialogResult.OK) return;
                        using (var prompt = new Form { Text = "Game name", Width = 420, Height = 145, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false }) {
                            var name = new TextBox { Left = 12, Top = 12, Width = 380, Text = Path.GetFileNameWithoutExtension(picker.FileName) };
                            var ok = new Button { Text = "Add", Left = 236, Top = 45, Width = 75, DialogResult = DialogResult.OK };
                            var cancel = new Button { Text = "Cancel", Left = 317, Top = 45, Width = 75, DialogResult = DialogResult.Cancel };
                            prompt.Controls.AddRange(new Control[] { name, ok, cancel }); prompt.AcceptButton = ok; prompt.CancelButton = cancel;
                            if (prompt.ShowDialog(form) != DialogResult.OK) return;
                            try { ManualGames.Add(name.Text, picker.FileName); load(); }
                            catch (Exception ex) { Localization.Show(form, ex.Message, "Detected games", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                        }
                    }
                };
                form.Controls.Add(list); form.Controls.Add(status); form.Controls.Add(saves); form.Controls.Add(add); form.Controls.Add(refresh);
                load(); form.ShowDialog();
            }
        }
        SaveManager GetSaveManager() {
            if (saveManager == null) {
                saveManager = new SaveManager(null, delegate { return Tuple.Create(user, password); });
                saveManager.BackupRemoved += delegate(Game game) {
                    try { dispatcher.BeginInvoke((MethodInvoker)delegate {
                        pendingReviews.RemoveAll(r => r.Game != null && r.Game.Id == game.Id);
                        try { saveManager.WriteReviews(pendingReviews); } catch (Exception ex) { Log(ex); }
                        if (saveDetectionGame != null && saveDetectionGame.Id == game.Id && saveDetection != null) { saveDetection.Dispose(); saveDetection = null; saveDetectionGame = null; }
                        UpdateReviewMenu();
                    }); } catch (InvalidOperationException) { }
                };
            }
            return saveManager;
        }
        void UpdateReviewMenu()
        {
            reviewMenu.Enabled = pendingReviews.Count > 0; reviewMenu.Text = Localization.Format("Revisar saves detectados ({0})", "Review detected saves ({0})", pendingReviews.Count);
            if (pendingReviews.Count == 0 && saveDetection == null && detectionStatus.StartsWith("Revisão pendente:", StringComparison.Ordinal)) detectionStatus = "Aguardando um jogo ser detectado.";
        }
        void QueueReview(Game game, List<PlayniteCloudSaves.Candidate> candidates, string problems)
        {
            // Steam Cloud is the default for Steam games; shortcuts have no Steam Cloud metadata.
            if (game != null && (String.IsNullOrEmpty(game.Platform) || String.Equals(game.Platform, "Steam", StringComparison.OrdinalIgnoreCase)) && !game.Id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase)) return;
            if (GetSaveManager().DetectionDisabled(game)) return;
            var review = pendingReviews.Find(x => x.Game.Id == game.Id);
            if (review == null) { review = new PendingSaveReview { Game = game, Candidates = new List<PlayniteCloudSaves.Candidate>() }; pendingReviews.Add(review); }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in review.Candidates) seen.Add(item.Path + "|" + item.Folder);
            foreach (var item in candidates) if (seen.Add(item.Path + "|" + item.Folder)) review.Candidates.Add(item);
            review.Problems = problems; GetSaveManager().WriteReviews(pendingReviews); UpdateReviewMenu();
            if (runningGame == null) detectionStatus = "Revisão pendente: " + game.Name + ".";
            ShowNotice(15000, "Fazer backup dos saves?", Localization.Format("{0}\nClique aqui para revisar e continuar com o backup.", "{0}\nClick here to review and continue with the backup.", game.Name), ToolTipIcon.Info, delegate { ShowMain("saves"); if (pendingReviews.Count > 0) ReviewPendingSaves(); });
        }
        void ReviewPendingSaves()
        {
            ShowMain("saves");
            if (pendingReviews.Count == 0) { Localization.Show("Não há saves aguardando revisão.", "Saves e backups", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            var review = pendingReviews[0];
            if (IsGameRunning(review.Game)) { Localization.Show(Localization.Format("Feche {0} antes de configurar os saves.", "Close {0} before configuring saves.", review.Game.Name), "Saves e backups"); return; }
            string details = review.Candidates.Count == 0 ? Localization.T("Nenhum arquivo foi identificado automaticamente; você poderá escolher os caminhos manualmente.") : Localization.Format("{0} possível(is) arquivo(s) de save encontrado(s).", "{0} possible save file(s) found.", review.Candidates.Count);
            var answer = Localization.Show(Localization.Format("Deseja fazer backup dos saves de {0}?\n\n{1}{2}", "Would you like to back up saves for {0}?\n\n{1}{2}", review.Game.Name, details, Localization.T("\n\nSim: configurar os saves.\nNão: não perguntar novamente para este jogo.\nCancelar: decidir depois.")), "Backup dos saves", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return;
            if (answer == DialogResult.No) {
                try { var manager = GetSaveManager(); manager.SetDetectionDisabled(review.Game, true); pendingReviews.Remove(review); manager.WriteReviews(pendingReviews); UpdateReviewMenu(); }
                catch (Exception ex) { Log(ex); Localization.Show(ex.Message, "Saves e backups", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                return;
            }
            if (review.Candidates.Count == 0) {
                ShowMain("saves");
                if (mainWindow.SelectSaveGame(review.Game.Id)) { pendingReviews.Remove(review); GetSaveManager().WriteReviews(pendingReviews); UpdateReviewMenu(); }
                return;
            }
            var chosen = SavesWindow.ReviewCandidates(null, review.Game.Name, review.Candidates, review.Problems);
            if (chosen.Count == 0) return;
            try {
                var manager = GetSaveManager(); var profile = manager.Get(review.Game);
                foreach (var candidate in chosen) {
                    var entry = manager.Entry(review.Game, candidate.Path, candidate.Folder);
                    bool exists = false; foreach (var current in profile.Entries) if (String.Equals(manager.Resolve(review.Game, current), candidate.Path, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists) profile.Entries.Add(entry);
                }
                profile.Auto = true; manager.Set(review.Game, profile);
                pendingReviews.Remove(review); manager.WriteReviews(pendingReviews); UpdateReviewMenu();
                if (Localization.Show("Caminhos salvos. Criar o primeiro backup agora?", "Saves e backups", MessageBoxButtons.YesNo) == DialogResult.Yes) AutoBackup(review.Game);
            } catch (Exception ex) { Log(ex); Localization.Show(ex.Message, "Saves e backups", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
        void RetryBackups()
        {
            if (retryingBackups) return;
            SaveManager manager;
            try { manager = GetSaveManager(); } catch (Exception ex) { Log(ex); return; }
            retryingBackups = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                try { manager.Retry(); } catch (Exception ex) { Log(ex); }
                finally { retryingBackups = false; }
            });
        }
        void AutoBackup(Game game)
        {
            SaveManager manager;
            try { manager = GetSaveManager(); if (!manager.Get(game).Auto) return; }
            catch (Exception ex) { Log(ex); ShowNotice(5000, "Cloud Saves", ex.Message, ToolTipIcon.Error); return; }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                System.Threading.Thread.Sleep(3500);
                try { dispatcher.BeginInvoke((MethodInvoker)delegate {
                    if (exiting || !manager.Get(game).Auto) return;
                    if (IsGameRunning(game)) { automaticBackups.Rearm(game); return; }
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                        try { string result = manager.Backup(game); ShowNotice(5000, game.Name, result, ToolTipIcon.Info, null, result.StartsWith("Saved to ", StringComparison.Ordinal)); }
                        catch (Exception ex) { Log(ex); ShowNotice(5000, "Cloud Saves - " + game.Name, ex.Message, ToolTipIcon.Error); }
                    });
                }); } catch (InvalidOperationException) { }
            });
        }
        void BeginSaveDetection(Game game)
        {
            try {
                var manager = GetSaveManager();
                if (!manager.AutoDetect) { detectionStatus = "Detecção automática de saves desativada."; return; }
                if (manager.DetectionDisabled(game)) { detectionStatus = "Detecção de saves desativada para " + game.Name + "."; return; }
                if (manager.Get(game).Entries.Count != 0) { detectionStatus = "Saves já configurados para " + game.Name + "."; return; }
                saveDetection = new PlayniteCloudSaves.AutomaticDetection(manager.DetectionFor(game), TimeSpan.FromMinutes(30));
                saveDetectionGame = game;
                detectionStatus = "Monitorando possíveis saves de " + game.Name + ".";
            } catch (Exception ex) { detectionStatus = "Não foi possível iniciar a detecção: " + ex.Message; Log(ex); }
        }
        async void FinishSaveDetection(Game game)
        {
            var detection = saveDetection;
            if (detection == null || saveDetectionGame == null || saveDetectionGame.Id != game.Id) return;
            saveDetection = null; saveDetectionGame = null;
            detectionStatus = "Analisando arquivos alterados de " + game.Name + ".";
            try {
                await System.Threading.Tasks.Task.Delay(3500);
                var candidates = await detection.Complete();
                if (exiting || IsGameRunning(game)) return;
                try {
                    var manager = GetSaveManager();
                    {
                        var known = await System.Threading.Tasks.Task.Run(delegate { return manager.KnownLocations(game); });
                        foreach (var candidate in known) {
                            var existing = candidates.Find(x => String.Equals(x.Path, candidate.Path, StringComparison.OrdinalIgnoreCase) && x.Folder == candidate.Folder);
                            if (existing == null) candidates.Add(candidate); else existing.Reason += " + " + candidate.Reason;
                        }
                    }
                } catch (Exception ex) { Log(ex); }
                if (exiting || IsGameRunning(game)) return;
                QueueReview(game, candidates, detection.Problems);
            } catch (Exception ex) { detectionStatus = "Erro na detecção: " + ex.Message; Log(ex); ShowNotice(5000, "Saves e backups", "Não foi possível concluir a detecção: " + ex.Message, ToolTipIcon.Error); }
            finally { detection.Dispose(); }
        }
        List<Game> ReadGames()
        {
            var games = new List<Game>(); string root = SteamPath();
            string installedConfig = "";
            string[] accounts = String.IsNullOrEmpty(root) || !Directory.Exists(Path.Combine(root, "userdata")) ? new string[0] : Directory.GetDirectories(Path.Combine(root, "userdata"));
            uint activeUser = 0;
            using (var active = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess")) {
                object value = active == null ? null : active.GetValue("ActiveUser");
                if (value != null) UInt32.TryParse(Convert.ToString(value), out activeUser);
            }
            foreach (string account in SteamLocal.SelectAccounts(accounts, activeUser))
            {
                string config = Path.Combine(account, "config"), shortcuts = Path.Combine(config, "shortcuts.vdf"), local = Path.Combine(config, "localconfig.vdf");
                string text = "";
                if (File.Exists(local)) using (var f = new FileStream(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f)) text = r.ReadToEnd();
                installedConfig = text;
                List<Dictionary<string, string>> live;
                lock (liveLock) live = liveShortcuts;
                var diskShortcuts = new List<Dictionary<string, string>>();
                try { if (File.Exists(shortcuts)) diskShortcuts = Vdf.ReadShortcuts(shortcuts); } catch (Exception ex) { Log(ex); }
                var shortcutList = SteamLocal.SelectShortcuts(live, diskShortcuts);
                foreach (var item in shortcutList)
                {
                    string id; if (!item.TryGetValue("appid", out id)) continue;
                    uint appid; if (!SteamLocal.ShortcutId(id, out appid)) continue;
                    id = appid.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    string name; if (!item.TryGetValue("AppName", out name) || String.IsNullOrWhiteSpace(name)) continue;
                    string block = TextVdf.AppBlock(text, unchecked((int)appid).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    var time = Regex.Match(block ?? "", "\\\"Playtime\\\"\\s*\\\"(\\d+)\\\"", RegexOptions.IgnoreCase);
                    var last = Regex.Match(block ?? "", "\\\"LastPlayed\\\"\\s*\\\"(\\d+)\\\"", RegexOptions.IgnoreCase);
                    long minutes, unix; Int64.TryParse(time.Groups[1].Value, out minutes);
                    if (!Int64.TryParse(last.Groups[1].Value, out unix)) { string shortcutLast; if (item.TryGetValue("LastPlayTime", out shortcutLast)) Int64.TryParse(shortcutLast, out unix); }
                    string gameId = "steamshortcut_" + appid; long tracked, trackedLast;
                    trackedSeconds.TryGetValue(gameId, out tracked);
                    lock (trackedLastPlayed) trackedLastPlayed.TryGetValue(gameId, out trackedLast);
                    var details = item;
                    foreach (var disk in diskShortcuts) { string diskId; if (disk.TryGetValue("appid", out diskId) && diskId == id) { details = disk; break; } }
                    string executable, startDir, icon; details.TryGetValue("Exe", out executable); details.TryGetValue("StartDir", out startDir); details.TryGetValue("icon", out icon);
                    executable = (executable ?? "").Trim().Trim('"'); startDir = (startDir ?? "").Trim().Trim('"');
                    string location = Path.IsPathRooted(startDir) && Directory.Exists(startDir) ? startDir : null;
                    if (location == null && Path.IsPathRooted(executable)) location = Path.GetDirectoryName(executable);
                    games.Add(new Game { Id = gameId, Name = name, Location = location, Executable = executable, IconPath = (icon ?? "").Trim().Trim('"'), Seconds = Math.Max(minutes * 60, tracked), LastPlayed = Math.Max(unix, trackedLast) });
                }
            }
            // Installed libraries exist independently of a signed-in Steam account.
            if (!String.IsNullOrEmpty(root) && Directory.Exists(root)) foreach (var game in SteamLocal.ReadInstalledGames(root, installedConfig)) {
                long tracked; trackedSeconds.TryGetValue(game.Id, out tracked); game.Seconds = Math.Max(game.Seconds, tracked); game.LastPlayed = LatestActivity(game.Id, game.LastPlayed); games.Add(game);
            }
            foreach (var found in OtherLibraries.Read(new List<string>())) {
                string executable = found.Executable;
                if (!String.IsNullOrWhiteSpace(executable) && !Path.IsPathRooted(executable)) executable = Path.Combine(found.Location, executable);
                AddExternalGame(games, found.Name, found.Platform, found.Location, executable, found.SourceId);
            }
            foreach (var manual in ManualGames.Read()) AddExternalGame(games, manual.Name, "Manual", null, manual.Executable);
            return games;
        }
        void AddExternalGame(List<Game> games, string name, string platform, string location, string executable, string sourceId = null)
        {
            if (String.IsNullOrWhiteSpace(name)) return;
            string identity = platform + "|" + (location ?? executable ?? name).ToLowerInvariant();
            string id; using (var sha = SHA256.Create()) id = "local_" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "").ToLowerInvariant();
            long seconds; trackedSeconds.TryGetValue(id, out seconds);
            string installLocation = location;
            if (String.IsNullOrEmpty(installLocation) && !String.IsNullOrEmpty(executable) && Path.IsPathRooted(executable)) installLocation = Path.GetDirectoryName(executable);
            games.Add(new Game { Id = id, Name = name, Platform = platform, SourceId = sourceId, Location = installLocation, Executable = executable, Seconds = seconds, LastPlayed = LatestActivity(id, 0) });
        }
        static string FindRunningGame(List<Game> games)
        {
            return GameProcessMatcher.FindRunning(games, RunningAppId(), RunningProcessPaths());
        }
        static List<string> RunningProcessPaths()
        {
            var paths = new List<string>();
            foreach (var process in System.Diagnostics.Process.GetProcesses()) using (process) {
                try { paths.Add(process.MainModule.FileName); } catch { }
            }
            return paths;
        }
        static bool IsGameRunning(Game game) { return GameProcessMatcher.IsRunning(game, RunningAppId(), RunningProcessPaths()); }
        static string RunningAppId()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) {
                object value = key == null ? null : key.GetValue("RunningAppID");
                if (value == null) return null;
                uint id = unchecked((uint)Convert.ToInt32(value)); return id == 0 ? null : "steamshortcut_" + id;
            }
        }
        void CheckSession()
        {
            try {
                var games = ReadGames(); var manager = GetSaveManager(); manager.ReconcileGameIds(games); CheckAutomaticBackups(games, manager); string now = FindRunningGame(games);
                if (now == runningId && (runningGame != null || now == null)) return;
                Game previous = runningGame;
                if (previous != null) SaveCurrentSession();
                Game current = null;
                foreach (var game in games) if (game.Id == now) { current = game; break; }
                runningId = now; runningGame = current;
                if (previous != null) { SendSession(previous, false); FinishSaveDetection(previous); }
                if (current != null) { BeginTracking(current); SendSession(current, true); }
            } catch (Exception ex) { Log(ex); }
        }
        void CheckAutomaticBackups(List<Game> games, SaveManager manager)
        {
            var configured = manager.AutomaticGames(games); string steam = RunningAppId(); var paths = RunningProcessPaths();
            foreach (var game in automaticBackups.Update(configured, g => GameProcessMatcher.IsRunning(g, steam, paths), g => { var p = manager.Get(g); return p.Auto && p.Entries != null && p.Entries.Count > 0; })) AutoBackup(game);
        }
        void BeginTracking(Game game) { sessionBaseline = game.Seconds; sessionStarted = DateTime.UtcNow; RememberActivity(game.Id, UnixNow()); BeginSaveDetection(game); }
        void SaveCurrentSession()
        {
            if (runningGame == null || !sessionStarted.HasValue) return;
            long seconds = Math.Max(0, (long)(DateTime.UtcNow - sessionStarted.Value).TotalSeconds);
            runningGame.Seconds = Math.Max(runningGame.Seconds, sessionBaseline + seconds);
            runningGame.LastPlayed = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            trackedSeconds[runningGame.Id] = runningGame.Seconds; RememberActivity(runningGame.Id, runningGame.LastPlayed); sessionStarted = null;
            try { string folder = Path.GetDirectoryName(settingsFile); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "playtime.json"), new JavaScriptSerializer().Serialize(trackedSeconds)); } catch (Exception ex) { Log(ex); }
        }
        void ExitApplication()
        {
            if (exiting) return;
            if (saveDetection != null) { saveDetection.Dispose(); saveDetection = null; saveDetectionGame = null; }
            exiting = true; timer.Stop(); sessionTimer.Stop(); displayTimer.Stop(); backupRetryTimer.Stop(); localAchievementTimer.Stop(); localNoticeTimer.Stop(); tray.ContextMenuStrip.Enabled = false;
            SaveCurrentSession();
            if (runningGame != null) SendSession(runningGame, false);
            string username = user, secret = password;
            EnqueueSession(delegate {
                Exception error = null;
                try { if (!String.IsNullOrEmpty(username) && !String.IsNullOrEmpty(secret)) ClearNowPlaying(username, secret); }
                catch (Exception ex) { error = ex; Log(ex); }
                var result = error;
                dispatcher.BeginInvoke((MethodInvoker)delegate {
                    if (result != null) {
                        var choice = Localization.Show(Localization.Format("Não foi possível limpar o status de jogo: {0}\n\nTentar novamente antes de sair? Escolha Cancelar para manter o aplicativo aberto.", "Could not clear the playing status: {0}\n\nRetry before exiting? Choose Cancel to keep the app open.", Localization.TranslateDynamic(result.Message)), "Phalk Profiles", MessageBoxButtons.RetryCancel, MessageBoxIcon.Error);
                        exiting = false; tray.ContextMenuStrip.Enabled = true;
                        if (choice == DialogResult.Retry) ExitApplication();
                        else { if (runningGame != null) BeginTracking(runningGame); timer.Start(); sessionTimer.Start(); displayTimer.Start(); backupRetryTimer.Start(); localAchievementTimer.Start(); if (localNotices.Count > 0) localNoticeTimer.Start(); }
                        return;
                    }
                    if (achievementOverlay != null && !achievementOverlay.IsDisposed) achievementOverlay.Close(); if (noticeOverlay != null && !noticeOverlay.IsDisposed) noticeOverlay.Close(); tray.Visible = false; tray.Dispose(); dispatcher.Dispose(); ExitThread();
                });
            });
        }
        static void ClearNowPlaying(string username, string password)
        {
            string playing; var games = LoadServerProfile(username, password, true, out playing);
            if (String.IsNullOrEmpty(playing)) return;
            foreach (var game in games) {
                object name, id, platform, summary, seconds;
                if (!game.TryGetValue("name", out name) || !String.Equals(Convert.ToString(name).Trim(), playing.Trim(), StringComparison.OrdinalIgnoreCase) || !game.TryGetValue("id", out id) || !game.TryGetValue("platform", out platform) || !game.TryGetValue("summary", out summary)) continue;
                var details = summary as Dictionary<string, object>; long playtime;
                if (details == null || !details.TryGetValue("tempo_segundos", out seconds) || !Int64.TryParse(Convert.ToString(seconds), out playtime)) throw new InvalidDataException("Could not read the playing game's playtime.");
                object last; long lastPlayed; details.TryGetValue("lastPlayed", out last); Int64.TryParse(Convert.ToString(last), out lastPlayed);
                var payload = new Dictionary<string, object> { { "id", Convert.ToString(id) }, { "name", Convert.ToString(name) }, { "platform", Convert.ToString(platform) }, { "playTime", playtime }, { "lastActivity", lastPlayed > 86400 ? (object)lastPlayed : null }, { "IsPlaying", 0 } };
                Post(username, password, new JavaScriptSerializer().Serialize(payload));
                return;
            }
            throw new InvalidDataException("The currently playing game could not be found in the profile export.");
        }
        void RememberActivity(string id, long timestamp)
        {
            try { lock (trackedLastPlayed) { long existing; trackedLastPlayed.TryGetValue(id, out existing); trackedLastPlayed[id] = Math.Max(existing, timestamp); string folder = Path.GetDirectoryName(settingsFile); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "lastplayed.json"), new JavaScriptSerializer().Serialize(trackedLastPlayed)); } } catch (Exception ex) { Log(ex); }
        }
        long LatestActivity(string id, long timestamp) { lock (trackedLastPlayed) { long saved; trackedLastPlayed.TryGetValue(id, out saved); return Math.Max(timestamp, saved); } }
        void LoadTrackedSeconds()
        {
            try {
                string folder = Path.GetDirectoryName(settingsFile); var serializer = new JavaScriptSerializer();
                string file = Path.Combine(folder, "playtime.json");
                if (File.Exists(file)) { var saved = serializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(file)); foreach (var pair in saved) if (pair.Value >= 0) trackedSeconds[pair.Key] = pair.Value; }
                file = Path.Combine(folder, "lastplayed.json");
                if (File.Exists(file)) { var saved = serializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(file)); foreach (var pair in saved) if (pair.Value >= 0) trackedLastPlayed[pair.Key] = pair.Value; }
            } catch (Exception ex) { Log(ex); }
        }
        void SendSession(Game game, bool playing)
        {
            if (String.IsNullOrEmpty(user) || String.IsNullOrEmpty(password)) return;
            string username = user, secret = password, id = game.Id, name = game.Name; long activity = UnixNow(), localSeconds = game.Seconds;
            EnqueueSession(delegate {
                try {
                    long remote = LoadGamePlaytime(username, secret, name);
                    long seconds = Math.Max(localSeconds, remote);
                    if (playing) { remoteSessionStart[id] = seconds; localSessionStart[id] = localSeconds; }
                    else { long remoteStart, localStart; if (remoteSessionStart.TryGetValue(id, out remoteStart) && localSessionStart.TryGetValue(id, out localStart)) seconds = Math.Max(seconds, remoteStart + Math.Max(0, localSeconds - localStart)); remoteSessionStart.Remove(id); localSessionStart.Remove(id); }
                    var payload = new Dictionary<string, object> { { "id", id }, { "name", name }, { "platform", "PC" }, { "playTime", seconds }, { "lastActivity", activity }, { "IsPlaying", playing ? 1 : 0 } };
                    Post(username, secret, new JavaScriptSerializer().Serialize(payload));
                } catch (Exception ex) { Log(ex); ShowNotice(5000, "Sync error", ex.Message, ToolTipIcon.Error); }
            });
        }
        static long LoadGamePlaytime(string username, string password, string name)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var request = (HttpWebRequest)WebRequest.Create("https://www.phalk.net/profiles/api.php?playtime=" + Uri.EscapeDataString(name));
            request.Method = "GET"; request.Timeout = 15000;
            request.Headers[HttpRequestHeader.Authorization] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + password));
            string json; using (var response = request.GetResponse()) using (var reader = new StreamReader(response.GetResponseStream())) json = reader.ReadToEnd();
            var data = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            object found, value; long seconds;
            if (data == null || !data.TryGetValue("found", out found) || !(found is bool) || !data.TryGetValue("playTime", out value) || !Int64.TryParse(Convert.ToString(value), out seconds) || seconds < 0)
                throw new InvalidDataException("Invalid playtime response from Phalk Profiles. The server API may need updating.");
            if (!(bool)found && seconds != 0) throw new InvalidDataException("Invalid playtime response from Phalk Profiles.");
            return seconds;
        }
        static List<Dictionary<string, object>> LoadServerPlaytimes(string username, string password)
        {
            string ignored; return LoadServerProfile(username, password, false, out ignored);
        }
        static List<Dictionary<string, object>> LoadServerProfile(string username, string password, bool readPlaying, out string playing)
        {
            playing = null;
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var cookies = new CookieContainer();
            var login = (HttpWebRequest)WebRequest.Create("https://www.phalk.net/profiles/auth/login.php");
            login.Method = "POST"; login.ContentType = "application/x-www-form-urlencoded"; login.CookieContainer = cookies; login.AllowAutoRedirect = false; login.Timeout = 15000;
            byte[] data = Encoding.UTF8.GetBytes("username=" + Uri.EscapeDataString(username) + "&password=" + Uri.EscapeDataString(password));
            using (var stream = login.GetRequestStream()) stream.Write(data, 0, data.Length);
            using (var response = (HttpWebResponse)login.GetResponse()) if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400) throw new InvalidOperationException("Could not sign in to Phalk Profiles to read existing playtime.");
            var export = (HttpWebRequest)WebRequest.Create("https://www.phalk.net/profiles/json_export.php"); export.CookieContainer = cookies; export.Timeout = 15000;
            string json; using (var response = export.GetResponse()) using (var reader = new StreamReader(response.GetResponseStream())) json = reader.ReadToEnd();
            var root = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue }.DeserializeObject(json) as Dictionary<string, object>;
            var users = root != null && root.ContainsKey("users") ? root["users"] as object[] : null;
            if (users == null || users.Length != 1) throw new InvalidDataException("Phalk Profiles did not return profile data.");
            var profile = users[0] as Dictionary<string, object>;
            if (profile == null || !profile.ContainsKey("name") || !String.Equals(Convert.ToString(profile["name"]), username, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The returned profile does not match the configured username.");
            if (readPlaying) {
                var page = (HttpWebRequest)WebRequest.Create("https://www.phalk.net/profiles/profile.php"); page.CookieContainer = cookies; page.Timeout = 15000;
                string html; using (var response = page.GetResponse()) using (var reader = new StreamReader(response.GetResponseStream())) html = reader.ReadToEnd();
                playing = ParseNowPlaying(html);
            }
            var result = new List<Dictionary<string, object>>(); object titles;
            if (profile.TryGetValue("titles", out titles)) { var entries = titles as object[]; if (entries == null) throw new InvalidDataException("The profile game list is invalid."); foreach (var entry in entries) { var game = entry as Dictionary<string, object>; if (game != null) result.Add(game); } }
            return result;
        }
        internal static string ParseNowPlaying(string html)
        {
            var match = Regex.Match(html, @"<span\b[^>]*>\s*Now\s+Playing:\s*</span>\s*<strong\b[^>]*>(.*?)</strong>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return match.Success ? WebUtility.HtmlDecode(Regex.Replace(match.Groups[1].Value, "<[^>]+>", "")).Trim() : null;
        }
        static long FindServerPlaytime(List<Dictionary<string, object>> games, string name)
        {
            return FindServerPlaytime(games, name, false);
        }
        static long FindServerPlaytime(List<Dictionary<string, object>> games, string name, bool anyPlatform)
        {
            long result = 0;
            foreach (var game in games) {
                object title, platform, summary;
                if (!game.TryGetValue("name", out title) || !String.Equals(Convert.ToString(title).Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase) || !game.TryGetValue("platform", out platform) || (!anyPlatform && !String.Equals(Convert.ToString(platform).Trim(), "PC", StringComparison.OrdinalIgnoreCase)) || !game.TryGetValue("summary", out summary)) continue;
                var details = summary as Dictionary<string, object>; object seconds; long value;
                if (details != null && details.TryGetValue("tempo_segundos", out seconds) && Int64.TryParse(Convert.ToString(seconds), out value) && value > result) result = value;
            }
            return result;
        }
        void EnqueueSession(Action action)
        {
            lock (sessionQueue) {
                sessionQueue.Enqueue(action); if (processingSessions) return; processingSessions = true;
            }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                while (true) {
                    Action next; lock (sessionQueue) { if (sessionQueue.Count == 0) { processingSessions = false; return; } next = sessionQueue.Dequeue(); }
                    next();
                }
            });
        }
        void SyncAll() { Sync(true); }
        static Dictionary<string, object> GamePayload(Game g)
        {
            return new Dictionary<string, object> { { "id", g.Id }, { "name", g.Name }, { "platform", "PC" }, { "playTime", g.Seconds }, { "lastActivity", g.LastPlayed > 86400 ? (object)g.LastPlayed : null } };
        }
        static long UnixNow() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        void ReverseSync()
        {
            if (String.IsNullOrWhiteSpace(user) || String.IsNullOrEmpty(password)) { ShowNotice(4000, "Phalk Profiles", "Configure your username and password first.", ToolTipIcon.Info); return; }
            if (System.Diagnostics.Process.GetProcessesByName("steam").Length != 0) { Localization.Show("Close Steam completely, including from the system tray, before applying playtime.", "Phalk Profiles"); return; }
            string root = SteamPath();
            try {
                string[] accounts = Directory.GetDirectories(Path.Combine(root, "userdata"));
                var eligible = new List<string>(); foreach (string account in accounts) if (File.Exists(Path.Combine(account, "config", "shortcuts.vdf")) && File.Exists(Path.Combine(account, "config", "localconfig.vdf"))) eligible.Add(account);
                if (eligible.Count != 1) throw new InvalidOperationException("Exactly one local Steam account with shortcuts is required for this operation.");
                string accountPath = eligible[0], local = Path.Combine(accountPath, "config", "localconfig.vdf"), shortcuts = Path.Combine(accountPath, "config", "shortcuts.vdf");
                string original = File.ReadAllText(local, Encoding.UTF8), updated = original;
                var existing = Vdf.ReadShortcuts(shortcuts); string username = user, secret = password;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                    try {
                        var server = LoadServerPlaytimes(username, secret); int count = 0;
                        foreach (var item in existing) {
                            string appid, name; uint id;
                            if (!item.TryGetValue("appid", out appid) || !UInt32.TryParse(appid, out id) || !item.TryGetValue("AppName", out name) || String.IsNullOrWhiteSpace(name)) continue;
                            long desired = FindServerPlaytime(server, name, true) / 60;
                            string signed = unchecked((int)id).ToString(System.Globalization.CultureInfo.InvariantCulture);
                            string block = TextVdf.AppBlock(updated, signed); var match = Regex.Match(block ?? "", "\\\"Playtime\\\"\\s*\\\"(\\d+)\\\"", RegexOptions.IgnoreCase); long current; Int64.TryParse(match.Groups[1].Value, out current);
                            if (desired > current) { updated = TextVdf.SetAppPlaytime(updated, signed, desired); count++; }
                        }
                        if (count == 0) { ShowNotice(4000, "Phalk Profiles", "No shortcuts need updating.", ToolTipIcon.Info); return; }
                        if (System.Diagnostics.Process.GetProcessesByName("steam").Length != 0) throw new InvalidOperationException("Steam was opened; no changes were made.");
                        if (!String.Equals(File.ReadAllText(local, Encoding.UTF8), original, StringComparison.Ordinal)) throw new IOException("The Steam file changed during the operation; please try again.");
                        string unique = Guid.NewGuid().ToString("N"), temp = local + ".phalk-" + unique + ".tmp", backup = local + ".phalk-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + unique + ".vdf";
                        try { File.WriteAllText(temp, updated, new UTF8Encoding(false)); if (System.Diagnostics.Process.GetProcessesByName("steam").Length != 0) throw new InvalidOperationException("Steam was opened; no changes were made."); File.Replace(temp, local, backup); }
                        finally { if (File.Exists(temp)) File.Delete(temp); }
                        ShowNotice(5000, "Phalk Profiles", Localization.Format("{0} atalho(s) atualizado(s). Uma cópia de segurança foi criada na pasta de configuração da Steam.", "{0} shortcut(s) updated. A backup was created in the Steam config folder.", count), ToolTipIcon.Info);
                    } catch (Exception ex) { Log(ex); ShowNotice(5000, "Error updating playtime", ex.Message, ToolTipIcon.Error); }
                });
            } catch (Exception ex) { Log(ex); Localization.Show(ex.Message, "Phalk Profiles"); }
        }
        void Sync(bool all)
        {
            if (busy || String.IsNullOrEmpty(user) || String.IsNullOrEmpty(password)) { if (all && !busy) { syncMessage = "Configure seu usuário e senha antes de sincronizar."; ShowNotice(3000, "Phalk Profiles", syncMessage, ToolTipIcon.Info); } return; }
            try
            {
                var games = ReadGames(); var changed = new List<Game>();
                LocalAchievementConfig localAchievements = LocalAchievements.UniqueSources(LocalAchievements.Load(), games.Select(g => g.Id).ToArray());
                bool includeAchievements = steamAchievements;
                bool includeGog = gogAchievements;
                string steamRoot = includeAchievements ? SteamPath() : null;
                string steamAccount = includeAchievements ? SteamAchievements.ActiveAccount(steamRoot) : null;
                var versions = new Dictionary<string, string>();
                foreach (var g in games) versions[g.Id] = g.Fingerprint + (includeAchievements && g.Platform == null ? SteamAchievements.CacheVersion(steamRoot, steamAccount, g.Id) : "") + (includeGog && g.Platform == "GOG" ? GogAchievements.CacheVersion() : "") + LocalAchievements.Version(localAchievements, g.Id);
                lock (fingerprints) foreach (var g in games) { string old; if (all || !fingerprints.TryGetValue(g.Id, out old) || old != versions[g.Id]) changed.Add(g); }
                if (changed.Count == 0) { if (all) { syncMessage = "Nenhum jogo encontrado para sincronizar."; ShowNotice(3000, "Phalk Profiles", syncMessage, ToolTipIcon.Info); } return; }
                busy = true; string username = user, pass = password;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                    try {
                        var payload = new List<object>();
                        foreach (var g in changed) { var item = GamePayload(g); item["playTime"] = Math.Max(g.Seconds, LoadGamePlaytime(username, pass, g.Name)); if (includeAchievements && g.Platform == null) SteamAchievements.AddToPayload(steamRoot, steamAccount, g.Id, item); if (includeGog && g.Platform == "GOG") GogAchievements.AddToPayload(g.SourceId, item); if (!item.ContainsKey("achievements")) { try { LocalAchievements.AddToPayload(localAchievements, g.Id, item); } catch (Exception ex) { Log(ex); versions.Remove(g.Id); } } payload.Add(item); }
                        Post(username, pass, new JavaScriptSerializer().Serialize(payload));
                        lock (fingerprints) foreach (var g in changed) if (versions.ContainsKey(g.Id)) fingerprints[g.Id] = versions[g.Id];
                        syncMessage = changed.Count + " jogo(s) sincronizado(s) às " + DateTime.Now.ToString("HH:mm") + ".";
                        if (all) ShowNotice(3000, "Phalk Profiles", syncMessage, ToolTipIcon.Info);
                    } catch (Exception ex) { syncMessage = "Falha na sincronização: " + ex.Message; Log(ex); ShowNotice(5000, "Erro de sincronização", ex.Message, ToolTipIcon.Error); }
                    finally { busy = false; }
                });
            } catch (Exception ex) { syncMessage = "Falha ao ler os jogos: " + ex.Message; Log(ex); if (all) ShowNotice(5000, "Erro ao ler jogos", ex.Message, ToolTipIcon.Error); }
        }
        static void Post(string username, string pass, string json)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var request = (HttpWebRequest)WebRequest.Create("https://www.phalk.net/profiles/api.php");
            request.Method = "POST"; request.ContentType = "application/json"; request.Timeout = 15000;
            request.Headers[HttpRequestHeader.Authorization] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(username + ":" + pass));
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
            string result;
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream())) result = reader.ReadToEnd();
            var data = new JavaScriptSerializer().DeserializeObject(result) as Dictionary<string, object>;
            object success, error;
            if (data == null || !data.TryGetValue("success", out success) || !(success is bool) || !(bool)success)
                throw new InvalidDataException(data != null && data.TryGetValue("error", out error) ? Convert.ToString(error) : "Phalk Profiles did not confirm the synchronization.");
        }
        static void Log(Exception ex)
        {
            try { string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhalkProfilesStandalone"); Directory.CreateDirectory(folder); File.AppendAllText(Path.Combine(folder, "app.log"), DateTime.Now.ToString("s") + " " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine); } catch { }
        }
    }
    sealed class Game { public string Id, Name, Platform, Location, Executable, SourceId, IconPath; public long Seconds, LastPlayed; public string Fingerprint { get { return Seconds + ":" + LastPlayed; } } }
    static class TextVdf
    {
        public static string SetAppPlaytime(string text, string appid, long minutes)
        {
            int start, end, position = 0;
            string[] path = { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", appid };
            if (!Range(text, ref position, path, 0, out start, out end)) {
                position = 0; string[] apps = { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps" };
                if (!Range(text, ref position, apps, 0, out start, out end)) throw new InvalidDataException("The apps section was not found in localconfig.vdf.");
                return text.Insert(end, "\n\t\t\t\t\t\"" + appid + "\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"Playtime\"\t\t\"" + minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"\n\t\t\t\t\t}\n\t\t\t\t");
            }
            position = start;
            while (position < end) {
                string key = Token(text, ref position); if (key == null || key == "}") break;
                int valueStart = position; while (valueStart < text.Length && Char.IsWhiteSpace(text[valueStart])) valueStart++;
                string value = Token(text, ref position); if (value == null) throw new EndOfStreamException();
                if (value == "{") { SkipObject(text, ref position); continue; }
                if (String.Equals(key, "Playtime", StringComparison.OrdinalIgnoreCase)) return text.Substring(0, valueStart) + "\"" + minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"" + text.Substring(position);
            }
            return text.Insert(end, "\n\t\t\t\t\t\t\"Playtime\"\t\t\"" + minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"\n\t\t\t\t\t");
        }
        static bool Range(string text, ref int position, string[] path, int depth, out int start, out int end)
        {
            start = end = -1;
            while (true) {
                string key = Token(text, ref position); if (key == null || key == "}") return false;
                string value = Token(text, ref position); if (value == null) throw new EndOfStreamException();
                if (value != "{") continue;
                if (String.Equals(key, path[depth], StringComparison.OrdinalIgnoreCase)) {
                    if (depth == path.Length - 1) { start = position; SkipObject(text, ref position); end = position - 1; return true; }
                    if (Range(text, ref position, path, depth + 1, out start, out end)) return true;
                } else SkipObject(text, ref position);
            }
        }
        // Parse the path instead of matching arbitrary numeric keys or nested braces.
        public static string AppBlock(string text, string appid)
        {
            int position = 0;
            return Find(text, ref position, new string[] { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", appid }, 0);
        }
        static string Token(string text, ref int position)
        {
            while (position < text.Length && Char.IsWhiteSpace(text[position])) position++;
            if (position >= text.Length) return null;
            char c = text[position++];
            if (c == '{' || c == '}') return c.ToString();
            if (c != '"') throw new InvalidDataException("Invalid text VDF.");
            var value = new StringBuilder();
            while (position < text.Length) {
                c = text[position++];
                if (c == '"') return value.ToString();
                if (c == '\\' && position < text.Length) { char next = text[position++]; if (next != '\\' && next != '"') value.Append('\\'); value.Append(next); }
                else value.Append(c);
            }
            throw new EndOfStreamException("Incomplete VDF string.");
        }
        static string Find(string text, ref int position, string[] path, int depth)
        {
            while (true) {
                string key = Token(text, ref position); if (key == null || key == "}") return null;
                string value = Token(text, ref position); if (value == null) throw new EndOfStreamException();
                if (value != "{") continue;
                int start = position;
                if (String.Equals(key, path[depth], StringComparison.OrdinalIgnoreCase)) {
                    if (depth == path.Length - 1) { SkipObject(text, ref position); return text.Substring(start, position - start - 1); }
                    string found = Find(text, ref position, path, depth + 1); if (found != null) return found;
                } else SkipObject(text, ref position);
            }
        }
        static void SkipObject(string text, ref int position)
        {
            int depth = 1;
            while (depth > 0) { string token = Token(text, ref position); if (token == null) throw new EndOfStreamException(); if (token == "{") depth++; else if (token == "}") depth--; }
        }
    }
    static class Vdf
    {
        static string Str(BinaryReader r) { var b = new List<byte>(); byte x; while ((x = r.ReadByte()) != 0) b.Add(x); return Encoding.UTF8.GetString(b.ToArray()); }
        static void Skip(BinaryReader r, byte type)
        {
            if (type == 0) { while (true) { byte t = r.ReadByte(); if (t == 8) break; Str(r); Skip(r, t); } }
            else if (type == 1) Str(r);
            else if (type == 2 || type == 3 || type == 4 || type == 6) { if (r.ReadBytes(4).Length != 4) throw new EndOfStreamException(); }
            else if (type == 5) { while (r.ReadUInt16() != 0) { } }
            else if (type == 7 || type == 10) { if (r.ReadBytes(8).Length != 8) throw new EndOfStreamException(); }
            else throw new InvalidDataException("Unknown VDF type: " + type);
        }
        public static List<Dictionary<string, string>> ReadShortcuts(string path)
        {
            var result = new List<Dictionary<string, string>>();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new BinaryReader(stream))
            {
                if (r.ReadByte() != 0 || !String.Equals(Str(r), "shortcuts", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid VDF root.");
                while (true) { byte type = r.ReadByte(); if (type == 8) break; Str(r); if (type != 0) { Skip(r, type); continue; }
                    var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    while (true) { byte t = r.ReadByte(); if (t == 8) break; string name = Str(r); if (t == 1) data[name] = Str(r); else if (t == 2) data[name] = r.ReadUInt32().ToString(); else Skip(r, t); }
                    result.Add(data);
                }
            }
            return result;
        }
    }
}
