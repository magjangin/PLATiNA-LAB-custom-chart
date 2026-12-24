# PLATiNA LAB-unity-il2cpp — 빌드 · 배포 · 릴리스 규칙

> `AGENTS.md`에서 분리한 원문입니다 (내용 무손실). 허브: [AGENTS.md](../../AGENTS.md)

## 6. 빌드 명령 및 Mods 배포 경로
- **빌드 명령:**
  ```powershell
  dotnet build "H:\source\repos\PLATiNA LAB-unity-il2cpp\mod\PLATiNALAB.Mod.csproj" -c Release
  ```
  (다른 경로에 게임이 있으면 `-p:GameRoot="C:\...\PLATiNA LAB"` 지정)
- **배포 경로:** `PostBuild`가 `$(GameRoot)\Mods\PLATiNALAB.Mod.dll`로 자동 복사 (게임 실행 중 잠김 시 경고 후 계속).
- **오프라인 하네스:** `dotnet run --project "H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\interop-harness" -c Release`
- **무인 실기 점검 (v1.9.0부터):** `powershell -NoProfile -ExecutionPolicy Bypass -File "H:\source\repos\PLATiNA LAB-unity-il2cpp\tools\smoke.ps1"` — 게임을 켜서 타이틀 → 선곡 → 커스텀 곡 → 결과 → 다시 하기 → 공식 곡까지 돌고 게임을 끈다. 종료 코드 0 통과 / 1 실패 / 2 시간 초과 / 3 게임이 꺼짐 / 4 시작 실패.
  - 설정의 `SmokeTest`만 켰다가 되돌린다. 오프라인·오토 플레이·올 퍼펙트 끔은 이번 실행의 메모리에만 적용된다(`ModConfig.ForceSmokeSettings`). 서버로는 아무것도 보내지 않는다.
  - 창을 맨 뒤에 두고 소리와 키보드·마우스 입력을 잠그므로 도는 동안 PC를 써도 된다. 앞에서 보고 싶으면 `-Front`. 이 게임의 메뉴는 창이 뒤에 있어도 키를 받으므로 입력 잠금을 빼면 안 된다.
  - 커스텀 곡이 `hwa`에 하나는 있어야 하고, 공식 곡은 `song_ownership.json`에 보유로 기록된 기반 곡만 친다(없으면 건너뛰고 그렇게 적는다).
- **릴리즈 배포 (v1.2.0부터):** `Core.cs`의 `MelonInfo` 버전과 `CHANGELOG.md`를 갱신·커밋한 뒤 `tools\release.ps1`(검증) → `tools\release.ps1 -Publish`(태그 `v<버전>` + `gh release create`로 `PLATiNALAB.Mod.dll` 직접 업로드, 업로드 후 에셋 크기를 로컬 DLL과 대조 — 55차). 하네스 종료 코드 0이 아니면 중단한다. 릴리즈 에셋에는 순수 모드 DLL만 올리고 게임 파일·디컴파일 코드는 넣지 않는다. 게임을 업데이트해 재검증하면 `TestedBuildId`·`TestedGameAssemblySize`와 README·CHANGELOG의 검증 기준 빌드를 함께 갱신한다.
- **Git 원격:** `origin` = https://github.com/magjangin/PLATiNA-LAB-custom-chart (public), `local` = `H:\local-repos\PLATiNA LAB-unity-il2cpp.git` (로컬 백업). 커밋은 둘 다에 푸시한다. `release.ps1 -Publish`의 태그는 `gh release create --target main`이 **origin에만** 만든다 → 배포 뒤 `git fetch origin --tags`로 받아 `git push local v<버전>`으로 백업 미러에도 올린다 (125차, v1.7.1부터 이 순서로 확인). `dummy_dll/`, `src_dummy/`, `slices/`, `logs/`, `.reatool/`, `mod/bin|obj`는 `.gitignore`로 제외.

---

## GitHub 릴리스 배포 규칙

- **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
- 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (2026-12-01 사용자 지시)
- **버전 롤오버 규칙:** `major.minor.patch`에서 마지막 패치 번호가 50 이상이 되면 마이너 버전을 올리고 패치를 0으로 초기화한다(예: `1.5.70` → `1.6.0`, `tools/release.ps1`가 50 이상이면 게시를 차단). (2026-12-16 사용자 지시)
