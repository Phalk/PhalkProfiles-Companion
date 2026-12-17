# PhalkProfiles-Companion

Windows companion app for [Phalk Profiles](https://phalk.net/profiles/). It tracks playtime, syncs your PC games, and helps you back up and restore saves.

## Get started

1. Download and open `PhalkProfiles-Companion.exe`.
2. In **Settings**, enter your Phalk Profiles username and password.
3. Choose **Sync all now** in the app or system tray.

The app can stay running in the system tray. Enable **Start with Windows** in Settings if you want it to launch automatically.

## What you can do

- Track playtime for Steam games, Steam shortcuts, and supported games from Epic, GOG, Heroic, and Blizzard. You can also add a game by selecting its executable.
- Sync playtime with your Phalk Profiles account.
- Create save backups in a local folder, an FTP/FTPS server, or Phalk Profiles Cloud Saves. Backups can run automatically when a tracked game closes.
- Review detected save files before adding them, then browse backup history and restore a version.
- Send supported Steam, GOG, and locally detected emulator achievements. Manage these options on the **Achievements** page.

## Save backups

Open **Save backups**, choose a game, and add the files or folders you want to protect. You can also use **Monitor changes** while playing to find likely save files; review suggestions before saving them.

Steam games do not receive automatic backup suggestions because Steam Cloud handles their saves. You can still set up a backup manually. Steam shortcuts remain eligible for suggestions.

Close the game before creating or restoring a backup. Before restoring, the app shows what will be replaced and keeps a safety copy of existing files. Backups already stored at a destination are not removed when you remove a game's backup setup.

## Achievements

The app reads Steam achievements from Steam's local cache and GOG achievements from the local GOG Galaxy database. It can also detect supported emulator achievement files on your PC. Available data depends on what is stored locally and on the game files; some achievements may not be available.

Epic achievements are not currently read by the app. Epic games can still be detected and tracked for playtime.

Local achievement notifications appear over borderless windowed games. Exclusive fullscreen is not supported.

## Notes

- Only installed or locally detected games are included.
- Phalk Profiles Cloud Saves requires Cloud Saves support on the website. Local and FTP/FTPS destinations are also available.
- Windows may suppress notifications. Pending save reviews remain available from the app and system tray.
