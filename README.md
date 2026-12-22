<div align="center">

<img src="docs/images/logo.png" width="112" alt="Cueflow logo">

# Cueflow

**One music player for Spotify, YouTube Music, SoundCloud, Apple Music, Amazon Music and Deezer, on Windows.**

![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white)
![WebView2](https://img.shields.io/badge/WebView2-Chromium-4285F4?logo=googlechrome&logoColor=white)
[![Version](https://img.shields.io/github/v/release/Mariannndev/cueflow?label=version&color=555)](../../releases/latest)

[Українською](#українською) · [Features](#features) · [Getting started](#getting-started) · [Building](#building-from-source) · [Uninstalling](#uninstalling) · [Privacy](#privacy)

<img src="docs/images/stage.png" alt="The Cueflow stage: covers, queue, library, player and lyrics">

</div>

Cueflow plays your music through the **official web players** of the services you already use, hidden inside the app. You get one queue, one search and one look for all of them, without running five music apps. It doesn't download songs or work around anyone's copy protection: playback is the services' own players, signed in with your own accounts.

## Features

### 🎛️ The stage
- **A full player in a window, or on the whole screen** over the taskbar, like karaoke. Cueflow always starts as a window; the whole screen is one click away.
- **Cover carousel.** Scroll, swipe or use the arrow keys to look through the queue; browsing never interrupts what's playing. Press Enter or the cover's button to play.
- **Synced lyrics** under the player, or on the whole screen.
- **A big clock** and the song's **music video** as the background when one is found; otherwise the cover.
- **Colours from the cover:** the accents follow the artwork of each track.

### 📚 Queue, library and search
- **One queue across all platforms.** *Play next*, *Add to the end* and *Undo*; tracks you add by hand always come first. When the queue runs low, it fills itself with similar music.
- **Your libraries:** liked songs, playlists and artists of every signed-in platform.
- **One search** across all of them (press <kbd>/</kbd>).
- **History and statistics**, your own playlists, saving lists to a file and opening them again.

<p align="center"><img src="docs/images/platforms.png" width="820" alt="Choosing the platform to play from"></p>

### 🎵 Platforms
| Platform | Plays in |
|---|---|
| Spotify | open.spotify.com |
| YouTube Music | music.youtube.com |
| SoundCloud | soundcloud.com |
| Apple Music | music.apple.com |
| Amazon Music | music.amazon.com |
| Deezer | deezer.com |

You sign in on each service's real website, inside Cueflow. The platform menu lists only the ones you're signed in to, plus *Sign in to another platform*.

### 🪟 Mini player
<img align="right" src="docs/images/mini-player.png" width="360" alt="The mini player">

- A small card that stays on the desktop: the previous, current and next covers, the title and the artist.
- Like, open the stage, minimize, and a volume slider right on the card (click the speaker to mute).
- Right-click it to switch platforms or keep it on top of other windows.
- The track also shows in the Windows media controls, on the lock screen and on the taskbar thumbnail buttons.

<br clear="right">

### 🔊 Sound
- **Same loudness for every track and service** (each track is measured once and remembered).
- **Smooth transitions:** a fade out at the end of a track and a gentle fade in at the start of the next one.
- **Live video wallpaper** on the desktop while a song with a saved video plays.

- **Lyrics**: nineteen animated styles, 36 fonts, sizes up to 300 %, backing vocals in brackets shown aside, on the left, in the middle or on the right.
- **Backgrounds**: the music video or the cover alone; dots above the player pick another video of the song or of the artist.
- **Visualizer** in time with the music: bars, a ring around the cover, a wave, a glow, light ribbons or colour echoes; each with its own settings.
- **Stage layouts**: covers in a row, in a column at the side, a single one, or a fan that bends into an arc, with sliders for the spacing and the bend; every layout can shrink, blur and darken the covers beside the one in focus.
- **Stickers**: cut the subject out of a photo (on your PC) or add a photo as it is, then drag it, resize and turn it with handles, and give it an outline, a shadow, transparency, round corners or a mirror image.
- **Player looks**: glass, a slim capsule, a bar along the bottom, a large card, minimal or neon.
- **Artist mode**: the whole stage about one artist: their popular songs, their photo as the background and its colours, and their other videos when a song has none.
- **Island**: while the stage is minimised, a small capsule at the top of the screen shows the song; hover to open the controls and the lyric line. It can be moved or switched off.
- **Lyrics from Genius** too, when the other sources have none (often the case for Ukrainian songs).
- **Listen together**: open a room and give its link to friends; each of them hears the same song at the same moment from their own account. Works on one network; over the internet it needs port forwarding or a VPN.
- **Output device**: Cueflow can play through chosen speakers or headphones without changing other apps.
- **Settings search** (Ctrl+F in the settings window) and **your own hotkeys**: change, clear or reset each combination; volume up/down can have keys too.
- **"E" badge** on explicit tracks, and a **mark on the list's scroll rail** that jumps to the playing track.
- **Paste a link into search:** a Spotify, YouTube (Music) or SoundCloud track link becomes the result, ready to play or add.
- **Undo instead of "Are you sure?":** deleting a playlist happens at once, with Undo in the notice.
- **Sleep timer:** pause after 15–90 minutes or at the end of the track, with a soft fade.
- **Sound effects on the stage:** Nightcore, Slowed + Reverb, 8D, bass, echo, underwater, old radio, vocal removal, a wave equalizer and more knobs. Speed works everywhere; the other effects only where the service does not play protected (DRM) sound.

### 🌍 Languages
Ukrainian, English, German, Spanish, French, Japanese, Korean, Portuguese (Brazil), Turkish and Chinese (Simplified).

## Getting started

1. Install **Windows 10 (1809) or 11** and the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (already there on most Windows 11 PCs).
2. Open **PowerShell** (press <kbd>Win</kbd>, type `powershell`) and run:

   ```powershell
   irm https://raw.githubusercontent.com/Mariannndev/cueflow/main/install.ps1 | iex
   ```

   It downloads the latest release, checks its SHA-256 and adds Cueflow to the Start menu ([what the script does](install.ps1)). No administrator rights needed.
3. Open **Settings → Accounts** and sign in to the platforms you use.
4. Search for a song (<kbd>/</kbd>) or open your library, and press play.

> You can also download the `.exe` from [Releases](../../releases/latest) and run it. The file has no paid code-signing certificate, so for a file downloaded in a browser Windows shows
> "Windows protected your PC": choose **More info → Run anyway**. If Smart App Control is on, Windows 11 can block the app either way.

> Only one copy of Cueflow runs at a time: launching it again brings its window back.

## Uninstalling

Cueflow has no installer, so it is not in the Windows list of installed apps. To remove it:

1. Quit it: right-click the tray icon → **Quit Cueflow**.
2. In **PowerShell**, remove the program, its shortcuts, its start with Windows, its link to the browser extension and its temporary files:

   ```powershell
   Remove-Item "$env:LOCALAPPDATA\Programs\Cueflow" -Recurse -Force -ErrorAction SilentlyContinue
   foreach ($d in 'Programs', 'Desktop') { Remove-Item (Join-Path ([Environment]::GetFolderPath($d)) 'Cueflow.lnk') -ErrorAction SilentlyContinue }
   Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name Cueflow -ErrorAction SilentlyContinue
   foreach ($b in 'Google\Chrome', 'Microsoft\Edge', 'BraveSoftware\Brave-Browser', 'Chromium', 'Vivaldi') { Remove-Item "HKCU:\Software\$b\NativeMessagingHosts\com.cueflow.bridge" -ErrorAction SilentlyContinue }
   Remove-Item "$env:TEMP\.net\Cueflow*" -Recurse -Force -ErrorAction SilentlyContinue
   ```

   If you downloaded the `.exe` yourself, delete that file too. Unpin Cueflow from the taskbar and remove the browser extension if you added them.
3. Your data stays in `%USERPROFILE%\Cueflow`: settings, sign-ins, queue, history, stickers and **your own playlists**. Keep the folder if you may come back. To delete it for good:

   ```powershell
   Remove-Item "$env:USERPROFILE\Cueflow" -Recurse -Force
   ```

Your accounts and libraries in Spotify, YouTube Music and the other services are not touched.

## Building from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
git clone https://github.com/Mariannndev/cueflow.git
cd cueflow
dotnet build src/Cueflow.App -c Release
.\src\Cueflow.App\bin\Release\net8.0-windows10.0.19041.0\Cueflow.exe
```

To make a release zip (and its SHA-256 file) in `dist/`:

```powershell
.\tools\pack.ps1
```

### Project layout

| Folder | What's inside |
|---|---|
| `src/Cueflow.App/Stage` | The stage: a WebView2 window and its page (`Stage/web`: HTML, CSS, JS) |
| `src/Cueflow.App/Streaming` | The hidden web players, sign-in and the per-site page script |
| `src/Cueflow.App/Media` | Playback, the mixed queue, catalogs, lock screen and media controls |
| `src/Cueflow.App/Player` | The mini player, settings window and shared styles (WPF) |
| `src/Cueflow.App/Lyrics` | Finding and syncing lyrics |
| `src/Cueflow.App/Island` | The island at the top of the screen |
| `src/Cueflow.App/Together` | Listening together: the room and its guests |
| `src/Cueflow.App/Wallpaper` | The live video wallpaper |
| `src/Cueflow.App/Localization` | UI texts in 10 languages |
| `browser-extension` | An optional extension that connects players in your own browser |
| `tools` | Release packaging |

A detailed technical log of every module is in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Privacy

- **No passwords in Cueflow.** You sign in on the services' own pages; their sessions stay in Cueflow's local browser profile, like in any browser.
- **No servers of ours.** Everything (settings, queue, history, loudness and lyrics cache) is kept on your PC in `%USERPROFILE%\Cueflow`.
- **Official players only.** Cueflow plays what the services play for your account and doesn't download or decrypt music.
- **Listening together** connects your PCs directly, with no server in between. A room only tells what plays; its link holds the host's IP address and a random key, so give it only to people you know.

### What Cueflow connects to

Cueflow has no server and sends no usage statistics. These are the outside services it talks to:

| Service | When | What it gets |
|---|---|---|
| Spotify, YouTube Music, SoundCloud, Apple Music, Amazon Music, Deezer | You sign in, play, search or open your library there. Search and artist pages also read Spotify, YouTube Music and SoundCloud | What their own websites get in a browser: your account session, searches and what you play |
| The services' picture servers | A cover or an artist's photo is shown | The address of the picture |
| [LRCLIB](https://lrclib.net) | Lyrics are looked for: for what plays and comes next and, little by little in the background, for your liked songs, so that search finds them by their words (not when lyrics are turned off) | Artist, title, album and length of the song |
| [Genius](https://genius.com) | The other sources have no lyrics, or you search for them yourself | Artist and title |
| YouTube | A music video is looked for and shown (can be turned off in the settings), or you paste a YouTube link | Artist and title, and the video that is shown |
| Spotify Web API | Only if you connect your own Spotify developer app in the settings | What that connection needs: your searches and playback |
| GitHub | You make the first sticker cut out of a photo (the model is downloaded; the photo stays on your PC). Update checks, once a day (can be turned off in the settings), and an update you choose to install. The install command above | An ordinary download request |
| Your friends' PCs | You open or join a *Listen together* room | What plays and where in the song |

The pages are shown by Microsoft's WebView2 Runtime, the engine of Edge; its own connections are up to Microsoft. As with any website, each service also sees your IP address.

## Українською

**Cueflow** — музичний плеєр для Windows, що поєднує Spotify, YouTube Music, SoundCloud, Apple Music, Amazon Music і Deezer в одному вікні. Музика грає через офіційні веб-плеєри цих сервісів, приховані всередині програми, з твоїми власними акаунтами.

- **Сцена:** звичайне вікно або весь екран, карусель обкладинок, текст пісні, годинник і кліп на фоні. Кольори підлаштовуються під обкладинку.
- **Одна черга для всіх платформ:** «Грати наступним», «Додати в кінець», «Скасувати». Коли треків мало, черга сама доповнюється схожими.
- **Бібліотеки й пошук** по всіх платформах, де ти увійшов.
- **Міні-плеєр** на робочому столі, гучність, вподобання, керування з екрана блокування.
- **Однакова гучність** треків і плавні переходи між ними.
- **Острівець** вгорі екрана, **режим артиста**, вигляди плеєра, стікери з обведенням, тексти також з Genius.
- **Слухати разом:** кімната за посиланням, кожен слухає зі свого акаунта.
- Дані Cueflow зберігаються лише на твоєму ПК, паролів він не бачить.

Встановлення: відкрий **PowerShell** (натисни <kbd>Win</kbd>, введи `powershell`) і виконай команду. Вона завантажить останню версію, перевірить її та додасть Cueflow у меню «Пуск».

```powershell
irm https://raw.githubusercontent.com/Mariannndev/cueflow/main/install.ps1 | iex
```

Можна й завантажити `.exe` з [Releases](../../releases/latest). У файлу немає платного цифрового підпису, тому після завантаження через браузер Windows покаже «Windows захистив ваш ПК»: натисни «Докладніше» → «Однаково запустити». Якщо у Windows 11 увімкнено Smart App Control, система може заблокувати програму в обох випадках.

### Видалення програми

У Cueflow немає інсталятора, тому у списку встановлених програм Windows його не буде.

1. Вийди з програми: правою кнопкою на значку біля годинника → **Вийти з Cueflow**.
2. У **PowerShell** прибери програму, ярлики, автозапуск, зв'язок із розширенням браузера й тимчасові файли:

   ```powershell
   Remove-Item "$env:LOCALAPPDATA\Programs\Cueflow" -Recurse -Force -ErrorAction SilentlyContinue
   foreach ($d in 'Programs', 'Desktop') { Remove-Item (Join-Path ([Environment]::GetFolderPath($d)) 'Cueflow.lnk') -ErrorAction SilentlyContinue }
   Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name Cueflow -ErrorAction SilentlyContinue
   foreach ($b in 'Google\Chrome', 'Microsoft\Edge', 'BraveSoftware\Brave-Browser', 'Chromium', 'Vivaldi') { Remove-Item "HKCU:\Software\$b\NativeMessagingHosts\com.cueflow.bridge" -ErrorAction SilentlyContinue }
   Remove-Item "$env:TEMP\.net\Cueflow*" -Recurse -Force -ErrorAction SilentlyContinue
   ```

   Якщо ти завантажував `.exe` сам, видали і його. Відкріпи Cueflow від панелі завдань і прибери розширення з браузера, якщо додавав їх.
3. Твої дані лишаються в `%USERPROFILE%\Cueflow`: налаштування, входи, черга, історія, стікери і **власні плейлісти**. Якщо можеш повернутися до програми, залиш цю папку. Щоб видалити її назавжди:

   ```powershell
   Remove-Item "$env:USERPROFILE\Cueflow" -Recurse -Force
   ```

Твої акаунти й бібліотеки у Spotify, YouTube Music та інших сервісах це не зачіпає.

### До яких сервісів звертається Cueflow

Власного сервера в Cueflow немає, статистики використання він не надсилає.

| Сервіс | Коли | Що отримує |
|---|---|---|
| Spotify, YouTube Music, SoundCloud, Apple Music, Amazon Music, Deezer | Ти входиш, слухаєш, шукаєш або відкриваєш там бібліотеку. Пошук і сторінки артистів також читають Spotify, YouTube Music і SoundCloud | Те саме, що їхні сайти у браузері: сеанс акаунта, пошукові запити й те, що ти слухаєш |
| Сервери картинок цих сервісів | Показується обкладинка чи фото артиста | Адресу картинки |
| [LRCLIB](https://lrclib.net) | Шукається текст: для треку, що грає, для наступного і поступово у фоні для всіх вподобаних, щоб пошук знаходив їх за словами (не працює, якщо тексти вимкнено) | Артиста, назву, альбом і тривалість |
| [Genius](https://genius.com) | В інших джерелах тексту немає або ти шукаєш його сам | Артиста й назву |
| YouTube | Шукається й показується кліп (можна вимкнути в налаштуваннях) або ти вставляєш посилання на YouTube | Артиста й назву, а також відео, яке показується |
| Spotify Web API | Лише якщо ти підключив у налаштуваннях власний застосунок Spotify для розробників | Потрібне для цього: пошук і керування відтворенням |
| GitHub | Ти вперше вирізаєш стікер із фото (завантажується модель, саме фото лишається на ПК). Перевірка оновлень раз на день (можна вимкнути в налаштуваннях) і оновлення, яке ти вирішив встановити. Команда встановлення | Звичайний запит на завантаження |
| Комп'ютери друзів | Ти відкриваєш кімнату «Слухати разом» або заходиш у неї | Що грає і на якому місці |

Сторінки показує Microsoft WebView2 Runtime, рушій Edge; його власні з'єднання визначає Microsoft. Як і будь-який сайт, кожен сервіс бачить також твою IP-адресу.

Збірка: встанови .NET 8 SDK і виконай `dotnet build src/Cueflow.App -c Release`.

---

<sub>Cueflow is not affiliated with Spotify, Google, SoundCloud, Apple, Amazon or Deezer. Their names and logos belong to their owners.</sub>
