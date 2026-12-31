[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# PLATiNA LAB Custom Chart Mod

一个为 [PLATiNA LAB](https://store.steampowered.com/app/3430470/) 加入自制曲目和谱面的 MelonLoader 模组。
将曲目文件夹放入游戏目录下的 `hwa\` 文件夹后，选曲界面会出现 **CUSTOM** 分类，可以在其中搭配自制音频、BGA 和封面图游玩自制谱面。

> 本项目是非官方同人模组。本仓库不包含任何游戏文件或反编译代码。
> 自制曲目仅在本地处理，不会向服务器发送记录，不影响原曲的记录和排行榜。

## 主要功能

- **CUSTOM 分类** — 在选曲界面添加蓝色的 `CUSTOM` 标签页。
- **基于文件夹的自制曲目** — 每个 `hwa\<曲目文件夹>\` 对应一首曲目。标题、艺术家、BPM、难度和等级通过 `info.txt` 指定。
- **媒体替换** — 替换封面图片、试听和游戏内 BGM（`music.ogg`/`music.wav`）以及 BGA（`video.mp4`）。
- **自动匹配曲目长度** — 读取音频/视频的长度并延长谱面结束位置，使曲目完整播放后再进入结算界面。
- **离线会话** — 在本地处理自制曲目开始和结束时的服务器请求，使游戏能正常进行到结算界面。
- **离线独立运行模式（可选，默认关闭）** — 设置 `OfflineMode=1` 后，无需 Steam 客户端、登录和游戏服务器即可运行。官方曲目的拥有和解锁状态直接沿用通过 Steam 在线运行时记录的值（未拥有的曲目不会解锁）。参见下方 [离线独立运行模式](#离线独立运行模式)。
- **覆盖现有曲目的谱面** — 可将原版谱面转储为 JSON，并用修改后的 JSON 替换（热重载）。
- **实时判定条和按键显示叠加层** — 以游戏内叠加层的形式提供纵向/横向判定条、FAST/SLOW 毫秒误差显示，以及响应按键输入的按键显示。刚产生的判定会短暂变亮，松开的按键余光会很快消失（v1.10.0）。
- **支持自动演奏和全 Perfect** — 支持仅限自制曲目的自动演奏和全 Perfect（PERFECT HIGH）判定修改。自动演奏在离线模式下也可用于官方曲目。
- **完整的多语言和中文支持** — 自动识别 UTF-8、中文 GBK（CP936）/Big5、日文 Shift-JIS 和韩文 CP949，并完整支持中文关键词（歌名/曲师/谱师/难度 等）和文件名（封面/曲绘/音乐 等）。
- **英文空格自动规范化** — 自动修正英文缩写中的异常空格（`you'  re` → `you're`，`don ' t` → `don't`）。
- **稳定性和内存管理** — 通过封面纹理的 LRU 缓存和显式释放 IL2CPP 内存流，从根本上防止 VRAM/RAM 泄漏。

## 运行环境

| 项目 | 版本 |
| --- | --- |
| 游戏 | PLATiNA LAB（Steam App ID `3430470`，Build ID `27621406`） |
| 引擎 | Unity `6000.3.28f1`，IL2CPP |
| 模组加载器 | MelonLoader `0.7.5` 或 `0.7.3`（net6） |

## 安装

1. 为游戏安装 [MelonLoader 0.7.5](https://github.com/LavaGang/MelonLoader/releases)，并运行一次游戏（生成 Il2Cpp 程序集）。
2. 从 [Releases](https://github.com/magjangin/PLATiNA-LAB-custom-chart/releases) 下载最新的 `PLATiNALAB.Mod.dll`，放入 `<游戏目录>\Mods\`。（如需自行构建，请参见下方 [构建](#构建)）
3. 运行游戏后，会生成 `<游戏目录>\hwa\` 文件夹和示例曲目。

> **提示 (2026-12-23)：** 同一天发布的游戏更新（Build ID `27621406`）起需要 **v1.8.0 或更高版本**。v1.7.4 及更早版本无法在新版本中运行，v1.8.0 也无法在旧版本（`26909943`）中运行。

更新日志见 [CHANGELOG.md](CHANGELOG.md)。本模组是在特定游戏构建上验证的，如果游戏已更新，请先阅读 [游戏更新后](#游戏更新后)。

## 支持的格式与限制

| 项目 | 支持 | 限制 |
| --- | --- | --- |
| 音频 | `music.ogg`（Ogg Vorbis）或 `music.wav` | 必须能读取长度，曲目才能完整播放。Opus 和 MP3 无法读取长度，曲目可能中途结束，并会留下警告日志。 |
| 视频（BGA） | `video.mp4` | 能读取 `moov` 的普通 MP4。长度未定的（fragmented）MP4 无法读取长度。 |
| 封面 | PNG、JPG | — |
| 谱面 | PPP JSON、BMS（`.bms/.bme/.bml/.pms`） | 支持 BMS 的 BPM 变速（`03`/`08`）、小节长度（`#mmm02`）和停止（`#STOPxx`）（v1.9.0）。`#RANDOM`/`#IF`/`#ELSE`（包括嵌套）始终只转换第 1 个分支（指定 `#SETRANDOM N` 时为第 `N` 个分支）。 |
| 判定 | 4 轨 FourLines | 滑音音符（pitch note）的判定尚未在游戏内确认。 |

修改 `info.txt` 和曲目文件夹结构后，需要**重新启动游戏**才能生效（曲目列表只在启动时读取一次）。谱面（JSON/BMS）、音频、视频和封面文件的修改无需重启，下次游玩时即可生效。

## 问题排查

| 症状 | 检查方法 |
| --- | --- |
| 选曲界面没有 CUSTOM 标签页 | 查看 `MelonLoader\Latest.log` 中的 `[Health]` 和 `[Init]` 行。如果显示 `필수 패치 누락`（缺少必要补丁），说明游戏更新导致自制曲目注入已被关闭。 |
| 曲目在 BGM/BGA 中途结束 | 检查日志中的 `음원 길이를 읽지 못했습니다`（无法读取音频长度）警告。转换为 Ogg Vorbis 或 WAV 即可。 |
| 音符重叠/只出现一部分 | 检查日志中的 `[BMS]` 行（轨道映射、`#RANDOM` 警告），并在 `info.txt` 中像 `lanes = 16,11,12,13` 这样指定。 |
| 设置不生效 | 检查 `[Config]` 警告（未知的键、错误的值）。每次开始曲目时都会重新读取。 |
| 曲目编号（`hwa_NNN`）变了 | 编号按文件夹名保存在 `UserData\PLATiNALAB\song_ids.json` 中。更改文件夹名后会被视为新曲目。 |
| 离线模式下官方曲目被锁定 | 该曲目不在拥有记录（`UserData\PLATiNALAB\song_ownership.json`）中。以 `OfflineMode=0` 通过 Steam 在线运行并打开一次选曲界面，即会记录已拥有的曲目。请检查日志中的 `[Ownership]` 行。 |
| 离线模式下无法从菜单退出 | 在登录前（启动后最多 3 分钟）以及拦截服务器错误后的 15 秒内，为防止游戏自行关闭，会拦截退出操作（`[SteamBypass] Application.Quit() 차단`（拦截））。请稍等片刻后再退出。 |
| 想更详细地查看原因 | 在 `config.txt` 中设置 `DiagnosticLogs=1` 并重新运行。 |

## 制作自制曲目

```
PLATiNA LAB\
└─ hwa\
   └─ my_song\
      ├─ info.txt          曲目信息（必需）
      ├─ chart_easy.json   各难度的谱面（没有时自动生成模板）
      ├─ chart_hard.json
      ├─ music.ogg         BGM / 试听（也可以是 audio.ogg、音乐.ogg、music.wav 等。同名时优先使用 .ogg）
      ├─ video.mp4         BGA（也可以是 bga.mp4、视频.mp4）
      └─ cover.png         封面（也可以是 thumbnail.png、封面.png、曲绘.png）
```

每个曲目文件夹会按文件夹名在 `UserData\PLATiNALAB\song_ids.json` 中记录一个永久编号，并分配 `hwa_001`、`hwa_002` … 形式的 ID（增删文件夹不会使现有曲目的 ID 错位）。

### info.txt

格式为 `键 : 值` 或 `键 = 值`（中日文全角符号 `：`、`＝`，全角逗号 `，`、`、`，半角逗号 `,` 以及全角难度/`lanes` 值均支持）。键中的空白（半角、全角、制表符）会被忽略（`곡 제목` = `곡제목`，v1.5.27）。同时安全处理 macOS NFD 分解的韩文 BMS 文件名与 `._*` 附属文件，支持韩文、英文和中文，留空的标题、艺术家、BPM 和等级会自动从同一文件夹中 BMS 的头部（`#TITLE`、`#ARTIST`、`#BPM`、`#PLAYLEVEL`）补全。

```
title  : My Song
artist : someone
bpm    : 150
난이도 : easy, hard
easy   = 3
hard   = 9
patterner : me
```

| 支持的关键词（多语言） | 说明 |
| --- | --- |
| `title` / `곡 제목` / `歌名` / `曲名` / `标题` | 曲目标题 |
| `artist` / `아티스트` / `曲师` / `作曲` / `艺术家` / `作者` | 艺术家 |
| `bpm` | BPM。没有时使用文件夹中 `.bms` 的 `#BPM` |
| `난이도` / `difficulty` / `difficulties` / `难度` | 以逗号分隔的难度列表（`easy`、`hard`、`简单`、`困难` 等） |
| `<难度>` | 该难度的等级（例：`easy = 5`、`简单 = 8`） |
| `level` | 用于所有未单独填写等级的难度的默认等级（例：`level = 7`）。优先级：`<难度>` → `level` → BMS `#PLAYLEVEL` → 1 |
| `patterner` / `패턴제작자` / `채보` / `谱师` / `谱面` | 谱师 |
| `lanes` / `레인` / `轨道` / `键位` / `按键` | 对应 BMS 轨道 1~4 的通道（例：`16,11,12,13`） |

可用的游戏难度名为 `easy`、`hard`、`over`、`plus` 和 `testpattern`。
其他名称（`normal`、`简单`、`困难`、`专家`、`进阶` 等）会经过规范化并自动映射为有效难度。

### 谱面（JSON / BMS）

- **JSON 谱面**：游戏的 PPP 格式 JSON。按 `chart_<难度>.json` → `chart.json` 的顺序查找，都没有时会生成模板。
- **BMS 谱面**：曲目文件夹中有 `.bms/.bme/.bml/.pms` 时，每次游玩都会转换后使用（热重载）。
  - 各难度的文件：使用文件名中包含难度名（`song_hard.bms`、`song[HD].bms`、`曲_困难.bms` 等）的 BMS，没有时使用按名称排序的第一个 BMS。英文名称和别名（`ez`、`hd`、`ex`、`sp` 等）必须与以 `_`、`[`、空格、数字等分隔的**整个单词**一致（`next.bms` 中的 `ex` 不算）。准确的难度名优先于别名。
  - 通过 `#WAV` 键音名称指定音符的作用：
    - 单键：`ShortNote.wav`、`단노트`、`单点`
    - 长条开始：`LongNote 홀드 시작.wav`、`hold 시작.wav`、`HoldStart`、`长条开始`、`长按开始`
    - 长条结束：`LongNote 홀드 끝.wav`、`HoldEnd`、`长条结束`、`长按结束`
    - 滑音音符：`PitchNote.wav`、`피치`、`滑音`、`音高`
  - `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`（`#IFEND`）/`#ENDRANDOM`：支持嵌套分支，`#RANDOM` 只转换**第 1 个分支**（指定 `#SETRANDOM N` 时为第 `N` 个分支）。

## 配置文件（SaveCustomKey/config.txt）

运行一次游戏后会生成 `<游戏目录>\SaveCustomKey\config.txt`。
每次开始曲目时都会重新读取，因此无需重启游戏即可立即生效。

```ini
# 自动演奏（1 = 开启，0 = 关闭，开/关）
# 仅在自制曲目和离线模式（OfflineMode=1）中生效。
AutoPlay=0

# 全 Perfect 判定修改（1 = 开启，0 = 关闭）
# 为保护服务器排行榜，仅对 hwa 自制曲目生效。
AllPerfect=0

# 判定条和按键显示的缩放倍率（默认 1，0.5~4）。在 4K 等分辨率下显得太小时可设为 2 左右
OverlayScale=1

# 显示实时判定条
EnableJudgmentBar=1
JudgmentBarVertical=1
JudgmentBarSide=Center

# 按下按键时的颜色（普通音符键，支持 #RGB/#RGBA/#RRGGBB/#RRGGBBAA/R,G,B,A/颜色名）
EnableKeyViewer=1
KeyViewerPressedColor=#26BFD9D9

# 离线独立运行模式（默认 0 = 关闭，仅在游戏启动时读取）
OfflineMode=0
OfflineNickname=PLAYER
# 64 位 Steam ID 数字或 GUID 均可
OfflineUserId=76561197960265729

# 诊断用详细日志补丁（默认 0 = 关闭，仅在排查问题时设为 1）
DiagnosticLogs=0

# 无人实机检查（默认 0 = 关闭，仅在启动游戏时读取）。供开发使用，由 tools\smoke.ps1 临时开启并还原。
SmokeTest=0
```

可以在值后面空一格，用 `#` 或 `//` 添加行尾注释（`AutoPlay=1 # 开启`），全角 `＝` 也会被识别为分隔符（v1.5.23）。键中的空白会被忽略（`Auto Play` = `AutoPlay`），全角空格后的 `#` 也会被视为注释（v1.5.28）。

已有的 `config.txt` 不会自动添加新键。请只手动添加需要的行（没有时使用默认值）。

## 离线独立运行模式

设置 `OfflineMode=1` 开启并重新启动游戏后，以下功能生效。关闭时（默认），Steam 和服务器保持游戏原样，只在本地处理自制曲目。

| 项目 | 行为 |
| --- | --- |
| Steam SDK 和登录 | 将 `SteamAPI.Init` 等调用和登录流程作为本地成功处理。昵称和 ID 取自 `OfflineNickname`/`OfflineUserId`。 |
| 游戏记录 | **所有曲目**的开始和结算都在本地处理。不会向服务器发送记录，因此不会留在官方排行榜和记录中。 |
| 官方曲目的拥有和解锁 | 将在线（`OfflineMode=0`）运行时游戏实际返回的值记录到 `UserData\PLATiNALAB\song_ownership.json` 中，并原样重现。没有记录的曲目保持锁定状态。 |
| 服务器错误弹窗和强制退出 | 拦截维护、未登录和致命服务器错误弹窗，并且只拦截其后 15 秒内以及登录前的 `Application.Quit`。平时从菜单退出不受影响。 |
| 剧情和教程 | 跳过序章和教程。 |
| 场景切换幕布 | 清理因没有服务器响应而一直关闭着的 `ACCESSING..` 幕布。 |

推荐顺序：通过 Steam 以 `OfflineMode=0` 运行 → 在选曲界面显示一次曲目列表 → 退出游戏（保存记录）→ 改为 `OfflineMode=1` 后运行。

## 覆盖现有曲目的谱面

1. 在 `UserData\MelonPreferences.cfg` 的 `[PLATiNALAB]` 中设置 `DumpCharts = true`。
2. 游玩曲目后会保存 `UserData\PLATiNALAB\ChartDump\{曲目ID}__{谱面}.json`。
3. 将修改后的文件以相同名称放入 `UserData\PLATiNALAB\CustomCharts\`，从下次游玩起即会替换。

## 构建

需要 .NET 6 SDK：

```powershell
dotnet build mod\PLATiNALAB.Mod.csproj -c Release
```

如果游戏安装在其他路径，可以用 `-p:GameRoot="C:\...\PLATiNA LAB"` 覆盖。构建完成后，DLL 会自动复制到 `<GameRoot>\Mods\`（如果游戏正在运行，只会留下警告，构建会继续进行）。

### 发布（维护者用）

先更新 `Core.cs` 中 `MelonInfo` 的版本和 `CHANGELOG.md` 并提交，然后：

```powershell
.\tools\release.ps1            # 构建 + 测试工具（harness）验证
.\tools\release.ps1 -Publish   # 以上 + 标签（v<版本>）并发布 GitHub Release（需要 gh）
```

发布资源只有模组 DLL（`PLATiNALAB.Mod.dll`）一个，不包含游戏文件或反编译代码。

## 游戏更新后

本模组是在特定游戏构建（Build ID `27621406`，`GameAssembly.dll` 110,165,504 字节）上验证的。更新后，启动时 `MelonLoader\Latest.log` 中的 `[Health]` 行会提示状态。

- `게임 빌드 ...와 다릅니다`（与游戏构建 ... 不同）/ `GameAssembly.dll ...바이트와 다릅니다`（与 ... 字节不同）：游戏已发生变化。请重新构建模组（名称和签名的变化大多会以编译错误的形式暴露出来）。
- `필수 패치 누락`（缺少必要补丁）或 `[HookGuard] ... 훅을 끕니다`（关闭 Hook）：相应功能（或自制曲目注入）会自动关闭，并保持游戏原有行为。设计上不会影响普通曲目的游玩。
- `[Init] ... 실패`（失败）：只是跳过了该初始化步骤。

如需在没有游戏的情况下先行检查，请在 `tools/interop-harness` 中运行 `dotnet run -c Release`（退出码 0 = 通过。会检查 Hook 目标、参数绑定、JIT 绑定、字段布局、反射回退名称、HookGuard 键、`[ModHelpers]` 单元验证，以及仅限离线的补丁开关）。详细的检查步骤见 [`docs-zh-CN/update_resilience_audit.md`](docs-zh-CN/update_resilience_audit.md)。

## 仓库结构

| 路径 | 内容 |
| --- | --- |
| `mod/` | 模组源代码 |
| `tools/interop-harness/` | 无需游戏即可验证互操作（interop）程序集和 Hook 目标的离线工具 |
| [`docs-zh-CN/update_resilience_audit.md`](docs-zh-CN/update_resilience_audit.md) | 更新耐受性审计记录，以及游戏更新后的检查步骤 |
| [`docs-zh-CN/chart_format.md`](docs-zh-CN/chart_format.md) | 谱面（PPP JSON）格式及 BMS 转换规则详解 |
| [`docs-zh-CN/hooks.md`](docs-zh-CN/hooks.md) | Hook 目标方法规格说明 |
| `docs/handover/` | 架构规则（`architecture-and-conventions.md`）、失败记录（`dead-ends.md`）、实机确认清单（`next-steps.md`） |
| `AGENTS.md` | 开发交接中心（目标构建、路径、核心 Hook、发布规则） |
