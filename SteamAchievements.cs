using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace PhalkProfilesStandalone
{
    static class SteamAchievements
    {
        public static string ActiveAccount(string root)
        {
            if (String.IsNullOrEmpty(root)) return null;
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess")) {
                object value = key == null ? null : key.GetValue("ActiveUser");
                uint id;
                return value != null && UInt32.TryParse(Convert.ToString(value), out id) && id != 0 ? id.ToString() : null;
            }
        }
        static string CachePath(string root, string account, string id)
        {
            uint appid;
            if (String.IsNullOrEmpty(root) || String.IsNullOrEmpty(account) || !UInt32.TryParse(id, out appid) || appid == 0) return null;
            return Path.Combine(root, "userdata", account, "config", "librarycache", id + ".json");
        }
        public static string CacheVersion(string root, string account, string id)
        {
            string path = CachePath(root, account, id);
            if (path == null || !File.Exists(path)) return ":ach:none:" + account;
            var file = new FileInfo(path);
            return ":ach:" + account + ":" + file.LastWriteTimeUtc.Ticks + ":" + file.Length;
        }
        public static void AddToPayload(string root, string account, string id, Dictionary<string, object> payload)
        {
            string path = CachePath(root, account, id);
            if (path == null || !File.Exists(path)) return;
            try {
                string json;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8)) json = reader.ReadToEnd();
                var rootArray = JArray.Parse(json);
                JObject data = null;
                foreach (var row in rootArray) {
                    var pair = row as JArray;
                    if (pair != null && pair.Count > 1 && (string)pair[0] == "achievements") { data = pair[1]["data"] as JObject; break; }
                }
                if (data == null) return;
                int total, unlocked;
                if (!Int32.TryParse((string)data["nTotal"], out total) || !Int32.TryParse((string)data["nAchieved"], out unlocked) || total < 0 || unlocked < 0 || unlocked > total) return;
                var entries = new List<object>(); var seen = new HashSet<string>(StringComparer.Ordinal); int foundUnlocked = 0;
                foreach (string group in new[] { "vecHighlight", "vecUnachieved", "vecAchievedHidden" }) {
                    var list = data[group] as JArray; if (list == null) continue;
                    foreach (var entry in list) {
                        string key = (string)entry["strID"], name = (string)entry["strName"];
                        bool achieved;
                        if (String.IsNullOrWhiteSpace(key) || String.IsNullOrWhiteSpace(name) || !Boolean.TryParse((string)entry["bAchieved"], out achieved) || !seen.Add(key)) continue;
                        var item = new Dictionary<string, object> { { "id", key }, { "name", name }, { "description", (string)entry["strDescription"] ?? "" }, { "unlocked", achieved } };
                        long unix;
                        if (achieved) {
                            foundUnlocked++;
                            if (Int64.TryParse((string)entry["rtUnlocked"], out unix) && unix > 0 && unix < 253402300800L) item["unlockTimeUtc"] = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToString("o");
                        }
                        double percentage;
                        if (Double.TryParse((string)entry["flAchieved"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out percentage) && percentage >= 0 && percentage <= 100) item["globalPercentUnlocked"] = percentage;
                        entries.Add(item);
                    }
                }
                if (entries.Count == 0 && total != 0) return;
                payload["achievements"] = entries;
                if (foundUnlocked == unlocked) payload["achievementsTotal"] = total;
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException || ex is InvalidOperationException) {
                // The Steam cache can be absent, incomplete, or being rewritten; playtime still syncs.
            }
        }
    }
}
