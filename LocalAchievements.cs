using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PhalkProfilesStandalone
{
    // Local formats and locations informed by Hydra (MIT) and Achievement Watcher (LGPL-3.0).
    sealed class LocalAchievementConfig {
        public bool Enabled = true;
        public bool NotificationsEnabled = true;
        public Dictionary<string, LocalAchievementGame> Games = new Dictionary<string, LocalAchievementGame>();
    }
    sealed class LocalAchievementGame { public string AppId, StateFile, DefinitionsFile, Name; public bool AutoDiscovered; }
    sealed class LocalObservedAchievement { public bool Unlocked; public string Name; public double? Percentage; }
    sealed class LocalAchievementViewItem { public string Id, Name, Description; public bool? Unlocked; public DateTime? UnlockTimeUtc; public bool HasDefinition; public double? Percentage; }
    sealed class LocalAchievementViewData { public List<LocalAchievementViewItem> Items = new List<LocalAchievementViewItem>(); public List<string> ProgressFiles = new List<string>(); public bool MissingDefinitions, Ambiguous; }
    static class LocalAchievements {
        static readonly string Settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhalkProfilesStandalone", "local-achievements.json");
        public static bool IsUnconfigured(LocalAchievementGame game) {
            return game == null || (String.IsNullOrWhiteSpace(game.AppId) && String.IsNullOrWhiteSpace(game.StateFile) && String.IsNullOrWhiteSpace(game.DefinitionsFile));
        }
        public static string SettingsVersion() {
            if (!File.Exists(Settings)) return "missing";
            var file = new FileInfo(Settings); return file.LastWriteTimeUtc.Ticks + ":" + file.Length;
        }
        public static LocalAchievementConfig Load() {
            if (!File.Exists(Settings)) return new LocalAchievementConfig();
            var c = JsonConvert.DeserializeObject<LocalAchievementConfig>(File.ReadAllText(Settings, Encoding.UTF8));
            if (c == null || c.Games == null) throw new InvalidDataException("Configuração de conquistas locais inválida.");
            return c;
        }
        public static void Save(LocalAchievementConfig c) {
            Directory.CreateDirectory(Path.GetDirectoryName(Settings));
            string temp = Settings + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(temp, JsonConvert.SerializeObject(c, Formatting.Indented), new UTF8Encoding(false)); if (File.Exists(Settings)) File.Replace(temp, Settings, null); else File.Move(temp, Settings); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        static string SharedRead(string path) {
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                if (s.Length > 8 * 1024 * 1024) throw new InvalidDataException("Arquivo de conquistas muito grande.");
                using (var r = new StreamReader(s, Encoding.UTF8, true)) return r.ReadToEnd();
            }
        }
        static IEnumerable<string> Candidates(LocalAchievementGame g) {
            if (!String.IsNullOrWhiteSpace(g.StateFile)) { yield return g.StateFile; yield break; }
            if (g.AutoDiscovered) {
                var existing = Candidates(new LocalAchievementGame { AppId = g.AppId }).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (existing.Count > 1) yield break;
                if (existing.Count == 1) { yield return existing[0]; yield break; }
            }
            uint app; if (!UInt32.TryParse(g.AppId, out app) || app == 0) yield break;
            string id = app.ToString(CultureInfo.InvariantCulture), roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), pub = Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public";
            foreach (string p in new[] {
                Path.Combine(roaming,"Goldberg SteamEmu Saves",id,"achievements.json"), Path.Combine(roaming,"GSE Saves",id,"achievements.json"),
                Path.Combine(pub,"Documents","Steam","CODEX",id,"achievements.ini"), Path.Combine(roaming,"Steam","CODEX",id,"achievements.ini"), Path.Combine(pub,"Documents","Steam","RUNE",id,"achievements.ini"),
                Path.Combine(pub,"Documents","OnlineFix",id,"Stats","Achievements.ini"), Path.Combine(pub,"Documents","OnlineFix",id,"Achievements.ini"),
                Path.Combine(roaming,"EMPRESS","remote",id,"achievements.json"), Path.Combine(pub,"Documents","EMPRESS",id,"remote",id,"achievements.json"),
                Path.Combine(common,"RLD!",id,"achievements.ini"), Path.Combine(common,"Steam","Player",id,"stats","achievements.ini"), Path.Combine(common,"Steam","RLD!",id,"stats","achievements.ini"), Path.Combine(common,"Steam","dodi",id,"stats","achievements.ini"),
                Path.Combine(roaming,"CreamAPI",id,"stats","CreamAPI.Achievements.cfg"), Path.Combine(roaming,"SmartSteamEmu",id,"User","Achievements.ini"),
                Path.Combine(docs,"SKIDROW",id,"SteamEmu","UserStats","achiev.ini"), Path.Combine(docs,"Player",id,"SteamEmu","UserStats","achiev.ini"), Path.Combine(local,"SKIDROW",id,"SteamEmu","UserStats","achiev.ini"),
                Path.Combine(roaming,".1911",id,"achievement") }) yield return p;
        }
        public static List<string> ProgressFiles(string appId) {
            return Candidates(new LocalAchievementGame { AppId = appId }).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        static string NormalizedPath(string path) {
            if (String.IsNullOrWhiteSpace(path)) return "";
            try { return Path.GetFullPath(path); } catch (ArgumentException) { return path; } catch (NotSupportedException) { return path; } catch (PathTooLongException) { return path; }
        }
        internal static string SourceIdentity(LocalAchievementGame game, string id) {
            if (!String.IsNullOrWhiteSpace(game.StateFile)) return "file:" + NormalizedPath(game.StateFile);
            var files = ProgressFiles(game.AppId);
            if (files.Count == 1) return "file:" + NormalizedPath(files[0]);
            return AppSourceIdentity(game) ?? "id:" + id;
        }
        internal static string AppSourceIdentity(LocalAchievementGame game) {
            return String.IsNullOrWhiteSpace(game.AppId) ? null : "app:" + game.AppId.Trim() + "|" + NormalizedPath(game.DefinitionsFile);
        }
        internal static LocalAchievementConfig UniqueSources(LocalAchievementConfig config, ICollection<string> detectedIds) {
            var result = new LocalAchievementConfig { Enabled = config.Enabled, NotificationsEnabled = config.NotificationsEnabled };
            var detected = new HashSet<string>(detectedIds ?? new string[0], StringComparer.OrdinalIgnoreCase);
            foreach (var group in config.Games.Where(p => !IsUnconfigured(p.Value)).GroupBy(p => SourceIdentity(p.Value, p.Key), StringComparer.OrdinalIgnoreCase)) {
                var selected = group.OrderByDescending(p => detected.Contains(p.Key)).ThenBy(p => p.Value.AutoDiscovered).ThenByDescending(p => !String.IsNullOrWhiteSpace(p.Value.DefinitionsFile) && File.Exists(p.Value.DefinitionsFile)).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).First();
                result.Games[selected.Key] = selected.Value;
            }
            return result;
        }
        static double? Percentage(Dictionary<string,object> definition) {
            object value;
            return definition != null && definition.TryGetValue("globalPercentUnlocked", out value) ? (double?)Convert.ToDouble(value, CultureInfo.InvariantCulture) : null;
        }
        public static LocalAchievementViewData ReadView(LocalAchievementGame game) {
            var result = new LocalAchievementViewData();
            result.Ambiguous = game.AutoDiscovered && String.IsNullOrWhiteSpace(game.StateFile) && ProgressFiles(game.AppId).Count > 1;
            result.ProgressFiles = Candidates(game).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var definitions = Definitions(game.DefinitionsFile); result.MissingDefinitions = definitions.Count == 0;
            var observed = ReadObservation(game); var unlocked = ReadStates(game);
            var ids = new HashSet<string>(definitions.Keys, StringComparer.OrdinalIgnoreCase); ids.UnionWith(observed.Keys);
            foreach (string id in ids) {
                Dictionary<string, object> definition; LocalObservedAchievement state; State unlockedState;
                bool known = definitions.TryGetValue(id, out definition), hasState = observed.TryGetValue(id, out state);
                var item = new LocalAchievementViewItem { Id=id, Name=known ? Convert.ToString(definition["name"]) : id, Description=known ? Convert.ToString(definition["description"]) : "", HasDefinition=known, Percentage=Percentage(definition), Unlocked=hasState ? (bool?)state.Unlocked : null };
                if (hasState && state.Unlocked && unlocked.TryGetValue(id, out unlockedState) && unlockedState.Time > 0 && unlockedState.Time < 253402300800L)
                    item.UnlockTimeUtc = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(unlockedState.Time);
                result.Items.Add(item);
            }
            return result;
        }
        public static string Version(LocalAchievementConfig c, string id) {
            LocalAchievementGame g; if (!c.Enabled || !c.Games.TryGetValue(id, out g) || g == null) return "";
            return ObservationVersion(g);
        }
        public static string ObservationVersion(LocalAchievementGame g) {
            var result = new StringBuilder(":local:" + g.AppId + ":" + g.StateFile + ":" + g.DefinitionsFile);
            if (g.AutoDiscovered && String.IsNullOrWhiteSpace(g.StateFile) && ProgressFiles(g.AppId).Count > 1) result.Append(":ambiguous");
            foreach (string p in Candidates(g).Concat(new[] { g.DefinitionsFile })) {
                if (String.IsNullOrWhiteSpace(p) || !File.Exists(p)) continue;
                var f = new FileInfo(p); result.Append(':').Append(p).Append(':').Append(f.LastWriteTimeUtc.Ticks).Append(':').Append(f.Length);
            }
            return result.ToString();
        }
        sealed class State { public string Id; public long Time; }
        static long Number(string value) { long n; return Int64.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0; }
        static bool True(string s) { return String.Equals(s,"true",StringComparison.OrdinalIgnoreCase) || s == "1"; }
        static string Field(JToken t, params string[] names) { var o = t as JObject; if (o == null) return null; foreach (string n in names) { JToken v; if (o.TryGetValue(n, StringComparison.OrdinalIgnoreCase, out v) && v.Type != JTokenType.Null) return v.Type == JTokenType.Float || v.Type == JTokenType.Integer ? Convert.ToString(((JValue)v).Value, CultureInfo.InvariantCulture) : v.ToString(); } return null; }
        static Dictionary<string, State> Parse(string file) {
            var found = new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase); string content = SharedRead(file);
            if (Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)) {
                JToken root = JToken.Parse(content);
                if (root is JObject) foreach (var pair in (JObject)root) { if (True(Field(pair.Value,"earned","achieved","unlocked"))) found[pair.Key] = new State { Id = pair.Key, Time = Number(Field(pair.Value,"earned_time","unlocktime","timestamp")) }; }
                else if (root is JArray) foreach (JToken item in (JArray)root) { string id = Field(item,"name","id"); if (!String.IsNullOrWhiteSpace(id) && True(Field(item,"earned","achieved","unlocked"))) found[id] = new State { Id = id, Time = Number(Field(item,"earned_time","unlocktime","timestamp")) }; }
                return found;
            }
            var sections = new Dictionary<string, Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase); string section = ""; sections[section] = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in content.Split('\n')) {
                string line = raw.Trim().TrimStart('\uFEFF'); if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1,line.Length-2); if (!sections.ContainsKey(section)) sections[section] = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase); continue; }
                int pos = line.IndexOf('='); if (pos > 0) sections[section][line.Substring(0,pos).Trim().Trim('"')] = line.Substring(pos+1).Trim();
                else { var words = line.Split(new[] {' ', '\t'}, StringSplitOptions.RemoveEmptyEntries); if (words.Length >= 3 && words[1] == "1") found[words[0]] = new State { Id = words[0], Time = Number(words[2]) }; }
            }
            foreach (var pair in sections) {
                var v = pair.Value; string status = Get(v,"Achieved","HaveAchieved","Unlocked","achieved"), time = Get(v,"UnlockTime","HaveAchievedTime","TimeUnlocked","timestamp","unlocktime");
                if (True(status)) found[pair.Key] = new State { Id = pair.Key, Time = Number(time) };
                if (Get(v,"State") == "01000000") found[pair.Key] = new State { Id = pair.Key, Time = LittleEndian(Get(v,"Time")) };
                if (pair.Key.Equals("Achievements", StringComparison.OrdinalIgnoreCase)) foreach (var item in v) { var parts = item.Value.Split('@'); if (parts.Length > 0 && parts[0] == "1") found[item.Key] = new State { Id = item.Key, Time = Number(parts[parts.Length-1]) }; }
                if (pair.Key.Equals("Achievements", StringComparison.OrdinalIgnoreCase)) foreach (var item in v) { if (!Regex.IsMatch(item.Value, @"\bunlocked\s*=\s*(?:true|1)\b", RegexOptions.IgnoreCase)) continue; var m = Regex.Match(item.Value, @"\btime\s*=\s*(\d+)", RegexOptions.IgnoreCase); found[item.Key] = new State { Id = item.Key, Time = m.Success ? Number(m.Groups[1].Value) : 0 }; }
                if (pair.Key.Equals("State", StringComparison.OrdinalIgnoreCase)) foreach (var item in v) { if (item.Value != "0101") continue; Dictionary<string,string> times; string t = null; if (sections.TryGetValue("Time", out times)) times.TryGetValue(item.Key, out t); found[item.Key] = new State { Id = item.Key, Time = LittleEndian(t) }; }
            }
            return found;
        }
        static string Get(Dictionary<string,string> d, params string[] keys) { foreach (var k in keys) { string v; if (d.TryGetValue(k,out v)) return v; } return null; }
        static long LittleEndian(string hex) { uint value; if (String.IsNullOrWhiteSpace(hex) || hex.Length < 8 || !UInt32.TryParse(hex.Substring(0, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)) return 0; return (long)((value >> 24) | ((value >> 8) & 0xff00) | ((value << 8) & 0xff0000) | (value << 24)); }
        static string Localized(JToken entry, string key) {
            var obj = entry as JObject; JToken value; if (obj == null || !obj.TryGetValue(key, StringComparison.OrdinalIgnoreCase, out value) || value.Type == JTokenType.Null) return null;
            var translations = value as JObject; if (translations == null) return value.Type == JTokenType.String ? value.ToString() : null;
            return (string)(translations["brazilian"] ?? translations["portuguese"] ?? translations["english"] ?? translations.Properties().Select(p => p.Value).FirstOrDefault());
        }
        static Dictionary<string, Dictionary<string,object>> TenokeDefinitions(string content) {
            var names = new Dictionary<string, Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase);
            var descriptions = new Dictionary<string, Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string,string> current = null;
            foreach (string raw in content.Split('\n')) {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.StartsWith("[") && line.EndsWith("]")) {
                    current = null; string section = line.Substring(1,line.Length-2).Trim();
                    if (!section.StartsWith("ACHIEVEMENTS.",StringComparison.OrdinalIgnoreCase)) continue;
                    string part = section.Substring("ACHIEVEMENTS.".Length), id = null;
                    Dictionary<string,Dictionary<string,string>> target = null;
                    if (part.EndsWith(".name",StringComparison.OrdinalIgnoreCase)) { id=part.Substring(0,part.Length-5); target=names; }
                    else if (part.EndsWith(".desc",StringComparison.OrdinalIgnoreCase)) { id=part.Substring(0,part.Length-5); target=descriptions; }
                    if (target != null && !String.IsNullOrWhiteSpace(id) && !target.TryGetValue(id,out current)) target[id]=current=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }
                if (current == null || line.StartsWith("#") || line.StartsWith(";")) continue;
                int pos=line.IndexOf('='); if (pos<=0) continue;
                string key=line.Substring(0,pos).Trim(), value=line.Substring(pos+1).Trim();
                if (value.StartsWith("\"")) { int end=value.IndexOf('\"',1); if (end>=0) value=value.Substring(1,end-1); }
                else { int comment=value.IndexOfAny(new[] {'#',';'}); if(comment>=0) value=value.Substring(0,comment).Trim(); }
                if (!String.IsNullOrWhiteSpace(key) && !String.IsNullOrWhiteSpace(value)) current[key]=value;
            }
            var result = new Dictionary<string,Dictionary<string,object>>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in names) {
                string name=TenokeText(pair.Value); if (String.IsNullOrWhiteSpace(name)) continue;
                Dictionary<string,string> desc; string description=descriptions.TryGetValue(pair.Key,out desc) ? TenokeText(desc) : "";
                result[pair.Key]=new Dictionary<string,object> { { "id",pair.Key }, { "name",name }, { "description",description ?? "" }, { "unlocked",true } };
            }
            return result;
        }
        static string TenokeText(Dictionary<string,string> values) {
            string text; foreach (string language in new[] { "brazilian", "portuguese", "english" }) if (values.TryGetValue(language,out text) && !String.IsNullOrWhiteSpace(text)) return text;
            return values.Values.FirstOrDefault();
        }
        static Dictionary<string, Dictionary<string,object>> Definitions(string path) {
            var result = new Dictionary<string, Dictionary<string,object>>(StringComparer.OrdinalIgnoreCase); if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) return result;
            if (Path.GetExtension(path).Equals(".ini",StringComparison.OrdinalIgnoreCase)) return TenokeDefinitions(SharedRead(path));
            var root = JToken.Parse(SharedRead(path)); var list = root as JArray;
            if (list == null && root is JObject) list = root["achievements"] as JArray;
            if (list == null && root["game"] != null && root["game"]["availableGameStats"] != null) list = root["game"]["availableGameStats"]["achievements"] as JArray;
            if (list == null) return result;
            foreach (var x in list) {
                string id = Field(x,"name","apiname","id"), name = Localized(x,"displayName") ?? Localized(x,"display_name") ?? Localized(x,"title"), description = Localized(x,"description");
                if (String.IsNullOrWhiteSpace(id) || String.IsNullOrWhiteSpace(name)) continue;
                result[id] = new Dictionary<string,object> { { "id",id }, { "name",name }, { "description",description ?? "" }, { "unlocked",true } };
                double percent;
                if (Double.TryParse(Field(x,"unlock_percentage","globalPercentUnlocked","percent","percentage"), NumberStyles.Float, CultureInfo.InvariantCulture, out percent) && percent >= 0 && percent <= 100)
                    result[id]["globalPercentUnlocked"] = percent;
            }
            return result;
        }
        public static int AddToPayload(LocalAchievementConfig c, string gameId, Dictionary<string,object> payload) {
            LocalAchievementGame g; if (!c.Enabled || !c.Games.TryGetValue(gameId,out g) || g == null) return 0;
            var entries = ReadUnlocked(g); if (entries == null) return 0;
            if (entries.Count > 0) payload["achievements"] = entries;
            return entries.Count;
        }
        public static List<object> ReadUnlocked(LocalAchievementGame g) {
            var definitions = Definitions(g.DefinitionsFile); if (definitions.Count == 0) return null;
            var states = ReadStates(g);
            var entries = new List<object>();
            foreach (var pair in states) { Dictionary<string,object> item; if (!definitions.TryGetValue(pair.Key,out item)) continue;
                if (pair.Value.Time > 0 && pair.Value.Time < 253402300800L) item["unlockTimeUtc"] = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(pair.Value.Time).ToString("o"); entries.Add(item);
            }
            return entries;
        }
        static Dictionary<string, State> ReadStates(LocalAchievementGame game) {
            var states = new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Candidates(game).Distinct(StringComparer.OrdinalIgnoreCase)) if (File.Exists(file)) foreach (var pair in Parse(file)) if (!states.ContainsKey(pair.Key)) states[pair.Key] = pair.Value;
            return states;
        }
        static bool False(string value) { return value == "0" || String.Equals(value, "false", StringComparison.OrdinalIgnoreCase); }
        static HashSet<string> ReadLocked(string file) {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string content = SharedRead(file);
            if (Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)) {
                var root = JToken.Parse(content);
                if (root is JObject) foreach (var pair in (JObject)root) { if (False(Field(pair.Value, "earned", "achieved", "unlocked"))) result.Add(pair.Key); }
                else if (root is JArray) foreach (var item in (JArray)root) { string id = Field(item, "name", "id"); if (!String.IsNullOrWhiteSpace(id) && False(Field(item, "earned", "achieved", "unlocked"))) result.Add(id); }
                return result;
            }
            string section = "";
            foreach (string raw in content.Split('\n')) {
                string line = raw.Trim().TrimStart('\uFEFF'); if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2); continue; }
                int pos = line.IndexOf('='); if (pos <= 0) continue;
                string key = line.Substring(0,pos).Trim().Trim('"'), value = line.Substring(pos+1).Trim();
                if (!String.IsNullOrWhiteSpace(section) && (key.Equals("Achieved",StringComparison.OrdinalIgnoreCase) || key.Equals("HaveAchieved",StringComparison.OrdinalIgnoreCase) || key.Equals("Unlocked",StringComparison.OrdinalIgnoreCase)) && False(value)) result.Add(section);
                if (!String.IsNullOrWhiteSpace(section) && key.Equals("State",StringComparison.OrdinalIgnoreCase) && value == "00000000") result.Add(section);
                if (section.Equals("State",StringComparison.OrdinalIgnoreCase) && value == "0000") result.Add(key);
                if (section.Equals("Achievements",StringComparison.OrdinalIgnoreCase) && (value.StartsWith("0@",StringComparison.Ordinal) || Regex.IsMatch(value,@"\bunlocked\s*=\s*(?:false|0)\b",RegexOptions.IgnoreCase))) result.Add(key);
            }
            return result;
        }
        public static Dictionary<string,LocalObservedAchievement> ReadObservation(LocalAchievementGame game) {
            var definitions = Definitions(game.DefinitionsFile); var values = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Candidates(game).Distinct(StringComparer.OrdinalIgnoreCase)) if (File.Exists(file)) {
                foreach (string id in ReadLocked(file)) if (!values.ContainsKey(id)) values[id] = false;
                foreach (var pair in Parse(file)) values[pair.Key] = true;
            }
            var result = new Dictionary<string,LocalObservedAchievement>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in values) { Dictionary<string,object> definition; result[pair.Key] = new LocalObservedAchievement { Unlocked = pair.Value, Name = definitions.TryGetValue(pair.Key, out definition) ? Convert.ToString(definition["name"]) : null, Percentage = Percentage(definition) }; }
            return result;
        }
    }
}
