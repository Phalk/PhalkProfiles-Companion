using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace PlayniteCloudSaves {
public sealed class Candidate {
    public string Path {get;set;}
    public DateTime Time {get;set;}
    public bool Folder {get;set;}
    public string Reason {get;set;}
    public int Score {get;set;}
    public override string ToString()=>Time.ToLocalTime().ToString("HH:mm:ss")+" | "+Reason+" | "+Path;
}
public sealed class Detection : IDisposable {
    static readonly HashSet<string> IgnoredExtensions=new HashSet<string>(new[]{".tmp",".log",".etl",".lock",".dmp",".exe",".dll",".pdb",".png",".jpg",".webp"},StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> SaveExtensions=new HashSet<string>(new[]{".sav",".save",".srm",".sl2",".ess",".fos",".sfs",".sgd",".savegame",".ps4sav"},StringComparer.OrdinalIgnoreCase);
    static readonly Regex SaveName=new Regex(@"(^|[._ -])(save|savedata|savegame|autosave|quicksave|checkpoint|progress|slot\d*|profile)([._ -]|$)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly Regex SaveFolder=new Regex(@"\\(saves?|savedata|savegames?|checkpoints?)\\",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    readonly ConcurrentDictionary<string,Candidate> changes=new ConcurrentDictionary<string,Candidate>(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string,byte> problems=new ConcurrentDictionary<string,byte>();
    readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
    readonly string[] roots;
    readonly string[] excluded;
    readonly DateTime start=DateTime.UtcNow;
    readonly bool savesOnly;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    volatile bool overflow;
    volatile bool frozen;
    public Detection(IEnumerable<string> roots,IEnumerable<string> excluded=null,bool savesOnly=false) { this.roots=roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();this.excluded=(excluded??Enumerable.Empty<string>()).ToArray();this.savesOnly=savesOnly; }
    public static bool LooksLikeSave(string path) {
        var lower=path.Replace('/','\\').ToLowerInvariant();
        var name=System.IO.Path.GetFileName(lower);
        var ext=System.IO.Path.GetExtension(lower);
        if(lower.Contains("\\windows\\")||lower.Contains("\\$recycle.bin\\")||lower.Contains("\\node_modules\\")||lower.Contains("\\shadercache\\")||lower.Contains("\\cache\\")||lower.Contains("\\logs\\")||lower.Contains("\\crashreports\\"))return false;
        if(IgnoredExtensions.Contains(ext))return false;
        if(SaveExtensions.Contains(ext))return true;
        if(name.StartsWith("save")||name.StartsWith("autosave")||name.StartsWith("quicksave"))return true;
        if(SaveName.IsMatch(name))return true;
        return SaveFolder.IsMatch(lower);
    }
    public string Problems => string.Join("\n",problems.Keys.Take(12));
    public int Count=>changes.Count;
    public void Start() {
        foreach(var root in roots) {
            if(stop.IsCancellationRequested||frozen) break;
            try {
                var w=new FileSystemWatcher(root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size,InternalBufferSize=65536};
                w.Created+=(s,e)=>Add(e.FullPath,"Created"); w.Changed+=(s,e)=>Add(e.FullPath,"Modified");
                w.Renamed+=(s,e)=>Add(e.FullPath,"Renamed");
                w.Error+=(s,e)=>{overflow=true; problems.TryAdd("Partial coverage: "+root+" — "+e.GetException().Message,0);};
                lock(watchers){if(stop.IsCancellationRequested||frozen){w.Dispose();break;} watchers.Add(w);w.EnableRaisingEvents=true;}
            }catch(Exception ex){overflow=true;problems.TryAdd(root+": "+ex.Message,0);}
        }
    }
    void Add(string path,string reason,bool recovery=false,DateTime? time=null) {
        if(savesOnly&&!LooksLikeSave(path))return;
        if((frozen&&!recovery)||excluded.Any(root=>Util.Under(root,path)))return;
        if(stop.IsCancellationRequested || changes.Count>=50000) { if(changes.Count>=50000){overflow=true;problems.TryAdd("Event limit reached.",0);} return; }
        if(Directory.Exists(path))return;
        var lower=path.ToLowerInvariant();
        int score=0;
        if(lower.Contains("save")||lower.Contains("my games")||lower.Contains("userdata")||lower.Contains("profile")) score+=40;
        if(lower.Contains("cache")||lower.Contains("log")||lower.Contains("crash")||lower.Contains("temp")||lower.Contains("browser")) score-=60;
        if(lower.EndsWith(".tmp"))score-=20;
        changes[path]=new Candidate{Path=path,Time=time??DateTime.UtcNow,Reason=reason,Score=score};
    }
    public List<Candidate> Finish() {
        var end=DateTime.UtcNow;frozen=true;StopWatchers();
        // Recover changes by modification time when an OS watcher dropped events. Bound scan time.
        if(overflow&&!savesOnly) {
            var deadline=DateTime.UtcNow.AddSeconds(15);
            foreach(var root in roots) {
                if(DateTime.UtcNow>deadline||stop.IsCancellationRequested)break;
                try{foreach(var file in Util.Walk(root,p=>problems.TryAdd(p,0))){
                    if(DateTime.UtcNow>deadline||stop.IsCancellationRequested)break;
                    try{var modified=File.GetLastWriteTimeUtc(file);if(modified>=start&&modified<=end)Add(file,"Recovered by modification time",true,modified);}catch{}
                }}catch(Exception ex){problems.TryAdd(ex.Message,0);}
            }
        }
        Dispose();
        var items=changes.Values.Where(x=>File.Exists(x.Path)).ToList();
        foreach(var group in items.GroupBy(x=>System.IO.Path.GetDirectoryName(x.Path)).Where(g=>!savesOnly&&g.Count()>1&&!excluded.Any(root=>Util.Under(g.Key,root)))) {
            items.Add(new Candidate{Path=group.Key,Folder=true,Time=group.Max(x=>x.Time),Reason="Folder: "+group.Count()+" modified files",Score=group.Max(x=>x.Score)+15});
        }
        return items.OrderByDescending(x=>x.Score+(int)Math.Max(0,30-(end-x.Time).TotalSeconds/3)).ThenByDescending(x=>x.Time).Take(1000).ToList();
    }
    void StopWatchers(){lock(watchers){foreach(var w in watchers)w.Dispose();watchers.Clear();}}
    public void Dispose(){stop.Cancel();frozen=true;StopWatchers();}
}
}


