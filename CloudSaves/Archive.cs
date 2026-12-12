using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace PlayniteCloudSaves {
public sealed class RestoreFile {public FileRecord Record; public string Destination; public string Staged; public bool Existed; public string Original; public string Root; public string Relative;}
public static class Archive {
    static string LegacyZipName(FileRecord record)=>"files/"+record.Entry+"/"+record.Relative.Replace('\\','/');
    static string ZipName(FileRecord record,SaveEntry entry){
        if(entry.Folder)return LegacyZipName(record);
        var name=Path.GetFileName((entry.Relative??"").Replace('/','\\'));
        if(string.IsNullOrWhiteSpace(name)||name=="."||name=="..")name="save.bin";
        return "files/"+record.Entry+"/"+name;
    }
    static void Retry(Action action) {
        for(int i=0;;i++)try{action();return;}catch(IOException) when(i<4){Thread.Sleep(400*(i+1));}
    }
    static void CopyStable(string source,string destination) {
        Retry(()=>{
            var before=new FileInfo(source); var size=before.Length;var time=before.LastWriteTimeUtc;
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=File.Create(destination))input.CopyTo(output);
            var after=new FileInfo(source);
            if(size!=after.Length||time!=after.LastWriteTimeUtc)throw new IOException("File is still being written: "+source);
        });
    }
    public static Manifest Create(Profile profile,Func<SaveEntry,string> resolve,string output) {
        var m=new Manifest{Profile=Util.Clone(profile)};
        var temp=output+".work";Directory.CreateDirectory(temp);
        try{
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var zip=ZipFile.Open(output+".tmp",ZipArchiveMode.Create)){
                foreach(var entry in profile.Entries){
                    var path=resolve(entry);
                    var files=entry.Folder?Util.Walk(path):new[]{path};
                    foreach(var file in files){
                        if(!seen.Add(Util.Full(file)))continue;
                        var relative=entry.Folder?Util.Rel(path,file):"";
                        if(entry.Folder)Util.Safe(path,relative);
                        var record=new FileRecord{Entry=entry.Id,Relative=relative};
                        var staged=Path.Combine(temp,Guid.NewGuid().ToString("N"));
                        CopyStable(file,staged);
                        using(var input=File.OpenRead(staged)){record.Size=input.Length;record.Hash=Util.Hash(input);}
                        zip.CreateEntryFromFile(staged,ZipName(record,entry),CompressionLevel.Optimal);
                        File.Delete(staged);m.Files.Add(record);
                    }
                }
                if(m.Files.Count==0)throw new IOException("No files found; empty backup rejected.");
                m.Fingerprint=Fingerprint(m);
                using(var writer=new StreamWriter(zip.CreateEntry("manifest.json").Open()))writer.Write(Util.Json(m));
            }
            File.Move(output+".tmp",output);return m;
        }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);if(File.Exists(output+".tmp"))File.Delete(output+".tmp");}
    }
    public static string Fingerprint(Manifest m){
        var content=new {
            Entries=m.Profile.Entries.OrderBy(e=>e.Id,StringComparer.Ordinal).Select(e=>new{e.Id,e.Root,e.Relative,e.Folder}),
            Files=m.Files.OrderBy(f=>f.Entry,StringComparer.Ordinal).ThenBy(f=>f.Relative,StringComparer.Ordinal).Select(f=>new{f.Entry,f.Relative,f.Hash,f.Size})
        };
        using(var ms=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Util.Json(content))))return Util.Hash(ms);
    }

    public static Manifest ReadManifest(string archive) {
        using(var zip=ZipFile.OpenRead(archive))
        using(var reader=new StreamReader(zip.GetEntry("manifest.json").Open()))return Newtonsoft.Json.JsonConvert.DeserializeObject<Manifest>(reader.ReadToEnd());
    }
    public static bool HasLegacySingleFileEntries(string archive,Manifest manifest) {
        using(var zip=ZipFile.OpenRead(archive))foreach(var record in manifest.Files){
            var entry=manifest.Profile.Entries.Single(e=>e.Id==record.Entry);
            if(!entry.Folder && record.Relative=="" && zip.GetEntry(LegacyZipName(record))!=null)return true;
        }
        return false;
    }
    public static void UpgradeLegacySingleFiles(string archive,Manifest manifest) {
        if(!HasLegacySingleFileEntries(archive,manifest))return;
        string temp=archive+"."+Guid.NewGuid().ToString("N")+".upgrade";
        try {
            using(var input=ZipFile.OpenRead(archive))using(var output=ZipFile.Open(temp,ZipArchiveMode.Create)) {
                if(input.Entries.Count!=manifest.Files.Count+1)throw new IOException("Backup contém arquivos inesperados.");
                foreach(var record in manifest.Files) {
                    var entry=manifest.Profile.Entries.Single(e=>e.Id==record.Entry);
                    var oldName=LegacyZipName(record); var newName=ZipName(record,entry);
                    var source=input.GetEntry(newName)??input.GetEntry(oldName);
                    if(source==null||source.Length!=record.Size)throw new IOException("Arquivo de backup inválido.");
                    using(var reader=source.Open())using(var writer=output.CreateEntry(newName,CompressionLevel.Optimal).Open())reader.CopyTo(writer);
                }
                var metadata=input.GetEntry("manifest.json"); if(metadata==null)throw new IOException("Manifesto de backup ausente.");
                using(var reader=metadata.Open())using(var writer=output.CreateEntry("manifest.json",CompressionLevel.Optimal).Open())reader.CopyTo(writer);
            }
            File.Replace(temp,archive,null);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
    public static List<RestoreFile> Prepare(string archive,Manifest expected,Func<SaveEntry,string> resolve,string staging) {
        Directory.CreateDirectory(staging);
        var list=new List<RestoreFile>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var m=ReadManifest(archive);
        if(m.Version!=expected.Version||m.Profile.History!=expected.Profile.History||m.Fingerprint!=expected.Fingerprint||m.Fingerprint!=Fingerprint(m))throw new IOException("Manifest mismatch.");
        using(var zip=ZipFile.OpenRead(archive)){
            if(zip.Entries.Count!=m.Files.Count+1)throw new IOException("Archive contains unexpected or missing entries.");
            foreach(var f in m.Files){
                if(!Guid.TryParseExact(f.Entry,"N",out _))throw new IOException("Invalid identifier.");
                var e=m.Profile.Entries.Single(x=>x.Id==f.Entry);
                var basePath=resolve(e);
                if(!e.Folder&&f.Relative!="")throw new IOException("Invalid file path.");
                var dest=e.Folder?Util.Safe(basePath,f.Relative):basePath;
                if(!seen.Add(dest)||Directory.Exists(dest))throw new IOException("Duplicate or invalid destination: "+dest);
                var name=ZipName(f,e); var oldName=LegacyZipName(f);
                var z=zip.GetEntry(name)??(!e.Folder?zip.GetEntry(oldName):null);
                if(z==null || zip.Entries.Count(x=>x.FullName==z.FullName)!=1)throw new IOException("Arquivo do backup não encontrado ou duplicado.");
                if(z.Length!=f.Size)throw new IOException("Invalid size.");
                var tmp=Path.Combine(staging,list.Count.ToString());
                using(var input=z.Open())using(var output=File.Create(tmp))input.CopyTo(output);
                using(var input=File.OpenRead(tmp))if(Util.Hash(input)!=f.Hash)throw new IOException("Invalid hash: "+f.Relative);
                list.Add(new RestoreFile{Record=f,Destination=dest,Staged=tmp,Existed=File.Exists(dest),Root=e.Folder?basePath:Path.GetDirectoryName(basePath),Relative=e.Folder?f.Relative:Path.GetFileName(basePath)});
            }
        }return list;
    }
    public static void Restore(List<RestoreFile> files,string safety,Action<int> testHook=null) {
        Directory.CreateDirectory(safety);
        var touched=new List<RestoreFile>();
        try {
            foreach(var f in files){
                Util.Safe(f.Root,f.Relative);
                f.Existed=File.Exists(f.Destination);
                if(f.Existed){f.Original=Path.Combine(safety,Guid.NewGuid().ToString("N"));CopyStable(f.Destination,f.Original);}
            }
            Util.Write(Path.Combine(safety,"destinations.json"),files.Select(f=>new{f.Destination,f.Existed,f.Original}).ToArray());
            foreach(var f in files){
                testHook?.Invoke(touched.Count);
                Util.Safe(f.Root,f.Relative);
                Directory.CreateDirectory(Path.GetDirectoryName(f.Destination));
                var tmp=f.Destination+"."+Guid.NewGuid().ToString("N")+".restore";
                try{
                    File.Copy(f.Staged,tmp);
                    touched.Add(f);
                    if(File.Exists(f.Destination))File.Replace(tmp,f.Destination,null);else File.Move(tmp,f.Destination);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
        }catch(Exception ex){
            var errors=new List<string>();
            foreach(var f in touched.AsEnumerable().Reverse()){
                try{if(f.Existed)File.Copy(f.Original,f.Destination,true);else if(File.Exists(f.Destination))File.Delete(f.Destination);}
                catch(Exception rollback){errors.Add(f.Destination+": "+rollback.Message);}
            }
            throw new IOException("Restore failed. "+(errors.Count==0?"Rollback completed.":"Partial rollback: "+string.Join("; ",errors))+" Backup: "+safety+"\n"+ex.Message,ex);
        }
    }
}
}




