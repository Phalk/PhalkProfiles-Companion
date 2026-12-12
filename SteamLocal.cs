using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace PhalkProfilesStandalone
{
    static class SteamLocal
    {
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
