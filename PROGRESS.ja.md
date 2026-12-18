[한국어](PROGRESS.md) · [English](PROGRESS.en.md) · [日本語](PROGRESS.ja.md) · [简体中文](PROGRESS.zh-CN.md)

> このドキュメントは韓国語版の翻訳です。

# PLATiNA LAB IL2CPP 解析および MOD 進捗状況

## 環境情報
- **ゲーム名:** PLATiNA LAB (Steam App ID: `3430470`, Build ID: `26909943`)
- **Unity バージョン:** 6000.3.28f1 (IL2CPP, metadata v39)
- **MOD ローダー:** MelonLoader 0.7.3 Open-Beta (Runtime: net6)

---

## 完了したマイルストーン
- **ステップ 1〜2（メタデータ・逆コンパイル）:** `dummy_dll` および `src_dummy`（`ilspycmd` 静的ソース）を確保済み。
- **ステップ 3〜4（フック解析・MOD 構築）:** `mod/PLATiNALAB.Mod.csproj` のビルドおよび `Mods\` 自動配備を構築済み。
- **カスタム譜面 & カスタム楽曲:** PPP JSON ストリーム置換、`hwa\` フォルダベースのカスタム楽曲注入、BMS → PPP 変換（単ノート／ロングノート／LNOBJ／ピッチノート）、カバー・音源（OGG/WAV）・BGA（MP4）の置換および長さ自動延長を実装済み。
- **プレイ補助 & オーバーレイ:** `SaveCustomKey\config.txt` 設定ホットリロード、オートプレイ、オールパーフェクト（カスタム楽曲専用）、判定バー、キービューアを実装済み。
- **オフライン独立実行モード（v1.4.0、オプトイン）:** `OfflineMode=1` のときのみ Steam・ログイン・サーバーをバイパスし、公式楽曲の所持判定はオンライン記録（`song_ownership.json`）を再現。未所持の有料楽曲はアンロックしない。
- **オフライン検証ハーネス:** `tools/interop-harness` によりインターオプ型、`[Guarded]` JIT（102件）、`[HarmonyPatch]`（72件）、`[PatchArgs]`（79メソッド）、`[Required]`（必須 11件 + オフライン必須 8件）、`[Layout]`（453件）、`[Body]`（599メソッド：フック本体 85件、catch 付き非 `[Guarded]` 105件、非 `[Guarded]` NoInlining 2件）、`[Diag]`（5件）、`[NativeField]`（2件）、`[Reflect]`（52呼び出し箇所）、`[GuardKey]`（IsDisabled 110・Fail 101・Guarded 95・報告専用 0）、`[Mark]`、`[ModHelpers]`、`[Fingerprint]`（SHA-512 含む）、`[Catalog]`（ベースパターンファイル名）、`[Scene]`（プロローグスキップ先シーン名）、`[SafePatch]`、`[Offline]`（オフライン専用パッチ 44件の先頭呼び出しゲート）、純粋ロジック回帰テストを自動検証中（第125次監査完了、v1.7.1）。

詳細な使い方は [README.ja.md](README.ja.md)、技術引き継ぎおよびルールは [AGENTS.md](AGENTS.md) を参照してください。
