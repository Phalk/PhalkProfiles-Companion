using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlayniteCloudSaves;

static class CloudSavesSmoke
{
    static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "phalk-save-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            string saveDir = Path.Combine(root, "game"); Directory.CreateDirectory(saveDir);
            string file = Path.Combine(saveDir, "save.dat"); File.WriteAllText(file, "first");
            var profile = new Profile { Name = "Test game", Entries = new List<SaveEntry> { new SaveEntry { Root = "test", Relative = "", Folder = true } } };
            Func<SaveEntry, string> resolve = delegate { return saveDir; };
            var local = new LocalStorage(Path.Combine(root, "destination"));
            var service = new BackupService(Path.Combine(root, "app"), local, 5);
            service.Backup(profile, resolve).GetAwaiter().GetResult();
            var versions = local.List(profile.History).GetAwaiter().GetResult();
            Assert(versions.Count == 1 && service.PendingCount == 0, "first backup failed");
            service.Backup(profile, resolve).GetAwaiter().GetResult();
            Assert(local.List(profile.History).GetAwaiter().GetResult().Count == 1, "duplicate version created");
            File.WriteAllText(file, "second");
            service.Backup(profile, resolve).GetAwaiter().GetResult();
            Assert(local.List(profile.History).GetAwaiter().GetResult().Count == 2, "second version missing");
            string archive = Path.Combine(root, "download.zip"); local.Download(versions[0], archive).GetAwaiter().GetResult();
            var manifest = Archive.ReadManifest(archive);
            var files = Archive.Prepare(archive, manifest, resolve, Path.Combine(root, "stage"));
            string safety = Path.Combine(root, "safety"); Archive.Restore(files, safety);
            Assert(File.ReadAllText(file) == "first", "restore failed");
            Assert(Directory.GetFiles(safety).Any(p => File.ReadAllText(p) == "second"), "safety copy missing");
            var bad = Archive.ReadManifest(archive); bad.Fingerprint = new string('0', 64);
            bool rejected = false; try { Archive.Prepare(archive, bad, resolve, Path.Combine(root, "invalid")); } catch (IOException) { rejected = true; }
            Assert(rejected && File.ReadAllText(file) == "first", "corrupt manifest not rejected");
            var queued = new BackupService(Path.Combine(root, "offline"), new LocalStorage(null), 5);
            File.WriteAllText(file, "offline"); queued.Backup(profile, resolve).GetAwaiter().GetResult();
            Assert(queued.PendingCount == 1, "offline backup not queued");
            queued.ChangeStorage(delegate { return System.Threading.Tasks.Task.FromResult((ICloudStorage)local); }).GetAwaiter().GetResult();
            queued.Flush().GetAwaiter().GetResult();
            Assert(queued.PendingCount == 0 && local.List(profile.History).GetAwaiter().GetResult().Count == 3, "retry failed");
            var discarded = new HashSet<string>();
            var disabledQueue = new BackupService(Path.Combine(root, "disabled"), new LocalStorage(null), 5, h => discarded.Contains(h));
            disabledQueue.Backup(profile, resolve).GetAwaiter().GetResult();
            disabledQueue.DiscardHistory(profile.History, () => discarded.Add(profile.History)).GetAwaiter().GetResult();
            Assert(disabledQueue.PendingCount == 0, "removed game's pending backup was not discarded");
            bool rejectedStale = false; try { disabledQueue.Backup(profile, resolve).GetAwaiter().GetResult(); } catch (IOException) { rejectedStale = true; }
            Assert(rejectedStale && disabledQueue.PendingCount == 0, "stale backup continued after removal");
            File.WriteAllText(file, "snapshot-a"); string second = Path.Combine(saveDir, "other.dat"); File.WriteAllText(second, "snapshot-b");
            string multi = Path.Combine(root, "multi.zip"); var multiManifest = Archive.Create(profile, resolve, multi);
            File.WriteAllText(file, "current-a"); File.WriteAllText(second, "current-b");
            var multiFiles = Archive.Prepare(multi, multiManifest, resolve, Path.Combine(root, "multi-stage"));
            bool rolledBack = false;
            try { Archive.Restore(multiFiles, Path.Combine(root, "rollback-safety"), delegate(int count) { if (count == 1) throw new IOException("simulated failure"); }); }
            catch (IOException) { rolledBack = true; }
            Assert(rolledBack && File.ReadAllText(file) == "current-a" && File.ReadAllText(second) == "current-b", "restore rollback failed");
            Assert(Detection.LooksLikeSave(@"E:\Games\Example\slot01.sav"), "save extension not recognized");
            Assert(Detection.LooksLikeSave(@"D:\Games\Example\savegame\progress.ini"), "save folder not recognized");
            Assert(!Detection.LooksLikeSave(@"D:\Games\Example\cache\save.sav"), "cache included");
            Assert(!Detection.LooksLikeSave(@"E:\Games\Example\notes.txt"), "unrelated file included");
            var monitor = new Detection(new[] { saveDir }, null, true); monitor.Start();
            File.WriteAllText(Path.Combine(saveDir, "slot99.sav"), "save");
            File.WriteAllText(Path.Combine(saveDir, "unrelated.txt"), "not a save");
            System.Threading.Thread.Sleep(3000);
            var found = monitor.Finish();
            if (!found.Any(c => Path.GetFileName(c.Path) == "slot99.sav")) Console.WriteLine("Detection details: " + monitor.Problems + " / candidates: " + String.Join(", ", found.Select(c => c.Path)));
            Assert(found.Any(c => Path.GetFileName(c.Path) == "slot99.sav") && !found.Any(c => Path.GetFileName(c.Path) == "unrelated.txt"), "filtered filesystem detection failed");
            var volumeMonitor = new Detection(new[] { Path.GetPathRoot(saveDir) }, null, true); volumeMonitor.Start();
            string volumeFile = Path.Combine(saveDir, "slot100.sav"); File.WriteAllText(volumeFile, "save");
            System.Threading.Thread.Sleep(2500);
            var volumeFound = volumeMonitor.Finish();
            Assert(volumeFound.Any(c => String.Equals(c.Path, volumeFile, StringComparison.OrdinalIgnoreCase)), "volume-wide detection failed: " + volumeMonitor.Problems);
            var roots = new Roots(new State());
            var game = new Playnite.SDK.Models.Game { Id = Guid.NewGuid(), InstallDirectory = saveDir };
            var entry = roots.Make(game, file, false);
            Assert(entry.Root == "InstallDir" && entry.Relative == "save.dat", "installation-relative path not created");
            string moved = Path.Combine(root, "moved"); Directory.CreateDirectory(moved); game.InstallDirectory = moved;
            Assert(roots.Resolve(game, entry) == Path.Combine(moved, "save.dat"), "installation-relative path did not follow game location");
            Console.WriteLine("Backup, restore, rollback, queue, filtered detection and relative paths passed.");
        } finally { Directory.Delete(root, true); }
    }
}
