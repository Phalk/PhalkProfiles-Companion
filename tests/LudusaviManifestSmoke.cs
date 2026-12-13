using System;
using System.IO;
using System.Net;
using System.Linq;
using Newtonsoft.Json.Linq;
using PlayniteCloudSaves;
class LudusaviManifestSmoke {
 static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
 static void Main() {
  ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
  var yaml="---\nGame:\n  files:\n    '<winAppData>/Game/Saves':\n      tags: [save]\n      when:\n        - os: windows\n  steam:\n    id: 123\nAlias:\n  alias: Game\n";
  var catalog=LudusaviManifests.Parse(new StringReader(yaml));
  Check((string)catalog["games"]["Game"]["paths"][0]["path"]=="<winAppData>/Game/Saves","path conversion");
  Check((string)catalog["games"]["Game"]["paths"][0]["when"][0]["os"]=="windows","conditions lost");
  Check(SaveLocationCatalog.Exact(catalog,"Alias")["ludusavi"]["paths"].HasValues,"alias broken");
  var pirate=LudusaviManifests.Parse(new StringReader("---\nEMU:\n  files:\n    '<winAppData>/GSE Saves': {}\n    '<root>/**/TENOKE': {}\n    'C:/Games/**/TENOKE': {}\n"));
  var scoped=LudusaviManifests.ScopedEmulatorPaths(pirate,"123"); Check(scoped.Count==1 && (string)scoped[0]["path"]=="<winAppData>/GSE Saves/123","unscoped emulator path");
  Check(LudusaviManifests.ScopedEmulatorPaths(pirate,"not-an-id").Count==0,"unidentified game included shared paths");
  string root=Path.Combine(Path.GetTempPath(),"phalk-manifest-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(root,"GSE Saves","123"));
  try { var response=new JObject { ["emulator_paths"]=scoped }; var roots=new System.Collections.Generic.Dictionary<string,string> { {"<winAppData>",root} }; Check(KnownSaveLocations.Find(response,roots,null).Single().Path.EndsWith("123"),"matching emulator save missing"); } finally { Directory.Delete(root,true); }
  using(var web=new WebClient()) using(var data=new StringReader(web.DownloadString("https://raw.githubusercontent.com/mtkennerly/ludusavi-manifest/master/data/manifest.yaml"))) { var real=LudusaviManifests.Parse(data); Check(((JObject)real["games"]).Count>1000,"official manifest parse incomplete"); }
  using(var web=new WebClient()) using(var data=new StringReader(web.DownloadString("https://raw.githubusercontent.com/DogancanYr/ludusavi-piracy-manifest/refs/heads/main/Piracy-manifest.yaml"))) { var real=LudusaviManifests.Parse(data); Check(((JObject)real["games"]).Count>5,"extra manifest parse incomplete"); }
  Console.WriteLine("Official and extra manifests, aliases, filters and scoped emulator paths passed.");
 }
}
namespace PlayniteCloudSaves { public sealed class Candidate { public string Path; public bool Folder; public System.DateTime Time; public string Reason; public int Score; } }
