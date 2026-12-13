# PhalkProfiles-Companion

A Windows application that synchronizes locally available games and shortcuts with [Phalk Profiles](https://www.phalk.net/profiles/) and manages save backups. It remains available in the system tray when its window is closed.

## Build and setup

Run `build.cmd`. The first build downloads the Roslyn compiler and Newtonsoft.Json from NuGet into `.buildtools`. Newtonsoft.Json, YamlDotNet and their licenses are embedded in the executable; no separate Newtonsoft.Json DLL is needed. Windows system libraries, including `winsqlite3.dll` for GOG integration, remain provided by Windows. A custom executable name can be built with `powershell -ExecutionPolicy Bypass -File build.ps1 -Output bin\PhalkProfiles-Companion-test.exe`.

Open the app and enter your Phalk Profiles username and password under **Configurações**. The password is protected using Windows account encryption. The app reads existing playtime through the website's authenticated playtime API; the server must have that API update installed.

The main window has separate sections for **Visão geral**, **Jogos detectados**, **Saves e backups**, **Sincronização**, and **Configurações**. Closing the window hides it; open it again by double-clicking the tray icon. Use **Sair** in the tray menu to quit.

The interface supports Portuguese (Brazil) and English. It initially follows the Windows display language: Portuguese Windows uses Portuguese and other languages fall back to English. In **Configurações → Idioma** (or **Settings → Language**) choose the system language or a specific language and click **Aplicar idioma / Apply language**. The choice is applied immediately and saved separately from account settings.

To start directly in the system tray without opening the main window, run `PhalkProfiles-Companion.exe -silent`. Double-click the tray icon or use **Abrir PhalkProfiles-Companion** to open it. The flag does not change the configured Windows startup setting.

## Features

- Monitors Steam game sessions and sends playtime and playing status to Phalk Profiles. When Steam does not report a running game, a process in its installation folder or a shortcut's executable can identify it. If multiple games match, tracking waits for an unambiguous match.
- Shows the detected game and elapsed session time in the tray menu, updated every second.
- Clears the profile's current playing status before exiting. If that request fails, the app stays open and offers a retry.
- Reads shortcuts, installed Steam games, and local playtime directly from Steam files. No Steam API key is required.
- When Steam's local CEF debugging interface is available, reads its current shortcuts without waiting for Steam to write shortcuts.vdf. Otherwise, uses the file.
- Offers **Sync all now** in the system tray.
- Provides local, FTP/FTPS and Phalk Profiles Cloud Saves backups through **Saves e backups**.
- **Detected games** lists Steam games and shortcuts, Epic installed-game manifests and the newer launcher installation database, Heroic's Legendary installations, GOG registry entries, and Blizzard games registered in Windows. Detection depends on the corresponding local records being available. Games may also be added manually by choosing an executable.
- Games from other launchers and manually added executables can also be synchronized and tracked while the app is running. Epic uses its recorded launch executable when available; GOG and Blizzard detection falls back to processes inside the recorded installation folder. A manually added game uses the selected executable. If more than one non-Steam game is running, tracking waits until there is a single unambiguous match. Processes that Windows does not allow the app to inspect cannot be detected.
- Can start automatically with Windows when **Start with Windows** is enabled in Settings.
- Offers **Apply profile playtime to Steam** to restore higher profile playtime to matching shortcuts.

For reverse sync, exit Steam completely first. The app matches titles without case sensitivity, takes the highest profile playtime across platforms, and writes whole minutes to the shortcut. It requires exactly one local Steam account with shortcuts and creates a backup in the Steam `config` directory before replacing `localconfig.vdf`.
Reverse sync and clearing the current playing status on exit still use the authenticated profile export.

## Current limitations

- Steam games that are not installed are not currently included.
- Session tracking depends on Steam reporting the running game and on the app being open.
- Shortcuts are matched to profile entries by name, so different games with identical names may be matched together.
- GOG Galaxy achievement synchronization can be enabled under **Conquistas**. It reads the local Galaxy database for detected GOG installations when exactly one Galaxy user is present. Only cached achievements are sent; the total is not inferred from a potentially incomplete cache. The GOG Galaxy cache and a GOG installation ID are required.
- Steam achievement synchronization can be enabled under **Conquistas**. It reads the active Steam account?s local library cache without a Steam Web API key and sends available achievements with playtime. The cache may contain only a selection; the game total is sent only when all unlocked achievements are represented. Steam must have cached the data and the active account must be identifiable.

Live shortcut reading requires a `.cef-enable-remote-debugging` file in the Steam installation folder before Steam starts. Enabling it requires one Steam restart and exposes Steam's local debugging interface; enable it only if you accept that access. The app never creates the flag automatically.

Settings, locally tracked playtime, and the error log are stored under `%AppData%\PhalkProfilesStandalone`.

## Save backups

The backup selector lists games with configured save paths, including previously configured games that are not currently detected. Choose **Adicionar novo backup** to select any detected game and configure its saves. An unsaved game stays in the selector while it is being configured and is added permanently once save paths are saved.

The selected files and folders show their total size before compression, with duplicate files counted once; use **Atualizar tamanho** to recalculate it. Once the game configuration is saved, **Abrir página do save** opens the Cloud Saves list on the website. The website currently shows all games on one page and may require signing in.

Choose **Remover backup deste jogo** to remove its configuration, disable automatic backup and detection, and discard its queued uploads. Original save files and backups already stored at the destination are retained. A removed game may be configured again later.

Use **Detectar Save Automaticamente** to look up the selected game in the Phalk Profiles save locations catalog. If the title does not match exactly, the app offers similar catalog titles and requires the user to confirm one before checking its paths. The app shows existing local paths from the catalog and unverified community suggestions for review. Windows roots and bounded wildcard patterns are resolved locally; unsupported placeholders and nonexistent paths are skipped. Exact matches are also added to automatic detection reviews after a game session. Paths are never selected automatically. This lookup does not upload local paths or add community contributions.

Open **Saves e backups** and select a game in that section. Use **Escolher destino** to choose Phalk Profiles, a local folder, or an FTP/explicit FTPS server. Local and FTP destinations support multiple retained versions. Phalk Profiles uses the configured account and stores only the latest archive per game, with 200 MB shared per account. A new upload replaces that game?s previous cloud archive. Local backups are stored in a `PlayniteCloudSaves` subfolder. A local folder can also be managed by a separate file synchronization application; wait for it to finish before using another PC. Plain FTP does not encrypt credentials or files. FTP credentials are protected with Windows DPAPI.

Add one or more save files or folders manually, or choose **Monitorar alterações**, play and save, then finish detection and review the candidates. Detection monitors file changes on available drives without scanning their entire contents and filters for names, extensions and folders commonly associated with saves. For a tracked game without configured paths, the app queues a review after the game exits, even if no candidates were found, and asks Windows to display a notification. Click it or use **Revisar saves detectados** in the app or tray menu to answer yes, no, or later. If no candidates were found, choosing yes opens manual configuration. Choosing no disables automatic detection for that game; it can be re-enabled in its save settings. The overview shows detection status and has **Testar notificação**. Windows can suppress tray notifications, but queued reviews remain available in the app. Enable automatic backup and save the configuration to back up on tracked game exit. Paths are stored relative to known roots, including the game's installation folder, where possible. Session tracking depends on the game being detected and may miss processes that cannot be inspected.

Use **Fazer backup agora** to create a version and **Histórico e restauração** to inspect and restore one. Close the game first. Before restoration, the app lists each file or folder in the backup and its proposed destination. Select a row and choose **Alterar local** to select a different file or folder, even when the original root is recognized; **Usar local padrão** removes a custom mapping. The next screen lists each file that will be created or overwritten. Custom mappings are saved only after a successful restore and also apply to later backups for that game. Restoration validates archive content, keeps a safety copy under `%AppData%\PhalkProfilesStandalone\saves\safety`, and attempts rollback if a replacement fails. Existing files absent from the backup are not deleted. On another PC, configure the same destination and use **Vincular histórico de outro PC** before choosing a version to restore. Backups that cannot be transferred remain in the local pending queue and are retried at startup, every two minutes, or via **Reenviar backups pendentes**. Switching destinations sends the pending queue to the newly selected destination after confirmation; existing versions stay in the old destination. Retention is applied after a successful backup or retry.

Phalk Profiles Cloud Saves requires the corresponding server API to be installed and available. A file already stored under the same game name is not replaced if it is not a compatible archive from the same linked history; link the existing history first. As the server does not support conditional uploads, simultaneous uploads from different clients can still overwrite one another. Save detection is heuristic, and monitoring can miss changes or include unrelated files. Review every selection. FTPS and third-party synchronization require validation against the chosen service.

Cloud uploads check the compressed backup size against the available account space before sending, accounting for the size of the existing backup when replacing it. If there is not enough space, the backup stays in the pending queue and the error reports the required and available sizes. A server may also enforce a smaller per-request upload limit. Individual save files are stored as files in the ZIP; older pending archives are converted before upload, and legacy archives remain restorable.

The known-save search downloads the official [Ludusavi manifest](https://github.com/mtkennerly/ludusavi-manifest) and the [community emulator manifest](https://github.com/DogancanYr/ludusavi-piracy-manifest), refreshes cached copies automatically, and can reuse them offline. The first download is about 18 MB. Emulator-manifest paths describe shared roots, so the app only suggests an existing subfolder with the game's known Steam App ID; it does not back up an entire shared emulator folder. Some layouts and games without an identifiable App ID will still require manual selection. Registry entries and unsupported path placeholders are not imported. Existing configured save paths are preserved.

### Local emulator achievements

The app checks configured local achievement files every few seconds and shows an Explorer-independent overlay when a newly unlocked achievement has a local definition. It is intended for borderless windowed games and does not support exclusive fullscreen; some games may still prevent it from appearing. The first successful reading establishes the baseline, so achievements already unlocked when the app starts or a game is configured are not replayed. Enable or disable **Exibir notificações de conquistas locais** in **Conquistas**; this setting is separate from sending achievements to the profile. The app must be running. Use **Testar notificação de conquista** on the same page to preview it.

The **Conquistas locais** view lists configured games, definitions and observed unlock states, with filters and automatic refresh when the files change. A missing state is shown as unknown rather than assumed locked. The view also identifies the progress and definitions files.

The app scans detected games at startup and periodically for Steam App IDs, local `steam_settings/achievements.json` definitions, and supported emulator progress files. Clear matches are configured automatically, including games whose progress file has not been created yet. Existing manual settings are preserved. When several games, progress files or definition files could match, choose **Detectar e revisar associações** in **Conquistas** and confirm the correct one. If multiple progress files appear for a newly detected game, reading pauses until one is confirmed. **Configurar jogos e arquivos locais** remains available for unsupported layouts or manual corrections. TENOKE is detected from `tenoke.ini` and `SteamData/user_stats.ini`; achievement names and descriptions are read directly from `tenoke.ini` when present. A compatible `steam_settings/achievements.json` can also supply definitions. Known CODEX, RUNE, OnlineFix, Goldberg/GSE, EMPRESS, RLD, CreamAPI, SmartSteamEmu, SKIDROW, Razor, SteamData, 3DM and ALI213 paths are checked. Only achievements that match local definitions are sent. The local source is used when another enabled source has not already supplied achievements for the same game. Missing definitions, unsupported formats, inaccessible folders, and scan limits can prevent automatic detection.

Format and path research: [Hydra](https://github.com/hydralauncher/hydra) (MIT) and [Achievement Watcher](https://github.com/xan105/Achievement-Watcher) (LGPL-3.0); the reader is independently implemented.
