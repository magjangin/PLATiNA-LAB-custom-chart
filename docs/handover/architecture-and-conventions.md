# PLATiNA LAB-unity-il2cpp — 아키텍처 & 코딩 규칙

> `AGENTS.md`에서 2026-12-01에 분리한 원문입니다 (내용 무손실, 상대 링크만 `../../` 기준으로 보정). 허브: [AGENTS.md](../../AGENTS.md)

## 3. 아키텍처 & 코딩 규칙
- **Unity 6 (Metadata v39):** 독립 `Il2CppDumper`/`Cpp2IL`은 v39 미지원. MelonLoader 0.7.3 내장 `Cpp2IL`이 생성한 `Il2CppAssemblies` 및 `dummy_dll`을 기준으로 `ilspycmd`로 분석.
- **Nullable Context 해제:** `Il2Cppmscorlib` 참조 시 `CS0656` 방지를 위해 `.csproj`에 `<Nullable>disable</Nullable>` 설정.
- **커스텀 차트 (`mod/CustomCharts.cs`):** `PatternParser.Parse(PatternPlayer, Stream)` Prefix에서 `ref Stream`을 `Il2CppSystem.IO.MemoryStream`으로 교체. 원본은 복호화 스트림이라 교체하더라도 끝까지 읽어야 한다(`Process`가 처리, [dead-ends.md](dead-ends.md)). 키 = `{GroupId}__{FilePath 파일명}`.
- **커스텀 곡 (`mod/CustomSongs.cs`, `mod/CustomSongPatches.cs`):**
  - 기반 패턴은 기본곡(`lock=none`, `ESD=default`)의 `FourLines_Easy`(`CustomSongs.BasePatternKey`). 이 파일명은 인터롭에 드러나지 않는 문자열 의존이라 하네스 `[Catalog]`(123차)가 게임 Addressables 카탈로그(`*_Data\StreamingAssets\aa\catalog.bin`)에서 그대로 있는지 확인한다.
  - `hwa\<곡폴더>\`에서 스캔. 곡 번호는 `UserData\PLATiNALAB\song_ids.json`에 폴더명별로 영속화(`hwa_NNN`, `PatternIndex = 990000 + N*10 + i`).
  - `info.txt`에 없는 메타(`#TITLE`, `#ARTIST`, `#BPM`, `#PLAYLEVEL`)는 BMS 헤더에서 자동 보완.
  - 주입은 `PatternRepository.BuildPatterns` Prefix 한 곳(`CustomSongs.InjectGuarded`): 게임의 원본 카탈로그 배열에 이어 붙이므로 선곡·정렬·검색·기록 화면을 따로 고칠 필요가 없다 (v1.8.0. 예전에는 곡 목록·배너·카테고리 캐시·판정 게터 5개를 각각 훅했다).
  - 잠금·보유는 `SongService.ApplyUserSongs`에서 보유 사전에 넣는 것으로 끝난다(`mod/SongAvailability.cs`).
  - `SongListCategoryDataManager.CreateCaches` Prefix에서 `custom` 카테고리 추가, `SongCategoryResourceCollection.GetDataSet`에서 UI 리소스 생성.
  - `AddressableKeyRedirect`가 Addressables `Locate` 구현체 3종에서 `hwa_NNN` 키를 기반 곡 ID(`s_baseSongId`)로 치환.
  - **위치와 시간 (`mod/ChartTiming.cs`, v1.9.0):** 게임 `PatternParser.CalculateTimeSignatures`·`MeasureExpressionToMicro`와 같은 규칙을 한곳에 모았다 — `bars`는 적힌 마디에만, `bpms`는 다음 변속까지. 게임은 한 박을 마이크로초 정수로 자르고(240,000,000 ÷ (분모 × BPM)) 한 마디 길이를 32비트 정수로 세므로 분모는 작게, 저속 구간은 한 마디 2147초 안으로 잡는다. 하네스의 `GameClock`이 그 본문을 그대로 옮긴 것이고, 무인 점검은 `mod/TimingProbe.cs`의 시험 차트를 진짜 게임 해석기에 넣어 대조한다.
  - **구간 표 (`mod/CustomSections.cs`, `mod/SectionLayout.cs`, v1.8.0):** 새 결과 화면은 패널 수(5개)만큼 구간이 있다고 보고 읽는다. `SectionCache`에 없으면 null, 모자라면 범위 밖 접근으로 멈춰 검은 화면이 된다. 그래서 ① 게임이 표를 읽은 직후 커스텀 패턴 자리를 만들고 ② 차트 JSON의 `sections`를 기반 패턴의 구간 수에 맞춰 나누고(구간별 성적도 그 수로 나온다) ③ 곡이 끝나면 실제 구간 시간으로 바꾼다. 표의 시간 단위는 **밀리초**.
  - 클리어 연출 보류(`PatternPlayer.DetermineRunning`)는 v1.8.0에서 뺐다. 새 빌드는 곡 끝을 차트 길이(`DurationMicroSec`)로 판단한다.
- **미디어 (`mod/CustomMedia.cs`, `mod/MediaDuration.cs`):** 커버(`CoverManager.GetCoverSprite`, LRU 24개, 파일 수정 시각은 커버당 1초에 한 번 확인), BGM/미리듣기(`SoundData.FromHEAudioClip`), BGA(`BGAPlayer.SetClip`). Unity 6 `ReadOnlySpan` 래퍼 이슈는 `MarshalledUnityObject.MarshalNotNull` + `ManagedSpanWrapper` + `*_Injected` icall로 우회 (`AllowUnsafeBlocks`).
- **BMS 변환 (`mod/BmsConverter.cs`):** `#WAV` 파일명(`ShortNote`, `LongNote 홀드 시작/끝`, `PitchNote`→key 255) + LNTYPE 1(5x/6x) + `#LNOBJ` 지원. `#RANDOM`/`#IF`는 1번 분기 고정(경고). 음원 길이는 `MediaDuration.Audio`(Ogg Vorbis/WAV)로 읽고 못 읽으면 경고. 다국어 인코딩 자동 감지(`EncodingHelper`).
- **플레이 보조 & 오버레이 (`mod/ModConfig.cs`, `mod/PlayAssist.cs`, `mod/PlayOverlay.cs`):** `SaveCustomKey\config.txt` 핫리로드. 오토 플레이, 올 퍼펙트(커스텀 곡 전용), uGUI Canvas 판정바·키뷰어.
  - **오토 플레이 (v1.8.0 다시 만듦):** 게임이 Extra 설정(자체 오토 플레이, 점수 미집계)을 없앴다. 지금은 노트 시각에 맞춰 `PatternPlayer.EnqueueInput`으로 입력을 넣는다. 게임에는 평범한 연주로 보이므로 **온라인 공식 곡에서는 절대 켜지 않는다**(`CustomSongs.Current != null || Offline.Enabled`) — 켜면 서버 랭킹에 가짜 기록이 올라간다.
- **오프라인 세션 (`mod/OfflineSession.cs`):** 커스텀 곡의 `RequestGameStart`/`RenewGameSession`/`SendGameEnd` 서버 호출 차단 및 로컬 결과(`AccuracyV2Formula`/`MasteryV2Formula`) 생성. `OfflineMode=1`이면 공식 곡도 같은 로컬 경로. `SendGameEnd`는 훅이 꺼져도 `LastStarted`가 커스텀이면 서버로 보내지 않는다.
- **오프라인 독립 실행 모드 (`mod/OfflineMode.cs`, `SteamBypassPatches.cs`, `CurtainBypassPatches.cs`, 19차):** `config.txt` `OfflineMode=1`(기본 0)일 때만 스팀 SDK·로그인·서버 오류 팝업·스토리 우회와 커튼 정리가 동작한다. 값은 `Offline.Init`이 시작 시 한 번만 읽는다(스팀 초기화가 시작 직후 1회라 핫리로드 불가). `Application.Quit()`/`Quit(int)`은 로그인 전(시작 후 최대 180초 — 로그인 완료 신호 훅이 업데이트로 꺼져도 종료가 영구히 막히지 않게)·오류 차단 후 15초 — 그 안에서 1.5초 뒤 다시 종료하면 허용(51차)만 막는다(`Offline.ShouldBlockQuit`).
  - **종료 차단 안내 (124차):** 두 번 눌러 종료하는 규칙은 오류 차단 분기에만 있다 — 부팅 중에는 게임이 스스로 `Quit`를 반복 호출할 수 있어 허용하지 않는다. 그래서 차단 경고 문구는 `ShouldBlockQuit`의 `reason`이 분기마다 "로그인 완료 또는 남은 N초" / "2초 뒤 다시 누르기"로 직접 안내한다 (예전에는 모든 차단에 "2초 뒤 다시 누르세요"가 붙어 부팅 중에는 틀린 안내였다).
  - **프롤로그 스킵 씬 이름:** `TitleDirector_LoadPrologueScene_Patch.MainMenuScene`(`MainMenu`). 인터롭에 드러나지 않는 문자열 의존이라 하네스 `[Scene]`(124차)이 `*_Data\globalgamemanagers` 빌드 씬 목록에서 확인한다.
  - **오프라인 필수 패치 (20차):** `ModHealth.s_offlineRequiredPatches`(스팀 SDK 초기화·로그인·인증 토큰·미로그인 팝업·종료)가 빠지면 `OfflineMode=1`일 때만 `[Health] 오프라인 모드 필수 패치 누락` 오류 로그. 커스텀 곡 주입은 끄지 않는다(오프라인 기동 문제와 무관). 하네스 `[Required]`가 이름을 대조한다.
  - **오프라인 장착 항목 (v1.8.0, `SteamBypassPatches.TrySetDbItems`):** 로그인 우회 때 캐릭터·기기 스킨·노트 스킨·타격음·프로필 꾸미기·메뉴 배경을 카탈로그 1번(게임 기본 항목)으로, 음성 세트는 `VoiceSetManager.GetDefaultVoiceSetId`로 채운다. 비어 있는 것만 채우고 해금 목록은 건드리지 않는다. 항목군마다 `HookGuard` 키가 따로라 한쪽 타입이 바뀌어도 나머지는 채워진다.
  - **로그 규칙 (20차):** 오프라인에서는 모든 API 호출이 실패해 우회 훅이 연달아 불린다. 더미 응답 성공 로그는 `Offline.LogOnce`, 오류 팝업 차단 경고는 `Offline.WarnThrottled`(키당 10초)로 남긴다 — 새 오프라인 훅도 이 둘을 쓴다.
  - **공식 곡 보유 판정 (Rationale):** 오프라인에서는 서버 보유 정보가 없어 원본이 KeyNotFound를 던진다. decf3b7은 모든 공식 곡을 무조건 해금해 **미보유 유료 DLC까지 열었다** → 소유자 결정(2026-11-25)으로 제거. 온라인(`OfflineMode=0`)에서 서버가 준 상태를 `SongService.ApplyUserSongs`에서 판정 3종(`IsAvailable/IsNotOwned/IsLock`)으로 바꿔 `SongOwnership`에 기록(`SongOwnershipStore.Record` 45차 락 프리 빠른 경로로 이미 기록된 곡의 락 경합 제거)하고, 오프라인에서는 기록만 재현(없으면 잠김). 미보유 곡을 여는 기능은 공개 릴리즈에 넣지 않는다.
  - 곡 ID와 커스텀 여부는 `CustomSongs.TryCheckCustomOrReadId`(백킹 필드 IL2CPP 문자열 포인터 캐시 + 내용 재비교, 21차부터 lock 없는 `ConcurrentDictionary`, 36차부터 1회 네이티브 조회 통합)로 읽는다 — 커버·리소스 훅은 곡마다 반복 호출되는 핫패스.
- **진단 패치 (`mod/DiagnosticPatches.cs`):** 로그 전용 패치는 `DiagnosticLogs=1`일 때만 수동 적용.
- **패치 적용 (`mod/SafePatcher.cs`, 17차):** `[assembly: HarmonyDontPatchAll]`로 MelonLoader 자동 `PatchAll`을 끄고, `Core.OnInitializeMelon`에서 `[HarmonyPatch]` 클래스마다 `CreateClassProcessor(t).Patch()`를 따로 try/catch로 적용한다. 새 `[HarmonyPatch]` 클래스는 별도 등록 없이 자동 수집된다. 하네스 `[SafePatch]`가 자동 PatchAll이 꺼져 있는지 검사한다.
- **오버레이 성능 규칙 (`mod/PlayOverlay.cs`, 17차):** 매 프레임 경로에서 `Mathf.*`, `new Color/Rect/Vector2`, `Rect.x` 등 Unity 값 형식 헬퍼와 Unity `== null`을 쓰지 않는다(전부 IL2CPP 호출). `Rgba`/`Vec2`/`Box`(필드 직접 대입)와 `MathF`·`Math`를 쓰고, 화면 크기·오버레이 생존은 30프레임마다 확인한다. `Build()` 실패 시 루트를 파괴하고, 120프레임 연속 오류면 그 실행 동안 오버레이를 끈다(21차, `s_broken`) — 매 프레임 예외·GameObject 누수 방지.
- **코드 작성 필수 규칙 (하네스 `[Guarded]`/`[HarmonyPatch]`/`[PatchArgs]`/`[Required]`/`[Layout]`/`[Body]`/`[Diag]`/`[Reflect]`/`[GuardKey]`/`[Mark]`/`[ModHelpers]`/`[Fingerprint]`/`[Catalog]`/`[Scene]`/`[SafePatch]`/`[Offline]` 검증):**
  1. 게임 타입 직접 참조를 `try`로 감쌀 때는 `[MethodImpl(NoInlining), Guarded("...")]` 별도 메서드로 분리 (같은 메서드의 `try`는 JIT 실패를 못 잡음). 게임 멤버를 직접 참조하는 모든 `[NoInlining]` 격리 메서드에도 `[Guarded]` 필수. `HookGuard.IsBindingFailure`는 어셈블리 로드 실패(`FileLoadException`·`InvalidProgramException`·CLR 어셈블리 `FileNotFoundException`)까지 바인딩 실패로 취급하고 `[ModHelpers]`가 이를 검증한다.
  2. 모드 클래스 필드에 게임 `enum`을 그대로 저장하지 말고 `int`로 저장.
  3. 게임 `record` 객체(`Song`, `PlayResult` 등)에 `== null`/`!= null` 대신 `is null`/`is not null` 사용 (인터롭 `op_Equality`는 `il2cpp_runtime_invoke`).
  4. 새 코드를 작성하면 반드시 `dotnet run --project tools/interop-harness -c Release`로 검증 (종료 코드 0).
  5. 리플렉션 폴백(`UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty`)의 멤버 이름은 **호출부에 문자열 상수**로 두고, 대상 인자는 **인터롭 타입으로 정적 타입이 잡힌 변수**로 넘긴다 (`object`·배열 순회 금지). 이름을 넘겨받는 헬퍼는 자기 인자를 그대로 전달하면 하네스가 래퍼로 인식한다(`SetSongField`, `CopyMember`). `[Reflect]`가 모드 자신의 `UpdateResilience.CanResolve`로 인터롭에서 찾히는지 확인한다.
  6. `HookGuard.Fail(키)`로 끄는 키는 반드시 어딘가에서 `HookGuard.IsDisabled(키)`로 단락하고, 모든 `[Guarded]` 키도 `IsDisabled`로 단락해야 한다 (`[GuardKey]`가 보고 전용 0종을 강제). 키는 `const string`으로 한 곳에 둔다.
  7. `ModHealth.Mark(키)`를 추가·변경하면 `ReportPlay`의 `s_fired.Contains(키)`와 짝을 맞춘다 (`[Mark]`). 게임 업데이트 후에는 `ModHealth.TestedBuildId`·`TestedGameAssemblySize`·`TestedLocateCount`를 갱신해야 하네스 `[Fingerprint]`가 통과한다 (일부러 실패시켜 갱신을 잊지 않게 함).
  8. 오프라인 전용 패치 클래스에는 `[OfflineOnly]`를 붙이고 Prefix/Postfix 첫 줄에서 `Offline.Enabled`(종료는 `Offline.ShouldBlockQuit`)를 확인한다. 하네스 `[Offline]`이 IL의 **첫 메서드 호출**이 이 게이트인지 확인하고(125차부터 — 예전에는 어디서든 부르기만 하면 통과), Steamworks·`HighendGames.GamePlatform` 타입을 겨냥한 패치에 `[OfflineOnly]`가 없으면 실패한다.

---

