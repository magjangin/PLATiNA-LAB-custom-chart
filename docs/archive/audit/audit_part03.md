# 업데이트 내성 감사 — Part 03 (25차 (2026-11-28) ~ 43차 (2026-12-02))

> [← 메인 인덱스(update_resilience_audit.md)](../../update_resilience_audit.md)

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

