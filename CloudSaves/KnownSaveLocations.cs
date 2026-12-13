using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace PlayniteCloudSaves {
// Resolve only recognized Windows roots and existing paths. Suggestions never modify saves.
public static class KnownSaveLocations {
    public static List<Candidate> Find(JObject response, IDictionary<string,string> roots, string store) {
        var result = new List<Candidate>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deadline = DateTime.UtcNow.AddSeconds(3); int budget = 5000;
        var data = response["ludusavi"] as JObject; var entries = data == null ? null : data["paths"] as JArray;
        if(entries!=null) foreach(var item in entries) {
            if(DateTime.UtcNow>deadline||budget<=0||result.Count>=150)break;
            var obj=item as JObject; if(obj==null||!Applicable(obj,store))continue;
            Add((string)obj["path"], "Catálogo de saves", roots, result, seen, deadline, ref budget);
        }
        var emulator=response["emulator_paths"] as JArray;
        if(emulator!=null) foreach(var item in emulator) {
            if(DateTime.UtcNow>deadline||budget<=0||result.Count>=150)break;
            var obj=item as JObject; if(obj!=null&&Applicable(obj,null)) Add((string)obj["path"], "Manifesto de emuladores", roots, result, seen, deadline, ref budget);
        }
        var community=response["community_paths"] as JArray;
        if(community!=null)foreach(var item in community) {
            if(DateTime.UtcNow>deadline||budget<=0||result.Count>=150)break;
            if(item.Type==JTokenType.String)Add((string)item,"Comunidade (não verificado)",roots,result,seen,deadline,ref budget);
        }
        return result;
    }
    static bool Applicable(JObject obj,string store) {
        var tags=obj["tags"] as JArray;
        if(tags!=null&&tags.Count>0&&!tags.Any(x=>String.Equals((string)x,"save",StringComparison.OrdinalIgnoreCase)))return false;
        var when=obj["when"] as JArray;
        if(when==null||when.Count==0)return true;
        foreach(var condition in when.OfType<JObject>()) {
            string os=(string)condition["os"], source=(string)condition["store"];
            if(!String.IsNullOrEmpty(os)&&!String.Equals(os,"windows",StringComparison.OrdinalIgnoreCase))continue;
            if(!String.IsNullOrEmpty(store)&&!String.IsNullOrEmpty(source)&&!String.Equals(store,source,StringComparison.OrdinalIgnoreCase))continue;
            return true;
        }
        return false;
    }
    static void Add(string pattern,string reason,IDictionary<string,string> roots,List<Candidate> result,HashSet<string> seen,DateTime deadline,ref int budget) {
        if(String.IsNullOrWhiteSpace(pattern)||pattern.Length>1024||pattern.IndexOfAny(new[]{'\0','\r','\n','\\',':'})>=0)return;
        int end=pattern.IndexOf('>'); if(!pattern.StartsWith("<")||end<2||end+1>=pattern.Length||pattern[end+1]!='/')return;
        string root; if(!roots.TryGetValue(pattern.Substring(0,end+1),out root)||String.IsNullOrWhiteSpace(root)||!Path.IsPathRooted(root)||!Directory.Exists(root))return;
        string relative=pattern.Substring(end+2);
        foreach(var token in roots.Where(x=>x.Key!="<base>"&&x.Key!="<root>")) if(token.Key=="<storeUserId>" && !String.IsNullOrWhiteSpace(token.Value))relative=relative.Replace(token.Key,token.Value);
        if(relative.IndexOf('<')>=0||relative.IndexOf('>')>=0)return;
        var segments=relative.Split('/'); if(segments.Length==0||segments.Length>30||segments.Any(x=>String.IsNullOrWhiteSpace(x)||x=="."||x==".."||x.IndexOfAny(new[]{'\\',':'})>=0))return;
        try { Walk(Path.GetFullPath(root),segments,0,0,reason,result,seen,deadline,ref budget); } catch(IOException) { } catch(UnauthorizedAccessException) { } catch(ArgumentException) { } catch(NotSupportedException) { }
    }
    static void Walk(string current,string[] parts,int index,int depth,string reason,List<Candidate> result,HashSet<string> seen,DateTime deadline,ref int budget) {
        if(--budget<=0||result.Count>=150||DateTime.UtcNow>deadline||depth>8)return;
        if(index==parts.Length) {
            bool folder=Directory.Exists(current); if(!folder&&!File.Exists(current))return;
            if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return;
            if(seen.Add(current))result.Add(new Candidate{Path=current,Folder=folder,Time=folder?Directory.GetLastWriteTimeUtc(current):File.GetLastWriteTimeUtc(current),Reason=reason,Score=80});
            else { var existing=result.FirstOrDefault(x=>String.Equals(x.Path,current,StringComparison.OrdinalIgnoreCase)); if(existing!=null&&existing.Reason.IndexOf(reason,StringComparison.Ordinal)<0)existing.Reason+=" + "+reason; }
            return;
        }
        if(!Directory.Exists(current)||(File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return;
        string part=parts[index];
        if(part=="**") {
            Walk(current,parts,index+1,depth,reason,result,seen,deadline,ref budget);
            foreach(var dir in Directory.EnumerateDirectories(current)) { if(budget<=0||DateTime.UtcNow>deadline||result.Count>=150)break; try { Walk(dir,parts,index,depth+1,reason,result,seen,deadline,ref budget); } catch(IOException) { } catch(UnauthorizedAccessException) { } }
        } else if(part.IndexOfAny(new[]{'*','?'})>=0) {
            if(index==parts.Length-1 && parts.Length>1) {
                var matches=Directory.EnumerateFileSystemEntries(current,part).Take(21).ToList();
                if(matches.Count>20 && matches.All(File.Exists)) {
                    string folderReason=reason+" — pasta com arquivos correspondentes (pode incluir outros arquivos)";
                    if(seen.Add(current))result.Add(new Candidate{Path=current,Folder=true,Time=Directory.GetLastWriteTimeUtc(current),Reason=folderReason,Score=80});
                    else { var existing=result.FirstOrDefault(x=>String.Equals(x.Path,current,StringComparison.OrdinalIgnoreCase)); if(existing!=null&&existing.Reason.IndexOf(reason,StringComparison.Ordinal)<0)existing.Reason+=" + "+folderReason; }
                    return;
                }
                foreach(var path in matches) { if(budget<=0||DateTime.UtcNow>deadline||result.Count>=150)break; try { Walk(path,parts,index+1,depth,reason,result,seen,deadline,ref budget); } catch(IOException) { } catch(UnauthorizedAccessException) { } }
                return;
            }
            foreach(var path in Directory.EnumerateFileSystemEntries(current,part)) { if(budget<=0||DateTime.UtcNow>deadline||result.Count>=150)break; try { Walk(path,parts,index+1,depth,reason,result,seen,deadline,ref budget); } catch(IOException) { } catch(UnauthorizedAccessException) { } }
        } else Walk(Path.Combine(current,part),parts,index+1,depth,reason,result,seen,deadline,ref budget);
    }
}
}
