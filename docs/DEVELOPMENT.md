# Cueflow: development notes

A Windows music companion: one app over Spotify, YouTube Music and SoundCloud. It has two modes, the full-screen
**stage** and a **mini player**. Music plays in the services' own web players, hidden inside Cueflow (WebView2).
Only the player of the service that is playing stays loaded, so no music app has to run in the background.

Numbered screenshots of every feature: [docs/features](docs/features).

Stack: **C# / .NET 8** (WinForms host, WPF, WebView2), NAudio, Vortice (Direct3D 11) and TagLib#.

## Build and run

```powershell
dotnet build -c Release
```

```powershell
.\src\Cueflow.App\bin\Release\net8.0-windows10.0.19041.0\Cueflow.exe
```

## Diagnostics

| What | Effect |
|---|---|
| `--diag N` | Runs N seconds, writes `logs\diag.log`, exits cleanly. `--snap <dir>` adds snapshots of the mini player, its menus and the effects window. |
| `--queue-selftest`, `--clip-selftest` | Checks of the queue and of the clip matching. |
| `--settings-snap <dir> [lang]`, `--mini-snap <dir>` | Snapshots of the windows. |
| `CUEFLOW_STAGE=1`, `CUEFLOW_MUTED=1` | Start on the stage; mute the web players. |
| `CUEFLOW_STAGE_SCRIPT=file` | Drives the stage. Lines: `wait N`, `snap out.png`, `eval js` (stage page), `web js` (service page). |

## Files

Everything is in `%USERPROFILE%\Cueflow` (`Core/AppFolders.cs`). It is not in AppData on purpose: Windows gives programs
started from a packaged app a private copy of AppData, so sign-ins and settings differed depending on who started the app.

| Path | What |
|---|---|
| `config.json` | Settings, volume, mode, mini player position. |
| `queue.json`, `queue.json.position` | The queue and where the track stopped; restored paused. |
| `webview\`, `webview.services.json` | The web players' profile (sign-in cookies) and which services are signed in. |
| `library\`, `clips2.json` | Cached library lists and found clips. |
| `cueflow.db` | Lyrics cache, lyrics timing, saved desktop videos. |
| `logs\cueflow.log` | Log |

## Where things are

| Part | File |
|---|---|
| Stage | `Stage/StageController.cs`, `Stage/web/` (service logos come from Simple Icons, simpleicons.org, CC0) |
| Mini player | `Player/MiniController.cs`, `Player/MiniPlayer.cs` |
| Controls shared by both modes | `Media/Playback.cs` |
| Queue and refill | `Media/Queue/MixedQueue.cs` |
| Web players | `Streaming/WebPlayerProvider.cs`, `Streaming/WebPlayerScript.cs` |
| Library, search, suggestions | `Streaming/WebLibrary.cs` (reads the services' own pages; a site redesign can break its selectors) |
| Clips | `Stage/ClipFinder.cs` |
| Palettes and the mascot | `Assets/themes.json`, `Core/Themes.cs`, `Core/Mascot.cs` |

# History

The notes below describe earlier stages. The glass player, its skins and the lyrics window were
removed since, and the AppData paths moved to the folder above.

## Stage 1: done

| Module | Where | Notes |
|---|---|---|
| WASAPI loopback capture | `Audio/LoopbackAnalyzer.cs` | Shared-mode loopback on the default output (or `OutputDeviceId`). Analysis happens in RAM only, with no microphone. It follows default-device switches (speakers, headset, Sonar/Voicemeeter virtual outputs) and restarts when a USB or wireless headset is unplugged. |
| FFT + rhythm | `Audio/Fft.cs`, `LoopbackAnalyzer.GetFrame` | 2048-pt Hann, 512 hop. Bass is 20вЂ“120 Hz, mid is 250вЂ“2k Hz, high is 2вЂ“12 kHz, plus 32 log bands. Gain adjusts automatically and kick pulses follow `BassSensitivity`. After silence `IsIdle` stops the renderers (0 FPS). No FFT runs during silence. |
| SMTC | `Media/SmtcMediaProvider.cs` | Reads title, artist, album, cover and position, and sends Play/Pause/Next/Prev/Seek. It picks the source automatically (music before video, music apps before browsers), you can pin a source, and when a new source starts it pauses the old one or reports a conflict. |
| `MediaProvider` abstraction | `Media/IMediaProvider.cs` | SMTC, local files and the browser extension all implement it. |
| Afterglow tray | `Tray/*` | The cover sits in a ring that pulses with the kick. The icon is drawn at the DPI's small-icon size and old HICONs are destroyed, so nothing leaks. It runs at 24 FPS, or 8 FPS in Optimized mode, and stops at idle, on pause and when the screen is locked. The menu has controls, source, module toggles, language, settings, log and exit. |
| Shutdown guard | `Core/ShutdownGuard.cs` | Cleanup runs once on exit, logoff/shutdown, unhandled exception or native crash. The volume guard (Stage 5) runs here too. |
| Optimized mode | `Core/PowerSaver.cs` | Turns on when running on battery or with Energy saver on (`auto`/`on`/`off`). |
| Localization | `Core/Loc.cs`, `Localization/*.json` | Embedded JSON dictionaries that switch at runtime. 10 languages, see Module 8. |

## Stage 2: done

| Module | Where | Notes |
|---|---|---|
| Palette | `Imaging/Palette.cs` | K-Means in CIE LAB on a 48Г—48 cover picks primary, secondary, accent and deep colours. Colours morph in LAB over 1.5 s on track change and also tint the player glass. |
| Monitors | `Light/Monitors.cs` | `EnumDisplayMonitors` + `GetDpiForMonitor` give physical resolution (a 4K panel at 150 % shows as 3840Г—2160). |
| Local files | `Media/Local/*` | Tags and embedded covers come from TagLib#, with folder.jpg as fallback. Playback uses WASAPI shared output with Media Foundation and Vorbis decoders. There is a queue (play next, add, remove, reorder), Back history, repeat off/all/one and "start at 0:15". |
| MediaHub | `Media/MediaHub.cs` | One provider over SMTC plus local files. You can pin a source. When a new source starts, the old one is paused, or a conflict banner appears. |
| Glass player | `Player/PlayerWindow.*` | Windows 11 22H2+ uses the system acrylic with rounded corners; Windows 10 uses blur-behind. The desktop layer is owned by Progman and pinned to the bottom. That is meant to keep it visible after Win+D, above Wallpaper Engine and without flicker, but none of this has been tested yet. "Normal" and "always on top" layers are also available. Other features: source rail, header view switcher, search with Play next and Add to queue, liked songs, queue panel, compact strip, drag-and-drop. |
| Skins | `Player/Skins/*` | `IPlayerSkin` plus a registry. **Albums** (the glass Cover Flow with reflections and lazy cover loading) is done. The other 9 are registered as "coming soon". |

## Stage 3: done

| Module | Where | Notes |
|---|---|---|
| Native messaging host | `Browser/NativeHost.cs` | The same `Cueflow.exe` acts as the relay when a browser starts it with `chrome-extension://вЂ¦`. It moves length-prefixed JSON from stdio onto a per-user named pipe (`CurrentUserOnly`) and starts Cueflow if it is not running. The manifest is registered under HKCU for Chrome, Edge, Brave, Chromium and Vivaldi. The extension's ID is fixed by the `key` in its manifest; extra IDs can go in `ExtraExtensionIds`. |
| Bridge + browser provider | `Browser/BridgeServer.cs`, `Browser/BrowserMediaProvider.cs` | Several browsers can be connected at once. Each tab is a source and appears in the rail. While the extension covers a browser, that browser's SMTC session is hidden, so the same song is not listed twice. A closed tab stays as a paused source: Play reopens the last track in a background tab. |
| Browser extension (MV3) | `browser-extension/` | Covers YouTube Music, SoundCloud, Amazon Music, Apple Music on the web and Spotify Web. It reads metadata, currentTime, like state, sidebar playlists and the visible queue, and captures Amazon's synced lyrics for Stage 4. Play/pause/next/prev/seek/like and search run inside the tab. It suppresses "Leave site?", remembers the last track per site, and opens tabs with `active:false` so the browser never comes to the front. |
| Catalogs | `Media/Catalog/*` | `IMusicCatalog` behind the player's lists: local library, Spotify Web API, and the browser service. `CatalogHub` picks the one that matches the active source; anything else falls back to the local library. |
| Spotify | `Integrations/Spotify/*` | PKCE sign-in with a loopback redirect `http://127.0.0.1:43721/callback` and no client secret. You register your own free app and paste its Client ID into Settings. Covers playlists, Liked Songs, search, artist albums, album tracks, queue, like/unlike and play in context. If there is no active device, Spotify starts minimized and playback is sent to it. Without Premium (HTTP 403), the URI is handed to the desktop app instead. |
| Desktop apps | `Integrations/AppLauncher.cs` | Detects classic and Microsoft Store builds of Spotify, and the Store build of Apple Music. Apps are started minimized with `ShellExecuteEx` and `SW_SHOWNOACTIVATE`/`SW_SHOWMINNOACTIVE`. A 6-second focus guard sends the app back if it grabs the foreground anyway. If an app is missing, a banner appears and its Store page opens (`ms-windows-store://pdp/?ProductId=вЂ¦`). Paths go through Unicode APIs, so Cyrillic profile names are fine. |
| Per-app volume | `Integrations/AppVolume.cs` | For streaming sources, the player's volume slider sets the app's own session volume (`ISimpleAudioVolume`) on every active output, including Sonar's virtual devices. Local files keep Cueflow's own volume. |
| Player | `Player/PlayerWindow.*`, `Player/Skins/Skins.cs` | Lists, albums, playlists submenu, liked, search (debounced for services), queue and like all go through the active catalog. Launchers for Spotify and Apple Music sit in the rail. The banner is now a generic notice (conflicts, Premium, app missing). |
| Settings | `Player/SettingsWindow.cs` | The Spotify section has the redirect URI, Client ID, Connect/Disconnect and a dashboard link. The browser extension section explains installation, opens the extension folder and copies the extensions-page URL. |

### Installing the extension (developer mode)

1. Open `chrome://extensions` (or `edge://extensions`) and turn on **Developer mode**.
2. Click **Load unpacked** and pick the `browser-extension` folder.
3. Start Cueflow once, so it registers the native host. The extension connects automatically.

Tested here: a Python script plays Chrome's role through the real relay (`Cueflow.exe chrome-extension://вЂ¦`). Cyrillic metadata, position, playlists and queue reach the player; a closed tab stays as a paused source; disconnecting falls back to SMTC. Registry keys for all 5 browsers and the manifest were checked, and the Store build of Spotify was detected. Not tested: a real browser on the real sites (site markup changes over time, so the selectors in `content/main.js` are the part most likely to need updates), Spotify sign-in and playback (needs your Client ID), Apple Music, and Firefox (not supported: it uses a different extension and native messaging format).

## Stage 4: done

| Module | Where | Notes |
|---|---|---|
| Lyrics sources | `Lyrics/LyricsService.cs` | Lookup order: SQLite cache в†’ `.lrc` next to a local file or lyrics in its tags в†’ LRCLIB (exact match by duration, then search) в†’ lyrics the extension captured from Amazon Music в†’ Genius. A synced version beats plain text from an earlier source. Misses are cached for 2 days, so the network is not asked on every play. |
| Genius | same file | Genius' bot protection answers Windows' HTTP client with 403, so the automatic Genius step usually finds nothing. Cueflow does not try to get around that. In **Other lyrics**, *Open on Genius* opens the search in your browser and *Paste lyrics* takes the words from the clipboard (LRC time tags make them synced). The page parser was tested on a saved Genius page. |
| LRC parser | `Lyrics/LyricsModel.cs` | Handles several timestamps per line, `[offset:]`, enhanced word timing `<mm:ss.xx>`, and section headers (`[Chorus]`). Text in brackets вЂ” `(yeah)`, `(uh)`, backing vocals вЂ” becomes **adlibs**, which every style shows rising beside the main line. |
| Lyrics window | `Lyrics/LyricsWindow.cs`, `LyricsView.cs` | A separate glass window, so a compact player keeps its lyrics. It shows the cover with **Other lyrics** under it; the cover can be turned off for words only. Right-click for style, *Lyrics TimingвЂ¦*, other versions, search again, text size, layer and hide. Plain-text lyrics scroll. A pulsing note with a countdown fills long instrumental breaks and the intro. |
| 8 styles | `Lyrics/LyricsView.cs` | Fisheye (lens), Spread (letters fly together), Karaoke (smooth fill, word-timed when the LRC has it), Typewriter, Neon (glow that breathes with the bass), Echo, Glitch (RGB split and slices on kicks), Cinema (letterbox subtitles). Text layouts are cached per line and drawn by WPF on the GPU. The frame loop runs only while the window is visible and the song plays, at 30 FPS in Optimized mode. These are WPF drawing, not custom SDF shaders. |
| Timing editor | `Lyrics/LyricsDialogs.cs` | В±10/100/500 ms for this song or for all songs, applied live and saved in SQLite. |
| Database | `Core/AppDatabase.cs` | `%LOCALAPPDATA%\Cueflow\cueflow.db` (WAL) holds the lyrics cache, chosen versions, offsets and saved videos. |
| Live video wallpaper | `Wallpaper/WorkerW.cs`, `VideoWallpaper.cs` | Sends `0x052C` to Progman, then parents a child window into the WorkerW behind the icons (classic layout and the 24H2 layout inside Progman). Muted, looping, hardware-decoded video (Media Foundation via `MediaElement`) fills the screen edge to edge with an aspect-correct crop. It fades in over your wallpaper and fades back on pause, on stop and on exit; with no video up, the layer is destroyed. Primary monitor or all monitors. |
| Video choice | `Wallpaper/WallpaperController.cs` | Picks your chosen clip, then the clip saved for this song, then another video by the same artist (so unreleased songs get one too). The video starts with the song. Short pauses don't flash the wallpaper (1.5 s grace). Decoding pauses while a maximized window covers the desktop or the screen is locked. Nothing appears at startup or without a matching video, so your wallpaper and Wallpaper Engine stay as they are; when one is up, Cueflow sits above Wallpaper Engine's layer. |
| Player controls | `Player/PlayerWindow.*`, `Wallpaper/VideoManagerWindow.cs` | Dots above the covers switch between this artist's videos. **+** adds one for this song or for any song by the artist (dropping a video file on the player does the same). A field to type the artist appears when the source doesn't report one. The manager lists all videos (show now, use for all the artist's songs, show file, remove). |

Tested here:
- **Lyrics.** For a simulated YouTube Music tab playing *HUMBLE.*, LRCLIB returned synced lyrics (68 lines, 34 adlibs), and the current line followed the position. Fisheye, Karaoke, Neon and Glitch were checked on screenshots. The Genius parser was checked offline on a saved page.
- **Video wallpaper.** The video opens 0.3 s after the song starts, fades to full opacity, loops, and hides after a pause. It attaches to `WorkerW` inside `Progman`.

Not verified:
- whether the video is actually visible under the icons, because the desktop was covered during testing and screen capture can't see this layer;
- multi-monitor;
- Wallpaper Engine running alongside;
- Amazon Music's real lyrics format;
- the Spread, Typewriter, Echo and Cinema styles on screen.

Memory goes up by roughly 150вЂ“200 MB while a 1080p video wallpaper plays (Stage 5 measured it; see below). Local AI timing (Whisper/forced alignment) is not done.

## Stage 5: done

| Module | Where | Notes |
|---|---|---|
| Effects chain | `Audio/Dsp/EffectsProcessor.cs` | 10-band EQ (31 Hz вЂ¦ 16 kHz; shelves at the ends, peaks between), pitch shift with tempo kept (phase vocoder), 8D rotation (equal-power pan, interaural delay, darker sound from behind), ping-pong echo, Freeverb reverb, and a soft limiter so boosts never clip. Parameters reach the audio thread as snapshots, with no locks. |
| Presets and speed | `Audio/Dsp/EffectsEngine.cs` | **Nightcore** (speed Г—1.25: pitch and tempo up), **Slowed + Reverb** (Г—0.82 with a large room), **8D Audio**, **Bass Boost**, **Echo**. Touching any control turns the preset into *Custom*. Speed is vinyl-style varispeed (Catmull-Rom); the position and the lyrics follow the original song time. Settings live in `config.json` в†’ `Effects`. |
| Effects panel | `Audio/Dsp/EffectsPanel.cs` | A column beside the lyrics, opened from **рџЋљ Effects** under the cover, from the lyrics menu or from the player's в‹Ї menu. It has on/off, presets, the 10 EQ sliders, reverb, pitch (semitones), speed, echo and 8D. Drag a slider, use the wheel, or double-click to reset. |
| Other apps | `Audio/Dsp/CableRouter.cs`, `Audio/AudioRouting.cs` | Windows doesn't let another program process an app's audio in place, and capturing an app whose volume is 0 or muted records silence (measured). So the ticked apps (Spotify, Apple Music, Chrome, Edge, Firefox, Brave, Opera) are sent to a **virtual cable** such as VB-CABLE or Voicemeeter, using the per-app output setting from Windows Settings. Cueflow listens to the cable, applies the effects, and plays the result on your real output with about 50вЂ“120 ms delay. Live audio can't change tempo, so *Speed* becomes pitch there. Without a cable, the panel says so, and effects apply to Cueflow's own playback only. |
| Volume guard | `Audio/VolumeGuard.cs` | Before Cueflow first changes an app's session volume or mute (the player's volume slider for streaming apps) or its output device, the original state goes to `volume-guard.json`. That state is put back on exit, on logoff or shutdown (`WM_QUERYENDSESSION`/`WM_ENDSESSION`), on an unhandled exception and on a native crash (`SetUnhandledExceptionFilter`), all through the shutdown guard. If the process was killed outright, the next start repairs it. If the app was closed at that moment, Cueflow retries every 10 s for an hour as the app comes back. |
| Clear your desk | `Desk/DeskClearer.cs` | The рџЊ™ button in the player header (also in the tray) minimizes every other app window without activating anything. The wallpaper, the Cueflow player and the lyrics stay. Press again to bring the same windows back in their old order (only the top one is activated); they also come back if Cueflow exits. `DWMWA_CLOAK` only works on a program's own windows, so other apps are minimized instead. |
| Stickers | `Stickers/StickerMaker.cs`, `Stickers/StickerLayer.cs` | Drop a photo on the player, or use в‹Ї в†’ *Add stickerвЂ¦*. **UВІ-Net** (`u2netp`, ONNX Runtime on the CPU) cuts out the subject; the result is cropped and saved as PNG. The model is downloaded once (URL in `config.json` в†’ `Stickers.ModelUrl`; any UВІ-Net-shaped RMBG model works) and unloaded after each sticker. Drag a sticker to move it, use the wheel to resize, Ctrl+wheel to rotate, and right-click to pin it to the player, the cover, the clock or the playlist (it then follows that element and hides with it) or to remove it. Menus are separate windows, so they always open above stickers, and stickers step behind the search results and notices while those are open. |

Tested here:
- **Effects** (offline, `Cueflow.exe --fx-render in.wav out.wav <preset> [semitones]`) on a 440 Hz tone:
  - Nightcore в†’ 550 Hz, 6 s в†’ 4.8 s;
  - Slowed в†’ 361 Hz, 7.32 s;
  - pitch +12 в†’ 880 Hz with the same length;
  - 8D sweeps left в†’ right;
  - no NaNs, peaks under 0.6;
  - processing costs 1вЂ“2 % of real time (8 % with pitch shift).
  
  In the app, Nightcore playback moved the position Г—1.25, and the panel was checked on a render.
- **Process-loopback probe.** An app captured at volume 0 or muted records RMS 0.0000. That is why routing goes through a cable.
- **Per-app output.** Routing set, read back and reset on a playing process. Processes with no audio session are refused by Windows, so the router skips them quietly.
- **Volume guard.**
  - Normal exit: volume and mute come back.
  - Unhandled exception: cleanup runs, nothing is left on disk.
  - `FailFast` (hard crash): the file stays, and the next start puts the volume back and deletes the file.
- **Clear your desk.** Two test windows were minimized and then restored.
- **Stickers.** The test picture was cut out cleanly in 0.8 s (model download 1 s). Stickers pinned to the cover and to the window were checked on a render.
- **Stress test.** Light, player, lyrics with the effects panel, 8D + reverb + pitch + EQ, and a looping video wallpaper ran together for 3 minutes on an Intel UHD with a 144 Hz display.
  - Working set held at 430вЂ“457 MB, private bytes at 343вЂ“369 MB, with no growth.
  - Threads and handles were stable.
  - CPU was about 2 % of all cores.
  - Broken down by module:

    | Module | Cost |
    |---|---|
    | Effects | +0.8 % CPU |
    | Video wallpaper | +190 MB, almost no GPU |
    | Edge Light | about 20 % GPU at 144 FPS, down to 7.5 % after the new 60 FPS cap |

Not verified:
- routing through a real virtual cable, because none is installed on the test PC (the routing API itself works);
- logoff and shutdown with an app volume changed (the same cleanup path as the tested exits);
- real photos for stickers;
- the moon button on a full desktop of real apps.

The video wallpaper's memory comes from WPF's `MediaElement` frame copies. A Media Foundation в†’ Direct3D swap chain would cut it, but that is a rewrite of the wallpaper layer, so it is left for later.

## Module 8: done

| Part | Where | What |
|---|---|---|
| Languages | `Localization/*.json`, `Core/Loc.cs` | **en, uk, de, fr, es, pt-BR, tr, ko, ja, zh-CN.** Tray в†’ Language switches the whole UI at once, with no restart. A key missing from a translation falls back to English, so brand names (Nightcore, Edge Light, Client IDвЂ¦) are simply left out. With no language set, the Windows UI language is used, matched by prefix (pt-PT в†’ pt-BR, zh-TW в†’ zh-CN). A new language is one more JSON file with a `language.name` key. |
| Licence | `License/LicenseService.cs`, `License/LicenseFormat.cs` | Keys are signed offline: `CUEFLOW1.<payload>.<ECDSA P-256 signature>`. The app checks the signature against the public key built into it, so activation needs no internet and a slow Windows start can never drop it. If `config.json` в†’ `License.CheckUrl` is set, the app also asks that server 2 minutes after start and then daily (8 s timeout). Only an explicit `{"status":"revoked"}` deactivates; timeouts, errors and garbage answers keep the licence. `IsPro` is ready for gating features, but nothing is gated yet. |
| Licence tool | `tools/LicenseTool` | `dotnet run --project tools/LicenseTool -- newkeys` makes a key pair in `%APPDATA%\Cueflow-license-keys` (outside the repo: **never commit `private.pem`**) and prints the public key to put into `LicenseService.PublicKey`. `issue "Name" [edition] [days]` makes a key, `verify <key>` checks one. |
| Updates | `Update/Updater.cs` | Reads GitHub Releases from `config.json` в†’ `Update.Repository` (`owner/name`, also editable in Settings). Drafts are skipped, and so are prereleases unless you opt in. The first check runs 90 s after start, then daily; Settings has *Check now*, *Install* and *Skip this version*, and the tray shows *Update to X*. The `.zip` must come with a SHA-256 (GitHub's asset digest or a `<zip>.sha256` asset), or it is refused. The new version waits for the old one to exit, copies itself over it with a backup (rolled back on any error; UAC prompt if the folder is not writable), and restarts. |
| Release | `tools/pack.ps1` | `powershell -File tools\pack.ps1` publishes win-x64 and writes `dist\Cueflow-<version>-win-x64.zip` plus `.sha256`; upload both to a GitHub release tagged `v<version>`. The version comes from `<Version>` in `Cueflow.App.csproj`. The zip is about 16 MB and needs the .NET 8 Desktop Runtime. |

Tested here:
- **Licence:** a tampered key is refused; a key pasted with spaces and line breaks activates; a restart with no network reads it back in 4 ms; a server that answers 500 or garbage, hangs past the timeout or does not exist keeps the licence; `revoked` deactivates and stays so after a restart; an expired key shows as expired.
- **Updates** against a mock GitHub API: 0.5.0 в†’ 0.6.0 installed (68 files) and restarted, a 0.7.0-beta prerelease was ignored, a wrong SHA-256 was refused, and a release made by `pack.ps1` (with a `.sha256` asset) installed.
- **Languages:** every file has the same keys and placeholders as English; the player and Settings were rendered in Japanese.

Not verified: a real GitHub repository (none is set yet), the UAC path into `Program Files`, and review of the translations by native speakers.

## Module 9: listening, history and tools (December 2026)

- **Sound.** Loudness is evened out between tracks and services: each track's level is measured from the system output, and its web player's volume is set to match. A crossfade between tracks (1вЂ“12 s) can be switched off. Both are under Settings в†’ Sound.
- **History and statistics.** Every track that played for at least 30 s (or half its length) is written to `plays.jsonl`, whatever service played it. The stage's clock button opens the history with search, play and "+", and statistics for a day, week, month, year or all time: top artists, top tracks and the time listened.
- **Radio from this track.** The radio button in the player bar fills the Auto queue with the service's own "more like this" for the playing track.
- **Mixes for you.** The library shows each service's personal mixes from its home page: Spotify's Daily Mix, Discover Weekly and artist mixes; YouTube Music's Supermix, My Mix and Recap; SoundCloud's Mixed for you, moods and artist stations.
- **Spotify Canvas.** When Spotify shows a looping video for the track, the stage plays it behind everything when there is no music video.
- **Clips.** When a song has no official video, a live performance of it is looked for (not a whole concert, not a cover).
- **Lyrics.** Genius refuses programs (HTTP 403), so it is no longer asked automatically. It stays in "Other lyrics", and its page opens in the browser. The stage's search also finds liked songs by a line of their words. To make that possible, the words of liked songs are fetched slowly from LRCLIB in the background (one song every 6 s, when lyrics are on).
- **Karaoke.** Ctrl+Alt+K, or the look panel: the lyrics fill the screen. Esc or a click brings the stage back.
- **Light mode.** The stage can run without blur and animations (Settings в†’ Stage).
- **Hotkeys** across the system (can be switched off):
  - Ctrl+Alt+в†’ / в†ђ for next / previous
  - Ctrl+Alt+Space for play / pause
  - Ctrl+Alt+L to like
  - Ctrl+Alt+T for lyrics
  - Ctrl+Alt+K for karaoke
  - Ctrl+Alt+S for the stage
- **Own playlists to a file and back.** The edit dialog saves a playlist as Cueflow JSON (with every service's track ids) or as an "Artist - Title" text list. The new-playlist dialog opens either of these, or an .m3u; tracks known only by name are looked up.
- **Icons** for history, radio and statistics come from [Lucide](https://lucide.dev) (ISC licence).

New text is in Ukrainian and English only; the other languages fall back to English for now.

Fixes from the same round:

- **Tracks that started over and over.** With the Spotify app open, the app shows what the account plays, so also Cueflow's own track. Cueflow took it for another player and paused it, which paused the account and so Cueflow itself. Two Spotify sources now never pause each other (`MediaHub.SameAccount`, covered by `--queue-selftest`).
- **False "needs a browser" for Spotify.** A licence of the previous track, closed while the next one started, was taken for a DRM failure and remembered. It no longer counts, and nothing counts once the page has played.
- **Crashes from one bad tick.** An exception on the window's thread closes the app, so the timers that run every 0.1вЂ“1 s now log a failure and go on (`Core.Safe`). The same goes for signing in from Settings.
- **Covers and the library cache.** A failed cover download is no longer remembered as "no cover", and two loads of one cover no longer collide. The library cache is written whole or not at all.
- **Lyrics.** The background fetch no longer marks a song as "no lyrics" when only LRCLIB was asked: the services still get their turn. The search by words runs off the window's thread.
- **Memory.**
  - The stage sleeps (`TrySuspendAsync`) when a full-screen window has covered it for 10 s.
  - YouTube's clip player is dropped after 20 s without a clip.
  - Reading pages close after 6 s idle instead of 20 s.
  - .NET runs with `GC.ConserveMemory`.
- **Lock screen player.** Cueflow has its own entry in Windows' media controls (`Media/LockScreenPlayer.cs`): on the lock screen (Win+L) and in the volume flyout, with cover, title, time and working play/pause, next and back. It can be turned off in Settings. No app may draw a window over the lock screen itself.
- **No "Leave site?" dialogs.** Hidden pages and the stage never show a page's dialog (`WebPlayerHost.Quiet`).
- **Every press shows at once.**
  - Play/pause, next, back, a seek and a chosen track change the stage and the mini player at once.
  - The services' slower reports, which still describe what was before, are held off for a few seconds (`Want` in stage.js; `SeekTarget` in the web player).
  - While a chosen track opens, its time stays at zero and the play button breathes.
- **Faster first track.** The page of the track Cueflow was closed on loads, muted and paused, 6 s after start, so the first play takes about 2 s.
- **The sound stays in Cueflow.** Spotify plays an account on one device at a time. With the Spotify app open, its page only steered the app, so Cueflow's volume, fades and level did nothing. Before it presses play, the page now picks "This browser" in Spotify's own device list (`takeover` in WebPlayerScript).
- **One volume.** The slider shows and sets Cueflow's own volume. It used to show the Windows mixer level of whatever app played, which stood at its maximum while that app's own slider was low.
- **No extra media icons.**
  - Cueflow's hidden pages no longer register with Windows' media controls (`HardwareMediaKeyHandling` off). Each one showed up in the taskbar's media icons with its site's logo.
  - Cueflow's own entry, the lock screen player, takes the media keys.
- **Fewer open pages.**
  - A service page that has gone silent closes after 90 s instead of 8 minutes.
  - A page stays open only for the very next track, not for any of the next three. Later tracks get their page loaded 45 s before their turn.
  - Each such page holds 300вЂ“400 MB.
  - The stage script verb `mem` writes every page process with its memory and pages to the log.
- **Spotify Canvas.** It never reached the stage, because the page script asked for the site id `spotify` instead of `spotifyweb`.
- **Two players of one account.** With the Spotify app open, Cueflow waits longer before it loads a silent page again, and stops pressing once the app plays the track. Two players of one account took the track from each other. A track that goes back to zero by itself is written to the log.
- **Animations.** Sheets, menus and dialogs fade and rise in and out, and the rows of the history and the artist card come in one after another. Buttons react to a press. Reduced motion and light mode turn all of this down.

## Module 10: Cueflow (December 2026)

- **Mascot.** The mascot (a fan of cards with a pause
  sign) is the app icon, and it is drawn in code (`Core/Mascot.cs`) for the tray, where its side cards spread out while music plays.
  Internal names (the `Cueflow.Bridge` pipe, the video wallpaper window class) were kept so nothing outside breaks.
- **Start animation.** While the stage loads, soft colour blobs drift behind the mascot, whose cards fan out and breathe, with the name under it.
  It fades out once the first state arrives (at least 1.4 s, at most 8 s).
- **Colours.** The UI's colours always follow the playing track's cover. The mascot, the window icons and the shortcuts
  are drawn in Cueflow's one palette, silver; there is no palette picker.
- **Carousel: choosing is not playing.** Arrows, the wheel and swipes only turn the covers. Enter, a click on the middle cover's button or
  the play button starts the chosen track. The playing track keeps its own mark (an accent ring and a small equaliser). After 12 s without a
  touch the carousel turns back to what plays.
- **A predictable queue.** "+" asks: **Play next** or **Add to the end**. Tracks added by hand stand before the automatic suggestions in one
  list, marked with an accent bar, with a line where the suggestions start. Each addition shows "Undo" for 6 s (`MixedQueue.PlayNext`,
  `AddNext`, `Withdraw`; covered by `--queue-selftest`).
- **Two ways to show the stage:** an ordinary window, or the whole screen, over the taskbar, like any full-screen app.
  Cueflow always starts as a window; launching it again brings the window back. The stage and the mini player both minimize.
  The tray switches between the two.
- **The app's own buttons** (look, settings, the way the stage is shown, mini player) sit in the top right corner, apart from the
  music buttons. The start animation plays only the first time the stage opens in a run of the app.
- **Mini player** redesigned as a card: the mascot and name, a pin, three covers with the current one framed, the title, and the playing
  platform in place of a Play button (its menu opens from there).
- **Faster.**
  - The stage starts at once (the start animation covers the load) instead of after 1.5 s; sign-in checks start after 1.5 s instead of 4 s,
    and the last track's page is prepared after 2.5 s instead of 6 s.
  - The queue file (thousands of tracks) is written off the window's thread, and only the newest of several quick saves is written.
  - The whole queue is no longer sent to the stage every 10 s while Cueflow's own queue plays; it is sent when it changes.
  - .NET uses background garbage collection again, so a full collection no longer freezes the window.
  - More fixes from a profiling pass: shorter waits on track switches, the lock screen picture drawn off the window's thread
    as JPEG, cached liked lists and sign-in state for search, quicker artist pages.

## Roadmap

2. ~~Edge Light overlay (click-through D3D/DirectComposition window, first 5 shaders, LAB K-Means palette), glass player (Albums skin, local files).~~
3. ~~Browser extension (MV3) with Native Messaging, plus Spotify background integration.~~
4. ~~Lyrics (LRCLIB в†’ Genius cascade, 8 styles, timing editor) and WorkerW video wallpapers with a Wallpaper Engine check.~~
5. ~~DSP (10-band EQ, Nightcore / Slowed+Reverb / 8D) with guaranteed volume restore, ONNX stickers, *Clear your desk*, RAM/GPU stress tests.~~
8. ~~Languages (10), offline-safe licence keys, auto-update from GitHub Releases.~~
