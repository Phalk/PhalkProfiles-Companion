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
            string aliasState = Path.Combine(root,"alias.json"), aliasDefs = Path.Combine(root,"alias-defs.json");
            File.WriteAllText(aliasDefs, "[{\"name\":\"one\",\"displayName\":\"Rare win\",\"unlock_percentage\":7.5}]");
            File.WriteAllText(aliasState, "{}");
            var aliases = new LocalAchievementConfig();
            aliases.Games["old"] = new LocalAchievementGame { StateFile=aliasState, DefinitionsFile=aliasDefs, Name="Old shortcut" };
            aliases.Games["current"] = new LocalAchievementGame { StateFile=Path.Combine(root,".", "alias.json"), DefinitionsFile=aliasDefs, Name="Current shortcut", AutoDiscovered=true };
            var active = new Dictionary<string,string> { {"current","Current shortcut"} };
            var unique = LocalAchievements.UniqueSources(aliases,active.Keys);
            Check(unique.Games.Count==1 && unique.Games.ContainsKey("current"),"old shortcut won over currently detected shortcut");
            var aliasMonitor = new LocalAchievementMonitor();
            Check(aliasMonitor.Poll(aliases,active).Count==0,"alias baseline notified");
            File.WriteAllText(aliasState,"{\"one\":{\"earned\":true}}");
            File.SetLastWriteTimeUtc(aliasState,DateTime.UtcNow.AddSeconds(++serial));
            var aliasNotice = aliasMonitor.Poll(aliases,active);
            Check(aliasNotice.Count==1 && aliasNotice[0].GameId=="current" && aliasNotice[0].Percentage==7.5,"duplicate alias notice or rarity lost");
            Check(LocalAchievements.ReadView(unique.Games["current"]).Items[0].Percentage==7.5,"rarity missing from list");
            File.WriteAllText(aliasDefs,"[{\"name\":\"one\",\"displayName\":\"Rare win\"},{\"name\":\"two\",\"displayName\":\"Next win\"},{\"name\":\"three\",\"displayName\":\"Third win\"}]");
            File.SetLastWriteTimeUtc(aliasDefs,DateTime.UtcNow.AddSeconds(++serial));
            active.Clear(); active["old"]="Old shortcut";
            File.WriteAllText(aliasState,"{\"one\":{\"earned\":true},\"two\":{\"earned\":true}}");
            File.SetLastWriteTimeUtc(aliasState,DateTime.UtcNow.AddSeconds(++serial));
            aliasNotice=aliasMonitor.Poll(aliases,active);
            Check(aliasNotice.Count==1 && aliasNotice[0].GameId=="old" && aliasNotice[0].Name=="Next win","shortcut selection change swallowed an unlock");
            aliases.Games.Remove("old"); active.Clear(); active["current"]="Current shortcut";
            File.WriteAllText(aliasState,"{\"one\":{\"earned\":true},\"two\":{\"earned\":true},\"three\":{\"earned\":true}}");
            File.SetLastWriteTimeUtc(aliasState,DateTime.UtcNow.AddSeconds(++serial));
            aliasNotice=aliasMonitor.Poll(aliases,active);
            Check(aliasNotice.Count==1 && aliasNotice[0].GameId=="current" && aliasNotice[0].Name=="Third win","shortcut replacement swallowed an unlock");
            Check(aliasMonitor.Poll(aliases,active).Count==0,"shortcut replacement replayed unlocks");
            string otherState = Path.Combine(root,"other-alias.json");
            aliases.Games["other"] = new LocalAchievementGame { StateFile=otherState, DefinitionsFile=aliasDefs, Name="Separate progress" };
            Check(LocalAchievements.UniqueSources(aliases,active.Keys).Games.Count==2,"different progress files were merged");
            File.WriteAllText(otherState,"{\"one\":{\"earned\":true}}");
            Check(aliasMonitor.Poll(aliases,active).Count==0,"separate progress did not establish its own baseline");
            File.WriteAllText(otherState,"{\"one\":{\"earned\":true},\"two\":{\"earned\":true}}");
            File.SetLastWriteTimeUtc(otherState,DateTime.UtcNow.AddSeconds(++serial));
            aliasNotice=aliasMonitor.Poll(aliases,active);
            Check(aliasNotice.Count==1 && aliasNotice[0].GameId=="other" && aliasNotice[0].Name=="Next win","separate progress inherited another game's baseline");
            try {
                Environment.SetEnvironmentVariable("PUBLIC",root);
                string pendingDir=Path.Combine(root,"Documents","Steam","RUNE","4294967294"); Directory.CreateDirectory(pendingDir);
                string pendingFile=Path.Combine(pendingDir,"achievements.ini");
                var pending=new LocalAchievementConfig();
                pending.Games["pending"]=new LocalAchievementGame { AppId="4294967294", DefinitionsFile=definitions, AutoDiscovered=true };
                var pendingMonitor=new LocalAchievementMonitor();
                Check(pendingMonitor.Poll(pending,null).Count==0,"pending source notified before creation");
                File.WriteAllText(pendingFile,"[a]\nAchieved=1\nUnlockTime=30\n");
                pending.Games["resolved"]=new LocalAchievementGame { AppId="4294967294", StateFile=pendingFile, DefinitionsFile=definitions };
                var pendingNames=new Dictionary<string,string>{{"resolved","Resolved game"}};
                var pendingNotice=pendingMonitor.Poll(pending,pendingNames);
                Check(pendingNotice.Count==1 && pendingNotice[0].GameId=="resolved" && pendingNotice[0].Name=="First","first automatic unlock swallowed when source resolved");
                Check(pendingMonitor.Poll(pending,pendingNames).Count==0,"resolved source replayed first unlock");
            } finally { Environment.SetEnvironmentVariable("PUBLIC",previousPublic); }
            Console.WriteLine("Local unlock baseline, change detection, retry, disabled notifications and new files passed.");
        } finally { Directory.Delete(root,true); }
    }
    static int serial;
}
