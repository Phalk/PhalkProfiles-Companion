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
            string account = Path.Combine(steam,"userdata","54808062"), config=Path.Combine(account,"config"); Directory.CreateDirectory(config); File.WriteAllText(Path.Combine(config,"localconfig.vdf"),"");
            if (SteamLocal.SelectAccounts(new[] { account },4660).Single()!=account) throw new Exception("Stale active Steam account hid the only local account");
            string second=Path.Combine(steam,"userdata","987654"); Directory.CreateDirectory(Path.Combine(second,"config")); File.WriteAllText(Path.Combine(second,"config","shortcuts.vdf"),"");
            if (SteamLocal.SelectAccounts(new[] { account,second },4660).Length!=0 || SteamLocal.SelectAccounts(new[] { account,second },987654).Single()!=second) throw new Exception("Account selection is ambiguous or ignored active account");
            var disk=new System.Collections.Generic.List<System.Collections.Generic.Dictionary<string,string>> { new System.Collections.Generic.Dictionary<string,string> { {"appid","4294967295"}, {"AppName","Shortcut"} } };
            if (SteamLocal.SelectShortcuts(new System.Collections.Generic.List<System.Collections.Generic.Dictionary<string,string>>(),disk)!=disk) throw new Exception("Empty Steam live response hid disk shortcuts");
            uint id; if (!SteamLocal.ShortcutId("-1",out id) || id!=4294967295U) throw new Exception("Signed shortcut ID rejected");
            Console.WriteLine("Steam library, account selection, disk fallback and shortcut IDs passed.");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
