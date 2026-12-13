using System;
using System.Collections.Generic;
using System.IO;

namespace PhalkProfilesStandalone
{
    static class GameProcessMatcher
    {
        static bool Launcher(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path ?? "").ToLowerInvariant();
            return name.Contains("launcher") || name == "heroic" || name == "steam" || name == "galaxyclient" || name == "goggalaxy" || name == "battle.net";
        }
        static bool GameFolder(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return false;
            string full = Path.GetFullPath(path).TrimEnd('\\');
            if (full.Length <= 3) return false;
            string name = Path.GetFileName(full).ToLowerInvariant();
            if (name == "games" || name == "jogos" || name == "common" || name == "steam" || name == "heroic" || name == "program files" || name == "program files (x86)") return false;
            return true;
        }
        public static string FindRunning(IEnumerable<Game> games, string steam, IEnumerable<string> paths)
        {
            var list = new List<Game>(games);
            foreach (var game in list) if (game != null && game.Platform == null && steam != null && (game.Id == steam || "steamshortcut_" + game.Id == steam)) return game.Id;
            var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in list) if (game != null && !String.IsNullOrEmpty(game.Id) && IsRunning(game, null, paths)) matches.Add(game.Id);
            if (matches.Count != 1) return null;
            foreach (string id in matches) return id;
            return null;
        }
        public static bool IsRunning(Game game, string steam, IEnumerable<string> paths)
        {
            if (game == null) return false;
            if (game.Platform == null && steam != null && (game.Id == steam || "steamshortcut_" + game.Id == steam)) return true;
            try {
                bool sharedLauncher = !String.IsNullOrWhiteSpace(game.Executable) && Launcher(game.Executable);
                string exe = !sharedLauncher && !String.IsNullOrWhiteSpace(game.Executable) && Path.IsPathRooted(game.Executable) ? Path.GetFullPath(game.Executable) : null;
                string root = !sharedLauncher && game.Platform != "Manual" && GameFolder(game.Location) ? Path.GetFullPath(game.Location).TrimEnd('\\') + "\\" : null;
                foreach (string path in paths) {
                    if (exe != null && String.Equals(exe, path, StringComparison.OrdinalIgnoreCase)) return true;
                    if (root == null || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (!Launcher(path) && name.IndexOf("unins", StringComparison.OrdinalIgnoreCase) < 0 && name.IndexOf("crash", StringComparison.OrdinalIgnoreCase) < 0 && name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) < 0) return true;
                }
            } catch (ArgumentException) { } catch (NotSupportedException) { } catch (PathTooLongException) { }
            return false;
        }
    }
}
