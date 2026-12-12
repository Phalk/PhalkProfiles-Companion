using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace PlayniteCloudSaves {
public sealed class CloudUsage {
    public long UsedBytes { get; set; }
    public long LimitBytes { get; set; }
    public long AvailableBytes { get; set; }
    public int SaveCount { get; set; }
}
public sealed class CloudSpaceException : IOException {
    public CloudSpaceException(string message, Exception inner=null) : base(message,inner) { }
}
// The service keeps one opaque file per normalized title. Its ZIP contains our metadata.
public sealed class PhalkStorage : ICloudStorage {
    readonly Func<Tuple<string,string>> credentials;
    readonly string endpoint;
    public PhalkStorage(Func<Tuple<string,string>> credentials, string endpoint = "https://www.phalk.net/profiles/cloud_saves.php") { this.credentials=credentials; this.endpoint=endpoint; }
    public bool Connected { get { var c=credentials == null ? null : credentials(); return c!=null && !String.IsNullOrWhiteSpace(c.Item1) && !String.IsNullOrEmpty(c.Item2); } }
    public string Name { get { return "Phalk Profiles Cloud Saves"; } }
    HttpWebRequest Request(string action,string method,string game=null) {
        if(!Connected)throw new IOException("Configure sua conta Phalk Profiles primeiro.");
        var c=credentials(); ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
        var uri=endpoint+"?api=1&action="+Uri.EscapeDataString(action)+(game==null?"":"&game="+Uri.EscapeDataString(game));
        var req=(HttpWebRequest)WebRequest.Create(uri); req.Method=method;req.Timeout=60000;req.ReadWriteTimeout=120000;req.AllowAutoRedirect=false;
        req.Headers[HttpRequestHeader.Authorization]="Basic "+Convert.ToBase64String(Encoding.UTF8.GetBytes(c.Item1+":"+c.Item2)); return req;
    }
    static IOException Error(WebException ex) {
        var response=ex.Response as HttpWebResponse;
        if(response==null)return new IOException("Falha ao acessar Cloud Saves: "+ex.Message,ex);
        string code=""; JObject details=null; try { using(var reader=new StreamReader(response.GetResponseStream())) { details=JObject.Parse(reader.ReadToEnd()); code=(string)details["error"] ?? ""; } } catch { }
        if(code=="insufficient_space")return new CloudSpaceException("Espaço insuficiente no Cloud Saves. Disponível para este jogo: "+Size((long?)details["available_for_game_bytes"]??0)+"; backup: "+Size((long?)details["file_size_bytes"]??0)+". O backup permanece pendente neste computador.",ex);
        if(code=="file_too_large" || code=="request_too_large")return new IOException("O servidor recusou o arquivo por exceder o limite de tamanho por envio. O espaço total da conta pode estar disponível, mas o servidor possui um limite por requisição.",ex);
        if(response.StatusCode==HttpStatusCode.Unauthorized)return new IOException("Não foi possível autenticar a conta Phalk Profiles.",ex);
        return new IOException("Cloud Saves retornou HTTP "+(int)response.StatusCode+(code.Length>0?" ("+code+")":"")+".",ex);
    }
    JObject ListResponse() {
        try { using(var response=(HttpWebResponse)Request("list","GET").GetResponse()) using(var reader=new StreamReader(response.GetResponseStream())) { var json=JObject.Parse(reader.ReadToEnd()); if(!(json["saves"] is JArray))throw new IOException("Resposta inválida do Cloud Saves."); return json; } }
        catch(WebException ex){throw Error(ex);}
    }
    JArray Records() { return (JArray)ListResponse()["saves"]; }
    static string Size(long bytes) { if(bytes<1024)return bytes+" B"; if(bytes<1048576)return (bytes/1024.0).ToString("N2")+" KB"; return (bytes / 1048576.0).ToString("N2")+" MB"; }
    static CloudUsage ParseUsage(JObject json) {
        long used, limit, available; int count;
        if(!Int64.TryParse((string)json["used_bytes"],out used)||!Int64.TryParse((string)json["limit_bytes"],out limit)||!Int64.TryParse((string)json["available_bytes"],out available)||!Int32.TryParse((string)json["save_count"],out count)||used<0||limit<=0||available<0||count<0||used>limit||available>limit||available!=limit-used)throw new IOException("Resposta de armazenamento inválida do Cloud Saves.");
        return new CloudUsage { UsedBytes=used,LimitBytes=limit,AvailableBytes=available,SaveCount=count };
    }
    public CloudUsage GetUsage() {
        return ParseUsage(ListResponse());
    }
    public JObject GetSaveLocations(string game) {
        if(String.IsNullOrWhiteSpace(game))throw new ArgumentException("Nome do jogo inválido.");
        try {
            using(var response=(HttpWebResponse)Request("locations","GET",game).GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream())) {
                var json=JObject.Parse(reader.ReadToEnd());
                if(!(json["community_paths"] is JArray) || !(json["ludusavi"] is JObject) && !(json["ludusavi"] is JArray))throw new IOException("Resposta de locais de save inválida.");
                return json;
            }
        } catch(WebException ex) { throw Error(ex); }
    }
    void DownloadGame(string game,string dest) {
        try { using(var response=(HttpWebResponse)Request("download","GET",game).GetResponse()) using(var input=response.GetResponseStream()) using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write)) input.CopyTo(output); }
        catch(WebException ex){throw Error(ex);}
    }
    static RemoteVersion FromArchive(string path,string game) {
        var m=Archive.ReadManifest(path);
        if(m==null||m.Profile==null||String.IsNullOrWhiteSpace(m.Profile.Name)||!Guid.TryParseExact(m.Profile.History,"N",out _)||!Guid.TryParseExact(m.Version,"N",out _)||m.Fingerprint==null||m.Fingerprint.Length!=64||m.Fingerprint!=Archive.Fingerprint(m)||m.Created==default(DateTime))throw new IOException("O arquivo remoto não é um backup compatível.");
        return new RemoteVersion{Id=game,Game=m.Profile.Name,History=m.Profile.History,Version=m.Version,Fingerprint=m.Fingerprint,Created=m.Created,ArchiveLayoutVersion=Archive.HasLegacySingleFileEntries(path,m)?0:2};
    }
    RemoteVersion Inspect(string game) {
        string temp=Path.Combine(Path.GetTempPath(),"phalk-cloud-"+Guid.NewGuid().ToString("N")+".zip");
        try { DownloadGame(game,temp); return FromArchive(temp,game); } finally { if(File.Exists(temp))File.Delete(temp); }
    }
    public Task<List<RemoteVersion>> List(string history=null) { return Task.Run(()=>{
        var result=new List<RemoteVersion>();
        foreach(var r in Records()) { string game=(string)r["game"]; if(String.IsNullOrWhiteSpace(game))throw new IOException("Lista de Cloud Saves inválida.");
            // Only recognize archives created by this application. Other files remain untouched.
            try { var v=Inspect(game); if(history==null||v.History==history)result.Add(v); }
            catch(InvalidDataException) { } catch(NullReferenceException) { } catch(IOException ex) { if(ex.Message=="O arquivo remoto não é um backup compatível.")continue; throw; }
        }
        return result.OrderByDescending(x=>x.Created).ToList();
    }); }
    public Task Upload(string archive,Manifest m) { return Task.Run(()=>{
        if(m==null||m.Profile==null||String.IsNullOrWhiteSpace(m.Profile.Name))throw new IOException("Nome do jogo inválido.");
        string game=m.Profile.Name;
        if(game.Any(Char.IsControl)||game.Length>255)throw new IOException("Nome do jogo inválido para o Cloud Saves.");
        var listing=ListResponse(); var usage=ParseUsage(listing);
        var existing=((JArray)listing["saves"]).FirstOrDefault(x=>String.Equals(System.Text.RegularExpressions.Regex.Replace(((string)x["game"]??"").Trim(),@"\s+"," "),System.Text.RegularExpressions.Regex.Replace(game.Trim(),@"\s+"," "),StringComparison.OrdinalIgnoreCase));
        long oldSize=0;
        if(existing!=null && (!Int64.TryParse((string)existing["size_bytes"],out oldSize)||oldSize<0||oldSize>usage.UsedBytes))throw new IOException("O servidor retornou um tamanho inválido para o backup existente.");
        long size=new FileInfo(archive).Length, available=usage.AvailableBytes+oldSize;
        if(size>available)throw new CloudSpaceException("Espaço insuficiente no Cloud Saves: o backup precisa de "+Size(size)+", mas há "+Size(available)+" disponíveis para este jogo. O backup permanece pendente neste computador.");
        if(existing!=null) { RemoteVersion current; try { current=Inspect((string)existing["game"]); } catch(Exception ex) { throw new IOException("Já existe um arquivo para este jogo no Cloud Saves. Não foi substituído; confira-o no site.",ex); } if(current.History!=m.Profile.History)throw new IOException("Já existe um backup de outro histórico para este jogo. Vincule o histórico existente antes de enviar."); }
        string boundary="----Phalk"+Guid.NewGuid().ToString("N");
        var before=Encoding.UTF8.GetBytes("--"+boundary+"\r\nContent-Disposition: form-data; name=\"game\"\r\n\r\n"+game+"\r\n--"+boundary+"\r\nContent-Disposition: form-data; name=\"file\"; filename=\"backup.zip\"\r\nContent-Type: application/zip\r\n\r\n");
        var after=Encoding.ASCII.GetBytes("\r\n--"+boundary+"--\r\n"); var req=Request("upload","POST"); req.ContentType="multipart/form-data; boundary="+boundary;
        using(var input=File.OpenRead(archive)) { req.ContentLength=before.Length+input.Length+after.Length; req.AllowWriteStreamBuffering=false;
            try { using(var output=req.GetRequestStream()) { output.Write(before,0,before.Length);input.CopyTo(output);output.Write(after,0,after.Length); } using(var response=(HttpWebResponse)req.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())) { var obj=JObject.Parse(reader.ReadToEnd()); if((bool?)obj["success"]!=true)throw new IOException("Cloud Saves não confirmou o envio."); } } catch(WebException ex){throw Error(ex);} }
    }); }
    public Task Download(RemoteVersion v,string dest) { return Task.Run(()=>{ DownloadGame(v.Id,dest); try { var actual=FromArchive(dest,v.Id); if(actual.History!=v.History||actual.Version!=v.Version||actual.Fingerprint!=v.Fingerprint)throw new IOException("O backup remoto mudou. Atualize a lista e tente novamente."); } catch { if(File.Exists(dest))File.Delete(dest); throw; } }); }
    public Task DeleteVersion(RemoteVersion v) { throw new NotSupportedException("Cloud Saves mantém apenas a versão mais recente de cada jogo."); }
    public void Test() { Records(); }
}
}
