using System;
using System.Collections.Generic;
using System.Linq;

namespace PhalkProfilesStandalone
{
    sealed class LocalAchievementNotice { public string Game, Name; }
    // A per-process baseline avoids replaying achievements unlocked before startup.
    sealed class LocalAchievementMonitor
    {
        sealed class Snapshot {
            public string Configuration, Version;
            public bool Initialized;
            public readonly Dictionary<string,bool> Seen = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        }
        readonly Dictionary<string, Snapshot> snapshots = new Dictionary<string, Snapshot>(StringComparer.OrdinalIgnoreCase);
        public List<LocalAchievementNotice> Poll(LocalAchievementConfig config, IDictionary<string,string> gameNames, Action<Exception> onError = null)
        {
            var notices = new List<LocalAchievementNotice>();
            foreach (var missing in snapshots.Keys.Where(k => !config.Games.ContainsKey(k)).ToArray()) snapshots.Remove(missing);
            foreach (var pair in config.Games) {
                var game = pair.Value; if (game == null) continue;
                string identity = (game.AppId ?? "") + "\n" + (game.StateFile ?? "") + "\n" + (game.DefinitionsFile ?? "");
                Snapshot snapshot;
                if (!snapshots.TryGetValue(pair.Key, out snapshot) || snapshot.Configuration != identity) snapshots[pair.Key] = snapshot = new Snapshot { Configuration = identity };
                try {
                    string version = LocalAchievements.ObservationVersion(game);
                    if (snapshot.Initialized && snapshot.Version == version) continue;
                    var unlocked = LocalAchievements.ReadObservation(game);
                    var newlyUnlocked = new List<string>();
                    foreach (var item in unlocked) {
                        string id = item.Key, name = item.Value.Name; bool unlockedNow = item.Value.Unlocked;
                        if (String.IsNullOrWhiteSpace(id)) continue;
                        bool before; bool wasKnown = snapshot.Seen.TryGetValue(id, out before);
                        snapshot.Seen[id] = unlockedNow;
                        if (unlockedNow && (!wasKnown || !before) && !String.IsNullOrWhiteSpace(name) && snapshot.Initialized && config.NotificationsEnabled) newlyUnlocked.Add(name);
                    }
                    snapshot.Initialized = true; snapshot.Version = version;
                    string title; if (gameNames == null || !gameNames.TryGetValue(pair.Key, out title)) title = game.Name;
                    if (String.IsNullOrWhiteSpace(title)) title = String.IsNullOrWhiteSpace(game.AppId) ? pair.Key : game.AppId;
                    foreach (string name in newlyUnlocked) notices.Add(new LocalAchievementNotice { Game = title, Name = name });
                } catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException || ex is InvalidOperationException) { if (onError != null) onError(ex); }
            }
            return notices;
        }
    }
}
