[한국어](../docs/hooks.md) · [English](hooks.md) · [日本語](../docs-ja/hooks.md) · [简体中文](../docs-zh-CN/hooks.md)

> This is a translation of the Korean document.

# PLATiNA LAB Hook Specification (Hooks)

List of methods currently hooked by the mod across Unity 6 (`6000.3.28f1`) IL2CPP interop assemblies (`Il2CppPlatinaLab.Main.dll`, `Il2CppPlatinaLab.DataModel.dll`, `Il2CppHighendGames.HEAudio.dll`, `Il2CppR3.dll`, `Unity.Addressables.dll`).

> **Verification Baseline:** Build `26909943` (`GameAssembly.dll` 107,589,120 bytes), v1.7.1, 72 `[HarmonyPatch]` (including 44 offline-only) + 3 dynamic `Locate` patches + 5 optional diagnostic patches.
> **Required patches (`ModHealth.s_requiredPatches`)** are marked in bold (**Required**). If any required patch is missing, custom song injection is automatically disabled.

---

## 1. Chart Parsing & Addressables Resource Key Redirect

| Class | Method | Patch Location / File | Role |
| :--- | :--- | :--- | :--- |
| `PatternParser` | **`Parse(PatternPlayer, Stream)`** (**Required**) | Prefix + Finalizer (`CustomCharts.cs`) | Stream replacement for custom songs (BMS/JSON) and existing song chart overrides |
| `PatternParser` | **`Parse(Stream)`** (**Required**) | Prefix (`CustomCharts.cs`) | Handles standalone stream parsing outside `Parse(PatternPlayer, Stream)` (including `CustomSongs.Current?.Key` custom song replacement) |
| 3 `IResourceLocator` implementations (`DynamicResourceLocator`, `ResourceLocationMap`, `ContentCatalogData+ResourceLocator`) | **`Locate(Object, Type, out IList)`** (**Required**, dynamic patch) | Prefix (`AddressableKeyRedirect.cs`) | Replaces custom song ID (`hwa_NNN`) in string keys with base song ID (UTF-16 native fast path) |

---

## 2. Custom Song Injection, Category & Lock Bypass

| Class | Method | Patch Location / File | Role |
| :--- | :--- | :--- | :--- |
| `SongListBuilder` | **`BuildNameBanners()`** (**Required**) | Prefix (`CustomSongPatches.cs`) | Triggers `hwa\` custom song/pattern injection into `SongDataManager` |
| `CategoryCacheFactory` | `CreateAll()` | Postfix (`CustomSongPatches.cs`) | Adds the `custom` category tab to the song select screen |
| `SongCategoryResourceCollection` | `GetDataSet(string)` | Postfix (`CustomSongPatches.cs`) | Creates UI resource set for the `custom` category (`CreateDirect` + reflection fallback) |
| `SongInfo` | **`IsHiddenFromDefaultList`** (Getter, **Required**) | Prefix (`CustomSongPatches.cs`) | Unhides custom songs (`false`) |
| `SongInfo` | **`IsAvailable()`** (**Required**) | Prefix + Postfix (`CustomSongPatches.cs`) | `true` for custom songs. Official songs: records original result to `SongOwnership` when online; replays recorded value when `OfflineMode=1` (`false` if absent) |
| `SongInfo` | **`IsNotOwned()`** (**Required**) | Prefix + Postfix (`CustomSongPatches.cs`) | `false` for custom songs. Official songs: online record / offline replay (`true` = not owned if absent) |
| `SongInfo` | **`IsLock()`** (**Required**) | Prefix + Postfix (`CustomSongPatches.cs`) | `EncryptedBool false` for custom songs. Official songs: online record / offline replay (locked if absent) |
| `SongInfo` | **`IsNewSongMarkTarget()`** (**Required**) | Prefix (`CustomSongPatches.cs`) | `EncryptedBool false` for custom songs and official songs under `OfflineMode=1` (no server NEW info); original for online official songs |
| `PatternInfo` | `GetPatternFileName()` | Postfix (`CustomSongPatches.cs`) | Returns base pattern filename for custom pattern resource filenames |
| `PatternPlayer` | `DetermineRunning()` | Prefix + Finalizer (`CustomSongPatches.cs`) | Holds clear presentation until chart end (`DurationMicroSec - 3s`) on custom songs |

---

## 3. Custom Media (Cover · BGM/Preview · BGA)

| Class | Method | Patch Location / File | Role |
| :--- | :--- | :--- | :--- |
| `CoverManager` | `GetCoverSprite(string)` | Postfix (`CustomMedia.Patches.cs`) | Replaces custom song cover image (LRU cache of 24, Unity 6 icall dual wrapper) |
| `PreviewSoundController` | `Play(string)` | Prefix (`CustomMedia.Patches.cs`) | Tracks currently previewed custom song and refreshes media cache |
| `PreviewSoundController` | `Stop()` | Prefix (`CustomMedia.Patches.cs`) | Immediately clears lingering `PreviewSong` reference on preview stop (prevents audio contamination and cache eviction blocking) |
| `SoundData` | `FromHEAudioClip(HEAudioClip, bool, Action)` | Prefix (`CustomMedia.Patches.cs`, unused `isLooping` arg unbound) | Replaces preview/in-game BGM with `HEAudioClip` built from `music.ogg`/`music.wav` (LRU cache of 8) |
| `BGAPlayer` | `SetClip(...)` | Postfix (`CustomMedia.Patches.cs`) | Switches custom song BGA to `video.mp4` URL mode (Unity 6 `set_url_Injected` dual wrapper) |

---

## 4. Offline Session (Server Blocking & Local Results)

| Class | Method | Patch Location / File | Role |
| :--- | :--- | :--- | :--- |
| `InGameSurface` | **`RequestGameStart(int)`** (**Required**) | Prefix (`OfflineSession.cs`) | Blocks server call and issues local session when starting custom patterns (and all patterns under `OfflineMode=1`) |
| `InGameSurface` | **`RenewGameSession(string)`** (**Required**) | Prefix (`OfflineSession.cs`) | Handles renewal requests for local session tokens (or under `OfflineMode=1`) with a local success response |
| `InGameSurface` | **`SendGameEnd(GameEndResult, PatternInfo)`** (**Required**) | Prefix (`OfflineSession.cs`) | Blocks server submission for custom songs (and all songs under `OfflineMode=1`), builds local result via `AccuracyV2Formula`/`MasteryV2Formula`. Even if hook is disabled, never sends to server if `LastStarted` is custom |
| `PlayDirector` | `Exit(bool)` | Prefix + Postfix (`OfflineSession.cs`) | Cleans up overlay, autoplay, and current song state on exiting a song |

---

## 5. Play Assist & Overlay (Autoplay · All Perfect · Judgment Bar · Key Viewer)

| Class | Method | Patch Location / File | Role |
| :--- | :--- | :--- | :--- |
| `PlayDirector` | `Awake()` | Prefix (`PlayAssist.cs`) | Hot-reloads `config.txt`, initializes overlay, applies autoplay (with `IsScorable` safeguard) |
| `PlayDirector` | `OnDestroy()` | Postfix (`PlayAssist.cs`) | Disables overlay, restores autoplay, calls `ModHealth.ReportPlay()` |
| `InGameSettingManager` | `Save()` | Prefix + Finalizer (`PlayAssist.cs`) | Restores/reapplies autoplay before/after saving so temporary autoplay values are not saved to the game config (Finalizer guarantees restore even on exception) |
| `PatternPlayer` | `ProcessJudgeResult(JudgeResult)` | Prefix (`PlayAssist.cs`) | Collects judgment bar offsets and applies custom-song-only All Perfect (`PerfectHigh`) |
| `PatternPlayer` | `ProcessTickResult(JudgmentType)` | Prefix (`PlayAssist.cs`) | Applies custom-song-only long-note tick All Perfect (`PerfectHigh`) |
| `PatternPlayer` | `ProcessInputEvent(InputEvent)` | Prefix (`PlayOverlay.KeyViewer.cs`) | Collects raw keycode input state for the key viewer |

*Note (`JudgmentType` enum)*: `Undefined`(0), `PerfectHigh`(1), `Perfect`(2), `Great`(3), `Good`(4), `Miss`(5).

---

## 6. Optional Diagnostic Patches (`DiagnosticPatches.cs`, applied manually only when `DiagnosticLogs=1`)

Not hooked normally; applied individually via `AccessTools.TypeByName` only when `DiagnosticLogs=1` is enabled in `SaveCustomKey\config.txt`.

- `PlayDirector.TrySaveScoreAndGameOver` (Prefix)
- `ErrorDialogCollection.APIServerError` (Prefix)
- `InGameSettingHelper.IsScorable` (Postfix)
- `PatternPlayer.SetPatternDataToPlay` (Prefix)
- `AbstractPreFilteredCache.UpdatePostProcessData` (Postfix)

---

## 7. Offline Standalone Mode (`OfflineMode=1` only, `[OfflineOnly]`)

Every Prefix/Postfix checks `Offline.Enabled` (read once at startup) on its first line and runs original game code untouched when disabled. Harness `[Offline]` verifies in the compiled DLL IL that this check is present and that patches targeting Steam/platform types carry `[OfflineOnly]`.

If any offline required patch (`ModHealth.s_offlineRequiredPatches`, **8 entries**: `SteamAPI.Init`/`InitEx`/`RestartAppIfNecessary`, `LoginProcedure.LoginAndLoadProfile`, `Platform.GetAuthToken`, `ErrorDialogCollection.ShowNotLoggedInDialogAndRestart`, `Application.Quit()`/`Quit(Int32)`) is missing when `OfflineMode=1`, startup logs `[Health] 오프라인 모드 필수 패치 누락` (custom song injection is not disabled). Harness `[Required]` cross-checks these names as well (audits 20 & 36).

| Target | Patch / File | Role |
| :--- | :--- | :--- |
| `SteamAPI.Init` / `InitEx` / `RestartAppIfNecessary` / `IsSteamRunning` / `RunCallbacks`, `SteamUser.GetSteamID` / `BLoggedOn` / `GetAuthTicketForWebApi`, `InteropHelp.TestIfAvailableClient`, `Platform.PlatformUserId` / `GetAuthToken` | Prefix (`SteamBypassPatches.cs`) | Succeeds SDK initialization and user ID without Steam client (`OfflineUserId`) |
| `LoginProcedure.LoginAndLoadProfile`, `LoginInitialize.Init`, `LoginSurface.LoginSteam`, `UserSurface.GetUserProfile` / `GetUnlockedFeatures`, `ContentsSurface.GetContentsAvailability` | Prefix (`SteamBypassPatches.cs` / `.Endpoints.cs`) | Login success + `RuntimeDatabase` offline profile (`OfflineNickname`), empty unlock/catalog availability responses. Marks `Offline.NoteBootCompleted` upon login completion |
| `RewardManager.Load` / `FetchAllUnlockStates`, `PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI`, `SocialSurface.GetScoreRecordsOfFocusedUsers` / `GetFollowingList` | Prefix (`SteamBypassPatches.GameFlow.cs`) | Returns completed empty results for reward/social APIs (prevents infinite wait). Success logged once per hook (`Offline.LogOnce`) |
| `HttpRequestInterceptor.IsCriticalError` / `HandleCriticalError`, `ErrorDialogCollection.FatalAPIServerError` / `APIServerError` / `ShowErrorForCode`(int, SurfaceResult) / `ShowNotLoggedInDialogAndRestart` / `ShowMaintenanceDialogAndQuit` | Prefix (`SteamBypassPatches.Endpoints.cs`) | Blocks server error popups, restarts, and quits. Calls `Offline.NoteBlockedError` each time; warning throttled per key every 10s (`Offline.WarnThrottled`) |
| `Application.Quit()` / `Quit(int)` | Prefix (`SteamBypassPatches.GameFlow.cs`) | `Offline.ShouldBlockQuit`: blocks only before login completes (up to 180s after startup) or within 15s after blocking an error — unless retried after 1.5s (audit 51) — allowing user menu quits. `Quit(int)` added in audit 20. Block warnings explain quit conditions per branch (audit 124) |
| `StoryManager.IsPrologueFirstHalfRead` / `IsPrologueSecondHalfRead` / `IsStoryRead`, `TitleDirector.LoadPrologueScene`, `TutorialLauncher.Enter`, `StorySequenceDirector.AskTutorialAndProceed` / `LoadTutorialScene` | Prefix (`SteamBypassPatches.GameFlow.cs`) | Skips prologue and tutorial |
| `AiringCurtainController.Leave`, `FadingCurtainController.Leave`, `SongSelectDirector.Awake` / `OnSceneVisible`, `DetailViewerManager.SetSong` | Postfix (`CurtainBypassPatches.cs`, `SetSong` args unbound) | Disables stuck closed `ACCESSING..` curtains. `SetSong` path is throttled to 1s, and if the prior cleanup found no curtains, skips full-scene searches until the next scene transition signal (`Awake` / `OnSceneVisible` / `Leave`) (audit 20) |
| `SectionController.Initialize` | Prefix (`CurtainBypassPatches.cs`, regardless of mode, binds only `patternInfo`) | Skips initialization for custom patterns (no section cache) |

---

## 8. Candidates Excluded After Initial Analysis (Reference)

- `PatternPlayer.SetMainTrackToPlay` / `PreviewSoundController` loader / `SoundData..ctor`: patch did not fire or IL2CPP backend init failed -> replaced with `SoundData.FromHEAudioClip`.
- `PlayDirector.LoadGame`: inlined into `LoadTargetPattern` so patch did not fire -> replaced with `IResourceLocator.Locate` key redirect.
- `InGameSettingHelper.IsAutoPlayMode` / `InputStateMachine.Interpret`: inlined at call sites -> replaced with `ExtraScheme.SetExtra` / `PatternPlayer.ProcessInputEvent`.
- `PatternPlayer.EvaluateVideo` / `UpdateFastSlow`: unused because `BGAPlayer.SetClip` / `ProcessJudgeResult` suffice.
