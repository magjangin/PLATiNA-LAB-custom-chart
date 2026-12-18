[한국어](update_resilience_audit.md) · [English](../docs-en/update_resilience_audit.md) · [日本語](../docs-ja/update_resilience_audit.md) · [简体中文](../docs-zh-CN/update_resilience_audit.md)

# 업데이트 내성 감사 (2026-11-08)

기준: 게임 Build `25981392`, MelonLoader 0.7.3.

근거 표기: **실측**(실행·디컴파일로 확인) / **판독**(코드를 읽어 판단) / **일반 동작**(라이브러리의 알려진 동작, 이번에 재현은 안 함).
실제 게임 업데이트를 겪어 본 것은 아니다. 수정 후 게임에서 커스텀 곡을 결과 화면까지 플레이해 정상 경로를 확인했다(`[Health]` 로그, 필수 패치 10종 + Locate 3건, 핵심 훅 호출 정상). 폴백 경로 자체와 오토 플레이 안전장치는 실행되지 않았으므로 **인게임 미확인**이다.

## 핵심 원칙: 같은 메서드 안의 `try`는 누락 멤버를 잡지 못한다

모드 DLL은 컴파일 시점의 인터롭을 참조한다. 업데이트로 멤버가 사라지면 그 멤버를 **직접 참조하는 메서드는 JIT 단계에서 실패**하고, 메서드 본문은 시작되지 않는다.

**실측:** 순수 .NET 6.0.36에서 생성자·메서드·필드를 제거한 라이브러리로 바꿔치기하고 실행했다. 세 경우 모두 메서드 첫 줄도 실행되지 않았고, 호출자의 `try`에서만 잡혔다.

```
[ctor]   OUTER caught: MissingMethodException
[method] OUTER caught: MissingMethodException
[field]  OUTER caught: MissingFieldException
```

**규칙:** 폴백을 넣을 때는 위험한 직접 참조를 `[MethodImpl(NoInlining)]` 별도 메서드로 빼고, 호출하는 쪽에서 `try`로 감싼다.

## 처리 결과

| # | 문제 | 상태 |
|---|---|---|
| H1 | `BuildLocalRecord`의 Reflection 폴백에 도달 불가 | **수정.** `CreateRecordDirect`, `FillSnapshot` 분리 |
| H2 | `SetSongField`, `SetPatternField` 직접 필드 참조 | **수정.** `*Direct` 분리 |
| H1 동일 구조 | `CustomMedia.LoadImage`, `SetUrl` | **수정.** 표준 경로와 icall 경로를 각각 분리 |
| H3 | 오토 플레이 enum 상수 고정, 기록 보호를 게임에만 의존 | **수정.** 이름으로 값을 찾고, 적용 후 `IsScorable()`이 true거나 확인 불가면 복원 |
| M3 | 필수 패치가 빠져도 커스텀 곡 주입 | **수정.** `ModHealth`가 시작 시 점검하고 누락이면 주입 중단 |
| M4 | 호출이 안 되는 훅을 감지 못함 | **수정.** 커스텀 곡마다 Locate/Parse/Music/Video 호출을 기록해 플레이 씬 종료 시 경고 |
| M5 | 게임 빌드 확인 없음 | **수정.** 시작 시 `appmanifest_3430470.acf`의 buildid를 기준과 비교해 로그 |
| L1 | `SafeSetFieldOrProperty` 반환값 무시 | **수정.** 실패 시 경고 |
| L2 | 생성자 순회가 첫 예외에서 중단, `(IntPtr)` 생성자 시도 | **수정.** 후보별 `try`, `(IntPtr)`·복사 생성자 제외 |
| L3 | 탐색 실패를 캐시 안 함, 캐시가 스레드 안전하지 않음 | **수정.** `ConcurrentDictionary` + null 결과 캐시 |
| L4 | 동작하지 않는 `<>` 타입 필터 | **제거** |
| L6 | 빈 `IsLock`/`IsNotOwned` Postfix, 호출되지 않는 `SongListBuilder.Build` 패치 | **제거.** `Diag_*`는 디버깅용으로 유지 |

## 수정하지 않은 것

- **M1 `[HarmonyPatch]` 인자 타입 미지정:** 게임에 오버로드가 추가되면 `AmbiguousMatchException`으로 그 패치만 실패한다(실측: AccessTools). 하지만 인자 타입을 명시하면 더 흔한 시그니처 변경에서도 실패하게 되므로 유지한다.
- **M2 Prefix 인자 이름 바인딩:** 이름이 바뀌면 그 패치 클래스가 패치 시점에 실패한다(일반 동작). `__0` 위치 인자로 바꾸면 깔끔한 실패가 잘못된 인자를 조용히 받는 문제로 바뀌므로 유지한다.
- **L5 `WrapAction`:** 예외 격리 용도일 뿐 업데이트 내성과 무관하다. 동작은 그대로 둔다.
- **판정 enum:** `JudgmentType` 등은 컴파일 상수로 남아 있다. 올 퍼펙트는 커스텀 곡에서만 동작하고 나머지는 표시용이라 영향이 작다. 재빌드하면 새 값으로 맞춰진다.

## 잘 되어 있는 것

- **패치 클래스별 격리:** `MelonBase.HarmonyInit`이 클래스마다 `try/catch`를 건다. 패치 하나가 실패해도 나머지는 적용된다(실측).
- **자동 생성 이름·주소 비의존:** 런타임 코드에 `Method_Private_...` 이름과 RVA가 없다. RVA는 주석에만 있고 업데이트 후에는 무효가 된다.
- **데이터 자동 탐색:** 기반 곡 선택, 유효 난이도 키, `Locate` 구현체 모두 런타임에 찾는다.
- **값 검증:** `JudgmentTimingMap`은 범위와 순서를 검사하고 이상하면 기본값을 쓴다.
- **안전한 실패 방향:** 올 퍼펙트는 `CustomSongs.Current != null`일 때만 켜진다.

## 2차 리뷰 (2026-11-12): 람다 탐색 강화 및 코드 리뷰 수정

인게임: 수정 빌드로 게임을 실행해 `[KeyRedirect]` Locate 3건 패치, `[Health] 필수 패치 정상 (10종 + Locate 3건)`을 확인했다. 선곡 화면 로딩에서 `__0` 바인딩 Prefix로 키 치환이 실제로 일어남을 확인(`Cover/hwa_001.png` → `Cover/wits_biz.png`, `Music/Preview/hwa_001.fmod.ogg` → `Music/Preview/wits_biz.fmod.ogg`). 인게임 플레이(차트/BGM/BGA 로드)까지는 이번 빌드로 다시 돌려 보지 않았다.

### 컴파일러 생성 타입/메서드 판별 (`InteropNames`)

Il2CppInterop이 바꾼 이름을 실측했다. 바뀐 타입에는 `[ObfuscatedName("원래 전체 이름")]`이 붙는다.

| 원래 | 인터롭 |
|---|---|
| `<>c`, `<>c__114`1` | `__c`, `__c__114`1` |
| `<>c__DisplayClass102_0` | `__c__DisplayClass102_0` |
| `<Start>d__15` | `_Start_d__15` |
| `<<BuildItems>b__17_0>d` (async 람다) | `__BuildItems_b__17_0_d` |
| `<<Awake>g__PreloadLazyObjects\|14_0>d` (async 로컬 함수) | `ValueTypeCompilerGeneratedNPrivateSealed…Unique` (이름을 새로 합성) |
| `<>f__AnonymousType0`2`, `<>O`, `<>z__…`, `<x>e__FixedBuffer` | `__f__AnonymousType0`2`, `__O`, `__z__…`, `_x_e__FixedBuffer` |
| 람다 본문 `<get_AllLocations>b__8_0` | `_get_AllLocations_b__8_0` (메서드에는 속성 없음) |

판별 순서: 1) 원래 이름(`ObfuscatedName`/`OriginalName`의 마지막 중첩 이름)에 `<`, 2) `[CompilerGenerated]`, 3) 위 표의 이름 패턴. 감싸는 타입까지 거슬러 올라간다. 속성 타입을 직접 참조하지 않고 이름으로 비교하므로 인터롭이 바뀌어도 JIT 단계에서 실패하지 않는다.

**실측 검증 (오프라인 하네스, 실제 인터롭 어셈블리):**
- 인터롭 어셈블리 155개, 원래 이름에 `<`가 있는 타입 2553개 → **이름 패턴만으로** 누락 0, 오탐 0 (속성이 없어져도 같은 결과).
- Unity.Addressables 람다 본문(`_b__`) 메서드 47개 전부 판별.
- 처음 패턴은 async 람다·합성 이름·FixedBuffer 등 115개를 놓쳤다 → 패턴 추가 후 0.

### Locate 탐색 (`AddressableKeyRedirect`)

| # | 문제 | 상태 |
|---|---|---|
| R1 | 람다/클로저 타입을 거르지 않음 (이전 감사 L4에서 `<>` 필터 제거 후 대체 없음) | **수정.** `InteropNames.IsCompilerGenerated(method)` |
| R2 | `IResourceLocator`를 이름 문자열로만 제외 → 재작성 중 빠지자 인터페이스 프록시가 후보로 잡힘(오프라인 테스트로 발견) | **수정.** 인터롭은 IL2CPP 인터페이스를 `Il2CppObjectBase` 직접 상속 클래스로 만든다 → `Il2CppSystem.Object` 비상속 또는 `NativeMethodInfoPtr_Locate_…_Abstract_…` 필드로 판별 (`IsIl2CppInterfaceOrAbstract`) |
| R3 | 인자 수(1~4)만 확인 | **수정.** 엄격 조건 `bool Locate(Il2CppSystem.Object, Type, out …)`, 0건이면 완화 조건(첫 인자 `Il2CppSystem.Object`)으로 재탐색 |
| R4 | Prefix가 인자 이름 `key`에 묶임 | **수정.** 첫 인자 타입을 탐색 단계에서 확인하므로 `__0`으로 받는다 (정적 패치의 M2 판단과 달리, 여기서는 잘못된 인자를 받을 위험이 없음) |
| R5 | 어셈블리 이름 `Unity.Addressables` 고정 | **수정.** 이름에 `Addressables`가 든 어셈블리 전부, `ReflectionTypeLoadException`이 나도 읽힌 타입으로 진행 |
| R6 | Locate가 일부만 패치돼도 알 수 없음 | **수정.** `ModHealth`가 검증 빌드 기준 3건보다 적으면 경고 |
| R7 | 곡 ID를 `Contains`로 처음 맞는 것 선택 → `hwa_1000`이 `hwa_100`으로 치환될 수 있음 | **수정.** 가장 긴 ID (`CustomSongs.FindIdIn`) |

### 그 밖의 코드 리뷰 수정

| # | 문제 | 상태 |
|---|---|---|
| C1 | `EncodingHelper`가 UTF-8이 아니면 무조건 GBK — 문서(README/AGENTS)의 Shift-JIS/CP949 감지와 불일치, 일본어 BMS 제목 깨짐 | **수정.** 932/949/936/950 바이트 패턴 점수 비교. 일·한·간체·번체 샘플 7종 감지 확인 |
| C2 | 차트 캐시가 차트 파일 수정 시간만 비교 → music.ogg/video.mp4를 바꿔도 이전 길이(endPosition)의 차트 사용 | **수정.** 차트+음원+영상 수정 시간 스탬프, lock 추가 |
| C3 | 커버 스프라이트가 수집되면 LRU에 같은 경로가 중복 등록 → 내보낼 때 새 스프라이트까지 파괴 | **수정** |
| C4 | 필수 패치 누락으로 주입을 꺼도 빈 `custom` 카테고리는 추가됨 | **수정** |
| C5 | BPM 폴백이 `*.bms`만 검색 (`.bme/.bml/.pms` 무시) | **수정.** `BmsConverter.FindFor` 사용 |
| C6 | `UpdateResilience` 탐색 코드 중복, 빈 이름에서 예외, 같은 이름 프로퍼티 여럿이면 `AmbiguousMatchException` | **수정.** `FindProperty`/`FindField`로 통합 |
| C7 | 판정바 폴백 GREAT ±85 (실측 ±80), 의미 없는 항등 함수 `customPathWrite`, CustomMedia 주석의 옛 훅 설명 | **정리** |

## 3차 (2026-11-14): 훅 예외 격리, 병목, 람다 판별 신호 추가

인게임: 수정 빌드로 게임을 두 번 실행해 메인 메뉴까지 확인했다. `[HookGuard] 훅 바인딩 사전 점검 정상 (20개 메서드, 3ms)`, `[Health] 필수 패치 정상 (10종 + Locate 3건)`, 커스텀 곡 주입, `[KeyRedirect] 네이티브 문자열 검사 자체 검증 32건 일치`. 사용자가 PC를 쓰는 중이라 게임 입력을 보내지 않았고, **선곡 화면·플레이·결과 화면은 이번 빌드로 미확인**이다.

### 업데이트 내성: 훅 본문이 깨지면 일반 곡도 망가진다 (`HookGuard`)

**실측(문자열):** Il2CppInterop의 native→managed 트램펄린은 훅에서 올라온 예외를 잡아 `During invoking native->managed trampoline`으로 로그하고 원본 대신 기본값을 돌려준다(`Il2CppInterop.HarmonySupport.dll`에 `ReportException`, `BeginCatchBlock`).
**판독:** 1차 감사의 "같은 메서드의 `try`는 누락 멤버를 못 잡는다"가 Prefix 본문에도 그대로 적용된다. 본문이 사라진 멤버를 직접 참조하면 그 Prefix는 JIT 단계에서 실패하고, 빠른 경로(`if (커스텀 곡 아님) return`)가 있어도 소용없다(메서드 전체가 컴파일되지 않음). 그러면 `RequestGameStart`·`SendGameEnd`·`SoundData.FromHEAudioClip`·`CategoryCacheFactory.CreateAll` 등 **모든 곡**이 지나가는 게임 메서드가 기본값을 돌려주게 된다.

| # | 훅 | 직접 참조하던 것 | 수정 |
|---|---|---|---|
| U1 | `RequestGameStart` | `GameSessionResult`, `UniTask`/`SurfaceResult` 생성 | `StartLocal`로 분리. 실패하면 커스텀 곡만 원본(서버 거부)으로 넘김 |
| U2 | `RenewGameSession`, `SendGameEnd` | `UniTask`/`SurfaceResult` 생성, `request.Score` | `RenewLocal`/`Success`/`NetworkError`/`FinalScore` 분리. 커스텀 곡은 어떤 실패에서도 서버로 보내지 않음 |
| U3 | `SoundData.FromHEAudioClip` | `audioClip.name` | `TryReplace` 분리 (효과음 포함 전 음원 생성 경로) |
| U4 | `BGAPlayer.SetClip` | `_videoPlayer` | `Apply` 분리 |
| U5 | `PatternPlayer.DetermineRunning` | `_isLastNoteProcessingTriggered`, `_patternData`, `CurrentTimeMicroseconds` | `TryHold`/`ClearFlag` 분리 |
| U6 | `ProcessJudgeResult`, `ProcessInputEvent` | `JudgeResult.*`, `LineMode` | `Handle`/`HandleInput` 분리 |
| U7 | `CategoryCacheFactory.CreateAll`, `UpdatePostProcessData` | `TagCategoryCache` 생성, `Key` | `AddCategory`/`LogCustom` 분리 |
| U8 | `SongInfo.IsLock` 등 5종 | `__instance.Id`, `EncryptedBool` 암시 변환 | `CustomSongs.IsCustomSong`/`EncryptedFalse`로 통합 |
| U9 | `InGameSettingManager.Save` | `Extra.SetExtra` | `SetExtraDirect` 분리 |
| U10 | `GetPatternFileName` | try 없음 (`IsCustom` 예외가 그대로 올라감) | try + `Of`를 `NoInlining` |

`HookGuard.Fail`: 바인딩 실패(`MissingMember`/`TypeLoad`/`BadImageFormat`)면 그 훅을 꺼서 게임 원본만 남기고(매 호출 예외 반복 방지), 필수 경로면 `ModHealth.DisableCustomSongs`로 커스텀 곡 주입도 끈다. 그 밖의 예외는 훅을 유지하고 같은 예외는 한 번만 경고한다. 꺼진 훅은 플레이 종료 시 `[Health]`가 다시 알린다.

**사전 점검 (`HookGuard.Precheck`, `[Guarded]`):** 분리한 메서드에 `[Guarded("훅 이름", required)]`를 붙이고 시작 시 `RuntimeHelpers.PrepareMethod`로 미리 JIT한다.
**실측(순수 .NET 6.0, 멤버를 지운 라이브러리로 바꿔치기):** 없는 메서드·필드·프로퍼티를 참조하는 메서드는 `PrepareMethod`에서 `MissingMethodException`/`MissingFieldException`, 정상 메서드는 통과.
→ 업데이트로 깨진 훅은 첫 호출 전에 꺼지고, 필수 경로면 커스텀 곡이 처음부터 주입되지 않는다. 인게임 정상 빌드에서 20개 메서드 3ms.

### 병목

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| B1 | `AddressableKeyRedirect.Prefix` | 게임의 모든 Addressables 로드마다 키를 관리 문자열로 변환(할당) | IL2CPP 문자열 UTF-16 버퍼에서 `hwa_`를 직접 검색(`il2cpp_string_chars`). 처음 32건은 기존 방식과 비교해 다르면 기존 방식으로 전환 — 인게임 32건 일치 |
| B2 | `CustomCharts.Process` | **일반 곡도** 차트 JSON 전체를 관리 배열로 복사하고 새 MemoryStream으로 다시 감쌈 | 덤프 꺼짐 + 커스텀 차트 없음이면 원본 스트림 그대로 |
| B3 | `CustomSong.MusicPath/VideoPath/ThumbnailPath` | 호출마다 후보 파일 최대 12개 `File.Exists` (커버·음원 훅에서 반복) | 5초 캐시 + 곡 시작·미리듣기 때 `RefreshMedia` |
| B4 | `ById`/`ByPatternIndex`/`ByKey` | 모든 곡의 훅에서 목록 순회 | 사전 (Scan에서 통째로 교체) |
| B5 | `SongInfo` 판정 훅 5종 | 주입 전에도 모든 곡의 Id를 IL2CPP 문자열에서 변환 | `Injected` 전에는 바로 원본 |
| B6 | `DetermineRunning` | 매 프레임 + 입력 스레드에서 `PlayPattern` 래퍼 생성 | `CustomSongs.Current == null`이면 바로 원본 |
| B7 | `ProcessJudgeResult` | 판정바를 꺼도 판정을 모으기만 하고 비우지 않음, 올 퍼펙트가 같은 세터를 직접+리플렉션으로 두 번 | 둘 다 꺼지면 아무것도 안 읽음, 대기열 상한 256, 세터 실패 시에만 리플렉션 |
| B8 | `PlayOverlay` | 매 프레임 판정바 틀·범위·중앙선·키 칸 위치·색·글자 재설정, `RemoveAll` 람다 할당, 판정 문구 문자열 매 프레임 생성 | 화면 크기·설정이 바뀔 때만 재설정, 판정 문구는 새 판정일 때만, 키 칸은 누름 상태가 바뀐 칸만 |
| B9 | `CustomCharts.Sanitize` | 글자마다 `Path.GetInvalidFileNameChars()` 새 배열 | 정적 집합 |
| B10 | `IsCustomId` | 문화권 의존 `StartsWith` | `Ordinal` |

### 람다(컴파일러 생성) 판별: 멤버 모양 신호 (`InteropNames`)

인터롭은 컴파일러가 만든 필드를 같은 이름의 프로퍼티로 내보낸다(실측 빈도: `__N__N_N` 1886, `__u__N` 1174, `__1__state` 1097, `__t__builder` 931, `__4__this` 884, `__9` 735 …). 타입 이름 규칙(`ValueTypeCompilerGenerated…` 같은 합성 이름)이나 `ObfuscatedName` 속성이 업데이트로 바뀌어도 필드 모양은 C# 컴파일러가 정하므로 4번째 신호로 추가했다.

**실측 (`tools/interop-harness`, 인터롭 155개 어셈블리 30,509개 타입, 정답 2,834개):**

| 신호 | 누락 | 오탐 |
|---|---|---|
| 이름 패턴 단독 | 0 | 0 |
| 멤버 모양 단독 | 861 (상태 머신 1096/1141, 람다 캐시 735/889, 클로저 141/658 판별) | 0 |
| 이름 패턴 + 멤버 모양 (속성 없이) | 0 | 0 |
| 전체 | 0 | 0 |

- 2차 감사의 정답 기준(`ObfuscatedName`의 `<`)은 인터롭이 이름을 바꾸지 않고 `<`를 그대로 둔 UnityEngine 모듈 타입 281개를 빠뜨렸다. 정답에 넣고, `<` 검사를 이름 패턴 신호로 옮겼다.
- 메서드 이름 패턴의 숫자 꼬리를 여러 개 허용(`_b__8_0_0` 같은 인터롭 오버로드 접미사 대비). 람다 메서드 Unity.Addressables 47/47, Il2CppPlatinaLab.Main 653/653.
- 메서드 판별 결과도 캐시.
- Locate 엄격 조건 3건 그대로.

### 리팩토링 감사

| 항목 | 상태 |
|---|---|
| SongInfo 판정 훅 5종의 같은 조건 복붙 | **수정.** `IsCustomSong` |
| 곡/차트 조회 선형 탐색 3종 | **수정.** 사전 |
| 일반 곡 훅의 격리 방식이 훅마다 달랐음 | **수정.** `HookGuard` 한 곳 |
| `Diag_Exit`가 진단이 아니라 나가기 상태 정리 담당 | **수정.** `PlayDirector_Exit_Patch`로 이름 변경 |
| `SetPatternDataToPlay` 로그 "커스텀 차트 주입 대기 지점"(옛 계획) | **수정.** 커스텀/일반 곡만 표시 |
| 클리어 연출 보류 로그가 게임 실행 후 첫 곡에만 | **수정.** 곡(PatternPlayer)마다 |
| `PlayOverlay.cs`(판정바+키뷰어 약 600줄) 분리 | 보류. 동작 변화 없이 diff만 커지고, 다음에 둘 중 하나를 크게 고칠 때 나누는 편이 낫다 |
| `Diag_TrySave`/`Diag_APIServerError`/`Diag_IsScorable` | 유지. 결과 화면·오토 플레이 디버깅용, 호출 빈도 낮음 |

## 4차 (2026-11-14): 전체 파일 리팩토링, 병목 제거, 업데이트 내성 보강

검증: Release/Debug 빌드 경고·오류 0건, 오프라인 하네스(`tools/interop-harness`)에서 컴파일러 생성 판별 누락 0·오탐 0, Locate 엄격 조건 3건, `[Guarded]` 44개 메서드 사전 JIT 준비 실패 0건, `[HarmonyPatch]` 31개 타깃 누락·중복 0건. **인게임 실기 실행은 이 빌드로 미확인.**

### 업데이트 내성 보강

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| R4-1 | `PlayOverlay.FindFont` | `LocalizeTMPFont`와 폴백 `TextMeshProUGUI` 탐색이 한 메서드에 있어 전자 변경 시 폴백 미도달 | `TryFindLocalizedFont`/`TryFindAnyTmpFont`를 `[Guarded]` 별도 `NoInlining` 메서드로 분리 |
| R4-2 | `OfflineSession.BuildLocalRecord` | `SectionRecords`, `EndGameResponse` 배열, `AccuracyV2Formula`/`MasteryV2Formula`가 혼재 | `EnsureSectionRecords`/`CreateEndGameResponse`/`SetEmptyResponseArrays`/`ComputeAccuracy`/`ComputeMastery`로 분리 + `Mastery` 리플렉션 폴백 |
| R4-3 | `CustomSongs.Inject`, `GetDataSet` | `Inject` 미표기, `ESDProduct`/`_difficultyTypeInfos`/`_songMetaData`/`_eyeCatchV1` 직접 참조 | `Inject`에 `[Guarded(..., required: true)]`, 선택 필드 헬퍼 분리, `GetDataSet` 리플렉션 `CreateFallback` 추가 |
| R4-4 | `PlayAssist.ApplyAutoPlay`/`RestoreAutoPlay` | `InGameSettingManager.Instance.Extra` 직접 참조 | `TryGetCurrentExtra`/`TrySetExtra`를 `[Guarded("PlayAssist.AutoPlay")]`로 분리 |
| R4-5 | `CustomCharts.ProcessPlayer` | `KeyOf`가 `PlayPattern`/`FilePath`/`GroupId`를 한 번에 접근 | `TryGetCustomKey`(required)와 `ReadVanillaKey` 분리, `Parse` 패치 `HookGuard` 적용 |
| R4-6 | `CustomMedia` | `HEAudioClip` 직접 필드 설정·icall 경로 `Precheck` 누락 | `CreateAudioClip`/`SetClipDataDirect` 분리 + `SafeSetFieldOrProperty` 폴백, `*Icall`에 `[Guarded]` 추가 |
| R4-7 | `UpdateResilience` | `Type.GetField`/`GetProperty`가 상위 클래스 `private` 백킹 필드를 찾지 못함, 타입 불일치 | `BaseType` 계층 순회 탐색 및 `Convert.ChangeType`/enum 변환 추가 |
| R4-8 | `tools/interop-harness` | 컴파일러 생성·Locate 외에 모드 DLL의 `[Guarded]`/`[HarmonyPatch]` 검증 없음 | 빌드된 `PLATiNALAB.Mod.dll` 대상 `PrepareMethod` 44개 및 `[HarmonyPatch]` 31개 오프라인 검증 추가 |

### 병목 제거 · 리팩토링

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| P4-1 | `DetermineRunning` 패치 | 정상 실행 시 `Postfix`와 `Finalizer`가 둘 다 `ClearFlag`를 호출해 IL2CPP 쓰기 2배 | `Postfix` 제거, `Finalizer`로만 복원 |
| P4-2 | `PlayOverlay.Update` | 비플레이 화면에서도 매 프레임 `s_root == null` 및 `SetActive` IL2CPP 호출 | `s_rootActive`/`s_barActive`/`s_keyActive` 캐시로 비플레이 프레임 IL2CPP 호출 0건 |
| P4-3 | `CustomCharts.Process` | 일반 곡에서 매번 `PlayPattern`/`FilePath`/`GroupId` 조회, BMS 변환 시 JSON 2회 파싱·직렬화 | `!DumpEnabled && !HasCustomChartFiles()` 빠른 경로, `PrepareChart(JsonObject, ...)` 오버로드로 1회 직렬화 |
| P4-4 | `CustomMedia` | Unity 6 `ReadOnlySpan` 누락으로 `ImageConversion.LoadImage`/`VideoPlayer.url`마다 예외 발생, `s_clips` 상한/핫리로드 없음 | 첫 `MissingMethodException` 후 표준 API 건너뛰기, `HEAudioClip` LRU 상한(8개) 및 파일 수정 시각 핫리로드 |
| P4-5 | `MediaDuration`, `ModConfig`, `TextSanitizer`, `EncodingHelper` | 매 호출 버퍼 할당, 변경 없는 `config.txt` 재로드, 정상 문자열 Regex 호출, 대용량 문자열 `Split` | 수정 시각 캐시, UTF-8 리터럴(`u8`), `config.txt` 타임스탬프 비교, 빠른 경로, `StreamReader` 라인 읽기 |
| P4-6 | `BmsConverter`, `CustomSongs`, `InteropNames` | `Convert` 내 `OrderBy` 3회, `BmsPath` 매번 디렉터리 스캔, 난이도 별칭 테이블 중복, `OriginalName` 우선 평가 | `Parse` 끝 1회 정렬, `MediaSlot` 5초 캐시 공용화, 난이도 테이블 일원화, `NamePattern` 우선 및 `DerivesFromIl2CppObject` 캐시 |

## 5차 (2026-11-15): 전체 파일 재감사, 핫패스 병목, 정규화 버그

검증: Release/Debug 빌드 경고·오류 0건, 오프라인 하네스에서 `[Guarded]` 45개 사전 JIT 실패 0건, `[HarmonyPatch]` 31개 타깃 누락·중복 0건, `TextSanitizer` 회귀 10건 통과. **인게임 실기 실행은 이 빌드로 미확인** (네이티브 필드 직접 읽기는 게임 안에서만 검증된다 — 아래 확인 항목 참고).

### 병목

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| P5-1 | `CustomSongs.IsCustomSong` (SongInfo `IsLock`/`IsAvailable`/`IsNotOwned`/`IsHiddenFromDefaultList`/`IsNewSongMarkTarget`) | 주입 후 모든 곡의 판정마다 `SongInfo.Id` 게터 = `il2cpp_runtime_invoke` + 관리 문자열 생성. 선곡 화면은 곡 수 × 판정 수만큼 반복 | `NativeField`가 `<Id>k__BackingField` 오프셋을 IL2CPP 원래 이름으로 찾아 문자열 포인터를 직접 읽고, `NativeStrings.StartsWith`로 접두사(`hwa_`) 확인 (할당 0) |
| P5-2 | `CustomSongs.Of(PatternInfo)` (`GetPatternFileName` Postfix·`SendGameEnd`) | 모든 패턴에서 `PatternIndex` 게터 runtime invoke | `<PatternIndex>k__BackingField` 직접 읽기 |
| P5-3 | `DetermineRunning` 훅 | 커스텀 곡 플레이 중 매 프레임 + 입력 스레드에서 `PlayPattern`(runtime invoke)·`PatternIndex`·`_patternData`·`DurationMicroSec` 재조회 | PatternPlayer 포인터별 `HoldState`(커스텀 여부·보류 해제 시각) 캐시. `RequestGameStart`마다 비움. 패턴/차트가 아직 없으면 캐시하지 않음 |
| P5-4 | `CustomSongs.Inject` | `BuildNameBanners`·`CreateAll`마다 패턴 전체를 `PatternIndex` 게터로 훑어 주입 여부 확인 | 같은 목록 포인터·개수면 바로 반환 (목록이 바뀌면 기존 확인으로) |
| P5-5 | `PlayOverlay` | 판정 틱마다 `Place`가 `Screen.height`(IL2CPP) 호출, 위치가 안 바뀌어도 매 프레임 재배치 | 화면 크기는 프레임당 1회, 틱 위치는 기록 추가·만료·배치 변경 때만, 매 프레임은 색(투명도)만 |
| P5-6 | `CustomCharts.ReadAll` | `Il2CppStructArray<byte>`를 LINQ `ToArray`로 복사 → 요소마다 가상 인덱서 | `AsSpan().ToArray()` (네이티브 버퍼 한 번에 복사) |

`NativeField` 안전장치: 필드를 못 찾거나 오프셋이 객체 헤더 안·4096 초과면 꺼지고 게터 경로로 돌아간다. 처음 32건은 게터 결과와 비교한다 — `Id`는 접두사 판정이 아니라 **문자열 전체**를 비교한다(일반 곡은 모두 false라 접두사만 비교하면 잘못된 오프셋을 못 잡음). 다르면 `[Native] ... 관리 경로로 전환` 경고 후 게터만 쓴다. Locate 훅의 네이티브 문자열 검사도 같은 `NativeStrings`를 쓴다.

### 정확성

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| B5-1 | `TextSanitizer` 일반 아포스트로피 정규식 | `\s*'\s*`라 따옴표를 축약형으로 오인: `Rock 'n' Roll` → `Rock'n' Roll`, `said 'hello'` → `said'hello'` | 양쪽이 모두 띄어진 경우(`o ' clock`)만 붙임 |
| B5-2 | `TextSanitizer` 축약형 정규식 | `the 'S' rank` → `the'S' rank` | 접미사 뒤에 따옴표가 오면 제외 (`(?!')`) |
| B5-3 | `ModConfig.Load` | 파일에서 지운 줄은 이전에 읽은 값이 게임을 끌 때까지 유지 (예: `AutoPlay=1` 줄을 지워도 계속 켜짐) | 다시 읽을 때 기본값으로 초기화한 뒤 적용 |

### 확인 항목 (인게임)

- `Latest.log`에 `[Native] SongInfo.Id 직접 읽기 자체 검증 32건 일치`, `[Native] PatternInfo.PatternIndex 직접 읽기 자체 검증 32건 일치`. `관리 경로로 전환` 경고가 있으면 기능은 유지되지만 최적화가 꺼진 것이다.
- 선곡 화면에서 custom 카테고리 곡이 보이고 잠김/미보유로 나오지 않는지, 일반 곡 잠금 표시가 그대로인지.
- 커스텀 곡 클리어 연출이 곡 끝에서 나오는지(`클리어 연출 보류` 로그 1회), 재도전 시에도 같은지.

## 6차 (2026-11-16): 파일 지문, 초기화 격리, 필수 패치 이름 오프라인 대조

검증: Release 빌드 경고·오류 0건, 하네스 `[Guarded]` 45개·`[HarmonyPatch]` 31개 실패 0건, 신규 `[Required]` 10개 실패 0건. **인게임 실기 실행은 이 빌드로 미확인** (`Latest.log`는 2026-11-14 빌드 기록).

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U6-1 | `ModHealth.LogGameAssemblyFingerprint` | 업데이트 감지가 Steam 매니페스트의 `buildid` 하나뿐. 이 프로젝트는 `.acf` 패치 차단·DepotDownloader 복사본을 쓰므로 매니페스트가 실제 파일과 어긋나거나 아예 없을 수 있어 업데이트를 놓칠 수 있음 | `GameAssembly.dll` 실제 크기를 검증 기준(`TestedGameAssemblySize` = 96,829,440바이트)과 비교해 로그. 다르면 매니페스트와 무관하게 경고 (`[Health] GameAssembly.dll ...`) |
| U6-2 | `Core.OnInitializeMelon` | 초기화 4단계(설정·차트·곡 스캔·Locate 패치)가 한 메서드에 연달아 있어 앞 단계 예외가 뒤 단계를 막음 (예: 곡 폴더 스캔 실패 → Locate 패치 미적용) | `Step()`으로 단계별 격리, 실패한 단계만 `[Init] ... 실패` 로그. `OnLateInitializeMelon`의 `ModHealth.CheckOnStart`도 예외가 모드 로드를 막지 않게 감쌈 |
| U6-3 | `tools/interop-harness` | `ModHealth.s_requiredPatches` 이름은 문자열이라 오타·리팩토링으로 `[HarmonyPatch]` 대상과 어긋나도 컴파일 오류가 안 남. 어긋나면 게임에서 항상 "필수 패치 누락"으로 커스텀 곡이 꺼짐 | 하네스가 `[HarmonyPatch]`에서 `선언타입.메서드`(getter는 `get_`) 키를 모아 필수 패치 10종과 대조 (`[Required]`). 어긋나면 하네스가 실패 코드를 반환 |

### 확인 항목 (인게임)

- `Latest.log`에 `[Health] GameAssembly.dll 96,829,440바이트 (검증된 파일)` 한 줄. 게임 업데이트 후엔 `검증 기준 ...와 다릅니다` 경고가 `buildid` 경고와 별개로 나온다.
- `[Init] ... 실패` 줄이 없는지 (있으면 해당 단계만 꺼진 것).

## 7차 (2026-11-18): 클래스 로드 단위 의존성, 게임 record 연산자, 규칙의 기계 검사

검증: Release/Debug 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 51개·`[HarmonyPatch]` 31개·`[Required]` 10개 실패 0, 신규 `[Layout]` 258개 필드·`[Body]` 386개 메서드·`[BmsFind]` 8건 실패 0. 새 검사 세 가지는 **수정 전 코드에서 각각 8·12·2건을 잡은 뒤** 수정해서 0으로 만들었다. **인게임 실기 실행은 이 빌드로 미확인** (게임 파일은 그대로: buildid 25981392, `GameAssembly.dll` 96,829,440바이트).

### 새 원칙: 메서드가 아니라 클래스 단위로 깨지는 경우

지금까지의 규칙(`[Guarded]` 격리)은 **메서드** JIT 실패만 다뤘다. 순수 .NET 6.0.36에서 라이브러리 타입을 지운 뒤 바꿔치기해 실측했다 (`scratchpad` 실험, 결과만 기록):

| 모드 클래스의 정적 필드 | 타입이 사라진 뒤 그 클래스의 다른 정적 필드(bool)를 읽으면 |
|---|---|
| 게임 enum (`static L.Mode s_mode;`, 초기값 유무 무관) | `TypeLoadException` — 매번 |
| 게임 enum을 담은 모드 struct의 `Nullable` (`static Tick? s_last;`) | `TypeLoadException` |
| 게임 enum 배열 초기화 (`static readonly L.Mode[] a = {…}`) | `TypeInitializationException` → 이후 영구히 사용 불가 |
| 게임 참조 타입을 제네릭 인자로 초기화 (`static readonly List<L.Ref> s = new()`) | `TypeInitializationException` |
| 게임 참조 타입 필드 (`static L.Ref s_ref;`), 초기화 안 한 `List<L.Ref>` | 정상 |
| 게임 참조 타입 필드를 가진 모드 클래스를 제네릭 인자로 (`Dictionary<string, Entry>`), `new Entry()` | 정상 |

즉 **게임 값 타입을 필드로 들고 있는 모드 클래스는 그 타입이 바뀌면 통째로 못 쓴다.** 그 클래스의 무해한 플래그(`PlayOverlay.InPlay`, `PlayAssist.AllPerfectActive`)를 일반 곡 훅이 읽고 있으면, 훅 본문은 멀쩡해도 예외가 나서 트램펄린이 원본 대신 기본값을 돌려준다(3차 `HookGuard` 설명) — `ProcessJudgeResult`(모든 곡·모든 노트)가 그 경우였다.

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U7-1 | `PlayAssist.s_savedExtra`, `s_autoPlayValue` | `InGameSettingType.Extra` 정적 필드. 판정 훅 2개(`ProcessJudgeResult`·`ProcessTickResult`)가 `AllPerfectActive`로 이 클래스를 건드림 | `int` 저장. 변환은 `[Guarded]` `TrySetExtraRaw`·`SetExtraDirect` 안에서만. `Save` 훅 본문·`RestoreAutoPlay`에서 게임 enum 참조 제거 |
| U7-2 | `PlayOverlay.HitTick.Judgment`, `s_last`, `s_pending`, `s_history`, `Judgments`, `s_mode` | `JudgmentType`·`LineModeType`. `InPlay`를 판정 훅·`Core.OnUpdate`(매 프레임)가 읽음 | `int` 저장. `JudgeColor`/`JudgeName`은 `(int)JudgmentType.X` 상수 비교(컴파일 시 숫자, 타입 로드 없음). 맵 조회는 `[Guarded] LoadRanges` 안에서 변환 |

### 게임 record의 `==` / `!=`

`SongInfo`·`PatternInfo`·`PlayResult`·`FreeModePlayRecordV2` 등은 게임 쪽 C# record라 인터롭이 `op_Equality`를 만들고, 그 본문은 `il2cpp_runtime_invoke`다(`src_dummy` `SongInfo.cs` 확인). 그래서 `song == null`이 **IL2CPP 왕복**이 되고, 연산자가 바뀌면 그 메서드가 JIT에서 실패한다.

| # | 위치 | 영향 | 수정 |
|---|---|---|---|
| P7-1 | `CustomSongs.IsCustomSong` (`song == null`) | 주입 후 모든 곡의 `IsLock`/`IsAvailable`/`IsNotOwned`/`IsHiddenFromDefaultList`/`IsNewSongMarkTarget`마다 1회 — 5차에서 게터 호출을 없앤 바로 그 경로에 남아 있던 runtime invoke | `is null` |
| P7-2 | `CustomSongs.Of` (`info == null`), `GetPatternFileName` Postfix (`__instance == null`) | 모든 패턴의 파일명 조회마다 1~2회 | `is null` |
| P7-3 | `ReadVanillaKey`, `Inject`, `IsPreferredBaseSongDirect`, `CreateState`, `SendGameEnd` Prefix·`BuildLocalRecord` | 곡/플레이당 몇 회 (성능보다 의존성 문제) | `is null` / `is not null` |

`?.`·`??`는 참조 검사로 컴파일되므로 해당 없다. Unity `Object`의 `==`(파괴된 객체 판정)는 의도된 동작이고 엔진 타입이라 검사 대상이 아니다.

### "같은 메서드 안의 try"가 남아 있던 곳

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U7-3 | `CustomSongs.ReadValidDifficulties` | `_difficultyTypeInfos` 직접 참조와 `try`가 같은 메서드 → 필드가 사라지면 기본 난이도 폴백에 도달하지 못하고 `Inject` 전체(= 커스텀 곡 주입) 실패. 4차 문서의 "격리 + 폴백"은 실제로 동작하지 않았음 | `ReadDifficultyKeysDirect`로 분리 |
| U7-4 | `CustomSongs.RegisterSongMeta` | 같은 구조. `[Guarded]`라 사전 점검은 했지만 `Inject`가 감싸지 않아 실행 시엔 주입 전체 실패 | `RegisterSongMetaDirect`로 분리, 실패 시 경고 후 계속 |
| U7-5 | `CustomSongs.IsPreferredBaseSong` | 같은 구조 (`ESDProduct` 등이 사라지면 주입 전체 실패) | `IsPreferredBaseSongDirect`로 분리, 실패 시 선호 조건만 포기 |
| U7-6 | `GetDataSet` 폴백 `CreateFallback`·`TextResource`, `ForcePerfect` | catch가 있는데 게임 타입을 직접 씀 | 보고용 이름으로 `[Guarded]` (시작 시 사전 JIT 점검) |

### 규칙의 기계 검사 (`tools/interop-harness`)

사람이 읽어서 지키던 규칙을 하네스가 모드 DLL을 읽어 확인한다. 게임 어셈블리 = 인터롭 폴더의 어셈블리 중 `UnityEngine*`·`Unity.*`·`Il2Cppmscorlib`·`Il2CppSystem*`·`Il2CppMono*`를 뺀 것 (엔진·BCL은 Unity 버전이 같으면 바뀌지 않음).

- **`[Layout]`**: 모든 모드 타입의 필드(정적·인스턴스)가 게임 값 타입(Nullable·값 튜플·모드 struct 안 포함)이거나, 게임 타입을 제네릭 인자·배열 요소로 쓰면 실패.
- **`[Body]`** (IL 읽기, `Module.ResolveMember`): ① 모든 메서드에서 게임 타입의 `op_Equality`/`op_Inequality` 호출 ② 훅 진입점(Prefix/Postfix/Finalizer)이 게임 타입·멤버를 직접 참조(자기 시그니처에 이미 있는 타입의 box/stobj 같은 타입 토큰은 제외 — 그 타입이 없으면 패치가 먼저 실패) ③ catch가 있는 비`[Guarded]` 메서드가 게임 멤버를 직접 참조. enum 상수는 IL에 숫자로 들어가므로 잡히지 않는다(= 실제로 타입 로드도 없음).
- **`[BmsFind]`**: 아래 B7-1 회귀.

### 정확성

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| B7-1 | `BmsConverter.FindFor` | 난이도 별칭을 파일명 부분 문자열로 찾아 `over`의 `ex`가 `next_hard.bms`에, `plus`의 `sp`가 `space.bms`에 걸림. 파일 순서가 별칭 순서보다 앞서 `a_ez.bms`가 `b_easy.bms`보다 먼저 선택됨 | 영문 별칭은 낱말(영문 글자 덩어리) 단위, 한글·중국어는 부분 문자열. 정확한 이름 → 정규화 이름 → 별칭 순 |
| B7-2 | `ModConfig.Load` | 기본값으로 초기화한 **뒤에** 파일을 읽어서, 편집기가 저장하는 순간 읽기가 실패하면 로그는 "이전 값 유지"인데 실제로는 기본값(예: `AutoPlay` 꺼짐) | 끝까지 읽은 뒤 초기화·적용 |
| B7-3 | `CustomSongs.Scan` | 한 곡 폴더의 읽기 예외가 스캔 전체를 실패시켜 커스텀 곡이 하나도 안 나옴 | 폴더별 `try`. 번호(곡 ID·패턴 번호)는 폴더 순서 그대로 두고 실패한 번호만 비움 (당기면 다른 곡의 ID가 바뀜) |

### 확인 항목 (인게임)

- `[HookGuard] 훅 바인딩 사전 점검 정상 (51개 메서드, …)`.
- 선곡 화면 custom 카테고리 곡 표시·잠금 없음, 일반 곡 잠금 표시 그대로 (P7-1·P7-2 경로).
- 커스텀 곡 플레이: 판정바·키뷰어 색과 글자(`PERFECT HIGH` 등), 올 퍼펙트, 오토 플레이 켬/끔 로그(`[AutoPlay] 끔 → Extra=Off`처럼 이름으로 찍히는지), 결과 화면.

## 8차 (2026-11-19): 전수 리팩토링, 병목 제거, 업데이트 내성 보강

검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 — `[Guarded]` 50개·`[HarmonyPatch]` 26개·`[Required]` 10개·`[Layout]` 268개·`[Body]` 382개 메서드·`[BmsFind]` 8건·`[PureLogic]` 실패 0건. **인게임 실기 실행은 이 빌드로 미확인.**

### 업데이트 내성 · 정확성

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| U8-1 | `PlayAssist.ApplyAutoPlay` | 본문에서 `InGameSettingType.Extra`를 직접 참조해 업데이트 시 바인딩 실패가 `HookGuard`에 보고되지 않고 매 곡마다 반복될 위험 | `TryEnableAutoPlayDirect`(`[Guarded]`)로 통합 격리하고 `HookGuard.Fail`로 보고 |
| U8-2 | `OfflineSession.EnsureSectionRecords` | `GameEndResult` null 비교에 `!=` / `==` 사용 | 향후 `record` 전환 대비 `is not null` / `is null`로 통일 |
| B8-1 | `CustomMedia.GetClip` / `GetCover` | `s_clips`/`s_covers`는 `OrdinalIgnoreCase`인데 `LinkedList<string>.Remove(path)`는 `Ordinal`이라 대소문자 불일치 시 LRU 고아 노드 잔류, `s_failedCovers` 상한 없음 | `LinkedListNode<string>`을 엔트리에 보관해 O(1) 제거/갱신, `MaxFailedCovers = 128` 상한 추가 |
| B8-2 | `CustomSongs.Scan` / `Load` | `song_ids.json` 수동 편집 등으로 중복 번호가 있을 때 `PatternIndex` 충돌 가능, `lanes` 중복 줄 누적 | `usedNumbers` 집합으로 중복 방어, `lanes` 재설정 시 `Clear()` |
| B8-3 | `BmsConverter.Convert` | `#BPMxx` 또는 채널 `03`의 0 이하 비정상 BPM이 `bpms`에 들어가 0으로 나누기 위험, `Ticks` 과다 루프 방어 없음 | `bpm > 0`만 반영, `end <= start` 및 `MaxTicksPerNote = 65536` 방어 (`PureLogicTests` 회귀 추가) |

### 병목 · 할당 제거

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| P8-1 | `CustomMedia.GetClip` / `GetCover` | LRU `TouchLru`/`Remove`가 매번 `LinkedList` 선형 탐색 | 엔트리 `Node` 보관으로 O(1) |
| P8-2 | `CustomSongs.FindIdIn` | `hwa_` 키마다 `All` 전체 순회 | `Scan()` 시 ID 길이 내림차순 배열(`s_songsByIdLengthDesc`) 생성 후 첫 매치 즉시 반환 |
| P8-3 | `CustomCharts.HasCustomChartFiles` | 일반 곡 플레이마다 `Directory.EnumerateFiles(CustomDir, "*.json").Any()` 디스크 열거 | 5초 TTL 캐시(`Environment.TickCount64`) |
| P8-4 | `BmsConverter.Convert` | `OrderBy().ThenBy()` LINQ 할당 및 `Objects.Any`/`notes.Count` 3회 추가 순회 | in-place `notes.Sort` 및 변환 루프 내 직접 집계 |
| P8-5 | `PlayOverlay.LoadRanges` / `ModConfig.ColorOf` | 일회성/색상 검사에 LINQ(`All`/`Zip`/`Skip`/`Take`/`Any`) 할당 | 단순 `for` 루프로 교체 |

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

## 25차 (2026-11-28): 시간 측정 스로틀 안정성·타이머 언더플로 방지 → v1.4.6

대상: `CustomCharts` 커스텀 차트 디렉터리 캐싱, `CurtainBypassPatches` 커튼 정리 스로틀.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[HarmonyPatch]` 72개·`[PatchArgs]` 79개·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C25-1 | `CustomCharts.HasCustomChartFiles` (스로틀 버그) | `s_customFilesCheckedAt`의 초기값이 `long.MinValue`일 때 `now - Volatile.Read(...)` 연산에서 산술 오버플로/언더플로로 첫 호출 스로틀링 체크가 어긋날 위험 | `last`를 로컬에 스냅샷하고 안전한 차이 비교로 정규화 |
| C25-2 | `CurtainBypassManager.DismissAllCurtains` (스로틀 버그) | `s_lastScanTick`의 초기값이 `long.MinValue / 2`일 때 `now - Interlocked.Read(...)` 연산에서 스로틀 판정이 비정상 통과/건너뜀 위험 | `last`를 로컬에 스냅샷하고 안정적인 간격 비교로 정리 |

확인 항목 (인게임): AGENTS.md §7의 25차 항목.

## 26차 (2026-11-29): 스로틀 오버플로·오버레이 라벨 잔류 회귀 수정·섹션 판별 무할당화·BMS 방어 및 문서 동기화 → v1.4.7

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 6개). 25차 스로틀 변경부, 22차 오버레이 리셋부, `CurtainBypassPatches` 패턴 판별, `BmsConverter` 비정상 BPM/키 폭, `CustomSongs` 차트 JSON 방어, 문서 빌드 ID·통계 일치 여부.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 BMS 회귀 테스트 포함, `[Guarded]` 86·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C26-1 | `CustomCharts.HasCustomChartFiles` (치명적 버그, 25차 회귀) | 초기값 `long.MinValue`에 대해 `now - last`가 64비트 부호 있는 정수 오버플로로 음수가 되어 `< 5000` 조건이 항상 참 → `DumpCharts=false`일 때 기존 곡 커스텀 차트(`CustomCharts\*.json`)를 단 한 번도 스캔하지 않음 | `last != long.MinValue && now - last < CustomFilesCacheTtlMs`로 초기 미조회 상태 명시 분리 |
| C26-2 | `PlayOverlay.Reset` (UI 버그, 22차 회귀) | `s_labelShown = false`만 내리고 실제 `s_label`/`s_labelShadow.enabled`를 끄지 않아, 이전 판정 텍스트가 표시 중인 상태로 재도전/곡 시작 시 `else if (s_labelShown)` 분기를 못 타서 새 곡 첫 노트 전까지 이전 텍스트가 화면에 남음 | `Reset()`에서 `s_built && s_labelShown`일 때 `s_label`/`s_labelShadow.enabled = false`로 실제 표시 상태까지 함께 동기화 |
| C26-3 | `CurtainBypassPatches` `SectionController_Initialize_Patch` (병목·매직 넘버) | `patternInfo.PatternIndex >= 990000 \|\| CustomSongs.IsCustomId(patternInfo.GroupId)`로 매직 넘버를 쓰고 일반 곡마다 `GroupId` 관리 문자열을 할당 | `CustomSongs.IsCustom(patternInfo)`(`NativeField` 무할당 빠른 경로)로 통합 |
| C26-4 | `BmsConverter.Parse` (데이터 내성) | `#BPMxx`에 `Infinity`/`NaN`/음수가 들어오면 그대로 `BpmTable`에 저장되고 `Infinity > 0`이 참이 되어 JSON 직렬화 시 예외 발생 가능. `#WAV` 1자리 오타 키가 있으면 폭이 1이 될 수 있음 | `#BPMxx`에 `b > 0 && !double.IsInfinity(b)` 필터 적용, 오브젝트 폭 `Math.Max(2, ...)` 보장 |
| C26-5 | `CustomSongs.PrepareChart` (데이터 내성) | 사용자 `chart.json`의 `bgms` 배열에 `null`이나 비객체 요소가 있으면 `b!["sound"]`에서 예외 발생 | `if (b is JsonObject bo) bo["sound"] = baseSound;`로 안전 가드 |
| C26-6 | 문서 및 하네스 (`README`, `PROGRESS`, `docs/hooks`, `PureLogicTests`) | 구버전 빌드 ID(`25981392`)·구 패치 통계(`26개`, `71개`)·`PreviewSoundController.Stop` 누락·`Save` Finalizer 미반영 | 최신 빌드(`26909943`) 및 실측 수치 전면 동기화, `PureLogicTests`에 `#BPMxx` 비정상 값·3자리 WAV+08채널·`hold_start`/`hold-end` 회귀 테스트 추가 |

확인 항목 (인게임): AGENTS.md §7의 26차 항목.

## 27차 (2026-11-29): 음수 초기 타임스탬프 전수 정리·BMS 숫자 무할당·오프라인 리플렉션 폴백 강화 → v1.4.8

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). 시간 측정 스로틀(`CurtainBypassPatches`, `OfflineMode`), `BmsConverter` 숫자 파싱·무할당화·`#LNOBJ` 비교, `CustomCharts.Sanitize` 문자열 할당 제거, `SteamBypassPatches` 오프라인 프로필/보상 맵 업데이트 내성, `CustomSongs`·`PlayOverlay` 방어/캐시.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 `ReadDouble`/`PositionAfterSeconds` 방어 테스트 포함, `[Guarded]` 88·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 39·`[GuardKey]` IsDisabled 76 / Fail 69 / Guarded 80·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C27-1 | `CurtainBypassPatches`, `OfflineMode` (타이머 초기값) | `s_lastScanTick`·`s_lastBlockedErrorTick`·`WarnThrottled`에 `long.MinValue / 2` 음수 초기값이 남아 산술 차이 패턴이 부호 있는 정수 오버플로/언더플로에 취약 | 초기값을 `0`으로 통일하고 `last > 0 && now - last < ...`로 미초기화 상태를 명시 분리 |
| C27-2 | `BmsConverter` `TryDouble`·`PositionAfterSeconds`·`Convert` (데이터 내성) | `TryDouble`이 `NaN`/`Infinity`를 자체 걸러내지 않고, `PositionAfterSeconds`가 음수/`NaN` 키를 허용하며, `#LNOBJ` 비교가 대소문자 일치(`==`)에만 의존 | `TryDouble`에 `NaN`/`Infinity` 차단 추가, `PositionAfterSeconds`에 `p >= 0` 필터링, `#LNOBJ` 비교에 `OrdinalIgnoreCase` 적용 |
| C27-3 | `BmsConverter.ReadDouble`·`CustomCharts.Sanitize` (병목·할당 제거) | `ReadDouble`이 모든 숫자 노드에 `ToJsonString()`을 할당하고, `Sanitize`가 정상 키에도 매번 `StringBuilder`를 생성 | `TryGetValue<double/int/long>` 무할당 우선 경로 및 `IndexOfAny` 정상 키 무할당 단락 추가 |
| C27-4 | `SteamBypassPatches` (`UserSurface.GetUserProfile`·`RewardManager.Load`) (업데이트 내성) | `UserProfile.Nickname`/`PlayerCode`와 `RewardManager._newRewardMap`을 직접 대입만으로 처리해 업데이트 시 폴백 경로가 없음 | `[Guarded]` 직접 경로 + `UpdateResilience` 리플렉션 폴백으로 분리하여 하네스 `[Reflect]` 검증에 편입 |
| C27-5 | `CustomSongs.IsCustomSong`·`PlayOverlay.ShapeSprite` (단락·캐시) | 등록 곡 0개일 때 `IsCustomSong` 단락 보강 및 `ShapeSprite` 캐시 한도(64) 초과 시 일괄 파괴 빈도 완화 | `s_byId.Count == 0` 단락 추가, `s_shapeSprites` 상한을 128로 상향 |
| C27-6 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | `ReadDouble` 신규 경로와 `PositionAfterSeconds` 비정상 키 방어 회귀 테스트 및 27차 통계/문서 최신화 필요 | `PureLogicTests` 회귀 케이스 추가 및 전 문서 v1.4.8·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 27차 항목.

## 28차 (2026-11-29): 오프라인 로그인·프롤로그 훅 격리·핫패스 중복 제거·템플릿/미디어 방어 → v1.4.9

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `SteamBypassPatches`의 오프라인 세션·프롤로그 격리, `CustomSongs`·`AddressableKeyRedirect`·`PlayOverlay` 핫패스 최적화, `BmsConverter`·`MediaDuration`·`MakeFirstNoteChart` 방어.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 `#LNOBJ`·Ogg 헤더 테스트 포함, `[Guarded]` 89·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 39·`[GuardKey]` IsDisabled 78 / Fail 71 / Guarded 82·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C28-1 | `SteamBypassPatches` (`LoginProcedure`·`TitleDirector`) (업데이트 내성) | `SetupOfflineSession`이 `LoginAndLoadProfile`과 같은 `[Guarded]` 키를 써서 `RuntimeDatabase` 필드 하나만 바뀌어도 로그인 패치 전체가 꺼질 위험; `LoadNextScene` 실패 시 `CompletedTask` 반환도 함께 중단됨 | `LoginProcedure.SetupOfflineSession`, `TitleDirector.LoadNextSceneDirect`로 키·격리 메서드를 분리해 본체 패치(`SuccessResult`·`CompletedTask`) 보호 |
| C28-2 | `CustomSongs.IsCustomSong`·`AddressableKeyRedirect.Prefix` (병목·중복) | 커스텀 곡 판정 시 `IsCustomSong`이 `TryReadPointer`로 읽은 `idPtr`을 버리고 `ReadSongIdCached`에서 다시 읽음; `Locate`에서 네이티브 스캔 통과 후 관리 문자열 `Contains` 재검사 및 곡 0개 미단락 | `ResolveSongIdFromPtr(idPtr)` 분리로 중복 네이티브 조회 제거, `CustomSongs.HasSongs` 단락 및 `confirmedHasPrefix`로 중복 `Contains` 생략 |
| C28-3 | `PlayOverlay` `UpdateJudgmentBar`·`UpdateKeyViewer` (매 프레임 단락) | 틱·라벨이 모두 비어 있는 대기 구간이나 키 미바인딩 상태에서도 매 프레임 루프·버퍼 점검 수행 | 대기 상태(`s_history.Count == 0 && s_ticks.Count == 0 && !s_labelShown`) 및 `labels.Length == 0 && s_keys.Count == 0` 조기 단락 |
| C28-4 | `CustomSongs.MakeFirstNoteChart` (템플릿 차트 안정성) | 비정상 음수/`NaN`/`Infinity` 노트 위치 필터 부재 및 `endPosition`이 첫 노트보다 짧을 때 조기 종료 가능 | 정상 위치 필터링(`pos >= 0`) 및 최소 `endPosition >= Math.Ceiling(firstPos) + 2` 보장 |
| C28-5 | `BmsConverter` `#LNOBJ`·`MediaDuration` `ReadOgg`/`FindBox` (데이터 방어) | `#LNOBJ` 길이 불일치 및 롱노트 구간 내 고아 `openHold` 가능성; 손상 Ogg 첫 페이지 버전 미확인 | `width` 기준 `#LNOBJ` 정규화 및 겹친 `openHold` 정리; Ogg 첫 페이지 버전(`headBuf[4] == 0`) 및 MP4 `size <= 0` 검증 강화 |
| C28-6 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | `#LNOBJ` 소문자/여분 길이 및 Ogg 비표준 헤더 회귀 테스트와 28차 통계 반영 필요 | `PureLogicTests` 회귀 테스트 추가 및 전 문서 v1.4.9·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 28차 항목.

## 29차 (2026-11-29): BMS·설정 파싱 방어·문자열 할당 제거·오프라인 세션 개별 리플렉션 폴백 → v1.5.0

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `BmsConverter` `#WAV` 사전 분류·따옴표/NaN 방어, `CustomSongs` 중복 난이도·`FindIdIn` 탐색, `ModConfig` `#RGB`/`#RGBA`·클램프, `PlayOverlay` `KeyLabel` 캐시, `SteamBypassPatches` 오프라인 세션·`LoginOutcome` 폴백.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 `#WAV` 따옴표·`NaN` 방어 테스트 포함, `[Guarded]` 95·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 44·`[GuardKey]` IsDisabled 84 / Fail 77 / Guarded 88·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C29-1 | `SteamBypassPatches` (`LoginProcedure`·`LoginSurface`) (업데이트 내성) | `RuntimeDatabase` 5개 프로퍼티가 단일 메서드에 묶여 하나만 바뀌어도 나머지 설정이 모두 스킵됨; `new LoginOutcome(bool, string, bool)` 생성자 변경 시 폴백 부재 | 5개 프로퍼티를 각각 독립 `[Guarded]` + `UpdateResilience` 리플렉션 폴백으로 분리; `LoginOutcome` 동적 생성자 탐색 폴백 추가 |
| C29-2 | `BmsConverter.Convert`·`CustomSongs.FindIdIn`·`PlayOverlay.KeyLabel` (성능·할당 제거) | BMS 변환 루프가 노트마다 `RoleOf`(`ToLowerInvariant`+`Replace` 3회)로 임시 문자열을 다수 할당; `FindIdIn` 전체 문자열 재검색; `KeyLabel` 매번 P/Invoke | `#WAV` 키별 역할/BGM 여부 사전 캐시; `IndexOf(IdPrefix)` 위치 기반 검색; `s_keyLabelCache` 캐싱 |
| C29-3 | `CustomSong.Load` (중복 난이도 방어) | `info.txt`에 동일 난이도/다국어 별칭 중복 기재 시 `s_byKey` 충돌 및 중복 패턴 주입 | 정규화 후 중복 난이도 제거 및 경고 로그 출력 |
| C29-4 | `BmsConverter` `#WAV`/`#LNOBJ`·`PositionAfterSeconds` (데이터 방어) | 큰따옴표(`"`) 감싼 `#WAV` 파일명 매칭 실패, `PositionAfterSeconds`에 `NaN`/`Infinity` 유입 가능 | 파싱 시 양끝 큰따옴표 제거 및 `startPos`/`seconds` `NaN`/`Infinity` 방어 |
| C29-5 | `ModConfig.ColorOf` (설정 입력 방어) | `#RGB`/`#RGBA` 축약 헥스 미지원 및 `R,G,B,A` 범위 초과/`NaN` 값 무클램프 | `#RGB`/`#RGBA` 지원, `NaN`/`Infinity` 차단 및 `[0, 1]` 채널 클램프 적용 |
| C29-6 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | `#WAV` 따옴표 및 `PositionAfterSeconds` `NaN` 방어 테스트와 29차 통계 반영 필요 | `PureLogicTests` 회귀 테스트 추가 및 전 문서 v1.5.0·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 29차 항목.

## 30차 (2026-11-29): BMS 스팬 무할당·단일 패스 정제·카테고리/길이 리플렉션 격리 → v1.5.1

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `BmsConverter` 채널 공백/BPM 범위/스팬 분류, `CustomSongs` 미디어 길이 상한, `JsonMapFile` 공백 키·임시 파일 정리, `TextSanitizer` 단일 패스, `ModConfig`/`PlayOverlay` 위치 정수 코드화, `CustomSongPatches` 카테고리 키/차트 길이 격리.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 BMS 공백/BPM 범위·`JsonMapFile` 공백 키 테스트 포함, `[Guarded]` 97·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 46·`[GuardKey]` IsDisabled 86 / Fail 79 / Guarded 90·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C30-1 | `CustomSongPatches` (`CategoryCacheFactory`·`DetermineRunning`) (업데이트 내성) | 로깅용 `SongCategoryKey`가 `AddCategory`에 묶여 있어 바뀌면 `custom` 카테고리 추가 자체가 실패; `DurationMicroSec` 직접 접근 실패 시 폴백 부재 | `CategoryCacheFactory.ReadSongCategoryKey`, `PatternPlayer.ReadDurationDirect`로 분리 + `UpdateResilience` 리플렉션 폴백 추가 |
| C30-2 | `BmsConverter.ClassifyFileRole`·`TextSanitizer.Sanitize` (할당/스캔 최적화) | `#WAV` 항목마다 `ToLowerInvariant`+`Replace` 3회 할당; `TextSanitizer`가 정상 문자열을 3회 반복 순회 | `stackalloc char` 단일 패스 스팬 정규화 적용; `Sanitize` 사전 검사를 단일 루프로 통합 |
| C30-3 | `ModConfig.JudgmentBarSideCode`·`PlayOverlay` (매 프레임 최적화) | `UpdateJudgmentBar`에서 매 프레임 `JudgmentBarSide` 문자열을 2회 대소문자 무시 비교 | `ModConfig` 로드 시 정수 코드(`0/1/2`) 계산 및 매 프레임 정수 비교 사용 |
| C30-4 | `BmsConverter.Parse`·`CustomSongs.ExtendToMediaLength` (데이터 방어) | 채널 데이터 공백으로 슬라이싱 어긋남 및 극단 BPM 수치 폭주 위험; 손상 헤더의 초장시간 미디어 길이(`> 7200s`) 유입 가능 | 채널 데이터 공백 제거·BPM 범위(`0.1~100000`) 제한; 미디어 길이 유효 범위(`0 < s <= 7200`) 제한 |
| C30-5 | `JsonMapFile` (`TryRead`·`Write`) (저장소 안정성) | 공백만 있는 JSON 키 허용 및 저장 예외 시 `.tmp` 임시 파일 잔류 가능 | `!string.IsNullOrWhiteSpace(k)` 필터링 및 `Write` 실패 시 `.tmp` 정리 |
| C30-6 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | BMS 공백/범위·`JsonMapFile` 공백 키 테스트와 30차 통계 반영 필요 | `PureLogicTests` 회귀 케이스 추가 및 전 문서 v1.5.1·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 30차 항목.

## 31차 (2026-11-29): BMS 빈 슬롯 무할당 파싱·BGA/점수 리플렉션 폴백·미디어 필터 → v1.5.2

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `BmsConverter` 빈 슬롯 무할당/`#WAV`/`#BPM` 키 정제, `CustomSongs.PrepareChart` `baseSound`·최소 길이 방어, `MediaDuration.Cached` 공통 필터, `EncodingHelper` 빈 파일 단락, `PlayOverlay` 틱 루프, `CustomMedia` BGA/`OfflineSession` 점수 리플렉션 폴백.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 192분할 BMS·빈 파일 인코딩 테스트 포함, `[Guarded]` 98·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 49·`[GuardKey]` IsDisabled 88 / Fail 81 / Guarded 91·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C31-1 | `CustomMedia` `BGAPlayer`·`OfflineSession` `FinalScore` (업데이트 내성) | `bga._videoPlayer` 및 `request.Score`/`FinalScore` 직접 접근 실패 시 리플렉션 폴백 부재 | `BGAPlayer.GetVideoPlayerDirect`, `OfflineSession.ReadFinalScoreDirect`로 분리 + `UpdateResilience` 리플렉션 폴백 추가 |
| C31-2 | `BmsConverter.Parse`·`EncodingHelper`·`PlayOverlay` (성능·할당 제거) | BMS 파싱 시 수만 개 `"00"` 빈 슬롯마다 `Substring`+`ToUpperInvariant` 할당; 빈 파일도 `MemoryStream` 생성; 비활성 틱 슬롯 선조회 | `IsAllZero(ReadOnlySpan<char>)` 선검사로 `"00"` 할당 0화; 빈 파일 즉시 반환; `i >= activeCount` 먼저 분기 |
| C31-3 | `CustomSongs.PrepareChart`·`MediaDuration.Cached`·`BmsConverter` (데이터 방어) | `baseRoot["bgms"][0]`만 확인 및 `endPosition <= 0` 방어 부재; `Cached` 비정상 길이 저장 가능; `#WAV`/`#BPM` 빈 키 가능성 | 유효 `sound` 순회 탐색·최소 `endPosition = 10`; `Cached` `<= 0`/`NaN`/`Infinity` 차단; 키 트림·빈 키 방어 |
| C31-4 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | 192분할 대량 `"00"` 슬롯·빈 파일 인코딩 회귀 테스트와 31차 통계 반영 필요 | `PureLogicTests` 회귀 케이스 추가 및 전 문서 v1.5.2·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 31차 항목.

## 32차 (2026-11-29): BMS 채널/슬라이스 무할당·Stamp 튜플화·SectionRecords/패턴수집 격리 → v1.5.3

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `BmsConverter` `#PLAYLEVEL` 실수 반올림·기본 박자 경고 제외·채널/슬라이스 할당 제거, `CustomCharts` `Stamp` 값 튜플화, `CustomSongs` 레벨·기반 패턴 수집 격리, `ModConfig` 따옴표·쉼표 소수점 호환, `OfflineSession` `SectionRecords` 리플렉션 폴백.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 `#PLAYLEVEL` 반올림·기본 박자 테스트 포함, `[Guarded]` 100·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 51·`[GuardKey]` IsDisabled 90 / Fail 83 / Guarded 93·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C32-1 | `OfflineSession` `EnsureSectionRecords`·`CustomSongs` `CollectBasePatterns` (업데이트 내성) | `SectionRecords` 직접 접근 실패 시 폴백 부재; `CollectBasePatterns`(`LineModeType`)가 `Inject` 본체에 묶여 있음 | 각각 독립 `[Guarded]` 키 + `UpdateResilience` 리플렉션 폴백 / `basePattern` 폴백으로 격리 |
| C32-2 | `BmsConverter.Parse`·`CustomCharts.StampOf` (할당 제거) | 채널/슬라이스마다 `Substring`+`ToUpperInvariant` 이중 할당; 차트 캐시 조회마다 `params string[]`+`StringBuilder` 할당 | `InternChannel` 상수 반환·`SliceUpper` 1회 할당; `CachedChart.Stamp` 값 튜플 전환 |
| C32-3 | `BmsConverter`·`CustomSongs`·`ModConfig` (파싱 호환성) | `#PLAYLEVEL 9.5` 실수형 무시; `#00102:1.0` 4/4 기본 박자 오경고; 설정값 따옴표/쉼표 소수점 미지원 | `TryPlayLevel` 반올림(`1~99`); `meter == 1.0` 제외; `Trim('"')` 및 `Float` 쉼표 정규화 |
| C32-4 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | `#PLAYLEVEL` 반올림·기본 박자 회귀 테스트와 32차 통계 반영 필요 | `PureLogicTests` 회귀 케이스 추가 및 전 문서 v1.5.3·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 32차 항목.

## 33차 (2026-11-30): 오버레이 대기 단락 수정·BMS 음수마디/중복레인 수정·정적 캐시 상한·HookGuard 단락 승격 → v1.5.4

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `PlayOverlay` 활성 틱 단락/`-0.0 ms` 방지, `BmsConverter` 음수 마디/중복 레인, `CustomSongs` ID 번호 고갈 폴백, 정적 캐시/로그 상한, `CustomMedia` `UnityEngine.Object` 참조 비교화, `OfflineSession` 4개 경로 `HookGuard` 승격.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 12건·`[PureLogic]` 음수 마디/중복 레인 테스트 포함, `[Guarded]` 100·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 51·`[GuardKey]` IsDisabled 94 / Fail 87 / Guarded 93 / 보고 전용 11·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C33-1 | `PlayOverlay.UpdateJudgmentBar`·`Reset` (UI 버그) | `s_ticks` 풀 리스트 크기가 0이 되지 않아 첫 노트 이후 대기 단락이 무효화됨; 재도전 시 활성 틱 잔류 및 `-0.0 ms` 표시 가능 | `s_activeTickCount` 도입해 단락·리셋 동기화, `|ms| < 0.05`일 때 `0` 정규화 |
| C33-2 | `BmsConverter` `Parse`·`Convert`, `CustomSongs.Scan` (파싱/ID 버그) | `#-0111:01` 음수 마디 통과; `lanes` 중복 시 앞 레인 덮어씀; 99999 초과 시 다음 실행에서 ID 불일치 | `NumberStyles.None` 적용; `Distinct` 중복 제거; `1..99999` 빈 번호 폴백 탐색 |
| C33-3 | `HookGuard`·`ModConfig`·`PlayOverlay`·`AddressableKeyRedirect`·`CustomMedia`·`CustomSongPatches`·`OfflineMode` (메모리) | 정적 로그/경고/라벨 캐시 컬렉션에 상한이 없어 장시간 실행 시 무한 누적 가능 | 컬렉션별 상한(256~1024) 적용 |
| C33-4 | `CustomMedia` (`GetClip`·`GetCover`·`BGAPlayer.SetClip`) (핫패스) | `UnityEngine.Object`에 `== null`/`!= null`(`il2cpp_runtime_invoke`) 호출 | `is null` / `is not null` 관리 참조 비교로 교체 |
| C33-5 | `OfflineSession` (`ComputeAccuracy`·`ComputeMastery`·`FillSnapshot`·`SetEmptyResponseArrays`) (업데이트 내성) | 보고 전용 `[Guarded]` 상태라 업데이트로 깨졌을 때 매 곡 종료마다 반복 예외 발생 | `HookGuard.IsDisabled` 단락 및 `HookGuard.Fail` 보고 연결 |
| C33-6 | 하네스·문서 (`PureLogicTests`, `Program`, `PROGRESS`, `AGENTS`, `chart_format`) | 음수 마디/중복 레인·특수 공백 테스트와 33차 통계 반영 필요 | 회귀 케이스 추가 및 전 문서 v1.5.4·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 33차 항목.

## 34차 (2026-11-30): 차트 스트림 지연 복사·확장자 스팬·BMS 헤더 격리·설정 이중 스탬프·판정 로깅 격리 → v1.5.5

대상: 전수 파일 감사(`mod/` 29개, `tools/` 6개, 문서 7개). `CustomCharts` 원본 스트림 지연 읽기, `BmsConverter.FindFor` 존재 가드/스팬 확장자 비교, `CustomSong.Load` `TryParseHeader` 격리, `ModConfig` 이중 스탬프, `PlayOverlay` 캐시 정리 순서/참조 비교, `PlayAssist` 로깅 프로퍼티 격리.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 `FindFor` 미존재 폴더/대문자 확장자 테스트 포함, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 52·`[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / 보고 전용 11·`[Fingerprint]` 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C34-1 | `CustomCharts.Process` (병목·불필요 복사) | 캐시 히트·기존 곡 오버라이드 시에도 매번 원본 스트림을 `ReadAll`로 IL2CPP→관리 배열 복사 | `TryEnsureOriginalBytes` 지연 읽기로 캐시 미스/덤프 시에만 복사 |
| C34-2 | `BmsConverter.FindFor`·`CustomSong.Load` (안정성·할당) | 폴더 삭제 시 `DirectoryNotFoundException`, 확장자마다 문자열 할당; 손상 `.bms` 헤더가 곡 전체 로드를 중단 | `Directory.Exists`/예외 가드·`HasBmsExtension` 스팬 비교; `TryParseHeader` 격리 |
| C34-3 | `ModConfig.Load` (핫리로드 정확도) | `LastWriteTimeUtc.Ticks`만 비교해 동일 초 내 재저장·FAT32 환경에서 변경 감지 누락 가능 | `(Ticks, Length)` 이중 스탬프 비교로 개선 |
| C34-4 | `PlayOverlay` (`FindFont`·`ShapeSprite`) (깜빡임·참조 비교) | `SetRect` 도중 캐시 일괄 정리 시 방금 만든 스프라이트 파괴 가능; `!= null` IL2CPP 호출 잔존 | `ClearShapeSpritesIfFull` 배치 전 호출 및 `is not null && !WasCollected` 통일 |
| C34-5 | `PlayAssist.ProcessJudgeResult` (업데이트 내성) | 로깅용 `TimingOffsetMilliseconds`가 `Handle` 본체에 묶여 있어 바뀌면 판정바·올 퍼펙트 전체가 꺼짐 | `PlayAssist.ReadTimingOffset` `[Guarded]` + `UpdateResilience` 폴백으로 분리 |
| C34-6 | 하네스·문서 (`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`) | `FindFor` 미존재 폴더/대문자 확장자 회귀 테스트와 34차 통계 반영 필요 | 회귀 테스트 추가 및 전 문서 v1.5.5·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 34차 항목.

## 35차 (2026-11-30): Build 26909943 (Unity 6000.3.28f1) 실인터롭 대응 & 하네스 SHA-512 검증 추가 → v1.5.6

대상: 게임 Build `26909943`(Unity `6000.3.28f1`) 실제 실행으로 재생성된 `Il2CppAssemblies`(165개 어셈블리, 32,368개 타입) 기준 빌드/바인딩 실패 원인 해소 및 재발 방지.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[이름 패턴]` 누락 0·오탐 0, `[Guarded]` 101개 실패 0, `[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Reflect]` 52·`[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / 보고 전용 11·`[Fingerprint]` `GameAssemblyHash` SHA-512 포함 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C35-1 | `mod/PLATiNALAB.Mod.csproj`·`SteamBypassPatches` (`SetDbNicknameDirect`) | Unity `6000.3.28f1` 빌드에서 `RuntimeDatabase.UserNickname`이 `Il2CppR3.ReactiveProperty<string>`으로 변경되고 `Il2CppR3.dll`이 추가되어 `CS0012` 및 런타임 `MissingMethodException` 발생 | `Il2CppR3.dll` 참조 추가 및 새 인터롭 기준 재컴파일 |
| C35-2 | `SteamBypassPatches` (`SetDbUserIdDirect`·`SetReactiveValue`) | `RuntimeDatabase.UserId`가 `string`에서 `UserId(Il2CppSystem.Guid)`로 변경되어 `CS0029` 및 런타임 `MissingMethodException` 발생 | `BuildOfflineUserGuidString` 추가해 `UserId(new Il2CppSystem.Guid(...))` 대입 및 리플렉션 폴백의 `Guid` 래핑 지원 |
| C35-3 | `InteropNames.s_typePatterns` | 새 `Il2CppR3.dll`의 C# `file`-scoped 타입(`_LiveList_<65hex>__...`) 1건이 `[이름 패턴]`에서 누락 | `^_.+_[0-9A-Fa-f]{64,}__` 정규식 추가 (누락 0·오탐 0) |
| C35-4 | `tools/interop-harness/Program.cs` (`VerifyFingerprint`) | 게임 업데이트 후 MelonLoader를 돌리지 않아 구버전 `Il2CppAssemblies`가 남아 있을 때도 하네스가 통과되는 사각지대 | `Config.cfg` `GameAssemblyHash` vs `GameAssembly.dll` SHA-512 일치 검사 추가(미생성 시 실패) |
| C35-5 | `Core.cs`·문서 (`AGENTS`, `PROGRESS`, `README`, `CHANGELOG`, `hooks`) | Unity 버전 `6000.3.25f1` 표기 잔존 및 `v1.5.6` 반영 필요 | `1.5.6` 버전 업 및 `6000.3.28f1`·35차 하네스 결과 동기화 |

확인 항목 (인게임): AGENTS.md §7의 35차 항목.

## 36차 (2026-11-30): 오토플레이/BMS/오버레이/미디어/리플렉션/헬스/하네스 개선 → v1.5.7

대상: 전수 코드·하네스 감사(`mod/` 29개, `tools/` 6개, 문서 6개). `PlayAssist` `ReadIsScorable` 예외 격리, `BmsConverter` `PitchNote`/키 필터 수정, `PlayOverlay` 스프라이트 여유·부호 일관성·유휴 `Time.time` 단락, `CustomSong` 빈 메타 가드, `CustomMedia` 깨진 클립 파괴·`IsDisabled` 단락, `UpdateResilience` 정상 `null` 폴백 차단, `ModHealth` 오버로드별 필수 패치 구분, `CustomSongs.TryCheckCustomOrReadId` 네이티브 읽기 통합, 하네스 `Evaluate`/폴백/DLL 누락 실패 강화.
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[이름 패턴]`·`[패턴+모양]`·`[전체]` 누락 0·오탐 0, 람다 47/47·621/621, `[PureLogic]` 신규 `#WAVCMD`/`#WAVVOL`·피치 자동레인 테스트 포함 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 필수 11종 + 오프라인 필수 8종·`[Layout]` 393·`[Body]` 588·`[Reflect]` 52·`[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / 보고 전용 10·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C36-1 | `PlayAssist.ApplyAutoPlay` | `ReadIsScorable()`가 `AutoPlayHook` `try/catch` 안에 있어 `IsScorable` 바인딩 실패 시 `AutoPlayHook`이 꺼져 `RestoreAutoPlay()`가 `Extra.AutoPlay`를 되돌리지 못함 | `ReadIsScorable()`를 `IsScorableHook` `try/catch`로 분리 후 `RestoreAutoPlay()` 호출 |
| C36-2 | `BmsConverter` (`Parse`·`Convert`) | `#WAVCMD`/`#WAVVOL` 등 지시어가 슬라이스 폭을 3으로 부풀림; `Role.Pitch`가 레인 검사 뒤에 있어 비레인 채널 피치 노트가 무시되고 피치 전용 채널이 자동 레인에 포함됨 | 2·3자리 영숫자 슬롯 ID 필터링(`WAVCMD`/`WAVVOL` 제외); `Role.Pitch`를 `!inLane`보다 먼저 처리하고 자동 레인 대상에서 피치 전용 채널 제외 |
| C36-3 | `PlayOverlay.UpdateJudgmentBar`·`ClearShapeSpritesIfFull` | 레이아웃 배치 중 4개 스프라이트 생성 시 캐시 초기화로 방금 만든 스프라이트가 파괴될 수 있음; `displayMs`가 `0f`일 때 `(SLOW)`가 붙을 수 있음; 유휴 프레임에서도 `Time.time` 호출 | `ClearShapeSpritesIfFull(reserve: 4)` 적용, `FAST`/`SLOW` 부호를 `displayMs` 기준으로 통일, `s_hasPending` 도입 후 `Time.time`을 조기 단락 뒤로 이동 |
| C36-4 | `CustomSong.Load`·`CustomMedia` (`GetClip`·`CreateAudioClip`) | `info.txt` 빈 값이 기본값·BMS 폴백을 덮어씀; `SetClipData` 실패 시 빈 `HEAudioClip`이 `s_clips`에 캐시됨; `GetClip`이 `IsDisabled` 확인 전에 디스크를 읽음 | `!string.IsNullOrWhiteSpace` 가드 추가; `!okBytes \|\| !okFormat` 시 `DestroyClip` 후 `null` 반환 및 `GetClip` 진입 시 `HookGuard.IsDisabled` 확인 |
| C36-5 | `UpdateResilience`·`ModHealth`·`CustomSongPatches` | 프로퍼티가 정상적으로 `null`을 반환해도 `FindBacking`을 재실행함; `PatternParser.Parse`/`Application.Quit` 오버로드가 구분되지 않음; 선곡 스크롤마다 `SongInfo.Id` 네이티브 필드를 2회 읽음 | `TryGetRaw` 분리 + `TryCast`의 `null` 허용 타입 성공 처리; `ModHealth`·하네스에 파라미터 타입 시그니처 비교 추가; `CustomSongs.TryCheckCustomOrReadId`로 1회 조회 통합 |
| C36-6 | `tools/interop-harness/Program.cs`·정리·문서 | `Evaluate` 실패·`FindModDll() == null`이 종료 코드 0으로 통과하고 `Config.cfg` 정규식 미매칭 시 fallback이 빠짐; 미사용 `using` 및 공백 잔존 | `Evaluate` 반환값 및 `FindModDll() == null` 실패 반영, SHA-512 미매칭 시 경고 후 시각 비교 폴백, `PureLogicTests` 회귀 추가, `using`/문서 v1.5.7 동기화 |

확인 항목 (인게임): AGENTS.md §7의 36차 항목.

## 37차 (2026-12-01): 파일 스탬프/BOM/I/O 단일 오픈/아포스트로피/맵 쓰기 직렬화 → v1.5.8

대상: 파일·인코딩·미디어·차트 파이프라인 감사(`MediaDuration`, `CustomMedia`, `CustomCharts`, `EncodingHelper`, `TextSanitizer`, `JsonMapFile`, `PureLogicTests`, `Program`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 13건, `[PureLogic]` UTF-32 LE BOM·`MediaDuration` 미존재/동일 초 크기 변경 테스트 포함 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 395·`[Body]` 592·`[Reflect]` 52·`[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / 보고 전용 10·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C37-1 | `MediaDuration` (`Cached`·`ReadAudio`) | 미존재 파일의 `LastWriteTimeUtc`가 non-zero라 `null` 영구 캐시 + 동일 초 크기 변경 미감지; `ReadAudio`가 WAV/OGG 파일을 2번 오픈 | `FileInfo.Exists`·`(Ticks, Length)` 스탬프 적용; `FileStream` 1회 오픈·되감기 전달 |
| C37-2 | `CustomMedia`·`CustomCharts` | `GetLastWriteTimeUtc.Ticks` 단독 스탬프로 동일 초 덮어쓰기 미감지; `DestroyClip`/`DestroySprite`에 `== null` 잔존 | `(Ticks, Length)` 이중 스탬프·미존재 조기 반환 및 `is null`/`is not null` 통일 |
| C37-3 | `EncodingHelper` (`DetectEncoding`·`ReadAllLinesSafe`) | 4바이트 UTF-32 LE BOM이 UTF-16 LE BOM에 선점됨; I/O 실패 시 중복 파일 읽기 | UTF-32 LE/BE BOM 우선 검사 및 메모리 바이트 기반 디코딩 폴백 분리 |
| C37-4 | `TextSanitizer`·`JsonMapFile.Write` | 문서에 명시된 `ʼ`(U+02BC)이 치환 로직에서 누락됨; `.tmp` 쓰기 락 및 옵션 캐시 부재 | `ʼ` 4곳 반영; `s_writeLock` 및 정적 `JsonSerializerOptions` 재사용 |
| C37-5 | 하네스·문서 (`PureLogicTests`, `Program`, `AGENTS`, `PROGRESS`, `chart_format`) | 신규 엣지 케이스 회귀 테스트와 37차 감사 결과 반영 필요 | 회귀 테스트 3종 추가 및 전 문서 v1.5.8·최신 하네스 수치 동기화 |

확인 항목 (인게임): AGENTS.md §7의 37차 항목.

## 38차 (2026-12-01): 보고 전용 `[Guarded]` 4종 단락 승격·핫패스 참조 비교·원자적 상태 전환 → v1.5.9

대상: 업데이트 내성 및 다중 스레드 핫패스 감사(`OfflineSession`, `CustomSongPatches`, `PlayAssist`, `PlayOverlay`, `ModHealth`, `DiagnosticPatches`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 399·`[Body]` 592·`[Reflect]` 52·`[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / 보고 전용 6·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C38-1 | `OfflineSession` (`CreateRecordDirect`·`ReadMasteryRawDirect`·`CreateEmptySectionRecords`) | 보고 전용 상태라 업데이트로 시그니처가 바뀌면 매 플레이 종료마다 반복 예외 발생 | `HookGuard.IsDisabled`/`Fail` 단락 승격; `CreateEmptySectionRecords` `object` 반환으로 비-`[Guarded]` 결합 차단 |
| C38-2 | `CustomSongPatches.TextResource` (`SetTextRenderTypeDirect`) | 5개 카테고리 슬롯 생성 중 1회 실패해도 매 슬롯마다 예외 반복 | `SetTextRenderTypeDirectHook` `IsDisabled`/`Fail` 단락 연결 |
| C38-3 | `CustomSongPatches`·`PlayAssist`·`PlayOverlay` 핫패스 5곳 | `DetermineRunning`·`GetDataSet`·`Save`·`ProcessJudgeResult`·`ProcessInputEvent`에 Unity `== null`/`!= null`(`il2cpp_runtime_invoke`) 잔존 | `is null` / `is not null && !WasCollected` 관리 참조 비교로 교체 |
| C38-4 | `ModHealth`·`DiagnosticPatches` (스레드 안전성) | 다중 스레드 경합 시 중복 비활성화 로그·중복 진단 패치 가능; `Core.Patcher == null` 가드 부재 | `Interlocked.Exchange` 원자적 플래그 전환 및 `Core.Patcher == null` 방어 추가 |

확인 항목 (인게임): AGENTS.md §7의 38차 항목.

## 39차 (2026-12-01): BMS 변환·커스텀 곡·오버레이 VRAM 정리·GUID 오프라인 설정·명세 동기화 → v1.5.10

대상: BMS 변환기·커스텀 곡·오버레이·설정·오프라인 모드·문서 정합성 전수 감사(`BmsConverter`, `CustomSongs`, `PlayOverlay`, `ModConfig`, `OfflineMode`, `PureLogicTests`, `docs/hooks.md`, `AGENTS.md`, `PROGRESS.md`, `CHANGELOG.md`, `docs/chart_format.md`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 13건, `[PureLogic]` `#BPMCMD`/LNTYPE 1/변속 정렬 테스트 포함 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 399·`[Body]` 591·`[Reflect]` 52·`[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / 보고 전용 6·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C39-1 | `BmsConverter` (`Parse`·`Convert`·`PositionAfterSeconds`·`NoteChannel`) | `#BPMCMD` 등 비슬롯 지시어가 `BpmTable`에 유입됨; `NoteChannel`이 LNTYPE 1마다 문자열 할당; `initialBpm <= 0` 방어 및 동치 키 정렬 기준 부재 | 2자리 슬롯 필터(`bpmKey.Length == 2 && IsValidWavSlotId`), 정적 상수 스위치 매핑, `initialBpm` 130 폴백, `(pos, order, bpm)` 안정 정렬 적용 |
| C39-2 | `CustomSongs` (`CustomSong.Load`·`FindAvailableSongNumber`·`PrepareChart`) | 잘못된 길이/중복 `lanes` 통과; `FindAvailableSongNumber`가 `reserved` 번호를 한 번 건너뛰지 못함; 빈 `bgms` 생성 시 `sound`가 `null` | `lanes` 길이 2·중복 필터, `while` 예약 번호 스킵, `baseSound ?? ""` 적용 |
| C39-3 | `PlayOverlay` (`ShapeSprite`·`DestroyRoot`) | `Sprite.Create` 예외 시 생성된 `Texture2D` VRAM 누수; `DestroyRoot` 후 리스트/상태 캐시 잔류 | `catch` 내 `Texture2D` 파괴 및 `DestroyRoot` 상태/리스트 초기화 |
| C39-4 | `ModConfig`·`OfflineMode` (`OfflineUserId`·`SteamId64`) | `UserId(Guid)` 도입 이후에도 `ModConfig`가 64비트 숫자만 허용하고, GUID 설정 시 `SteamId64`가 `0`을 반환 | GUID 형식 허용 추가 및 비숫자 시 기본 64비트 스팀 ID 폴백 반환 |
| C39-5 | `docs/hooks.md`·하네스·문서 일체 | `PatternParser.Parse(Stream)` 필수 표기 및 `Application.Quit` 8종 표기 누락; 39차 회귀 테스트·문서 동기화 필요 | `hooks.md` 필수 패치 목록 일치, `PureLogicTests` 39차 테스트 추가, 전 문서 v1.5.10 동기화 |

확인 항목 (인게임): AGENTS.md §7의 39차 항목.

## 40차 (2026-12-02): 보고 전용 `[Guarded]` 6종 완전 해소(0종 달성) · SendGameEnd 유출 차단 · 하네스 게이트 보강 → v1.5.11

대상: 잔여 보고 전용 `[Guarded]` 6종 및 오프라인/하네스 정밀도 전수 감사(`CustomSongs`, `OfflineSession`, `CustomSongPatches`, `SteamBypassPatches`, `OfflineCheck`, `Program`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 405·`[Body]` 600·`[Reflect]` 52·`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 보고 전용 0·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C40-1 | `CustomSongs`·`OfflineSession`·`CustomSongPatches`·`SteamBypassPatches` (업데이트 내성) | 보고 전용 `[Guarded]` 6종(`Of`, `BuildLocalRecord`, `CreateEndGameResponse`, `CreateFallback`, `TextResource`, `CreateRewardMapFallback`)이 `HookGuard.IsDisabled` 단락 없이 노출 | 6종 모두 비-`[Guarded]` 단락 래퍼 + `HookGuard.Fail` 보고로 승격해 보고 전용 0종 달성 |
| C40-2 | `OfflineSession.SendGameEnd` (커스텀 유출 차단) | `PatternInfo.PatternIndex`가 사전 점검에서 꺼지면 `SendGameEnd`가 `IsCustom` 호출 후 예외/폴백 경합 가능; `BuildLocalRecord`·`Success`·`NetworkError` 단락 분리 미흡 | `HookGuard.IsDisabled(CustomSongs.PatternIndexHook)` 선검사로 즉시 `LastStarted != null` 분기, `BuildLocalRecord`/`Success`/`NetworkError` 단락 분리 |
| C40-3 | `OfflineSession`·`SteamBypassPatches` (폴백/GUID/리플렉션) | 동적 생성자 탐색이 선언 순에만 의존; `BuildOfflineUserGuidString`에 RFC 4122 버전 비트 부재; `SetReactiveValue` `Value` 탐색 시 `AmbiguousMatchException` 여지 | 파라미터 개수 내림차순 정렬, RFC 4122 v5/변형 비트 설정, `DeclaredOnly` 계층 탐색 적용 |
| C40-4 | `tools/interop-harness` (`OfflineCheck`·`Program`) | `OfflineCheck`가 `Finalizer`를 검사 대상에서 제외; `VerifyHarmonyPatch`가 타깃 해소 전 `PatchedKeys`에 사전 등록 | `Finalizer` 게이트 검사 추가 및 `RecordResolved` 내부로 `PatchedKeys` 등록 이동 |

확인 항목 (인게임): `docs/handover/next-steps.md`의 40차 항목.

## 41차 (2026-12-02): 핫패스 ConcurrentDictionary 락 경합 제거 · CustomMedia 동시성 · 원자적 상태 전환 → v1.5.12

대상: 동시성·핫패스 락 경합·IL2CPP 호출 절감 전수 감사(`OfflineMode`, `HookGuard`, `CustomSongPatches`, `CustomMedia`, `CurtainBypassPatches`, `NativeAccess`, `SafePatcher`, `ModHealth`, `PlayAssist`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 405·`[Body]` 600·`[Reflect]` 52·`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 보고 전용 0·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C41-1 | `CustomMedia` (`GetCover`·`GetClip`·`CreateAudioClip`·`LoadImage`·`SetUrl`) | `GetCover`가 디스크 읽기 전 `s_failedCovers`를 사전 기록해 동시 로딩 시 정상 커버가 실패로 오판될 수 있음; 조기 `Evict*`로 실패 시 기존 캐시 파괴; `RIFF`만 확인 | `LoadImage` 실패 직후에만 `s_failedCovers` 기록, 조기 `Evict*` 제거, `RIFF`+`WAVE` 확인, `IsBindingFailure \|\| EntryPointNotFoundException` icall 영구 전환 및 참조 비교 통일 |
| C41-2 | `OfflineMode`·`HookGuard`·`CustomSongPatches`·`CustomMedia` (`ConcurrentDictionary`) | `LogOnce`·`Fail`·`GetPatternFileName`·`TryReplace`가 이미 등록된 키에서도 `.Count`(전체 세그먼트 락)를 먼저 평가 | `!dict.ContainsKey(key)` 선검사로 중복 키의 전체 락 제거 |
| C41-3 | `OfflineMode`·`NativeAccess`·`SafePatcher`·`ModHealth`·`PlayAssist` | `volatile bool`/비원자 카운터가 멀티스레드에서 중복 쓰기·중복 로그 유발 가능; `NativeStrings.TryGetChars` 길이 상한 부재 | `Interlocked.Exchange`/`Volatile.Read` 원자 전환 통일 및 `length <= 1_000_000` 가드 추가 |
| C41-4 | `CurtainBypassPatches` (`DismissInternal`·`Leave`) | `c.gameObject` 반복 프로퍼티 조회 및 이미 비활성화된 커튼에 대한 중복 `SetActive(false)` | `gameObject` 지역 캐싱, `WasCollected` 가드, `go.activeSelf` 확인 후 비활성화 |

확인 항목 (인게임): `docs/handover/next-steps.md`의 41차 항목.

## 42차 (2026-12-02): ModConfig 공유 위반 보호 · EncodingHelper/JsonMapFile/TextSanitizer 정교화 → v1.5.13

대상: 설정·인코딩·JSON 저장소·텍스트 정규화 파이프라인 감사(`EncodingHelper`, `ModConfig`, `JsonMapFile`, `TextSanitizer`, `PureLogicTests`, `Program`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 16건, `[PureLogic]` UTF-32 BE/잠금 파일/`null` 루트 테스트 포함 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 406·`[Body]` 602·`[Reflect]` 52·`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 보고 전용 0·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C42-1 | `EncodingHelper`·`ModConfig.Load` (설정 초기화 버그) | 파일 공유 위반 등 I/O 실패 시 `ReadAllLinesSafe`가 빈 배열을 반환해 `ResetToDefaults()`로 기존 설정이 날아감 | `TryReadAllLines`로 I/O 오류 분리, 실패 시 기존 설정·스탬프 유지; `s_utf32Be` 정적 캐싱 |
| C42-2 | `ModConfig` (`OfflineUserId`·`Int`·`ColorOf`) | `0` 스팀 ID 및 `Guid.Empty` 허용; `Int`/`ColorOf`에 문화권·공백 허용(`HexNumber`) 느슨함 | `id64 > 0`/`g != Guid.Empty` 검증, `NumberStyles.Integer`/`AllowHexSpecifier` + `InvariantCulture` 통일 |
| C42-3 | `JsonMapFile` (`TryReadCore`·`LoadWithRecovery`·`Write`) | `"null"` 루트 JSON이 빈 맵 성공 처리됨; I/O 잠금 실패 시 정상 파일까지 `.corrupt` 이동 위험; 단일 파일명 `Directory.CreateDirectory` 예외 | `parsed == null` 손상 처리, `isIoError` 분리해 `.corrupt` 이동 방지, `!string.IsNullOrEmpty(dir)` 가드 |
| C42-4 | `TextSanitizer`·하네스 | 공백 전용 입력 시 원문 공백 유지; 정규식 중복 문자 클래스; 신규 엣지 케이스 테스트 부재 | 공백 전용 입력 `string.Empty` 통일, 정규식 단순화, `PureLogicTests`·`VerifyTextSanitizer`(16건) 확장 |

확인 항목 (인게임): `docs/handover/next-steps.md`의 42차 항목.

## 43차 (2026-12-02): BMS 중첩 분기 스택·1-ULP 중복 병합 · Chart/Media I/O·할당 최적화 → v1.5.14

대상: BMS 변환·차트 로딩·커스텀 곡 주입·미디어 길이 분석 감사(`BmsConverter`, `CustomCharts`, `CustomSongs`, `MediaDuration`, `PureLogicTests`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 16건, `[PureLogic]` 중첩 `#IF`/`#WAV000`/1-ULP 병합/초과 청크 WAV 테스트 포함 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 406·`[Body]` 602·`[Reflect]` 52·`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 보고 전용 0·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C43-1 | `BmsConverter` (`Parse`·`IsValidWavSlotId`·`Convert`·`InternChannel`) | 중첩 `#RANDOM`/`#IF` 내부 `#ENDIF`/`#ELSE`가 바깥 스킵 상태를 해제; `#WAV000` 슬롯 허용; 1-ULP 차이 중복 노트 미병합; 17·57·2x·6x 할당 | `randomStack`/`ifStack` 스택 추적, `IsAllZero(key)` 차단, O(5) `1e-9` 병합, `InternChannel` 확장 |
| C43-2 | `CustomCharts` (`s_*Cache`·`Process`·`Parse(Stream)`) | 대소문자 구분 캐시 키; `ChartPath` 중복 조회·빈 `bytes` 파싱; `Parse(Stream)` 단독 경로에서 `Current?.Key` 미확인 | `OrdinalIgnoreCase` 캐시, `ChartPath` 1회 캐싱·빈 데이터 가드·`CreateDirectory(DumpDir)`, `Parse(Stream)` 커스텀 키·`Mark("Parse")` 반영 |
| C43-3 | `CustomSongs` (`Inject`·`ExtendToMediaLength`) | 기반 패턴 탐색 시 모든 경로 문자열 치환; 루프 내 `baseSong.Id` 반복 IL2CPP 호출; `bgms[0]` 비객체 미방어 | `BasePatternKey` 부분 문자열 단락, `s_baseSongId` 전달, 첫 유효 `JsonObject` 탐색·`bgmPos < 0` 방어 |
| C43-4 | `MediaDuration` (`ReadWav`·`ReadOgg`·`ReadMp4`·`FindBox`) | 미사용 `ReadWav(string)` 잔존; 헤더 읽기마다 `byte[]` 힙 할당; WAV 초과 청크 조기 종료 미흡; Ogg 꼬리 탐색 64KB 제한 | `ReadFully(..., Span<byte>)` + `stackalloc`, `nextPos > len` 중단, Ogg 꼬리 역탐색 128KB 확장 |

확인 항목 (인게임): `docs/handover/next-steps.md`의 43차 항목.

## 44차 (2026-12-02): PlayOverlay 지연 폰트·창 최소화 보호 · UpdateResilience 인덱서/enum 보강 · 하네스 진단 패치 검사 → v1.5.15

대상: UI 오버레이 안정성·리플렉션 유틸리티·릴리즈 스크립트·하네스·문서 완결 감사(`PlayOverlay`, `UpdateResilience`, `release.ps1`, `Program.cs`, `README.md`, `docs/hooks.md`, `docs/chart_format.md`, `PROGRESS.md`, `AGENTS.md`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 16건, `[PureLogic]` 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 407·`[Body]` 603(훅 본문 85)·`[Diag]` 5·`[NativeField]` 2·`[BmsFind]` 8·`[Reflect]` 52·`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 보고 전용 0·`[Mark]` 4·`[Fingerprint]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C44-1 | `PlayOverlay` (`LoadRanges`·`BindKeys`·`Update`·`DestroyRoot`·`EnsureFontApplied`) | `LoadRanges` 범위 비교가 `NaN`을 통과시킴; `BindKeys` 중간 예외 시 불완전 상태 잔류; 창 최소화(0x0) 중 레이아웃 계산 및 외부 파괴 시 필드 미정리; 초기 폰트 누락 후 지연 복구 부재; 판정 라벨 문화권 의존 | `NaN` 차단 비교, 로컬 변수 구성 후 원자 교체, `s_screenW/H < 1f` 보호 및 `DestroyRoot` 전 UI 참조 초기화, `EnsureFontApplied` 지연 복구, `CultureInfo.InvariantCulture` 라벨 포맷 |
| C44-2 | `UpdateResilience` (`FindPropertyUncached`·`FindBackingUncached`·`ConvertValue`·`TryCast`·`WrapAction`) | 인덱서 프로퍼티(`Item[int]`) 오매칭 여지; `double`/`float`→enum 변환 시 `ArgumentException`; `WrapAction`에 `is null` 미통일 | `GetIndexParameters().Length == 0` 필터, `Enum.GetUnderlyingType` 경유 변환, `is null` 참조 비교 통일 |
| C44-3 | `tools/release.ps1`·`tools/interop-harness/Program.cs` | `git status --porcelain` 배열 검사 느슨함 및 `-GameRoot` 환경 변수 오염; `VerifyMethodBodies`가 `DiagnosticPatches` 수동 패치 진입점을 미검사 | `@(git status --porcelain).Count -gt 0` 및 `try/finally` 환경 복원; `DiagnosticPatches.Log*` 진입점 `[Body]` 검사 추가(훅 본문 80 → 85) |
| C44-4 | 문서 일체 (`README`, `hooks`, `chart_format`, `PROGRESS`, `AGENTS`, `next-steps`, `CHANGELOG`) | GUID `OfflineUserId`·중첩 `#RANDOM`/`#IF`·`docs/handover/` 구조·`Parse(Stream)` 커스텀 폴백·44차 하네스 실측 수치 반영 필요 | 전 문서 v1.5.15 완결 동기화 |

확인 항목 (인게임): `docs/handover/next-steps.md`의 44차 항목.

## 45차 (2026-12-05): 어셈블리 바인딩 격리·SendGameEnd 유출 차단 · BMS 분기/Ogg LOH/온라인 락 프리 · 하네스/문서 완결 → v1.5.16

대상: 전수 코드·하네스·빌드 스크립트 감사(`HookGuard`, `OfflineSession`, `UpdateResilience`, `CustomMedia`, `CustomSongs`, `CustomSongPatches`, `BmsConverter`, `MediaDuration`, `TextSanitizer`, `ModConfig`, `OfflineMode`, `SongOwnershipStore`, `PlayOverlay`, `PlayAssist`, `CurtainBypassPatches`, `SteamBypassPatches`, `AddressableKeyRedirect`, `JsonMapFile`, `Program.cs`, `ReflectCheck.cs`, `OfflineCheck.cs`, `PureLogicTests.cs`, `release.ps1`).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[TextSanitizer]` 19건, `[PureLogic]` 실패 0, `[Guarded]` 101·`[HarmonyPatch]` 72·`[PatchArgs]` 79·`[Required]` 11+8·`[Layout]` 409·`[Body]` 611(훅 본문 85)·`[Diag]` 5·`[NativeField]` 2·`[BmsFind]` 8·`[Reflect]` 52·`[GuardKey]` IsDisabled 109 / Fail 100 / Guarded 94 / 보고 전용 0·`[Mark]` 4·`[ModHelpers]` 실패 0·`[Fingerprint]` 실패 0·`[SafePatch]` 실패 0·`[Offline]` 44). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C45-1 | `HookGuard`·`OfflineSession`·`UpdateResilience`·`CurtainBypassPatches`·`SteamBypassPatches` (업데이트 내성) | `IsBindingFailure`가 `FileLoadException`/`InvalidProgramException`/어셈블리 `FileNotFoundException`과 래핑 예외를 놓침; 후속 `required: true` 승격 누락; `SendGameEnd` `IsCustom` 직후 `PatternIndexHook` 재확인 및 `ComputeAccuracy`/`ComputeMastery` null 가드 부재; `FindPropertyUncached`가 `AmbiguousMatchException` 시 베이스 탐색 중단; 미사용 패치 인자(`SetSong`·`SectionController.Initialize`·`FromHEAudioClip`) 및 `SetReactiveValue` 인덱서/생성자 예외 미보호 | 바인딩 실패 예외 확장·`Precheck` `FileNotFoundException` 격리·`required` 승격 보장, `SendGameEnd` 재확인·`CreateEndGameResponse` 격리·null 가드, `FindDeclaredProperty` 도입 및 선행 `_`/`m_*` 백킹 후보 추가, 미사용 패치 인자 제거 및 `SetReactiveValue` 보호 |
| C45-2 | `BmsConverter`·`TextSanitizer`·`CustomSongs`·`CustomSongPatches`·`CustomMedia`·`MediaDuration` (파싱/미디어 안정성) | 건너뛴 `#IF` 내 `#RANDOM`/`#ENDRANDOM` 스택 오염; 비오디오 채널(`03`~`09`)이 BGM 시작·유령 피치 노트 유발 및 3자리 WAV 시 `09` 누락; 극단 BPM `Infinity` 반환; Ogg `header_type` 예약 비트 미검사; `\u200B` 정규화 순서로 `"don\u200B'\u200Bt"` 미교정; `CustomSong` 전각 구분자·null ID·`endPosition` `Infinity` 미방어; `GetCover` `File.ReadAllBytes` 미보호·실패 커버 매 호출 stat | `randomDepth` 스택 추적·비오디오 채널 격리·`09` 2자리 고정·극단 BPM/Ogg 예약 비트 방어, `\u200B` 선행 정규화, 전각 구분자/쉼표·null ID·`endPosition` 가드, `ds is null` 가드, `GetCover` I/O `try/catch` 및 실패 1초 stat 스로틀 |
| C45-3 | `MediaDuration`·`SongOwnershipStore`·`OfflineMode`·`CustomMedia`·`PlayOverlay`·`PlayAssist`·`ModConfig`·`SteamBypassPatches` (병목/동시성) | `ReadOgg` 매 호출 128KB LOH 할당; 온라인 `SongOwnershipStore.Record` 매번 `lock`; `SteamId64` 매 호출 파싱; `GetCoverSprite` 이중 조회 및 `GetClip` 락 안 `MediaSlot` I/O; `PlayOverlay.FindFont` 쿨다운 중 IL2CPP 호출 및 `RegisterHit` NaN/폰트 재확인/2048px 상한 부재; `s_warned`·`PlayAssist.s_overriding`·`Offline.Initialized` 비원자성; `Application.Quit` 로그 스팸 가능 | `ArrayPool<byte>.Shared` 적용, 락 프리 빠른 경로 및 원자 전환(`Interlocked`/`Volatile`) 통일, `Init()` 1회 `SteamId64` 파싱, `GetCoverSprite` 1회 조회·`GetClip` 락 밖 경로 조회, `Environment.TickCount64` 쿨다운 단락·NaN/상한 방어, `ConcurrentDictionary`·`WarnThrottled` 적용 |
| C45-4 | `tools/interop-harness` (`Program`, `ReflectCheck`, `OfflineCheck`, `PureLogicTests`) | `[PatchArgs]` 반환 타입/`Prefix` `__result` `ref`/`__state` 타입 미검사; `[Diag]` 핸들러 미검사; `[NativeField]` 모드 전체 개수 미대조; `[GuardKey]` 보고 전용 0종 미강제; `HookGuard`/`UpdateResilience` 단위 테스트 및 45차 회귀 테스트 부재 | 반환/`ref`/`__state`/`[Diag]`/`[NativeField]` 검사 보강, `[GuardKey]` 보고 전용 0종 실패 강제, `[ModHelpers]` 단위 검증 및 비오디오 채널/극단 BPM/Ogg 예약 비트 회귀 테스트 추가 |
| C45-5 | `tools/release.ps1`·`.gitignore`·문서 일체 | 검증 실행 시 빈 `dist/` 생성 및 로컬 태그/임시 노트 정리 부재; `.gitignore` LF 혼재; `README`/`hooks`/45차 감사·하네스 수치 동기화 필요 | `dist/` 생성을 `-Publish` 뒤로 이동 및 로컬 태그 검사·임시 파일 정리, CRLF 통일, 전 문서 v1.5.16 동기화 |

확인 항목 (인게임): `docs/handover/next-steps.md`의 45차 항목.

## 46차 (2026-12-09): 세션·판정 패치 정독 — custom 카테고리 기증 세트 재시도 · P.A.T.C.H. null 가드 → v1.5.17

대상: `OfflineSession`(443줄)·`CustomSongPatches`(448줄) 전수 정독 (10회 연속 감사의 1회차, 회차마다 파일 묶음을 나눠 정독).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Layout]` 416·`[Body]` 611·`[GuardKey]` 보고 전용 0 포함 전 항목 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C46-1 | `SongCategoryResourceCollection_GetDataSet_Patch` | 카테고리 UI가 `all` 리소스보다 먼저 그려지면 기증 세트 없이 만든 세트(배경·색 없음)를 `s_dataSet`에 영구 캐시 → custom 라벨이 실행 내내 빈 판 | `s_lastCreateHadDonor`로 기증 여부를 기록, 없었으면 2초 간격 최대 5회 재생성 (실패하면 이전 세트 유지) |
| C46-2 | `OfflineSession.ComputeMastery` | `patternInfo`가 null이면 `MasteryV2Formula.CalcFromPatternInfo`가 NRE → 비바인딩 예외라 결과마다 경고 | null이면 0 |
| C46-3 | `SongInfo_IsNewSongMarkTarget_Patch` | 키 `"EncryptedBool"` 문자열 리터럴 2곳 (규칙 6: 키는 const 한 곳) | `const string Hook` |

확인만 하고 고치지 않은 것:
- `SendGameEnd`에서 커스텀 곡인데 훅 자체가 꺼진 경우 `__result`를 기본값(`default(UniTask)`)으로 두고 원본을 막는다. 결과 화면이 비정상일 수 있지만 커스텀 점수를 서버로 보내지 않는 것이 우선이라 유지.
- `PatternPlayer.DetermineRunning` 보류 플래그는 메인·입력 두 스레드가 동시에 세우고 지울 수 있으나, 실제 종료 신호를 지워도 다음 호출(`CurrentTime >= EndAt`)에서 게임이 다시 세우므로 자가 회복된다.

## 47차 (2026-12-09): `CustomSongs` 정독 — 곡 목록 중복 주입 방지 · 깨진 차트 폴백 → v1.5.18

대상: `CustomSongs.cs`(1041줄) 전수 정독 (10회 연속 감사의 2회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Guarded]` 102·`[Layout]` 417·`[Body]` 614·`[GuardKey]` 보고 전용 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C47-1 | `Inject` | "이미 주입됨" 판정이 패턴 목록만 본다. 패턴 목록만 재구성되면 곡 목록(`SongInfoCollection`)에 같은 커스텀 `SongInfo`가 다시 추가됨 | 주입 때 1회 곡 목록의 `hwa_` ID를 모아(`ReadExistingCustomIds`, `[Guarded]`) 있으면 `SongInfo` 추가 생략 |
| C47-2 | `PrepareChart(byte[]…)` | custom JSON 파싱 실패 시 깨진 바이트를 그대로 반환 → 게임 `PatternParser`가 로딩 중 예외 | 기반 차트의 `MakeFirstNoteChart` 템플릿으로 대체 (템플릿도 실패하면 기반 차트) |
| C47-3 | `Scan` | `.git` 등 숨김 폴더가 빈 곡으로 등록돼 번호·목록을 차지 | `.`으로 시작하는 폴더 제외 |
| C47-4 | `CustomSong.Load` | 난이도 10개 초과분이 경고 없이 누락 | 제외 목록과 함께 경고 |

확인만 하고 고치지 않은 것: `MediaSlot`의 5초 TTL은 여러 스레드가 동시에 만료를 보면 디스크 조회가 중복될 수 있으나 `File.Exists` 수 회라 무시.

## 48차 (2026-12-09): `BmsConverter` 정독 — 2P 채널 폴백 · PLAYLEVEL 표기 → v1.5.19

대상: `BmsConverter.cs`(730줄) 전수 정독 (10회 연속 감사의 3회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 2종 포함 실패 0, `[Layout]` 418). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C48-1 | `Convert` 레인 자동 선택 | 기본 순서가 1P 채널뿐이라 2P 쪽에만 찍은 차트는 모든 노트가 "무시한 오브젝트"로 빠짐 (노트 0개) | 1P 레인이 0개일 때만 2P 순서로 폴백 + 경고 |
| C48-2 | `TryPlayLevel` | 정수·실수 표기만 인정 → `12+`·`Lv.7`·`★5`가 레벨 1 | 첫 숫자 덩어리(최대 6자리, 앞이 `-`면 거부)를 1~99로 |

확인만 하고 고치지 않은 것:
- 헤더만 읽을 때(`ParseHeader`)도 파일 전체를 읽는다. BMS는 헤더가 데이터 뒤에 와도 유효하므로 조기 종료하지 않는다.
- `info.txt`의 알 수 없는 키도 `TryPlayLevel`로 레벨 후보가 되지만, 난이도 이름과 같은 키만 쓰이므로 영향 없음.
- 하네스 소스 편집 시 셸 heredoc 안의 `'\n'`이 실제 줄바꿈으로 바뀌어 CS1010이 났다 (스크립트 파일로 우회).

## 49차 (2026-12-09): `PlayOverlay` 정독 — 포커스 상실 시 키뷰어 고착 · 입력 스레드 IL2CPP 호출 제거 → v1.5.20

대상: `PlayOverlay.cs`(888줄) 전수 정독 (10회 연속 감사의 4회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Layout]` 420·`[Body]` 615). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C49-1 | 키뷰어 누름 상태 | 포커스를 잃으면 뗌 입력이 오지 않아 칸이 눌린 채 고착 | `CheckFocus`: `RecheckFrames`(30)마다 `Application.isFocused`를 읽어 잃는 순간 `s_pressed` 전부 해제 |
| C49-2 | `ProcessInputEvent` Prefix (입력 스레드) | 키 이벤트마다 `player.LineMode` runtime invoke | `s_boundPlayer`(포인터) 일치 시 생략, `Reset`에서 비움 |

확인만 하고 고치지 않은 것:
- 판정 틱 만료는 `Time.time` 기준이라 일시정지 중에는 틱이 사라지지 않는다 (일시정지 화면에서 마지막 판정을 볼 수 있어 유지).
- `OverlayScale`을 자주 바꾸면 모양 스프라이트 캐시가 최대 128개까지 쌓인다 (초과 시 일괄 파기, 기존 동작).

## 50차 (2026-12-09): `CustomMedia`·`MediaDuration` 정독 — 조각 MP4 길이 · byteRate 0 WAV → v1.5.21

대상: `CustomMedia.cs`(595줄)·`MediaDuration.cs`(251줄) 전수 정독 (10회 연속 감사의 5회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic]` 신규 2건 포함 실패 0, `[Body]` 616). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C50-1 | `MediaDuration.ReadMp4` | 조각 MP4는 `mvhd.duration`이 0 또는 미정(전부 1) → null → endPosition 연장 실패 | `ReadMehdDuration`: `moov/mvex/mehd`의 fragment_duration을 같은 timescale로 사용 |
| C50-2 | `MediaDuration.ReadWav` | byteRate 0인 WAV → 길이 null | sampleRate × blockAlign 폴백 |

확인만 하고 고치지 않은 것:
- `SoundData.FromHEAudioClip` Prefix는 커스텀 곡 선택 중 효과음마다 `audioClip.name`(IL2CPP 문자열)을 읽는다. 클립 포인터로 캐시하면 Addressables 해제 후 포인터 재사용 시 오판할 수 있어 유지.
- 커버는 원본 해상도 그대로 텍스처로 올린다 (24개 LRU). 4K 커버를 많이 쓰면 VRAM이 커지지만 축소 경로(GPU 복사)는 인터롭 위험이 커 보류.
- `VideoPlayer.url`에 `#`·`%`가 든 경로를 넘길 때의 동작은 실기 미확인.

## 51차 (2026-12-09): 오프라인 계열 정독 — 반복 오류로 인한 종료 영구 차단 해소 → v1.5.22

대상: `OfflineMode.cs`(210줄)·`SongOwnershipStore.cs`(79줄)·`SteamBypassPatches.cs`(1146줄)·`CurtainBypassPatches.cs`(277줄) 정독 (10회 연속 감사의 6회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Offline]` 44개 게이트 포함 실패 0). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C51-1 | `Offline.ShouldBlockQuit` | `APIServerError`·`ShowErrorForCode` 등 비치명 오류 우회도 `NoteBlockedError`로 15초 창을 갱신 → 오프라인 선곡 화면처럼 API 실패가 주기적이면 메뉴 종료가 계속 막힘 | 차단된 Quit 시각을 기억해 1.5~15초 안의 재요청은 허용 (게임의 오류 종료는 한 번 호출, 사용자는 다시 누름) |

확인만 하고 고치지 않은 것:
- 어떤 오류 팝업이 실제로 종료로 이어지는지는 ISIL로 확인하려 했으나 이 게임의 ISIL 덤프가 없다 (`ModdingSupportTool dump-isil` 미실행). 그래서 `NoteBlockedError` 호출 대상을 줄이는 대신 재요청 허용으로 해결.
- `StoryManager.IsStoryRead`는 오프라인에서 모든 스토리를 읽음으로 답한다 (프롤로그 스킵 설계, 기존 동작).
- 커튼 정리·`SongOwnershipStore`는 문제 없음.

## 52차 (2026-12-09): `ModConfig`·`EncodingHelper`·`TextSanitizer` 정독 — 설정 줄 끝 주석 · 전각 구분자 → v1.5.23

대상: `ModConfig.cs`(341줄)·`EncodingHelper.cs`(231줄)·`TextSanitizer.cs`(105줄) 전수 정독 (10회 연속 감사의 7회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C52-1 | `ModConfig.Load` | `키=값 # 설명` 형식이 값 해석 실패 → 기본값 | `StripInlineComment`: 공백/탭 뒤의 `#`·`//`부터 제거 |
| C52-2 | `ModConfig.Load` | 구분자가 `=`뿐 → `AutoPlay＝1` 무시 | `=`·`＝` 둘 다 |
| C52-3 | `OfflineNickname` | 특수 공백·따옴표 미정규화 | `TextSanitizer.Sanitize` 후 32자 제한 |

확인만 하고 고치지 않은 것:
- `StripInlineComment`는 하네스 단위 테스트를 넣지 않았다: `ModConfig` 정적 초기화가 Unity `Color` 생성자(IL2CPP)를 불러 하네스(순수 .NET)에서 타입 초기화가 실패한다.
- `EncodingHelper`: 깨진 바이트 한 개로 후보에서 빠지는 엄격 채점, 전부 무효면 CP949 — 기존 설계 유지. `TextSanitizer`: 문제 없음.
- 셸 heredoc이 `'\t'`를 실제 탭으로 바꿔 넣는 일이 다시 있었다 (48차의 `'\n'`과 같은 원인, 스크립트 파일로 우회).

## 53차 (2026-12-09): 인프라 계층 정독 — 저장 폴백 경고 반복 제거 → v1.5.24

대상: `HookGuard`(133줄)·`UpdateResilience`(256줄)·`NativeAccess`(145줄)·`InteropNames`(250줄)·`SafePatcher`(53줄)·`ModHealth`(209줄)·`JsonMapFile`(120줄)·`Core`(57줄) 정독 (10회 연속 감사의 8회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C53-1 | `JsonMapFile.Write` 폴백 | File.Replace 불가 볼륨에서 저장마다 같은 경고 (소유 기록은 변경 3초 뒤마다 저장) | `s_replaceWarned`(쓰기 락 안)로 경로마다 1회 |

확인만 하고 고치지 않은 것 (이 계층은 45차까지의 감사로 대부분 다듬어져 이번에 찾은 실결함은 1건뿐):
- `NativeField`는 클래스 하나만 캐시한다. 서로 다른 클래스의 객체가 번갈아 오면 매번 필드를 다시 찾지만, 대상(`SongInfo`·`PatternInfo`)에 파생 클래스가 없어 실제로는 일어나지 않는다.
- `HookGuard`의 비바인딩 예외 경고 키에 메시지가 들어가 최대 512종까지 남을 수 있다 (상한 있음, 유지).
- `ModHealth.LogBuildId`는 `GameRoot\..\..\appmanifest_3430470.acf`만 본다. 복사본 환경은 `GameAssembly.dll` 크기 지문이 보완한다.

## 54차 (2026-12-09): `CustomCharts`·`AddressableKeyRedirect`·`PlayAssist`·`DiagnosticPatches` 정독 — 난이도별 차트 캐시 → v1.5.25

대상: `CustomCharts.cs`(393줄)·`AddressableKeyRedirect.cs`(182줄)·`PlayAssist.cs`(277줄)·`DiagnosticPatches.cs`(85줄) 정독 (10회 연속 감사의 9회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C54-1 | `CustomCharts.Process` 캐시 | 키가 파일 경로뿐. `FindFor`의 "첫 BMS" 폴백·`chart.json` 공용 파일을 여러 난이도가 공유하면 기반 차트(난이도별 기반 패턴)가 다른데도 첫 결과를 재사용 | `CacheKey(path, chart)` = 경로 + `GameDifficulty` |

확인만 하고 고치지 않은 것:
- `IResourceLocator.Locate` Prefix는 커스텀 키마다 `FindIdIn`·`Replace`·`ManagedStringToIl2Cpp`를 새로 한다. 곡 시작당 수십 건이라 캐시 이득이 작고, IL2CPP 문자열 포인터는 GC 루트 없이 캐시할 수 없어 유지.
- `PlayAssist`: 판정바는 올 퍼펙트 강제 전 원래 판정을 표시한다 (의도). 오토 플레이 복원·저장 경로는 문제 없음.
- `DiagnosticPatches`: 문제 없음.

## 55차 (2026-12-09): 하네스·릴리즈 스크립트·문서 정독 — 배포 직후 에셋 검증 · 10회 연속 감사 정리 → v1.5.26

대상: `tools/release.ps1`(98줄), `tools/interop-harness`(4파일 2527줄), `AGENTS.md`·`docs/handover/*`·`PROGRESS.md`·`CHANGELOG.md` (10회 연속 감사의 10회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0, `release.ps1` PowerShell 구문 분석 오류 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C55-1 | `release.ps1 -Publish` | `gh release create` 성공 후 에셋을 확인하지 않음 (지금까지는 별도 수동 확인) | `gh release view --json assets`로 에셋 존재·크기 대조, 다르면 실패 |
| C55-2 | `docs/handover/next-steps.md` | 51차에서 ISIL 덤프가 없어 보류한 조사가 기록되지 않음 | 덤프 명령과 확인할 메서드를 다음 단계에 기록 |

### 46~55차 요약
| 회차 | 버전 | 핵심 |
|---|---|---|
| 46 | 1.5.17 | custom 카테고리 기증 세트 재시도, P.A.T.C.H. null 가드 |
| 47 | 1.5.18 | 커스텀 SongInfo 중복 주입 방지, 깨진 차트 → 첫 노트 템플릿 |
| 48 | 1.5.19 | BMS 2P 채널 폴백, PLAYLEVEL `12+`·`Lv.7` |
| 49 | 1.5.20 | 키뷰어 포커스 상실 고착, 입력 스레드 `LineMode` 호출 제거 |
| 50 | 1.5.21 | 조각 MP4(mehd)·byteRate 0 WAV 길이 |
| 51 | 1.5.22 | 오프라인 메뉴 종료 영구 차단 → 재요청 허용 |
| 52 | 1.5.23 | config 줄 끝 주석·전각 `＝` |
| 53 | 1.5.24 | 저장 폴백 경고 반복 제거 |
| 54 | 1.5.25 | 차트 변환 캐시 키에 난이도 |
| 55 | 1.5.26 | 배포 직후 에셋 검증 |

45차까지의 감사로 인프라 계층(53차)은 실결함이 1건뿐이었다. 남은 위험은 대부분 인게임 실기 확인 항목이다 (`next-steps.md` 46~54차).

## 56차 (2026-12-10): `CustomSongs` 정독 — `info.txt` 키의 특수 공백 → v1.5.27

대상: `CustomSongs.cs`(1088줄) 전수 정독 (56~65차 10회 연속 감사의 1회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C56-1 | `CustomSong.Load` 키 정규화 | `Replace(" ", "")`만 해서 탭·전각 공백·NBSP·ZWSP가 낀 키(`곡　제목`)가 어느 `case`에도 안 맞아 값이 경고 없이 버려짐 (IME로 쓴 중국어·일본어 info.txt에서 흔함) | `TextSanitizer.NormalizeKey`(하네스가 링크하는 순수 파일로 둠): `char.IsWhiteSpace`·U+200B·U+FEFF 제거 + 소문자 |
| C56-2 | 하네스 | 회차별 순수 로직 회귀를 넣을 곳이 테스트마다 흩어져 있음 | `PureLogicTests.TestAuditRegressions` 신설 (이후 회차가 여기에 쌓는다) |

확인만 하고 고치지 않은 것:
- `info.txt` 값의 줄 끝 주석(`bpm = 180 # 메인`)은 떼지 않는다: 제목·아티스트에 `#`이 정상적으로 들어갈 수 있어(`Song #2`) `config.txt`(52차)와 같은 규칙을 적용하면 제목이 잘린다.
- `CustomSong.Load`·`Scan` 로그가 난이도마다 `BmsConverter.FindFor`(폴더 열거)를 두 번 부른다. 시작 시 1회뿐이라 유지.
- `Inject`의 "이미 주입" 확인은 첫 차트 번호 하나만 본다. 첫 곡이 지워진 경우는 `Scan`이 시작 시 1회뿐이라 실행 중에는 생기지 않는다.
- 셸 heredoc이 `\t`·`​`를 실제 문자로 바꿔 넣는 문제가 또 있었다 (48·52차와 같은 원인). 이스케이프가 든 코드는 파일로 쓴 스크립트로 넣는다.

## 57차 (2026-12-10): `ModConfig`·`CustomSongPatches` 정독 — 설정 키 공백 · 전각 공백 주석 · 카테고리 로그 반복 → v1.5.28

대상: `ModConfig.cs`(359줄)·`CustomSongPatches.cs`(478줄) 정독 (56~65차 10회 연속 감사의 2회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C57-1 | `ModConfig.Apply` | `key.ToLowerInvariant()`만 해서 `Auto Play`·`OfflineMode　`(키 안·끝의 전각 공백은 `Trim`이 지우지만 키 안 공백은 남음)가 알 수 없는 키로 무시 | `TextSanitizer.NormalizeKey`(56차)로 비교, 경고 문구는 원래 키 |
| C57-2 | `StripInlineComment` | 주석 앞 공백으로 `' '`·`'\t'`만 인정 → IME 전각 공백 뒤 `#`은 값의 일부 | `char.IsWhiteSpace`. 함수를 `TextSanitizer`로 옮겨 하네스 테스트 7건 (52차 미검증 해소) |
| C57-3 | `CategoryCacheFactory_CreateAll_Patch.AddCategory` | `CreateAll`이 선곡 화면 진입마다 새 목록을 만들어 추가 로그 + 카테고리 목록(캐시마다 `GetType().Name`·`SongCategoryKey` 게터)이 진입마다 반복 | 실행당 첫 회 + `DiagnosticLogs=1`일 때만 |

확인만 하고 고치지 않은 것:
- `DetermineRunning` 보류: 길이를 못 읽으면(0) `EndAt`이 음수라 보류하지 않는다 — 1노트 템플릿 곡이 일찍 끝날 수는 있지만 곡이 멈추지 않는 안전한 방향이라 유지.
- `GetDataSet` 기증 세트 재시도(46차)·`IsLock`/`IsNewSongMarkTarget` 공유 키 `EncryptedBool`: 문제 없음.

## 58차 (2026-12-10): `BmsConverter` 정독 — 비오디오 채널 값의 #WAV 오해석 → v1.5.29

대상: `BmsConverter.cs`(755줄) 전수 정독 (56~65차 10회 연속 감사의 3회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (회귀 테스트: 채널 판정 20건 + BGA 레이어2·지뢰가 섞인 BMS 변환 1건). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C58-1 | `IsNonAudioChannel` | 03·04·06·07·08·09만 비오디오로 보고 `0A`(BGA 레이어2)·`0B~0E`(불투명도)·`D1~E9`(지뢰, 값 = 대미지)·`SC` 등은 #WAV 번호로 해석 → BGM 시작 판정(`isMusic`)·피치 노트(`Role.Pitch`는 레인 무관 추가)가 오염 | 오디오 채널 = `01` 또는 첫 글자 `1~6` (1x·2x 노트, 3x·4x 투명, 5x·6x LN)만, 나머지는 전부 비오디오 |

확인만 하고 고치지 않은 것:
- 헤더 구분자는 반각 공백·탭뿐이다(`#TITLE　곡명`은 무시). BMS 사양상 구분자가 반각 공백이고, 전각 공백을 넣으면 `#TITLE曲` 같은 붙여 쓴 헤더와 구별할 수 없어 유지.
- `#EXBPMxx`(LR2 확장)는 읽지 않는다. 쓰는 차트가 드물고 같은 값이 보통 `#BPMxx`로도 들어 있다.
- 투명 노트(3x·4x)는 레인에 없으므로 `무시한 오브젝트`로 센다 (의도).

## 59차 (2026-12-10): `CustomMedia`·`MediaDuration` 정독 — 커버 읽기 실패 반복 → v1.5.30

대상: `CustomMedia.cs`(595줄)·`MediaDuration.cs`(285줄) 정독 (56~65차 10회 연속 감사의 4회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C59-1 | `CustomMedia.GetCover` | `File.ReadAllBytes` 실패는 `s_failedCovers`에 기록되지 않아(디코드 실패만 기록) `GetCoverSprite` 호출마다 stat + 전체 읽기 + 경고 — 잠긴 커버 하나로 선곡 화면 프레임마다 디스크 I/O·로그 폭주 | 실패 목록에 `ReadFailedStamp(0,-2)`로 기록 → 기존 1초 스로틀 적용, 스탬프가 실제 파일과 다르므로 1초 뒤 재시도(잠금 해제 시 복구). 경고는 경로당 첫 실패 1회 |

확인만 하고 고치지 않은 것:
- `MediaDuration`: Opus(`OpusHead`) Ogg는 길이를 못 읽고 "Ogg Vorbis/WAV만 지원" 경고가 나온다. 게임 `HEAudio`가 Opus를 재생하는지 확인하지 못해(이 환경에 `ilspycmd` 없음) 길이만 읽도록 넓히지 않았다 — 재생이 안 되는 형식을 지원하는 것처럼 보이게 하지 않기 위해.
- 연쇄(chained) Ogg는 마지막 페이지 일련번호가 첫 스트림과 달라 길이를 못 읽는다 (드묾, 경고로 드러남).
- `GetClip` 읽기 실패도 반복 경고가 날 수 있지만, 기반 곡 ID가 든 클립 이름일 때만(미리듣기·곡 시작) 불려 빈도가 낮아 유지.

## 60차 (2026-12-10): `PlayOverlay` 정독 — 폰트 탐색 백오프 · 0.0ms 표시 → v1.5.31

대상: `PlayOverlay.cs`(915줄) 전수 정독 (56~65차 10회 연속 감사의 5회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C60-1 | `FindFont` | 폰트를 못 찾으면 3초 고정 쿨다운으로 `FindObjectOfType<LocalizeTMPFont>`·`FindObjectOfType<TextMeshProUGUI>`(씬 전체 순회)를 플레이 내내 반복 → 주기적 프레임 끊김 | 실패마다 간격 2배(3s → 6 → 12 → … 최대 60s), 찾으면 3s로 초기화 |
| C60-2 | 판정 라벨 | 표시값 0.0ms를 `displayMs >= 0`으로 FAST·`+` 처리 | `> 0` FAST, `< 0` SLOW, 0이면 `JUST`(부호 없음) |

확인만 하고 고치지 않은 것:
- 키뷰어 색은 칸 상태가 바뀔 때만 다시 칠하므로 플레이 도중 설정을 바꾸면 다음 누름부터 반영된다. 설정은 곡 시작마다 다시 읽고 `Reset`이 그리기 캐시를 비우므로 실사용 문제 없음.
- `ClearShapeSpritesIfFull`이 쓰고 있는 스프라이트를 파괴할 수 있지만 같은 함수가 `s_barLayoutValid=false`로 다음 프레임에 다시 배정한다 (1프레임 사각 표시, 128종 초과 때만).
- 17·21·44·49차 규칙(매 프레임 IL2CPP 호출 금지, 120프레임 연속 오류 차단, 포커스 상실 해제)은 그대로 지켜지고 있다.

## 61차 (2026-12-10): `SteamBypassPatches` 정독 — 프롤로그 스킵 실패 시 무한 대기 → v1.5.32

대상: `SteamBypassPatches.cs`(1146줄) 정독 (56~65차 10회 연속 감사의 6회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Offline]` 44개·`[GuardKey]` 정합). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C61-1 | `TitleDirector_LoadPrologueScene_Patch` | `LoadNextScene("MainMenu")`가 실패하거나 키가 꺼져도 원본을 건너뛰고 `UniTask.CompletedTask` 반환 → 아무 씬도 로드되지 않아 타이틀에서 영구 정지 (오프라인 보존 원칙 "단순 완료 반환 금지 = 무한 대기 방어" 위반) | `TryLoadNextScene`이 bool을 돌려주고, 전환을 요청했을 때만 원본 생략. 실패 시 `LogOnce` 후 원본(프롤로그) 실행 |

확인만 하고 고치지 않은 것:
- `StorySequenceDirector.AskTutorialAndProceed`도 완료만 돌려준다. 이름상 "묻고 진행"이지만 28차 실기에서 오프라인 기동이 확인됐고, 덤프에 본문이 없어 "진행"이 이 메서드 안에 있는지 정적으로 확인할 수 없다 → ISIL 덤프 확보 후 확인 (`next-steps` 55차 항목과 함께).
- `LoginSurface.CreateOutcome` 리플렉션 폴백이 모두 실패하면 `Success(null)`을 돌려준다. 직접 경로(`new LoginOutcome(true, 닉네임, true)`)가 하네스 `[Guarded]`로 검증되고, 폴백까지 깨지는 경우는 업데이트 후 재빌드 단계에서 드러난다.
- `IsStoryRead`는 모든 스토리를 읽음으로 돌려준다(오프라인 전용, 서버 진행도 없음) — 기존 설계 유지.

## 62차 (2026-12-10): 오프라인 계열 정독 — 잠긴 기록 파일 덮어쓰기(데이터 유실) → v1.5.33

대상: `OfflineSession.cs`(444줄)·`OfflineMode.cs`(228줄)·`CurtainBypassPatches.cs`(277줄)·`SongOwnershipStore.cs`(79줄)·`JsonMapFile.cs`(126줄) 정독 (56~65차 10회 연속 감사의 7회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (회귀: 배타 잠금 파일 → `Unreadable`·`.corrupt` 미생성, `MergeMissing` 우선순위). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C62-1 | `JsonMapFile.LoadWithRecovery` | 잠김(I/O 오류)+`.bak` 없음이 손상과 같은 `Reset`으로 보고돼 호출부가 구분 불가 | `LoadResult.Unreadable` 추가 (잠김이면 `.corrupt` 이동도 안 함 — 기존 동작) |
| C62-2 | `SongOwnership.Load/Tick/Flush` | 시작 때 잠긴 소유 기록을 빈 저장소로 시작 → 온라인 판정 몇 개가 기록되면 3초 뒤 `Flush`가 파일 전체를 그 일부로 덮어씀 = 이전 소유 기록 유실 → 오프라인에서 보유 곡이 잠김 | `Unreadable`이면 `s_pendingMerge`: `Tick`이 5초마다 `TryRead` → `SongOwnershipStore.MergeMissing`(이번 실행 기록 우선, 빈 판정만 채움). 합치기 전에는 `Flush`가 쓰지 않음 |
| C62-3 | `CustomSongs.Scan` | `song_ids.json` 잠김 시 빈 맵으로 번호를 새로 매겨 저장 → 기존 `hwa_NNN`·PatternIndex가 바뀜 | `Unreadable`이면 이번 실행만 임시 번호, 저장 생략 + 경고 |

확인만 하고 고치지 않은 것:
- `OfflineSession.SendGameEnd`: 훅 키가 꺼진 상태의 커스텀 곡은 `__result` 기본값(완료된 null 결과)으로 원본을 막는다 — "커스텀 곡은 어떤 경우에도 서버로 보내지 않는다"는 45차 설계 우선.
- `CurtainBypassManager`: 20차 스캔 생략·1초 스로틀 정상, `SectionController.Initialize` 방어 정상.
- `Offline.ShouldBlockQuit`(51차 재요청 허용)·`WarnThrottled`: 문제 없음.

## 63차 (2026-12-10): 인프라 계층 재점검 — 프레임 루프 예외 격리 · 락 안 디스크 확인 → v1.5.34

대상: `Core.cs`·`ModHealth.cs`(209줄)·`UpdateResilience.cs`(256줄)·`HookGuard.cs`(133줄)·`AddressableKeyRedirect.cs`(182줄) 정독, `docs/hooks.md`와 `[HarmonyPatch]` 타깃 69종 기재 대조 (56~65차 10회 연속 감사의 8회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[Mark]` 4종 대조 유지). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C63-1 | `Core.OnUpdate` | `SongOwnership.Tick`이 격리되지 않아 예상 밖 예외면 MelonLoader가 프레임마다 오류 기록(로그 폭주·프레임 비용) | 단계별 try, 실패 시 5초 쉬고 재시도, 경고 3회까지 |
| C63-2 | `ModHealth.ReportPlay` | `song.MusicPath`/`VideoPath`(캐시 만료 시 최대 12회 `File.Exists`)를 `s_lock` 안에서 호출 → `Mark`(오디오·로딩 스레드)가 대기 | 락 안에서는 `s_fired` 4종만 읽고 경로 확인은 락 밖 |

확인만 하고 고치지 않은 것:
- `docs/hooks.md`: 코드의 `[HarmonyPatch]` 타깃 69종(중복 제거)이 모두 기재돼 있다.
- `UpdateResilience`: 필드 → 프로퍼티 순 탐색(11차)·캐시(못 찾은 결과 포함)·enum/IConvertible 변환 정상.
- `AddressableKeyRedirect.Prefix`: 비커스텀 키는 클래스 포인터 비교 + 네이티브 접두사 검사로 할당 없이 끝난다 (54차 판단 유지).

## 64차 (2026-12-10): 텍스트 입력 계층 재점검 — 인코딩 감지 마지막 폴백 → v1.5.35

대상: `CustomCharts.cs`(차트 교체·BMS 변환·캐시)·`EncodingHelper.cs`(231줄) 정독 (56~65차 10회 연속 감사의 9회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0 (`[PureLogic] 실패 0건`, Latin-1 폴백·CP949 회귀 테스트 추가). **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C64-1 | `EncodingHelper.DetectCodePage` | 949/932/936/950이 모두 불가능(예: `0xE9` 뒤 ASCII)해도 초기값 949를 돌려줘 서유럽 문자가 깨짐 | 모든 후보가 불가능하면 Windows-1252(`Latin1CodePage`) |

확인만 하고 고치지 않은 것:
- `CustomCharts`: BMS 변환 실패 시 JSON 폴백, `HasCustomChartFiles` 5초 TTL, 원본 바이트 캐시 — 이상 없음.
- `EncodingHelper`: UTF-32 BOM을 UTF-16 LE보다 먼저 검사, 엄격 UTF-8 검증(과장 인코딩 거부) 유지.

## 65차 (2026-12-10): 하네스·릴리즈 스크립트·문서 재점검 — 릴리즈 노트 BOM · 10회 연속 감사 정리 → v1.5.36

대상: `tools/release.ps1`·`tools/interop-harness`(`PureLogicTests.TestAuditRegressions` 56~64차 회귀 포함)·`AGENTS.md`·`docs/handover/*` (56~65차 10회 연속 감사의 10회차).
검증: Release 빌드 경고·오류 0건, 하네스 종료 코드 0, 배포 직후 에셋 크기 대조. **인게임 실기는 이 빌드로 미확인.**

| # | 위치 | 문제 | 수정 |
|---|---|---|---|
| C65-1 | `release.ps1` 릴리즈 노트 | PS 5.1 `Set-Content -Encoding utf8`이 BOM을 붙여 GitHub 릴리즈 본문이 U+FEFF로 시작 (`gh release view v1.5.35 --json body`에서 `EF BB BF` 확인) | `[IO.File]::WriteAllText` + `UTF8Encoding($false)` |

확인만 하고 고치지 않은 것:
- 이미 게시된 v1.5.27~v1.5.35 릴리즈 본문의 BOM은 그대로 둔다 (표시에는 영향 없음, 공개 릴리즈 수정은 사용자 확인 사항).
- 64차 커밋 제목에 "64차 감사 —"가 두 번 들어갔다 (푸시된 이력이라 고쳐 쓰지 않음).
- `release.ps1` 스크립트 파일 자체의 BOM은 PS 5.1이 한국어 문자열을 읽는 데 필요하므로 유지.

### 56~65차 요약
| 회차 | 버전 | 핵심 |
|---|---|---|
| 56 | 1.5.27 | info.txt 키의 특수 공백(전각·NBSP·ZWSP) 정규화 |
| 57 | 1.5.28 | 설정 키 공백·전각 공백 주석, 카테고리 로그 반복 |
| 58 | 1.5.29 | BMS 비오디오 채널(BGA 레이어·지뢰 등) #WAV 오해석 |
| 59 | 1.5.30 | 커버 읽기 실패 반복(스로틀·경고 1회) |
| 60 | 1.5.31 | 오버레이 폰트 탐색 지수 백오프, 0.0ms `(JUST)` |
| 61 | 1.5.32 | 프롤로그 스킵 실패 시 무한 대기 → 원본 실행 |
| 62 | 1.5.33 | 잠긴 소유 기록·곡 번호 파일 덮어쓰기(데이터 유실) 방지 |
| 63 | 1.5.34 | 프레임 루프 예외 격리, 락 안 디스크 확인 제거 |
| 64 | 1.5.35 | 인코딩 감지 마지막 폴백 Windows-1252 |
| 65 | 1.5.36 | 릴리즈 노트 BOM 제거 |

56~65차는 모두 오프라인 빌드·하네스로만 검증했다. 남은 위험은 인게임 실기 확인 항목이다 (`next-steps.md` 56~64차 줄).

---

## 66차 (2026-12-10): 스프라이트 생성 메시 최적화 (`SpriteMeshType.FullRect`) → v1.5.37

대상: `CustomMedia.cs`·`PlayOverlay.cs`.

- **수정:** `CustomMedia.GetCoverSprite`와 `PlayOverlay.GetShapeSprite`의 `Sprite.Create`에 `SpriteMeshType.FullRect`를 명시하여 `Tight` 알파 윤곽 메시 계산으로 인한 메인 스레드 CPU 부하를 제거.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 67차 (2026-12-10): BMS 레인 선택 LINQ·중복 리스트 할당 제거 → v1.5.38

대상: `BmsConverter.cs`.

- **수정:** `BmsConverter.Convert`의 레인 채널 선별(`laneChannels`, `DefaultChannelOrder`, `DefaultChannelOrder2P`)에서 LINQ `Where`/`Select`/`Distinct`/`Take`/`ToList` 체인을 제거하고 `HashSet` + `CollectMatchedChannels` + `RemoveRange`로 단일 패스화.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 68차 (2026-12-10): `CustomSongs` 스캔·난이도 배정 LINQ 제거 → v1.5.39

대상: `CustomSongs.cs`.

- **수정:** `Scan`의 폴더 필터·정렬 및 난이도 매칭(`validDifficulties`·`unmatched`)에서 LINQ(`Where`/`OrderBy`/`FirstOrDefault`/`ToList`)를 직접 루프와 `List.Sort`로 대체.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 69차 (2026-12-10): BMS 탐색 LINQ 제거 및 커버 텍스처 생존 검사 → v1.5.40

대상: `BmsConverter.cs`·`CustomMedia.cs`.

- **수정:** `BmsConverter.FindFor`의 LINQ 체인을 `List.Sort` 단일 패스로 전환, `CustomMedia.GetCoverSprite` 캐시 히트 시 `Sprite.texture`의 `WasCollected` 확인 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 70차 (2026-12-10): `BmsConverter`·`CustomSongs` 스캔/정렬 LINQ 제거 → v1.5.41

대상: `BmsConverter.cs`·`CustomSongs.cs`.

- **수정:** `BmsConverter.FindFor`의 `FirstOrDefault()`를 인덱스 접근으로 전환하고, `CustomSongs` 난이도 목록 파싱(`Select`)과 `s_songsByIdLengthDesc` 정렬(`OrderByDescending`/`ToArray`)을 직접 루프 및 `Array.Sort`로 대체.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 71차 (2026-12-10): 리플렉션 폴백 생성자 정렬·차트 폴더 확인 LINQ 제거 → v1.5.42

대상: `OfflineSession.cs`·`SteamBypassPatches.cs`·`CustomCharts.cs`.

- **수정:** `FreeModePlayRecordV2`/`LoginOutcome` 동적 생성자 폴백의 `OrderByDescending`을 `Array.Sort`로 교체하고, `CustomCharts.HasCustomChartFiles`의 `.Any()`를 `GetEnumerator().MoveNext()`로 전환.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 72차 (2026-12-10): `ModHealth` 매니페스트 스트리밍·파라미터 시그니처 `StringBuilder` 전환 → v1.5.43

대상: `ModHealth.cs`·`AddressableKeyRedirect.cs`.

- **수정:** `ModHealth.LogBuildId`를 `File.ReadLines` 조기 종료 방식으로 변경하고, `CheckRequiredPatches`와 `AddressableKeyRedirect.Describe`의 파라미터 목록 조합을 `StringBuilder`로 전환해 LINQ 할당을 제거.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 73차 (2026-12-10): `CurtainBypassPatches` 커튼 정리·Leave 핸들러 공통화 → v1.5.44

대상: `CurtainBypassPatches.cs`.

- **수정:** `DismissInternal`의 `AiringCurtain`/`FadingCurtain` 중복 정리 루프와 `HandleLeave` 중복 로직을 `DismissCurtainComponent`/`HandleLeaveComponent` 헬퍼로 통합.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 74차 (2026-12-10): `CustomMedia.GetCover` 캐시 히트 전 경로 `Sprite.texture` 생존 검사 → v1.5.45

대상: `CustomMedia.cs`.

- **수정:** `IsSpriteAlive` 헬퍼를 도입해 `GetCover`의 1초 스로틀 히트·스탬프 일치 히트·경합 확인 3개 경로 모두에서 `Sprite`와 `Sprite.texture`의 `WasCollected`를 일관되게 검사하도록 보강.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 75차 (2026-12-10): `PlayOverlay.ShapeSprite` 텍스처 생존 검사 및 잔여 스프라이트 정리 → v1.5.46

대상: `PlayOverlay.cs`.

- **수정:** `ShapeSprite` 캐시 히트 시 `Sprite.texture`의 `WasCollected`를 함께 확인하고, 텍스처가 회수된 스프라이트는 `Destroy` 후 캐시에서 제거하도록 보강.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 76차 (2026-12-10): `CustomSongPatches` 기증 세트 재시도 시 `ScriptableObject` 누수 방지 → v1.5.47

대상: `CustomSongPatches.cs`.

- **수정:** `SongCategoryResourceCollection.GetDataSet` Postfix에서 `retryDonor`로 `s_dataSet`을 교체할 때 기존 `ScriptableObject`를 `Destroy`하고, `CreateFallback`의 `donor`에 `WasCollected` 검사를 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 77차 (2026-12-10): `JsonMapFile` 스트림 역직렬화 전환 및 경고 집합 상한 → v1.5.48

대상: `JsonMapFile.cs`.

- **수정:** `TryReadCore`를 `File.ReadAllText` 대신 `File.OpenRead` 스트림 역직렬화로 전환해 중간 문자열 할당을 제거하고, `s_replaceWarned`에 128개 상한을 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 78차 (2026-12-10): `UpdateResilience` 변환 헬퍼 통합 및 리플렉션 캐시 상한 → v1.5.49

대상: `UpdateResilience.cs`.

- **수정:** `ConvertValue`/`TryCast<T>`의 중복 enum·`IConvertible` 변환을 `TryConvertToUnderlying`으로 통합하고, `s_propertyCache`/`s_backingCache`에 512개 상한을 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 79차 (2026-12-10): `NativeStrings` null 가드 및 `ModConfig` 줄 다듬기 최적화 → v1.5.50

대상: `NativeAccess.cs`·`ModConfig.cs`.

- **수정:** `NativeStrings.Contains`/`StartsWith`에 `string.IsNullOrEmpty` 가드를 추가하고, `ModConfig.Load`에서 BOM이 없는 줄의 중복 `.Trim()`을 제거.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 80차 (2026-12-10): `EncodingHelper` 폴백 예외 방어 및 줄 목록 초기 용량 산정 → v1.5.51

대상: `EncodingHelper.cs`.

- **수정:** `TryReadAllLines`의 UTF-8 폴백 경로를 `try/catch`로 감싸 예외 누출을 막고, `ReadLinesFromBytes`의 `List<string>` 초기 용량을 바이트 길이 기반으로 사전 확보.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 81차 (2026-12-10): `BmsConverter`·`CustomSongs` 잔여 LINQ 완전 제거 → v1.5.52

대상: `BmsConverter.cs`·`CustomSongs.cs`.

- **수정:** `BmsConverter.Convert`의 박자 변경 마디 정렬/레인 로그와 `CustomSongs.Scan`의 차트 요약 로그에서 `OrderBy`/`Select` LINQ를 `List.Sort`와 `StringBuilder`로 대체.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 82차 (2026-12-10): `PlayOverlay.s_pending` `Queue<HitTick>` O(1) 전환 → v1.5.53

대상: `PlayOverlay.cs`.

- **수정:** `s_pending`을 `List<HitTick>`에서 `Queue<HitTick>(MaxPending)`으로 전환해 상한 초과 시 앞쪽 제거와 메인 스레드 드레인을 O(1) 연산으로 개선.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 83차 (2026-12-10): `CustomSongs.Load` `info.txt` 줄 다듬기·`Contains` LINQ 제거 및 `hooks.md` 동기화 → v1.5.54

대상: `CustomSongs.cs`·`docs/hooks.md`.

- **수정:** `CustomSongs.Load`에서 BOM 없는 줄의 중복 `.Trim()`을 제거하고 `lanes.Contains`의 LINQ 비교자 오버로드를 `List<string>.Contains`로 전환, `docs/hooks.md` 검증 기준 버전 갱신.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 84차 (2026-12-10): `OfflineSession` 중복 예외 처리 정리 및 감사 문서 최신화 → v1.5.55

대상: `OfflineSession.cs`·`AGENTS.md`·`docs/update_resilience_audit.md`.

- **수정:** `BuildLocalRecord`의 `EnsureSectionRecords` 중복 외부 `try/catch`를 제거하고, `AGENTS.md`와 감사 이력 문서에 70~84차 요약을 반영.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 85차 (2026-12-10): `CustomCharts` IL2CPP 래퍼 `WasCollected` 가드 보강 → v1.5.56

대상: `CustomCharts.cs`.

- **수정:** `TryGetCustomKey`·`ReadVanillaKey`의 `PatternPlayer`/`PatternInfo`와 `ProcessPlayer`·`Process`·`TryRewind`·`ReadAll`의 `Il2CppSystem.IO.Stream`에 `is null || WasCollected` 가드를 추가해 네이티브 수거 후 역참조를 차단.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 86차 (2026-12-10): `CustomMedia` 음원 핫패스 락 제거 및 `BGAPlayer` `WasCollected` 방어 → v1.5.57

대상: `CustomMedia.cs`.

- **수정:** `SoundData.FromHEAudioClip`의 `s_seen.ContainsKey`/`Count` 이중 조회를 `Volatile.Read(ref s_seenCount)` + 단일 `TryAdd`로 교체해 매 음원 생성 시 버킷 락을 제거하고, `BGAPlayer_SetClip_Patch.Apply`에 `bga.WasCollected` 가드를 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 87차 (2026-12-10): `CustomSongPatches` `WasCollected` 방어 및 로그 카운터 최적화 → v1.5.58

대상: `CustomSongPatches.cs`.

- **수정:** `PatternPlayer_DetermineRunning_HoldEnd_Patch`의 `TryHold`·`Release`·`CreateState`, `PatternInfo_GetPatternFileName_Patch`, `CategoryCacheFactory_CreateAll_Patch`에 `WasCollected` 가드를 보강하고, `PatternInfo_GetPatternFileName_Patch`의 `s_logged.ContainsKey`/`Count`를 `Volatile.Read(ref s_loggedCount)` + 단일 `TryAdd`로 개선.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 88차 (2026-12-10): `CustomSongs` `WasCollected` 방어 및 잔여 LINQ/중복 조회 제거 → v1.5.59

대상: `CustomSongs.cs`.

- **수정:** `OfDirect`·`TryReadCustomOrId`·`Inject`에 `WasCollected` 가드를 추가하고, `Scan`의 `idMap.Values.Max()` LINQ를 루프로 대체했으며 `ResolveSongIdFromPtr`의 중복 `ContainsKey` 조회를 제거.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 89차 (2026-12-10): `AddressableKeyRedirect` `WasCollected` 가드 및 네이티브 호출 순서 개선 → v1.5.60

대상: `AddressableKeyRedirect.cs`.

- **수정:** `Prefix`의 `key == null`을 `key is null || key.WasCollected`로 교체하고, `Il2CppClassPointerStore<string>.NativeClassPtr` 검사를 `il2cpp_object_get_class` 호출 이전에 수행하도록 조정.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 90차 (2026-12-10): `SteamBypassPatches` 오프라인 객체 `WasCollected` 방어 → v1.5.61

대상: `SteamBypassPatches.cs`.

- **수정:** `TrySetupOfflineSession`(`RuntimeDatabase`)·`SetProfileFields`(`UserProfile`)·`EnsureRewardMap`(`RewardManager`)·`TryLoadNextScene`(`TitleDirector`)에 `WasCollected` 가드를 추가해 네이티브 수거 후 역참조로 인한 훅 비활성화를 차단.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 91차 (2026-12-10): `OfflineSession` 결과·패턴 객체 `WasCollected` 방어 → v1.5.62

대상: `OfflineSession.cs`.

- **수정:** `SendGameEnd_Patch.Prefix`·`FinalScore`·`EnsureSectionRecords`·`ComputeAccuracy`·`ComputeMastery`에 `WasCollected` 가드를 추가해 수거된 IL2CPP 객체 역참조를 차단.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 92차 (2026-12-10): `OfflineMode` 로그 핫패스 락 제거 및 `FilePath` 캐싱 → v1.5.63

대상: `OfflineMode.cs`.

- **수정:** `Offline.LogOnce`의 `s_logged.ContainsKey`/`Count`를 `Volatile.Read(ref s_loggedCount)` + 단일 `TryAdd`로 교체하고, `LogOnce`/`WarnThrottled`에 `string.IsNullOrEmpty(key)` 가드 추가 및 `SongOwnership.FilePath`를 `static readonly`로 캐싱.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 93차 (2026-12-10): `PlayAssist` 설정·판정 객체 `WasCollected` 방어 → v1.5.64

대상: `PlayAssist.cs`.

- **수정:** `TryEnableAutoPlayDirect`·`TrySetExtraRaw`·`InGameSettingManager_Save_Patch`의 `InGameSettingManager`/`ExtraScheme` 및 `PatternPlayer_ProcessJudgeResult_Patch.Handle`의 `JudgeResult`에 `WasCollected` 가드를 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 94차 (2026-12-10): `PlayOverlay` 키뷰어 `WasCollected` 방어 및 `Vec2`/정리 보강 → v1.5.65

대상: `PlayOverlay.cs`.

- **수정:** `HandleInput`·`BindKeys`에 `WasCollected` 가드를 추가하고, `UpdateKeyViewer`의 `Vector2.zero`/`one`을 `Vec2`로 교체했으며 `ClearShapeSpritesIfFull`의 `Destroy`를 `try/catch`로 보호.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 95차 (2026-12-10): `MediaDuration` WAV `byteRate` 오버플로 방지 및 캐시 조회 정리 → v1.5.66

대상: `MediaDuration.cs`.

- **수정:** `ReadWav`의 폴백 `byteRate` 계산을 `ulong`으로 확장해 32비트 곱셈 오버플로를 막고, `Cached`의 중복 `ContainsKey` 조회를 제거.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 96차 (2026-12-10): `TextSanitizer`·`ModConfig` 키·색상 파싱 무할당 경로 개선 → v1.5.67

대상: `TextSanitizer.cs`·`ModConfig.cs`.

- **수정:** `TextSanitizer.NormalizeKey`에 이미 정규화된 키를 무할당으로 통과시키는 빠른 경로를 추가하고, `ModConfig.ColorOf`의 16진수 파싱을 `v[1..]`에서 `v.AsSpan(1)`로 전환.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 97차 (2026-12-10): `HookGuard`·`UpdateResilience` 빈 키/수거 객체 방어 및 경고 카운터 최적화 → v1.5.68

대상: `HookGuard.cs`·`UpdateResilience.cs`.

- **수정:** `HookGuard`의 `IsDisabled`/`FailCore`에 빈 키 가드와 `Volatile.Read(ref s_warnedCount)` + 단일 `TryAdd`를 적용하고, `UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty`에 `Il2CppObjectBase.WasCollected` 가드를 추가.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 98차 (2026-12-10): `DiagnosticPatches`·`ModHealth` 수거 객체 및 빈 사유 방어 → v1.5.69

대상: `DiagnosticPatches.cs`·`ModHealth.cs`.

- **수정:** `LogUpdatePostProcess`·`LogCustomCategory`의 `AbstractPreFilteredCache` 및 `RawData`/`PostProcessData`에 `WasCollected` 가드를 추가하고, `ModHealth.DisableCustomSongs`에 빈 사유 문자열 폴백을 적용.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

---

## 99차 (2026-12-10): `CurtainBypassPatches`·`JsonMapFile` 방어 보강 및 85~99차 감사 요약 최신화 → v1.5.70

대상: `CurtainBypassPatches.cs`·`JsonMapFile.cs`·`AGENTS.md`·`docs/update_resilience_audit.md`.

- **수정:** `CurtainBypassManager.DismissInternal`의 `FindObjectsOfType` 배열에 `WasCollected` 가드를 추가하고, `JsonMapFile.Write`에 `map == null` 가드를 추가했으며 `AGENTS.md`와 감사 요약표를 최신화.
- **검증:** Release 빌드(경고 0) 및 오프라인 인터롭 하네스 전체 통과. 인게임 실기는 미실행.

## 120~125차 (2026-12-17): 풀코스 5회 반복 (v1.6.20 → v1.7.0 → v1.7.1)

120차는 단독 감사(v1.6.20), 121~125차는 "풀코스(①감사 ②업데이트 내성 ③병목 ④문서 ⑤빌드·검증 ⑥청소 ⑦커밋·푸시)"를 5회 반복한 기록이다. 릴리스는 125차에만 한 번 낸다. 회차마다 앞 회차가 보지 않은 파일을 맡고, 고칠 것이 없으면 "변경 없음"으로 남긴다.

| 회차 | 대상 | ① 감사·개선 | ② 업데이트 내성 | ③ 병목 |
|---|---|---|---|---|
| 120 | `PlayOverlay.JudgmentBar`·`CustomMedia`·`PROGRESS.md` | `LoadRanges` null 검사를 할당 전으로, `GetClip` `Song?.MusicPath` 가드 | — | `LoadRanges` 불필요 할당 제거 |
| 121 | 기반 파일(`Core`·`ModConfig`·`JsonMapFile`·`SongOwnershipStore`·`SafePatcher`·`HookGuard`·`ModHealth`·`EncodingHelper`·`TextSanitizer`·`InteropNames`·`NativeAccess`·`UpdateResilience`·`DiagnosticPatches`)·`release.ps1`·`CHANGELOG` | `ModConfig.Text` 32자 자르기가 서로게이트 쌍을 반으로 가르던 문제 수정, `[1.7.0]` 롤오버 사유 문구 정정 | 변경 없음 (빌드 지문·매니페스트 이중 확인·`[Guarded]` 사전 JIT 이미 갖춤) | 변경 없음 (가드·캐시 경로 모두 락프리/무할당 확인) |
| 122 | BMS·차트·미디어(`BmsConverter`·`BmsConverter.Convert`·`CustomCharts`·`MediaDuration`·`CustomSongModel`)·`README` info.txt 표 | `#LNOBJ`가 홀드 앞 단노트를 홀드 너머로 늘리던 문제 수정, 앞 노트 없는 `#LNOBJ`도 짝 없는 오브젝트로 집계, 회귀 테스트 `BmsLnObjAfterHold` 추가 | 변경 없음 (변환기는 게임 타입 무관, `CustomCharts`의 게임 멤버 접근은 이미 `[Guarded]` 2종으로 격리) | 변경 없음 (변환 결과는 차트·음원·영상 스탬프 + 난이도 키로 캐시, 일반 곡은 5초 TTL 폴더 확인으로 단락) |
| 123 | 커스텀 곡 주입·미디어·키 치환(`CustomSongs`·`CustomSongs.Injection`·`CustomSongPatches`·`CustomMedia`·`CustomMedia.Patches`·`AddressableKeyRedirect`) | `Inject`의 "이미 주입됨" 판정을 첫 곡 첫 차트 하나 → 등록된 커스텀 패턴 번호 전체로 넓힘 (첫 차트가 난이도 키를 못 받으면 목록 재구성 때 나머지 패턴이 중복 주입될 수 있었다), 패턴 목록 원소 null·수거 가드 | 하네스 `[Catalog]` 신설: Addressables `catalog.bin`에서 기반 패턴 파일명(`BasePatternKey`) 존재·공식 키의 `hwa_`+숫자 부재를 확인 (이름을 일부러 바꿔 실패 2건·종료 코드 1 확인) | 변경 없음 (`Locate`는 UTF-16 네이티브 접두사 단락, 커버·음원은 LRU + 스탬프 캐시, `FindIdIn`은 커스텀 키에서만 곡 수만큼 `IndexOf`) |
| 124 | 오프라인 계층(`OfflineMode`·`OfflineSession`·`SteamBypassPatches`·`.Endpoints`·`.GameFlow`·`CurtainBypassPatches`) | `Application.Quit` 차단 경고의 "2초 뒤 다시 누르세요" 안내가 두 번 누르기 허용이 없는 부팅 분기에도 나가던 것을 분기별 안내로 수정, `LoginOutcome` 생성 전부 실패 시 무로그 null → 경고 1회 | 하네스 `[Scene]` 신설: 프롤로그 스킵 대상 씬 이름을 상수 `MainMenuScene`으로 빼고 `globalgamemanagers` 빌드 씬 목록에 있는지 확인 (이름을 일부러 바꿔 실패·종료 코드 1 확인) | 변경 없음 (오류 팝업 경고는 키당 10초 스로틀, 커튼 스캔은 씬 전환 신호 + 1초 스로틀, 소유 기록 저장은 3초 지연 메인 스레드) |
| 125 | 플레이 보조·오버레이(`PlayAssist`·`PlayOverlay`·`.JudgmentBar`·`.KeyViewer`)·하네스(`OfflineCheck`·`ReflectCheck`)·csproj·`release.ps1` → **v1.7.1 배포** | 하네스 `[Offline]`이 게이트 호출을 IL 어디서든 찾던 것을 "첫 메서드 호출이 게이트"로 좁힘 (규칙 8의 "첫 줄" 그대로, 게이트 앞에 호출을 넣어 실패·종료 코드 1 확인). `PlayAssist`·`PlayOverlay`는 변경 없음 | 변경 없음 (`JudgmentTimingMap` 언박싱은 sanity 검사 + 기본값 폴백, 키 배열은 `[Guarded]` `BindKeys`) | 변경 없음 (오버레이는 배치·글자 변경 시에만 IL2CPP 설정, 대기 판정 없으면 `Time.time`도 생략) |

### 100~119차 요약 (2026-12-16, 마이너 버전 롤오버 v1.6.0~v1.6.19)
| 회차 | 버전 | 핵심 |
|---|---|---|
| 100 | 1.6.0 | `BmsConverter` 3자리 `#BPMxxx` 채널 `08` 선행 `"000"` 폭 판별 버그 수정, LINQ 제거 및 회귀 테스트 추가 |
| 101 | 1.6.1 | `CustomSongs` 락프리 카운터·`SongIdMapPath` 캐싱 및 `CustomSongs.Injection` `WasCollected` 가드 보강 |
| 102 | 1.6.2 | `CustomChart.Key` 지연 캐싱·`CustomSong` LINQ 제거 및 `CustomCharts` 빈 스트림/`WasCollected` 가드 |
| 103 | 1.6.3 | `CustomMedia` 빈 경로/`WasCollected`/`Sprite.Create` 텍스처 누수 방어 및 `afterDispose` `WasCollected` 가드 |
| 104 | 1.6.4 | `CustomSongPatches` 기증 세트·배열·카테고리 순회 `WasCollected` 가드 보강 및 Unity `==`/`!=` 호출 제거 |
| 105 | 1.6.5 | `OfflineSession` `SendGameEnd`·`SectionRecords`·`Snapshot`·`Response` `WasCollected` 가드 보강 |
| 106 | 1.6.6 | `Offline.WarnThrottled` 락프리 카운터 전환 및 `SongOwnership` 빈 키·빈 사전 단락 |
| 107 | 1.6.7 | `SteamBypassPatches` `RuntimeDatabase` 반응형 프로퍼티 단일 조회·`WasCollected` 가드 및 미사용 `using` 정리 |
| 108 | 1.6.8 | `SteamBypassPatches.Endpoints` `LoginOutcome`/`UserProfile` `WasCollected` 가드 및 미사용 `using` 정리 |
| 109 | 1.6.9 | `SteamBypassPatches.GameFlow` `RewardManager` `WasCollected` 가드, `TutorialLauncher` `Offline.LogOnce` 통일 및 `using` 정리 |
| 110 | 1.6.10 | `AddressableKeyRedirect` 리다이렉트 로그 락프리 카운터 전환 및 `SectionController` `WasCollected` 가드 |
| 111 | 1.6.11 | `PlayOverlay` 락프리 `WarnOnce`·`Vec2` 전환 및 `DestroyRoot`·TMP 폰트 탐색 `WasCollected` 가드 |
| 112 | 1.6.12 | `PlayOverlay.JudgmentBar`·`KeyViewer` `WasCollected`/텍스처 누수 방어 및 미사용 `using` 정리 |
| 113 | 1.6.13 | `ModConfig.FilePath` 캐싱·락프리 `WarnOnce` 전환 및 `PlayAssist.ForcePerfect` `WasCollected` 가드 |
| 114 | 1.6.14 | `UpdateResilience` 락프리 캐시·`WrapAction` `WasCollected`, `HookGuard` 무할당 `Disabled`·null 방어, `NativeField` 빈 사유 폴백 |
| 115 | 1.6.15 | `ModHealth` 정규식 사전 컴파일·`ReportPlay` 지연 할당, `SafePatcher`·`DiagnosticPatches` 방어 보강 |
| 116 | 1.6.16 | `MediaDuration` 락프리 캐시, `InteropNames` `Span` 무할당·null 가드, `EncodingHelper`·`JsonMapFile` 빈 입력 가드 |
| 117 | 1.6.17 | `tools/release.ps1` 패치 버전 50 이상 마이너 롤오버 가드 추가 및 `Core.OnApplicationQuit` `InPlay` 해제 |
| 118 | 1.6.18 | 오프라인 하네스(`PureLogicTests`·`Program.ModChecks`) 빈 입력·null 예외 회귀 테스트 보강 |
| 119 | 1.6.19 | 전체 문서(`AGENTS.md`·`docs/handover/`·`docs/hooks.md`·`docs/chart_format.md`·`docs/update_resilience_audit.md`) 최신화 및 최종 정리 |

### 85~99차 요약
| 회차 | 버전 | 핵심 |
|---|---|---|
| 85 | 1.5.56 | `CustomCharts` IL2CPP 래퍼(`PatternPlayer`/`PatternInfo`/`Stream`) `WasCollected` 가드 보강 |
| 86 | 1.5.57 | `CustomMedia` 음원 핫패스 `ConcurrentDictionary.Count` 락 제거 및 `BGAPlayer` `WasCollected` 방어 |
| 87 | 1.5.58 | `CustomSongPatches` `DetermineRunning`·`CreateAll` `WasCollected` 방어 및 로그 카운터 최적화 |
| 88 | 1.5.59 | `CustomSongs` `WasCollected` 방어 및 `Scan` LINQ/캐시 중복 조회 제거 |
| 89 | 1.5.60 | `AddressableKeyRedirect` `key` `WasCollected` 가드 및 `NativeClassPtr` 호출 순서 개선 |
| 90 | 1.5.61 | `SteamBypassPatches` 오프라인 객체(`RuntimeDatabase`/`UserProfile`/`RewardManager`/`TitleDirector`) `WasCollected` 방어 |
| 91 | 1.5.62 | `OfflineSession` 결과·패턴 객체 `WasCollected` 방어 |
| 92 | 1.5.63 | `Offline.LogOnce` 핫패스 락 제거, 빈 키 가드 및 `SongOwnership.FilePath` 캐싱 |
| 93 | 1.5.64 | `PlayAssist` 설정·판정 객체 `WasCollected` 방어 |
| 94 | 1.5.65 | `PlayOverlay` 키뷰어 `WasCollected` 방어, `Vec2` 전환 및 스프라이트 정리 예외 방어 |
| 95 | 1.5.66 | `MediaDuration` WAV `byteRate` `ulong` 오버플로 방지 및 캐시 중복 조회 제거 |
| 96 | 1.5.67 | `TextSanitizer.NormalizeKey` 무할당 빠른 경로 및 `ModConfig.ColorOf` `AsSpan` 전환 |
| 97 | 1.5.68 | `HookGuard` 빈 키/경고 카운터 최적화 및 `UpdateResilience` `WasCollected` 조기 반환 |
| 98 | 1.5.69 | `DiagnosticPatches` `WasCollected` 방어 및 `ModHealth.DisableCustomSongs` 빈 사유 폴백 |
| 99 | 1.5.70 | `CurtainBypassPatches` 배열 `WasCollected` 가드, `JsonMapFile.Write` null 맵 방어 및 문서 최신화 |

### 70~84차 요약
| 회차 | 버전 | 핵심 |
|---|---|---|
| 70 | 1.5.41 | `BmsConverter.FindFor`/`CustomSongs` 스캔·정렬 LINQ 제거 |
| 71 | 1.5.42 | `OfflineSession`/`SteamBypassPatches` 생성자 정렬·`CustomCharts` 폴더 확인 LINQ 제거 |
| 72 | 1.5.43 | `ModHealth` 매니페스트 스트리밍 읽기·파라미터 시그니처 `StringBuilder` 전환 |
| 73 | 1.5.44 | `CurtainBypassPatches` 커튼 정리·Leave 핸들러 공통화 |
| 74 | 1.5.45 | `CustomMedia.GetCover` 캐시 히트 전 경로 `Sprite.texture` 생존 검사 통일 |
| 75 | 1.5.46 | `PlayOverlay.ShapeSprite` 텍스처 생존 검사 및 잔여 스프라이트 정리 |
| 76 | 1.5.47 | `CustomSongPatches` 기증 세트 재시도 `ScriptableObject` 누수 방지 |
| 77 | 1.5.48 | `JsonMapFile` 스트림 역직렬화 전환 및 경고 집합 상한 |
| 78 | 1.5.49 | `UpdateResilience` 변환 헬퍼 통합 및 리플렉션 캐시 상한 |
| 79 | 1.5.50 | `NativeStrings` null 가드 및 `ModConfig` 줄 다듬기 최적화 |
| 80 | 1.5.51 | `EncodingHelper` UTF-8 폴백 예외 방어 및 줄 목록 초기 용량 산정 |
| 81 | 1.5.52 | `BmsConverter`/`CustomSongs` 잔여 LINQ 완전 제거 |
| 82 | 1.5.53 | `PlayOverlay.s_pending` `Queue<HitTick>` O(1) 전환 |
| 83 | 1.5.54 | `CustomSongs.Load` 줄 다듬기·`Contains` LINQ 제거 및 `hooks.md` 동기화 |
| 84 | 1.5.55 | `OfflineSession` 중복 `try/catch` 정리 및 `AGENTS.md`·감사 요약 최신화 |

## 게임 업데이트 후 확인 순서

1. MelonLoader가 인터롭을 다시 만들었는지 본다.
2. 모드를 다시 빌드한다. 이름·시그니처 변경은 대부분 **컴파일 오류**로 드러난다.
3. `Latest.log`에서 `[Health]` 줄을 본다: 빌드 ID, `GameAssembly.dll` 파일 지문(매니페스트가 거짓일 수 있어 별도 확인), `[Init] ... 실패`, `필수 패치 정상`, Locate 건수 경고. `[HookGuard] 훅 바인딩 사전 점검`(실패한 훅 목록), `[KeyRedirect]`의 패치 목록·`완화 조건` 경고·`네이티브 문자열 검사 자체 검증`, `[Native] ... 자체 검증`/`관리 경로로 전환`, `[SafePatcher] … 적용 실패`(17차부터 자동 PatchAll 대신 클래스 단위 적용 — 실패한 클래스 이름이 그대로 나온다), `OfflineMode=1`이면 `[Health] 오프라인 모드 필수 패치`(20차)도 검색한다.
   - 오프라인으로 먼저 보려면 `tools/interop-harness`에서 `dotnet run -c Release` (게임 실행 불필요, 종료 코드 0이면 통과): 컴파일러 생성 판별 누락·오탐 0, Locate 엄격 조건 3건, `[Guarded]` JIT·`[HarmonyPatch]` 타깃·`[Required]` 실패 0, `[Layout]`·`[Body]`·`[Diag]`·`[NativeField]` 실패 0, `[Reflect]`(리플렉션 폴백 이름이 새 인터롭에서도 찾히는지)·`[GuardKey]` 실패 0, `[Catalog]`(기반 패턴 파일명 `FourLines_Easy`가 Addressables 카탈로그에 그대로 있는지, 123차)·`[Scene]`(오프라인 프롤로그 스킵이 넘어갈 `MainMenu` 씬이 빌드 씬 목록에 있는지, 124차) 실패 0을 확인한다. `[Reflect]` 실패는 "직접 경로가 깨졌을 때 받쳐 줄 폴백도 깨졌다"는 뜻이므로 직접 경로가 아직 정상이어도 이름을 고친다. 업데이트로 게임 enum이 struct가 되거나 record가 아니게 되는 등 "재빌드 없이 돌던 모드가 클래스째 깨지는" 변화는 `[Layout]`·`[Body]`가 새 인터롭 기준으로 다시 잡는다.
4. 검증 기준 빌드를 `ModHealth.TestedBuildId`와 `TestedGameAssemblySize`(= `GameAssembly.dll` 바이트 수)에 갱신한다 (Locate 건수가 바뀌었으면 `TestedLocateCount`도). 하네스 `[Fingerprint]`가 갱신할 값을 출력하고, 갱신 전에는 실패한다. 필수 패치 목록(`s_requiredPatches`)을 바꿨다면 하네스 `[Required]`가 통과하는지도 본다.
5. 커스텀 곡을 끝까지 플레이한다: 커버/BGM/BGA → 판정 → 결과 화면. 씬 종료 시 `[Health] ... 핵심 훅 호출 정상`을 확인한다.
