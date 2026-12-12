using System;
using System.Collections.Generic;
using System.Linq;

namespace PhalkProfilesStandalone
{
    // Backup tracking is independent of the single game shown as the current session.
    sealed class AutomaticBackupTracker
    {
        readonly Dictionary<string, Game> running = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        public void Rearm(Game game) { running[game.Id] = game; }
        public List<Game> Update(IEnumerable<Game> configured, Func<Game, bool> isRunning, Func<Game, bool> isEnabled)
        {
            var games = configured.Where(g => g != null && !String.IsNullOrWhiteSpace(g.Id)).GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (var item in running.ToArray()) {
                if (games.ContainsKey(item.Key)) continue;
                if (isEnabled(item.Value)) games[item.Key] = item.Value;
                else running.Remove(item.Key);
            }
            var finished = new List<Game>();
            foreach (var game in games.Values) {
                bool active = isRunning(game), previously = running.ContainsKey(game.Id);
                if (active) running[game.Id] = game;
                else if (previously) { running.Remove(game.Id); finished.Add(game); }
            }
            return finished;
        }
    }
}
