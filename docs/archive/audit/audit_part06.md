# 업데이트 내성 감사 — Part 06 (91차 (2026-12-10) ~ 게임 업데이트 후 확인 순서)

> [← 메인 인덱스(update_resilience_audit.md)](../../update_resilience_audit.md)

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
