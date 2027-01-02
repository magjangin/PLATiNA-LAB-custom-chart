# Changelog

형식은 [Keep a Changelog](https://keepachangelog.com/ko/1.1.0/)를 따르고, 버전은 `mod/Core.cs`의 `MelonInfo`와 같습니다.
검증 기준 게임: PLATiNA LAB Build `27621406` (`GameAssembly.dll` 110,165,504바이트), MelonLoader 0.7.5(0.7.3도 확인됨). (v1.7.4까지는 Build `26909943`)

## [1.13.21] - 2027-01-02

플레이 동작과 Do-Not-Touch 보호 구역은 그대로 유지하면서 6차 10회차 풀코스 감사·리팩토링(`refactor/full-course-0102d-10r`, r1~r10)을 수행했습니다.

### 수정 · 강화
- **커버 실패 캐시 & 무인 점검 가드 (`mod/CustomMedia.cs`, `mod/SmokeTest.cs`):** `CreateCoverSprite`에서 `Sprite.Create` 실패(`null`/`WasCollected`) 시 `RecordCoverFailure`를 호출해 손상 커버의 반복 재읽기·재디코딩을 막고, `SmokeTest`의 `TickSongSelect.focusedIsTarget`·`TickSongHold`·`DescribeDirectors`에 `PlayTargetSelector`·`ModeManager` null/`WasCollected` 가드를 보강했습니다.
- **리플렉션 생성자 메타데이터 예외 격리 (`mod/OfflineSession.cs`, `mod/SteamBypassPatches.Endpoints.cs`, `mod/SteamBypassPatches.cs`):** `CreateRecordViaReflection`, `TryBuildOutcomeViaReflection`, `TryConvertStringForProperty`에서 `GetConstructors()`·`GetParameters()` 호출을 예외 격리해 비정상 생성자 하나가 폴백 탐색 전체를 중단하지 않도록 했습니다.
- **경계값 방어 & I/O 안전성 (`mod/TextNormalizer.cs`, `mod/JsonMapFile.cs`):** `ToNumberText(null)` NRE를 방지하고, `JsonMapFile.Write`의 임시 파일명을 `ProcessId`+`Guid` 기반으로 고유화해 프로세스 간·재시작 시 `.tmp` 충돌을 방지했습니다(`CustomCharts.WriteAllBytesAtomic`과 기준 통일).

### 리팩토링 · 성능 · 테스트 · 문서
- **헬퍼 분리 및 중복 제거:** `CustomMedia.IsClipAlive`, `ModHealth`(`CollectPatchedMethods`, `AddPatchedSignature` — 메서드별 `GetParameters()` 예외 격리), `PlayAssist.BuildSortedKeyEvents`, `MediaDuration`(`ReadOgg`/`ReadMp4` `CanSeek` 가드 통일, `TryReadVersionedDuration`으로 `mvhd`/`mehd` version 0/1 디코딩 통합)를 분리했습니다.
- **성능 최적화 (`mod/CustomCharts.cs`, `mod/BmsConverter.Notes.cs`):** `ProcessCore`의 중복 `File.Exists(customPath)` 호출을 1회로 줄이고, `MergeOverlaps` 정렬 람다를 `static`으로 전환했습니다.
- **회귀 테스트 & 문서 (`tools/interop-harness/PureLogicTests.Audit.cs`, `docs/handover/`):** `TestP5AuditRegressions`를 추가해 `ToNumberText` 경계·`JsonMapFile` 임시 파일 정리·MP4/fragmented `mehd` v1 파싱·`BmsConverter.TryPlayLevel` 특수 표기·`TextSanitizer.IsPathWithinDirectory` 경로 경계(Windows 대소문자 가드 포함)를 검증하고, `next-steps.md`·`environment-and-paths.md`를 최신화했습니다.

### 확인
- 오프라인 빌드·단위 테스트 검증(이번 회차 실기 게임 실행 점검은 미실시) — `PLATiNALAB.Mod.csproj` Release(`-warnaserror`) 경고 0 / 오류 0, `tools/interop-harness`(`interop`·`logic`·`mod`) 종료 코드 0.

## [1.13.20] - 2027-01-02

플레이 동작과 Do-Not-Touch 보호 구역은 그대로 유지하면서 5차 10회차 풀코스 감사·리팩토링(`refactor/full-course-0102c-10r`, r1~r10)을 수행했습니다.

### 수정 · 강화
- **커버 캐시 경합 & 오프라인 상태 안전성 (`mod/CustomMedia.cs`, `mod/OfflineMode.cs`):** `StoreCover` 레이스 히트 시 `CheckedAt`을 갱신해 다음 호출의 불필요한 디스크 stat을 줄이고, `Offline`의 종료 차단 틱 센티넬을 `long.MinValue`로 통일했으며 `SongOwnership.ApplyOffline`의 `s_appliedSongs`를 `Volatile.Read`/`Volatile.Write`로 보호했습니다.
- **구간 분할 경계값 방어 (`mod/SectionLayout.cs`):** 극단적으로 작은 `endPosition`이나 큰 `count`에서 부동소수점 정밀도 한계로 분할 루프가 끝나지 않는 위험을 막는 탈출 가드를 추가하고, `Equal(count <= 0)`에서 빈 목록을 돌려줍니다.
- **업데이트 내성 강화 (`mod/HookGuard.cs`, `mod/InteropNames.cs`):** `HookGuard.Precheck`의 기본 훅 라벨 생성과 `InteropNames.SafeGetTypes`의 어셈블리명 조회를 예외 격리했습니다.
- **오버레이 재빌드 상태 초기화 (`mod/PlayOverlay.cs`):** `DestroyRoot()`에서 `s_fontSearchIntervalMs` 백오프 간격과 `s_labelVersion`/`s_ticksPlacedVersion`을 함께 초기화해 재생성 직후 즉시 폰트를 탐색하고 라벨·틱을 배치하도록 했습니다.

### 리팩토링 · 성능 · 테스트
- **오버레이·차트·BMS·설정 헬퍼 분리:** `PlayOverlay.JudgmentBar`(`ComputeBarGeometry`, `ComputeTrendBoxes`), `PlayOverlay.KeyViewer`(`FormatKeyName`), `CustomSongs.PrepareChart`(`ExtractBaseSound`, `RewriteBgms`), `BmsConverter.ParseHeaderEntry`(`TryAddWavEntry`, `TryAddBpmEntry`, `TryAddStopEntry`), `ModConfig`(`EncodeUtf8Bom`, `IsValidOfflineUserId`)를 역할별 메서드로 나눴습니다.
- **할당 최적화 (`mod/CustomSongs.cs`, `mod/CustomSongs.Injection.cs`):** `MakeFirstNoteChart`에서 첫 노트를 `JsonNode.Parse(first.ToJsonString())`로 재파싱하던 것을 `notes.RemoveAt(firstIndex)` 후 이동하도록 바꾸고, `AssignDifficulties`의 정렬 람다를 `static`으로 통일했습니다.
- **회귀 테스트 & 문서 (`tools/interop-harness/PureLogicTests.Audit.cs`, `README.md`):** `TestP4AuditRegressions`를 추가해 `SectionLayout` 극단 경계·`SongOwnershipStore` 불일치 잠금 우선·BMS 헤더 슬롯 분리를 검증하고, `README.md` 저장소 구성 표에 `tools/smoke.ps1`·`tools/release.ps1`·`CHANGELOG.md`를 추가했습니다.

### 확인
- 오프라인 빌드·단위 테스트 검증(이번 회차 실기 게임 실행 점검은 미실시) — `PLATiNALAB.Mod.csproj` Release(`-warnaserror`) 경고 0 / 오류 0, `tools/interop-harness`(`interop`·`logic`·`mod`) 종료 코드 0.

## [1.13.19] - 2027-01-02

### 수정
- BMS 머리줄의 이름과 값 사이가 전각 공백(　)이나 줄바꿈 없는 공백이면 그 줄을 못 읽던 것을 고쳤습니다.

### 내부
- 훅 검증 도구의 긴 함수 두 개를 나눴습니다. 일부러 틀린 훅 8개를 넣은 DLL로도 이전 판과 출력이 같습니다.

### 확인
- 이 버전으로 게임을 켜서 확인했습니다. 커스텀 곡(노트 552개)·다시 하기·공식 곡(노트 233개)을 자동으로 연주했고, 확인한 구간에서 모두 최고 판정이며 놓친 노트는 0개입니다. 변속·변박·정지 시각도 맞습니다. 손으로 직접 친 판정은 확인하지 않았습니다.

## [1.13.18] - 2027-01-02

### 수정 · 강화
- **오프라인 곡 보유 상태 적용 타이밍 수정 (`SongOwnership.ApplyOffline`):** `SongService.Instance`가 아직 준비되지 않았거나 수거된 상태에서 먼저 호출되면 `s_appliedSongs`를 미리 갱신해 이후 실제 적용이 영영 생략되던 문제를 수정했습니다.
- **동시성 상한 엄격화 (`LogOnceSet.TryClaim`):** 다수 스레드가 동시에 상한 직전에 진입해도 실제 `true` 반환 횟수가 `_limit`을 넘지 않도록 보정했습니다.
- **업데이트 내성 · 정리 일관성:** `SteamBypassPatches.FindWritableValueProperty`의 `GetProperties` 폴백을 예외 격리하고, `PlayOverlay.KeyViewer.ShapeSprite`의 스프라이트/텍스처 해제를 `UnityObjects` 헬퍼로 통일했으며, `BmsConverter.Convert`가 `DefaultBpm` 상수를 재사용하고 `ReadDouble`이 `double.IsFinite`를 쓰도록 정리했습니다.

### 리팩토링 · 테스트
- `tools/interop-harness/PureLogicTests.cs`(865줄)를 `PureLogicTests.cs`(245줄), `PureLogicTests.MediaAndStorage.cs`(387줄), `PureLogicTests.Regressions.cs`(249줄)로 분할했습니다.
- `PureLogicTests.Audit.cs`에 `LogOnceSet` 동시성 상한 회귀 테스트를 추가했습니다.

### 확인
- 오프라인 하네스(`interop`·`logic`·`mod`) 실패 0. (게임 실행·무인 실기 점검은 이번 회차 범위 외)

## [1.13.17] - 2027-01-02

### 수정
- 설정에서 색을 `255,64,0,0.9`처럼 적으면 거의 투명하게 나오던 것을 고쳤습니다. 네 번째 값(불투명도)은 0~1로 적어도 되고 0~255로 적어도 됩니다.

### 리팩토링
- 오프라인 하네스의 긴 함수를 역할별로 나눴습니다(`IlCallSites`·`InteropNames`·`Fingerprint`).

### 확인
- 하네스 실패 0. 나누기 전후의 하네스 출력 488줄이 같습니다.

## [1.13.16] - 2027-01-01

곡 정보 파일을 더 너그럽게 읽습니다. 플레이 동작은 그대로입니다.

### 개선
- 같은 곡 폴더를 다른 커스텀 차트 모드와 함께 쓸 수 있게, `info.txt`의 이름표를 일곱 모드가 같은 목록으로 읽습니다. `name`·`작곡`·`composer`와 중국어 번체·일본어 이름표를 새로 받습니다.
- 카테고리 글자를 지정하지 못했을 때 이유를 로그에 남깁니다. 전에는 조용히 넘어갔습니다.

### 리팩토링
- 여덟 곳에 따로 있던 그림·오브젝트 해제 코드를 `UnityObjects`로 합치고, 곡 정보 이름표와 인코딩 표시(BOM) 판별을 표로 바꿨습니다.

### 확인
- 오프라인 하네스 실패 0(`[Guarded]` 121, `[Layout]` 660, `[Body]` 834). 하네스를 세 묶음으로 나눠 동시에 돌릴 수 있습니다.

## [1.13.15] - 2027-01-01

리팩토링 중심이며 플레이 동작은 그대로입니다.

### 리팩토링
- 곡 주입(`CustomSongs.Injection.Inject`)을 `IndexOfficialSongs`·`FindMeta`·`AddPatterns`로, 채보 변환(`BmsConverter.Convert`)을 `FindMusicPosition`·`ToNoteArray`·`DescribeLanes`로, 플레이 화면 표시(`PlayOverlay.Update`)를 `RecheckScreen`·`BuildOrCleanUp`·`ApplyVisibility`로 나눴습니다.
- 글자 정리(`TextSanitizer`)와 곡 길이 늘리기(`ExtendToMediaLength`)도 나눴습니다.

### 확인
- 글자 정리·채보 변환 222,615건을 이전 버전과 견줘 결과가 같습니다. 오프라인 하네스 실패 0(`[Guarded]` 121, `[Layout]` 651, `[Body]` 823).

## [1.13.14] - 2026-12-31

### 리팩토링
- `BmsControlFlow.cs`의 100줄 넘는 분기 처리 함수를 `BranchState` 클래스로 나눴습니다. `#RANDOM`·`#IF`·`#SWITCH`를 읽는 결과는 그대로입니다(이전 버전과 제어 구문 6,000개, 실제·무작위 채보 1,500여 개를 견줘 차이 0). 여덟 모드가 namespace만 다른 같은 파일을 씁니다.

## [1.13.13] - 2026-12-31

플레이 동작과 Do-Not-Touch 보호 구역은 그대로 유지하면서 3차 10회차 풀코스 감사·리팩토링(p3 1~9회차)을 수행했습니다.

### 리팩토링
- `CustomSongs.Scan`을 `CollectSongFolders`, `TryCreateSampleFolder`, `LoadAllSongs`, `RebuildLookupMaps`, `LogLoadedSongs`로 분리했습니다.
- `BmsConverter.ParseLines`에서 `DetectWavKeyWidth`·`PopulateChannelObjects`를, `MediaDuration.ReadWav`에서 `TryReadWavChunk`를, `CustomSongs.Injection.AssignDifficulties`에서 `FindExactDifficulty`·`FindFirstUnusedDifficulty`를 분리했습니다.
- `UpdateResilience`의 상한 캐시 저장 로직을 `CacheWithLimit`으로 통합하고 `BmsConverter.DefaultBpm`(`130`) 상수를 추출했습니다.

### 수정 · 강화
- **Null/Destroyed & 정리 경로 보호:** `CustomMedia.CreateCoverSprite` 실패 정리(`Destroy`)를 예외 격리하고, `CustomSongs.Scan`에서 폴더 목록 조회 실패 시 기존 곡 목록을 보존하며, `PlayAssist.StopAutoPlay`에서 `s_nextEvent`/`s_lastTimeMs`를 초기화했습니다.
- **업데이트 내성:** `SafePatcher.ApplyAll` 예외 블록의 `type.FullName` 접근과 `UpdateResilience` 멤버 조회(`GetProperties`/`GetField`)를 예외 격리했습니다.
- **성능 · 할당 최적화:** `CustomSongs.Injection.FindBasePattern`의 중간 문자열 할당을 `FileNameStemEquals` 스팬 비교로 제거하고 `TextSanitizer.SanitizeFileName` 분기를 간소화했습니다.
- **파일 I/O 안전성:** `EncodingHelper.ReadAllBytesShared`와 `MediaDuration.ReadAudio`에 `CanSeek` 가드를 추가하고, 하네스 검증에서 확인된 `MediaDuration.TryReadWavChunk`의 초과 `data` 청크 반환 순서를 즉시 복원했습니다.

### 테스트 · 검증
- `tools/interop-harness/PureLogicTests.Audit.cs`에 `DefaultBpm`, 혼합 폭 BMS(`#STOP001`+`#WAV01`), `SanitizeFileName`, 빈 파일 공유 읽기, 홀수 크기 WAV 청크 패딩 회귀 테스트 5건을 추가했습니다.
- `dotnet build mod\PLATiNALAB.Mod.csproj -c Release -p:SkipDeploy=true -warnaserror`: 경고 0 / 오류 0.
- `tools/interop-harness`: 종료 코드 `0` (`[Guarded]` 118개, `[HarmonyPatch]` 68개, `[PatchArgs]` 71개, `[Layout]` 647개, `[Body]` 794개, `[Offline]` 45개, `[PureLogic]` 실패 0건).

## [1.13.12] - 2026-12-31

플레이 동작과 Do-Not-Touch 보호 구역은 그대로 유지하면서 리팩토링·Null/리소스 가드·업데이트 내성·핫패스 할당 제거·경로/인코딩 경계 강화·단위 테스트 보강을 10회차 풀코스로 수행했습니다.

### 리팩토링
- `OfflineSession.BuildLocalRecord`를 `TryComputeAccuracy`, `TryComputeMastery`, `TryFillSnapshot`, `CreateRecordViaReflection`으로 분리했습니다.
- `SteamBypassPatches.SetReactiveValue`를 `FindWritableValueProperty`/`TryConvertStringForProperty`로, `LoginSurface.CreateOutcome`을 `TryBuildOutcomeViaReflection`으로 나누고 `OfflineSessionToken`/`OfflinePlayerCode` 상수를 추출했습니다.
- `CustomSongPatches`(`AssignTextResources`, `TryDestroyAsset`), `CustomSongModel`(`MaxChartsPerSong`), `ModConfig`(오버레이/닉네임/모양 범위 상수), `OfflineMode`(스팀 ID/경고 스로틀 상수)를 정리하고 `MediaDuration.ReadFully` 중복을 제거했습니다.

### 수정 · 강화
- **Null/Destroyed & 리소스 해제:** `CustomMedia.CreateCoverSprite`/`CreateAudioClip`의 `hideFlags` 설정을 `try/finally` 안으로 옮겨 부분 초기화 실패 시 `Texture2D`/`HEAudioClip` 누수를 막았습니다. `SteamBypassPatches.SetDbPlayItemsDirect`/`SetDbProfileItemsDirect`에서 각 반응형 프로퍼티를 개별 `null`/`WasCollected` 검사하고, `PlayAssist.BuildEvents`의 비유한 타임스탬프, `CustomSongs.PrepareChart`/`Scan`의 null·빈 폴더명, `SmokeTest`의 `PlayStatCollection`/`PlayTargetSelector`/`ModeManager`/`_categoryCarouselController` 가드를 보강했습니다.
- **업데이트 내성:** `CustomMedia.LoadImage`/`SetUrl`의 표준 API 바인딩 실패 → icall 전환 시 1회 진단 로그를 남기도록 했고, `CustomSongPatches.CreateFallback`에도 기증 세트 배열 폴백(`_categoryResourceDataSet[0]`)을 맞췄습니다. `ModHealth.CheckRequiredPatches` 요약에 사전 점검으로 꺼진 선택 훅 수를 포함하고, `PlayOverlay.Update`에서 `s_barGroup`/`s_keyGroup` 외부 파괴도 감지합니다.
- **플랫폼 · 인코딩 · 경로 경계:** `TextSanitizer.IsPathWithinDirectory`를 추가해 `CustomCharts`의 오버라이드·덤프 경로 이탈(`..` 및 형제 접두사 오탐)을 이중 차단했습니다. `BmsConverter.NormalizeDifficulty`와 `CustomSongModel` `lanes`에 `TextNormalizer.ToHalfWidth`를 적용하고, `BmsConverter.FindFor`에서 macOS NFD 한글 파일명을 NFC 조합 후 비교합니다.

### 성능 · 할당 최적화
- `SmokeTest`의 `Mute`/`RestoreVolumeDirect`에서 매 틱(250ms) 할당되던 `ChannelGroupType[]`을 `int[]` 상수 배열(`[Layout]` 규칙 준수)로 바꿨습니다.
- `MediaDuration.Cached`의 문자열 보간 키(`$"{kind}:{path}"`)를 할당 없는 `(Kind, Path)` 튜플 키 + `CacheKeyComparer`로 교체했습니다.
- `BmsConverter.ReadWavRoles`에서 `#WAV` 항목마다 `Path.GetFileName` 문자열을 할당하던 것을 `AsSpan()` 비교로 바꿨습니다.

### 테스트 · 검증
- `tools/interop-harness/PureLogicTests.Audit.cs`에 경로 경계·예약 장치명(`TextSanitizer.IsPathWithinDirectory`/`SanitizeFileName`), 전각/NFD 난이도 정규화 및 AppleDouble(`._*`) 제외 `FindFor`, `MediaDuration` 공유 읽기 및 튜플 캐시 비중돌, `BmsConverter` 대소문자 무시 WAV 스팬 매칭, `EncodingHelper.ReadAllBytesShared`·Windows-1252 폴백 단위 테스트를 추가했습니다.
- `dotnet build mod\PLATiNALAB.Mod.csproj -c Release -p:SkipDeploy=true`: 경고 0 / 오류 0.
- `tools/interop-harness`: 종료 코드 `0` (`[Guarded]` 118개, `[HarmonyPatch]` 68개, `[PatchArgs]` 71개, `[Layout]` 646개, `[Body]` 782개, `[Offline]` 45개, `[PureLogic]` 실패 0건).

## [1.13.11] - 2026-12-31

플레이 동작은 그대로 유지하면서 구조·안정성·동시성·파일 I/O·단위 테스트를 10회차 풀코스로 정리한 버전입니다.

### 리팩토링
- **긴 메서드 분리:** `BmsConverter.ParseLines`, `ModConfig.ColorOf`, `CustomCharts.ProcessCore`, `PlayOverlay.UpdateJudgmentBar`/`UpdateKeyViewer`, `CustomMedia.GetClip`/`GetCover`를 역할별 도우미 메서드로 나눴습니다.
- **중복 제거:** 6곳에 흩어져 있던 상한 있는 1회 로그 집합을 `mod/LogOnceSet.cs`로 통합하고, `MediaDuration`의 공유 읽기 스트림 생성을 `OpenSharedRead`로 모았습니다.

### 수정 · 강화
- **예외 격리 & 동시성:** `Offline.WarnThrottled`의 초기화 경합을 `lock`으로 없애고, `UpdateResilience`·`MediaDuration` 캐시 초기화 시 카운터 불일치를 막았습니다. `BmsConverter.FindFor`의 폴더 열기 실패 경고와 `CustomSongs.Scan`의 샘플 폴더 생성 예외 격리, `HookGuard.Precheck`의 빈 훅 키 폴백을 추가했습니다.
- **정규식·문화권·할당:** `InteropNames` 정규식 매칭에 `RegexMatchTimeoutException` 폴백(`IsMatchSafe`)을 추가하고, `ModConfig.ColorOf`에 `TextNormalizer.ToHalfWidth`를 적용해 전각 색상·쉼표·NFD 색 이름을 지원하며, `BmsConverter.Convert` 로그 포맷의 불필요한 LINQ 할당과 `ParseLines` 이중 트림을 줄였습니다.
- **파일 I/O 방어:** `CustomCharts.WriteAllBytesAtomic`을 프로세스·GUID 기반 고유 임시 파일 + 디렉터리 생성으로 강화해 `ModConfig` 기본 파일 생성과 `CustomSongs` 샘플 `info.txt` 생성에도 재사용했습니다. `EncodingHelper.ReadAllBytesShared`의 초기 버퍼 용량에 상한(256MB)을 두고, `ModHealth.LogBuildId`가 Steam `.acf`를 `FileShare.ReadWrite | FileShare.Delete`로 읽도록 했습니다.

### 테스트 · 검증
- `tools/interop-harness/PureLogicTests.Audit.cs`를 추가해 `LogOnceSet`(상한·중복 억제·동시성), `TextNormalizer`(결합 부호·전각·가나 탁점·숫자), `BmsConverter`(헤더 전용·지시어 필터링·`#mmm02` 1.0 초기화·별칭 경계), `ChartTiming` 왕복, `EncodingHelper`/`JsonMapFile` 경계값, `TextSanitizer` 장문 처리를 검증했습니다.
- `dotnet build mod\PLATiNALAB.Mod.csproj -c Release -p:SkipDeploy=true`: 경고 0 / 오류 0.
- `tools/interop-harness`: 종료 코드 `0` (`[Guarded]` 115개, `[HarmonyPatch]` 68개, `[PatchArgs]` 71개, `[Layout]` 632개, `[Body]` 768개, `[Offline]` 45개, `[PureLogic]` 실패 0건).

## [1.13.10] - 2026-12-30

플레이 동작은 그대로이고, 코드 구조만 정리한 버전입니다.

### 리팩토링
- 133줄짜리 곡 정보 읽기를 `info.txt` 읽기·난이도 정리·BMS 헤더로 채우기로 나눴습니다(`mod/CustomSongModel.cs`). 무작위 곡 폴더 700개에서 고치기 전과 결과가 모두 같습니다.
- 오프라인 점검 도구가 MelonLoader 0.7.5로 만든 게임 목록에서 유니티 기본 형식을 오류로 세던 것을 고쳤습니다. 게임에 들어가는 파일과는 관계없습니다.

### 검증
- **게임에서 확인(2026-12-30, MelonLoader 0.7.5):** `tools\smoke.ps1` PASS(커스텀 552노트·다시 하기·공식 233노트, 놓침 0).

## [1.13.9] - 2026-12-29

플레이 동작은 그대로이고, 코드 구조만 정리한 버전입니다.

### 리팩토링
- 280줄짜리 변환 함수에서 레인 고르기·노트 놓기·겹침 합치기를 `mod/BmsConverter.Notes.cs`로 나눴습니다. 무작위 채보 3,000개, 일부러 망가뜨린 채보 1,500개, 설치된 실제 채보 29개에서 고치기 전과 결과가 모두 같습니다.
- 파일 변경 확인 코드 두 벌을 `CustomCharts.FileStamp` 하나로 합쳤습니다.

### 검증
- **게임에서 확인(2026-12-29):** `tools\smoke.ps1` PASS(커스텀 552노트·다시 하기·공식 233노트, 놓침 0).

## [1.13.8] - 2026-12-29

### 개선
- **변속(`#BPM`)과 정지(`#STOP`)가 아주 많은 채보를 여는 시간 단축 (`mod/BmsConverter.Convert.cs`):** 정지마다 변속 목록을 처음부터 훑던 것을 이분 탐색으로 바꿨습니다. 500마디 전체에 둘을 채운 시험 채보에서 변환이 5.6초 → 0.7초입니다. 보통 채보는 원래 빨라 체감 차이가 없습니다.
- 쓰지 않는 함수 두 개를 지웠습니다(`BmsConverter.IsDirective`, `NativeAccess.EqualsManaged`).

### 검증
- 오프라인 하네스 전체 통과. 무작위 채보 6,000개와 설치된 실제 채보 44개에서 고치기 전과 결과가 글자까지 같습니다.
- **게임에서 확인(2026-12-29):** `tools\smoke.ps1` PASS(커스텀 552노트·다시 하기·공식 233노트, 놓침 0). 변속·정지가 아주 많은 채보를 여는 시간은 게임 밖에서만 쟀습니다.

## [1.13.7] - 2026-12-28

### 수정
- **`#SWITCH`의 모든 `#CASE` 노트가 겹쳐 들어가던 문제 (`mod/BmsControlFlow.cs`):** `#RANDOM`/`#IF`만 알고 `#SWITCH`를 몰랐습니다. 이제 1번(`#SETSWITCH N`이면 `N`번) `#CASE`만 읽습니다. 이 모드에만 있던 분기 처리는 걷어내고 리듬게임 모드 여덟 곳이 함께 쓰는 파일로 바꿨습니다.

### 검증
- 오프라인 하네스 전체 통과(`#SWITCH` 검사 1건 추가), 빌드 오류 0. 무작위로 만든 분기 구조 20만 개를 따로 계산한 답과 맞춰 모두 같았고, 짝이 깨진 입력 30만 개에서 예외가 없었습니다. 설치된 곡에는 분기가 있는 채보가 없어 지금 곡은 달라지지 않습니다.

## [1.13.6] - 2026-12-28

### 수정
- **다른 게임 모드에서 가져온 차트의 롱노트가 단타 두 개로 나오던 문제 (`mod/BmsConverter.Convert.cs`):** 롱노트를 `#WAV` 이름으로 알아보는데 모드마다 받는 이름이 달랐습니다. STARGAZER 차트의 `hold 시작`·`hold 끝`을 이제 이 모드도 읽습니다. 쓰던 `LongNote 홀드 시작`·`홀드 끝`은 그대로입니다.

### 검증
- 오프라인 하네스 전체 통과(롱노트 이름 검사 1건 추가), 빌드 오류 0.

## [1.13.5] - 2026-12-27

### 수정
- **맥에서 옮긴 곡 폴더에서 엉뚱한 파일을 고르던 문제 (`mod/BmsConverter.cs`):** macOS가 USB·네트워크 폴더에 남기는 부속 파일(`._chart.bms`)은 확장자가 진짜와 같고 이름순 맨 앞이라, 진짜 대신 골라져 채보 없는 곡이 됐습니다. 이제 `._`로 시작하는 파일은 무시합니다. 압축에 딸려 오는 `__MACOSX` 폴더도 곡 번호를 차지하지 않습니다.
- **맥에서 압축한 곡의 한글이 깨지던 문제 (`mod/TextNormalizer.cs`):** 맥은 한글을 자모로 풀어(`ㅂㅗㅁ`) 저장해, 폴더 이름으로 만든 제목이 깨져 보이고 `제목`·`홀드 시작` 같은 낱말을 알아보지 못했습니다. 읽을 때 한 글자로 합칩니다.
- **설정값의 전각 숫자와 쉼표 소수점 (`mod/ModConfig.cs`):** 일본어·한글 입력 상태로 적은 `１`·`０．６`과 `0,6`이 다른 커스텀 모드처럼 숫자로 읽힙니다. 전에는 경고를 남기고 기본값을 썼습니다.

### 검증
- 하네스에 같은 입력을 더했고 실패 0. Release 빌드(SkipDeploy) 경고 0 / 오류 0.

## [1.13.4] - 2026-12-27

### 수정
- **다른 프로그램이 열어 둔 곡 파일을 못 읽던 문제 (`mod/EncodingHelper.cs`·`MediaDuration.cs`):** 편집기나 변환기가 채보·`info.txt`·음원·커버를 쓰기로 열어 둔 채 곡을 고르면 "다른 프로세스에서 사용 중"으로 실패해 기반 차트나 기본 음원으로 넘어갔습니다. 이제 열려 있어도 읽습니다. `config.txt`는 전처럼 저장이 끝난 뒤에 읽습니다(반쯤 저장된 파일을 읽으면 아직 안 쓰인 설정이 기본값으로 바뀝니다).
- 하네스에 열려 있는 파일을 읽는 시험을 더했고 실패 0.

## [1.13.3] - 2026-12-27

게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 수정
- **설정 파일의 켜기/끄기 낱말과 구분자를 다른 커스텀 모드와 맞춤 (`mod/TextSanitizer.cs`):** 모드마다 받는 낱말이 달라, 한 모드에서 되던 `사용`·`켬`·`启用` 같은 값이 다른 모드에서는 기본값으로 돌아갔습니다. 이제 일곱 모드가 같은 낱말 목록을 쓰고, `AutoPlay: 1`도 읽습니다. 안내문이 "켜기/끄기로 해석할 수 없다"고 하면서 정작 `켜기`·`끄기`를 받지 않았습니다.

### 검증
- `tools/interop-harness`에 낱말 대조를 더했고 실패 0. Release 빌드(SkipDeploy) 경고 0 / 오류 0.

## [1.13.2] - 2026-12-26

게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 수정
- **경로·파일명 안전화 강화 (`mod/TextSanitizer.cs`, `mod/CustomCharts.cs`, `mod/CustomSongModel.cs`):** 공용 `TextSanitizer.SanitizeFileName`을 추가해 경로 구분자(`/`, `\`)·금지 문자 치환, 끝 점/공백 제거, Windows 예약 장치명(`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1..9`, `LPT1..9`, 확장자 앞 공백 변형 포함) 접두사 방어를 적용했습니다(정상 파일명은 무할당 그대로 반환). `CustomCharts`의 빈 키 경로(`CustomDir\.json`)·덤프 파일명과 `CustomSongModel`의 `info.txt` `difficulty` 값(경로 이탈·금지 문자 방지)에 연결했습니다.
- **정규식 타임아웃 방어 (`mod/TextSanitizer.cs`, `mod/ModHealth.cs`, `mod/InteropNames.cs`):** 모든 컴파일 정규식에 `matchTimeout`(250ms)을 부여하고 `TextSanitizer.Sanitize`에서 타임아웃 시 현재 문자열을 반환하도록 안전 처리했습니다.
- **BMS 롱노트 틱 경계값 방어 (`mod/BmsConverter.Convert.cs`):** `Ticks`에서 비유한 `start`/`end`, `int` 범위를 벗어나는 `head`, 비유한/비양수 `meters` 값을 방어해 4/4(`1.0`)로 안전 폴백합니다.
- **판정바 오버플로 및 기록 상한 (`mod/PlayOverlay.cs`, `mod/PlayOverlay.JudgmentBar.cs`):** `RegisterHit`에서 `double` → `float` 변환 후 `!float.IsFinite(offsetMs)`를 걸러 `±Infinity` 표시를 차단하고, 표시 최대치(`MaxVisibleTicks = 32`)를 넘는 오래된 `s_history` 항목을 정리해 메모리 상한을 보장합니다.

### 검증
- Release 빌드(`-p:SkipDeploy=true`) 경고 0 / 오류 0.
- 오프라인 하네스(`tools/interop-harness`) 통과(종료 코드 `0`, `[PureLogic]` 실패 0건 — `SanitizeFileName`·비정상 `MeterChanges` 회귀 테스트 추가, 115 `[Guarded]` · 68 `[HarmonyPatch]` · 71 `[PatchArgs]` · 572 `[Layout]` · 684 `[Body]` · 45 `[OfflineOnly]` 실패 0개).
- 인게임 실기 실행은 이번 패치에서 수행하지 않았습니다(`HudMotion.cs`, 판정·싱크 공식 및 보호 구역 미변경).

## [1.13.1] - 2026-12-26

게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 수정
- **잠긴 저장 파일 `.bak` 임시 복구 덮어쓰기 방지 (`mod/JsonMapFile.cs`, `mod/OfflineMode.cs`, `mod/CustomSongs.cs`):** `song_ids.json`/`song_ownership.json`이 백신·동기화 도구에 일시 잠긴 상태에서 `.bak` 파일이 있을 때 `LoadResult.RecoveredFromBackupUnreadable`을 반환하도록 분리해, 잠금 해제 후 최신 본 파일을 과거 `.bak` 내용으로 덮어쓰지 않고 기존 대기/병합 경로로 보호합니다.
- **BMS/ChartTiming 경계값 방어 (`mod/ChartTiming.cs`, `mod/BmsConverter.cs`):** `MeterFraction`의 비유한·0 이하 비율 가드(`(4, 4)` 폴백), `SecondsBetween`의 음수 시작 위치 클램프, `#mmmcc:data`의 비영숫자 채널 무시, `#LNOBJ` 절단 후 전체 `0`(`00`/`000`) 무효화를 추가했습니다.
- **원자적 파일 쓰기 (`mod/CustomCharts.cs`):** 첫 노트 템플릿 `chart.json` 생성 및 `ChartDump` 저장을 `.tmp` 경유 `File.Move(overwrite: true)`로 전환하고 실패 시 임시 파일을 정리합니다.
- **정규식 문화권 일관성 (`mod/TextSanitizer.cs`, `mod/ModHealth.cs`):** 컴파일 정규식에 `RegexOptions.CultureInvariant`를 추가했습니다.
- **오버레이 평균 마커 핫패스 최적화 (`mod/PlayOverlay.cs`, `mod/PlayOverlay.JudgmentBar.cs`):** 최근 판정 평균 마커의 위치·투명도·밀집도가 변하지 않을 때는 매 프레임 `Place()` 및 색상 대입(IL2CPP 호출)을 건너뜁니다.
- **오토 플레이 노트 목록 가드 (`mod/PlayAssist.cs`):** `BuildEvents`에서 `player.NoteList` null/수집 여부를 확인하고 `EndTimeMicrosecond < TimeMicrosecond`인 손상 롱노트를 단노트로 처리합니다.

### 검증
- Release 빌드 경고 0 / 오류 0.
- 오프라인 하네스(`tools/interop-harness`) 통과(종료 코드 `0`, `[PureLogic]` 실패 0건 — `MeterFraction`·`SecondsBetween`·비영숫자 채널·`#LNOBJ`·`TextSanitizer`·`RecoveredFromBackupUnreadable` 회귀 테스트 추가).
- 인게임 실기 실행은 이번 패치에서 수행하지 않았습니다(`HudMotion.cs`, 판정·싱크 공식 및 보호 구역 미변경).

## [1.13.0] - 2026-12-26

게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 추가 · 개선
- **키뷰어 탭 강조 마이크로 인터랙션 (`mod/HudMotion.cs`, `mod/PlayOverlay.KeyViewer.cs`):** 키를 누른 첫 순간 `TapSteps`(10) 흰빛 강조로 더 선명하게 뜨고 `TapSeconds`(0.05초) 동안 홀드 단계(`KeySteps`=8)로 부드럽게 가라앉습니다. `StepWhileHeld`/`KeyMix` 확장은 5개 리듬게임 모드 공통 규격(네임스페이스 제외 해시 일치)이며, 탭 강조 구간에서도 테두리·글자가 눌린 상태를 유지하도록 `state >= HudMotion.KeySteps`로 보정했습니다.
- **최근 판정 평균 마커 밀집도 연동 (`mod/HudMotion.cs`, `mod/PlayOverlay.JudgmentBar.cs`):** `OffsetTrend.Tightness`(최근 오차 흔들림 기반 0..1)를 평균 마커(`s_trendMark`/`s_trendEdge`)의 선명도/불투명도에 은은하게 반영합니다. 판정 틱 위치와 판정 자체는 건드리지 않습니다.
- **곡 전환/초기화 정리 (`mod/PlayOverlay.cs`, `mod/PlayOverlay.KeyViewer.cs`):** `OffsetTrend.Reset()`, `SteadyGlow.Reset()`, `KeyGlow.Reset()`을 추가하고 `Reset()`·`DestroyRoot()`·레이아웃 재초기화 경로에서 명시적으로 비웁니다.

### 수정
- **BMS `#STOP` 지시어 필터링 (`mod/BmsConverter.cs`):** `#STOPCMD`/`#STOPMAX`/`#STOPMIN`/`#STOPVOL`/`#STOPPAN`/`#STOPINFO` 지시어를 3자리 `#STOPxxx` 슬롯 키로 오인하지 않도록 `#BPM`과 동일하게 제외했습니다.

### 검증
- Release 빌드(`-p:SkipDeploy=true`) 경고 0 / 오류 0.
- 오프라인 하네스(`tools/interop-harness`) 통과(종료 코드 `0`, `[PureLogic]` 실패 0건, 115 `[Guarded]` · 68 `[HarmonyPatch]` · 71 `[PatchArgs]` 실패 0개). `TapSteps`/`StepWhileHeld`/`KeyMix`/`OffsetTrend.Tightness`/`Reset` 및 `#STOP` 지시어 회귀 테스트 추가.
- 인게임 실기 실행은 이번 패치에서 수행하지 않았습니다(판정·싱크 공식 및 보호 구역 미변경).

## [1.12.0] - 2026-12-25

게임 빌드는 그대로 `27621406`입니다.

### 추가
- **정확한 판정이 이어질 때의 빛:** PERFECT HIGH가 이어질수록 판정바의 0ms 기준선 뒤가 은은하게 밝아집니다. 24개쯤 이어지면 가장 밝고, 빗나간 판정이 나면 바로 줄며, 1.5초 동안 판정이 없으면 서서히 사라집니다. 번쩍이지 않고, 기준선·판정 틱의 위치와 판정 자체는 그대로입니다. 판정바를 끄면 함께 꺼집니다.

### 검증
- 오프라인 하네스 통과(실패 0개). 무인 게임 점검 `PASS`: 커스텀 곡 두 번·공식 곡 한 번, 훅 묶음 68개 정상. PERFECT HIGH가 이어질 때 빛이 켜지고 다음 곡에서 꺼진 상태로 시작하는 것을 화면으로 확인했습니다.

## [1.11.0] - 2026-12-25

게임 빌드는 그대로 `27621406`입니다.

### 추가
- **최근 판정 평균 표시:** 판정바 바깥쪽 가장자리의 작은 흰 표시가 최근 판정이 빠른 쪽인지 늦은 쪽인지를 부드럽게 따라갑니다. 판정이 4개 쌓이면 나타나고, 1.5초 동안 판정이 없으면 서서히 사라집니다. 어두운 테두리가 있어 밝은 배경에서도 보입니다. 판정 틱의 위치와 판정 자체는 그대로이고, 판정바를 끄면 함께 꺼집니다.

### 검증
- Release 빌드 경고 0 / 오류 0, 오프라인 하네스 전체 통과(종료 코드 `0`).
- 시각을 아는 무작위 차트 430곡에서 2ms를 넘는 차이 없음, 실제 채보 44곡은 v1.10.0과 결과가 같음, 19만 노트 채보를 0.6초에 변환.
- **게임에서 확인:** `tools\smoke.ps1` 통과. 커스텀 곡 두 번과 공식 곡 한 번을 자동 연주했고 변속·변박·정지 시각이 맞았습니다. 화면 갈무리로 평균 표시를 확인했습니다. 손으로 친 판정은 확인하지 않았습니다.

## [1.10.1] - 2026-12-24

10회차 풀코스 감사·최적화 패치 릴리스입니다. 게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 수정
- **BMS 극단값 방어 (`mod/BmsConverter.cs`, `mod/BmsConverter.Convert.cs`):**
  - `#STOPxx` / `#STOPxxx` 상한(`1,920,000` = 4/4 기준 10,000마디)을 추가해 비정상 초장시간 정지가 `bpms`에 `0`/`NaN`/초저속 BPM을 주입하지 않도록 차단하고, 초과 시 경고 로그를 남깁니다.
  - `#mmm02` 마디 배율에 상·하한(`1/1024 ~ 1024`)을 추가해 극단 배율 입력을 경고와 함께 4/4로 폴백합니다.
  - `03`/`08` 변속 처리에 `double.IsFinite` 가드를 보강했습니다.
- **타이밍 계산 방어 (`mod/ChartTiming.cs`):**
  - `TryReadBar`가 비유한 또는 `1/1024 ~ 1024` 범위 밖의 마디 배율(예: 손으로 고친 JSON의 `numerator: 1e308`)을 제거하도록 보강했습니다.
  - `AddStop`이 비정상 입력(`seconds <= 0`, `seconds > 86400` 24시간 상한, 비유한 `bpm`/`seconds`/`measureLength`) 및 `[MinBpm, MaxBpm]` 범위를 벗어난 계산 결과를 `bpms`에 쓰지 않고 `false`를 반환하도록 보강했습니다.
- **오버레이 텍스처 정리 (`mod/PlayOverlay.cs`, `mod/PlayOverlay.KeyViewer.cs`):**
  - `DestroyShapeSprites()` 헬퍼를 분리해 `DestroyRoot()` 호출 시 `HideFlags.HideAndDontSave` 모양 스프라이트/텍스처 캐시(`s_shapeSprites`)도 함께 해제하도록 보강했습니다.

### 테스트 · 검증
- `dotnet build mod/PLATiNALAB.Mod.csproj -c Release --no-restore -p:SkipDeploy=true` 경고 0 / 오류 0 확인 (설치본 게임 폴더 무훼손).
- `PLATINALAB_MOD`로 빌드 산출물 DLL을 지정한 오프라인 하네스(`tools/interop-harness`)에 극단값 방어 회귀 테스트 추가 및 전체 통과(종료 코드 `0`).
- **인게임 실행은 하지 않았습니다.** (기존 판정·싱크·타이밍 공식 및 실기 검증 로직은 건드리지 않았습니다.)

## [1.10.0] - 2026-12-24

게임 빌드는 그대로 `27621406`입니다.

### 추가
- **판정바 반응:** 판정이 난 순간 새 틱과 글자가 밝게 보였다가 0.12초 만에 제 색으로 돌아옵니다. 틱의 위치(오차)는 그대로입니다.
- **키뷰어 반응:** 누르면 바로 켜지고, 떼면 바로 어두워진 뒤 남은 빛이 0.12초 동안 빠집니다.

### 수정
- **3자리 `#STOP001` 정의:** 정지를 3자리로 정의한 BMS에서 정지가 통째로 빠져 그 뒤 노트가 음악보다 빨라지던 문제를 고쳤습니다. 2자리 정의를 쓰는 차트의 결과는 그대로입니다.

### 빌드
- `-p:SkipDeploy=true`로 빌드하면 게임 폴더의 `Mods`에 복사하지 않습니다(검증 빌드용).

### 테스트 · 검증
- Release 빌드 경고 0 / 오류 0, 오프라인 하네스 실패 0건.
- 시각을 아는 무작위 BMS 400곡에서 기준 계산과 차이 0.01ms 미만, 실제 차트 29곡은 v1.9.0과 결과가 같음. 깨진 차트 900곡에서 예외·멈춤 없음.
- 게임(`27621406`, MelonLoader 0.7.3)에서 `tools/smoke.ps1` 통과: 커스텀 곡 두 번과 공식 곡 한 번, 훅 묶음 68개 정상. 화면 갈무리로 판정바와 키뷰어의 불빛을 확인했습니다. 직접 친 판정은 확인하지 않았습니다.

## [1.9.0] - 2026-12-24

BMS 변박·정지 지원과, 새 빌드에서 실제로 게임을 돌려 보며 찾은 결함 두 가지의 수정입니다. 게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 추가
- **BMS 박자 변경(`#mmm02`)과 정지(`#STOPxx` + `09` 채널)를 지원합니다.** 예전에는 무시하고 4/4로 변환해서, 하나라도 있으면 그 뒤 노트가 음악과 통째로 어긋났습니다.
  - 박자 변경은 게임 차트의 `bars`로 옮깁니다. 게임도 적힌 그 마디에만 적용하고 다음 마디는 4/4로 돌아가므로 BMS와 뜻이 같습니다(`PatternParser` 본문으로 확인).
  - 게임 형식에는 정지 칸이 없어서, 정지 자리 바로 뒤에 아주 느린 BPM의 짧은 구간을 넣습니다. 노트 화면도 그동안 멈춰 보입니다.
  - 곡 끝 연장(`endPosition`)과 구간 막대도 변박·정지를 반영합니다.
- **무인 실기 점검 (`tools\smoke.ps1`):** 게임을 켜서 타이틀 → 선곡 → 커스텀 곡 → 결과 → 다시 하기 → 공식 곡까지 스스로 돌고 `PASS`/`FAIL`을 남깁니다(약 2분 30초). 창은 맨 뒤에 두고 소리와 입력을 잠그므로 그동안 PC를 써도 됩니다. 오프라인 모드로만 돌아 서버에는 아무것도 보내지 않습니다. 설정 `SmokeTest`(기본 0)는 스크립트가 켰다가 되돌립니다.

### 수정
- **오프라인 모드에서 선곡 화면의 미리듣기가 나오지 않던 문제:** 서버에서 받는 행사 자료가 없으면 선곡 화면의 알림판이 예외를 내고, 그 뒤의 화면 준비(커튼 걷기, 화면 보임 신호, 미리듣기 허용)가 통째로 건너뛰어졌습니다. 자료가 없을 때는 알림판을 숨깁니다(`PersonalAgendaToastBoard.Init`). v1.8.0에서 "멈추지는 않는 흠"이라고 적었던 `NullReferenceException`이 이것이었습니다.
- **다시 하기 뒤 가끔 음악만 나오지 않던 문제 (게임 원본 결함):** 결과 화면에서 다시 하기를 누르면 게임이 결과 음악을 두 번 해제하는데, 두 번째 해제가 그 사이 같은 자리에 새로 잡힌 다른 소리를 꺼 버립니다. 이미 해제한 음원의 해제는 건너뜁니다(`SoundData.Dispose`). 시험 음원을 그 자리에 심어 두고 두 번째 해제 순간 꺼지는 것을 확인했습니다.
- 손으로 고친 JSON 차트의 `bpms`·`bars`에 음수 위치나 0 이하 값이 있으면 게임이 차트를 읽다가 멈추므로 그 항목만 빼고 경고를 남깁니다.

### 테스트 · 검증
- Release 빌드 경고 0 / 오류 0, 오프라인 하네스 실패 0건(`[Guarded]` 115개, `[HarmonyPatch]` 68개).
- 변속·변박·정지를 섞은 무작위 BMS 400개를, 게임의 박자 계산을 본문 그대로 옮긴 시계와 대조했습니다: 노트 시각 차이 최대 0.23ms.
- 실제 게임(Build `27621406`)에서 무인 점검 통과: 시험 차트의 노트·롱노트 틱 28개를 게임이 계산한 시각이 기대와 같음(1ms 안), 커스텀 곡·다시 하기·공식 곡의 음악·영상·판정·결과 화면. 다시 하기 뒤 음악 끊김은 조사하는 동안 약 36번에 1번꼴로만 났습니다. 최종 코드에서는 두 번째 해제를 막는 로그와 음악 재생을 확인했고, 재발이 없음을 횟수로 증명한 것은 아닙니다.
- 확인하지 못했습니다: 온라인 공식 곡의 결과 전송, 사람 손으로 친 판정.

## [1.8.1] - 2026-12-23

풀코스 5회차(배치 B) 패치 릴리스입니다. 게임 빌드는 그대로 `27621406` (`GameAssembly.dll` 110,165,504바이트)입니다.

### 수정
- **`mod/SteamBypassPatches.cs` (`SetDbVoiceSetDirect`):** `db`·`UserCurrentCharacter`·`UserCharacterSelectedVoiceSetId`·`VoiceSetManager.Instance`에 `is null || WasCollected` 생존 가드를 추가해 일시적 null로 인해 `DbVoiceSetHook`이 영구 비활성화되는 것을 방지했습니다.
- **`mod/UpdateResilience.cs` (`FindBackingUncached`):** 쓰기 대상 필드 필터에 `field.IsLiteral` 제외 가드를 추가했습니다(`IsInitOnly || IsLiteral`).

### 테스트 · 검증
- Release 빌드 경고 0 / 오류 0, 오프라인 하네스 실패 0건(`[Guarded]` 97개, `[HarmonyPatch]` 66개). **인게임 실행은 하지 않았습니다.**

## [1.8.0] - 2026-12-23

2026-12-23에 배포된 게임 업데이트(Build `27621406`)에 맞춘 릴리스입니다. **이 버전부터 새 빌드 전용이며 옛 빌드(`26909943`)에서는 동작하지 않습니다.**

### 바뀐 점 (사용자에게 보이는 것)
- **오토 플레이가 커스텀 곡과 오프라인 모드에서만 동작합니다.** 게임이 자체 오토 플레이(점수를 남기지 않는 모드)를 없애서 모드가 노트 시각에 맞춰 입력을 넣는 방식으로 다시 만들었습니다. 게임에는 평범한 연주로 보이므로, 서버 랭킹에 가짜 기록이 올라가지 않도록 온라인 공식 곡에서는 켜지지 않습니다.
- **구간별 성적:** 새 결과 화면의 구간 5칸이 커스텀 곡에서도 채워집니다. BMS는 곡을 다섯으로 나눈 `NOTES` 구간이 되고, JSON 차트의 `sections`는 적힌 이름을 살려 다섯 개까지 나눕니다.

### 게임 업데이트 대응
- 커스텀 곡 주입을 게임이 곡 색인을 만들기 직전(`PatternRepository.BuildPatterns`) 한 곳으로 옮겼습니다. 곡 목록·배너·카테고리 캐시·잠금 판정을 각각 훅하던 코드를 없앴습니다.
- 보유·잠금 처리를 `SongService.ApplyUserSongs`로 옮겼습니다. 미보유 DLC는 여전히 열지 않습니다.
- 커버 표시(`CoverManager.Display`), 카테고리(`SongListCategoryDataManager.CreateCaches`), 차트 해석·판정·결과 타입의 새 위치에 맞췄습니다.
- 새 빌드에서 필요 없어진 클리어 연출 보류(`PatternPlayer.DetermineRunning`)와 섹션 초기화 우회(`SectionController`)를 뺐습니다.

### 이식하면서 고친 것 (실기에서 발견)
- 커스텀 곡이 끝나면 결과 화면이 검게 멈추던 문제: 결과 화면이 읽는 구간 표(`SectionCache`)에 커스텀 패턴을 넣습니다.
- 같은 커스텀 곡을 두 번째로 플레이하면 곡 소개 화면에서 멈추던 문제: 새 빌드의 차트 스트림은 암호화돼 있어 끝까지 읽지 않으면 닫을 때 예외가 납니다. 교체할 때도 원본을 끝까지 읽습니다.
- `OfflineMode=1`에서 곡 소개 화면이나 결과 화면이 멈추던 문제: 새 빌드는 캐릭터·기기 스킨·노트 스킨·음성 세트가 비어 있으면 화면 준비를 끝내지 못합니다. 오프라인 프로필을 기본 항목으로 채웁니다(해금 상태는 바꾸지 않습니다).

### 테스트 · 검증
- 빌드 경고 0·오류 0, 오프라인 하네스 실패 0건(`[Guarded]` 97개, `[HarmonyPatch]` 66개). 구간 나누기와 BPM 변속 시간 계산 회귀 테스트를 추가했습니다.
- 실제 게임(Build `27621406`)에서 확인했습니다: 부팅, 선곡 화면(커버·제목·구간 막대·`CUSTOM` 탭·미보유 DLC 잠김), BMS 곡과 JSON 차트의 처음부터 결과 화면까지, 롱노트·피치 노트 오토 플레이(오차 0ms), 일시정지·이어하기·다시 시작, 같은 곡 두 번 연속 플레이, 온라인 공식 곡 시작(오토 플레이가 꺼진 채 원본 차트로 진행), `OfflineMode=1` 부팅과 공식·커스텀 곡의 결과 화면까지, `AllPerfect=1`(입력 없이 전부 PERFECT HIGH).
- 확인하지 못했습니다: 온라인 공식 곡의 결과 전송(테스트 기록을 서버에 남기지 않으려고 중간에 나왔습니다), 사람 손으로 친 판정 체감.

## [1.7.4] - 2026-12-23

128차 감사(풀코스 5회차) 패치 릴리스입니다. 게임 빌드는 그대로 `26909943`입니다.

### 수정
- **BMS 노트 폭 (`BmsConverter.Parse`):** `#WAVPAN` 줄이 있으면 "PAN"을 3자리 키음 이름으로 세어 노트 줄을 세 글자씩 잘라 읽던 문제를 고쳤습니다(`#WAVCMD`·`#WAVVOL`은 36차에서 이미 제외). 다른 모드의 파서와 대조하다 찾았습니다.
- 헤더 이름 비교 2곳(`WAV`·`BPM`)을 로캘과 무관한 `StringComparison.Ordinal`로 고정했습니다.

### 테스트 · 검증
- 오프라인 하네스 `PureLogicTests`의 지시어 회귀 테스트에 `#WAVPAN`을 추가했고 하네스 전체가 실패 0건입니다. **인게임 실행은 하지 않았습니다.**

## [1.7.3] - 2026-12-21

127차 감사(풀코스 5회차) 패치 릴리스입니다. 게임 빌드는 그대로 `26909943` (`GameAssembly.dll` 107,589,120바이트)입니다.

### 안정성 · 정확성 (1회차)
- **UTF-8 BOM JSON 파싱 방어:** `JsonMapFile.StripUtf8Bom`(제로 할당 `ReadOnlySpan<byte>` 헬퍼)을 추가하고 `JsonMapFile.TryReadCore`(스트림 앞 3바이트 BOM 건너뛰기), `CustomSongs.MakeFirstNoteChart`, `CustomSongs.PrepareChart`, `CustomCharts.Process`(기반 차트 파싱)에 적용했습니다. 메모장 등으로 UTF-8 BOM(`EF BB BF`)이 붙어 저장된 `song_ids.json`/`song_ownership.json`/`chart.json`이 손상 파일로 오판되지 않습니다.
- `CustomSongs.PrepareChart`에서 루트가 JSON 객체가 아닐 때(`[]`, `null` 등) 명확한 `JsonException`으로 기존 템플릿 폴백 경로를 타도록 정리했습니다.
- `CustomSongs.Inject`의 기반 패턴 탐색 루프에 `p is null || p.WasCollected` 가드를 추가했습니다(123차 중복 주입 검사 루프와 일관).
- `CustomMedia.CreateAudioClip` 및 `SongCategoryResourceCollection_GetDataSet_Patch.Create`/`CreateFallback`에서 `ScriptableObject.CreateInstance` 반환값을 `.Cast<T>()` 전에 null/`WasCollected` 검사합니다.
- `OfflineSession.BuildLocalRecord`의 리플렉션 생성자 폴백에 `!record.WasCollected` 가드를 추가했습니다.

### 성능 · 할당 최적화 (3회차)
- `OfflineSession.SendGameEnd`가 `BuildLocalRecord`에서 이미 계산한 `finalScore`를 `out int`로 재사용해, 로그 출력을 위한 중복 `FinalScore(request)` IL2CPP 프로퍼티 조회를 제거했습니다.

### 테스트 · 검증 (4회차)
- 오프라인 하네스 `PureLogicTests`에 `JsonMapFile.StripUtf8Bom`, UTF-8 BOM `JsonMapFile.TryRead`, `JsonNode.Parse(StripUtf8Bom)` 회귀 테스트를 추가했습니다.

## [1.7.2] - 2026-12-18

126차 감사(풀코스) 패치 릴리스입니다. 게임 빌드는 그대로 `26909943` (`GameAssembly.dll` 107,589,120바이트)입니다.

### 안정성 · 업데이트 내성 (126차 감사)
- `BGAPlayer_SetClip_Patch.Postfix`의 `CustomSongs.Current?.Song.VideoPath` 조회를 `CustomSongs.Current?.Song?.VideoPath`로 통일해(120차 `MusicPath` 가드와 일관) `Song`이 null인 경우의 방어를 강화했습니다.
- `src_dummy` 주요 타깃(`SongInfo`, `PatternInfo`, `InGameSurface`, `ErrorDialogCollection`, `PatternParser`, `LoginOutcome`, `UserProfile`, `GameEndResult`, `EndGameResponse`, `Mastery`, `BGAPlayer`, `RewardManager`, `Constants`, `LoginProcedure`) 전수 대조 결과, 모든 Harmony 패치 타깃·리플렉션 폴백·`[Guarded]`·`[OfflineOnly]` 게이트가 일치함을 확인했습니다. (`GameEndResult.Judge`는 값 형식 `JudgeSummary`이므로 null/GC 대상 아님을 확인.)

## [1.7.1] - 2026-12-17

121~125차 감사(풀코스 5회 반복)를 묶은 패치 릴리스입니다. 게임 빌드는 그대로 `26909943`입니다.

### 안정성 · 문서 (121차 감사, 풀코스 1회차)
- `ModConfig.Text`(`OfflineNickname` 32자 제한)가 이모지 등 서로게이트 쌍 한가운데에서 자르면 반쪽 서로게이트가 닉네임에 남던 문제를 고쳤습니다.
- `CHANGELOG.md` `[1.7.0]` 항목의 롤오버 사유 문구를 실제 규칙(패치 50 이상 롤오버, `1.7.0`은 소유자 지시에 따른 수동 마이너 업)과 맞췄고, 감사 이력 문서에 120~121차를 추가했습니다.
- 인수인계 ① 항목: 게임 버전 고정 여부(고정 안 함 — `.acf` `AutoUpdateBehavior=0`, 2026-12-17 실측)를 `AGENTS.md`와 `docs/handover/environment-and-paths.md`에 명시했습니다.

### BMS 변환 · 문서 (122차 감사, 풀코스 2회차)
- `#LNOBJ`가 같은 채널의 홀드(WAV 이름 `HoldStart`/`HoldEnd`, LNTYPE 1 `5x`/`6x`) 앞 단노트를 홀드 너머까지 늘려 노트가 겹치던 문제를 고쳤습니다. 이제 바로 앞 노트가 단노트일 때만 늘립니다.
- 앞선 단노트 없이 나온 `#LNOBJ` 끝도 `짝이 맞지 않는 롱노트 오브젝트` 경고 집계에 넣습니다.
- 하네스 회귀 테스트 `BmsLnObjAfterHold`를 추가했습니다.
- `README.md` info.txt 표에 기본 레벨 키 `level`(우선순위 포함)과 빠져 있던 별칭(`difficulties`, `按键`)을, `docs/chart_format.md`에 `#LNOBJ` 짝 규칙을 적었습니다.

### 커스텀 곡 주입 · 하네스 (123차 감사, 풀코스 3회차)
- `CustomSongs.Inject`의 "이미 주입됨" 판정이 첫 곡 첫 차트의 패턴 번호 하나만 찾던 문제를 고쳤습니다. 그 차트가 남는 난이도 키를 받지 못해(곡당 난이도가 게임 키보다 많을 때) 주입되지 않았으면, 게임이 커스텀 패턴을 담은 채 패턴 목록을 다시 만들 때 나머지 패턴이 한 번 더 들어갈 수 있었습니다. 이제 등록된 커스텀 패턴 번호 중 하나라도 있으면 주입된 것으로 봅니다.
- 오프라인 하네스에 `[Catalog]` 검사를 추가했습니다. 게임의 Addressables 카탈로그(`catalog.bin`)에 기반 패턴 파일명(`CustomSongs.BasePatternKey` = `FourLines_Easy`)이 있는지, 공식 리소스 키가 커스텀 곡 ID 모양(`hwa_` + 숫자)을 쓰지 않는지 확인합니다. 게임 업데이트로 기반 패턴 이름이 바뀌면 커스텀 곡이 통째로 빠지는데, 지금까지는 게임을 켜서 로그를 봐야만 알 수 있었습니다.

### 오프라인 모드 · 하네스 (124차 감사, 풀코스 4회차)
- `OfflineMode=1`의 `Application.Quit` 차단 경고가 항상 "2초 뒤 다시 종료를 누르세요"라고 안내했지만, 두 번 눌러 종료하는 규칙은 서버 오류 우회 직후에만 있어 부팅 중(로그인 완료 전, 최대 180초)에는 다시 눌러도 계속 막혔습니다. 이제 경고가 분기마다 실제로 종료할 수 있는 조건(로그인 완료 또는 남은 초 / 2초 뒤 다시 누르기)을 알려 줍니다.
- `LoginSurface.LoginSteam` 우회에서 `LoginOutcome`을 직접 생성·생성자 폴백 모두로 만들지 못하면 로그 없이 빈 결과를 넘기던 것을, 한 번 경고를 남기도록 했습니다.
- 오프라인 하네스에 `[Scene]` 검사를 추가했습니다. 프롤로그를 건너뛸 때 넘어가는 씬 이름(`MainMenu`, 이제 상수 `TitleDirector_LoadPrologueScene_Patch.MainMenuScene`)이 게임 빌드 씬 목록(`globalgamemanagers`)에 있는지 확인합니다. 이름이 바뀌면 타이틀에서 아무 씬으로도 넘어가지 않을 수 있습니다.

### 하네스 · 배포 (125차 감사, 풀코스 5회차)
- 하네스 `[Offline]`이 오프라인 전용 패치(`[OfflineOnly]`)의 Prefix/Postfix에서 `Offline.Enabled`/`ShouldBlockQuit`를 IL 어디서든 한 번 부르기만 하면 통과시키던 것을, **첫 메서드 호출**이 게이트여야 통과하도록 좁혔습니다(규칙 문서는 처음부터 "첫 줄에서 확인"). 게이트 앞에서 우회 동작을 하는 회귀를 이제 잡습니다 — 일부러 게이트 앞에 호출을 넣어 실패를 확인했습니다. 지금 44개 클래스는 모두 통과합니다.
- 버전 `1.7.1` (패치 1, 롤오버 기준 50 미만).

## [1.7.0] - 2026-12-17

### 버전 · 배포
- `1.6.20` 이후 마이너 버전을 수동으로 올려(`1.7.0`) 재배포했습니다 (코드 변경 없음. 자동 롤오버 규칙은 패치 50 이상일 때만 적용).

## [1.6.20] - 2026-12-17

### 안정성 · 문서 (120차 감사)
- `PlayOverlay.JudgmentBar.LoadRanges`에서 `JudgmentTimingMap` null/수집 검사를 `StringBuilder`·배열 할당 전으로 앞당겨 불필요한 할당을 제거했습니다.
- `CustomMedia.GetClip`의 현재 재생 음원 경로 조회에 `Song?.MusicPath` null-조건부 가드를 보강했습니다.
- `PROGRESS.md`의 오프라인 검증 하네스 수치와 감사 차수/버전(`120차`, `v1.6.20`)을 최신 상태와 동기화했습니다.

## [1.6.19] - 2026-12-16

### 문서 · 정리 (119차 감사)
- `AGENTS.md`, `docs/handover/build-and-release.md`, `docs/handover/environment-and-paths.md`에 패치 50 이상 마이너 버전 롤오버 규칙 및 100~119차 감사 이력을 반영했습니다.
- `docs/hooks.md`(분할 파일 경로 최신화), `docs/chart_format.md`(3자리 확장 BPM 채널 `08` 판별 규칙), `docs/update_resilience_audit.md`(100~119차 요약표)를 최신 코드와 동기화했습니다.

## [1.6.18] - 2026-12-16

### 테스트 · 검증 (118차 감사)
- 오프라인 하네스(`PureLogicTests`·`Program.ModChecks`)에 `EncodingHelper`·`JsonMapFile`·`SongOwnershipStore`·`InteropNames`의 빈 입력/null 가드 회귀 테스트와 `HookGuard.IsBindingFailure(null)` 검증을 추가했습니다.

## [1.6.17] - 2026-12-16

### 배포 도구 · 안정성 (117차 감사)
- `tools/release.ps1`에 `major.minor.patch` 형식 검증 및 패치 버전 50 이상 시 마이너 버전 롤오버(`X.(Y+1).0`) 안내·차단 가드를 추가했습니다.
- `Core.OnApplicationQuit`에서 종료 직전 `PlayOverlay.InPlay`를 명시적으로 해제하도록 정리했습니다.

## [1.6.16] - 2026-12-16

### 성능 · 안정성 (116차 감사)
- `MediaDuration.Cached`의 `ConcurrentDictionary.Count` 버킷 락을 `Volatile.Read`/`Interlocked` 카운터로 전환했습니다.
- `InteropNames.ReasonSelf`의 중첩 타입 이름 검사를 `ReadOnlySpan<char>`로 전환해 부분 문자열 할당을 제거하고, `SafeGetTypes`에 `asm == null` 가드를 추가했습니다.
- `EncodingHelper.TryReadAllLines`·`DetectCodePage`와 `JsonMapFile.TryReadCore`에 빈 경로/빈 바이트 배열 가드를 보강했습니다.

## [1.6.15] - 2026-12-16

### 성능 · 안정성 (115차 감사)
- `ModHealth.LogBuildId`의 `buildid` 정규식을 사전 컴파일하고, `ReportPlay`의 `List<string>` 할당을 공식 곡 조기 반환 이후로 지연시켰으며 `Mark`에 빈 훅 이름 가드를 추가했습니다.
- `SafePatcher`의 실패 타입 기록에 `type.FullName ?? type.Name` 폴백을 두고, `DiagnosticPatches.LogCustomCategory`에 `cache is null` 가드를 보강했습니다.

## [1.6.14] - 2026-12-16

### 성능 · 안정성 (114차 감사)
- `UpdateResilience`의 프로퍼티·백킹 캐시 상한 검사에서 `ConcurrentDictionary.Count` 버킷 락을 `Volatile.Read`/`Interlocked` 카운터로 전환하고, `WrapAction`에 `original.WasCollected` 가드를 추가했습니다.
- `HookGuard.Disabled`에 비활성 훅이 없을 때 `Array.Empty<string>()` 무할당 빠른 경로를 추가하고, `IsBindingFailure`/`FailCore`에 null 예외 방어를 보강했습니다.
- `NativeField.Disable`에 빈 사유 문자열 폴백을 추가했습니다.

## [1.6.13] - 2026-12-16

### 성능 · 안정성 (113차 감사)
- `ModConfig.FilePath`를 `static readonly` 필드로 캐싱하고, `ModConfig.WarnOnce`의 `ContainsKey` + `ConcurrentDictionary.Count` 버킷 락을 `Volatile.Read`/`Interlocked` 락프리 카운터로 전환했습니다.
- `PlayAssist.ForcePerfect` 진입부에 `is null || WasCollected` 가드를 추가했습니다.

## [1.6.12] - 2026-12-16

### 안정성 · 정리 (112차 감사)
- `PlayOverlay.JudgmentBar`의 `LoadRanges`에서 `JudgmentTimingMap`과 튜플에 `is null || WasCollected` 가드를 적용했습니다.
- `PlayOverlay.KeyViewer`의 `ShapeSprite`에서 `Sprite.Create` 실패 시 생성된 `Texture2D`를 즉시 해제해 누수를 방지하고, 분할 후 남은 미사용 `using` 지시문을 정리했습니다.

## [1.6.11] - 2026-12-16

### 성능 · 안정성 (111차 감사)
- `PlayOverlay.WarnOnce`의 `ContainsKey` + `ConcurrentDictionary.Count` 버킷 락을 `Volatile.Read`/`Interlocked` 락프리 카운터와 단일 `TryAdd`로 개선했습니다.
- `PlayOverlay`의 `Group`·`NewImage`·`NewText`에서 `Vector2.zero`/`one` IL2CPP 호출을 `Vec2`로 대체하고, `DestroyRoot` 및 TMP 폰트 탐색 경로에 `is null || WasCollected` 가드를 보강했습니다.

## [1.6.10] - 2026-12-16

### 성능 · 안정성 (110차 감사)
- `AddressableKeyRedirect.Prefix`의 리다이렉트 로그 중복 방지 경로에서 `lock`을 제거하고 `ConcurrentDictionary` + `Volatile.Read`/`Interlocked` 락프리 카운터로 전환했습니다.
- `CurtainBypassPatches`의 `SectionController.Initialize` 패치에 `patternInfo.WasCollected` 가드를 추가했습니다.

## [1.6.9] - 2026-12-16

### 안정성 · 정리 (109차 감사)
- `SteamBypassPatches.GameFlow`의 `EnsureRewardMapDirect`에 `_newRewardMap` `WasCollected` 가드를 보강하고, `TutorialLauncher.Enter` 로그를 `Offline.LogOnce` 규칙으로 통일했습니다.
- 파일 분할 후 남은 미사용 `using` 지시문을 정리했습니다.

## [1.6.8] - 2026-12-16

### 안정성 · 정리 (108차 감사)
- `SteamBypassPatches.Endpoints`의 `LoginOutcome` 동적 생성자 폴백과 `SetProfileFieldsDirect`에 `WasCollected` 가드를 보강하고, 분할 후 남은 미사용 `using` 지시문을 정리했습니다.

## [1.6.7] - 2026-12-16

### 안정성 · 정리 (107차 감사)
- `SteamBypassPatches`의 `RuntimeDatabase` 직접 설정 5개 메서드에서 반응형 프로퍼티 중복 조회를 단일 조회 + `WasCollected` 가드로 개선하고, `SetReactiveValue` 폴백에도 `WasCollected` 조기 반환을 추가했습니다.
- 파일 분할 이후 남은 미사용 `using` 지시문을 정리했습니다.

## [1.6.6] - 2026-12-16

### 성능 · 안정성 (106차 감사)
- `Offline.WarnThrottled`의 `ConcurrentDictionary.Count` 버킷 락을 `Volatile.Read`/`Interlocked` 카운터와 단일 `TryAdd`로 전환했습니다.
- `SongOwnership.Prefix`·`Record`에 빈 곡 ID 조기 가드를 보강하고, `SongOwnershipStore.MergeMissing`이 빈 사전에 대해 락을 잡지 않도록 단락했습니다.

## [1.6.5] - 2026-12-16

### 안정성 (105차 감사)
- `OfflineSession`의 `SendGameEnd`·`EnsureSectionRecordsDirect`·`SetEmptyResponseArrays`·`FillSnapshot`에 `WasCollected` 가드를 보강했습니다.

## [1.6.4] - 2026-12-16

### 안정성 · 성능 (104차 감사)
- `SongCategoryResourceCollection.GetDataSet` 및 `Create` 경로의 기증 세트·배열·인스턴스에 `is null || WasCollected` 가드를 적용해 불필요한 Unity `==`/`!=` 인터롭 호출과 수거 객체 역참조를 제거했습니다.
- `CategoryCacheFactory.CreateAll`의 카테고리 순회에 `is not null && !WasCollected` 가드를 보강했습니다.

## [1.6.3] - 2026-12-16

### 안정성 (103차 감사)
- `CustomMedia.GetClip`·`GetCover`·`CreateAudioClip`·`SetClipData`에 빈 경로/바이트 및 `WasCollected` 가드를 추가하고, `Sprite.Create` 실패 시 생성된 `Texture2D`를 즉시 해제해 누수를 방지했습니다.
- `CustomMedia.Patches`의 `afterDispose` 래핑 경로에 `WasCollected` 가드를 추가하고 `BGAPlayer.SetClip`에 빈 경로 방어를 보강했습니다.

## [1.6.2] - 2026-12-16

### 성능 · 안정성 (102차 감사)
- `CustomChart.Key`를 지연 캐싱해 매 플레이/파싱마다 발생하는 키 문자열 할당을 제거하고, `CustomSong.FirstExisting`에 빈 폴더/이름 가드를 추가했습니다.
- `CustomSong.Load`의 초과 난이도 경고에서 LINQ `Skip(10)` 대신 `List.GetRange`를 사용하도록 정리했습니다.
- `CustomCharts.ReadAll`에 `WasCollected` 조기 반환 가드를 추가하고, `ToStream`에서 빈 바이트 배열일 때 불필요한 `Il2CppStructArray<byte>` 할당을 생략했습니다.

## [1.6.1] - 2026-12-16

### 성능 · 안정성 (101차 감사)
- `CustomSongs.ResolveSongIdFromPtr`의 `ConcurrentDictionary.Count` 버킷 락을 `Volatile.Read`/`Interlocked` 카운터로 대체하고, `SongIdMapPath`를 `static readonly` 필드로 캐싱했습니다.
- `CustomSongs.Injection`의 `ReadExistingCustomIdsDirect`·`CollectBasePatternsDirect`·`IsPreferredBaseSongDirect`·`ReadDifficultyKeysDirect`·`RegisterSongMetaDirect`·`PopulateSongMetaDirect`에 `is null || WasCollected` 가드를 보강했습니다.

## [1.6.0] - 2026-12-16

### 버그 수정 · 성능 (100차 감사, 마이너 버전 롤오버)
- `BmsConverter.Parse`의 3자리 `#BPMxxx` 채널 `08` 폭 판별(`ResolveBpmChannelWidth`)을 보강해, 6의 배수 길이이면서 첫 슬롯이 `"000"`인 변속 데이터(예: `#00108:000001`)가 2자리로 오판되는 버그를 수정했습니다.
- `BmsConverter.Parse`·`Convert`에서 LINQ(`.Max`/`.Any`/`.Concat`) 할당을 직접 루프로 대체했습니다.
- 오프라인 하네스(`PureLogicTests.BmsExtended`)에 선행 `"000"` 포함 3자리 BPM 채널 회귀 테스트를 추가했습니다.

## [1.5.70] - 2026-12-10

### 안정성 · 문서 (99차 감사)
- `CurtainBypassManager.DismissInternal`의 `FindObjectsOfType` 반환 배열에 `WasCollected` 가드를 추가해 수거된 배열 역참조를 방지했습니다.
- `JsonMapFile.Write`에 `map == null` 가드를 추가해 `"null"` JSON 파일이 기록되는 경우를 차단했습니다.
- `AGENTS.md` 및 `docs/update_resilience_audit.md`에 85~99차 감사 이력과 요약을 최신화했습니다.

## [1.5.69] - 2026-12-10

### 안정성 (98차 감사)
- `DiagnosticPatches.LogUpdatePostProcess` 및 `LogCustomCategory`에 `AbstractPreFilteredCache`·`RawData`·`PostProcessData`의 `WasCollected` 가드를 추가해 진단 모드(`DiagnosticLogs=1`)에서 수거된 캐시 객체 역참조를 방지했습니다.
- `ModHealth.DisableCustomSongs`에 빈 사유 문자열 폴백을 추가해 로그 가독성을 보강했습니다.

## [1.5.68] - 2026-12-10

### 안정성 · 성능 (97차 감사)
- `HookGuard`의 `IsDisabled`·`FailCore`에 빈 훅 이름 가드를 추가하고, 경고 중복 방지 카운터를 `Volatile.Read`/`Interlocked` 기반으로 전환해 `ConcurrentDictionary.Count` 버킷 락과 중복 `ContainsKey` 조회를 제거했습니다.
- `UpdateResilience.SafeSetFieldOrProperty`·`SafeGetFieldOrProperty`에 `Il2CppObjectBase.WasCollected` 조기 반환 가드를 추가해 수거된 객체에 대한 불필요한 리플렉션 호출을 차단했습니다.

## [1.5.67] - 2026-12-10

### 성능 (96차 감사)
- `TextSanitizer.NormalizeKey`에 단일 패스 빠른 경로를 추가해 이미 정규화된 설정/곡 정보 키에서는 `StringBuilder` 할당 없이 원본 문자열을 그대로 반환하도록 개선했습니다.
- `ModConfig.ColorOf`의 16진수 색상 파싱에서 `v[1..]` 부분 문자열 할당 대신 `v.AsSpan(1)`을 사용하도록 수정했습니다.

## [1.5.66] - 2026-12-10

### 안정성 · 성능 (95차 감사)
- `MediaDuration.ReadWav`의 폴백 `byteRate` 계산을 `ulong`으로 승격해 고샘플레이트 WAV 헤더에서 32비트 곱셈 오버플로를 방지했습니다.
- `MediaDuration.Cached`의 캐시 상한 정리 조건에서 중복 `ContainsKey` 조회를 제거했습니다.

## [1.5.65] - 2026-12-10

### 안정성 · 성능 (94차 감사)
- `PlayOverlay`의 `PatternPlayer.ProcessInputEvent`(`HandleInput`) 및 `BindKeys`에 `WasCollected` 가드를 추가해 수거된 플레이어/키 배열 역참조로 키뷰어 훅이 비활성화되는 문제를 방지했습니다.
- `UpdateKeyViewer`의 `Vector2.zero`/`Vector2.one` 인터롭 호출을 `Vec2`로 대체하고, `ClearShapeSpritesIfFull`의 `Destroy` 경로에 예외 방어를 추가했습니다.

## [1.5.64] - 2026-12-10

### 안정성 (93차 감사)
- `PlayAssist`의 `InGameSettingManager`·`ExtraScheme`·`JudgeResult` 접근 경로에 `WasCollected` 가드를 추가해 오토플레이 적용/복원 및 판정 수집 시 수거된 IL2CPP 객체 역참조를 방지했습니다.

## [1.5.63] - 2026-12-10

### 성능 · 안정성 (92차 감사)
- `Offline.LogOnce`의 `ConcurrentDictionary.Count` 버킷 락과 중복 `ContainsKey` 조회를 `Volatile.Read`/`Interlocked` 카운터와 단일 `TryAdd`로 대체하고, `LogOnce`·`WarnThrottled`에 빈 키 가드를 추가했습니다.
- `SongOwnership.FilePath`를 프로퍼티 매 호출 `Path.Combine` 할당에서 `static readonly` 필드로 전환했습니다.

## [1.5.62] - 2026-12-10

### 안정성 (91차 감사)
- `OfflineSession`의 `SendGameEnd`·`FinalScore`·`EnsureSectionRecords`·`ComputeAccuracy`·`ComputeMastery`에 `WasCollected` 가드를 추가해 수거된 결과/패턴 객체 역참조로 로컬 계산 훅이 영구 비활성화되는 문제를 방지했습니다.

## [1.5.61] - 2026-12-10

### 안정성 (90차 감사)
- `SteamBypassPatches`의 `LoginProcedure.TrySetupOfflineSession`·`UserSurface.SetProfileFields`·`RewardManager.EnsureRewardMap`·`TitleDirector.TryLoadNextScene` 경로에 `WasCollected` 가드를 추가해 오프라인 세션/보상/씬 전환 중 수거된 IL2CPP 객체 역참조를 방지했습니다.

## [1.5.60] - 2026-12-10

### 안정성 · 성능 (89차 감사)
- `AddressableKeyRedirect.Prefix`의 `key` 인자에 `is null || WasCollected` 가드를 적용해 인터롭 `op_Equality` 및 수거된 객체 역참조를 제거했습니다.
- `Il2CppClassPointerStore<string>.NativeClassPtr` 확인을 `il2cpp_object_get_class` 네이티브 호출 앞으로 옮겨 미초기화 상태에서 불필요한 P/Invoke를 생략하도록 개선했습니다.

## [1.5.59] - 2026-12-10

### 안정성 · 성능 (88차 감사)
- `CustomSongs`의 `OfDirect`·`TryReadCustomOrId`·`Inject` 경로에 `WasCollected` 가드를 추가해 네이티브 수거된 `PatternInfo`·`SongInfo`·`SongDataManager` 역참조로 인한 훅 비활성화를 방지했습니다.
- `CustomSongs.Scan`의 `idMap.Values.Max()` LINQ 호출을 직접 루프로 대체하고, `ResolveSongIdFromPtr` 캐시 정리 조건의 중복 `ContainsKey` 조회를 제거했습니다.

## [1.5.58] - 2026-12-10

### 안정성 · 성능 (87차 감사)
- `PatternPlayer.DetermineRunning` 및 `CategoryCacheFactory.CreateAll` 경로에 `WasCollected` 가드를 추가해 네이티브 수거된 `PatternPlayer`·`PatternInfo`·`PatternData`·`List` 역참조로 인한 훅 비활성화를 방지했습니다.
- `PatternInfo.GetPatternFileName` 패치의 로그 중복 방지 카운터를 `Volatile.Read`/`Interlocked` 기반으로 전환해 `ConcurrentDictionary.Count` 버킷 락 및 중복 조회를 제거했습니다.

## [1.5.57] - 2026-12-10

### 성능 · 안정성 (86차 감사)
- `SoundData.FromHEAudioClip` 핫패스에서 매 음원 호출마다 모든 버킷 락을 잡던 `ConcurrentDictionary.Count` 및 중복 `ContainsKey` 조회를 `Volatile.Read`/`Interlocked` 카운터와 단일 `TryAdd`로 대체했습니다.
- `BGAPlayer.SetClip`의 `Apply` 진입부에 `bga.WasCollected` 가드를 추가해 수거된 `BGAPlayer`로 인해 `BGAPlayer.GetVideoPlayerDirect` 훅이 영구 비활성화되는 문제를 방지했습니다.

## [1.5.56] - 2026-12-10

### 안정성 (85차 감사)
- `CustomCharts`의 `PatternPlayer`·`PatternInfo`·`Il2CppSystem.IO.Stream` 접근 및 `MemoryStream.Dispose()` 경로에 `is null || WasCollected` 가드를 추가해 수집된 IL2CPP 래퍼 역참조 예외를 방지했습니다.

## [1.5.55] - 2026-12-10

### 정리 · 문서 (84차 감사)
- `OfflineSession.BuildLocalRecord`에서 `EnsureSectionRecords`를 감싸던 중복 외부 `try/catch`를 제거해 내부 `HookGuard` 격리 경로와 일치시켰습니다.
- `AGENTS.md` 및 `docs/update_resilience_audit.md`에 70~84차 감사 이력과 요약을 최신화했습니다.

## [1.5.54] - 2026-12-10

### 성능 · 문서 (83차 감사)
- `CustomSongs.Load`의 `info.txt` 줄 다듬기에서 BOM이 없을 때 불필요한 중복 `.Trim()`을 제거하고, `lanes` 중복 확인의 `Enumerable.Contains(..., StringComparer)` LINQ 호출을 `ToUpperInvariant` 이후 `List<string>.Contains`로 교체했습니다.
- `docs/hooks.md`의 검증 기준 버전 표기를 최신 기준에 맞춰 갱신했습니다.

## [1.5.53] - 2026-12-10

### 성능 (82차 감사)
- `PlayOverlay`의 판정 대기 큐 `s_pending`을 `List<HitTick>`(`RemoveAt(0)` O(N))에서 `Queue<HitTick>(MaxPending)`(`Dequeue`/`TryDequeue` O(1))로 전환해 상한 도달 및 드레인 비용을 줄였습니다.

## [1.5.52] - 2026-12-10

### 성능 (81차 감사)
- `BmsConverter.Convert`와 `CustomSongs.Scan`의 로그 문자열 조합에 남아 있던 `OrderBy`/`Select` LINQ 호출을 `List.Sort` 및 `StringBuilder` 루프로 대체해 두 모듈의 LINQ 의존을 완전히 제거했습니다.

## [1.5.51] - 2026-12-10

### 안정성 · 성능 (80차 감사)
- `EncodingHelper.TryReadAllLines`의 UTF-8 폴백 경로에도 예외 방어를 추가해 디코딩 폴백 실패 시에도 호출부에 안전하게 `false`와 오류 메시지를 반환하도록 개선했습니다.
- `EncodingHelper.ReadLinesFromBytes`의 `List<string>` 초기 용량을 바이트 길이에 맞춰 산정(`8..4096`)해 대용량 BMS/차트 텍스트 로딩 시 재할당을 줄였습니다.

## [1.5.50] - 2026-12-10

### 안전성 · 성능 (79차 감사)
- `NativeStrings.Contains`/`StartsWith`에 `string.IsNullOrEmpty` 가드를 추가해 null 또는 빈 검색 문자열 전달 시 `NullReferenceException`이 발생하지 않도록 보강했습니다.
- `ModConfig.Load`의 줄 파싱에서 BOM(`\uFEFF`)이 없을 때 불필요하게 반복되던 `.Trim()` 호출을 제거했습니다.

## [1.5.49] - 2026-12-10

### 정리 · 안전성 (78차 감사)
- `UpdateResilience`의 `ConvertValue`와 `TryCast<T>`에 중복되어 있던 enum/`IConvertible` 변환 로직을 `TryConvertToUnderlying` 단일 헬퍼로 통합했습니다.
- `UpdateResilience`의 `s_propertyCache`/`s_backingCache`에 `MaxCacheEntries`(512개) 상한을 추가해 리플렉션 캐시의 무한 증가를 방지했습니다.

## [1.5.48] - 2026-12-10

### 성능 · 안전성 (77차 감사)
- `JsonMapFile.TryReadCore`가 `File.ReadAllText`로 전체 문자열을 만든 뒤 역직렬화하는 대신 `File.OpenRead` 스트림에서 직접 `JsonSerializer.Deserialize`하도록 개선해 중간 문자열 할당을 줄였습니다.
- `JsonMapFile.s_replaceWarned` 경고 기록 집합에 상한(128개)을 두어 무한 증가를 방지했습니다.

## [1.5.47] - 2026-12-10

### 안전성 (76차 감사)
- `CustomSongPatches`의 `SongCategoryResourceCollection.GetDataSet` Postfix에서 기증 세트 재시도(`retryDonor`)로 `s_dataSet`을 교체할 때 기존 `ScriptableObject`(`DontUnloadUnusedAsset`)를 `Destroy`하도록 보강해 리소스 누수를 방지했습니다.
- `CreateFallback`의 기증 세트 참조 시 `!donor.WasCollected` 생존 검사를 추가했습니다.

## [1.5.46] - 2026-12-10

### 안전성 (75차 감사)
- `PlayOverlay.ShapeSprite` 캐시 히트 시 `Sprite.texture`의 `WasCollected` 생존 여부까지 확인하고, 텍스처만 회수된 잔여 `Sprite` 껍데기는 즉시 `Destroy` 후 제거해 고아 오브젝트 잔류를 방지했습니다.

## [1.5.45] - 2026-12-10

### 안전성 (74차 감사)
- `CustomMedia.GetCover`의 빠른 캐시 히트(1초 stat 생략)와 스탬프 일치 캐시 히트 경로에도 `Sprite.texture`의 `WasCollected` 생존 검사를 `IsSpriteAlive` 헬퍼로 일괄 적용해, 텍스처만 회수된 스프라이트가 반환되는 문제를 차단했습니다.

## [1.5.44] - 2026-12-10

### 정리 · 안정성 (73차 감사)
- `CurtainBypassPatches`의 `AiringCurtainController`/`FadingCurtainController` 잔류 비활성화 및 `Leave` 처리 중복 루프를 공통 헬퍼(`DismissCurtainComponent`, `HandleLeaveComponent`)로 통합해 `WasCollected` 생존 검사·비활성화 로직이 일관되게 유지되도록 개선했습니다.

## [1.5.43] - 2026-12-10

### 성능 (72차 감사)
- `ModHealth.LogBuildId`가 `appmanifest_3430470.acf` 전체를 `File.ReadAllText`로 읽는 대신 `File.ReadLines`로 줄 단위 탐색해 `buildid`를 찾으면 즉시 종료하도록 개선했습니다.
- `ModHealth.CheckRequiredPatches`와 `AddressableKeyRedirect.Describe`의 파라미터 시그니처 문자열 조합에서 LINQ `Select` + `string.Join` 대신 `StringBuilder`를 사용하도록 변경했습니다.

## [1.5.42] - 2026-12-10

### 성능 (71차 감사)
- `OfflineSession.CreateRecord`와 `SteamBypassPatches.CreateOutcome`의 동적 생성자 폴백 정렬에서 LINQ `OrderByDescending`을 `Array.Sort`로 대체했습니다.
- `CustomCharts.HasCustomChartFiles`의 `Directory.EnumerateFiles(...).Any()` LINQ 호출을 열거자 `MoveNext()` 직접 확인으로 교체했습니다.

## [1.5.41] - 2026-12-10

### 성능 (70차 감사)
- `BmsConverter.FindFor`의 기본 폴백 `files.FirstOrDefault()`를 인덱스 직접 접근(`files.Count > 0 ? files[0] : null`)으로 교체해 불필요한 LINQ 열거자 호출을 제거했습니다.
- `CustomSongs`의 `info.txt` 난이도 파싱과 `s_songsByIdLengthDesc` 길이 내림차순 정렬에서 `Select`/`OrderByDescending`/`ToArray` LINQ 할당을 직접 루프와 `Array.Sort`로 대체했습니다.

## [1.5.40] - 2026-12-10

### 성능 · 안전성 (69차 감사)
- `BmsConverter.FindFor`의 BMS 파일 탐색에서 LINQ `Where`/`OrderBy`/`ToList`를 직접 루프와 `List.Sort`로 대체해 곡 스캔 시 할당을 줄였습니다.
- `CustomMedia.GetCoverSprite` 캐시 히트 시 `Sprite.texture`의 `WasCollected` 생존 여부까지 확인해 텍스처가 회수된 스프라이트 재사용을 방지했습니다.

## [1.5.39] - 2026-12-10

### 성능 (곡 스캔·난이도 배정 LINQ 제거, 68차 감사)
- `CustomSongs.Scan`의 폴더 필터·정렬과 난이도 키 배정 루프의 `Where`/`OrderBy`/`FirstOrDefault`/`ToList` LINQ 호출을 직접 루프 및 `List.Sort`로 대체해 할당을 줄였습니다.

## [1.5.38] - 2026-12-10

### 성능 (BMS 변환 할당 제거, 67차 감사)
- `BmsConverter.Convert`의 레인 채널 추출(`laneChannels` 필터·중복 제거·`DefaultChannelOrder` 매칭·4레인 절단)에서 불필요한 LINQ 체인과 리스트 복제를 `HashSet` + `List` 단일 패스 및 `RemoveRange`로 대체해 BMS 변환 시 할당을 줄였습니다.

## [1.5.37] - 2026-12-10

### 성능 (스프라이트 생성 최적화, 66차 감사)
- `CustomMedia.GetCoverSprite`와 `PlayOverlay.GetShapeSprite`의 `Sprite.Create`에 `SpriteMeshType.FullRect`를 지정해, 기본 `Tight` 모드로 알파 윤곽 메시를 생성하며 생기는 메인 스레드 부하를 제거했습니다.

## [1.5.36] - 2026-12-10

### 배포
- 릴리즈 노트 파일을 BOM 없는 UTF-8로 쓴다. Windows PowerShell 5.1의 `Set-Content -Encoding utf8`이 BOM을 붙여, GitHub 릴리즈 본문 첫 글자가 보이지 않는 U+FEFF가 되던 문제(v1.5.27~v1.5.35 본문에서 확인)를 고쳤다. 모드 DLL 동작 변화는 없다.

## [1.5.35] - 2026-12-10

### 수정
- BMS·info.txt 인코딩 자동 감지가 한국어·일본어·중국어 4종 모두 불가능한 바이트(예: Windows-1252로 저장한 `Café`)를 한국어(CP949)로 읽어 글자가 깨지던 것을, 그 경우 Windows-1252로 읽도록 바꿨다. 아시아권 파일 감지는 그대로다.

## [1.5.34] - 2026-12-10

### 안정성
- 매 프레임 도는 소유 기록 저장 점검(`SongOwnership.Tick`)이 예상 밖 예외를 던지면 MelonLoader가 프레임마다 같은 오류를 기록하던 것을, 단계별로 격리하고 5초 뒤 다시 시도하도록 바꿨다 (경고는 3회까지).
- 커스텀 곡 플레이 종료 점검(`ModHealth.ReportPlay`)이 음원·영상 파일 존재 확인(디스크 조회)을 락 안에서 하던 것을 락 밖으로 옮겨, 같은 락을 쓰는 오디오·로딩 스레드의 훅 호출 표시가 기다리지 않게 했다.

## [1.5.33] - 2026-12-10

### 수정 (기록 파일 보존)
- 게임 시작 때 `song_ownership.json`이 잠겨 있으면(백신 검사·OneDrive 같은 동기화 도구) 빈 기록으로 시작한 뒤, 온라인에서 선곡 화면을 넘기며 생긴 일부 기록으로 파일 전체를 덮어써 **이전 소유 기록이 사라지던** 문제. 잠겨서 못 읽은 파일은 덮어쓰지 않고, 5초마다 다시 읽어 이번 실행의 기록과 합친 뒤에만 저장한다 (오프라인 모드에서도 합쳐지는 즉시 보유 곡이 다시 열린다).
- 같은 상황의 `song_ids.json`은 이번 실행만 임시 곡 번호를 쓰고 파일을 그대로 둔다 (예전에는 새 번호로 덮어써 기존 커스텀 곡 번호가 바뀔 수 있었다).
- 손상(내용 깨짐)과 잠김(읽기 실패)을 구분한다: 손상은 기존처럼 `.corrupt` 보관 후 `.bak` 복구.

## [1.5.32] - 2026-12-10

### 수정 (오프라인 모드)
- `OfflineMode=1`에서 프롤로그를 건너뛰고 메인 메뉴로 직행하는 처리가 실패해도(게임 업데이트로 씬 전환 함수가 바뀐 경우 등) 원본을 막고 "완료"를 돌려줘, 타이틀 화면에서 어떤 씬으로도 넘어가지 않고 멈출 수 있던 문제. 직행을 실제로 요청했을 때만 프롤로그를 건너뛰고, 실패하면 원본 프롤로그를 실행한다.

## [1.5.31] - 2026-12-10

### 성능 (오버레이)
- 판정바·키뷰어 글꼴(TMP 폰트)을 끝내 찾지 못하는 환경에서, 씬 전체를 훑는 `FindObjectOfType`가 플레이 내내 3초마다 두 번씩 불려 주기적으로 프레임이 끊기던 문제. 실패할 때마다 다시 찾는 간격을 두 배로 늘린다 (3초 → 최대 60초, 찾으면 초기화).

### 수정 (판정바)
- 오차가 0.0ms(±0.05ms 미만)인 판정을 `+0.0 ms (FAST)`로 표시하던 것을 `0.0 ms (JUST)`로.

## [1.5.30] - 2026-12-10

### 수정 (커버 로딩 병목)
- 커버 이미지를 읽지 못하면(권한 없음, 이미지 편집기·동기화 도구가 파일을 잠금) 실패 목록에 남지 않아, 선곡 화면이 배너를 그릴 때마다 파일 조회·전체 읽기·경고 로그가 반복되던 문제. 읽기 실패도 1초 재시도 간격을 적용하고 경고는 한 번만 남긴다 (잠금이 풀리면 1초 안에 자동 복구).

## [1.5.29] - 2026-12-10

### 수정 (BMS 변환)
- BGA 레이어2(`0A`)·BGA 불투명도(`0B~0E`)·지뢰(`D1~E9`)·beatoraja `SC` 같은 채널의 값을 `#WAV` 번호로 해석하던 문제. 흔한 `#WAV01 music.ogg`와 `#BMP01`·대미지 `01`이 겹치면 BGM 시작 위치가 그 오브젝트로 당겨져 음악과 노트가 어긋났고, `PitchNote.wav` 번호와 겹치면 엉뚱한 피치 노트가 생겼다. 오디오 채널을 `01`·`1x~6x`로 한정한다.

## [1.5.28] - 2026-12-10

### 수정 (설정 파일)
- `config.txt` 키 안에 공백이 있으면(`Auto Play=1`, 전각 공백이 붙은 `OfflineMode　=1`) "알 수 없는 설정 키"로 무시되던 문제. `info.txt`와 같은 키 정규화(모든 공백 제거 + 소문자)를 쓴다.
- 줄 끝 주석 앞의 공백으로 반각 공백·탭만 인정해 `AutoPlay=1　# 켜기`(전각 공백)가 켜기/끄기로 해석되지 않던 문제.

### 로그·성능
- 선곡 화면에 들어갈 때마다 `카테고리 'custom' 추가`·`카테고리 목록` 두 줄(캐시마다 `GetType`·게터 호출)을 남기던 것을 실행당 첫 회와 `DiagnosticLogs=1`일 때만 남긴다.

### 문서·검증
- README에 `info.txt`·`config.txt` 키 공백 무시 규칙을 적었다. 줄 끝 주석 처리(`StripInlineComment`)를 `TextSanitizer`로 옮겨 하네스가 7건을 직접 검증한다 (52차에서 `ModConfig` 정적 초기화 때문에 못 넣던 테스트).

## [1.5.27] - 2026-12-10

### 수정 (곡 정보 파일)
- `info.txt` 키에 탭·전각 공백(U+3000)·NBSP·폭 없는 공백이 끼면(`곡　제목 : …`, `曲	名 = …`) 키를 인식하지 못해 제목·아티스트·난이도가 조용히 버려지던 문제. 키에서 모든 공백 문자를 지운 뒤 비교한다 (예전에는 반각 공백만).

### 검증
- 하네스 순수 로직 테스트에 감사 회귀 묶음(`TestAuditRegressions`)을 추가하고 키 정규화 5건을 넣었다.

## [1.5.26] - 2026-12-09

### 배포·문서
- `tools/release.ps1 -Publish`: 릴리즈를 만든 뒤 `gh release view`로 `PLATiNALAB.Mod.dll` 에셋이 있고 크기가 로컬 DLL과 같은지 확인한다 (잘린 업로드·다른 파일 업로드를 배포 직후 잡음).
- 46~55차 10회 연속 감사 정리: 인수인계 문서(`next-steps`)에 ISIL 덤프가 없어 보류한 조사(오류 팝업 → 종료 경로) 기록.

## [1.5.25] - 2026-12-09

### 수정 (차트 캐시)
- 여러 난이도가 같은 BMS나 `chart.json`을 함께 쓰면, 먼저 플레이한 난이도의 기반 차트(`bgms`·`bgaPosition` 차용)로 만든 변환 결과가 다른 난이도에도 재사용되던 문제. 변환 캐시 키에 게임 난이도를 넣는다.

## [1.5.24] - 2026-12-09

### 수정 (저장 로그)
- `File.Replace`를 지원하지 않는 볼륨(FAT32·네트워크 드라이브·일부 동기화 폴더)에서 `song_ownership.json`·`song_ids.json`을 저장할 때마다 같은 "교체 저장 불가" 경고가 반복되던 것을 경로마다 한 번만 남긴다.

## [1.5.23] - 2026-12-09

### 수정 (설정 파일)
- `config.txt`에서 `AutoPlay=1 # 켜기`처럼 값 뒤에 주석을 달면 켜기/끄기로 해석되지 않아 경고와 함께 기본값으로 떨어지던 문제. 공백 뒤의 `#`·`//` 줄 끝 주석을 뗀다 (`#`으로 시작하는 색 값은 그대로).
- 전각 `＝`(중국어·일본어 IME)도 키·값 구분자로 인식한다 (`info.txt`와 같은 기준).
- `OfflineNickname`의 특수 공백·따옴표를 `TextSanitizer`로 정규화한다.

## [1.5.22] - 2026-12-09

### 수정 (오프라인 모드)
- 오프라인에서는 API 호출이 계속 실패해 오류 팝업 우회가 몇 초마다 다시 기록되므로, "오류 우회 후 15초 종료 차단" 창이 끝없이 연장돼 메뉴의 게임 종료가 막힐 수 있던 문제. 차단된 뒤 1.5~15초 안에 다시 종료하면 사용자의 의도로 보고 허용한다. 차단 경고 문구도 "2초 뒤 다시 종료"로 안내.

## [1.5.21] - 2026-12-09

### 수정 (미디어 길이)
- 조각(fragmented) MP4는 `mvhd` 길이가 0/미정이라 영상 길이를 못 읽어 곡이 기반 곡 길이에서 끝날 수 있던 문제. `moov/mvex/mehd`의 `fragment_duration`(v0/v1)을 읽는다.
- `fmt` 청크의 byteRate를 0으로 적은 WAV를 샘플레이트 × blockAlign으로 계산한다.

### 하네스
- `[PureLogic]`에 조각 MP4(mehd 7.0초)·byteRate 0 WAV(2.0초) 회귀 테스트 추가.

## [1.5.20] - 2026-12-09

### 수정 (키뷰어)
- 키를 누른 채 Alt+Tab 등으로 창 포커스를 잃으면 뗌 이벤트가 들어오지 않아 키뷰어 칸이 다음 입력까지 눌린 채 남던 문제. 포커스를 잃으면 누름 상태를 지운다 (30프레임마다 확인).
- 키 입력마다 입력 스레드에서 `PatternPlayer.LineMode` 게터(IL2CPP 호출)를 부르던 것을, 같은 플레이어면 건너뛴다 (곡 시작마다 다시 확인).

## [1.5.19] - 2026-12-09

### 수정 (BMS 변환)
- 1P 채널(11~19)에 노트가 하나도 없고 2P 채널(21~29)에만 찍힌 BMS가 노트 0개로 조용히 변환되던 문제. 2P 순서(26, 21~25, 28, 29)로 레인을 잡고 경고한다 (`info.txt lanes`를 쓰면 그대로).
- `#PLAYLEVEL 12+`, `Lv.7`, `★5` 같은 표기가 레벨 1로 떨어지던 문제. 첫 숫자 덩어리를 레벨로 쓴다 (음수는 제외, 1~99로 고정).

### 하네스
- `[PureLogic]`에 `Bms2PFallback`(2P 전용 차트 4노트)·`BmsPlayLevel`(7개 표기) 회귀 테스트 추가.

## [1.5.18] - 2026-12-09

### 수정 (안정성 · 사용성)
- 커스텀 곡 주입: 패턴 목록만 새로 만들어지고 곡 목록은 그대로인 재구성에서 같은 커스텀 `SongInfo`가 두 번 추가돼 선곡 목록에 배너가 중복될 수 있던 문제. 이미 든 커스텀 곡 ID는 패턴만 다시 넣는다 (`CustomSongs.ReadExistingCustomIds`, HookGuard 격리).
- 차트 JSON이 깨졌을 때 깨진 바이트를 그대로 게임 파서에 넘겨 로딩이 실패하던 것을, 기반 차트의 첫 노트 템플릿으로 대체하고 오류 로그에 곡 ID를 남긴다.
- `hwa\` 아래 `.`으로 시작하는 폴더(`.git` 등)를 곡으로 등록하지 않는다.
- `info.txt` 난이도가 10개를 넘으면 11번째부터 조용히 사라지던 것을 경고로 알린다 (곡당 최대 10개).

## [1.5.17] - 2026-12-09

### 수정 (업데이트 내성 · 안정성)
- `SongCategoryResourceCollection.GetDataSet`: custom 카테고리 리소스 세트를 기증 세트(`all`) 없이 처음 만들면 그 실행 내내 배경·색이 빈 세트로 고정되던 문제. 기증 세트가 없었으면 2초 간격으로 최대 5회 다시 만든다.
- `OfflineSession.ComputeMastery`: `PatternInfo`가 없으면 게임 계산식이 NRE를 던져 결과마다 경고가 남던 것을 0으로 조용히 처리.
- `SongInfo.IsNewSongMarkTarget` 훅의 HookGuard 키 문자열 중복을 `const`로 통일 (규칙 6).

## [1.5.16] - 2026-12-05

### 수정 (업데이트 내성 · 유출 차단 · 파싱 안정성)
- `HookGuard`: `IsBindingFailure`가 `Unwrap` 이후 `FileLoadException`·`InvalidProgramException` 및 CLR 어셈블리 로드 실패 `FileNotFoundException`(일반 디스크 파일 제외)까지 바인딩 실패로 인식하도록 확장하고, `Precheck`에서 `FileNotFoundException` 발생 시 즉시 해당 훅을 비활성화하며 후속 `required: true` 보고 시 커스텀 곡 주입 차단을 놓치지 않도록 보강했다.
- `OfflineSession`: `InGameSurface.SendGameEnd` Prefix에서 `CustomSongs.IsCustom` 호출 직후에도 `PatternIndexHook` 비활성화 여부를 재확인해 첫 런타임 실패 순간에도 커스텀 곡 점수가 서버로 전송되지 않도록 차단하고, `PlayResult` 설정을 `CreateEndGameResponse` 내부로 이동해 `BuildLocalRecord`의 게임 멤버 결합을 줄였으며 `ComputeAccuracy`/`ComputeMastery`에 null 가드를 추가했다.
- `UpdateResilience`: `FindDeclaredProperty`를 분리해 `AmbiguousMatchException` 발생 시 선언 프로퍼티 직접 순회로 비인덱서 프로퍼티를 찾고 베이스 클래스 탐색을 이어가도록 수정했으며, `FindBackingUncached`에 선행 `_` 제거 및 `m_*` 후보를 추가했다.
- `CustomMedia`: `GetCover`의 `File.ReadAllBytes`를 `try/catch`로 감싸 일시적 I/O 실패 시 `HookGuard.Fail`·`s_failedCovers` 오염을 막고, `s_failedCovers`에 `CheckedAt` 1초 stat 스로틀을 적용했다. 또한 `SoundData.FromHEAudioClip` 미사용 `isLooping` 인자 제거·`WasCollected` 가드, `GetCoverSprite` `ById` 1회 조회 통합, `GetClip` 락 밖 경로 조회로 락 보유 중 디스크 `File.Exists`를 제거했다.
- `CustomSongs` & `CustomSongPatches`: `CustomSong.Load` BOM+공백 방어 및 전각 구분자(`：`, `＝`)·전각 쉼표(`，`, `、`) 지원, `ResolveSongIdFromPtr` null 가드, `PrepareChart` 빈 `custom` 가드·`baseChart` 파싱 격리, `ExtendToMediaLength` BPM 범위(`0.1~100000`)·`NaN`/`Infinity` 방어, `Create`/`CreateFallback` null 가드를 추가했다.
- `BmsConverter`: 건너뛴 `#IF` 내 `#RANDOM`·`#ENDRANDOM`이 바깥 분기 스택을 오염시키거나 pop하지 못하게 `randomDepth` 추적을 추가하고, `#ENDIF`/`#ELSEIF`/`#ELSE`에서 미종료 내부 `#RANDOM`을 자동 정리했다. 또한 비오디오 메타 채널(`03`/`04`/`06`/`07`/`08`/`09`)을 BGM 시작 탐색·노트 변환에서 제외해 유령 피치 노트/BGM 오인식을 막고, 3자리 `#WAV` 폭 차트에서도 2자리 `09`(STOP)를 파싱하며, `PositionAfterSeconds` 극단 BPM(`0.1~100000`·`IsFinite`)·`InvariantCulture`·BOM+선행 공백 방어를 보강했다.
- `TextSanitizer`: `\u200B`(제로 폭 공백) 정규화를 축약형·아포스트로피 공백 제거보다 먼저 실행하도록 수정해 `"don\u200B'\u200Bt"` → `"don't"`가 정상 교정되도록 고쳤다.
- `PlayOverlay` & `ModConfig` & `JsonMapFile` & `AddressableKeyRedirect` & `PlayAssist` & `OfflineMode` & `CurtainBypassPatches` & `SteamBypassPatches`: `PlayOverlay.s_warned`·`ModConfig.s_warned`를 `ConcurrentDictionary`로 스레드 안전화하고, `PlayOverlay.Reset()` UI 비활성화 쓰기 예외 보호·`RegisterHit` `NaN`/`Infinity` 차단·`EnsureFontApplied` 폰트 재확인·`Update` 예외 시 즉시 재검사·`ShapeSprite` 2048px 상한·`ModConfig` `#RGB`/`#RGBA` 주석 보완을 적용했다. 또한 `JsonMapFile.Write` 빈 경로 가드, `AddressableKeyRedirect.Prefix` `NativeClassPtr == IntPtr.Zero` 가드, `PlayAssist.RestoreAutoPlay`·`Offline.Init`·`SongOwnership` 원자 전환, `DetailViewerManager.SetSong`·`SectionController.Initialize` 미사용 패치 인자 제거, `SteamBypassPatches.SetReactiveValue` 인덱서/예외 보호 및 `Application.Quit` 로그 스로틀(`WarnThrottled`)을 적용했다.

### 성능 (할당 · 락 경합 · IL2CPP 호출 제거)
- `MediaDuration.ReadOgg`: 8KB·128KB 버퍼를 `ArrayPool<byte>.Shared`로 대여/반환해 Ogg 길이 계산당 LOH(128KB) 힙 할당을 제거하고, `(tail[i + 5] & 0xF8) != 0` 예약 비트 검사로 가짜 `OggS` 페이지 오판을 차단하며, `Cached`의 `.Count` 선검사를 `!ContainsKey` 이후로 이동했다.
- `SongOwnershipStore.Record` & `OfflineMode`: 온라인(`OfflineMode=0`) 선곡 스크롤 중 이미 기록된 곡에 대해 락 프리 빠른 경로를 적용해 `lock (_lock)` 경합을 제거하고, `Offline.SteamId64`를 `Init()`에서 1회 계산으로 전환했다.
- `PlayOverlay.FindFont`: `Time.time` 대신 `Environment.TickCount64` 3초 쿨다운을 사용하고 쿨다운 중 `TryGetDefaultFont()` IL2CPP 호출을 건너뛰도록 개선했다.

### 도구 · 검증 · 문서 완결
- `tools/interop-harness`: `VerifyTextSanitizer`(19건)·`PureLogicTests`(BMS 건너뛴 `#IF` 내 `#RANDOM`/BOM+공백/`Infinity`·극단 BPM/비오디오 채널 격리·3자리 `09` STOP/Ogg 예약 비트/`SongOwnershipStore` 락 프리 추가)·`VerifyPatchMethodParameters`(`Prefix`/`Finalizer` 반환 타입, `Prefix` `__result` `ref` 강제 및 `__state` 타입 일치)·`VerifyDiagnosticTargets`(핸들러 바인딩)·`VerifyNativeFields`(모드 전체 개수 대조)·`OfflineCheck`(`declaringType`·제네릭 컨텍스트)·`ReflectCheck`(`[GuardKey]` 보고 전용 0종 강제)·`VerifyModHelpers`(`HookGuard.IsBindingFailure`·`UpdateResilience` 단위 테스트)를 확장했다.
- `tools/release.ps1` & `.gitignore`: 검증 전용 실행 시 빈 `dist/` 디렉터리를 생성하지 않도록 수정하고, `-Publish` 시 로컬 태그 중복 검사·게시 후 임시 노트 및 빈 `dist/` 정리를 추가했으며 `.gitignore` 줄바꿈을 CRLF로 통일했다.
- `README.md` 외 전 문서(`CHANGELOG.md`, `PROGRESS.md`, `AGENTS.md`, `docs/hooks.md`, `docs/chart_format.md`, `docs/handover/*`, `docs/update_resilience_audit.md`)를 45차 감사(v1.5.16) 기준으로 완결 동기화했다.

## [1.5.15] - 2026-12-02

### 수정 (오버레이 안정성 · 리플렉션 내성)
- `PlayOverlay`:
  - `LoadRanges`의 범위 검증을 `!(v > 1f && v < 1000f)` 형태로 바꿔 `NaN`/`Infinity` 유입을 완전히 차단했다.
  - `BindKeys`가 로컬 컬렉션·배열을 모두 완성한 뒤에만 공유 상태를 교체하도록 원자성을 강화하고, `HandleInput`에 `s_laneOfKey != null` 가드를 추가했다.
  - `Update()`에서 창 최소화(`s_screenW < 1f || s_screenH < 1f`) 시 오버레이 생성·갱신을 건너뛰고, 외부 파괴 시 `DestroyRoot()`를 호출해 `s_barGroup`/`s_keyGroup`/`s_track`/`s_center`/`s_label`/`s_labelShadow`/`s_ranges`까지 모두 초기화하도록 보강했다.
  - `Build()` 시점에 TMP 폰트를 못 찾았더라도 이후 씬에서 폰트를 찾으면 `EnsureFontApplied()`가 라벨·키뷰어 텍스트에 자동으로 지연 적용하며, 판정 오차 라벨 포맷에 `CultureInfo.InvariantCulture`를 적용했다.
- `UpdateResilience`:
  - `FindPropertyUncached`·`FindBackingUncached`에 `GetIndexParameters().Length == 0` 필터를 추가해 인덱서 프로퍼티 오매칭을 차단했다.
  - `ConvertValue`·`TryCast`에서 비문자열 `IConvertible` 값을 enum으로 변환할 때 `Enum.GetUnderlyingType`으로 먼저 변환해 `double`/`float` 입력 시 `ArgumentException`을 방지하고, `WrapAction`의 null 비교를 `is null`로 통일했다.

### 도구 · 검증 · 문서 완결
- `tools/release.ps1`: `@(git status --porcelain).Count -gt 0` 검사 엄격화 및 `-GameRoot` 지정 시 `try/finally`로 `$env:PLATINALAB_GAME`을 원복하도록 개선했다.
- `tools/interop-harness`: `VerifyMethodBodies`가 `DiagnosticPatches.Log*` 수동 패치 진입점까지 `[Body]` 검사(훅 본문 80 → 85개)에 포함하도록 확장했다.
- `README.md`, `docs/hooks.md`, `docs/chart_format.md`, `PROGRESS.md`, `AGENTS.md`, `docs/handover/next-steps.md`, `docs/update_resilience_audit.md`를 44차 감사(v1.5.15) 기준으로 완결 동기화했다.

## [1.5.14] - 2026-12-02

### 수정 (BMS 변환 · 차트/미디어 안정성)
- `BmsConverter`: `#RANDOM`/`#SETRANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`(`#IFEND`)/`#ENDRANDOM` 중첩 분기를 스택(`randomStack`·`ifStack`)으로 추적해, 바깥쪽이 건너뛴 `#IF` 내부의 `#ELSE`/`#ENDIF`가 바깥 스킵 상태를 조기 해제하던 문제를 해결했다.
- `BmsConverter`: `#WAV00`/`#WAV000`/`#BPM00` 등 all-zero 예약 슬롯 ID를 차단(`IsAllZero(key)`)하고, 정렬된 노트에서 레인별 마지막 인덱스만 대조(`O(5)`)하면서 `1e-9` 허용 오차로 1-ULP 부동소수점 차이 중복 노트까지 병합하며, `InternChannel`을 17·57·2x·6x 채널까지 확장했다.
- `CustomCharts`: 캐시 사전을 대소문자 무시(`StringComparer.OrdinalIgnoreCase`)로 전환하고, `Process`에서 `ChartPath` 1회 조회·빈 원본 `bytes` 가드·`MakeFirstNoteChart` 빈 템플릿 가드·덤프 전 `Directory.CreateDirectory(DumpDir)` 보장을 추가했다. 또한 `PatternParser.Parse(Stream)` 단독 경로에서도 `CustomSongs.Current?.Key`를 확인해 커스텀 곡 교체 및 `ModHealth.Mark("Parse")`를 수행하도록 보강했다.

### 성능 (I/O · 힙 할당 제거)
- `CustomSongs`: `Inject`의 기반 패턴 탐색에 `BasePatternKey` 부분 문자열 사전 단락을 추가하고, `RegisterSongMeta` 루프의 `baseSong.Id` 반복 IL2CPP 게터 호출을 캐시된 `s_baseSongId`로 교체했으며, `ExtendToMediaLength`의 `bgms` 첫 유효 `JsonObject` 탐색과 `bgmPos < 0` 방어를 보강했다.
- `MediaDuration`: 미사용 `ReadWav(string)`을 제거하고, `ReadFully(Stream, Span<byte>)` + `stackalloc` 버퍼로 WAV·MP4 헤더 읽기의 힙 할당을 없앴다. 또한 `ReadWav` 청크 길이 초과(`nextPos > len`) 조기 중단과 `ReadOgg` 꼬리 역탐색 버퍼 128KB 확장을 적용했다.

### 문서 및 검증
- `tools/interop-harness`: `PureLogicTests`에 중첩 `#RANDOM`/`#IF`/`#ENDIF` 격리, `#WAV000` 차단, 1-ULP 근접 중복 노트 병합, 초과 청크 WAV 안전 종료 테스트를 추가했다.
- `docs/chart_format.md`에 중첩 `#RANDOM`/`#IF` 및 51~59/61~69 지원을 반영하고 `PROGRESS.md`, `AGENTS.md`, `docs/handover/next-steps.md`, `docs/update_resilience_audit.md`를 43차 감사(v1.5.14) 기준으로 동기화했다.

## [1.5.13] - 2026-12-02

### 수정 (파일 입출력 · 설정 파싱 안정성)
- `ModConfig.Load` & `EncodingHelper.TryReadAllLines`: 편집기 저장 중 파일 공유 위반 등 I/O 오류가 발생했을 때 `ReadAllLinesSafe`가 빈 배열을 반환해 `ResetToDefaults()`가 실행되며 이전 설정이 초기화되던 버그를 수정했다. `TryReadAllLines`로 I/O 실패와 빈 파일을 구분해, 읽기 실패 시 기본값 초기화·스탬프 갱신 없이 이전 값을 유지한다.
- `ModConfig`: `OfflineUserId`에서 `0` 스팀 ID와 `Guid.Empty`를 거부하고, `Int`(`NumberStyles.Integer`), `ColorOf`(`NumberStyles.AllowHexSpecifier`)를 `CultureInfo.InvariantCulture`로 엄격 파싱하며, `DefaultText` 주석에 GUID 지원을 반영했다.
- `JsonMapFile`: `TryReadCore`에서 JSON 내용이 `"null"`일 때 손상(`false`)으로 처리해 `.bak` 복구가 동작하도록 개선하고, 파일 잠금 등 I/O 오류(`isIoError`)일 때는 정상일 수 있는 본 파일을 `.corrupt`로 이동하지 않고 `.bak` 임시 폴백만 시도하도록 보호했다. `Write`의 단일 파일명(`GetDirectoryName` 빈 문자열) 방어 및 `EncodingHelper.s_utf32Be` 정적 캐싱도 추가했다.
- `TextSanitizer`: 공백 전용 문자열 입력 시 원문 공백을 돌려주던 불일치를 `string.Empty` 반환으로 통일하고, 1단계 치환 이후 실행되는 정규식의 불필요한 특수 따옴표 문자 클래스를 `'`로 단순화했다.

### 검증 및 문서
- `tools/interop-harness`: `PureLogicTests`에 UTF-32 BE BOM, `TryReadAllLines` 미존재/잠금 파일, `JsonMapFile` `"null"` 루트 복구 테스트를 추가하고 `VerifyTextSanitizer`를 16건으로 확장했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/handover/next-steps.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 42차 감사(v1.5.13) 기준으로 동기화했다.

## [1.5.12] - 2026-12-02

### 수정 (동시성 · 캐시 안정성)
- `CustomMedia.GetCover`: 디스크 읽기 전에 `s_failedCovers`를 사전 기록하던 동시성 경합을 제거해, 멀티스레드 로딩 중 정상 커버가 실패로 오판되지 않도록 `LoadImage` 실패 시점에만 기록하도록 수정했다. 또한 `GetClip`/`GetCover`에서 로드 실패 전 미리 캐시를 방출하던 조기 `Evict*` 호출을 제거하고, `CreateAudioClip`의 WAV 판별을 `RIFF`+`WAVE` 헤더 확인으로 강화했다.
- `OfflineMode` (`SongOwnership.s_dirty`), `NativeAccess` (`NativeField._broken`), `SafePatcher.s_applied`, `ModHealth.s_checked`, `PlayAssist` (`s_logged`/`s_setFailureLogged`)를 `Interlocked`/`Volatile` 원자적 상태 전환으로 통일해 다중 스레드 경합 및 중복 저장·중복 로그를 방지했다.

### 성능 (핫패스 · IL2CPP 호출 절감)
- `Offline.LogOnce`, `HookGuard.Fail`, `CustomSongPatches.GetPatternFileName`, `CustomMedia.SoundData_FromHEAudioClip`의 `ConcurrentDictionary`에 `ContainsKey` 선검사를 추가해, 이미 기록된 키에서 `Count` 프로퍼티의 전체 세그먼트 락이 매 호출 잡히던 병목을 제거했다.
- `CurtainBypassPatches` (`DismissInternal`, `AiringCurtainController.Leave`, `FadingCurtainController.Leave`): `c.gameObject` 지역 변수 캐싱, `WasCollected` 가드, 이미 비활성화된 커튼의 중복 `SetActive(false)` 생략으로 불필요한 IL2CPP 호출을 줄였다.
- `NativeStrings.TryGetChars`에 비정상 문자열 길이(`> 1,000,000`) 방어 가드를 추가하고, `CustomMedia`·`PlayAssist`의 `UnityEngine.Object` 비교를 `is null`/`is not null` 관리 참조 비교로 통일했으며 `LoadImage`/`SetUrl`의 영구 icall 전환 예외 조건에 `HookGuard.IsBindingFailure` 및 `EntryPointNotFoundException`을 반영했다.

### 문서 및 검증
- `PROGRESS.md`, `AGENTS.md`, `docs/handover/next-steps.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 41차 감사(v1.5.12) 기준으로 동기화했다.

## [1.5.11] - 2026-12-02

### 변경 (업데이트 내성 강화)
- 보고 전용 `[Guarded]` 6종(`CustomSongs.Of`, `OfflineSession.BuildLocalRecord`, `OfflineSession.CreateEndGameResponse`, `SongCategoryResourceCollection.CreateFallback`, `SongCategoryResourceCollection.TextResource`, `RewardManager.CreateRewardMapFallback`)을 모두 `HookGuard.IsDisabled` 단락·`HookGuard.Fail` 보고 경로로 승격해 `[GuardKey]` 보고 전용 **0종**(IsDisabled 108·Fail 100·[Guarded] 94)을 달성했다.
- `InGameSurface.SendGameEnd`에서 `CustomSongs.PatternIndexHook`이 비활성화된 경우에도 `CustomSongs.LastStarted != null`로 커스텀 곡 여부를 판정해 서버로 커스텀 곡 점수가 전송되는 경로를 원천 차단하고, `BuildLocalRecord`·`Success`·`NetworkError` 호출의 `HookGuard` 단락을 분리했다.
- `OfflineSession.BuildLocalRecord` 및 `LoginSurface.CreateOutcome` 동적 생성자 폴백이 파라미터 수가 가장 많은 생성자를 우선 시도하도록 정렬을 추가했다.
- `LoginProcedure_LoginAndLoadProfile_Patch`의 `BuildOfflineUserGuidString`에 RFC 4122 v5 버전/변형 비트를 설정하고 `SetReactiveValue`에 `DeclaredOnly` 계층 탐색(`AmbiguousMatchException` 방어)을 적용했다.

### 검증 및 문서
- `tools/interop-harness`: `OfflineCheck`가 `Finalizer`의 오프라인 게이트도 검사하도록 확장하고, `VerifyHarmonyPatch`가 실제 타깃이 해소된 경우에만 `PatchedKeys`에 등록하도록 정확도를 높였다.
- `PROGRESS.md`, `AGENTS.md`, `docs/handover/next-steps.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 40차 감사(v1.5.11) 기준으로 동기화했다.

## [1.5.10] - 2026-12-01

### 수정 (버그 및 안정성)
- `BmsConverter`: `#BPM*` 확장 테이블에서 2자리 슬롯 ID(`bpmKey.Length == 2 && IsValidWavSlotId(bpmKey)`)만 허용해 `#BPMCMD` 등 비슬롯 지시어 유입을 차단하고, `Convert`의 `initialBpm <= 0` 방어(기본 130) 및 `PositionAfterSeconds` 동일 수치 위치(`"2"`/`"2.0"`)의 선언 순 정렬 안정성을 추가했다.
- `CustomSongs`: `CustomSong.Load`의 `lanes` 파싱 시 길이 2가 아닌 항목·중복 채널을 제거하고, `FindAvailableSongNumber`가 `reserved` 번호를 건너뛰며 순회하도록 개선했으며, `PrepareChart`의 `bgms` 생성 시 `sound` `null` 대신 `""`를 보장했다.
- `PlayOverlay`: `ShapeSprite`에서 `Sprite.Create` 등 예외 시 생성된 `Texture2D`를 즉시 파괴해 GPU VRAM 누수를 방지하고, `DestroyRoot`에서 `s_ticks`/`s_tickEnabled`/`s_keys`/레이아웃 캐시를 모두 초기화하도록 보강했다.
- `ModConfig` & `OfflineMode`: `OfflineUserId` 설정에서 35차 `UserId(Guid)` 지원에 맞춰 64비트 스팀 ID와 GUID를 모두 허용하고, `Offline.SteamId64`가 GUID 설정 시에도 `0` 대신 기본 64비트 스팀 ID를 돌려주도록 보강했다.

### 성능
- `BmsConverter.NoteChannel`: `51~59`/`61~69` → `11~19`/`21~29` 정적 상수 매핑 스위치로 교체해 LNTYPE 1 변환 시 문자열 결합 할당을 제거했다.

### 문서 및 검증
- `docs/hooks.md`에 `PatternParser.Parse(Stream)` **필수** 표기(11종)와 오프라인 필수 패치 `Application.Quit()`/`Quit(Int32)`(8종)을 반영했다.
- `PureLogicTests`에 `#BPMCMD` 비슬롯 지시어 필터링·LNTYPE 1 상수 매핑·동일 수치 변속 위치 정렬 회귀 테스트를 추가하고 `PROGRESS.md`, `AGENTS.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 39차 감사(v1.5.10) 기준으로 동기화했다.

## [1.5.9] - 2026-12-01

### 변경 (업데이트 내성 강화)
- `OfflineSession`의 `CreateRecordDirect`, `ReadMasteryRawDirect`, `CreateEmptySectionRecords`와 `CustomSongPatches`의 `SetTextRenderTypeDirect`를 보고 전용 `[Guarded]`에서 `HookGuard.IsDisabled` 단락·`HookGuard.Fail` 보고 경로로 승격해, 업데이트로 해당 API가 바뀌어도 매 곡 종료·카테고리 UI 갱신마다 예외가 반복되지 않게 격리했다(하네스 `[GuardKey]` IsDisabled 95 → 99 · Fail 90 → 94 · 보고 전용 10 → 6).
- `CreateEmptySectionRecords`의 반환 타입을 `object`로 전환해 비-`[Guarded]` `EnsureSectionRecords`가 `SectionRecord` 게임 타입에 직접 결합되지 않도록 격리했다.

### 성능 및 스레드 안전성
- 핫패스(`PatternPlayer.DetermineRunning`, `SongCategoryResourceCollection.GetDataSet`, `InGameSettingManager.Save`, `PatternPlayer.ProcessJudgeResult`, `PatternPlayer.ProcessInputEvent`)의 `UnityEngine.Object` `== null` / `!= null` 비교를 관리 참조 비교(`is null` / `is not null`)로 교체해 불필요한 `il2cpp_runtime_invoke` 호출을 제거했다.
- `ModHealth.DisableCustomSongs`와 `DiagnosticPatches.Apply`에 `Interlocked.Exchange`를 적용하고 `ModHealth.CheckRequiredPatches`에 `Core.Patcher == null` 방어 가드를 추가했다.

### 문서 및 검증
- `PROGRESS.md`, `AGENTS.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 38차 감사(v1.5.9) 및 최신 하네스 수치로 동기화했다.

## [1.5.8] - 2026-12-01

### 수정 (버그 및 안정성)
- `MediaDuration.Cached`: `File.GetLastWriteTimeUtc` 단독 조회로 미존재 파일에 `1601-01-01` non-zero 값이 반환되어 `null`이 영구 캐시되던 버그를 수정했다. `FileInfo.Exists` 및 `(Ticks, Length)` 이중 스탬프를 확인해 미존재 파일은 캐시하지 않고 동일 초 내 크기 변경도 감지한다.
- `CustomMedia` (`GetClip`·`GetCover`): `(Ticks, Length)` 이중 스탬프와 파일 미존재 조기 반환(`Length < 0`)을 적용해 동일 초 내 커버/음원 교체 감지 누락 및 불필요한 예외를 차단하고, `DestroyClip`/`DestroySprite`를 관리 참조 비교(`is null`/`is not null`)로 통일했다.
- `CustomCharts`: 차트·음원·영상 핫리로드 스탬프(`StampOf`)를 `(Ticks, Length)` 이중 스탬프로 강화했다.
- `EncodingHelper`: `DetectEncoding`에서 4바이트 UTF-32 LE/BE BOM 검사를 UTF-16 BOM보다 먼저 수행해 UTF-32 LE 파일이 UTF-16 LE로 오판되던 버그를 수정했고, `ReadAllLinesSafe`의 파일 I/O 실패 시 동일 디스크 파일을 다시 여는 중복 읽기를 제거해 디코딩 예외 시에만 메모리 UTF-8 폴백을 수행하도록 개선했다.
- `TextSanitizer`: XML 문서에만 적혀 있던 수식 문자 `ʼ`(U+02BC)을 정규식·단일 패스 검사·치환 목록에 실제 반영했다.
- `JsonMapFile.Write`: `JsonSerializerOptions` 정적 재사용 및 `s_writeLock` 동기화로 `.tmp` 동시 쓰기 경합을 차단했다.

### 성능 (I/O 병목 해결)
- `MediaDuration.ReadAudio`: `FileStream`을 한 번만 열어 매직 바이트 확인 후 `Position = 0`으로 되감아 `ReadWav(FileStream)` / `ReadOgg(FileStream)`에 그대로 전달해 음원 길이 계산당 이중 파일 오픈 syscall을 제거했다.

### 검증 및 문서
- 하네스 `VerifyTextSanitizer` 13건 확장(`"don ʼ t"` → `"don't"`) 및 `PureLogicTests`에 `MediaDuration` 미존재 파일·동일 초 크기 변경 갱신, `EncodingHelper` UTF-32 LE BOM 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 37차 감사(v1.5.8) 기준으로 동기화했다.

## [1.5.7] - 2026-11-30

### 수정 (버그 및 안정성)
- `PlayAssist.ApplyAutoPlay`: `ReadIsScorable()`을 독립 `try/catch`로 분리해 바인딩 실패 시 `HookGuard.Fail(IsScorableHook, e)`를 기록한 뒤 `RestoreAutoPlay()`가 정상 실행되도록 수정했다 (`Extra.AutoPlay`가 켜진 채 남는 문제 방지).
- `BmsConverter`: `Role.Pitch`(`PitchNote.wav`)를 레인 채널 조회(`laneOf.TryGetValue`)보다 먼저 처리해 채널과 무관하게 인식되도록 수정하고, 피치 전용 채널은 자동 레인 검출에서 제외했다. 또한 `#WAV*` 키에서 `#WAVCMD`·`#WAVVOL` 등 지시어를 제외하고 2·3자리 영숫자 슬롯 ID만 허용해 슬라이스 폭이 잘못 커지는 문제를 차단했다.
- `PlayOverlay`: `ClearShapeSpritesIfFull(int reserve = 0)`로 판정바 레이아웃 배치 시 4개 여유분을 사전 확보해 배치 도중 방금 만든 스프라이트가 파괴되는 현상을 막고, `FAST`/`SLOW` 라벨 부호를 클램프된 `displayMs`와 일치시켜 `+0.0 ms ... (SLOW)` 표시를 제거했다.
- `CustomSong.Load`: `info.txt`의 `title`/`artist`/`bpm`/`patterner` 빈 값(`string.IsNullOrWhiteSpace`)을 무시하도록 가드해 기본값 덮어쓰기와 BMS 헤더 폴백 차단을 방지했다.
- `CustomMedia`: `SetClipData` 실패(`!okBytes || !okFormat`) 시 빈 `HEAudioClip`을 즉시 파괴하고 `null`을 반환해 깨진 클립이 `s_clips`에 캐시되지 않게 했으며, `GetClip` 진입 시 `HookGuard.IsDisabled("CustomMedia.CreateAudioClip")`를 먼저 확인해 불필요한 디스크 읽기를 막았다.
- `UpdateResilience.SafeGetFieldOrProperty`: 읽기 가능한 프로퍼티가 정상적으로 `null`을 반환한 경우 실패로 간주해 `FindBacking` 리플렉션 폴백을 중복 실행하지 않도록 수정했다.
- `ModHealth`: `Core.Patcher.GetPatchedMethods()` 기록·검증 시 파라미터 타입을 함께 대조해 오버로드 메서드(`PatternParser.Parse(PatternPlayer,Stream)`/`(Stream)`, `Application.Quit()`/`(Int32)`)를 개별 검증하도록 개선했다.

### 성능 및 정리
- `CustomSongs.TryCheckCustomOrReadId`를 도입해 `SongInfo.IsAvailable`·`IsNotOwned`·`IsLock`에서 `IsCustomSong`과 `ReadSongIdCached`를 네이티브 필드 1회 조회로 통합했다(선곡 스크롤 핫패스 네이티브 호출 절반 축소).
- `PlayOverlay.UpdateJudgmentBar`: `s_hasPending` 플래그를 도입해 대기 프레임 조기 단락 뒤로 `Time.time`(IL2CPP 호출)을 이동했다.
- `SteamBypassPatches`, `CurtainBypassPatches`, `CustomCharts`, `CustomMedia`의 미사용 `using` 지시문을 정리하고 `ModConfig` 공백을 교정했다.

### 검증 및 문서
- `tools/interop-harness`: `Evaluate(asms)`가 `InteropNames` 누락/오탐 및 람다 판별 실패 시 종료 코드 1을 반환하도록 강화하고, `VerifyFingerprint`의 `Config.cfg` SHA-512 정규식 미매칭 시 경고 후 수정 시각 폴백, `FindModDll() == null` 시 실패(`false`) 반환을 적용했다. `PureLogicTests`에 `#WAVCMD`/`#WAVVOL`·채널 무관 `PitchNote.wav` 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/chart_format.md`, `docs/update_resilience_audit.md`를 36차 감사(v1.5.7) 기준으로 갱신했다.

## [1.5.6] - 2026-11-30

### 수정 (빌드 26909943 / Unity 6000.3.28f1 실인터롭 대응)
- `PLATiNALAB.Mod.csproj`에 새로 추가된 `Il2CppR3.dll` 참조를 연결해 `RuntimeDatabase.UserNickname`(`Il2CppR3.ReactiveProperty<string>`) 컴파일 및 바인딩을 복구했다 (`CS0012` / `LoginProcedure.Db.UserNickname` `MissingMethodException` 해소).
- `SteamBypassPatches`의 `LoginProcedure.Db.UserId` 직접 경로(`SetDbUserIdDirect`)와 리플렉션 폴백(`SetReactiveValue`)이 `RuntimeDatabase.UserId`의 새 타입인 `RuntimeDatabaseEntry<Il2CppPlatinaLab.Main.User.UserId>`에 맞춰 결정적 `Guid` 기반 `UserId(Il2CppSystem.Guid)` 값을 생성해 설정하도록 수정했다 (`CS0029` / `MissingMethodException` 해소).
- `InteropNames`의 `s_typePatterns`에 C# `file`-scoped 타입 패턴(`^_.+_[0-9A-Fa-f]{64,}__`)을 추가해 `Il2CppR3`의 `_LiveList_<65hex>__RingBufferOrListExtensions`가 `[이름 패턴]` 단독 검사에서도 누락 없이 판별되도록 보완했다.

### 검증 (업데이트 재발 방지)
- 오프라인 하네스 `[Fingerprint]` 검사에 `MelonLoader\Dependencies\Il2CppAssemblyGenerator\Config.cfg`의 `GameAssemblyHash`와 실제 `GameAssembly.dll` SHA-512 일치 확인을 추가해, 게임 업데이트 후 인터롭 어셈블리가 재생성되지 않은 구버전 상태로 빌드가 잘못 통과하는 문제를 차단했다.
- `AGENTS.md`, `PROGRESS.md`, `README.md`, `docs/hooks.md`, `docs/update_resilience_audit.md`의 Unity 버전을 `6000.3.28f1` 및 35차(v1.5.6) 기준으로 동기화했다.

## [1.5.5] - 2026-11-30

### 성능
- `CustomCharts.Process`에 원본 스트림 지연 읽기(`TryEnsureOriginalBytes`)를 도입해, BMS/JSON 캐시 히트 시나 `DumpCharts=false` 상태에서 기존 곡 커스텀 차트(`CustomCharts\*.json`)를 적용할 때 불필요한 IL2CPP `MemoryStream` 생성·전체 바이트 복사 비용을 제거했다.
- `BmsConverter.FindFor`에서 `Directory.EnumerateFiles` + `ReadOnlySpan<char>` 대소문자 무시 확장자 비교(`HasBmsExtension`)를 적용해 폴더 내 키음 파일마다 임시 확장자 문자열을 할당하던 비용을 없앴다.

### 수정 (버그 및 안정성)
- `BmsConverter.FindFor`에 폴더 존재 여부 확인 및 예외 가드를 추가해, 실행 중 곡 폴더가 이동·삭제되어도 `DirectoryNotFoundException`으로 중단되지 않도록 보강했다.
- `CustomSong.Load`에서 `TryParseHeader` 예외 격리를 추가해, 같은 폴더의 손상·잠금 상태인 `.bms` 헤더 때문에 정상적인 `info.txt` 곡까지 목록에서 누락되지 않도록 방어했다.
- `ModConfig.Load`의 변경 감지를 `(LastWriteTimeUtc.Ticks, Length)` 이중 스탬프 비교로 개선해 같은 초 내 재저장이나 저해상도 파일시스템 타임스탬프 환경에서도 설정 핫리로드를 놓치지 않게 했다.
- `PlayOverlay`에서 `ClearShapeSpritesIfFull()`을 레이아웃 배치 전에 호출해 사용 중 스프라이트 파괴로 인한 깜빡임을 막고, `FindFont`·`ShapeSprite`의 `!= null`을 `is not null && !WasCollected`로 통일했다.

### 변경 (업데이트 내성)
- `PlayAssist`의 `PatternPlayer.ProcessJudgeResult` 로깅 전용 프로퍼티 `JudgeResult.TimingOffsetMilliseconds`를 `[Guarded("PlayAssist.ReadTimingOffset")]` + `UpdateResilience` 리플렉션 폴백으로 분리해, 해당 로깅 프로퍼티가 바뀌어도 판정바·올 퍼펙트 훅 본체가 꺼지지 않도록 격리했다(하네스 `[Guarded]` 100 → 101 · `[Reflect]` 51 → 52).

### 문서 및 검증
- 하네스 `PureLogicTests`에 `BmsConverter.FindFor` 미존재 폴더 `null` 반환 및 대문자 확장자(`.BMS`, `.BME`) 탐색 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 34차 감사(v1.5.5) 및 최신 하네스 수치로 동기화했다.

## [1.5.4] - 2026-11-30

### 수정 (버그 및 안정성)
- `PlayOverlay.UpdateJudgmentBar`에서 대기 프레임 조기 단락이 `s_ticks.Count == 0`을 조건으로 삼아 첫 노트 이후 풀 크기가 0이 되지 않아 영영 단락되지 않던 버그를 수정했다(`s_activeTickCount` 기준). 또한 `Reset()` 시 이전 곡에 켜져 있던 틱 이미지까지 즉시 끄도록 동기화하고, 판정 오차 라벨에서 `-0.0 ms`가 출력되지 않도록 `0.05 ms` 미만 값을 `0`으로 정규화했다.
- `BmsConverter.Parse`에서 `NumberStyles.None`을 적용해 `#-0111:01` 같은 음수 마디 번호 유입을 차단하고, `Convert`에서 `info.txt` `lanes`의 중복 채널(`16, 16, 11, 12`)을 제거해 뒤쪽 레인이 덮어써져 소실되던 버그를 수정했다.
- `CustomSongs.Scan`에서 곡 번호가 상한(`99999`)에 도달해도 `1..99999`의 미사용 빈 번호를 찾아 할당하도록 보강했다.

### 변경 (업데이트 내성)
- `OfflineSession`의 `ComputeAccuracy`, `ComputeMastery`, `FillSnapshot`, `SetEmptyResponseArrays` 4개 보조 경로에 `HookGuard.IsDisabled` 단락과 `HookGuard.Fail` 보고를 연결해, 업데이트로 해당 API가 바뀌어도 매 플레이 종료마다 반복 예외가 나지 않도록 격리했다(하네스 `[GuardKey]` IsDisabled 90 → 94 · Fail 83 → 87, 보고 전용 `[Guarded]` 15 → 11).

### 성능 및 메모리 관리
- `HookGuard`, `ModConfig`, `PlayOverlay`, `AddressableKeyRedirect`, `CustomMedia`, `CustomSongPatches`, `OfflineMode`의 정적 로그·경고·키 라벨 캐시 컬렉션에 안전한 크기 상한(256~1024)을 적용해 장시간 실행 시 메모리 무한 증가를 차단했다.
- `CustomMedia`의 `BGAPlayer_SetClip_Patch`와 `GetClip`·`GetCover` 캐시 조회에서 `UnityEngine.Object`의 `== null`/`!= null`(`op_Equality`/`op_Inequality` IL2CPP 호출)을 관리 참조 비교(`is null`/`is not null`)로 교체했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 음수 마디 무시 및 중복 `lanes` 채널 중복 제거 회귀 테스트를 추가하고, `VerifyTextSanitizer`에 전각/제로폭 공백 및 단독 아포스트로피 케이스(총 12건)를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 33차 감사(v1.5.4) 및 최신 하네스 수치로 동기화했다.

## [1.5.3] - 2026-11-29

### 수정 (버그 및 안정성)
- `BmsConverter.TryPlayLevel`을 추가해 BMS `#PLAYLEVEL`과 `info.txt` 레벨에 소수점 표기(`9.6` 등)가 들어와도 반올림(`10`)하여 반영하고, 유효 범위를 `1 ~ 99`로 방어했다.
- `BmsConverter.Parse`에서 `#mmm02:1` / `1.0` (기본 4/4 박자)을 박자 변경 경고 대상(`MeterChanges`)에서 제외해 불필요한 오경고를 없앴다.
- `ModConfig.Apply`에서 값 양끝 큰따옴표(`"`)를 제거하고, `ModConfig.Float`에서 쉼표 소수점 표기(`1,5`)를 지원하도록 보강했다.

### 변경 (업데이트 내성)
- `OfflineSession.EnsureSectionRecords`의 `GameEndResult.SectionRecords` 직접 접근을 `[Guarded("OfflineSession.EnsureSectionRecordsDirect")]` + `UpdateResilience` 리플렉션 폴백으로 분리했다 (하네스 `[Reflect]` 49 → 51개 호출부).
- `CustomSongs.Inject`의 기반 곡 난이도별 패턴 수집 루프(`LineModeType` 등 접근)를 `[Guarded("CustomSongs.CollectBasePatterns")]`로 분리해, 해당 프로퍼티가 업데이트로 바뀌어도 기본 `basePattern` 폴백으로 주입이 계속 성공하도록 격리했다 (`[Guarded]` 98 → 100개).

### 성능
- `BmsConverter.Parse`에 `InternChannel`과 `SliceUpper`를 도입해 자주 쓰이는 2자리 채널 문자열을 상수 테이블에서 즉시 반환하고, 소문자가 없는 오브젝트 슬롯은 `ToUpperInvariant` 이중 할당 없이 `new string` 1회만 할당하도록 개선했다.
- `CustomCharts.CachedChart.Stamp`를 `(long T1, long T2, long T3)` 값 튜플로 전환해 차트 캐시 히트 판정 시 `params string[]` 및 `StringBuilder` 힙 할당을 제거했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 `#PLAYLEVEL 9.6` 소수점 반올림 및 `#00102:1.0` 기본 박자 미경고 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 32차 감사(v1.5.3) 및 최신 하네스 수치로 동기화했다.

## [1.5.2] - 2026-11-29

### 수정 (버그 및 안정성)
- `BmsConverter.Parse`에서 `#WAV`/`#BPM` 키 슬라이스 공백 제거 및 빈 키를 방어했다.
- `CustomSongs.PrepareChart`에서 `baseRoot["bgms"]`의 비어 있지 않은 유효 `sound`를 순회 탐색하도록 개선하고, 변환·연장 후에도 `endPosition <= 0`이면 최소 `10`을 보장하도록 방어했다.
- `MediaDuration.Cached`에서 반환 길이 `<= 0`·`NaN`·`Infinity`를 공통 필터링해 손상 헤더의 비정상 값이 캐시되지 않도록 차단했다.

### 변경 (업데이트 내성)
- `CustomMedia`의 `BGAPlayer._videoPlayer` 접근을 `[Guarded("BGAPlayer.GetVideoPlayerDirect")]` + `UpdateResilience` 리플렉션 폴백(`videoPlayer`)으로 분리해, 게임 업데이트로 필드/프로퍼티 구조가 바뀌어도 커스텀 BGA 재생이 유지되도록 보강했다.
- `OfflineSession.FinalScore`의 `GameEndResult.Score`/`FinalScore` 읽기를 `[Guarded("OfflineSession.ReadFinalScoreDirect")]` + `UpdateResilience` 리플렉션 폴백으로 분리했다 (하네스 `[Reflect]` 46 → 49개 호출부, `[Guarded]` 97 → 98개).

### 성능
- `BmsConverter.Parse`에서 `IsAllZero(ReadOnlySpan<char>)`를 `Substring` + `ToUpperInvariant` 호출 앞으로 옮겨, BMS 채널 데이터의 90% 이상을 차지하는 `"00"` 빈 슬롯 파싱 시 임시 문자열 할당을 완전히 제거했다.
- `EncodingHelper.ReadAllLinesSafe`에서 빈 파일(`bytes.Length == 0`)을 스트림/디코더 생성 없이 즉시 반환하도록 단락했다.
- `PlayOverlay.UpdateJudgmentBar`의 틱 루프에서 이미 비활성화된 뒤쪽 틱 슬롯(`i >= activeCount`)의 불필요한 리스트 조회를 생략했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 192분할 대량 `"00"` 슬롯 BMS 파싱 정확도 및 빈 파일 `EncodingHelper.ReadAllLinesSafe` 단락 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 31차 감사(v1.5.2) 및 최신 하네스 수치로 동기화했다.

## [1.5.1] - 2026-11-29

### 수정 (버그 및 안정성)
- `BmsConverter.Parse`에서 채널 데이터(`#mmmcc:data`)에 섞인 공백·탭을 제거해 슬라이싱 어긋남을 방지하고, `#BPM`/`#BPMxx` 유효 범위를 `0.1 ~ 100000`으로 제한해 비정상 초저속·초고속 BPM으로 인한 수치 폭주를 차단했다.
- `CustomSongs.ExtendToMediaLength`에서 `MediaDuration`이 반환하는 음원·영상 길이가 `0 이하`·`7200초(2시간) 초과`·`NaN`·`Infinity`인 경우 무시하도록 방어해 손상 헤더로 인한 과도한 차트 길이 연장을 방지했다.
- `JsonMapFile.TryRead`에서 공백만 있는 키를 필터링하고, `Write` 예외 시 잔류 `.tmp` 임시 파일을 정리하도록 보강했다.

### 변경 (업데이트 내성)
- `CustomSongPatches`의 `CategoryCacheFactory.CreateAll`에서 로깅 전용 `SongCategoryKey` 읽기를 독립 키(`CategoryCacheFactory.ReadSongCategoryKey`)와 리플렉션 폴백으로 분리해, 로깅 프로퍼티가 바뀌어도 `custom` 카테고리 탭 추가가 꺼지지 않도록 격리했다.
- `PatternPlayer.DetermineRunning`의 `PatternData.DurationMicroSec` 직접 접근을 `[Guarded("PatternPlayer.ReadDurationDirect")]` + `UpdateResilience` 리플렉션 폴백으로 분리했다 (하네스 `[Reflect]` 44 → 46개 호출부, `[Guarded]` 95 → 97개).

### 성능
- `BmsConverter.ClassifyFileRole`에서 `stackalloc char` 기반 단일 패스 정규화(`ReadOnlySpan<char>`)를 적용해 `#WAV` 키음 분류 시 임시 문자열 할당을 제거했다.
- `TextSanitizer.Sanitize`에서 정상 문자열을 3회 반복 순회하던 검사를 단일 패스 루프로 통합해 불필요한 스캔 비용을 절감했다.
- `ModConfig.JudgmentBarSideCode`(`0=Center, 1=Left, 2=Right`)를 추가해 `PlayOverlay.UpdateJudgmentBar`의 매 프레임 문자열 비교를 정수 비교로 대체했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 BMS 채널 데이터 공백 허용(`#00111: 01 00`), 비정상 범위 BPM 필터링, `JsonMapFile` 공백 키 필터링 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 30차 감사(v1.5.1) 및 최신 하네스 수치로 동기화했다.

## [1.5.0] - 2026-11-29

### 수정 (버그 및 안정성)
- `CustomSong.Load`에서 `info.txt`에 동일 난이도나 다국어 별칭(`easy, 简单` 등)을 중복 표기한 경우 정규화 후 중복을 제거하고 경고를 남겨 `s_byKey` 충돌과 중복 패턴 주입을 방지했다.
- `BmsConverter.Parse`에서 `#WAV`·`#LNOBJ` 인자의 양끝 큰따옴표(`"`)를 제거해 `"ShortNote.wav"` 등 따옴표가 포함된 BMS 파일명과 음원 매칭을 정상화하고, `PositionAfterSeconds`에 `NaN`/`Infinity` 방어를 추가했다.
- `ModConfig.ColorOf`에서 `#RGB`/`#RGBA` 4·5자리 축약 헥스 색상 입력을 지원하고, `R,G,B,A` 파싱 시 `NaN`/`Infinity` 차단 및 `[0, 1]` 범위 클램프를 적용했다.

### 변경 (업데이트 내성)
- `SteamBypassPatches`의 `LoginProcedure.LoginAndLoadProfile` 세션 설정(`RuntimeDatabase` 5개 필드: `UserId`, `UserNickname`, `IsUserNicknameValid`, `UserSessionToken`, `IsUserProfileLoaded`)을 각각 독립된 `[Guarded]` + `UpdateResilience` 리플렉션 폴백 경로로 분리해, 하나가 바뀌어도 나머지 4개 설정과 로그인 성공 반환이 정상 동작하도록 강화했다 (하네스 `[Reflect]` 39 → 44개 호출부, `[Guarded]` 89 → 95개).
- `LoginSurface.LoginSteam`의 `LoginOutcome` 생성을 `[Guarded("LoginSurface.CreateOutcomeDirect")]` + 동적 생성자 탐색 폴백으로 분리했다.

### 성능
- `BmsConverter.Convert`에서 수천 개 오브젝트 루프마다 `ToLowerInvariant` + `Replace` 3회를 반복하던 `RoleOf`/`IsMusic`을 루프 전 `#WAV` 테이블 1회 사전 분류 캐시로 대체해 변환 중 임시 문자열 할당을 제거했다.
- `CustomSongs.FindIdIn`에서 `IndexOf(IdPrefix)` 위치를 기준으로 이후 구간만 검색해 앞부분 문자열 스캔을 줄였다.
- `PlayOverlay.KeyLabel`의 `user32.dll` `GetKeyNameTextW` P/Invoke 및 `StringBuilder` 결과를 `s_keyLabelCache`에 캐시했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 `#WAV` 큰따옴표 파일명 롱노트 변환 및 `PositionAfterSeconds` `NaN`/`Infinity` 방어 회귀 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 29차 감사(v1.5.0) 및 최신 하네스 수치로 동기화했다.

## [1.4.9] - 2026-11-29

### 수정 (버그 및 안정성)
- `CustomSongs.MakeFirstNoteChart`에서 첫 노트 탐색 시 음수·`NaN`·`Infinity` 위치를 제외하고, 템플릿 차트의 `endPosition`이 첫 노트 위치(`firstPos + 2`)보다 짧아 플레이 시작 직후 종료되지 않도록 최소 길이를 보장했다.
- `BmsConverter.Parse` / `Convert`에서 `#WAV` 키 폭(`width`) 확정 후 `#LNOBJ` 키 길이 불일치를 정규화하고, `#LNOBJ` 롱노트 구간 내부에 미완성 `openHold`가 겹쳐 고아 노트로 남지 않도록 방어했다.
- `MediaDuration.ReadOgg`에서 첫 페이지 버전 바이트(`headBuf[4] == 0`)를 확인해 손상 헤더의 잘못된 일련번호 추출을 막고, `FindBox`의 박스 크기 하한(`size <= 0`) 검증을 강화했다.

### 변경 (업데이트 내성)
- `SteamBypassPatches`의 `LoginProcedure.LoginAndLoadProfile` 내부 `SetupOfflineSession`(`RuntimeDatabase` 필드 설정)과 `TitleDirector.LoadPrologueScene`의 `LoadNextScene("MainMenu")`를 각각 독립된 `HookGuard` 키(`LoginProcedure.SetupOfflineSession`, `TitleDirector.LoadNextSceneDirect`)로 분리해, 업데이트로 해당 멤버가 바뀌어도 로그인 성공 반환과 프롤로그 스킵 패치 본체가 꺼지지 않도록 격리했다.

### 성능
- `CustomSongs.IsCustomSong`과 `ReadSongIdCached`가 `ResolveSongIdFromPtr`을 공유하도록 통합해, 커스텀 곡 판정 핫패스에서 `TryReadPointer`(`il2cpp_object_get_class`) 중복 호출을 제거했다.
- `AddressableKeyRedirect.Prefix`에서 등록 곡이 없을 때(`!CustomSongs.HasSongs`) 즉시 단락하고, 네이티브 UTF-16 스캔 통과 후 관리 문자열의 중복 `Contains` 검사를 생략했다.
- `PlayOverlay`의 `UpdateJudgmentBar`와 `UpdateKeyViewer`에서 대기/빈 프레임(`s_pending.Count == 0`, 틱·라벨 없음, 키 미바인딩)일 때 불필요한 순회와 버퍼 처리를 조기 단락했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 `#LNOBJ` 소문자/여분 길이 정규화 테스트 및 비표준 첫 페이지 버전 Ogg 헤더 방어 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 28차 감사(v1.4.9) 및 최신 하네스 수치로 동기화했다.

## [1.4.8] - 2026-11-29

### 수정 (버그 및 안정성)
- `CurtainBypassManager.DismissAllCurtains`, `Offline.ShouldBlockQuit`, `Offline.WarnThrottled`에 남아 있던 음수 초기값(`long.MinValue / 2`) 기반 시간 차이 계산을 `0` 초기값과 미초기화 명시 분리(`last > 0 && ...`)로 통일하여, 64비트 부호 있는 정수 산술 언더플로/오버플로 패턴을 전수 제거했다.
- `BmsConverter.TryDouble`과 `PositionAfterSeconds`에서 `NaN`·`Infinity` 및 음수 변속 위치 키(`-1`, `NaN`, `Infinity`)를 원천 차단하고, `#LNOBJ` 비교를 대소문자 무시(`StringComparison.OrdinalIgnoreCase`)로 보강했다.

### 변경 (업데이트 내성)
- `SteamBypassPatches`의 `UserSurface.GetUserProfile`(`Nickname`·`PlayerCode`)과 `RewardManager.Load`(`_newRewardMap`) 직접 접근을 `[Guarded]` 메서드로 분리하고 `UpdateResilience` 리플렉션 폴백을 추가해, 게임 업데이트로 프로퍼티 세터나 백킹 필드 형태가 바뀌어도 오프라인 모드가 유지되도록 보강했다 (하네스 `[Reflect]` 35 → 39개 호출부로 확대).

### 성능
- `BmsConverter.ReadDouble`에서 모든 숫자 노드에 `ToJsonString()` 문자열을 할당하던 경로를 `TryGetValue<double/int/long>` 무할당 우선 경로로 개선했다.
- `CustomCharts.Sanitize`에서 금지 문자가 없는 정상 파일명 키에 대해 `StringBuilder` 할당 없이 원본 문자열을 바로 반환하도록 단락했다.
- `CustomSongs.IsCustomSong`에 등록 곡 수 0건 빠른 단락을 일관화하고, `PlayOverlay.ShapeSprite` 캐시 상한을 64 → 128로 상향해 고배율/다형상 전환 시 불필요한 스프라이트 일괄 파괴를 완화했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 `ReadDouble`(`double`/`int`/`long`/`NaN`/`Infinity`) 및 `PositionAfterSeconds` 비정상 변속 키 방어 테스트를 추가했다.
- `PROGRESS.md`, `AGENTS.md`, `docs/update_resilience_audit.md`, `docs/chart_format.md`를 27차 감사(v1.4.8) 및 최신 하네스 수치 기준으로 동기화했다.

## [1.4.7] - 2026-11-29

### 수정 (버그 및 안정성)
- `CustomCharts.HasCustomChartFiles`에서 초기값 `long.MinValue`에 대해 `now - last`가 64비트 부호 있는 정수 오버플로로 음수가 되어 `< 5000` 조건이 항상 참이 되던 치명적 버그를 수정했다 (25차 회귀: `DumpCharts=false` 상태에서 기존 곡 커스텀 차트 `UserData\PLATiNALAB\CustomCharts\*.json` 오버라이드가 스캔되지 않던 문제 해결).
- `PlayOverlay.Reset`에서 `s_labelShown` 플래그만 `false`로 내리고 실제 TMP `enabled`를 끄지 않아, 이전 곡 판정 텍스트가 표시 중인 상태에서 재도전/곡 시작 시 새 곡 첫 노트를 칠 때까지 이전 판정 텍스트가 화면에 남던 버그를 수정했다 (22차 회귀).
- `BmsConverter.Parse`에서 `#BPMxx` 테이블의 `Infinity`·`NaN`·0 이하 값을 사전 필터링하여 비정상 BPM으로 인한 JSON 직렬화 예외를 차단하고, `#WAV` 키 길이가 1자리인 비정상 입력에도 오브젝트 폭이 최소 2를 유지하도록 방어했다.
- `CustomSongs.PrepareChart`에서 사용자 `chart.json`의 `bgms` 배열에 `null`이나 비객체 요소가 섞여 있어도 예외 없이 처리하도록 방어했다.

### 성능
- `SectionController.Initialize` 커스텀 패턴 판별에서 매직 넘버(`990000`)와 매 호출 `GroupId` 관리 문자열 할당을 제거하고 `CustomSongs.IsCustom`(`NativeField` 무할당 빠른 경로)으로 통합했다.

### 문서 및 검증
- 하네스 `PureLogicTests`에 `#BPMxx` `Infinity`/`NaN`/음수 JSON 직렬화 방어, 3자리 `#WAV` + 2자리 `08` 채널 변속, `hold_start`/`hold-end` 롱노트 키음 회귀 테스트를 추가했다.
- `README.md`, `PROGRESS.md`, `docs/hooks.md`, `docs/update_resilience_audit.md`, `AGENTS.md`의 구버전 빌드 ID(`25981392`) 및 패치/하네스 통계를 최신 빌드(`26909943`) 기준으로 전면 동기화했다.

## [1.4.6] - 2026-11-28

### 수정 (시간 측정 스로틀 안정성)
- `CustomCharts.HasCustomChartFiles` 및 `CurtainBypassManager.DismissAllCurtains`에서 초기 비교 시 `now - last` 계산이 언더플로되어 TTL/스로틀 체크가 비정상적으로 스킵되던 타이밍 버그를 수정했다 (변수에 스냅샷 후 조건문 안전 비교).

## [1.4.5] - 2026-11-27

### 수정 (BGA 재생 및 리소스 누수 차단)
- Unity VideoPlayer BGA 재생 시 `new Uri(path).AbsoluteUri` 대신 `Path.GetFullPath(path)`를 직접 전달하도록 수정했다. 파일 경로에 `#`(샤프), 공백, 유니코드 문자가 포함되어 있을 때 URL 인코딩(`%23`, `%20`)으로 인해 Windows Media Foundation 백엔드가 비디오 파일을 찾지 못하고 재생이 실패하던 문제를 완전히 해결했다.
- `CustomMedia.GetCover`에서 `Sprite.Create` 단계가 실패하거나 예외가 발생할 경우, 이미 메모리에 할당된 `Texture2D`가 고아 상태로 남아 GPU VRAM을 누수시키는 문제를 방지하기 위해 `try-catch` 블록으로 감싸 명시적 `Destroy(tex)`를 보장했다.
- BMS 파싱 시 동일 마디·동일 채널에 위치한 오브젝트들의 순서 안정성을 위해 `BmsObject`에 파싱 인덱스(`Index`)를 추가하고, 정렬 시 인덱스까지 대조하여 비결정적 순서 뒤바뀜을 차단했다.
- `song_ids.json` 로드 시 손상되거나 비정상적으로 큰 번호(1~99999 범위 밖)를 필터링하여 `PatternIndex` 계산 시 발생할 수 있는 정수 오버플로를 사전에 방지했다.

### 성능
- `SongOwnershipStore`에 `ConcurrentDictionary<string, int>`를 적용하여, 오프라인 모드 선곡 화면에서 모든 곡의 보유 상태를 반복 조회하는 핫패스(`TryGet`)를 완전 락 프리(Lock-Free)화하여 다중 스레드 경합을 완전히 제거했다.

## [1.4.4] - 2026-11-27

### 수정 (BMS 호환성 및 안정성)
- `#WAV` 키가 3자리 폭(001~999 등)인 BMS에서 채널 `08`(`#BPMxx` 변속)까지 3자리 폭으로 끊겨 변속이 누락되거나 왜곡되던 문제를 해결했다 (채널 03 및 08은 항상 2자리 폭 고정).
- 키음 파일명 기반 롱노트 역할 판정 시 공백뿐 아니라 언더스코어(`_`) 및 하이픈(`-`)도 정규화하여, `hold_start`, `hold-start`, `long_start`, `hold_end` 등의 파일명도 롱노트로 정상 인식한다.
- WAV 헤더 파싱 시 비정상 청크 오버플로로 인한 무한 루프 가능성을 방어했다.
- 게임 종료 결과 처리 시 `request.Judge`에 대한 널 가드를 추가하여 NRE를 방지했다.

### 성능
- 차트 핫리로드 수정 시각 확인(`StampOf`) 시 불필요한 `File.Exists` 중복 호출을 제거하고 바로 수정 시각을 조회하여 stat 디스크 시스템 콜을 50% 절감했다.
- 판정바 틱 만료 정리 시 전체 만료 상황에서 `RemoveRange` 대신 `Clear()`를 사용하여 불필요한 메모리 복사를 방지했다.

## [1.4.3] - 2026-11-26

### 변경 (업데이트 내성)
- 게임 업데이트(Steam Build `26909943`, `GameAssembly.dll` 107,589,120바이트)에 맞춰 내부 검증 기준 지문을 갱신했다.
- 미리듣기 컨트롤러 `PreviewSoundController.Stop` Prefix 훅을 추가하여, 미리듣기가 멈춘 뒤 이전 커스텀 곡의 잔류 참조를 즉시 정리한다 (메모리 누수 방지 및 공식 기반 곡 미리듣기 시 음원 오염 방지).
- 오버레이 리셋(`PlayOverlay.Reset`) 시 판정 라벨 표시 상태(`s_labelShown`)를 명시적으로 초기화하여 재도전/곡 시작 시 잔류 텍스트 깜빡임을 방지했다.

### 성능
- `CustomSongs.FindIdIn`에서 접두사(`hwa_`) 포함 여부를 먼저 확인하여, Addressables가 일반 에셋(수백~수천 개)을 로드할 때 불필요한 배열 순회를 O(1)로 단락시켰다.

## [1.4.2] - 2026-11-26

### 변경 (업데이트 내성)
- 판정바·키뷰어 오버레이가 게임 업데이트 등으로 120프레임 연속 오류를 내면 이번 실행 동안 끄고 오류 로그를 남긴다. 예전에는 생성이 도중에 실패하면 만들다 만 오브젝트가 프레임마다 쌓였고, 갱신 오류는 매 프레임 예외를 던졌다.

### 성능
- 커스텀 곡의 보유·잠금 판정마다 부르던 `SongInfo.Id` 게터(IL2CPP 호출 + 문자열 할당)를 포인터 캐시로 바꿨다. 곡 ID 캐시는 lock 없이 읽는다.
- 선곡 화면에서 커스텀 커버의 파일 수정 시각 확인을 커버당 1초에 한 번으로 줄였다 (커버 파일을 바꾸면 최대 1초 뒤 반영).

## [1.4.1] - 2026-11-25

### 변경 (업데이트 내성)
- `OfflineMode=1`에서 오프라인 기동에 꼭 필요한 패치(스팀 SDK 초기화·로그인·인증 토큰·미로그인 팝업·종료)가 게임 업데이트로 빠지면 시작 로그에 `[Health] 오프라인 모드 필수 패치 누락`과 대처법(`OfflineMode=0`)을 남긴다. 하네스 `[Required]`가 이 목록의 이름도 대조한다.
- 오프라인 모드의 "로그인 완료 전" 종료 차단에 시작 후 180초 상한을 뒀다. 업데이트로 로그인 우회·선곡 화면 훅이 모두 꺼지면 메뉴 종료가 영영 막힐 수 있었다.
- `Application.Quit(int)` 오버로드도 `Quit()`과 같은 정책으로 막는다.
- `song_ids.json`·`song_ownership.json` 저장에서 `File.Replace`를 지원하지 않는 볼륨(FAT32·네트워크 드라이브 등)이나 `.bak`이 잠긴 경우 덮어쓰기 저장으로 넘어간다 (예전에는 저장 자체가 실패).

### 성능
- 오프라인 모드에서 선곡 화면 스크롤 중 1초마다 씬 전체 `FindObjectsOfType`를 두 번 돌던 커튼 정리를, 직전 정리에서 잔류 커튼이 없었으면 다음 씬 전환까지 건너뛴다.
- 오프라인 모드의 더미 응답 로그(소셜·보상·해금·로그인)는 훅마다 한 번만, 서버 오류 팝업 차단 경고는 종류마다 10초에 한 번(생략 건수 표시)만 남긴다. 모든 API 호출이 실패하는 오프라인 환경에서 `Latest.log` 쓰기가 몰리던 것을 줄였다.

## [1.4.0] - 2026-11-25

### 추가
- **오프라인 독립 실행 모드 (`config.txt` `OfflineMode=1`, 기본 꺼짐)**: 스팀 클라이언트·로그인·게임 서버 없이 실행. 스팀 SDK·로그인·보상·소셜 API 우회, 서버 오류 팝업 차단, 프롤로그·튜토리얼 건너뛰기, 닫힌 채 남는 씬 전환 커튼 정리. 닉네임·ID는 `OfflineNickname`/`OfflineUserId`.
- 공식 곡 보유·해금 기록(`UserData\PLATiNALAB\song_ownership.json`): 온라인 실행 때 게임이 답한 값을 기록하고, 오프라인 모드에서 그대로 재현한다. 기록이 없는 곡은 잠긴 상태로 보인다.
- 하네스 `[Offline]` 검사(오프라인 전용 패치의 게이트 누락 검출)와 회귀 테스트 `JsonMapFile`·`SongOwnership`.

### 변경
- 직전 커밋(decf3b7)에서 모든 사용자에게 무조건 걸리던 스팀/서버 우회를 `OfflineMode=1`일 때만 동작하도록 바꿨다. 꺼져 있으면(기본) v1.3.0과 같이 스팀·서버는 게임 원본, 커스텀 곡만 로컬 처리.
- 모든 공식 곡(유료 DLC 포함)을 무조건 해금하던 동작을 제거했다. 오프라인에서는 온라인에서 기록한 보유 상태만 재현한다.
- 오프라인 모드에서 `Application.Quit`은 로그인 전·서버 오류 팝업을 막은 직후 15초 동안만 막는다 (예전에는 항상 막혀 게임 메뉴로 종료할 수 없었다).
- `song_ids.json` 읽기·저장을 공용 `JsonMapFile`로 옮겼다 (동작 동일: 교체 저장, `.bak`, 손상 시 `.corrupt` 보관 후 복구).

### 수정
- `SendGameEnd` 훅이 꺼지면(게임 업데이트 등) 커스텀 곡 결과가 서버로 갈 수 있던 회귀 (`LastStarted` 판정 복원).
- 필수 패치가 빠져 커스텀 곡 주입이 꺼진 상태에서도 커스텀 곡 로컬 세션을 만들던 회귀 (`CustomSongsAllowed` 확인 복원).
- 공개 DLL에 제작자의 스팀 ID·닉네임이 하드코딩돼 있던 문제.

### 성능
- 선곡 화면에서 곡을 넘길 때마다 씬 전체 `FindObjectsOfType`을 두 번 돌던 커튼 정리를 오프라인 모드에서만, 1초에 한 번으로 제한.
- 보유 기록용 곡 ID는 게터 대신 IL2CPP 문자열 포인터 캐시로 읽고, 파일 저장은 변경 3초 뒤 한 번으로 묶는다.

## [1.3.0] - 2026-11-23

### 변경 (업데이트 내성)
- MelonLoader 자동 `PatchAll`을 끄고(`[assembly: HarmonyDontPatchAll]`) `SafePatcher`가 `[HarmonyPatch]` 클래스를 하나씩 격리해 적용한다. 예전에는 게임 업데이트로 훅 하나(대상 메서드 삭제·오버로드 모호·인자 이름 변경)가 실패하면 그 뒤 패치가 전부 빠져, 무관한 기능까지(필수 패치가 뒤에 있으면 커스텀 곡 전체가) 꺼졌다. 실패한 클래스는 `[SafePatcher] … 적용 실패` 로그로 남고, 필수 패치 누락은 이전처럼 `[Health]`가 판단한다.
- 하네스 `[SafePatch]` 검사 추가: 자동 `PatchAll`이 다시 켜지거나 `SafePatcher`가 빠지면 실패한다.

### 수정
- 곡 폴더의 `music.wav`(`audio.wav`·`song.wav`·`bgm.wav`·`音乐.wav`·`音频.wav`)를 찾지 못해 기반 곡 음원이 나오던 문제. WAV 재생·길이 읽기는 이미 지원했지만 파일 탐색 목록에 `.ogg`만 있었다. 같은 이름이면 `.ogg`가 우선.
- `MediaDuration.ReadWav`에서 `data` 청크가 `fmt ` 청크보다 먼저 오는 WAV도 길이를 읽도록 보강, BMS `#SETRANDOM n` 분기 값 반영 및 `PlayOverlay` 초기 라벨 `enabled` 상태 동기화 (18차).

### 성능
- 판정바·키뷰어: 매 프레임 틱(최대 32개)마다 부르던 `Mathf.*`, `new Color/Rect/Vector2`, `Rect.x` 같은 Unity 값 형식 헬퍼(전부 `il2cpp_runtime_invoke`)를 `MathF`·필드 직접 대입으로 바꿨다. `Image.enabled` 게터와 오버레이 `== null`·`Screen.width/height`도 매 프레임 대신 관리 플래그와 30프레임 간격 확인으로 줄였다. 모양 스프라이트(알약·다이아몬드) 생성도 픽셀마다 IL2CPP 호출을 하지 않는다.
- `SongCategoryResourceCollection.GetDataSet` 훅이 모든 카테고리 키에서 먼저 하던 Unity `== null` 비교를 키 비교 뒤로 옮기고, `SoundData.FromHEAudioClip`·`DetermineRunning` 해제 경로의 `== null`을 참조 비교로 바꿨다.
- 선곡 화면을 열 때마다 남던 `SongListBuilder.BuildNameBanners` 로그를 `DiagnosticLogs=1`일 때만 남긴다.

## [1.2.1] - 2026-11-23

### 수정
- 음원·영상 길이에 맞춰 `endPosition`을 늘릴 때 초기 BPM 하나로만 계산해, 뒤쪽에서 BPM이 빨라지는 곡이 중간에 끝나던 문제 (`BmsConverter.PositionAfterSeconds`가 BPM 변속을 구간별로 반영).
- BMS에서 같은 위치·레인에 겹친 노트가 그대로 변환되던 문제 (하나로 합침), `info.txt` `lanes`를 5개 이상 적으면 key 5 이상 노트가 생기던 문제 (앞 4개만 사용).
- 커버 파일을 읽다 실패(잠김·저장 중)하면 파일을 수정하기 전까지 다시 시도하지 않던 문제.
- `chart.json`에 `bgms`가 없거나 `initialBpm`·`endPosition`·`bgms[].position`이 문자열 숫자면 음원·영상 길이 연장이 예외로 통째로 빠져 곡이 기반 곡 길이에서 끝나던 문제 (`BmsConverter.ReadDouble`로 형식과 무관하게 읽음).
- BMS `#ELSE`/`#ELSEIF` 분기 노트가 1번 분기와 함께 들어가 겹치던 문제, `#IFEND`가 분기를 닫지 못해 뒤쪽 노트가 모두 빠질 수 있던 문제.
- 같은 위치·레인에 단노트와 롱노트 시작이 겹치면 둘 다 남던 문제 (더 긴 노트 하나로 합침).
- `#BPM 0`(또는 음수)이 그대로 `initialBpm`이 되던 문제 (기본 130 유지).
- 오토 플레이 중 설정 저장(`InGameSettingManager.Save`)이 예외로 끝나면 오토 플레이 값이 다시 걸리지 않던 문제 (Postfix → Finalizer).

### 변경
- 시작 로그의 버전 문자열을 `MelonInfo`에서 읽도록 수정 (1.2.0인데 `v1.1.0`으로 찍히던 하드코딩 제거).
- 하네스 회귀 테스트 추가: `BmsOverlapHold`, `BmsElse`, `BmsZeroBpm`, `ReadDouble`.

## [1.2.0] - 2026-11-22

### 추가
- `config.txt`에 `OverlayScale`(기본 1, 0.5~4): 판정바·키뷰어의 막대·글자·키 칸 크기 배율. 4K 등 고해상도에서 작아 보이는 문제 대응.
- BMS `#RANDOM` / `#IF` / `#ENDIF` 처리: 항상 1번 분기만 변환하고 경고 로그를 남긴다 (예전에는 모든 분기가 한꺼번에 들어가 노트가 겹쳤다).
- WAV 음원 길이 읽기(`MediaDuration.Audio`): RIFF 헤더면 WAV, 아니면 Ogg Vorbis로 길이를 읽어 `endPosition`을 늘린다.
- 하네스 회귀 테스트: WAV 길이, `#RANDOM` 분기.
- `CHANGELOG.md`, `tools/release.ps1`(빌드 → 하네스 → 압축 → GitHub 릴리즈).

### 변경
- 음원·영상 길이를 읽지 못하면 경고 로그를 남긴다 (예전에는 조용히 기반 곡 길이에서 곡이 끝났다).
- `CustomSongs.IsCustomId`가 `hwa_` 접두사에 더해 등록된 커스텀 곡 ID인지까지 확인한다 (공식 곡 ID가 우연히 `hwa_`로 시작해도 잠금·보유 판정이 바뀌지 않는다). 일반 곡은 접두사 검사에서 할당 없이 끝난다.
- `global using`을 `mod/GlobalUsings.cs`로 이동, 쓰이지 않던 `AddressableKeyRedirect.PatchedCount` 삭제.

## [1.1.0] - 2026-11-18 ~ 2026-11-20

### 추가
- 곡 번호 영속화(`UserData\PLATiNALAB\song_ids.json`): 폴더를 추가·삭제해도 기존 곡의 ID·패턴 번호가 바뀌지 않는다. 임시 파일 교체 저장, `.bak` 직전본, 손상 시 `.corrupt` 보관.
- BMS 헤더(`#TITLE`, `#ARTIST`, `#BPM`, `#PLAYLEVEL`)로 `info.txt`에 없는 메타 자동 보완.
- 설정 파일 오류 경고(알 수 없는 키, 잘못된 값, 범위 밖 값).
- 진단 로그 패치를 `DiagnosticLogs=1`일 때만 수동 적용 (`mod/DiagnosticPatches.cs`).
- 오프라인 하네스 `PureLogicTests`(BMS 변환, 인코딩 감지, 미디어 길이).
- 8~13차 업데이트 내성 감사: `[PatchArgs]`·`[Reflect]`·`[GuardKey]`·`[Mark]`·`[Fingerprint]` 등 기계 검사 (`docs/update_resilience_audit.md`).

### 수정
- MP4 길이 미정·비표준 `mvhd`, 과장 UTF-8 오판, 탭 구분 BMS 헤더, 판정 라벨 그림자 순서, Ogg 길이 오판.

## [1.0.0] - 2026-10-30 ~ 2026-11-16

- 커스텀 카테고리·`hwa\` 폴더 곡, 커버/음원/BGA 교체, BMS → PPP 변환, 오프라인 세션(서버 호출 우회), 판정바·키뷰어·오토 플레이·올 퍼펙트, 다국어 인코딩, 업데이트 내성(`HookGuard`, `ModHealth`) 초기 구현과 1~7차 감사.
