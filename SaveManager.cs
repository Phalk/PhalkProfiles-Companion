using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PlayniteCloudSaves;
using PluginGame = Playnite.SDK.Models.Game;

namespace PhalkProfilesStandalone
{
    sealed class PendingSaveReview
    {
        public Game Game { get; set; }
        public List<Candidate> Candidates { get; set; }
        public string Problems { get; set; }
    }
    sealed class SaveLocationLookup
    {
        public List<Candidate> Candidates = new List<Candidate>();
        public List<string> SimilarGames = new List<string>();
        public bool NoExactMatch;
    }
    sealed class SaveSize
    {
        public long Bytes;
        public int Files;
    }
    sealed class SaveManager
    {
        readonly string directory;
        readonly string statePath;
        State state;
        readonly ProtectedStore protectedStore;
        readonly BackupService backups;
        readonly Func<Tuple<string, string>> credentials;
        Dictionary<string, string> saveLocations;
        readonly object stateLock = new object();
        public event EventHandler CloudChanged;
        public event Action<Game> BackupRemoved;
        void NotifyCloudChanged() { var handler = CloudChanged; if (handler != null) handler(this, EventArgs.Empty); }
        public SaveManager(string directoryOverride = null, Func<Tuple<string, string>> credentials = null)
        {
            this.credentials = credentials;
            directory = directoryOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhalkProfilesStandalone", "saves");
            Directory.CreateDirectory(directory);
            statePath = Path.Combine(directory, "state.json");
            state = File.Exists(statePath) ? Util.Read<State>(statePath) : new State();
            if (state == null) throw new InvalidDataException("Invalid save settings.");
            string locationsFile = Path.Combine(directory, "locations.json");
            saveLocations = File.Exists(locationsFile) ? Util.Read<Dictionary<string, string>>(locationsFile) : new Dictionary<string, string>();
            if (saveLocations == null) throw new InvalidDataException("Invalid save location mappings.");
            protectedStore = new ProtectedStore(Path.Combine(directory, "ftp-config"));
            FtpSettings ftp = null;
            try { ftp = protectedStore.GetAsync<FtpSettings>("server").GetAwaiter().GetResult(); } catch { }
            backups = new BackupService(directory, StorageFactory.Create(state, ftp, credentials), state.MaxVersions, delegate(string history) { lock (stateLock) return state.DiscardedHistories != null && state.DiscardedHistories.Contains(history); });
        }
        public string DirectoryPath { get { return directory; } }
        public List<PendingSaveReview> ReadReviews()
        {
            lock (stateLock) { string file = Path.Combine(directory, "reviews.json"); return File.Exists(file) ? Util.Read<List<PendingSaveReview>>(file) ?? new List<PendingSaveReview>() : new List<PendingSaveReview>(); }
        }
        public void WriteReviews(List<PendingSaveReview> reviews)
        {
            lock (stateLock) Util.Write(Path.Combine(directory, "reviews.json"), reviews);
        }
        public int PendingCount { get { return backups.PendingCount; } }
        public bool CloudAccountAvailable { get { return new PhalkStorage(credentials).Connected; } }
        public CloudUsage CloudUsage() { return new PhalkStorage(credentials).GetUsage(); }
        public List<Candidate> KnownLocations(Game game) { return LookupKnownLocations(game).Candidates; }
        public SaveLocationLookup LookupKnownLocations(Game game, string confirmedTitle = null)
        {
            var service = new PhalkStorage(credentials);
            string store = game.Platform == null && !game.Id.StartsWith("steamshortcut_") ? "steam" : String.Equals(game.Platform, "GOG", StringComparison.OrdinalIgnoreCase) ? "gog" : String.Equals(game.Platform, "Epic", StringComparison.OrdinalIgnoreCase) ? "epic" : null;
            string requestedTitle = confirmedTitle ?? game.Name;
            Newtonsoft.Json.Linq.JObject response = null;
            if (service.Connected) try { response = service.GetSaveLocations(requestedTitle); } catch (Exception ex) when (ex is IOException || ex is Newtonsoft.Json.JsonException) { }
            if (response == null) response = new Newtonsoft.Json.Linq.JObject { ["ludusavi"] = new Newtonsoft.Json.Linq.JObject(), ["community_paths"] = new Newtonsoft.Json.Linq.JArray() };
            Newtonsoft.Json.Linq.JObject catalog, emulatorCatalog;
            LudusaviManifests.Load(out catalog, out emulatorCatalog);
            var paths = (response["ludusavi"] as Newtonsoft.Json.Linq.JObject)?["paths"] as Newtonsoft.Json.Linq.JArray;
            if (paths == null) { response["ludusavi"] = new Newtonsoft.Json.Linq.JObject { ["paths"] = new Newtonsoft.Json.Linq.JArray() }; paths = (Newtonsoft.Json.Linq.JArray)response["ludusavi"]["paths"]; }
            if (catalog == null) { try { catalog = SaveLocationCatalog.Load(); } catch (IOException) { } }
            var match = catalog == null ? null : SaveLocationCatalog.Exact(catalog, requestedTitle);
            if (match != null) {
                response["matched_game"] = match["matched_game"];
                var extraPaths = match["ludusavi"]?["paths"] as Newtonsoft.Json.Linq.JArray;
                if (extraPaths != null) foreach (var item in extraPaths) paths.Add(item.DeepClone());
            }
            string appId = store == "steam" ? game.Id : null;
            if (String.IsNullOrEmpty(appId)) try { LocalAchievementGame localGame; var settings = LocalAchievements.Load(); if (settings.Games.TryGetValue(game.Id, out localGame) && localGame != null) appId = localGame.AppId; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException) { }
            var emulatorPaths = LudusaviManifests.ScopedEmulatorPaths(emulatorCatalog, appId);
            response["emulator_paths"] = emulatorPaths;
            bool noExact = match == null && paths.Count == 0 && confirmedTitle == null;
            var similar = noExact && catalog != null ? SaveLocationCatalog.Similar(catalog, game.Name, store, store == "steam" ? game.Id : game.SourceId) : new List<string>();
            var roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "<home>", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) },
                { "<base>", game.Location },
                { "<winDocuments>", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
                { "<winAppData>", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) },
                { "<winLocalAppData>", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) },
                { "<winProgramData>", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) },
                { "<winPublic>", Environment.GetEnvironmentVariable("PUBLIC") }
            };
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!String.IsNullOrEmpty(local)) roots["<winLocalAppDataLow>"] = Path.Combine(Path.GetDirectoryName(local), "LocalLow");
            if (store == "steam") {
                using (var steam = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) {
                    string path = steam == null ? null : steam.GetValue("SteamPath") as string;
                    if (!String.IsNullOrEmpty(path)) roots["<root>"] = path;
                }
                using (var active = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess")) {
                    object value = active == null ? null : active.GetValue("ActiveUser"); uint account;
                    if (value != null && UInt32.TryParse(Convert.ToString(value), out account) && account != 0) roots["<storeUserId>"] = account.ToString();
                }
            }
            var candidates = KnownSaveLocations.Find(response, roots, store);
            return new SaveLocationLookup { Candidates = candidates, NoExactMatch = noExact && candidates.Count == 0, SimilarGames = similar };
        }
        public string Destination { get { return backups.Storage.Connected ? backups.Storage.Name : "Not configured"; } }
        public string LocalFolder { get { lock (stateLock) return state.LocalFolder ?? ""; } }
        public int MaxVersions { get { return backups.MaxVersions; } }
        public bool AutoDetect { get { lock (stateLock) return state.AutoDetect; } }
        public void SetAutoDetect(bool value) { lock (stateLock) { state.AutoDetect = value; WriteState(); } }
        public bool DetectionDisabled(Game game) { lock (stateLock) return state.ExcludedGames != null && state.ExcludedGames.Contains(AsPluginGame(game).Id.ToString()); }
        public void SetDetectionDisabled(Game game, bool disabled)
        {
            lock (stateLock) {
                if (state.ExcludedGames == null) state.ExcludedGames = new HashSet<string>();
                if (disabled) state.ExcludedGames.Add(AsPluginGame(game).Id.ToString()); else state.ExcludedGames.Remove(AsPluginGame(game).Id.ToString());
                WriteState();
            }
        }
        public Detection DetectionFor(Game game)
        {
            lock (stateLock) {
                var roots = new List<string>();
                foreach (var drive in DriveInfo.GetDrives()) try { if (drive.IsReady) roots.Add(drive.RootDirectory.FullName); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                roots.AddRange(new Roots(state).WatchRoots(AsPluginGame(game)));
                var distinct = new List<string>();
                foreach (var root in roots.OrderBy(x => x.Length)) if (!distinct.Any(existing => Util.Under(existing, root))) distinct.Add(root);
                var excluded = new List<string> { directory };
                var local = backups.Storage as LocalStorage;
                if (local != null && local.Connected) excluded.Add(local.Root);
                return new Detection(distinct, excluded, true);
            }
        }
        public FtpSettings FtpSettings { get { return protectedStore.GetAsync<FtpSettings>("server").GetAwaiter().GetResult() ?? new FtpSettings(); } }
        static PluginGame AsPluginGame(Game game)
        {
            byte[] hash; using (var sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(game.Id));
            byte[] id = new byte[16]; Array.Copy(hash, id, 16);
            return new PluginGame { Id = new Guid(id), InstallDirectory = game.Location };
        }
        void WriteState() { Util.Write(statePath, state); }
        public Profile Get(Game game)
        {
            lock (stateLock) { Profile p; return state.Profiles.TryGetValue(game.Id, out p) ? Util.Clone(p) : new Profile { Name = game.Name }; }
        }
        public bool HasConfiguredSaves(Game game)
        {
            lock (stateLock) { Profile profile; return state.Profiles.TryGetValue(game.Id, out profile) && profile != null && profile.Entries != null && profile.Entries.Count > 0; }
        }
        public void SetAutoBackup(Game game, bool enabled)
        {
            lock (stateLock) {
                Profile p;
                if (!state.Profiles.TryGetValue(game.Id, out p) || p == null || p.Entries == null || p.Entries.Count == 0) return;
                bool previous = p.Auto; p.Auto = enabled;
                try { WriteState(); } catch { p.Auto = previous; throw; }
            }
        }
        static string IdentityKind(string id) { return id.StartsWith("steamshortcut_", StringComparison.OrdinalIgnoreCase) ? "shortcut" : id.StartsWith("local_", StringComparison.OrdinalIgnoreCase) ? "local" : "other"; }
        public void ReconcileGameIds(IEnumerable<Game> detected)
        {
            lock (stateLock) {
                var games = detected.Where(g => g != null && !String.IsNullOrWhiteSpace(g.Id) && !String.IsNullOrWhiteSpace(g.Name)).GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                if (!state.Profiles.Any(p => p.Value != null && p.Value.Entries != null && p.Value.Entries.Count > 0 && IdentityKind(p.Key) != "other" && !games.Any(g => String.Equals(g.Id, p.Key, StringComparison.OrdinalIgnoreCase)))) return;
                var stateCopy = Util.Clone(state); var locations = new Dictionary<string, string>(saveLocations); bool changed = false, locationsChanged = false;
                foreach (var old in state.Profiles.ToArray()) {
                    if (old.Value == null || old.Value.Entries == null || old.Value.Entries.Count == 0 || String.IsNullOrWhiteSpace(old.Value.Name) || games.Any(g => String.Equals(g.Id, old.Key, StringComparison.OrdinalIgnoreCase))) continue;
                    string kind = IdentityKind(old.Key); if (kind == "other") continue;
                    var matches = games.Where(g => IdentityKind(g.Id) == kind && String.Equals(g.Name.Trim(), old.Value.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count != 1 || stateCopy.Profiles.ContainsKey(matches[0].Id)) continue;
                    int sameProfiles = state.Profiles.Count(p => p.Value != null && p.Value.Entries != null && p.Value.Entries.Count > 0 && IdentityKind(p.Key) == kind && String.Equals((p.Value.Name ?? "").Trim(), old.Value.Name.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (sameProfiles != 1) continue;
                    var replacement = matches[0]; string oldPrefix = old.Key + "|", newPrefix = replacement.Id + "|";
                    var movedLocations = saveLocations.Where(p => p.Key.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (movedLocations.Any(p => locations.ContainsKey(newPrefix + p.Key.Substring(oldPrefix.Length)) && locations[newPrefix + p.Key.Substring(oldPrefix.Length)] != p.Value)) continue;
                    foreach (var pair in movedLocations) { locations[newPrefix + pair.Key.Substring(oldPrefix.Length)] = pair.Value; locationsChanged = true; }
                    string oldPlugin = AsPluginGame(new Game { Id = old.Key }).Id.ToString(), newPlugin = AsPluginGame(replacement).Id.ToString();
                    string oldMap = oldPlugin + "|", newMap = newPlugin + "|";
                    foreach (var pair in state.Mappings.Where(p => p.Key.StartsWith(oldMap, StringComparison.OrdinalIgnoreCase)).ToList()) {
                        string key = newMap + pair.Key.Substring(oldMap.Length);
                        if (!stateCopy.Mappings.ContainsKey(key)) stateCopy.Mappings[key] = pair.Value;
                    }
                    if (stateCopy.ExcludedGames != null && stateCopy.ExcludedGames.Contains(oldPlugin)) stateCopy.ExcludedGames.Add(newPlugin);
                    stateCopy.Profiles.Remove(old.Key); stateCopy.Profiles[replacement.Id] = Util.Clone(old.Value); changed = true;
                }
                if (!changed) return;
                if (locationsChanged) Util.Write(Path.Combine(directory, "locations.json"), locations);
                Util.Write(statePath, stateCopy); state = stateCopy; saveLocations = locations;
            }
        }
        public List<Game> AutomaticGames(IEnumerable<Game> detected)
        {
            lock (stateLock) return detected.Where(g => { Profile p; return g != null && !String.IsNullOrEmpty(g.Id) && state.Profiles.TryGetValue(g.Id, out p) && p != null && p.Auto && p.Entries != null && p.Entries.Count > 0; }).GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }
        public List<Game> ConfiguredGames(IEnumerable<Game> detected)
        {
            lock (stateLock) {
                var available = detected.Where(g => g != null && !String.IsNullOrWhiteSpace(g.Id)).GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                var games = new List<Game>();
                foreach (var pair in state.Profiles) {
                    var profile = pair.Value;
                    if (profile == null || profile.Entries == null || profile.Entries.Count == 0) continue;
                    Game game;
                    if (!available.TryGetValue(pair.Key, out game)) game = new Game { Id = pair.Key, Name = String.IsNullOrWhiteSpace(profile.Name) ? pair.Key : profile.Name, Platform = Localization.T("Não detectado") };
                    games.Add(game);
                }
                return games;
            }
        }
        public void Set(Game game, Profile profile)
        {
            lock (stateLock) { profile.Name = game.Name; state.Profiles[game.Id] = Util.Clone(profile); if (state.DiscardedHistories != null && profile.Entries != null && profile.Entries.Count > 0) state.DiscardedHistories.Remove(profile.History); WriteState(); }
        }
        public void RemoveBackup(Game game)
        {
            string history;
            lock (stateLock) {
                Profile existing; history = state.Profiles.TryGetValue(game.Id, out existing) && existing != null ? existing.History : null;
                if (history != null && state.Profiles.Any(p => p.Key != game.Id && p.Value != null && p.Value.History == history)) throw new IOException("Este histórico está vinculado a mais de um jogo. Não foi possível removê-lo sem afetar os outros.");
            }
            if (String.IsNullOrEmpty(history)) throw new InvalidOperationException("Este jogo não possui um backup configurado.");
            try {
                backups.DiscardHistory(history, delegate {
                    lock (stateLock) {
                        Profile current;
                        if (!state.Profiles.TryGetValue(game.Id, out current) || current == null || current.History != history) throw new IOException("A configuração do jogo mudou. Atualize a lista e tente novamente.");
                        if (state.Profiles.Any(p => p.Key != game.Id && p.Value != null && p.Value.History == history)) throw new IOException("Este histórico está vinculado a mais de um jogo. Não foi possível removê-lo sem afetar os outros.");
                        if (state.ExcludedGames == null) state.ExcludedGames = new HashSet<string>();
                        if (state.DiscardedHistories == null) state.DiscardedHistories = new HashSet<string>();
                        string exclusion = AsPluginGame(game).Id.ToString(); bool hadExclusion = state.ExcludedGames.Contains(exclusion), hadDiscard = state.DiscardedHistories.Contains(history);
                        state.ExcludedGames.Add(exclusion); state.DiscardedHistories.Add(history); state.Profiles.Remove(game.Id);
                        try { WriteState(); } catch { state.Profiles[game.Id] = current; if (!hadExclusion) state.ExcludedGames.Remove(exclusion); if (!hadDiscard) state.DiscardedHistories.Remove(history); throw; }
                    }
                }).GetAwaiter().GetResult();
            } finally {
                if (DetectionDisabled(game) && !HasConfiguredSaves(game)) { var handler = BackupRemoved; if (handler != null) handler(game); NotifyCloudChanged(); }
            }
        }
        public SaveEntry Entry(Game game, string path, bool folder)
        {
            lock (stateLock) { var entry = new Roots(state).Make(AsPluginGame(game), path, folder); WriteState(); return entry; }
        }
        public string Resolve(Game game, SaveEntry entry)
        {
            return Resolve(game, entry, null);
        }
        public SaveSize Measure(Game game, Profile profile, System.Threading.CancellationToken cancellation)
        {
            var result = new SaveSize(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in profile.Entries) {
                cancellation.ThrowIfCancellationRequested();
                string path = Resolve(game, entry);
                var files = entry.Folder ? Util.Walk(path) : new[] { path };
                foreach (string file in files) {
                    cancellation.ThrowIfCancellationRequested();
                    if (!seen.Add(Util.Full(file))) continue;
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("O save contém um link que não pode ser incluído.");
                    checked { result.Bytes += new FileInfo(file).Length; result.Files++; }
                }
            }
            return result;
        }
        static string LocationKey(Game game, SaveEntry entry) { return game.Id + "|" + entry.Id; }
        static string SafeLocation(SaveEntry entry, string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) throw new IOException("Escolha um caminho absoluto para o save.");
            string full = Path.GetFullPath(path);
            if (entry.Folder) {
                if (File.Exists(full)) throw new IOException("O destino escolhido deve ser uma pasta.");
                return Util.Safe(full, "");
            }
            if (Directory.Exists(full) || String.IsNullOrEmpty(Path.GetFileName(full))) throw new IOException("O destino escolhido deve ser um arquivo.");
            return Util.Safe(Path.GetDirectoryName(full), Path.GetFileName(full));
        }
        public string Resolve(Game game, SaveEntry entry, IDictionary<string, string> proposed)
        {
            lock (stateLock) {
                string path;
                if (proposed != null && proposed.TryGetValue(entry.Id, out path)) {
                    if (path != null) return SafeLocation(entry, path);
                    return new Roots(state).Resolve(AsPluginGame(game), entry);
                }
                if (saveLocations.TryGetValue(LocationKey(game, entry), out path)) return SafeLocation(entry, path);
                return new Roots(state).Resolve(AsPluginGame(game), entry);
            }
        }
        public void SaveLocations(Game game, Profile profile, IDictionary<string, string> changes)
        {
            lock (stateLock) {
                var updated = new Dictionary<string, string>(saveLocations);
                foreach (var pair in changes) {
                    var entry = profile.Entries.Single(e => e.Id == pair.Key);
                    string key = LocationKey(game, entry);
                    if (pair.Value == null) updated.Remove(key); else updated[key] = SafeLocation(entry, pair.Value);
                }
                Util.Write(Path.Combine(directory, "locations.json"), updated);
                saveLocations = updated;
            }
        }
        public string ResolveRoot(Game game, string key)
        {
            lock (stateLock) return new Roots(state).ResolveRoot(AsPluginGame(game), key);
        }
        public void Map(Game game, string key, string folder)
        {
            lock (stateLock) { new Roots(state).SetMapping(AsPluginGame(game), key, folder); WriteState(); }
        }
        public void UseLocal(string folder, int limit)
        {
            var storage = new LocalStorage(folder);
            if (!storage.Connected) throw new IOException("Select a destination folder.");
            if (Util.Under(storage.Root, backups.PendingDir) || Util.Under(backups.PendingDir, storage.Root)) throw new IOException("The destination must be outside the pending queue.");
            storage.Test().GetAwaiter().GetResult();
            backups.ChangeStorage(delegate { return System.Threading.Tasks.Task.FromResult((ICloudStorage)storage); }).GetAwaiter().GetResult();
            lock (stateLock) { state.LocalFolder = folder; state.Storage = StorageKind.Local; state.MaxVersions = limit; backups.MaxVersions = limit; WriteState(); }
        }
        public void UseFtp(FtpSettings settings, int limit)
        {
            var storage = new FtpStorage(settings);
            storage.Test().GetAwaiter().GetResult();
            protectedStore.StoreAsync("server", settings).GetAwaiter().GetResult();
            backups.ChangeStorage(delegate { return System.Threading.Tasks.Task.FromResult((ICloudStorage)storage); }).GetAwaiter().GetResult();
            lock (stateLock) { state.Storage = StorageKind.Ftp; state.MaxVersions = limit; backups.MaxVersions = limit; WriteState(); }
        }
        public void UsePhalk()
        {
            var storage = new PhalkStorage(credentials);
            storage.Test();
            backups.ChangeStorage(delegate { return System.Threading.Tasks.Task.FromResult((ICloudStorage)storage); }).GetAwaiter().GetResult();
            lock (stateLock) { state.Storage = StorageKind.Phalk; WriteState(); }
            NotifyCloudChanged();
        }
        public string Backup(Game game)
        {
            var profile = Get(game);
            if (profile.Entries == null || profile.Entries.Count == 0) throw new IOException("Configure save paths first.");
            var paths = new Dictionary<string, string>();
            foreach (var entry in profile.Entries) paths.Add(entry.Id, Resolve(game, entry));
            try { return backups.Backup(profile, delegate(SaveEntry entry) { return paths[entry.Id]; }).GetAwaiter().GetResult(); }
            finally { NotifyCloudChanged(); }
        }
        public void Retry() { try { backups.Flush().GetAwaiter().GetResult(); } finally { NotifyCloudChanged(); } }
        public List<RemoteVersion> History(string history) { return backups.Storage.List(history).GetAwaiter().GetResult(); }
        public Manifest Download(RemoteVersion version, string path)
        {
            backups.Storage.Download(version, path).GetAwaiter().GetResult();
            Manifest manifest = Archive.ReadManifest(path);
            if (manifest == null || manifest.Profile == null || manifest.Version != version.Version || manifest.Profile.History != version.History || manifest.Fingerprint != version.Fingerprint) throw new InvalidDataException("Backup metadata does not match the archive.");
            return manifest;
        }
        public void Restore(Game game, string archive, Manifest manifest, IDictionary<string, string> locations = null)
        {
            string work = Path.Combine(directory, "restore-" + Guid.NewGuid().ToString("N"));
            string safety = Path.Combine(directory, "safety", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
            try {
                var files = Archive.Prepare(archive, manifest, delegate(SaveEntry entry) { return Resolve(game, entry, locations); }, work);
                Archive.Restore(files, safety);
            } finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
        }
    }
}
