using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using PlayniteCloudSaves;
class KnownSaveLocationsSmoke {
    static void Check(bool value,string text) { if(!value)throw new Exception(text); }
    static void Main() {
        string root=Path.Combine(Path.GetTempPath(),"known-save-test-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try {
            var catalog=JObject.Parse(@"{'games':{'The Witcher 3: Wild Hunt':{'gog':{'id':1495134320},'paths':[{'path':'<winDocuments>/Game/Saves/*.sav'}]},'An Alias':{'alias':'The Witcher 3: Wild Hunt'}}}");
            Check(SaveLocationCatalog.Exact(catalog,"The Witcher 3: Wild Hunt - Game of the Year Edition")==null,"edition incorrectly treated as exact");
            var similar=SaveLocationCatalog.Similar(catalog,"The Witcher 3: Wild Hunt - Game of the Year Edition","gog","1495134320");
            Check(similar.Count>0 && similar[0]=="The Witcher 3: Wild Hunt","expected similar title not suggested first");
            Check(SaveLocationCatalog.Similar(catalog,"Totally unrelated title",null,null).Count==0,"unrelated game was suggested");
            Check(SaveLocationCatalog.Exact(catalog,"An Alias")["ludusavi"]["paths"].HasValues,"exact alias failed");
            string game=Path.Combine(root,"Game"), saves=Path.Combine(game,"Saves"); Directory.CreateDirectory(saves);
            File.WriteAllText(Path.Combine(saves,"slot1.sav"),"a"); File.WriteAllText(Path.Combine(saves,"slot2.txt"),"b");
            Directory.CreateDirectory(Path.Combine(saves,"nested")); File.WriteAllText(Path.Combine(saves,"nested","slot3.sav"),"c");
            string many=Path.Combine(game,"Many"); Directory.CreateDirectory(many); for(int i=0;i<25;i++)File.WriteAllText(Path.Combine(many,i+".png"),"x");
            var data=JObject.Parse(@"{'ludusavi':{'paths':[
                {'path':'<winDocuments>/Game/Saves/*.sav','when':[{'os':'windows','store':'steam'}]},
                {'path':'<winDocuments>/Game/Saves/**/*.sav','when':[{'os':'windows'}]}, {'path':'<winDocuments>/Game/Many/*.png'},
                {'path':'<winDocuments>/Game/Saves','when':[{'os':'linux'}]},
                {'path':'<winDocuments>/Game/Saves','when':[{'os':'windows','store':'gog'}]},
                {'path':'<winDocuments>/../outside'}, {'path':'<unknown>/secret'},
                {'path':'<winDocuments>/Game/Saves/slot2.txt','tags':['config']}
            ]},'community_paths':['<winDocuments>/Game/Saves/*.sav','<winDocuments>/Game/Saves/slot2.txt']}");
            var roots=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"<winDocuments>",root}};
            var found=KnownSaveLocations.Find(data,roots,"steam");
            Check(found.Count==4,"wrong results");
            var first=found.Single(x=>x.Path.EndsWith("slot1.sav"));
            Check(first.Reason.Contains("Catálogo de saves")&&first.Reason.Contains("Comunidade"),"sources not retained");
            Check(found.Single(x=>x.Path.EndsWith("slot2.txt")).Reason.StartsWith("Comunidade"),"community source lost");
            Check(found.Any(x=>x.Path.EndsWith("slot3.sav")),"recursive wildcard not expanded");
            Check(found.Count(x=>x.Folder)==1 && found.Single(x=>x.Folder).Path==many && found.Single(x=>x.Folder).Reason.Contains("outros arquivos"),"large wildcard was not safely grouped");
            Console.WriteLine("Known locations, glob expansion, filters, source attribution and traversal checks passed.");
        } finally { Directory.Delete(root,true); }
    }
}
