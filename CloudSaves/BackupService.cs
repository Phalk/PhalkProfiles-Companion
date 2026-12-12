using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PlayniteCloudSaves {
public sealed class BackupService {
    readonly string dir;
    volatile ICloudStorage storage;
    volatile int maxVersions;
    readonly SemaphoreSlim gate=new SemaphoreSlim(1);
    readonly Func<string,bool> isDiscarded;
    public BackupService(string dir,ICloudStorage storage,int maxVersions=5,Func<string,bool> isDiscarded=null){this.dir=dir;this.storage=storage;this.isDiscarded=isDiscarded??(_=>false);MaxVersions=maxVersions;Directory.CreateDirectory(PendingDir);}
    public int MaxVersions {get=>maxVersions;set=>maxVersions=NormalizeLimit(value);}
    public static int NormalizeLimit(int value)=>value==0||value==5||value==10||value==20?value:5;
    public ICloudStorage Storage=>storage;
    public async Task ChangeStorage(Func<Task<ICloudStorage>> change){
        await gate.WaitAsync();try{storage=await change();}finally{gate.Release();}
    }
    public string PendingDir=>Path.Combine(dir,"pending");
    public int PendingCount=>Directory.GetFiles(PendingDir,"*.zip").Length;
    public async Task DiscardHistory(string history,Action disable) {
        await gate.WaitAsync().ConfigureAwait(false);
        try {
            disable();
            foreach(var path in Directory.GetFiles(PendingDir,"*.zip")) {
                var manifest=Archive.ReadManifest(path);
                if(manifest?.Profile?.History==history)File.Delete(path);
            }
        } finally { gate.Release(); }
    }
    public async Task<string> Backup(Profile profile,Func<SaveEntry,string> resolve){
        await gate.WaitAsync().ConfigureAwait(false);
        try{
            if(isDiscarded(profile.History))throw new IOException("O backup deste jogo foi removido.");
            foreach(var entry in profile.Entries){
                var source=resolve(entry);
                if(entry.Folder&&Util.Under(source,PendingDir))throw new IOException("The save folder includes the backup queue. Select a more specific folder.");
                if(storage is LocalStorage local&&local.Connected&&(Util.Under(local.Root,source)||(entry.Folder&&Util.Under(source,local.Root))))throw new IOException("The local backup folder cannot contain or be inside the save paths.");
            }
            var path=Path.Combine(PendingDir,Guid.NewGuid().ToString("N")+".zip");
            var m=await Task.Run(()=>Archive.Create(profile,resolve,path)).ConfigureAwait(false);
            try{
                var duplicate=Directory.GetFiles(PendingDir,"*.zip").Where(x=>x!=path).Select(x=>new{Path=x,Manifest=Archive.ReadManifest(x)}).Where(x=>x.Manifest.Profile.History==profile.History).OrderByDescending(x=>x.Manifest.Created).FirstOrDefault();
                if(duplicate!=null&&duplicate.Manifest.Fingerprint==m.Fingerprint){File.Delete(path);path=duplicate.Path;}
                if(!storage.Connected)return "Pending upload — configure a backup destination.";
                await FlushInternal().ConfigureAwait(false);
                return File.Exists(path)?"Pending upload":"Saved to "+storage.Name+" (or the same content already exists).";
            }catch(CloudSpaceException){throw;}
            catch(Exception ex){return "Pending upload: "+ex.Message;}
        }finally{gate.Release();}
    }
    async Task FlushInternal(){
        var pending=Directory.GetFiles(PendingDir,"*.zip").Select(x=>new{Path=x,M=Archive.ReadManifest(x)}).OrderBy(x=>x.M.Created).ToList();
        foreach(var item in pending){
            var history=item.M.Profile.History;
            if(isDiscarded(history)){File.Delete(item.Path);continue;}
            await Task.Run(()=>Archive.UpgradeLegacySingleFiles(item.Path,item.M)).ConfigureAwait(false);
            var existing=Ordered(await storage.List(history).ConfigureAwait(false),history);
            if(!existing.Any(v=>v.Version==item.M.Version&&v.Fingerprint==item.M.Fingerprint&&v.ArchiveLayoutVersion>=2)&&!(existing.FirstOrDefault()?.Fingerprint==item.M.Fingerprint&&existing.FirstOrDefault()?.ArchiveLayoutVersion>=2)){
                await storage.Upload(item.Path,item.M).ConfigureAwait(false);
                existing=Ordered(await storage.List(history).ConfigureAwait(false),history);
                if(!existing.Any(v=>v.Version==item.M.Version&&v.Fingerprint==item.M.Fingerprint&&v.ArchiveLayoutVersion>=2))
                    throw new IOException("Uploaded backup could not be confirmed; keeping the local copy.");
            }
            var limit=MaxVersions;
            if(limit>0){
                // Only complete, confirmed versions from this history count toward retention.
                // Keep the local archive queued until cleanup succeeds, so it can be retried.
                foreach(var old in existing.Skip(limit).Reverse())
                    await storage.DeleteVersion(old).ConfigureAwait(false);
            }
            File.Delete(item.Path);
        }
    }
    static List<RemoteVersion> Ordered(IEnumerable<RemoteVersion> versions,string history)=>versions.Where(v=>v.History==history)
        .OrderByDescending(v=>v.Created).ThenByDescending(v=>v.Version,StringComparer.Ordinal).ThenByDescending(v=>v.Id,StringComparer.Ordinal).ToList();
    public async Task Flush(){
        if(!storage.Connected)return;
        if(!await gate.WaitAsync(0).ConfigureAwait(false))return;
        try{await FlushInternal().ConfigureAwait(false);}finally{gate.Release();}
    }
}
}




