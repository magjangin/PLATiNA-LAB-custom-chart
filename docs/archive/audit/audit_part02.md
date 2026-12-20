# 업데이트 내성 감사 — Part 02 (9차 (2026-11-19) ~ 24차 (2026-11-27))

> [← 메인 인덱스(update_resilience_audit.md)](../../update_resilience_audit.md)

## 9차 (2026-11-19): 폴백 도달성·격리 누락 해소, 스레드 안전성 보강, 하네스 `[Body]` 규칙 확장

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 54개·`[HarmonyPatch]` 26개·`[Required]` 10개·`[Layout]` 271개·`[Body]` 382개 메서드(비`[Guarded]` NoInlining 2개)·`[BmsFind]` 8건·`[TextSanitizer]` 10건·`[PureLogic]` 실패 0건, `NETSDK1138` 경고 0건. **인게임 실기 실행은 이 빌드로 미확인.**

### 업데이트 내성 · 격리

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U9-1 | `SongCategoryResourceCollection_GetDataSet_Patch.Create` | `[Guarded]` 이름이 `Postfix`의 `Hook`과 같아, `Create` 사전 JIT 실패 시 `GetDataSet` 훅 전체가 꺼져 `CreateFallback`에 도달 불가 | `Create`의 `[Guarded]` 이름을 `SongCategoryResourceCollection.CreateDirect`로 분리, `CreateOrFallback`에서 해당 키만 검사해 폴백 유지. `SetTextRenderTypeDirect`에도 `[Guarded]` 추가 |
| U9-2 | `OfflineSession` (`FinalScore`, `ReadMasteryRawDirect`, `RenewGameSession`) | `[NoInlining]` 게임 멤버 헬퍼 2건에 `[Guarded]` 누락, `RenewGameSession`에서 `HookGuard.IsDisabled` 미확인 | `[Guarded]` 2건 추가 및 `RenewGameSession`에 `IsDisabled` 가드 추가 |
| U9-3 | `SongInfo_IsLock_Patch`, `SongInfo_IsNewSongMarkTarget_Patch`, `AddressableKeyRedirect.Prefix` | `HookGuard.Fail`로 비활성화 기록은 하지만 진입부에서 `HookGuard.IsDisabled`를 확인하지 않아 바인딩 실패 시 매 호출 예외 반복 가능 | 세 훅 모두 진입부에 `HookGuard.IsDisabled` 가드 추가 |
| U9-4 | `PlayAssist.ForcePerfect` / `SetPerfectDirect` | `SetPerfectDirect`에 `[Guarded]` 누락, 바인딩 실패 시 노트마다 예외 후 리플렉션 폴백 반복 | `SetPerfectDirect`에 보고용 `[Guarded("PlayAssist.SetPerfectDirect")]` 추가, 실패 시 해당 경로만 꺼서 이후 노트는 예외 없이 즉시 리플렉션 폴백 |
| U9-5 | `DiagnosticPatches.Apply` | 게임 타입 5종을 `typeof(...)`로 한 메서드에 직접 참조해 한 타입만 바뀌어도 나머지 진단 패치까지 JIT 실패 | `AccessTools.TypeByName` 문자열 조회로 개별 격리, `LogUpdatePostProcess` null 비교를 `is null`로 통일 |
| U9-6 | `UpdateResilience.TryCast<T>` | `SafeSetFieldOrProperty`는 `Nullable`/`Enum` 변환을 지원하지만 `SafeGetFieldOrProperty`는 미지원 | `Nullable.GetUnderlyingType` 및 `Enum` 변환 대칭 지원, 미사용 `using` 제거 |
| U9-7 | `tools/interop-harness` | `[NoInlining]` 격리 헬퍼에 `[Guarded]`를 빠뜨려도 기계 검사가 잡지 못함, `InteropHarness.csproj`에서 `NETSDK1138` 경고 출력 | `[Body]` 규칙 ④(비`[Guarded]` `NoInlining` 메서드의 게임 멤버 직접 참조 금지) 추가, `NormalizeDifficulty`·손상 미디어 파일 회귀 테스트 추가, `CheckEolTargetFramework=false` 설정 |

### 스레드 안전성 · 방어

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| Q9-1 | `CustomSongs` (`Current`, `s_baseFileName`, `s_baseSongId`), `CustomMedia.PreviewSong` | 메인·입력(HFTask)·오디오·Addressables 스레드가 공유하는 정적 필드에 `volatile` 누락 | `volatile` 지정 |
| Q9-2 | `CustomSongs.ExtendToMediaLength` | 커스텀 JSON에 `initialBpm <= 0`이 들어오면 잘못된 `endPosition` 계산 가능 | `bpm <= 0`이면 기본 `120` 사용 |
| Q9-3 | `CustomMedia.GetCover` | 2차 lock 구간에 `MaxCoverCache` 상한 재검사 없어 동시 로드 시 상한 초과 가능 | 2차 lock 삽입 직전 `MaxCoverCache` 퇴거 루프 추가 |
| Q9-4 | `CustomSongs.cs`, `CustomSongPatches.cs` | 리팩토링 후 남은 미사용 `using` | 정리 |

### 확인 항목 (인게임)

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)`.
- 선곡 화면 custom 카테고리 표시·잠금 없음, 일반 곡 잠금 표시 그대로.
- 커스텀 곡 플레이: 판정바·키뷰어, 올 퍼펙트, 오토 플레이 켬/끔, 결과 화면.

## 10차 (2026-11-19): 수정 기록 감사, 폴백 단락·리팩토링 및 하네스 `[Diag]`·`[NativeField]` 검증 추가

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 54개·`[HarmonyPatch]` 26개·`[Required]` 10개·`[Layout]` 277개·`[Body]` 384개 메서드(비`[Guarded]` NoInlining 2개)·신규 `[Diag]` 5개·신규 `[NativeField]` 2개·`[BmsFind]` 8건·`[TextSanitizer]` 10건·`[PureLogic]` 실패 0건. **인게임 실기 실행은 이 빌드로 미확인.**

### 수정 기록 감사 (1~9차 이력·HookGuard 키 전수 대조)

- `mod/*.cs` 전체의 `[Guarded]`·`HookGuard.IsDisabled`·`HookGuard.Fail` 키를 전수 대조하고, 1~9차 감사 기록과 현재 코드·`AGENTS.md`·`docs/hooks.md`의 정합성을 확인했다.
- 결과: 아래 U10-1~U10-3의 "사전 점검에서 꺼진 `[Guarded]` 키를 호출부가 단락하지 않던 지점" 5곳과, 문자열/네이티브 오프셋 타깃의 오프라인 검증 공백(U10-4)을 발견해 수정했다.

### 업데이트 내성 · 리팩토링

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U10-1 | `PlayAssist.ApplyAutoPlay` / `ReadIsScorable` | `InGameSettingHelper.IsScorable`가 사전 점검에서 실패해도 `ApplyAutoPlay`가 `AutoPlayHook`만 확인해 `Extra.AutoPlay`를 먼저 켠 뒤 예외로 되돌리는 흐름 | `ApplyAutoPlay` 진입부에서 `HookGuard.IsDisabled(IsScorableHook)`도 함께 확인해 기록 보호 안전장치가 깨졌으면 아예 켜지 않음 |
| U10-2 | `CustomMedia.SetClipData` | `SetClipDataDirect`가 `[Guarded]`이지만 실패 시 `HookGuard.IsDisabled`/`Fail`로 단락하지 않아 업데이트 후 매 클립마다 예외 후 리플렉션 폴백 반복 | `SetClipDataDirectHook` 상수로 단락·보고 |
| U10-3 | `CustomSongs` (`PopulateSongMeta`, `SetSongField`, `SetPatternField`) | `*Direct` 헬퍼 3종이 `[Guarded]`이지만 호출부가 `HookGuard.IsDisabled`/`Fail`로 단락하지 않아 곡/패턴 수만큼 예외 반복 가능 | 3종 모두 `HookGuard.IsDisabled`/`Fail`로 단락해 첫 실패(또는 사전 점검) 이후 바로 리플렉션/건너뛰기 처리 |
| U10-4 | `DiagnosticPatches.cs`, `tools/interop-harness` | `DiagnosticPatches`가 문자열(`TypeByName`)로 전환되면서 오프라인 하네스 검증 대상에서 빠졌고, `NativeField` 백킹 필드 2종도 오프라인 검증이 없었음 | `DiagnosticPatches.s_targets` 테이블화(리팩토링) + 하네스에 `[Diag]`(5종)·`[NativeField]`(2종) 검증 추가 |
| R10-1 | `CustomMedia.GetCover`, `CustomSongs.MakeFirstNoteChart` | `GetCover`의 LRU 퇴거 루프가 1차/2차 lock에 중복, `MakeFirstNoteChart`가 `notes` 누락/비정상 JSON에서 NRE 가능 | `EvictCoversIfFull()` 추출, `MakeFirstNoteChart` null/타입 방어 보강 |

## 11차 (2026-11-19): 리플렉션 폴백 부활, 하네스 `[Reflect]`·`[GuardKey]` 추가

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 54개·`[HarmonyPatch]` 26개·`[Required]` 10개·`[Layout]` 277개·`[Body]` 388개 메서드·`[Diag]` 5개·`[NativeField]` 2개·`[BmsFind]` 8건·`[TextSanitizer]` 10건·`[PureLogic]` 실패 0건, 신규 `[Reflect]` 호출부 35개(이름 전달 래퍼 3개)·신규 `[GuardKey]` `IsDisabled` 호출 42개·`Fail` 키 39종·`[Guarded]` 키 49종 실패 0. **인게임 실기 실행은 이 빌드로 미확인.**

### 발견: 리플렉션 폴백 층이 인터롭 타입에서 한 번도 동작하지 않았다

`UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty`는 "프로퍼티 → 백킹 필드(`_X_k__BackingField` 등)" 순으로 찾았는데, 백킹 단계가 `Type.GetField`만 썼다. Il2CppInterop은 IL2CPP 필드를 관리 필드가 아니라 **같은 이름의 프로퍼티**로 노출한다(관리 필드는 `NativeFieldInfoPtr_*` 정적 포인터뿐). 그래서 getter만 있는 `SongInfo.Id`나 소문자 필드(`HEAudioClip._bytes`) 같은 경우 폴백이 항상 `false`였다.

새 `[Reflect]` 검사를 수정 전 로직으로 돌린 실측: 35개 호출부 중 고유 이름 17개(읽기/쓰기 20건) 실패 — `HEAudioClip.bytes/audioFormat`, `SongCategoryResourceDataSet.categoryKey/displayedName/carouselBackground/detailFocusBackground/categoryColor`, `CategoryResource.resourceRenderType`, `SongInfo.Id/SonglistCategorizationTags/LockTypeString`, `PatternInfo.GroupId/PatternIndex/Level/PreciseLevel/Patterner/Difficulty`. 직접 경로(`*Direct`)가 정상인 현재 빌드에서는 드러나지 않았지만, 업데이트로 직접 경로가 깨지는 순간 "폴백이 받쳐 준다"는 1~10차의 전제가 거짓이었다.

### 업데이트 내성 · 정확성

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U11-1 | `UpdateResilience` | 백킹 폴백이 필드만 탐색 → 인터롭 타입에서 무효 (위 실측) | 후보 이름을 상속 계층까지 **필드 → 프로퍼티** 순으로 탐색(`FindBacking`, 쓰기/읽기 가능 여부 포함 캐시), 공통 `TrySet`/`TryGet` 추출, 인스턴스 없이 같은 탐색을 하는 `CanResolve(Type, name, write)` 추가 |
| U11-2 | `SongCategoryResourceCollection_GetDataSet_Patch.CreateFallback` | 기증 세트 복사가 문자열 배열 순회라 이름을 오프라인 검증할 수 없음 | `CopyMember(donor, target, name)` 래퍼로 호출부마다 상수 전달 |
| U11-3 | `CustomSongs` (`IsPreferredBaseSong`·`ReadValidDifficulties`·`RegisterSongMeta`) | `HookGuard.Fail`로 끄기만 하고 `IsDisabled`로 단락하지 않음. `IsPreferredBaseSong`은 패턴 수(수백)만큼 불려 업데이트 후 주입 때마다 그만큼 예외 반복 | 키를 `const`로 모으고 세 곳 모두 진입부 `IsDisabled` 단락 |
| U11-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | `IsCustom` 바인딩 실패로 꺼진 뒤에도 모든 곡 결과 전송마다 `IsCustom` 재시도·예외 | 꺼진 뒤에는 `CustomSongs.Current != null`(기존 catch 폴백과 같은 판정)만 사용 |

### 하네스 신규 검사 (`tools/interop-harness/ReflectCheck.cs`)

- **`[Reflect]`**: 모드 IL을 스택 시뮬레이션(선형 스캔 + 분기 대상 스냅숏)해 `SafeSet`/`SafeGet` 호출부마다 (대상 인자의 정적 타입, 이름 상수)를 뽑고, 모드 자신의 `UpdateResilience.CanResolve`를 리플렉션으로 불러 인터롭 타입에서 찾히는지 확인한다. 자기 인자를 그대로 넘기는 메서드는 "이름 전달 래퍼"로 인식(고정점 반복)해 그 호출부를 검사한다. 이름이 상수가 아니거나 대상 정적 타입이 인터롭 타입이 아니면 실패. 자기 검증: `SongInfo.Id` 쓰기 = true, 없는 이름 = false가 아니면 실패(`CanResolve` 퇴행 방지).
- **`[GuardKey]`**: 10차의 수작업 키 대조를 기계화. ① `IsDisabled(키)`의 키가 `[Guarded]` 이름도 `Fail` 키도 아니면 실패(단락이 절대 켜지지 않음), ② `Fail(키)`로 끄는 키를 `IsDisabled`로 단락하는 곳이 없으면 실패(9·10차 U9-3·U10-2·U10-3 유형 — 이번에 U11-3·U11-4 4건 발견), ③ 키가 문자열 상수가 아니면 실패(키를 인자로 받는 공통 헬퍼 제외).
- 한계: 스택 시뮬레이션은 C# 컴파일러 출력(전방 분기·삼항·`??`)에 맞춘 근사다. `calli`나 역방향 분기 안에서 인자를 만드는 경우는 정적 타입을 놓칠 수 있고, 그때는 "정적 타입 불명" 실패로 드러난다(통과로 숨지 않는다).

### 확인 항목 (인게임)

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)` — 이번 수정은 직접 경로가 정상이면 폴백을 타지 않으므로 기존 동작과 같아야 한다.
- 커스텀 곡 주입·선곡·플레이·결과 화면 회귀 없음.

## 12차 (2026-11-20): 미디어 길이 오판, 데이터 파일 손상 내성, 하네스 `[Mark]`·`[Fingerprint]` 추가

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 54개·`[HarmonyPatch]` 26개·`[Required]` 10개·`[Layout]` 281개·`[Body]` 390개 메서드·`[Diag]` 5개·`[NativeField]` 2개·`[BmsFind]` 8건·`[TextSanitizer]` 10건·`[PureLogic]` 실패 0건(Ogg 가짜 페이지 회귀 추가)·`[Reflect]` 35개·`[GuardKey]` 실패 0, 신규 `[Mark]` 4종·신규 `[Fingerprint]` 3항목 실패 0. **인게임 실기 실행은 이 빌드로 미확인.**

### 정확성 · 데이터 내성

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C12-1 | `MediaDuration.ReadOgg` | 파일 끝 64KB를 역탐색해 처음 만난 `"OggS"`의 granule을 길이로 썼다. 오디오 데이터 속 우연한 `OggS` 바이트나 다른 논리 스트림 페이지를 페이지로 오인할 수 있음. **실측**(수정 전 코드로 새 회귀 테스트): 2초짜리 파일을 22,675초로 읽음 → 커스텀 곡 차트 끝이 그만큼 연장될 수 있었다 | 페이지 헤더 검증(버전 0, 세그먼트 테이블이 버퍼 안) + 첫 페이지의 비트스트림 일련번호 일치만 인정. `PureLogicTests`에 가짜 꼬리 페이지 회귀 추가 |
| C12-2 | `CustomCharts.Process` / `ReadAll` | 차트 스트림 읽기 실패 시 빈 배열로 이어가, 오버라이드 JSON이 없는 **일반 곡**도 빈 차트 스트림으로 바뀜 | `ReadAll`은 실패 시 `null`, 원본을 처음으로 되감을 수 있으면(`CanSeek`) 원본 그대로 반환 |
| C12-3 | `CustomSongs.LoadSongIdMap` / `SaveSongIdMap` | `File.WriteAllText` 직접 덮어쓰기라 저장 도중 종료 시 파일이 잘리고, 다음 실행에서 읽기 실패 → 빈 맵 → 곧바로 덮어써 **모든 커스텀 곡의 `hwa_NNN`·`PatternIndex`가 다시 매겨짐**(손상 파일도 사라짐) | 임시 파일에 쓰고 `File.Replace`로 교체(직전본 `.bak`). 읽기 실패 시 손상 파일을 `.corrupt`로 보관하고 `.bak`에서 복구 후 즉시 재저장 |
| C12-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | 패턴 번호를 못 읽을 때의 폴백이 `CustomSongs.Current`를 썼는데, `Current`는 `PlayDirector.Exit`·선곡 복귀에서 지워진다. `SendGameEnd`와 `Exit`의 순서는 **미실측**이라 커스텀 곡 결과를 일반 곡으로 오판해 서버로 보낼 여지 | 정리에서 지우지 않는 `CustomSongs.LastStarted`(가장 최근 `RequestGameStart`의 곡, 일반 곡이면 null)로 판정 |

### 하네스 신규 검사

- **`[Mark]`** (`ReflectCheck.RunMarkKeys`): `ModHealth.Mark(키)` 상수와 `ReportPlay`의 `s_fired.Contains(키)` 상수를 대조. 확인하는 키를 아무도 Mark하지 않으면 매 플레이 "훅 미호출" 거짓 경고, Mark만 하면 죽은 표시 → 둘 다 실패.
- **`[Fingerprint]`** (`Program.VerifyFingerprint`): `ModHealth.TestedBuildId`·`TestedGameAssemblySize`·`TestedLocateCount` 상수를 설치된 게임의 매니페스트 `buildid`·`GameAssembly.dll` 크기·Locate 엄격 조건 건수와 대조. 업데이트 후 확인 순서 4단계(검증 기준 갱신)를 기계화했다 — 게임이 바뀌었으면 **의도적으로 실패**하며 갱신할 값을 출력한다.

### 확인 항목 (인게임)

- 커스텀 곡 스캔 후 `UserData\PLATiNALAB\song_ids.json`과 `song_ids.json.bak`(두 번째 저장부터)이 생기고 곡 번호가 유지되는지.
- 커스텀 곡 결과 화면: `SendGameEnd 서버 전송 생략` 로그(정상 경로는 `IsCustom`이라 동작 변화 없음).

## 13차 (2026-11-20): Harmony 인자 바인딩 오프라인 검증(`[PatchArgs]`), MP4·UTF-8·BMS·오버레이 경계값 수정

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 54개·`[HarmonyPatch]` 26개·신규 `[PatchArgs]` 30개 메서드·`[Required]` 10개·`[Layout]` 283개·`[Body]` 390개 메서드·`[Diag]` 5개·`[NativeField]` 2개·`[BmsFind]` 8건·`[TextSanitizer]` 10건·`[PureLogic]` 실패 0건(MP4 길이 미정·비표준 버전, 과장 UTF-8, 탭 구분 BMS 헤더 회귀 추가)·`[Reflect]` 35개·`[GuardKey]`·`[Mark]` 4종·`[Fingerprint]` 3항목 실패 0. **인게임 실기 실행은 이 빌드로 미확인.**

### 업데이트 내성 · 하네스 신규 검사

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U13-1 | `tools/interop-harness/Program.cs` (`[PatchArgs]`) | `[HarmonyPatch]`는 대상 메서드 존재만 확인했고, `Prefix`/`Postfix`/`Finalizer`의 이름 바인딩 인자(`patternId`, `songId`, `patternStream` 등)와 `__instance`/`__result`/`__0`/`__state`가 대상 시그니처와 맞는지 검증하지 않았다. 게임 업데이트로 인자 이름이 바뀌면 빌드·하네스가 모두 통과한 뒤 런타임 Harmony 패치 시점에 실패한다 | `VerifyPatchMethodParameters` 추가 — 26개 `[HarmonyPatch]` 클래스의 30개 패치 메서드 인자 이름·타입·특수 파라미터 바인딩을 실제 인터롭 `MethodInfo`와 오프라인 대조 |

### 정확성 · 경계값 수정

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C13-1 | `MediaDuration.ReadMp4` / `FindBox` | ISO/IEC 14496-12의 길이 미정(`0xFFFFFFFF`/`ulong.MaxValue`, fragmented/streamed MP4)을 그대로 초로 나눠 49.7일 등으로 오판 가능, `mvhd` 버전 0/1 외 바이트를 버전 0으로 처리, 64비트 확장 박스 크기(`size == 1`) 경계·오버플로 미검사 | `version` 0/1 명시 검증, `0`/`uint.MaxValue`/`ulong.MaxValue`는 `null` 반환, `FindBox` 범위·오버플로 검사 및 `PureLogicTests` 회귀 추가 |
| C13-2 | `EncodingHelper.IsValidUtf8` | 수동 비트 검사가 과장 UTF-8(`0xC0`/`0xC1`), 서로게이트(`ED A0..BF`), `U+10FFFF` 초과를 허용해 CP949/GBK 유효 바이트(`0xC0 0xA1` 등)를 UTF-8로 오판 가능 | RFC 3629 엄격 `UTF8Encoding(false, throwOnInvalidBytes: true)` 기반으로 교체 + 회귀 테스트 추가 |
| C13-3 | `BmsConverter.Parse` / `Convert` | 헤더 구분자가 공백(`' '`)만 허용돼 탭(`#TITLE\t...`, `#WAV01\t...`) 헤더를 무시, 롱노트 끝 위치가 시작 이하(`pos <= start`)여도 0길이 롱노트 생성 | `HeaderSeparators = { ' ', '\t' }` 지원, `pos <= start` 롱노트는 단노트/경고로 방어 + 회귀 테스트 추가 |
| C13-4 | `PlayOverlay.UpdateJudgmentBar` | 새 판정 틱(`TickN`)을 추가할 때 `s_label`만 `SetAsLastSibling()`을 호출해 `s_labelShadow`가 새 틱 뒤로 가려짐 | `s_labelShadow.transform.SetAsLastSibling()`을 `s_label` 직전에 함께 호출 |

## 14차 (2026-11-22): 재감사 잔여 항목 정리 (v1.2.0)

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 실패 0건 — WAV 길이·`#RANDOM` 회귀 추가, 나머지 검사 동일). **인게임 실기 실행은 이 빌드로 미확인.** 오토 플레이를 공식 곡에도 켤 수 있는 범위 문제는 소유자 결정으로 이번 차수에서 제외했다(기록 보호는 여전히 `IsScorable` 안전장치에만 의존, 인게임 미확인).

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C14-1 | `CustomSongs.ExtendToMediaLength` / `MediaDuration` | 음원 길이를 못 읽으면(Opus, WAV 등) 조용히 `return`해 `endPosition`이 기반 곡 길이 그대로 → BGM·BGA 중간에 결과 화면으로 넘어감 | `MediaDuration.Audio`(RIFF면 WAV 아니면 Ogg) 추가, 음원·영상 길이를 못 읽으면 경고 로그 |
| C14-2 | `BmsConverter.Parse` | `#RANDOM`/`#IF`를 무시해 모든 분기의 오브젝트가 한꺼번에 들어가 노트가 겹침 | 1번 분기만 변환 + 경고 (중첩 `#IF`는 미지원). 회귀 테스트 `BmsRandom` |
| C14-3 | `CustomSongs.IsCustomId` / `IsCustomSong` | 접두사(`hwa_`)만 봐서 공식 곡 ID가 우연히 `hwa_`로 시작하면 잠금·보유 판정이 바뀜 | 등록된 ID(`s_byId`)인지까지 확인. 네이티브 접두사 검사가 안 맞는 일반 곡은 이전처럼 할당 없이 종료 |
| C14-4 | `PlayOverlay` / `ModConfig` | 판정바(24×300)·키 칸(44)이 픽셀 고정이라 4K·HiDPI에서 작음 | `OverlayScale`(0.5~4) 추가, 배치 캐시 키에 배율 포함 |
| C14-5 | `AddressableKeyRedirect.PatchedCount`, `ModHealth.cs`의 `global using` | 읽는 곳이 없는 프로퍼티, 관련 없는 파일에 숨은 전역 using | 삭제 / `mod/GlobalUsings.cs`로 이동 |

### 확인 항목 (인게임)
- 선곡 화면: 일반 곡 잠금 표시가 이전과 같은지, custom 카테고리 곡이 잠기지 않는지 (`IsCustomId` 변경).
- `OverlayScale=2`로 올렸을 때 판정바·키뷰어 배치와 글자 크기.
- WAV `music`을 쓰는 커스텀 곡이 끝까지 재생된 뒤 결과 화면으로 넘어가는지.

## 15차 (2026-11-23): 전체 재감사 (경량)

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Guarded]` 54·`[HarmonyPatch]` 26·`[PatchArgs]` 30·`[Required]` 10·`[Layout]` 283·`[Body]` 394·`[Reflect]` 35·`[GuardKey]`·`[Mark]`·`[Fingerprint]` 모두 실패 0). **인게임 실기 실행은 이 빌드로 미확인.**

- 병목 점검: `Locate` 훅(네이티브 접두사 검사 후 할당 없이 종료), `PlayOverlay.Update`(비플레이 시 조기 반환, 틱 위치·글자는 버전 변경 시에만 갱신), `ModConfig.Load`(곡 시작 시에만, 수정 시각 비교)를 재확인 — 추가 개선점 없음.
- 전수 감사(`mod/` 22개 파일 정독, 하네스·릴리즈 스크립트 포함) 결과:
  - C15-2 `CustomSongs.ExtendToMediaLength`: 초기 BPM 하나로 `endPosition`을 계산해 BPM이 뒤에서 빨라지는 곡은 길이가 모자라 중간에 끝남 → `BmsConverter.PositionAfterSeconds`(구간별 반영). 회귀 테스트 추가, 첫 구현이 `JsonValue<int>`에서 `TryGetValue<double>` 실패로 하네스에 잡혀 JSON 텍스트 파싱으로 수정.
  - C15-3 `BmsConverter.Convert`: 겹친 노트 중복 제거, 명시 `lanes` 5개 이상이면 앞 4개로 제한 (회귀 테스트 `BmsDuplicate`).
  - C15-4 `CustomMedia.GetCover`: `File.ReadAllBytes` 예외 시 "실패 파일" 표시가 남아 파일 수정 전까지 재시도하지 않음 → 예외 때 표시 제거.
  - 확인만 하고 고치지 않은 것: `InGameSettingManager.Save` Postfix는 원본이 예외를 던지면 실행되지 않아 오토 플레이 값이 복원되지 않을 수 있음(발생 경로 미확인, Finalizer 전환은 인게임 확인 후), `GetCover`의 동시 호출 시 일시적 null(선곡 UI는 메인 스레드라 영향 없음으로 판단).
- C15-1 `Core.OnInitializeMelon`: 시작 로그가 `v1.1.0`으로 하드코딩돼 1.2.0 빌드와 불일치 → `Info.Version` 사용.
- 게임 빌드는 여전히 `25981392`로 동일해 검증 기준 상수 갱신 없음.

## 16차 (2026-11-23): 전체 재감사 → v1.2.1

- C16-1 `CustomSongs.ExtendToMediaLength`/`PrepareChart`/`MakeFirstNoteChart`, `BmsConverter.Convert`: `JsonValue.GetValue<double>()`는 int로 만든 값(예: `bgms`가 없을 때 만들던 `["position"] = 1`)과 문자열 숫자에서 `InvalidOperationException`을 던져, `PrepareChart`의 catch로 빠지면서 길이 연장이 조용히 생략됐다 → `BmsConverter.ReadDouble`(int/double/JsonElement/문자열 공통) 하나로 통일, 새 `bgms`는 `1.0`으로 생성. 회귀 테스트 `ReadDouble`.
- C16-2 `BmsConverter.Parse`: `#ELSE`/`#ELSEIF`를 몰라 1번 분기와 `#ELSE` 분기가 함께 들어갔고, `#IFEND`(일부 에디터의 `#ENDIF` 별칭)는 분기를 닫지 못해 그 뒤 오브젝트가 전부 빠질 수 있었다 → 분기 선택 상태(`branchTaken`) 추적. 회귀 테스트 `BmsElse`.
- C16-3 `BmsConverter.Convert` 중복 제거: (시작, 끝, 레인) 기준이라 단노트 + 같은 자리 롱노트 시작이 둘 다 남았다 → (시작, 레인) 기준으로 합치고 더 긴 노트를 남긴다. 회귀 테스트 `BmsOverlapHold`.
- C16-4 `#BPM 0`·음수가 `initialBpm`으로 들어가던 문제 → 무시하고 기본 130. 회귀 테스트 `BmsZeroBpm`.
- C16-5 `PlayAssist.InGameSettingManager_Save_Patch`: 15차에 "확인만" 했던 Postfix 미실행 문제를 Finalizer로 전환 (반환형 void, `__exception` 없음 → 원본 예외는 그대로 다시 던져진다).
- 병목: 새 코드는 차트 변환(플레이당 1회)에만 있고 핫패스 변경 없음.

## 17차 (2026-11-23): 전체 재감사 → v1.3.0

- C17-1 `Core`/`SafePatcher` (**업데이트 내성, 가장 큰 구멍**): 이 모드만 MelonLoader 자동 `PatchAll`에 의존하고 있었다. Harmony `PatchAll`은 패치 클래스를 차례로 처리하다 하나라도 예외(대상 삭제·오버로드 추가로 모호·인자 이름 변경)가 나면 뒤 클래스를 전부 건너뛴다. 그러면 `ModHealth`가 필수 패치 누락으로 커스텀 곡을 통째로 끄거나, 필수가 아닌 기능(판정바·오토 플레이 등)이 조용히 사라졌다. 문자열 대상 훅(`PlayDirector "Awake"/"OnDestroy"`, `PatternPlayer "ProcessInputEvent"`)은 컴파일 오류로도 드러나지 않는다. → `[assembly: HarmonyDontPatchAll]` + `SafePatcher.ApplyAll`(클래스 단위 try/catch, 형제 모드 sxtg2-update·DEFLATE·PUMP·muse-dash와 같은 방식). 하네스 `[SafePatch]`가 되돌림을 막는다.
- C17-2 `CustomSong.MusicNames`: WAV는 재생(`CreateAudioClip` RIFF 판별)·길이(`MediaDuration.Audio`) 모두 지원하는데 탐색 목록이 `.ogg`뿐이라 `music.wav`가 무시되고 기반 곡 음원이 나왔다. README도 WAV 지원으로 안내하고 있었다 → `.wav` 이름 추가(`.ogg` 우선).
- C17-3 `PlayOverlay` 병목: 인터롭의 `Mathf.*`, `Color`/`Rect`/`Vector2` 생성자, `Rect.x` 등 프로퍼티, `Color.white`는 관리 코드가 아니라 `il2cpp_runtime_invoke`다. 판정바는 틱(최대 32)마다 매 프레임 `Mathf.Clamp01`·`new Color`·`Image.enabled` 게터를 불렀고, `Update`는 매 프레임 `Screen.width/height`·`s_root == null`을 읽었다 → `Rgba`/`Vec2`/`Box`(필드 직접 대입), `MathF`, 관리 플래그(`s_built`·`s_tickEnabled`·`s_labelShown`), 30프레임 간격 재확인. 모양 스프라이트 생성(픽셀마다 `Mathf`+`new Color`, 300×24면 수만 번)도 관리 코드로.
- C17-4 기타 핫패스: `GetDataSet` Postfix가 모든 카테고리 키에서 `__instance == null`(Unity 비교)을 먼저 하던 것을 키 비교 뒤로, `SoundData.FromHEAudioClip`(효과음마다)·`DetermineRunning` 해제(매 프레임)의 `== null`을 `is null`로. `BuildNameBanners` 로그는 `DiagnosticLogs=1`일 때만.
- 확인만 하고 고치지 않은 것: 미리듣기 음원을 메인 스레드에서 `File.ReadAllBytes`로 읽는 비용(파일당 1회, LRU 8개 캐시 — 큰 WAV는 선곡 시 짧은 멈춤이 있을 수 있음. 비동기화는 HEAudio 쪽 스레드 안전성을 실기로 확인한 뒤), BMS 변환 캐시 스탬프에 `info.txt`(lanes)가 빠진 것(`info.txt`는 시작 시 한 번만 읽으므로 재시작 필요 — 기존 동작과 같음).
- 검증: 빌드·하네스는 게임 PC에서 실행(결과는 아래 확인 항목·커밋 메시지 참고). **인게임 실기는 이 빌드로 미확인.**

## 18차 (2026-11-24): v1.3.0 게임 PC 빌드·하네스 실측 검증 + 경계값 보강

검증: Release/Debug 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[SafePatch]` 포함 전 항목 통과). **인게임 실기 실행은 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C18-1 | `PlayOverlay.Build` | 17차에서 추가한 관리 플래그 `s_labelShown = false`와 달리 `NewText` 직후 `TextMeshProUGUI.enabled`는 기본 `true`라 첫 판정 전 초기 상태가 어긋남 | `Build()`에서 `s_label.enabled = false; s_labelShadow.enabled = false;` 명시 초기화 |
| C18-2 | `MediaDuration.ReadWav` | WAV 파일에서 `data` 청크가 `fmt `보다 먼저 나오면 `byteRate == 0`으로 즉시 `null` 반환, `fmt ` 청크 끝 경계 미검사 | `byteRate`·`dataLen`을 독립 기록해 순서 무관하게 둘 다 확보되면 계산, `body + 16 <= len` 검사 + 회귀 테스트(`data`-first WAV) 추가 |
| C18-3 | `BmsConverter.Parse` | `#SETRANDOM n`의 지정 분기 값 `n`을 무시하고 항상 1 고정, 디렉티브가 `StartsWith`라 접두사가 겹치는 비표준 헤더 오인 가능, `headerOnly` 스캔 시 `#RANDOM` 경고 중복 출력 | `#SETRANDOM n` 분기 값 반영, 공백/탭/줄끝 경계 검사(`IsDirective`), `headerOnly` 경고 생략 + 회귀 테스트(`BmsSetRandom`) 추가 |
| U18-1 | `SafePatcher.cs` | 17차 클라우드 커밋(`4d32c8c`)에 `using MelonLoader;`가 빠져 `[assembly: HarmonyDontPatchAll]` 컴파일 오류(CS0246), `ApplyAll` 중복 호출 가드 없음 | `using MelonLoader;` 추가, `s_applied` 가드 및 `harmony`/`assembly` null 방어 추가 |

## 19차 (2026-11-25): 오프라인 독립 실행 커밋(decf3b7) 감사 → v1.4.0

대상: 18차 이후 들어온 `decf3b7`(스팀/서버 우회·커튼 패치, 1,067줄)과 그 영향을 받은 기존 경로. 나머지 파일은 18차 결과 위에서 재확인.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (신규 `[Offline]`·`JsonMapFile`·`SongOwnership` 포함). `[Offline]`은 게이트 한 줄을 일부러 지운 빌드로 실패하는 것까지 확인(변이 테스트). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C19-1 | `SteamBypassPatches` 전체 (38개 클래스) | 우회가 게이트 없이 모든 사용자에게 적용: 스팀으로 정상 실행해도 SDK 초기화·로그인이 생략되고 서버 오류 팝업이 숨겨졌다 | `Offline.Enabled`(config `OfflineMode`, 기본 0, 시작 시 한 번 읽음)일 때만 동작. 하네스 `[Offline]`이 게이트 누락·`[OfflineOnly]` 누락을 잡는다 |
| C19-2 | `SongInfo.IsAvailable/IsNotOwned/IsLock/IsNewSongMarkTarget` | 커스텀 곡 확인을 지워 모든 공식 곡을 무조건 해금 — 소유하지 않은 유료 DLC 곡까지 열림 (게임에 `DlcProductIdCollection` 존재) | 커스텀 곡만 고정값. 공식 곡은 온라인에서 원본 결과를 `SongOwnership`(`UserData\PLATiNALAB\song_ownership.json`)에 기록하고, 오프라인에서는 기록값 재현·기록 없으면 잠김 |
| C19-3 | `OfflineSession` `RequestGameStart`/`RenewGameSession`/`SendGameEnd` | 공식 곡도 항상 로컬 처리 → 온라인 사용자의 공식 곡 기록이 서버로 가지 않음. `CustomSongsAllowed` 확인 삭제, `SendGameEnd` 훅이 꺼지면 커스텀 곡 결과가 서버로 갈 수 있게 됨(`LastStarted` 판정 삭제 — 11차 수정의 회귀) | 공식 곡 로컬 처리는 `OfflineMode=1`일 때만. 커스텀 곡 판정·`LastStarted` 폴백·`CustomSongsAllowed` 확인 복원 |
| C19-4 | `Application.Quit` Prefix | 무조건 `false` → 게임 메뉴의 종료가 동작하지 않음 | 오프라인 모드에서 로그인 완료 전이거나 오류 팝업을 막은 뒤 15초 안일 때만 막음 (`Offline.ShouldBlockQuit`) |
| C19-5 | 오프라인 프로필 | 제작자의 스팀 ID·닉네임이 공개 DLL에 하드코딩 | `OfflineUserId`/`OfflineNickname` 설정 (기본 `PLAYER`) |
| C19-6 | `CurtainBypassPatches` | 온라인에서도 커튼을 강제로 끔(원본 연출 손상 가능). `DetailViewerManager.SetSong`(곡을 넘길 때마다)마다 씬 전체 `FindObjectsOfType` 2회 — 선곡 스크롤 병목 | 커튼 정리는 오프라인 모드만. `SetSong` 경로는 마지막 정리 후 1초 안이면 건너뜀. `SectionController.Initialize`(커스텀 패턴 방어)는 유지 |
| C19-7 | 소유 기록 훅의 곡 ID 읽기 (신규 코드 병목 방지) | 판정 게터는 곡마다 여러 번 불려, 게터(`il2cpp_runtime_invoke`+문자열 할당)로 ID를 읽으면 곡 수만큼 비용이 쌓임 | `CustomSongs.ReadSongIdCached`: 백킹 필드의 IL2CPP 문자열 포인터로 캐시, 포인터가 같아도 내용 재비교(할당 없음)로 주소 재사용 오인 방지, 자체 검증 32건은 게터와 대조. 저장은 변경 3초 뒤 메인 스레드에서 한 번 + 종료 시 |
| C19-8 | `song_ids.json` 읽기·쓰기 | 손상 복구·교체 저장 로직이 `CustomSongs`에만 있어 새 파일에 재사용 불가 | `JsonMapFile`로 공용화(하네스 회귀 테스트: `.bak` 생성, `.corrupt` 보관 후 복구, 백업까지 손상 시 초기화, 최소값 필터) |
| C19-9 | `SongOwnershipStore` 생성자 (하네스가 찾은 신규 코드 결함) | 범위 밖 비트만 있는 항목이 빈 기록으로 남음 | 마스킹 후 0이면 버림 |

설계 결정 (소유자 확인, 2026-11-25): 오프라인 모드는 옵트인, 공식 곡 소유 판정은 온라인 기록 재현. 소유하지 않은 유료 곡을 여는 기능은 공개 릴리즈에 넣지 않는다.

확인 항목 (인게임):
- `OfflineMode=0` + 스팀: 로그인·공식 곡 기록 전송·메뉴 종료가 원본대로인지, 선곡 화면을 연 뒤 종료하면 `song_ownership.json`이 생기는지, 선곡 스크롤 체감 속도(소유 기록 Postfix 추가).
- `OfflineMode=1`: 스팀 없이 시작 → 보유 곡만 열림, 미보유 곡 잠김, 결과 화면, 커튼 정리, 메뉴 종료(로그인 후·오류 15초 후) 동작.

## 20차 (2026-11-25): v1.4.0 전체 재감사 → v1.4.1

대상: `mod/` 27개 파일 중 19차 신규·변경 경로(`OfflineMode`·`SteamBypassPatches`·`CurtainBypassPatches`·`SongOwnership(Store)`·`JsonMapFile`·`ModHealth`·`CustomSongPatches` 보유 판정)를 정독하고, 나머지는 19차 결과 위에서 핫패스만 재확인.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[HarmonyPatch]` 71·`[PatchArgs]` 78·`[Required]` 10+7·`[Offline]` 44 포함 전 항목 실패 0). 새 `[Required]` 오프라인 대조는 이름 하나를 일부러 틀린 빌드(`SteamAPI.InitExx`)로 실패하는 것까지 확인(변이 테스트). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C20-1 | `ModHealth` (업데이트 내성) | 필수 패치 점검이 커스텀 곡 경로만 봤다. `OfflineMode=1`에서 스팀 SDK·로그인 우회 패치가 업데이트로 빠지면(SafePatcher가 그 클래스만 건너뜀) 원인 로그 없이 기동 실패·로그인 대기 | `s_offlineRequiredPatches` 7종을 오프라인 모드일 때만 점검해 `[Health] 오프라인 모드 필수 패치 누락` + 대처법(`OfflineMode=0`) 로그. 커스텀 곡 주입은 끄지 않음. 하네스 `[Required]`가 이름 대조 |
| C20-2 | `Offline.ShouldBlockQuit` (업데이트 내성) | "로그인 완료 전" 판정은 `LoginAndLoadProfile` 우회 성공 또는 `SongSelectDirector.Awake`에서만 풀린다. 업데이트로 두 훅이 모두 꺼지면 메뉴 종료가 영구히 막힘 | 시작 후 180초가 지나면 부팅 완료로 간주 + 경고 로그 |
| C20-3 | `Application.Quit` | `Quit()`만 패치 — 게임이 `Quit(int)`를 쓰면(또는 업데이트로 바꾸면) 오프라인 실행이 오류로 그대로 꺼짐 | `Application_QuitExitCode_Patch` 추가(같은 정책, `[OfflineOnly]`) |
| C20-4 | `CurtainBypassManager` (병목) | 19차 스로틀 후에도 선곡 스크롤 중 1초마다 씬 전체 `FindObjectsOfType` 2회 | 직전 정리에서 잔류 커튼 0개면 `s_sceneClean` → 다음 씬 전환 신호(`Awake`·`OnSceneVisible`·`Leave`)까지 `SetSong` 경로 스캔 생략 |
| C20-5 | `SteamBypassPatches` 로그 (병목) | 오프라인에서는 모든 API 호출이 실패해 더미 응답·오류 팝업 차단 로그가 호출마다 `Latest.log`에 쓰임 (소셜 랭킹은 곡을 넘길 때마다 호출 가능) | 더미 응답 성공 로그 10종은 `Offline.LogOnce`, 오류 팝업 차단 경고 7곳은 `Offline.WarnThrottled`(키당 10초, 생략 건수 표시) |
| C20-6 | `JsonMapFile.Write` (데이터 내성) | `File.Replace`를 지원하지 않는 볼륨(FAT32·네트워크·일부 동기화 폴더)이나 `.bak` 잠김이면 저장 자체가 실패 → `song_ownership.json`은 3초마다 재시도만 반복 | 실패 시 `.bak` 복사 + 덮어쓰기 이동으로 저장, 경고 로그 |

확인만 하고 고치지 않은 것:
- `JsonMapFile.TryRead`는 키를 `OrdinalIgnoreCase`로 읽는다. 대소문자만 다른 공식 곡 ID가 있으면 보유 기록이 합쳐질 수 있으나 확인된 사례 없음 — `song_ids.json`(폴더명, Windows 대소문자 무시)과 공용이라 유지.
- 온라인에서 서버 보유 정보가 오기 전에 판정 게터가 불리면 일시적 값이 기록될 수 있다. 값이 바뀌면 덮어쓰므로 선곡 화면을 한 번 정상 표시한 뒤 종료하면 맞는 값이 남는다(README 권장 순서와 같음).
- 첫 구현의 `ConcurrentDictionary.GetOrAdd` 람다가 `CS0656`을 냈다 → 람다 없는 형태로 작성 (AGENTS.md Dead Ends에 추가).

확인 항목 (인게임): AGENTS.md §7의 20차 항목.

## 21차 (2026-11-26): 20차에서 얕게 본 파일 정독 → v1.4.2

대상: 20차는 오프라인 경로 위주였다. 이번에는 `AddressableKeyRedirect`·`OfflineSession`·`PlayAssist`·`CustomMedia`·`CustomCharts`·`CustomSongs` 판정 경로·`PlayOverlay` 갱신/생성 경로를 정독했다.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Layout]` 366·`[Body]` 536 포함 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C21-1 | `CustomSongs.IsCustomSong` (병목) | 접두사 `hwa_`가 맞으면 등록 여부를 보려고 매번 `SongInfo.Id` 게터(`il2cpp_runtime_invoke` + 문자열 할당)를 불렀다. 커스텀 곡은 `IsAvailable/IsNotOwned/IsLock/IsHidden` 판정 게터마다 이 경로를 탄다 | 19차의 포인터 캐시 `ReadSongIdCached`로 읽는다 |
| C21-2 | `CustomSongs.ReadSongIdCached` (병목) | 캐시 조회·저장마다 `lock` 2회. 판정 게터는 로딩 스레드에서도 불려 경합 가능 | `ConcurrentDictionary`로 lock 없이 읽기 |
| C21-3 | `CustomMedia.GetCover` (병목) | 선곡 화면에서 배너가 갱신될 때마다 커스텀 커버마다 `File.GetLastWriteTimeUtc`(디스크 메타데이터 조회) | 같은 커버는 1초 안이면 stat 없이 캐시 반환 (핫리로드는 최대 1초 늦게 반영) |
| C21-4 | `PlayOverlay.Update`/`Build` (업데이트 내성·누수) | 업데이트로 uGUI/TMP 멤버가 바뀌어 `Build()`가 도중에 실패하면, 만들다 만 루트 GameObject가 프레임마다 새로 쌓였다. 갱신이 실패하면 `WarnOnce`로 로그만 줄이고 예외는 매 프레임 계속 던졌다 | `Build` 실패 시 루트 파괴(`DestroyRoot`). 120프레임 연속 오류면 이번 실행 동안 오버레이를 끄고 `[PlayOverlay] … 연속 오류` 오류 로그 |

확인만 하고 고치지 않은 것:
- `CustomCharts.ToStream`은 `MemoryStream` 생성에 실패하면 빈 스트림을 돌려준다(원본으로 되돌리지 않음). 인터롭 `MemoryStream` 생성자가 깨지면 이미 다른 경로도 함께 깨지므로 유지.
- `AddressableKeyRedirect.Prefix`는 커스텀 키마다 치환 문자열을 새로 IL2CPP 문자열로 만든다. 플레이당 수 건이라 캐시하지 않음.
- `InGameSettingManager.Save`·`BGAPlayer.SetClip`의 Unity `== null`은 저장·플레이 시작 때 한 번이라 유지.

확인 항목 (인게임): AGENTS.md §7의 21차 항목.

## 22차 (2026-11-26): 게임 업데이트(Build 26909943) 실측 대응·Addressables 탐색 단락·미리듣기 정리 강화 → v1.4.3

대상: 게임 업데이트로 변경된 바이너리 지문 확인, `AddressableKeyRedirect` 키 탐색 경로, `CustomMedia` 미리듣기 생명주기, `PlayOverlay` 곡 전환 초기화.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[HarmonyPatch]` 72개·`[PatchArgs]` 79개·`[Fingerprint]` 갱신 통과 등 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C22-1 | `ModHealth.TestedBuildId` / `TestedGameAssemblySize` (지문 갱신) | 게임 업데이트로 Steam 매니페스트 `buildid`가 `26909943`, `GameAssembly.dll` 크기가 `107,589,120`바이트로 변경되어 하네스 `[Fingerprint]` 실패 및 시작 시 경고 발생 | 최신 빌드 기준(`26909943` / `107589120`)으로 갱신하여 지문 검증 통과 |
| C22-2 | `CustomSongs.FindIdIn` (병목) | `Addressables.Locate`에서 모든 에셋(수백~수천 개) 로드마다 불리는데, 접두사 확인 없이 `s_songsByIdLengthDesc` 배열 전체를 선형 탐색 | `text.Contains(IdPrefix)` 단락을 먼저 확인하여 비-커스텀 에셋 로딩 시 O(1)로 배열 순회 완전 생략 |
| C22-3 | `CustomMedia.PreviewSong` / `PreviewSoundController.Stop` (상태 누수 방지) | `PreviewSoundController.Play`만 후킹하고 `Stop`이 없어, 미리듣기가 멈춘 뒤에도 `PreviewSong`이 이전 커스텀 곡으로 잔류해 음원 캐시 방출 차단 및 공식 기반 곡 미리듣기 시 이전 커스텀 음원 재생 위험 존재 | `PreviewSoundController.Stop` Prefix 훅을 추가해 `CustomMedia.PreviewSong = null;`로 안전하게 초기화 |
| C22-4 | `PlayOverlay.Reset` (초기화 안정성) | `Reset()` 시 판정 목록은 비우지만 `s_labelShown` 플래그가 유지되어, 곡 재시작 시 1프레임 동안 이전 곡의 마지막 판정 텍스트가 깜빡일 가능성 존재 | `Reset()`에서 `s_labelShown = false;` 명시적 초기화 |

확인 항목 (인게임): AGENTS.md §7의 22차 항목.

## 23차 (2026-11-27): BMS 변속 호환성·롱노트 키워드 정규화·I/O 및 컬렉션 심층 최적화 → v1.4.4

대상: `BmsConverter` 채널 파싱 및 키음 역할 판정, `CustomCharts` 스탬프 생성 I/O, `MediaDuration` WAV 청크 방어, `OfflineSession` 계산식 널 방어, `PlayOverlay` 틱 만료 처리.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[HarmonyPatch]` 72개·`[PatchArgs]` 79개·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C23-1 | `BmsConverter.Parse` (BMS 호환성 버그) | `#WAV`에 3자리 키(001~999)가 있으면 `width=3`이 되어, BMS 표준상 항상 2자리 키(`#BPMxx`)인 08 채널(BPM 변경)까지 3자리씩 끊겨 변속이 누락되거나 깨짐 | `int w = (channel == "03" \|\| channel == "08") ? 2 : width;`로 08 채널도 2자리 폭 고정 |
| C23-2 | `BmsConverter.RoleOf` (키음 매칭 누락) | `"hold start"`, `"holdstart"`만 매칭하여 차트 제작자들이 자주 쓰는 언더스코어/하이픈(`hold_start`, `hold-start`, `long_start`, `hold_end`)이 일반 단노트로 처리됨 | 공백·언더스코어·하이픈을 제거한 정규화 문자열(`normalized`)로 검사하여 폭넓은 네이밍 지원 |
| C23-3 | `CustomCharts.StampOf` (I/O 병목) | `File.Exists`와 `File.GetLastWriteTimeUtc`를 연달아 호출하여 파일당 2회씩 시스템 콜 발생 | `File.Exists`를 생략하고 바로 `GetLastWriteTimeUtc` 호출(파일 부재 시 0 처리)로 stat 디스크 시스템 콜 50% 절감 |
| C23-4 | `MediaDuration.ReadWav` (무한 루프 방어) | 비정상 청크나 `size` 오버플로로 `nextPos <= pos`가 되는 경우 무한 루프 위험 | `if (nextPos <= pos) break;` 안전장치 추가 |
| C23-5 | `OfflineSession.ComputeAccuracy` (방어적 코딩) | `request.Judge`가 null일 때 `AccuracyV2Formula` 호출 시 NRE 발생 가능 | `request?.Judge == null ? 0 : ...` 널 가드 추가 |
| C23-6 | `PlayOverlay.UpdateJudgmentBar` (GC/컬렉션 최적화) | 만료된 틱이 전체일 때 `RemoveRange(0, expired)`는 불필요한 배열 요소 복사를 유발 | `expired >= s_history.Count ? s_history.Clear() : ...`로 O(1) 초기화 |

확인 항목 (인게임): AGENTS.md §7의 23차 항목.

## 24차 (2026-11-27): BGA 절대경로 안정화·VRAM 누수 차단·소유권 락 프리화·BMS 안정 정렬 → v1.4.5

대상: `CustomMedia` 비디오 경로 및 커버 스프라이트 VRAM 관리, `SongOwnershipStore` 락 경합 해소, `BmsConverter` 파싱 순서 보장, `CustomSongs` 곡 번호 범위 검증.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[HarmonyPatch]` 72개·`[PatchArgs]` 79개·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C24-1 | `CustomMedia.Apply` (BGA 재생 실패 버그) | `new Uri(path).AbsoluteUri`를 사용하면 파일 경로에 `#`(샤프), 공백 등이 있을 때 URL 인코딩(`%23`, `%20`)되어 Windows Media Foundation 백엔드가 파일을 열지 못함 | Unity 공식 표준 권장대로 `Path.GetFullPath(path)`를 직접 전달하여 특수문자/공백/유니코드 경로 재생 보장 |
| C24-2 | `CustomMedia.GetCover` (GPU VRAM 누수) | `Texture2D` 생성 후 `Sprite.Create` 단계에서 예외가 발생하면 텍스처 인스턴스가 고아로 남아 VRAM 누수 유발 | `try-catch`로 감싸 `Sprite.Create` 예외 발생 시 생성된 `tex`를 명시적으로 `Destroy(tex)` 보장 |
| C24-3 | `SongOwnershipStore` (선곡 핫패스 병목) | 오프라인 모드 선곡 화면에서 모든 곡의 보유 상태를 반복 조회할 때 `lock (_lock)`으로 동기화되어 스레드 경합 유발 | `ConcurrentDictionary<string, int>`를 사용하여 읽기(`TryGet`)를 완전 락 프리(Lock-Free)화 |
| C24-4 | `BmsConverter.BmsObject` (정렬 불안정성) | `List<T>.Sort()`는 불안정 정렬이라 동일 위치·채널에 위치한 오브젝트들의 선후 관계가 무작위로 뒤바뀔 위험 존재 | `BmsObject`에 파싱 순서 `Index`를 추가하고 비교 시 인덱스까지 대조하여 안정 정렬(Stable Sort) 보장 |
| C24-5 | `CustomSongs.LoadSongIdMap` (오버플로 방어) | 비정상적이거나 손상된 곡 번호가 들어올 경우 `PatternIndex = 990000 + number * 10 + i` 계산 시 정수 오버플로 위험 | `v is >= 1 and <= 99999` 범위 유효성 검증 필터 추가 |

확인 항목 (인게임): AGENTS.md §7의 24차 항목.

