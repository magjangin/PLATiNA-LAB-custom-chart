[한국어](chart_format.md) · [English](../docs-en/chart_format.md) · [日本語](../docs-ja/chart_format.md) · [简体中文](../docs-zh-CN/chart_format.md)

# PLATiNA LAB 차트(PPP) 형식 & 커스텀 차트 사용법

초기 덤프 실측: 2026-10-30, `FourLines_Easy` (`Build 25981392`), 현재 검증 기준: `Build 27621406` (v1.10.0).

## 사용법
1. `UserData\MelonPreferences.cfg`의 `[PLATiNALAB]` 섹션에서 `DumpCharts = true`로 설정한 뒤 원하는 곡을 한 번 플레이 → `UserData\PLATiNALAB\ChartDump\{패턴키}.json` 생성 (MelonLoader 로그에 `원본 차트: {패턴키}` 출력)
2. 그 파일을 복사해서 수정 → `UserData\PLATiNALAB\CustomCharts\{패턴키}.json` 으로 저장
3. 같은 곡/난이도를 플레이하면 교체됨 (로그: `커스텀 차트 적용`). 파일은 매 플레이마다 다시 읽으므로 게임 재시작 불필요.
   - 원래대로 돌리려면 CustomCharts의 파일을 지우거나 이름을 바꾼다.

패턴키 = `{곡ID}__{FilePath 파일명}`. 예: `wits_biz__FourLines_Easy`. (파일명만으로는 여러 곡이 겹친다)
커스텀 곡(`hwa\<곡폴더>\`)은 곡 폴더 안의 `.bms/.bme/.bml/.pms` 또는 `chart_<난이도>.json` / `chart.json`을 사용하며, 둘 다 없으면 첫 노트만 남긴 템플릿 차트가 자동 생성된다.

## JSON 구조 (System.Text.Json, camelCase)
```json
{
  "initialBpm": 165,
  "ignoreShifts": false,
  "bars":   {},            // { "마디번호": {"numerator":3,"denominator":4} } 그 마디만 박자 변경 (다음 마디는 4/4)
  "bpms":   {},            // { "위치": bpm } BPM 변속
  "stops":  {},            // 게임이 읽지 않는 칸 (정지는 아래 "정지" 참고)
  "scrolls": {},
  "bgms": [{"position":1, "sound":"lolikami_165bpm.fmod.ogg", "column":4}],
  "bgaPosition": 0,
  "notes": [
    {"startPosition":2.5, "endPosition":null, "ticks":null, "keys":[1], "key":1, "sound":"", "type":0},
    {"startPosition":4, "endPosition":4.25, "ticks":[4,4.0625,4.125,4.1875], "keys":[1], "key":1, "sound":"", "type":0}
  ],
  "sections": [{"name":"NOTES","startPosition":0}],
  "endPosition": 81
}
```

## 위치(position) 단위
- `마디번호 + 마디 내 비율` (double). 4/4 기준 `2.25` = 2번 마디의 2번째 박.
- BGM은 `position: 1`에서 시작 → 1번 마디 시작이 음원 0초.
- 4/4, BPM 고정일 때 초 환산: `(position - 1) × 4 × 60 / bpm`.
  (BMS tick 환산과 같음: 1마디 = 4박 = 240/bpm 초)

## 구간(sections)
- 선곡 화면의 구간 막대와 결과 화면의 구간별 성적에 쓰인다. 판정·박자에는 영향이 없다.
- `name`은 게임의 구간 종류 이름(`NOTES`, `DRILL`, `JACKS`, `BASS`, `STREAM`, `LONG`, `CHAOS`, `DOUBLE`, `STAIR`, `POLY`, `MIX`, `TRICK`, `SWING`), `startPosition`은 시작 위치(마디).
- 빌드 `27621406`의 공식 곡은 구간이 5개다. 커스텀 차트의 구간이 그보다 적으면 모드가 가장 긴 구간부터 반으로 나눠 수를 맞춘다(v1.8.0). BMS는 구간이 없으므로 `NOTES` 5개가 된다.

## 노트
- `key`: 레인 1~4 (FourLines 기준). `keys`는 같은 값의 배열(동시 입력용으로 보임) — 둘 다 맞춰 적는다.
- 롱노트: `endPosition`에 끝 위치, `ticks`에 판정 틱 위치 목록. 실측 원본은 시작부터 끝 직전까지 1/16마디 간격.
- 단노트: `endPosition`·`ticks` 모두 `null`.
- `type`: 실측 원본은 전부 0. 다른 값의 의미는 미확인.

## BMS로 차트 만들기 (hwa\ 곡 폴더)
곡 폴더에 `.bms`(또는 `.bme/.bml/.pms`)가 있으면 JSON 차트 대신 BMS를 매 플레이마다 변환해서 쓴다(게임 재시작 불필요).
난이도별로 파일명에 난이도 이름이 들어간 BMS(`hard.bms`, `song_hard.bms` 등)를 쓰고, 없으면 이름순 첫 BMS를 쓴다.
찾는 순서는 정확한 이름 → 정규화 이름 → 별칭(`BmsConverter.DifficultyAliases`)이며, 영문 이름·별칭은 파일명의 영문 낱말(숫자·기호·공백에서 끊음) 전체와 같아야 한다. 한글·중국어 별칭은 부분 문자열로 찾는다. (2026-11-18 전에는 부분 문자열이라 over의 별칭 `ex`가 `next_hard.bms`에 걸렸다. 회귀 검사: 하네스 `[BmsFind]`.)

- 위치: `PPP position = BMS 마디 + 1 + tick / 마디 tick 수` → `time = (position - 1) × 240 / bpm`. BMS 000마디 시작 = 음원 0초.
- 노트 종류는 `#WAV` 파일 이름으로 정한다.

| WAV 파일 | PPP 노트 |
| --- | --- |
| `ShortNote.wav` (그 밖의 이름도) | 단노트 |
| `LongNote 홀드 시작.wav` → `LongNote 홀드 끝.wav` (같은 채널) | 롱노트 (`endPosition` + 1/16마디 `ticks`) |
| `PitchNote.wav` | 피치 노트 (`key: 255`, 채널 무관) |

- 표준 롱노트(`#LNTYPE 1`의 채널 51~59·61~69, `#LNOBJ`)도 지원. `#LNOBJ`는 같은 채널의 **바로 앞 단노트**만 롱노트 끝으로 늘린다 — 사이에 홀드(WAV 이름·LNTYPE 1)가 있거나 앞 노트가 없으면 짝 없는 끝으로 세어 경고만 남긴다 (v1.7.1).
- 레인: `info.txt`에 `lanes = 16,11,12,13`처럼 레인 1~4 순서의 채널을 적는다 (5개 이상 적으면 앞 4개만 쓰고 경고). 없으면 쓰인 채널을 BMSE 화면 순서(16, 11, 12, 13, 14, 15, 18, 19)로 앞에서 4개. 1P 채널에 노트가 하나도 없으면 2P 채널(26, 21, 22, 23, 24, 25, 28, 29) 순서로 잡고 경고한다 (v1.5.19).
- 레벨: `#PLAYLEVEL`·`info.txt` 레벨 값이 `12+`, `Lv.7`, `★5`처럼 숫자 외 문자를 포함하면 첫 숫자 덩어리를 쓴다 (1~99로 고정, v1.5.19).
- 곡 음원(`music.ogg`)을 가리키는 오디오 오브젝트 위치가 BGM 시작 위치가 된다(비오디오 채널 `03`/`04`/`06`/`07`/`08`/`09` 제외). 없으면 position 1.
- 오브젝트 ID는 2자리·3자리 모두 지원(`#WAV` 키 길이로 판단, `00`/`000` 예약 슬롯 제외). BPM 변경(`03`) 채널은 2자리 고정이며, 확장 BPM(`08`)·STOP(`09`, v1.10.0부터) 채널은 3자리 `#BPMxxx`·`#STOPxxx`가 정의된 경우 선행 `000` 슬롯을 포함해 3자리/2자리를 자동 판별한다(v1.6.0).
- `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`(`#IFEND`)/`#ENDRANDOM`은 중첩 블록을 스택으로 처리하며 `#RANDOM`은 **1번 분기**, `#SETRANDOM N`은 지정된 `N`번 분기(유효하지 않으면 1번 분기)만 변환한다 (경고 로그). 건너뛴 `#IF` 내부의 `#RANDOM`/`#ENDRANDOM`은 바깥 분기 스택과 격리된다. `#ELSE`는 같은 블록의 앞 분기가 골라지지 않았을 때만 들어간다. `#SWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW`도 같은 방식으로 1번(`#SETSWITCH N`이면 `N`번) `#CASE`부터 `#SKIP`까지만 읽고, 맞는 것이 없으면 `#DEF`를 읽는다(v1.13.7).
- 같은 위치·같은 레인에 겹친 노트는 하나로 합친다 (경고 로그). 단노트와 롱노트 시작이 겹치면 롱노트(더 긴 쪽)를 남긴다.
- `#BPM`이 0 이하이면 무시하고 기본 130을 쓴다.
- 곡 끝(`endPosition`)은 음원·영상 길이 + 1초까지 늘리며, 이때 BPM 변속(`bpms`)·박자 변경(`bars`)·정지를 구간별로 반영한다.
- 음원 길이는 Ogg Vorbis와 WAV만 읽는다. 읽지 못하면 경고 로그가 나오고 `endPosition`이 늘어나지 않아 곡이 중간에 끝날 수 있다.
- BPM 변경(채널 03, 08)은 `bpms`로 변환하고 노트·BGM 시작 탐색에서는 제외한다. 키음·BGA(`04`/`06`/`07`)는 미지원.
- **박자 변경(`#mmm02:0.75`)은 `bars`로 변환한다 (v1.9.0).** 위치의 소수부는 "그 마디 길이"에 대한 비율이라 노트 위치 식은 그대로다. 게임이 1/분모 박을 마이크로초 정수로 잘라 쓰므로 흔한 분모(4, 8, 16 …)부터 골라 오차가 가장 작은 분수를 쓴다. 마디마다 0.1ms까지는 오차로 두므로, 분수로 딱 떨어지지 않는 길이(예: `0.3333`)가 수백 마디 이어지면 조금씩 밀린다(900마디에 약 60ms).
- **정지(`#STOPxx n` + `09` 채널, n/192마디)는 저속 구간으로 바꾼다 (v1.9.0).** 게임 형식에 정지 칸이 없으므로 정지 자리에서 1/2048마디 뒤에 1/768마디(긴 정지는 더 길게)짜리 아주 느린 BPM 구간을 `bpms`에 넣는다. 정지 자리의 노트는 멈추기 전에 판정되고, 같은 자리의 변속은 정지보다 먼저 적용된다.
- 변환 결과는 MelonLoader 로그 `[BMS] ... 노트 N (롱 N, 피치 N), 레인 [...]`으로 확인.

## PitchNote
PPP `key`가 255인 단노트. 게임 `PatternParser.GetNotes`가 key를 그대로 `NoteEntity.HorizontalIndex`에 넣고,
`PatternPlayer.PopulateNotes`가 `HorizontalIndex == 0xFF`면 `PitchNote`, 아니면 `ShortNote(time, HorizontalIndex)`를 만든다 (GameAssembly 디스어셈블).
롱노트(`endPosition` 있음)는 피치가 될 수 없다.
