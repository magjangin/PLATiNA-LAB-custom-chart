[한국어](hooks.md) · [English](../docs-en/hooks.md) · [日本語](../docs-ja/hooks.md) · [简体中文](../docs-zh-CN/hooks.md)

# PLATiNA LAB 후킹 명세서 (Hooks)

Unity 6 (`6000.3.28f1`) IL2CPP 기반 어셈블리(`Il2CppPlatinaLab.Main.dll`, `Il2CppPlatinaLab.DataModel.dll`, `Il2CppHighendGames.HEAudio.dll`, `Il2CppR3.dll`, `Unity.Addressables.dll`)에서 현재 모드가 실제로 후킹하는 메서드 목록입니다.

> **검증 기준:** Build `27621406` (`GameAssembly.dll` 110,165,504바이트), v1.10.0, `[HarmonyPatch]` 68개(오프라인 전용 45개 포함) + 동적 `Locate` 3건 + 선택 진단 패치 4건.
> **필수 패치(`ModHealth.s_requiredPatches`)**는 굵게(**필수**) 표기했습니다. 필수 패치가 하나라도 누락되면 커스텀 곡 주입이 자동으로 꺼집니다.

---

## 1. 차트 파싱 & Addressables 리소스 주소 치환

| 클래스 | 메서드 | 패치 위치 / 파일 | 역할 |
| :--- | :--- | :--- | :--- |
| `PatternParser` | **`Parse(PatternPlayer, Stream)`** (**필수**) | Prefix + Finalizer (`CustomCharts.cs`) | 커스텀 곡(BMS/JSON) 및 기존 곡 차트 오버라이드 스트림 교체 |
| `PatternParser` | **`Parse(Stream)`** (**필수**) | Prefix (`CustomCharts.cs`) | `Parse(PatternPlayer, Stream)` 경유 외 단독 스트림 파싱 처리 (`CustomSongs.Current?.Key` 커스텀 곡 교체 포함) |
| `IResourceLocator` 구현체 3종 (`DynamicResourceLocator`, `ResourceLocationMap`, `ContentCatalogData+ResourceLocator`) | **`Locate(Object, Type, out IList)`** (**필수**, 동적 패치) | Prefix (`AddressableKeyRedirect.cs`) | 문자열 키의 커스텀 곡 ID(`hwa_NNN`)를 기반 곡 ID로 치환 (UTF-16 네이티브 빠른 경로) |

---

## 2. 커스텀 곡 주입, 카테고리 & 잠금 우회

| 클래스 | 메서드 | 패치 위치 / 파일 | 역할 |
| :--- | :--- | :--- | :--- |
| `PatternRepository` | **`BuildPatterns()`** (**필수**) | Prefix (`CustomSongPatches.cs`) | 게임이 곡 색인을 만들기 직전에 원본 카탈로그(`SongCatalog`·`PatternCatalog`·`SongMetaDataCatalog`)의 배열에 `hwa\` 커스텀 곡을 이어 붙인다 |
| `SongService` | **`ApplyUserSongs(...)`** (**필수**) | Prefix (`SongAvailability.cs`) | 서버가 준 보유 곡 사전에 커스텀 곡을 "사용 가능·보유"로 추가. 공식 곡은 온라인이면 상태를 `SongOwnership`에 기록 (`OfflineMode=1`에서는 기록을 `ApplyOfflineDirect`로 재현, 없으면 잠김) |
| `SongListCategoryDataManager` | `CreateCaches(...)` | Prefix (`CustomSongPatches.cs`) | 선곡 화면에 `custom` 카테고리 탭 추가 |
| `SectionCache` | **`Init()`** (**필수**) | Postfix (`CustomSections.cs`) | 게임이 구간 표(패턴 번호 → 구간 배열)를 읽은 직후 커스텀 패턴의 구간을 넣는다. 표에 없으면 결과 화면이 예외로 멈춘다 |
| `SongCategoryResourceCollection` | `GetDataSet(string)` | Postfix (`CustomSongPatches.cs`) | `custom` 카테고리 UI 리소스 세트 생성 (`CreateDirect` + 리플렉션 폴백) |

---

## 3. 커스텀 미디어 (커버 · BGM/미리듣기 · BGA)

| 클래스 | 메서드 | 패치 위치 / 파일 | 역할 |
| :--- | :--- | :--- | :--- |
| `CoverManager` | `GetCoverSprite(string)` | Postfix (`CustomMedia.Patches.cs`) | 커스텀 곡 커버 이미지 교체 (LRU 24개 캐시, Unity 6 icall 이중 래퍼) |
| `CoverManager` | `Display(...)` | Prefix (`CustomMedia.Patches.cs`) | 선곡·상세 화면의 커버를 커스텀 이미지로 바로 표시 (비동기 로드를 취소하고 스프라이트 지정) |
| `PreviewSoundController` | `Play(string)` | Prefix (`CustomMedia.Patches.cs`) | 미리듣기 중인 커스텀 곡 추적 및 미디어 캐시 갱신 |
| `PreviewSoundController` | `Stop()` | Prefix (`CustomMedia.Patches.cs`) | 미리듣기 중단 시 잔류 `PreviewSong` 참조 즉시 해제 (음원 오염·캐시 방출 차단 방지) |
| `SoundData` | `FromHEAudioClip(HEAudioClip, bool, Action)` | Prefix (`CustomMedia.Patches.cs`, 미사용 `isLooping` 인자 미바인딩) | 미리듣기·인게임 BGM을 `music.ogg`/`music.wav` 기반 `HEAudioClip`으로 교체 (LRU 8개 캐시) |
| `SoundData` | `Dispose()` | Prefix + Postfix (`SoundReleaseGuard.cs`) | 게임이 같은 음원을 두 번 해제하지 못하게 한다. 두 번째 해제가 같은 자리에 새로 잡힌 다른 소리를 꺼서 다시 하기 뒤 가끔 음악만 안 나왔다 (게임 원본 결함, 온라인·공식 곡에도 적용) |
| `BGAPlayer` | `SetClip(...)` | Postfix (`CustomMedia.Patches.cs`) | 커스텀 곡 BGA를 `video.mp4` URL 모드로 전환 (Unity 6 `set_url_Injected` 이중 래퍼) |

---

## 4. 오프라인 세션 (서버 통신 차단 & 로컬 결과)

| 클래스 | 메서드 | 패치 위치 / 파일 | 역할 |
| :--- | :--- | :--- | :--- |
| `InGameSurface` | **`RequestGameStart(int)`** (**필수**) | Prefix (`OfflineSession.cs`) | 커스텀 패턴(및 `OfflineMode=1`의 모든 패턴) 시작 시 서버 호출 차단 및 로컬 세션 발급 |
| `InGameSurface` | **`RenewGameSession(string)`** (**필수**) | Prefix (`OfflineSession.cs`) | 로컬 세션 토큰(또는 `OfflineMode=1`)의 갱신 요청을 로컬 성공 응답으로 처리 |
| `InGameSurface` | **`SendGameEnd(GameEndResult, Pattern)`** (**필수**) | Prefix (`OfflineSession.cs`) | 커스텀 곡(및 `OfflineMode=1`의 모든 곡) 결과 서버 전송 차단, `AccuracyV2Formula`/`MasteryV2Formula`로 로컬 결과 생성. 훅이 꺼져도 `LastStarted`가 커스텀이면 서버로 보내지 않음 |
| `PlayDirector` | `Exit(bool)` | Prefix + Postfix (`OfflineSession.cs`) | 곡 나가기 시 오버레이·오토 플레이·현재 곡 상태 정리 |

---

## 5. 플레이 보조 & 오버레이 (오토 플레이 · 올 퍼펙트 · 판정바 · 키뷰어)

| 클래스 | 메서드 | 패치 위치 / 파일 | 역할 |
| :--- | :--- | :--- | :--- |
| `PlayDirector` | `Awake()` | Prefix (`PlayAssist.cs`) | `config.txt` 핫리로드, 오버레이 초기화, 오토 플레이 준비 (커스텀 곡·`OfflineMode=1`에서만) |
| `PlayDirector` | `OnDestroy()` | Postfix (`PlayAssist.cs`) | 오버레이 비활성화, 오토 플레이 정지, `ModHealth.ReportPlay()` 호출 |
| `PatternPlayer` | `ProcessJudgeResult(JudgeResult)` | Prefix (`PlayAssist.cs`) | 판정바 오차 수집 및 커스텀 곡 전용 올 퍼펙트(`PerfectHigh`) 적용 |
| `PatternPlayer` | `ProcessTickResult(JudgmentType)` | Prefix (`PlayAssist.cs`) | 커스텀 곡 전용 롱노트 틱 올 퍼펙트(`PerfectHigh`) 적용 |
| `PatternPlayer` | `ProcessInputEvent(InputEvent)` | Prefix (`PlayOverlay.KeyViewer.cs`) | 키뷰어 원시 키코드 입력 상태 수집 |

- **오토 플레이:** 게임의 Extra 설정이 빌드 `27621406`에서 없어져 훅이 아니라 `PlayAssist.Update`(매 프레임)가 `PatternPlayer.EnqueueInput(키, 누름, 노트 시각)`을 직접 부른다. 판정은 넘긴 시각으로 계산되므로 프레임 속도와 무관하다.

*참고 (`JudgmentType` 열거형)*: `Undefined`(0), `PerfectHigh`(1), `Perfect`(2), `Great`(3), `Good`(4), `Miss`(5).

---

## 6. 선택 진단 패치 (`DiagnosticPatches.cs`, `DiagnosticLogs=1`일 때만 수동 적용)

평소에는 후킹하지 않으며, `SaveCustomKey\config.txt`에서 `DiagnosticLogs=1`을 켤 때만 `AccessTools.TypeByName`으로 개별 적용됩니다.

- `PlayDirector.TrySaveScoreAndGameOver` (Prefix)
- `ErrorDialogCollection.APIServerError` (Prefix)
- `PatternPlayer.SetPatternDataToPlay` (Prefix)
- `SongListQuery.Filter` (Postfix)

---

## 7. 오프라인 독립 실행 모드 (`OfflineMode=1`일 때만, `[OfflineOnly]`)

모든 Prefix/Postfix 첫 줄에서 `Offline.Enabled`(시작 시 한 번 읽은 값)를 확인하고, 꺼져 있으면 게임 원본을 그대로 실행한다. 하네스 `[Offline]`이 빌드된 DLL의 IL에서 이 확인이 있는지, 스팀·플랫폼 타입을 겨냥한 패치에 `[OfflineOnly]`가 붙었는지 검사한다.

오프라인 필수 패치(`ModHealth.s_offlineRequiredPatches`, **8종**: `SteamAPI.Init`/`InitEx`/`RestartAppIfNecessary`, `LoginProcedure.LoginAndLoadProfile`, `Platform.GetAuthToken`, `ErrorDialogCollection.ShowNotLoggedInDialogAndRestart`, `Application.Quit()`/`Quit(Int32)`)가 빠지면 `OfflineMode=1`일 때 시작 로그에 `[Health] 오프라인 모드 필수 패치 누락`이 남는다 (커스텀 곡 주입은 끄지 않음). 하네스 `[Required]`가 이 이름도 대조한다 (20·36차).

| 대상 | 패치 / 파일 | 역할 |
| :--- | :--- | :--- |
| `SteamAPI.Init` / `InitEx` / `RestartAppIfNecessary` / `IsSteamRunning` / `RunCallbacks`, `SteamUser.GetSteamID` / `BLoggedOn` / `GetAuthTicketForWebApi`, `InteropHelp.TestIfAvailableClient`, `Platform.PlatformUserId` / `GetAuthToken` | Prefix (`SteamBypassPatches.cs`) | 스팀 클라이언트 없이 SDK 초기화·사용자 ID 성공 처리 (`OfflineUserId`) |
| `LoginProcedure.LoginAndLoadProfile`, `LoginInitialize.Init`, `LoginSurface.LoginSteam`, `UserSurface.GetUserProfile` / `GetUnlockedFeatures`, `ContentsSurface.GetContentsAvailability` | Prefix (`SteamBypassPatches.cs` / `.Endpoints.cs`) | 로그인 성공 + `RuntimeDatabase` 오프라인 프로필(`OfflineNickname`), 해금 기능·카탈로그 권한 빈 응답. 로그인 완료 시 `Offline.NoteBootCompleted` |
| `RewardManager.Load` / `FetchAllUnlockStates`, `PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI`, `SocialSurface.GetScoreRecordsOfFocusedUsers` / `GetFollowingList` | Prefix (`SteamBypassPatches.GameFlow.cs`) | 보상·소셜 API를 완료된 빈 결과로 (무한 대기 방지). 성공 로그는 훅마다 한 번(`Offline.LogOnce`) |
| `HttpRequestInterceptor.IsCriticalError` / `HandleCriticalError`, `ErrorDialogCollection.FatalAPIServerError` / `APIServerError` / `ShowErrorForCode`(int·SurfaceResult) / `ShowNotLoggedInDialogAndRestart` / `ShowMaintenanceDialogAndQuit` | Prefix (`SteamBypassPatches.Endpoints.cs`) | 서버 오류 팝업·재시작·종료 차단. 막을 때마다 `Offline.NoteBlockedError`, 경고 로그는 키마다 10초에 한 번(`Offline.WarnThrottled`) |
| `Application.Quit()` / `Quit(int)` | Prefix (`SteamBypassPatches.GameFlow.cs`) | `Offline.ShouldBlockQuit`: 로그인 완료 전(시작 후 최대 180초)이거나 오류 차단 후 15초 — 그 안에서 1.5초 뒤 다시 종료하면 허용(51차) 안일 때만 막는다 (사용자의 메뉴 종료는 허용). `Quit(int)`는 20차 추가. 차단 경고는 분기별로 종료 가능 조건을 안내(124차) |
| `StoryManager.IsPrologueFirstHalfRead` / `IsPrologueSecondHalfRead` / `IsStoryRead`, `TitleDirector.LoadPrologueScene`, `TutorialLauncher.Enter`, `StorySequenceDirector.AskTutorialAndProceed` / `LoadTutorialScene` | Prefix (`SteamBypassPatches.GameFlow.cs`) | 프롤로그·튜토리얼 건너뛰기 |
| `AiringCurtainController.Leave`, `FadingCurtainController.Leave`, `SongSelectDirector.Awake` / `OnSceneVisible`, `SongSelectDirector.RefreshSongView` | Postfix (`CurtainBypassPatches.cs`, `RefreshSongView` 인자 미바인딩) | 닫힌 채 남은 `ACCESSING..` 커튼 비활성화. `RefreshSongView` 경로는 1초에 한 번, 그리고 직전 정리에서 잔류 커튼이 없었으면 다음 씬 전환 신호(`Awake`·`OnSceneVisible`·`Leave`)까지 씬 전체를 찾지 않는다 (20차) |

---

## 8. 초기 분석 후 사용하지 않은 후보 (참고)

- `PatternPlayer.SetMainTrackToPlay` / `PreviewSoundController` 로더 / `SoundData..ctor`: 패치 미발동 또는 IL2CPP 백엔드 초기화 실패 → `SoundData.FromHEAudioClip`으로 대체.
- `PlayDirector.LoadGame`: `LoadTargetPattern`에 인라인되어 미발동 → `IResourceLocator.Locate` 키 치환으로 대체.
- `InputStateMachine.Interpret`: 호출부 인라인 → `PatternPlayer.ProcessInputEvent`로 대체.
- `PatternPlayer.EvaluateVideo` / `UpdateFastSlow`: `BGAPlayer.SetClip` / `ProcessJudgeResult`로 충분해 미사용.
