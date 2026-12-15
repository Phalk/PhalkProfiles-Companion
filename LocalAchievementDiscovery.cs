using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PhalkProfilesStandalone
{
    sealed class LocalDiscoveryOption { public Game Game; public LocalAchievementGame Config; public bool NeedsReview; }
    sealed class LocalDiscoveryResult { public readonly List<LocalDiscoveryOption> Automatic = new List<LocalDiscoveryOption>(); public readonly List<LocalDiscoveryOption> Ambiguous = new List<LocalDiscoveryOption>(); public int Applied; }
    static class LocalAchievementDiscovery
    {
        static readonly HashSet<string> IdFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steam_appid.txt", "steam_emu.ini", "steam_api.ini", "ColdClientLoader.ini", "SmartSteamEmu.ini", "ALI213.ini", "valve.ini", "SteamConfig.ini", "hlm.ini", "ds.ini", "CPY.ini", "ColdAPI.ini", "configs.app.ini", "tenoke.ini" };
        static readonly Regex AppId = new Regex(@"(?im)^\s*(?:steam_?app_?id|app_?id)\s*=\s*[""']?(\d+)\b", RegexOptions.Compiled);
        static bool Broad(string path) {
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return true;
            string full = Path.GetFullPath(path).TrimEnd('\\'); string root = Path.GetPathRoot(full).TrimEnd('\\');
            if (full.Equals(root,StringComparison.OrdinalIgnoreCase)) return true;
            string name = Path.GetFileName(full);
            return new[] { "Games", "Jogos", "Program Files", "Program Files (x86)", "common", "Desktop", "Downloads", "Users", "Steam" }.Contains(name, StringComparer.OrdinalIgnoreCase) || full.Equals(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
        }
        static string GameRoot(Game game) {
            string root = game.Location;
            if (String.IsNullOrWhiteSpace(root) || !Directory.Exists(root) || Broad(root)) {
                if (String.IsNullOrWhiteSpace(game.Executable) || !Path.IsPathRooted(game.Executable)) return null;
                root = Path.GetDirectoryName(game.Executable);
            }
            if (!Directory.Exists(root) || Broad(root)) return null;
            root = Path.GetFullPath(root);
            var common = new[] { "bin", "bin32", "bin64", "binaries", "win32", "win64", "x64", "x86", "game" };
            for (int i = 0; i < 3; i++) {
                string parent = Path.GetDirectoryName(root); if (String.IsNullOrEmpty(parent) || Broad(parent)) break;
                if (!common.Contains(Path.GetFileName(root), StringComparer.OrdinalIgnoreCase) && !Directory.Exists(Path.Combine(parent, "steam_settings"))) break;
                root = parent;
            }
            return root;
        }
        static bool Skip(string dir) {
            string name = Path.GetFileName(dir);
            return name.StartsWith(".",StringComparison.Ordinal) || name.IndexOf("backup",StringComparison.OrdinalIgnoreCase)>=0 || new[] { "cache", "logs", "crashreports", "shadercache", "node_modules", "redist", "_commonredist" }.Contains(name,StringComparer.OrdinalIgnoreCase);
        }
        static void Scan(Game game, List<LocalDiscoveryOption> options) {
            string root = GameRoot(game); if (root == null) return;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var definitions = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var localProgress = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var tenokeProgress = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            uint id; if (game.Platform == null && !game.Id.StartsWith("steamshortcut_") && UInt32.TryParse(game.Id,out id) && id != 0) ids.Add(id.ToString());
            var dirs = new Stack<Tuple<string,int>>(); dirs.Push(Tuple.Create(root,0)); int budget=1800; var deadline=DateTime.UtcNow.AddSeconds(2); bool incomplete=false;
            while (dirs.Count>0 && budget-- > 0 && DateTime.UtcNow < deadline) {
                var item=dirs.Pop();
                try {
                    if ((File.GetAttributes(item.Item1)&FileAttributes.ReparsePoint)!=0) continue;
                    foreach (var file in Directory.EnumerateFiles(item.Item1)) {
                        if (--budget <= 0 || DateTime.UtcNow >= deadline) { incomplete=true; break; }
                        string name=Path.GetFileName(file);
                        if (name.Equals("achievements.json",StringComparison.OrdinalIgnoreCase) && Path.GetFileName(item.Item1).Equals("steam_settings",StringComparison.OrdinalIgnoreCase)) definitions.Add(file);
                        string parent=Path.GetFileName(item.Item1), full=item.Item1.Replace('/','\\');
                        if (name.Equals("user_stats.ini",StringComparison.OrdinalIgnoreCase) && parent.Equals("SteamData",StringComparison.OrdinalIgnoreCase)) localProgress.Add(file);
                        if (name.Equals("achievements.ini",StringComparison.OrdinalIgnoreCase) && parent.Equals("stats",StringComparison.OrdinalIgnoreCase) && full.IndexOf("\\3DMGAME\\",StringComparison.OrdinalIgnoreCase)>=0) localProgress.Add(file);
                        if (name.Equals("Achievements.Bin",StringComparison.OrdinalIgnoreCase) && parent.Equals("stats",StringComparison.OrdinalIgnoreCase) && full.IndexOf("\\Profile\\",StringComparison.OrdinalIgnoreCase)>=0) localProgress.Add(file);
                        if (!IdFiles.Contains(name)) continue;
                        try {
                            if (new FileInfo(file).Length>262144) continue;
                            string text=File.ReadAllText(file);
                            if (name.Equals("tenoke.ini",StringComparison.OrdinalIgnoreCase)) {
                                bool inTenoke=false;
                                foreach (string raw in text.Split('\n')) {
                                    string line=raw.Trim().TrimStart('\uFEFF');
                                    if (line.StartsWith("[") && line.EndsWith("]")) { inTenoke=line.Substring(1,line.Length-2).Trim().Equals("TENOKE",StringComparison.OrdinalIgnoreCase); continue; }
                                    if (!inTenoke) continue;
                                    var match=Regex.Match(line,@"^\s*(?:id|appid)\s*=\s*[""']?(\d+)\b",RegexOptions.IgnoreCase);
                                    if (match.Success && UInt32.TryParse(match.Groups[1].Value,out id) && id!=0) ids.Add(id.ToString());
                                }
                                tenokeProgress.Add(Path.Combine(item.Item1,"SteamData","user_stats.ini"));
                                definitions.Add(file);
                            }
                            if (name.Equals("steam_appid.txt",StringComparison.OrdinalIgnoreCase)) { if (UInt32.TryParse(text.Trim(),out id)&&id!=0) ids.Add(id.ToString()); }
                            else foreach (Match match in AppId.Matches(text)) if (UInt32.TryParse(match.Groups[1].Value,out id)&&id!=0) ids.Add(id.ToString());
                        } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                    if(!incomplete && item.Item2<7)foreach(var dir in Directory.EnumerateDirectories(item.Item1)) { if (--budget <= 0 || DateTime.UtcNow >= deadline) { incomplete=true; break; } if(!Skip(dir))dirs.Push(Tuple.Create(dir,item.Item2+1)); }
                } catch(IOException) { incomplete=true; } catch(UnauthorizedAccessException) { incomplete=true; }
                if(incomplete)break;
            }
            if(dirs.Count>0)incomplete=true;
            foreach(string appId in ids) foreach(string state in LocalAchievements.ProgressFiles(appId)) foreach(string metadata in definitions) {
                var config=new LocalAchievementGame { AppId=appId,StateFile=state,DefinitionsFile=metadata,Name=game.Name,AutoDiscovered=true };
                try {
                    var observed=LocalAchievements.ReadObservation(config);
                    // A non-empty progress file must contain at least one ID in the definitions.
                    if(observed.Count>0 && !observed.Values.Any(x=>!String.IsNullOrWhiteSpace(x.Name)))continue;
                    options.Add(new LocalDiscoveryOption { Game=game,Config=config,NeedsReview=incomplete });
                } catch(IOException) { } catch(UnauthorizedAccessException) { } catch(Newtonsoft.Json.JsonException) { } catch(InvalidOperationException) { }
            }
            // Establish a baseline before the emulator creates its first progress file.
            if(ids.Count==1 && LocalAchievements.ProgressFiles(ids.First()).Count==0 && localProgress.Count==0 && tenokeProgress.Count==0) foreach(string metadata in definitions) {
                var config=new LocalAchievementGame { AppId=ids.First(), StateFile="", DefinitionsFile=metadata, Name=game.Name,AutoDiscovered=true };
                try { if(LocalAchievements.ReadUnlocked(config)!=null)options.Add(new LocalDiscoveryOption { Game=game,Config=config,NeedsReview=incomplete }); }
                catch(IOException) { } catch(UnauthorizedAccessException) { } catch(Newtonsoft.Json.JsonException) { } catch(InvalidOperationException) { }
            }
            // TENOKE creates this file on first use; track the expected path from startup.
            foreach(string state in tenokeProgress) if (!File.Exists(state)) foreach(string metadata in definitions) {
                var config=new LocalAchievementGame { AppId=ids.Count==1?ids.First():"", StateFile=state, DefinitionsFile=metadata, Name=game.Name, AutoDiscovered=true };
                try { if(LocalAchievements.ReadUnlocked(config)!=null) options.Add(new LocalDiscoveryOption { Game=game,Config=config,NeedsReview=incomplete }); }
                catch(IOException) { } catch(UnauthorizedAccessException) { } catch(Newtonsoft.Json.JsonException) { } catch(InvalidOperationException) { }
            }
            foreach(string state in localProgress) foreach(string metadata in definitions) {
                var config=new LocalAchievementGame { AppId=ids.Count==1?ids.First():"",StateFile=state,DefinitionsFile=metadata,Name=game.Name,AutoDiscovered=true };
                try { var observed=LocalAchievements.ReadObservation(config); if(observed.Count>0 && observed.Values.Any(x=>!String.IsNullOrWhiteSpace(x.Name)))options.Add(new LocalDiscoveryOption { Game=game,Config=config,NeedsReview=incomplete }); }
                catch(IOException) { } catch(UnauthorizedAccessException) { } catch(Newtonsoft.Json.JsonException) { } catch(InvalidOperationException) { }
            }
        }
        public static LocalDiscoveryResult Find(IEnumerable<Game> games,LocalAchievementConfig existing) {
            var all=new List<LocalDiscoveryOption>();
            var reserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var detected = games.Where(g=>g!=null&&!String.IsNullOrWhiteSpace(g.Id)).GroupBy(g=>g.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
            var ids = new HashSet<string>(detected.Select(g=>g.Id),StringComparer.OrdinalIgnoreCase);
            foreach(var configured in existing.Games.Where(p=>ids.Contains(p.Key)&&p.Value!=null).Select(p=>p.Value)) {
                if(!String.IsNullOrWhiteSpace(configured.AppId)) reserved.Add("app:"+configured.AppId);
                if(!String.IsNullOrWhiteSpace(configured.StateFile)) reserved.Add(configured.StateFile);
                else foreach(var file in LocalAchievements.ProgressFiles(configured.AppId)) reserved.Add(file);
            }
            foreach(var game in detected) {
                LocalAchievementGame current;
                if(existing.Games.TryGetValue(game.Id,out current) && !LocalAchievements.IsUnconfigured(current) && !(current.AutoDiscovered && ((String.IsNullOrWhiteSpace(current.StateFile) && LocalAchievements.ProgressFiles(current.AppId).Count>1) || (!String.IsNullOrWhiteSpace(current.StateFile) && !File.Exists(current.StateFile) && LocalAchievements.ProgressFiles(current.AppId).Count>0)))) continue;
                try { Scan(game,all); } catch(ArgumentException) { } catch(NotSupportedException) { } catch(PathTooLongException) { }
            }
            var result=new LocalDiscoveryResult();
            foreach(var group in all.GroupBy(o=>o.Game.Id,StringComparer.OrdinalIgnoreCase)) {
                var options=group.GroupBy(o=>o.Config.AppId+"|"+o.Config.StateFile+"|"+o.Config.DefinitionsFile,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
                bool shared=options.Any(o=>(!String.IsNullOrWhiteSpace(o.Config.AppId) && reserved.Contains("app:"+o.Config.AppId)) || (!String.IsNullOrWhiteSpace(o.Config.StateFile) && reserved.Contains(o.Config.StateFile)) || all.Any(other=>!String.Equals(other.Game.Id,o.Game.Id,StringComparison.OrdinalIgnoreCase) && ((!String.IsNullOrWhiteSpace(o.Config.AppId) && String.Equals(other.Config.AppId,o.Config.AppId,StringComparison.OrdinalIgnoreCase)) || (!String.IsNullOrWhiteSpace(o.Config.StateFile) && String.Equals(other.Config.StateFile,o.Config.StateFile,StringComparison.OrdinalIgnoreCase)))));
                if(options.Count==1&&!shared&&!options[0].NeedsReview)result.Automatic.Add(options[0]); else result.Ambiguous.AddRange(options);
            }
            return result;
        }
    }
}
