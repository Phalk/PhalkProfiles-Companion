using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PhalkProfilesStandalone;
using PlayniteCloudSaves;

static class AutomaticBackupSmoke
{
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    static IEnumerable<Control> ControlsOf(Control c) { foreach (Control child in c.Controls) { yield return child; foreach (var nested in ControlsOf(child)) yield return nested; } }
    [STAThread] static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "phalk-auto-test-" + Guid.NewGuid().ToString("N"));
        try {
            Localization.Initialize(root, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            var manager = new SaveManager(root);
            var old = new Game { Id = "steamshortcut_1", Name = "Game A", Location = root };
            var current = new Game { Id = "steamshortcut_2", Name = "Game A", Location = root };
            var entry = new SaveEntry { Root = "InstallDir", Relative = "save.dat" };
            var profile = new Profile { Auto = true, Entries = new List<SaveEntry> { entry } };
            manager.Set(old, profile);
            string save = Path.Combine(root, "renamed-save.dat"); File.WriteAllText(save, "save contents");
            manager.SaveLocations(old, profile, new Dictionary<string, string> { { entry.Id, save } });
            manager.Map(old, "Documents", root);
            manager.ReconcileGameIds(new[] { current });
            var migrated = manager.Get(current);
            Check(migrated.Auto && migrated.History == profile.History && migrated.Entries.Single().Id == entry.Id, "migration lost configured backup");
            Check(new SaveManager(root).Get(current).History == profile.History, "migration was not persisted");
            Check(manager.Resolve(current, migrated.Entries[0]) == save && manager.ResolveRoot(current, "Documents") == root, "migration lost save locations");
            string destination = Path.Combine(root, "destination"); Directory.CreateDirectory(destination);
            manager.UseLocal(destination, 5); manager.Backup(current);
            Check(manager.History(profile.History).Count == 1, "configured save backup was not created");
            var ambiguousOld = new Game { Id = "steamshortcut_3", Name = "Ambiguous" };
            manager.Set(ambiguousOld, new Profile { Auto = true, Entries = new List<SaveEntry> { entry } });
            manager.ReconcileGameIds(new[] { current, new Game { Id = "steamshortcut_4", Name = "Ambiguous" }, new Game { Id = "steamshortcut_5", Name = "Ambiguous" } });
            Check(manager.HasConfiguredSaves(ambiguousOld), "ambiguous game migrated");
            using (var view = new SavesWindow(manager, current, g => false)) {
                var option = ControlsOf(view).OfType<CheckBox>().First(c => c.Text.Contains("automaticamente ao fechar"));
                option.Checked = false;
                Check(!new SaveManager(root).Get(current).Auto, "checkbox change was not saved");
                option.Checked = true;
                Check(new SaveManager(root).Get(current).Auto, "checkbox activation was not saved");
            }
            var a = new Game { Id = "a" }; var b = new Game { Id = "b" };
            var tracker = new AutomaticBackupTracker(); var active = new HashSet<string> { "a", "b" };
            Func<Game, bool> running = g => active.Contains(g.Id);
            Check(tracker.Update(new[] { a, b }, running, g => true).Count == 0, "backup started while running");
            active.Remove("a"); Check(tracker.Update(new[] { a, b }, running, g => true).Single().Id == "a", "first game close was missed");
            active.Remove("b"); Check(tracker.Update(new[] { a, b }, running, g => true).Single().Id == "b", "second game close was missed");
            Check(tracker.Update(new[] { a, b }, running, g => true).Count == 0, "duplicate close");
            tracker.Rearm(a); Check(tracker.Update(new[] { a }, running, g => true).Single().Id == "a", "rearmed game was missed");
            var shortcut = new Game { Id = "steamshortcut_2", Executable = @"C:\Games\GameA\game.exe", Location = @"C:\Games\GameA" };
            Check(GameProcessMatcher.IsRunning(shortcut, null, new[] { @"C:\Games\GameA\game.exe" }), "direct Steam shortcut process missed");
            Check(!GameProcessMatcher.IsRunning(new Game { Id = "x", Executable = @"C:\Program Files\Heroic\Heroic.exe", Location = @"C:\Program Files\Heroic" }, null, new[] { @"C:\Program Files\Heroic\Heroic.exe" }), "shared launcher treated as game");
            Console.WriteLine("Automatic backup smoke tests passed.");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
