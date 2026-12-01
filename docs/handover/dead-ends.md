# PLATiNA LAB-unity-il2cpp — 시도했다가 실패한 것들 (Dead Ends)

> `AGENTS.md`에서 2026-12-01에 분리한 원문입니다 (내용 무손실, 상대 링크만 `../../` 기준으로 보정). 허브: [AGENTS.md](../../AGENTS.md)

## 5. 시도했다가 실패한 것들 (Dead Ends / Failed Attempts)
- **독립 Il2CppDumper / 구버전 Cpp2IL:** Metadata v39 미지원 → MelonLoader 0.7.3 생성 Interop 사용.
- **게임 폴더에서 평문 차트 찾기:** Addressables 번들 내부에 있어 불가 → `PatternParser.Parse` Stream 후킹.
- **`SongListBuilder.Build` Prefix:** 호출 안 됨 → `BuildNameBanners` Prefix 사용.
- **클리어 연출 보류를 `PatternPlayer.Update`에 걸기:** `DetermineRunning`이 입력 스레드(HFTask)에서도 불림 → `DetermineRunning` 직접 패치.
- **라벨 UI 직접 조작:** 흰 배경 잔류 및 타 카테고리 오염 → `SongCategoryResourceCollection.GetDataSet` 패치로 대체.
- **`PlayDirector.LoadGame` Prefix로 SongInfo 교체:** IL2CPP 인라인으로 미발동 → Addressables `Locate` 키 치환.
- **음원 교체 지점:** `PreviewSoundController` / `SetMainTrackToPlay` 미발동, `SoundData..ctor` IL2CPP 백엔드 경고 → `SoundData.FromHEAudioClip` 패치.
- **IMGUI(`OnGUI`):** 게임 빌드에서 스트리핑됨 → uGUI Canvas 오버레이로 교체.
- **`InGameSettingHelper.IsAutoPlayMode` / `InputStateMachine.Interpret` 패치:** 호출부 인라인 → `ExtraScheme.SetExtra` / `ProcessInputEvent` 사용.
- **`UpdateResilience` 백킹 폴백을 `Type.GetField`로만 찾기 (1~10차):** Il2CppInterop은 IL2CPP 필드를 관리 필드가 아니라 같은 이름의 **프로퍼티**(`SongInfo._Id_k__BackingField` 등)로 노출해서, 인터롭 타입에서는 폴백 35개 호출부 중 고유 이름 17개가 한 번도 찾히지 않았다(11차 실측). → 후보 이름을 필드 → 프로퍼티 순으로 탐색.
- **`SendGameEnd` 폴백 판정에 `CustomSongs.Current` 사용 (1~11차):** `Current`는 `PlayDirector.Exit`·선곡 복귀에서 지워지는데 `SendGameEnd`와의 호출 순서를 실측하지 못했다 → 지우지 않는 `CustomSongs.LastStarted`(최근 `RequestGameStart`의 곡)로 판정.
- **`record`/`record struct` 및 일부 LINQ 람다:** `CS0656(NullableAttribute)` 발생 시 일반 클래스/`foreach`로 대체.
- **구버전 골드버그(0.2.5) steam_api64.dll 직접 교체:** 최신 Steamworks.NET이 호출하는 `SteamInternal_SteamAPI_Init` 함수 누락으로 `EntryPointNotFoundException` 크래시 발생 → 원본 `steam_api64.dll` 복원 후 모드 Harmony 패치(`SteamBypassPatches.cs`)로 C# 수준에서 `SteamAPI.Init`/`InitEx`를 가로채는 방식으로 해결.
- **게임 exe 직접 실행:** 과거 Steam SDK 초기화 실패 종료 → 모드 내 `SteamBypassPatches` 적용 후 스팀 없이 독립 사본 직접 실행 가능.
- **오프라인 우회를 게이트 없이 상시 적용 (decf3b7):** 스팀으로 정상 실행하는 사용자까지 로그인 생략·공식 곡 기록 미전송·메뉴 종료 불가·미보유 DLC 해금이 걸렸다 → 19차에서 `OfflineMode` 옵트인 + 하네스 `[Offline]` + 보유 기록 재현으로 교체.
- **`Application.Quit` 무조건 차단:** 게임 메뉴 종료까지 막힘 → 로그인 전·오류 차단 직후만 차단. 호출처는 덤프에 메서드 본문이 없어 정적으로 찾지 못했다(ISIL 검색 0건) — 휴리스틱이므로 실기 로그(`Application.Quit() 차단 (...)`)로 확인할 것.
- **`ConcurrentDictionary.GetOrAdd(key, 람다)` (20차):** `Il2Cppmscorlib` 참조 환경에서 `CS0656(NullableAttribute)` → `TryGetValue` + `GetOrAdd(key, 값)`으로 작성.
- **사용자 PC 사용 중 자동 입력:** `um win drive ... idle` 1분 미만이면 입력 보내지 않음.

---

