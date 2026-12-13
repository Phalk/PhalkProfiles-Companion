using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using Newtonsoft.Json.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace PlayniteCloudSaves {
public static class LudusaviManifests {
    const string OfficialUrl = "https://raw.githubusercontent.com/mtkennerly/ludusavi-manifest/master/data/manifest.yaml";
    const string PiracyUrl = "https://raw.githubusercontent.com/DogancanYr/ludusavi-piracy-manifest/refs/heads/main/Piracy-manifest.yaml";
    static readonly object Sync = new object();
    static JObject official, piracy;
    static DateTime attempted;
    static string CacheDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhalkProfilesStandalone", "save-manifests"); } }
    static JToken ConvertValue(object value) {
        if (value == null) return JValue.CreateNull();
        var dict = value as IDictionary;
        if (dict != null) { var obj = new JObject(); foreach (DictionaryEntry entry in dict) if (entry.Key != null) obj[Convert.ToString(entry.Key)] = ConvertValue(entry.Value); return obj; }
        var list = value as IList;
        if (list != null) { var array = new JArray(); foreach (object item in list) array.Add(ConvertValue(item)); return array; }
        return new JValue(value.ToString());
    }
    // Stream entries so the much larger official manifest is never materialized as a YAML object tree.
    public static JObject Parse(TextReader input) {
        var parser = new Parser(input); var reader = new DeserializerBuilder().IgnoreUnmatchedProperties().Build();
        parser.Consume<StreamStart>(); parser.Consume<DocumentStart>(); parser.Consume<MappingStart>();
        var games = new JObject();
        while (!parser.Accept<MappingEnd>(out var end)) {
            string title = parser.Consume<Scalar>().Value;
            var entry = ConvertValue(reader.Deserialize<object>(parser)) as JObject; if (entry == null) continue;
            var files = entry["files"] as JObject; var paths = new JArray();
            if (files != null) foreach (var file in files.Properties()) {
                var detail = file.Value as JObject ?? new JObject(); var item = (JObject)detail.DeepClone(); item["path"] = file.Name; paths.Add(item);
            }
            if (paths.Count == 0 && entry["alias"] == null) continue;
            var game = new JObject(); if (paths.Count > 0) game["paths"] = paths;
            foreach (string field in new[] { "alias", "steam", "gog", "epic" }) if (entry[field] != null) game[field] = entry[field].DeepClone();
            // Upstream manifests can repeat a title; combine its file paths.
            var existing = games[title] as JObject;
            if (existing != null && existing["paths"] is JArray && game["paths"] is JArray) foreach (var p in (JArray)game["paths"]) ((JArray)existing["paths"]).Add(p.DeepClone());
            else games[title] = game;
        }
        parser.Consume<MappingEnd>(); parser.Consume<DocumentEnd>(); parser.Consume<StreamEnd>();
        if (!games.HasValues) throw new InvalidDataException("Manifesto de saves vazio ou invalido.");
        return new JObject { ["games"] = games };
    }
    static JObject ReadCache(string path) { try { if (File.Exists(path)) { var json=JObject.Parse(File.ReadAllText(path,Encoding.UTF8)); if (json["games"] is JObject) return json; } } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException) { } return null; }
    static JObject LoadOne(string name, string url) {
        string path=Path.Combine(CacheDir,name+".json"); var old=ReadCache(path);
        if (old!=null && DateTime.UtcNow-File.GetLastWriteTimeUtc(path)<TimeSpan.FromDays(1)) return old;
        try {
            ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
            var request=(HttpWebRequest)WebRequest.Create(url); request.Timeout=30000; request.ReadWriteTimeout=30000; request.AllowAutoRedirect=false;
            using (var response=(HttpWebResponse)request.GetResponse()) using (var input=response.GetResponseStream()) using (var memory=new MemoryStream()) {
                var buffer=new byte[16384]; int n; while ((n=input.Read(buffer,0,buffer.Length))>0) { if(memory.Length+n>40*1024*1024) throw new IOException("Manifesto de saves grande demais."); memory.Write(buffer,0,n); }
                memory.Position=0; JObject data; using (var text=new StreamReader(memory,Encoding.UTF8,true)) data=Parse(text);
                try { Directory.CreateDirectory(CacheDir); string temp=path+".tmp"; File.WriteAllText(temp,data.ToString(Newtonsoft.Json.Formatting.None),Encoding.UTF8); if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                return data;
            }
        } catch (Exception ex) when (ex is WebException || ex is IOException || ex is UnauthorizedAccessException || ex is YamlException || ex is ArgumentException || ex is InvalidOperationException) { return old; }
    }
    public static void Load(out JObject main, out JObject extra) {
        lock(Sync) {
            if (attempted==default(DateTime) || DateTime.UtcNow-attempted>TimeSpan.FromHours(12)) { attempted=DateTime.UtcNow; official=LoadOne("ludusavi",OfficialUrl) ?? official; piracy=LoadOne("piracy",PiracyUrl) ?? piracy; }
            main=official; extra=piracy;
        }
    }
    // The extra manifest describes shared emulator roots. Only use an exact App ID child,
    // never the shared root or a broad drive-wide wildcard.
    public static JArray ScopedEmulatorPaths(JObject catalog,string appId) {
        uint id; var result=new JArray(); var games=catalog?["games"] as JObject;
        if (games==null || !UInt32.TryParse(appId,out id) || id==0) return result;
        foreach(var game in games.Properties()) {
            var paths=game.Value["paths"] as JArray; if(paths==null)continue;
            foreach(var token in paths) {
                var item=token as JObject; string path=(string)item?["path"];
                if(String.IsNullOrEmpty(path) || !path.StartsWith("<",StringComparison.Ordinal) || path.IndexOfAny(new[]{'*','?'})>=0 || path.StartsWith("<root>",StringComparison.OrdinalIgnoreCase) || path.StartsWith("<base>",StringComparison.OrdinalIgnoreCase))continue;
                var copy=(JObject)item.DeepClone(); copy["path"]=path.TrimEnd('/')+"/"+id.ToString(System.Globalization.CultureInfo.InvariantCulture); result.Add(copy);
            }
        }
        return result;
    }
}
}
