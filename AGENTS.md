# PLATiNA LAB-unity-il2cpp (AGENTS.md)

PLATiNA LAB(Steam App ID `3430470`)에 커스텀 곡·차트(BMS/PPP JSON), 미디어 교체, 판정바/키뷰어 오버레이 및 선택적 오프라인 실행 모드를 주입하는 MelonLoader 모드입니다.
Unity `6000.3.28f1` IL2CPP(metadata v39) · MelonLoader 0.7.5(`net6`, 0.7.3도 확인됨) 기반이며, 검증 기준은 Steam Build ID `27621406`(`GameAssembly.dll` `110,165,504`바이트, 오프라인 하네스 121개 `[Guarded]` 검증, v1.13.5는 2026-12-27 무인 실기 점검 통과)입니다. 게임 버전은 **고정하지 않았습니다**(`.acf` `AutoUpdateBehavior=0`) — 스팀 업데이트 후에는 `[Health]` 로그와 하네스 `[Fingerprint]`로 먼저 확인하세요.

> **v1.8.0부터 새 빌드 전용.** 2026-12-23 업데이트로 곡 카탈로그·선곡·결과 화면이 다시 짜여 주입 방식을 바꿨다(옛 빌드 `26909943`은 v1.7.4까지). 다음 업데이트 때는 [next-steps.md](docs/handover/next-steps.md) 0번의 절차(게임을 켜지 않고 인터롭 만들기)를 먼저 보고, 마지막에 반드시 무인 실기 점검을 돌린다 — 빌드와 하네스는 통과하는데 게임 안에서만 깨지는 일이 되풀이됐다.

## 핵심 불변 규칙 (Always-On Invariants)

1. **Unity 6 / IL2CPP 제로 할당·격리:** 게임 타입 직접 참조 격리 메서드에는 `[MethodImpl(NoInlining), Guarded("...")]`를 적용하고, `enum` 필드 저장 및 `record` `== null` 비교(대신 `is null`/`is not null`), 매 프레임 `Mathf`/`new Color` 등 IL2CPP 호출을 금지합니다.
2. **안전 패치 & 오프라인 게이트:** `[assembly: HarmonyDontPatchAll]`로 자동 `PatchAll`을 끄고 `SafePatcher`로 개별 적용하며, 스팀·로그인·서버 우회 패치는 반드시 `[OfflineOnly]`와 첫 줄 `Offline.Enabled`(`ShouldBlockQuit`) 게이트를 둡니다.
3. **공식 곡 소유권 원칙:** 미보유 유료 DLC를 무조건 해금하는 기능은 공개 릴리즈에 넣지 않으며, 온라인(`OfflineMode=0`) 기록(`song_ownership.json`)을 오프라인(`OfflineMode=1`)에서 재현합니다.
4. **리플렉션 폴백 & 키 일관성:** `UpdateResilience` 멤버명은 호출부 문자열 상수·정적 인터롭 타입으로 넘기고, `HookGuard.Fail`/`IsDisabled` 및 `ModHealth.Mark`/`ReportPlay` 짝을 유지하며, 게임 업데이트 시 `TestedBuildId` 등을 함께 갱신합니다.
5. **하네스 통과 필수:** 코드 수정 후 `tools/interop-harness`가 종료 코드 `0`으로 통과해야 하며, 빌드/실행 중 `Mods/` 잠금 외 오류를 방치하지 않습니다.
6. **GitHub 릴리스 & 버전 규칙:** 릴리스 에셋은 zip으로 묶지 않고 빌드된 `.dll` 파일 자체(`PLATiNALAB.Mod.dll`)를 직접 업로드하며, 게임 파일·디컴파일 코드는 포함하지 않습니다. 패치 버전이 50 이상에 도달하면 마이너 버전을 올리고 패치를 0으로 초기화합니다(`X.(Y+1).0`, `tools/release.ps1` 자동 검증).

## 빌드 · 테스트 · 실행

- **모드 빌드 & 배포 (`PostBuild`가 `$(GameRoot)\Mods\PLATiNALAB.Mod.dll` 자동 복사, 검증 빌드는 `-p:SkipDeploy=true`):**
  ```powershell
  dotnet build "H:\source\repos\PLATiNA LAB-unity-il2cpp\mod\PLATiNALAB.Mod.csproj" -c Release
  ```
- **오프라인 인터롭 하네스 검증 (종료 코드 `0` 필수, `-p:SkipDeploy=true` 산출물 지정 시 `PLATINALAB_MOD` 환경변수 사용):**
  ```powershell
  dotnet run --project "H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\interop-harness" -c Release
  # 빨리 보려면 빌드 뒤 --no-build -- interop | logic | mod 셋을 동시에 돌린다(인자가 없으면 전부)
  ```
- **무인 실기 점검 (릴리스 전·게임 업데이트 뒤 필수, 약 2분 30초, 종료 코드 `0` = 통과):**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File "H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\smoke.ps1"
  ```
- **릴리스:** `Core.cs`(`MelonInfo`)·`CHANGELOG.md` 커밋 후 `tools\release.ps1` → `tools\release.ps1 -Publish`

## Do-Not-Touch 보호 구역 & 10회차 감사 요약 (2026-12-31)

- **보호 구역(임의 리팩토링 금지):** `ChartTiming`·`TimingProbe`의 게임 동일 박자 공식, `CustomCharts.Process` 원본 `CryptoStream` 끝까지 읽기, `CustomSongs.Inject` 카탈로그 주입 및 `CustomSections` `SectionCache` 채우기, `SongService.ApplyUserSongs`·`SongOwnershipStore` 온라인 보유 기록 재현(미보유 DLC 무조건 해금 금지), `SoundData.Dispose` 중복 해제 차단, `PersonalAgendaToastBoard.Init` 오프라인 알림판 숨김, `[OfflineOnly]` + 첫 호출 `Offline.Enabled`/`ShouldBlockQuit` 게이트, `PlayOverlay` 제로 할당 구조체(`Rgba`/`Vec2`/`Box`/`MathF`), `AutoPlay` 온라인 공식 곡 차단, `BGAPlayer.SetClip`의 `Path.GetFullPath(path)`(`SmokeTest.cs`의 `video.url` 대조와 결합 — `file://` URI 임의 전환 금지).
- **`v1.13.21` (6차 10회차 풀코스 감사·리팩토링, `refactor/full-course-0102d-10r`):** `CustomMedia` 스프라이트 생성 실패 기록·`IsClipAlive` 추출, `SmokeTest` 선곡/진단 `PlayTargetSelector`·`ModeManager` null/`WasCollected` 가드, `ModHealth` 패치 시그니처 수집 분리·메서드별 예외 격리, `PlayAssist.BuildSortedKeyEvents` 분리, `MediaDuration` `CanSeek` 가드 통일·`TryReadVersionedDuration` 추출, `CustomCharts.ProcessCore` 중복 `File.Exists` 제거·`MergeOverlaps` `static` 정렬 람다, `OfflineSession`/`SteamBypassPatches` 생성자·인자 메타데이터 조회 예외 격리, `TextNormalizer.ToNumberText(null)` 가드·`JsonMapFile.Write` 고유 임시 파일명, `PureLogicTests.Audit.cs` 회귀 테스트(`TestP5AuditRegressions`), `docs/handover/next-steps.md`·`environment-and-paths.md` 최신화. 하네스 `[Guarded]` 121 / `[Layout]` 660 / `[Body]` 853 / `[PureLogic]` 실패 0건(오프라인 빌드·단위 테스트 검증, 실기 미실시).
- **`v1.13.20` (5차 10회차 풀코스 감사·리팩토링, `refactor/full-course-0102c-10r`):** `CustomMedia.StoreCover` 경합 시 `CheckedAt` 갱신, `Offline` 종료 차단 틱 센티넬(`long.MinValue`) 및 `SongOwnership.ApplyOffline` `Volatile` 가시성 보강, `PlayOverlay.JudgmentBar`/`KeyViewer`·`CustomSongs.PrepareChart`·`BmsConverter.ParseHeaderEntry`·`ModConfig` 헬퍼 분리, `SectionLayout.Normalize` 부동소수점 정밀도 탈출 및 `Equal(count<=0)` 가드, `MakeFirstNoteChart` 재파싱 제거·`static` 정렬 람다, `HookGuard`/`InteropNames` 메타데이터 조회 예외 격리, `PlayOverlay.DestroyRoot` 폰트 백오프·배치 버전 초기화, `PureLogicTests.Audit.cs` 회귀 테스트(`TestP4AuditRegressions`) 및 `README.md` 저장소 구성 표 보강. 하네스 `[Guarded]` 121 / `[Layout]` 660 / `[Body]` 846 / `[PureLogic]` 실패 0건(오프라인 빌드·단위 테스트 검증, 실기 미실시).
- **`v1.13.19` (2027-01-02):** 머리줄의 전각·줄바꿈 없는 공백을 읽음, 훅 검증 도구 분리. 게시 전 `tools\smoke.ps1` 첫 회 PASS(172초, 커스텀 552노트·다시 하기·공식 233노트, 놓침 0).
- **`v1.13.18` (4차 풀코스 감사·리팩토링, 4/10회차 조기 종료):** `SongOwnership.ApplyOffline`의 `SongService.Instance` 미준비 시 `s_appliedSongs` 조기 캐시 수정 및 `SetOfficialSongs` null 가드, `LogOnceSet.TryClaim` 동시성 상한 엄격화(회귀 테스트 추가), `SteamBypassPatches.FindWritableValueProperty` 예외 격리, `PlayOverlay.KeyViewer.ShapeSprite` `UnityObjects` 해제 통일, `BmsConverter.Convert` `DefaultBpm` 상수 재사용 및 `ReadDouble` `double.IsFinite` 정리, `PureLogicTests.cs`(865줄) 3파일 분할. 3·4회차 연속 실질 변경 없어 조기 종료.
- **`v1.13.17`:** 색 설정의 불투명도(네 번째 값)를 0~1로 적으면 거의 투명해지던 것 수정(`ModConfig.TryParseRgbColor`), 하네스 분리(`IlCallSites`·`Program.InteropNames`·`Program.Fingerprint`, 출력 488줄 전후 같음). 커스텀 곡을 자동으로 연주해 통과.
- **`v1.13.16`:** `info.txt` 이름표를 형제 모드와 같은 목록으로 맞춤(`InfoFields`), 해제 코드 통합(`UnityObjects`). 하네스 `[Guarded]` 121, `[Layout]` 660, `[Body]` 834. 게시 전 `tools\smoke.ps1` 첫 회 PASS(185초, 커스텀 552노트, 놓침 0).
- **`v1.13.15`:** 리팩토링만(`Inject`·`BmsConverter.Convert`·`PlayOverlay.Update`·`ExtendToMediaLength`·`TextSanitizer` 분리). 하네스 `[Guarded]` 121, `[Layout]` 651, `[Body]` 823. 이전 판과 222,615건을 견줘 차이 0. 게시 전 `tools\smoke.ps1` 첫 회 PASS(172초, 커스텀 552노트·다시 하기·공식 233노트, 놓침 0).
- **`v1.13.14`:** 리팩토링만(`BmsControlFlow`의 긴 분기 처리 함수를 `BranchState`로 나눔, 여덟 모드 같은 파일). 플레이 동작은 그대로다.
- **`v1.13.13` (3차 10회차 풀코스):** `CustomSongs.Scan`/`BmsConverter.ParseLines`/`MediaDuration.ReadWav`/`CustomSongs.Injection.AssignDifficulties` 헬퍼 분리(초과 `data` 청크 회귀 수정 포함), `UpdateResilience.CacheWithLimit` 통합 및 `BmsConverter.DefaultBpm`, 텍스처 정리·폴더 조회 실패 보호·`PlayAssist.StopAutoPlay` 상태 초기화, `SafePatcher`/`UpdateResilience` 멤버 조회 격리, `FindBasePattern` 스팬 비교 및 `SanitizeFileName` 간소화, `ReadAllBytesShared`/`MediaDuration.ReadAudio` `CanSeek` 가드, `PureLogicTests.Audit.cs` 회귀 테스트 5건 추가. 하네스 `[Guarded]` 118 / `[Layout]` 647 / `[Body]` 794 / `[PureLogic]` 실패 0건.
- **`v1.13.12` (2차 10회차 풀코스):** `OfflineSession`/`SteamBypassPatches`/`CustomSongPatches` 리팩토링·상수 정리, `CustomMedia` 네이티브 자산 `try/finally` 정리, `SteamBypassPatches` 반응형 프로퍼티 개별 가드, `PlayAssist` 비유한 시각 방어, `SmokeTest` `ChannelGroupType` `int[]` 캐시, `MediaDuration` `(Kind, Path)` 튜플 캐시, `BmsConverter` `#WAV` 스팬 비교·NFD 파일명 NFC 조합·전각 `lanes`/난이도 정규화, `TextSanitizer.IsPathWithinDirectory` 경로 경계 이중 차단. 하네스 `[Guarded]` 118 / `[Layout]` 646 / `[Body]` 782 / `[PureLogic]` 실패 0건.
- **`v1.13.11`:** 1차 10회차 풀코스 — `BmsConverter`/`ModConfig`/`CustomCharts`/`PlayOverlay`/`CustomMedia` 분리, `LogOnceSet` 공용화, 동시성/정규식/원자적 쓰기 강화, `PureLogicTests.Audit.cs` 신설.
- **`v1.13.10`:** 리팩토링만(곡 정보 읽기 `CustomSongModel.Load`를 단계별로 나눔). 플레이 동작은 그대로다. MelonLoader 0.7.5에서 게시 전 `tools\smoke.ps1` PASS.
- **`v1.13.9`:** 리팩토링만(변환 함수를 `mod/BmsConverter.Notes.cs`로 나눔, `CustomCharts.FileStamp`로 합침). 플레이 동작은 그대로다. 게시 전 `tools\smoke.ps1` PASS(161초).
- **`v1.13.8`:** 변속·정지가 많은 채보의 변환 속도만 개선(`BpmAt` 이분 탐색 — `bpmChanges`가 위치순으로 정렬돼 있어야 함). 결과는 고치기 전과 같다(무작위 6,000개·실제 44개). 게시 전 `tools\smoke.ps1` PASS(171초).
- **`v1.13.7`:** `#SWITCH`의 모든 `#CASE`를 겹쳐 읽던 것 수정. 게시 전 `tools\smoke.ps1` PASS(커스텀 552노트·다시 하기·공식 233노트, 놓침 0), 분기가 있는 채보는 단위 시험으로만 확인. `BmsControlFlow.cs`(분기 풀기)는 리듬게임 모드 여덟 곳이 namespace만 다른 같은 파일이다. 한 곳만 고치지 말고, 고치면 GRC2의 `AuditRound26Tests`·`AuditRound35Tests`로 먼저 확인할 것.
- **`v1.13.6`:** STARGAZER 차트의 롱노트 이름(`hold 시작`·`hold 끝`)을 읽음. 롱노트 이름 목록은 DEFLATE·PIU·STARGAZER와 함께 고칠 것. 게시 전 `tools\smoke.ps1` PASS(커스텀 552노트·다시 하기·공식 233노트, 놓침 0). `hold 시작`·`hold 끝`으로만 적은 시험 곡도 게임 안에서 롱노트 20개로 확인. 시험 곡을 `hwa`에 넣으면 `UserData\PLATiNALAB\song_ids.json`에 번호가 남으니 끝나고 되돌릴 것.
- **`v1.13.5`:** 맥에서 온 곡(`._*` 부속 파일·`__MACOSX`·풀어 쓴 한글)과 전각 설정값을 읽음. 게임 안의 .NET은 Invariant라 `string.Normalize`가 원문을 그대로 돌려주므로 `TextNormalizer`를 쓸 것.
- **`v1.13.4`:** 다른 프로그램이 쓰기로 연 곡 파일(채보·`info.txt`·음원·커버)도 `EncodingHelper.ReadAllBytesShared`로 읽음. `config.txt`는 저장이 끝난 뒤에만 읽도록 일부러 그대로 둠.
- **`v1.13.3`:** `config.txt`의 켜기/끄기 낱말과 구분자를 다른 커스텀 모드와 같은 목록으로 맞춤(`TextSanitizer.TryParseSwitch`, 하네스가 확인).
- **`v1.13.2`:** 10회차 심층 풀코스 — `TextSanitizer.SanitizeFileName` 신설(경로 구분자·금지 문자·끝 점/공백·Windows 예약 장치명 `CON`/`PRN`/`AUX`/`NUL`/`CONIN$`/`CONOUT$`/`COM1..9`/`LPT1..9` 방어) 및 `CustomCharts`(빈 키 방어·덤프 파일명 포함)·`CustomSongModel`(`info.txt` `difficulty` 경로 이탈 차단) 적용, `TextSanitizer`/`ModHealth`/`InteropNames` 컴파일 정규식 `matchTimeout`(250ms) 및 타임아웃 폴백 추가, `BmsConverter.Ticks` 비유한/비양수 `meters`·`head` 오버플로 가드, `PlayOverlay.RegisterHit` float 변환 오버플로(`±Infinity`) 차단, `PlayOverlay.JudgmentBar` `s_history` 상한(32개) 정리. `HudMotion.cs` 및 보호 구역 미변경.
- **`v1.13.1`:** 10회차 심층 풀코스 — `JsonMapFile.LoadResult.RecoveredFromBackupUnreadable` 분리(잠긴 본 파일+.bak 임시 복구 시 덮어쓰기 방지), `ChartTiming.MeterFraction` 비유한/비양수 가드·`SecondsBetween` 음수 클램프, `BmsConverter` 비영숫자 채널 무시·`#LNOBJ` `00` 무효화, `CustomCharts.WriteAllBytesAtomic`, `TextSanitizer`/`ModHealth` `RegexOptions.CultureInvariant`, `PlayOverlay` 평균 마커 변화 없을 시 `Place`/색상 IL2CPP 호출 생략, `PlayAssist.BuildEvents` `NoteList` 가드·손상 롱노트 방어. `HudMotion.cs` 및 보호 구역 미변경.
- **`v1.13.0`:** 10회차 풀코스 및 마이크로 인터랙션 강화 — 5개 모드 공통 `HudMotion.cs` 확장(`TapSteps`/`TapSeconds`/`StepWhileHeld`/`KeyMix` 탭 강조, `OffsetTrend.Tightness` 밀집도, `OffsetTrend`/`SteadyGlow`/`KeyGlow` `Reset()`), 평균 마커 선명도 연동(틱 위치 불변), 키뷰어 `down = state >= HudMotion.KeySteps` 보정, `BmsConverter` `#STOPCMD`/`#STOPMAX` 등 지시어 오인 차단.
- **`v1.12.0`:** 정확한 판정이 이어질 때 기준선 뒤에 깔리는 빛(`HudMotion.cs`의 `SteadyGlow`, 다섯 모드 공용). 최고 등급(PERFECT HIGH)은 흰색이라 기준선과 구분되게 PERFECT의 파랑을 쓴다. 색은 0.004 넘게 달라질 때만 다시 칠한다.
- **`v1.11.0`:** 판정바 가장자리의 최근 판정 평균 표시(`HudMotion.cs`의 `OffsetTrend`, 다섯 모드가 같은 파일이라 한 곳만 고치지 말 것). 흰색만으로는 밝은 배경에서 안 보여 어두운 테두리(`s_trendEdge`)를 함께 그린다.
- **10회차 감사 적용(`v1.10.1`):** `#STOP` 상한(`1,920,000`) 및 `#mmm02` 마디 배율 상·하한(`1/1024 ~ 1024`), `03`/`08` 변속 `IsFinite` 가드, `ChartTiming.TryReadBar`/`AddStop` 극단값·비유한값 방어, `PlayOverlay.DestroyRoot()`의 `s_shapeSprites` 텍스처 해제(`DestroyShapeSprites()`), `PureLogicTests` 회귀 테스트 추가.
- **미변경 보류 항목:** `ModHealth`는 HDD 부팅 지연을 피하기 위해 110MB `GameAssembly.dll` 전체 SHA-256 대신 `buildid`·파일 크기·`Locate` 건수·`[Guarded]` JIT 사전 점검을 유지. `InteropHarness`의 `SmokeSample.Perfect/Great/Good` CS0649 경고 3건은 무해하여 보류.

## 상세 문서 라우팅 (docs/handover/)

> 아래 문서는 작업 전 필요한 주제만 직접 열어 확인하세요.

| 문서 | 다루는 내용 | 언제 읽는가 |
|---|---|---|
| [environment-and-paths.md](docs/handover/environment-and-paths.md) | 게임 버전·빌드 지문·덤프/디컴파일/런타임 경로 | 환경·파일 경로·`JsonMapFile` 확인 시 |
| [architecture-and-conventions.md](docs/handover/architecture-and-conventions.md) | 아키텍처·오버레이 성능·하네스 검증 코딩 규칙 | 모드 코드 수정·추가 전 (**필수**) |
| [hook-targets.md](docs/handover/hook-targets.md) | 핵심 후킹 타깃 클래스 & 메서드 시그니처 요약 | 패치 대상·시그니처·우회 흐름 확인 시 |
| [dead-ends.md](docs/handover/dead-ends.md) | 시도했다가 실패한 것들 (Dead Ends) | 새 패치/접근 시도 전 (**필수**) |
| [build-and-release.md](docs/handover/build-and-release.md) | 빌드·`Mods/` 배포·`release.ps1`·Git 원격·릴리스 규칙 | 빌드·릴리스·저장소 관리 시 |
| [next-steps.md](docs/handover/next-steps.md) | 차수별 미구현·인게임 실기 확인 목록 | 다음 작업 선택·실기 검증 시 |

- **추가 레포 문서:** [README.md](README.md) · [docs/hooks.md](docs/hooks.md) · [docs/chart_format.md](docs/chart_format.md) · [docs/update_resilience_audit.md](docs/update_resilience_audit.md)
