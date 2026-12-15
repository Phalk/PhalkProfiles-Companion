using System;
using System.Collections.Generic;
using System.Linq;

namespace PhalkProfilesStandalone
{
    sealed class LocalAchievementNotice { public string Game, GameId, Name; public double? Percentage; }
    // A per-process baseline avoids replaying achievements unlocked before startup.
    sealed class LocalAchievementMonitor
    {
        sealed class Snapshot {
            public string Version;
            public bool Initialized, AwaitingProgressFile;
            public readonly Dictionary<string,bool> Seen = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        }
        Dictionary<string, Snapshot> snapshots = new Dictionary<string, Snapshot>(StringComparer.OrdinalIgnoreCase);
        public List<LocalAchievementNotice> Poll(LocalAchievementConfig config, IDictionary<string,string> gameNames, Action<Exception> onError = null)
        {
            config = LocalAchievements.UniqueSources(config, gameNames == null ? null : gameNames.Keys);
            var notices = new List<LocalAchievementNotice>();
            // The selected Steam shortcut can change while the progress file stays the same.
            var next = new Dictionary<string, Snapshot>(StringComparer.OrdinalIgnoreCase);
            var appSources = config.Games.Values.Select(LocalAchievements.AppSourceIdentity).Where(k => k != null)
                .GroupBy(k => k, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            foreach (var pair in config.Games) {
                var game = pair.Value; if (game == null) continue;
                try {
                    string identity = LocalAchievements.SourceIdentity(game, pair.Key);
                    if (next.ContainsKey(identity)) continue;
                    string appIdentity = LocalAchievements.AppSourceIdentity(game);
                    Snapshot snapshot;
                    if (!snapshots.TryGetValue(identity, out snapshot)) {
                        // A source monitored before its first progress file exists must keep its baseline when the file appears.
                        Snapshot pending;
                        if (identity.StartsWith("file:", StringComparison.Ordinal) && appIdentity != null && appSources[appIdentity] == 1 &&
                            snapshots.TryGetValue(appIdentity, out pending) && pending.AwaitingProgressFile)
                            snapshot = pending;
                        else snapshot = new Snapshot();
                    }
                    next[identity] = snapshot;
                    snapshot.AwaitingProgressFile = identity.StartsWith("app:", StringComparison.Ordinal) &&
                        String.IsNullOrWhiteSpace(game.StateFile) && LocalAchievements.ProgressFiles(game.AppId).Count == 0;
                    string version = LocalAchievements.ObservationVersion(game);
                    if (snapshot.Initialized && snapshot.Version == version) continue;
                    var unlocked = LocalAchievements.ReadObservation(game);
                    var newlyUnlocked = new List<LocalObservedAchievement>();
                    foreach (var item in unlocked) {
                        string id = item.Key, name = item.Value.Name; bool unlockedNow = item.Value.Unlocked;
                        if (String.IsNullOrWhiteSpace(id)) continue;
                        bool before; bool wasKnown = snapshot.Seen.TryGetValue(id, out before);
                        snapshot.Seen[id] = unlockedNow;
                        if (unlockedNow && (!wasKnown || !before) && !String.IsNullOrWhiteSpace(name) && snapshot.Initialized && config.NotificationsEnabled) newlyUnlocked.Add(item.Value);
                    }
                    snapshot.Initialized = true; snapshot.Version = version;
                    string title; if (gameNames == null || !gameNames.TryGetValue(pair.Key, out title)) title = game.Name;
                    if (String.IsNullOrWhiteSpace(title)) title = String.IsNullOrWhiteSpace(game.AppId) ? pair.Key : game.AppId;
                    foreach (var item in newlyUnlocked) notices.Add(new LocalAchievementNotice { Game = title, GameId = pair.Key, Name = item.Name, Percentage = item.Percentage });
                } catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException || ex is InvalidOperationException) { if (onError != null) onError(ex); }
            }
            snapshots = next;
            return notices;
        }
    }
}
