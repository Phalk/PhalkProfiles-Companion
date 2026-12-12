using System;
using System.IO;
using System.Linq;
using PhalkProfilesStandalone;
static class SteamDetectionSmoke
{
    static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "phalk-steam-test-" + Guid.NewGuid().ToString("N"));
        try {
            string steam = Path.Combine(root, "steam"); string other = Path.Combine(root, "other-drive");
            Directory.CreateDirectory(Path.Combine(steam, "steamapps")); Directory.CreateDirectory(Path.Combine(other, "steamapps", "common", "Test Game"));
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), "\"path\" \"" + other.Replace("\\", "\\\\") + "\"");
            File.WriteAllText(Path.Combine(other, "steamapps", "appmanifest_123.acf"), "\"appid\" \"123\"\n\"name\" \"Test Game\"\n\"installdir\" \"Test Game\"");
            var game = SteamLocal.ReadInstalledGames(steam, "").Single();
            if (game.Location != Path.Combine(other, "steamapps", "common", "Test Game")) throw new Exception("Wrong Steam install path");
            Console.WriteLine("Steam library on another drive and installation directory passed.");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
