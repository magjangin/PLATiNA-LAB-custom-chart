# PLATiNA LAB-unity-il2cpp — 대상 게임 버전 · 환경 · 산출물 경로

> `AGENTS.md`에서 분리한 원문입니다 (내용 무손실). 허브: [AGENTS.md](../../AGENTS.md)

## 1. 대상 게임 버전 & 환경 정보
- **게임명:** PLATiNA LAB (Steam App ID: `3430470`)
- **Steam Build ID / 지문:** `26909943` / `GameAssembly.dll` `107,589,120`바이트 (`ModHealth`가 `appmanifest_3430470.acf`의 `buildid`와 실제 파일 크기를 이중 확인 — `.acf` 자동 업데이트 차단·DepotDownloader 복사본 환경 대비)
- **버전 고정 여부 (2026-12-17 실측):** 고정하지 않음. `appmanifest_3430470.acf`는 `buildid`·`TargetBuildID` 모두 `26909943`, `AutoUpdateBehavior` `0`(항상 최신 유지)이고 읽기 전용 속성도 없다 → 스팀이 패치를 받으면 바로 바뀐다. 업데이트를 막아야 하면 `.acf`를 읽기 전용으로 두거나 DepotDownloader로 `26909943` 사본을 따로 받아 쓴다. 바뀌었는지는 시작 로그 `[Health]` 두 줄(빌드 ID·`GameAssembly.dll` 크기)과 하네스 `[Fingerprint]`로 확인한다.
- **새 빌드 (2026-12-23 20:32, 스팀 자동 업데이트):** `27621406` / `GameAssembly.dll` `110,165,504`바이트 / SHA-256 `1817e9b6742ca3ed1e6d43f4347789fe4a51e20838e4cd7f6d447a249e6df6b0`. 모드는 아직 이 빌드에 이식하지 않았다([next-steps.md](next-steps.md) 맨 위). 게임 폴더의 `Il2CppAssemblies`는 2026-11-30에 만든 옛 빌드 것이고, 게임을 한 번 켜면 새 빌드 기준으로 바뀐다.
- **Unity 버전:** `6000.3.28f1`
- **스크립팅 백엔드:** IL2CPP (metadata v39)
- **모드 로더:** MelonLoader 0.7.3 Open-Beta (`net6` 런타임)

---

## 2. 디컴파일 & 덤프 산출물 경로
- **Dummy DLL 원본:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\dummy_dll`
- **MelonLoader Interop 어셈블리:** `H:\steam\steamapps\common\PLATiNA LAB\MelonLoader\Il2CppAssemblies`
- **`ilspycmd` 디컴파일 소스 코드:**
  - `H:\source\repos\PLATiNA LAB-unity-il2cpp\src_dummy\Main` (`Il2CppPlatinaLab.Main.dll`)
  - `H:\source\repos\PLATiNA LAB-unity-il2cpp\src_dummy\DataModel` (`Il2CppPlatinaLab.DataModel.dll`)
- **Addressables 카탈로그:** `H:\steam\steamapps\common\PLATiNA LAB\PLATiNA LAB_Data\StreamingAssets\aa\catalog.bin` (키·파일명 평문 포함 — 하네스 `[Catalog]`가 기반 패턴 `FourLines_Easy.ppp` 존재와 `hwa_`+숫자 부재를 확인, 123차)
- **빌드 씬 목록:** `H:\steam\steamapps\common\PLATiNA LAB\PLATiNA LAB_Data\globalgamemanagers` (`Assets/PlatinaLab/Scenes/Menu/MainMenu.unity` 등 씬 경로 평문 — 하네스 `[Scene]`이 오프라인 프롤로그 스킵 대상 `MainMenu`를 확인, 124차)
- **실행 로그:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\logs\`
- **런타임 데이터 경로 (게임 폴더 기준):** `hwa\`(커스텀 곡), `SaveCustomKey\config.txt`(설정 핫리로드), `UserData\PLATiNALAB\song_ids.json`(곡 ID 영속화)·`song_ownership.json`(공식 곡 보유·해금 기록, 19차) — 둘 다 `JsonMapFile`로 임시 파일 교체 저장·`.bak` 직전본·손상 시 `.corrupt` 보관·시작 때 잠겨 못 읽으면 덮어쓰지 않음(62차) — ·`ChartDump\`·`CustomCharts\`
- **오프라인 인터롭 하네스:** `H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\interop-harness` (`dotnet run -c Release`, 종료 코드 0 = 통과)
- **후킹 명세서:** [docs/hooks.md](../hooks.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\hooks.md`)
- **차트(PPP JSON) 형식 & 커스텀 차트 사용법:** [docs/chart_format.md](../chart_format.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\chart_format.md`)
- **업데이트 내성 감사 & 감사 이력(1~125차):** [docs/update_resilience_audit.md](../update_resilience_audit.md) (`H:\source\repos\PLATiNA LAB-unity-il2cpp\docs\update_resilience_audit.md`)
