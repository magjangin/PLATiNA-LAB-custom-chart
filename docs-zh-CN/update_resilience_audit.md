[한국어](../docs/update_resilience_audit.md) · [English](../docs-en/update_resilience_audit.md) · [日本語](../docs-ja/update_resilience_audit.md) · [简体中文](update_resilience_audit.md)

> 本文档为韩语原版的翻译。

# 更新耐受性审计（2026-11-08）

基准：游戏 Build `25981392`，MelonLoader 0.7.3。

依据标注：**实测**（通过运行/反编译确认）/ **判读**（通过阅读代码判断）/ **一般行为**（库的已知行为，本次未复现）。
尚未经历过实际的游戏更新。修改后在游戏中将一首自制曲目游玩至结算界面以确认正常路径（`[Health]` 日志、10 个必需补丁 + 3 个 `Locate`、核心 Hook 调用正常）。回退路径本身及自动游玩安全保护未被触发，因此属于**游戏内未验证**。

## 核心原则：同一方法内的 `try` 无法捕获缺失成员

模组 DLL 引用编译期的互操作程序集。若更新移除了某个成员，**直接引用该成员的方法会在 JIT 阶段失败**，方法体根本不会开始执行。

**实测：** 在纯 .NET 6.0.36 中替换为移除了构造函数、方法和字段的库并运行。三种情况下连方法第一行都未执行，仅在调用方的 `try` 中被捕获。

```
[ctor]   OUTER caught: MissingMethodException
[method] OUTER caught: MissingMethodException
[field]  OUTER caught: MissingFieldException
```

**规则：** 加入回退时，将危险的直接引用拆出到独立的 `[MethodImpl(NoInlining)]` 方法中，并在调用侧用 `try` 包裹。

## 处理结果

| # | 问题 | 状态 |
|---|---|---|
| H1 | `BuildLocalRecord` 的反射回退无法到达 | **修复。** 拆分 `CreateRecordDirect`、`FillSnapshot` |
| H2 | `SetSongField`、`SetPatternField` 直接引用字段 | **修复。** 拆分 `*Direct` |
| 与 H1 同构 | `CustomMedia.LoadImage`、`SetUrl` | **修复。** 分别隔离标准路径与 icall 路径 |
| H3 | 自动游玩枚举常量写死，记录保护仅依赖游戏自身 | **修复。** 按名称查找值，应用后若 `IsScorable()` 为 true 或无法确认则还原 |
| M3 | 缺少必需补丁时仍注入自制曲目 | **修复。** `ModHealth` 启动时检查，缺失则中止注入 |
| M4 | 无法检测未被调用的 Hook | **修复。** 按自制曲目记录 Locate/Parse/Music/Video 调用，退出游玩场景时发出警告 |
| M5 | 无游戏构建版本检查 | **修复。** 启动时将 `appmanifest_3430470.acf` 的 buildid 与基准比较并记录日志 |
| L1 | 忽略 `SafeSetFieldOrProperty` 返回值 | **修复。** 失败时警告 |
| L2 | 遍历构造函数在首次异常时中止、尝试 `(IntPtr)` 构造函数 | **修复。** 按候选逐一 `try`，排除 `(IntPtr)` 与复制构造函数 |
| L3 | 未缓存查找失败结果、缓存非线程安全 | **修复。** `ConcurrentDictionary` + 缓存 null 结果 |
| L4 | 不起作用的 `<>` 类型过滤器 | **移除** |
| L6 | 空 `IsLock`/`IsNotOwned` Postfix、未被调用的 `SongListBuilder.Build` 补丁 | **移除。** 保留 `Diag_*` 用于调试 |

## 未修改项

- **M1 `[HarmonyPatch]` 未指定参数类型：** 若游戏新增重载，仅该补丁会因 `AmbiguousMatchException` 失败（实测：AccessTools）。但若显式指定参数类型，则在更常见的签名变更时也会失败，故维持现状。
- **M2 Prefix 参数名绑定：** 若参数名变更，该补丁类会在打补丁时失败（一般行为）。若改用 `__0` 位置参数，会把干脆的失败变成静默接收错误参数，故保持按名绑定。
- **L5 `WrapAction`：** 仅用于异常隔离，与更新耐受性无关，维持原行为。
- **判定枚举：** `JudgmentType` 等仍保留为编译期常量。All Perfect 仅对自制曲目生效，其余仅用于显示，影响较小；重新构建即可对齐新值。

## 做得好的部分

- **按补丁类隔离：** `MelonBase.HarmonyInit` 为每个类加上 `try/catch`。即便某个补丁失败，其余补丁仍会生效（实测）。
- **不依赖自动生成名称与地址：** 运行时代码中不含 `Method_Private_...` 名称与 RVA。RVA 仅存在于注释中，更新后即失效。
- **数据自动发现：** 基准曲目选择、有效难度键、`Locate` 实现均在运行时动态查找。
- **数值校验：** `JudgmentTimingMap` 检查范围与顺序，异常时回退默认值。
- **安全失败方向：** All Perfect 仅在 `CustomSongs.Current != null` 时启用。

## 第 2 次审查（2026-11-12）：强化 Lambda 识别与代码审查修复

游戏内：使用修复构建运行游戏，确认 `[KeyRedirect]` 3 个 `Locate` 补丁与 `[Health] 필수 패치 정상 (10종 + Locate 3건)`。在选曲界面加载中确认 `__0` 绑定 Prefix 实际发生了键替换（`Cover/hwa_001.png` → `Cover/wits_biz.png`、`Music/Preview/hwa_001.fmod.ogg` → `Music/Preview/wits_biz.fmod.ogg`）。本次构建未再运行局内游玩（谱面/BGM/BGA 加载）。

### 编译器生成类型/方法判别（`InteropNames`）

实测了 Il2CppInterop 改写后的名称。被改名的类型带有 `[ObfuscatedName("原完整名称")]`。

| 原名 | 互操作名称 |
|---|---|
| `<>c`, `<>c__114`1` | `__c`, `__c__114`1` |
| `<>c__DisplayClass102_0` | `__c__DisplayClass102_0` |
| `<Start>d__15` | `_Start_d__15` |
| `<<BuildItems>b__17_0>d`（async lambda） | `__BuildItems_b__17_0_d` |
| `<<Awake>g__PreloadLazyObjects\|14_0>d`（async 局部函数） | `ValueTypeCompilerGeneratedNPrivateSealed…Unique`（新合成名称） |
| `<>f__AnonymousType0`2`, `<>O`, `<>z__…`, `<x>e__FixedBuffer` | `__f__AnonymousType0`2`, `__O`, `__z__…`, `_x_e__FixedBuffer` |
| Lambda 方法体 `<get_AllLocations>b__8_0` | `_get_AllLocations_b__8_0`（方法上无特性） |

判别顺序：1) 原名称（`ObfuscatedName`/`OriginalName` 的最后嵌套名）中含 `<`，2) `[CompilerGenerated]`，3) 上表中的命名模式。向上追溯外层类型。由于按字符串比较特性名称而非直接引用特性类型，即使互操作发生变化也不会在 JIT 阶段失败。

**实测验证（离线测试台，真实互操作程序集）：**
- 155 个互操作程序集、原名称中含 `<` 的 2,553 个类型 → **仅凭名称模式**漏检 0、误报 0（即使特性消失结果也相同）。
- 检出 `Unity.Addressables` 全部 47 个 Lambda 方法体（`_b__`）。
- 初始模式曾漏掉 async lambda、合成名称、FixedBuffer 等 115 个 → 补全模式后为 0。

### Locate 查找（`AddressableKeyRedirect`）

| # | 问题 | 状态 |
|---|---|---|
| R1 | 未过滤 Lambda/闭包类型（第 1 次审计 L4 移除 `<>` 过滤后无替代） | **修复。** `InteropNames.IsCompilerGenerated(method)` |
| R2 | 仅按名称字符串排除 `IResourceLocator` → 重写中遗漏时接口代理被当作候选（离线测试发现） | **修复。** 互操作将 IL2CPP 接口生成为直接继承 `Il2CppObjectBase` 的类 → 通过非继承 `Il2CppSystem.Object` 或 `NativeMethodInfoPtr_Locate_…_Abstract_…` 字段判别（`IsIl2CppInterfaceOrAbstract`） |
| R3 | 仅检查参数数量（1~4） | **修复。** 严格条件 `bool Locate(Il2CppSystem.Object, Type, out …)`，若 0 命中则以宽松条件（首参 `Il2CppSystem.Object`）重搜 |
| R4 | Prefix 绑定参数名 `key` | **修复。** 首参类型已在查找阶段确认，故改用 `__0` 接收（与静态补丁 M2 判断不同，此处无接错参数风险） |
| R5 | 程序集名称写死 `Unity.Addressables` | **修复。** 扫描所有名称含 `Addressables` 的程序集，即使发生 `ReflectionTypeLoadException` 也用已加载类型继续 |
| R6 | `Locate` 仅部分打上补丁时无感知 | **修复。** `ModHealth` 在少于验证构建基准 3 个时警告 |
| R7 | 用 `Contains` 选第一个匹配的曲目 ID → `hwa_1000` 可能被误替换为 `hwa_100` | **修复。** 最长 ID 优先（`CustomSongs.FindIdIn`） |

### 其他代码审查修复

| # | 问题 | 状态 |
|---|---|---|
| C1 | `EncodingHelper` 非 UTF-8 一律视为 GBK — 与文档（README/AGENTS）的 Shift-JIS/CP949 检测不符、日语 BMS 标题乱码 | **修复。** 对比 932/949/936/950 字节模式得分。确认 7 种日/韩/简/繁样本均正确检测 |
| C2 | 谱面缓存仅对比谱面文件修改时间 → 替换 `music.ogg`/`video.mp4` 后仍沿用旧时长（`endPosition`）谱面 | **修复。** 谱面+音频+视频修改时间戳，并加锁 |
| C3 | 封面精灵被 GC 回收后 LRU 中重复登记同路径 → 淘汰时把新精灵也销毁 | **修复** |
| C4 | 因缺少必需补丁关闭注入后仍添加了空的 `custom` 分类 | **修复** |
| C5 | BPM 回退仅搜索 `*.bms`（忽略 `.bme/.bml/.pms`） | **修复。** 改用 `BmsConverter.FindFor` |
| C6 | `UpdateResilience` 查找代码重复、空名抛异常、同名多属性时 `AmbiguousMatchException` | **修复。** 统一为 `FindProperty`/`FindField` |
| C7 | 判定条回退 GREAT ±85（实测 ±80）、无意义的恒等函数 `customPathWrite`、`CustomMedia` 注释中的旧 Hook 说明 | **清理** |

## 第 3 次（2026-11-14）：Hook 异常隔离、瓶颈、新增 Lambda 判别信号

游戏内：用修改构建运行游戏两次至主菜单并确认 `[HookGuard] 훅 바인딩 사전 점검 정상 (20개 메서드, 3ms)`、`[Health] 필수 패치 정상 (10종 + Locate 3건)`、自制曲目注入、`[KeyRedirect] 네이티브 문자열 검사 자체 검증 32건 일치`。因用户正在使用电脑未向游戏发送输入，**选曲界面、游玩与结算界面尚未用此构建验证**。

### 更新耐受性：Hook 函数体损坏会连带破坏普通曲目（`HookGuard`）

**实测（字符串）：** Il2CppInterop 的 native→managed 跳板会捕获 Hook 抛出的异常，记录 `During invoking native->managed trampoline` 并返回默认值代替原函数（`Il2CppInterop.HarmonySupport.dll` 中的 `ReportException`、`BeginCatchBlock`）。
**判读：** 第 1 次审计的“同一方法内的 `try` 无法捕获缺失成员”同样适用于 Prefix 函数体。若函数体直接引用了已消失的成员，整个 Prefix 会在 JIT 阶段失败，即便有快速路径（`if (非自制曲) return`）也毫无用处（整个方法根本不会编译）。结果就是 `RequestGameStart`、`SendGameEnd`、`SoundData.FromHEAudioClip`、`CategoryCacheFactory.CreateAll` 等**所有曲目**都会经过的游戏方法返回默认值。

| # | Hook | 直接引用的内容 | 修复 |
|---|---|---|---|
| U1 | `RequestGameStart` | 构造 `GameSessionResult`、`UniTask`/`SurfaceResult` | 拆分为 `StartLocal`。失败时仅让自制曲目走原函数（服务器拒绝） |
| U2 | `RenewGameSession`、`SendGameEnd` | 构造 `UniTask`/`SurfaceResult`、`request.Score` | 拆分 `RenewLocal`/`Success`/`NetworkError`/`FinalScore`。自制曲目无论何种失败都不上传服务器 |
| U3 | `SoundData.FromHEAudioClip` | `audioClip.name` | 拆分 `TryReplace`（影响含音效在内的所有音频创建路径） |
| U4 | `BGAPlayer.SetClip` | `_videoPlayer` | 拆分 `Apply` |
| U5 | `PatternPlayer.DetermineRunning` | `_isLastNoteProcessingTriggered`、`_patternData`、`CurrentTimeMicroseconds` | 拆分 `TryHold`/`ClearFlag` |
| U6 | `ProcessJudgeResult`、`ProcessInputEvent` | `JudgeResult.*`、`LineMode` | 拆分 `Handle`/`HandleInput` |
| U7 | `CategoryCacheFactory.CreateAll`、`UpdatePostProcessData` | 构造 `TagCategoryCache`、`Key` | 拆分 `AddCategory`/`LogCustom` |
| U8 | `SongInfo.IsLock` 等 5 项 | `__instance.Id`、`EncryptedBool` 隐式转换 | 统一为 `CustomSongs.IsCustomSong`/`EncryptedFalse` |
| U9 | `InGameSettingManager.Save` | `Extra.SetExtra` | 拆分 `SetExtraDirect` |
| U10 | `GetPatternFileName` | 无 try（`IsCustom` 异常直接上抛） | 加 try + 将 `Of` 设为 `NoInlining` |

`HookGuard.Fail`：若为绑定失败（`MissingMember`/`TypeLoad`/`BadImageFormat`），则禁用该 Hook 仅保留游戏原逻辑（防止每次调用重复抛异常），若在必需路径上则通过 `ModHealth.DisableCustomSongs` 一并禁用自制曲目注入。其余异常保持 Hook 启用，且同一异常仅警告一次。被禁用的 Hook 会在退出游玩时由 `[Health]` 再次提示。

**预检（`HookGuard.Precheck`、`[Guarded]`）：** 为拆出的方法标注 `[Guarded("Hook名", required)]`，启动时通过 `RuntimeHelpers.PrepareMethod` 预先 JIT。
**实测（纯 .NET 6.0，替换为删除成员的库）：** 引用不存在的方法/字段/属性的方法会在 `PrepareMethod` 中抛出 `MissingMethodException`/`MissingFieldException`，正常方法通过。
→ 更新后损坏的 Hook 会在首次调用前被禁用，若属必需路径则自制曲目从一开始就不会注入。游戏内正常构建 20 个方法耗时 3ms。

### 瓶颈

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| B1 | `AddressableKeyRedirect.Prefix` | 每次游戏 Addressables 加载都将键转为托管字符串（分配） | 直接在 IL2CPP 字符串 UTF-16 缓冲区中搜索 `hwa_`（`il2cpp_string_chars`）。前 32 次与旧方式对比，若不一致则切回旧方式 — 游戏内 32 次全匹配 |
| B2 | `CustomCharts.Process` | **连普通曲目**也会将整份谱面 JSON 复制进托管数组再用新 MemoryStream 包装 | 未开启转储且无自制谱面时直接原样返回原流 |
| B3 | `CustomSong.MusicPath/VideoPath/ThumbnailPath` | 每次调用最多 12 次 `File.Exists`（在封面/音频 Hook 中重复） | 5 秒缓存 + 曲目开始/试听时 `RefreshMedia` |
| B4 | `ById`/`ByPatternIndex`/`ByKey` | 所有曲目 Hook 中线性遍历列表 | 字典化（在 `Scan` 中整体替换） |
| B5 | `SongInfo` 5 个判定 Hook | 注入前也会将所有曲目的 Id 从 IL2CPP 字符串转换 | `Injected` 前直接走原逻辑 |
| B6 | `DetermineRunning` | 每帧 + 输入线程都创建 `PlayPattern` 包装器 | `CustomSongs.Current == null` 时直接走原逻辑 |
| B7 | `ProcessJudgeResult` | 即使关闭判定条也只收集不清空；All Perfect 对同一 setter 直接+反射调用两次 | 两者皆关时不读取；队列上限 256；仅 setter 失败时走反射 |
| B8 | `PlayOverlay` | 每帧重设判定条框/范围/中线/按键框位置/颜色/文字、`RemoveAll` Lambda 分配、每帧生成判定文本字符串 | 仅屏幕尺寸或设置变化时重设；仅新判定时更新文本；仅按键状态变化时更新按键框 |
| B9 | `CustomCharts.Sanitize` | 逐字符新建 `Path.GetInvalidFileNameChars()` 数组 | 静态集合 |
| B10 | `IsCustomId` | 受区域设置影响的 `StartsWith` | `Ordinal` |

### Lambda（编译器生成）判别：成员形态信号（`InteropNames`）

互操作会将编译器生成的字段暴露为同名属性（实测频次：`__N__N_N` 1,886、`__u__N` 1,174、`__1__state` 1,097、`__t__builder` 931、`__4__this` 884、`__9` 735…）。即便更新后类型命名规则（如 `ValueTypeCompilerGenerated…` 等合成名）或 `ObfuscatedName` 特性改变，字段形态仍由 C# 编译器决定，因此将其作为第 4 个信号加入。

**实测（`tools/interop-harness`，155 个互操作程序集 30,509 个类型，真值 2,834 个）：**

| 信号 | 漏检 | 误报 |
|---|---|---|
| 仅名称模式 | 0 | 0 |
| 仅成员形态 | 861（检出状态机 1096/1141、Lambda 缓存 735/889、闭包 141/658） | 0 |
| 名称模式 + 成员形态（无特性） | 0 | 0 |
| 全部 | 0 | 0 |

- 第 2 次审计的真值基准（`ObfuscatedName` 中的 `<`）漏掉了 281 个互操作未改名而保留 `<` 的 `UnityEngine` 模块类型。将其纳入真值，并把 `<` 检查移入名称模式信号。
- 允许方法名模式末尾有多个数字段（应对 `_b__8_0_0` 等互操作重载后缀）。Lambda 方法：`Unity.Addressables` 47/47、`Il2CppPlatinaLab.Main` 653/653。
- 缓存方法判别结果。
- Locate 严格条件仍为 3 个。

### 重构审计

| 项目 | 状态 |
|---|---|
| 5 个 `SongInfo` 判定 Hook 重复粘贴相同条件 | **修复。** `IsCustomSong` |
| 3 处曲目/谱面线性查找 | **修复。** 字典化 |
| 普通曲目 Hook 的隔离方式在各 Hook 间不一致 | **修复。** 统一收口到 `HookGuard` |
| `Diag_Exit` 实际负责退出状态清理而非诊断 | **修复。** 重命名为 `PlayDirector_Exit_Patch` |
| `SetPatternDataToPlay` 日志仍写“自制谱面注入等待点”（旧计划） | **修复。** 仅显示自制/普通曲目 |
| 推迟通关演出日志仅在启动后的第一首曲目打印 | **修复。** 按曲目（`PatternPlayer`）打印 |
| 拆分 `PlayOverlay.cs`（判定条+按键显示器约 600 行） | 暂缓。无行为变化却大幅增加 diff，留待下次大幅改动其中之一时拆分更合适 |
| `Diag_TrySave`/`Diag_APIServerError`/`Diag_IsScorable` | 保留。用于调试结算界面/自动游玩，调用频率低 |

## 第 4 次（2026-11-14）：全文件重构、消除瓶颈、加固更新耐受性

验证：Release/Debug 构建 0 警告 0 错误；离线测试台（`tools/interop-harness`）编译器生成判别漏检 0、误报 0，Locate 严格条件 3 个，44 个 `[Guarded]` 方法预 JIT 准备失败 0 个，31 个 `[HarmonyPatch]` 目标缺失/重复 0 个。**此构建未在游戏内实机运行。**

### 加固更新耐受性

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| R4-1 | `PlayOverlay.FindFont` | `LocalizeTMPFont` 与回退 `TextMeshProUGUI` 查找在同一方法内，前者变更时无法到达回退 | 将 `TryFindLocalizedFont`/`TryFindAnyTmpFont` 拆为独立的 `[Guarded]` `NoInlining` 方法 |
| R4-2 | `OfflineSession.BuildLocalRecord` | 混杂 `SectionRecords`、`EndGameResponse` 数组与 `AccuracyV2Formula`/`MasteryV2Formula` | 拆分为 `EnsureSectionRecords`/`CreateEndGameResponse`/`SetEmptyResponseArrays`/`ComputeAccuracy`/`ComputeMastery` + `Mastery` 反射回退 |
| R4-3 | `CustomSongs.Inject`、`GetDataSet` | `Inject` 未标注；直接引用 `ESDProduct`/`_difficultyTypeInfos`/`_songMetaData`/`_eyeCatchV1` | `Inject` 加 `[Guarded(..., required: true)]`，拆分可选字段辅助方法，`GetDataSet` 新增反射 `CreateFallback` |
| R4-4 | `PlayAssist.ApplyAutoPlay`/`RestoreAutoPlay` | 直接引用 `InGameSettingManager.Instance.Extra` | 拆出 `TryGetCurrentExtra`/`TrySetExtra` 到 `[Guarded("PlayAssist.AutoPlay")]` |
| R4-5 | `CustomCharts.ProcessPlayer` | `KeyOf` 一次性访问 `PlayPattern`/`FilePath`/`GroupId` | 拆分 `TryGetCustomKey`（required）与 `ReadVanillaKey`，`Parse` 补丁接入 `HookGuard` |
| R4-6 | `CustomMedia` | 直接设置 `HEAudioClip` 字段且 icall 路径缺少 `Precheck` | 拆分 `CreateAudioClip`/`SetClipDataDirect` + `SafeSetFieldOrProperty` 回退，`*Icall` 加 `[Guarded]` |
| R4-7 | `UpdateResilience` | `Type.GetField`/`GetProperty` 找不到父类 `private` 支持字段，且存在类型不匹配 | 增加 `BaseType` 层级遍历与 `Convert.ChangeType`/枚举转换 |
| R4-8 | `tools/interop-harness` | 除编译器生成与 Locate 外，无对模组 DLL `[Guarded]`/`[HarmonyPatch]` 的离线验证 | 新增针对已构建 `PLATiNALAB.Mod.dll` 的 44 项 `PrepareMethod` 与 31 项 `[HarmonyPatch]` 离线验证 |

### 消除瓶颈 · 重构

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| P4-1 | `DetermineRunning` 补丁 | 正常执行时 `Postfix` 与 `Finalizer` 都调用 `ClearFlag`，IL2CPP 写入翻倍 | 移除 `Postfix`，仅由 `Finalizer` 还原 |
| P4-2 | `PlayOverlay.Update` | 非游玩界面也每帧调用 `s_root == null` 与 `SetActive` IL2CPP | 缓存 `s_rootActive`/`s_barActive`/`s_keyActive`，非游玩帧 IL2CPP 调用降为 0 |
| P4-3 | `CustomCharts.Process` | 普通曲目每次都查询 `PlayPattern`/`FilePath`/`GroupId`；BMS 转换时 JSON 解析/序列化 2 次 | `!DumpEnabled && !HasCustomChartFiles()` 快速路径，新增 `PrepareChart(JsonObject, ...)` 重载实现单次序列化 |
| P4-4 | `CustomMedia` | Unity 6 缺少 `ReadOnlySpan` 导致每次 `ImageConversion.LoadImage`/`VideoPlayer.url` 都抛异常；`s_clips` 无上限/热重载 | 首次 `MissingMethodException` 后跳过标准 API，`HEAudioClip` 增加 LRU 上限（8 个）及修改时间热重载 |
| P4-5 | `MediaDuration`、`ModConfig`、`TextSanitizer`、`EncodingHelper` | 每次调用分配缓冲区、重复加载未改动的 `config.txt`、对正常字符串跑正则、对大字符串 `Split` | 修改时间缓存、UTF-8 字面量（`u8`）、`config.txt` 时间戳对比、快速路径、`StreamReader` 逐行读取 |
| P4-6 | `BmsConverter`、`CustomSongs`、`InteropNames` | `Convert` 内 3 次 `OrderBy`、每次 `BmsPath` 扫描目录、难度别名表重复、`OriginalName` 优先评估 | `Parse` 末尾单次排序、共用 5 秒 `MediaSlot` 缓存、统一难度表、`NamePattern` 优先及缓存 `DerivesFromIl2CppObject` |

## 第 5 次（2026-11-15）：全文件复审、热路径瓶颈、规范化 Bug

验证：Release/Debug 构建 0 警告 0 错误，离线测试台 45 项 `[Guarded]` 预 JIT 失败 0 个，31 项 `[HarmonyPatch]` 目标缺失/重复 0 个，`TextSanitizer` 10 项回归全部通过。**此构建未在游戏内实机运行**（原生字段直读仅能在游戏内验证 — 见下方确认项）。

### 瓶颈

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| P5-1 | `CustomSongs.IsCustomSong`（`SongInfo` 5 个判定 Hook） | 注入后每首曲目判定都调用 `SongInfo.Id` getter = `il2cpp_runtime_invoke` + 托管字符串分配。选曲界面重复 曲目数 × 判定数 次 | `NativeField` 按 IL2CPP 原名查找 `<Id>k__BackingField` 偏移，直接读取字符串指针并用 `NativeStrings.StartsWith` 检查前缀（`hwa_`）（0 分配） |
| P5-2 | `CustomSongs.Of(PatternInfo)`（`GetPatternFileName` Postfix / `SendGameEnd`） | 每个谱面都触发 `PatternIndex` getter `runtime_invoke` | 直接读取 `<PatternIndex>k__BackingField` |
| P5-3 | `DetermineRunning` Hook | 自制曲游玩中每帧 + 输入线程都重新查询 `PlayPattern`（`runtime_invoke`）、`PatternIndex`、`_patternData`、`DurationMicroSec` | 按 `PatternPlayer` 指针缓存 `HoldState`（是否自制・解除推迟时刻）。每次 `RequestGameStart` 清空；谱面未就绪时不缓存 |
| P5-4 | `CustomSongs.Inject` | 每次 `BuildNameBanners`/`CreateAll` 都通过 `PatternIndex` getter 遍历所有谱面检查是否已注入 | 列表指针与数量相同时直接返回（列表变化时走原检查） |
| P5-5 | `PlayOverlay` | 每次判定 tick `Place` 都调用 `Screen.height`（IL2CPP），且位置不变也每帧重排 | 屏幕尺寸每帧读一次，tick 位置仅在新增/过期/布局变更时更新，每帧仅改颜色（透明度） |
| P5-6 | `CustomCharts.ReadAll` | 用 LINQ `ToArray` 复制 `Il2CppStructArray<byte>` → 逐元素虚索引器 | `AsSpan().ToArray()`（一次性复制原生缓冲区） |

`NativeField` 安全保护：找不到字段或偏移位于对象头内 / 超过 4096 时自动关闭并退回 getter 路径。前 32 次会与 getter 结果比对 — `Id` 比对**整个字符串**而非仅前缀（普通曲目全为 false，仅比前缀测不出错误偏移）。若不一致则输出 `[Native] ... 관리 경로로 전환` 警告并仅使用 getter。Locate Hook 的原生字符串检查共用同一 `NativeStrings`。

### 正确性

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| B5-1 | `TextSanitizer` 通用撇号正则 | `\s*'\s*` 将引号误判为缩写：`Rock 'n' Roll` → `Rock'n' Roll`、`said 'hello'` → `said'hello'` | 仅在两侧都有空格时拼接（`o ' clock`） |
| B5-2 | `TextSanitizer` 缩写正则 | `the 'S' rank` → `the'S' rank` | 后缀后紧跟引号时排除（`(?!')`） |
| B5-3 | `ModConfig.Load` | 从文件删除某行后旧值一直保留到关闭游戏（如删掉 `AutoPlay=1` 仍保持开启） | 重载时先初始化为默认值再应用 |

### 确认项（游戏内）

- 检查 `Latest.log` 中是否有 `[Native] SongInfo.Id 직접 읽기 자체 검증 32건 일치` 与 `[Native] PatternInfo.PatternIndex 직접 읽기 자체 검증 32건 일치`。若出现 `관리 경로로 전환` 警告，功能仍正常但优化已关闭。
- 选曲界面是否显示 `custom` 分类曲目且未显示锁定/未拥有，普通曲目锁定显示是否不变。
- 自制曲目通关演出是否在曲末触发（1 次 `클리어 연출 보류` 日志），重试时是否一致。

## 第 6 次（2026-11-16）：文件指纹、初始化隔离、离线必需补丁名称核对

验证：Release 构建 0 警告 0 错误，测试台 45 项 `[Guarded]`、31 项 `[HarmonyPatch]`、新增 10 项 `[Required]` 失败 0 个。**此构建未在游戏内实机运行**（`Latest.log` 为 2026-11-14 构建记录）。

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U6-1 | `ModHealth.LogGameAssemblyFingerprint` | 更新检测仅看 Steam 清单的 `buildid`。本项目使用 `.acf` 阻止更新与 DepotDownloader 副本，清单可能与实际文件不符甚至缺失，从而漏掉更新 | 将 `GameAssembly.dll` 实际大小与验证基准（`TestedGameAssemblySize` = 96,829,440 字节）对比并记录日志。不同时无视清单直接警告（`[Health] GameAssembly.dll ...`） |
| U6-2 | `Core.OnInitializeMelon` | 初始化 4 步（配置、谱面、曲目扫描、Locate 补丁）顺序写在同方法内，前步异常会阻塞后续（如扫曲失败 → Locate 补丁未打） | 用 `Step()` 按步隔离，仅失败步骤记录 `[Init] ... 실패`。`OnLateInitializeMelon` 的 `ModHealth.CheckOnStart` 也包裹以防异常阻塞模组加载 |
| U6-3 | `tools/interop-harness` | `ModHealth.s_requiredPatches` 为字符串，拼写错误或重构导致与 `[HarmonyPatch]` 目标不一致时无编译错误，游戏内始终因“缺少必需补丁”关闭自制曲目 | 测试台从 `[HarmonyPatch]` 收集 `声明类型.方法`（getter 为 `get_`）键与 10 个必需补丁核对（`[Required]`），不匹配则返回失败码 |

### 确认项（游戏内）

- `Latest.log` 中应有一行 `[Health] GameAssembly.dll 96,829,440바이트 (검증된 파일)`。游戏更新后会独立于 `buildid` 警告额外输出 `검증 기준 ...와 다릅니다`。
- 是否无 `[Init] ... 실패` 行（若有则仅跳过了对应步骤）。

## 第 7 次（2026-11-18）：按类加载粒度的依赖、游戏 `record` 运算符、规则机械检查

验证：Release/Debug 构建 0 警告 0 错误，测试台退出码 0 — 51 项 `[Guarded]`、31 项 `[HarmonyPatch]`、10 项 `[Required]` 失败 0，新增 258 项 `[Layout]` 字段、386 个 `[Body]` 方法、8 项 `[BmsFind]` 失败 0。三项新检查在**修复前代码中分别抓出 8、12、2 处问题**后修至 0。**此构建未在游戏内实机运行**（游戏文件未变：buildid 25981392，`GameAssembly.dll` 96,829,440 字节）。

### 新原则：不是按方法而是按类粒度崩溃的情况

此前的规则（`[Guarded]` 隔离）只处理了**方法** JIT 失败。在纯 .NET 6.0.36 中替换为删除类型的库后实测（`scratchpad` 实验，仅记录结果）：

| 模组类的静态字段 | 类型消失后读取该类的其他静态字段（bool）时 |
|---|---|
| 游戏枚举（`static L.Mode s_mode;`，无论有无初值） | `TypeLoadException` — 每次均抛出 |
| 含游戏枚举的模组 struct 的 `Nullable`（`static Tick? s_last;`） | `TypeLoadException` |
| 游戏枚举数组初始化（`static readonly L.Mode[] a = {…}`） | `TypeInitializationException` → 此后永久不可用 |
| 以游戏引用类型为泛型参数初始化（`static readonly List<L.Ref> s = new()`） | `TypeInitializationException` |
| 游戏引用类型字段（`static L.Ref s_ref;`）、未初始化的 `List<L.Ref>` | 正常 |
| 含游戏引用类型字段的模组类作为泛型参数（`Dictionary<string, Entry>`）、`new Entry()` | 正常 |

即**凡是以游戏值类型作为字段的模组类，一旦该类型变更便会整类失效。**若普通曲目 Hook 读取了该类上无害的标志位（`PlayOverlay.InPlay`、`PlayAssist.AllPerfectActive`），即便 Hook 函数体本身完好也会抛异常，导致跳板返回默认值代替原逻辑（第 3 次 `HookGuard` 说明）—— `ProcessJudgeResult`（所有曲目、所有音符）正是如此。

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U7-1 | `PlayAssist.s_savedExtra`、`s_autoPlayValue` | `InGameSettingType.Extra` 静态字段。2 个判定 Hook（`ProcessJudgeResult`、`ProcessTickResult`）通过 `AllPerfectActive` 触及该类 | 改为存 `int`。转换仅限 `[Guarded]` `TrySetExtraRaw`/`SetExtraDirect` 内。从 `Save` Hook 体与 `RestoreAutoPlay` 移除游戏枚举引用 |
| U7-2 | `PlayOverlay.HitTick.Judgment`、`s_last`、`s_pending`、`s_history`、`Judgments`、`s_mode` | `JudgmentType`、`LineModeType`。判定 Hook 与 `Core.OnUpdate`（每帧）读取 `InPlay` | 改为存 `int`。`JudgeColor`/`JudgeName` 使用 `(int)JudgmentType.X` 常量比较（编译期数字，无类型加载）。映射表查询在 `[Guarded] LoadRanges` 内转换 |

### 游戏 `record` 的 `==` / `!=`

`SongInfo`、`PatternInfo`、`PlayResult`、`FreeModePlayRecordV2` 等均为游戏侧 C# record，互操作会生成 `op_Equality`，其函数体为 `il2cpp_runtime_invoke`（已核对 `src_dummy` `SongInfo.cs`）。因此 `song == null` 会变成 **IL2CPP 往返调用**，且运算符一旦变更该方法就会 JIT 失败。

| # | 位置 | 影响 | 修复 |
|---|---|---|---|
| P7-1 | `CustomSongs.IsCustomSong`（`song == null`） | 注入后每首曲目的 `IsLock`/`IsAvailable`/`IsNotOwned`/`IsHiddenFromDefaultList`/`IsNewSongMarkTarget` 每次调用 1 次 — 第 5 次消除 getter 后仍留在该路径上的 `runtime_invoke` | `is null` |
| P7-2 | `CustomSongs.Of`（`info == null`）、`GetPatternFileName` Postfix（`__instance == null`） | 每次查询谱面文件名 1~2 次 | `is null` |
| P7-3 | `ReadVanillaKey`、`Inject`、`IsPreferredBaseSongDirect`、`CreateState`、`SendGameEnd` Prefix / `BuildLocalRecord` | 每曲/每局数次（主要是依赖问题而非性能） | `is null` / `is not null` |

`?.` 与 `??` 编译为引用检查，不受影响。Unity `Object` 的 `==`（判断已销毁对象）为引擎预期行为且属于引擎类型，不在检查范围。

### 仍残存“同一方法内 try”的位置

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U7-3 | `CustomSongs.ReadValidDifficulties` | `_difficultyTypeInfos` 直接引用与 `try` 在同方法 → 字段消失时无法到达默认难度回退，`Inject` 整体（= 自制曲目注入）失败。第 4 次文档所称“隔离 + 回退”实际未生效 | 拆出 `ReadDifficultyKeysDirect` |
| U7-4 | `CustomSongs.RegisterSongMeta` | 同结构。虽标 `[Guarded]` 做了预检，但 `Inject` 未包裹 → 运行时整套注入失败 | 拆出 `RegisterSongMetaDirect`，失败时警告并继续 |
| U7-5 | `CustomSongs.IsPreferredBaseSong` | 同结构（`ESDProduct` 等消失则整套注入失败） | 拆出 `IsPreferredBaseSongDirect`，失败时仅放弃偏好条件 |
| U7-6 | `GetDataSet` 回退 `CreateFallback`/`TextResource`、`ForcePerfect` | 有 catch 却直接使用游戏类型 | 加上用于报告的 `[Guarded]`（启动时预 JIT 检查） |

### 规则机械检查（`tools/interop-harness`）

将原本靠人工阅读遵守的规则交由测试台读取模组 DLL 自动检查。游戏程序集 = 互操作目录程序集排除 `UnityEngine*`、`Unity.*`、`Il2Cppmscorlib`、`Il2CppSystem*`、`Il2CppMono*`（Unity 版本不变则引擎/BCL 不变）。

- **`[Layout]`**：任一模组类型的字段（静态/实例，含 Nullable、值元组、模组 struct 内）为游戏值类型，或以游戏类型作泛型实参/数组元素时失败。
- **`[Body]`**（读取 IL，`Module.ResolveMember`）：① 任一方法调用游戏类型的 `op_Equality`/`op_Inequality` ② Hook 入口（Prefix/Postfix/Finalizer）直接引用游戏类型/成员（排除已在自身签名中的类型的 box/stobj 等类型 token — 若缺失该类型，补丁会先失败） ③ 含 catch 的非 `[Guarded]` 方法直接引用游戏成员。枚举常量在 IL 中编译为数字，不会触发（= 实际也无类型加载）。
- **`[BmsFind]`**：下方 B7-1 回归。

### 正确性

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| B7-1 | `BmsConverter.FindFor` | 将难度别名按文件名子串匹配，导致 `over` 的 `ex` 命中 `next_hard.bms`、`plus` 的 `sp` 命中 `space.bms`；文件排序优先于别名顺序导致 `a_ez.bms` 先于 `b_easy.bms` 被选中 | 英文别名按整词（连续英文字母），韩语/中文按子串。顺序：精确名 → 规范化名 → 别名 |
| B7-2 | `ModConfig.Load` | **先**重置为默认值再读文件，若编辑器保存瞬间读取失败，日志写“保持旧值”实际却变成默认值（如 `AutoPlay` 关闭） | 完整读取后再初始化并应用 |
| B7-3 | `CustomSongs.Scan` | 单个曲目文件夹读取异常导致整个扫描失败，自制曲目一首都不显示 | 按文件夹 `try`。保持文件夹顺序的曲目编号（ID / 谱面编号），仅将失败编号留空（顺移会改变其他曲目 ID） |

### 确认项（游戏内）

- `[HookGuard] 훅 바인딩 사전 점검 정상 (51개 메서드, …)`。
- 选曲界面显示 `custom` 分类曲目且无锁定，普通曲目锁定显示不变（P7-1、P7-2 路径）。
- 游玩自制曲目：判定条与按键显示器颜色及文字（`PERFECT HIGH` 等）、All Perfect、自动游玩开/关日志（是否按名称输出如 `[AutoPlay] 끔 → Extra=Off`）、结算界面。

## 第 8 次（2026-11-19）：全量重构、消除瓶颈、加固更新耐受性

验证：Release 构建 0 警告 0 错误，测试台退出码 0 — 50 项 `[Guarded]`、26 项 `[HarmonyPatch]`、10 项 `[Required]`、268 项 `[Layout]`、382 个 `[Body]` 方法、8 项 `[BmsFind]`、`[PureLogic]` 失败 0 个。**此构建未在游戏内实机运行。**

### 更新耐受性 · 正确性

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U8-1 | `PlayAssist.ApplyAutoPlay` | 函数体直接引用 `InGameSettingType.Extra`，更新时绑定失败无法上报 `HookGuard` 且每曲重复风险 | 统一隔离为 `TryEnableAutoPlayDirect`（`[Guarded]`）并上报 `HookGuard.Fail` |
| U8-2 | `OfflineSession.EnsureSectionRecords` | `GameEndResult` null 比较使用 `!=` / `==` | 为防日后改为 `record`，统一改用 `is not null` / `is null` |
| B8-1 | `CustomMedia.GetClip` / `GetCover` | `s_clips`/`s_covers` 用 `OrdinalIgnoreCase` 而 `LinkedList<string>.Remove(path)` 用 `Ordinal`，大小写不一致时残留孤立 LRU 节点；`s_failedCovers` 无上限 | 在条目中保存 `LinkedListNode<string>` 实现 O(1) 移除/刷新，新增 `MaxFailedCovers = 128` 上限 |
| B8-2 | `CustomSongs.Scan` / `Load` | 手动编辑 `song_ids.json` 等产生重复编号时可能发生 `PatternIndex` 冲突；重复 `lanes` 行累加 | 用 `usedNumbers` 集合防重；重设 `lanes` 时 `Clear()` |
| B8-3 | `BmsConverter.Convert` | `#BPMxx` 或通道 `03` 出现 `<= 0` 异常 BPM 进入 `bpms` 带来除零风险；缺少 `Ticks` 过度循环防护 | 仅应用 `bpm > 0`，防护 `end <= start` 与 `MaxTicksPerNote = 65536`（已加 `PureLogicTests` 回归） |

### 消除瓶颈 · 分配

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| P8-1 | `CustomMedia.GetClip` / `GetCover` | LRU `TouchLru`/`Remove` 每次线性扫描 `LinkedList` | 条目保存 `Node` 实现 O(1) |
| P8-2 | `CustomSongs.FindIdIn` | 每个 `hwa_` 键遍历整个 `All` 列表 | `Scan()` 时构建 ID 长度降序数组（`s_songsByIdLengthDesc`），首个命中即返回 |
| P8-3 | `CustomCharts.HasCustomChartFiles` | 每次游玩普通曲目都执行 `Directory.EnumerateFiles(CustomDir, "*.json").Any()` 磁盘枚举 | 5 秒 TTL 缓存（`Environment.TickCount64`） |
| P8-4 | `BmsConverter.Convert` | `OrderBy().ThenBy()` LINQ 分配及 `Objects.Any`/`notes.Count` 额外 3 次遍历 | 原地 `notes.Sort` 并在转换循环内直接统计 |
| P8-5 | `PlayOverlay.LoadRanges` / `ModConfig.ColorOf` | 一次性/颜色检查使用 LINQ（`All`/`Zip`/`Skip`/`Take`/`Any`）分配 | 改为简单 `for` 循环 |

## 第 9 次（2026-11-19）：解决回退不可达与隔离遗漏、增强线程安全、扩展测试台 `[Body]` 规则

验证：Release/Debug 构建 0 警告 0 错误，测试台退出码 0 — 54 项 `[Guarded]`、26 项 `[HarmonyPatch]`、10 项 `[Required]`、271 项 `[Layout]`、382 个 `[Body]` 方法（2 个非 `[Guarded]` NoInlining）、8 项 `[BmsFind]`、10 项 `[TextSanitizer]`、`[PureLogic]` 失败 0 个，`NETSDK1138` 警告 0 个。**此构建未在游戏内实机运行。**

### 更新耐受性 · 隔离

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U9-1 | `SongCategoryResourceCollection_GetDataSet_Patch.Create` | `[Guarded]` 名称与 `Postfix` 的 `Hook` 相同，导致 `Create` 预 JIT 失败时整个 `GetDataSet` Hook 关闭、`CreateFallback` 不可达 | 将 `Create` 的 `[Guarded]` 名称拆为 `SongCategoryResourceCollection.CreateDirect`，`CreateOrFallback` 仅检查该键以保留回退。`SetTextRenderTypeDirect` 也补加 `[Guarded]` |
| U9-2 | `OfflineSession`（`FinalScore`、`ReadMasteryRawDirect`、`RenewGameSession`） | 2 个 `[NoInlining]` 游戏成员辅助漏加 `[Guarded]`；`RenewGameSession` 未检查 `HookGuard.IsDisabled` | 补加 2 处 `[Guarded]` 并在 `RenewGameSession` 加 `IsDisabled` 守卫 |
| U9-3 | `SongInfo_IsLock_Patch`、`SongInfo_IsNewSongMarkTarget_Patch`、`AddressableKeyRedirect.Prefix` | 虽用 `HookGuard.Fail` 记录禁用，但入口未检查 `HookGuard.IsDisabled`，绑定失败时可能每次调用重复异常 | 三处 Hook 入口均加入 `HookGuard.IsDisabled` 守卫 |
| U9-4 | `PlayAssist.ForcePerfect` / `SetPerfectDirect` | `SetPerfectDirect` 漏加 `[Guarded]`，绑定失败时每个音符先抛异常再进反射回退 | 为 `SetPerfectDirect` 补加报告用 `[Guarded("PlayAssist.SetPerfectDirect")]`，失败时关闭该路径使后续音符直接无异常走反射回退 |
| U9-5 | `DiagnosticPatches.Apply` | 在同一方法内用 `typeof(...)` 直接引用 5 个游戏类型，只要 1 个变化其余诊断补丁也 JIT 失败 | 改用 `AccessTools.TypeByName` 字符串查找逐个隔离，`LogUpdatePostProcess` null 比较统一为 `is null` |
| U9-6 | `UpdateResilience.TryCast<T>` | `SafeSetFieldOrProperty` 支持 `Nullable`/`Enum` 转换但 `SafeGetFieldOrProperty` 不支持 | 对称支持 `Nullable.GetUnderlyingType` 与 `Enum` 转换，移除未用 `using` |
| U9-7 | `tools/interop-harness` | `[NoInlining]` 隔离辅助漏加 `[Guarded]` 时机械检查抓不到；`InteropHarness.csproj` 输出 `NETSDK1138` 警告 | 新增 `[Body]` 规则 ④（禁止非 `[Guarded]` `NoInlining` 方法直接引用游戏成员），新增 `NormalizeDifficulty`/损坏媒体文件回归测试，设置 `CheckEolTargetFramework=false` |

### 线程安全 · 防护

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| Q9-1 | `CustomSongs`（`Current`、`s_baseFileName`、`s_baseSongId`）、`CustomMedia.PreviewSong` | 主线程、输入（HFTask）、音频、Addressables 线程共享的静态字段缺少 `volatile` | 标注 `volatile` |
| Q9-2 | `CustomSongs.ExtendToMediaLength` | 自制 JSON 若含 `initialBpm <= 0` 可能算出错误 `endPosition` | `bpm <= 0` 时默认使用 `120` |
| Q9-3 | `CustomMedia.GetCover` | 第 2 次加锁区间未重新检查 `MaxCoverCache` 上限，并发加载时可能超限 | 在第 2 次加锁插入前加入 `MaxCoverCache` 淘汰循环 |
| Q9-4 | `CustomSongs.cs`、`CustomSongPatches.cs` | 重构后残留未使用的 `using` | 清理 |

### 确认项（游戏内）

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)`。
- 选曲界面显示 `custom` 分类且无锁定，普通曲目锁定显示不变。
- 自制曲目游玩：判定条与按键显示器、All Perfect、自动游玩开/关、结算界面。

## 第 10 次（2026-11-19）：修改记录审计、回退短路/重构及测试台 `[Diag]`·`[NativeField]` 验证

验证：Release 构建 0 警告 0 错误，测试台退出码 0 — 54 项 `[Guarded]`、26 项 `[HarmonyPatch]`、10 项 `[Required]`、277 项 `[Layout]`、384 个 `[Body]` 方法（2 个非 `[Guarded]` NoInlining）、新增 5 项 `[Diag]`、新增 2 项 `[NativeField]`、8 项 `[BmsFind]`、10 项 `[TextSanitizer]`、`[PureLogic]` 失败 0 个。**此构建未在游戏内实机运行。**

### 修改记录审计（全量核对第 1~9 次历史与 `HookGuard` 键）

- 全量核对 `mod/*.cs` 中的 `[Guarded]`、`HookGuard.IsDisabled`、`HookGuard.Fail` 键，确认第 1~9 次审计记录与当前代码、`AGENTS.md`、`docs/hooks.md` 的一致性。
- 结果：发现并修复下方 U10-1~U10-3 共 5 处“调用侧未对预检禁用的 `[Guarded]` 键进行短路”的问题，以及字符串/原生偏移目标的离线验证空白（U10-4）。

### 更新耐受性 · 重构

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U10-1 | `PlayAssist.ApplyAutoPlay` / `ReadIsScorable` | 即使 `InGameSettingHelper.IsScorable` 在预检失败，`ApplyAutoPlay` 仍只检查 `AutoPlayHook`，先开启 `Extra.AutoPlay` 再因异常还原 | 在 `ApplyAutoPlay` 入口同时检查 `HookGuard.IsDisabled(IsScorableHook)`，若记录保护损坏则根本不开启 |
| U10-2 | `CustomMedia.SetClipData` | `SetClipDataDirect` 虽为 `[Guarded]`，但失败时未通过 `HookGuard.IsDisabled`/`Fail` 短路，更新后每次加载音频都会先抛异常再回退反射 | 使用 `SetClipDataDirectHook` 常量进行短路与上报 |
| U10-3 | `CustomSongs`（`PopulateSongMeta`、`SetSongField`、`SetPatternField`） | 3 个 `*Direct` 辅助虽为 `[Guarded]`，但调用侧未通过 `HookGuard.IsDisabled`/`Fail` 短路，可能按曲目/谱面数量重复抛异常 | 3 处全部用 `HookGuard.IsDisabled`/`Fail` 短路，首次失败（或预检）后直接走反射或跳过 |
| U10-4 | `DiagnosticPatches.cs`、`tools/interop-harness` | `DiagnosticPatches` 改为字符串（`TypeByName`）后脱离了离线测试台检查；2 个 `NativeField` 支持字段也无离线验证 | 将 `DiagnosticPatches.s_targets` 表驱动化（重构）+ 测试台新增 `[Diag]`（5 项）与 `[NativeField]`（2 项）检查 |
| R10-1 | `CustomMedia.GetCover`、`CustomSongs.MakeFirstNoteChart` | `GetCover` 的 LRU 淘汰循环在 1/2 次锁重复；`MakeFirstNoteChart` 在缺少 `notes`/异常 JSON 时可能 NRE | 提取 `EvictCoversIfFull()`，强化 `MakeFirstNoteChart` null/类型防护 |

## 第 11 次（2026-11-19）：复活反射回退层、测试台新增 `[Reflect]`·`[GuardKey]`

验证：Release 构建 0 警告 0 错误，测试台退出码 0 — 54 项 `[Guarded]`、26 项 `[HarmonyPatch]`、10 项 `[Required]`、277 项 `[Layout]`、388 个 `[Body]` 方法、5 项 `[Diag]`、2 项 `[NativeField]`、8 项 `[BmsFind]`、10 项 `[TextSanitizer]`、`[PureLogic]` 失败 0 个、新增 35 处 `[Reflect]` 调用点（3 个透传包装）、新增 `[GuardKey]`（42 处 `IsDisabled`、39 个 `Fail` 键、49 个 `[Guarded]` 键）失败 0。**此构建未在游戏内实机运行。**

### 发现：反射回退层在互操作类型上从未生效过

`UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty` 按“属性 → 支持字段（`_X_k__BackingField` 等）”顺序查找，但支持字段阶段仅用了 `Type.GetField`。Il2CppInterop 并非将 IL2CPP 字段暴露为托管字段，而是暴露为**同名属性**（托管字段仅是 `NativeFieldInfoPtr_*` 静态指针）。因此对于只有 getter 的 `SongInfo.Id` 或小写字段（`HEAudioClip._bytes`）等情况，回退始终返回 `false`。

用新 `[Reflect]` 检查跑修改前逻辑的实测：35 处调用点中有 17 个唯一名称（20 处读写）失败 — `HEAudioClip.bytes/audioFormat`、`SongCategoryResourceDataSet.categoryKey/displayedName/carouselBackground/detailFocusBackground/categoryColor`、`CategoryResource.resourceRenderType`、`SongInfo.Id/SonglistCategorizationTags/LockTypeString`、`PatternInfo.GroupId/PatternIndex/Level/PreciseLevel/Patterner/Difficulty`。在 `*Direct` 路径正常的当前构建中并未暴露，但第 1~10 次“更新破坏 `*Direct` 时会有回退兜底”的前提其实是假的。

### 更新耐受性 · 正确性

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U11-1 | `UpdateResilience` | 支持字段回退仅搜字段 → 在互操作类型上无效（见上实测） | 沿继承层次按**字段 → 属性**顺序搜索候选名（`FindBacking`，缓存可写/可读性），提取共用 `TrySet`/`TryGet`，新增无实例即可测试查找的 `CanResolve(Type, name, write)` |
| U11-2 | `SongCategoryResourceCollection_GetDataSet_Patch.CreateFallback` | 供体集合复制遍历字符串数组，无法离线验证名称 | 改用 `CopyMember(donor, target, name)` 包装器在各调用处传入常量 |
| U11-3 | `CustomSongs`（`IsPreferredBaseSong`、`ReadValidDifficulties`、`RegisterSongMeta`） | 仅用 `HookGuard.Fail` 关闭而未用 `IsDisabled` 短路。`IsPreferredBaseSong` 按谱面数（数百次）调用，更新后每次注入都会重复抛同样多异常 | 将键收拢为 `const`，三处入口均加 `IsDisabled` 短路 |
| U11-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | `IsCustom` 因绑定失败被关闭后，每次结算上报仍会重试 `IsCustom` 并抛异常 | 关闭后仅使用 `CustomSongs.Current != null`（与现有 catch 回退一致） |

### 测试台新增检查（`tools/interop-harness/ReflectCheck.cs`）

- **`[Reflect]`**：对模组 IL 进行栈模拟（线性扫描 + 分支目标快照），提取每处 `SafeSet`/`SafeGet` 调用点的（目标参数静态类型, 名称常量），反射调用模组自身的 `UpdateResilience.CanResolve` 检查能否在互操作类型上找到。原样转发自身参数的方法被识别为“名称透传包装”（不动点迭代）并检查其调用方。若名称非常量或目标静态类型非互操作类型则失败。自检：写 `SongInfo.Id` = true、不存在名称 = false，否则失败（防 `CanResolve` 退化）。
- **`[GuardKey]`**：将第 10 次的人工键核对机械化。① `IsDisabled(键)` 的键既不是 `[Guarded]` 名称也不是 `Fail` 键则失败（短路永不触发）；② 通过 `Fail(键)` 关闭的键若无 `IsDisabled` 短路处则失败（第 9·10 次 U9-3·U10-2·U10-3 类型 — 本次检出 U11-3·U11-4 共 4 处）；③ 键非字符串常量则失败（以键作参数的共用辅助除外）。
- 局限：栈模拟是针对 C# 编译器输出（前向分支、三元、`??`）的近似。通过 `calli` 或后向分支构造参数时可能丢失静态类型，此时会暴露为“静态类型未知”失败（不会放行）。

### 确认项（游戏内）

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)` — 本次修改在直接路径正常时不走回退，应与原行为一致。
- 自制曲目注入、选曲、游玩、结算界面无回归。

## 第 12 次（2026-11-20）：媒体时长误判、数据文件损坏耐受性、测试台新增 `[Mark]`·`[Fingerprint]`

验证：Release 构建 0 警告 0 错误，测试台退出码 0 — 54 项 `[Guarded]`、26 项 `[HarmonyPatch]`、10 项 `[Required]`、281 项 `[Layout]`、390 个 `[Body]` 方法、5 项 `[Diag]`、2 项 `[NativeField]`、8 项 `[BmsFind]`、10 项 `[TextSanitizer]`、`[PureLogic]` 失败 0 个（新增 Ogg 伪页回归）、35 处 `[Reflect]`、`[GuardKey]` 失败 0、新增 4 项 `[Mark]`、新增 3 项 `[Fingerprint]` 失败 0。**此构建未在游戏内实机运行。**

### 正确性 · 数据耐受性

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C12-1 | `MediaDuration.ReadOgg` | 反向扫描文件末尾 64KB 并取首个 `"OggS"` 的 granule 作时长。音频数据中偶然的 `OggS` 字节或其他逻辑流页面会被误认。**实测**（修改前代码跑新回归测试）：2 秒文件被读成 22,675 秒 → 自制谱面结尾可能被延得一样长 | 增加页头校验（版本 0、分段表在缓冲区内）+ 与首页比特流序列号匹配。在 `PureLogicTests` 新增伪尾页回归 |
| C12-2 | `CustomCharts.Process` / `ReadAll` | 谱面流读取失败时以空数组继续，导致没有覆写 JSON 的**普通曲目**也变成空谱面流 | `ReadAll` 失败时返回 `null`，若原流可寻址（`CanSeek`）则倒回开头原样返回 |
| C12-3 | `CustomSongs.LoadSongIdMap` / `SaveSongIdMap` | `File.WriteAllText` 直接覆盖写入，保存中途退出会截断文件，下次启动读取失败 → 空映射 → 立即覆盖，导致**所有自制曲目的 `hwa_NNN` 与 `PatternIndex` 重新编号**（损坏文件也消失） | 写入临时文件并用 `File.Replace` 替换（保留 `.bak`）。读取失败时将损坏文件保留为 `.corrupt`，从 `.bak` 恢复后立即重存 |
| C12-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | 读不到谱面编号时的回退用了 `CustomSongs.Current`，而 `Current` 会在 `PlayDirector.Exit`/返回选曲时清空。`SendGameEnd` 与 `Exit` 的顺序**未实测**，存在将自制曲目结果误判为普通曲目发往服务器的隐患 | 改用清理时不清空的 `CustomSongs.LastStarted`（最近一次 `RequestGameStart` 的曲目，普通曲目为 null）判定 |

### 测试台新增检查

- **`[Mark]`**（`ReflectCheck.RunMarkKeys`）：核对 `ModHealth.Mark(键)` 常量与 `ReportPlay` 中的 `s_fired.Contains(键)` 常量。被检查的键若无人 Mark 会每局误报“Hook 未调用”，仅 Mark 而不检查则为死标记 → 两者均判失败。
- **`[Fingerprint]`**（`Program.VerifyFingerprint`）：将 `ModHealth.TestedBuildId`、`TestedGameAssemblySize`、`TestedLocateCount` 常量与已安装游戏的清单 `buildid`、`GameAssembly.dll` 大小、Locate 严格条件数量核对。将更新后确认步骤第 4 步（更新验证基准）机械化 — 若游戏已变则**故意失败**并打印应更新的值。

### 确认项（游戏内）

- 扫描自制曲目后确认生成 `UserData\PLATiNALAB\song_ids.json` 与 `song_ids.json.bak`（第二次保存起）且曲目编号保持不变。
- 自制曲目结算界面：`SendGameEnd 서버 전송 생략` 日志（正常路径命中 `IsCustom`，行为无变化）。

## 第 13 次（2026-11-20）：Harmony 参数绑定离线验证（`[PatchArgs]`）、MP4/UTF-8/BMS/悬浮窗边界值修复

验证：Release 构建 0 警告 0 错误，测试台退出码 0 — 54 项 `[Guarded]`、26 项 `[HarmonyPatch]`、新增 30 个 `[PatchArgs]` 方法、10 项 `[Required]`、283 项 `[Layout]`、390 个 `[Body]` 方法、5 项 `[Diag]`、2 项 `[NativeField]`、8 项 `[BmsFind]`、10 项 `[TextSanitizer]`、`[PureLogic]` 失败 0 个（新增 MP4 时长未定/非标版本、过长 UTF-8、Tab 分隔 BMS 头部回归）、35 处 `[Reflect]`、`[GuardKey]`、4 项 `[Mark]`、3 项 `[Fingerprint]` 失败 0。**此构建未在游戏内实机运行。**

### 更新耐受性 · 测试台新增检查

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| U13-1 | `tools/interop-harness/Program.cs`（`[PatchArgs]`） | `[HarmonyPatch]` 仅检查目标方法是否存在，未校验 `Prefix`/`Postfix`/`Finalizer` 的按名绑定参数（`patternId`、`songId`、`patternStream` 等）及 `__instance`/`__result`/`__0`/`__state` 是否与目标签名匹配。更新改名后构建与测试台均通过，运行时打 Harmony 补丁才失败 | 新增 `VerifyPatchMethodParameters` — 将 26 个 `[HarmonyPatch]` 类中的 30 个补丁方法参数名、类型与特殊参数绑定离线核对真实互操作 `MethodInfo` |

### 正确性 · 边界值修复

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C13-1 | `MediaDuration.ReadMp4` / `FindBox` | ISO/IEC 14496-12 的未定长度（`0xFFFFFFFF`/`ulong.MaxValue`，分段/流式 MP4）被直接除以时间刻度算出约 49.7 天；非 0/1 的 `mvhd` 版本按版本 0 处理；64 位扩展盒大小（`size == 1`）缺少边界/溢出检查 | 显式校验 `version` 0/1；`0`/`uint.MaxValue`/`ulong.MaxValue` 返回 `null`；`FindBox` 增加范围/溢出检查及 `PureLogicTests` 回归 |
| C13-2 | `EncodingHelper.IsValidUtf8` | 手动位检查放行了过长 UTF-8（`0xC0`/`0xC1`）、代理区（`ED A0..BF`）及超出 `U+10FFFF`，可能将有效 CP949/GBK 字节（`0xC0 0xA1` 等）误判为 UTF-8 | 替换为严格 RFC 3629 `UTF8Encoding(false, throwOnInvalidBytes: true)` + 回归测试 |
| C13-3 | `BmsConverter.Parse` / `Convert` | 头部仅允许空格（`' '`）分隔而忽略制表符头部（`#TITLE\t...`、`#WAV01\t...`）；长条终点小于等于起点（`pos <= start`）仍生成 0 长度长条 | 支持 `HeaderSeparators = { ' ', '\t' }`；`pos <= start` 长条转为单键并警告 + 回归测试 |
| C13-4 | `PlayOverlay.UpdateJudgmentBar` | 添加新判定 tick（`TickN`）时仅 `s_label` 调用 `SetAsLastSibling()`，导致 `s_labelShadow` 被新 tick 遮挡 | 在 `s_label` 之前同步调用 `s_labelShadow.transform.SetAsLastSibling()` |

## 第 14 次（2026-11-22）：复审遗留项清理（v1.2.0）

验证：Release 构建 0 警告 0 错误，测试台退出码 0（`[PureLogic]` 失败 0 个 — 新增 WAV 时长与 `#RANDOM` 回归，其余检查同前）。**此构建未在游戏内实机运行。** 经所有者决定，本次暂不处理官方曲目也可开启自动游玩的范围问题（记录保护仍仅依赖 `IsScorable` 安全保护，游戏内未验证）。

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C14-1 | `CustomSongs.ExtendToMediaLength` / `MediaDuration` | 读不出音频时长时（Opus、WAV 等）静默 `return`，导致 `endPosition` 保持基准曲长 → BGM/BGA 播到一半跳转结算 | 新增 `MediaDuration.Audio`（RIFF 判为 WAV 否则 Ogg），无法读取音视频时长时输出警告日志 |
| C14-2 | `BmsConverter.Parse` | 忽略 `#RANDOM`/`#IF` 导致全部分支对象混在一起音符重叠 | 仅转换第 1 分支 + 警告（不支持嵌套 `#IF`）。回归测试 `BmsRandom` |
| C14-3 | `CustomSongs.IsCustomId` / `IsCustomSong` | 仅看前缀（`hwa_`），若官方曲目 ID 碰巧以 `hwa_` 开头会改变锁定/拥有判定 | 进一步确认是否已注册 ID（`s_byId`）。未通过原生前缀检查的普通曲目仍零分配退出 |
| C14-4 | `PlayOverlay` / `ModConfig` | 判定条（24×300）与按键框（44）为固定像素，在 4K/HiDPI 上偏小 | 新增 `OverlayScale`（0.5~4），布局缓存键纳入缩放倍率 |
| C14-5 | `AddressableKeyRedirect.PatchedCount`、`ModHealth.cs` 的 `global using` | 无处读取的属性、藏在无关文件中的全局 using | 删除 / 移至 `mod/GlobalUsings.cs` |

### 确认项（游戏内）
- 选曲界面：普通曲目锁定显示是否与之前一致，`custom` 分类曲目是否未锁定（`IsCustomId` 变更）。
- 调高 `OverlayScale=2` 时判定条与按键显示器的布局及字号。
- 使用 WAV `music` 的自制曲目是否播放到结尾后再进入结算界面。

## 第 15 次（2026-11-23）：全量复审（轻量）

验证：Release 构建 0 警告 0 错误，测试台退出码 0（54 `[Guarded]`、26 `[HarmonyPatch]`、30 `[PatchArgs]`、10 `[Required]`、283 `[Layout]`、394 `[Body]`、35 `[Reflect]`、`[GuardKey]`、`[Mark]`、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

- 瓶颈检查：复核 `Locate` Hook（原生前缀检查后零分配退出）、`PlayOverlay.Update`（非游玩早退、tick 位置/文本仅版本变化时更新）、`ModConfig.Load`（仅开曲时、修改时间比对）— 无额外改进点。
- 全量审计（精读 `mod/` 22 个文件，含测试台与发布脚本）结果：
  - C15-2 `CustomSongs.ExtendToMediaLength`：仅凭初始 BPM 计算 `endPosition`，后半段加速的曲目因长度不足提前结束 → `BmsConverter.PositionAfterSeconds`（分段反映）。新增回归测试；初版在 `JsonValue<int>` 上 `TryGetValue<double>` 失败被测试台抓出，改为 JSON 文本解析。
  - C15-3 `BmsConverter.Convert`：重叠音符去重，显式 `lanes` 超过 5 个时截取前 4 个（回归测试 `BmsDuplicate`）。
  - C15-4 `CustomMedia.GetCover`：`File.ReadAllBytes` 异常时“失败文件”标记残留导致文件修改前不再重试 → 异常时移除标记。
  - 仅确认未修改项：`InGameSettingManager.Save` Postfix 在原函数抛异常时不执行可能导致自动游玩值未还原（未发现抛出路径，转 Finalizer 留待实机确认）；`GetCover` 并发调用时的瞬时 null（选曲 UI 在主线程，判定无影响）。
- C15-1 `Core.OnInitializeMelon`：启动日志硬编码 `v1.1.0` 与 1.2.0 不符 → 改用 `Info.Version`。
- 游戏构建仍为 `25981392`，故未更新验证基准常量。

## 第 16 次（2026-11-23）：全量复审 → v1.2.1

- C16-1 `CustomSongs.ExtendToMediaLength`/`PrepareChart`/`MakeFirstNoteChart`、`BmsConverter.Convert`：`JsonValue.GetValue<double>()` 在整数值（如缺少 `bgms` 时创建的 `["position"] = 1`）与字符串数字上抛出 `InvalidOperationException`，落入 `PrepareChart` 的 catch 导致静默跳过延长 → 统一为 `BmsConverter.ReadDouble`（兼容 int/double/JsonElement/字符串），新建 `bgms` 生成 `1.0`。回归测试 `ReadDouble`。
- C16-2 `BmsConverter.Parse`：不认识 `#ELSE`/`#ELSEIF` 导致第 1 分支与 `#ELSE` 分支一起进入，`#IFEND`（部分编辑器的 `#ENDIF` 别名）无法关闭分支导致后续对象全丢 → 追踪分支选中状态（`branchTaken`）。回归测试 `BmsElse`。
- C16-3 `BmsConverter.Convert` 去重：按（起点, 终点, 轨道）去重导致单键 + 同位置长条起点同时保留 → 按（起点, 轨道）合并并保留更长的音符。回归测试 `BmsOverlapHold`。
- C16-4 `#BPM 0`/负数进入 `initialBpm` → 忽略并默认 130。回归测试 `BmsZeroBpm`。
- C16-5 `PlayAssist.InGameSettingManager_Save_Patch`：将第 15 次“仅确认”的 Postfix 未执行问题改为 Finalizer（返回类型 void，无 `__exception` → 原异常仍原样抛出）。
- 瓶颈：新代码仅在谱面转换（每局 1 次），热路径无变更。

## 第 17 次（2026-11-23）：全量复审 → v1.3.0

- C17-1 `Core`/`SafePatcher`（**更新耐受性，最大漏洞**）：仅本模组还在依赖 MelonLoader 自动 `PatchAll`。Harmony `PatchAll` 顺序处理补丁类，只要有一个抛异常（目标删除、新增重载歧义、参数改名），后续类便全部跳过。这会导致 `ModHealth` 因缺少必需补丁整体关闭自制曲目，或让非必需功能（判定条、自动游玩等）静默消失。字符串目标 Hook（`PlayDirector "Awake"/"OnDestroy"`、`PatternPlayer "ProcessInputEvent"`）连编译错误都不会报。→ `[assembly: HarmonyDontPatchAll]` + `SafePatcher.ApplyAll`（按类 try/catch，与姊妹模组 sxtg2-update/DEFLATE/PUMP/muse-dash 同方式）。测试台 `[SafePatch]` 防止回退。
- C17-2 `CustomSong.MusicNames`：WAV 在播放（`CreateAudioClip` RIFF 判别）和时长（`MediaDuration.Audio`）上都已支持，但搜索列表只有 `.ogg`，导致 `music.wav` 被忽略而播放基准曲目音频，而 README 也说明支持 WAV → 补入 `.wav` 文件名（`.ogg` 优先）。
- C17-3 `PlayOverlay` 瓶颈：互操作的 `Mathf.*`、`Color`/`Rect`/`Vector2` 构造函数、`Rect.x` 等属性及 `Color.white` 并非托管代码，而是 `il2cpp_runtime_invoke`。判定条每个 tick（最多 32）每帧调用 `Mathf.Clamp01`、`new Color`、`Image.enabled` getter，`Update` 每帧读取 `Screen.width/height` 与 `s_root == null` → 改用 `Rgba`/`Vec2`/`Box`（直接字段赋值）、`MathF`、托管标志（`s_built`、`s_tickEnabled`、`s_labelShown`）及 30 帧间隔复查。图形精灵生成（逐像素 `Mathf`+`new Color`，300×24 即数万次）也改为托管代码。
- C17-4 其他热路径：`GetDataSet` Postfix 将 `__instance == null`（Unity 比较）移至键比较之后；`SoundData.FromHEAudioClip`（每次音效）与 `DetermineRunning` 解除（每帧）的 `== null` 改为 `is null`。`BuildNameBanners` 日志仅在 `DiagnosticLogs=1` 时输出。
- 仅确认未修改项：试听音频在主线程用 `File.ReadAllBytes` 读取的开销（每文件 1 次、8 项 LRU 缓存 — 大 WAV 选曲时可能短暂卡顿，异步化待实机确认 HEAudio 线程安全性后再做）；BMS 转换缓存时间戳缺少 `info.txt`（lanes）（`info.txt` 仅启动时读一次需重启 — 与现有行为一致）。
- 验证：构建与测试台已在游戏 PC 运行（结果见下方确认项与提交信息）。**此构建未在游戏内实机运行。**

## 第 18 次（2026-11-24）：v1.3.0 游戏 PC 构建·测试台实测验证 + 边界值加固

验证：Release/Debug 构建 0 警告 0 错误，测试台退出码 0（含 `[SafePatch]` 全部通过）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C18-1 | `PlayOverlay.Build` | 与第 17 次新增托管标志 `s_labelShown = false` 不同，`NewText` 后 `TextMeshProUGUI.enabled` 默认为 `true`，导致首次判定前初始状态不一致 | 在 `Build()` 中显式初始化 `s_label.enabled = false; s_labelShadow.enabled = false;` |
| C18-2 | `MediaDuration.ReadWav` | WAV 文件中 `data` 块出现在 `fmt ` 之前时因 `byteRate == 0` 立即返回 `null`；缺少 `fmt ` 块末尾边界检查 | 独立记录 `byteRate` 与 `dataLen`，无关顺序只要两者齐备即计算；校验 `body + 16 <= len` + 新增 `data`-first WAV 回归测试 |
| C18-3 | `BmsConverter.Parse` | 忽略 `#SETRANDOM n` 指定分支 `n` 始终固定为 1；指令用 `StartsWith` 可能误判共享前缀的非标头部；`headerOnly` 扫描时重复输出 `#RANDOM` 警告 | 应用 `#SETRANDOM n` 分支值；校验空格/制表符/行尾边界（`IsDirective`）；`headerOnly` 省略警告 + 新增 `BmsSetRandom` 回归测试 |
| U18-1 | `SafePatcher.cs` | 第 17 次云端提交（`4d32c8c`）漏掉 `using MelonLoader;`，导致 `[assembly: HarmonyDontPatchAll]` 编译错误（CS0246）；`ApplyAll` 无重复调用守卫 | 补加 `using MelonLoader;`，新增 `s_applied` 守卫与 `harmony`/`assembly` null 防护 |

## 第 19 次（2026-11-25）：离线独立运行提交（decf3b7）审计 → v1.4.0

对象：第 18 次之后合入的 `decf3b7`（Steam/服务器绕过与幕布补丁，1,067 行）及受其影响的现有路径。其余文件在第 18 次结果上复核。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含新增 `[Offline]`、`JsonMapFile`、`SongOwnership`）。已确认故意删去一行门控构建时 `[Offline]` 会失败（变异测试）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C19-1 | `SteamBypassPatches` 全部（38 个类） | 绕过无门控对所有用户生效：连 Steam 正常启动也跳过 SDK 初始化和登录并隐藏服务器错误弹窗 | 仅在 `Offline.Enabled`（配置 `OfflineMode`，默认 0，启动时读取一次）时生效。测试台 `[Offline]` 捕获门控缺失与 `[OfflineOnly]` 缺失 |
| C19-2 | `SongInfo.IsAvailable/IsNotOwned/IsLock/IsNewSongMarkTarget` | 删去自制曲判断并无条件解锁全部官方曲目 — 连未购买付费 DLC 曲目也开启（游戏内存在 `DlcProductIdCollection`） | 仅对自制曲目返回固定值。官方曲目在联机时将原始结果记入 `SongOwnership`（`UserData\PLATiNALAB\song_ownership.json`），离线时复现记录值、无记录则锁定 |
| C19-3 | `OfflineSession` `RequestGameStart`/`RenewGameSession`/`SendGameEnd` | 官方曲目也始终本地处理 → 联机用户的官方曲目记录无法上传服务器。删去 `CustomSongsAllowed` 检查，且 `SendGameEnd` Hook 关闭时自制曲结果可能发往服务器（删去 `LastStarted` 判定 — 第 11 次修复的回退） | 仅在 `OfflineMode=1` 时本地处理官方曲目。恢复自制曲判定、`LastStarted` 回退与 `CustomSongsAllowed` 检查 |
| C19-4 | `Application.Quit` Prefix | 无条件返回 `false` → 游戏菜单退出失效 | 仅在离线模式且登录完成前或拦截错误弹窗后 15 秒内拦截（`Offline.ShouldBlockQuit`） |
| C19-5 | 离线资料 | 公开 DLL 中硬编码作者的 Steam ID 与昵称 | 改由 `OfflineUserId`/`OfflineNickname` 配置（默认 `PLAYER`） |
| C19-6 | `CurtainBypassPatches` | 联机时也强制关闭幕布（可能破坏原版演出）。每次 `DetailViewerManager.SetSong`（切曲）都会全场景调用 2 次 `FindObjectsOfType` — 选曲滚动瓶颈 | 仅离线模式清理幕布。`SetSong` 路径距上次清理不足 1 秒则跳过。保留 `SectionController.Initialize`（自制谱面防护） |
| C19-7 | 拥有记录 Hook 中的曲目 ID 读取（防止新代码瓶颈） | 判定 getter 每首曲目被调用多次，若通过 getter（`il2cpp_runtime_invoke`+字符串分配）读取 ID 会按曲目数量累积开销 | `CustomSongs.ReadSongIdCached`：按支持字段的 IL2CPP 字符串指针缓存，即使指针相同也重新对比内容（零分配）防地址复用误判，前 32 次与 getter 核对。变更后 3 秒在主线程保存一次 + 退出时保存 |
| C19-8 | `song_ids.json` 读写 | 损坏恢复与替换保存逻辑仅在 `CustomSongs` 中，无法复用于新文件 | 抽离为 `JsonMapFile`（测试台回归测试：生成 `.bak`、留存 `.corrupt` 后恢复、连备份也损坏时初始化、最小值过滤） |
| C19-9 | `SongOwnershipStore` 构造函数（测试台发现的新代码缺陷） | 仅含超范围比特的条目作为空记录留存 | 掩码后为 0 则丢弃 |

设计决策（所有者确认，2026-11-25）：离线模式为可选启用，官方曲目拥有判定复现联机记录。不在公开发布版本中加入解锁未购付费曲目的功能。

确认项（游戏内）：
- `OfflineMode=0` + Steam：登录、官方曲目记录上传、菜单退出是否与原版一致；打开选曲界面后退出是否生成 `song_ownership.json`；选曲滚动体感速度（新增拥有记录 Postfix）。
- `OfflineMode=1`：无 Steam 启动 → 仅已拥有曲目解锁、未拥有曲目锁定、结算界面、幕布清理、菜单退出（登录后・错误 15 秒后）工作正常。

## 第 20 次（2026-11-25）：v1.4.0 全量复审 → v1.4.1

对象：精读 `mod/` 27 个文件中第 19 次新增/修改路径（`OfflineMode`、`SteamBypassPatches`、`CurtainBypassPatches`、`SongOwnership(Store)`、`JsonMapFile`、`ModHealth`、`CustomSongPatches` 拥有判定），其余在第 19 次结果上复核热路径。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 71 `[HarmonyPatch]`、78 `[PatchArgs]`、10+7 `[Required]`、44 `[Offline]` 全部 0 失败）。已确认故意写错一个离线必需名称（`SteamAPI.InitExx`）时新 `[Required]` 会失败（变异测试）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C20-1 | `ModHealth`（更新耐受性） | 必需补丁检查只看自制曲路径。`OfflineMode=1` 时若 Steam SDK/登录绕过补丁因更新缺失（`SafePatcher` 仅跳过该类），会无原因日志地启动失败或卡在登录等待 | 仅在离线模式检查 7 种 `s_offlineRequiredPatches`，记录 `[Health] 오프라인 모드 필수 패치 누락` + 处理建议（`OfflineMode=0`）。不关闭自制曲注入。测试台 `[Required]` 核对名称 |
| C20-2 | `Offline.ShouldBlockQuit`（更新耐受性） | “登录完成前”判定仅在 `LoginAndLoadProfile` 绕过成功或 `SongSelectDirector.Awake` 时解除。若更新导致两处 Hook 同时失效，菜单退出将永久被拦 | 启动 180 秒后视为引导完成 + 输出警告日志 |
| C20-3 | `Application.Quit` | 仅给 `Quit()` 打补丁 — 若游戏使用 `Quit(int)`（或更新后改用），离线运行遇错会直接退出 | 新增 `Application_QuitExitCode_Patch`（同策略，`[OfflineOnly]`） |
| C20-4 | `CurtainBypassManager`（瓶颈） | 第 19 次限流后选曲滚动时仍每秒执行 2 次全场景 `FindObjectsOfType` | 上次清理残留幕布为 0 个时设 `s_sceneClean` → 在下次场景切换信号（`Awake`·`OnSceneVisible`·`Leave`）前跳过 `SetSong` 路径扫描 |
| C20-5 | `SteamBypassPatches` 日志（瓶颈） | 离线时所有 API 调用均失败，导致假响应与拦截错误弹窗日志每次调用都写入 `Latest.log`（社交排行可能在每次切曲时调用） | 10 种假响应成功日志改用 `Offline.LogOnce`，7 处错误弹窗拦截警告改用 `Offline.WarnThrottled`（每键 10 秒，显示省略条数） |
| C20-6 | `JsonMapFile.Write`（数据耐受性） | 在不支持 `File.Replace` 的卷（FAT32、网络盘、部分同步盘）或 `.bak` 被锁时保存直接失败 → `song_ownership.json` 每 3 秒无限重试 | 失败时改用复制 `.bak` + 覆盖移动保存，输出警告日志 |

仅确认未修改项：
- `JsonMapFile.TryRead` 按 `OrdinalIgnoreCase` 读键。若存在仅大小写不同的官方曲目 ID 可能会合并拥有记录，但未见此类情况 — 与 `song_ids.json`（文件夹名，Windows 不区分大小写）共用故保留。
- 联机时若在服务器拥有信息到达前调用判定 getter，可能写入临时值。因值变化时会覆盖，正常打开一次选曲界面再退出即可保留准确值（与 README 推荐顺序一致）。
- 初版实现的 `ConcurrentDictionary.GetOrAdd` Lambda 触发了 `CS0656` → 改写为无 Lambda 形式（已记录于 `AGENTS.md` Dead Ends）。

确认项（游戏内）：`AGENTS.md` §7 第 20 次条目。

## 第 21 次（2026-11-26）：精读第 20 次略读的文件 → v1.4.2

对象：第 20 次偏重离线路径。本次精读 `AddressableKeyRedirect`、`OfflineSession`、`PlayAssist`、`CustomMedia`、`CustomCharts`、`CustomSongs` 判定路径以及 `PlayOverlay` 更新/创建路径。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 366 `[Layout]`、536 `[Body]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C21-1 | `CustomSongs.IsCustomSong`（瓶颈） | 匹配 `hwa_` 前缀后每次都调用 `SongInfo.Id` getter（`il2cpp_runtime_invoke` + 字符串分配）检查是否已注册。自制曲目在每次 `IsAvailable/IsNotOwned/IsLock/IsHidden` 判定都会走此路径 | 改用第 19 次的指针缓存 `ReadSongIdCached` 读取 |
| C21-2 | `CustomSongs.ReadSongIdCached`（瓶颈） | 每次查询/写入缓存加锁 2 次。判定 getter 也可能在加载线程调用，存在锁竞争风险 | 改用 `ConcurrentDictionary` 无锁读取 |
| C21-3 | `CustomMedia.GetCover`（瓶颈） | 选曲界面刷新横幅时为每张自制封面调用 `File.GetLastWriteTimeUtc`（磁盘元数据查询） | 同一封面 1 秒内无 stat 直接返回缓存（热重载最多延迟 1 秒生效） |
| C21-4 | `PlayOverlay.Update`/`Build`（更新耐受性・泄漏） | 若更新导致 uGUI/TMP 成员变更使 `Build()` 中途失败，半成品根 `GameObject` 会每帧新建堆积。更新失败仅靠 `WarnOnce` 减日志但仍每帧抛异常 | `Build` 失败时销毁根节点（`DestroyRoot`）。连续 120 帧出错则本次运行禁用悬浮窗并输出错误日志 `[PlayOverlay] … 연속 오류` |

仅确认未修改项：
- `CustomCharts.ToStream` 在 `MemoryStream` 构造失败时返回空流（不回退原流）。若互操作 `MemoryStream` 构造函数已损坏，其他路径也已一并失效，故保留。
- `AddressableKeyRedirect.Prefix` 为每个自制键新建 IL2CPP 字符串。每局仅数次，不缓存。
- `InGameSettingManager.Save` 与 `BGAPlayer.SetClip` 中的 Unity `== null` 仅在保存/开局时执行一次，保留。

确认项（游戏内）：`AGENTS.md` §7 第 21 次条目。

## 第 22 次（2026-11-26）：应对游戏更新（Build 26909943）实测・Addressables 查找短路・试听清理加固 → v1.4.3

对象：核对游戏更新后的二进制指纹、`AddressableKeyRedirect` 键查找路径、`CustomMedia` 试听生命周期、`PlayOverlay` 切曲初始化。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（72 `[HarmonyPatch]`、79 `[PatchArgs]`、通过更新后的 `[Fingerprint]` 等全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C22-1 | `ModHealth.TestedBuildId` / `TestedGameAssemblySize`（指纹更新） | 游戏更新导致 Steam 清单 `buildid` 变为 `26909943`、`GameAssembly.dll` 大小变为 `107,589,120` 字节，测试台 `[Fingerprint]` 失败并启动警告 | 更新至最新构建基准（`26909943` / `107589120`）通过指纹验证 |
| C22-2 | `CustomSongs.FindIdIn`（瓶颈） | `Addressables.Locate` 每次加载资产（数百~数千个）都会调用，却不先检查前缀就线性遍历整张 `s_songsByIdLengthDesc` 数组 | 先检查 `text.Contains(IdPrefix)` 短路，非自制资产加载时以 O(1) 完全跳过数组遍历 |
| C22-3 | `CustomMedia.PreviewSong` / `PreviewSoundController.Stop`（防状态泄漏） | 仅 Hook 了 `PreviewSoundController.Play` 而无 `Stop`，停止试听后 `PreviewSong` 仍残留为前一首自制曲目，阻塞音频缓存淘汰且试听官方基准曲目时有误播上一首自制音频的风险 | 新增 `PreviewSoundController.Stop` Prefix Hook，安全重置 `CustomMedia.PreviewSong = null;` |
| C22-4 | `PlayOverlay.Reset`（初始化稳定性） | `Reset()` 清空了判定列表却保留 `s_labelShown` 标志，重开曲目时首帧可能闪现上一局最后的判定文本 | 在 `Reset()` 中显式初始化 `s_labelShown = false;` |

确认项（游戏内）：`AGENTS.md` §7 第 22 次条目。

## 第 23 次（2026-11-27）：BMS 变速兼容性・长条关键词规范化・I/O 与集合深度优化 → v1.4.4

对象：`BmsConverter` 通道解析与 Key 音角色判定、`CustomCharts` 时间戳 I/O、`MediaDuration` WAV 块防护、`OfflineSession` 空值防护、`PlayOverlay` tick 过期处理。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（72 `[HarmonyPatch]`、79 `[PatchArgs]`、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C23-1 | `BmsConverter.Parse`（BMS 兼容性 Bug） | `#WAV` 出现 3 位键（001~999）时 `width=3`，导致按 BMS 标准固定为 2 位键（`#BPMxx`）的 08 通道（BPM 变更）也被按 3 位切片而丢失或损坏变速 | 通过 `int w = (channel == "03" \|\| channel == "08") ? 2 : width;` 将 08 通道也固定为 2 位宽度 |
| C23-2 | `BmsConverter.RoleOf`（Key 音匹配遗漏） | 仅匹配 `"hold start"`、`"holdstart"`，谱师常用的下划线/连字符命名（`hold_start`、`hold-start`、`long_start`、`hold_end`）被当成普通单键 | 用去除空格、下划线、连字符后的规范化字符串（`normalized`）检查，支持广泛命名 |
| C23-3 | `CustomCharts.StampOf`（I/O 瓶颈） | 连续调用 `File.Exists` 与 `File.GetLastWriteTimeUtc`，每个文件产生 2 次系统调用 | 省去 `File.Exists` 直接调用 `GetLastWriteTimeUtc`（文件不存在时处理为 0），stat 磁盘系统调用减半 |
| C23-4 | `MediaDuration.ReadWav`（死循环防护） | 异常块或 `size` 溢出导致 `nextPos <= pos` 时可能死循环 | 新增 `if (nextPos <= pos) break;` 安全保护 |
| C23-5 | `OfflineSession.ComputeAccuracy`（防御性编程） | `request.Judge` 为 null 时调用 `AccuracyV2Formula` 可能发生 NRE | 新增 `request?.Judge == null ? 0 : ...` 空值守卫 |
| C23-6 | `PlayOverlay.UpdateJudgmentBar`（GC/集合优化） | 全部 tick 过期时 `RemoveRange(0, expired)` 会引发不必要的数组元素搬移 | `expired >= s_history.Count ? s_history.Clear() : ...` 实现 O(1) 清空 |

确认项（游戏内）：`AGENTS.md` §7 第 23 次条目。

## 第 24 次（2026-11-27）：BGA 绝对路径稳定化・拦截 VRAM 泄漏・拥有权无锁化・BMS 稳定排序 → v1.4.5

对象：`CustomMedia` 视频路径与封面精灵 VRAM 管理、`SongOwnershipStore` 锁竞争消除、`BmsConverter` 解析顺序保障、`CustomSongs` 曲目编号范围校验。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（72 `[HarmonyPatch]`、79 `[PatchArgs]`、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C24-1 | `CustomMedia.Apply`（BGA 播放失败 Bug） | 使用 `new Uri(path).AbsoluteUri` 时路径中的 `#`、空格等会被 URL 编码（`%23`、`%20`），导致 Windows Media Foundation 后端无法打开文件 | 按 Unity 官方标准建议直接传入 `Path.GetFullPath(path)`，保障特殊字符/空格/Unicode 路径正常播放 |
| C24-2 | `CustomMedia.GetCover`（GPU VRAM 泄漏） | 创建 `Texture2D` 后若 `Sprite.Create` 阶段抛异常，纹理实例会变成孤儿导致 VRAM 泄漏 | 用 `try-catch` 包裹并在 `Sprite.Create` 异常时显式 `Destroy(tex)` |
| C24-3 | `SongOwnershipStore`（选曲热路径瓶颈） | 离线模式选曲界面反复查询所有曲目拥有状态时使用 `lock (_lock)` 同步引起线程竞争 | 改用 `ConcurrentDictionary<string, int>` 使读取（`TryGet`）完全无锁化 |
| C24-4 | `BmsConverter.BmsObject`（排序不稳定） | `List<T>.Sort()` 为不稳定排序，同位置同通道对象的先后顺序可能随机打乱 | 在 `BmsObject` 中记录解析序号 `Index` 并在比较时加入索引对比，保障稳定排序 |
| C24-5 | `CustomSongs.LoadSongIdMap`（溢出防护） | 异常或损坏的曲目编号在计算 `PatternIndex = 990000 + number * 10 + i` 时有整数溢出风险 | 新增 `v is >= 1 and <= 99999` 范围有效性过滤 |

确认项（游戏内）：`AGENTS.md` §7 第 24 次条目。

## 第 25 次（2026-11-28）：计时限流稳定性・防止计时器下溢 → v1.4.6

对象：`CustomCharts` 自制谱面目录缓存、`CurtainBypassPatches` 幕布清理限流。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（72 `[HarmonyPatch]`、79 `[PatchArgs]`、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C25-1 | `CustomCharts.HasCustomChartFiles`（限流 Bug） | `s_customFilesCheckedAt` 初始值为 `long.MinValue` 时，`now - Volatile.Read(...)` 可能算术溢出/下溢导致首次限流检查出错 | 将 `last` 快照到局部变量并规范化差值比较 |
| C25-2 | `CurtainBypassManager.DismissAllCurtains`（限流 Bug） | `s_lastScanTick` 初始值为 `long.MinValue / 2` 时，`now - Interlocked.Read(...)` 可能导致限流判定异常放行或跳过 | 将 `last` 快照到局部变量并整理间隔比较 |

确认项（游戏内）：`AGENTS.md` §7 第 25 次条目。

## 第 26 次（2026-11-29）：修复限流溢出与悬浮窗文本残留回退、分段判别零分配、BMS 防护及文档同步 → v1.4.7

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 6 个）：第 25 次限流改动、第 22 次悬浮窗重置、`CurtainBypassPatches` 谱面判别、`BmsConverter` 异常 BPM/键宽、`CustomSongs` 谱面 JSON 防护、文档构建 ID 与统计一致性。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 BMS 回归测试、86 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C26-1 | `CustomCharts.HasCustomChartFiles`（致命 Bug，第 25 次回归） | 初始值 `long.MinValue` 下 `now - last` 发生 64 位有符号整数溢出变成负数，使 `< 5000` 恒为真 → `DumpCharts=false` 时一次也不扫描既有曲目自制谱面（`CustomCharts\*.json`） | 用 `last != long.MinValue && now - last < CustomFilesCacheTtlMs` 显式区分未查询初始状态 |
| C26-2 | `PlayOverlay.Reset`（UI Bug，第 22 次回归） | 仅将 `s_labelShown = false` 而未关闭实际的 `s_label`/`s_labelShadow.enabled`，导致在显示旧判定文本时重开/开曲无法进入 `else if (s_labelShown)` 分支，新曲首个音符前旧文本一直留在屏幕上 | 在 `Reset()` 中当 `s_built && s_labelShown` 时同步将 `s_label`/`s_labelShadow.enabled = false` |
| C26-3 | `CurtainBypassPatches` `SectionController_Initialize_Patch`（瓶颈・魔数） | 使用魔数 `patternInfo.PatternIndex >= 990000 \|\| CustomSongs.IsCustomId(patternInfo.GroupId)`，每首普通曲目都分配 `GroupId` 托管字符串 | 统一改用 `CustomSongs.IsCustom(patternInfo)`（`NativeField` 零分配快速路径） |
| C26-4 | `BmsConverter.Parse`（数据耐受性） | `#BPMxx` 出现 `Infinity`/`NaN`/负数时会存入 `BpmTable` 且 `Infinity > 0` 为真，JSON 序列化时可能抛异常；`#WAV` 1 位错写键会使宽度变为 1 | `#BPMxx` 增加 `b > 0 && !double.IsInfinity(b)` 过滤，确保对象宽度 `Math.Max(2, ...)` |
| C26-5 | `CustomSongs.PrepareChart`（数据耐受性） | 用户 `chart.json` 的 `bgms` 数组含 `null` 或非对象元素时 `b!["sound"]` 抛异常 | 增加 `if (b is JsonObject bo) bo["sound"] = baseSound;` 安全守卫 |
| C26-6 | 文档与测试台（`README`、`PROGRESS`、`docs/hooks`、`PureLogicTests`） | 残留旧版构建 ID（`25981392`）、旧补丁统计（`26个`、`71个`）、遗漏 `PreviewSoundController.Stop`、未反映 `Save` Finalizer | 全面同步至最新构建（`26909943`）与实测数值，在 `PureLogicTests` 新增异常 `#BPMxx`、3 位 WAV+08 通道、`hold_start`/`hold-end` 回归测试 |

确认项（游戏内）：`AGENTS.md` §7 第 26 次条目。

## 第 27 次（2026-11-29）：全量清理负数初始时间戳、BMS 数字零分配、强化离线反射回退 → v1.4.8

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：计时限流（`CurtainBypassPatches`、`OfflineMode`）、`BmsConverter` 数字解析/零分配/`#LNOBJ` 比较、`CustomCharts.Sanitize` 去除字符串分配、`SteamBypassPatches` 离线资料/奖励映射更新耐受性、`CustomSongs`/`PlayOverlay` 防护与缓存。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 `ReadDouble`/`PositionAfterSeconds` 防护测试、88 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、39 `[Reflect]`、`[GuardKey]` IsDisabled 76 / Fail 69 / Guarded 80、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C27-1 | `CurtainBypassPatches`、`OfflineMode`（计时器初值） | `s_lastScanTick`、`s_lastBlockedErrorTick`、`WarnThrottled` 仍残留 `long.MinValue / 2` 负数初值，易受有符号整数溢出/下溢影响 | 初值统一为 `0` 并用 `last > 0 && now - last < ...` 显式区分未初始化状态 |
| C27-2 | `BmsConverter` `TryDouble`、`PositionAfterSeconds`、`Convert`（数据耐受性） | `TryDouble` 未过滤 `NaN`/`Infinity`；`PositionAfterSeconds` 允许负数/`NaN` 键；`#LNOBJ` 比较仅依赖区分大小写的 `==` | `TryDouble` 拦截 `NaN`/`Infinity`、`PositionAfterSeconds` 过滤 `p >= 0`、`#LNOBJ` 比较改用 `OrdinalIgnoreCase` |
| C27-3 | `BmsConverter.ReadDouble`、`CustomCharts.Sanitize`（瓶颈・消除分配） | `ReadDouble` 对所有数字节点分配 `ToJsonString()`；`Sanitize` 对正常键也每次新建 `StringBuilder` | 增加 `TryGetValue<double/int/long>` 零分配优先路径，以及 `IndexOfAny` 正常键零分配短路 |
| C27-4 | `SteamBypassPatches`（`UserSurface.GetUserProfile`、`RewardManager.Load`）（更新耐受性） | `UserProfile.Nickname`/`PlayerCode` 与 `RewardManager._newRewardMap` 仅用直接赋值，更新时无回退路径 | 拆分为 `[Guarded]` 直接路径 + `UpdateResilience` 反射回退并纳入测试台 `[Reflect]` 验证 |
| C27-5 | `CustomSongs.IsCustomSong`、`PlayOverlay.ShapeSprite`（短路・缓存） | 加强注册曲目为 0 时的 `IsCustomSong` 短路，缓解 `ShapeSprite` 缓存超过上限（64）时批量销毁频率 | 新增 `s_byId.Count == 0` 短路，将 `s_shapeSprites` 上限提高至 128 |
| C27-6 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 `ReadDouble` 新路径与 `PositionAfterSeconds` 异常键防护回归测试及第 27 次统计/文档更新 | 新增 `PureLogicTests` 回归用例并同步全部文档至 v1.4.8 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 27 次条目。

## 第 28 次（2026-11-29）：隔离离线登录/序章 Hook、消除热路径重复、加固模板/媒体防护 → v1.4.9

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`SteamBypassPatches` 的离线会话/序章隔离、`CustomSongs`/`AddressableKeyRedirect`/`PlayOverlay` 热路径优化、`BmsConverter`/`MediaDuration`/`MakeFirstNoteChart` 防护。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 `#LNOBJ`/Ogg 头部测试、89 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、39 `[Reflect]`、`[GuardKey]` IsDisabled 78 / Fail 71 / Guarded 82、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C28-1 | `SteamBypassPatches`（`LoginProcedure`、`TitleDirector`）（更新耐受性） | `SetupOfflineSession` 与 `LoginAndLoadProfile` 共用同一 `[Guarded]` 键，任一 `RuntimeDatabase` 字段变更就会关闭整个登录补丁；`LoadNextScene` 失败时也一并中断 `CompletedTask` 返回 | 拆分为独立键与隔离方法 `LoginProcedure.SetupOfflineSession`、`TitleDirector.LoadNextSceneDirect` 保护主体补丁（`SuccessResult`、`CompletedTask`） |
| C28-2 | `CustomSongs.IsCustomSong`、`AddressableKeyRedirect.Prefix`（瓶颈・重复） | 判定自制曲时 `IsCustomSong` 丢弃 `TryReadPointer` 读出的 `idPtr` 并在 `ReadSongIdCached` 中重读；`Locate` 通过原生扫描后又重做托管 `Contains` 且 0 曲时不短路 | 拆出 `ResolveSongIdFromPtr(idPtr)` 消除重复原生查询；新增 `CustomSongs.HasSongs` 短路与 `confirmedHasPrefix` 省去重复 `Contains` |
| C28-3 | `PlayOverlay` `UpdateJudgmentBar`、`UpdateKeyViewer`（每帧短路） | 在无任何 tick/文本的空闲区间或未绑定按键状态下也每帧执行循环与缓冲区检查 | 空闲状态（`s_history.Count == 0 && s_ticks.Count == 0 && !s_labelShown`）与 `labels.Length == 0 && s_keys.Count == 0` 提前短路 |
| C28-4 | `CustomSongs.MakeFirstNoteChart`（模板谱面稳定性） | 缺少异常负数/`NaN`/`Infinity` 音符位置过滤，且 `endPosition` 短于首音符时可能提前结束 | 过滤正常位置（`pos >= 0`）并保证至少 `endPosition >= Math.Ceiling(firstPos) + 2` |
| C28-5 | `BmsConverter` `#LNOBJ`、`MediaDuration` `ReadOgg`/`FindBox`（数据防护） | `#LNOBJ` 长度不一致与长条区间内可能残留孤儿 `openHold`；未校验损坏 Ogg 首页版本 | 按 `width` 规范化 `#LNOBJ` 并清理重叠 `openHold`；加强 Ogg 首页版本（`headBuf[4] == 0`）与 MP4 `size <= 0` 校验 |
| C28-6 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 `#LNOBJ` 小写/多余长度与 Ogg 非标头部回归测试及第 28 次统计同步 | 新增 `PureLogicTests` 回归测试并同步全部文档至 v1.4.9 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 28 次条目。

## 第 29 次（2026-11-29）：BMS/配置解析防护、去除字符串分配、离线会话逐字段反射回退 → v1.5.0

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`BmsConverter` `#WAV` 预分类与引号/`NaN` 防护、`CustomSongs` 重复难度与 `FindIdIn` 查找、`ModConfig` `#RGB`/`#RGBA` 与钳位、`PlayOverlay` `KeyLabel` 缓存、`SteamBypassPatches` 离线会话与 `LoginOutcome` 回退。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 `#WAV` 引号/`NaN` 防护测试、95 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、44 `[Reflect]`、`[GuardKey]` IsDisabled 84 / Fail 77 / Guarded 88、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C29-1 | `SteamBypassPatches`（`LoginProcedure`、`LoginSurface`）（更新耐受性） | 5 个 `RuntimeDatabase` 属性捆绑在单个方法中，改 1 个就跳过其余所有设置；`new LoginOutcome(bool, string, bool)` 构造函数变更时无回退 | 将 5 个属性分别拆为独立 `[Guarded]` + `UpdateResilience` 反射回退；为 `LoginOutcome` 新增动态构造函数查找回退 |
| C29-2 | `BmsConverter.Convert`、`CustomSongs.FindIdIn`、`PlayOverlay.KeyLabel`（性能・消除分配） | BMS 转换循环每个音符都在 `RoleOf`（`ToLowerInvariant` + 3 次 `Replace`）分配大量临时字符串；`FindIdIn` 重搜整串；`KeyLabel` 每次 P/Invoke | 按 `#WAV` 键预缓存角色/BGM 标志；基于位置的 `IndexOf(IdPrefix)` 查找；`s_keyLabelCache` 缓存 |
| C29-3 | `CustomSong.Load`（重复难度防护） | `info.txt` 中重复填写同一难度或多语言别名时发生 `s_byKey` 冲突与重复谱面注入 | 规范化后去除重复难度并输出警告日志 |
| C29-4 | `BmsConverter` `#WAV`/`#LNOBJ`、`PositionAfterSeconds`（数据防护） | 双引号（`"`）包裹的 `#WAV` 文件名匹配失败；`NaN`/`Infinity` 可能传入 `PositionAfterSeconds` | 解析时去除两端双引号并防护 `startPos`/`seconds` 的 `NaN`/`Infinity` |
| C29-5 | `ModConfig.ColorOf`（配置输入防护） | 不支持 `#RGB`/`#RGBA` 短十六进制，且 `R,G,B,A` 超范围/`NaN` 值未钳位 | 支持 `#RGB`/`#RGBA`，拦截 `NaN`/`Infinity` 并将通道钳位至 `[0, 1]` |
| C29-6 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 `#WAV` 引号与 `PositionAfterSeconds` `NaN` 防护测试及第 29 次统计同步 | 新增 `PureLogicTests` 回归测试并同步全部文档至 v1.5.0 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 29 次条目。

## 第 30 次（2026-11-29）：BMS Span 零分配・单遍净化・分类/时长反射隔离 → v1.5.1

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`BmsConverter` 通道空格/BPM 范围/Span 分类、`CustomSongs` 媒体时长上限、`JsonMapFile` 空白键与临时文件清理、`TextSanitizer` 单遍扫描、`ModConfig`/`PlayOverlay` 位置整数编码、`CustomSongPatches` 分类键/谱面时长隔离。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 BMS 空格/BPM 范围与 `JsonMapFile` 空白键测试、97 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、46 `[Reflect]`、`[GuardKey]` IsDisabled 86 / Fail 79 / Guarded 90、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C30-1 | `CustomSongPatches`（`CategoryCacheFactory`、`DetermineRunning`）（更新耐受性） | 用于日志的 `SongCategoryKey` 绑定在 `AddCategory` 内，变动会导致添加 `custom` 分类本身失败；`DurationMicroSec` 直接访问失败时无回退 | 拆出 `CategoryCacheFactory.ReadSongCategoryKey`、`PatternPlayer.ReadDurationDirect` + 新增 `UpdateResilience` 反射回退 |
| C30-2 | `BmsConverter.ClassifyFileRole`、`TextSanitizer.Sanitize`（分配/扫描优化） | 每条 `#WAV` 分配 3 次（`ToLowerInvariant` + `Replace`）；`TextSanitizer` 对正常字符串遍历 3 遍 | 采用 `stackalloc char` 单遍 Span 规范化；将 `Sanitize` 预检合并为单循环 |
| C30-3 | `ModConfig.JudgmentBarSideCode`、`PlayOverlay`（每帧优化） | `UpdateJudgmentBar` 每帧对 `JudgmentBarSide` 字符串做 2 次忽略大小写比较 | 加载 `ModConfig` 时计算整数编码（`0/1/2`），每帧改用整数比较 |
| C30-4 | `BmsConverter.Parse`、`CustomSongs.ExtendToMediaLength`（数据防护） | 通道数据中的空格导致切片错位，极端 BPM 数值失控风险；损坏头部可能传入超长媒体时长（`> 7200s`） | 去除通道数据空格并限制 BPM 范围（`0.1~100000`）；限制有效媒体时长（`0 < s <= 7200`） |
| C30-5 | `JsonMapFile`（`TryRead`、`Write`）（存储稳定性） | 允许纯空白 JSON 键，保存异常时可能残留 `.tmp` 临时文件 | 过滤 `!string.IsNullOrWhiteSpace(k)` 并在 `Write` 失败时清理 `.tmp` |
| C30-6 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 BMS 空格/范围与 `JsonMapFile` 空白键测试及第 30 次统计同步 | 新增 `PureLogicTests` 回归用例并同步全部文档至 v1.5.1 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 30 次条目。

## 第 31 次（2026-11-29）：BMS 空槽零分配解析・BGA/分数反射回退・媒体过滤 → v1.5.2

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`BmsConverter` 空槽零分配/`#WAV`/`#BPM` 键净化、`CustomSongs.PrepareChart` `baseSound` 与最小时长防护、`MediaDuration.Cached` 共用过滤、`EncodingHelper` 空文件短路、`PlayOverlay` tick 循环、`CustomMedia` BGA/`OfflineSession` 分数反射回退。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 192 分割 BMS 与空文件编码测试、98 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、49 `[Reflect]`、`[GuardKey]` IsDisabled 88 / Fail 81 / Guarded 91、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C31-1 | `CustomMedia` `BGAPlayer`、`OfflineSession` `FinalScore`（更新耐受性） | 直接访问 `bga._videoPlayer` 与 `request.Score`/`FinalScore` 失败时无反射回退 | 拆出 `BGAPlayer.GetVideoPlayerDirect`、`OfflineSession.ReadFinalScoreDirect` + 新增 `UpdateResilience` 反射回退 |
| C31-2 | `BmsConverter.Parse`、`EncodingHelper`、`PlayOverlay`（性能・消除分配） | 解析 BMS 时数万个 `"00"` 空槽每次分配 `Substring`+`ToUpperInvariant`；空文件也创建 `MemoryStream`；预读取未激活 tick 槽位 | 先用 `IsAllZero(ReadOnlySpan<char>)` 检查实现 `"00"` 零分配；空文件立即返回；先判断 `i >= activeCount` |
| C31-3 | `CustomSongs.PrepareChart`、`MediaDuration.Cached`、`BmsConverter`（数据防护） | 仅检查 `baseRoot["bgms"][0]` 且缺少 `endPosition <= 0` 防护；`Cached` 可能存入异常时长；`#WAV`/`#BPM` 可能出现空键 | 遍历寻找有效 `sound` 并保证最小 `endPosition = 10`；拦截 `Cached` `<= 0`/`NaN`/`Infinity`；修剪键并防护空键 |
| C31-4 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 192 分割大量 `"00"` 槽与空文件编码回归测试及第 31 次统计同步 | 新增 `PureLogicTests` 回归用例并同步全部文档至 v1.5.2 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 31 次条目。

## 第 32 次（2026-11-29）：BMS 通道/切片零分配・Stamp 元组化・SectionRecords/谱面收集隔离 → v1.5.3

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`BmsConverter` `#PLAYLEVEL` 浮点四舍五入/默认拍号警告排除/消除通道与切片分配、`CustomCharts` `Stamp` 值元组化、`CustomSongs` 等级与基准谱面收集隔离、`ModConfig` 引号与逗号小数兼容、`OfflineSession` `SectionRecords` 反射回退。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 `#PLAYLEVEL` 四舍五入与默认拍号测试、100 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、51 `[Reflect]`、`[GuardKey]` IsDisabled 90 / Fail 83 / Guarded 93、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C32-1 | `OfflineSession` `EnsureSectionRecords`、`CustomSongs` `CollectBasePatterns`（更新耐受性） | `SectionRecords` 直接访问失败时无回退；`CollectBasePatterns`（`LineModeType`）耦合在 `Inject` 函数体内 | 分别隔离为独立 `[Guarded]` 键 + `UpdateResilience` 反射回退 / `basePattern` 回退 |
| C32-2 | `BmsConverter.Parse`、`CustomCharts.StampOf`（消除分配） | 每个通道/切片双重分配 `Substring`+`ToUpperInvariant`；每次谱面缓存查询分配 `params string[]`+`StringBuilder` | `InternChannel` 返回常量、`SliceUpper` 单次分配；`CachedChart.Stamp` 转为值元组 |
| C32-3 | `BmsConverter`、`CustomSongs`、`ModConfig`（解析兼容性） | 忽略浮点 `#PLAYLEVEL 9.5`；对 `#00102:1.0` 4/4 默认拍号误报警告；不支持配置值引号与逗号小数点 | `TryPlayLevel` 四舍五入（`1~99`）；排除 `meter == 1.0`；`Trim('"')` 与 `Float` 逗号规范化 |
| C32-4 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 `#PLAYLEVEL` 四舍五入与默认拍号回归测试及第 32 次统计同步 | 新增 `PureLogicTests` 回归用例并同步全部文档至 v1.5.3 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 32 次条目。

## 第 33 次（2026-11-30）：修复悬浮窗空闲短路・修复 BMS 负小节/重复轨道・静态缓存上限・HookGuard 短路升级 → v1.5.4

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`PlayOverlay` 活跃 tick 短路与防 `-0.0 ms`、`BmsConverter` 负小节/重复轨道、`CustomSongs` ID 编号耗尽回退、静态缓存/日志上限、`CustomMedia` `UnityEngine.Object` 托管引用比较、`OfflineSession` 4 条路径升级 `HookGuard`。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 12 项 `[TextSanitizer]`、`[PureLogic]` 负小节/重复轨道测试、100 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、51 `[Reflect]`、`[GuardKey]` IsDisabled 94 / Fail 87 / Guarded 93 / 仅报告 11、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C33-1 | `PlayOverlay.UpdateJudgmentBar`、`Reset`（UI Bug） | 对象池 `s_ticks` 列表长度不为 0 导致首个音符后空闲短路失效；重开时活跃 tick 可能残留且显示 `-0.0 ms` | 引入 `s_activeTickCount` 同步短路与重置，`|ms| < 0.05` 时规范化为 `0` |
| C33-2 | `BmsConverter` `Parse`/`Convert`、`CustomSongs.Scan`（解析/ID Bug） | 放行负小节 `#-0111:01`；`lanes` 重复时覆盖前轨道；超过 99999 时下次启动 ID 不一致 | 应用 `NumberStyles.None`；`Distinct` 去重；扫描 `1..99999` 空闲编号回退 |
| C33-3 | `HookGuard`、`ModConfig`、`PlayOverlay`、`AddressableKeyRedirect`、`CustomMedia`、`CustomSongPatches`、`OfflineMode`（内存） | 静态日志/警告/文本缓存集合无上限，长时间运行可能无限增长 | 按集合施加 256~1024 上限 |
| C33-4 | `CustomMedia`（`GetClip`、`GetCover`、`BGAPlayer.SetClip`）（热路径） | 对 `UnityEngine.Object` 调用 `== null`/`!= null`（`il2cpp_runtime_invoke`） | 改用托管引用比较 `is null` / `is not null` |
| C33-5 | `OfflineSession`（`ComputeAccuracy`、`ComputeMastery`、`FillSnapshot`、`SetEmptyResponseArrays`）（更新耐受性） | 处于仅报告 `[Guarded]` 状态，更新损坏时每局结束都会重复抛异常 | 接入 `HookGuard.IsDisabled` 短路与 `HookGuard.Fail` 上报 |
| C33-6 | 测试台・文档（`PureLogicTests`、`Program`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要负小节/重复轨道/特殊空格测试及第 33 次统计同步 | 新增回归用例并同步全部文档至 v1.5.4 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 33 次条目。

## 第 34 次（2026-11-30）：谱面流延迟复制・扩展名 Span・BMS 头部隔离・配置双时间戳・判定日志隔离 → v1.5.5

对象：全文件审计（`mod/` 29 个、`tools/` 6 个、文档 7 个）：`CustomCharts` 原流延迟读取、`BmsConverter.FindFor` 存在性守卫/Span 扩展名比较、`CustomSong.Load` `TryParseHeader` 隔离、`ModConfig` 双时间戳、`PlayOverlay` 缓存清理顺序/引用比较、`PlayAssist` 日志属性隔离。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 `[PureLogic]` 新增 `FindFor` 不存在目录/大写扩展名测试、101 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、52 `[Reflect]`、`[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / 仅报告 11、`[Fingerprint]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C34-1 | `CustomCharts.Process`（瓶颈・多余复制） | 即使命中缓存或既有曲目覆写，每次仍用 `ReadAll` 将原流从 IL2CPP 复制进托管数组 | `TryEnsureOriginalBytes` 延迟读取，仅在缓存未命中或转储时复制 |
| C34-2 | `BmsConverter.FindFor`、`CustomSong.Load`（稳定性・分配） | 删除文件夹时抛 `DirectoryNotFoundException`，每个扩展名分配字符串；损坏的 `.bms` 头部中断整首曲目加载 | `Directory.Exists`/异常守卫与 `HasBmsExtension` Span 比较；`TryParseHeader` 隔离 |
| C34-3 | `ModConfig.Load`（热重载准确度） | 仅比对 `LastWriteTimeUtc.Ticks`，同一秒内重存或 FAT32 环境下可能漏检变更 | 改进为 `(Ticks, Length)` 双时间戳比对 |
| C34-4 | `PlayOverlay`（`FindFont`、`ShapeSprite`）（闪烁・引用比较） | `SetRect` 途中批量清理缓存可能销毁刚创建的精灵；残留 `!= null` IL2CPP 调用 | 布局前调用 `ClearShapeSpritesIfFull`，统一 `is not null && !WasCollected` |
| C34-5 | `PlayAssist.ProcessJudgeResult`（更新耐受性） | 用于日志的 `TimingOffsetMilliseconds` 绑在 `Handle` 主体中，变动会导致整个判定条与 All Perfect 关闭 | 拆出 `PlayAssist.ReadTimingOffset` `[Guarded]` + `UpdateResilience` 回退 |
| C34-6 | 测试台・文档（`PureLogicTests`、`PROGRESS`、`AGENTS`、`chart_format`） | 需要 `FindFor` 不存在目录/大写扩展名回归测试及第 34 次统计同步 | 新增回归测试并同步全部文档至 v1.5.5 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 34 次条目。

## 第 35 次（2026-11-30）：Build 26909943 (Unity 6000.3.28f1) 真实互操作适配 & 测试台新增 SHA-512 校验 → v1.5.6

对象：基于实际运行游戏 Build `26909943`（Unity `6000.3.28f1`）重新生成的 `Il2CppAssemblies`（165 个程序集、32,368 个类型）解决构建/绑定失败原因并防止复发。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（`[名称模式]` 漏检 0・误报 0、101 `[Guarded]` 失败 0、72 `[HarmonyPatch]`、79 `[PatchArgs]`、52 `[Reflect]`、`[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / 仅报告 11、`[Fingerprint]` 含 `GameAssemblyHash` SHA-512 失败 0）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C35-1 | `mod/PLATiNALAB.Mod.csproj`、`SteamBypassPatches`（`SetDbNicknameDirect`） | Unity `6000.3.28f1` 构建中 `RuntimeDatabase.UserNickname` 改为 `Il2CppR3.ReactiveProperty<string>` 并新增 `Il2CppR3.dll`，引发 `CS0012` 与运行时 `MissingMethodException` | 添加 `Il2CppR3.dll` 引用并按新互操作重新编译 |
| C35-2 | `SteamBypassPatches`（`SetDbUserIdDirect`、`SetReactiveValue`） | `RuntimeDatabase.UserId` 从 `string` 改为 `UserId(Il2CppSystem.Guid)`，引发 `CS0029` 与运行时 `MissingMethodException` | 新增 `BuildOfflineUserGuidString` 赋值 `UserId(new Il2CppSystem.Guid(...))` 并在反射回退中支持 `Guid` 包装 |
| C35-3 | `InteropNames.s_typePatterns` | 新 `Il2CppR3.dll` 中 1 个 C# `file`-scoped 类型（`_LiveList_<65hex>__...`）在 `[名称模式]` 中漏检 | 新增正则 `^_.+_[0-9A-Fa-f]{64,}__`（漏检 0・误报 0） |
| C35-4 | `tools/interop-harness/Program.cs`（`VerifyFingerprint`） | 游戏更新后未运行 MelonLoader 导致仍残留旧版 `Il2CppAssemblies` 时测试台仍能通过的盲区 | 新增 `Config.cfg` `GameAssemblyHash` 与 `GameAssembly.dll` SHA-512 一致性检查（未生成则失败） |
| C35-5 | `Core.cs`、文档（`AGENTS`、`PROGRESS`、`README`、`CHANGELOG`、`hooks`） | 残留 `6000.3.25f1` Unity 版本标注且需更新至 `v1.5.6` | 升级版本至 `1.5.6` 并同步 `6000.3.28f1` 与第 35 次测试台结果 |

确认项（游戏内）：`AGENTS.md` §7 第 35 次条目。

## 第 36 次（2026-11-30）：自动游玩/BMS/悬浮窗/媒体/反射/健康检查/测试台改进 → v1.5.7

对象：全量代码与测试台审计（`mod/` 29 个、`tools/` 6 个、文档 6 个）：`PlayAssist` `ReadIsScorable` 异常隔离、`BmsConverter` `PitchNote`/键过滤修复、`PlayOverlay` 精灵预留/符号一致/空闲 `Time.time` 短路、`CustomSong` 空元数据守卫、`CustomMedia` 损坏剪辑销毁/`IsDisabled` 短路、`UpdateResilience` 阻断正常 `null` 回退、`ModHealth` 按重载区分必需补丁、`CustomSongs.TryCheckCustomOrReadId` 统一原生读取、强化测试台 `Evaluate`/回退/缺 DLL 失败判定。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（`[名称模式]`、`[模式+形态]`、`[全部]` 漏检 0・误报 0，Lambda 47/47・621/621，`[PureLogic]` 含新增 `#WAVCMD`/`#WAVVOL` 与滑音自动轨道测试 0 失败，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，`[Required]` 必需 11 + 离线必需 8，393 `[Layout]`，588 `[Body]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / 仅报告 10，0 `[Fingerprint]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C36-1 | `PlayAssist.ApplyAutoPlay` | `ReadIsScorable()` 位于 `AutoPlayHook` `try/catch` 内，导致 `IsScorable` 绑定失败时关闭 `AutoPlayHook` 而 `RestoreAutoPlay()` 无法还原 `Extra.AutoPlay` | 将 `ReadIsScorable()` 拆入 `IsScorableHook` `try/catch` 后再调用 `RestoreAutoPlay()` |
| C36-2 | `BmsConverter`（`Parse`、`Convert`） | `#WAVCMD`/`#WAVVOL` 等指令把切片宽度撑大到 3；`Role.Pitch` 在轨道检查之后导致非轨道通道滑音音符被忽略且纯滑音通道混入自动选轨 | 过滤 2/3 位字母数字槽位 ID（排除 `WAVCMD`/`WAVVOL`）；将 `Role.Pitch` 移至 `!inLane` 之前并从自动选轨候选排除纯滑音通道 |
| C36-3 | `PlayOverlay.UpdateJudgmentBar`、`ClearShapeSpritesIfFull` | 布局期间创建 4 个精灵可能触发清空缓存并销毁刚创建的精灵；`displayMs == 0f` 时可能标为 `(SLOW)`；空闲帧也调用 `Time.time` | 应用 `ClearShapeSpritesIfFull(reserve: 4)`，以 `displayMs` 统一 `FAST`/`SLOW` 符号，引入 `s_hasPending` 将 `Time.time` 移至早退短路之后 |
| C36-4 | `CustomSong.Load`、`CustomMedia`（`GetClip`、`CreateAudioClip`） | `info.txt` 空值覆盖默认值/BMS 回退；`SetClipData` 失败时将空 `HEAudioClip` 写入 `s_clips` 缓存；`GetClip` 在检查 `IsDisabled` 前读盘 | 增加 `!string.IsNullOrWhiteSpace` 守卫；`!okBytes \|\| !okFormat` 时 `DestroyClip` 并返回 `null`；`GetClip` 入口检查 `HookGuard.IsDisabled` |
| C36-5 | `UpdateResilience`、`ModHealth`、`CustomSongPatches` | 属性正常返回 `null` 时也重跑 `FindBacking`；未区分 `PatternParser.Parse`/`Application.Quit` 重载；选曲滚动每次读 2 次 `SongInfo.Id` 原生字段 | 拆分 `TryGetRaw` 并在 `TryCast` 处理可空类型成功；`ModHealth` 与测试台增加参数类型签名比对；统一为 `CustomSongs.TryCheckCustomOrReadId` 单次查询 |
| C36-6 | `tools/interop-harness/Program.cs`、清理、文档 | `Evaluate` 失败与 `FindModDll() == null` 以退出码 0 通过，且缺少 `Config.cfg` 正则不匹配回退；残留未用 `using` 与空格 | 将 `Evaluate` 返回值与 `FindModDll() == null` 纳入失败；SHA-512 不匹配时警告后回退时间对比；新增 `PureLogicTests` 回归并同步 `using`/文档至 v1.5.7 |

确认项（游戏内）：`AGENTS.md` §7 第 36 次条目。

## 第 37 次（2026-12-01）：文件时间戳/BOM/I/O 单次打开/撇号/映射串行化写入 → v1.5.8

对象：文件、编码、媒体与谱面管线审计（`MediaDuration`、`CustomMedia`、`CustomCharts`、`EncodingHelper`、`TextSanitizer`、`JsonMapFile`、`PureLogicTests`、`Program`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（13 `[TextSanitizer]`，0 `[PureLogic]` 失败含 UTF-32 LE BOM 与 `MediaDuration` 不存在/同秒大小变更测试，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，11+8 `[Required]`，395 `[Layout]`，592 `[Body]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / 仅报告 10，0 `[Fingerprint]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C37-1 | `MediaDuration`（`Cached`、`ReadAudio`） | 不存在文件的 `LastWriteTimeUtc` 非零导致永久缓存 `null` + 同秒内大小变更漏检；`ReadAudio` 将 WAV/OGG 文件打开 2 次 | 应用 `FileInfo.Exists` + `(Ticks, Length)` 时间戳；`FileStream` 打开 1 次并倒回传递 |
| C37-2 | `CustomMedia`、`CustomCharts` | 仅用 `GetLastWriteTimeUtc.Ticks` 漏检同秒覆写；`DestroyClip`/`DestroySprite` 残留 `== null` | 双时间戳 `(Ticks, Length)`、不存在早退及统一 `is null`/`is not null` |
| C37-3 | `EncodingHelper`（`DetectEncoding`、`ReadAllLinesSafe`） | 4 字节 UTF-32 LE BOM 被 UTF-16 LE BOM 抢先匹配；I/O 失败时重复读文件 | 优先检查 UTF-32 LE/BE BOM，分离基于内存字节的解码回退 |
| C37-4 | `TextSanitizer`、`JsonMapFile.Write` | 文档写明的 `ʼ`（U+02BC）在替换逻辑中漏掉；缺少 `.tmp` 写锁与缓存选项 | 在 4 处补入 `ʼ`；新增 `s_writeLock` 并复用静态 `JsonSerializerOptions` |
| C37-5 | 测试台・文档（`PureLogicTests`、`Program`、`AGENTS`、`PROGRESS`、`chart_format`） | 需要新边界回归测试及第 37 次审计结果同步 | 新增 3 项回归测试并同步全部文档至 v1.5.8 与最新测试台数值 |

确认项（游戏内）：`AGENTS.md` §7 第 37 次条目。

## 第 38 次（2026-12-01）：将 4 个仅报告 `[Guarded]` 升级短路・热路径引用比较・原子状态切换 → v1.5.9

对象：更新耐受性与多线程热路径审计（`OfflineSession`、`CustomSongPatches`、`PlayAssist`、`PlayOverlay`、`ModHealth`、`DiagnosticPatches`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（101 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、11+8 `[Required]`、399 `[Layout]`、592 `[Body]`、52 `[Reflect]`、`[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / 仅报告 6、0 `[Fingerprint]`、44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C38-1 | `OfflineSession`（`CreateRecordDirect`、`ReadMasteryRawDirect`、`CreateEmptySectionRecords`） | 处于仅报告状态，更新导致签名变更时每局结束都会重复抛异常 | 升级 `HookGuard.IsDisabled`/`Fail` 短路；`CreateEmptySectionRecords` 改为返回 `object` 切断非 `[Guarded]` 耦合 |
| C38-2 | `CustomSongPatches.TextResource`（`SetTextRenderTypeDirect`） | 创建 5 个分类槽位时失败 1 次仍每个槽位重复抛异常 | 接入 `SetTextRenderTypeDirectHook` 的 `IsDisabled`/`Fail` 短路 |
| C38-3 | `CustomSongPatches`、`PlayAssist`、`PlayOverlay` 5 处热路径 | `DetermineRunning`、`GetDataSet`、`Save`、`ProcessJudgeResult`、`ProcessInputEvent` 残留 Unity `== null`/`!= null`（`il2cpp_runtime_invoke`） | 改用托管引用比较 `is null` / `is not null && !WasCollected` |
| C38-4 | `ModHealth`、`DiagnosticPatches`（线程安全） | 多线程竞争时可能重复记录禁用日志或重复打诊断补丁；缺少 `Core.Patcher == null` 守卫 | 使用 `Interlocked.Exchange` 原子切换标志并增加 `Core.Patcher == null` 防护 |

确认项（游戏内）：`AGENTS.md` §7 第 38 次条目。

## 第 39 次（2026-12-01）：BMS 转换・自制曲目・悬浮窗 VRAM 清理・GUID 离线配置・规格同步 → v1.5.10

对象：BMS 转换器、自制曲目、悬浮窗、配置、离线模式及文档一致性全量审计（`BmsConverter`、`CustomSongs`、`PlayOverlay`、`ModConfig`、`OfflineMode`、`PureLogicTests`、`docs/hooks.md`、`AGENTS.md`、`PROGRESS.md`、`CHANGELOG.md`、`docs/chart_format.md`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（13 `[TextSanitizer]`，0 `[PureLogic]` 失败含 `#BPMCMD`/LNTYPE 1/变速排序测试，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，11+8 `[Required]`，399 `[Layout]`，591 `[Body]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / 仅报告 6，0 `[Fingerprint]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C39-1 | `BmsConverter`（`Parse`、`Convert`、`PositionAfterSeconds`、`NoteChannel`） | `#BPMCMD` 等非槽位指令混入 `BpmTable`；`NoteChannel` 每个 LNTYPE 1 都分配字符串；缺少 `initialBpm <= 0` 防护与等键排序基准 | 2 位槽位过滤（`bpmKey.Length == 2 && IsValidWavSlotId`）、静态常量 switch 映射、`initialBpm` 130 回退、`(pos, order, bpm)` 稳定排序 |
| C39-2 | `CustomSongs`（`CustomSong.Load`、`FindAvailableSongNumber`、`PrepareChart`） | 放行非法长度/重复 `lanes`；`FindAvailableSongNumber` 无法一次跳过多个 `reserved` 编号；生成空 `bgms` 时 `sound` 为 `null` | 长度 2 与去重过滤、`while` 跳过保留编号、`baseSound ?? ""` |
| C39-3 | `PlayOverlay`（`ShapeSprite`、`DestroyRoot`） | `Sprite.Create` 异常时新建的 `Texture2D` VRAM 泄漏；`DestroyRoot` 后列表/状态缓存残留 | `catch` 内销毁 `Texture2D` 并在 `DestroyRoot` 清理状态与列表 |
| C39-4 | `ModConfig`、`OfflineMode`（`OfflineUserId`、`SteamId64`） | 引入 `UserId(Guid)` 后 `ModConfig` 仍只接受 64 位数字，设为 GUID 时 `SteamId64` 返回 `0` | 允许 GUID 格式并在非数字时返回默认 64 位 Steam ID 回退 |
| C39-5 | `docs/hooks.md`・测试台・全文档 | 漏标 `PatternParser.Parse(Stream)` 必需及 `Application.Quit` 8 项说明；需同步第 39 次回归测试与文档 | 对齐 `hooks.md` 必需补丁列表、新增第 39 次 `PureLogicTests`、全文档同步至 v1.5.10 |

确认项（游戏内）：`AGENTS.md` §7 第 39 次条目。

## 第 40 次（2026-12-02）：彻底消除 6 个仅报告 `[Guarded]`（达成 0 项）・拦截 `SendGameEnd` 泄漏・加固测试台门控 → v1.5.11

对象：全量审计剩余 6 个仅报告 `[Guarded]` 与离线/测试台精度（`CustomSongs`、`OfflineSession`、`CustomSongPatches`、`SteamBypassPatches`、`OfflineCheck`、`Program`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（101 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、11+8 `[Required]`、405 `[Layout]`、600 `[Body]`、52 `[Reflect]`、`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 仅报告 0、0 `[Fingerprint]`、44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C40-1 | `CustomSongs`、`OfflineSession`、`CustomSongPatches`、`SteamBypassPatches`（更新耐受性） | 6 个仅报告 `[Guarded]`（`Of`、`BuildLocalRecord`、`CreateEndGameResponse`、`CreateFallback`、`TextResource`、`CreateRewardMapFallback`）暴露在外且无 `HookGuard.IsDisabled` 短路 | 全部升级为非 `[Guarded]` 短路包装 + `HookGuard.Fail` 上报，达成仅报告 0 项 |
| C40-2 | `OfflineSession.SendGameEnd`（防自制泄漏） | `PatternInfo.PatternIndex` 预检关闭时 `SendGameEnd` 仍可能调用 `IsCustom` 触发异常/回退竞争；`BuildLocalRecord`/`Success`/`NetworkError` 短路拆分不彻底 | 先检查 `HookGuard.IsDisabled(CustomSongs.PatternIndexHook)` 立即按 `LastStarted != null` 分支，拆分 `BuildLocalRecord`/`Success`/`NetworkError` 短路 |
| C40-3 | `OfflineSession`、`SteamBypassPatches`（回退/GUID/反射） | 动态构造函数查找仅依赖声明顺序；`BuildOfflineUserGuidString` 缺少 RFC 4122 版本位；`SetReactiveValue` 查找 `Value` 存在 `AmbiguousMatchException` 余地 | 按参数数量降序排序、设置 RFC 4122 v5/变体位、采用 `DeclaredOnly` 层级查找 |
| C40-4 | `tools/interop-harness`（`OfflineCheck`、`Program`） | `OfflineCheck` 未检查 `Finalizer`；`VerifyHarmonyPatch` 在解析目标前预登记 `PatchedKeys` | 新增 `Finalizer` 门控检查并将 `PatchedKeys` 登记移入 `RecordResolved` 内部 |

确认项（游戏内）：`docs/handover/next-steps.md` 第 40 次条目。

## 第 41 次（2026-12-02）：消除热路径 `ConcurrentDictionary` 锁竞争・`CustomMedia` 并发・原子状态切换 → v1.5.12

对象：全量审计并发、热路径锁竞争与 IL2CPP 调用削减（`OfflineMode`、`HookGuard`、`CustomSongPatches`、`CustomMedia`、`CurtainBypassPatches`、`NativeAccess`、`SafePatcher`、`ModHealth`、`PlayAssist`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（101 `[Guarded]`、72 `[HarmonyPatch]`、79 `[PatchArgs]`、11+8 `[Required]`、405 `[Layout]`、600 `[Body]`、52 `[Reflect]`、`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 仅报告 0、0 `[Fingerprint]`、44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C41-1 | `CustomMedia`（`GetCover`、`GetClip`、`CreateAudioClip`、`LoadImage`、`SetUrl`） | `GetCover` 在读盘前预记录 `s_failedCovers`，并发加载时正常封面可能被误判失败；过早 `Evict*` 在失败时破坏已有缓存；仅检查 `RIFF` | 仅在 `LoadImage` 失败后立即记录 `s_failedCovers`，移除过早 `Evict*`，校验 `RIFF`+`WAVE`，遇 `IsBindingFailure \|\| EntryPointNotFoundException` 永久切换 icall 并统一引用比较 |
| C41-2 | `OfflineMode`、`HookGuard`、`CustomSongPatches`、`CustomMedia`（`ConcurrentDictionary`） | `LogOnce`、`Fail`、`GetPatternFileName`、`TryReplace` 对已登记键也先求值 `.Count`（全段锁） | 先检查 `!dict.ContainsKey(key)` 消除重复键的全局锁 |
| C41-3 | `OfflineMode`、`NativeAccess`、`SafePatcher`、`ModHealth`、`PlayAssist` | `volatile bool`/非原子计数器在多线程下可能重复写入/重复日志；`NativeStrings.TryGetChars` 缺少长度上限 | 统一改用 `Interlocked.Exchange`/`Volatile.Read` 原子切换并加 `length <= 1_000_000` 守卫 |
| C41-4 | `CurtainBypassPatches`（`DismissInternal`、`Leave`） | 反复查询 `c.gameObject` 属性并对已禁用幕布重复 `SetActive(false)` | 局部缓存 `gameObject`、加 `WasCollected` 守卫、仅当 `go.activeSelf` 时禁用 |

确认项（游戏内）：`docs/handover/next-steps.md` 第 41 次条目。

## 第 42 次（2026-12-02）：`ModConfig` 共享冲突保护・细化 `EncodingHelper`/`JsonMapFile`/`TextSanitizer` → v1.5.13

对象：配置、编码、JSON 存储与文本规范化管线审计（`EncodingHelper`、`ModConfig`、`JsonMapFile`、`TextSanitizer`、`PureLogicTests`、`Program`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（16 `[TextSanitizer]`，0 `[PureLogic]` 失败含 UTF-32 BE/锁文件/`null` 根测试，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，11+8 `[Required]`，406 `[Layout]`，602 `[Body]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 仅报告 0，0 `[Fingerprint]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C42-1 | `EncodingHelper`、`ModConfig.Load`（配置重置 Bug） | 发生文件共享冲突等 I/O 失败时 `ReadAllLinesSafe` 返回空数组，导致 `ResetToDefaults()` 清空现有配置 | 用 `TryReadAllLines` 分离 I/O 错误，失败时保留原配置与时间戳；静态缓存 `s_utf32Be` |
| C42-2 | `ModConfig`（`OfflineUserId`、`Int`、`ColorOf`） | 允许 `0` Steam ID 与 `Guid.Empty`；`Int`/`ColorOf` 宽松允许区域设置/空格（`HexNumber`） | 校验 `id64 > 0`/`g != Guid.Empty`，统一 `NumberStyles.Integer`/`AllowHexSpecifier` + `InvariantCulture` |
| C42-3 | `JsonMapFile`（`TryReadCore`、`LoadWithRecovery`、`Write`） | `"null"` 根 JSON 被当作成功空映射；I/O 锁失败时正常文件也可能被移至 `.corrupt`；单文件名 `Directory.CreateDirectory` 抛异常 | `parsed == null` 判为损坏；分离 `isIoError` 防止移至 `.corrupt`；加 `!string.IsNullOrEmpty(dir)` 守卫 |
| C42-4 | `TextSanitizer`・测试台 | 纯空白输入保留原空白；正则字符类重复；缺少新边界测试 | 纯空白输入统一返回 `string.Empty`，简化正则，扩展 `PureLogicTests` 与 `VerifyTextSanitizer`（16 项） |

确认项（游戏内）：`docs/handover/next-steps.md` 第 42 次条目。

## 第 43 次（2026-12-02）：BMS 嵌套分支栈・1-ULP 重复合并・Chart/Media I/O 与分配优化 → v1.5.14

对象：BMS 转换、谱面加载、自制曲目注入与媒体时长分析审计（`BmsConverter`、`CustomCharts`、`CustomSongs`、`MediaDuration`、`PureLogicTests`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（16 `[TextSanitizer]`，0 `[PureLogic]` 失败含嵌套 `#IF`/`#WAV000`/1-ULP 合并/超限块 WAV 测试，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，11+8 `[Required]`，406 `[Layout]`，602 `[Body]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 仅报告 0，0 `[Fingerprint]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C43-1 | `BmsConverter`（`Parse`、`IsValidWavSlotId`、`Convert`、`InternChannel`） | 嵌套 `#RANDOM`/`#IF` 内的 `#ENDIF`/`#ELSE` 解除外部跳过状态；放行 `#WAV000` 槽位；1-ULP 差异重复音符未合并；17/57/2x/6x 分配 | 追踪 `randomStack`/`ifStack`，拦截 `IsAllZero(key)`，O(5) `1e-9` 合并，扩展 `InternChannel` |
| C43-2 | `CustomCharts`（`s_*Cache`、`Process`、`Parse(Stream)`） | 区分大小写缓存键；`ChartPath` 重复查询与解析空 `bytes`；`Parse(Stream)` 独立路径未检查 `Current?.Key` | `OrdinalIgnoreCase` 缓存、单次 `ChartPath` 缓存/空数据守卫/`CreateDirectory(DumpDir)`、在 `Parse(Stream)` 反映自制键与 `Mark("Parse")` |
| C43-3 | `CustomSongs`（`Inject`、`ExtendToMediaLength`） | 寻找基准谱面时对所有路径替换字符串；循环内反复 IL2CPP 调用 `baseSong.Id`；未防护 `bgms[0]` 非对象 | `BasePatternKey` 子串短路、传入 `s_baseSongId`、查找首个有效 `JsonObject` 并防护 `bgmPos < 0` |
| C43-4 | `MediaDuration`（`ReadWav`、`ReadOgg`、`ReadMp4`、`FindBox`） | 残留未用的 `ReadWav(string)`；每次读头部都在堆上分配 `byte[]`；WAV 超界块早退不彻底；Ogg 尾部扫描限 64KB | `ReadFully(..., Span<byte>)` + `stackalloc`、`nextPos > len` 中止、Ogg 尾部逆向扫描扩至 128KB |

确认项（游戏内）：`docs/handover/next-steps.md` 第 43 次条目。

## 第 44 次（2026-12-02）：PlayOverlay 延迟字体与最小化保护・UpdateResilience 索引器/枚举加固・测试台诊断补丁检查 → v1.5.15

对象：UI 悬浮窗稳定性、反射工具、发布脚本、测试台与文档完备性审计（`PlayOverlay`、`UpdateResilience`、`release.ps1`、`Program.cs`、`README.md`、`docs/hooks.md`、`docs/chart_format.md`、`PROGRESS.md`、`AGENTS.md`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（16 `[TextSanitizer]`，0 `[PureLogic]` 失败，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，11+8 `[Required]`，407 `[Layout]`，603 `[Body]`（Hook 函数体 85），5 `[Diag]`，2 `[NativeField]`，8 `[BmsFind]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 仅报告 0，4 `[Mark]`，0 `[Fingerprint]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C44-1 | `PlayOverlay`（`LoadRanges`、`BindKeys`、`Update`、`DestroyRoot`、`EnsureFontApplied`） | `LoadRanges` 范围比较放行 `NaN`；`BindKeys` 中途异常残留半成品状态；窗口最小化（0×0）时计算布局且外部销毁未清理字段；初期字体缺失后无延迟恢复；判定文本受区域设置影响 | 拦截 `NaN` 比较、先建局部变量再原子替换、`s_screenW/H < 1f` 保护并在 `DestroyRoot` 前清 UI 引用、`EnsureFontApplied` 延迟恢复、`CultureInfo.InvariantCulture` 格式化文本 |
| C44-2 | `UpdateResilience`（`FindPropertyUncached`、`FindBackingUncached`、`ConvertValue`、`TryCast`、`WrapAction`） | 可能误匹配索引器属性（`Item[int]`）；`double`/`float`→枚举转换抛 `ArgumentException`；`WrapAction` 未统一 `is null` | 过滤 `GetIndexParameters().Length == 0`、经由 `Enum.GetUnderlyingType` 转换、统一 `is null` 引用比较 |
| C44-3 | `tools/release.ps1`、`tools/interop-harness/Program.cs` | `git status --porcelain` 数组检查宽松及 `-GameRoot` 环境变量污染；`VerifyMethodBodies` 未检查 `DiagnosticPatches` 手动补丁入口 | `@(git status --porcelain).Count -gt 0` 与 `try/finally` 还原环境；新增 `DiagnosticPatches.Log*` 入口 `[Body]` 检查（Hook 函数体 80 → 85） |
| C44-4 | 全套文档（`README`、`hooks`、`chart_format`、`PROGRESS`、`AGENTS`、`next-steps`、`CHANGELOG`） | 需同步 GUID `OfflineUserId`、嵌套 `#RANDOM`/`#IF`、`docs/handover/` 结构、`Parse(Stream)` 自制回退与第 44 次测试台实测数值 | 全文档完备同步至 v1.5.15 |

确认项（游戏内）：`docs/handover/next-steps.md` 第 44 次条目。

## 第 45 次（2026-12-05）：程序集绑定隔离・拦截 `SendGameEnd` 泄漏・BMS 分支/Ogg LOH/联机无锁化・测试台/文档收官 → v1.5.16

对象：全量代码、测试台与构建脚本审计（`HookGuard`、`OfflineSession`、`UpdateResilience`、`CustomMedia`、`CustomSongs`、`CustomSongPatches`、`BmsConverter`、`MediaDuration`、`TextSanitizer`、`ModConfig`、`OfflineMode`、`SongOwnershipStore`、`PlayOverlay`、`PlayAssist`、`CurtainBypassPatches`、`SteamBypassPatches`、`AddressableKeyRedirect`、`JsonMapFile`、`Program.cs`、`ReflectCheck.cs`、`OfflineCheck.cs`、`PureLogicTests.cs`、`release.ps1`）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（19 `[TextSanitizer]`，0 `[PureLogic]` 失败，101 `[Guarded]`，72 `[HarmonyPatch]`，79 `[PatchArgs]`，11+8 `[Required]`，409 `[Layout]`，611 `[Body]`（Hook 函数体 85），5 `[Diag]`，2 `[NativeField]`，8 `[BmsFind]`，52 `[Reflect]`，`[GuardKey]` IsDisabled 109 / Fail 100 / Guarded 94 / 仅报告 0，4 `[Mark]`，0 `[ModHelpers]`，0 `[Fingerprint]`，0 `[SafePatch]`，44 `[Offline]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C45-1 | `HookGuard`、`OfflineSession`、`UpdateResilience`、`CurtainBypassPatches`、`SteamBypassPatches`（更新耐受性） | `IsBindingFailure` 漏掉 `FileLoadException`/`InvalidProgramException`/程序集 `FileNotFoundException` 与包装异常；漏掉后续 `required: true` 升级；`SendGameEnd` 在 `IsCustom` 后未复查 `PatternIndexHook` 且 `ComputeAccuracy`/`ComputeMastery` 无 null 守卫；`FindPropertyUncached` 遇 `AmbiguousMatchException` 中止基类搜索；未用补丁参数（`SetSong`、`SectionController.Initialize`、`FromHEAudioClip`）与 `SetReactiveValue` 索引器/构造函数异常未保护 | 扩展绑定失败异常、`Precheck` 隔离 `FileNotFoundException`、保证 `required` 升级；`SendGameEnd` 复查、`CreateEndGameResponse` 隔离、null 守卫；引入 `FindDeclaredProperty` 并补充前导 `_`/`m_*` 支持候选；移除未用补丁参数并保护 `SetReactiveValue` |
| C45-2 | `BmsConverter`、`TextSanitizer`、`CustomSongs`、`CustomSongPatches`、`CustomMedia`、`MediaDuration`（解析/媒体稳定性） | 被跳过 `#IF` 内的 `#RANDOM`/`#ENDRANDOM` 污染栈；非音频通道（`03`~`09`）引发 BGM 起始/幽灵滑音且 3 位 WAV 时漏掉 `09`；极端 BPM 返回 `Infinity`；未查 Ogg `header_type` 保留位；`\u200B` 规范化顺序导致 `"don\u200B'\u200Bt"` 未纠正；`CustomSong` 未防全角分隔符/null ID/`endPosition` `Infinity`；`GetCover` `File.ReadAllBytes` 未保护且失败封面每次调用 stat | `randomDepth` 栈追踪、隔离非音频通道、固定 2 位 `09`、防护极端 BPM/Ogg 保留位；先导 `\u200B` 规范化；全角分隔符/逗号、null ID、`endPosition` 守卫；`ds is null` 守卫；`GetCover` I/O `try/catch` 与失败 1 秒 stat 限流 |
| C45-3 | `MediaDuration`、`SongOwnershipStore`、`OfflineMode`、`CustomMedia`、`PlayOverlay`、`PlayAssist`、`ModConfig`、`SteamBypassPatches`（瓶颈/并发） | `ReadOgg` 每次调用在 LOH 分配 128KB；联机 `SongOwnershipStore.Record` 每次 `lock`；`SteamId64` 每次调用解析；`GetCoverSprite` 双重查询且 `GetClip` 在锁内做 `MediaSlot` I/O；`PlayOverlay.FindFont` 冷却期间调 IL2CPP 且 `RegisterHit` 缺 NaN/重查字体/2048px 上限；`s_warned`/`PlayAssist.s_overriding`/`Offline.Initialized` 非原子；`Application.Quit` 可能日志刷屏 | 使用 `ArrayPool<byte>.Shared`；统一无锁快速路径与原子切换（`Interlocked`/`Volatile`）；`Init()` 单次解析 `SteamId64`；`GetCoverSprite` 单次查询、`GetClip` 锁外查路径；`Environment.TickCount64` 冷却短路与 NaN/上限防护；应用 `ConcurrentDictionary` 与 `WarnThrottled` |
| C45-4 | `tools/interop-harness`（`Program`、`ReflectCheck`、`OfflineCheck`、`PureLogicTests`） | `[PatchArgs]` 未查返回类型、`Prefix` `__result` `ref`、`__state` 类型；未查 `[Diag]` 处理函数；未核对 `[NativeField]` 模组总数量；`[GuardKey]` 未强制仅报告 0 项；缺少 `HookGuard`/`UpdateResilience` 单元测试与第 45 次回归测试 | 补强返回/`ref`/`__state`/`[Diag]`/`[NativeField]` 检查；`[GuardKey]` 强制仅报告 0 项；新增 `[ModHelpers]` 单元验证与非音频通道/极端 BPM/Ogg 保留位回归测试 |
| C45-5 | `tools/release.ps1`、`.gitignore`、全套文档 | 仅验证运行时创建空 `dist/` 且缺少本地标签/临时说明清理；`.gitignore` 混用 LF；需同步 `README`/`hooks`/第 45 次审计与测试台数值 | 将 `dist/` 创建移至 `-Publish` 后，新增本地标签检查与临时文件清理，统一 CRLF，全文档同步至 v1.5.16 |

确认项（游戏内）：`docs/handover/next-steps.md` 第 45 次条目。

## 第 46 次（2026-12-09）：精读会话与判定补丁 — `custom` 分类供体集重试 · P.A.T.C.H. null 守卫 → v1.5.17

对象：全篇精读 `OfflineSession`（443 行）与 `CustomSongPatches`（448 行）（连续 10 轮审计第 1 轮，每轮分批精读文件）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 416 `[Layout]`、611 `[Body]`、仅报告 0 `[GuardKey]` 全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C46-1 | `SongCategoryResourceCollection_GetDataSet_Patch` | 若分类 UI 先于 `all` 资源绘制，无供体集创建的集合（无背景/颜色）会永久缓存到 `s_dataSet` → custom 标签全程空白 | 用 `s_lastCreateHadDonor` 记录是否有供体，若无则间隔 2 秒最多重建 5 次（失败保留旧集合） |
| C46-2 | `OfflineSession.ComputeMastery` | `patternInfo` 为 null 时 `MasteryV2Formula.CalcFromPatternInfo` 报 NRE → 属非绑定异常导致每次结算都警告 | 为 null 时返回 0 |
| C46-3 | `SongInfo_IsNewSongMarkTarget_Patch` | 键 `"EncryptedBool"` 字符串字面量出现 2 处（规则 6：键统一一处 const） | `const string Hook` |

仅确认未修改项：
- `SendGameEnd` 中若为自制曲目但 Hook 本身已关闭，将 `__result` 设为默认值（`default(UniTask)`）并拦截原函数。结算界面可能异常，但优先保证不将自制分数发往服务器。
- `PatternPlayer.DetermineRunning` 推迟标志可能被主线程和输入线程同时读写，但即便真实结束信号被清掉，下次调用（`CurrentTime >= EndAt`）游戏会重新置位，可自愈。

## 第 47 次（2026-12-09）：精读 `CustomSongs` — 防止曲目列表重复注入 · 损坏谱面回退 → v1.5.18

对象：全篇精读 `CustomSongs.cs`（1,041 行）（连续 10 轮审计第 2 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（102 `[Guarded]`、417 `[Layout]`、614 `[Body]`、仅报告 0 `[GuardKey]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C47-1 | `Inject` | “已注入”判定只看谱面列表。若仅谱面列表重建，曲目列表（`SongInfoCollection`）会被重复塞入同一个自制 `SongInfo` | 注入时收集一次曲目列表中的 `hwa_` ID（`ReadExistingCustomIds`，`[Guarded]`），已存在则跳过添加 `SongInfo` |
| C47-2 | `PrepareChart(byte[]…)` | 自制 JSON 解析失败时原样返回损坏字节 → 游戏 `PatternParser` 加载时抛异常 | 替换为基准谱面的 `MakeFirstNoteChart` 模板（模板也失败则用基准谱面） |
| C47-3 | `Scan` | `.git` 等隐藏文件夹被登记为空曲目占用编号与列表 | 排除以 `.` 开头的文件夹 |
| C47-4 | `CustomSong.Load` | 超过 10 个难度的部分被静默丢弃且无警告 | 连同被排除列表一起警告 |

仅确认未修改项：`MediaSlot` 的 5 秒 TTL 在多线程同时遇过期时可能重复查盘，仅数次 `File.Exists` 可忽略。

## 第 48 次（2026-12-09）：精读 `BmsConverter` — 2P 通道回退 · `PLAYLEVEL` 写法 → v1.5.19

对象：全篇精读 `BmsConverter.cs`（730 行）（连续 10 轮审计第 3 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含新增 2 项 `[PureLogic]` 全部 0 失败，418 `[Layout]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C48-1 | `Convert` 自动选轨 | 默认顺序只有 1P 通道，仅写在 2P 侧的谱面所有音符都会掉入“忽略的对象”（0 个音符） | 仅当 1P 轨道为 0 时回退 2P 顺序 + 警告 |
| C48-2 | `TryPlayLevel` | 仅认整数/实数写法 → `12+`、`Lv.7`、`★5` 全变成等级 1 | 取第一段连续数字（最多 6 位，前有 `-` 则拒绝）并钳位至 1~99 |

仅确认未修改项：
- 仅读取头部（`ParseHeader`）时也读完整个文件。BMS 头部写在数据之后仍有效，故不早退。
- `info.txt` 中的未知键也会经过 `TryPlayLevel` 作为等级候选，因只读取与难度同名的键故无影响。
- 编辑测试台源码时 shell heredoc 中的 `'\n'` 被变成真换行导致 CS1010（改用脚本文件绕过）。

## 第 49 次（2026-12-09）：精读 `PlayOverlay` — 失焦时按键显示器卡键 · 移除输入线程 IL2CPP 调用 → v1.5.20

对象：全篇精读 `PlayOverlay.cs`（888 行）（连续 10 轮审计第 4 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（420 `[Layout]`、615 `[Body]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C49-1 | 按键显示器按下状态 | 窗口失焦时收不到抬键输入，按键框卡在按下状态 | `CheckFocus`：每 `RecheckFrames`（30）读取 `Application.isFocused`，失焦瞬间清空全部 `s_pressed` |
| C49-2 | `ProcessInputEvent` Prefix（输入线程） | 每次按键事件都 `runtime_invoke` `player.LineMode` | `s_boundPlayer`（指针）匹配时跳过，在 `Reset` 清空 |

仅确认未修改项：
- 判定 tick 过期以 `Time.time` 为准，暂停期间 tick 不会消失（便于在暂停界面查看最后判定，保留）。
- 频繁修改 `OverlayScale` 时图形精灵缓存最多积攒 128 个（超限全清，现有行为）。

## 第 50 次（2026-12-09）：精读 `CustomMedia`・`MediaDuration` — 分片 MP4 时长 · `byteRate` 为 0 的 WAV → v1.5.21

对象：全篇精读 `CustomMedia.cs`（595 行）与 `MediaDuration.cs`（251 行）（连续 10 轮审计第 5 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含新增 2 项 `[PureLogic]` 全部 0 失败，616 `[Body]`）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C50-1 | `MediaDuration.ReadMp4` | 分片 MP4 的 `mvhd.duration` 为 0 或未定（全 1）→ null → `endPosition` 延长失败 | `ReadMehdDuration`：按同一 timescale 读取 `moov/mvex/mehd` 的 `fragment_duration` |
| C50-2 | `MediaDuration.ReadWav` | `byteRate` 为 0 的 WAV → 时长 null | 回退 `sampleRate × blockAlign` |

仅确认未修改项：
- `SoundData.FromHEAudioClip` Prefix 在选中自制曲期间每次播放音效都读取 `audioClip.name`（IL2CPP 字符串）。若按剪辑指针缓存，Addressables 释放后指针复用时可能误判，故保留。
- 封面按原分辨率直接上传纹理（24 项 LRU）。大量使用 4K 封面会增加 VRAM，但缩放路径（GPU 复制）互操作风险过高，暂缓。
- 向 `VideoPlayer.url` 传入含 `#`/`%` 路径时的实机表现未验证。

## 第 51 次（2026-12-09）：精读离线系列 — 解除重复错误导致的退出永久拦截 → v1.5.22

对象：精读 `OfflineMode.cs`（210 行）、`SongOwnershipStore.cs`（79 行）、`SteamBypassPatches.cs`（1,146 行）、`CurtainBypassPatches.cs`（277 行）（连续 10 轮审计第 6 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（含 44 项 `[Offline]` 门控全部 0 失败）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C51-1 | `Offline.ShouldBlockQuit` | 连 `APIServerError`、`ShowErrorForCode` 等非致命错误绕过也通过 `NoteBlockedError` 刷新 15 秒窗口 → 像离线选曲界面那样周期性 API 失败时菜单退出一直被拦 | 记住被拦截的 `Quit` 时刻，1.5~15 秒内的再次请求放行（游戏出错退出只调一次，用户会再按一次） |

仅确认未修改项：
- 原打算用 ISIL 确认哪些错误弹窗真会触发退出，但本作尚无 ISIL 转储（未运行 `ModdingSupportTool dump-isil`）。因此未缩减 `NoteBlockedError` 调用点，而是通过允许重试解决。
- `StoryManager.IsStoryRead` 在离线模式下将所有剧情答复为已读（跳过序章设计，现有行为）。
- 幕布清理与 `SongOwnershipStore` 无异常。

## 第 52 次（2026-12-09）：精读 `ModConfig`・`EncodingHelper`・`TextSanitizer` — 配置行尾注释 · 全角分隔符 → v1.5.23

对象：全篇精读 `ModConfig.cs`（341 行）、`EncodingHelper.cs`（231 行）、`TextSanitizer.cs`（105 行）（连续 10 轮审计第 7 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C52-1 | `ModConfig.Load` | `键=值 # 说明` 格式导致值解析失败 → 回退默认值 | `StripInlineComment`：从空格/制表符后的 `#`/`//` 起截断 |
| C52-2 | `ModConfig.Load` | 分隔符仅认 `=` → `AutoPlay＝1` 被忽略 | 同时支持 `=` 与 `＝` |
| C52-3 | `OfflineNickname` | 特殊空格与引号未规范化 | 经 `TextSanitizer.Sanitize` 处理后限制 32 字符 |

仅确认未修改项：
- 未为 `StripInlineComment` 添加测试台单元测试：`ModConfig` 静态初始化会调用 Unity `Color` 构造函数（IL2CPP），在纯 .NET 测试台中会导致类型初始化失败。
- `EncodingHelper`：1 个坏字节即淘汰候选的严格打分、全无效时回退 CP949 — 保留现有设计。`TextSanitizer`：无异常。
- 再次遇到 shell heredoc 把 `'\t'` 变成真制表符（与第 48 次 `'\n'` 同因，用脚本文件绕过）。

## 第 53 次（2026-12-09）：精读基础设施层 — 消除保存回退警告刷屏 → v1.5.24

对象：精读 `HookGuard`（133 行）、`UpdateResilience`（256 行）、`NativeAccess`（145 行）、`InteropNames`（250 行）、`SafePatcher`（53 行）、`ModHealth`（209 行）、`JsonMapFile`（120 行）、`Core`（57 行）（连续 10 轮审计第 8 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C53-1 | `JsonMapFile.Write` 回退 | 在不支持 `File.Replace` 的卷上每次保存都输出同一警告（拥有记录每次变更 3 秒后保存） | 用 `s_replaceWarned`（写锁内）按路径仅警告 1 次 |

仅确认未修改项（该层经至第 45 次审计已基本打磨完成，本次仅发现 1 处真实缺陷）：
- `NativeField` 仅缓存一个类。不同类对象交替传入时会重新查找字段，但目标（`SongInfo`、`PatternInfo`）无派生类，实际不会发生。
- `HookGuard` 非绑定异常警告键含异常消息，最多留存 512 种（已有上限，保留）。
- `ModHealth.LogBuildId` 仅查看 `GameRoot\..\..\appmanifest_3430470.acf`。副本环境由 `GameAssembly.dll` 大小指纹补充。

## 第 54 次（2026-12-09）：精读 `CustomCharts`・`AddressableKeyRedirect`・`PlayAssist`・`DiagnosticPatches` — 按难度区分谱面缓存 → v1.5.25

对象：精读 `CustomCharts.cs`（393 行）、`AddressableKeyRedirect.cs`（182 行）、`PlayAssist.cs`（277 行）、`DiagnosticPatches.cs`（85 行）（连续 10 轮审计第 9 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C54-1 | `CustomCharts.Process` 缓存 | 键仅含文件路径。多难度共用 `FindFor` 的“首个 BMS”回退或共用 `chart.json` 时，明明基准谱面（按难度对应基准谱面）不同却复用了首个结果 | `CacheKey(path, chart)` = 路径 + `GameDifficulty` |

仅确认未修改项：
- `IResourceLocator.Locate` Prefix 每个自制键都会重新执行 `FindIdIn`、`Replace` 与 `ManagedStringToIl2Cpp`。每局开曲仅数十次，缓存收益小，且 IL2CPP 字符串指针无 GC 根无法缓存，保留。
- `PlayAssist`：判定条特意显示强制 All Perfect 前的原始判定。自动游玩恢复与保存路径无异常。
- `DiagnosticPatches`：无异常。

## 第 55 次（2026-12-09）：精读测试台・发布脚本・文档 — 发布后资产校验 · 10 轮连续审计总结 → v1.5.26

对象：`tools/release.ps1`（98 行）、`tools/interop-harness`（4 文件 2,527 行）、`AGENTS.md`、`docs/handover/*`、`PROGRESS.md`、`CHANGELOG.md`（连续 10 轮审计第 10 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0，`release.ps1` PowerShell 语法解析错误 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C55-1 | `release.ps1 -Publish` | `gh release create` 成功后未校验上传资产（此前靠人工另行检查） | 通过 `gh release view --json assets` 核对资产存在性与大小，不符则失败 |
| C55-2 | `docs/handover/next-steps.md` | 第 51 次因缺少 ISIL 转储而暂缓的调查未写进文档 | 将转储命令与待查方法记入下一步事项 |

### 第 46~55 次摘要
| 轮次 | 版本 | 核心要点 |
|---|---|---|
| 46 | 1.5.17 | `custom` 分类供体集重试、P.A.T.C.H. null 守卫 |
| 47 | 1.5.18 | 防止自制 `SongInfo` 重复注入、损坏谱面 → 首音符模板 |
| 48 | 1.5.19 | BMS 2P 通道回退、`PLAYLEVEL` `12+`・`Lv.7` |
| 49 | 1.5.20 | 按键显示器失焦卡键、移除输入线程 `LineMode` 调用 |
| 50 | 1.5.21 | 分片 MP4（`mehd`）・`byteRate` 0 WAV 时长 |
| 51 | 1.5.22 | 离线菜单退出永久拦截 → 允许重试 |
| 52 | 1.5.23 | config 行尾注释・全角 `＝` |
| 53 | 1.5.24 | 消除保存回退警告重复输出 |
| 54 | 1.5.25 | 谱面转换缓存键纳入难度 |
| 55 | 1.5.26 | 发布后立即校验资产 |

截至第 45 次的审计已使基础设施层（第 53 次）仅余 1 处实缺陷。剩余风险多为游戏内实机确认项（`next-steps.md` 第 46~54 次）。

## 第 56 次（2026-12-10）：精读 `CustomSongs` — `info.txt` 键中的特殊空白 → v1.5.27

对象：全篇精读 `CustomSongs.cs`（1,088 行）（第 56~65 次 10 轮连续审计第 1 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C56-1 | `CustomSong.Load` 键规范化 | 仅做 `Replace(" ", "")`，导致夹杂制表符、全角空格、NBSP、ZWSP 的键（`곡　제목`）无法命中任何 `case` 而被无警告丢弃（在用输入法编辑的中/日文 `info.txt` 中常见） | `TextSanitizer.NormalizeKey`（置于测试台链接的纯逻辑文件中）：移除 `char.IsWhiteSpace`・U+200B・U+FEFF + 小写 |
| C56-2 | 测试台 | 各轮纯逻辑回归测试分散在各个测试中 | 新建 `PureLogicTests.TestAuditRegressions`（后续轮次统一累加于此） |

仅确认未修改项：
- 不剥离 `info.txt` 值中的行尾注释（`bpm = 180 # main`）：标题或曲师名中可能正常包含 `#`（`Song #2`），若套用 `config.txt`（第 52 次）规则会截断标题。
- `CustomSong.Load`/`Scan` 日志每个难度会调用两次 `BmsConverter.FindFor`（目录枚举）。仅在启动时运行一次，保留。
- `Inject` 的“已注入”检查仅看首个谱面编号。`Scan` 仅在启动时执行一次，运行中不会出现首个曲目被删的情况。
- 再次遇到 shell heredoc 将 `\t` 与零宽空格变成字面字符（与第 48、52 次同因）。含转义符的代码改用脚本文件写入。

## 第 57 次（2026-12-10）：精读 `ModConfig`・`CustomSongPatches` — 配置键空格 · 全角空格注释 · 分类日志刷屏 → v1.5.28

对象：精读 `ModConfig.cs`（359 行）与 `CustomSongPatches.cs`（478 行）（第 56~65 次 10 轮连续审计第 2 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C57-1 | `ModConfig.Apply` | 仅做 `key.ToLowerInvariant()`，导致 `Auto Play`、`OfflineMode　`（`Trim` 去掉末尾全角空格但键内空格保留）被当作未知键忽略 | 用 `TextSanitizer.NormalizeKey`（第 56 次）比对，警告文本保留原键 |
| C57-2 | `StripInlineComment` | 注释前空格仅认 `' '` 与 `'\t'` → 输入法全角空格后的 `#` 被当作值的一部分 | 改用 `char.IsWhiteSpace`。函数移至 `TextSanitizer` 并补写 7 项测试台测试（补齐第 52 次未验证项） |
| C57-3 | `CategoryCacheFactory_CreateAll_Patch.AddCategory` | `CreateAll` 每次进入选曲界面都新建列表，导致添加日志 + 分类列表（每个缓存调 `GetType().Name`・`SongCategoryKey` getter）每次进入都重复打印 | 仅每次运行首次 + `DiagnosticLogs=1` 时输出 |

仅确认未修改项：
- `DetermineRunning` 推迟：读不出时长（0）时 `EndAt` 为负故不推迟 — 单音符模板曲可能提前结束但绝不会卡死，属安全方向，保留。
- `GetDataSet` 供体集重试（第 46 次）与 `IsLock`/`IsNewSongMarkTarget` 共用键 `EncryptedBool`：无异常。

## 第 58 次（2026-12-10）：精读 `BmsConverter` — 非音频通道值被误解析为 `#WAV` → v1.5.29

对象：全篇精读 `BmsConverter.cs`（755 行）（第 56~65 次 10 轮连续审计第 3 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（回归测试：20 项通道判定 + 1 项混有 BGA 图层 2 与地雷的 BMS 转换）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C58-1 | `IsNonAudioChannel` | 仅将 03·04·06·07·08·09 视为非音频，把 `0A`（BGA 图层 2）、`0B~0E`（不透明度）、`D1~E9`（地雷，值 = 伤害）、`SC` 等当成 `#WAV` 编号 → 污染 BGM 起始判定（`isMusic`）与滑音音符（`Role.Pitch` 无关轨道直接添加） | 仅 `01` 或首字符 `1~6`（1x/2x 音符、3x/4x 透明、5x/6x LN）为音频通道，其余全是非音频 |

仅确认未修改项：
- 头部仅认半角空格与制表符分隔（忽略 `#TITLE　曲名`）。BMS 规范分隔符为半角空格，若放开全角空格将无法区分 `#TITLE曲` 等连写头部。
- 不读取 `#EXBPMxx`（LR2 扩展）。使用该指令的谱面极少，且通常在 `#BPMxx` 中也有相同值。
- 透明音符（3x/4x）不在轨道上，计为 `忽略的对象`（设计意图）。

## 第 59 次（2026-12-10）：精读 `CustomMedia`・`MediaDuration` — 封面读取失败刷屏 → v1.5.30

对象：精读 `CustomMedia.cs`（595 行）与 `MediaDuration.cs`（285 行）（第 56~65 次 10 轮连续审计第 4 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C59-1 | `CustomMedia.GetCover` | `File.ReadAllBytes` 失败未记入 `s_failedCovers`（仅记录解码失败），导致每次调用 `GetCoverSprite` 都 stat + 全量读取 + 警告 — 一张被锁定的封面即可让选曲界面每帧磁盘 I/O 与日志暴走 | 在失败列表中记录 `ReadFailedStamp(0,-2)` → 套用现有 1 秒限流，且因时间戳与真实文件不同 1 秒后会重试（解锁即可恢复）。每条路径仅首次失败警告 1 次 |

仅确认未修改项：
- `MediaDuration`：Opus（`OpusHead`）Ogg 无法读取时长并警告“仅支持 Ogg Vorbis/WAV”。因无法确认游戏 `HEAudio` 是否支持播放 Opus（当前环境无 `ilspycmd`），未放宽时长解析以免误导用户以为支持不可播放的格式。
- 串联（chained）Ogg 末页序列号与首流不同，无法读取时长（罕见，会输出警告）。
- `GetClip` 读取失败也可能重复警告，但仅在剪辑名含基准曲目 ID 时（试听/开曲）调用，频率极低，保留。

## 第 60 次（2026-12-10）：精读 `PlayOverlay` — 字体查找指数退避 · `0.0ms` 显示 → v1.5.31

对象：全篇精读 `PlayOverlay.cs`（915 行）（第 56~65 次 10 轮连续审计第 5 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C60-1 | `FindFont` | 找不到字体时以固定 3 秒冷却全程反复执行 `FindObjectOfType<LocalizeTMPFont>`・`FindObjectOfType<TextMeshProUGUI>`（全场景遍历）→ 周期性掉帧卡顿 | 每次失败间隔翻倍（3s → 6 → 12 → … 上限 60s），找到后重置为 3s |
| C60-2 | 判定文本 | 显示值 0.0ms 因 `displayMs >= 0` 被标为 FAST・`+` | `> 0` 为 FAST、`< 0` 为 SLOW、0 为 `JUST`（无正负号） |

仅确认未修改项：
- 按键显示器颜色仅在按键格状态变化时重绘，游玩途中改配置从下次按键起生效。每次开曲重读配置且 `Reset` 清空绘制缓存，实际使用无问题。
- `ClearShapeSpritesIfFull` 可能销毁正在使用的精灵，但同函数会设 `s_barLayoutValid=false` 在下一帧重新分配（仅超过 128 种时闪烁 1 帧纯色矩形）。
- 第 17、21、44、49 次规则（禁止每帧 IL2CPP 调用、连续 120 帧出错关闭、失焦释放按键）均保持遵守。

## 第 61 次（2026-12-10）：精读 `SteamBypassPatches` — 序章跳过失败时无限等待 → v1.5.32

对象：精读 `SteamBypassPatches.cs`（1,146 行）（第 56~65 次 10 轮连续审计第 6 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（44 `[Offline]` 与 `[GuardKey]` 一致）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C61-1 | `TitleDirector_LoadPrologueScene_Patch` | 即使 `LoadNextScene("MainMenu")` 失败或键已关闭仍跳过原函数并返回 `UniTask.CompletedTask` → 无任何场景加载导致停死在标题画面（违反离线保存原则“禁止单纯返回完成 = 防止无限等待”） | `TryLoadNextScene` 返回 bool，仅在确实请求切换时跳过原函数；失败时 `LogOnce` 后执行原函数（序章） |

仅确认未修改项：
- `StorySequenceDirector.AskTutorialAndProceed` 同样仅返回完成。虽字面为“询问并继续”，但第 28 次实机已验证可离线启动，且转储中无方法体无法静态确认“继续”是否在其内部 → 获取 ISIL 转储后确认（同 `next-steps` 第 55 次项）。
- `LoginSurface.CreateOutcome` 若反射回退全部失败则返回 `Success(null)`。直接路径（`new LoginOutcome(true, 昵称, true)`）受测试台 `[Guarded]` 校验，连回退都损坏的情况会在更新后重新构建时暴露。
- `IsStoryRead` 返回所有剧情均已读（仅离线生效，无服务器进度）— 维持原设计。

## 第 62 次（2026-12-10）：精读离线系列 — 覆盖被锁定的记录文件（数据丢失） → v1.5.33

对象：精读 `OfflineSession.cs`（444 行）、`OfflineMode.cs`（228 行）、`CurtainBypassPatches.cs`（277 行）、`SongOwnershipStore.cs`（79 行）、`JsonMapFile.cs`（126 行）（第 56~65 次 10 轮连续审计第 7 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（回归：独占锁定文件 → `Unreadable`・不生成 `.corrupt`，`MergeMissing` 优先级）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C62-1 | `JsonMapFile.LoadWithRecovery` | 被锁定（I/O 错误）+ 无 `.bak` 时与损坏同样上报 `Reset`，调用方无法区分 | 新增 `LoadResult.Unreadable`（被锁时不移走 `.corrupt` — 维持现有行为） |
| C62-2 | `SongOwnership.Load/Tick/Flush` | 启动时拥有记录被锁会以空存储启动 → 联机记录几条判定后 3 秒 `Flush` 就用这几条覆盖整份文件 = 此前拥有记录丢失 → 离线时已购曲目被锁 | 若为 `Unreadable` 则置 `s_pendingMerge`：`Tick` 每 5 秒 `TryRead` → `SongOwnershipStore.MergeMissing`（本次运行记录优先，仅补全空判定）。合并前 `Flush` 不写入 |
| C62-3 | `CustomSongs.Scan` | `song_ids.json` 被锁时用空映射重新编号并保存 → 改变既有 `hwa_NNN` 与 `PatternIndex` | 若为 `Unreadable` 则本次运行仅用临时编号，跳过保存 + 警告 |

仅确认未修改项：
- `OfflineSession.SendGameEnd`：Hook 键关闭状态下的自制曲目用默认 `__result`（已完成的 null 结果）拦截原函数 — 优先贯彻第 45 次“自制曲目无论如何绝不发往服务器”的设计。
- `CurtainBypassManager`：第 20 次跳过扫描与 1 秒限流正常，`SectionController.Initialize` 防护正常。
- `Offline.ShouldBlockQuit`（第 51 次允许重试）与 `WarnThrottled`：无异常。

## 第 63 次（2026-12-10）：复查基础设施层 — 帧循环异常隔离 · 消除锁内磁盘检查 → v1.5.34

对象：精读 `Core.cs`、`ModHealth.cs`（209 行）、`UpdateResilience.cs`（256 行）、`HookGuard.cs`（133 行）、`AddressableKeyRedirect.cs`（182 行），核对 `docs/hooks.md` 与代码中 69 个去重 `[HarmonyPatch]` 目标（第 56~65 次 10 轮连续审计第 8 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（`[Mark]` 4 项校验维持）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C63-1 | `Core.OnUpdate` | `SongOwnership.Tick` 未隔离，遇到意外异常时 MelonLoader 每帧记录错误（日志刷屏 + 帧开销） | 分步 try，失败时休眠 5 秒再重试，最多警告 3 次 |
| C63-2 | `ModHealth.ReportPlay` | 在 `s_lock` 内调用 `song.MusicPath`/`VideoPath`（缓存过期时最多 12 次 `File.Exists`）→ 阻塞 `Mark`（音频/加载线程） | 锁内仅读取 4 项 `s_fired`，路径检查移至锁外 |

仅确认未修改项：
- `docs/hooks.md`：代码中的 69 种 `[HarmonyPatch]` 目标（去重）均已完整记载。
- `UpdateResilience`：字段 → 属性顺序查找（第 11 次）、缓存（含未找到结果）、枚举/`IConvertible` 转换均正常。
- `AddressableKeyRedirect.Prefix`：非自制键通过类指针比较 + 原生前缀检查零分配退出（维持第 54 次判断）。

## 第 64 次（2026-12-10）：复查文本输入层 — 编码检测最终回退 → v1.5.35

对象：精读 `CustomCharts.cs`（谱面替换/BMS 转换/缓存）与 `EncodingHelper.cs`（231 行）（第 56~65 次 10 轮连续审计第 9 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0（`[PureLogic]` 0 失败，新增 Latin-1 回退与 CP949 回归测试）。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C64-1 | `EncodingHelper.DetectCodePage` | 949/932/936/950 全不可行时（如 `0xE9` 后跟 ASCII）仍返回初值 949 导致西欧字符乱码 | 全候选均不可行时回退 Windows-1252（`Latin1CodePage`） |

仅确认未修改项：
- `CustomCharts`：BMS 转换失败时回退 JSON、`HasCustomChartFiles` 5 秒 TTL、原始字节缓存 — 无异常。
- `EncodingHelper`：先于 UTF-16 LE 检查 UTF-32 BOM，保持严格 UTF-8 校验（拒绝过长编码）。

## 第 65 次（2026-12-10）：复查测试台・发布脚本・文档 — 发布说明 BOM · 10 轮连续审计总结 → v1.5.36

对象：`tools/release.ps1`、`tools/interop-harness`（含 `PureLogicTests.TestAuditRegressions` 第 56~64 次回归）、`AGENTS.md`、`docs/handover/*`（第 56~65 次 10 轮连续审计第 10 轮）。
验证：Release 构建 0 警告 0 错误，测试台退出码 0，发布后立即核对资产大小。**此构建未在游戏内实机运行。**

| # | 位置 | 问题 | 修复 |
|---|---|---|---|
| C65-1 | `release.ps1` 发布说明 | PS 5.1 `Set-Content -Encoding utf8` 写入 BOM，使 GitHub 发布正文以 U+FEFF 开头（在 `gh release view v1.5.35 --json body` 确认 `EF BB BF`） | 改用 `[IO.File]::WriteAllText` + `UTF8Encoding($false)` |

仅确认未修改项：
- 已发布的 v1.5.27~v1.5.35 正文 BOM 保留不动（不影响显示，修改已公开发布需经用户确认）。
- 第 64 次提交标题重复了一次 `"64차 감사 —"`（已推送历史，不改写）。
- `release.ps1` 脚本文件自身的 BOM 为 PS 5.1 读取韩文字符串所必需，保留。

### 第 56~65 次摘要
| 轮次 | 版本 | 核心要点 |
|---|---|---|
| 56 | 1.5.27 | `info.txt` 键特殊空白（全角/NBSP/ZWSP）规范化 |
| 57 | 1.5.28 | 配置键空格与全角空格注释、消除分类日志刷屏 |
| 58 | 1.5.29 | BMS 非音频通道（BGA 图层/地雷等）`#WAV` 误解析 |
| 59 | 1.5.30 | 封面读取失败刷屏（限流 + 仅警告 1 次） |
| 60 | 1.5.31 | 悬浮窗字体查找指数退避、`0.0ms` `(JUST)` |
| 61 | 1.5.32 | 序章跳过失败时无限等待 → 执行原函数 |
| 62 | 1.5.33 | 防止覆盖被锁定的拥有记录与曲目编号文件（数据丢失） |
| 63 | 1.5.34 | 帧循环异常隔离、移除锁内查盘 |
| 64 | 1.5.35 | 编码检测最终回退 Windows-1252 |
| 65 | 1.5.36 | 移除发布说明 BOM |

第 56~65 次均仅通过离线构建与测试台验证。剩余风险为游戏内实机确认项（`next-steps.md` 第 56~64 次行）。

---

## 第 66 次（2026-12-10）：精灵生成网格优化（`SpriteMeshType.FullRect`） → v1.5.37

对象：`CustomMedia.cs`、`PlayOverlay.cs`。

- **修复：** 在 `CustomMedia.GetCoverSprite` 与 `PlayOverlay.GetShapeSprite` 的 `Sprite.Create` 中显式指定 `SpriteMeshType.FullRect`，消除因 `Tight` Alpha 轮廓网格计算导致的主线程 CPU 负载。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 67 次（2026-12-10）：移除 BMS 轨道选择 LINQ 与重复列表分配 → v1.5.38

对象：`BmsConverter.cs`。

- **修复：** 移除 `BmsConverter.Convert` 轨道通道筛选（`laneChannels`、`DefaultChannelOrder`、`DefaultChannelOrder2P`）中的 LINQ `Where`/`Select`/`Distinct`/`Take`/`ToList` 链，改用 `HashSet` + `CollectMatchedChannels` + `RemoveRange` 单遍完成。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 68 次（2026-12-10）：移除 `CustomSongs` 扫描与难度分配中的 LINQ → v1.5.39

对象：`CustomSongs.cs`。

- **修复：** 将 `Scan` 文件夹过滤/排序及难度匹配（`validDifficulties`、`unmatched`）中的 LINQ（`Where`/`OrderBy`/`FirstOrDefault`/`ToList`）替换为直接循环与 `List.Sort`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 69 次（2026-12-10）：移除 BMS 查找 LINQ 及封面纹理存活检查 → v1.5.40

对象：`BmsConverter.cs`、`CustomMedia.cs`。

- **修复：** 将 `BmsConverter.FindFor` 的 LINQ 链转为 `List.Sort` 单遍排序，并在 `CustomMedia.GetCoverSprite` 缓存命中时补充 `Sprite.texture` 的 `WasCollected` 检查。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 70 次（2026-12-10）：移除 `BmsConverter`・`CustomSongs` 扫描/排序 LINQ → v1.5.41

对象：`BmsConverter.cs`、`CustomSongs.cs`。

- **修复：** 将 `BmsConverter.FindFor` 的 `FirstOrDefault()` 改为索引访问，并将 `CustomSongs` 难度列表解析（`Select`）与 `s_songsByIdLengthDesc` 排序（`OrderByDescending`/`ToArray`）替换为直接循环与 `Array.Sort`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 71 次（2026-12-10）：移除反射回退构造函数排序与谱面目录检查 LINQ → v1.5.42

对象：`OfflineSession.cs`、`SteamBypassPatches.cs`、`CustomCharts.cs`。

- **修复：** 将 `FreeModePlayRecordV2`/`LoginOutcome` 动态构造函数回退中的 `OrderByDescending` 替换为 `Array.Sort`，并将 `CustomCharts.HasCustomChartFiles` 的 `.Any()` 转为 `GetEnumerator().MoveNext()`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 72 次（2026-12-10）：`ModHealth` 清单流式读取与参数签名改用 `StringBuilder` → v1.5.43

对象：`ModHealth.cs`、`AddressableKeyRedirect.cs`。

- **修复：** 将 `ModHealth.LogBuildId` 改为 `File.ReadLines` 早退方式，并将 `CheckRequiredPatches` 与 `AddressableKeyRedirect.Describe` 的参数列表拼接转为 `StringBuilder` 以消除 LINQ 分配。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 73 次（2026-12-10）：合并 `CurtainBypassPatches` 幕布清理与 Leave 处理逻辑 → v1.5.44

对象：`CurtainBypassPatches.cs`。

- **修复：** 将 `DismissInternal` 中重复的 `AiringCurtain`/`FadingCurtain` 清理循环以及 `HandleLeave` 中的重复逻辑统一提取到 `DismissCurtainComponent`/`HandleLeaveComponent` 辅助方法。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 74 次（2026-12-10）：`CustomMedia.GetCover` 全缓存命中路径 `Sprite.texture` 存活检查 → v1.5.45

对象：`CustomMedia.cs`。

- **修复：** 引入 `IsSpriteAlive` 辅助方法，使 `GetCover` 的 1 秒限流命中、时间戳一致命中、竞争复查 3 条路径均一致检查 `Sprite` 与 `Sprite.texture` 的 `WasCollected`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 75 次（2026-12-10）：`PlayOverlay.ShapeSprite` 纹理存活检查与失效精灵清理 → v1.5.46

对象：`PlayOverlay.cs`。

- **修复：** 命中 `ShapeSprite` 缓存时同步检查 `Sprite.texture` 的 `WasCollected`，若纹理已被回收则 `Destroy` 后从缓存移除。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 76 次（2026-12-10）：防止 `CustomSongPatches` 供体集重试时 `ScriptableObject` 泄漏 → v1.5.47

对象：`CustomSongPatches.cs`。

- **修复：** 在 `SongCategoryResourceCollection.GetDataSet` Postfix 中用 `retryDonor` 替换 `s_dataSet` 时销毁旧 `ScriptableObject`，并在 `CreateFallback` 中为 `donor` 增加 `WasCollected` 检查。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 77 次（2026-12-10）：`JsonMapFile` 改用流式反序列化及警告集合上限 → v1.5.48

对象：`JsonMapFile.cs`。

- **修复：** 将 `TryReadCore` 从 `File.ReadAllText` 转为 `File.OpenRead` 流式反序列化以消除中间字符串分配，并为 `s_replaceWarned` 增加 128 项上限。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 78 次（2026-12-10）：合并 `UpdateResilience` 转换辅助与限制反射缓存上限 → v1.5.49

对象：`UpdateResilience.cs`。

- **修复：** 将 `ConvertValue`/`TryCast<T>` 中重复的枚举与 `IConvertible` 转换合并为 `TryConvertToUnderlying`，并为 `s_propertyCache`/`s_backingCache` 增加 512 项上限。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 79 次（2026-12-10）：`NativeStrings` null 守卫与 `ModConfig` 行修剪优化 → v1.5.50

对象：`NativeAccess.cs`、`ModConfig.cs`。

- **修复：** 为 `NativeStrings.Contains`/`StartsWith` 增加 `string.IsNullOrEmpty` 守卫，并移除 `ModConfig.Load` 中无 BOM 行的重复 `.Trim()`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 80 次（2026-12-10）：`EncodingHelper` 回退异常防护与预分配行列表容量 → v1.5.51

对象：`EncodingHelper.cs`。

- **修复：** 用 `try/catch` 包裹 `TryReadAllLines` 的 UTF-8 回退路径防止异常外泄，并根据字节长度预先估算 `ReadLinesFromBytes` 的 `List<string>` 初始容量。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 81 次（2026-12-10）：彻底清除 `BmsConverter`・`CustomSongs` 残留 LINQ → v1.5.52

对象：`BmsConverter.cs`、`CustomSongs.cs`。

- **修复：** 将 `BmsConverter.Convert` 中的拍号变更小节排序/轨道日志以及 `CustomSongs.Scan` 中的谱面摘要日志中的 `OrderBy`/`Select` LINQ 替换为 `List.Sort` 与 `StringBuilder`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 82 次（2026-12-10）：`PlayOverlay.s_pending` 改用 O(1) `Queue<HitTick>` → v1.5.53

对象：`PlayOverlay.cs`。

- **修复：** 将 `s_pending` 从 `List<HitTick>` 转为 `Queue<HitTick>(MaxPending)`，使超出上限时的队头淘汰与主线程排空均为 O(1) 操作。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 83 次（2026-12-10）：`CustomSongs.Load` `info.txt` 行修剪・移除 `Contains` LINQ 及同步 `hooks.md` → v1.5.54

对象：`CustomSongs.cs`、`docs/hooks.md`。

- **修复：** 移除 `CustomSongs.Load` 中无 BOM 行的重复 `.Trim()`，将 `lanes.Contains` 的 LINQ 比较器重载转为 `List<string>.Contains`，并更新 `docs/hooks.md` 验证基准版本。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 84 次（2026-12-10）：清理 `OfflineSession` 重复异常处理并更新审计文档 → v1.5.55

对象：`OfflineSession.cs`、`AGENTS.md`、`docs/update_resilience_audit.md`。

- **修复：** 移除 `BuildLocalRecord` 中 `EnsureSectionRecords` 的重复外层 `try/catch`，并在 `AGENTS.md` 与审计历史文档中补充第 70~84 次摘要。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 85 次（2026-12-10）：强化 `CustomCharts` IL2CPP 包装器 `WasCollected` 守卫 → v1.5.56

对象：`CustomCharts.cs`。

- **修复：** 为 `TryGetCustomKey`/`ReadVanillaKey` 的 `PatternPlayer`/`PatternInfo` 以及 `ProcessPlayer`/`Process`/`TryRewind`/`ReadAll` 的 `Il2CppSystem.IO.Stream` 增加 `is null || WasCollected` 守卫，拦截原生回收后的解引用。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 86 次（2026-12-10）：消除 `CustomMedia` 音频热路径锁及 `BGAPlayer` `WasCollected` 防护 → v1.5.57

对象：`CustomMedia.cs`。

- **修复：** 将 `SoundData.FromHEAudioClip` 中的 `s_seen.ContainsKey`/`Count` 双重查询替换为 `Volatile.Read(ref s_seenCount)` + 单次 `TryAdd`，消除每次创建音频时的桶锁，并在 `BGAPlayer_SetClip_Patch.Apply` 中增加 `bga.WasCollected` 守卫。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 87 次（2026-12-10）：`CustomSongPatches` `WasCollected` 防护与日志计数器优化 → v1.5.58

对象：`CustomSongPatches.cs`。

- **修复：** 加固 `PatternPlayer_DetermineRunning_HoldEnd_Patch`（`TryHold`/`Release`/`CreateState`）、`PatternInfo_GetPatternFileName_Patch` 与 `CategoryCacheFactory_CreateAll_Patch` 的 `WasCollected` 守卫，并将 `PatternInfo_GetPatternFileName_Patch` 的 `s_logged.ContainsKey`/`Count` 改进为 `Volatile.Read(ref s_loggedCount)` + 单次 `TryAdd`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 88 次（2026-12-10）：`CustomSongs` `WasCollected` 防护及移除残留 LINQ/重复查询 → v1.5.59

对象：`CustomSongs.cs`。

- **修复：** 为 `OfDirect`、`TryReadCustomOrId`、`Inject` 增加 `WasCollected` 守卫，将 `Scan` 中 `idMap.Values.Max()` 的 LINQ 替换为循环，并移除 `ResolveSongIdFromPtr` 中的重复 `ContainsKey` 查询。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 89 次（2026-12-10）：`AddressableKeyRedirect` `WasCollected` 守卫与原生调用顺序优化 → v1.5.60

对象：`AddressableKeyRedirect.cs`。

- **修复：** 将 `Prefix` 的 `key == null` 替换为 `key is null || key.WasCollected`，并调整为在调用 `il2cpp_object_get_class` 之前先检查 `Il2CppClassPointerStore<string>.NativeClassPtr`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 90 次（2026-12-10）：`SteamBypassPatches` 离线对象 `WasCollected` 防护 → v1.5.61

对象：`SteamBypassPatches.cs`。

- **修复：** 为 `TrySetupOfflineSession`（`RuntimeDatabase`）、`SetProfileFields`（`UserProfile`）、`EnsureRewardMap`（`RewardManager`）、`TryLoadNextScene`（`TitleDirector`）增加 `WasCollected` 守卫，防止因解引用已回收原生对象导致 Hook 被禁用。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 91 次（2026-12-10）：`OfflineSession` 结算与谱面对象 `WasCollected` 防护 → v1.5.62

对象：`OfflineSession.cs`。

- **修复：** 为 `SendGameEnd_Patch.Prefix`、`FinalScore`、`EnsureSectionRecords`、`ComputeAccuracy`、`ComputeMastery` 增加 `WasCollected` 守卫，拦截已回收 IL2CPP 对象的解引用。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 92 次（2026-12-10）：移除 `OfflineMode` 日志热路径锁及缓存 `FilePath` → v1.5.63

对象：`OfflineMode.cs`。

- **修复：** 将 `Offline.LogOnce` 的 `s_logged.ContainsKey`/`Count` 替换为 `Volatile.Read(ref s_loggedCount)` + 单次 `TryAdd`，为 `LogOnce`/`WarnThrottled` 增加 `string.IsNullOrEmpty(key)` 守卫，并将 `SongOwnership.FilePath` 缓存为 `static readonly`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 93 次（2026-12-10）：`PlayAssist` 设置与判定对象 `WasCollected` 防护 → v1.5.64

对象：`PlayAssist.cs`。

- **修复：** 为 `TryEnableAutoPlayDirect`、`TrySetExtraRaw`、`InGameSettingManager_Save_Patch` 的 `InGameSettingManager`/`ExtraScheme` 以及 `PatternPlayer_ProcessJudgeResult_Patch.Handle` 的 `JudgeResult` 增加 `WasCollected` 守卫。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 94 次（2026-12-10）：`PlayOverlay` 按键显示器 `WasCollected` 防护与 `Vec2`/清理加固 → v1.5.65

对象：`PlayOverlay.cs`。

- **修复：** 为 `HandleInput`、`BindKeys` 增加 `WasCollected` 守卫，将 `UpdateKeyViewer` 的 `Vector2.zero`/`one` 替换为 `Vec2`，并用 `try/catch` 保护 `ClearShapeSpritesIfFull` 中的 `Destroy`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 95 次（2026-12-10）：防止 `MediaDuration` WAV `byteRate` 溢出与清理重复缓存查询 → v1.5.66

对象：`MediaDuration.cs`。

- **修复：** 将 `ReadWav` 的回退 `byteRate` 计算扩展为 `ulong` 以防止 32 位乘法溢出，并移除 `Cached` 中的重复 `ContainsKey` 查询。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 96 次（2026-12-10）：改进 `TextSanitizer`・`ModConfig` 键与颜色解析零分配路径 → v1.5.67

对象：`TextSanitizer.cs`、`ModConfig.cs`。

- **修复：** 为 `TextSanitizer.NormalizeKey` 新增已规范化键零分配直通快速路径，并将 `ModConfig.ColorOf` 的十六进制切片从 `v[1..]` 改为 `v.AsSpan(1)`。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 97 次（2026-12-10）：`HookGuard`・`UpdateResilience` 空键/已回收对象防护与警告计数器优化 → v1.5.68

对象：`HookGuard.cs`、`UpdateResilience.cs`。

- **修复：** 为 `HookGuard.IsDisabled`/`FailCore` 应用空键守卫与 `Volatile.Read(ref s_warnedCount)` + 单次 `TryAdd`，并为 `UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty` 增加 `Il2CppObjectBase.WasCollected` 守卫。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 98 次（2026-12-10）：`DiagnosticPatches`・`ModHealth` 已回收对象与空原因防护 → v1.5.69

对象：`DiagnosticPatches.cs`、`ModHealth.cs`。

- **修复：** 为 `LogUpdatePostProcess`/`LogCustomCategory` 的 `AbstractPreFilteredCache` 与 `RawData`/`PostProcessData` 增加 `WasCollected` 守卫，并为 `ModHealth.DisableCustomSongs` 增加空原因字符串回退。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

---

## 第 99 次（2026-12-10）：加固 `CurtainBypassPatches`・`JsonMapFile` 防护及同步第 85~99 次审计摘要 → v1.5.70

对象：`CurtainBypassPatches.cs`、`JsonMapFile.cs`、`AGENTS.md`、`docs/update_resilience_audit.md`。

- **修复：** 为 `CurtainBypassManager.DismissInternal` 的 `FindObjectsOfType` 数组增加 `WasCollected` 守卫，为 `JsonMapFile.Write` 增加 `map == null` 守卫，并更新 `AGENTS.md` 与审计摘要表。
- **验证：** Release 构建（0 警告）及离线互操作测试台全项通过。未在游戏中实机运行。

## 第 120~125 次（2026-12-17）：全流程 5 轮迭代（v1.6.20 → v1.7.0 → v1.7.1）

第 120 次为独立审计（v1.6.20），第 121~125 次记录了连续 5 轮执行“全流程（①审计 ②更新耐受性 ③瓶颈 ④文档 ⑤构建验证 ⑥清理 ⑦提交推送）”的成果，仅在第 125 次发布一次正式版本。每轮负责前轮未覆盖的文件，无需修改则记录“无变更”。

| 轮次 | 对象 | ① 审计与改进 | ② 更新耐受性 | ③ 瓶颈 |
|---|---|---|---|---|
| 120 | `PlayOverlay.JudgmentBar`、`CustomMedia`、`PROGRESS.md` | 将 `LoadRanges` null 检查移至分配之前，`GetClip` 加 `Song?.MusicPath` 守卫 | — | 移除 `LoadRanges` 多余分配 |
| 121 | 基础文件（`Core`、`ModConfig`、`JsonMapFile`、`SongOwnershipStore`、`SafePatcher`、`HookGuard`、`ModHealth`、`EncodingHelper`、`TextSanitizer`、`InteropNames`、`NativeAccess`、`UpdateResilience`、`DiagnosticPatches`）、`release.ps1`、`CHANGELOG` | 修复 `ModConfig.Text` 32 字符截断将代理对从中间劈开的问题，订正 `[1.7.0]` 进位原因措辞 | 无变更（已具备构建指纹、清单双重检查与 `[Guarded]` 预 JIT） | 无变更（守卫与缓存路径均已确认无锁/零分配） |
| 122 | BMS・谱面・媒体（`BmsConverter`、`BmsConverter.Convert`、`CustomCharts`、`MediaDuration`、`CustomSongModel`）、`README` info.txt 表 | 修复 `#LNOBJ` 将长条前的单键越过长条延长的 Bug，无前导音符的 `#LNOBJ` 也计为未配对对象，新增回归测试 `BmsLnObjAfterHold` | 无变更（转换器无关游戏类型，`CustomCharts` 的游戏成员访问已隔离在 2 个 `[Guarded]` 辅助中） | 无变更（转换结果按谱面/音频/视频时间戳 + 难度键缓存，普通曲目通过 5 秒 TTL 目录检查短路） |
| 123 | 自制曲注入・媒体・键替换（`CustomSongs`、`CustomSongs.Injection`、`CustomSongPatches`、`CustomMedia`、`CustomMedia.Patches`、`AddressableKeyRedirect`） | 将 `Inject` 的“已注入”判定从首曲首谱扩展到全部已登记自制谱面编号（若首谱未分到难度键，重建列表时其余谱面可能重复注入），为谱面列表元素加 null/已回收守卫 | 新增测试台 `[Catalog]`：校验 Addressables `catalog.bin` 中存在基准谱面文件名（`BasePatternKey`）且官方键中无 `hwa_`+数字（故意改名测出失败 2 项・退出码 1） | 无变更（`Locate` 已有 UTF-16 原生前缀短路，封面/音频为 LRU + 时间戳缓存，`FindIdIn` 仅在自制键上按曲数执行 `IndexOf`） |
| 124 | 离线层（`OfflineMode`、`OfflineSession`、`SteamBypassPatches`、`.Endpoints`、`.GameFlow`、`CurtainBypassPatches`） | 修复 `Application.Quit` 拦截警告中的“2 秒后请再按一次”提示在不支持双击放行的启动阶段也输出的问题（改为按分支提示），`LoginOutcome` 创建全失败时从静默 null 改为警告 1 次 | 新增测试台 `[Scene]`：将序章跳过目标场景名提取为常量 `MainMenuScene` 并检查其存在于 `globalgamemanagers` 构建场景列表（故意改名测出失败・退出码 1） | 无变更（错误弹窗警告按键名 10 秒限流，幕布扫描受场景切换信号 + 1 秒限流门控，拥有记录保存为 3 秒延迟主线程写入） |
| 125 | 游玩辅助・悬浮窗（`PlayAssist`、`PlayOverlay`、`.JudgmentBar`、`.KeyViewer`）、测试台（`OfflineCheck`、`ReflectCheck`）、csproj、`release.ps1` → **发布 v1.7.1** | 将测试台 `[Offline]` 对门控调用的检查从 IL 任意位置收窄为“首个方法调用必须是门控”（严格对齐规则 8 的“第一行”，在门控前插入调用测出失败・退出码 1）。`PlayAssist` 与 `PlayOverlay` 无变更 | 无变更（`JudgmentTimingMap` 拆箱已有合理性检查与默认值回退，按键数组使用 `[Guarded]` `BindKeys`） | 无变更（悬浮窗仅在布局/文本变化时配置 IL2CPP，无待处理判定时连 `Time.time` 也跳过） |

### 第 100~119 次摘要（2026-12-16，次版本进位 v1.6.0~v1.6.19）
| 轮次 | 版本 | 核心要点 |
|---|---|---|
| 100 | 1.6.0 | 修复 `BmsConverter` 3 位 `#BPMxxx` 通道 `08` 前导 `"000"` 宽度识别 Bug、移除 LINQ 并新增回归测试 |
| 101 | 1.6.1 | `CustomSongs` 无锁计数器、`SongIdMapPath` 缓存及加固 `CustomSongs.Injection` `WasCollected` 守卫 |
| 102 | 1.6.2 | `CustomChart.Key` 延迟缓存、`CustomSong` 移除 LINQ 及 `CustomCharts` 空流/`WasCollected` 守卫 |
| 103 | 1.6.3 | 防护 `CustomMedia` 空路径/`WasCollected`/`Sprite.Create` 纹理泄漏及 `afterDispose` `WasCollected` 守卫 |
| 104 | 1.6.4 | 加固 `CustomSongPatches` 供体集/数组/分类遍历 `WasCollected` 守卫及移除 Unity `==`/`!=` 调用 |
| 105 | 1.6.5 | 加固 `OfflineSession` `SendGameEnd`/`SectionRecords`/`Snapshot`/`Response` `WasCollected` 守卫 |
| 106 | 1.6.6 | `Offline.WarnThrottled` 转为无锁计数器及 `SongOwnership` 空键/空字典短路 |
| 107 | 1.6.7 | `SteamBypassPatches` `RuntimeDatabase` 响应式属性单次查询、`WasCollected` 守卫及清理未用 `using` |
| 108 | 1.6.8 | `SteamBypassPatches.Endpoints` `LoginOutcome`/`UserProfile` `WasCollected` 守卫及清理未用 `using` |
| 109 | 1.6.9 | `SteamBypassPatches.GameFlow` `RewardManager` `WasCollected` 守卫、统一 `TutorialLauncher` `Offline.LogOnce` 及清理 `using` |
| 110 | 1.6.10 | `AddressableKeyRedirect` 重定向日志转为无锁计数器及 `SectionController` `WasCollected` 守卫 |
| 111 | 1.6.11 | `PlayOverlay` 转为无锁 `WarnOnce`/`Vec2` 及 `DestroyRoot`/TMP 字体查找 `WasCollected` 守卫 |
| 112 | 1.6.12 | `PlayOverlay.JudgmentBar`/`KeyViewer` `WasCollected`/纹理泄漏防护及清理未用 `using` |
| 113 | 1.6.13 | `ModConfig.FilePath` 缓存、转为无锁 `WarnOnce` 及 `PlayAssist.ForcePerfect` `WasCollected` 守卫 |
| 114 | 1.6.14 | `UpdateResilience` 无锁缓存/`WrapAction` `WasCollected`、`HookGuard` 零分配 `Disabled`/null 防护、`NativeField` 空原因回退 |
| 115 | 1.6.15 | `ModHealth` 预编译正则/`ReportPlay` 延迟分配、加固 `SafePatcher`/`DiagnosticPatches` 防护 |
| 116 | 1.6.16 | `MediaDuration` 无锁缓存、`InteropNames` `Span` 零分配/null 守卫、`EncodingHelper`/`JsonMapFile` 空输入守卫 |
| 117 | 1.6.17 | `tools/release.ps1` 新增修订号满 50 次版本进位保护及 `Core.OnApplicationQuit` 解除 `InPlay` |
| 118 | 1.6.18 | 在离线测试台（`PureLogicTests`/`Program.ModChecks`）补充空输入/null 异常回归测试 |
| 119 | 1.6.19 | 更新全套文档（`AGENTS.md`、`docs/handover/`、`docs/hooks.md`、`docs/chart_format.md`、`docs/update_resilience_audit.md`）并完成最终整理 |

### 第 85~99 次摘要
| 轮次 | 版本 | 核心要点 |
|---|---|---|
| 85 | 1.5.56 | 加固 `CustomCharts` IL2CPP 包装器（`PatternPlayer`/`PatternInfo`/`Stream`）`WasCollected` 守卫 |
| 86 | 1.5.57 | 移除 `CustomMedia` 音频热路径 `ConcurrentDictionary.Count` 锁及 `BGAPlayer` `WasCollected` 防护 |
| 87 | 1.5.58 | `CustomSongPatches` `DetermineRunning`/`CreateAll` `WasCollected` 防护及日志计数器优化 |
| 88 | 1.5.59 | `CustomSongs` `WasCollected` 防护及移除 `Scan` LINQ/重复缓存查询 |
| 89 | 1.5.60 | `AddressableKeyRedirect` `key` `WasCollected` 守卫及优化 `NativeClassPtr` 调用顺序 |
| 90 | 1.5.61 | `SteamBypassPatches` 离线对象（`RuntimeDatabase`/`UserProfile`/`RewardManager`/`TitleDirector`）`WasCollected` 防护 |
| 91 | 1.5.62 | `OfflineSession` 结算/谱面对象 `WasCollected` 防护 |
| 92 | 1.5.63 | 移除 `Offline.LogOnce` 热路径锁、空键守卫及缓存 `SongOwnership.FilePath` |
| 93 | 1.5.64 | `PlayAssist` 设置/判定对象 `WasCollected` 防护 |
| 94 | 1.5.65 | `PlayOverlay` 按键显示器 `WasCollected` 防护、改用 `Vec2` 及精灵清理异常防护 |
| 95 | 1.5.66 | 防止 `MediaDuration` WAV `byteRate` `ulong` 溢出及移除重复缓存查询 |
| 96 | 1.5.67 | `TextSanitizer.NormalizeKey` 零分配快速路径及 `ModConfig.ColorOf` 改用 `AsSpan` |
| 97 | 1.5.68 | `HookGuard` 空键/警告计数器优化及 `UpdateResilience` `WasCollected` 早退 |
| 98 | 1.5.69 | `DiagnosticPatches` `WasCollected` 防护及 `ModHealth.DisableCustomSongs` 空原因回退 |
| 99 | 1.5.70 | `CurtainBypassPatches` 数组 `WasCollected` 守卫、`JsonMapFile.Write` null 映射防护及同步文档 |

### 第 70~84 次摘要
| 轮次 | 版本 | 核心要点 |
|---|---|---|
| 70 | 1.5.41 | 移除 `BmsConverter.FindFor`/`CustomSongs` 扫描与排序 LINQ |
| 71 | 1.5.42 | `OfflineSession`/`SteamBypassPatches` 构造函数排序及移除 `CustomCharts` 目录检查 LINQ |
| 72 | 1.5.43 | `ModHealth` 清单流式读取及参数签名改用 `StringBuilder` |
| 73 | 1.5.44 | 合并 `CurtainBypassPatches` 幕布清理与 Leave 处理逻辑 |
| 74 | 1.5.45 | 统一 `CustomMedia.GetCover` 全缓存命中路径 `Sprite.texture` 存活检查 |
| 75 | 1.5.46 | `PlayOverlay.ShapeSprite` 纹理存活检查及失效精灵清理 |
| 76 | 1.5.47 | 防止 `CustomSongPatches` 供体集重试 `ScriptableObject` 泄漏 |
| 77 | 1.5.48 | `JsonMapFile` 改用流式反序列化及警告集合上限 |
| 78 | 1.5.49 | 合并 `UpdateResilience` 转换辅助及限制反射缓存上限 |
| 79 | 1.5.50 | `NativeStrings` null 守卫及 `ModConfig` 行修剪优化 |
| 80 | 1.5.51 | `EncodingHelper` UTF-8 回退异常防护及预分配行列表容量 |
| 81 | 1.5.52 | 彻底清除 `BmsConverter`/`CustomSongs` 残留 LINQ |
| 82 | 1.5.53 | `PlayOverlay.s_pending` 改用 O(1) `Queue<HitTick>` |
| 83 | 1.5.54 | `CustomSongs.Load` 行修剪、移除 `Contains` LINQ 及同步 `hooks.md` |
| 84 | 1.5.55 | 清理 `OfflineSession` 重复 `try/catch` 及更新 `AGENTS.md`/审计摘要 |

## 游戏更新后的检查顺序

1. 确认 MelonLoader 是否已重新生成互操作程序集。
2. 重新构建模组。名称与签名变动大多会以**编译错误**的形式暴露。
3. 查看 `Latest.log` 中的 `[Health]` 行：构建 ID、`GameAssembly.dll` 文件指纹（清单可能失真故单独核对）、`[Init] ... 실패`、`필수 패치 정상`、Locate 数量警告。同时检查 `[HookGuard] 훅 바인딩 사전 점검`（失败 Hook 列表）、`[KeyRedirect]` 的补丁列表/`완화 조건` 警告/`네이티브 문자열 검사 자체 검증`、`[Native] ... 자체 검증`/`관리 경로로 전환`、`[SafePatcher] … 적용 실패`（第 17 次起由自动 PatchAll 改为按类应用 — 直接打印失败类名），若 `OfflineMode=1` 还需搜索 `[Health] 오프라인 모드 필수 패치`（第 20 次）。
   - 若想先离线检查，在 `tools/interop-harness` 运行 `dotnet run -c Release`（无需启动游戏，退出码 0 即通过）：确认编译器生成判别漏检/误报 0、Locate 严格条件 3 项、`[Guarded]` JIT / `[HarmonyPatch]` 目标 / `[Required]` 失败 0、`[Layout]` / `[Body]` / `[Diag]` / `[NativeField]` 失败 0、`[Reflect]`（反射回退名称在新互操作中是否仍能找到）/ `[GuardKey]` 失败 0、`[Catalog]`（基准谱面文件名 `FourLines_Easy` 是否仍在 Addressables 目录中，第 123 次）/ `[Scene]`（离线序章跳过要进入的 `MainMenu` 场景是否在构建场景列表中，第 124 次）失败 0。`[Reflect]` 失败意味着“当直接路径损坏时本应兜底的回退也坏了”，因此即使直接路径尚正常也需修复名称。若更新导致游戏枚举变成 struct 或不再是 record 等“未重编模组按类整片崩溃”的变化，会由 `[Layout]` 与 `[Body]` 按新互操作重新捕获。
4. 将验证基准构建更新至 `ModHealth.TestedBuildId` 与 `TestedGameAssemblySize`（= `GameAssembly.dll` 字节数）（Locate 数量变化时一并更新 `TestedLocateCount`）。测试台 `[Fingerprint]` 会打印应更新的值，未更新前会失败。若修改了必需补丁列表（`s_requiredPatches`），也需确认测试台 `[Required]` 通过。
5. 完整游玩一首自制曲目：封面/BGM/BGA → 判定 → 结算界面。确认退出场景时输出 `[Health] ... 핵심 훅 호출 정상`。
