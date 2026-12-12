using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Playnite.SDK.Models;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace PlayniteCloudSaves {
public sealed class SaveEntry {
    public string Id {get;set;} = Guid.NewGuid().ToString("N");
    public string Root {get;set;}
    public string Relative {get;set;}
    public bool Folder {get;set;}
    public override string ToString() => "{" + Root + "} " + Relative + (Folder ? " [folder]" : " [file]");
}
public sealed class Profile {
    public string History {get;set;} = Guid.NewGuid().ToString("N");
    public string Name {get;set;}
    public bool Auto {get;set;}
    public List<SaveEntry> Entries {get;set;} = new List<SaveEntry>();
}
public sealed class FileRecord {
    public string Entry {get;set;}
    public string Relative {get;set;}
    public string Hash {get;set;}
    public long Size {get;set;}
}
public sealed class Manifest {
    public string Version {get;set;} = Guid.NewGuid().ToString("N");
    public DateTime Created {get;set;} = DateTime.UtcNow;
    public Profile Profile {get;set;}
    public List<FileRecord> Files {get;set;} = new List<FileRecord>();
    public string Fingerprint {get;set;}
}
public sealed class State {
    public StorageKind Storage {get;set;} = StorageKind.Unconfigured;
    public string LocalFolder {get;set;}
    public Dictionary<string,Profile> Profiles {get;set;} = new Dictionary<string,Profile>();
    public Dictionary<string,string> Mappings {get;set;} = new Dictionary<string,string>();
    public bool Auto {get;set;} = true;
    public bool AutoDetect {get;set;} = true;
    public int MaxVersions {get;set;} = 5;
    public List<string> ExtraRoots {get;set;} = new List<string>();
    public HashSet<string> ExcludedGames {get;set;} = new HashSet<string>();
    public HashSet<string> DiscardedHistories {get;set;} = new HashSet<string>();
    public bool IsBackupExcluded(Guid gameId)=>ExcludedGames?.Contains(gameId.ToString())==true;
    public bool HasSavePaths(Guid gameId)=>Profiles.TryGetValue(gameId.ToString(),out var profile)&&profile.Entries.Count>0;
    public bool NeedsAutomaticDetection(Guid gameId)=>AutoDetect&&!IsBackupExcluded(gameId)&&!HasSavePaths(gameId);
    public bool ExcludeGame(Guid gameId){
        if(HasSavePaths(gameId))return false;
        if(ExcludedGames==null)ExcludedGames=new HashSet<string>();
        ExcludedGames.Add(gameId.ToString());return true;
    }
    public void EnableGame(Guid gameId)=>ExcludedGames?.Remove(gameId.ToString());
    public void StoreProfile(Guid gameId,Profile profile){
        Profiles[gameId.ToString()]=profile;
        if(profile.Entries.Count>0)EnableGame(gameId);
    }
}
public static class Util {
    public static string Json(object x) => JsonConvert.SerializeObject(x, Formatting.Indented);
    public static T Read<T>(string path) => JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
    public static T Clone<T>(T value) => JsonConvert.DeserializeObject<T>(Json(value));
    public static void Write(string path, object value) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, Json(value), new UTF8Encoding(false));
        if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
    }
    public static string Hash(Stream stream) { using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant(); }
    public static string Full(string p) => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar) + (Path.GetPathRoot(Path.GetFullPath(p)).TrimEnd('\\') == Path.GetFullPath(p).TrimEnd('\\') ? "\\" : "");
    public static bool Under(string root,string path) {
        root=Full(root); path=Full(path);
        return path.Equals(root,StringComparison.OrdinalIgnoreCase) || path.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    static bool InvalidPart(string x) {
        if(x.Length==0||x==".."||x=="."||x.EndsWith(" ")||x.EndsWith(".")||x.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return true;
        var stem=x.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return new[]{"CON","PRN","AUX","NUL","CONIN$","CONOUT$"}.Contains(stem)||
            ((stem.StartsWith("COM")||stem.StartsWith("LPT"))&&stem.Length==4&&"123456789¹²³".Contains(stem[3]));
    }
    public static string Safe(string root,string relative) {
        if(relative==null || Path.IsPathRooted(relative) || (relative.Length>0 && relative.Split('\\','/').Any(InvalidPart))) throw new IOException("Invalid relative path: "+relative);
        var path=Full(Path.Combine(root,relative));
        if(!Under(root,path)) throw new IOException("Path outside the root folder.");
        // Reject junctions/symlinks from the authorized root downward, including the root.
        var cursor=path;
        while(Under(root,cursor)) {
            if((File.Exists(cursor)||Directory.Exists(cursor)) && (File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0) throw new IOException("Link/reparse point not allowed: "+cursor);
            if(string.Equals(Full(root),cursor,StringComparison.OrdinalIgnoreCase)) break;
            cursor=Path.GetDirectoryName(cursor);
            if(cursor==null) break;
        }
        return path;
    }
    public static IEnumerable<string> Walk(string root, Action<string> problem=null) {
        var stack=new Stack<string>(); stack.Push(root);
        while(stack.Count>0) {
            var dir=stack.Pop(); string[] files,dirs;
            try {
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException("Link/reparse point not allowed: "+dir);
                files=Directory.GetFiles(dir); dirs=Directory.GetDirectories(dir);
            } catch(Exception e) { if(problem==null) throw; problem(dir+": "+e.Message); continue; }
            foreach(var f in files) {
                if((File.GetAttributes(f)&FileAttributes.ReparsePoint)==0) yield return f; else { if(problem==null)throw new IOException("Link/reparse point not allowed: "+f);problem(f+": link/reparse point skipped."); }
            }
            foreach(var d in dirs) stack.Push(d);
        }
    }
    public static string Rel(string root,string path) => Full(path).Substring(Full(root).TrimEnd('\\').Length).TrimStart('\\');
}
public sealed class Roots {
    readonly State state;
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
    static string Known(string id) {
        var g=Guid.Parse(id); IntPtr p; if(SHGetKnownFolderPath(ref g,0,IntPtr.Zero,out p)!=0) return null;
        try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);}
    }
    public Roots(State state){this.state=state;}
    public Dictionary<string,string> Builtin(Game game) {
        var r=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            ["Documents"]=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ["SavedGames"]=Known("4c5c32ff-bb9d-43b0-bf7d-df5a7e9b6a62"),
            ["LocalLow"]=Known("a520a1a4-1780-4ff6-bd18-167343c5af16"),
            ["LocalAppData"]=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ["RoamingAppData"]=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ["ProgramData"]=Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            ["InstallDir"]=game?.InstallDirectory
        };
        try {
            var steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
            if(!string.IsNullOrEmpty(steam)){
                var ud=Path.Combine(steam,"userdata");
                if(Directory.Exists(ud)) {
                    foreach(var dir in Directory.GetDirectories(ud)) if(Path.GetFileName(dir).All(char.IsDigit)) r["SteamAccount:"+Path.GetFileName(dir)]=dir;
                }
            }
        }catch{}
        return r.Where(x=>!string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x=>x.Key,x=>Util.Full(x.Value),StringComparer.OrdinalIgnoreCase);
    }
    public IEnumerable<string> WatchRoots(Game game) => Builtin(game).Values.Concat(state.ExtraRoots).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
    public SaveEntry Make(Game game,string path,bool folder) {
        path=Util.Full(path);
        var candidates=Builtin(game).Keys.Concat(state.Mappings.Keys.Where(k=>k.StartsWith("Custom:"))).Concat(state.Mappings.Keys.Where(k=>game!=null&&k.StartsWith(game.Id+"|")).Select(k=>k.Substring(k.IndexOf("|")+1))).Distinct().Select(k=>new KeyValuePair<string,string>(k,ResolveRoot(game,k))).Where(x=>x.Value!=null&&Util.Under(x.Value,path)).OrderByDescending(x=>x.Value.Length).ToList();
        if(candidates.Count>0) return new SaveEntry{Root=candidates[0].Key,Relative=Util.Rel(candidates[0].Value,path),Folder=folder};
        var key="Custom:"+Guid.NewGuid().ToString("N");
        var root=folder?path:Path.GetDirectoryName(path);
        SetMapping(game,key,root);
        return new SaveEntry{Root=key,Relative=Util.Rel(root,path),Folder=folder};
    }
    public void SetMapping(Game game,string key,string path) { state.Mappings[key.StartsWith("Custom:")||game==null?key:game.Id+"|"+key]=Util.Full(path); }
    public string ResolveRoot(Game game,string key) {
        if(game!=null&&state.Mappings.TryGetValue(game.Id+"|"+key,out var local))return local;
        if(key.StartsWith("Custom:")&&state.Mappings.TryGetValue(key,out var mapped)) return mapped;
        var all=Builtin(game);
        if(all.TryGetValue(key,out var p)) return p;
        return null;
    }
    public string Resolve(Game game,SaveEntry entry) {
        var root=ResolveRoot(game,entry.Root);
        if(string.IsNullOrEmpty(root)) throw new IOException("Mapping required: "+entry.Root);
        return Util.Safe(root,entry.Relative);
    }
}
}





