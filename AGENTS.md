# PLATiNA LAB Modding Handover & Project Context

## 1. 대상 게임 버전 & 환경 정보
- **게임명:** PLATiNA LAB (Steam App ID: `3430470`)
- **Steam Build ID / 지문:** `26909943` / `GameAssembly.dll` `107,589,120`바이트 (`ModHealth`가 `appmanifest_3430470.acf`의 `buildid`와 실제 파일 크기를 이중 확인 — `.acf` 자동 업데이트 차단·DepotDownloader 복사본 환경 대비)
- **Unity 버전:** `6000.3.28f1`
- **스크립팅 백엔드:** IL2CPP (metadata v39)
- **모드 로더:** MelonLoader 0.7.3 Open-Beta (`net6` 런타임)

---

## 2. 디컴파일 & 덤프 산출물 경로
- **Dummy DLL 원본:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\dummy_dll`
- **MelonLoader Interop 어셈블리:** `H:\steam\steamapps\common\PLATiNA LAB\MelonLoader\Il2CppAssemblies`
- **`ilspycmd` 디컴파일 소스 코드:**
  - `H:\source\repos\PLATiNA LAB-unity-il2cpp\src_dummy\Main` (`Il2CppPlatinaLab.Main.dll`)
  - `H:\source\repos\PLATiNA LAB-unity-il2cpp\src_dummy\DataModel` (`Il2CppPlatinaLab.DataModel.dll`)
- **실행 로그:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\logs\`
- **런타임 데이터 경로 (게임 폴더 기준):** `hwa\`(커스텀 곡), `SaveCustomKey\config.txt`(설정 핫리로드), `UserData\PLATiNALAB\song_ids.json`(곡 ID 영속화)·`song_ownership.json`(공식 곡 보유·해금 기록, 19차) — 둘 다 `JsonMapFile`로 임시 파일 교체 저장·`.bak` 직전본·손상 시 `.corrupt` 보관·시작 때 잠겨 못 읽으면 덮어쓰지 않음(62차) — ·`ChartDump\`·`CustomCharts\`
- **오프라인 인터롭 하네스:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\interop-harness` (`dotnet run -c Release`, 종료 코드 0 = 통과)
- **후킹 명세서:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\hooks.md`
- **차트(PPP JSON) 형식 & 커스텀 차트 사용법:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\chart_format.md`
- **업데이트 내성 감사 & 감사 이력(1~69차):** `H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\update_resilience_audit.md`

---

## 3. 아키텍처 & 코딩 규칙

> 원문 전체는 [docs/handover/architecture-and-conventions.md](docs/handover/architecture-and-conventions.md)로 옮겼습니다 (2026-12-01, 무손실 분리).

---

## 4. 핵심 후킹 타깃 클래스 & 메서드 시그니처
- `PatternParser.Parse(PatternPlayer, Stream)` / `Parse(Stream)`: 차트 Stream 교체.
- `PatternPlayer.ProcessJudgeResult(JudgeResult)` / `ProcessTickResult(JudgmentType)`: 판정바 수집 & 커스텀 곡 올 퍼펙트.
- `PatternPlayer.ProcessInputEvent(InputEvent)`: 키뷰어 입력 수집.
- `PatternPlayer.DetermineRunning()`: 커스텀 곡 클리어 연출 타이밍 보류.
- `SongListBuilder.BuildNameBanners()` / `CategoryCacheFactory.CreateAll()`: 커스텀 곡·카테고리 주입.
- `SongInfo.IsHiddenFromDefaultList` / `IsAvailable` / `IsNotOwned` / `IsLock` / `IsNewSongMarkTarget`: 커스텀 곡 잠금/보유 우회, 공식 곡은 온라인 기록(Postfix) / 오프라인 재현(Prefix, `SongOwnership`).
- `InGameSurface.RequestGameStart` / `RenewGameSession` / `SendGameEnd`: 커스텀 곡(및 `OfflineMode=1`의 공식 곡) 로컬 세션 및 로컬 결과 생성 (`mod/OfflineSession.cs`).
- `StoryManager.IsPrologueFirstHalfRead` / `IsPrologueSecondHalfRead` / `IsStoryRead` & `TitleDirector.LoadPrologueScene` & `TutorialLauncher.Enter` & `StorySequenceDirector.AskTutorialAndProceed` / `LoadTutorialScene`: 프롤로그 스토리 및 튜토리얼 스킵 (`mod/SteamBypassPatches.cs`).
- `CoverManager.GetCoverSprite` / `SoundData.FromHEAudioClip` / `BGAPlayer.SetClip`: 커스텀 미디어.
- `SteamAPI.Init` / `InitEx` / `RestartAppIfNecessary` / `IsSteamRunning` / `RunCallbacks` & `SteamUser.GetSteamID` / `BLoggedOn` / `GetAuthTicketForWebApi` & `InteropHelp.TestIfAvailableClient` & `Platform.PlatformUserId` / `GetAuthToken` & `LoginProcedure.LoginAndLoadProfile` & `LoginInitialize.Init` & `LoginSurface.LoginSteam` & `UserSurface.GetUserProfile` / `GetUnlockedFeatures` & `ContentsSurface.GetContentsAvailability` & `RewardManager.Load` / `FetchAllUnlockStates` & `PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI` & `SocialSurface.GetScoreRecordsOfFocusedUsers` / `GetFollowingList` & `Application.Quit()`/`Quit(int)` & `HttpRequestInterceptor.IsCriticalError` / `HandleCriticalError` & `ErrorDialogCollection.FatalAPIServerError` / `APIServerError` / `ShowErrorForCode` / `ShowNotLoggedInDialogAndRestart` / `ShowMaintenanceDialogAndQuit` (`mod/SteamBypassPatches.cs`, 전부 `[OfflineOnly]`): `OfflineMode=1`일 때만, 오프라인 독립 사본을 위한 스팀 SDK, 로그인 인증(`LoginResultType.Success` + `RuntimeDatabase` 오프라인 프로필 구성), 카탈로그/기능 해금 및 보상 로딩 더미 완료 반환, 소셜/친구 랭킹 보드 더미 빈 데이터 반환 및 오류성 종료(`Application.Quit`, 로그인 전·오류 차단 후 15초 — 그 안에서 1.5초 뒤 다시 종료하면 허용(51차)) 차단, 가짜 `LoginOutcome`/`UserProfile` 반환, HTTP 치명적 에러 및 미로그인/서버 다이얼로그 차단 우회.
- `AiringCurtainController.Leave` / `FadingCurtainController.Leave` & `SongSelectDirector.Awake` / `OnSceneVisible` & `DetailViewerManager.SetSong` & `SectionController.Initialize` (`mod/CurtainBypassPatches.cs`, `SectionController` 외 `[OfflineOnly]`): 씬 전환 시 닫힌 ACCESSING.. 아이캐치 커튼이 열리지 않고 멈추는 현상 해소, 선곡 화면 진입 및 곡 변경 시 잔류 커튼 즉시 비활성화(`SetActive(false)`, 곡 변경 경로는 1초 스로틀 + 직전 정리에서 잔류가 없으면 다음 씬 전환 신호까지 스캔 생략), 커스텀 곡의 섹션 캐시 미등록 에러 방어.

---

## 5. 시도했다가 실패한 것들 (Dead Ends / Failed Attempts)

> 원문 전체는 [docs/handover/dead-ends.md](docs/handover/dead-ends.md)로 옮겼습니다 (2026-12-01, 무손실 분리).

---

## 6. 빌드 명령 및 Mods 배포 경로
- **빌드 명령:**
  ```powershell
  dotnet build "H:\source\repos\PLATiNA LAB-unity-il2cpp\mod\PLATiNALAB.Mod.csproj" -c Release
  ```
  (다른 경로에 게임이 있으면 `-p:GameRoot="C:\...\PLATiNA LAB"` 지정)
- **배포 경로:** `PostBuild`가 `$(GameRoot)\Mods\PLATiNALAB.Mod.dll`로 자동 복사 (게임 실행 중 잠김 시 경고 후 계속).
- **오프라인 하네스:** `dotnet run --project "H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\interop-harness" -c Release`
- **릴리즈 배포 (v1.2.0부터):** `Core.cs`의 `MelonInfo` 버전과 `CHANGELOG.md`를 갱신·커밋한 뒤 `tools\release.ps1`(검증) → `tools\release.ps1 -Publish`(태그 `v<버전>` + `gh release create`로 `PLATiNALAB.Mod.dll` 직접 업로드, 업로드 후 에셋 크기를 로컬 DLL과 대조 — 55차). 하네스 종료 코드 0이 아니면 중단한다. 릴리즈 에셋에는 순수 모드 DLL만 올리고 게임 파일·디컴파일 코드는 넣지 않는다. 게임을 업데이트해 재검증하면 `TestedBuildId`·`TestedGameAssemblySize`와 README·CHANGELOG의 검증 기준 빌드를 함께 갱신한다.
- **Git 원격:** `origin` = https://github.com/magjangin/PLATiNA-LAB-custom-chart (public), `local` = `H:\local-repos\PLATiNA LAB-unity-il2cpp.git` (로컬 백업). `dummy_dll/`, `src_dummy/`, `slices/`, `logs/`, `.reatool/`, `mod/bin|obj`는 `.gitignore`로 제외.

---

## 7. 다음 단계 (미구현 / 인게임 확인 필요)

> 원문 전체는 [docs/handover/next-steps.md](docs/handover/next-steps.md)로 옮겼습니다 (2026-12-01, 무손실 분리).

---

## GitHub 릴리스 배포 규칙

- **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
- 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (2026-12-01 사용자 지시)

---

## 주제별 상세 문서 (`docs/handover/`)

> 아래 문서는 매 세션 자동 로드되지 않습니다. 해당 작업을 하기 전에 직접 읽으세요.

| 문서 | 내용 | 언제 읽는가 |
|---|---|---|
| [architecture-and-conventions.md](docs/handover/architecture-and-conventions.md) | 아키텍처 & 코딩 규칙 | 모드 코드를 수정·추가하기 전 — **코드 수정 전 반드시 확인** |
| [dead-ends.md](docs/handover/dead-ends.md) | 시도했다가 실패한 것들 (Dead Ends) | 새 접근을 시도하기 전 — **수정 전 반드시 확인** |
| [next-steps.md](docs/handover/next-steps.md) | 다음 단계 (미구현 / 인게임 확인 필요) | 다음 작업을 고를 때, 남은 확인 항목을 볼 때 |
