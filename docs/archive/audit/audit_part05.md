# 업데이트 내성 감사 — Part 05 (63차 (2026-12-10) ~ 90차 (2026-12-10))

> [← 메인 인덱스(update_resilience_audit.md)](../../update_resilience_audit.md)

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

