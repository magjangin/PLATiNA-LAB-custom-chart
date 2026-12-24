# PLATiNA LAB-unity-il2cpp — 시도했다가 실패한 것들 (Dead Ends)

> `AGENTS.md`에서 2026-12-01에 분리한 원문입니다 (내용 무손실, 상대 링크만 `../../` 기준으로 보정). 허브: [AGENTS.md](../../AGENTS.md)

## 5. 시도했다가 실패한 것들 (Dead Ends / Failed Attempts)
- **독립 Il2CppDumper / 구버전 Cpp2IL:** Metadata v39 미지원 → MelonLoader 0.7.3 생성 Interop 사용.
- **게임 폴더에서 평문 차트 찾기:** Addressables 번들 내부에 있어 불가 → `PatternParser.Parse` Stream 후킹.
- **(옛 빌드) `SongListBuilder.Build` Prefix:** 호출 안 됨 → `BuildNameBanners` Prefix 사용. 빌드 `27621406`에서 두 타입 모두 없어져 `PatternRepository.BuildPatterns`로 바꿨다.
- **(옛 빌드) 클리어 연출 보류를 `PatternPlayer.Update`에 걸기:** `DetermineRunning`이 입력 스레드(HFTask)에서도 불림 → `DetermineRunning` 직접 패치. 새 빌드에서는 필요 없어 뺐다.
- **라벨 UI 직접 조작:** 흰 배경 잔류 및 타 카테고리 오염 → `SongCategoryResourceCollection.GetDataSet` 패치로 대체.
- **`PlayDirector.LoadGame` Prefix로 SongInfo 교체:** IL2CPP 인라인으로 미발동 → Addressables `Locate` 키 치환.
- **음원 교체 지점:** `PreviewSoundController` / `SetMainTrackToPlay` 미발동, `SoundData..ctor` IL2CPP 백엔드 경고 → `SoundData.FromHEAudioClip` 패치.
- **IMGUI(`OnGUI`):** 게임 빌드에서 스트리핑됨 → uGUI Canvas 오버레이로 교체.
- **`InputStateMachine.Interpret` 패치:** 호출부 인라인 → `ProcessInputEvent` 사용. (`InGameSettingHelper.IsAutoPlayMode`·`ExtraScheme.SetExtra`는 새 빌드에서 없어짐)
- **새 결과 화면에 구간 정보 없이 들어가기 (빌드 `27621406`):** `SectionRecords`만 빈 배열로 채우면 될 줄 알았으나 `ResultRecordViewPropagator`가 `SectionCache` 배열을 null 검사 없이 읽어 검은 화면에서 멈춘다 → 표 자체에 구간을 넣는다. `TryGet`을 훅하는 방법은 `out` 구조체 배열 인자라 피했다.
- **차트 스트림을 읽지 않고 바꿔치기 (빌드 `27621406`):** 원본이 `CryptoStream`이라 끝까지 읽지 않은 채 게임이 닫으면 `CryptographicException: Bad PKCS7 padding. Invalid length 0`이 나고 로딩이 끝나지 않는다. 처음 플레이는 기반 차트를 읽어서 멀쩡하고 **캐시를 쓰는 두 번째 플레이부터 곡 소개 화면에서 멈춰** 놓치기 쉽다 → `CustomCharts.Process`가 교체할 때 원본을 항상 끝까지 읽는다. 차트 쪽을 고치면 같은 곡을 두 번 플레이해 본다.
- **게임 화면 캡처에 `ScreenCapture.CaptureScreenshot` 쓰기:** 이 인터롭에서는 `MissingMethodException` → 창 핸들에 `PrintWindow`(창 클래스 `UnityWndClass`).
- **`UpdateResilience` 백킹 폴백을 `Type.GetField`로만 찾기 (1~10차):** Il2CppInterop은 IL2CPP 필드를 관리 필드가 아니라 같은 이름의 **프로퍼티**(`SongInfo._Id_k__BackingField` 등)로 노출해서, 인터롭 타입에서는 폴백 35개 호출부 중 고유 이름 17개가 한 번도 찾히지 않았다(11차 실측). → 후보 이름을 필드 → 프로퍼티 순으로 탐색.
- **`SendGameEnd` 폴백 판정에 `CustomSongs.Current` 사용 (1~11차):** `Current`는 `PlayDirector.Exit`·선곡 복귀에서 지워지는데 `SendGameEnd`와의 호출 순서를 실측하지 못했다 → 지우지 않는 `CustomSongs.LastStarted`(최근 `RequestGameStart`의 곡)로 판정.
- **`record`/`record struct` 및 일부 LINQ 람다:** `CS0656(NullableAttribute)` 발생 시 일반 클래스/`foreach`로 대체.
- **구버전 골드버그(0.2.5) steam_api64.dll 직접 교체:** 최신 Steamworks.NET이 호출하는 `SteamInternal_SteamAPI_Init` 함수 누락으로 `EntryPointNotFoundException` 크래시 발생 → 원본 `steam_api64.dll` 복원 후 모드 Harmony 패치(`SteamBypassPatches.cs`)로 C# 수준에서 `SteamAPI.Init`/`InitEx`를 가로채는 방식으로 해결.
- **게임 exe 직접 실행:** 과거 Steam SDK 초기화 실패 종료 → 모드 내 `SteamBypassPatches` 적용 후 스팀 없이 독립 사본 직접 실행 가능.
- **오프라인 우회를 게이트 없이 상시 적용 (decf3b7):** 스팀으로 정상 실행하는 사용자까지 로그인 생략·공식 곡 기록 미전송·메뉴 종료 불가·미보유 DLC 해금이 걸렸다 → 19차에서 `OfflineMode` 옵트인 + 하네스 `[Offline]` + 보유 기록 재현으로 교체.
- **`Application.Quit` 무조건 차단:** 게임 메뉴 종료까지 막힘 → 로그인 전·오류 차단 직후만 차단. 호출처는 덤프에 메서드 본문이 없어 정적으로 찾지 못했다(ISIL 검색 0건) — 휴리스틱이므로 실기 로그(`Application.Quit() 차단 (...)`)로 확인할 것.
- **`ConcurrentDictionary.GetOrAdd(key, 람다)` (20차):** `Il2Cppmscorlib` 참조 환경에서 `CS0656(NullableAttribute)` → `TryGetValue` + `GetOrAdd(key, 값)`으로 작성.
- **오프라인 프로필의 장착 항목을 비워 두기 (~v1.7.4):** 옛 빌드는 문자열 키가 비면 기본값으로 넘어갔지만, 빌드 `27621406`은 카탈로그 번호라 0번을 찾다가 예외가 나고 화면 준비가 거기서 끝난다. 하나를 채우면 다음 항목에서 또 멈추므로(기기 스킨 → 캐릭터 → 음성 세트) 결과 화면까지 직접 봐야 한다. 씬 이름이 `Result`로 바뀐 것만 보고 통과시키면 검은 화면을 놓친다 → 화면 캡처로 확인.
- **`RuntimeDatabaseDictionary<int,int>`를 인터롭으로 열거:** `GetEnumerator`를 부르자 게임이 그대로 멈췄다(2026-12-23, 시험용 드라이버). 게임이 직접 쓰는 `TryGetValue`·`set_Item`만 부른다.
- **"예외가 한 번 남지만 멈추지는 않는다"로 넘기기 (v1.8.0 → 1.9.0):** 오프라인 선곡 화면의 `CampaignManager` `NullReferenceException`은 화면이 보이기는 해서 흠으로만 적어 두었는데, 실제로는 그 뒤의 화면 준비가 전부 빠져 미리듣기가 나오지 않았다. `Player.log`의 예외는 어느 메서드가 중단됐고 그 뒤에 무엇이 남아 있었는지까지 본다. 처음에는 커튼을 일찍 끈 탓이라고 잘못 짚었다.
- **알림판의 행사 칸만 막기:** 게임이 첫 칸을 골라 빈 흰 상자가 남는다 → 알림판 전체를 숨긴다.
- **`MainMenuDirector._buttons`:** 늘 비어 있는 필드다. 버튼은 `_orchestrator._modeButtonContainer.Buttons`에 있다.
- **배열을 `IEnumerable`로 열거 (`PatternData.Entities`):** 실제 형식이 `Entity[]`라 구조체 열거자가 나오고, 인터롭을 거치면 첫 `MoveNext`에서 바로 끝난다(0개로 보임) → `Cast<Il2CppReferenceArray<Entity>>()`.
- **다시 하기 뒤 음악만 안 나오는 원인으로 버린 것들:** FMOD 채널 부족(64개 중 1~4개 사용), 소리 장치 변경(그 시각 이벤트 없음), 모드의 음원 교체(모드는 `SoundData`를 해제하지 않는다). `SoundData` 생성자는 IL2CPP 패치 백엔드 초기화에 실패해 훅하지 못하고 `Dispose`는 된다.
- **사용자 PC 사용 중 자동 입력:** `um win drive ... idle` 1분 미만이면 입력 보내지 않음.

---

