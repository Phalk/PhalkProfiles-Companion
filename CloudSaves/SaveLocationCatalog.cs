using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace PlayniteCloudSaves {
public static class SaveLocationCatalog {
    const string Url = "https://www.phalk.net/profiles/databases/save_locations.json";
    static readonly object Sync = new object();
    static JObject cached;
    static DateTime cachedAt;
    public static JObject Load() {
        lock (Sync) {
            if (cached != null && DateTime.UtcNow - cachedAt < TimeSpan.FromHours(12)) return cached;
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var request = (HttpWebRequest)WebRequest.Create(Url); request.Timeout = 20000; request.ReadWriteTimeout = 20000;
            request.AllowAutoRedirect = false;
            try {
                using (var response = (HttpWebResponse)request.GetResponse()) using (var input = response.GetResponseStream()) using (var memory = new MemoryStream()) {
                    var buffer = new byte[16384]; int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { if (memory.Length + read > 32 * 1024 * 1024) throw new IOException("O catálogo de saves é grande demais."); memory.Write(buffer, 0, read); }
                    var json = JObject.Parse(Encoding.UTF8.GetString(memory.ToArray()));
                    if (!(json["games"] is JObject)) throw new IOException("O catálogo de saves é inválido.");
                    cached = json; cachedAt = DateTime.UtcNow; return cached;
                }
            } catch (WebException ex) { if (cached != null) return cached; throw new IOException("Não foi possível consultar o catálogo público de saves.", ex); }
        }
    }
    static string Normalize(string name) { return Regex.Replace((name ?? "").Trim(), @"\s+", " "); }
    public static bool SameTitle(string left, string right) { return String.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase); }
    static HashSet<string> Tokens(string name) {
        var normalized = (name ?? "").Normalize(NormalizationForm.FormD).ToLowerInvariant(); var buffer = new StringBuilder();
        foreach (char c in normalized) { if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue; buffer.Append(Char.IsLetterOrDigit(c) ? c : ' '); }
        return new HashSet<string>(buffer.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
    }
    public static List<string> Similar(JObject catalog, string game, string store, string storeId) {
        var games = catalog == null ? null : catalog["games"] as JObject; if (games == null) throw new IOException("O catálogo de saves é inválido.");
        var query = Tokens(game); if (query.Count == 0) return new List<string>();
        var ranked = new List<Tuple<string,double>>();
        foreach (var entry in games.Properties()) {
            var obj = entry.Value as JObject; if (obj == null || (!(obj["paths"] is JArray) && obj["alias"] == null)) continue;
            var tokens = Tokens(entry.Name); if (tokens.Count == 0) continue;
            int common = tokens.Count(query.Contains); bool sameId = !String.IsNullOrEmpty(store) && !String.IsNullOrEmpty(storeId) && String.Equals((string)obj[store]?["id"],storeId,StringComparison.OrdinalIgnoreCase);
            if (!sameId && (common == 0 || !tokens.Any(t => t.Length >= 3 && query.Contains(t)))) continue;
            double score = 2.0 * common / (tokens.Count + query.Count); if (sameId) score = 2.0;
            if (score >= 0.34) ranked.Add(Tuple.Create(entry.Name, score));
        }
        return ranked.OrderByDescending(x => x.Item2).ThenBy(x => x.Item1, StringComparer.CurrentCultureIgnoreCase).Take(12).Select(x => x.Item1).ToList();
    }
    public static JObject Exact(JObject catalog, string game) {
        var games = catalog == null ? null : catalog["games"] as JObject; if (games == null) throw new IOException("O catálogo de saves é inválido.");
        var matches = games.Properties().Where(p => SameTitle(p.Name, game)).ToList();
        if (matches.Count != 1) return null;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var entry = matches[0].Value as JObject;
        while (entry != null && entry["alias"] != null) { string alias = (string)entry["alias"]; JToken next; if (String.IsNullOrWhiteSpace(alias) || !visited.Add(alias) || !games.TryGetValue(alias, StringComparison.OrdinalIgnoreCase, out next)) break; entry = next as JObject; }
        return entry == null ? null : new JObject { ["matched_game"] = matches[0].Name, ["ludusavi"] = entry.DeepClone() };
    }
}
}
