[한국어](PROGRESS.md) · [English](PROGRESS.en.md) · [日本語](PROGRESS.ja.md) · [简体中文](PROGRESS.zh-CN.md)

> This is a translation of the Korean document.

# PLATiNA LAB IL2CPP Analysis & Mod Progress

## Environment Information
- **Game:** PLATiNA LAB (Steam App ID: `3430470`, Build ID: `26909943`)
- **Unity Version:** 6000.3.28f1 (IL2CPP, metadata v39)
- **Mod Loader:** MelonLoader 0.7.3 Open-Beta (Runtime: net6)

---

## Completed Milestones
- **Steps 1–2 (Metadata & Decompilation):** Obtained `dummy_dll` and `src_dummy` (`ilspycmd` static sources).
- **Steps 3–4 (Hook Analysis & Mod Construction):** Built `mod/PLATiNALAB.Mod.csproj` with automatic deployment to `Mods\`.
- **Custom Charts & Custom Songs:** Implemented PPP JSON stream replacement, `hwa\` folder-based custom song injection, BMS -> PPP conversion (short notes / long notes / LNOBJ / pitch notes), and replacement + automatic duration extension for covers, audio (OGG/WAV), and BGA (MP4).
- **Play Assist & Overlay:** Implemented hot reload for `SaveCustomKey\config.txt`, autoplay, All Perfect (custom songs only), judgment bar, and key viewer.
- **Offline Standalone Mode (v1.4.0, opt-in):** Bypasses Steam, login, and server only when `OfflineMode=1`; official song ownership reproduces online records (`song_ownership.json`). Unowned paid songs remain locked.
- **Offline Verification Harness:** Automated verification via `tools/interop-harness` covering interop types, `[Guarded]` JIT (102), `[HarmonyPatch]` (72), `[PatchArgs]` (79 methods), `[Required]` (11 required + 8 offline required), `[Layout]` (453), `[Body]` (599 methods: 85 hook bodies, 105 non-`[Guarded]` with catch, 2 non-`[Guarded]` NoInlining), `[Diag]` (5), `[NativeField]` (2), `[Reflect]` (52 call sites), `[GuardKey]` (IsDisabled 110, Fail 101, Guarded 95, report-only 0), `[Mark]`, `[ModHelpers]`, `[Fingerprint]` (including SHA-512), `[Catalog]` (base pattern filename), `[Scene]` (prologue skip scene name), `[SafePatch]`, `[Offline]` (first-call gate on 44 offline-only patches), and pure-logic regression tests (125th audit completed, v1.7.1).

For detailed usage, see [README.en.md](README.en.md); for technical handover and rules, see [AGENTS.md](AGENTS.md).
