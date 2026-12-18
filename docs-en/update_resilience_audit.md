[한국어](../docs/update_resilience_audit.md) · [English](update_resilience_audit.md) · [日本語](../docs-ja/update_resilience_audit.md) · [简体中文](../docs-zh-CN/update_resilience_audit.md)

> This is a translation of the Korean document.

# Update Resilience Audit (2026-11-08)

Baseline: Game Build `25981392`, MelonLoader 0.7.3.

Evidence tags: **Measured** (verified by execution/decompilation) / **Inspected** (judged by reading code) / **General behavior** (known library behavior, not reproduced this time).
We have not experienced an actual game update yet. After applying fixes, a custom song was played through to the result screen to verify the normal path (`[Health]` log, 10 required patches + 3 `Locate` hooks, core hook invocations normal). The fallback paths themselves and the autoplay safeguard did not execute, so they are **unverified in-game**.

## Core Principle: A `try` Inside the Same Method Cannot Catch Missing Members

The mod DLL references compile-time interop types. If an update removes a member, **any method directly referencing that member fails at JIT time**, and the method body never starts executing.

**Measured:** Tested on pure .NET 6.0.36 by swapping in a library with a constructor, method, and field removed. In all three cases, not even the first line of the method ran, and exceptions were only caught in the caller's `try`.

```
[ctor]   OUTER caught: MissingMethodException
[method] OUTER caught: MissingMethodException
[field]  OUTER caught: MissingFieldException
```

**Rule:** When adding a fallback, isolate risky direct references into a separate `[MethodImpl(NoInlining)]` method and wrap the call site in `try`.

## Resolution Summary

| # | Issue | Status |
|---|---|---|
| H1 | Reflection fallback in `BuildLocalRecord` unreachable | **Fixed.** Split into `CreateRecordDirect` and `FillSnapshot` |
| H2 | Direct field references in `SetSongField` and `SetPatternField` | **Fixed.** Split out `*Direct` |
| Same structure as H1 | `CustomMedia.LoadImage`, `SetUrl` | **Fixed.** Separated standard path and icall path |
| H3 | Hardcoded autoplay enum constants; record protection relied solely on game | **Fixed.** Look up enum value by name; after applying, restore if `IsScorable()` is true or unverifiable |
| M3 | Custom songs injected even when required patches are missing | **Fixed.** `ModHealth` checks on startup and aborts injection if any are missing |
| M4 | Silent failure to detect uninvoked hooks | **Fixed.** Track Locate/Parse/Music/Video calls per custom song and warn on play scene exit |
| M5 | No game build check | **Fixed.** Compare `buildid` in `appmanifest_3430470.acf` against baseline on startup and log |
| L1 | Return value of `SafeSetFieldOrProperty` ignored | **Fixed.** Log warning on failure |
| L2 | Constructor iteration aborted on first exception; tried `(IntPtr)` constructor | **Fixed.** Per-candidate `try`; exclude `(IntPtr)` and copy constructors |
| L3 | Search failures not cached; cache not thread-safe | **Fixed.** `ConcurrentDictionary` + cache null results |
| L4 | Non-functional `<>` type filter | **Removed** |
| L6 | Empty `IsLock`/`IsNotOwned` Postfixes; uninvoked `SongListBuilder.Build` patch | **Removed.** Kept `Diag_*` for debugging |

## Intentionally Unmodified

- **M1 Unspecified `[HarmonyPatch]` parameter types:** If the game adds an overload, only that patch fails with `AmbiguousMatchException` (Measured: AccessTools). Specifying parameter types explicitly would also fail on more common signature changes, so we leave them unspecified.
- **M2 Prefix parameter name binding:** If a parameter name changes, that patch class fails at patch time (general behavior). Switching to `__0` positional parameters would turn a clean failure into silently receiving the wrong argument, so we keep name binding.
- **L5 `WrapAction`:** Purely for exception isolation, unrelated to update resilience. Behavior kept as-is.
- **Judgment enum:** `JudgmentType` etc. remain compile-time constants. All Perfect only runs on custom songs and the rest are display-only, so impact is small; rebuilding aligns with new values.

## What Is Done Well

- **Per-patch-class isolation:** `MelonBase.HarmonyInit` wraps each class in `try/catch`. Even if one patch fails, the rest still apply (Measured).
- **No dependence on auto-generated names or addresses:** Runtime code contains no `Method_Private_...` names or RVAs. RVAs exist only in comments and become invalid after an update.
- **Automatic data discovery:** Base song selection, valid difficulty keys, and `Locate` implementations are all discovered at runtime.
- **Value validation:** `JudgmentTimingMap` checks ranges and ordering, falling back to defaults if invalid.
- **Fail-safe direction:** All Perfect only activates when `CustomSongs.Current != null`.

## 2nd Review (2026-11-12): Strengthening Lambda Detection & Code Review Fixes

In-game: Ran the patched build and verified `[KeyRedirect]` 3 `Locate` patches and `[Health] 필수 패치 정상 (10종 + Locate 3건)`. Verified key replacement actually occurs via `__0`-bound Prefix during song select loading (`Cover/hwa_001.png` -> `Cover/wits_biz.png`, `Music/Preview/hwa_001.fmod.ogg` -> `Music/Preview/wits_biz.fmod.ogg`). In-game play (chart/BGM/BGA load) was not re-run with this build.

### Identifying Compiler-Generated Types/Methods (`InteropNames`)

Measured names rewritten by Il2CppInterop. Renamed types carry `[ObfuscatedName("original full name")]`.

| Original | Interop |
|---|---|
| `<>c`, `<>c__114`1` | `__c`, `__c__114`1` |
| `<>c__DisplayClass102_0` | `__c__DisplayClass102_0` |
| `<Start>d__15` | `_Start_d__15` |
| `<<BuildItems>b__17_0>d` (async lambda) | `__BuildItems_b__17_0_d` |
| `<<Awake>g__PreloadLazyObjects\|14_0>d` (async local func) | `ValueTypeCompilerGeneratedNPrivateSealed…Unique` (synthesized name) |
| `<>f__AnonymousType0`2`, `<>O`, `<>z__…`, `<x>e__FixedBuffer` | `__f__AnonymousType0`2`, `__O`, `__z__…`, `_x_e__FixedBuffer` |
| Lambda body `<get_AllLocations>b__8_0` | `_get_AllLocations_b__8_0` (no attribute on method) |

Detection order: 1) `<` in original name (last nested name of `ObfuscatedName`/`OriginalName`), 2) `[CompilerGenerated]`, 3) name patterns in the table above. Walks up enclosing types. Compares attribute names as strings without referencing attribute types directly, avoiding JIT failure if interop changes.

**Measured verification (offline harness, real interop assemblies):**
- 155 interop assemblies, 2,553 types with `<` in original name -> **using name patterns alone**: 0 missed, 0 false positives (same result even if attributes disappear).
- All 47 lambda-body (`_b__`) methods in `Unity.Addressables` detected.
- Initial patterns missed 115 types (async lambdas, synthesized names, FixedBuffers, etc.) -> 0 after adding patterns.

### Locate Discovery (`AddressableKeyRedirect`)

| # | Issue | Status |
|---|---|---|
| R1 | Not filtering lambda/closure types (nothing replaced `<>` filter removed in L4) | **Fixed.** `InteropNames.IsCompilerGenerated(method)` |
| R2 | Excluded `IResourceLocator` by name string only -> when omitted during rewrite, interface proxy matched as candidate (found via offline test) | **Fixed.** Interop generates IL2CPP interfaces as classes directly inheriting `Il2CppObjectBase` -> detect via non-inheritance of `Il2CppSystem.Object` or `NativeMethodInfoPtr_Locate_…_Abstract_…` field (`IsIl2CppInterfaceOrAbstract`) |
| R3 | Checked only parameter count (1–4) | **Fixed.** Strict match `bool Locate(Il2CppSystem.Object, Type, out …)`; if 0 hits, retry with relaxed match (first param `Il2CppSystem.Object`) |
| R4 | Prefix bound to parameter name `key` | **Fixed.** First parameter type is verified during discovery, so bind `__0` (unlike M2 on static patches, no risk of receiving the wrong argument) |
| R5 | Hardcoded assembly name `Unity.Addressables` | **Fixed.** Scan all assemblies containing `Addressables` in name; continue with loaded types even on `ReflectionTypeLoadException` |
| R6 | No detection if only some `Locate` hooks patched | **Fixed.** `ModHealth` warns if fewer than baseline 3 |
| R7 | Selected first `Contains` song ID match -> `hwa_1000` could be replaced with `hwa_100` | **Fixed.** Longest ID first (`CustomSongs.FindIdIn`) |

### Other Code Review Fixes

| # | Issue | Status |
|---|---|---|
| C1 | `EncodingHelper` defaulted to GBK for all non-UTF-8 -> inconsistent with Shift-JIS/CP949 detection in docs (README/AGENTS), garbled Japanese BMS titles | **Fixed.** Compare byte pattern scores for 932/949/936/950. Verified on 7 samples (JA/KO/ZH-CN/ZH-TW) |
| C2 | Chart cache checked only chart file mtime -> replacing `music.ogg`/`video.mp4` reused stale `endPosition` chart | **Fixed.** Combined chart + audio + video mtime stamps + lock |
| C3 | When cover sprites were GC'd, duplicate path registered in LRU -> eviction destroyed newly created sprite | **Fixed** |
| C4 | Empty `custom` category still added when injection disabled due to missing required patches | **Fixed** |
| C5 | BPM fallback searched only `*.bms` (ignored `.bme/.bml/.pms`) | **Fixed.** Use `BmsConverter.FindFor` |
| C6 | Duplicated discovery code in `UpdateResilience`, threw on empty name, `AmbiguousMatchException` on multiple same-name properties | **Fixed.** Unified into `FindProperty`/`FindField` |
| C7 | Judgment bar fallback GREAT ±85 (measured ±80), pointless identity function `customPathWrite`, outdated hook comment in `CustomMedia` | **Cleaned up** |

## 3rd Audit (2026-11-14): Hook Exception Isolation, Bottlenecks, Additional Lambda Signal

In-game: Ran patched build twice up to main menu. Verified `[HookGuard] 훅 바인딩 사전 점검 정상 (20개 메서드, 3ms)`, `[Health] 필수 패치 정상 (10종 + Locate 3건)`, custom song injection, and `[KeyRedirect] 네이티브 문자열 검사 자체 검증 32건 일치`. User was using the PC so no game input was sent; **song select, gameplay, and result screen were not verified with this build**.

### Update Resilience: If a Hook Body Breaks, Regular Songs Break Too (`HookGuard`)

**Measured (strings):** Il2CppInterop's native->managed trampoline catches exceptions from hooks, logs `During invoking native->managed trampoline`, and returns default values instead of the original (`ReportException`, `BeginCatchBlock` in `Il2CppInterop.HarmonySupport.dll`).
**Inspected:** The 1st audit rule ("a `try` inside the same method cannot catch missing members") applies equally to Prefix bodies. Directly referencing a removed member causes the entire Prefix to fail at JIT time, rendering an early fast path (`if (!custom) return`) useless (the whole method never compiles). Consequently, game methods called for **all songs** (`RequestGameStart`, `SendGameEnd`, `SoundData.FromHEAudioClip`, `CategoryCacheFactory.CreateAll`, etc.) end up returning default values.

| # | Hook | Direct Reference | Fix |
|---|---|---|---|
| U1 | `RequestGameStart` | Constructing `GameSessionResult`, `UniTask`/`SurfaceResult` | Split into `StartLocal`. On failure, pass only custom songs to original (server reject) |
| U2 | `RenewGameSession`, `SendGameEnd` | Constructing `UniTask`/`SurfaceResult`, `request.Score` | Split `RenewLocal`/`Success`/`NetworkError`/`FinalScore`. Custom songs never sent to server on any failure |
| U3 | `SoundData.FromHEAudioClip` | `audioClip.name` | Split `TryReplace` (affects all audio creation including SFX) |
| U4 | `BGAPlayer.SetClip` | `_videoPlayer` | Split `Apply` |
| U5 | `PatternPlayer.DetermineRunning` | `_isLastNoteProcessingTriggered`, `_patternData`, `CurrentTimeMicroseconds` | Split `TryHold`/`ClearFlag` |
| U6 | `ProcessJudgeResult`, `ProcessInputEvent` | `JudgeResult.*`, `LineMode` | Split `Handle`/`HandleInput` |
| U7 | `CategoryCacheFactory.CreateAll`, `UpdatePostProcessData` | Constructing `TagCategoryCache`, `Key` | Split `AddCategory`/`LogCustom` |
| U8 | 5 `SongInfo` hooks (`IsLock` etc.) | `__instance.Id`, implicit `EncryptedBool` conversion | Unified into `CustomSongs.IsCustomSong`/`EncryptedFalse` |
| U9 | `InGameSettingManager.Save` | `Extra.SetExtra` | Split `SetExtraDirect` |
| U10 | `GetPatternFileName` | No `try` (`IsCustom` exception propagated directly) | Added `try` + marked `Of` as `NoInlining` |

`HookGuard.Fail`: On binding failures (`MissingMember`/`TypeLoad`/`BadImageFormat`), disables that hook leaving only original game code (prevents repeated exceptions per call), and if on a required path, also disables custom song injection via `ModHealth.DisableCustomSongs`. Other exceptions keep the hook active and warn once per unique exception. Disabled hooks are reported again by `[Health]` on play exit.

**Precheck (`HookGuard.Precheck`, `[Guarded]`):** Annotate split helpers with `[Guarded("hookName", required)]` and pre-JIT them at startup via `RuntimeHelpers.PrepareMethod`.
**Measured (pure .NET 6.0, swapped library with removed members):** Methods referencing missing methods/fields/properties throw `MissingMethodException`/`MissingFieldException` in `PrepareMethod`, while valid methods pass.
-> Broken hooks after an update are disabled before first call, and if required, custom songs are not injected at all. 20 methods took 3ms on a healthy in-game build.

### Bottlenecks

| # | Location | Issue | Fix |
|---|---|---|---|
| B1 | `AddressableKeyRedirect.Prefix` | Allocated managed string for key on every Addressables load in the game | Search `hwa_` directly in IL2CPP UTF-16 buffer (`il2cpp_string_chars`). Compare first 32 calls against legacy path and fall back if mismatched — 32/32 matched in-game |
| B2 | `CustomCharts.Process` | Copied entire chart JSON into managed array and re-wrapped in `MemoryStream` **even for regular songs** | Return original stream untouched when dump is off and no custom charts exist |
| B3 | `CustomSong.MusicPath/VideoPath/ThumbnailPath` | Up to 12 `File.Exists` calls per invocation (repeated in cover/audio hooks) | 5s cache + `RefreshMedia` on song start/preview |
| B4 | `ById`/`ByPatternIndex`/`ByKey` | Linear list scans in hooks for all songs | Dictionaries (atomically swapped in `Scan`) |
| B5 | 5 `SongInfo` check hooks | Converted `Id` from IL2CPP string for every song even before injection | Pass directly to original before `Injected` |
| B6 | `DetermineRunning` | Created `PlayPattern` wrapper every frame + on input thread | Pass directly to original if `CustomSongs.Current == null` |
| B7 | `ProcessJudgeResult` | Collected judgments without draining when judgment bar disabled; All Perfect applied same setter twice (direct + reflection) | Skip reading if both disabled; cap queue at 256; reflection only on setter failure |
| B8 | `PlayOverlay` | Reconfigured judgment bar frame/range/centerline/key box pos/color/text every frame; `RemoveAll` lambda alloc; allocated judgment text string every frame | Reconfigure only when screen size or config changes; update judgment text only on new judgment; update key boxes only on state change |
| B9 | `CustomCharts.Sanitize` | Allocated `Path.GetInvalidFileNameChars()` per character | Static `HashSet` |
| B10 | `IsCustomId` | Culture-sensitive `StartsWith` | `Ordinal` |

### Lambda (Compiler-Generated) Detection: Member Shape Signal (`InteropNames`)

Interop exposes compiler-generated fields as same-named properties (measured frequencies: `__N__N_N` 1,886, `__u__N` 1,174, `__1__state` 1,097, `__t__builder` 931, `__4__this` 884, `__9` 735…). Even if type naming conventions (synthesized names like `ValueTypeCompilerGenerated…`) or `ObfuscatedName` attributes change in an update, field shapes are fixed by the C# compiler, so we added this as a 4th signal.

**Measured (`tools/interop-harness`, 155 interop assemblies, 30,509 types, 2,834 ground-truth):**

| Signal | Missed | False Positives |
|---|---|---|
| Name pattern only | 0 | 0 |
| Member shape only | 861 (detected 1096/1141 state machines, 735/889 lambda caches, 141/658 closures) | 0 |
| Name pattern + member shape (no attributes) | 0 | 0 |
| Combined | 0 | 0 |

- The 2nd audit ground truth (`<` in `ObfuscatedName`) missed 281 `UnityEngine` module types where interop kept `<` unrenamed. Added to ground truth and moved `<` check into name pattern signal.
- Allowed multiple numeric suffixes in method name patterns (for interop overload suffixes like `_b__8_0_0`). Lambda methods: `Unity.Addressables` 47/47, `Il2CppPlatinaLab.Main` 653/653.
- Cached method detection results as well.
- `Locate` strict match count remains 3.

### Refactoring Audit

| Item | Status |
|---|---|
| Copy-pasted condition across 5 `SongInfo` check hooks | **Fixed.** `IsCustomSong` |
| 3 linear scans for song/chart lookup | **Fixed.** Dictionaries |
| Inconsistent hook isolation across regular-song hooks | **Fixed.** Centralized in `HookGuard` |
| `Diag_Exit` actually handled exit state cleanup rather than diagnostics | **Fixed.** Renamed to `PlayDirector_Exit_Patch` |
| `SetPatternDataToPlay` log said "waiting point for custom chart injection" (old plan) | **Fixed.** Logs custom/regular song only |
| Clear-hold log appeared only on the first song after game launch | **Fixed.** Per song (`PatternPlayer`) |
| Split `PlayOverlay.cs` (~600 lines: judgment bar + key viewer) | Deferred. Increases diff without behavior change; better split when significantly modifying either one |
| `Diag_TrySave`/`Diag_APIServerError`/`Diag_IsScorable` | Kept. For debugging result screen / autoplay; low call frequency |

## 4th Audit (2026-11-14): Full-File Refactoring, Bottleneck Removal, Update Resilience Hardening

Verification: 0 warnings/errors in Release/Debug builds; offline harness (`tools/interop-harness`) reported 0 missed / 0 false-positive compiler-generated detections, 3 strict `Locate` matches, 0 pre-JIT failures across 44 `[Guarded]` methods, 0 missing/duplicate targets across 31 `[HarmonyPatch]` classes. **In-game execution not verified with this build.**

### Update Resilience Hardening

| # | Location | Issue | Fix |
|---|---|---|---|
| R4-1 | `PlayOverlay.FindFont` | `LocalizeTMPFont` and fallback `TextMeshProUGUI` search in same method -> changing former prevented reaching fallback | Split `TryFindLocalizedFont`/`TryFindAnyTmpFont` into separate `[Guarded]` `NoInlining` methods |
| R4-2 | `OfflineSession.BuildLocalRecord` | Mixed `SectionRecords`, `EndGameResponse` arrays, and `AccuracyV2Formula`/`MasteryV2Formula` | Split into `EnsureSectionRecords`/`CreateEndGameResponse`/`SetEmptyResponseArrays`/`ComputeAccuracy`/`ComputeMastery` + `Mastery` reflection fallback |
| R4-3 | `CustomSongs.Inject`, `GetDataSet` | `Inject` untagged; direct refs to `ESDProduct`/`_difficultyTypeInfos`/`_songMetaData`/`_eyeCatchV1` | Tagged `Inject` with `[Guarded(..., required: true)]`, split optional field helpers, added `CreateFallback` reflection path to `GetDataSet` |
| R4-4 | `PlayAssist.ApplyAutoPlay`/`RestoreAutoPlay` | Direct reference to `InGameSettingManager.Instance.Extra` | Split `TryGetCurrentExtra`/`TrySetExtra` under `[Guarded("PlayAssist.AutoPlay")]` |
| R4-5 | `CustomCharts.ProcessPlayer` | `KeyOf` accessed `PlayPattern`/`FilePath`/`GroupId` together | Split `TryGetCustomKey` (required) and `ReadVanillaKey`; applied `HookGuard` to `Parse` patches |
| R4-6 | `CustomMedia` | Direct `HEAudioClip` field assignment and missing `Precheck` on icall paths | Split `CreateAudioClip`/`SetClipDataDirect` + `SafeSetFieldOrProperty` fallback; added `[Guarded]` to `*Icall` |
| R4-7 | `UpdateResilience` | `Type.GetField`/`GetProperty` missed base-class `private` backing fields; type mismatches | Added `BaseType` hierarchy traversal and `Convert.ChangeType`/enum conversion |
| R4-8 | `tools/interop-harness` | No offline check for mod DLL's `[Guarded]`/`[HarmonyPatch]` | Added offline checks for 44 `PrepareMethod` and 31 `[HarmonyPatch]` targets on built `PLATiNALAB.Mod.dll` |

### Bottleneck Removal & Refactoring

| # | Location | Issue | Fix |
|---|---|---|---|
| P4-1 | `DetermineRunning` patch | On normal execution, both `Postfix` and `Finalizer` called `ClearFlag`, doubling IL2CPP writes | Removed `Postfix`; restore only in `Finalizer` |
| P4-2 | `PlayOverlay.Update` | Per-frame `s_root == null` and `SetActive` IL2CPP calls even outside play | Cached `s_rootActive`/`s_barActive`/`s_keyActive` -> 0 IL2CPP calls on non-play frames |
| P4-3 | `CustomCharts.Process` | Queried `PlayPattern`/`FilePath`/`GroupId` on every regular song; parsed/serialized JSON twice during BMS conversion | Fast path for `!DumpEnabled && !HasCustomChartFiles()`; added `PrepareChart(JsonObject, ...)` overload for single serialization |
| P4-4 | `CustomMedia` | Unity 6 missing `ReadOnlySpan` threw exception on every `ImageConversion.LoadImage`/`VideoPlayer.url`; `s_clips` had no cap/hot-reload | Skip standard API after first `MissingMethodException`; added LRU cap (8) and mtime hot-reload for `HEAudioClip` |
| P4-5 | `MediaDuration`, `ModConfig`, `TextSanitizer`, `EncodingHelper` | Per-call buffer allocs, reloading unchanged `config.txt`, Regex on clean strings, `Split` on large strings | mtime cache, UTF-8 literals (`u8`), `config.txt` timestamp check, fast paths, `StreamReader` line reading |
| P4-6 | `BmsConverter`, `CustomSongs`, `InteropNames` | 3 `OrderBy` calls in `Convert`, dir scan per `BmsPath`, duplicated difficulty alias tables, `OriginalName` evaluated first | Single sort at end of `Parse`, shared 5s `MediaSlot` cache, unified difficulty table, `NamePattern` first + `DerivesFromIl2CppObject` cache |

## 5th Audit (2026-11-15): Full-File Re-Audit, Hot-Path Bottlenecks, Normalization Bugs

Verification: 0 warnings/errors in Release/Debug builds; 0 pre-JIT failures across 45 `[Guarded]` methods, 0 missing/duplicate targets across 31 `[HarmonyPatch]` classes, 10/10 `TextSanitizer` regression tests passing. **In-game execution not verified with this build** (direct native field reading can only be verified in-game — see verification items below).

### Bottlenecks

| # | Location | Issue | Fix |
|---|---|---|---|
| P5-1 | `CustomSongs.IsCustomSong` (5 `SongInfo` check hooks) | After injection, every song check called `SongInfo.Id` getter = `il2cpp_runtime_invoke` + managed string alloc. Song select repeats `songs × checks` | `NativeField` resolves `<Id>k__BackingField` offset by original IL2CPP name, reads string pointer directly, checks `hwa_` prefix via `NativeStrings.StartsWith` (0 allocations) |
| P5-2 | `CustomSongs.Of(PatternInfo)` (`GetPatternFileName` Postfix / `SendGameEnd`) | `PatternIndex` getter `runtime_invoke` on every pattern | Direct read of `<PatternIndex>k__BackingField` |
| P5-3 | `DetermineRunning` hook | Re-queried `PlayPattern` (`runtime_invoke`), `PatternIndex`, `_patternData`, `DurationMicroSec` every frame + on input thread during custom play | Per-`PatternPlayer`-pointer `HoldState` cache (isCustom + release time). Cleared on `RequestGameStart`; not cached until pattern/chart is ready |
| P5-4 | `CustomSongs.Inject` | Scanned all patterns via `PatternIndex` getter on every `BuildNameBanners`/`CreateAll` | Early return if list pointer and count match (falls back to full check if list changed) |
| P5-5 | `PlayOverlay` | `Place` called `Screen.height` (IL2CPP) per judgment tick and repositioned every frame even when unchanged | Read screen size once per frame; update tick positions only on record add/expire/layout change; update only color (alpha) per frame |
| P5-6 | `CustomCharts.ReadAll` | Copied `Il2CppStructArray<byte>` via LINQ `ToArray` -> virtual indexer per element | `AsSpan().ToArray()` (single native buffer copy) |

`NativeField` safeguards: disables itself and falls back to getter if field is missing or offset is inside object header / > 4096. Compares first 32 reads against getter — for `Id`, compares **the entire string** rather than prefix match (regular songs all return false, so prefix comparison wouldn't catch a wrong offset). On mismatch, logs `[Native] ... 관리 경로로 전환` and switches to getter only. Locate hook's native string check uses the same `NativeStrings`.

### Correctness

| # | Location | Issue | Fix |
|---|---|---|---|
| B5-1 | `TextSanitizer` general apostrophe regex | `\s*'\s*` misidentified quotes as contractions: `Rock 'n' Roll` -> `Rock'n' Roll`, `said 'hello'` -> `said'hello'` | Collapse only when both sides have spaces (`o ' clock`) |
| B5-2 | `TextSanitizer` contraction regex | `the 'S' rank` -> `the'S' rank` | Exclude when suffix is followed by quote (`(?!')`) |
| B5-3 | `ModConfig.Load` | Deleting a line from the file kept the old value until game exit (e.g. `AutoPlay=1` stayed on after line removal) | Reset to defaults before re-applying on reload |

### In-Game Verification Items

- Check `Latest.log` for `[Native] SongInfo.Id 직접 읽기 자체 검증 32건 일치` and `[Native] PatternInfo.PatternIndex 직접 읽기 자체 검증 32건 일치`. If `관리 경로로 전환` appears, functionality still works but optimization is off.
- Check song select screen: `custom` category songs appear unlocked/owned, and regular song lock icons are unchanged.
- Check custom song clear presentation triggers at song end (once: `클리어 연출 보류` log), and behaves identically on retry.

## 6th Audit (2026-11-16): File Fingerprint, Init Isolation, Offline Required Patch Name Cross-Check

Verification: 0 warnings/errors in Release build; 0 failures across 45 `[Guarded]`, 31 `[HarmonyPatch]`, and 10 new `[Required]`. **In-game execution not verified with this build** (`Latest.log` is from 2026-11-14 build).

| # | Location | Issue | Fix |
|---|---|---|---|
| U6-1 | `ModHealth.LogGameAssemblyFingerprint` | Update detection relied solely on Steam manifest `buildid`. Since this project uses `.acf` patch blocking / DepotDownloader copies, the manifest can mismatch actual files or be absent, missing updates | Compare actual `GameAssembly.dll` byte size against baseline (`TestedGameAssemblySize` = 96,829,440 bytes) and log. Warns independently of manifest if different (`[Health] GameAssembly.dll ...`) |
| U6-2 | `Core.OnInitializeMelon` | 4 init steps (config, charts, song scan, Locate patches) ran sequentially in one method -> exception in earlier step blocked later steps (e.g. song scan failure blocked Locate patches) | Isolate each step via `Step()`, logging `[Init] ... 실패` only for failed steps. Also wrap `ModHealth.CheckOnStart` in `OnLateInitializeMelon` so exceptions don't block mod loading |
| U6-3 | `tools/interop-harness` | `ModHealth.s_requiredPatches` names were strings -> typos/refactors silently diverged from `[HarmonyPatch]` targets without compile errors, causing custom songs to always disable in-game with "missing required patch" | Harness collects `DeclaringType.Method` (`get_` for getters) from `[HarmonyPatch]` and verifies against all 10 required patches (`[Required]`), returning failure code on mismatch |

### In-Game Verification Items

- One line `[Health] GameAssembly.dll 96,829,440바이트 (검증된 파일)` in `Latest.log`. After a game update, a `검증 기준 ...와 다릅니다` warning appears independently of the `buildid` warning.
- No `[Init] ... 실패` lines (if present, only that step was skipped).

## 7th Audit (2026-11-18): Class-Load-Unit Dependencies, Game `record` Operators, Mechanical Rule Checks

Verification: 0 warnings/errors in Release/Debug builds; harness exit code 0 — 0 failures across 51 `[Guarded]`, 31 `[HarmonyPatch]`, 10 `[Required]`, 258 `[Layout]` fields, 386 `[Body]` methods, 8 `[BmsFind]` cases. The three new checks **caught 8, 12, and 2 issues respectively in pre-fix code** before being fixed to 0. **In-game execution not verified with this build** (game files unchanged: buildid 25981392, `GameAssembly.dll` 96,829,440 bytes).

### New Principle: Failures at Class-Load Granularity Rather Than Method Granularity

Previous rules (`[Guarded]` isolation) only addressed **method** JIT failures. Measured on pure .NET 6.0.36 by swapping in a library with types deleted (`scratchpad` experiment, results recorded):

| Static Field in Mod Class | Reading Another Static Field (`bool`) of That Class After Type Disappears |
|---|---|
| Game enum (`static L.Mode s_mode;`, with or without initializer) | `TypeLoadException` — every time |
| `Nullable` of mod struct holding a game enum (`static Tick? s_last;`) | `TypeLoadException` |
| Game enum array initializer (`static readonly L.Mode[] a = {…}`) | `TypeInitializationException` -> permanently unusable thereafter |
| Game ref type initialized as generic arg (`static readonly List<L.Ref> s = new()`) | `TypeInitializationException` |
| Game ref type field (`static L.Ref s_ref;`), uninitialized `List<L.Ref>` | Normal |
| Mod class holding game ref type field as generic arg (`Dictionary<string, Entry>`), `new Entry()` | Normal |

In other words, **any mod class holding a game value type as a field becomes unusable as a whole if that type changes.** When a regular-song hook reads an innocent flag on that class (`PlayOverlay.InPlay`, `PlayAssist.AllPerfectActive`), even an intact hook body throws and the trampoline returns defaults instead of original behavior (3rd audit `HookGuard` note) — `ProcessJudgeResult` (every song, every note) was such a case.

| # | Location | Issue | Fix |
|---|---|---|---|
| U7-1 | `PlayAssist.s_savedExtra`, `s_autoPlayValue` | Static fields of `InGameSettingType.Extra`. Two judgment hooks (`ProcessJudgeResult`, `ProcessTickResult`) touched this class via `AllPerfectActive` | Store as `int`. Conversions occur only inside `[Guarded]` `TrySetExtraRaw`/`SetExtraDirect`. Removed game enum refs from `Save` hook body and `RestoreAutoPlay` |
| U7-2 | `PlayOverlay.HitTick.Judgment`, `s_last`, `s_pending`, `s_history`, `Judgments`, `s_mode` | `JudgmentType` / `LineModeType`. `InPlay` was read by judgment hooks and `Core.OnUpdate` (every frame) | Store as `int`. `JudgeColor`/`JudgeName` compare `(int)JudgmentType.X` constants (compile-time integers, no type load). Map lookup converts inside `[Guarded] LoadRanges` |

### `==` / `!=` on Game `record` Types

`SongInfo`, `PatternInfo`, `PlayResult`, `FreeModePlayRecordV2`, etc. are C# records on the game side, so interop generates `op_Equality` whose body calls `il2cpp_runtime_invoke` (verified in `src_dummy` `SongInfo.cs`). Thus `song == null` becomes an **IL2CPP round-trip**, and if the operator changes, the method fails JIT.

| # | Location | Impact | Fix |
|---|---|---|---|
| P7-1 | `CustomSongs.IsCustomSong` (`song == null`) | Once per every song's `IsLock`/`IsAvailable`/`IsNotOwned`/`IsHiddenFromDefaultList`/`IsNewSongMarkTarget` after injection — a remaining `runtime_invoke` on the exact path where 5th audit removed getter calls | `is null` |
| P7-2 | `CustomSongs.Of` (`info == null`), `GetPatternFileName` Postfix (`__instance == null`) | 1–2 times per pattern filename lookup | `is null` |
| P7-3 | `ReadVanillaKey`, `Inject`, `IsPreferredBaseSongDirect`, `CreateState`, `SendGameEnd` Prefix / `BuildLocalRecord` | Few times per song/play (dependency issue rather than perf) | `is null` / `is not null` |

`?.` and `??` compile to reference checks and are unaffected. `UnityEngine.Object` `==` (destroyed-object check) is intentional engine behavior and excluded.

### Remaining Places with "`try` Inside the Same Method"

| # | Location | Issue | Fix |
|---|---|---|---|
| U7-3 | `CustomSongs.ReadValidDifficulties` | Direct `_difficultyTypeInfos` reference and `try` in same method -> if field disappears, default difficulty fallback is unreachable and all of `Inject` (= custom song injection) fails. The 4th audit's "isolation + fallback" wasn't actually working | Split out `ReadDifficultyKeysDirect` |
| U7-4 | `CustomSongs.RegisterSongMeta` | Same structure. Tagged `[Guarded]` so prechecked, but `Inject` didn't wrap it -> entire injection failed at runtime | Split out `RegisterSongMetaDirect`; warn and continue on failure |
| U7-5 | `CustomSongs.IsPreferredBaseSong` | Same structure (if `ESDProduct` etc. disappears, entire injection fails) | Split out `IsPreferredBaseSongDirect`; drop preference condition on failure |
| U7-6 | `GetDataSet` fallbacks `CreateFallback`/`TextResource`, `ForcePerfect` | Had `catch` while directly using game types | Tagged `[Guarded]` with reporting name (pre-JIT checked on startup) |

### Mechanical Rule Checks (`tools/interop-harness`)

Rules previously enforced manually by humans are now verified by the harness reading the mod DLL. Game assemblies = interop folder assemblies minus `UnityEngine*`, `Unity.*`, `Il2Cppmscorlib`, `Il2CppSystem*`, `Il2CppMono*` (engine/BCL don't change within the same Unity version).

- **`[Layout]`**: Fails if any mod type field (static/instance, including `Nullable`, value tuples, and mod structs) is a game value type, or uses a game type as a generic argument or array element.
- **`[Body]`** (IL scan via `Module.ResolveMember`): (1) Calls to game-type `op_Equality`/`op_Inequality` in any method; (2) Hook entry points (Prefix/Postfix/Finalizer) directly referencing game types/members (excluding type tokens like `box`/`stobj` for types already in the method's own signature — if that type is missing, the patch fails first); (3) Non-`[Guarded]` methods containing a `catch` directly referencing game members. Enum constants compile to numeric literals in IL so they don't trigger (= no type load either).
- **`[BmsFind]`**: Regression for B7-1 below.

### Correctness

| # | Location | Issue | Fix |
|---|---|---|---|
| B7-1 | `BmsConverter.FindFor` | Matched difficulty aliases as filename substrings -> `over`'s `ex` matched `next_hard.bms` and `plus`'s `sp` matched `space.bms`. File order took precedence over alias priority so `a_ez.bms` beat `b_easy.bms` | English aliases match whole words (alphabetic runs); Korean/Chinese match substrings. Order: exact name -> normalized name -> alias |
| B7-2 | `ModConfig.Load` | Reset to defaults **before** reading the file -> if reading failed mid-save by an editor, log claimed "keeping previous values" while actually resetting to defaults (e.g. `AutoPlay` off) | Reset and apply only after reading completes |
| B7-3 | `CustomSongs.Scan` | Read exception in one song folder aborted the entire scan -> zero custom songs appeared | Per-folder `try`. Preserve folder-order song numbers (ID / pattern index) and leave only failed slots empty (shifting numbers would change other songs' IDs) |

### In-Game Verification Items

- `[HookGuard] 훅 바인딩 사전 점검 정상 (51개 메서드, …)`.
- Song select shows `custom` category songs unlocked, regular song locks intact (P7-1, P7-2 paths).
- Custom song play: judgment bar & key viewer colors and text (`PERFECT HIGH` etc.), All Perfect, autoplay on/off log (whether logged by name like `[AutoPlay] 끔 → Extra=Off`), result screen.

## 8th Audit (2026-11-19): Full Refactoring, Bottleneck Removal, Update Resilience Hardening

Verification: 0 warnings/errors in Release/Debug builds; harness exit code 0 — 0 failures across 50 `[Guarded]`, 26 `[HarmonyPatch]`, 10 `[Required]`, 268 `[Layout]`, 382 `[Body]` methods, 8 `[BmsFind]`, `[PureLogic]`. **In-game execution not verified with this build.**

### Update Resilience & Correctness

| # | Location | Issue | Fix |
|---|---|---|---|
| U8-1 | `PlayAssist.ApplyAutoPlay` | Directly referenced `InGameSettingType.Extra` in body -> on update, binding failure wouldn't be reported to `HookGuard` and could repeat every song | Consolidated & isolated in `TryEnableAutoPlayDirect` (`[Guarded]`) with `HookGuard.Fail` reporting |
| U8-2 | `OfflineSession.EnsureSectionRecords` | Used `!=` / `==` for `GameEndResult` null checks | Standardized on `is not null` / `is null` in case it becomes a `record` later |
| B8-1 | `CustomMedia.GetClip` / `GetCover` | `s_clips`/`s_covers` used `OrdinalIgnoreCase` while `LinkedList<string>.Remove(path)` used `Ordinal`, leaving orphan LRU nodes on case mismatch; `s_failedCovers` uncapped | Store `LinkedListNode<string>` in entries for O(1) remove/refresh; cap `MaxFailedCovers = 128` |
| B8-2 | `CustomSongs.Scan` / `Load` | Duplicate numbers (e.g. manual `song_ids.json` edits) risked `PatternIndex` collisions; duplicate `lanes` lines accumulated | Guard duplicates with `usedNumbers` set; `Clear()` on `lanes` reset |
| B8-3 | `BmsConverter.Convert` | Non-positive BPM (`<= 0`) from `#BPMxx` or channel `03` entered `bpms` risking division by zero; no guard against excessive `Ticks` loops | Accept only `bpm > 0`; guard `end <= start` and `MaxTicksPerNote = 65536` (`PureLogicTests` regression added) |

### Bottleneck & Allocation Removal

| # | Location | Issue | Fix |
|---|---|---|---|
| P8-1 | `CustomMedia.GetClip` / `GetCover` | LRU `TouchLru`/`Remove` linearly scanned `LinkedList` each time | O(1) via stored `Node` in entry |
| P8-2 | `CustomSongs.FindIdIn` | Iterated entire `All` list for every `hwa_` key | Build ID-length-descending array (`s_songsByIdLengthDesc`) in `Scan()` and return on first match |
| P8-3 | `CustomCharts.HasCustomChartFiles` | Disk enumeration `Directory.EnumerateFiles(CustomDir, "*.json").Any()` on every regular song play | 5s TTL cache (`Environment.TickCount64`) |
| P8-4 | `BmsConverter.Convert` | `OrderBy().ThenBy()` LINQ allocations plus 3 extra passes (`Objects.Any` / `notes.Count`) | In-place `notes.Sort` and inline counting in conversion loop |
| P8-5 | `PlayOverlay.LoadRanges` / `ModConfig.ColorOf` | LINQ (`All`/`Zip`/`Skip`/`Take`/`Any`) allocations for one-time/color checks | Replaced with simple `for` loops |

## 9th Audit (2026-11-19): Fallback Reachability & Missing Isolation Fixes, Thread-Safety, Harness `[Body]` Rule Expansion

Verification: 0 warnings/errors in Release/Debug builds; harness exit code 0 — 0 failures across 54 `[Guarded]`, 26 `[HarmonyPatch]`, 10 `[Required]`, 271 `[Layout]`, 382 `[Body]` methods (2 non-`[Guarded]` `NoInlining`), 8 `[BmsFind]`, 10 `[TextSanitizer]`, `[PureLogic]`; 0 `NETSDK1138` warnings. **In-game execution not verified with this build.**

### Update Resilience & Isolation

| # | Location | Issue | Fix |
|---|---|---|---|
| U9-1 | `SongCategoryResourceCollection_GetDataSet_Patch.Create` | Shared the same `[Guarded]` name as `Postfix`'s `Hook`, so if `Create` failed pre-JIT, the entire `GetDataSet` hook turned off and `CreateFallback` became unreachable | Separated `Create`'s `[Guarded]` key to `SongCategoryResourceCollection.CreateDirect`; `CreateOrFallback` checks only that key so fallback stays reachable. Added `[Guarded]` to `SetTextRenderTypeDirect` too |
| U9-2 | `OfflineSession` (`FinalScore`, `ReadMasteryRawDirect`, `RenewGameSession`) | Missing `[Guarded]` on 2 `[NoInlining]` game-member helpers; `RenewGameSession` didn't check `HookGuard.IsDisabled` | Added 2 `[Guarded]` attributes and `IsDisabled` guard in `RenewGameSession` |
| U9-3 | `SongInfo_IsLock_Patch`, `SongInfo_IsNewSongMarkTarget_Patch`, `AddressableKeyRedirect.Prefix` | Recorded disabling via `HookGuard.Fail` but didn't check `HookGuard.IsDisabled` at entry, risking repeated exceptions per call on binding failure | Added `HookGuard.IsDisabled` guard at entry of all three hooks |
| U9-4 | `PlayAssist.ForcePerfect` / `SetPerfectDirect` | `SetPerfectDirect` lacked `[Guarded]` -> repeated per-note exceptions before falling back to reflection on binding failure | Added reporting `[Guarded("PlayAssist.SetPerfectDirect")]`; disables that path on failure so subsequent notes jump straight to reflection fallback without exceptions |
| U9-5 | `DiagnosticPatches.Apply` | Referenced 5 game types via `typeof(...)` in one method -> changing 1 type failed JIT for the rest | Separated via `AccessTools.TypeByName` string lookups; standardized `LogUpdatePostProcess` null checks to `is null` |
| U9-6 | `UpdateResilience.TryCast<T>` | `SafeSetFieldOrProperty` supported `Nullable`/`Enum` conversions while `SafeGetFieldOrProperty` did not | Added symmetric `Nullable.GetUnderlyingType` and `Enum` support; removed unused `using` |
| U9-7 | `tools/interop-harness` | Missing `[Guarded]` on `[NoInlining]` isolation helpers wasn't caught mechanically; `InteropHarness.csproj` emitted `NETSDK1138` warning | Added `[Body]` rule (4) (forbidding direct game member refs in non-`[Guarded]` `NoInlining` methods); added `NormalizeDifficulty` / corrupt media regression tests; set `CheckEolTargetFramework=false` |

### Thread Safety & Defenses

| # | Location | Issue | Fix |
|---|---|---|---|
| Q9-1 | `CustomSongs` (`Current`, `s_baseFileName`, `s_baseSongId`), `CustomMedia.PreviewSong` | Missing `volatile` on static fields shared by main, input (HFTask), audio, and Addressables threads | Marked `volatile` |
| Q9-2 | `CustomSongs.ExtendToMediaLength` | Custom JSON with `initialBpm <= 0` could compute invalid `endPosition` | Default to `120` when `bpm <= 0` |
| Q9-3 | `CustomMedia.GetCover` | Second lock section lacked `MaxCoverCache` cap re-check, risking cap overflow on concurrent loads | Added `MaxCoverCache` eviction loop right before insertion under second lock |
| Q9-4 | `CustomSongs.cs`, `CustomSongPatches.cs` | Leftover unused `using` directives after refactoring | Cleaned up |

### In-Game Verification Items

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)`.
- Song select shows `custom` category unlocked, regular song locks intact.
- Custom song play: judgment bar & key viewer, All Perfect, autoplay on/off, result screen.

## 10th Audit (2026-11-19): Audit History Check, Fallback Short-Circuiting/Refactoring, Harness `[Diag]` & `[NativeField]` Checks

Verification: 0 warnings/errors in Release build; harness exit code 0 — 54 `[Guarded]`, 26 `[HarmonyPatch]`, 10 `[Required]`, 277 `[Layout]`, 384 `[Body]` methods (2 non-`[Guarded]` `NoInlining`), new 5 `[Diag]`, new 2 `[NativeField]`, 8 `[BmsFind]`, 10 `[TextSanitizer]`, 0 `[PureLogic]` failures. **In-game execution not verified with this build.**

### Audit History Check (Full Cross-Check of Audits 1–9 & `HookGuard` Keys)

- Exhaustively cross-checked `[Guarded]`, `HookGuard.IsDisabled`, and `HookGuard.Fail` keys across all `mod/*.cs` files, verifying consistency between audits 1–9, current code, `AGENTS.md`, and `docs/hooks.md`.
- Result: Found and fixed 5 spots (U10-1–U10-3) where callers didn't short-circuit `[Guarded]` keys disabled at precheck, plus offline verification gaps (U10-4) for string/native-offset targets.

### Update Resilience & Refactoring

| # | Location | Issue | Fix |
|---|---|---|---|
| U10-1 | `PlayAssist.ApplyAutoPlay` / `ReadIsScorable` | Even if `InGameSettingHelper.IsScorable` failed precheck, `ApplyAutoPlay` only checked `AutoPlayHook`, turning `Extra.AutoPlay` on first before reverting on exception | Also check `HookGuard.IsDisabled(IsScorableHook)` at entry of `ApplyAutoPlay` so autoplay is never enabled if the record-protection safeguard is broken |
| U10-2 | `CustomMedia.SetClipData` | `SetClipDataDirect` was `[Guarded]` but didn't short-circuit/report via `HookGuard.IsDisabled`/`Fail` on failure, repeating exceptions before reflection fallback on every clip after an update | Short-circuit & report using `SetClipDataDirectHook` constant |
| U10-3 | `CustomSongs` (`PopulateSongMeta`, `SetSongField`, `SetPatternField`) | 3 `*Direct` helpers were `[Guarded]` but callers didn't short-circuit via `HookGuard.IsDisabled`/`Fail`, risking repeated exceptions per song/pattern | Short-circuit all 3 via `HookGuard.IsDisabled`/`Fail` to go straight to reflection/skip after first failure (or precheck) |
| U10-4 | `DiagnosticPatches.cs`, `tools/interop-harness` | Converting `DiagnosticPatches` to strings (`TypeByName`) dropped it from offline harness checks; 2 `NativeField` backing fields also lacked offline checks | Table-driven `DiagnosticPatches.s_targets` (refactoring) + added `[Diag]` (5) and `[NativeField]` (2) checks to harness |
| R10-1 | `CustomMedia.GetCover`, `CustomSongs.MakeFirstNoteChart` | Cover LRU eviction loop duplicated in 1st/2nd locks; `MakeFirstNoteChart` could NRE on missing `notes` / invalid JSON | Extracted `EvictCoversIfFull()`; hardened null/type guards in `MakeFirstNoteChart` |

## 11th Audit (2026-11-19): Reviving Reflection Fallback, Adding Harness `[Reflect]` & `[GuardKey]`

Verification: 0 warnings/errors in Release build; harness exit code 0 — 54 `[Guarded]`, 26 `[HarmonyPatch]`, 10 `[Required]`, 277 `[Layout]`, 388 `[Body]` methods, 5 `[Diag]`, 2 `[NativeField]`, 8 `[BmsFind]`, 10 `[TextSanitizer]`, 0 `[PureLogic]` failures, new 35 `[Reflect]` call sites (3 pass-through wrappers), new `[GuardKey]` (42 `IsDisabled` calls, 39 `Fail` keys, 49 `[Guarded]` keys) 0 failures. **In-game execution not verified with this build.**

### Discovery: The Reflection Fallback Layer Had Never Worked on Interop Types

`UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty` searched "property -> backing field (`_X_k__BackingField` etc.)", but the backing step only used `Type.GetField`. Il2CppInterop exposes IL2CPP fields not as managed fields, but as **same-named properties** (managed fields are only `NativeFieldInfoPtr_*` static pointers). Thus, for getter-only `SongInfo.Id` or lowercase fields (`HEAudioClip._bytes`), the fallback always returned `false`.

Measured by running the new `[Reflect]` check against the pre-fix logic: 17 unique names (20 read/write sites) out of 35 call sites failed — `HEAudioClip.bytes/audioFormat`, `SongCategoryResourceDataSet.categoryKey/displayedName/carouselBackground/detailFocusBackground/categoryColor`, `CategoryResource.resourceRenderType`, `SongInfo.Id/SonglistCategorizationTags/LockTypeString`, `PatternInfo.GroupId/PatternIndex/Level/PreciseLevel/Patterner/Difficulty`. Invisible in the current build where `*Direct` paths work, the premise of audits 1–10 ("the fallback will catch it if `*Direct` breaks in an update") was false.

### Update Resilience & Correctness

| # | Location | Issue | Fix |
|---|---|---|---|
| U11-1 | `UpdateResilience` | Backing fallback searched fields only -> useless on interop types (measured above) | Search candidate names up inheritance hierarchy in **field -> property** order (`FindBacking`, caching writability/readability), extract shared `TrySet`/`TryGet`, add `CanResolve(Type, name, write)` for instance-free lookup check |
| U11-2 | `SongCategoryResourceCollection_GetDataSet_Patch.CreateFallback` | Donor set copy looped over string array so names couldn't be verified offline | `CopyMember(donor, target, name)` wrapper passing constant per call site |
| U11-3 | `CustomSongs` (`IsPreferredBaseSong`, `ReadValidDifficulties`, `RegisterSongMeta`) | Disabled via `HookGuard.Fail` without short-circuiting via `IsDisabled`. `IsPreferredBaseSong` runs per pattern (hundreds of times), repeating exceptions every injection after an update | Grouped keys as `const` and added entry `IsDisabled` short-circuit in all three |
| U11-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | Retried `IsCustom` and threw on every song result even after `IsCustom` was disabled for binding failure | Once disabled, use only `CustomSongs.Current != null` (matching existing catch fallback) |

### New Harness Checks (`tools/interop-harness/ReflectCheck.cs`)

- **`[Reflect]`**: Stack-simulates mod IL (linear scan + branch target snapshots) to extract `(static type of target arg, name constant)` at every `SafeSet`/`SafeGet` call site, and reflects into the mod's own `UpdateResilience.CanResolve` to verify resolution against interop types. Methods forwarding their own parameters unchanged are recognized as "name pass-through wrappers" (fixed-point iteration) and their callers are checked. Fails if the name is non-constant or the target static type isn't an interop type. Self-test: fails unless writing `SongInfo.Id` = true and nonexistent name = false (prevents `CanResolve` regressions).
- **`[GuardKey]`**: Mechanizes the manual key cross-check from audit 10: (1) fails if `IsDisabled(key)`'s key is neither a `[Guarded]` name nor a `Fail` key (short-circuit would never activate); (2) fails if a key disabled via `Fail(key)` has no `IsDisabled` short-circuit (the U9-3/U10-2/U10-3 pattern — caught 4 cases in U11-3/U11-4 this time); (3) fails if key is not a string constant (excluding shared helpers taking key as parameter).
- Limitation: Stack simulation is an approximation tuned for C# compiler output (forward branches, ternaries, `??`). Arguments constructed via `calli` or backward branches may lose their static type, surfacing as an "unknown static type" failure (never silently passing).

### In-Game Verification Items

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)` — since fallbacks aren't taken when direct paths work, behavior should remain identical.
- No regressions in custom song injection, song select, play, or result screen.

## 12th Audit (2026-11-20): Media Duration Misreads, Data File Corruption Resilience, Harness `[Mark]` & `[Fingerprint]`

Verification: 0 warnings/errors in Release build; harness exit code 0 — 54 `[Guarded]`, 26 `[HarmonyPatch]`, 10 `[Required]`, 281 `[Layout]`, 390 `[Body]` methods, 5 `[Diag]`, 2 `[NativeField]`, 8 `[BmsFind]`, 10 `[TextSanitizer]`, 0 `[PureLogic]` failures (added Ogg fake-page regression), 35 `[Reflect]`, 0 `[GuardKey]` failures, new 4 `[Mark]`, new 3 `[Fingerprint]` 0 failures. **In-game execution not verified with this build.**

### Correctness & Data Resilience

| # | Location | Issue | Fix |
|---|---|---|---|
| C12-1 | `MediaDuration.ReadOgg` | Reverse-scanned last 64KB and used the granule of the first `"OggS"` found as duration. Random `OggS` bytes in audio data or another logical stream page could be misread as a page. **Measured** (new regression test on pre-fix code): read a 2-second file as 22,675 seconds -> custom chart end could be extended accordingly | Added page header validation (version 0, segment table within buffer) + bitstream serial match against first page. Added fake tail page regression to `PureLogicTests` |
| C12-2 | `CustomCharts.Process` / `ReadAll` | Chart stream read failure continued with an empty array, turning even **regular songs** without override JSON into empty chart streams | `ReadAll` returns `null` on failure; if original stream is seekable (`CanSeek`), rewind and return original untouched |
| C12-3 | `CustomSongs.LoadSongIdMap` / `SaveSongIdMap` | Direct `File.WriteAllText` overwrite truncated the file if terminated mid-write -> next run failed to parse -> empty map -> immediately overwrote, **renumbering all custom songs' `hwa_NNN` and `PatternIndex`** (and destroying the corrupt file) | Write to temp file and swap with `File.Replace` (keeping `.bak`). On read failure, preserve corrupt file as `.corrupt`, recover from `.bak`, and immediately re-save |
| C12-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | Fallback when pattern index couldn't be read used `CustomSongs.Current`, which is cleared on `PlayDirector.Exit` / returning to song select. Order between `SendGameEnd` and `Exit` is **unmeasured**, leaving a risk of misidentifying a custom song result as a regular song and sending it to the server | Judge via `CustomSongs.LastStarted` (most recent `RequestGameStart` song, `null` if regular), which is never cleared by cleanup |

### New Harness Checks

- **`[Mark]`** (`ReflectCheck.RunMarkKeys`): Cross-checks `ModHealth.Mark(key)` constants against `s_fired.Contains(key)` constants in `ReportPlay`. A checked key never marked causes false "hook not called" warnings every play; a marked key never checked is a dead mark -> both fail.
- **`[Fingerprint]`** (`Program.VerifyFingerprint`): Cross-checks `ModHealth.TestedBuildId`, `TestedGameAssemblySize`, and `TestedLocateCount` constants against the installed game's manifest `buildid`, `GameAssembly.dll` size, and strict `Locate` match count. Automates step 4 of post-update verification (updating baseline constants) — **intentionally fails** if the game changed and prints the new values to update.

### In-Game Verification Items

- After scanning custom songs, verify `UserData\PLATiNALAB\song_ids.json` and `song_ids.json.bak` (from 2nd save onward) are created and song IDs persist.
- Custom song result screen: `SendGameEnd 서버 전송 생략` log (normal path hits `IsCustom`, so behavior unchanged).

## 13th Audit (2026-11-20): Offline Harmony Parameter Binding Check (`[PatchArgs]`), MP4 / UTF-8 / BMS / Overlay Edge-Case Fixes

Verification: 0 warnings/errors in Release build; harness exit code 0 — 54 `[Guarded]`, 26 `[HarmonyPatch]`, new 30 `[PatchArgs]` methods, 10 `[Required]`, 283 `[Layout]`, 390 `[Body]` methods, 5 `[Diag]`, 2 `[NativeField]`, 8 `[BmsFind]`, 10 `[TextSanitizer]`, 0 `[PureLogic]` failures (added undetermined/non-standard MP4 duration, overlong UTF-8, tab-delimited BMS header regressions), 35 `[Reflect]`, `[GuardKey]`, 4 `[Mark]`, 3 `[Fingerprint]` 0 failures. **In-game execution not verified with this build.**

### Update Resilience & New Harness Check

| # | Location | Issue | Fix |
|---|---|---|---|
| U13-1 | `tools/interop-harness/Program.cs` (`[PatchArgs]`) | `[HarmonyPatch]` only verified target method existence without checking whether name-bound parameters (`patternId`, `songId`, `patternStream`, etc.) and `__instance`/`__result`/`__0`/`__state` on `Prefix`/`Postfix`/`Finalizer` matched the target signature. If an update renames a parameter, both build and harness pass while Harmony fails at runtime | Added `VerifyPatchMethodParameters` — offline verification of parameter names, types, and special bindings across 30 patch methods in 26 `[HarmonyPatch]` classes against real interop `MethodInfo`s |

### Correctness & Boundary Fixes

| # | Location | Issue | Fix |
|---|---|---|---|
| C13-1 | `MediaDuration.ReadMp4` / `FindBox` | ISO/IEC 14496-12 undetermined durations (`0xFFFFFFFF`/`ulong.MaxValue`, fragmented/streamed MP4) were divided into seconds as-is, yielding ~49.7 days; non-0/1 `mvhd` versions treated as version 0; 64-bit extended box size (`size == 1`) lacked bounds/overflow checks | Explicit `version` 0/1 check; return `null` on `0`/`uint.MaxValue`/`ulong.MaxValue`; bounds/overflow checks in `FindBox` + `PureLogicTests` regressions |
| C13-2 | `EncodingHelper.IsValidUtf8` | Manual bit check allowed overlong UTF-8 (`0xC0`/`0xC1`), surrogates (`ED A0..BF`), and > `U+10FFFF`, misclassifying valid CP949/GBK bytes (`0xC0 0xA1`, etc.) as UTF-8 | Replaced with strict RFC 3629 `UTF8Encoding(false, throwOnInvalidBytes: true)` + regression tests |
| C13-3 | `BmsConverter.Parse` / `Convert` | Header separator only allowed space (`' '`), ignoring tab-delimited headers (`#TITLE\t...`, `#WAV01\t...`); long notes with end <= start (`pos <= start`) created 0-length long notes | Support `HeaderSeparators = { ' ', '\t' }`; convert `pos <= start` long notes to short notes with warning + regression tests |
| C13-4 | `PlayOverlay.UpdateJudgmentBar` | When adding new judgment ticks (`TickN`), only `s_label` called `SetAsLastSibling()`, leaving `s_labelShadow` hidden behind new ticks | Call `s_labelShadow.transform.SetAsLastSibling()` right before `s_label` |

## 14th Audit (2026-11-22): Remaining Re-Audit Cleanup (v1.2.0)

Verification: 0 warnings/errors in Release build; harness exit code 0 (0 `[PureLogic]` failures — added WAV duration & `#RANDOM` regressions; all other checks unchanged). **In-game execution not verified with this build.** Scope issue where autoplay can also be enabled on official songs was excluded from this round by owner decision (record protection still relies solely on the `IsScorable` safeguard, unverified in-game).

| # | Location | Issue | Fix |
|---|---|---|---|
| C14-1 | `CustomSongs.ExtendToMediaLength` / `MediaDuration` | Silently returned when audio length couldn't be read (Opus, WAV, etc.), leaving `endPosition` at base song length -> transitioned to result screen mid-BGM/BGA | Added `MediaDuration.Audio` (WAV if RIFF, else Ogg); log warning if audio/video duration unreadable |
| C14-2 | `BmsConverter.Parse` | Ignored `#RANDOM`/`#IF`, including objects from all branches together and overlapping notes | Convert branch 1 only + warning (nested `#IF` unsupported). Regression test `BmsRandom` |
| C14-3 | `CustomSongs.IsCustomId` / `IsCustomSong` | Checked only `hwa_` prefix, so an official song ID starting with `hwa_` would alter lock/ownership checks | Also verify ID is registered (`s_byId`). Regular songs failing native prefix check still exit with zero allocations |
| C14-4 | `PlayOverlay` / `ModConfig` | Fixed pixel sizes for judgment bar (24×300) and key boxes (44) were too small on 4K/HiDPI | Added `OverlayScale` (0.5–4), included scale in layout cache key |
| C14-5 | `AddressableKeyRedirect.PatchedCount`, `global using` in `ModHealth.cs` | Unread property; hidden global using in unrelated file | Removed / moved to `mod/GlobalUsings.cs` |

### In-Game Verification Items
- Song select: verify regular song locks remain unchanged and `custom` category songs are unlocked (`IsCustomId` change).
- Judgment bar and key viewer layout and font sizes when `OverlayScale=2`.
- Verify a custom song using WAV `music` plays to completion before transitioning to the result screen.

## 15th Audit (2026-11-23): Full Re-Audit (Lightweight)

Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across 54 `[Guarded]`, 26 `[HarmonyPatch]`, 30 `[PatchArgs]`, 10 `[Required]`, 283 `[Layout]`, 394 `[Body]`, 35 `[Reflect]`, `[GuardKey]`, `[Mark]`, `[Fingerprint]`). **In-game execution not verified with this build.**

- Bottleneck check: Re-verified `Locate` hook (exits with zero allocs after native prefix check), `PlayOverlay.Update` (early return outside play; tick pos/text updated only on version change), `ModConfig.Load` (song start only, mtime comparison) — no further improvements needed.
- Full audit (careful read of all 22 files in `mod/`, plus harness and release scripts):
  - C15-2 `CustomSongs.ExtendToMediaLength`: Computed `endPosition` from initial BPM alone, causing songs that speed up later to end early -> `BmsConverter.PositionAfterSeconds` (per-segment calculation). Added regression test; initial implementation failed `TryGetValue<double>` on `JsonValue<int>` and was caught by harness, fixed to JSON text parsing.
  - C15-3 `BmsConverter.Convert`: Deduplicated overlapping notes; capped explicit `lanes` with 5+ entries to first 4 (regression test `BmsDuplicate`).
  - C15-4 `CustomMedia.GetCover`: On `File.ReadAllBytes` exception, "failed file" marker persisted until file modification -> remove marker on exception.
  - Checked and left untouched: `InGameSettingManager.Save` Postfix wouldn't run if original threw, leaving autoplay value unrestored (no throw path observed; Finalizer switch deferred until in-game check); transient null on concurrent `GetCover` calls (song select UI is main-thread, judged no impact).
- C15-1 `Core.OnInitializeMelon`: Startup log hardcoded `v1.1.0`, mismatching 1.2.0 build -> use `Info.Version`.
- Game build remains `25981392`, so baseline constants unchanged.

## 16th Audit (2026-11-23): Full Re-Audit -> v1.2.1

- C16-1 `CustomSongs.ExtendToMediaLength`/`PrepareChart`/`MakeFirstNoteChart`, `BmsConverter.Convert`: `JsonValue.GetValue<double>()` threw `InvalidOperationException` on int-constructed values (e.g. `["position"] = 1` created when `bgms` was absent) and numeric strings, silently skipping duration extension via `PrepareChart`'s catch -> unified into `BmsConverter.ReadDouble` (handling int/double/JsonElement/string), create new `bgms` with `1.0`. Regression test `ReadDouble`.
- C16-2 `BmsConverter.Parse`: Unrecognized `#ELSE`/`#ELSEIF` included both branch 1 and `#ELSE`, and `#IFEND` (alias of `#ENDIF` in some editors) failed to close the branch, dropping all subsequent objects -> track branch taken state (`branchTaken`). Regression test `BmsElse`.
- C16-3 `BmsConverter.Convert` deduplication: Keyed by `(start, end, lane)`, leaving both a short note and a long note starting at the same spot -> merge by `(start, lane)` keeping the longer note. Regression test `BmsOverlapHold`.
- C16-4 `#BPM 0`/negative entered `initialBpm` -> ignore and default to 130. Regression test `BmsZeroBpm`.
- C16-5 `PlayAssist.InGameSettingManager_Save_Patch`: Switched Postfix issue ("checked only" in audit 15) to Finalizer (return type `void`, no `__exception` -> original exceptions still rethrown).
- Bottleneck: New code runs only during chart conversion (once per play); hot paths unchanged.

## 17th Audit (2026-11-23): Full Re-Audit -> v1.3.0

- C17-1 `Core`/`SafePatcher` (**Update resilience, biggest gap**): Only this mod still relied on MelonLoader's automatic `PatchAll`. Harmony `PatchAll` processes patch classes sequentially and aborts all remaining classes on any exception (removed target, ambiguous new overload, renamed parameter), either disabling custom songs entirely via `ModHealth` or silently dropping optional features (judgment bar, autoplay, etc.). String-targeted hooks (`PlayDirector "Awake"/"OnDestroy"`, `PatternPlayer "ProcessInputEvent"`) wouldn't even surface as compile errors. -> `[assembly: HarmonyDontPatchAll]` + `SafePatcher.ApplyAll` (per-class try/catch, matching sibling mods sxtg2-update, DEFLATE, PUMP, muse-dash). Harness `[SafePatch]` prevents regression.
- C17-2 `CustomSong.MusicNames`: Playback (`CreateAudioClip` RIFF check) and duration (`MediaDuration.Audio`) both supported WAV, yet the candidate filename list only checked `.ogg`, ignoring `music.wav` and playing base audio (even though README documented WAV support) -> added `.wav` names (`.ogg` preferred).
- C17-3 `PlayOverlay` bottlenecks: Interop `Mathf.*`, `Color`/`Rect`/`Vector2` constructors, `Rect.x` etc. properties, and `Color.white` are not managed code — they execute `il2cpp_runtime_invoke`. Judgment bar called `Mathf.Clamp01`, `new Color`, and `Image.enabled` getter per tick (up to 32) every frame, and `Update` read `Screen.width/height` and `s_root == null` every frame -> replaced with `Rgba`/`Vec2`/`Box` (direct field assignment), `MathF`, managed flags (`s_built`, `s_tickEnabled`, `s_labelShown`), and 30-frame recheck interval. Moved shape sprite generation (`Mathf` + `new Color` per pixel — tens of thousands for 300×24) to managed code.
- C17-4 Other hot paths: In `GetDataSet` Postfix, moved `__instance == null` (Unity check) after key comparison; replaced `== null` with `is null` in `SoundData.FromHEAudioClip` (per SFX) and `DetermineRunning` release (every frame). Restricted `BuildNameBanners` log to `DiagnosticLogs=1`.
- Checked and left untouched: Main-thread `File.ReadAllBytes` cost for preview audio (once per file, LRU 8 cache — large WAVs may cause a brief hitch on song select; async deferred until HEAudio thread-safety is verified in-game); `info.txt` (`lanes`) omitted from BMS conversion cache stamp (`info.txt` is only read once at startup requiring restart — matches existing behavior).
- Verification: Build & harness run on game PC (see verification items and commit message). **In-game execution not verified with this build.**

## 18th Audit (2026-11-24): v1.3.0 Game-PC Build & Harness Measurement + Boundary Hardening

Verification: 0 warnings/errors in Release/Debug builds; harness exit code 0 (all checks passing including `[SafePatch]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C18-1 | `PlayOverlay.Build` | Unlike the managed flag `s_labelShown = false` added in audit 17, `TextMeshProUGUI.enabled` defaults to `true` after `NewText`, causing initial state mismatch before first judgment | Explicitly initialize `s_label.enabled = false; s_labelShadow.enabled = false;` in `Build()` |
| C18-2 | `MediaDuration.ReadWav` | If `data` chunk appeared before `fmt ` in a WAV file, `byteRate == 0` immediately returned `null`; missing bounds check at end of `fmt ` chunk | Record `byteRate` and `dataLen` independently regardless of order and compute once both are present; check `body + 16 <= len` + added `data`-first WAV regression test |
| C18-3 | `BmsConverter.Parse` | Ignored `#SETRANDOM n` branch value `n` (always fixed to 1); `StartsWith` directive matching could misinterpret non-standard headers sharing a prefix; duplicate `#RANDOM` warnings during `headerOnly` scan | Respect `#SETRANDOM n` branch value; check whitespace/tab/EOL boundary (`IsDirective`); suppress warnings on `headerOnly` + added `BmsSetRandom` regression test |
| U18-1 | `SafePatcher.cs` | Cloud commit `4d32c8c` in audit 17 omitted `using MelonLoader;`, causing CS0246 on `[assembly: HarmonyDontPatchAll]`; `ApplyAll` lacked duplicate-call guard | Added `using MelonLoader;`, `s_applied` guard, and `harmony`/`assembly` null checks |

## 19th Audit (2026-11-25): Offline Standalone Commit (`decf3b7`) Audit -> v1.4.0

Scope: Commit `decf3b7` (Steam/server bypass and curtain patches, 1,067 lines) added after the 18th audit and existing paths affected by it. Remaining files re-verified on top of the 18th audit results.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new `[Offline]`, `JsonMapFile`, `SongOwnership`). Verified `[Offline]` fails when a single gate line is intentionally removed (mutation test). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C19-1 | All of `SteamBypassPatches` (38 classes) | Bypass applied unconditionally to all users: even normal Steam launches skipped SDK init and login and hid server error popups | Only active when `Offline.Enabled` (config `OfflineMode`, default 0, read once at startup). Harness `[Offline]` catches missing gates and missing `[OfflineOnly]` |
| C19-2 | `SongInfo.IsAvailable/IsNotOwned/IsLock/IsNewSongMarkTarget` | Removed custom song check and unconditionally unlocked all official songs — even unowned paid DLC (`DlcProductIdCollection` exists in game) | Fixed values for custom songs only. Official songs record original results to `SongOwnership` (`UserData\PLATiNALAB\song_ownership.json`) while online, and replay recorded values offline (locked if no record) |
| C19-3 | `OfflineSession` `RequestGameStart`/`RenewGameSession`/`SendGameEnd` | Also processed official songs locally at all times -> online users' official song records never reached server. Removed `CustomSongsAllowed` check; if `SendGameEnd` hook turned off, custom song results could go to server (removed `LastStarted` check — regression of 11th audit fix) | Local processing of official songs only when `OfflineMode=1`. Restored custom song check, `LastStarted` fallback, and `CustomSongsAllowed` check |
| C19-4 | `Application.Quit` Prefix | Unconditionally returned `false` -> menu quit stopped working | Block only in offline mode before login completes or within 15s after blocking an error popup (`Offline.ShouldBlockQuit`) |
| C19-5 | Offline profile | Author's Steam ID and nickname hardcoded in public DLL | Configured via `OfflineUserId`/`OfflineNickname` (default `PLAYER`) |
| C19-6 | `CurtainBypassPatches` | Force-closed curtains even online (could break original presentation). `DetailViewerManager.SetSong` ran 2 full-scene `FindObjectsOfType` scans per song switch — song select scroll bottleneck | Curtain cleanup only in offline mode. `SetSong` path skips if within 1s of last cleanup. Kept `SectionController.Initialize` (custom pattern guard) |
| C19-7 | Song ID read in ownership hooks (preventing new bottleneck) | Check getters are called multiple times per song; reading ID via getter (`il2cpp_runtime_invoke` + string alloc) accumulates cost per song | `CustomSongs.ReadSongIdCached`: cache by IL2CPP string pointer in backing field, re-compare contents even on matching pointer (zero alloc) to guard against address reuse, verify first 32 against getter. Save once on main thread 3s after change + on exit |
| C19-8 | `song_ids.json` read/write | Corruption recovery and atomic replacement logic lived only in `CustomSongs`, unusable for new files | Extracted into `JsonMapFile` (harness regression tests: `.bak` creation, `.corrupt` preservation + recovery, reset if backup also corrupt, min-value filter) |
| C19-9 | `SongOwnershipStore` constructor (new-code bug found by harness) | Entries with only out-of-range bits remained as empty records | Discard if 0 after masking |

Design decision (owner-confirmed, 2026-11-25): Offline mode is opt-in, and official song ownership reproduces online records. Unlocking unowned paid songs is not included in public releases.

In-game verification items:
- `OfflineMode=0` + Steam: login, official song score submission, and menu quit work as in original; `song_ownership.json` is created on exit after opening song select; song select scrolling responsiveness (ownership Postfix added).
- `OfflineMode=1`: launch without Steam -> only owned songs unlocked, unowned songs locked, result screen, curtain cleanup, menu quit (after login and 15s after error) work.

## 20th Audit (2026-11-25): v1.4.0 Full Re-Audit -> v1.4.1

Scope: Careful read of new/changed paths from the 19th audit among 27 files in `mod/` (`OfflineMode`, `SteamBypassPatches`, `CurtainBypassPatches`, `SongOwnership(Store)`, `JsonMapFile`, `ModHealth`, `CustomSongPatches` ownership checks), and re-verified hot paths on the rest based on the 19th audit.
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 71 `[HarmonyPatch]`, 78 `[PatchArgs]`, 10+7 `[Required]`, 44 `[Offline]`). Verified new offline `[Required]` cross-check fails when one name is intentionally mistyped (`SteamAPI.InitExx`) (mutation test). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C20-1 | `ModHealth` (update resilience) | Required patch check only covered custom song paths. When `OfflineMode=1`, if Steam SDK / login bypass patches dropped in an update (`SafePatcher` skips only that class), startup failed or hung at login with no cause logged | Check 7 `s_offlineRequiredPatches` only in offline mode, logging `[Health] 오프라인 모드 필수 패치 누락` + workaround (`OfflineMode=0`). Does not disable custom song injection. Harness `[Required]` cross-checks names |
| C20-2 | `Offline.ShouldBlockQuit` (update resilience) | "Before login completes" only cleared on `LoginAndLoadProfile` bypass or `SongSelectDirector.Awake`. If both hooks broke in an update, menu quit stayed permanently blocked | Consider boot completed after 180s from startup + log warning |
| C20-3 | `Application.Quit` | Patched only `Quit()` — if game uses `Quit(int)` (or switches to it in an update), offline run exits straight on error | Added `Application_QuitExitCode_Patch` (same policy, `[OfflineOnly]`) |
| C20-4 | `CurtainBypassManager` (bottleneck) | Even after 19th audit throttle, ran 2 full-scene `FindObjectsOfType` scans every 1s during song select scrolling | If previous cleanup found 0 leftover curtains, set `s_sceneClean` -> skip `SetSong` scans until next scene transition signal (`Awake` / `OnSceneVisible` / `Leave`) |
| C20-5 | `SteamBypassPatches` logs (bottleneck) | Offline caused all API calls to fail, writing dummy-response and error-block logs on every call to `Latest.log` (social rankings may fire on every song switch) | 10 dummy-response success logs use `Offline.LogOnce`; 7 error-block warnings use `Offline.WarnThrottled` (10s per key, showing suppressed count) |
| C20-6 | `JsonMapFile.Write` (data resilience) | On volumes not supporting `File.Replace` (FAT32, network, some sync folders) or when `.bak` is locked, save failed -> `song_ownership.json` retried every 3s endlessly | Fall back to `.bak` copy + overwrite move, with warning log |

Checked and left untouched:
- `JsonMapFile.TryRead` reads keys with `OrdinalIgnoreCase`. If official song IDs ever differed only by case, ownership records could merge, but no such case exists — kept since shared with `song_ids.json` (folder names, case-insensitive on Windows).
- If a check getter runs online before server ownership info arrives, a transient value may be recorded. Since it overwrites when values change, opening the song select screen once and exiting leaves accurate values (matches README recommended order).
- First implementation's `ConcurrentDictionary.GetOrAdd` lambda caused `CS0656` -> rewritten without lambda (added to `AGENTS.md` Dead Ends).

In-game verification items: Audit 20 items in `AGENTS.md` §7.

## 21st Audit (2026-11-26): Careful Read of Files Skimmed in Audit 20 -> v1.4.2

Scope: Audit 20 focused on offline paths. This time carefully read `AddressableKeyRedirect`, `OfflineSession`, `PlayAssist`, `CustomMedia`, `CustomCharts`, `CustomSongs` check paths, and `PlayOverlay` update/creation paths.
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 366 `[Layout]`, 536 `[Body]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C21-1 | `CustomSongs.IsCustomSong` (bottleneck) | On `hwa_` prefix match, called `SongInfo.Id` getter (`il2cpp_runtime_invoke` + string alloc) every time to check registration. Custom songs hit this path on every `IsAvailable/IsNotOwned/IsLock/IsHidden` call | Read via 19th audit's pointer cache `ReadSongIdCached` |
| C21-2 | `CustomSongs.ReadSongIdCached` (bottleneck) | Acquired `lock` twice per cache lookup/store. Check getters may also run on loading threads, risking contention | Lock-free reads via `ConcurrentDictionary` |
| C21-3 | `CustomMedia.GetCover` (bottleneck) | Called `File.GetLastWriteTimeUtc` (disk metadata stat) for every custom cover whenever song select banners refreshed | Return cached sprite without stat within 1s for the same cover (hot reload lags at most 1s) |
| C21-4 | `PlayOverlay.Update`/`Build` (update resilience / leak) | If uGUI/TMP members changed in an update causing `Build()` to fail midway, half-built root `GameObject` leaked every frame. Update failures only logged `WarnOnce` while throwing every frame | Destroy root on `Build` failure (`DestroyRoot`). After 120 consecutive frame errors, disable overlay for the session and log error `[PlayOverlay] … 연속 오류` |

Checked and left untouched:
- `CustomCharts.ToStream` returns an empty stream if `MemoryStream` construction fails (does not revert to original). If interop `MemoryStream` constructor breaks, other paths break too, so kept.
- `AddressableKeyRedirect.Prefix` allocates a new IL2CPP string for each custom key. Only a few calls per play, so not cached.
- Unity `== null` in `InGameSettingManager.Save` and `BGAPlayer.SetClip` runs once at save/play start, so kept.

In-game verification items: Audit 21 items in `AGENTS.md` §7.

## 22nd Audit (2026-11-26): Game Update (Build 26909943) Response, Addressables Short-Circuit, Preview Cleanup -> v1.4.3

Scope: Verify updated binary fingerprint after game update, `AddressableKeyRedirect` key lookup path, `CustomMedia` preview lifecycle, `PlayOverlay` song-switch reset.
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, updated `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C22-1 | `ModHealth.TestedBuildId` / `TestedGameAssemblySize` (fingerprint update) | Game update changed Steam manifest `buildid` to `26909943` and `GameAssembly.dll` size to `107,589,120` bytes, failing harness `[Fingerprint]` and warning on startup | Updated baseline (`26909943` / `107589120`) to pass fingerprint check |
| C22-2 | `CustomSongs.FindIdIn` (bottleneck) | Called on every asset load (hundreds–thousands) in `Addressables.Locate`, linearly scanning all of `s_songsByIdLengthDesc` without checking prefix | Check `text.Contains(IdPrefix)` short-circuit first to skip array iteration in O(1) on non-custom assets |
| C22-3 | `CustomMedia.PreviewSong` / `PreviewSoundController.Stop` (state leak prevention) | Hooked `PreviewSoundController.Play` only without `Stop`, leaving `PreviewSong` pointing to the previous custom song after preview stopped — blocking audio cache eviction and risking playing custom audio when previewing the official base song | Added `PreviewSoundController.Stop` Prefix hook to safely clear `CustomMedia.PreviewSong = null;` |
| C22-4 | `PlayOverlay.Reset` (init stability) | `Reset()` cleared judgment list but kept `s_labelShown`, risking a 1-frame flash of the previous song's last judgment text on restart | Explicitly reset `s_labelShown = false;` in `Reset()` |

In-game verification items: Audit 22 items in `AGENTS.md` §7.

## 23rd Audit (2026-11-27): BMS Shift Compatibility, Long-Note Keyword Normalization, Deep I/O & Collection Optimization -> v1.4.4

Scope: `BmsConverter` channel parsing & keysound role detection, `CustomCharts` stamp I/O, `MediaDuration` WAV chunk guard, `OfflineSession` null guards, `PlayOverlay` tick expiration.
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C23-1 | `BmsConverter.Parse` (BMS compatibility bug) | When `#WAV` had 3-digit keys (001–999), `width=3` also sliced channel `08` (extended BPM, always 2-digit `#BPMxx` per BMS spec) into 3-digit chunks, dropping or corrupting BPM changes | Fixed channel `08` width to 2 digits via `int w = (channel == "03" \|\| channel == "08") ? 2 : width;` |
| C23-2 | `BmsConverter.RoleOf` (keysound match gap) | Only matched `"hold start"` / `"holdstart"`, treating common underscore/hyphen names (`hold_start`, `hold-start`, `long_start`, `hold_end`) as ordinary short notes | Strip spaces, underscores, and hyphens into `normalized` before matching for broad naming support |
| C23-3 | `CustomCharts.StampOf` (I/O bottleneck) | Called `File.Exists` followed by `File.GetLastWriteTimeUtc`, issuing 2 syscalls per file | Drop `File.Exists` and call `GetLastWriteTimeUtc` directly (0 if missing), halving stat syscalls |
| C23-4 | `MediaDuration.ReadWav` (infinite loop guard) | Malformed chunks or `size` overflow causing `nextPos <= pos` risked infinite loop | Added `if (nextPos <= pos) break;` safeguard |
| C23-5 | `OfflineSession.ComputeAccuracy` (defensive coding) | Possible NRE in `AccuracyV2Formula` if `request.Judge` is null | Added `request?.Judge == null ? 0 : ...` null guard |
| C23-6 | `PlayOverlay.UpdateJudgmentBar` (GC/collection optimization) | When all ticks expired, `RemoveRange(0, expired)` caused unnecessary array element shifts | O(1) clear via `expired >= s_history.Count ? s_history.Clear() : ...` |

In-game verification items: Audit 23 items in `AGENTS.md` §7.

## 24th Audit (2026-11-27): BGA Absolute Path Stabilization, VRAM Leak Prevention, Lock-Free Ownership, Stable BMS Sort -> v1.4.5

Scope: `CustomMedia` video path & cover sprite VRAM management, `SongOwnershipStore` lock contention, `BmsConverter` parse-order guarantee, `CustomSongs` song-number range validation.
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C24-1 | `CustomMedia.Apply` (BGA playback bug) | `new Uri(path).AbsoluteUri` URL-encoded `#` and spaces (`%23`, `%20`), causing Windows Media Foundation backend to fail opening the file | Pass `Path.GetFullPath(path)` directly per Unity's recommended standard to support special chars/spaces/Unicode paths |
| C24-2 | `CustomMedia.GetCover` (GPU VRAM leak) | If `Sprite.Create` threw after `Texture2D` creation, the texture instance leaked in VRAM | Wrap in `try-catch` to explicitly `Destroy(tex)` if `Sprite.Create` throws |
| C24-3 | `SongOwnershipStore` (song select hot-path bottleneck) | Repeatedly querying ownership for all songs on offline song select used `lock (_lock)`, causing thread contention | Switch to `ConcurrentDictionary<string, int>` for fully lock-free reads (`TryGet`) |
| C24-4 | `BmsConverter.BmsObject` (unstable sort) | `List<T>.Sort()` is unstable, risking arbitrary reordering of objects at the same position/channel | Added parse-order `Index` to `BmsObject` and compare indices to guarantee stable sort |
| C24-5 | `CustomSongs.LoadSongIdMap` (overflow guard) | Malformed/corrupt song numbers risked integer overflow in `PatternIndex = 990000 + number * 10 + i` | Added `v is >= 1 and <= 99999` validity filter |

In-game verification items: Audit 24 items in `AGENTS.md` §7.

## 25th Audit (2026-11-28): Timing Throttle Stability & Timer Underflow Prevention -> v1.4.6

Scope: `CustomCharts` custom chart directory caching, `CurtainBypassPatches` curtain cleanup throttle.
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C25-1 | `CustomCharts.HasCustomChartFiles` (throttle bug) | When `s_customFilesCheckedAt` started at `long.MinValue`, `now - Volatile.Read(...)` risked arithmetic overflow/underflow breaking first-call throttle check | Snapshot `last` locally and normalize difference check safely |
| C25-2 | `CurtainBypassManager.DismissAllCurtains` (throttle bug) | When `s_lastScanTick` started at `long.MinValue / 2`, `now - Interlocked.Read(...)` risked abnormal pass/skip in throttle check | Snapshot `last` locally and clean up interval comparison |

In-game verification items: Audit 25 items in `AGENTS.md` §7.

## 26th Audit (2026-11-29): Throttle Overflow & Overlay Label Regression Fixes, Alloc-Free Section Check, BMS Guards, Doc Sync -> v1.4.7

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 6 docs): 25th audit throttle changes, 22nd audit overlay reset, `CurtainBypassPatches` pattern check, `BmsConverter` abnormal BPM/key width, `CustomSongs` chart JSON guards, doc build ID & stat sync.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new BMS regression tests in `[PureLogic]`, 86 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C26-1 | `CustomCharts.HasCustomChartFiles` (critical bug, 25th audit regression) | On initial `long.MinValue`, `now - last` overflowed signed 64-bit int to negative, making `< 5000` always true -> when `DumpCharts=false`, never scanned `CustomCharts\*.json` even once | Explicitly separate uninitialized state via `last != long.MinValue && now - last < CustomFilesCacheTtlMs` |
| C26-2 | `PlayOverlay.Reset` (UI bug, 22nd audit regression) | Cleared `s_labelShown = false` without turning off `s_label`/`s_labelShadow.enabled`, so restarting while judgment text was visible prevented entering `else if (s_labelShown)` and left old text on screen until the first note of the new song | Sync actual visibility in `Reset()` when `s_built && s_labelShown` by setting `s_label`/`s_labelShadow.enabled = false` |
| C26-3 | `CurtainBypassPatches` `SectionController_Initialize_Patch` (bottleneck / magic number) | Used magic number `patternInfo.PatternIndex >= 990000 \|\| CustomSongs.IsCustomId(patternInfo.GroupId)`, allocating managed `GroupId` string on every regular song | Unified on `CustomSongs.IsCustom(patternInfo)` (`NativeField` alloc-free fast path) |
| C26-4 | `BmsConverter.Parse` (data resilience) | `Infinity`/`NaN`/negative `#BPMxx` entered `BpmTable` (`Infinity > 0` is true), risking JSON serialization exceptions; 1-digit typo in `#WAV` could shrink width to 1 | Filter `#BPMxx` with `b > 0 && !double.IsInfinity(b)`; enforce object width `Math.Max(2, ...)` |
| C26-5 | `CustomSongs.PrepareChart` (data resilience) | `null` or non-object element in user `chart.json` `bgms` array threw on `b!["sound"]` | Guard with `if (b is JsonObject bo) bo["sound"] = baseSound;` |
| C26-6 | Docs & harness (`README`, `PROGRESS`, `docs/hooks`, `PureLogicTests`) | Stale build ID (`25981392`), old patch counts (`26`, `71`), missing `PreviewSoundController.Stop`, unreflected `Save` Finalizer | Synced all docs to `26909943` and measured counts; added `PureLogicTests` regressions for invalid `#BPMxx`, 3-digit WAV + ch08, and `hold_start`/`hold-end` |

In-game verification items: Audit 26 items in `AGENTS.md` §7.

## 27th Audit (2026-11-29): Eliminating All Negative Initial Timestamps, Alloc-Free BMS Numbers, Offline Reflection Fallbacks -> v1.4.8

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): timing throttles (`CurtainBypassPatches`, `OfflineMode`), `BmsConverter` number parsing/alloc-free/`#LNOBJ` comparison, `CustomCharts.Sanitize` string alloc removal, `SteamBypassPatches` offline profile/reward map resilience, `CustomSongs`/`PlayOverlay` guards & caches.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new `ReadDouble`/`PositionAfterSeconds` defensive tests in `[PureLogic]`, 88 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 39 `[Reflect]`, `[GuardKey]` IsDisabled 76 / Fail 69 / Guarded 80, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C27-1 | `CurtainBypassPatches`, `OfflineMode` (initial timer values) | Negative `long.MinValue / 2` initial values remained in `s_lastScanTick`, `s_lastBlockedErrorTick`, and `WarnThrottled`, vulnerable to signed int overflow/underflow | Standardized initial values to `0` and explicitly separated uninitialized state via `last > 0 && now - last < ...` |
| C27-2 | `BmsConverter` `TryDouble`, `PositionAfterSeconds`, `Convert` (data resilience) | `TryDouble` didn't filter `NaN`/`Infinity`; `PositionAfterSeconds` allowed negative/`NaN` keys; `#LNOBJ` used case-sensitive `==` | Reject `NaN`/`Infinity` in `TryDouble`; filter `p >= 0` in `PositionAfterSeconds`; use `OrdinalIgnoreCase` for `#LNOBJ` |
| C27-3 | `BmsConverter.ReadDouble`, `CustomCharts.Sanitize` (bottleneck / allocs) | `ReadDouble` allocated `ToJsonString()` for every numeric node; `Sanitize` allocated `StringBuilder` even on clean keys | Alloc-free `TryGetValue<double/int/long>` fast path and `IndexOfAny` alloc-free short-circuit for clean keys |
| C27-4 | `SteamBypassPatches` (`UserSurface.GetUserProfile`, `RewardManager.Load`) (update resilience) | Assigned `UserProfile.Nickname`/`PlayerCode` and `RewardManager._newRewardMap` directly with no fallback path | Split into `[Guarded]` direct path + `UpdateResilience` reflection fallback, integrated into harness `[Reflect]` check |
| C27-5 | `CustomSongs.IsCustomSong`, `PlayOverlay.ShapeSprite` (short-circuit / cache) | Strengthen `IsCustomSong` short-circuit when 0 songs registered; reduce bulk cache clears when exceeding `ShapeSprite` cap (64) | Short-circuit on `s_byId.Count == 0`; raise `s_shapeSprites` cap to 128 |
| C27-6 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed regression tests for new `ReadDouble` path and invalid `PositionAfterSeconds` keys plus audit 27 stats/docs sync | Added `PureLogicTests` regressions and synced all docs to v1.4.8 and latest harness counts |

In-game verification items: Audit 27 items in `AGENTS.md` §7.

## 28th Audit (2026-11-29): Offline Login/Prologue Hook Isolation, Hot-Path Deduplication, Template/Media Guards -> v1.4.9

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `SteamBypassPatches` offline session/prologue isolation, `CustomSongs`/`AddressableKeyRedirect`/`PlayOverlay` hot-path optimization, `BmsConverter`/`MediaDuration`/`MakeFirstNoteChart` guards.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new `#LNOBJ`/Ogg header tests in `[PureLogic]`, 89 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 39 `[Reflect]`, `[GuardKey]` IsDisabled 78 / Fail 71 / Guarded 82, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C28-1 | `SteamBypassPatches` (`LoginProcedure`, `TitleDirector`) (update resilience) | `SetupOfflineSession` shared `[Guarded]` key with `LoginAndLoadProfile`, risking disabling the entire login patch if one `RuntimeDatabase` field changed; `LoadNextScene` failure also aborted returning `CompletedTask` | Split keys and isolated methods into `LoginProcedure.SetupOfflineSession` and `TitleDirector.LoadNextSceneDirect` to protect core patches (`SuccessResult`, `CompletedTask`) |
| C28-2 | `CustomSongs.IsCustomSong`, `AddressableKeyRedirect.Prefix` (bottleneck / duplication) | On custom song match, `IsCustomSong` discarded `idPtr` read via `TryReadPointer` and re-read it in `ReadSongIdCached`; `Locate` re-ran managed `Contains` after native scan and didn't short-circuit on 0 songs | Extracted `ResolveSongIdFromPtr(idPtr)` to eliminate duplicate native read; added `CustomSongs.HasSongs` short-circuit and `confirmedHasPrefix` to skip duplicate `Contains` |
| C28-3 | `PlayOverlay` `UpdateJudgmentBar`, `UpdateKeyViewer` (per-frame short-circuit) | Ran loop/buffer checks every frame even when idle (no ticks/label) or no keys bound | Early short-circuit on idle (`s_history.Count == 0 && s_ticks.Count == 0 && !s_labelShown`) and `labels.Length == 0 && s_keys.Count == 0` |
| C28-4 | `CustomSongs.MakeFirstNoteChart` (template chart stability) | Missing filter for negative/`NaN`/`Infinity` note positions and risk of early end when `endPosition` was shorter than first note | Filter valid positions (`pos >= 0`) and enforce minimum `endPosition >= Math.Ceiling(firstPos) + 2` |
| C28-5 | `BmsConverter` `#LNOBJ`, `MediaDuration` `ReadOgg`/`FindBox` (data guards) | `#LNOBJ` length mismatch and possible orphan `openHold` inside long-note spans; unverified Ogg first-page version | Normalize `#LNOBJ` to `width` and clean overlapping `openHold`; verify Ogg first-page version (`headBuf[4] == 0`) and MP4 `size <= 0` |
| C28-6 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed `#LNOBJ` lowercase/extra-length and non-standard Ogg header regression tests plus audit 28 stats | Added `PureLogicTests` regressions and synced all docs to v1.4.9 and latest harness counts |

In-game verification items: Audit 28 items in `AGENTS.md` §7.

## 29th Audit (2026-11-29): BMS/Config Parsing Guards, String Alloc Removal, Per-Field Offline Session Reflection Fallbacks -> v1.5.0

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `BmsConverter` `#WAV` pre-classification & quotes/`NaN` guards, `CustomSongs` duplicate difficulty & `FindIdIn`, `ModConfig` `#RGB`/`#RGBA` & clamping, `PlayOverlay` `KeyLabel` cache, `SteamBypassPatches` offline session & `LoginOutcome` fallback.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new `#WAV` quotes/`NaN` tests in `[PureLogic]`, 95 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 44 `[Reflect]`, `[GuardKey]` IsDisabled 84 / Fail 77 / Guarded 88, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C29-1 | `SteamBypassPatches` (`LoginProcedure`, `LoginSurface`) (update resilience) | 5 `RuntimeDatabase` properties bundled into one method -> 1 change skipped all other settings; `new LoginOutcome(bool, string, bool)` lacked fallback on constructor change | Split 5 properties into independent `[Guarded]` + `UpdateResilience` reflection fallbacks; added dynamic constructor lookup fallback for `LoginOutcome` |
| C29-2 | `BmsConverter.Convert`, `CustomSongs.FindIdIn`, `PlayOverlay.KeyLabel` (perf / allocs) | BMS loop allocated temp strings per note in `RoleOf` (`ToLowerInvariant` + 3 `Replace`s); `FindIdIn` re-scanned full string; `KeyLabel` ran P/Invoke every time | Pre-cache role/BGM flag per `#WAV` key; position-based `IndexOf(IdPrefix)` search; `s_keyLabelCache` caching |
| C29-3 | `CustomSong.Load` (duplicate difficulty guard) | Duplicate difficulties or multilingual aliases in `info.txt` caused `s_byKey` collision and duplicate pattern injection | Deduplicate normalized difficulties and log warning |
| C29-4 | `BmsConverter` `#WAV`/`#LNOBJ`, `PositionAfterSeconds` (data guards) | Double-quoted (`"`) `#WAV` filenames failed matching; `NaN`/`Infinity` could enter `PositionAfterSeconds` | Strip enclosing quotes during parse and guard `startPos`/`seconds` against `NaN`/`Infinity` |
| C29-5 | `ModConfig.ColorOf` (config input guards) | Missing `#RGB`/`#RGBA` short hex support and no clamping/guard for out-of-range/`NaN` `R,G,B,A` | Support `#RGB`/`#RGBA`, reject `NaN`/`Infinity`, clamp channels to `[0, 1]` |
| C29-6 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed `#WAV` quotes & `PositionAfterSeconds` `NaN` tests and audit 29 stats | Added `PureLogicTests` regressions and synced all docs to v1.5.0 and latest harness counts |

In-game verification items: Audit 29 items in `AGENTS.md` §7.

## 30th Audit (2026-11-29): Alloc-Free BMS Spans, Single-Pass Sanitization, Category/Duration Reflection Isolation -> v1.5.1

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `BmsConverter` channel whitespace/BPM range/span classification, `CustomSongs` media duration cap, `JsonMapFile` whitespace keys & temp file cleanup, `TextSanitizer` single pass, `ModConfig`/`PlayOverlay` integer position codes, `CustomSongPatches` category key/duration isolation.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new BMS whitespace/BPM range & `JsonMapFile` whitespace key tests in `[PureLogic]`, 97 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 46 `[Reflect]`, `[GuardKey]` IsDisabled 86 / Fail 79 / Guarded 90, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C30-1 | `CustomSongPatches` (`CategoryCacheFactory`, `DetermineRunning`) (update resilience) | Logging `SongCategoryKey` bundled inside `AddCategory` -> changing it broke adding the `custom` category itself; `DurationMicroSec` lacked fallback on direct access failure | Split `CategoryCacheFactory.ReadSongCategoryKey` and `PatternPlayer.ReadDurationDirect` + added `UpdateResilience` reflection fallback |
| C30-2 | `BmsConverter.ClassifyFileRole`, `TextSanitizer.Sanitize` (alloc/scan optimization) | 3 allocations (`ToLowerInvariant` + `Replace`) per `#WAV` entry; `TextSanitizer` scanned clean strings 3 times | `stackalloc char` single-pass span normalization; unified `Sanitize` pre-checks into single loop |
| C30-3 | `ModConfig.JudgmentBarSideCode`, `PlayOverlay` (per-frame optimization) | `UpdateJudgmentBar` did 2 case-insensitive string comparisons of `JudgmentBarSide` every frame | Precompute integer code (`0/1/2`) on `ModConfig` load and compare ints per frame |
| C30-4 | `BmsConverter.Parse`, `CustomSongs.ExtendToMediaLength` (data guards) | Whitespace in channel data broke slicing and extreme BPMs risked runaway values; corrupt headers could inject ultra-long media durations (`> 7200s`) | Strip whitespace in channel data and clamp BPM (`0.1–100000`); cap valid media duration (`0 < s <= 7200`) |
| C30-5 | `JsonMapFile` (`TryRead`, `Write`) (storage stability) | Allowed whitespace-only JSON keys and could leave `.tmp` files behind on save exception | Filter `!string.IsNullOrWhiteSpace(k)` and clean up `.tmp` on `Write` failure |
| C30-6 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed BMS whitespace/range & `JsonMapFile` whitespace key tests and audit 30 stats | Added `PureLogicTests` regressions and synced all docs to v1.5.1 and latest harness counts |

In-game verification items: Audit 30 items in `AGENTS.md` §7.

## 31st Audit (2026-11-29): Alloc-Free BMS Empty Slots, BGA/Score Reflection Fallbacks, Media Filters -> v1.5.2

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `BmsConverter` alloc-free empty slots / `#WAV`/`#BPM` key sanitization, `CustomSongs.PrepareChart` `baseSound` & min length guards, `MediaDuration.Cached` common filter, `EncodingHelper` empty-file short-circuit, `PlayOverlay` tick loop, `CustomMedia` BGA / `OfflineSession` score reflection fallbacks.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new 192-division BMS & empty-file encoding tests in `[PureLogic]`, 98 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 49 `[Reflect]`, `[GuardKey]` IsDisabled 88 / Fail 81 / Guarded 91, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C31-1 | `CustomMedia` `BGAPlayer`, `OfflineSession` `FinalScore` (update resilience) | No reflection fallback if direct access to `bga._videoPlayer` or `request.Score`/`FinalScore` failed | Split `BGAPlayer.GetVideoPlayerDirect` and `OfflineSession.ReadFinalScoreDirect` + added `UpdateResilience` reflection fallbacks |
| C31-2 | `BmsConverter.Parse`, `EncodingHelper`, `PlayOverlay` (perf / allocs) | Allocated `Substring` + `ToUpperInvariant` for tens of thousands of `"00"` empty slots in BMS; created `MemoryStream` even on empty files; pre-checked inactive tick slots | Pre-check `IsAllZero(ReadOnlySpan<char>)` for zero allocs on `"00"`; immediate return on empty files; check `i >= activeCount` first |
| C31-3 | `CustomSongs.PrepareChart`, `MediaDuration.Cached`, `BmsConverter` (data guards) | Checked only `baseRoot["bgms"][0]` and lacked `endPosition <= 0` guard; `Cached` could store invalid durations; `#WAV`/`#BPM` allowed empty keys | Scan for valid `sound` and enforce min `endPosition = 10`; block `<= 0`/`NaN`/`Infinity` in `Cached`; trim & guard empty keys |
| C31-4 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed 192-division `"00"` & empty-file encoding tests and audit 31 stats | Added `PureLogicTests` regressions and synced all docs to v1.5.2 and latest harness counts |

In-game verification items: Audit 31 items in `AGENTS.md` §7.

## 32nd Audit (2026-11-29): Alloc-Free BMS Channel/Slice, Value-Tuple Stamp, SectionRecords/Pattern Collection Isolation -> v1.5.3

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `BmsConverter` `#PLAYLEVEL` float rounding / default meter warning suppression / channel & slice alloc removal, `CustomCharts` `Stamp` value tuple, `CustomSongs` level/base-pattern isolation, `ModConfig` quotes & comma-decimal support, `OfflineSession` `SectionRecords` reflection fallback.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new `#PLAYLEVEL` rounding & default meter tests in `[PureLogic]`, 100 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 51 `[Reflect]`, `[GuardKey]` IsDisabled 90 / Fail 83 / Guarded 93, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C32-1 | `OfflineSession` `EnsureSectionRecords`, `CustomSongs` `CollectBasePatterns` (update resilience) | Missing fallback on `SectionRecords` direct access failure; `CollectBasePatterns` (`LineModeType`) coupled to `Inject` body | Isolated each with independent `[Guarded]` key + `UpdateResilience` reflection fallback / `basePattern` fallback |
| C32-2 | `BmsConverter.Parse`, `CustomCharts.StampOf` (alloc removal) | Double alloc (`Substring` + `ToUpperInvariant`) per channel/slice; `params string[]` + `StringBuilder` alloc per chart cache lookup | Return constant via `InternChannel` & single-alloc `SliceUpper`; convert `CachedChart.Stamp` to value tuple |
| C32-3 | `BmsConverter`, `CustomSongs`, `ModConfig` (parsing compatibility) | Ignored float `#PLAYLEVEL 9.5`; false warning on `#00102:1.0` default 4/4 meter; lacked quoted/comma-decimal config values | Round in `TryPlayLevel` (`1–99`); exclude `meter == 1.0`; `Trim('"')` and comma normalization for `Float` |
| C32-4 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed `#PLAYLEVEL` rounding & default meter tests and audit 32 stats | Added `PureLogicTests` regressions and synced all docs to v1.5.3 and latest harness counts |

In-game verification items: Audit 32 items in `AGENTS.md` §7.

## 33rd Audit (2026-11-30): Overlay Idle Short-Circuit, Negative BMS Measure / Duplicate Lane Fixes, Static Cache Caps, HookGuard Promotion -> v1.5.4

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `PlayOverlay` active tick short-circuit & `-0.0 ms` prevention, `BmsConverter` negative measures / duplicate lanes, `CustomSongs` ID exhaustion fallback, static cache/log caps, `CustomMedia` managed `UnityEngine.Object` ref comparisons, `OfflineSession` 4-path `HookGuard` promotion.
Verification: 0 warnings/errors in Release build; harness exit code 0 (12 `[TextSanitizer]`, `[PureLogic]` including negative measure / duplicate lane tests, 100 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 51 `[Reflect]`, `[GuardKey]` IsDisabled 94 / Fail 87 / Guarded 93 / report-only 11, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C33-1 | `PlayOverlay.UpdateJudgmentBar`, `Reset` (UI bug) | Pooled `s_ticks` list count never hit 0, defeating idle short-circuit after first note; active ticks could linger on retry and display `-0.0 ms` | Introduced `s_activeTickCount` to sync short-circuit and reset; normalize `|ms| < 0.05` to `0` |
| C33-2 | `BmsConverter` `Parse`/`Convert`, `CustomSongs.Scan` (parsing/ID bug) | Negative measure `#-0111:01` accepted; duplicate `lanes` overwrote earlier lane; exceeding 99999 broke ID consistency on next run | Enforce `NumberStyles.None`; deduplicate via `Distinct`; scan `1..99999` for free slot fallback |
| C33-3 | `HookGuard`, `ModConfig`, `PlayOverlay`, `AddressableKeyRedirect`, `CustomMedia`, `CustomSongPatches`, `OfflineMode` (memory) | Static log/warning/label caches uncapped, risking unbounded growth in long sessions | Applied per-collection caps (256–1024) |
| C33-4 | `CustomMedia` (`GetClip`, `GetCover`, `BGAPlayer.SetClip`) (hot path) | Called `== null` / `!= null` (`il2cpp_runtime_invoke`) on `UnityEngine.Object` | Replaced with managed reference checks `is null` / `is not null` |
| C33-5 | `OfflineSession` (`ComputeAccuracy`, `ComputeMastery`, `FillSnapshot`, `SetEmptyResponseArrays`) (update resilience) | Report-only `[Guarded]` status caused repeated exceptions on every song end if broken by update | Connected `HookGuard.IsDisabled` short-circuit and `HookGuard.Fail` reporting |
| C33-6 | Harness & docs (`PureLogicTests`, `Program`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed negative measure / duplicate lane / special whitespace tests and audit 33 stats | Added regressions and synced all docs to v1.5.4 and latest harness counts |

In-game verification items: Audit 33 items in `AGENTS.md` §7.

## 34th Audit (2026-11-30): Lazy Chart Stream Copy, Span Extensions, BMS Header Isolation, Dual Config Stamps, Judge Logging Isolation -> v1.5.5

Scope: Full file audit (29 in `mod/`, 6 in `tools/`, 7 docs): `CustomCharts` lazy original stream read, `BmsConverter.FindFor` existence guard / span extension match, `CustomSong.Load` `TryParseHeader` isolation, `ModConfig` dual stamp, `PlayOverlay` cache clear order / ref comparison, `PlayAssist` logging property isolation.
Verification: 0 warnings/errors in Release build; harness exit code 0 (including new `FindFor` missing-dir / uppercase-ext tests in `[PureLogic]`, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / report-only 11, 0 failures on `[Fingerprint]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C34-1 | `CustomCharts.Process` (bottleneck / unnecessary copy) | Always copied original stream via `ReadAll` from IL2CPP to managed array even on cache hit or existing-song override | Lazy `TryEnsureOriginalBytes` copies only on cache miss or dump |
| C34-2 | `BmsConverter.FindFor`, `CustomSong.Load` (stability / allocs) | `DirectoryNotFoundException` if folder deleted; string alloc per extension; corrupt `.bms` header aborted loading entire song | `Directory.Exists` / exception guard & `HasBmsExtension` span check; `TryParseHeader` isolation |
| C34-3 | `ModConfig.Load` (hot-reload accuracy) | Compared `LastWriteTimeUtc.Ticks` only, risking missed reloads on same-second saves or FAT32 | Dual `(Ticks, Length)` stamp comparison |
| C34-4 | `PlayOverlay` (`FindFont`, `ShapeSprite`) (flicker / ref checks) | Clearing cache during `SetRect` could destroy newly created sprite; `!= null` IL2CPP calls remained | Call `ClearShapeSpritesIfFull` before layout; standardize on `is not null && !WasCollected` |
| C34-5 | `PlayAssist.ProcessJudgeResult` (update resilience) | Logging property `TimingOffsetMilliseconds` coupled to `Handle` body -> breaking it disabled judgment bar and All Perfect altogether | Split `PlayAssist.ReadTimingOffset` `[Guarded]` + `UpdateResilience` fallback |
| C34-6 | Harness & docs (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | Needed `FindFor` missing-dir / uppercase-ext tests and audit 34 stats | Added regressions and synced all docs to v1.5.5 and latest harness counts |

In-game verification items: Audit 34 items in `AGENTS.md` §7.

## 35th Audit (2026-11-30): Build 26909943 (Unity 6000.3.28f1) Real Interop Update & Harness SHA-512 Verification -> v1.5.6

Scope: Resolve build/binding failures against regenerated `Il2CppAssemblies` (165 assemblies, 32,368 types) from running Build `26909943` (Unity `6000.3.28f1`) and prevent recurrence.
Verification: 0 warnings/errors in Release build; harness exit code 0 (`[NamePattern]` 0 missed / 0 false positives, 0 failures on 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / report-only 11, `[Fingerprint]` including `GameAssemblyHash` SHA-512 0 failures). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C35-1 | `mod/PLATiNALAB.Mod.csproj`, `SteamBypassPatches` (`SetDbNicknameDirect`) | In Unity `6000.3.28f1`, `RuntimeDatabase.UserNickname` changed to `Il2CppR3.ReactiveProperty<string>` with `Il2CppR3.dll` added, causing `CS0012` and runtime `MissingMethodException` | Added `Il2CppR3.dll` reference and recompiled against new interop |
| C35-2 | `SteamBypassPatches` (`SetDbUserIdDirect`, `SetReactiveValue`) | `RuntimeDatabase.UserId` changed from `string` to `UserId(Il2CppSystem.Guid)`, causing `CS0029` and runtime `MissingMethodException` | Added `BuildOfflineUserGuidString` to assign `UserId(new Il2CppSystem.Guid(...))` and `Guid` wrapping in reflection fallback |
| C35-3 | `InteropNames.s_typePatterns` | 1 C# `file`-scoped type (`_LiveList_<65hex>__...`) in new `Il2CppR3.dll` missed by `[NamePattern]` | Added regex `^_.+_[0-9A-Fa-f]{64,}__` (0 missed, 0 false positives) |
| C35-4 | `tools/interop-harness/Program.cs` (`VerifyFingerprint`) | Blind spot where harness passed with stale `Il2CppAssemblies` if MelonLoader hadn't been run after game update | Added `Config.cfg` `GameAssemblyHash` vs `GameAssembly.dll` SHA-512 check (fails if not generated) |
| C35-5 | `Core.cs`, docs (`AGENTS`, `PROGRESS`, `README`, `CHANGELOG`, `hooks`) | Remaining `6000.3.25f1` Unity version text and needed `v1.5.6` sync | Bumped version to `1.5.6` and synced `6000.3.28f1` + audit 35 harness results |

In-game verification items: Audit 35 items in `AGENTS.md` §7.

## 36th Audit (2026-11-30): Autoplay / BMS / Overlay / Media / Reflection / Health / Harness Improvements -> v1.5.7

Scope: Full code & harness audit (29 in `mod/`, 6 in `tools/`, 6 docs): `PlayAssist` `ReadIsScorable` isolation, `BmsConverter` `PitchNote` & key filter fixes, `PlayOverlay` sprite reserve / sign consistency / idle `Time.time` short-circuit, `CustomSong` empty-meta guard, `CustomMedia` broken clip destroy / `IsDisabled` short-circuit, `UpdateResilience` valid `null` fallback prevention, `ModHealth` per-overload required patches, `CustomSongs.TryCheckCustomOrReadId` unified native read, harness `Evaluate` / fallback / missing-DLL failure enforcement.
Verification: 0 warnings/errors in Release build; harness exit code 0 (`[NamePattern]`, `[Pattern+Shape]`, `[All]` 0 missed / 0 false positives, lambdas 47/47 & 621/621, `[PureLogic]` including `#WAVCMD`/`#WAVVOL` & pitch auto-lane tests, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, `[Required]` 11 required + 8 offline required, 393 `[Layout]`, 588 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / report-only 10, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C36-1 | `PlayAssist.ApplyAutoPlay` | `ReadIsScorable()` was inside `AutoPlayHook` `try/catch`, so on `IsScorable` binding failure `AutoPlayHook` turned off and `RestoreAutoPlay()` couldn't revert `Extra.AutoPlay` | Moved `ReadIsScorable()` to its own `IsScorableHook` `try/catch` followed by `RestoreAutoPlay()` |
| C36-2 | `BmsConverter` (`Parse`, `Convert`) | Directives like `#WAVCMD`/`#WAVVOL` inflated slice width to 3; `Role.Pitch` ran after lane check, ignoring off-lane pitch notes and including pitch-only channels in auto-lanes | Filter 2/3-char alphanumeric slot IDs (excluding `WAVCMD`/`WAVVOL`); handle `Role.Pitch` before `!inLane` and exclude pitch-only channels from auto-lane candidates |
| C36-3 | `PlayOverlay.UpdateJudgmentBar`, `ClearShapeSpritesIfFull` | Creating 4 sprites during layout could clear cache and destroy a just-created sprite; `displayMs == 0f` could show `(SLOW)`; called `Time.time` on idle frames | Added `ClearShapeSpritesIfFull(reserve: 4)`, unified `FAST`/`SLOW` sign on `displayMs`, added `s_hasPending` to move `Time.time` past early short-circuit |
| C36-4 | `CustomSong.Load`, `CustomMedia` (`GetClip`, `CreateAudioClip`) | Blank values in `info.txt` overwrote defaults/BMS fallback; failed `SetClipData` cached empty `HEAudioClip` in `s_clips`; `GetClip` read disk before checking `IsDisabled` | Added `!string.IsNullOrWhiteSpace` guard; `DestroyClip` and return `null` on `!okBytes \|\| !okFormat`; check `HookGuard.IsDisabled` at `GetClip` entry |
| C36-5 | `UpdateResilience`, `ModHealth`, `CustomSongPatches` | Re-ran `FindBacking` even when property legitimately returned `null`; `PatternParser.Parse`/`Application.Quit` overloads undistinguished; song select scroll read `SongInfo.Id` native field twice | Split `TryGetRaw` and handle nullable success in `TryCast`; added param-type signature matching to `ModHealth` & harness; unified via `CustomSongs.TryCheckCustomOrReadId` |
| C36-6 | `tools/interop-harness/Program.cs`, cleanup, docs | `Evaluate` failures & `FindModDll() == null` passed with exit code 0, and fallback on `Config.cfg` regex mismatch was omitted; unused `using`s & whitespace | Propagate `Evaluate` failure & `FindModDll() == null`; warn and fall back to mtime on SHA-512 mismatch; added `PureLogicTests` regressions; synced `using`s & v1.5.7 docs |

In-game verification items: Audit 36 items in `AGENTS.md` §7.

## 37th Audit (2026-12-01): File Stamps, BOM, Single-Open I/O, Apostrophe, Map Write Serialization -> v1.5.8

Scope: File, encoding, media, and chart pipeline audit (`MediaDuration`, `CustomMedia`, `CustomCharts`, `EncodingHelper`, `TextSanitizer`, `JsonMapFile`, `PureLogicTests`, `Program`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (13 `[TextSanitizer]`, 0 `[PureLogic]` failures including UTF-32 LE BOM & `MediaDuration` missing / same-second size change tests, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 395 `[Layout]`, 592 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / report-only 10, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C37-1 | `MediaDuration` (`Cached`, `ReadAudio`) | Non-zero `LastWriteTimeUtc` on missing files permanently cached `null` + missed same-second size changes; `ReadAudio` opened WAV/OGG files twice | Apply `FileInfo.Exists` + `(Ticks, Length)` stamp; open `FileStream` once and rewind |
| C37-2 | `CustomMedia`, `CustomCharts` | `GetLastWriteTimeUtc.Ticks`-only stamp missed same-second overwrites; `== null` remained in `DestroyClip`/`DestroySprite` | Dual `(Ticks, Length)` stamp, early return if missing, standardized `is null`/`is not null` |
| C37-3 | `EncodingHelper` (`DetectEncoding`, `ReadAllLinesSafe`) | 4-byte UTF-32 LE BOM preempted by UTF-16 LE BOM; duplicate file read on I/O failure | Check UTF-32 LE/BE BOM first; separate in-memory byte decoding fallback |
| C37-4 | `TextSanitizer`, `JsonMapFile.Write` | Documented `ʼ` (U+02BC) missing from replacement logic; lacked `.tmp` write lock and cached options | Reflected `ʼ` in 4 places; added `s_writeLock` and reused static `JsonSerializerOptions` |
| C37-5 | Harness & docs (`PureLogicTests`, `Program`, `AGENTS`, `PROGRESS`, `chart_format`) | Needed new edge-case regressions and audit 37 sync | Added 3 regression tests and synced all docs to v1.5.8 and latest harness counts |

In-game verification items: Audit 37 items in `AGENTS.md` §7.

## 38th Audit (2026-12-01): Short-Circuit Promotion of 4 Report-Only `[Guarded]`, Hot-Path Ref Checks, Atomic State Transitions -> v1.5.9

Scope: Update resilience and multi-thread hot-path audit (`OfflineSession`, `CustomSongPatches`, `PlayAssist`, `PlayOverlay`, `ModHealth`, `DiagnosticPatches`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 399 `[Layout]`, 592 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / report-only 6, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C38-1 | `OfflineSession` (`CreateRecordDirect`, `ReadMasteryRawDirect`, `CreateEmptySectionRecords`) | Report-only status meant signature breakage on update caused repeated exceptions every play end | Promoted to `HookGuard.IsDisabled`/`Fail` short-circuit; changed `CreateEmptySectionRecords` return to `object` to break non-`[Guarded]` coupling |
| C38-2 | `CustomSongPatches.TextResource` (`SetTextRenderTypeDirect`) | Failing once across 5 category slots repeated exceptions for every slot | Wired `SetTextRenderTypeDirectHook` `IsDisabled`/`Fail` short-circuit |
| C38-3 | 5 hot-path spots in `CustomSongPatches`, `PlayAssist`, `PlayOverlay` | Remaining Unity `== null`/`!= null` (`il2cpp_runtime_invoke`) in `DetermineRunning`, `GetDataSet`, `Save`, `ProcessJudgeResult`, `ProcessInputEvent` | Replaced with managed checks `is null` / `is not null && !WasCollected` |
| C38-4 | `ModHealth`, `DiagnosticPatches` (thread safety) | Concurrent threads could duplicate disable logs or diagnostic patches; missing `Core.Patcher == null` guard | Atomic flag transitions via `Interlocked.Exchange` and `Core.Patcher == null` guard |

In-game verification items: Audit 38 items in `AGENTS.md` §7.

## 39th Audit (2026-12-01): BMS Conversion, Custom Songs, Overlay VRAM Cleanup, GUID Offline Config, Spec Sync -> v1.5.10

Scope: Full audit of BMS converter, custom songs, overlay, config, offline mode, and doc consistency (`BmsConverter`, `CustomSongs`, `PlayOverlay`, `ModConfig`, `OfflineMode`, `PureLogicTests`, `docs/hooks.md`, `AGENTS.md`, `PROGRESS.md`, `CHANGELOG.md`, `docs/chart_format.md`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (13 `[TextSanitizer]`, 0 `[PureLogic]` failures including `#BPMCMD`/LNTYPE 1/shift-sort tests, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 399 `[Layout]`, 591 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / report-only 6, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C39-1 | `BmsConverter` (`Parse`, `Convert`, `PositionAfterSeconds`, `NoteChannel`) | Non-slot directives like `#BPMCMD` entered `BpmTable`; `NoteChannel` allocated strings per LNTYPE 1; lacked `initialBpm <= 0` guard and tie-breaking sort key | 2-char slot filter (`bpmKey.Length == 2 && IsValidWavSlotId`), static const switch mapping, `initialBpm` 130 fallback, stable `(pos, order, bpm)` sort |
| C39-2 | `CustomSongs` (`CustomSong.Load`, `FindAvailableSongNumber`, `PrepareChart`) | Invalid-length/duplicate `lanes` passed; `FindAvailableSongNumber` couldn't skip multiple `reserved` numbers in one pass; empty `bgms` used `null` `sound` | Length-2 & duplicate `lanes` filter, `while` skip over reserved numbers, `baseSound ?? ""` |
| C39-3 | `PlayOverlay` (`ShapeSprite`, `DestroyRoot`) | `Texture2D` VRAM leak if `Sprite.Create` threw; list/state caches lingered after `DestroyRoot` | Destroy `Texture2D` in `catch` and clear state/lists in `DestroyRoot` |
| C39-4 | `ModConfig`, `OfflineMode` (`OfflineUserId`, `SteamId64`) | Even after `UserId(Guid)` support, `ModConfig` only accepted 64-bit numbers and `SteamId64` returned `0` when set to GUID | Allow GUID format and return default 64-bit Steam ID fallback when non-numeric |
| C39-5 | `docs/hooks.md`, harness, all docs | Missing **Required** mark on `PatternParser.Parse(Stream)` and missing 8-item `Application.Quit` note; needed audit 39 tests & doc sync | Synced `hooks.md` required list, added audit 39 `PureLogicTests`, synced all docs to v1.5.10 |

In-game verification items: Audit 39 items in `AGENTS.md` §7.

## 40th Audit (2026-12-02): Eliminating All 6 Report-Only `[Guarded]` (Achieving 0), Blocking `SendGameEnd` Leaks, Hardening Harness Gates -> v1.5.11

Scope: Exhaustive audit of remaining 6 report-only `[Guarded]` entries and offline/harness precision (`CustomSongs`, `OfflineSession`, `CustomSongPatches`, `SteamBypassPatches`, `OfflineCheck`, `Program`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 405 `[Layout]`, 600 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / report-only 0, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C40-1 | `CustomSongs`, `OfflineSession`, `CustomSongPatches`, `SteamBypassPatches` (update resilience) | 6 report-only `[Guarded]` helpers (`Of`, `BuildLocalRecord`, `CreateEndGameResponse`, `CreateFallback`, `TextResource`, `CreateRewardMapFallback`) exposed without `HookGuard.IsDisabled` short-circuit | Promoted all 6 to non-`[Guarded]` short-circuit wrappers + `HookGuard.Fail` reporting, achieving 0 report-only entries |
| C40-2 | `OfflineSession.SendGameEnd` (custom leak prevention) | If `PatternInfo.PatternIndex` failed precheck, `SendGameEnd` could call `IsCustom` and race exceptions/fallbacks; incomplete short-circuit split on `BuildLocalRecord`/`Success`/`NetworkError` | Pre-check `HookGuard.IsDisabled(CustomSongs.PatternIndexHook)` to branch immediately on `LastStarted != null`; separated `BuildLocalRecord`/`Success`/`NetworkError` short-circuits |
| C40-3 | `OfflineSession`, `SteamBypassPatches` (fallback / GUID / reflection) | Dynamic constructor lookup depended on declaration order; `BuildOfflineUserGuidString` lacked RFC 4122 version bits; `SetReactiveValue` `Value` lookup risked `AmbiguousMatchException` | Sort descending by parameter count; set RFC 4122 v5/variant bits; traverse hierarchy with `DeclaredOnly` |
| C40-4 | `tools/interop-harness` (`OfflineCheck`, `Program`) | `OfflineCheck` excluded `Finalizer`; `VerifyHarmonyPatch` registered `PatchedKeys` before resolving target | Added `Finalizer` gate check and moved `PatchedKeys` registration inside `RecordResolved` |

In-game verification items: Audit 40 items in `docs/handover/next-steps.md`.

## 41st Audit (2026-12-02): Eliminating Hot-Path `ConcurrentDictionary` Lock Contention, `CustomMedia` Concurrency, Atomic State Transitions -> v1.5.12

Scope: Full audit of concurrency, hot-path lock contention, and IL2CPP call reduction (`OfflineMode`, `HookGuard`, `CustomSongPatches`, `CustomMedia`, `CurtainBypassPatches`, `NativeAccess`, `SafePatcher`, `ModHealth`, `PlayAssist`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 405 `[Layout]`, 600 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / report-only 0, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C41-1 | `CustomMedia` (`GetCover`, `GetClip`, `CreateAudioClip`, `LoadImage`, `SetUrl`) | `GetCover` pre-recorded `s_failedCovers` before disk read, risking false failure on concurrent loads; early `Evict*` destroyed cache on failure; checked only `RIFF` | Record `s_failedCovers` only right after `LoadImage` failure; remove early `Evict*`; verify `RIFF`+`WAVE`; permanently switch icall on `IsBindingFailure \|\| EntryPointNotFoundException` and unify ref checks |
| C41-2 | `OfflineMode`, `HookGuard`, `CustomSongPatches`, `CustomMedia` (`ConcurrentDictionary`) | `LogOnce`, `Fail`, `GetPatternFileName`, `TryReplace` evaluated `.Count` (all-segment lock) even for already-registered keys | Pre-check `!dict.ContainsKey(key)` to eliminate global locks on duplicate keys |
| C41-3 | `OfflineMode`, `NativeAccess`, `SafePatcher`, `ModHealth`, `PlayAssist` | `volatile bool` / non-atomic counters risked duplicate writes/logs under multithreading; `NativeStrings.TryGetChars` lacked length cap | Standardized on `Interlocked.Exchange`/`Volatile.Read` atomic transitions and added `length <= 1_000_000` guard |
| C41-4 | `CurtainBypassPatches` (`DismissInternal`, `Leave`) | Repeated `c.gameObject` property lookup and redundant `SetActive(false)` on already-inactive curtains | Cache `gameObject` locally, add `WasCollected` guard, disable only if `go.activeSelf` |

In-game verification items: Audit 41 items in `docs/handover/next-steps.md`.

## 42nd Audit (2026-12-02): `ModConfig` Sharing Violation Protection, `EncodingHelper`/`JsonMapFile`/`TextSanitizer` Refinement -> v1.5.13

Scope: Audit of config, encoding, JSON store, and text normalization pipeline (`EncodingHelper`, `ModConfig`, `JsonMapFile`, `TextSanitizer`, `PureLogicTests`, `Program`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (16 `[TextSanitizer]`, 0 `[PureLogic]` failures including UTF-32 BE / locked file / `null` root tests, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 406 `[Layout]`, 602 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / report-only 0, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C42-1 | `EncodingHelper`, `ModConfig.Load` (config reset bug) | On I/O errors such as sharing violations, `ReadAllLinesSafe` returned empty array and wiped existing config via `ResetToDefaults()` | Separate I/O errors via `TryReadAllLines`, preserving previous config & stamp on failure; static-cache `s_utf32Be` |
| C42-2 | `ModConfig` (`OfflineUserId`, `Int`, `ColorOf`) | Accepted `0` Steam ID and `Guid.Empty`; loose culture/whitespace handling (`HexNumber`) in `Int`/`ColorOf` | Validate `id64 > 0` / `g != Guid.Empty`; standardize `NumberStyles.Integer`/`AllowHexSpecifier` + `InvariantCulture` |
| C42-3 | `JsonMapFile` (`TryReadCore`, `LoadWithRecovery`, `Write`) | `"null"` root JSON treated as valid empty map; I/O lock failures risked moving healthy file to `.corrupt`; `Directory.CreateDirectory` threw on bare filename | Treat `parsed == null` as corrupt; separate `isIoError` to prevent `.corrupt` move; guard `!string.IsNullOrEmpty(dir)` |
| C42-4 | `TextSanitizer` & harness | Whitespace-only input preserved original whitespace; duplicate char classes in regex; lacked new edge-case tests | Return `string.Empty` for whitespace-only input; simplify regex; expand `PureLogicTests` & `VerifyTextSanitizer` (16 cases) |

In-game verification items: Audit 42 items in `docs/handover/next-steps.md`.

## 43rd Audit (2026-12-02): BMS Nested Branch Stack, 1-ULP Duplicate Merge, Chart/Media I/O & Alloc Optimization -> v1.5.14

Scope: Audit of BMS conversion, chart loading, custom song injection, and media duration analysis (`BmsConverter`, `CustomCharts`, `CustomSongs`, `MediaDuration`, `PureLogicTests`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (16 `[TextSanitizer]`, 0 `[PureLogic]` failures including nested `#IF`/`#WAV000`/1-ULP merge/oversized-chunk WAV tests, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 406 `[Layout]`, 602 `[Body]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / report-only 0, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C43-1 | `BmsConverter` (`Parse`, `IsValidWavSlotId`, `Convert`, `InternChannel`) | `#ENDIF`/`#ELSE` inside nested `#RANDOM`/`#IF` cleared outer skip state; allowed `#WAV000` slot; failed to merge 1-ULP differing duplicates; 17/57/2x/6x allocs | Track `randomStack`/`ifStack`, block `IsAllZero(key)`, O(5) `1e-9` merge, expand `InternChannel` |
| C43-2 | `CustomCharts` (`s_*Cache`, `Process`, `Parse(Stream)`) | Case-sensitive cache keys; duplicate `ChartPath` lookups & parsing empty `bytes`; standalone `Parse(Stream)` path missed `Current?.Key` | `OrdinalIgnoreCase` cache, single `ChartPath` cache + empty guard + `CreateDirectory(DumpDir)`, custom key & `Mark("Parse")` in `Parse(Stream)` |
| C43-3 | `CustomSongs` (`Inject`, `ExtendToMediaLength`) | Base-pattern scan replaced strings in all paths; repeated `baseSong.Id` IL2CPP calls in loop; unguarded non-object `bgms[0]` | `BasePatternKey` substring short-circuit, pass `s_baseSongId`, find first valid `JsonObject` & guard `bgmPos < 0` |
| C43-4 | `MediaDuration` (`ReadWav`, `ReadOgg`, `ReadMp4`, `FindBox`) | Unused `ReadWav(string)` leftover; heap `byte[]` alloc per header read; incomplete early-exit on oversized WAV chunk; 64KB Ogg tail scan limit | `ReadFully(..., Span<byte>)` + `stackalloc`, stop on `nextPos > len`, expand Ogg reverse tail scan to 128KB |

In-game verification items: Audit 43 items in `docs/handover/next-steps.md`.

## 44th Audit (2026-12-02): PlayOverlay Delayed Font & Minimized-Window Guard, UpdateResilience Indexer/Enum Hardening, Harness Diagnostic Patch Check -> v1.5.15

Scope: Completeness audit of UI overlay stability, reflection utilities, release script, harness, and docs (`PlayOverlay`, `UpdateResilience`, `release.ps1`, `Program.cs`, `README.md`, `docs/hooks.md`, `docs/chart_format.md`, `PROGRESS.md`, `AGENTS.md`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (16 `[TextSanitizer]`, 0 `[PureLogic]` failures, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 407 `[Layout]`, 603 `[Body]` (85 hook bodies), 5 `[Diag]`, 2 `[NativeField]`, 8 `[BmsFind]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / report-only 0, 4 `[Mark]`, 0 `[Fingerprint]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C44-1 | `PlayOverlay` (`LoadRanges`, `BindKeys`, `Update`, `DestroyRoot`, `EnsureFontApplied`) | `LoadRanges` range check let `NaN` through; mid-exception in `BindKeys` left partial state; computed layout while minimized (0×0) & leaked field refs on external destroy; lacked delayed recovery if initial font missing; culture-sensitive judgment label | `NaN`-safe checks, atomic swap after local setup, `s_screenW/H < 1f` guard & clear UI refs before `DestroyRoot`, `EnsureFontApplied` delayed recovery, `CultureInfo.InvariantCulture` label formatting |
| C44-2 | `UpdateResilience` (`FindPropertyUncached`, `FindBackingUncached`, `ConvertValue`, `TryCast`, `WrapAction`) | Possible false match on indexer properties (`Item[int]`); `ArgumentException` converting `double`/`float` -> enum; `is null` not unified in `WrapAction` | Filter `GetIndexParameters().Length == 0`, convert via `Enum.GetUnderlyingType`, unify `is null` ref check |
| C44-3 | `tools/release.ps1`, `tools/interop-harness/Program.cs` | Loose `git status --porcelain` array check & `-GameRoot` env var leak; `VerifyMethodBodies` skipped `DiagnosticPatches` manual entry points | `@(git status --porcelain).Count -gt 0` & `try/finally` env restore; added `DiagnosticPatches.Log*` entry points to `[Body]` check (hook bodies 80 -> 85) |
| C44-4 | All docs (`README`, `hooks`, `chart_format`, `PROGRESS`, `AGENTS`, `next-steps`, `CHANGELOG`) | Needed sync for GUID `OfflineUserId`, nested `#RANDOM`/`#IF`, `docs/handover/` layout, `Parse(Stream)` custom fallback, and audit 44 measured counts | Synced all docs to v1.5.15 |

In-game verification items: Audit 44 items in `docs/handover/next-steps.md`.

## 45th Audit (2026-12-05): Assembly Binding Isolation, `SendGameEnd` Leak Block, BMS Branch / Ogg LOH / Online Lock-Free, Harness & Doc Completion -> v1.5.16

Scope: Full code, harness, and build-script audit (`HookGuard`, `OfflineSession`, `UpdateResilience`, `CustomMedia`, `CustomSongs`, `CustomSongPatches`, `BmsConverter`, `MediaDuration`, `TextSanitizer`, `ModConfig`, `OfflineMode`, `SongOwnershipStore`, `PlayOverlay`, `PlayAssist`, `CurtainBypassPatches`, `SteamBypassPatches`, `AddressableKeyRedirect`, `JsonMapFile`, `Program.cs`, `ReflectCheck.cs`, `OfflineCheck.cs`, `PureLogicTests.cs`, `release.ps1`).
Verification: 0 warnings/errors in Release build; harness exit code 0 (19 `[TextSanitizer]`, 0 `[PureLogic]` failures, 101 `[Guarded]`, 72 `[HarmonyPatch]`, 79 `[PatchArgs]`, 11+8 `[Required]`, 409 `[Layout]`, 611 `[Body]` (85 hook bodies), 5 `[Diag]`, 2 `[NativeField]`, 8 `[BmsFind]`, 52 `[Reflect]`, `[GuardKey]` IsDisabled 109 / Fail 100 / Guarded 94 / report-only 0, 4 `[Mark]`, 0 `[ModHelpers]`, 0 `[Fingerprint]`, 0 `[SafePatch]`, 44 `[Offline]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C45-1 | `HookGuard`, `OfflineSession`, `UpdateResilience`, `CurtainBypassPatches`, `SteamBypassPatches` (update resilience) | `IsBindingFailure` missed `FileLoadException`/`InvalidProgramException`/assembly `FileNotFoundException` and wrapped exceptions; missed promoting subsequent `required: true`; `SendGameEnd` didn't recheck `PatternIndexHook` right after `IsCustom` and lacked null guards in `ComputeAccuracy`/`ComputeMastery`; `FindPropertyUncached` stopped base search on `AmbiguousMatchException`; unused patch args (`SetSong`, `SectionController.Initialize`, `FromHEAudioClip`) & unprotected indexer/ctor exceptions in `SetReactiveValue` | Expanded binding-failure exceptions, isolated `FileNotFoundException` in `Precheck`, enforced `required` promotion; `SendGameEnd` recheck, `CreateEndGameResponse` isolation & null guards; `FindDeclaredProperty` + leading `_`/`m_*` backing candidates; removed unused patch args & protected `SetReactiveValue` |
| C45-2 | `BmsConverter`, `TextSanitizer`, `CustomSongs`, `CustomSongPatches`, `CustomMedia`, `MediaDuration` (parsing/media stability) | `#RANDOM`/`#ENDRANDOM` inside skipped `#IF` polluted stack; non-audio channels (`03`–`09`) triggered BGM start/ghost pitch notes & `09` missed with 3-digit WAV; extreme BPM returned `Infinity`; Ogg `header_type` reserved bits unchecked; `\u200B` normalization order missed `"don\u200B'\u200Bt"`; `CustomSong` missed full-width separators/null ID/`endPosition` `Infinity`; `GetCover` `File.ReadAllBytes` unguarded & failed cover stat'd every call | `randomDepth` stack tracking, non-audio channel isolation, fixed 2-digit `09`, extreme BPM/Ogg reserved-bit guards; leading `\u200B` normalization; full-width separators/commas, null ID & `endPosition` guards; `ds is null` guard; `GetCover` I/O `try/catch` & 1s stat throttle on failed covers |
| C45-3 | `MediaDuration`, `SongOwnershipStore`, `OfflineMode`, `CustomMedia`, `PlayOverlay`, `PlayAssist`, `ModConfig`, `SteamBypassPatches` (bottlenecks/concurrency) | `ReadOgg` allocated 128KB on LOH every call; online `SongOwnershipStore.Record` locked every call; `SteamId64` parsed every call; `GetCoverSprite` double lookup & `GetClip` `MediaSlot` I/O inside lock; `PlayOverlay.FindFont` called IL2CPP during cooldown & `RegisterHit` lacked NaN/font-recheck/2048px cap; non-atomic `s_warned`/`PlayAssist.s_overriding`/`Offline.Initialized`; `Application.Quit` log spam risk | `ArrayPool<byte>.Shared`; lock-free fast path & atomic transitions (`Interlocked`/`Volatile`); parse `SteamId64` once in `Init()`; single `GetCoverSprite` lookup & move `GetClip` path lookup outside lock; `Environment.TickCount64` cooldown short-circuit & NaN/cap guards; `ConcurrentDictionary` & `WarnThrottled` |
| C45-4 | `tools/interop-harness` (`Program`, `ReflectCheck`, `OfflineCheck`, `PureLogicTests`) | `[PatchArgs]` didn't check return types, `Prefix` `__result` `ref`, or `__state` types; `[Diag]` handlers unchecked; `[NativeField]` didn't cross-check total mod count; `[GuardKey]` didn't enforce 0 report-only; lacked `HookGuard`/`UpdateResilience` unit tests and audit 45 regressions | Hardened return/`ref`/`__state`/`[Diag]`/`[NativeField]` checks; enforced 0 report-only in `[GuardKey]`; added `[ModHelpers]` unit checks and non-audio channel/extreme BPM/Ogg reserved-bit regressions |
| C45-5 | `tools/release.ps1`, `.gitignore`, all docs | Verification run created empty `dist/` and lacked local tag / temp note cleanup; mixed LF in `.gitignore`; needed `README`/`hooks`/audit 45 & harness counts sync | Moved `dist/` creation after `-Publish`, added local tag check & temp cleanup, unified CRLF, synced all docs to v1.5.16 |

In-game verification items: Audit 45 items in `docs/handover/next-steps.md`.

## 46th Audit (2026-12-09): Session & Check Patch Read-Through — `custom` Category Donor Set Retry & P.A.T.C.H. Null Guard -> v1.5.17

Scope: Full read-through of `OfflineSession` (443 lines) and `CustomSongPatches` (448 lines) (1st of a 10-round consecutive audit splitting files across rounds).
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures across all checks including 416 `[Layout]`, 611 `[Body]`, 0 report-only `[GuardKey]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C46-1 | `SongCategoryResourceCollection_GetDataSet_Patch` | If category UI rendered before `all` resources, the donor-less set (no background/color) was permanently cached in `s_dataSet` -> blank `custom` plate for the whole session | Track `s_lastCreateHadDonor`; if missing, retry recreation up to 5 times at 2s intervals (keep previous set on failure) |
| C46-2 | `OfflineSession.ComputeMastery` | If `patternInfo` is null, `MasteryV2Formula.CalcFromPatternInfo` threw NRE -> non-binding exception warned on every result | Return 0 if null |
| C46-3 | `SongInfo_IsNewSongMarkTarget_Patch` | Duplicated `"EncryptedBool"` string literal in 2 places (rule 6: single const for keys) | `const string Hook` |

Checked and left untouched:
- In `SendGameEnd`, if a custom song runs while the hook itself is disabled, `__result` is set to default (`default(UniTask)`) and original is blocked. Result screen may misbehave, but keeping custom scores off the server takes priority.
- `PatternPlayer.DetermineRunning` hold flag can be set/cleared concurrently by main and input threads, but even if a real end signal is cleared, the game re-sets it on the next call (`CurrentTime >= EndAt`), making it self-healing.

## 47th Audit (2026-12-09): `CustomSongs` Read-Through — Prevent Duplicate Song Injection & Broken Chart Fallback -> v1.5.18

Scope: Full read-through of `CustomSongs.cs` (1,041 lines) (2nd of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0 (102 `[Guarded]`, 417 `[Layout]`, 614 `[Body]`, 0 report-only `[GuardKey]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C47-1 | `Inject` | "Already injected" check only inspected the pattern list. If only the pattern list rebuilt, duplicate custom `SongInfo` entries were added to `SongInfoCollection` | Collect existing `hwa_` IDs in song list once during injection (`ReadExistingCustomIds`, `[Guarded]`) and skip adding `SongInfo` if present |
| C47-2 | `PrepareChart(byte[]…)` | On custom JSON parse failure, returned broken bytes as-is -> game `PatternParser` threw during load | Replace with `MakeFirstNoteChart` template from base chart (or base chart itself if template fails) |
| C47-3 | `Scan` | Hidden folders like `.git` registered as empty songs taking up IDs and list slots | Exclude folders starting with `.` |
| C47-4 | `CustomSong.Load` | Difficulties beyond 10 were silently dropped without warning | Log warning with excluded list |

Checked and left untouched: `MediaSlot`'s 5s TTL may repeat disk stats if multiple threads observe expiry simultaneously, negligible for a few `File.Exists` calls.

## 48th Audit (2026-12-09): `BmsConverter` Read-Through — 2P Channel Fallback & `PLAYLEVEL` Notation -> v1.5.19

Scope: Full read-through of `BmsConverter.cs` (730 lines) (3rd of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 `[PureLogic]` failures including 2 new tests, 418 `[Layout]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C48-1 | `Convert` auto-lane selection | Default order only checked 1P channels, so charts authored purely on 2P dropped all notes as "ignored objects" (0 notes) | Fall back to 2P order + warning only when 1P lanes have 0 notes |
| C48-2 | `TryPlayLevel` | Only accepted integer/float strings -> `12+`, `Lv.7`, `★5` became level 1 | Parse first digit run (up to 6 digits, reject if preceded by `-`) clamped to 1–99 |

Checked and left untouched:
- Even `ParseHeader` reads the whole file. Valid BMS headers can appear after data, so we don't stop early.
- Unknown keys in `info.txt` also pass through `TryPlayLevel` as level candidates, harmless since only difficulty-named keys are read.
- Editing harness source via shell heredoc converted `'\n'` into literal newlines causing CS1010 (worked around using script files).

## 49th Audit (2026-12-09): `PlayOverlay` Read-Through — Key Viewer Stickiness on Focus Loss & Input-Thread IL2CPP Call Removal -> v1.5.20

Scope: Full read-through of `PlayOverlay.cs` (888 lines) (4th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0 (420 `[Layout]`, 615 `[Body]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C49-1 | Key viewer pressed state | Losing window focus prevented key-up events, leaving boxes stuck pressed | `CheckFocus`: read `Application.isFocused` every `RecheckFrames` (30) and clear all `s_pressed` when focus is lost |
| C49-2 | `ProcessInputEvent` Prefix (input thread) | Invoked `player.LineMode` via `runtime_invoke` on every key event | Skip when `s_boundPlayer` (pointer) matches; clear in `Reset` |

Checked and left untouched:
- Judgment tick expiry uses `Time.time`, so ticks don't vanish while paused (useful to inspect last judgment on pause screen, kept).
- Rapidly changing `OverlayScale` can grow shape sprite cache up to 128 entries (clears wholesale on overflow, existing behavior).

## 50th Audit (2026-12-09): `CustomMedia` & `MediaDuration` Read-Through — Fragmented MP4 Duration & `byteRate` 0 WAV -> v1.5.21

Scope: Full read-through of `CustomMedia.cs` (595 lines) and `MediaDuration.cs` (251 lines) (5th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 `[PureLogic]` failures including 2 new tests, 616 `[Body]`). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C50-1 | `MediaDuration.ReadMp4` | Fragmented MP4s have `mvhd.duration` = 0 or undetermined (all 1s) -> null -> `endPosition` extension failed | `ReadMehdDuration`: use `moov/mvex/mehd` `fragment_duration` with the same timescale |
| C50-2 | `MediaDuration.ReadWav` | WAV with `byteRate` 0 returned null duration | Fall back to `sampleRate × blockAlign` |

Checked and left untouched:
- `SoundData.FromHEAudioClip` Prefix reads `audioClip.name` (IL2CPP string) on every SFX while a custom song is selected. Caching by clip pointer risks misidentification if Addressables frees and reuses pointers, so kept.
- Covers upload at full original resolution (24 LRU). Lots of 4K covers increase VRAM, but downscaling (GPU copy) carries high interop risk, deferred.
- Behavior when passing paths containing `#` / `%` to `VideoPlayer.url` is unverified in-game.

## 51st Audit (2026-12-09): Offline Layer Read-Through — Resolving Permanent Quit Block from Repeated Errors -> v1.5.22

Scope: Read-through of `OfflineMode.cs` (210 lines), `SongOwnershipStore.cs` (79 lines), `SteamBypassPatches.cs` (1,146 lines), and `CurtainBypassPatches.cs` (277 lines) (6th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 failures including 44 `[Offline]` gates). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C51-1 | `Offline.ShouldBlockQuit` | Even non-fatal error bypasses (`APIServerError`, `ShowErrorForCode`) refreshed the 15s window via `NoteBlockedError` -> periodic API failures (e.g. offline song select) kept menu quit blocked indefinitely | Remember blocked `Quit` timestamp and allow retries within 1.5–15s (game's error quit calls once; user clicks quit again) |

Checked and left untouched:
- Wanted to check via ISIL which error popups actually trigger quit, but no ISIL dump exists for this game (`ModdingSupportTool dump-isil` not run). Solved via retry allowance instead of narrowing `NoteBlockedError` callers.
- `StoryManager.IsStoryRead` marks all stories read offline (prologue skip design, existing behavior).
- Curtain cleanup and `SongOwnershipStore` have no issues.

## 52nd Audit (2026-12-09): `ModConfig`, `EncodingHelper`, `TextSanitizer` Read-Through — Inline Comments & Full-Width Separators -> v1.5.23

Scope: Full read-through of `ModConfig.cs` (341 lines), `EncodingHelper.cs` (231 lines), and `TextSanitizer.cs` (105 lines) (7th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C52-1 | `ModConfig.Load` | `key=value # comment` failed value parsing -> fell back to default | `StripInlineComment`: strip from `#` or `//` preceded by space/tab |
| C52-2 | `ModConfig.Load` | Only recognized `=` separator -> `AutoPlay＝1` ignored | Support both `=` and `＝` |
| C52-3 | `OfflineNickname` | Special spaces/quotes unnormalized | Apply `TextSanitizer.Sanitize` then cap at 32 chars |

Checked and left untouched:
- No harness unit test added for `StripInlineComment` because `ModConfig` static init calls Unity `Color` constructor (IL2CPP), which fails type initialization in the pure-.NET harness.
- `EncodingHelper`: strict scoring dropping candidate on single invalid byte, CP949 fallback if all invalid — existing design kept. `TextSanitizer`: no issues.
- Shell heredoc turned `'\t'` into a literal tab again (same cause as `'\n'` in audit 48; worked around with script files).

## 53rd Audit (2026-12-09): Infrastructure Layer Read-Through — Suppressing Repeated Save-Fallback Warnings -> v1.5.24

Scope: Read-through of `HookGuard` (133 lines), `UpdateResilience` (256 lines), `NativeAccess` (145 lines), `InteropNames` (250 lines), `SafePatcher` (53 lines), `ModHealth` (209 lines), `JsonMapFile` (120 lines), and `Core` (57 lines) (8th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C53-1 | `JsonMapFile.Write` fallback | On volumes without `File.Replace`, logged the same warning on every save (ownership saves 3s after every change) | Warn once per path via `s_replaceWarned` (under write lock) |

Checked and left untouched (this layer was largely polished up through audit 45, leaving only 1 real defect):
- `NativeField` caches only one class. Alternating objects of different classes would re-resolve fields, but targets (`SongInfo`, `PatternInfo`) have no subclasses so this never happens in practice.
- `HookGuard` non-binding warning keys include exception message, potentially growing up to 512 entries (capped, kept).
- `ModHealth.LogBuildId` checks only `GameRoot\..\..\appmanifest_3430470.acf`. Copy-based environments are covered by the `GameAssembly.dll` size fingerprint.

## 54th Audit (2026-12-09): `CustomCharts`, `AddressableKeyRedirect`, `PlayAssist`, `DiagnosticPatches` Read-Through — Per-Difficulty Chart Cache -> v1.5.25

Scope: Read-through of `CustomCharts.cs` (393 lines), `AddressableKeyRedirect.cs` (182 lines), `PlayAssist.cs` (277 lines), and `DiagnosticPatches.cs` (85 lines) (9th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C54-1 | `CustomCharts.Process` cache | Keyed by file path alone. Sharing a fallback "first BMS" from `FindFor` or a shared `chart.json` across difficulties reused the first result even though base charts (per-difficulty base patterns) differed | `CacheKey(path, chart)` = path + `GameDifficulty` |

Checked and left untouched:
- `IResourceLocator.Locate` Prefix runs `FindIdIn`, `Replace`, and `ManagedStringToIl2Cpp` freshly per custom key. Only a few dozen per song start so caching has little gain, and IL2CPP string pointers cannot be cached without GC roots — kept.
- `PlayAssist`: judgment bar intentionally displays the original judgment before forcing All Perfect. Autoplay restore/save paths have no issues.
- `DiagnosticPatches`: no issues.

## 55th Audit (2026-12-09): Harness, Release Script, Docs Read-Through — Post-Release Asset Verification & 10-Round Summary -> v1.5.26

Scope: `tools/release.ps1` (98 lines), `tools/interop-harness` (4 files, 2,527 lines), `AGENTS.md`, `docs/handover/*`, `PROGRESS.md`, `CHANGELOG.md` (10th of 10 consecutive audits).
Verification: 0 warnings/errors in Release build; harness exit code 0; 0 PowerShell syntax errors in `release.ps1`. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C55-1 | `release.ps1 -Publish` | Did not verify uploaded assets after `gh release create` (previously verified manually) | Cross-check asset existence and size via `gh release view --json assets`; fail on mismatch |
| C55-2 | `docs/handover/next-steps.md` | Investigation deferred in audit 51 due to missing ISIL dump was undocumented | Recorded dump command and methods to inspect in next steps |

### Summary of Audits 46–55
| Audit | Version | Key Changes |
|---|---|---|
| 46 | 1.5.17 | `custom` category donor-set retry, P.A.T.C.H. null guard |
| 47 | 1.5.18 | Prevent duplicate custom `SongInfo` injection, broken chart -> first-note template |
| 48 | 1.5.19 | BMS 2P channel fallback, `PLAYLEVEL` `12+`/`Lv.7` |
| 49 | 1.5.20 | Key viewer focus-loss stickiness, remove input-thread `LineMode` call |
| 50 | 1.5.21 | Fragmented MP4 (`mehd`) & `byteRate` 0 WAV duration |
| 51 | 1.5.22 | Permanent offline menu quit block -> allow retry |
| 52 | 1.5.23 | Config inline comments & full-width `＝` |
| 53 | 1.5.24 | Suppress repeated save-fallback warnings |
| 54 | 1.5.25 | Include difficulty in chart conversion cache key |
| 55 | 1.5.26 | Post-publish release asset verification |

With audits up through 45, the infrastructure layer (53rd) had only 1 real defect. Remaining risks are mostly in-game verification items (`next-steps.md` audits 46–54).

## 56th Audit (2026-12-10): `CustomSongs` Read-Through — Special Whitespace in `info.txt` Keys -> v1.5.27

Scope: Full read-through of `CustomSongs.cs` (1,088 lines) (1st of consecutive audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C56-1 | `CustomSong.Load` key normalization | Only did `Replace(" ", "")`, so keys containing tabs, full-width spaces, NBSP, or ZWSP (`곡　제목`) matched no `case` and were silently dropped (common in Chinese/Japanese `info.txt` edited with IMEs) | `TextSanitizer.NormalizeKey` (kept in pure file linked by harness): strip `char.IsWhiteSpace`, U+200B, U+FEFF + lowercase |
| C56-2 | Harness | Per-audit pure-logic regressions were scattered across test methods | Created `PureLogicTests.TestAuditRegressions` (subsequent audits append here) |

Checked and left untouched:
- Inline comments in `info.txt` values (`bpm = 180 # main`) are NOT stripped: titles and artists can legitimately contain `#` (`Song #2`), so applying `config.txt` (52nd) rules would truncate titles.
- `CustomSong.Load`/`Scan` logs call `BmsConverter.FindFor` (directory enumeration) twice per difficulty. Only runs once at startup, kept.
- `Inject` "already injected" check inspects only the first chart index. First song cannot be deleted mid-run since `Scan` only runs once at startup.
- Shell heredoc again converted `\t` and ZWSP into literal characters (same cause as audits 48 & 52). Code with escapes is now written via script files.

## 57th Audit (2026-12-10): `ModConfig` & `CustomSongPatches` Read-Through — Config Key Spaces, Full-Width Space Comments, Repeated Category Logs -> v1.5.28

Scope: Read-through of `ModConfig.cs` (359 lines) and `CustomSongPatches.cs` (478 lines) (2nd of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C57-1 | `ModConfig.Apply` | Only called `key.ToLowerInvariant()`, so `Auto Play` and `OfflineMode　` (spaces inside key remained after `Trim`) were ignored as unknown keys | Compare with `TextSanitizer.NormalizeKey` (56th), keeping original key in warnings |
| C57-2 | `StripInlineComment` | Only recognized `' '` and `'\t'` before comments -> `#` after IME full-width space stayed in value | Use `char.IsWhiteSpace`. Moved helper to `TextSanitizer` and added 7 harness tests (resolving 52nd audit gap) |
| C57-3 | `CategoryCacheFactory_CreateAll_Patch.AddCategory` | `CreateAll` creates a new list on every song select entry, repeating add log + category list (`GetType().Name` / `SongCategoryKey` getter per cache) every entry | Log only on first run or when `DiagnosticLogs=1` |

Checked and left untouched:
- `DetermineRunning` hold: if duration is unreadable (0), `EndAt` is negative so it doesn't hold — a 1-note template song may end early, but never hangs, kept as fail-safe.
- `GetDataSet` donor-set retry (46th) and `IsLock`/`IsNewSongMarkTarget` shared key `EncryptedBool`: no issues.

## 58th Audit (2026-12-10): `BmsConverter` Read-Through — `#WAV` Misinterpretation of Non-Audio Channel Values -> v1.5.29

Scope: Full read-through of `BmsConverter.cs` (755 lines) (3rd of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0 (regression tests: 20 channel classification cases + 1 BMS conversion with BGA layer 2 and landmines). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C58-1 | `IsNonAudioChannel` | Treated only `03/04/06/07/08/09` as non-audio, interpreting `0A` (BGA layer 2), `0B–0E` (opacity), `D1–E9` (mines, value = damage), `SC`, etc. as `#WAV` IDs -> polluted BGM start detection (`isMusic`) and pitch notes (`Role.Pitch` adds regardless of lane) | Only `01` or first char `1–6` (`1x/2x` notes, `3x/4x` invisible, `5x/6x` LN) are audio channels; all others are non-audio |

Checked and left untouched:
- Header separators remain half-width space and tab (`#TITLE　song` ignored). BMS spec uses half-width space, and accepting full-width space would break distinguishing concatenated headers like `#TITLE曲`.
- `#EXBPMxx` (LR2 extension) is not read. Rarely used, and charts usually duplicate the value in `#BPMxx`.
- Invisible notes (`3x`/`4x`) are not on lanes, so they count as `ignored objects` (intended).

## 59th Audit (2026-12-10): `CustomMedia` & `MediaDuration` Read-Through — Repeated Cover Read Failures -> v1.5.30

Scope: Read-through of `CustomMedia.cs` (595 lines) and `MediaDuration.cs` (285 lines) (4th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C59-1 | `CustomMedia.GetCover` | `File.ReadAllBytes` failures were not recorded in `s_failedCovers` (only decode failures were), causing stat + full read + warning on every `GetCoverSprite` call — one locked cover flooded disk I/O and logs every frame on song select | Record `ReadFailedStamp(0,-2)` in failed map -> applies existing 1s throttle, and since stamp differs from real file, retries after 1s (recovers once unlocked). Warn once per path on first failure |

Checked and left untouched:
- `MediaDuration`: Opus (`OpusHead`) Ogg cannot have duration read and logs "Ogg Vorbis/WAV only". Could not verify whether `HEAudio` plays Opus (no `ilspycmd` in this environment), so did not widen duration parsing to avoid seeming to support unplayable formats.
- Chained Ogg files have a different serial on the last page vs first stream, failing duration read (rare, surfaced by warning).
- `GetClip` read failures could repeat warnings, but only trigger on clip names containing base song ID (preview/song start), low frequency, kept.

## 60th Audit (2026-12-10): `PlayOverlay` Read-Through — Font Search Backoff & `0.0ms` Display -> v1.5.31

Scope: Full read-through of `PlayOverlay.cs` (915 lines) (5th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C60-1 | `FindFont` | When font wasn't found, fixed 3s cooldown repeated `FindObjectOfType<LocalizeTMPFont>` / `FindObjectOfType<TextMeshProUGUI>` (full scene scans) throughout play -> periodic frame hitches | Exponential backoff (3s -> 6 -> 12 -> … max 60s) on failure; reset to 3s on success |
| C60-2 | Judgment label | Displayed `0.0ms` as FAST `+` via `displayMs >= 0` | `> 0` FAST, `< 0` SLOW, `0` = `JUST` (no sign) |

Checked and left untouched:
- Key viewer colors repaint only when box state changes, so mid-play config changes reflect from next press. Config reloads every song start and `Reset` clears draw caches, no practical issue.
- `ClearShapeSpritesIfFull` can destroy a sprite currently in use, but the same function sets `s_barLayoutValid=false` to reassign it next frame (1 frame of plain rect, only past 128 variants).
- Rules from audits 17, 21, 44, 49 (no per-frame IL2CPP calls, disable after 120 consecutive errors, release on focus loss) remain upheld.

## 61st Audit (2026-12-10): `SteamBypassPatches` Read-Through — Infinite Hang on Failed Prologue Skip -> v1.5.32

Scope: Read-through of `SteamBypassPatches.cs` (1,146 lines) (6th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0 (`[Offline]` 44 & `[GuardKey]` consistent). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C61-1 | `TitleDirector_LoadPrologueScene_Patch` | Even if `LoadNextScene("MainMenu")` failed or key was disabled, skipped original and returned `UniTask.CompletedTask` -> no scene loaded, permanent freeze on title (violated offline preservation rule "no bare completion returns = infinite wait guard") | `TryLoadNextScene` returns bool; skip original only when transition requested. On failure, `LogOnce` and run original (prologue) |

Checked and left untouched:
- `StorySequenceDirector.AskTutorialAndProceed` also returns completion only. Despite its name, offline boot worked in audit 28 in-game, and dump lacks method bodies to confirm statically whether "proceed" lives inside -> inspect after obtaining ISIL dump (alongside audit 55 item in `next-steps`).
- `LoginSurface.CreateOutcome` returns `Success(null)` if all reflection fallbacks fail. Direct path (`new LoginOutcome(true, nickname, true)`) is verified by harness `[Guarded]`, and fallback breakage would surface during post-update rebuild.
- `IsStoryRead` returns true for all stories (offline only, no server progression) — existing design kept.

## 62nd Audit (2026-12-10): Offline Layer Read-Through — Overwriting Locked Record Files (Data Loss) -> v1.5.33

Scope: Read-through of `OfflineSession.cs` (444 lines), `OfflineMode.cs` (228 lines), `CurtainBypassPatches.cs` (277 lines), `SongOwnershipStore.cs` (79 lines), `JsonMapFile.cs` (126 lines) (7th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0 (regressions: exclusive-locked file -> `Unreadable` & no `.corrupt`, `MergeMissing` priority). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C62-1 | `JsonMapFile.LoadWithRecovery` | Locked (I/O error) + no `.bak` was reported as `Reset` just like corruption, indistinguishable to callers | Added `LoadResult.Unreadable` (still skips `.corrupt` move when locked) |
| C62-2 | `SongOwnership.Load/Tick/Flush` | Startup lock started with an empty store -> recording a few online checks caused `Flush` 3s later to overwrite the whole file with just those entries = previous ownership data lost -> owned songs locked offline | On `Unreadable`, set `s_pendingMerge`: `Tick` retries `TryRead` every 5s -> `SongOwnershipStore.MergeMissing` (current session records take priority, fill empty bits only). `Flush` does not write until merged |
| C62-3 | `CustomSongs.Scan` | When `song_ids.json` was locked, renumbered and saved from an empty map -> changed existing `hwa_NNN` & `PatternIndex` | On `Unreadable`, use temporary numbers for this run only, skip saving + warn |

Checked and left untouched:
- `OfflineSession.SendGameEnd`: custom songs when hook key is disabled block original with default `__result` (completed null result) — prioritizing 45th audit rule "custom songs are never sent to server under any circumstance".
- `CurtainBypassManager`: 20th audit scan-skip & 1s throttle intact; `SectionController.Initialize` guard intact.
- `Offline.ShouldBlockQuit` (51st retry allowance) & `WarnThrottled`: no issues.

## 63rd Audit (2026-12-10): Infrastructure Layer Re-Check — Frame-Loop Exception Isolation & Removing Lock-Held Disk Stats -> v1.5.34

Scope: Read-through of `Core.cs`, `ModHealth.cs` (209 lines), `UpdateResilience.cs` (256 lines), `HookGuard.cs` (133 lines), `AddressableKeyRedirect.cs` (182 lines); cross-checked 69 unique `[HarmonyPatch]` targets against `docs/hooks.md` (8th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0 (`[Mark]` 4-key check intact). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C63-1 | `Core.OnUpdate` | `SongOwnership.Tick` was unisolated -> unexpected exception caused MelonLoader to log errors every frame (log flood + frame cost) | Per-step `try`; on failure, back off 5s and retry, max 3 warnings |
| C63-2 | `ModHealth.ReportPlay` | Called `song.MusicPath`/`VideoPath` (up to 12 `File.Exists` when cache expired) inside `s_lock` -> blocked `Mark` (audio/loading threads) | Read only the 4 `s_fired` flags inside lock and check paths outside lock |

Checked and left untouched:
- `docs/hooks.md`: all 69 unique `[HarmonyPatch]` targets in code are documented.
- `UpdateResilience`: field -> property search (11th), caching (including misses), and enum/`IConvertible` conversions intact.
- `AddressableKeyRedirect.Prefix`: non-custom keys exit with zero allocations via class pointer check + native prefix check (54th audit judgment maintained).

## 64th Audit (2026-12-10): Text Input Layer Re-Check — Final Encoding Detection Fallback -> v1.5.35

Scope: Read-through of `CustomCharts.cs` (chart replacement / BMS conversion / cache) and `EncodingHelper.cs` (231 lines) (9th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0 (0 `[PureLogic]` failures; added Latin-1 fallback & CP949 regressions). **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C64-1 | `EncodingHelper.DetectCodePage` | When 949/932/936/950 were all invalid (e.g. `0xE9` followed by ASCII), returned initial default 949, garbling Western European chars | Fall back to Windows-1252 (`Latin1CodePage`) if all candidates are invalid |

Checked and left untouched:
- `CustomCharts`: JSON fallback on BMS conversion failure, 5s TTL on `HasCustomChartFiles`, original byte cache — no issues.
- `EncodingHelper`: checks UTF-32 BOM before UTF-16 LE, maintains strict UTF-8 validation (rejects overlong encodings).

## 65th Audit (2026-12-10): Harness, Release Script, Docs Re-Check — Release Notes BOM & 10-Round Summary -> v1.5.36

Scope: `tools/release.ps1`, `tools/interop-harness` (including audits 56–64 regressions in `PureLogicTests.TestAuditRegressions`), `AGENTS.md`, `docs/handover/*` (10th of audits 56–65).
Verification: 0 warnings/errors in Release build; harness exit code 0; post-publish asset size check. **In-game execution not verified with this build.**

| # | Location | Issue | Fix |
|---|---|---|---|
| C65-1 | `release.ps1` release notes | PS 5.1 `Set-Content -Encoding utf8` prepended BOM, starting GitHub release bodies with U+FEFF (confirmed `EF BB BF` in `gh release view v1.5.35 --json body`) | Use `[IO.File]::WriteAllText` + `UTF8Encoding($false)` |

Checked and left untouched:
- Leave BOM on already-published v1.5.27–v1.5.35 release bodies (no display impact; editing public releases requires owner confirmation).
- Audit 64 commit title duplicated `"64차 감사 —"` (already pushed history, not rewritten).
- Keep BOM on `release.ps1` script file itself, required for PS 5.1 to parse Korean strings.

### Summary of Audits 56–65
| Audit | Version | Key Changes |
|---|---|---|
| 56 | 1.5.27 | Normalize special whitespace (full-width/NBSP/ZWSP) in `info.txt` keys |
| 57 | 1.5.28 | Config key whitespace & full-width space comments, repeated category logs |
| 58 | 1.5.29 | BMS non-audio channels (BGA layers, mines, etc.) `#WAV` misinterpretation |
| 59 | 1.5.30 | Repeated cover read failures (throttle + warn once) |
| 60 | 1.5.31 | Overlay font search exponential backoff, `0.0ms` `(JUST)` |
| 61 | 1.5.32 | Prologue skip failure hang -> run original |
| 62 | 1.5.33 | Prevent overwriting locked ownership/song-ID files (data loss) |
| 63 | 1.5.34 | Frame-loop exception isolation, remove lock-held disk checks |
| 64 | 1.5.35 | Encoding detection final fallback Windows-1252 |
| 65 | 1.5.36 | Remove BOM from release notes |

Audits 56–65 were verified purely via offline builds/harness. Remaining risks are in-game verification items (`next-steps.md` lines 56–64).

---

## 66th Audit (2026-12-10): Sprite Mesh Optimization (`SpriteMeshType.FullRect`) -> v1.5.37

Scope: `CustomMedia.cs`, `PlayOverlay.cs`.

- **Fix:** Explicitly passed `SpriteMeshType.FullRect` to `Sprite.Create` in `CustomMedia.GetCoverSprite` and `PlayOverlay.GetShapeSprite`, eliminating main-thread CPU load from `Tight` alpha-contour mesh generation.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 67th Audit (2026-12-10): Removing LINQ & Duplicate List Allocations in BMS Lane Selection -> v1.5.38

Scope: `BmsConverter.cs`.

- **Fix:** Removed `Where`/`Select`/`Distinct`/`Take`/`ToList` LINQ chains from lane channel selection (`laneChannels`, `DefaultChannelOrder`, `DefaultChannelOrder2P`) in `BmsConverter.Convert`, converting to single-pass `HashSet` + `CollectMatchedChannels` + `RemoveRange`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 68th Audit (2026-12-10): Removing LINQ in `CustomSongs` Scan & Difficulty Assignment -> v1.5.39

Scope: `CustomSongs.cs`.

- **Fix:** Replaced LINQ (`Where`/`OrderBy`/`FirstOrDefault`/`ToList`) in `Scan` folder filtering/sorting and difficulty matching (`validDifficulties`/`unmatched`) with direct loops and `List.Sort`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 69th Audit (2026-12-10): Removing LINQ in BMS Lookup & Cover Texture Liveness Check -> v1.5.40

Scope: `BmsConverter.cs`, `CustomMedia.cs`.

- **Fix:** Converted `BmsConverter.FindFor` LINQ chain to single-pass `List.Sort`, and added `Sprite.texture.WasCollected` check on `CustomMedia.GetCoverSprite` cache hits.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 70th Audit (2026-12-10): Removing LINQ in `BmsConverter` / `CustomSongs` Scan & Sort -> v1.5.41

Scope: `BmsConverter.cs`, `CustomSongs.cs`.

- **Fix:** Replaced `FirstOrDefault()` in `BmsConverter.FindFor` with index access, and replaced LINQ (`Select`, `OrderByDescending`/`ToArray`) in `CustomSongs` difficulty list parsing and `s_songsByIdLengthDesc` sorting with direct loops and `Array.Sort`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 71st Audit (2026-12-10): Removing LINQ in Reflection Fallback Constructor Sort & Chart Dir Check -> v1.5.42

Scope: `OfflineSession.cs`, `SteamBypassPatches.cs`, `CustomCharts.cs`.

- **Fix:** Replaced `OrderByDescending` in `FreeModePlayRecordV2`/`LoginOutcome` dynamic constructor fallbacks with `Array.Sort`, and replaced `.Any()` in `CustomCharts.HasCustomChartFiles` with `GetEnumerator().MoveNext()`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 72nd Audit (2026-12-10): `ModHealth` Manifest Streaming & `StringBuilder` Parameter Signatures -> v1.5.43

Scope: `ModHealth.cs`, `AddressableKeyRedirect.cs`.

- **Fix:** Changed `ModHealth.LogBuildId` to early-exit `File.ReadLines`, and switched parameter list formatting in `CheckRequiredPatches` and `AddressableKeyRedirect.Describe` to `StringBuilder`, eliminating LINQ allocations.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 73rd Audit (2026-12-10): Consolidating `CurtainBypassPatches` Curtain Cleanup & Leave Handlers -> v1.5.44

Scope: `CurtainBypassPatches.cs`.

- **Fix:** Unified duplicate `AiringCurtain`/`FadingCurtain` cleanup loops in `DismissInternal` and duplicate logic in `HandleLeave` into `DismissCurtainComponent`/`HandleLeaveComponent` helpers.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 74th Audit (2026-12-10): `Sprite.texture` Liveness Check Across All `CustomMedia.GetCover` Cache Hit Paths -> v1.5.45

Scope: `CustomMedia.cs`.

- **Fix:** Introduced `IsSpriteAlive` helper to consistently verify `WasCollected` on both `Sprite` and `Sprite.texture` across all 3 `GetCover` cache hit paths (1s throttle hit, stamp match hit, race check).
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 75th Audit (2026-12-10): `PlayOverlay.ShapeSprite` Texture Liveness Check & Dead Sprite Cleanup -> v1.5.46

Scope: `PlayOverlay.cs`.

- **Fix:** Also check `Sprite.texture.WasCollected` on `ShapeSprite` cache hits, and `Destroy` + remove from cache if the texture has been collected.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 76th Audit (2026-12-10): Preventing `ScriptableObject` Leak on `CustomSongPatches` Donor Set Retry -> v1.5.47

Scope: `CustomSongPatches.cs`.

- **Fix:** `Destroy` previous `ScriptableObject` when replacing `s_dataSet` with `retryDonor` in `SongCategoryResourceCollection.GetDataSet` Postfix, and add `WasCollected` guard on `donor` in `CreateFallback`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 77th Audit (2026-12-10): `JsonMapFile` Stream Deserialization & Warning Set Cap -> v1.5.48

Scope: `JsonMapFile.cs`.

- **Fix:** Switched `TryReadCore` from `File.ReadAllText` to `File.OpenRead` stream deserialization to eliminate intermediate string allocations, and capped `s_replaceWarned` at 128 entries.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 78th Audit (2026-12-10): Consolidating `UpdateResilience` Conversion Helpers & Capping Reflection Caches -> v1.5.49

Scope: `UpdateResilience.cs`.

- **Fix:** Unified duplicate enum/`IConvertible` conversions in `ConvertValue`/`TryCast<T>` into `TryConvertToUnderlying`, and capped `s_propertyCache`/`s_backingCache` at 512 entries.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 79th Audit (2026-12-10): `NativeStrings` Null Guards & `ModConfig` Line-Trimming Optimization -> v1.5.50

Scope: `NativeAccess.cs`, `ModConfig.cs`.

- **Fix:** Added `string.IsNullOrEmpty` guards to `NativeStrings.Contains`/`StartsWith`, and removed redundant `.Trim()` on non-BOM lines in `ModConfig.Load`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 80th Audit (2026-12-10): `EncodingHelper` Fallback Exception Guard & Pre-Sized Line List Capacity -> v1.5.51

Scope: `EncodingHelper.cs`.

- **Fix:** Wrapped `TryReadAllLines` UTF-8 fallback in `try/catch` to prevent exception leaks, and pre-sized `List<string>` capacity in `ReadLinesFromBytes` based on byte length.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 81st Audit (2026-12-10): Complete Removal of Remaining LINQ in `BmsConverter` & `CustomSongs` -> v1.5.52

Scope: `BmsConverter.cs`, `CustomSongs.cs`.

- **Fix:** Replaced `OrderBy`/`Select` LINQ in `BmsConverter.Convert` (time-sig measure sort / lane log) and `CustomSongs.Scan` (chart summary log) with `List.Sort` and `StringBuilder`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 82nd Audit (2026-12-10): Switching `PlayOverlay.s_pending` to O(1) `Queue<HitTick>` -> v1.5.53

Scope: `PlayOverlay.cs`.

- **Fix:** Converted `s_pending` from `List<HitTick>` to `Queue<HitTick>(MaxPending)`, making front eviction on cap overflow and main-thread draining O(1).
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 83rd Audit (2026-12-10): `CustomSongs.Load` `info.txt` Line Trimming, `Contains` LINQ Removal, `hooks.md` Sync -> v1.5.54

Scope: `CustomSongs.cs`, `docs/hooks.md`.

- **Fix:** Removed redundant `.Trim()` on non-BOM lines in `CustomSongs.Load`, switched `lanes.Contains` LINQ comparer overload to `List<string>.Contains`, and updated verification baseline version in `docs/hooks.md`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 84th Audit (2026-12-10): `OfflineSession` Duplicate Exception Handling Cleanup & Audit Doc Sync -> v1.5.55

Scope: `OfflineSession.cs`, `AGENTS.md`, `docs/update_resilience_audit.md`.

- **Fix:** Removed redundant outer `try/catch` around `EnsureSectionRecords` in `BuildLocalRecord`, and added audits 70–84 summaries to `AGENTS.md` and the audit history doc.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 85th Audit (2026-12-10): Strengthening `CustomCharts` IL2CPP Wrapper `WasCollected` Guards -> v1.5.56

Scope: `CustomCharts.cs`.

- **Fix:** Added `is null || WasCollected` guards on `PatternPlayer`/`PatternInfo` in `TryGetCustomKey`/`ReadVanillaKey` and `Il2CppSystem.IO.Stream` in `ProcessPlayer`/`Process`/`TryRewind`/`ReadAll` to block dereferencing collected native objects.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 86th Audit (2026-12-10): Removing Lock in `CustomMedia` Audio Hot Path & `BGAPlayer` `WasCollected` Guard -> v1.5.57

Scope: `CustomMedia.cs`.

- **Fix:** Replaced `s_seen.ContainsKey`/`Count` double lookup in `SoundData.FromHEAudioClip` with `Volatile.Read(ref s_seenCount)` + single `TryAdd` to eliminate bucket locks on every audio creation, and added `bga.WasCollected` guard in `BGAPlayer_SetClip_Patch.Apply`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 87th Audit (2026-12-10): `CustomSongPatches` `WasCollected` Guards & Log Counter Optimization -> v1.5.58

Scope: `CustomSongPatches.cs`.

- **Fix:** Strengthened `WasCollected` guards in `PatternPlayer_DetermineRunning_HoldEnd_Patch` (`TryHold`/`Release`/`CreateState`), `PatternInfo_GetPatternFileName_Patch`, and `CategoryCacheFactory_CreateAll_Patch`, and converted `s_logged.ContainsKey`/`Count` in `PatternInfo_GetPatternFileName_Patch` to `Volatile.Read(ref s_loggedCount)` + single `TryAdd`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 88th Audit (2026-12-10): `CustomSongs` `WasCollected` Guards & Removing Remaining LINQ / Duplicate Lookups -> v1.5.59

Scope: `CustomSongs.cs`.

- **Fix:** Added `WasCollected` guards to `OfDirect`, `TryReadCustomOrId`, and `Inject`; replaced `idMap.Values.Max()` LINQ in `Scan` with a loop; removed duplicate `ContainsKey` lookup in `ResolveSongIdFromPtr`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 89th Audit (2026-12-10): `AddressableKeyRedirect` `WasCollected` Guard & Native Call Order Improvement -> v1.5.60

Scope: `AddressableKeyRedirect.cs`.

- **Fix:** Replaced `key == null` in `Prefix` with `key is null || key.WasCollected`, and moved `Il2CppClassPointerStore<string>.NativeClassPtr` check before calling `il2cpp_object_get_class`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 90th Audit (2026-12-10): `SteamBypassPatches` Offline Object `WasCollected` Guards -> v1.5.61

Scope: `SteamBypassPatches.cs`.

- **Fix:** Added `WasCollected` guards to `TrySetupOfflineSession` (`RuntimeDatabase`), `SetProfileFields` (`UserProfile`), `EnsureRewardMap` (`RewardManager`), and `TryLoadNextScene` (`TitleDirector`) to prevent hook disabling from dereferencing collected native objects.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 91st Audit (2026-12-10): `OfflineSession` Result & Pattern Object `WasCollected` Guards -> v1.5.62

Scope: `OfflineSession.cs`.

- **Fix:** Added `WasCollected` guards to `SendGameEnd_Patch.Prefix`, `FinalScore`, `EnsureSectionRecords`, `ComputeAccuracy`, and `ComputeMastery` to block dereferencing collected IL2CPP objects.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 92nd Audit (2026-12-10): `OfflineMode` Log Hot-Path Lock Removal & `FilePath` Caching -> v1.5.63

Scope: `OfflineMode.cs`.

- **Fix:** Replaced `s_logged.ContainsKey`/`Count` in `Offline.LogOnce` with `Volatile.Read(ref s_loggedCount)` + single `TryAdd`; added `string.IsNullOrEmpty(key)` guard to `LogOnce`/`WarnThrottled`; cached `SongOwnership.FilePath` as `static readonly`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 93rd Audit (2026-12-10): `PlayAssist` Settings & Judgment Object `WasCollected` Guards -> v1.5.64

Scope: `PlayAssist.cs`.

- **Fix:** Added `WasCollected` guards to `InGameSettingManager`/`ExtraScheme` in `TryEnableAutoPlayDirect`, `TrySetExtraRaw`, and `InGameSettingManager_Save_Patch`, and to `JudgeResult` in `PatternPlayer_ProcessJudgeResult_Patch.Handle`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 94th Audit (2026-12-10): `PlayOverlay` Key Viewer `WasCollected` Guard, `Vec2`, Cleanup Hardening -> v1.5.65

Scope: `PlayOverlay.cs`.

- **Fix:** Added `WasCollected` guards to `HandleInput` and `BindKeys`, replaced `Vector2.zero`/`one` in `UpdateKeyViewer` with `Vec2`, and wrapped `Destroy` in `ClearShapeSpritesIfFull` with `try/catch`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 95th Audit (2026-12-10): `MediaDuration` WAV `byteRate` Overflow Guard & Cache Lookup Cleanup -> v1.5.66

Scope: `MediaDuration.cs`.

- **Fix:** Widened fallback `byteRate` calculation in `ReadWav` to `ulong` to prevent 32-bit multiplication overflow, and removed duplicate `ContainsKey` lookup in `Cached`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 96th Audit (2026-12-10): `TextSanitizer` & `ModConfig` Alloc-Free Key/Color Parsing Paths -> v1.5.67

Scope: `TextSanitizer.cs`, `ModConfig.cs`.

- **Fix:** Added alloc-free fast path in `TextSanitizer.NormalizeKey` for already-normalized keys, and switched hex slicing in `ModConfig.ColorOf` from `v[1..]` to `v.AsSpan(1)`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 97th Audit (2026-12-10): `HookGuard` & `UpdateResilience` Empty-Key / Collected-Object Guards & Warning Counter Optimization -> v1.5.68

Scope: `HookGuard.cs`, `UpdateResilience.cs`.

- **Fix:** Applied empty-key guard and `Volatile.Read(ref s_warnedCount)` + single `TryAdd` to `HookGuard.IsDisabled`/`FailCore`, and added `Il2CppObjectBase.WasCollected` guards to `UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 98th Audit (2026-12-10): `DiagnosticPatches` & `ModHealth` Collected-Object and Empty-Reason Guards -> v1.5.69

Scope: `DiagnosticPatches.cs`, `ModHealth.cs`.

- **Fix:** Added `WasCollected` guards to `AbstractPreFilteredCache` and `RawData`/`PostProcessData` in `LogUpdatePostProcess`/`LogCustomCategory`, and added empty-reason fallback to `ModHealth.DisableCustomSongs`.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

---

## 99th Audit (2026-12-10): `CurtainBypassPatches` & `JsonMapFile` Guards & Audits 85–99 Summary Sync -> v1.5.70

Scope: `CurtainBypassPatches.cs`, `JsonMapFile.cs`, `AGENTS.md`, `docs/update_resilience_audit.md`.

- **Fix:** Added `WasCollected` guard to `FindObjectsOfType` array in `CurtainBypassManager.DismissInternal`, added `map == null` guard to `JsonMapFile.Write`, and updated `AGENTS.md` and audit summary tables.
- **Verification:** Release build (0 warnings) and full offline interop harness pass. In-game not run.

## 120th–125th Audits (2026-12-17): 5x Full-Course Iterations (v1.6.20 -> v1.7.0 -> v1.7.1)

Audit 120 was a standalone audit (v1.6.20), and audits 121–125 record 5 consecutive iterations of the full-course workflow (1. audit, 2. update resilience, 3. bottlenecks, 4. docs, 5. build/verify, 6. cleanup, 7. commit/push), releasing once at audit 125. Each round covers files not covered in the previous round, recording "no changes" if nothing needed fixing.

| Round | Target | 1. Audit / Improvements | 2. Update Resilience | 3. Bottlenecks |
|---|---|---|---|---|
| 120 | `PlayOverlay.JudgmentBar`, `CustomMedia`, `PROGRESS.md` | Moved `LoadRanges` null check before allocation; added `Song?.MusicPath` guard in `GetClip` | — | Removed unnecessary `LoadRanges` allocation |
| 121 | Base files (`Core`, `ModConfig`, `JsonMapFile`, `SongOwnershipStore`, `SafePatcher`, `HookGuard`, `ModHealth`, `EncodingHelper`, `TextSanitizer`, `InteropNames`, `NativeAccess`, `UpdateResilience`, `DiagnosticPatches`), `release.ps1`, `CHANGELOG` | Fixed `ModConfig.Text` 32-char truncation splitting surrogate pairs; corrected `[1.7.0]` rollover reason wording | No changes (already has build fingerprint, manifest dual check, `[Guarded]` pre-JIT) | No changes (guards & caches confirmed lock-free / alloc-free) |
| 122 | BMS / charts / media (`BmsConverter`, `BmsConverter.Convert`, `CustomCharts`, `MediaDuration`, `CustomSongModel`), `README` `info.txt` table | Fixed `#LNOBJ` extending short note before a hold past the hold; count `#LNOBJ` without preceding note as unmatched object; added `BmsLnObjAfterHold` regression | No changes (converter is game-type-independent; `CustomCharts` game-member accesses already isolated in 2 `[Guarded]` helpers) | No changes (conversion results cached by chart/audio/video stamp + difficulty key; regular songs short-circuit via 5s TTL dir check) |
| 123 | Custom song injection / media / key redirect (`CustomSongs`, `CustomSongs.Injection`, `CustomSongPatches`, `CustomMedia`, `CustomMedia.Patches`, `AddressableKeyRedirect`) | Widened `Inject` "already injected" check from first song's first chart to all registered custom pattern indices (if first chart lacked a difficulty key, list rebuild could duplicate remaining patterns); element null/collected guards on pattern list | Added harness `[Catalog]`: verifies base pattern filename (`BasePatternKey`) exists in Addressables `catalog.bin` and no official key contains `hwa_`+digits (verified failure x2 / exit code 1 with intentionally altered name) | No changes (`Locate` has UTF-16 native prefix short-circuit; covers/audio use LRU + stamp cache; `FindIdIn` runs `IndexOf` per song only on custom keys) |
| 124 | Offline layer (`OfflineMode`, `OfflineSession`, `SteamBypassPatches`, `.Endpoints`, `.GameFlow`, `CurtainBypassPatches`) | Fixed `Application.Quit` block warning showing "press again in 2s" even on boot branch where double-press isn't allowed (now branch-specific); log warning once instead of silent null if all `LoginOutcome` creations fail | Added harness `[Scene]`: extracted prologue skip target scene into constant `MainMenuScene` and verified presence in `globalgamemanagers` build scenes (verified failure / exit code 1 with altered name) | No changes (error popup warnings 10s-throttled per key, curtain scan gated by scene transition + 1s throttle, ownership saves 3s-delayed on main thread) |
| 125 | Play assist & overlay (`PlayAssist`, `PlayOverlay`, `.JudgmentBar`, `.KeyViewer`), harness (`OfflineCheck`, `ReflectCheck`), csproj, `release.ps1` -> **v1.7.1 release** | Narrowed harness `[Offline]` gate check from anywhere in IL to "first method call must be gate" (matching rule 8's "first line"; verified exit code 1 by inserting a call before gate). No changes to `PlayAssist`/`PlayOverlay` | No changes (`JudgmentTimingMap` unboxing has sanity check + default fallback; key array uses `[Guarded]` `BindKeys`) | No changes (overlay updates IL2CPP only on layout/text changes; skips `Time.time` when no pending judgments) |

### Summary of Audits 100–119 (2026-12-16, Minor Version Rollover v1.6.0–v1.6.19)
| Audit | Version | Key Changes |
|---|---|---|
| 100 | 1.6.0 | Fixed `BmsConverter` 3-digit `#BPMxxx` channel `08` leading `"000"` width detection bug, removed LINQ, added regression test |
| 101 | 1.6.1 | `CustomSongs` lock-free counter, `SongIdMapPath` caching, `CustomSongs.Injection` `WasCollected` guards |
| 102 | 1.6.2 | `CustomChart.Key` lazy caching, `CustomSong` LINQ removal, `CustomCharts` empty stream/`WasCollected` guards |
| 103 | 1.6.3 | `CustomMedia` empty path/`WasCollected`/`Sprite.Create` texture leak guards, `afterDispose` `WasCollected` guard |
| 104 | 1.6.4 | `CustomSongPatches` donor-set/array/category iteration `WasCollected` guards, removed Unity `==`/`!=` calls |
| 105 | 1.6.5 | `OfflineSession` `SendGameEnd`/`SectionRecords`/`Snapshot`/`Response` `WasCollected` guards |
| 106 | 1.6.6 | `Offline.WarnThrottled` lock-free counter, `SongOwnership` empty-key/empty-dict short-circuit |
| 107 | 1.6.7 | `SteamBypassPatches` single `RuntimeDatabase` reactive property lookup, `WasCollected` guards, unused `using` cleanup |
| 108 | 1.6.8 | `SteamBypassPatches.Endpoints` `LoginOutcome`/`UserProfile` `WasCollected` guards, unused `using` cleanup |
| 109 | 1.6.9 | `SteamBypassPatches.GameFlow` `RewardManager` `WasCollected` guard, unified `TutorialLauncher` `Offline.LogOnce`, `using` cleanup |
| 110 | 1.6.10 | `AddressableKeyRedirect` lock-free redirect log counter, `SectionController` `WasCollected` guard |
| 111 | 1.6.11 | `PlayOverlay` lock-free `WarnOnce`/`Vec2`, `DestroyRoot`/TMP font search `WasCollected` guards |
| 112 | 1.6.12 | `PlayOverlay.JudgmentBar`/`KeyViewer` `WasCollected`/texture leak guards, unused `using` cleanup |
| 113 | 1.6.13 | `ModConfig.FilePath` caching, lock-free `WarnOnce`, `PlayAssist.ForcePerfect` `WasCollected` guard |
| 114 | 1.6.14 | `UpdateResilience` lock-free cache/`WrapAction` `WasCollected`, `HookGuard` alloc-free `Disabled`/null guard, `NativeField` empty-reason fallback |
| 115 | 1.6.15 | `ModHealth` precompiled regex/`ReportPlay` lazy alloc, `SafePatcher`/`DiagnosticPatches` defensive hardening |
| 116 | 1.6.16 | `MediaDuration` lock-free cache, `InteropNames` `Span` alloc-free/null guard, `EncodingHelper`/`JsonMapFile` empty-input guards |
| 117 | 1.6.17 | `tools/release.ps1` patch >= 50 minor rollover guard, `Core.OnApplicationQuit` `InPlay` reset |
| 118 | 1.6.18 | Added empty-input/null-exception regression tests in offline harness (`PureLogicTests`, `Program.ModChecks`) |
| 119 | 1.6.19 | Updated and cleaned up all docs (`AGENTS.md`, `docs/handover/`, `docs/hooks.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`) |

### Summary of Audits 85–99
| Audit | Version | Key Changes |
|---|---|---|
| 85 | 1.5.56 | `CustomCharts` IL2CPP wrapper (`PatternPlayer`/`PatternInfo`/`Stream`) `WasCollected` guards |
| 86 | 1.5.57 | `CustomMedia` audio hot-path `ConcurrentDictionary.Count` lock removal & `BGAPlayer` `WasCollected` guard |
| 87 | 1.5.58 | `CustomSongPatches` `DetermineRunning`/`CreateAll` `WasCollected` guards & log counter optimization |
| 88 | 1.5.59 | `CustomSongs` `WasCollected` guards & `Scan` LINQ/duplicate cache lookup removal |
| 89 | 1.5.60 | `AddressableKeyRedirect` `key` `WasCollected` guard & `NativeClassPtr` call order improvement |
| 90 | 1.5.61 | `SteamBypassPatches` offline objects (`RuntimeDatabase`/`UserProfile`/`RewardManager`/`TitleDirector`) `WasCollected` guards |
| 91 | 1.5.62 | `OfflineSession` result/pattern object `WasCollected` guards |
| 92 | 1.5.63 | `Offline.LogOnce` hot-path lock removal, empty-key guard, `SongOwnership.FilePath` caching |
| 93 | 1.5.64 | `PlayAssist` settings/judgment object `WasCollected` guards |
| 94 | 1.5.65 | `PlayOverlay` key viewer `WasCollected` guard, `Vec2` switch, sprite cleanup exception guard |
| 95 | 1.5.66 | `MediaDuration` WAV `byteRate` `ulong` overflow guard & duplicate cache lookup removal |
| 96 | 1.5.67 | `TextSanitizer.NormalizeKey` alloc-free fast path & `ModConfig.ColorOf` `AsSpan` switch |
| 97 | 1.5.68 | `HookGuard` empty-key/warning-counter optimization & `UpdateResilience` `WasCollected` early return |
| 98 | 1.5.69 | `DiagnosticPatches` `WasCollected` guard & `ModHealth.DisableCustomSongs` empty-reason fallback |
| 99 | 1.5.70 | `CurtainBypassPatches` array `WasCollected` guard, `JsonMapFile.Write` null-map guard, doc sync |

### Summary of Audits 70–84
| Audit | Version | Key Changes |
|---|---|---|
| 70 | 1.5.41 | `BmsConverter.FindFor`/`CustomSongs` scan/sort LINQ removal |
| 71 | 1.5.42 | `OfflineSession`/`SteamBypassPatches` constructor sort & `CustomCharts` dir-check LINQ removal |
| 72 | 1.5.43 | `ModHealth` manifest streaming read & parameter signature `StringBuilder` conversion |
| 73 | 1.5.44 | `CurtainBypassPatches` curtain cleanup & Leave handler consolidation |
| 74 | 1.5.45 | `CustomMedia.GetCover` unified `Sprite.texture` liveness check across all cache hit paths |
| 75 | 1.5.46 | `PlayOverlay.ShapeSprite` texture liveness check & dead sprite cleanup |
| 76 | 1.5.47 | `CustomSongPatches` donor-set retry `ScriptableObject` leak prevention |
| 77 | 1.5.48 | `JsonMapFile` stream deserialization & warning set cap |
| 78 | 1.5.49 | `UpdateResilience` conversion helper consolidation & reflection cache cap |
| 79 | 1.5.50 | `NativeStrings` null guard & `ModConfig` line-trimming optimization |
| 80 | 1.5.51 | `EncodingHelper` UTF-8 fallback exception guard & pre-sized line list capacity |
| 81 | 1.5.52 | Complete removal of remaining LINQ in `BmsConverter`/`CustomSongs` |
| 82 | 1.5.53 | `PlayOverlay.s_pending` `Queue<HitTick>` O(1) switch |
| 83 | 1.5.54 | `CustomSongs.Load` line trimming, `Contains` LINQ removal, `hooks.md` sync |
| 84 | 1.5.55 | `OfflineSession` duplicate `try/catch` cleanup & `AGENTS.md` / audit summary sync |

## Verification Order After a Game Update

1. Check if MelonLoader regenerated interop assemblies.
2. Rebuild the mod. Most name/signature changes surface as **compile errors**.
3. Check `[Health]` lines in `Latest.log`: build ID, `GameAssembly.dll` file fingerprint (checked separately because the manifest can be inaccurate), `[Init] ... 실패`, `필수 패치 정상`, Locate count warnings. Also check `[HookGuard] 훅 바인딩 사전 점검` (list of failed hooks), `[KeyRedirect]` patch list / `완화 조건` warnings / `네이티브 문자열 검사 자체 검증`, `[Native] ... 자체 검증`/`관리 경로로 전환`, `[SafePatcher] … 적용 실패` (per-class application replacing PatchAll since audit 17 — prints exact failed class names), and if `OfflineMode=1`, search `[Health] 오프라인 모드 필수 패치` (audit 20).
   - To check offline first, run `dotnet run -c Release` in `tools/interop-harness` (no game needed, exit code 0 = pass): verify 0 missed / 0 false-positive compiler-generated detections, 3 strict `Locate` matches, 0 failures for `[Guarded]` JIT / `[HarmonyPatch]` targets / `[Required]`, 0 failures for `[Layout]` / `[Body]` / `[Diag]` / `[NativeField]`, 0 failures for `[Reflect]` (whether reflection fallback names still resolve in the new interop) / `[GuardKey]`, 0 failures for `[Catalog]` (whether base pattern filename `FourLines_Easy` still exists in Addressables catalog, audit 123) / `[Scene]` (whether `MainMenu` scene for offline prologue skip exists in build scenes, audit 124). A `[Reflect]` failure means "the fallback that would catch a broken direct path is also broken," so fix the name even if the direct path still works. Changes like a game enum turning into a struct or no longer being a record ("mod breaking at class level without rebuild") are caught by `[Layout]` and `[Body]` against the new interop.
4. Update the baseline constants in `ModHealth.TestedBuildId` and `TestedGameAssemblySize` (= `GameAssembly.dll` byte count) (and `TestedLocateCount` if the Locate count changed). Harness `[Fingerprint]` prints the values to update and fails until updated. If you changed `s_requiredPatches`, verify `[Required]` passes as well.
5. Play a custom song from start to finish: cover/BGM/BGA -> judgment -> result screen. Confirm `[Health] ... 핵심 훅 호출 정상` on scene exit.
