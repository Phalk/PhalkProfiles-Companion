using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PhalkProfilesStandalone
{
    sealed class ManualGame
    {
        public string Name { get; set; }
        public string Executable { get; set; }
    }

    static class ManualGames
    {
        static readonly string FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhalkProfilesStandalone", "manual-games.json");
        public static List<ManualGame> Read()
        {
            if (!File.Exists(FileName)) return new List<ManualGame>();
            var games = new JavaScriptSerializer().Deserialize<List<ManualGame>>(File.ReadAllText(FileName, Encoding.UTF8));
            if (games == null) throw new InvalidDataException("The manual games list is invalid.");
            return games;
        }
        public static void Add(string name, string executable)
        {
            name = (name ?? "").Trim(); executable = Path.GetFullPath(executable);
            if (name.Length == 0) throw new ArgumentException("Enter a game name.");
            if (!File.Exists(executable) || !String.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Select an existing executable.");
            var games = Read();
            foreach (var game in games) if (String.Equals(game.Executable, executable, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This executable is already in the manual games list.");
            games.Add(new ManualGame { Name = name, Executable = executable });
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(games), new UTF8Encoding(false));
                if (File.Exists(FileName)) File.Replace(temp, FileName, null); else File.Move(temp, FileName);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
