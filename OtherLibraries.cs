using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PhalkProfilesStandalone
{
    sealed class DetectedGame
    {
        public string Name, Platform, Location, Executable, SourceId;
    }

    static class OtherLibraries
    {
        public static List<DetectedGame> Read(List<string> errors)
        {
            var games = new List<DetectedGame>();
            ReadEpic(games, errors);
            ReadHeroic(games, errors);
            ReadEpicV2(games, errors);
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 }) {
                    ReadGog(games, errors, hive, view);
                    ReadBlizzard(games, errors, hive, view);
                }
            var unique = new List<DetectedGame>();
            var seen = new Dictionary<string, DetectedGame>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in games) {
                string key = game.Platform + "|" + game.Location.TrimEnd('\\', '/'); DetectedGame previous;
                if (!seen.TryGetValue(key, out previous)) { seen[key] = game; unique.Add(game); }
                else if (String.IsNullOrEmpty(previous.SourceId)) previous.SourceId = game.SourceId;
            }
            return unique;
        }

        static string Value(Dictionary<string, object> data, string key)
        {
            object value; return data != null && data.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : "";
        }

        static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        }

        static void ReadHeroic(List<DetectedGame> games, List<string> errors)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "heroic");
            string file = Path.Combine(root, @"legendaryConfig\legendary\installed.json");
            if (File.Exists(file)) try {
                var entries = Json().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
                if (entries == null) throw new InvalidDataException("Invalid installed games list.");
                foreach (var pair in entries) {
                    var item = pair.Value as Dictionary<string, object>;
                    if (item == null || String.Equals(Value(item, "is_dlc"), "true", StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Value(item, "title"), location = Value(item, "install_path");
                    if (!String.IsNullOrWhiteSpace(name) && Directory.Exists(location))
                        games.Add(new DetectedGame { Name = name, Platform = "Epic", Location = location, Executable = Value(item, "executable") });
                }
            } catch (Exception ex) { errors.Add("Heroic / Legendary: " + ex.Message); }
            file = Path.Combine(root, @"gog_store\installed.json");
            if (File.Exists(file)) try {
                var data = Json().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
                object installed;
                var entries = data != null && data.TryGetValue("installed", out installed) ? installed as object[] : null;
                if (entries == null) throw new InvalidDataException("Invalid installed games list.");
                foreach (var entry in entries) {
                    var item = entry as Dictionary<string, object>;
                    string name = Value(item, "title"), location = Value(item, "install_path");
                    if (String.IsNullOrEmpty(location)) location = Value(item, "installPath");
                    if (!String.IsNullOrWhiteSpace(name) && Directory.Exists(location))
                        games.Add(new DetectedGame { Name = name, Platform = "GOG", Location = location, Executable = Value(item, "executable") });
                }
            } catch (Exception ex) { errors.Add("Heroic / GOG: " + ex.Message); }
        }

        static void ReadEpicV2(List<DetectedGame> games, List<string> errors)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "com.epicgames.eglv2");
            string file = Path.Combine(root, "installations.jsonl");
            if (!File.Exists(file)) return;
            try {
                var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string catalog = Path.Combine(root, @"cache\prod\catalog-cache.json");
                if (File.Exists(catalog)) {
                    var cache = Json().DeserializeObject(File.ReadAllText(catalog)) as Dictionary<string, object>; object rawItems;
                    var items = cache != null && cache.TryGetValue("items", out rawItems) ? rawItems as Dictionary<string, object> : null;
                    if (items != null) foreach (var pair in items) {
                        var wrapper = pair.Value as Dictionary<string, object>; object rawItem;
                        var item = wrapper != null && wrapper.TryGetValue("item", out rawItem) ? rawItem as Dictionary<string, object> : null;
                        string title = Value(item, "title"); if (!String.IsNullOrWhiteSpace(title)) titles[pair.Key] = title;
                    }
                }
                var latest = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadLines(file)) {
                    if (String.IsNullOrWhiteSpace(line)) continue;
                    var item = Json().DeserializeObject(line) as Dictionary<string, object>;
                    string id = Value(item, "installationId"); if (!String.IsNullOrEmpty(id)) latest[id] = item;
                }
                foreach (var item in latest.Values) {
                    if (String.Equals(Value(item, "deleted"), "true", StringComparison.OrdinalIgnoreCase) || !String.Equals(Value(item, "complete"), "true", StringComparison.OrdinalIgnoreCase)) continue;
                    string location = Value(item, "dir"), name;
                    if (!Directory.Exists(location)) continue;
                    if (!titles.TryGetValue(Value(item, "itemId"), out name)) name = Path.GetFileName(location.TrimEnd('\\', '/'));
                    if (!String.IsNullOrWhiteSpace(name)) games.Add(new DetectedGame { Name = name, Platform = "Epic", Location = location, Executable = Value(item, "launchExecutable") });
                }
            } catch (Exception ex) { errors.Add("Epic launcher: " + ex.Message); }
        }

        static void ReadEpic(List<DetectedGame> games, List<string> errors)
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(folder)) return;
            try {
                foreach (string file in Directory.GetFiles(folder, "*.item")) {
                    try {
                        var manifest = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                        object name, path, type, executable;
                        if (manifest.TryGetValue("DisplayName", out name) && manifest.TryGetValue("InstallLocation", out path) &&
                            (!manifest.TryGetValue("AppCategories", out type) || Convert.ToString(type).IndexOf("DLC", StringComparison.OrdinalIgnoreCase) < 0) &&
                            Directory.Exists(Convert.ToString(path)))
                            games.Add(new DetectedGame { Name = Convert.ToString(name), Platform = "Epic", Location = Convert.ToString(path), Executable = manifest.TryGetValue("LaunchExecutable", out executable) ? Convert.ToString(executable) : null });
                    } catch (Exception ex) { errors.Add("Epic manifest " + Path.GetFileName(file) + ": " + ex.Message); }
                }
            } catch (Exception ex) { errors.Add("Epic: " + ex.Message); }
        }

        static void ReadGog(List<DetectedGame> games, List<string> errors, RegistryHive hive, RegistryView view)
        {
            try {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(@"SOFTWARE\GOG.com\Games")) {
                    if (key == null) return;
                    foreach (string id in key.GetSubKeyNames()) using (var item = key.OpenSubKey(id)) {
                        string name = Convert.ToString(item.GetValue("gameName")), path = Convert.ToString(item.GetValue("path"));
                        if (!String.IsNullOrWhiteSpace(name) && Directory.Exists(path)) games.Add(new DetectedGame { Name = name, Platform = "GOG", Location = path, SourceId = id });
                    }
                }
            } catch (Exception ex) { errors.Add("GOG: " + ex.Message); }
        }

        static void ReadBlizzard(List<DetectedGame> games, List<string> errors, RegistryHive hive, RegistryView view)
        {
            try {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
                    if (key == null) return;
                    foreach (string id in key.GetSubKeyNames()) using (var item = key.OpenSubKey(id)) {
                        string publisher = Convert.ToString(item.GetValue("Publisher"));
                        if (publisher.IndexOf("Blizzard", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string name = Convert.ToString(item.GetValue("DisplayName")), path = Convert.ToString(item.GetValue("InstallLocation"));
                        if (!String.IsNullOrWhiteSpace(name) && Directory.Exists(path) && name.IndexOf("Battle.net", StringComparison.OrdinalIgnoreCase) < 0)
                            games.Add(new DetectedGame { Name = name, Platform = "Blizzard", Location = path });
                    }
                }
            } catch (Exception ex) { errors.Add("Blizzard: " + ex.Message); }
        }
    }
}
