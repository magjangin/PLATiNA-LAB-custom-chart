# 업데이트 내성 감사 — Part 04 (44차 (2026-12-02) ~ 62차 (2026-12-10))

> [← 메인 인덱스(update_resilience_audit.md)](../../update_resilience_audit.md)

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

