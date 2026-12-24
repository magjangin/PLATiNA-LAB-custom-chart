[한국어](PROGRESS.md) · [English](PROGRESS.en.md) · [日本語](PROGRESS.ja.md) · [简体中文](PROGRESS.zh-CN.md)

# PLATiNA LAB IL2CPP 분석 및 모드 진행 상황

## 환경 정보
- **게임명:** PLATiNA LAB (Steam App ID: `3430470`, Build ID: `27621406`)
- **Unity 버전:** 6000.3.28f1 (IL2CPP, metadata v39)
- **모드 로더:** MelonLoader 0.7.3 Open-Beta (Runtime: net6)

---

## 완료된 마일스톤
- **1~2단계 (메타데이터·디컴파일):** `dummy_dll` 및 `src_dummy` (`ilspycmd` 정적 소스) 확보 완료.
- **3~4단계 (후킹 분석 및 모드 구축):** `mod/PLATiNALAB.Mod.csproj` 빌드 및 `Mods\` 자동 배포 구축 완료.
- **커스텀 차트 & 커스텀 곡:** PPP JSON 스트림 교체, `hwa\` 폴더 기반 커스텀 곡 주입, BMS → PPP 변환(단노트/롱노트/LNOBJ/피치노트), 커버·음원(OGG/WAV)·BGA(MP4) 교체 및 길이 자동 연장 구현 완료.
- **플레이 보조 & 오버레이:** `SaveCustomKey\config.txt` 설정 핫리로드, 오토 플레이, 올 퍼펙트(커스텀 곡 전용), 판정바, 키뷰어 구현 완료.
- **오프라인 독립 실행 모드 (v1.4.0, 옵트인):** `OfflineMode=1`일 때만 스팀·로그인·서버 우회, 공식 곡 보유 판정은 온라인 기록(`song_ownership.json`) 재현. 미보유 유료 곡은 열지 않는다.
- **오프라인 검증 하네스:** `tools/interop-harness`로 인터롭 타입·`[Guarded]` JIT(115개)·`[HarmonyPatch]`(68개)·`[PatchArgs]`(71개 메서드)·`[Required]`(필수 8개 + 오프라인 필수 8개)·`[Layout]`(512개)·`[Body]`(663개 메서드, 훅 본문 76개, catch 있는 비[Guarded] 99개, 비[Guarded] NoInlining 2개)·`[Diag]`(4개)·`[Reflect]`(31개 호출부)·`[GuardKey]`(IsDisabled 107·Fail 96·Guarded 91·보고 전용 0)·`[Mark]`·`[ModHelpers]`·`[Fingerprint]`(SHA-512 포함)·`[Catalog]`(기반 패턴 파일명)·`[Scene]`(프롤로그 스킵 씬 이름)·`[SafePatch]`·`[Offline]`(오프라인 전용 패치 44개 첫 호출 게이트)·순수 로직 회귀 테스트 자동 검증 중 (새 게임 빌드 이식 완료, v1.8.0).

상세 사용법은 [README.md](README.md), 기술 인수인계 및 규칙은 [AGENTS.md](AGENTS.md)를 참고하세요.
