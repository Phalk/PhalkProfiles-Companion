using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PhalkProfilesStandalone
{
    static class SteamLocal
    {
        public static string[] SelectAccounts(IEnumerable<string> accounts, uint activeUser)
        {
            var available = accounts.Where(path => File.Exists(Path.Combine(path, "config", "localconfig.vdf")) || File.Exists(Path.Combine(path, "config", "shortcuts.vdf"))).ToArray();
            if (activeUser != 0) {
                var active = available.Where(path => String.Equals(Path.GetFileName(path), activeUser.ToString(), StringComparison.OrdinalIgnoreCase)).ToArray();
                if (active.Length == 1) return active;
            }
            // A stale Steam registry value must not hide the only locally available account.
            return available.Length == 1 ? available : new string[0];
        }
        public static List<Dictionary<string,string>> SelectShortcuts(List<Dictionary<string,string>> live, List<Dictionary<string,string>> disk)
        {
            // An empty or incomplete live response is common while Steam is loading.
            return live != null && live.Any(item => item.ContainsKey("appid") && item.ContainsKey("AppName") && !String.IsNullOrWhiteSpace(item["AppName"])) ? live : disk;
        }
        public static bool ShortcutId(string value, out uint id)
        {
            if (UInt32.TryParse(value, out id)) return true;
            int signed; if (Int32.TryParse(value, out signed)) { id=unchecked((uint)signed); return true; }
            return false;
        }
        public static List<Game> ReadInstalledGames(string steamRoot, string localConfig)
        {
            var games = new List<Game>(); var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase); libraries.Add(steamRoot);
            string librariesFile = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (File.Exists(librariesFile)) {
                string folders = File.ReadAllText(librariesFile);
                foreach (Match path in Regex.Matches(folders, "\\\"path\\\"\\s*\\\"((?:\\\\.|[^\\\"])*)\\\"", RegexOptions.IgnoreCase)) libraries.Add(path.Groups[1].Value.Replace("\\\\", "\\"));
            }
            var seen = new HashSet<string>();
            foreach (string library in libraries) {
                string dir = Path.Combine(library, "steamapps"); if (!Directory.Exists(dir)) continue;
                foreach (string file in Directory.GetFiles(dir, "appmanifest_*.acf")) {
                    string content = File.ReadAllText(file);
                    Match id = Regex.Match(content, "\\\"appid\\\"\\s*\\\"(\\d+)\\\"", RegexOptions.IgnoreCase);
                    Match name = Regex.Match(content, "\\\"name\\\"\\s*\\\"((?:\\\\.|[^\\\"])*)\\\"", RegexOptions.IgnoreCase);
                    Match install = Regex.Match(content, "\\\"installdir\\\"\\s*\\\"((?:\\\\.|[^\\\"])*)\\\"", RegexOptions.IgnoreCase);
                    if (!id.Success || !name.Success || !seen.Add(id.Groups[1].Value)) continue;
                    string block = TextVdf.AppBlock(localConfig, id.Groups[1].Value) ?? "";
                    Match play = Regex.Match(block, "\\\"Playtime\\\"\\s*\\\"(\\d+)\\\"", RegexOptions.IgnoreCase);
                    Match last = Regex.Match(block, "\\\"LastPlayed\\\"\\s*\\\"(\\d+)\\\"", RegexOptions.IgnoreCase);
                    long minutes, unix; Int64.TryParse(play.Groups[1].Value, out minutes); Int64.TryParse(last.Groups[1].Value, out unix);
                    string folder = install.Success ? install.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : "";
                    string location = !String.IsNullOrWhiteSpace(folder) && folder == Path.GetFileName(folder) ? Path.Combine(dir, "common", folder) : null;
                    games.Add(new Game { Id = id.Groups[1].Value, Name = name.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\"), Location = location, Seconds = minutes * 60, LastPlayed = unix });
                }
            }
            return games;
        }
    }
}
