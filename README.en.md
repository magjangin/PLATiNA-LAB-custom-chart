[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# PLATiNA LAB Custom Chart Mod

A MelonLoader mod that adds custom songs and charts to [PLATiNA LAB](https://store.steampowered.com/app/3430470/).
Put song folders into the `hwa\` folder in the game folder, and a **CUSTOM** category appears on the song select screen, where you can play your own charts with your own audio, BGA and cover art.

> This is an unofficial fan mod. No game files or decompiled code are included in this repository.
> Custom songs are processed locally only and never send records to the server, so they do not affect the records or leaderboards of the original songs.

## Features

- **CUSTOM category** — Adds a blue `CUSTOM` tab to the song select screen.
- **Folder-based custom songs** — One song per `hwa\<song folder>\`. Title, artist, BPM, difficulty and level are set in `info.txt`.
- **Media replacement** — Replaces the cover image, the preview and in-game BGM (`music.ogg`/`music.wav`), and the BGA (`video.mp4`).
- **Automatic song length fitting** — Reads the length of the audio/video and extends the chart's end position, so the song plays to the end before moving on to the result screen.
- **Offline session** — Handles the server requests for starting and ending a custom song locally, so the game proceeds normally all the way to the result screen.
- **Offline standalone mode (optional, off by default)** — With `OfflineMode=1`, the game runs without the Steam client, login or game server. Ownership and unlock states of official songs use the values recorded when you last ran the game online through Steam (songs you do not own stay locked). See [Offline standalone mode](#offline-standalone-mode) below.
- **Overwriting charts of existing songs** — Dumps original charts to JSON and lets you replace them with edited JSON (hot reload).
- **Real-time judgment bar & key viewer overlay** — Provides an in-game overlay with a vertical/horizontal judgment bar, FAST/SLOW ms error display, and a key viewer that reacts to key input. The newest judgment is briefly brighter, and released keys fade out quickly (v1.10.0).
- **Autoplay & All Perfect support** — Autoplay and All Perfect (PERFECT HIGH) for custom songs only. Autoplay also works on official songs in offline mode.
- **Full multilingual and Chinese support** — Automatically detects UTF-8, Chinese GBK (CP936)/Big5, Japanese Shift-JIS and Korean CP949, and fully supports Chinese keywords (歌名/曲师/谱师/难度, etc.) and file names (封面/曲绘/音乐, etc.).
- **Automatic normalization of English spacing** — Automatically fixes abnormal spaces in English contractions (`you'  re` → `you're`, `don ' t` → `don't`).
- **Stability and memory management** — Prevents VRAM/RAM leaks at the source with an LRU cache for cover textures and explicit release of IL2CPP memory streams.

## Environment

| Item | Version |
| --- | --- |
| Game | PLATiNA LAB (Steam App ID `3430470`, Build ID `27621406`) |
| Engine | Unity `6000.3.28f1`, IL2CPP |
| Mod loader | MelonLoader `0.7.5` or `0.7.3` (net6) |

## Installation

1. Install [MelonLoader 0.7.5](https://github.com/LavaGang/MelonLoader/releases) in the game and run the game once (this generates the Il2Cpp assemblies).
2. Download the latest `PLATiNALAB.Mod.dll` from [Releases](https://github.com/magjangin/PLATiNA-LAB-custom-chart/releases) and put it into `<game folder>\Mods\`. (To build it yourself, see [Build](#build) below.)
3. When you launch the game, the `<game folder>\hwa\` folder and a sample song are created.

> **Notice (2026-12-23):** The game update released the same day (Build ID `27621406`) requires **v1.8.0 or later**. v1.7.4 and earlier do not work on the new build, and v1.8.0 does not work on the old one (`26909943`).

The changelog is in [CHANGELOG.md](CHANGELOG.md). The mod has been verified on a specific game build, so if the game has been updated, read [When the game is updated](#when-the-game-is-updated) first.

## Supported formats and limitations

| Item | Supported | Limitations |
| --- | --- | --- |
| Audio | `music.ogg` (Ogg Vorbis) or `music.wav` | The length must be readable for the song to play to the end. The length of Opus and MP3 cannot be read, so the song may end midway, and a warning is logged. |
| Video (BGA) | `video.mp4` | Ordinary MP4 whose `moov` can be read. The length of fragmented MP4 (undetermined length) cannot be read. |
| Cover | PNG, JPG | — |
| Chart | PPP JSON, BMS (`.bms/.bme/.bml/.pms`) | BMS tempo changes (`03`/`08`), measure lengths (`#mmm02`) and stops (`#STOPxx`) are supported (v1.9.0). `#RANDOM`/`#IF`/`#ELSE` (including nested ones) always convert only branch 1 (branch `N` when `#SETRANDOM N` is specified). |
| Judgment | 4-lane FourLines | Judgment of pitch notes has not been checked in-game. |

Changes to `info.txt` and to the song folder layout take effect only after you **restart the game** (the song list is read once at startup). Edits to chart (JSON/BMS), audio, video and cover files take effect on the next play without a restart.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| There is no CUSTOM tab on the song select screen | Look at the `[Health]` and `[Init]` lines in `MelonLoader\Latest.log`. If it says `필수 패치 누락` (missing required patch), custom song injection has been turned off because of a game update. |
| The song ends in the middle of the BGM/BGA | Check the log for the `음원 길이를 읽지 못했습니다` (could not read audio length) warning. Converting to Ogg Vorbis or WAV fixes it. |
| Notes overlap / only some of them appear | Check the `[BMS]` lines in the log (lane mapping, `#RANDOM` warnings) and specify the lanes in `info.txt`, such as `lanes = 16,11,12,13`. |
| Settings have no effect | Check the `[Config]` warnings (unknown keys, invalid values). The file is read again every time a song starts. |
| A song number (`hwa_NNN`) has changed | Numbers are stored per folder name in `UserData\PLATiNALAB\song_ids.json`. If you rename a folder, it is treated as a new song. |
| Official songs are locked in offline mode | The song is not in the ownership record (`UserData\PLATiNALAB\song_ownership.json`). Run the game online through Steam with `OfflineMode=0` and open the song select screen once, and the songs you own are recorded. Check the `[Ownership]` lines in the log. |
| Quitting from the menu does not work in offline mode | Before login (up to 3 minutes after startup) and for 15 seconds right after a server error is blocked, quitting is blocked so that the game does not shut itself down (`[SteamBypass] Application.Quit() 차단` (blocked)). Wait a moment and quit again. |
| I want to see the cause in more detail | Turn on `DiagnosticLogs=1` in `config.txt` and run the game again. |

## Making a custom song

```
PLATiNA LAB\
└─ hwa\
   └─ my_song\
      ├─ info.txt          Song information (required)
      ├─ chart_easy.json   Chart per difficulty (a template is generated automatically if missing)
      ├─ chart_hard.json
      ├─ music.ogg         BGM / preview (audio.ogg, 音乐.ogg, music.wav, etc. also work. With the same name, .ogg takes priority)
      ├─ video.mp4         BGA (bga.mp4, 视频.mp4 also work)
      └─ cover.png         Cover (thumbnail.png, 封面.png, 曲绘.png also work)
```

Each song folder gets a persistent number recorded per folder name in `UserData\PLATiNALAB\song_ids.json`, and is given an ID such as `hwa_001`, `hwa_002` … (adding or removing folders does not shift the IDs of existing songs).

### info.txt

The format is `key : value` or `key = value` (the Chinese/Japanese full-width symbols `：` and `＝`, the full-width commas `，` and `、`, the half-width comma `,`, and full-width difficulty/`lanes` values are all supported). Spaces inside keys (half-width, full-width, tabs) are ignored (`곡 제목` = `곡제목`, v1.5.27). macOS NFD-decomposed Korean BMS filenames and `._*` sidecar files are also handled safely; Korean, English and Chinese are all supported, and an empty title, artist, BPM or level is filled in automatically from the BMS header in the same folder (`#TITLE`, `#ARTIST`, `#BPM`, `#PLAYLEVEL`).

```
title  : My Song
artist : someone
bpm    : 150
난이도 : easy, hard
easy   = 3
hard   = 9
patterner : me
```

| Supported keywords (multilingual) | Description |
| --- | --- |
| `title` / `곡 제목` / `歌名` / `曲名` / `标题` | Song title |
| `artist` / `아티스트` / `曲师` / `作曲` / `艺术家` / `作者` | Artist |
| `bpm` | BPM. If missing, `#BPM` of the `.bms` in the folder is used |
| `난이도` / `difficulty` / `difficulties` / `难度` | Comma-separated list of difficulties (`easy`, `hard`, `简单`, `困难`, etc.) |
| `<difficulty>` | Level of that difficulty (e.g. `easy = 5`, `简单 = 8`) |
| `level` | Default level used for every difficulty whose level is not written (e.g. `level = 7`). Priority: `<difficulty>` → `level` → BMS `#PLAYLEVEL` → 1 |
| `patterner` / `패턴제작자` / `채보` / `谱师` / `谱面` | Chart author |
| `lanes` / `레인` / `轨道` / `键位` / `按键` | Channels corresponding to BMS lanes 1–4 (e.g. `16,11,12,13`) |

The game difficulty names you can use are `easy`, `hard`, `over`, `plus` and `testpattern`.
Other names (`normal`, `简单`, `困难`, `专家`, `进阶`, etc.) are normalized and mapped automatically to valid difficulties.

### Charts (JSON / BMS)

- **JSON charts**: JSON in the game's PPP format. The mod looks for `chart_<difficulty>.json` and then `chart.json`, and creates a template if neither exists.
- **BMS charts**: If the song folder contains `.bms/.bme/.bml/.pms`, it is converted and used on every play (hot reload).
  - Files per difficulty: A BMS whose file name contains a difficulty name (`song_hard.bms`, `song[HD].bms`, `曲_困难.bms`, etc.) is used; if there is none, the first BMS in name order is used. English names and aliases (`ez`, `hd`, `ex`, `sp`, etc.) must match a **whole word** separated by `_`, `[`, spaces, digits and so on (the `ex` in `next.bms` does not count). Exact difficulty names take priority over aliases.
  - Note roles are assigned by the `#WAV` keysound name:
    - Short note: `ShortNote.wav`, `단노트`, `单点`
    - Long note start: `LongNote 홀드 시작.wav`, `hold 시작.wav`, `HoldStart`, `长条开始`, `长按开始`
    - Long note end: `LongNote 홀드 끝.wav`, `HoldEnd`, `长条结束`, `长按结束`
    - Pitch note: `PitchNote.wav`, `피치`, `滑音`, `音高`
  - `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF` (`#IFEND`)/`#ENDRANDOM`: Nested branches are supported, and `#RANDOM` converts only **branch 1** (branch `N` when `#SETRANDOM N` is specified).

## Configuration file (SaveCustomKey/config.txt)

Running the game once creates `<game folder>\SaveCustomKey\config.txt`.
It is read again every time a song starts, so changes take effect immediately without restarting the game.

```ini
# Autoplay (1 = on, 0 = off)
# Works only on custom songs and in offline mode (OfflineMode=1).
AutoPlay=0

# All Perfect judgment manipulation (1 = on, 0 = off)
# To protect the server leaderboards, this works only on hwa custom songs.
AllPerfect=0

# Size scale of the judgment bar and key viewer (default 1, 0.5–4). If it is too small on 4K etc., try about 2
OverlayScale=1

# Show the real-time judgment bar
EnableJudgmentBar=1
JudgmentBarVertical=1
JudgmentBarSide=Center

# Color when a key is pressed (normal note keys; supports #RGB/#RGBA/#RRGGBB/#RRGGBBAA/R,G,B,A/color names)
EnableKeyViewer=1
KeyViewerPressedColor=#26BFD9D9

# Offline standalone mode (default 0 = off; read only when the game starts)
OfflineMode=0
OfflineNickname=PLAYER
# Either a 64-bit Steam ID number or a GUID works
OfflineUserId=76561197960265729

# Detailed diagnostic log patches (default 0 = off; set to 1 only when investigating a problem)
DiagnosticLogs=0

# Unattended in-game check (default 0 = off, read only at startup). For development: tools\smoke.ps1 turns it on and back off.
SmokeTest=0
```

You can add an end-of-line comment with `#` or `//` after a space following the value (`AutoPlay=1 # on`), and the full-width `＝` is also recognized as a separator (v1.5.23). Spaces inside keys are ignored (`Auto Play` = `AutoPlay`), and a `#` after a full-width space is also treated as a comment (v1.5.28).

New keys are not added automatically to an existing `config.txt`. Add only the lines you need yourself (missing keys use their default values).

## Offline standalone mode

Turn it on with `OfflineMode=1` and restart the game, and the following takes effect. When it is off (default), Steam and the server behave exactly as in the original game, and only custom songs are processed locally.

| Item | Behavior |
| --- | --- |
| Steam SDK & login | `SteamAPI.Init` and the like, as well as the login procedure, are treated as local successes. The nickname and ID come from `OfflineNickname`/`OfflineUserId`. |
| Game records | The start and result of **every song** are processed locally. No records are sent to the server, so nothing is left in the official leaderboards or records. |
| Ownership & unlocks of official songs | The values the game actually returned during online runs (`OfflineMode=0`) are recorded in `UserData\PLATiNALAB\song_ownership.json` and reproduced as they are. Songs without a record stay locked. |
| Server error pop-ups & forced shutdown | Blocks maintenance, not-logged-in and fatal server error pop-ups, and blocks `Application.Quit` only for 15 seconds right after them and before login. Quitting from the menu works as usual otherwise. |
| Story & tutorial | Skips the prologue and the tutorial. |
| Scene transition curtain | Cleans up the `ACCESSING..` curtain that stays closed because there is no server response. |

Recommended order: Run through Steam with `OfflineMode=0` → show the song list once on the song select screen → quit the game (records are saved) → change to `OfflineMode=1` and run.

## Overwriting charts of existing songs

1. Turn on `DumpCharts = true` under `[PLATiNALAB]` in `UserData\MelonPreferences.cfg`.
2. When you play a song, `UserData\PLATiNALAB\ChartDump\{songID}__{pattern}.json` is saved.
3. Put the edited file into `UserData\PLATiNALAB\CustomCharts\` under the same name, and it replaces the chart from the next play on.

## Build

The .NET 6 SDK is required:

```powershell
dotnet build mod\PLATiNALAB.Mod.csproj -c Release
```

If the game is installed in a different location, you can override it with `-p:GameRoot="C:\...\PLATiNA LAB"`. When the build finishes, the DLL is copied automatically to `<GameRoot>\Mods\` (if the game is running, only a warning is left and the build continues).

### Release (for maintainers)

First update the `MelonInfo` version in `Core.cs` and `CHANGELOG.md`, commit, and then:

```powershell
.\tools\release.ps1            # Build + harness verification
.\tools\release.ps1 -Publish   # The above + tag (v<version>) and publish a GitHub release (requires gh)
```

The only release asset is the mod DLL (`PLATiNALAB.Mod.dll`); no game files or decompiled code are included.

## When the game is updated

The mod has been verified on a specific game build (Build ID `27621406`, `GameAssembly.dll` 110,165,504 bytes). After an update, the `[Health]` line in `MelonLoader\Latest.log` reports the status at startup.

- `게임 빌드 ...와 다릅니다` (differs from game build ...) / `GameAssembly.dll ...바이트와 다릅니다` (differs from ... bytes): The game has changed. Rebuild the mod (most name and signature changes show up as compile errors).
- `필수 패치 누락` (missing required patch) or `[HookGuard] ... 훅을 끕니다` (turning off hook): That feature (or custom song injection) is turned off automatically, and the original game behavior is kept. It is designed so that playing normal songs is not affected.
- `[Init] ... 실패` (failed): Only that initialization step was skipped.

To check things without the game first, run `dotnet run -c Release` in `tools/interop-harness` (exit code 0 = pass. It checks hook targets, argument binding, JIT binding, field layouts, reflection fallback names, HookGuard keys, `[ModHelpers]` unit checks, and even the offline-only patch gates). The detailed checking order is in [`docs-en/update_resilience_audit.md`](docs-en/update_resilience_audit.md).

## Repository layout

| Path | Contents |
| --- | --- |
| `mod/` | Mod source code |
| `tools/interop-harness/` | Offline tool that verifies interop assemblies and hook targets without the game |
| [`docs-en/update_resilience_audit.md`](docs-en/update_resilience_audit.md) | Update resilience audit record and the checking order after a game update |
| [`docs-en/chart_format.md`](docs-en/chart_format.md) | Details of the chart (PPP JSON) format and BMS conversion rules |
| [`docs-en/hooks.md`](docs-en/hooks.md) | Specification of hooked methods |
| `docs/handover/` | Architecture rules (`architecture-and-conventions.md`), record of failed approaches (`dead-ends.md`), on-device check list (`next-steps.md`) |
| `AGENTS.md` | Development handover hub (target build, paths, core hooks, release rules) |
