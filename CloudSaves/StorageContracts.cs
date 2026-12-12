using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace PlayniteCloudSaves {
public sealed class RemoteVersion {
    public string Id, History, Version, Game, Fingerprint;
    public int ArchiveLayoutVersion;
    public DateTime Created;
    public override string ToString()=>Created.ToLocalTime().ToString("g")+"   ·   "+Game;
}
public sealed class ProtectedStore {
    readonly string dir;
    public ProtectedStore(string dir){this.dir=dir;Directory.CreateDirectory(dir);}
    string PathFor<T>(string key){
        using(var ms=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(typeof(T).FullName+":"+key)))
            return Path.Combine(dir,Util.Hash(ms)+".dat");
    }
    public Task StoreAsync<T>(string key,T value){
        var path=PathFor<T>(key);
        var data=ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value)),null,DataProtectionScope.CurrentUser);
        var tmp=path+".tmp";File.WriteAllBytes(tmp,data);
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        return Task.CompletedTask;
    }
    public Task<T> GetAsync<T>(string key){
        var path=PathFor<T>(key);
        if(!File.Exists(path))return Task.FromResult(default(T));
        var json=System.Text.Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser));
        return Task.FromResult(JsonConvert.DeserializeObject<T>(json));
    }
}
public interface ICloudStorage {
    bool Connected {get;}
    string Name {get;}
    Task Download(RemoteVersion v,string dest);
    Task<List<RemoteVersion>> List(string history=null);
    Task Upload(string archive,Manifest m);
    Task DeleteVersion(RemoteVersion version);
}
}
