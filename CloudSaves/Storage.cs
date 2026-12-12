using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace PlayniteCloudSaves {
// Keep the persisted numeric values: legacy destination 0 becomes unconfigured.
public enum StorageKind { Unconfigured = 0, Local = 1, Ftp = 2, Phalk = 3 }
public static class StorageFactory {
    public static ICloudStorage Create(State state,FtpSettings ftpSettings,Func<Tuple<string,string>> credentials=null){
        switch(state.Storage){
            case StorageKind.Local:return new LocalStorage(state.LocalFolder);
            case StorageKind.Ftp:return new FtpStorage(ftpSettings);
            case StorageKind.Phalk:return new PhalkStorage(credentials);
            default:return new LocalStorage(null);
        }
    }
}
public sealed class FtpSettings {
    public string Host {get;set;} = "";
    public int Port {get;set;} = 21;
    public string Directory {get;set;} = "/";
    public string Username {get;set;} = "";
    public string Password {get;set;} = "";
    public bool Tls {get;set;} = true;
    public bool Passive {get;set;} = true;
}

// A metadata file is published only after the ZIP is completely written.
// Both providers use the same format, including the portable history ID.
public abstract class FileStorage : ICloudStorage {
    const string Prefix="pcs-";
    public abstract bool Connected {get;}
    public abstract string Name {get;}
    protected abstract IEnumerable<string> Names();
    protected abstract void Put(string name, Stream data);
    protected abstract void Get(string name, Stream data);
    protected abstract void Rename(string from,string to);
    protected abstract void Delete(string name);
    static string BaseName(string id){
        if(!Guid.TryParseExact(id,"N",out _))throw new IOException("Invalid backup identifier.");
        return Prefix+id;
    }
    static bool Metadata(string name)=>name.StartsWith(Prefix,StringComparison.Ordinal)&&name.EndsWith(".json",StringComparison.Ordinal)&&
        Guid.TryParseExact(name.Substring(Prefix.Length,name.Length-Prefix.Length-5),"N",out _);
    void Ensure(){if(!Connected)throw new IOException("Configure "+Name+" in settings.");}
    public Task<List<RemoteVersion>> List(string history=null)=>Task.Run(()=>{
        Ensure();
        var names=new HashSet<string>(Names(),StringComparer.Ordinal);
        var list=new List<RemoteVersion>();
        foreach(var name in names.Where(Metadata)){
            var id=name.Substring(Prefix.Length,name.Length-Prefix.Length-5);
            if(!names.Contains(BaseName(id)+".zip"))continue;
            using(var ms=new MemoryStream()){
                Get(name,ms);ms.Position=0;
                using(var reader=new StreamReader(ms)){
                    var v=JsonConvert.DeserializeObject<RemoteVersion>(reader.ReadToEnd());
                    if(v==null||v.Id!=id||!Guid.TryParseExact(v.History,"N",out _)||!Guid.TryParseExact(v.Version,"N",out _)||
                        string.IsNullOrEmpty(v.Fingerprint)||v.Fingerprint.Length!=64||v.Created==default(DateTime))
                        throw new IOException("Invalid metadata: "+name);
                    if(history==null||v.History==history)list.Add(v);
                }
            }
        }
        return list.OrderByDescending(x=>x.Created).ToList();
    });
    public Task Upload(string archive,Manifest m)=>Task.Run(()=>{
        Ensure();
        var id=Guid.NewGuid().ToString("N");
        var name=BaseName(id);
        var v=new RemoteVersion{Id=id,History=m.Profile.History,Version=m.Version,Game=m.Profile.Name,Fingerprint=m.Fingerprint,Created=m.Created,ArchiveLayoutVersion=Archive.HasLegacySingleFileEntries(archive,m)?0:2};
        var zip=name+".zip";var meta=name+".json";
        try{
            using(var input=File.OpenRead(archive))Put(zip+".tmp",input);
            Rename(zip+".tmp",zip);
            using(var input=new MemoryStream(Encoding.UTF8.GetBytes(Util.Json(v))))Put(meta+".tmp",input);
            Rename(meta+".tmp",meta);
        }catch{
            // Never delete a published ZIP: the final rename may have succeeded
            // even if the server response was lost. Incomplete pairs are ignored.
            TryDelete(zip+".tmp");TryDelete(meta+".tmp");throw;
        }
    });
    void TryDelete(string name){try{Delete(name);}catch{}}
    public Task Download(RemoteVersion v,string dest)=>Task.Run(()=>{
        Ensure();using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write))Get(BaseName(v.Id)+".zip",output);
    });
    public Task DeleteVersion(RemoteVersion v)=>Task.Run(()=>{
        Ensure();var name=BaseName(v.Id);
        var names=new HashSet<string>(Names(),StringComparer.Ordinal);
        if(!names.Contains(name+".json")){
            if(names.Contains(name+".zip"))throw new IOException("Backup metadata is missing; refusing to delete an unverified archive.");
            return;
        }
        using(var ms=new MemoryStream()){
            Get(name+".json",ms);ms.Position=0;
            using(var reader=new StreamReader(ms)){
                var current=JsonConvert.DeserializeObject<RemoteVersion>(reader.ReadToEnd());
                if(current==null||current.Id!=v.Id||current.History!=v.History||current.Version!=v.Version||current.Fingerprint!=v.Fingerprint)
                    throw new IOException("Backup metadata changed; refusing to delete the archive.");
            }
        }
        // Delete the archive first. A failed archive deletion leaves the backup visible.
        if(names.Contains(name+".zip"))Delete(name+".zip");
        Delete(name+".json");
    });
    public Task Test()=>Task.Run(()=>{
        Ensure();Names().ToList();
        var name=Prefix+Guid.NewGuid().ToString("N")+".test";
        var data=Guid.NewGuid().ToByteArray();
        try{
            using(var input=new MemoryStream(data))Put(name+".tmp",input);
            Rename(name+".tmp",name);
            using(var output=new MemoryStream()){
                Get(name,output);
                if(!data.SequenceEqual(output.ToArray()))throw new IOException("Test file contents do not match.");
            }
            Delete(name);
        }finally{TryDelete(name+".tmp");TryDelete(name);}
    });
}

public sealed class LocalStorage : FileStorage {
    public string Root {get;}
    public override bool Connected=>!string.IsNullOrWhiteSpace(Root);
    public override string Name=>"Local folder";
    public LocalStorage(string folder){
        if(!string.IsNullOrWhiteSpace(folder)){
            if(!Path.IsPathRooted(folder))throw new IOException("Select an absolute folder path.");
            Root=Util.Full(Path.Combine(folder,"PlayniteCloudSaves"));
        }
    }
    string FilePath(string name)=>Util.Safe(Root,name);
    void Ready(){
        // Check before and after creation; never follow a junction in the backup folder.
        Util.Safe(Root,"");Directory.CreateDirectory(Root);Util.Safe(Root,"");
    }
    protected override IEnumerable<string> Names(){Ready();return Directory.GetFiles(Root).Select(Path.GetFileName);}
    protected override void Put(string name,Stream data){Ready();using(var f=new FileStream(FilePath(name),FileMode.CreateNew,FileAccess.Write)){data.CopyTo(f);f.Flush(true);}}
    protected override void Get(string name,Stream data){using(var f=File.OpenRead(FilePath(name)))f.CopyTo(data);}
    protected override void Rename(string from,string to)=>File.Move(FilePath(from),FilePath(to));
    protected override void Delete(string name)=>File.Delete(FilePath(name));
}

public sealed class FtpStorage : FileStorage {
    readonly FtpSettings settings;
    readonly Uri root;
    public override bool Connected=>root!=null;
    public override string Name=>settings?.Tls==true?"FTPS":"FTP";
    public string Endpoint=>root==null?"":root.Host+":"+root.Port+" / "+(settings.Directory??"/");
    public FtpStorage(FtpSettings settings){
        if(settings==null)return;
        this.settings=Util.Clone(settings);
        if(string.IsNullOrWhiteSpace(settings.Host)||Uri.CheckHostName(settings.Host.Trim())==UriHostNameType.Unknown||
            settings.Port<1||settings.Port>65535||string.IsNullOrWhiteSpace(settings.Username))
            throw new IOException("Enter an FTP host (without protocol), a valid port, and a username.");
        var parts=(settings.Directory??"/").Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries);
        if(parts.Any(p=>p=="."||p==".."||p.IndexOfAny(new[]{'\\','\r','\n','\0'})>=0))throw new IOException("Invalid FTP folder.");
        root=new Uri(new UriBuilder("ftp",settings.Host.Trim(),settings.Port).Uri,
            string.Join("/",parts.Select(Uri.EscapeDataString))+(parts.Length>0?"/":""));
    }
    FtpWebRequest Request(string name,string method){
        var uri=string.IsNullOrEmpty(name)?root:new Uri(root,Uri.EscapeDataString(name));
        var req=(FtpWebRequest)WebRequest.Create(uri);
        req.Method=method;req.Credentials=new NetworkCredential(settings.Username,settings.Password??"");
        req.EnableSsl=settings.Tls;req.UsePassive=settings.Passive;req.UseBinary=true;req.KeepAlive=false;
        req.Proxy=null;req.Timeout=30000;req.ReadWriteTimeout=30000;
        return req;
    }
    protected override IEnumerable<string> Names(){
        var list=new List<string>();
        using(var response=(FtpWebResponse)Request("",WebRequestMethods.Ftp.ListDirectory).GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream())){
            string line;
            while((line=reader.ReadLine())!=null){
                var name=line.Substring(line.LastIndexOf('/')+1);
                if(name.Length>0)list.Add(name);
            }
        }
        return list;
    }
    protected override void Put(string name,Stream data){
        var req=Request(name,WebRequestMethods.Ftp.UploadFile);
        req.ContentLength=data.Length-data.Position;
        using(var stream=req.GetRequestStream())data.CopyTo(stream);
        using(var response=(FtpWebResponse)req.GetResponse()){}
    }
    protected override void Get(string name,Stream data){
        using(var response=(FtpWebResponse)Request(name,WebRequestMethods.Ftp.DownloadFile).GetResponse())
        using(var stream=response.GetResponseStream())stream.CopyTo(data);
    }
    protected override void Rename(string from,string to){
        var req=Request(from,WebRequestMethods.Ftp.Rename);req.RenameTo=to;
        using(var response=(FtpWebResponse)req.GetResponse()){}
    }
    protected override void Delete(string name){
        using(var response=(FtpWebResponse)Request(name,WebRequestMethods.Ftp.DeleteFile).GetResponse()){}
    }
}
}



