# PLATiNA LAB-unity-il2cpp — 핵심 후킹 타깃 클래스 & 메서드 시그니처

> `AGENTS.md`에서 분리한 원문입니다 (내용 무손실). 허브: [AGENTS.md](../../AGENTS.md) · 전체 후킹 테이블: [docs/hooks.md](../hooks.md)

## 4. 핵심 후킹 타깃 클래스 & 메서드 시그니처
- `PatternParser.Parse(PatternPlayer, Stream)` / `Parse(Stream)`: 차트 Stream 교체.
- `PatternPlayer.ProcessJudgeResult(JudgeResult)` / `ProcessTickResult(JudgmentType)`: 판정바 수집 & 커스텀 곡 올 퍼펙트.
- `PatternPlayer.ProcessInputEvent(InputEvent)`: 키뷰어 입력 수집.
- `PatternRepository.BuildPatterns()` (Prefix): 게임이 곡 색인을 만들기 직전에 `SongCatalog`·`PatternCatalog`·`SongMetaDataCatalog` 배열에 커스텀 곡을 이어 붙인다. 색인·정렬·검색·기록 조회는 그 뒤 전부 게임 자체 경로.
- `SongService.ApplyUserSongs(...)` (Prefix, `mod/SongAvailability.cs`): 서버가 준 보유 곡 사전에 커스텀 곡을 추가. 공식 곡은 온라인 기록 / 오프라인 재현(`SongOwnership`).
- `SongListCategoryDataManager.CreateCaches(...)` (Prefix): `custom` 카테고리 추가.
- `SectionCache.Init()` (Postfix, `mod/CustomSections.cs`): 구간 표(`s_sectionCacheDict`, 패턴 번호 → `SectionStruct[]`)에 커스텀 패턴을 넣는다. 없으면 결과 화면이 멈춘다.
- `PatternPlayer.EnqueueInput(ushort, bool, double)`: 훅이 아니라 직접 호출. 오토 플레이가 노트 시각으로 입력을 넣는다(`mod/PlayAssist.cs`).
- `InGameSurface.RequestGameStart` / `RenewGameSession` / `SendGameEnd`: 커스텀 곡(및 `OfflineMode=1`의 공식 곡) 로컬 세션 및 로컬 결과 생성 (`mod/OfflineSession.cs`).
- `StoryManager.IsPrologueFirstHalfRead` / `IsPrologueSecondHalfRead` / `IsStoryRead` & `TitleDirector.LoadPrologueScene` & `TutorialLauncher.Enter` & `StorySequenceDirector.AskTutorialAndProceed` / `LoadTutorialScene`: 프롤로그 스토리 및 튜토리얼 스킵 (`mod/SteamBypassPatches.cs`).
- `SoundData.Dispose()` (Prefix + Postfix, `mod/SoundReleaseGuard.cs`): 해제한 음원의 핸들을 비워 두고, 빈 음원의 두 번째 해제는 건너뛴다. `ResultDirector.CallRetry`가 결과 음악을 `BGMPlayer.Dispose`로 해제한 뒤 장면이 내려가며 `BGMPlayer.OnDestroy`가 같은 것을 또 해제하기 때문이다(메인 메뉴·캐릭터 선택·연구 화면도 같다). FMOD 핸들은 곧 다시 쓰이는 주소라 두 번째 해제가 남의 소리를 끈다.
- `PersonalAgendaToastBoard.Init` (Prefix, `[OfflineOnly]`, `mod/SteamBypassPatches.GameFlow.cs`): 행사 자료(`CampaignManager.s_idAndMainQuestLineMap` 등)가 없으면 알림판을 숨기고 원본을 건너뛴다. 건너뛰지 않으면 예외가 `SongSelectDirector.Prepare`까지 올라가 커튼 걷기·`OnSceneVisible`·미리듣기 허용이 모두 빠진다.
- `CoverManager.GetCoverSprite` / `CoverManager.Display` / `SoundData.FromHEAudioClip` / `BGAPlayer.SetClip`: 커스텀 미디어.
- `SteamAPI.Init` / `InitEx` / `RestartAppIfNecessary` / `IsSteamRunning` / `RunCallbacks` & `SteamUser.GetSteamID` / `BLoggedOn` / `GetAuthTicketForWebApi` & `InteropHelp.TestIfAvailableClient` & `Platform.PlatformUserId` / `GetAuthToken` & `LoginProcedure.LoginAndLoadProfile` & `LoginInitialize.Init` & `LoginSurface.LoginSteam` & `UserSurface.GetUserProfile` / `GetUnlockedFeatures` & `ContentsSurface.GetContentsAvailability` & `RewardManager.Load` / `FetchAllUnlockStates` & `PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI` & `SocialSurface.GetScoreRecordsOfFocusedUsers` / `GetFollowingList` & `Application.Quit()`/`Quit(int)` & `HttpRequestInterceptor.IsCriticalError` / `HandleCriticalError` & `ErrorDialogCollection.FatalAPIServerError` / `APIServerError` / `ShowErrorForCode` / `ShowNotLoggedInDialogAndRestart` / `ShowMaintenanceDialogAndQuit` (`mod/SteamBypassPatches.cs`, 전부 `[OfflineOnly]`): `OfflineMode=1`일 때만, 오프라인 독립 사본을 위한 스팀 SDK, 로그인 인증(`LoginResultType.Success` + `RuntimeDatabase` 오프라인 프로필 구성), 카탈로그/기능 해금 및 보상 로딩 더미 완료 반환, 소셜/친구 랭킹 보드 더미 빈 데이터 반환 및 오류성 종료(`Application.Quit`, 로그인 전·오류 차단 후 15초 — 그 안에서 1.5초 뒤 다시 종료하면 허용(51차)) 차단, 가짜 `LoginOutcome`/`UserProfile` 반환, HTTP 치명적 에러 및 미로그인/서버 다이얼로그 차단 우회.
- `AiringCurtainController.Leave` / `FadingCurtainController.Leave` & `SongSelectDirector.Awake` / `OnSceneVisible` & `SongSelectDirector.RefreshSongView` (`mod/CurtainBypassPatches.cs`, 전부 `[OfflineOnly]`): 씬 전환 시 닫힌 ACCESSING.. 아이캐치 커튼이 열리지 않고 멈추는 현상 해소, 선곡 화면 진입 및 곡 변경 시 잔류 커튼 즉시 비활성화(`SetActive(false)`, 곡 변경 경로는 1초 스로틀 + 직전 정리에서 잔류가 없으면 다음 씬 전환 신호까지 스캔 생략).
