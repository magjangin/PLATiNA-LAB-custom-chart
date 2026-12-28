[한국어](../docs/chart_format.md) · [English](../docs-en/chart_format.md) · [日本語](../docs-ja/chart_format.md) · [简体中文](chart_format.md)

> 本文档为韩语原版的翻译。

# PLATiNA LAB 谱面（PPP）格式 & 自制谱面指南

初期转储实测：2026-10-30，`FourLines_Easy`（`Build 25981392`）；当前验证基准：`Build 27621406`（v1.10.0）。

## 用法
1. 在 `UserData\MelonPreferences.cfg` 的 `[PLATiNALAB]` 节中将 `DumpCharts = true` 后游玩一次任意曲目 → 生成 `UserData\PLATiNALAB\ChartDump\{谱面键}.json`（MelonLoader 日志输出 `원본 차트: {谱面键}`）
2. 复制并修改该文件 → 保存为 `UserData\PLATiNALAB\CustomCharts\{谱面键}.json`
3. 游玩同一曲目/难度时即会替换（日志：`커스텀 차트 적용`）。每次游玩都会重新读取文件，无需重启游戏。
   - 如需恢复原版，请删除或重命名 `CustomCharts` 中的文件。

谱面键 = `{曲目ID}__{FilePath 文件名}`。例如：`wits_biz__FourLines_Easy`。（仅靠文件名会在不同曲目间冲突）
自制曲目（`hwa\<曲目文件夹>\`）使用曲目文件夹中的 `.bms/.bme/.bml/.pms` 或 `chart_<难度>.json` / `chart.json`；若两者都不存在，则自动生成仅保留第一个音符的模板谱面。

## JSON 结构（`System.Text.Json`, camelCase）
```json
{
  "initialBpm": 165,
  "ignoreShifts": false,
  "bars":   {},            // { "小节号": {"numerator":3,"denominator":4} } 仅该小节的拍号（下一小节恢复 4/4）
  "bpms":   {},            // { "位置": bpm } BPM 变速
  "stops":  {},            // 游戏不读取（停止见下文）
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

## 位置（position）单位
- `小节号 + 小节内比例`（double）。按 4/4 拍计，`2.25` = 第 2 小节第 2 拍。
- BGM 从 `position: 1` 开始 → 第 1 小节开头对应音频 0 秒。
- 4/4 拍、固定 BPM 时的秒数换算：`(position - 1) × 4 × 60 / bpm`。
  （与 BMS tick 换算一致：1 小节 = 4 拍 = `240 / bpm` 秒）

## 区间（sections）
- 用于选曲画面的区间条和结算画面的分段成绩，不影响判定与节拍。
- `name` 是游戏的区间类型名（`NOTES`、`DRILL`、`JACKS`、`BASS`、`STREAM`、`LONG`、`CHAOS`、`DOUBLE`、`STAIR`、`POLY`、`MIX`、`TRICK`、`SWING`），`startPosition` 是起始位置（小节）。
- 版本 `27621406` 的官方曲目有 5 个区间。自制谱面的区间较少时，模组会从最长的区间开始对半拆分，直到数量一致（v1.8.0）。BMS 没有区间，因此会得到 5 个 `NOTES` 区间。

## 音符
- `key`：轨道 1~4（以 FourLines 为准）。`keys` 为相同值的数组（似乎用于同时输入）——两者需保持一致。
- 长条：`endPosition` 为结束位置，`ticks` 为判定 tick 位置列表。实测官方原谱为从起点到终点前 1/16 小节间隔。
- 单键：`endPosition` 与 `ticks` 均为 `null`。
- `type`：实测官方原谱全部为 0。其他值的含义未确认。

## 使用 BMS 制作谱面（`hwa\` 曲目文件夹）
若曲目文件夹内存在 `.bms`（或 `.bme/.bml/.pms`），则每次游玩都会转换 BMS 来替代 JSON 谱面（无需重启游戏）。
按难度使用文件名包含难度名称的 BMS（`hard.bms`、`song_hard.bms` 等），若无则按名称排序选用第一个 BMS。
查找顺序为精确名称 → 规范化名称 → 别名（`BmsConverter.DifficultyAliases`），英文名称/别名必须与文件名中的整个英文单词（按数字、符号、空格分隔）完全匹配；韩语、中文别名按子串匹配。（2026-11-18 之前因按子串匹配，`over` 的别名 `ex` 会误匹配 `next_hard.bms`。回归测试：测试台 `[BmsFind]`。）

- 位置：`PPP position = BMS 小节 + 1 + tick / 小节 tick 数` → `time = (position - 1) × 240 / bpm`。BMS 第 000 小节开头 = 音频 0 秒。
- 音符类型由 `#WAV` 文件名决定。

| WAV 文件 | PPP 音符 |
| --- | --- |
| `ShortNote.wav`（以及其他名称） | 单键 |
| `LongNote 홀드 시작.wav` → `LongNote 홀드 끝.wav`（同通道） | 长条（`endPosition` + 1/16 小节 `ticks`） |
| `PitchNote.wav` | 滑音音符（`key: 255`，无关通道） |

- 也支持标准长条（`#LNTYPE 1` 的 51~59·61~69 通道、`#LNOBJ`）。`#LNOBJ` 仅将同一通道**紧邻的前一个单键**延长为长条终点——若中间夹有长条（WAV 名称 / LNTYPE 1）或前面没有音符，则计为未配对终点并仅记录警告（v1.7.1）。
- 轨道：在 `info.txt` 中按轨道 1~4 顺序列出通道，例如 `lanes = 16,11,12,13`（若写了 5 个及以上，仅用前 4 个并警告）。未指定时按 BMSE 屏幕顺序（16, 11, 12, 13, 14, 15, 18, 19）取前 4 个已使用通道。若 1P 通道没有任何音符，则按 2P 通道（26, 21, 22, 23, 24, 25, 28, 29）顺序选取并发出警告（v1.5.19）。
- 等级：若 `#PLAYLEVEL` 或 `info.txt` 等级值包含 `12+`、`Lv.7`、`★5` 等非数字字符，则取第一段连续数字（限制在 1~99，v1.5.19）。
- 指向曲目音频（`music.ogg`）的音频对象所在位置即作为 BGM 起始位置（排除非音频通道 `03`/`04`/`06`/`07`/`08`/`09`）。若无则为 position 1。
- 对象 ID 同时支持 2 位和 3 位（根据 `#WAV` 键长度判断，排除保留槽位 `00`/`000`）。BPM 变更（`03`）通道固定为 2 位；扩展 BPM（`08`）与 STOP（`09`，自 v1.10.0 起）通道在定义了 3 位 `#BPMxxx`、`#STOPxxx` 时自动识别 3 位/2 位（包含前导 `000` 槽位，v1.6.0）。
- `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`（`#IFEND`）/`#ENDRANDOM` 使用栈处理嵌套块：`#RANDOM` 仅转换**第 1 分支**，`#SETRANDOM N` 仅转换指定的第 `N` 分支（无效时回退第 1 分支，并输出警告日志）。被跳过的 `#IF` 内部的 `#RANDOM`/`#ENDRANDOM` 会与外部支栈隔离。`#ELSE` 仅在同块前置分支均未被选中时进入。 `#SWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` 同理：只读取第 1 个（`#SETSWITCH N` 时为第 `N` 个）`#CASE` 到 `#SKIP` 之间的内容，没有匹配时读取 `#DEF`（v1.13.7）。
- 同位置、同轨道重叠的音符会合并为一个（记录警告日志）。若单键与长条起点重叠，则保留长条（较长者）。
- `#BPM` 小于等于 0 时会被忽略并默认使用 130。
- 曲终位置（`endPosition`）会延长至音频/视频时长 + 1 秒，期间分段应用 BPM 变速（`bpms`）、拍号变更（`bars`）与停止。
- 音频时长仅支持读取 Ogg Vorbis 与 WAV。无法读取时会输出警告日志且不延长 `endPosition`，可能导致曲目提前结束。
- BPM 变更（通道 03、08）会转换为 `bpms` 并从音符与 BGM 起始查找中排除。暂不支持 Key 音与 BGA（`04`/`06`/`07`）。
- **小节长度（`#mmm02:0.75`）会转换为 `bars`（v1.9.0）。** 位置的小数部分是相对于“该小节长度”的比例，因此音符位置公式不变。游戏会把一拍截断为整数微秒，所以优先使用常见分母（4、8、16 …），选择误差最小的分数。 每小节允许最多 0.1ms 误差，因此若连续数百小节使用无法精确表示为分数的长度（例如 `0.3333`），会逐渐产生少量偏移（900 小节约 60ms）。
- **停止（`#STOPxx n` + `09` 通道，n/192 小节）会转换为低速区间（v1.9.0）。** 游戏格式没有停止字段，因此在停止位置后 1/2048 小节处向 `bpms` 插入一段长 1/768 小节（停止较长时更长）的极慢 BPM 区间。停止位置上的音符在停止前判定，同一位置的 BPM 变更先于停止生效。
- 转换结果可在 MelonLoader 日志中查看 `[BMS] ... 노트 N (롱 N, 피치 N), 레인 [...]`。

## PitchNote
PPP `key` 为 255 的单键。游戏内的 `PatternParser.GetNotes` 会将 `key` 原样写入 `NoteEntity.HorizontalIndex`，而 `PatternPlayer.PopulateNotes` 在 `HorizontalIndex == 0xFF` 时生成 `PitchNote`，否则生成 `ShortNote(time, HorizontalIndex)`（已通过 GameAssembly 反汇编确认）。
长条（存在 `endPosition`）不能作为滑音音符。
