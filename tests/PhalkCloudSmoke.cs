using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Net;
using Newtonsoft.Json.Linq;
using PlayniteCloudSaves;
class TestPhalkCloud {
    static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    static void Main() {
        string root = Path.Combine(Path.GetTempPath(), "phalk-cloud-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try {
            string file = Path.Combine(root, "save.dat"); File.WriteAllText(file, "first");
            var profile = new Profile { Name = "Jogo Teste", Entries = new List<SaveEntry> { new SaveEntry { Root = "test", Relative = "", Folder = false } } };
            var storage = new PhalkStorage(() => Tuple.Create("user", "secret"), "http://127.0.0.1:18746/cloud_saves.php"); storage.Test();
            var locations = storage.GetSaveLocations("Jogo Teste"); Assert((string)locations["ludusavi"]["paths"][0]["path"] == "<winDocuments>/Game/Saves" && locations["community_paths"].HasValues, "locations API");
            var service = new BackupService(Path.Combine(root, "queue"), storage, 5);
            service.Backup(profile, e => file).GetAwaiter().GetResult();
            var versions = storage.List(profile.History).GetAwaiter().GetResult(); Assert(versions.Count == 1 && service.PendingCount == 0, "upload");
            string download = Path.Combine(root, "download.zip"); storage.Download(versions[0], download).GetAwaiter().GetResult(); Assert(Archive.ReadManifest(download).Fingerprint == versions[0].Fingerprint, "download");
            using (var zip = ZipFile.OpenRead(download)) { var entry = zip.GetEntry("files/" + profile.Entries[0].Id + "/save.bin"); Assert(entry != null && entry.Name == "save.bin" && entry.Length == 5, "single save was not stored as a file"); }
            var downloadedManifest = Archive.ReadManifest(download); var staged = Archive.Prepare(download, downloadedManifest, e => file, Path.Combine(root,"stage"));
            File.WriteAllText(file,"changed"); Archive.Restore(staged, Path.Combine(root,"safety")); Assert(File.ReadAllText(file)=="first", "single file restore failed");
            var initialUsage=storage.GetUsage();
            using(var client=new WebClient())client.DownloadString("http://127.0.0.1:18746/?action=mock_quota&limit="+initialUsage.UsedBytes);
            var quotaProfile=new Profile { Name="Another game", Entries=profile.Entries };
            bool quotaRejected=false; try { storage.Upload(download,new Manifest { Profile=quotaProfile }).GetAwaiter().GetResult(); } catch(IOException ex) { quotaRejected=ex.Message.Contains("Espaço insuficiente"); }
            Assert(quotaRejected && storage.GetUsage().SaveCount==1,"insufficient quota was not rejected before upload");
            var quotaQueue=new BackupService(Path.Combine(root,"quota-queue"),storage,5); bool quotaError=false;
            try { quotaQueue.Backup(quotaProfile,e=>file).GetAwaiter().GetResult(); } catch(CloudSpaceException) { quotaError=true; }
            Assert(quotaError && quotaQueue.PendingCount==1,"quota error was hidden or pending backup was lost");
            using(var client=new WebClient()) { var result=JObject.Parse(client.DownloadString("http://127.0.0.1:18746/?action=mock_quota&limit="+(initialUsage.UsedBytes+1000))); Assert((int)result["uploads"]==1,"upload was attempted despite insufficient quota"); }
            File.WriteAllText(file, "second"); service.Backup(profile, e => file).GetAwaiter().GetResult();
            var newer = storage.List(profile.History).GetAwaiter().GetResult(); Assert(newer.Count == 1 && newer[0].Version != versions[0].Version, "replacement");
            var usage = storage.GetUsage(); Assert(usage.UsedBytes > 0 && usage.SaveCount == 1 && usage.AvailableBytes == usage.LimitBytes - usage.UsedBytes, "quota");
            using(var client=new WebClient())client.DownloadString("http://127.0.0.1:18746/?action=mock_quota&limit=209715200");
            var legacyProfile = new Profile { Name="Legacy game", Entries=new List<SaveEntry> { new SaveEntry { Root="test", Relative="", Folder=false } } };
            string clean=Path.Combine(root,"clean.zip"), legacy=Path.Combine(root,"legacy.zip"); var legacyManifest=Archive.Create(legacyProfile,e=>file,clean);
            using(var source=ZipFile.OpenRead(clean)) using(var target=ZipFile.Open(legacy,ZipArchiveMode.Create)) foreach(var sourceEntry in source.Entries) {
                string name=sourceEntry.FullName.StartsWith("files/") ? "files/"+legacyProfile.Entries[0].Id+"/" : sourceEntry.FullName;
                using(var input=sourceEntry.Open()) using(var output=target.CreateEntry(name).Open()) input.CopyTo(output);
            }
            Assert(Archive.HasLegacySingleFileEntries(legacy,legacyManifest), "legacy archive not recognized");
            var oldStaged=Archive.Prepare(legacy,legacyManifest,e=>file,Path.Combine(root,"legacy-stage")); Assert(oldStaged.Count==1,"legacy restore failed");
            var pendingService = new BackupService(Path.Combine(root,"legacy-pending"), storage, 5);
            string queuedLegacy=Path.Combine(pendingService.PendingDir,Guid.NewGuid().ToString("N")+".zip"); File.Copy(legacy,queuedLegacy);
            pendingService.Flush().GetAwaiter().GetResult(); Assert(pendingService.PendingCount==0,"legacy pending upload failed");
            var migrated=pendingService.Storage.List(legacyProfile.History).GetAwaiter().GetResult(); Assert(migrated.Count==1 && migrated[0].ArchiveLayoutVersion>=2,"legacy pending archive was not upgraded");
            storage.Upload(legacy,legacyManifest).GetAwaiter().GetResult();
            var oldRemote=storage.List(legacyProfile.History).GetAwaiter().GetResult(); Assert(oldRemote.Count==1&&oldRemote[0].ArchiveLayoutVersion==0,"legacy remote not recognized");
            service.Backup(legacyProfile,e=>file).GetAwaiter().GetResult();
            var fixedRemote=storage.List(legacyProfile.History).GetAwaiter().GetResult(); Assert(fixedRemote.Count==1&&fixedRemote[0].ArchiveLayoutVersion>=2,"unchanged legacy remote was not replaced");
            string fixedPath=Path.Combine(root,"fixed.zip"); storage.Download(fixedRemote[0],fixedPath).GetAwaiter().GetResult();
            using(var zip=ZipFile.OpenRead(fixedPath))Assert(zip.GetEntry("files/"+legacyProfile.Entries[0].Id+"/save.bin")!=null,"legacy remote still has a directory entry");
            bool rejected = false; try { storage.Download(versions[0], Path.Combine(root, "old.zip")).GetAwaiter().GetResult(); } catch (IOException) { rejected = true; } Assert(rejected, "changed remote backup accepted");
            var other = new Profile { Name = profile.Name, Entries = profile.Entries }; string message = service.Backup(other, e => file).GetAwaiter().GetResult();
            Assert(service.PendingCount == 1 && message.Contains("histórico"), "different history overwritten");
            Console.WriteLine("Cloud upload, replacement, download, stale version and history conflict passed.");
        } finally { Directory.Delete(root, true); }
    }
}
