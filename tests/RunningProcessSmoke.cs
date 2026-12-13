using System;
using PhalkProfilesStandalone;
namespace PhalkProfilesStandalone { sealed class Game { public string Id, Platform, Location, Executable; } }
static class RunningProcessSmoke {
 static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
 static void Main() {
  var steam = new Game { Id="123", Location=@"C:\Games\SteamGame" };
  var shortcut = new Game { Id="steamshortcut_456", Location=@"C:\Games\Shortcut", Executable=@"C:\Games\Shortcut\game.exe" };
  var games = new[] { steam, shortcut };
  Check(GameProcessMatcher.FindRunning(games, null, new[] { @"C:\Games\SteamGame\bin\game.exe" })=="123", "Steam game process missed");
  Check(GameProcessMatcher.FindRunning(games, null, new[] { @"C:\Games\Shortcut\game.exe" })=="steamshortcut_456", "Steam shortcut missed");
  Check(GameProcessMatcher.FindRunning(games, null, new[] { @"C:\Games\SteamGame\unins000.exe" })==null, "uninstaller counted");
  Check(GameProcessMatcher.FindRunning(games, null, new[] { @"C:\Games\SteamGame\game.exe", @"C:\Games\Shortcut\game.exe" })==null, "ambiguous processes counted");
  Check(GameProcessMatcher.FindRunning(games, "steamshortcut_123", new string[0])=="123", "Steam running ID missed");
  Check(GameProcessMatcher.FindRunning(games, "steamshortcut_999", new[] { @"C:\Games\SteamGame\game.exe" })=="123", "fallback did not recover missing ID");
  Console.WriteLine("Steam process fallback, shortcuts, filtering, ambiguity and Steam ID passed.");
 }
}
