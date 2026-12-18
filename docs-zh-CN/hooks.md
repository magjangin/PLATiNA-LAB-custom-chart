[한국어](../docs/hooks.md) · [English](../docs-en/hooks.md) · [日本語](../docs-ja/hooks.md) · [简体中文](hooks.md)

> 本文档为韩语原版的翻译。

# PLATiNA LAB Hook 规格说明（Hooks）

以下列出当前模组在 Unity 6（`6000.3.28f1`）IL2CPP 互操作程序集（`Il2CppPlatinaLab.Main.dll`、`Il2CppPlatinaLab.DataModel.dll`、`Il2CppHighendGames.HEAudio.dll`、`Il2CppR3.dll`、`Unity.Addressables.dll`）中实际 Hook 的方法列表。

> **验证基准：** Build `26909943`（`GameAssembly.dll` 107,589,120 字节），v1.7.1，72 个 `[HarmonyPatch]`（含 44 个仅限离线）+ 3 个动态 `Locate` + 5 个可选诊断补丁。
> **必需补丁（`ModHealth.s_requiredPatches`）**以粗体（**必需**）标出。只要缺少任意一个必需补丁，自制曲目注入就会自动关闭。

---

## 1. 谱面解析 & Addressables 资源地址替换

| 类 | 方法 | 补丁位置 / 文件 | 作用 |
| :--- | :--- | :--- | :--- |
| `PatternParser` | **`Parse(PatternPlayer, Stream)`**（**必需**） | Prefix + Finalizer（`CustomCharts.cs`） | 替换自制曲目（BMS/JSON）及既有曲目谱面覆写的流 |
| `PatternParser` | **`Parse(Stream)`**（**必需**） | Prefix（`CustomCharts.cs`） | 处理不经由 `Parse(PatternPlayer, Stream)` 的独立流解析（含 `CustomSongs.Current?.Key` 自制曲目替换） |
| 3 种 `IResourceLocator` 实现（`DynamicResourceLocator`、`ResourceLocationMap`、`ContentCatalogData+ResourceLocator`） | **`Locate(Object, Type, out IList)`**（**必需**，动态补丁） | Prefix（`AddressableKeyRedirect.cs`） | 将字符串键中的自制曲目 ID（`hwa_NNN`）替换为基准曲目 ID（UTF-16 原生快速路径） |

---

## 2. 自制曲目注入、分类与锁定绕过

| 类 | 方法 | 补丁位置 / 文件 | 作用 |
| :--- | :--- | :--- | :--- |
| `SongListBuilder` | **`BuildNameBanners()`**（**必需**） | Prefix（`CustomSongPatches.cs`） | 触发向 `SongDataManager` 注入 `hwa\` 自制曲目与谱面 |
| `CategoryCacheFactory` | `CreateAll()` | Postfix（`CustomSongPatches.cs`） | 在选曲界面添加 `custom` 分类标签页 |
| `SongCategoryResourceCollection` | `GetDataSet(string)` | Postfix（`CustomSongPatches.cs`） | 生成 `custom` 分类 UI 资源集（`CreateDirect` + 反射回退） |
| `SongInfo` | **`IsHiddenFromDefaultList`**（Getter，**必需**） | Prefix（`CustomSongPatches.cs`） | 取消自制曲目隐藏（`false`） |
| `SongInfo` | **`IsAvailable()`**（**必需**） | Prefix + Postfix（`CustomSongPatches.cs`） | 自制曲目返回 `true`。官方曲目：联机时将原始结果记录至 `SongOwnership`，`OfflineMode=1` 时复现记录值（无记录则为 `false`） |
| `SongInfo` | **`IsNotOwned()`**（**必需**） | Prefix + Postfix（`CustomSongPatches.cs`） | 自制曲目返回 `false`。官方曲目：联机记录 / 离线复现（无记录则为 `true` = 未拥有） |
| `SongInfo` | **`IsLock()`**（**必需**） | Prefix + Postfix（`CustomSongPatches.cs`） | 自制曲目返回 `EncryptedBool false`。官方曲目：联机记录 / 离线复现（无记录则锁定） |
| `SongInfo` | **`IsNewSongMarkTarget()`**（**必需**） | Prefix（`CustomSongPatches.cs`） | 自制曲目及 `OfflineMode=1` 下的官方曲目返回 `EncryptedBool false`（无服务器 NEW 信息），联机官方曲目保持原版 |
| `PatternInfo` | `GetPatternFileName()` | Postfix（`CustomSongPatches.cs`） | 将自制谱面的资源文件名返回为基准谱面文件名 |
| `PatternPlayer` | `DetermineRunning()` | Prefix + Finalizer（`CustomSongPatches.cs`） | 自制曲目中将通关演出推迟至谱面结束（`DurationMicroSec - 3s`） |

---

## 3. 自制媒体（封面 · BGM/试听 · BGA）

| 类 | 方法 | 补丁位置 / 文件 | 作用 |
| :--- | :--- | :--- | :--- |
| `CoverManager` | `GetCoverSprite(string)` | Postfix（`CustomMedia.Patches.cs`） | 替换自制曲目封面图（24 项 LRU 缓存，Unity 6 icall 双重包装） |
| `PreviewSoundController` | `Play(string)` | Prefix（`CustomMedia.Patches.cs`） | 追踪正在试听的自制曲目并刷新媒体缓存 |
| `PreviewSoundController` | `Stop()` | Prefix（`CustomMedia.Patches.cs`） | 试听停止时立即释放残留的 `PreviewSong` 引用（防止音频串音与阻塞缓存淘汰） |
| `SoundData` | `FromHEAudioClip(HEAudioClip, bool, Action)` | Prefix（`CustomMedia.Patches.cs`，未绑定未使用的 `isLooping` 参数） | 将试听与局内 BGM 替换为基于 `music.ogg`/`music.wav` 的 `HEAudioClip`（8 项 LRU 缓存） |
| `BGAPlayer` | `SetClip(...)` | Postfix（`CustomMedia.Patches.cs`） | 将自制曲目 BGA 切换为 `video.mp4` URL 模式（Unity 6 `set_url_Injected` 双重包装） |

---

## 4. 离线会话（拦截服务器通信 & 本地结算）

| 类 | 方法 | 补丁位置 / 文件 | 作用 |
| :--- | :--- | :--- | :--- |
| `InGameSurface` | **`RequestGameStart(int)`**（**必需**） | Prefix（`OfflineSession.cs`） | 自制谱面（以及 `OfflineMode=1` 下的所有谱面）开始时拦截服务器调用并签发本地会话 |
| `InGameSurface` | **`RenewGameSession(string)`**（**必需**） | Prefix（`OfflineSession.cs`） | 将本地会话令牌（或 `OfflineMode=1`）的续期请求处理为本地成功响应 |
| `InGameSurface` | **`SendGameEnd(GameEndResult, PatternInfo)`**（**必需**） | Prefix（`OfflineSession.cs`） | 拦截自制曲目（以及 `OfflineMode=1` 下所有曲目）的结果上传，并通过 `AccuracyV2Formula`/`MasteryV2Formula` 生成本地结果。即使 Hook 被关闭，只要 `LastStarted` 为自制曲目也不会发送至服务器 |
| `PlayDirector` | `Exit(bool)` | Prefix + Postfix（`OfflineSession.cs`） | 退出曲目时清理悬浮窗、自动游玩及当前曲目状态 |

---

## 5. 游玩辅助 & 悬浮窗（自动游玩 · All Perfect · 判定条 · 按键显示器）

| 类 | 方法 | 补丁位置 / 文件 | 作用 |
| :--- | :--- | :--- | :--- |
| `PlayDirector` | `Awake()` | Prefix（`PlayAssist.cs`） | 热重载 `config.txt`、初始化悬浮窗、应用自动游玩（含 `IsScorable` 安全保护） |
| `PlayDirector` | `OnDestroy()` | Postfix（`PlayAssist.cs`） | 关闭悬浮窗、恢复自动游玩、调用 `ModHealth.ReportPlay()` |
| `InGameSettingManager` | `Save()` | Prefix + Finalizer（`PlayAssist.cs`） | 在保存前后恢复/重新应用自动游玩，防止临时生效的值写入游戏配置文件（即便发生异常也通过 Finalizer 确保恢复） |
| `PatternPlayer` | `ProcessJudgeResult(JudgeResult)` | Prefix（`PlayAssist.cs`） | 收集判定条误差并应用仅限自制曲目的 All Perfect（`PerfectHigh`） |
| `PatternPlayer` | `ProcessTickResult(JudgmentType)` | Prefix（`PlayAssist.cs`） | 应用仅限自制曲目的长条 Tick All Perfect（`PerfectHigh`） |
| `PatternPlayer` | `ProcessInputEvent(InputEvent)` | Prefix（`PlayOverlay.KeyViewer.cs`） | 收集按键显示器所需的原始按键输入状态 |

*附注（`JudgmentType` 枚举）*：`Undefined`(0)、`PerfectHigh`(1)、`Perfect`(2)、`Great`(3)、`Good`(4)、`Miss`(5)。

---

## 6. 可选诊断补丁（`DiagnosticPatches.cs`，仅在 `DiagnosticLogs=1` 时手动应用）

平时不进行 Hook，仅在 `SaveCustomKey\config.txt` 中开启 `DiagnosticLogs=1` 时通过 `AccessTools.TypeByName` 逐个应用。

- `PlayDirector.TrySaveScoreAndGameOver`（Prefix）
- `ErrorDialogCollection.APIServerError`（Prefix）
- `InGameSettingHelper.IsScorable`（Postfix）
- `PatternPlayer.SetPatternDataToPlay`（Prefix）
- `AbstractPreFilteredCache.UpdatePostProcessData`（Postfix）

---

## 7. 离线独立运行模式（仅限 `OfflineMode=1`，`[OfflineOnly]`）

所有 Prefix/Postfix 首行均会检查 `Offline.Enabled`（启动时读取一次的值），若未开启则原样执行游戏原本逻辑。测试台 `[Offline]` 会检查已构建 DLL 的 IL 中是否存在该校验，以及针对 Steam/平台类型的补丁是否标注了 `[OfflineOnly]`。

若在 `OfflineMode=1` 时缺少离线必需补丁（`ModHealth.s_offlineRequiredPatches`，**共 8 项**：`SteamAPI.Init`/`InitEx`/`RestartAppIfNecessary`、`LoginProcedure.LoginAndLoadProfile`、`Platform.GetAuthToken`、`ErrorDialogCollection.ShowNotLoggedInDialogAndRestart`、`Application.Quit()`/`Quit(Int32)`），启动日志会输出 `[Health] 오프라인 모드 필수 패치 누락`（不会关闭自制曲目注入）。测试台 `[Required]` 也会核对这些名称（第 20、36 次）。

| 目标 | 补丁 / 文件 | 作用 |
| :--- | :--- | :--- |
| `SteamAPI.Init` / `InitEx` / `RestartAppIfNecessary` / `IsSteamRunning` / `RunCallbacks`、`SteamUser.GetSteamID` / `BLoggedOn` / `GetAuthTicketForWebApi`、`InteropHelp.TestIfAvailableClient`、`Platform.PlatformUserId` / `GetAuthToken` | Prefix（`SteamBypassPatches.cs`） | 无需 Steam 客户端即可成功完成 SDK 初始化与用户 ID 获取（`OfflineUserId`） |
| `LoginProcedure.LoginAndLoadProfile`、`LoginInitialize.Init`、`LoginSurface.LoginSteam`、`UserSurface.GetUserProfile` / `GetUnlockedFeatures`、`ContentsSurface.GetContentsAvailability` | Prefix（`SteamBypassPatches.cs` / `.Endpoints.cs`） | 登录成功 + `RuntimeDatabase` 离线资料（`OfflineNickname`），解锁功能与目录权限返回空响应。登录完成时调用 `Offline.NoteBootCompleted` |
| `RewardManager.Load` / `FetchAllUnlockStates`、`PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI`、`SocialSurface.GetScoreRecordsOfFocusedUsers` / `GetFollowingList` | Prefix（`SteamBypassPatches.GameFlow.cs`） | 将奖励与社交 API 处理为已完成的空结果（防止无限等待）。成功日志每个 Hook 仅输出一次（`Offline.LogOnce`） |
| `HttpRequestInterceptor.IsCriticalError` / `HandleCriticalError`、`ErrorDialogCollection.FatalAPIServerError` / `APIServerError` / `ShowErrorForCode`(int·SurfaceResult) / `ShowNotLoggedInDialogAndRestart` / `ShowMaintenanceDialogAndQuit` | Prefix（`SteamBypassPatches.Endpoints.cs`） | 拦截服务器错误弹窗、重启与退出。每次拦截调用 `Offline.NoteBlockedError`，警告日志按键名每 10 秒节流一次（`Offline.WarnThrottled`） |
| `Application.Quit()` / `Quit(int)` | Prefix（`SteamBypassPatches.GameFlow.cs`） | `Offline.ShouldBlockQuit`：仅在登录完成前（启动后最多 180 秒）或拦截错误后 15 秒内（其中 1.5 秒后再次触发退出则放行，第 51 次）拦截退出（允许用户从菜单退出）。`Quit(int)` 于第 20 次新增。拦截警告按分支提示可退出条件（第 124 次） |
| `StoryManager.IsPrologueFirstHalfRead` / `IsPrologueSecondHalfRead` / `IsStoryRead`、`TitleDirector.LoadPrologueScene`、`TutorialLauncher.Enter`、`StorySequenceDirector.AskTutorialAndProceed` / `LoadTutorialScene` | Prefix（`SteamBypassPatches.GameFlow.cs`） | 跳过序章与新手教程 |
| `AiringCurtainController.Leave`、`FadingCurtainController.Leave`、`SongSelectDirector.Awake` / `OnSceneVisible`、`DetailViewerManager.SetSong` | Postfix（`CurtainBypassPatches.cs`，未绑定 `SetSong` 参数） | 禁用一直关闭残留的 `ACCESSING..` 幕布。`SetSong` 路径每秒限流一次，且若上次清理未发现残留幕布，则在下次场景切换信号（`Awake`·`OnSceneVisible`·`Leave`）前不再全场景查找（第 20 次） |
| `SectionController.Initialize` | Prefix（`CurtainBypassPatches.cs`，不限模式，仅绑定 `patternInfo`） | 跳过自制谱面（无分段缓存）的初始化 |

---

## 8. 初期分析后未采用的候选方案（参考）

- `PatternPlayer.SetMainTrackToPlay` / `PreviewSoundController` 加载器 / `SoundData..ctor`：补丁未触发或 IL2CPP 后端初始化失败 → 改用 `SoundData.FromHEAudioClip`。
- `PlayDirector.LoadGame`：被内联到 `LoadTargetPattern` 中未触发 → 改用 `IResourceLocator.Locate` 键替换。
- `InGameSettingHelper.IsAutoPlayMode` / `InputStateMachine.Interpret`：在调用处被内联 → 改用 `ExtraScheme.SetExtra` / `PatternPlayer.ProcessInputEvent`。
- `PatternPlayer.EvaluateVideo` / `UpdateFastSlow`：`BGAPlayer.SetClip` / `ProcessJudgeResult` 已足够，故未使用。
