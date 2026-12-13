using System;
using System.IO;
using System.Linq;
using System.Reflection;
class EmbeddedDependencySmoke {
    static void Main(string[] args) {
        var assembly = Assembly.LoadFrom(args[0]);
        var entry = assembly.GetType("PhalkProfilesStandalone.Program", true);
        entry.GetMethod("RegisterEmbeddedDependencies", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        var type = Type.GetType("Newtonsoft.Json.JsonConvert, Newtonsoft.Json", true);
        var method = type.GetMethod("SerializeObject", new [] { typeof(object) });
        string json = (string)method.Invoke(null, new object[] { new { success = true } });
        if (!json.Contains("success") || !assembly.GetManifestResourceNames().Contains("PhalkProfiles.Dependencies.Newtonsoft.Json.LICENSE.txt")) throw new Exception("Embedded dependency or license missing.");
        var yaml = Type.GetType("YamlDotNet.Serialization.DeserializerBuilder, YamlDotNet", true);
        if (Activator.CreateInstance(yaml) == null || !assembly.GetManifestResourceNames().Contains("PhalkProfiles.Dependencies.YamlDotNet.LICENSE.txt")) throw new Exception("Embedded YAML dependency or license missing.");
        Console.WriteLine("Embedded JSON and YAML loaded without external DLLs.");
    }
}
