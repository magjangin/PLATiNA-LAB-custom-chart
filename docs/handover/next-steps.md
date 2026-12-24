# PLATiNA LAB-unity-il2cpp — 다음 단계 (미구현 / 인게임 확인 필요)

> `AGENTS.md`에서 2026-12-01에 분리한 원문입니다 (내용 무손실, 상대 링크만 `../../` 기준으로 보정). 허브: [AGENTS.md](../../AGENTS.md)

## 0. 새 빌드 `27621406` 이식 (2026-12-23 완료, v1.8.0)

실제 게임에서 확인한 것은 [CHANGELOG.md](../../CHANGELOG.md) 1.8.0·1.9.0 항목에 있다.

- **게임을 켜지 않고 새 인터롭 만드는 법 (다음 업데이트 때 재사용):** 게임의 `Cpp2IL.exe --game-path <게임> --exe-name "PLATiNA LAB" --output-as dummydll --use-processor attributeanalyzer,attributeinjector,callanalyzer --output-to <임시>` → `OneMoreMix-unity-il2cpp`의 `tools/InteropGen`(커밋 `3172467` 시점 소스, MelonLoader 0.7.3용. 이후 고친 것은 0.7.5용이라 빌드되지 않는다)으로 생성. 두 단계 합쳐 1분 남짓이다. 결과 폴더를 `-p:GameRoot=`와 `PLATINALAB_GAME`으로 넘기면 빌드와 하네스를 돌릴 수 있다. 메서드 본문은 `--output-as isil`로 본다.
- **업데이트 뒤 점검:** 빌드 → 하네스 → `tools\smoke.ps1`. 이식할 때 컴파일·하네스는 통과하고 실기에서만 드러난 멈춤이 셋(구간 표, 암호화 스트림, 오프라인 장착 항목), 멈추지는 않지만 기능이 빠진 것이 하나(오프라인 미리듣기) 있었다. 점검이 통과하면 7번의 "사람이 봐야 하는 것"만 남는다.

## 7. 남은 확인과 할 일

**무인 실기 점검이 매번 확인하는 것** (`tools/smoke.ps1`): 부팅과 훅 적용, 게임의 박자 계산, 타이틀·메인 메뉴, 선곡(custom 카테고리·커서·미리듣기), 커스텀 곡(BMS)의 노트·음악·BGA·판정, 결과 화면, 다시 하기, 선곡 복귀, 오프라인 공식 곡. v1.2.0~v1.7.3 동안 쌓였던 60여 개의 "인게임 확인 필요" 중 이 경로에 있는 것은 닫았고, 원문은 [ingame-check-backlog-2026-12-24.md](../archive/ingame-check-backlog-2026-12-24.md)에 있다.

**사람이 봐야 하는 것:**
- 온라인(`OfflineMode=0`) 공식 곡을 끝까지 쳐서 결과가 서버로 정상 전송되는지, 스팀 로그인과 메뉴 종료가 원본대로인지.
- 손으로 친 판정 체감, 키뷰어·판정바의 위치(하단 구간 패널과 겹치는지, 일시정지 화면 위에 남는지).
- `OfflineMode=1`에서 메뉴 종료(로그인 전 차단 안내, 서버 오류 우회 직후 두 번째 누름에 종료).
- `UserData\PLATiNALAB\CustomCharts` 덮어쓰기와 `DumpCharts`.

**할 일 후보:**
- 키뷰어가 하단 구간 패널과 겹치는 문제, 일시정지 화면 위 오버레이 표시 개선.
- BMS 키음(효과음) 지원.
