# PLATiNA LAB-unity-il2cpp — 핵심 후킹 타깃 클래스 & 메서드 시그니처

> `AGENTS.md`에서 분리한 원문입니다 (내용 무손실). 허브: [AGENTS.md](../../AGENTS.md) · 전체 후킹 테이블: [docs/hooks.md](../hooks.md)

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
