using System;
using System.IO;
using System.Collections.Generic;
using PhalkProfilesStandalone;

namespace PhalkProfilesStandalone { sealed class Game { public string Id, Name, Location, Executable, Platform; } }
static class LocalAchievementDiscoverySmoke {
    static void Check(bool value,string message) { if (!value) throw new Exception(message); }
    static void Main() {
        string root=Path.Combine(Path.GetTempPath(),"phalk-discovery-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        string oldPublic=Environment.GetEnvironmentVariable("PUBLIC");
        try {
            Environment.SetEnvironmentVariable("PUBLIC",root);
            string gameDir=Path.Combine(root,"ExampleGame"), settings=Path.Combine(gameDir,"steam_settings"); Directory.CreateDirectory(settings);
            File.WriteAllText(Path.Combine(settings,"steam_appid.txt"),"2499860");
            File.WriteAllText(Path.Combine(settings,"achievements.json"),"[{\"name\":\"ACH_1\",\"displayName\":\"First\"}]");
            string rune=Path.Combine(root,"Documents","Steam","RUNE","2499860"); Directory.CreateDirectory(rune);
            File.WriteAllText(Path.Combine(rune,"achievements.ini"),"[ACH_1]\nAchieved=0\nUnlockTime=0\n");
            var game=new Game { Id="shortcut-1",Name="Example",Location=gameDir,Platform="Manual" };
            var result=LocalAchievementDiscovery.Find(new[] {game},new LocalAchievementConfig());
            Check(result.Automatic.Count==1 && result.Ambiguous.Count==0 && result.Automatic[0].Config.AppId=="2499860", "obvious RUNE game not identified automatically");
            var stale = new LocalAchievementConfig(); stale.Games["old-shortcut"]=result.Automatic[0].Config;
            var rediscovered=LocalAchievementDiscovery.Find(new[] {game},stale);
            Check(rediscovered.Automatic.Count==1 && rediscovered.Ambiguous.Count==0,"stale shortcut blocked rediscovery");
            var stored=new LocalAchievementConfig(); stored.Games[game.Id]=new LocalAchievementGame { AppId="111", StateFile="manual" };
            result=LocalAchievementDiscovery.Find(new[] {game},stored); Check(result.Automatic.Count==0 && result.Ambiguous.Count==0,"manual configuration overwritten");
            var cleared=new LocalAchievementConfig(); cleared.Games[game.Id]=new LocalAchievementGame { AppId="", StateFile="", DefinitionsFile="", Name=game.Name };
            result=LocalAchievementDiscovery.Find(new[] {game},cleared); Check(result.Automatic.Count==1 && result.Automatic[0].Config.AppId=="2499860","empty configuration blocked automatic rediscovery");
            var partial=new LocalAchievementConfig(); partial.Games[game.Id]=new LocalAchievementGame { AppId="2499860" };
            result=LocalAchievementDiscovery.Find(new[] {game},partial); Check(result.Automatic.Count==0,"partial manual configuration was overwritten");
            string newGameDir=Path.Combine(root,"NewGame"), newSettings=Path.Combine(newGameDir,"steam_settings"); Directory.CreateDirectory(newSettings);
            File.WriteAllText(Path.Combine(newSettings,"steam_appid.txt"),"123987"); File.WriteAllText(Path.Combine(newSettings,"achievements.json"),"[{\"name\":\"ACH_A\",\"displayName\":\"First unlock\"}]");
            var fresh=new Game { Id="fresh", Name="Fresh", Location=newGameDir, Platform="Manual" };
            var freshResult=LocalAchievementDiscovery.Find(new[] {fresh},new LocalAchievementConfig());
            Check(freshResult.Automatic.Count==1 && String.IsNullOrEmpty(freshResult.Automatic[0].Config.StateFile),"new game not monitored before first progress file");
            var watchConfig=new LocalAchievementConfig(); watchConfig.Games[fresh.Id]=freshResult.Automatic[0].Config;
            var monitor=new LocalAchievementMonitor(); Check(monitor.Poll(watchConfig,new Dictionary<string,string>()).Count==0,"fresh baseline notified");
            string freshRune=Path.Combine(root,"Documents","Steam","RUNE","123987"); Directory.CreateDirectory(freshRune); File.WriteAllText(Path.Combine(freshRune,"achievements.ini"),"[ACH_A]\nAchieved=1\nUnlockTime=1\n");
            Check(monitor.Poll(watchConfig,new Dictionary<string,string>()).Count==1,"first achievement in new progress file was missed");
            string freshCodex=Path.Combine(root,"Documents","Steam","CODEX","123987"); Directory.CreateDirectory(freshCodex); File.WriteAllText(Path.Combine(freshCodex,"achievements.ini"),"[ACH_A]\nAchieved=1\nUnlockTime=1\n");
            Check(LocalAchievements.ReadObservation(watchConfig.Games[fresh.Id]).Count==0,"ambiguous automatic sources were merged without confirmation");
            var review=LocalAchievementDiscovery.Find(new[] {fresh},watchConfig); Check(review.Automatic.Count==0 && review.Ambiguous.Count==2,"newly ambiguous automatic game was not offered for review");
            string bin=Path.Combine(gameDir,"Binaries","Win64"); Directory.CreateDirectory(bin);
            var nested=new Game { Id="nested",Name="Nested",Location=bin,Platform="Manual" };
            var nestedResult=LocalAchievementDiscovery.Find(new[] {nested},new LocalAchievementConfig()); Check(nestedResult.Automatic.Count==1 && nestedResult.Automatic[0].Config.AppId=="2499860","game root was not discovered above binary folder");
            string localGame=Path.Combine(root,"DirectGame"); Directory.CreateDirectory(Path.Combine(localGame,"SteamData")); Directory.CreateDirectory(Path.Combine(localGame,"steam_settings"));
            File.WriteAllText(Path.Combine(localGame,"steam_settings","achievements.json"),"[{\"name\":\"ACH_DIRECT\",\"displayName\":\"Local win\"}]");
            File.WriteAllText(Path.Combine(localGame,"SteamData","user_stats.ini"),"[Achievements]\nACH_DIRECT={ unlocked=true, time=1 }\n");
            var direct=new Game { Id="direct", Name="Direct", Location=localGame, Platform="Manual" };
            var directResult=LocalAchievementDiscovery.Find(new[] {direct},new LocalAchievementConfig()); Check(directResult.Automatic.Count==1 && directResult.Automatic[0].Config.StateFile.EndsWith("user_stats.ini"),"local SteamData file was not discovered without an app id");
            string tenokeDir=Path.Combine(root,"TenokeGame"), tenokeSettings=Path.Combine(tenokeDir,"steam_settings"), tenokeStats=Path.Combine(tenokeDir,"SteamData","user_stats.ini");
            Directory.CreateDirectory(tenokeSettings); File.WriteAllText(Path.Combine(tenokeDir,"tenoke.ini"),"[Other]\nid=999\n[TENOKE]\nid = 876543 # game\n[ACHIEVEMENTS.q_Boss]\nhidden=0\n[ACHIEVEMENTS.q_Boss.name]\nenglish = \"Boss defeated\"\nbrazilian = \"Chefe vencido\"\n[ACHIEVEMENTS.q_Boss.desc]\nenglish = \"Victory\"\nbrazilian = \"Vitoria\"\n");
            var tenoke=new Game { Id="tenoke",Name="Tenoke",Location=tenokeDir,Platform="Manual" };
            var tenokeFound=LocalAchievementDiscovery.Find(new[] {tenoke},new LocalAchievementConfig());
            Check(tenokeFound.Automatic.Count==1 && tenokeFound.Automatic[0].Config.AppId=="876543" && tenokeFound.Automatic[0].Config.StateFile==tenokeStats,"TENOKE missing-file discovery failed");
            var tenokeConfig=new LocalAchievementConfig(); tenokeConfig.Games[tenoke.Id]=tenokeFound.Automatic[0].Config; var tenokeMonitor=new LocalAchievementMonitor();
            Check(tenokeMonitor.Poll(tenokeConfig,new Dictionary<string,string>()).Count==0,"TENOKE initial baseline notified");
            Directory.CreateDirectory(Path.GetDirectoryName(tenokeStats)); File.WriteAllText(tenokeStats,"[ACHIEVEMENTS]\n\"q_Boss\" = {unlocked = true, time = 1762620000}\n[STATS]\n\"kills\" = 12\n");
            var tenokeNotice=tenokeMonitor.Poll(tenokeConfig,new Dictionary<string,string>()); Check(tenokeNotice.Count==1 && tenokeNotice[0].Name=="Chefe vencido","TENOKE unlock was not notified");
            var tenokeView=LocalAchievements.ReadView(tenokeConfig.Games[tenoke.Id]); Check(tenokeView.Items.Count==1 && tenokeView.Items[0].Description=="Vitoria", "TENOKE localized description missing");
            var tenokeEntries=LocalAchievements.ReadUnlocked(tenokeConfig.Games[tenoke.Id]); Check(tenokeEntries.Count==1 && ((Dictionary<string,object>)tenokeEntries[0]).ContainsKey("unlockTimeUtc"),"TENOKE unlock time missing");
            tenokeFound=LocalAchievementDiscovery.Find(new[] {tenoke},new LocalAchievementConfig()); Check(tenokeFound.Automatic.Count==1 && tenokeFound.Automatic[0].Config.StateFile==tenokeStats,"TENOKE existing progress not discovered");
            var second=new Game { Id="shortcut-2",Name="Other shortcut",Location=gameDir,Platform="Manual" };
            result=LocalAchievementDiscovery.Find(new[] {game,second},new LocalAchievementConfig()); Check(result.Automatic.Count==0 && result.Ambiguous.Count==2,"shared file not marked ambiguous");
            string codex=Path.Combine(root,"Documents","Steam","CODEX","2499860"); Directory.CreateDirectory(codex); File.WriteAllText(Path.Combine(codex,"achievements.ini"),"[ACH_1]\nAchieved=0\n");
            result=LocalAchievementDiscovery.Find(new[] {game},new LocalAchievementConfig()); Check(result.Automatic.Count==0 && result.Ambiguous.Count==2,"multiple progress files not marked ambiguous");
            File.WriteAllText(Path.Combine(settings,"achievements.json"),"[{\"name\":\"DIFFERENT\",\"displayName\":\"Not this game\"}]");
            result=LocalAchievementDiscovery.Find(new[] {game},new LocalAchievementConfig()); Check(result.Automatic.Count==0 && result.Ambiguous.Count==0,"incompatible achievement IDs accepted");
            Console.WriteLine("Automatic discovery, manual settings, ambiguity and ID validation passed.");
        } finally { Environment.SetEnvironmentVariable("PUBLIC",oldPublic); Directory.Delete(root,true); }
    }
}
