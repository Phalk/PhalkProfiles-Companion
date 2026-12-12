using System;
using System.IO;
using System.Collections.Generic;
using PhalkProfilesStandalone;

static class LocalAchievementMonitorSmoke
{
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "phalk-notice-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try {
            Check(Newtonsoft.Json.JsonConvert.DeserializeObject<LocalAchievementConfig>("{\"Enabled\":false}").NotificationsEnabled, "existing settings did not default notifications on");
            string definitions = Path.Combine(root, "definitions.json"), state = Path.Combine(root, "achievements.json");
            File.WriteAllText(definitions, "[{\"name\":\"a\",\"displayName\":\"First\"},{\"name\":\"b\",\"displayName\":\"Second\"},{\"name\":\"c\",\"displayName\":\"Third\"},{\"name\":\"d\",\"displayName\":\"Fourth\"}]");
            Action<string> update = text => { File.WriteAllText(state, text); File.SetLastWriteTimeUtc(state, DateTime.UtcNow.AddSeconds(++serial)); };
            var config = new LocalAchievementConfig(); config.Games["game"] = new LocalAchievementGame { StateFile = state, DefinitionsFile = definitions, Name = "Example" };
            var names = new Dictionary<string,string> { { "game", "Example game" } }; var monitor = new LocalAchievementMonitor();
            update("{\"a\":{\"earned\":true}}"); Check(monitor.Poll(config,names).Count == 0, "existing unlock notified at startup");
            update("{\"a\":{\"earned\":true},\"b\":{\"earned\":true}}"); var notice = monitor.Poll(config,names);
            Check(notice.Count == 1 && notice[0].Name == "Second" && notice[0].Game == "Example game", "new unlock missing");
            Check(monitor.Poll(config,names).Count == 0, "unchanged file notified twice");
            update("{}"); Check(monitor.Poll(config,names).Count == 0, "empty state notified");
            update("{\"a\":{\"earned\":true},\"b\":{\"earned\":true}}"); Check(monitor.Poll(config,names).Count == 0, "existing unlock notified after rewrite");
            update("{"); Check(monitor.Poll(config,names).Count == 0, "partial write notified");
            update("{\"a\":{\"earned\":true},\"b\":{\"earned\":true},\"c\":{\"earned\":true}}");
            config.NotificationsEnabled = false; Check(monitor.Poll(config,names).Count == 0, "disabled notification emitted");
            config.NotificationsEnabled = true; Check(monitor.Poll(config,names).Count == 0, "disabled unlock replayed");
            update("{\"a\":{\"earned\":true},\"b\":{\"earned\":true},\"c\":{\"earned\":true},\"d\":{\"earned\":true}}");
            notice = monitor.Poll(config,names); Check(notice.Count == 1 && notice[0].Name == "Fourth", "re-enabled notification missing");
            update("{\"a\":{\"earned\":true},\"b\":{\"earned\":true},\"c\":{\"earned\":true},\"d\":{\"earned\":true},\"e\":{\"earned\":true}}");
            Check(monitor.Poll(config,names).Count == 0, "unknown achievement should not show an unhelpful notification");
            File.WriteAllText(definitions, "[{\"name\":\"e\",\"displayName\":\"Fifth\"}]"); File.SetLastWriteTimeUtc(definitions, DateTime.UtcNow.AddSeconds(++serial));
            Check(monitor.Poll(config,names).Count == 0, "new metadata replayed an existing unlock");
            File.WriteAllText(definitions, "[{\"name\":\"a\",\"displayName\":\"First\"}]"); File.SetLastWriteTimeUtc(definitions, DateTime.UtcNow.AddSeconds(++serial));
            string initiallyMissing = Path.Combine(root,"new.json"); config.Games["new"] = new LocalAchievementGame { StateFile=initiallyMissing, DefinitionsFile=definitions, Name="Other game" };
            Check(monitor.Poll(config,names).Count == 0, "new game's baseline notified"); File.WriteAllText(initiallyMissing,"{\"a\":{\"earned\":true}}");
            notice=monitor.Poll(config,names); Check(notice.Count==1 && notice[0].Name=="First" && notice[0].Game=="Other game", "newly created state not notified");
            string rune=Path.Combine(root,"rune.ini"); File.WriteAllText(rune,"[a]\nAchieved=1\nUnlockTime=10\n");
            config.Games["rune"] = new LocalAchievementGame { StateFile=rune, DefinitionsFile=definitions, Name="RUNE game" };
            Check(monitor.Poll(config,names).Count==0,"existing RUNE achievement notified");
            File.WriteAllText(rune,"[a]\nAchieved=0\nUnlockTime=0\n"); File.SetLastWriteTimeUtc(rune,DateTime.UtcNow.AddSeconds(++serial));
            Check(monitor.Poll(config,names).Count==0,"reset produced a notification");
            File.WriteAllText(rune,"[a]\nAchieved=1\nUnlockTime=20\n"); File.SetLastWriteTimeUtc(rune,DateTime.UtcNow.AddSeconds(++serial));
            notice=monitor.Poll(config,names); Check(notice.Count==1 && notice[0].Name=="First" && notice[0].Game=="RUNE game","RUNE 0-to-1 transition did not notify");
            string previousPublic = Environment.GetEnvironmentVariable("PUBLIC");
            try {
                Environment.SetEnvironmentVariable("PUBLIC",root);
                string autoDir=Path.Combine(root,"Documents","Steam","RUNE","2499860"); Directory.CreateDirectory(autoDir);
                string autoFile=Path.Combine(autoDir,"achievements.ini"); File.WriteAllText(autoFile,"[a]\nAchieved=0\nUnlockTime=0\n");
                config.Games["auto"] = new LocalAchievementGame { AppId="2499860", DefinitionsFile=definitions, Name="Auto RUNE" };
                Check(monitor.Poll(config,names).Count==0,"automatic RUNE baseline notified");
                File.WriteAllText(autoFile,"[a]\nAchieved=1\nUnlockTime=30\n"); File.SetLastWriteTimeUtc(autoFile,DateTime.UtcNow.AddSeconds(++serial));
                notice=monitor.Poll(config,names); Check(notice.Count==1 && notice[0].Game=="Auto RUNE", "automatic RUNE path did not notify");
            } finally { Environment.SetEnvironmentVariable("PUBLIC",previousPublic); }
            Console.WriteLine("Local unlock baseline, change detection, retry, disabled notifications and new files passed.");
        } finally { Directory.Delete(root,true); }
    }
    static int serial;
}
