using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PhalkProfilesStandalone
{
    static class SteamLive
    {
        public static List<Dictionary<string, string>> ReadShortcuts()
        {
            var serializer = new JavaScriptSerializer();
            var request = WebRequest.Create("http://127.0.0.1:8080/json");
            request.Timeout = 2000;
            string json;
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream())) json = reader.ReadToEnd();
            var targets = serializer.DeserializeObject(json) as object[];
            string socketUrl = null;
            if (targets != null) foreach (var item in targets) {
                var target = item as Dictionary<string, object>; object title, url;
                if (target != null && target.TryGetValue("title", out title) && Convert.ToString(title) == "SharedJSContext" && target.TryGetValue("webSocketDebuggerUrl", out url)) { socketUrl = Convert.ToString(url); break; }
            }
            Uri uri;
            if (!Uri.TryCreate(socketUrl, UriKind.Absolute, out uri) || uri.Scheme != "ws" || !uri.IsLoopback || uri.Port != 8080) throw new InvalidDataException("Steam debugger is unavailable.");
            const string expression = "(async () => { const apps = appStore.allApps.filter(a => a.BIsShortcut()); const result = []; for (const app of apps) { let d = appDetailsStore.GetAppDetails(app.appid); if (!d) { appDetailsStore.RequestAppDetails(app.appid); for (let i = 0; i < 10 && !d; i++) { await new Promise(r => setTimeout(r, 100)); d = appDetailsStore.GetAppDetails(app.appid); } } result.push({ appid: app.appid, name: d?.strDisplayName ?? app.display_name ?? '' }); } return result; })()";
            var payload = new Dictionary<string, object> { { "id", 1 }, { "method", "Runtime.evaluate" }, { "params", new Dictionary<string, object> { { "expression", expression }, { "awaitPromise", true }, { "returnByValue", true } } } };
            using (var timeout = new CancellationTokenSource(15000))
            using (var socket = new ClientWebSocket()) {
                socket.ConnectAsync(uri, timeout.Token).GetAwaiter().GetResult();
                byte[] bytes = Encoding.UTF8.GetBytes(serializer.Serialize(payload));
                socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, timeout.Token).GetAwaiter().GetResult();
                while (true) {
                    var buffer = new byte[8192];
                    using (var stream = new MemoryStream()) {
                        WebSocketReceiveResult part;
                        do { part = socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).GetAwaiter().GetResult(); if (part.MessageType == WebSocketMessageType.Close) throw new IOException("Steam closed the connection."); stream.Write(buffer, 0, part.Count); } while (!part.EndOfMessage);
                        var message = serializer.DeserializeObject(Encoding.UTF8.GetString(stream.ToArray())) as Dictionary<string, object>; object id, result;
                        if (message == null || !message.TryGetValue("id", out id) || Convert.ToString(id) != "1") continue;
                        if (!message.TryGetValue("result", out result)) throw new InvalidDataException("Steam returned an error.");
                        var outer = result as Dictionary<string, object>; object innerValue;
                        if (outer == null || outer.ContainsKey("exceptionDetails") || !outer.TryGetValue("result", out innerValue)) throw new InvalidDataException("Steam could not read shortcuts.");
                        var inner = innerValue as Dictionary<string, object>; object value;
                        var entries = inner != null && inner.TryGetValue("value", out value) ? value as object[] : null;
                        if (entries == null) throw new InvalidDataException("Steam returned an invalid shortcut list.");
                        var shortcuts = new List<Dictionary<string, string>>();
                        foreach (var entry in entries) { var game = entry as Dictionary<string, object>; object appid, name; if (game != null && game.TryGetValue("appid", out appid) && game.TryGetValue("name", out name)) shortcuts.Add(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "appid", Convert.ToString(appid) }, { "AppName", Convert.ToString(name) } }); }
                        return shortcuts;
                    }
                }
            }
        }
    }
}
