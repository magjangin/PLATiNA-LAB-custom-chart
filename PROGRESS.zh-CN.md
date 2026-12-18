[한국어](PROGRESS.md) · [English](PROGRESS.en.md) · [日本語](PROGRESS.ja.md) · [简体中文](PROGRESS.zh-CN.md)

> 本文档为韩语原版的翻译。

# PLATiNA LAB IL2CPP 分析与模组进展

## 环境信息
- **游戏名:** PLATiNA LAB (Steam App ID: `3430470`, Build ID: `26909943`)
- **Unity 版本:** 6000.3.28f1 (IL2CPP, metadata v39)
- **模组加载器:** MelonLoader 0.7.3 Open-Beta (Runtime: net6)

---

## 已完成里程碑
- **第 1~2 阶段（元数据·反编译）:** 已获取 `dummy_dll` 及 `src_dummy`（`ilspycmd` 静态源码）。
- **第 3~4 阶段（Hook 分析与模组构建）:** 已完成 `mod/PLATiNALAB.Mod.csproj` 构建及向 `Mods\` 自动部署。
- **自制谱面 & 自制曲目:** 已实现 PPP JSON 流替换、基于 `hwa\` 文件夹的自制曲目注入、BMS → PPP 转换（单键 / 长条 / LNOBJ / 滑音音符），以及封面、音频（OGG/WAV）、BGA（MP4）替换与时长自动延长。
- **游玩辅助 & 悬浮窗:** 已实现 `SaveCustomKey\config.txt` 配置热重载、自动游玩、All Perfect（仅限自制曲目）、判定条及按键显示器。
- **离线独立运行模式（v1.4.0，可选启用）:** 仅在 `OfflineMode=1` 时绕过 Steam、登录与服务器，官方曲目拥有判定复现联机记录（`song_ownership.json`）。不会解锁未购买的付费曲目。
- **离线验证测试台（Harness）:** 通过 `tools/interop-harness` 自动验证互操作类型、`[Guarded]` JIT（102 项）、`[HarmonyPatch]`（72 项）、`[PatchArgs]`（79 个方法）、`[Required]`（必需 11 项 + 离线必需 8 项）、`[Layout]`（453 项）、`[Body]`（599 个方法：Hook 函数体 85 项、带 catch 的非 `[Guarded]` 105 项、非 `[Guarded]` NoInlining 2 项）、`[Diag]`（5 项）、`[NativeField]`（2 项）、`[Reflect]`（52 处调用点）、`[GuardKey]`（IsDisabled 110·Fail 101·Guarded 95·仅报告 0）、`[Mark]`、`[ModHelpers]`、`[Fingerprint]`（含 SHA-512）、`[Catalog]`（基础谱面文件名）、`[Scene]`（序章跳过目标场景名）、`[SafePatch]`、`[Offline]`（44 个仅限离线补丁的首条调用门控）及纯逻辑回归测试（已完成第 125 次审计，v1.7.1）。

详细用法请参阅 [README.zh-CN.md](README.zh-CN.md)，技术交接与规范请参阅 [AGENTS.md](AGENTS.md)。
