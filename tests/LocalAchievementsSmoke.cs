using System; using System.IO; using System.Collections.Generic; using PhalkProfilesStandalone;
using System.Linq;
class TestLocal {
 static void Check(bool x, string m) { if(!x) throw new Exception(m); }
 static void Main() {
  string d=Path.Combine(Path.GetTempPath(),"phalk-local-ach-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(d);
  try {
   string meta=Path.Combine(d,"defs.json"), progress=Path.Combine(d,"achievements.json");
   File.WriteAllText(meta,"[{\"name\":\"first\",\"displayName\":{\"english\":\"First win\"},\"description\":{\"english\":\"Win\"}},{\"name\":\"second\",\"displayName\":\"Second win\"}]");
   File.WriteAllText(progress,"{\"first\":{\"earned\":true,\"earned_time\":1700000000},\"second\":{\"earned\":false},\"unknown\":{\"earned\":true}}");
   var c=new LocalAchievementConfig();c.Games["game"]=new LocalAchievementGame{StateFile=progress,DefinitionsFile=meta};var p=new Dictionary<string,object>();
   Check(LocalAchievements.AddToPayload(c,"game",p)==1,"Goldberg result");var entries=(List<object>)p["achievements"];var first=(Dictionary<string,object>)entries[0];Check((string)first["name"]=="First win" && first.ContainsKey("unlockTimeUtc"),"metadata/time");
   var view=LocalAchievements.ReadView(c.Games["game"]); Check(view.Items.Count==3,"local view missing definitions or unknown IDs");
   Check(view.Items.Single(x=>x.Id=="first").Unlocked==true && view.Items.Single(x=>x.Id=="first").UnlockTimeUtc.HasValue,"unlocked state or date missing");
   Check(view.Items.Single(x=>x.Id=="second").Unlocked==false,"explicit locked state missing");
   Check(view.Items.Single(x=>x.Id=="unknown").Unlocked==true && !view.Items.Single(x=>x.Id=="unknown").HasDefinition,"unknown unlocked ID missing");
   var missing=LocalAchievements.ReadView(new LocalAchievementGame{StateFile=Path.Combine(d,"missing.json"),DefinitionsFile=meta}); Check(missing.Items.All(x=>x.Unlocked==null) && missing.ProgressFiles.Count==0,"missing progress was misreported as locked");
   progress=Path.Combine(d,"achievements.ini");File.WriteAllText(progress,"[first]\nAchieved=1\nUnlockTime=1700000000\n[second]\nAchieved=0\n");c.Games["game"].StateFile=progress;p.Clear();Check(LocalAchievements.AddToPayload(c,"game",p)==1,"CODEX result");
   File.WriteAllText(progress,"[first]\nState=01000000\nTime=00f15365\n");p.Clear();Check(LocalAchievements.AddToPayload(c,"game",p)==1,"RLD result");
   c.Enabled=false;p.Clear();Check(LocalAchievements.AddToPayload(c,"game",p)==0 && p.Count==0,"disabled");Console.WriteLine("Local achievement JSON, INI, RLD, names, timestamps and disabled setting passed.");
  } finally { Directory.Delete(d,true); }
 }
}
