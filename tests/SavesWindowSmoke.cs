using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using PhalkProfilesStandalone;
using PlayniteCloudSaves;
static class SavesWindowSmoke
{
    static IEnumerable<Control> Descendants(Control root) { foreach (Control c in root.Controls) { yield return c; foreach (var child in Descendants(c)) yield return child; } }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    [STAThread] static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "phalk-ui-test-" + Guid.NewGuid().ToString("N"));
        try {
            Localization.Initialize(root, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            var manager = new SaveManager(root);
            var game = new Game { Id = "test-game", Name = "Jogo de teste", Platform = "Manual", Location = root };
            manager.WriteReviews(new List<PendingSaveReview> { new PendingSaveReview { Game = game, Candidates = new List<PlayniteCloudSaves.Candidate>(), Problems = "" } });
            var reviews = manager.ReadReviews();
            Check(reviews.Count == 1 && reviews[0].Game.Id == game.Id && reviews[0].Candidates.Count == 0, "review without detected files was not persisted");
            manager.SetDetectionDisabled(game, true); Check(manager.DetectionDisabled(game), "per-game refusal was not persisted");
            manager.SetDetectionDisabled(game, false); Check(!manager.DetectionDisabled(game), "per-game detection could not be re-enabled");
            using (var view = new SavesWindow(manager, game, delegate { return false; })) {
                view.TopLevel = false; view.FormBorderStyle = FormBorderStyle.None; AppTheme.Apply(view);
                if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("PHALK_SAVE_PREVIEW"))) {
                    using (var host = new Form { Width = 1000, Height = 850 }) {
                        host.Controls.Add(view); view.Dock = DockStyle.Fill; host.Show(); view.Show(); Application.DoEvents();
                        using (var bitmap = new System.Drawing.Bitmap(host.ClientSize.Width, host.ClientSize.Height)) { host.DrawToBitmap(bitmap, host.ClientRectangle); bitmap.Save(Environment.GetEnvironmentVariable("PHALK_SAVE_PREVIEW")); }
                        host.Controls.Remove(view); host.Close();
                    }
                }
                Check(Descendants(view).OfType<Button>().Any(b => b.Text == "Detectar Save Automaticamente"), "catalog detection action missing");
                Check(Descendants(view).OfType<Button>().Any(b => b.Text == "Monitorar alterações..."), "monitor action missing");
                bool requiresSelection = false;
                var matchTimer = new Timer { Interval = 100 };
                matchTimer.Tick += delegate {
                    foreach (Form dialog in Application.OpenForms) if (dialog.Text == "Confirmar jogo") {
                        var confirm = Descendants(dialog).OfType<Button>().Single(b => b.Text == "Sim, é este jogo");
                        requiresSelection = !confirm.Enabled;
                        Descendants(dialog).OfType<ListBox>().Single().SelectedIndex = 0;
                        confirm.PerformClick(); matchTimer.Stop(); break;
                    }
                };
                matchTimer.Start();
                var selectedTitle = typeof(SavesWindow).GetMethod("ConfirmSimilarGame", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(view, new object[] { new List<string> { "The Witcher 3: Wild Hunt" } });
                matchTimer.Dispose(); Check(requiresSelection && (string)selectedTitle == "The Witcher 3: Wild Hunt", "similar game confirmation failed");
                var cancelTimer = new Timer { Interval = 100 };
                cancelTimer.Tick += delegate { foreach (Form dialog in Application.OpenForms) if (dialog.Text == "Confirmar jogo") { Descendants(dialog).OfType<Button>().Single(b => b.Text == "Cancelar").PerformClick(); cancelTimer.Stop(); break; } };
                cancelTimer.Start(); var cancelledTitle = typeof(SavesWindow).GetMethod("ConfirmSimilarGame", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(view, new object[] { new List<string> { "The Witcher 3: Wild Hunt" } });
                cancelTimer.Dispose(); Check(cancelledTitle == null, "cancelled match was accepted");
                Check(Descendants(view).OfType<Button>().Any(b => b.Text == "Histórico e restauração..."), "history action missing");
                Check(Descendants(view).OfType<Button>().Any(b => b.Text == "Remover backup deste jogo..."), "remove backup action missing");
                Check(!Descendants(view).OfType<Button>().Single(b => b.Text == "Abrir página do save").Enabled, "unconfigured save page action enabled");
                Check(Descendants(view).OfType<Button>().Any(b => b.Text == "Atualizar tamanho"), "save size refresh action missing");
                bool cloudTabFound = false;
                var timer = new Timer { Interval = 100 };
                timer.Tick += delegate {
                    foreach (Form dialog in Application.OpenForms) if (dialog.Text == "Destino dos backups") {
                        var tabs = Descendants(dialog).OfType<TabControl>().First();
                        cloudTabFound = tabs.TabPages.Cast<TabPage>().Any(t => t.Text == "Phalk Profiles");
                        dialog.Close(); timer.Stop(); break;
                    }
                };
                timer.Start();
                typeof(SavesWindow).GetMethod("DestinationSettings", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { manager, view });
                timer.Dispose(); Check(cloudTabFound, "Phalk Profiles destination missing");
                Check(view.CanLeave(), "new view marked dirty");
                var option = Descendants(view).OfType<CheckBox>().First(c => c.Text.Contains("automaticamente ao fechar"));
                option.Checked = !option.Checked;
                Check((bool)typeof(SavesWindow).GetField("dirty", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view), "modified option was not marked dirty");
            }
            string original = Path.Combine(root, "old-game"); Directory.CreateDirectory(Path.Combine(original, "saves"));
            string originalFile = Path.Combine(original, "single.dat"), originalChild = Path.Combine(original, "saves", "slot.sav");
            File.WriteAllText(originalFile, "file snapshot"); File.WriteAllText(originalChild, "folder snapshot");
            var movedGame = new Game { Id = "relocation-game", Name = "Relocation test", Platform = "Manual", Location = original };
            var fileEntry = new SaveEntry { Root = "InstallDir", Relative = "single.dat", Folder = false };
            var folderEntry = new SaveEntry { Root = "InstallDir", Relative = "saves", Folder = true };
            var profile = new Profile { Name = movedGame.Name, Entries = new List<SaveEntry> { fileEntry, folderEntry } };
            manager.Set(movedGame, profile);
            var overlap = new Profile { Entries = new List<SaveEntry> { folderEntry, new SaveEntry { Root = "InstallDir", Relative = @"saves\slot.sav", Folder = false }, fileEntry } };
            var measured = manager.Measure(movedGame, overlap, System.Threading.CancellationToken.None);
            Check(measured.Files == 2 && measured.Bytes == new FileInfo(originalFile).Length + new FileInfo(originalChild).Length, "save size or overlapping file deduplication failed");
            using (var configuredView = new SavesWindow(manager, movedGame, delegate { return false; })) {
                Check(Descendants(configuredView).OfType<Button>().Single(b => b.Text == "Abrir página do save").Enabled, "configured save page action disabled");
            }
            Check(manager.HasConfiguredSaves(movedGame), "configured save paths not recognized");
            Check(!manager.HasConfiguredSaves(game), "unconfigured game appeared as configured");
            var missing = manager.ConfiguredGames(new[] { game });
            Check(missing.Count == 1 && missing[0].Id == movedGame.Id && missing[0].Name == movedGame.Name, "backup for missing game not preserved");
            string archive = Path.Combine(root, "archive.zip"); var manifest = Archive.Create(profile, e => manager.Resolve(movedGame, e), archive);
            File.WriteAllText(originalFile, "old unchanged"); File.WriteAllText(originalChild, "old folder unchanged");
            string target = Path.Combine(root, "new-drive"), folderTarget = Path.Combine(target, "different-folder"), fileTarget = Path.Combine(target, "renamed.dat");
            Directory.CreateDirectory(folderTarget); File.WriteAllText(fileTarget, "prior file"); File.WriteAllText(Path.Combine(folderTarget, "slot.sav"), "prior folder file");
            var proposed = new Dictionary<string, string> { { fileEntry.Id, fileTarget }, { folderEntry.Id, folderTarget } };
            using (var mapping = new RestoreMappingDialog(manager, movedGame, manifest)) {
                Check(mapping.Changes.Count == 0, "opening mapper changed paths");
                Check(Descendants(mapping).OfType<Button>().Any(b => b.Text == "Alterar local..."), "mapping action missing");
            }
            Check(manager.Resolve(movedGame, fileEntry) == originalFile, "temporary mappings modified existing settings");
            manager.Restore(movedGame, archive, manifest, proposed);
            Check(File.ReadAllText(fileTarget) == "file snapshot" && File.ReadAllText(Path.Combine(folderTarget, "slot.sav")) == "folder snapshot", "restore to new locations failed");
            Check(File.ReadAllText(originalFile) == "old unchanged" && File.ReadAllText(originalChild) == "old folder unchanged", "original locations were modified");
            Check(manager.Resolve(movedGame, fileEntry) == originalFile, "restore persisted unconfirmed mappings");
            manager.SaveLocations(movedGame, manifest.Profile, proposed);
            var reopened = new SaveManager(root);
            Check(reopened.Resolve(movedGame, fileEntry) == fileTarget && reopened.Resolve(movedGame, folderEntry) == folderTarget, "mapping did not persist");
            string queued = reopened.Backup(movedGame); Check(reopened.PendingCount == 1 && queued.StartsWith("Pending"), "mapped paths were not usable for later backups");
            string sharedOriginal = File.ReadAllText(fileTarget);
            reopened.RemoveBackup(movedGame);
            Check(!reopened.HasConfiguredSaves(movedGame) && reopened.DetectionDisabled(movedGame), "game removal did not disable backup and detection");
            Check(reopened.PendingCount == 0 && File.ReadAllText(fileTarget) == sharedOriginal, "pending backup not removed or original modified");
            var afterRemoval = new SaveManager(root);
            Check(!afterRemoval.HasConfiguredSaves(movedGame) && afterRemoval.DetectionDisabled(movedGame), "removal was not persisted");
            reopened.Set(movedGame, profile);
            var otherGame = new Game { Id = "other-game", Name = "Other", Location = original };
            Check(reopened.Resolve(otherGame, fileEntry) == originalFile, "mapping leaked to another game");
            reopened.SaveLocations(movedGame, profile, new Dictionary<string, string> { { fileEntry.Id, null } });
            Check(reopened.Resolve(movedGame, fileEntry) == originalFile && reopened.Resolve(movedGame, folderEntry) == folderTarget, "reset did not affect only the chosen save");
            Localization.Initialize(root, System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            using (var englishView = new SavesWindow(reopened, movedGame, delegate { return false; })) {
                AppTheme.Apply(englishView); Localization.Apply(englishView);
                Check(Descendants(englishView).OfType<Button>().Any(b => b.Text == "Back up now"), "English save action missing");
                Check(Descendants(englishView).OfType<Button>().Any(b => b.Text == "History and restore..."), "English restore action missing");
            }
            using (var englishMapping = new RestoreMappingDialog(reopened, movedGame, manifest)) {
                Check(Descendants(englishMapping).OfType<Button>().Any(b => b.Text == "Change location..."), "English mapping action missing");
            }
            Console.WriteLine("Save editor, per-game settings, relocated file/folder restore, persistence and backup passed.");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
