# PLATiNA LAB-unity-il2cpp — 대상 게임 버전 · 환경 · 산출물 경로

> `AGENTS.md`에서 분리한 원문입니다 (내용 무손실). 허브: [AGENTS.md](../../AGENTS.md)

## 1. 대상 게임 버전 & 환경 정보
- **게임명:** PLATiNA LAB (Steam App ID: `3430470`)
- **Steam Build ID / 지문:** `27621406` / `GameAssembly.dll` `110,165,504`바이트 / SHA-256 `1817e9b6742ca3ed1e6d43f4347789fe4a51e20838e4cd7f6d447a249e6df6b0` (`ModHealth`가 `appmanifest_3430470.acf`의 `buildid`와 실제 파일 크기를 이중 확인 — `.acf` 자동 업데이트 차단·DepotDownloader 복사본 환경 대비). v1.8.0부터 이 빌드 전용이다.
- **버전 고정 여부 (2026-12-23 실측):** 고정하지 않음. `appmanifest_3430470.acf`의 `AutoUpdateBehavior`는 `0`(항상 최신 유지)이고 읽기 전용 속성도 없다 → 스팀이 패치를 받으면 바로 바뀐다. 업데이트를 막아야 하면 `.acf`를 읽기 전용으로 두거나 DepotDownloader로 사본을 따로 받아 쓴다. 바뀌었는지는 시작 로그 `[Health]` 두 줄(빌드 ID·`GameAssembly.dll` 크기)과 하네스 `[Fingerprint]`로 확인한다.
- **옛 빌드:** `26909943` / `107,589,120`바이트 (v1.7.4까지 지원). `H:\PLATiNA LAB hwa`는 옛 빌드와 v1.7.x DLL을 일부러 남겨 둔 사본이다 — 새 DLL을 넣지 않는다.
- **Unity 버전:** `6000.3.28f1`
- **스크립팅 백엔드:** IL2CPP (metadata v39)
- **모드 로더:** MelonLoader 0.7.5 (`net6` 런타임, 2026-12-30 실측. 0.7.3도 확인됨)

---

## 2. 디컴파일 & 덤프 산출물 경로
- **Dummy DLL 원본 (옛 빌드 `26909943` 것, git에 없음):** `H:\source\repos\PLATiNA LAB-unity-il2cpp\dummy_dll`
- **MelonLoader Interop 어셈블리:** `H:\steam\steamapps\common\PLATiNA LAB\MelonLoader\Il2CppAssemblies`
- **`ilspycmd` 디컴파일 소스 코드 (옛 빌드 `26909943` 것, git에 없음 — 새 빌드는 아래 인터롭을 `ilspycmd -t <타입> <dll>`로 바로 본다):**
  - `H:\source\repos\PLATiNA LAB-unity-il2cpp\src_dummy\Main` (`Il2CppPlatinaLab.Main.dll`)
  - `H:\source\repos\PLATiNA LAB-unity-il2cpp\src_dummy\DataModel` (`Il2CppPlatinaLab.DataModel.dll`)
- **메서드 본문(ISIL) 보기:** MelonLoader의 `Cpp2IL.exe --game-path <게임> --exe-name "PLATiNA LAB" --output-as isil --output-to <임시>`. 인터롭·더미 DLL에는 본문이 없어 호출 관계와 분기는 이것으로 확인한다(새 빌드 이식 때 결과 화면이 멈춘 원인도 이것으로 찾았다).
- **Addressables 카탈로그:** `H:\steam\steamapps\common\PLATiNA LAB\PLATiNA LAB_Data\StreamingAssets\aa\catalog.bin` (키·파일명 평문 포함 — 하네스 `[Catalog]`가 기반 패턴 `FourLines_Easy.ppp` 존재와 `hwa_`+숫자 부재를 확인, 123차)
- **빌드 씬 목록:** `H:\steam\steamapps\common\PLATiNA LAB\PLATiNA LAB_Data\globalgamemanagers` (`Assets/PlatinaLab/Scenes/Menu/MainMenu.unity` 등 씬 경로 평문 — 하네스 `[Scene]`이 오프라인 프롤로그 스킵 대상 `MainMenu`를 확인, 124차)
- **실행 로그:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\logs\`
- **런타임 데이터 경로 (게임 폴더 기준):** `hwa\`(커스텀 곡), `SaveCustomKey\config.txt`(설정 핫리로드), `UserData\PLATiNALAB\song_ids.json`(곡 ID 영속화)·`song_ownership.json`(공식 곡 보유·해금 기록, 19차) — 둘 다 `JsonMapFile`로 임시 파일 교체 저장·`.bak` 직전본·손상 시 `.corrupt` 보관·시작 때 잠겨 못 읽으면 덮어쓰지 않음(62차) — ·`ChartDump\`·`CustomCharts\`
- **오프라인 인터롭 하네스:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\interop-harness` (`dotnet run -c Release [-- interop|logic|mod]`, 종료 코드 0 = 통과)
- **후킹 명세서:** [docs/hooks.md](../hooks.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\hooks.md`)
- **차트(PPP JSON) 형식 & 커스텀 차트 사용법:** [docs/chart_format.md](../chart_format.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\chart_format.md`)
- **업데이트 내성 감사 & 감사 이력:** [docs/update_resilience_audit.md](../update_resilience_audit.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\update_resilience_audit.md`)
- **변경 이력:** [CHANGELOG.md](../../CHANGELOG.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\CHANGELOG.md`)
