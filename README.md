[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# PLATiNA LAB Custom Chart Mod

[PLATiNA LAB](https://store.steampowered.com/app/3430470/)에 커스텀 곡·차트를 넣는 MelonLoader 모드입니다.
게임 폴더의 `hwa\` 폴더에 곡 폴더를 넣으면 선곡 화면에 **CUSTOM** 카테고리가 생기고, 그 안에서 자작 차트를 자작 음원·BGA·커버와 함께 플레이할 수 있습니다.

> 비공식 팬 모드입니다. 게임 파일이나 디컴파일 코드는 이 저장소에 포함되어 있지 않습니다.
> 커스텀 곡은 서버에 기록을 보내지 않고 로컬에서만 처리되며, 원곡 기록·랭킹에는 영향을 주지 않습니다.

## 기능

- **CUSTOM 카테고리** — 선곡 화면에 파란 `CUSTOM` 탭을 추가합니다.
- **폴더 기반 커스텀 곡** — `hwa\<곡폴더>\`마다 곡 하나. 제목·아티스트·BPM·난이도·레벨을 `info.txt`로 지정합니다.
- **미디어 교체** — 커버 이미지, 미리듣기·인게임 BGM(`music.ogg`/`music.wav`), BGA(`video.mp4`)를 교체합니다.
- **곡 길이 자동 맞춤** — 음원/영상 길이를 읽어 차트 끝 위치를 늘려서, 곡이 끝까지 재생된 뒤 결과 화면으로 넘어갑니다.
- **오프라인 세션** — 커스텀 곡의 게임 시작·종료 서버 요청을 로컬 처리해서 결과 화면까지 정상 진행됩니다.
- **오프라인 독립 실행 모드 (선택, 기본 꺼짐)** — `OfflineMode=1`이면 스팀 클라이언트·로그인·게임 서버 없이 실행합니다. 공식 곡의 보유·해금 상태는 스팀으로 온라인 실행했을 때 기록한 값을 그대로 씁니다(보유하지 않은 곡은 열리지 않습니다). 아래 [오프라인 독립 실행 모드](#오프라인-독립-실행-모드) 참고.
- **기존 곡 차트 덮어쓰기** — 원본 차트를 JSON으로 덤프하고, 수정한 JSON으로 교체할 수 있습니다(핫리로드).
- **실시간 판정바 & 키뷰어 오버레이** — 세로/가로 판정바, FAST/SLOW ms 오차 표시, 키 입력 반응 키뷰어를 인게임 오버레이로 제공합니다. 방금 난 판정은 잠깐 밝게 보이고, 뗀 키는 남은 빛이 짧게 빠집니다(v1.10.0).
- **오토 플레이 & 올 퍼펙트 지원** — 커스텀 곡 전용 오토 플레이와 올 퍼펙트(PERFECT HIGH) 조작을 지원합니다. 오토 플레이는 오프라인 모드의 공식 곡에서도 동작합니다.
- **다국어 및 중국어 완벽 지원** — UTF-8, 중국어 GBK(CP936)/Big5, 일본어 Shift-JIS, 한국어 CP949 자동 감지, 중국어 키워드(歌名/曲师/谱师/难度 등) 및 파일명(封面/曲绘/音乐 등)을 완벽 지원합니다.
- **영문 띄어쓰기 자동 정규화** — 영문 축약형의 비정상 공백(`you'  re` → `you're`, `don ' t` → `don't`)을 자동 교정합니다.
- **안정성 및 메모리 관리** — 커버 텍스처 LRU 캐시 및 IL2CPP 메모리 스트림 명시적 해제로 VRAM/RAM 누수를 원천 방지합니다.

## 환경

| 항목 | 버전 |
| --- | --- |
| 게임 | PLATiNA LAB (Steam App ID `3430470`, Build ID `27621406`) |
| 엔진 | Unity `6000.3.28f1`, IL2CPP |
| 모드 로더 | MelonLoader `0.7.5` 또는 `0.7.3` (net6) |

## 설치

1. 게임에 [MelonLoader 0.7.5](https://github.com/LavaGang/MelonLoader/releases)를 설치하고 게임을 한 번 실행합니다(Il2Cpp 어셈블리 생성).
2. [Releases](https://github.com/magjangin/PLATiNA-LAB-custom-chart/releases)에서 최신 `PLATiNALAB.Mod.dll`을 받아 `<게임 폴더>\Mods\`에 넣습니다. (직접 빌드하려면 아래 [빌드](#빌드) 참고)
3. 게임을 실행하면 `<게임 폴더>\hwa\` 폴더와 샘플 곡이 생성됩니다.

> **안내 (2026-12-23):** 같은 날 배포된 게임 업데이트(Build ID `27621406`)부터는 **v1.8.0 이상**이 필요합니다. v1.7.4 이하는 새 빌드에서, v1.8.0은 옛 빌드(`26909943`)에서 동작하지 않습니다.

변경 내역은 [CHANGELOG.md](CHANGELOG.md)에 있습니다. 모드는 특정 게임 빌드에서 검증했으므로, 게임이 업데이트됐다면 [게임이 업데이트됐을 때](#게임이-업데이트됐을-때)를 먼저 보세요.

## 지원 형식과 제한

| 항목 | 지원 | 제한 |
| --- | --- | --- |
| 음원 | `music.ogg`(Ogg Vorbis) 또는 `music.wav` | 길이를 읽을 수 있어야 곡이 끝까지 재생됩니다. Opus·MP3는 길이를 못 읽어 곡이 중간에 끝날 수 있고, 경고 로그가 남습니다. |
| 영상(BGA) | `video.mp4` | `moov`가 읽히는 일반 MP4. 길이 미정(fragmented) MP4는 길이를 못 읽습니다. |
| 커버 | PNG, JPG | — |
| 차트 | PPP JSON, BMS(`.bms/.bme/.bml/.pms`) | BMS의 BPM 변속(`03`·`08`)·박자 변경(`#mmm02`)·정지(`#STOPxx`)를 지원합니다(v1.9.0). `#RANDOM`/`#IF`/`#ELSE`(중첩 포함)는 항상 1번 분기(`#SETRANDOM N` 지정 시 `N`번 분기)만 변환. |
| 판정 | 4레인 FourLines | 피치 노트 판정은 인게임 미확인. |

`info.txt`와 곡 폴더 구성을 바꾸면 **게임을 다시 시작**해야 반영됩니다(곡 목록은 시작할 때 한 번 읽습니다). 차트(JSON/BMS)·음원·영상·커버 파일 수정은 재시작 없이 다음 플레이에 반영됩니다.

## 문제 해결

| 증상 | 확인 |
| --- | --- |
| 선곡 화면에 CUSTOM 탭이 없다 | `MelonLoader\Latest.log`에서 `[Health]`와 `[Init]` 줄을 보세요. `필수 패치 누락`이면 게임 업데이트로 커스텀 곡 주입이 꺼진 것입니다. |
| 곡이 BGM/BGA 중간에 끝난다 | 로그의 `음원 길이를 읽지 못했습니다` 경고를 확인하세요. Ogg Vorbis 또는 WAV로 변환하면 됩니다. |
| 노트가 겹친다 / 일부만 나온다 | 로그의 `[BMS]` 줄(레인 매핑, `#RANDOM` 경고)을 확인하고 `info.txt`에 `lanes = 16,11,12,13`처럼 지정하세요. |
| 설정이 안 먹는다 | `[Config]` 경고(알 수 없는 키, 잘못된 값)를 확인하세요. 곡을 시작할 때마다 다시 읽습니다. |
| 곡 번호(`hwa_NNN`)가 바뀌었다 | `UserData\PLATiNALAB\song_ids.json`에 폴더 이름별로 저장됩니다. 폴더 이름을 바꾸면 새 곡으로 취급됩니다. |
| 오프라인 모드에서 공식 곡이 잠겨 있다 | 보유 기록(`UserData\PLATiNALAB\song_ownership.json`)에 없는 곡입니다. `OfflineMode=0`으로 스팀 온라인 실행 후 선곡 화면을 한 번 열면 보유한 곡이 기록됩니다. 로그의 `[Ownership]` 줄을 확인하세요. |
| 오프라인 모드에서 메뉴 종료가 안 된다 | 로그인 전(시작 후 최대 3분)이나 서버 오류를 막은 직후 15초 동안은 게임이 스스로 꺼지지 않도록 종료를 막습니다(`[SteamBypass] Application.Quit() 차단`). 잠시 뒤 다시 종료하세요. |
| 원인을 더 자세히 보고 싶다 | `config.txt`에서 `DiagnosticLogs=1`로 켜고 다시 실행하세요. |

## 커스텀 곡 만들기

```
PLATiNA LAB\
└─ hwa\
   └─ my_song\
      ├─ info.txt          곡 정보 (필수)
      ├─ chart_easy.json   난이도별 차트 (없으면 템플릿 자동 생성)
      ├─ chart_hard.json
      ├─ music.ogg         BGM / 미리듣기 (audio.ogg, 音乐.ogg, music.wav 등도 가능. 같은 이름이면 .ogg 우선)
      ├─ video.mp4         BGA (bga.mp4, 视频.mp4 도 가능)
      └─ cover.png         커버 (thumbnail.png, 封面.png, 曲绘.png 도 가능)
```

곡 폴더는 `UserData\PLATiNALAB\song_ids.json`에 폴더명별로 영속 번호가 기록되어 `hwa_001`, `hwa_002` … 의 ID가 붙습니다(폴더를 추가·삭제해도 기존 곡 ID가 밀리지 않습니다).

### info.txt

`키 : 값` 또는 `키 = 값` 형식입니다(중국어·일본어 전각 기호 `：`, `＝` 및 전각 쉼표 `，`, `、`, 반각 쉼표 `,`와 전각 난이도/`lanes` 값 모두 지원). 키 안의 공백(반각·전각·탭)은 무시합니다(`곡 제목` = `곡제목`, v1.5.27). macOS NFD로 풀린 한글 BMS 파일명과 `._*` 부속 파일도 안전하게 처리하며, 한국어, 영어, 중국어를 모두 지원하고 비워 둔 제목·아티스트·BPM·레벨은 같은 폴더 BMS 헤더(`#TITLE`, `#ARTIST`, `#BPM`, `#PLAYLEVEL`)에서 자동으로 채웁니다.

```
title  : My Song
artist : someone
bpm    : 150
난이도 : easy, hard
easy   = 3
hard   = 9
patterner : me
```

| 지원 키워드 (다국어) | 설명 |
| --- | --- |
| `title` / `곡 제목` / `歌名` / `曲名` / `标题` | 곡 제목 |
| `artist` / `아티스트` / `曲师` / `作曲` / `艺术家` / `作者` | 아티스트 |
| `bpm` | BPM. 없으면 폴더 안 `.bms`의 `#BPM`을 사용 |
| `난이도` / `difficulty` / `difficulties` / `难度` | 쉼표로 구분한 난이도 목록 (`easy`, `hard`, `简单`, `困难` 등) |
| `<난이도>` | 해당 난이도의 레벨 (예: `easy = 5`, `简单 = 8`) |
| `level` | 난이도별 레벨을 적지 않은 난이도 모두에 쓸 기본 레벨 (예: `level = 7`). 우선순위: `<난이도>` → `level` → BMS `#PLAYLEVEL` → 1 |
| `patterner` / `패턴제작자` / `채보` / `谱师` / `谱面` | 패턴 제작자 |
| `lanes` / `레인` / `轨道` / `键位` / `按键` | BMS 레인 1~4에 대응하는 채널 (예: `16,11,12,13`) |

사용 가능한 게임 난이도 이름은 `easy`, `hard`, `over`, `plus`, `testpattern` 입니다.
그 밖의 이름(`normal`, `简单`, `困难`, `专家`, `进阶` 등)은 정규화 및 유효 난이도로 자동 매핑됩니다.

### 차트 (JSON / BMS)

- **JSON 차트**: 게임의 PPP 형식 JSON. `chart_<난이도>.json` → `chart.json` 순서로 찾고, 없으면 템플릿을 만들어 줍니다.
- **BMS 차트**: 곡 폴더에 `.bms/.bme/.bml/.pms`가 있으면 매 플레이마다 변환하여 사용합니다 (핫리로드).
  - 난이도별 파일: 파일명에 난이도 이름(`song_hard.bms`, `song[HD].bms`, `曲_困难.bms` 등)이 든 BMS를 쓰고, 없으면 이름순 첫 BMS를 씁니다. 영문 이름·별칭(`ez`, `hd`, `ex`, `sp` 등)은 `_`, `[`, 공백, 숫자 등으로 나뉜 **낱말 전체**가 같아야 합니다(`next.bms`의 `ex`는 해당 없음). 정확한 난이도 이름이 별칭보다 우선합니다.
  - `#WAV` 키음 이름으로 노트 역할을 지정합니다:
    - 단노트: `ShortNote.wav`, `단노트`, `单点`
    - 롱노트 시작: `LongNote 홀드 시작.wav`, `hold 시작.wav`, `HoldStart`, `长条开始`, `长按开始`
    - 롱노트 끝: `LongNote 홀드 끝.wav`, `HoldEnd`, `长条结束`, `长按结束`
    - 피치 노트: `PitchNote.wav`, `피치`, `滑音`, `音高`
  - `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`(`#IFEND`)/`#ENDRANDOM`: 중첩 분기를 지원하며 `#RANDOM`은 **1번 분기**(`#SETRANDOM N` 지정 시 `N`번 분기)만 변환합니다.

## 설정 파일 (SaveCustomKey/config.txt)

게임을 1회 실행하면 `<게임 폴더>\SaveCustomKey\config.txt`가 생성됩니다.
곡을 시작할 때마다 다시 읽으므로 게임을 재시작하지 않아도 즉시 반영됩니다.

```ini
# 오토 플레이 (1 = 켜짐, 0 = 꺼짐, 开/关)
# 커스텀 곡과 오프라인 모드(OfflineMode=1)에서만 동작합니다.
AutoPlay=0

# 올 퍼펙트 판정 조작 (1 = 켜짐, 0 = 꺼짐)
# 서버 랭킹 보호를 위해 hwa 커스텀 곡에서만 동작합니다.
AllPerfect=0

# 판정바·키뷰어 크기 배율 (기본 1, 0.5~4). 4K 등에서 작으면 2 정도로
OverlayScale=1

# 실시간 판정바 표시
EnableJudgmentBar=1
JudgmentBarVertical=1
JudgmentBarSide=Center

# 키를 눌렀을 때 색 (일반 노트 키, #RGB/#RGBA/#RRGGBB/#RRGGBBAA/R,G,B,A/색 이름 지원)
EnableKeyViewer=1
KeyViewerPressedColor=#26BFD9D9

# 오프라인 독립 실행 모드 (기본 0 = 꺼짐, 게임 시작 시에만 읽음)
OfflineMode=0
OfflineNickname=PLAYER
# 64비트 스팀 ID 숫자 또는 GUID 모두 가능
OfflineUserId=76561197960265729

# 진단용 상세 로그 패치 (기본 0 = 꺼짐, 문제 조사 시에만 1)
DiagnosticLogs=0

# 무인 실기 점검 (기본 0 = 꺼짐, 게임 시작 시에만 읽음). 개발용이며 tools\smoke.ps1이 켰다가 되돌립니다.
SmokeTest=0
```

값 뒤에 공백을 두고 `#` 또는 `//`로 줄 끝 주석을 달 수 있고(`AutoPlay=1 # 켜기`), 전각 `＝`도 구분자로 인식합니다 (v1.5.23). 키 안의 공백은 무시하고(`Auto Play` = `AutoPlay`), 전각 공백 뒤의 `#`도 주석으로 봅니다 (v1.5.28).

이미 있는 `config.txt`에는 새 키가 자동으로 추가되지 않습니다. 필요한 줄만 직접 추가하세요(없으면 기본값).

## 오프라인 독립 실행 모드

`OfflineMode=1`로 켜고 게임을 다시 시작하면 아래가 동작합니다. 끄면(기본) 스팀·서버는 게임 원본 그대로이고 커스텀 곡만 로컬 처리합니다.

| 항목 | 동작 |
| --- | --- |
| 스팀 SDK·로그인 | `SteamAPI.Init` 등과 로그인 절차를 로컬 성공으로 처리합니다. 닉네임·ID는 `OfflineNickname`/`OfflineUserId`. |
| 게임 기록 | **모든 곡**의 시작·결과를 로컬 처리합니다. 서버로 기록을 보내지 않으므로 공식 랭킹·기록에 남지 않습니다. |
| 공식 곡 보유·해금 | 온라인(`OfflineMode=0`) 실행 때 게임이 실제로 답한 값을 `UserData\PLATiNALAB\song_ownership.json`에 기록해 두고 그대로 재현합니다. 기록이 없는 곡은 잠긴 상태입니다. |
| 서버 오류 팝업·강제 종료 | 점검·미로그인·치명적 서버 오류 팝업을 막고, 그 직후 15초와 로그인 전의 `Application.Quit`만 막습니다. 평소 메뉴의 종료는 그대로 됩니다. |
| 스토리·튜토리얼 | 프롤로그·튜토리얼을 건너뜁니다. |
| 씬 전환 커튼 | 서버 응답이 없어 닫힌 채 남는 `ACCESSING..` 커튼을 정리합니다. |

권장 순서: 스팀으로 `OfflineMode=0` 실행 → 선곡 화면에서 곡 목록을 한 번 표시 → 게임 종료(기록 저장) → `OfflineMode=1`로 바꾸고 실행.

## 기존 곡 차트 덮어쓰기

1. `UserData\MelonPreferences.cfg`의 `[PLATiNALAB]`에서 `DumpCharts = true`로 켭니다.
2. 곡을 플레이하면 `UserData\PLATiNALAB\ChartDump\{곡ID}__{패턴}.json`이 저장됩니다.
3. 수정한 파일을 `UserData\PLATiNALAB\CustomCharts\`에 같은 이름으로 넣으면 다음 플레이부터 교체됩니다.

## 빌드

.NET 6 SDK가 필요합니다:

```powershell
dotnet build mod\PLATiNALAB.Mod.csproj -c Release
```

게임이 다른 경로에 설치되어 있으면 `-p:GameRoot="C:\...\PLATiNA LAB"`로 덮어쓸 수 있습니다. 빌드가 끝나면 DLL이 `<GameRoot>\Mods\`로 자동 복사됩니다(게임이 실행 중이면 경고만 남기고 빌드는 계속됩니다).

### 배포 (유지보수자용)

`Core.cs`의 `MelonInfo` 버전과 `CHANGELOG.md`를 먼저 갱신한 뒤 커밋하고:

```powershell
.\tools\release.ps1            # 빌드 + 하네스 검증
.\tools\release.ps1 -Publish   # 위 + 태그(v<버전>)와 GitHub 릴리즈 게시 (gh 필요)
```

릴리즈 에셋은 모드 DLL(`PLATiNALAB.Mod.dll`) 하나뿐이며 게임 파일이나 디컴파일 코드는 포함되지 않습니다.

## 게임이 업데이트됐을 때

모드는 특정 게임 빌드(Build ID `27621406`, `GameAssembly.dll` 110,165,504바이트)에서 검증했습니다. 업데이트 후에는 시작할 때 `MelonLoader\Latest.log`의 `[Health]` 줄이 상태를 알려 줍니다.

- `게임 빌드 ...와 다릅니다` / `GameAssembly.dll ...바이트와 다릅니다`: 게임이 바뀐 것입니다. 모드를 다시 빌드하세요(이름·시그니처 변경은 대부분 컴파일 오류로 드러납니다).
- `필수 패치 누락` 또는 `[HookGuard] ... 훅을 끕니다`: 해당 기능(또는 커스텀 곡 주입)이 자동으로 꺼지고 게임 원본 동작은 유지됩니다. 일반 곡 플레이는 영향이 없도록 설계했습니다.
- `[Init] ... 실패`: 해당 초기화 단계만 건너뛴 것입니다.

게임 없이 먼저 확인하려면 `tools/interop-harness`에서 `dotnet run -c Release`를 실행하세요 (종료 코드 0 = 통과. 훅 대상·인자 바인딩·JIT 바인딩·필드 레이아웃·리플렉션 폴백 이름·HookGuard 키·`[ModHelpers]` 단위 검증·오프라인 전용 패치 게이트까지 확인). 자세한 확인 순서는 [`docs/update_resilience_audit.md`](docs/update_resilience_audit.md)에 있습니다.

## 저장소 구성

| 경로 | 내용 |
| --- | --- |
| `mod/` | 모드 소스코드 |
| `tools/interop-harness/` | 게임 없이 인터롭 어셈블리·훅 대상을 검증하는 오프라인 도구 |
| `tools/smoke.ps1` | 게임을 켜서 타이틀→선곡→커스텀→다시 하기→공식 곡까지 점검하는 무인 실기 스크립트 |
| `tools/release.ps1` | Release 빌드·하네스 검증·GitHub 릴리즈(`PLATiNALAB.Mod.dll` 직접 첨부) 스크립트 |
| `docs/update_resilience_audit.md` | 업데이트 내성 감사 기록과 게임 업데이트 후 확인 순서 |
| `docs/chart_format.md` | 차트(PPP JSON) 형식 및 BMS 변환 규칙 상세 |
| `docs/hooks.md` | 후킹 대상 메서드 명세서 |
| `docs/handover/` | 아키텍처 규칙(`architecture-and-conventions.md`), 실패 기록(`dead-ends.md`), 실기 확인 목록(`next-steps.md`) |
| `CHANGELOG.md` | 버전별 변경 이력 및 검증 기준 게임 빌드 기록 |
| `AGENTS.md` | 개발 인수인계 허브 (대상 빌드, 경로, 핵심 훅, 배포 규칙) |
