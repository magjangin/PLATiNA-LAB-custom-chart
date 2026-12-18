[한국어](../docs/update_resilience_audit.md) · [English](../docs-en/update_resilience_audit.md) · [日本語](update_resilience_audit.md) · [简体中文](../docs-zh-CN/update_resilience_audit.md)

> このドキュメントは韓国語版の翻訳です。

# アップデート耐性監査（2026-11-08）

基準: ゲーム Build `25981392`、MelonLoader 0.7.3。

根拠表記: **実測**（実行・逆コンパイルで確認）/ **判読**（コードを読んで判断）/ **一般動作**（ライブラリの既知の動作、今回は未再現）。
実際のゲームアップデートを経験したわけではない。修正後にゲーム内でカスタム楽曲をリザルト画面までプレイして正常経路を確認した（`[Health]` ログ、必須パッチ 10種 + Locate 3件、主要フック呼び出し正常）。フォールバック経路自体とオートプレイ安全装置は実行されていないため**インゲーム未確認**である。

## 核心原則: 同一メソッド内の `try` は欠落メンバーを捕捉できない

MOD DLL はコンパイル時点のインターオプを参照する。アップデートでメンバーが消えると、そのメンバーを**直接参照するメソッドは JIT 段階で失敗**し、メソッド本体は開始されない。

**実測:** 純粋 .NET 6.0.36 でコンストラクタ・メソッド・フィールドを削除したライブラリに差し替えて実行した。3ケースともメソッドの先頭行すら実行されず、呼び出し側の `try` でのみ捕捉された。

```
[ctor]   OUTER caught: MissingMethodException
[method] OUTER caught: MissingMethodException
[field]  OUTER caught: MissingFieldException
```

**ルール:** フォールバックを入れる際は、危険な直接参照を `[MethodImpl(NoInlining)]` の別メソッドへ切り出し、呼び出し側で `try` で囲む。

## 対応結果

| # | 問題 | 状態 |
|---|---|---|
| H1 | `BuildLocalRecord` の Reflection フォールバックに到達不能 | **修正。** `CreateRecordDirect`、`FillSnapshot` 分離 |
| H2 | `SetSongField`、`SetPatternField` の直接フィールド参照 | **修正。** `*Direct` 分離 |
| H1 と同一構造 | `CustomMedia.LoadImage`、`SetUrl` | **修正。** 標準経路と icall 経路をそれぞれ分離 |
| H3 | オートプレイ enum 定数固定、記録保護をゲーム側のみに依存 | **修正。** 名前で値を探し、適用後に `IsScorable()` が true または確認不可なら復元 |
| M3 | 必須パッチが欠落してもカスタム楽曲を注入 | **修正。** `ModHealth` が起動時に点検し、欠落なら注入中断 |
| M4 | 呼び出されないフックを検知できない | **修正。** カスタム楽曲ごとに Locate/Parse/Music/Video 呼び出しを記録しプレイシーン終了時に警告 |
| M5 | ゲームビルド確認なし | **修正。** 起動時に `appmanifest_3430470.acf` の buildid を基準と比較してログ出力 |
| L1 | `SafeSetFieldOrProperty` 戻り値を無視 | **修正。** 失敗時に警告 |
| L2 | コンストラクタ走査が最初の例外で中断、`(IntPtr)` コンストラクタを試行 | **修正。** 候補ごとに `try`、`(IntPtr)`・コピーコンストラクタ除外 |
| L3 | 探索失敗をキャッシュしない、キャッシュがスレッドセーフでない | **修正。** `ConcurrentDictionary` + null 結果キャッシュ |
| L4 | 機能しない `<>` 型フィルタ | **削除** |
| L6 | 空の `IsLock`/`IsNotOwned` Postfix、呼ばれない `SongListBuilder.Build` パッチ | **削除。** `Diag_*` はデバッグ用に維持 |

## 修正しなかったもの

- **M1 `[HarmonyPatch]` 引数型未指定:** ゲームにオーバーロードが追加されると `AmbiguousMatchException` でそのパッチのみ失敗する（実測: AccessTools）。しかし引数型を明示するとより頻度の高いシグネチャ変更でも失敗するため維持する。
- **M2 Prefix 引数名バインディング:** 名前が変わるとそのパッチクラスがパッチ適用時に失敗する（一般動作）。`__0` 位置引数に変えると明確な失敗が誤った引数を静かに受け取る問題に変わるため維持する。
- **L5 `WrapAction`:** 例外隔離用途にすぎずアップデート耐性とは無関係。動作はそのままにする。
- **判定 enum:** `JudgmentType` 等はコンパイル時定数として残る。オールパーフェクトはカスタム楽曲でのみ動作し残りは表示用のため影響は小さい。再ビルドすれば新しい値に揃う。

## うまくできている点

- **パッチクラス単位の隔離:** `MelonBase.HarmonyInit` がクラスごとに `try/catch` を張る。パッチ 1つが失敗しても残りは適用される（実測）。
- **自動生成名・アドレス非依存:** ランタイムコードに `Method_Private_...` 名や RVA がない。RVA はコメントのみにあり、アップデート後は無効になる。
- **データ自動探索:** ベース楽曲選択、有効難易度キー、`Locate` 実装のすべてを実行時に探索する。
- **値検証:** `JudgmentTimingMap` は範囲と順序を検査し、異常時はデフォルト値を使う。
- **安全なフェイルセーフ方向:** オールパーフェクトは `CustomSongs.Current != null` のときのみ有効になる。

## 第2次レビュー（2026-11-12）: ラムダ探索強化およびコードレビュー修正

インゲーム: 修正ビルドでゲームを起動し `[KeyRedirect]` Locate 3件パッチ、`[Health] 필수 패치 정상 (10종 + Locate 3건)` を確認した。選曲画面ロードで `__0` バインディング Prefix によりキー置換が実際に起きることを確認（`Cover/hwa_001.png` → `Cover/wits_biz.png`、`Music/Preview/hwa_001.fmod.ogg` → `Music/Preview/wits_biz.fmod.ogg`）。インゲームプレイ（譜面/BGM/BGA ロード）まではこのビルドで再実行していない。

### コンパイラ生成型／メソッド判別（`InteropNames`）

Il2CppInterop がリネームした名前を実測した。変更された型には `[ObfuscatedName("元のフルネーム")]` が付く。

| 元 | インターオプ |
|---|---|
| `<>c`, `<>c__114`1` | `__c`, `__c__114`1` |
| `<>c__DisplayClass102_0` | `__c__DisplayClass102_0` |
| `<Start>d__15` | `_Start_d__15` |
| `<<BuildItems>b__17_0>d`（async ラムダ） | `__BuildItems_b__17_0_d` |
| `<<Awake>g__PreloadLazyObjects\|14_0>d`（async ローカル関数） | `ValueTypeCompilerGeneratedNPrivateSealed…Unique`（名前を新規合成） |
| `<>f__AnonymousType0`2`, `<>O`, `<>z__…`, `<x>e__FixedBuffer` | `__f__AnonymousType0`2`, `__O`, `__z__…`, `_x_e__FixedBuffer` |
| ラムダ本体 `<get_AllLocations>b__8_0` | `_get_AllLocations_b__8_0`（メソッドには属性なし） |

判別順: 1) 元の名前（`ObfuscatedName`/`OriginalName` の最後のネスト名）に `<`、2) `[CompilerGenerated]`、3) 上表の名前パターン。外側の包含型まで遡る。属性型を直接参照せず名前で比較するため、インターオプが変わっても JIT 段階で失敗しない。

**実測検証（オフラインハーネス、実インターオプアセンブリ）:**
- インターオプアセンブリ 155個、元の名前に `<` がある型 2,553個 → **名前パターンのみで** 漏れ 0、誤検出 0（属性が消えても同じ結果）。
- `Unity.Addressables` のラムダ本体（`_b__`）メソッド 47個すべて判別。
- 初期パターンは async ラムダ・合成名・FixedBuffer 等 115個を見逃していた → パターン追加後 0。

### Locate 探索（`AddressableKeyRedirect`）

| # | 問題 | 状態 |
|---|---|---|
| R1 | ラムダ／クロージャ型を除外していない（前回監査 L4 で `<>` フィルタ削除後に代替なし） | **修正。** `InteropNames.IsCompilerGenerated(method)` |
| R2 | `IResourceLocator` を名前文字列のみで除外 → 書き換え中に抜けた際インターフェースプロキシが候補にヒット（オフラインテストで発見） | **修正。** インターオプは IL2CPP インターフェースを `Il2CppObjectBase` 直接継承クラスとして生成 → `Il2CppSystem.Object` 非継承または `NativeMethodInfoPtr_Locate_…_Abstract_…` フィールドで判別（`IsIl2CppInterfaceOrAbstract`） |
| R3 | 引数数（1〜4）のみ確認 | **修正。** 厳格条件 `bool Locate(Il2CppSystem.Object, Type, out …)`、0件なら緩和条件（第1引数 `Il2CppSystem.Object`）で再探索 |
| R4 | Prefix が引数名 `key` に縛られる | **修正。** 第1引数の型を探索段階で確認しているため `__0` で受け取る（静的パッチの M2 判断とは異なり、誤った引数を受ける危険がない） |
| R5 | アセンブリ名 `Unity.Addressables` 固定 | **修正。** 名前に `Addressables` を含むアセンブリすべて、`ReflectionTypeLoadException` が出ても読み込めた型で続行 |
| R6 | `Locate` が一部のみパッチされても分からない | **修正。** `ModHealth` が検証ビルド基準 3件未満なら警告 |
| R7 | 曲 ID を `Contains` で最初に一致したものを選択 → `hwa_1000` が `hwa_100` に置換され得る | **修正。** 最長 ID 優先（`CustomSongs.FindIdIn`） |

### その他のコードレビュー修正

| # | 問題 | 状態 |
|---|---|---|
| C1 | `EncodingHelper` が UTF-8 以外を無条件で GBK 扱い — ドキュメント（README/AGENTS）の Shift-JIS/CP949 検知と不一致、日本語 BMS タイトル文字化け | **修正。** 932/949/936/950 バイトパターンスコア比較。日・韓・簡体・繁体サンプル 7種で検知確認 |
| C2 | 譜面キャッシュが譜面ファイルの更新時刻のみ比較 → `music.ogg`/`video.mp4` を差し替えても旧長さ（`endPosition`）の譜面を使用 | **修正。** 譜面+音源+映像の更新時刻スタンプ、lock 追加 |
| C3 | カバースプライトが GC されると LRU に同一パスが重複登録 → 追い出し時に新スプライトまで破棄 | **修正** |
| C4 | 必須パッチ欠落で注入を無効化しても空の `custom` カテゴリは追加される | **修正** |
| C5 | BPM フォールバックが `*.bms` のみ検索（`.bme/.bml/.pms` 無視） | **修正。** `BmsConverter.FindFor` 使用 |
| C6 | `UpdateResilience` 探索コード重複、空文字名で例外、同名プロパティ複数時に `AmbiguousMatchException` | **修正。** `FindProperty`/`FindField` に統合 |
| C7 | 判定バーフォールバック GREAT ±85（実測 ±80）、無意味な恒等関数 `customPathWrite`、`CustomMedia` コメントの古いフック説明 | **整理** |

## 第3次（2026-11-14）: フック例外隔離、ボトルネック、ラムダ判別シグナル追加

インゲーム: 修正ビルドでゲームを2回起動しメインメニューまで確認した。`[HookGuard] 훅 바인딩 사전 점검 정상 (20개 메서드, 3ms)`、`[Health] 필수 패치 정상 (10종 + Locate 3건)`、カスタム楽曲注入、`[KeyRedirect] 네이티브 문자열 검사 자체 검증 32건 일치`。ユーザーが PC 使用中だったためゲーム入力は送っておらず、**選曲画面・プレイ・リザルト画面はこのビルドでは未確認**。

### アップデート耐性: フック本体が壊れると通常楽曲も壊れる（`HookGuard`）

**実測（文字列）:** Il2CppInterop の native→managed トランポリンはフックから上がった例外を捕捉し、`During invoking native->managed trampoline` としてログ出力して純正の代わりにデフォルト値を返す（`Il2CppInterop.HarmonySupport.dll` に `ReportException`、`BeginCatchBlock`）。
**判読:** 第1次監査の「同一メソッド内の `try` は欠落メンバーを捕捉できない」が Prefix 本体にもそのまま当てはまる。本体が消えたメンバーを直接参照するとその Prefix は JIT 段階で失敗し、高速パス（`if (カスタム曲でない) return`）があっても意味がない（メソッド全体がコンパイルされない）。すると `RequestGameStart`・`SendGameEnd`・`SoundData.FromHEAudioClip`・`CategoryCacheFactory.CreateAll` 等**すべての曲**が通るゲームメソッドがデフォルト値を返すことになる。

| # | フック | 直接参照していたもの | 修正 |
|---|---|---|---|
| U1 | `RequestGameStart` | `GameSessionResult`、`UniTask`/`SurfaceResult` 生成 | `StartLocal` へ分離。失敗時はカスタム楽曲のみ純正（サーバー拒否）へ流す |
| U2 | `RenewGameSession`、`SendGameEnd` | `UniTask`/`SurfaceResult` 生成、`request.Score` | `RenewLocal`/`Success`/`NetworkError`/`FinalScore` 分離。カスタム楽曲はいかなる失敗でもサーバー送信しない |
| U3 | `SoundData.FromHEAudioClip` | `audioClip.name` | `TryReplace` 分離（効果音含む全音源生成経路） |
| U4 | `BGAPlayer.SetClip` | `_videoPlayer` | `Apply` 分離 |
| U5 | `PatternPlayer.DetermineRunning` | `_isLastNoteProcessingTriggered`、`_patternData`、`CurrentTimeMicroseconds` | `TryHold`/`ClearFlag` 分離 |
| U6 | `ProcessJudgeResult`、`ProcessInputEvent` | `JudgeResult.*`、`LineMode` | `Handle`/`HandleInput` 分離 |
| U7 | `CategoryCacheFactory.CreateAll`、`UpdatePostProcessData` | `TagCategoryCache` 生成、`Key` | `AddCategory`/`LogCustom` 分離 |
| U8 | `SongInfo.IsLock` 等 5種 | `__instance.Id`、`EncryptedBool` 暗黙変換 | `CustomSongs.IsCustomSong`/`EncryptedFalse` に統合 |
| U9 | `InGameSettingManager.Save` | `Extra.SetExtra` | `SetExtraDirect` 分離 |
| U10 | `GetPatternFileName` | try なし（`IsCustom` 例外がそのまま上がる） | try + `Of` を `NoInlining` 化 |

`HookGuard.Fail`: バインディング失敗（`MissingMember`/`TypeLoad`/`BadImageFormat`）ならそのフックを無効化してゲーム純正のみ残し（毎呼び出し例外反復防止）、必須経路なら `ModHealth.DisableCustomSongs` でカスタム楽曲注入も無効化する。その他の例外はフックを維持し同一例外につき 1回のみ警告する。無効化されたフックはプレイ終了時に `[Health]` が再度通知する。

**事前点検（`HookGuard.Precheck`、`[Guarded]`）:** 分離したメソッドに `[Guarded("フック名", required)]` を付け、起動時に `RuntimeHelpers.PrepareMethod` で事前 JIT する。
**実測（純粋 .NET 6.0、メンバー削除ライブラリに差し替え）:** 存在しないメソッド・フィールド・プロパティを参照するメソッドは `PrepareMethod` で `MissingMethodException`/`MissingFieldException`、正常メソッドは通過。
→ アップデートで壊れたフックは初回呼び出し前に無効化され、必須経路ならカスタム楽曲が最初から注入されない。インゲーム正常ビルドで 20メソッド 3ms。

### ボトルネック

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| B1 | `AddressableKeyRedirect.Prefix` | ゲームの全 Addressables ロードごとにキーをマネージド文字列へ変換（割り当て） | IL2CPP 文字列 UTF-16 バッファから `hwa_` を直接検索（`il2cpp_string_chars`）。最初の 32件は従来方式と比較し不一致なら従来方式へ切替 — インゲーム 32件一致 |
| B2 | `CustomCharts.Process` | **通常楽曲でも**譜面 JSON 全体をマネージド配列へコピーし新しい MemoryStream でラップ | ダンプ無効 + カスタム譜面なしなら元ストリームをそのまま返す |
| B3 | `CustomSong.MusicPath/VideoPath/ThumbnailPath` | 呼び出しごとに候補ファイル最大 12個を `File.Exists`（カバー・音源フックで反復） | 5秒キャッシュ + 曲開始・プレビュー時に `RefreshMedia` |
| B4 | `ById`/`ByPatternIndex`/`ByKey` | 全曲のフックでリスト走査 | 辞書化（Scan で丸ごと差し替え） |
| B5 | `SongInfo` 判定フック 5種 | 注入前でも全曲の Id を IL2CPP 文字列から変換 | `Injected` 前は即座に純正へ |
| B6 | `DetermineRunning` | 毎フレーム + 入力スレッドで `PlayPattern` ラッパー生成 | `CustomSongs.Current == null` なら即座に純正へ |
| B7 | `ProcessJudgeResult` | 判定バー無効でも判定を溜めるだけで空にせず、オールパーフェクトが同一セッターを直接+リフレクションで 2回呼ぶ | 両方無効なら何も読まない、キュー上限 256、セッター失敗時のみリフレクション |
| B8 | `PlayOverlay` | 毎フレーム判定バー枠・範囲・中央線・キー枠位置・色・文字を再設定、`RemoveAll` ラムダ割り当て、判定文言文字列を毎フレーム生成 | 画面サイズ・設定変更時のみ再設定、判定文言は新規判定時のみ、キー枠は押下状態変化時のみ |
| B9 | `CustomCharts.Sanitize` | 1文字ごとに `Path.GetInvalidFileNameChars()` 新規配列 | 静的集合化 |
| B10 | `IsCustomId` | カルチャ依存 `StartsWith` | `Ordinal` |

### ラムダ（コンパイラ生成）判別: メンバー形状シグナル（`InteropNames`）

インターオプはコンパイラ生成フィールドを同名のプロパティとして公開する（実測頻度: `__N__N_N` 1,886、`__u__N` 1,174、`__1__state` 1,097、`__t__builder` 931、`__4__this` 884、`__9` 735…）。型命名規則（`ValueTypeCompilerGenerated…` 等の合成名）や `ObfuscatedName` 属性がアップデートで変わってもフィールド形状は C# コンパイラが決めるため第4のシグナルとして追加した。

**実測（`tools/interop-harness`、インターオプ 155アセンブリ 30,509型、正解 2,834個）:**

| シグナル | 漏れ | 誤検出 |
|---|---|---|
| 名前パターンのみ | 0 | 0 |
| メンバー形状のみ | 861（ステートマシン 1096/1141、ラムダキャッシュ 735/889、クロージャ 141/658 判別） | 0 |
| 名前パターン + メンバー形状（属性なし） | 0 | 0 |
| 全体 | 0 | 0 |

- 第2次監査の正解基準（`ObfuscatedName` の `<`）は、インターオプが名前を変えず `<` をそのまま残した `UnityEngine` モジュール型 281個を取りこぼしていた。正解に含め、`<` 検査を名前パターンシグナルへ移した。
- メソッド名パターンの数字末尾を複数許可（`_b__8_0_0` のようなインターオプオーバーロード接尾辞対策）。ラムダメソッド `Unity.Addressables` 47/47、`Il2CppPlatinaLab.Main` 653/653。
- メソッド判別結果もキャッシュ。
- Locate 厳格条件 3件はそのまま。

### リファクタリング監査

| 項目 | 状態 |
|---|---|
| `SongInfo` 判定フック 5種の同一条件コピペ | **修正。** `IsCustomSong` |
| 曲／譜面検索の線形探索 3種 | **修正。** 辞書化 |
| 通常曲フックの隔離方式がフックごとに異なっていた | **修正。** `HookGuard` に一本化 |
| `Diag_Exit` が診断ではなく退出状態整理を担当 | **修正。** `PlayDirector_Exit_Patch` へ改名 |
| `SetPatternDataToPlay` ログ「カスタム譜面注入待機地点」（旧計画） | **修正。** カスタム／通常曲のみ表示 |
| クリア演出保留ログがゲーム起動後の最初の1曲のみ | **修正。** 曲（`PatternPlayer`）ごと |
| `PlayOverlay.cs`（判定バー+キービューア約 600行）分割 | 保留。動作変化なく diff のみ膨らむため、次にどちらかを大きく直す際に分割するのが妥当 |
| `Diag_TrySave`/`Diag_APIServerError`/`Diag_IsScorable` | 維持。リザルト画面・オートプレイデバッグ用、呼び出し頻度低 |

## 第4次（2026-11-14）: 全ファイルリファクタリング、ボトルネック除去、アップデート耐性補強

検証: Release/Debug ビルド警告・エラー 0件、オフラインハーネス（`tools/interop-harness`）にてコンパイラ生成判別漏れ 0・誤検出 0、Locate 厳格条件 3件、`[Guarded]` 44メソッド事前 JIT 準備失敗 0件、`[HarmonyPatch]` 31ターゲット欠落・重複 0件。**インゲーム実機実行はこのビルドでは未確認。**

### アップデート耐性補強

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| R4-1 | `PlayOverlay.FindFont` | `LocalizeTMPFont` とフォールバック `TextMeshProUGUI` 探索が 1メソッドにあり前者変更時にフォールバック未到達 | `TryFindLocalizedFont`/`TryFindAnyTmpFont` を `[Guarded]` の別 `NoInlining` メソッドへ分離 |
| R4-2 | `OfflineSession.BuildLocalRecord` | `SectionRecords`、`EndGameResponse` 配列、`AccuracyV2Formula`/`MasteryV2Formula` が混在 | `EnsureSectionRecords`/`CreateEndGameResponse`/`SetEmptyResponseArrays`/`ComputeAccuracy`/`ComputeMastery` 分離 + `Mastery` リフレクションフォールバック |
| R4-3 | `CustomSongs.Inject`、`GetDataSet` | `Inject` 未表記、`ESDProduct`/`_difficultyTypeInfos`/`_songMetaData`/`_eyeCatchV1` 直接参照 | `Inject` に `[Guarded(..., required: true)]`、選択フィールドヘルパー分離、`GetDataSet` にリフレクション `CreateFallback` 追加 |
| R4-4 | `PlayAssist.ApplyAutoPlay`/`RestoreAutoPlay` | `InGameSettingManager.Instance.Extra` 直接参照 | `TryGetCurrentExtra`/`TrySetExtra` を `[Guarded("PlayAssist.AutoPlay")]` へ分離 |
| R4-5 | `CustomCharts.ProcessPlayer` | `KeyOf` が `PlayPattern`/`FilePath`/`GroupId` へ一括アクセス | `TryGetCustomKey`（required）と `ReadVanillaKey` 分離、`Parse` パッチへ `HookGuard` 適用 |
| R4-6 | `CustomMedia` | `HEAudioClip` 直接フィールド設定・icall 経路 `Precheck` 漏れ | `CreateAudioClip`/`SetClipDataDirect` 分離 + `SafeSetFieldOrProperty` フォールバック、`*Icall` に `[Guarded]` 追加 |
| R4-7 | `UpdateResilience` | `Type.GetField`/`GetProperty` が親クラスの `private` バッキングフィールドを拾えない、型不一致 | `BaseType` 階層走査および `Convert.ChangeType`/enum 変換追加 |
| R4-8 | `tools/interop-harness` | コンパイラ生成・Locate 以外に MOD DLL の `[Guarded]`/`[HarmonyPatch]` 検証なし | ビルド済み `PLATiNALAB.Mod.dll` 対象の `PrepareMethod` 44件および `[HarmonyPatch]` 31件のオフライン検証追加 |

### ボトルネック除去・リファクタリング

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| P4-1 | `DetermineRunning` パッチ | 正常実行時に `Postfix` と `Finalizer` の両方が `ClearFlag` を呼び IL2CPP 書き込み 2倍 | `Postfix` 削除、`Finalizer` のみで復元 |
| P4-2 | `PlayOverlay.Update` | 非プレイ画面でも毎フレーム `s_root == null` および `SetActive` IL2CPP 呼び出し | `s_rootActive`/`s_barActive`/`s_keyActive` キャッシュで非プレイフレーム IL2CPP 呼び出し 0件 |
| P4-3 | `CustomCharts.Process` | 通常曲で毎回 `PlayPattern`/`FilePath`/`GroupId` 参照、BMS 変換時に JSON 2回パース・シリアライズ | `!DumpEnabled && !HasCustomChartFiles()` 高速パス、`PrepareChart(JsonObject, ...)` オーバーロードで 1回シリアライズ |
| P4-4 | `CustomMedia` | Unity 6 `ReadOnlySpan` 欠落で `ImageConversion.LoadImage`/`VideoPlayer.url` ごとに例外発生、`s_clips` 上限/ホットリロードなし | 初回 `MissingMethodException` 後に標準 API スキップ、`HEAudioClip` LRU 上限（8個）およびファイル更新時刻ホットリロード |
| P4-5 | `MediaDuration`, `ModConfig`, `TextSanitizer`, `EncodingHelper` | 毎呼び出しバッファ割り当て、変更なし `config.txt` 再読込、正常文字列 Regex 呼び出し、大容量文字列 `Split` | 更新時刻キャッシュ、UTF-8 リテラル（`u8`）、`config.txt` タイムスタンプ比較、高速パス、`StreamReader` 行読込 |
| P4-6 | `BmsConverter`, `CustomSongs`, `InteropNames` | `Convert` 内 `OrderBy` 3回、`BmsPath` 毎ディレクトリ走査、難易度別名テーブル重複、`OriginalName` 優先評価 | `Parse` 末尾 1回ソート、`MediaSlot` 5秒キャッシュ共用化、難易度テーブル一元化、`NamePattern` 優先および `DerivesFromIl2CppObject` キャッシュ |

## 第5次（2026-11-15）: 全ファイル再監査、ホットパスボトルネック、正規化バグ

検証: Release/Debug ビルド警告・エラー 0件、オフラインハーネスで `[Guarded]` 45件事前 JIT 失敗 0件、`[HarmonyPatch]` 31ターゲット欠落・重複 0件、`TextSanitizer` 回帰 10件通過。**インゲーム実機実行はこのビルドでは未確認**（ネイティブフィールド直接読み取りはゲーム内でのみ検証される — 下の確認項目参照）。

### ボトルネック

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| P5-1 | `CustomSongs.IsCustomSong`（`SongInfo` 判定フック 5種） | 注入後に全曲の判定ごとに `SongInfo.Id` ゲッター = `il2cpp_runtime_invoke` + マネージド文字列生成。選曲画面では 曲数 × 判定数 回反復 | `NativeField` が `<Id>k__BackingField` オフセットを IL2CPP 元名で探索して文字列ポインタを直接読み取り、`NativeStrings.StartsWith` で接頭辞（`hwa_`）確認（割り当て 0） |
| P5-2 | `CustomSongs.Of(PatternInfo)`（`GetPatternFileName` Postfix・`SendGameEnd`） | 全譜面で `PatternIndex` ゲッター `runtime_invoke` | `<PatternIndex>k__BackingField` 直接読み取り |
| P5-3 | `DetermineRunning` フック | カスタム曲プレイ中の毎フレーム + 入力スレッドで `PlayPattern`（`runtime_invoke`）・`PatternIndex`・`_patternData`・`DurationMicroSec` 再照会 | `PatternPlayer` ポインタ別 `HoldState`（カスタム有無・保留解除時刻）キャッシュ。`RequestGameStart` ごとにクリア。譜面/チャート未準備ならキャッシュしない |
| P5-4 | `CustomSongs.Inject` | `BuildNameBanners`・`CreateAll` ごとに全譜面を `PatternIndex` ゲッターで走査して注入有無確認 | 同一リストポインタ・個数なら即時返却（リスト変化時は従来確認へ） |
| P5-5 | `PlayOverlay` | 判定ティックごとに `Place` が `Screen.height`（IL2CPP）呼び出し、位置不変でも毎フレーム再配置 | 画面サイズはフレームあたり 1回、ティック位置は記録追加・期限切れ・配置変更時のみ、毎フレームは色（透明度）のみ |
| P5-6 | `CustomCharts.ReadAll` | `Il2CppStructArray<byte>` を LINQ `ToArray` でコピー → 要素ごとに仮想インデクサ | `AsSpan().ToArray()`（ネイティブバッファ一括コピー） |

`NativeField` 安全装置: フィールド未検出またはオフセットがオブジェクトヘッダ内・4096超なら無効化しゲッター経路へ戻る。最初の 32件はゲッター結果と比較 — `Id` は接頭辞判定ではなく**文字列全体**を比較する（通常曲はすべて false のため接頭辞比較だけでは誤オフセットを捕捉できない）。不一致なら `[Native] ... 관리 경로로 전환` 警告後にゲッターのみ使用。Locate フックのネイティブ文字列検査も同じ `NativeStrings` を使用。

### 正確性

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| B5-1 | `TextSanitizer` 一般アポストロフィ正規表現 | `\s*'\s*` のため引用符を短縮形と誤認: `Rock 'n' Roll` → `Rock'n' Roll`、`said 'hello'` → `said'hello'` | 両側とも空白の場合（`o ' clock`）のみ詰める |
| B5-2 | `TextSanitizer` 短縮形正規表現 | `the 'S' rank` → `the'S' rank` | 接尾辞の後に引用符が続く場合は除外（`(?!')`） |
| B5-3 | `ModConfig.Load` | ファイルから削除した行は以前読んだ値がゲーム終了まで残存（例: `AutoPlay=1` 行を消しても有効のまま） | 再読込時にデフォルト値へ初期化してから適用 |

### 確認項目（インゲーム）

- `Latest.log` に `[Native] SongInfo.Id 직접 읽기 자체 검증 32건 일치`、`[Native] PatternInfo.PatternIndex 직접 읽기 자체 검증 32건 일치`。`관리 경로로 전환` 警告があれば機能は維持されるが最適化は無効化されている。
- 選曲画面で `custom` カテゴリ曲が表示されロック／未所持にならないか、通常曲のロック表示がそのままか。
- カスタム曲クリア演出が曲終端で出るか（`클리어 연출 보류` ログ 1回）、リトライ時も同様か。

## 第6次（2026-11-16）: ファイル指紋、初期化隔離、必須パッチ名オフライン照合

検証: Release ビルド警告・エラー 0件、ハーネス `[Guarded]` 45件・`[HarmonyPatch]` 31件・新規 `[Required]` 10件失敗 0件。**インゲーム実機実行はこのビルドでは未確認**（`Latest.log` は 2026-11-14 ビルド記録）。

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U6-1 | `ModHealth.LogGameAssemblyFingerprint` | アップデート検知が Steam マニフェストの `buildid` 1点のみ。本プロジェクトは `.acf` パッチ遮断・DepotDownloader コピーを使うためマニフェストが実ファイルと食い違うか欠落してアップデートを見逃す恐れ | `GameAssembly.dll` 実サイズを検証基準（`TestedGameAssemblySize` = 96,829,440 バイト）と比較してログ出力。異なればマニフェストと無関係に警告（`[Health] GameAssembly.dll ...`） |
| U6-2 | `Core.OnInitializeMelon` | 初期化 4段階（設定・譜面・曲スキャン・Locate パッチ）が 1メソッドに直列で前段例外が後段を阻害（例: 曲フォルダスキャン失敗 → Locate パッチ未適用） | `Step()` で段階別隔離し、失敗段階のみ `[Init] ... 실패` ログ。`OnLateInitializeMelon` の `ModHealth.CheckOnStart` も例外が MOD ロードを妨げないようラップ |
| U6-3 | `tools/interop-harness` | `ModHealth.s_requiredPatches` 名は文字列のため誤記・リファクタリングで `[HarmonyPatch]` 対象とズレてもコンパイルエラーにならず、ゲーム内で常に「必須パッチ欠落」としてカスタム曲が無効化 | ハーネスが `[HarmonyPatch]` から `宣言型.メソッド`（getter は `get_`）キーを収集し必須パッチ 10種と照合（`[Required]`）。不一致ならハーネスが失敗コードを返す |

### 確認項目（インゲーム）

- `Latest.log` に `[Health] GameAssembly.dll 96,829,440바이트 (검증된 파일)` が 1行。ゲームアップデート後は `검증 기준 ...와 다릅니다` 警告が `buildid` 警告と別に出る。
- `[Init] ... 실패` 行がないか（あれば該当段階のみ無効）。

## 第7次（2026-11-18）: クラスロード単位依存性、ゲーム `record` 演算子、ルールの機械検査

検証: Release/Debug ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 51件・`[HarmonyPatch]` 31件・`[Required]` 10件失敗 0、新規 `[Layout]` 258フィールド・`[Body]` 386メソッド・`[BmsFind]` 8件失敗 0。新規検査 3種は**修正前コードでそれぞれ 8・12・2件を検出した後に**修正して 0 にした。**インゲーム実機実行はこのビルドでは未確認**（ゲームファイルは据え置き: buildid 25981392、`GameAssembly.dll` 96,829,440 バイト）。

### 新原則: メソッドではなくクラス単位で壊れるケース

これまでのルール（`[Guarded]` 隔離）は**メソッド** JIT 失敗のみを扱っていた。純粋 .NET 6.0.36 でライブラリ型を削除後に差し替えて実測した（`scratchpad` 実験、結果のみ記録）:

| MOD クラスの静的フィールド | 型が消えた後そのクラスの別静的フィールド（bool）を読むと |
|---|---|
| ゲーム enum（`static L.Mode s_mode;`、初期値有無不問） | `TypeLoadException` — 毎回 |
| ゲーム enum を含む MOD struct の `Nullable`（`static Tick? s_last;`） | `TypeLoadException` |
| ゲーム enum 配列初期化（`static readonly L.Mode[] a = {…}`） | `TypeInitializationException` → 以後永久に使用不能 |
| ゲーム参照型をジェネリック引数で初期化（`static readonly List<L.Ref> s = new()`） | `TypeInitializationException` |
| ゲーム参照型フィールド（`static L.Ref s_ref;`）、未初期化 `List<L.Ref>` | 正常 |
| ゲーム参照型フィールドを持つ MOD クラスをジェネリック引数に（`Dictionary<string, Entry>`）、`new Entry()` | 正常 |

つまり**ゲーム値型をフィールドとして抱える MOD クラスはその型が変わると丸ごと使えなくなる。**そのクラスの無害なフラグ（`PlayOverlay.InPlay`、`PlayAssist.AllPerfectActive`）を通常曲フックが読んでいると、フック本体は無事でも例外が出てトランポリンが純正の代わりにデフォルト値を返す（第3次 `HookGuard` 説明） — `ProcessJudgeResult`（全曲・全ノート）がその事例だった。

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U7-1 | `PlayAssist.s_savedExtra`, `s_autoPlayValue` | `InGameSettingType.Extra` 静的フィールド。判定フック 2種（`ProcessJudgeResult`・`ProcessTickResult`）が `AllPerfectActive` 経由でこのクラスに触れる | `int` 保存。変換は `[Guarded]` `TrySetExtraRaw`・`SetExtraDirect` 内のみ。`Save` フック本体・`RestoreAutoPlay` からゲーム enum 参照を除去 |
| U7-2 | `PlayOverlay.HitTick.Judgment`, `s_last`, `s_pending`, `s_history`, `Judgments`, `s_mode` | `JudgmentType`・`LineModeType`。`InPlay` を判定フック・`Core.OnUpdate`（毎フレーム）が読む | `int` 保存。`JudgeColor`/`JudgeName` は `(int)JudgmentType.X` 定数比較（コンパイル時数値、型ロードなし）。マップ照会は `[Guarded] LoadRanges` 内で変換 |

### ゲーム `record` の `==` / `!=`

`SongInfo`・`PatternInfo`・`PlayResult`・`FreeModePlayRecordV2` 等はゲーム側 C# record のためインターオプが `op_Equality` を生成し、その本体は `il2cpp_runtime_invoke` である（`src_dummy` `SongInfo.cs` 確認）。そのため `song == null` が **IL2CPP 往復**となり、演算子が変わるとそのメソッドが JIT で失敗する。

| # | 箇所 | 影響 | 修正 |
|---|---|---|---|
| P7-1 | `CustomSongs.IsCustomSong`（`song == null`） | 注入後に全曲の `IsLock`/`IsAvailable`/`IsNotOwned`/`IsHiddenFromDefaultList`/`IsNewSongMarkTarget` ごとに 1回 — 第5次でゲッター呼び出しを削ったまさにその経路に残っていた `runtime_invoke` | `is null` |
| P7-2 | `CustomSongs.Of`（`info == null`）、`GetPatternFileName` Postfix（`__instance == null`） | 全譜面のファイル名照会ごとに 1〜2回 | `is null` |
| P7-3 | `ReadVanillaKey`、`Inject`、`IsPreferredBaseSongDirect`、`CreateState`、`SendGameEnd` Prefix・`BuildLocalRecord` | 曲／プレイあたり数回（性能より依存性問題） | `is null` / `is not null` |

`?.`・`??` は参照検査へコンパイルされるため対象外。Unity `Object` の `==`（破棄済みオブジェクト判定）は意図された動作でありエンジン型のため検査対象外。

### 「同一メソッド内の try」が残っていた箇所

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U7-3 | `CustomSongs.ReadValidDifficulties` | `_difficultyTypeInfos` 直接参照と `try` が同一メソッド → フィールド消失時にデフォルト難易度フォールバックへ到達できず `Inject` 全体（= カスタム曲注入）失敗。第4次文書の「隔離 + フォールバック」は実際には機能していなかった | `ReadDifficultyKeysDirect` へ分離 |
| U7-4 | `CustomSongs.RegisterSongMeta` | 同構造。`[Guarded]` で事前点検はしたが `Inject` が囲まず実行時は注入全体失敗 | `RegisterSongMetaDirect` へ分離、失敗時は警告して続行 |
| U7-5 | `CustomSongs.IsPreferredBaseSong` | 同構造（`ESDProduct` 等が消えると注入全体失敗） | `IsPreferredBaseSongDirect` へ分離、失敗時は優先条件のみ放棄 |
| U7-6 | `GetDataSet` フォールバック `CreateFallback`・`TextResource`、`ForcePerfect` | catch があるのにゲーム型を直接使用 | 報告用名で `[Guarded]`（起動時事前 JIT 点検） |

### ルールの機械検査（`tools/interop-harness`）

人間が読んで守っていたルールをハーネスが MOD DLL を読んで確認する。ゲームアセンブリ = インターオプフォルダのアセンブリから `UnityEngine*`・`Unity.*`・`Il2Cppmscorlib`・`Il2CppSystem*`・`Il2CppMono*` を除いたもの（エンジン・BCL は Unity バージョンが同じなら変わらない）。

- **`[Layout]`**: すべての MOD 型のフィールド（静的・インスタンス）がゲーム値型（Nullable・値タプル・MOD struct 内含む）であるか、ゲーム型をジェネリック引数・配列要素に使うと失敗。
- **`[Body]`**（IL 読み取り、`Module.ResolveMember`）: ① 全メソッドにおけるゲーム型の `op_Equality`/`op_Inequality` 呼び出し ② フック入口（Prefix/Postfix/Finalizer）によるゲーム型・メンバーの直接参照（自シグネチャに既にある型の box/stobj 等の型トークンは除外 — その型がなければパッチが先に失敗する） ③ catch を持つ非 `[Guarded]` メソッドによるゲームメンバー直接参照。enum 定数は IL に数値として入るため引っ掛からない（= 実際の型ロードもなし）。
- **`[BmsFind]`**: 下の B7-1 回帰。

### 正確性

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| B7-1 | `BmsConverter.FindFor` | 難易度別名をファイル名部分文字列で探索し `over` の `ex` が `next_hard.bms` に、`plus` の `sp` が `space.bms` にヒット。ファイル順が別名順に優先され `a_ez.bms` が `b_easy.bms` より先に選択された | 英語別名は単語（英字塊）単位、韓国語・中国語は部分文字列。完全一致名 → 正規化名 → 別名順 |
| B7-2 | `ModConfig.Load` | デフォルト値へ初期化した**後に**ファイルを読むため、エディタ保存中に読み込み失敗するとログは「以前の値維持」なのに実際はデフォルト値（例: `AutoPlay` オフ） | 最後まで読んだ後に初期化・適用 |
| B7-3 | `CustomSongs.Scan` | 1曲フォルダの読み込み例外がスキャン全体を失敗させカスタム曲が 1曲も出なくなる | フォルダごとに `try`。番号（曲 ID・譜面番号）はフォルダ順のまま維持し失敗した番号のみ空ける（詰めると他曲の ID が変わる） |

### 確認項目（インゲーム）

- `[HookGuard] 훅 바인딩 사전 점검 정상 (51개 메서드, …)`。
- 選曲画面 `custom` カテゴリ曲表示・ロックなし、通常曲ロック表示そのまま（P7-1・P7-2 経路）。
- カスタム曲プレイ: 判定バー・キービューア色と文字（`PERFECT HIGH` 等）、オールパーフェクト、オートプレイ オン/オフ ログ（`[AutoPlay] 끔 → Extra=Off` のように名前で出るか）、リザルト画面。

## 第8次（2026-11-19）: 全数リファクタリング、ボトルネック除去、アップデート耐性補強

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 50件・`[HarmonyPatch]` 26件・`[Required]` 10件・`[Layout]` 268件・`[Body]` 382メソッド・`[BmsFind]` 8件・`[PureLogic]` 失敗 0件。**インゲーム実機実行はこのビルドでは未確認。**

### アップデート耐性・正確性

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U8-1 | `PlayAssist.ApplyAutoPlay` | 本文で `InGameSettingType.Extra` を直接参照しアップデート時のバインディング失敗が `HookGuard` に報告されず毎曲反復する恐れ | `TryEnableAutoPlayDirect`（`[Guarded]`）へ統合隔離し `HookGuard.Fail` で報告 |
| U8-2 | `OfflineSession.EnsureSectionRecords` | `GameEndResult` null 比較に `!=` / `==` 使用 | 将来の `record` 化に備え `is not null` / `is null` へ統一 |
| B8-1 | `CustomMedia.GetClip` / `GetCover` | `s_clips`/`s_covers` は `OrdinalIgnoreCase` なのに `LinkedList<string>.Remove(path)` が `Ordinal` のため大文字小文字不一致時に LRU 孤立ノード残留、`s_failedCovers` 上限なし | `LinkedListNode<string>` をエントリに保持し O(1) 削除／更新、`MaxFailedCovers = 128` 上限追加 |
| B8-2 | `CustomSongs.Scan` / `Load` | `song_ids.json` 手動編集等で重複番号があると `PatternIndex` 衝突の可能性、`lanes` 重複行蓄積 | `usedNumbers` 集合で重複防御、`lanes` 再設定時に `Clear()` |
| B8-3 | `BmsConverter.Convert` | `#BPMxx` またはチャンネル `03` の 0 以下異常 BPM が `bpms` に入りゼロ除算の危険、`Ticks` 過剰ループ防御なし | `bpm > 0` のみ反映、`end <= start` および `MaxTicksPerNote = 65536` 防御（`PureLogicTests` 回帰追加） |

### ボトルネック・割り当て除去

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| P8-1 | `CustomMedia.GetClip` / `GetCover` | LRU `TouchLru`/`Remove` が毎回 `LinkedList` 線形探索 | エントリ `Node` 保持で O(1) |
| P8-2 | `CustomSongs.FindIdIn` | `hwa_` キーごとに `All` 全体走査 | `Scan()` 時に ID 長降順配列（`s_songsByIdLengthDesc`）生成し最初の一致で即時返却 |
| P8-3 | `CustomCharts.HasCustomChartFiles` | 通常曲プレイごとに `Directory.EnumerateFiles(CustomDir, "*.json").Any()` ディスク列挙 | 5秒 TTL キャッシュ（`Environment.TickCount64`） |
| P8-4 | `BmsConverter.Convert` | `OrderBy().ThenBy()` LINQ 割り当ておよび `Objects.Any`/`notes.Count` 3回追加走査 | in-place `notes.Sort` および変換ループ内直接集計 |
| P8-5 | `PlayOverlay.LoadRanges` / `ModConfig.ColorOf` | 単発／色検査に LINQ（`All`/`Zip`/`Skip`/`Take`/`Any`）割り当て | 単純 `for` ループへ置換 |

## 第9次（2026-11-19）: フォールバック到達性・隔離漏れ解消、スレッドセーフ性補強、ハーネス `[Body]` ルール拡張

検証: Release/Debug ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 54件・`[HarmonyPatch]` 26件・`[Required]` 10件・`[Layout]` 271件・`[Body]` 382メソッド（非 `[Guarded]` NoInlining 2件）・`[BmsFind]` 8件・`[TextSanitizer]` 10件・`[PureLogic]` 失敗 0件、`NETSDK1138` 警告 0件。**インゲーム実機実行はこのビルドでは未確認。**

### アップデート耐性・隔離

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U9-1 | `SongCategoryResourceCollection_GetDataSet_Patch.Create` | `[Guarded]` 名が `Postfix` の `Hook` と同じため、`Create` 事前 JIT 失敗時に `GetDataSet` フック全体が止まり `CreateFallback` 到達不能 | `Create` の `[Guarded]` 名を `SongCategoryResourceCollection.CreateDirect` に分離し `CreateOrFallback` で該当キーのみ検査してフォールバック維持。`SetTextRenderTypeDirect` にも `[Guarded]` 追加 |
| U9-2 | `OfflineSession`（`FinalScore`、`ReadMasteryRawDirect`、`RenewGameSession`） | `[NoInlining]` ゲームメンバーヘルパー 2件に `[Guarded]` 漏れ、`RenewGameSession` で `HookGuard.IsDisabled` 未確認 | `[Guarded]` 2件追加および `RenewGameSession` に `IsDisabled` ガード追加 |
| U9-3 | `SongInfo_IsLock_Patch`、`SongInfo_IsNewSongMarkTarget_Patch`、`AddressableKeyRedirect.Prefix` | `HookGuard.Fail` で無効化記録はするが入口で `HookGuard.IsDisabled` を確認せずバインディング失敗時に毎呼び出し例外反復の恐れ | 3フックとも入口に `HookGuard.IsDisabled` ガード追加 |
| U9-4 | `PlayAssist.ForcePerfect` / `SetPerfectDirect` | `SetPerfectDirect` に `[Guarded]` 漏れ、バインディング失敗時にノートごとに例外後リフレクションフォールバック反復 | `SetPerfectDirect` に報告用 `[Guarded("PlayAssist.SetPerfectDirect")]` 追加、失敗時は該当経路のみ無効化し以後のノートは例外なく即座にリフレクションフォールバック |
| U9-5 | `DiagnosticPatches.Apply` | ゲーム型 5種を `typeof(...)` で 1メソッドに直接参照し 1型変わっただけで残りの診断パッチまで JIT 失敗 | `AccessTools.TypeByName` 文字列検索で個別隔離、`LogUpdatePostProcess` null 比較を `is null` へ統一 |
| U9-6 | `UpdateResilience.TryCast<T>` | `SafeSetFieldOrProperty` は `Nullable`/`Enum` 変換対応だが `SafeGetFieldOrProperty` は未対応 | `Nullable.GetUnderlyingType` および `Enum` 変換を対称対応、未使用 `using` 削除 |
| U9-7 | `tools/interop-harness` | `[NoInlining]` 隔離ヘルパーへの `[Guarded]` 付け忘れを機械検査が拾えず、`InteropHarness.csproj` が `NETSDK1138` 警告出力 | `[Body]` ルール ④（非 `[Guarded]` `NoInlining` メソッドのゲームメンバー直接参照禁止）追加、`NormalizeDifficulty`・破損メディアファイル回帰テスト追加、`CheckEolTargetFramework=false` 設定 |

### スレッドセーフ性・防御

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| Q9-1 | `CustomSongs`（`Current`、`s_baseFileName`、`s_baseSongId`）、`CustomMedia.PreviewSong` | メイン・入力（HFTask）・オーディオ・Addressables スレッドが共有する静的フィールドに `volatile` 漏れ | `volatile` 指定 |
| Q9-2 | `CustomSongs.ExtendToMediaLength` | カスタム JSON に `initialBpm <= 0` が入ると不正な `endPosition` 計算の可能性 | `bpm <= 0` ならデフォルト `120` 使用 |
| Q9-3 | `CustomMedia.GetCover` | 第2 lock 区間に `MaxCoverCache` 上限再検査がなく同時ロード時に上限超過の恐れ | 第2 lock 挿入直前に `MaxCoverCache` 追い出しループ追加 |
| Q9-4 | `CustomSongs.cs`, `CustomSongPatches.cs` | リファクタリング後に残った未使用 `using` | 整理 |

### 確認項目（インゲーム）

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)`。
- 選曲画面 `custom` カテゴリ表示・ロックなし、通常曲ロック表示そのまま。
- カスタム曲プレイ: 判定バー・キービューア、オールパーフェクト、オートプレイ オン/オフ、リザルト画面。

## 第10次（2026-11-19）: 修正記録監査、フォールバック短絡・リファクタリングおよびハーネス `[Diag]`・`[NativeField]` 検証追加

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 54件・`[HarmonyPatch]` 26件・`[Required]` 10件・`[Layout]` 277件・`[Body]` 384メソッド（非 `[Guarded]` NoInlining 2件）・新規 `[Diag]` 5件・新規 `[NativeField]` 2件・`[BmsFind]` 8件・`[TextSanitizer]` 10件・`[PureLogic]` 失敗 0件。**インゲーム実機実行はこのビルドでは未確認。**

### 修正記録監査（第1〜9次履歴・`HookGuard` キー全数照合）

- `mod/*.cs` 全体の `[Guarded]`・`HookGuard.IsDisabled`・`HookGuard.Fail` キーを全数照合し、第1〜9次監査記録と現行コード・`AGENTS.md`・`docs/hooks.md` の整合性を確認した。
- 結果: 下の U10-1〜U10-3 の「事前点検で無効化された `[Guarded]` キーを呼び出し側が短絡していなかった箇所」5か所と、文字列／ネイティブオフセットターゲットのオフライン検証空白（U10-4）を発見して修正した。

### アップデート耐性・リファクタリング

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U10-1 | `PlayAssist.ApplyAutoPlay` / `ReadIsScorable` | `InGameSettingHelper.IsScorable` が事前点検で失敗しても `ApplyAutoPlay` が `AutoPlayHook` のみ確認し `Extra.AutoPlay` を先に有効化してから例外で戻す流れ | `ApplyAutoPlay` 入口で `HookGuard.IsDisabled(IsScorableHook)` も併せて確認し記録保護安全装置が壊れていれば最初から有効化しない |
| U10-2 | `CustomMedia.SetClipData` | `SetClipDataDirect` が `[Guarded]` なのに失敗時 `HookGuard.IsDisabled`/`Fail` で短絡せずアップデート後に毎クリップ例外後リフレクションフォールバック反復 | `SetClipDataDirectHook` 定数で短絡・報告 |
| U10-3 | `CustomSongs`（`PopulateSongMeta`、`SetSongField`、`SetPatternField`） | `*Direct` ヘルパー 3種が `[Guarded]` なのに呼び出し側が `HookGuard.IsDisabled`/`Fail` で短絡せず曲／譜面数だけ例外反復の恐れ | 3種とも `HookGuard.IsDisabled`/`Fail` で短絡し初回失敗（または事前点検）以降すぐリフレクション／スキップ処理 |
| U10-4 | `DiagnosticPatches.cs`, `tools/interop-harness` | `DiagnosticPatches` が文字列（`TypeByName`）へ移行したことでオフラインハーネス検証対象から外れ、`NativeField` バッキングフィールド 2種もオフライン検証がなかった | `DiagnosticPatches.s_targets` テーブル化（リファクタリング）+ ハーネスに `[Diag]`（5種）・`[NativeField]`（2種）検証追加 |
| R10-1 | `CustomMedia.GetCover`, `CustomSongs.MakeFirstNoteChart` | `GetCover` の LRU 追い出しループが第1/第2 lock に重複、`MakeFirstNoteChart` が `notes` 欠落／異常 JSON で NRE の恐れ | `EvictCoversIfFull()` 抽出、`MakeFirstNoteChart` null/型防御補強 |

## 第11次（2026-11-19）: リフレクションフォールバック復活、ハーネス `[Reflect]`・`[GuardKey]` 追加

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 54件・`[HarmonyPatch]` 26件・`[Required]` 10件・`[Layout]` 277件・`[Body]` 388メソッド・`[Diag]` 5件・`[NativeField]` 2件・`[BmsFind]` 8件・`[TextSanitizer]` 10件・`[PureLogic]` 失敗 0件、新規 `[Reflect]` 呼び出し箇所 35件（名前伝達ラッパー 3件）・新規 `[GuardKey]` `IsDisabled` 呼び出し 42件・`Fail` キー 39種・`[Guarded]` キー 49種失敗 0。**インゲーム実機実行はこのビルドでは未確認。**

### 発見: リフレクションフォールバック層がインターオプ型で一度も動作していなかった

`UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty` は「プロパティ → バッキングフィールド（`_X_k__BackingField` 等）」順で探索していたが、バッキング段階が `Type.GetField` のみ使っていた。Il2CppInterop は IL2CPP フィールドをマネージドフィールドではなく**同名プロパティ**として公開する（マネージドフィールドは `NativeFieldInfoPtr_*` 静的ポインタのみ）。そのため getter のみの `SongInfo.Id` や小文字フィールド（`HEAudioClip._bytes`）などの場合フォールバックは常に `false` だった。

新規 `[Reflect]` 検査を修正前ロジックで回した実測: 35呼び出し箇所のうち固有名称 17個（読み書き 20件）失敗 — `HEAudioClip.bytes/audioFormat`、`SongCategoryResourceDataSet.categoryKey/displayedName/carouselBackground/detailFocusBackground/categoryColor`、`CategoryResource.resourceRenderType`、`SongInfo.Id/SonglistCategorizationTags/LockTypeString`、`PatternInfo.GroupId/PatternIndex/Level/PreciseLevel/Patterner/Difficulty`。直接経路（`*Direct`）が正常な現行ビルドでは表面化しなかったが、アップデートで直接経路が壊れた瞬間「フォールバックが支える」という第1〜10次の前提が偽だった。

### アップデート耐性・正確性

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U11-1 | `UpdateResilience` | バッキングフォールバックがフィールドのみ探索 → インターオプ型で無効（上記実測） | 候補名を継承階層まで**フィールド → プロパティ**順で探索（`FindBacking`、読み書き可否含むキャッシュ）、共通 `TrySet`/`TryGet` 抽出、インスタンスなしで同じ探索を行う `CanResolve(Type, name, write)` 追加 |
| U11-2 | `SongCategoryResourceCollection_GetDataSet_Patch.CreateFallback` | ドナーセットのコピーが文字列配列走査のため名前をオフライン検証不能 | `CopyMember(donor, target, name)` ラッパーで呼び出し箇所ごとに定数渡し |
| U11-3 | `CustomSongs`（`IsPreferredBaseSong`・`ReadValidDifficulties`・`RegisterSongMeta`） | `HookGuard.Fail` で無効化するだけで `IsDisabled` で短絡しない。`IsPreferredBaseSong` は譜面数（数百）だけ呼ばれアップデート後の注入のたびにその回数だけ例外反復 | キーを `const` にまとめ 3か所とも入口で `IsDisabled` 短絡 |
| U11-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | `IsCustom` バインディング失敗で無効化された後も全曲リザルト送信ごとに `IsCustom` 再試行・例外 | 無効化後は `CustomSongs.Current != null`（既存の catch フォールバックと同判定）のみ使用 |

### ハーネス新規検査（`tools/interop-harness/ReflectCheck.cs`）

- **`[Reflect]`**: MOD IL をスタックシミュレーション（線形スキャン + 分岐先スナップショット）して `SafeSet`/`SafeGet` 呼び出し箇所ごとに（対象引数の静的型, 名前定数）を抽出し、MOD 自身の `UpdateResilience.CanResolve` をリフレクションで呼んでインターオプ型で見つかるか確認する。自引数をそのまま渡すメソッドは「名前伝達ラッパー」として認識（不動点反復）しその呼び出し箇所を検査する。名前が定数でないか対象静的型がインターオプ型でなければ失敗。自己検証: `SongInfo.Id` 書き込み = true、存在しない名前 = false でなければ失敗（`CanResolve` 退行防止）。
- **`[GuardKey]`**: 第10次の手作業キー照合を機械化。① `IsDisabled(キー)` のキーが `[Guarded]` 名でも `Fail` キーでもなければ失敗（短絡が絶対有効にならない）、② `Fail(キー)` で無効化するキーを `IsDisabled` で短絡する箇所がなければ失敗（第9・10次 U9-3・U10-2・U10-3 類型 — 今回 U11-3・U11-4 4件発見）、③ キーが文字列定数でなければ失敗（キーを引数で受ける共通ヘルパー除外）。
- 限界: スタックシミュレーションは C# コンパイラ出力（前方分岐・三項・`??`）に合わせた近似。`calli` や後方分岐内で引数を作る場合は静的型を見失うことがあり、その際は「静的型不明」失敗として表面化する（通過で隠さない）。

### 確認項目（インゲーム）

- `[HookGuard] 훅 바인딩 사전 점검 정상 (54개 메서드, …)` — 今回の修正は直接経路が正常ならフォールバックを通らないため既存動作と同じはず。
- カスタム曲注入・選曲・プレイ・リザルト画面に回帰なし。

## 第12次（2026-11-20）: メディア長誤判別、データファイル破損耐性、ハーネス `[Mark]`・`[Fingerprint]` 追加

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 54件・`[HarmonyPatch]` 26件・`[Required]` 10件・`[Layout]` 281件・`[Body]` 390メソッド・`[Diag]` 5件・`[NativeField]` 2件・`[BmsFind]` 8件・`[TextSanitizer]` 10件・`[PureLogic]` 失敗 0件（Ogg 偽ページ回帰追加）・`[Reflect]` 35件・`[GuardKey]` 失敗 0、新規 `[Mark]` 4種・新規 `[Fingerprint]` 3項目失敗 0。**インゲーム実機実行はこのビルドでは未確認。**

### 正確性・データ耐性

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C12-1 | `MediaDuration.ReadOgg` | ファイル末尾 64KB を逆探索し最初に見つかった `"OggS"` の granule を長さとして使った。オーディオデータ中の偶然の `OggS` バイト列や別論理ストリームページを誤認する恐れ。**実測**（修正前コードで新回帰テスト）: 2秒ファイルを 22,675秒と読み取り → カスタム曲終端がその分延長され得た | ページヘッダ検証（バージョン 0、セグメントテーブルがバッファ内）+ 先頭ページのビットストリーム通し番号一致のみ認定。`PureLogicTests` に偽末尾ページ回帰追加 |
| C12-2 | `CustomCharts.Process` / `ReadAll` | 譜面ストリーム読み込み失敗時に空配列で続行し、オーバーライド JSON のない**通常曲**も空譜面ストリームになった | `ReadAll` は失敗時 `null`、元を先頭へ巻き戻せる（`CanSeek`）なら元をそのまま返す |
| C12-3 | `CustomSongs.LoadSongIdMap` / `SaveSongIdMap` | `File.WriteAllText` 直接上書きのため保存途中で終了するとファイルが切れ、次回起動で読み込み失敗 → 空マップ → 即上書きで**全カスタム曲の `hwa_NNN`・`PatternIndex` が振り直された**（破損ファイルも消滅） | 一時ファイルに書いて `File.Replace` で置換（直前版 `.bak`）。読み込み失敗時は破損ファイルを `.corrupt` として退避し `.bak` から復旧して即再保存 |
| C12-4 | `InGameSurface_SendGameEnd_Patch.Prefix` | 譜面番号を読めない時のフォールバックが `CustomSongs.Current` を使っていたが、`Current` は `PlayDirector.Exit`・選曲復帰で消される。`SendGameEnd` と `Exit` の順序は**未実測**のためカスタム曲結果を通常曲と誤認しサーバー送信する余地 | 整理で消さない `CustomSongs.LastStarted`（直近 `RequestGameStart` の曲、通常曲なら null）で判定 |

### ハーネス新規検査

- **`[Mark]`**（`ReflectCheck.RunMarkKeys`）: `ModHealth.Mark(キー)` 定数と `ReportPlay` の `s_fired.Contains(キー)` 定数を照合。確認するキーを誰も Mark しなければ毎プレイ「フック未呼び出し」誤警告、Mark のみすれば死んだ印 → 両方失敗。
- **`[Fingerprint]`**（`Program.VerifyFingerprint`）: `ModHealth.TestedBuildId`・`TestedGameAssemblySize`・`TestedLocateCount` 定数をインストール済みゲームのマニフェスト `buildid`・`GameAssembly.dll` サイズ・Locate 厳格条件件数と照合。アップデート後確認手順 4段階（検証基準更新）を機械化 — ゲームが変わっていれば**意図的に失敗**し更新すべき値を出力する。

### 確認項目（インゲーム）

- カスタム曲スキャン後に `UserData\PLATiNALAB\song_ids.json` と `song_ids.json.bak`（2回目保存から）が生成され曲番号が維持されるか。
- カスタム曲リザルト画面: `SendGameEnd 서버 전송 생략` ログ（正常経路は `IsCustom` なので動作変化なし）。

## 第13次（2026-11-20）: Harmony 引数バインディングオフライン検証（`[PatchArgs]`）、MP4・UTF-8・BMS・オーバーレイ境界値修正

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0 — `[Guarded]` 54件・`[HarmonyPatch]` 26件・新規 `[PatchArgs]` 30メソッド・`[Required]` 10件・`[Layout]` 283件・`[Body]` 390メソッド・`[Diag]` 5件・`[NativeField]` 2件・`[BmsFind]` 8件・`[TextSanitizer]` 10件・`[PureLogic]` 失敗 0件（MP4 長さ未定・非標準バージョン、冗長 UTF-8、タブ区切り BMS ヘッダ回帰追加）・`[Reflect]` 35件・`[GuardKey]`・`[Mark]` 4種・`[Fingerprint]` 3項目失敗 0。**インゲーム実機実行はこのビルドでは未確認。**

### アップデート耐性・ハーネス新規検査

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| U13-1 | `tools/interop-harness/Program.cs`（`[PatchArgs]`） | `[HarmonyPatch]` は対象メソッド存在のみ確認しており、`Prefix`/`Postfix`/`Finalizer` の名前バインディング引数（`patternId`, `songId`, `patternStream` 等）や `__instance`/`__result`/`__0`/`__state` が対象シグネチャと合うか検証していなかった。ゲームアップデートで引数名が変わるとビルド・ハーネスとも通過した後にランタイム Harmony パッチ適用時に失敗する | `VerifyPatchMethodParameters` 追加 — 26個 `[HarmonyPatch]` クラスの 30個パッチメソッドの引数名・型・特殊パラメータバインディングを実インターオプ `MethodInfo` とオフライン照合 |

### 正確性・境界値修正

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C13-1 | `MediaDuration.ReadMp4` / `FindBox` | ISO/IEC 14496-12 の長さ未定（`0xFFFFFFFF`/`ulong.MaxValue`、fragmented/streamed MP4）をそのまま秒で割り 49.7日等と誤判別の恐れ、`mvhd` バージョン 0/1 以外のバイトをバージョン 0 として処理、64ビット拡張ボックスサイズ（`size == 1`）境界・オーバーフロー未検査 | `version` 0/1 明示検証、`0`/`uint.MaxValue`/`ulong.MaxValue` は `null` 返却、`FindBox` 範囲・オーバーフロー検査および `PureLogicTests` 回帰追加 |
| C13-2 | `EncodingHelper.IsValidUtf8` | 手動ビット検査が冗長 UTF-8（`0xC0`/`0xC1`）、サロゲート（`ED A0..BF`）、`U+10FFFF` 超を許容し CP949/GBK 有効バイト（`0xC0 0xA1` 等）を UTF-8 と誤認の恐れ | RFC 3629 厳格 `UTF8Encoding(false, throwOnInvalidBytes: true)` ベースへ置換 + 回帰テスト追加 |
| C13-3 | `BmsConverter.Parse` / `Convert` | ヘッダ区切りが半角スペース（`' '`）のみ許容されタブ（`#TITLE\t...`, `#WAV01\t...`）ヘッダを無視、ロングノート終端位置が開始以下（`pos <= start`）でも長さ 0 ロングノート生成 | `HeaderSeparators = { ' ', '\t' }` 対応、`pos <= start` ロングノートは単ノート/警告で防御 + 回帰テスト追加 |
| C13-4 | `PlayOverlay.UpdateJudgmentBar` | 新判定ティック（`TickN`）追加時に `s_label` のみ `SetAsLastSibling()` を呼び `s_labelShadow` が新ティックの裏へ隠れる | `s_labelShadow.transform.SetAsLastSibling()` を `s_label` 直前に併せて呼び出し |

## 第14次（2026-11-22）: 再監査残余項目整理（v1.2.0）

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 失敗 0件 — WAV 長さ・`#RANDOM` 回帰追加、残り検査同一）。**インゲーム実機実行はこのビルドでは未確認。** オートプレイを公式曲にも有効化できる範囲問題はオーナー決定により本回次から除外した（記録保護は依然として `IsScorable` 安全装置のみに依存、インゲーム未確認）。

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C14-1 | `CustomSongs.ExtendToMediaLength` / `MediaDuration` | 音源長を読めない場合（Opus、WAV 等）に黙って `return` し `endPosition` がベース曲長そのまま → BGM・BGA 途中でリザルト画面へ遷移 | `MediaDuration.Audio`（RIFF なら WAV そうでなければ Ogg）追加、音源・映像長を読めなければ警告ログ |
| C14-2 | `BmsConverter.Parse` | `#RANDOM`/`#IF` を無視し全分岐のオブジェクトがまとめて入りノート重複 | 1番分岐のみ変換 + 警告（ネスト `#IF` 未対応）。回帰テスト `BmsRandom` |
| C14-3 | `CustomSongs.IsCustomId` / `IsCustomSong` | 接頭辞（`hwa_`）のみ見ており公式曲 ID が偶然 `hwa_` で始まるとロック・所持判定が変わる | 登録済み ID（`s_byId`）かまで確認。ネイティブ接頭辞検査に合致しない通常曲は従来通り割り当てなしで終了 |
| C14-4 | `PlayOverlay` / `ModConfig` | 判定バー（24×300）・キー枠（44）がピクセル固定で 4K・HiDPI で小さい | `OverlayScale`（0.5〜4）追加、配置キャッシュキーに倍率を含める |
| C14-5 | `AddressableKeyRedirect.PatchedCount`, `ModHealth.cs` の `global using` | 参照されないプロパティ、無関係なファイルに隠れたグローバル using | 削除 / `mod/GlobalUsings.cs` へ移動 |

### 確認項目（インゲーム）
- 選曲画面: 通常曲のロック表示が以前と同じか、`custom` カテゴリ曲がロックされないか（`IsCustomId` 変更）。
- `OverlayScale=2` に上げた時の判定バー・キービューア配置と文字サイズ。
- WAV `music` を使うカスタム曲が最後まで再生された後にリザルト画面へ遷移するか。

## 第15次（2026-11-23）: 全体再監査（軽量）

検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Guarded]` 54・`[HarmonyPatch]` 26・`[PatchArgs]` 30・`[Required]` 10・`[Layout]` 283・`[Body]` 394・`[Reflect]` 35・`[GuardKey]`・`[Mark]`・`[Fingerprint]` すべて失敗 0）。**インゲーム実機実行はこのビルドでは未確認。**

- ボトルネック点検: `Locate` フック（ネイティブ接頭辞検査後に割り当てなしで終了）、`PlayOverlay.Update`（非プレイ時早期返却、ティック位置・文字はバージョン変更時のみ更新）、`ModConfig.Load`（曲開始時のみ、更新時刻比較）を再確認 — 追加改善点なし。
- 全数監査（`mod/` 22ファイル精読、ハーネス・リリーススクリプト含む）結果:
  - C15-2 `CustomSongs.ExtendToMediaLength`: 初期 BPM 1つのみで `endPosition` を計算し後半で速くなる曲は長さが足りず途中で終わる → `BmsConverter.PositionAfterSeconds`（区間別反映）。回帰テスト追加、初回実装が `JsonValue<int>` で `TryGetValue<double>` 失敗によりハーネスで捕捉され JSON テキストパースに修正。
  - C15-3 `BmsConverter.Convert`: 重複ノート重複除去、明示 `lanes` 5個以上なら先頭 4個に制限（回帰テスト `BmsDuplicate`）。
  - C15-4 `CustomMedia.GetCover`: `File.ReadAllBytes` 例外時に「失敗ファイル」印が残りファイル変更まで再試行しない → 例外時に印を除去。
  - 確認のみで直さなかった点: `InGameSettingManager.Save` Postfix は純正が例外を投げると実行されずオートプレイ値が復元されない恐れ（発生経路未確認、Finalizer 化はインゲーム確認後）、`GetCover` の同時呼び出し時の一時的 null（選曲 UI はメインスレッドのため影響なしと判断）。
- C15-1 `Core.OnInitializeMelon`: 起動ログが `v1.1.0` にハードコードされ 1.2.0 ビルドと不一致 → `Info.Version` 使用。
- ゲームビルドは引き続き `25981392` と同一のため検証基準定数更新なし。

## 第16次（2026-11-23）: 全体再監査 → v1.2.1

- C16-1 `CustomSongs.ExtendToMediaLength`/`PrepareChart`/`MakeFirstNoteChart`、`BmsConverter.Convert`: `JsonValue.GetValue<double>()` は int で作った値（例: `bgms` がない時に作っていた `["position"] = 1`）や文字列数値で `InvalidOperationException` を投げ、`PrepareChart` の catch へ落ちて長さ延長が黙って省略されていた → `BmsConverter.ReadDouble`（int/double/JsonElement/文字列共通）1つへ統一、新規 `bgms` は `1.0` で生成。回帰テスト `ReadDouble`。
- C16-2 `BmsConverter.Parse`: `#ELSE`/`#ELSEIF` を認識せず 1番分岐と `#ELSE` 分岐が両方入り、`#IFEND`（一部エディタの `#ENDIF` 別名）は分岐を閉じられず以降のオブジェクトが全落ちする恐れ → 分岐選択状態（`branchTaken`）追跡。回帰テスト `BmsElse`。
- C16-3 `BmsConverter.Convert` 重複除去: （開始, 終了, レーン）基準のため単ノート + 同一位置ロングノート開始の両方が残った → （開始, レーン）基準で統合し長い方のノートを残す。回帰テスト `BmsOverlapHold`。
- C16-4 `#BPM 0`・負数が `initialBpm` に入っていた問題 → 無視しデフォルト 130。回帰テスト `BmsZeroBpm`。
- C16-5 `PlayAssist.InGameSettingManager_Save_Patch`: 第15次で「確認のみ」とした Postfix 未実行問題を Finalizer へ切替（戻り値 void、`__exception` なし → 純正例外はそのまま再スローされる）。
- ボトルネック: 新コードは譜面変換（プレイあたり 1回）のみにありホットパス変更なし。

## 第17次（2026-11-23）: 全体再監査 → v1.3.0

- C17-1 `Core`/`SafePatcher`（**アップデート耐性、最大の穴**）: この MOD だけ MelonLoader 自動 `PatchAll` に依存していた。Harmony `PatchAll` はパッチクラスを順に処理し 1つでも例外（対象削除・オーバーロード追加で曖昧・引数名変更）が出ると後続クラスをすべてスキップする。すると `ModHealth` が必須パッチ欠落でカスタム曲を丸ごと無効化したり、必須でない機能（判定バー・オートプレイ等）が黙って消えたりした。文字列対象フック（`PlayDirector "Awake"/"OnDestroy"`, `PatternPlayer "ProcessInputEvent"`）はコンパイルエラーにも現れない。→ `[assembly: HarmonyDontPatchAll]` + `SafePatcher.ApplyAll`（クラス単位 try/catch、姉妹 MOD sxtg2-update・DEFLATE・PUMP・muse-dash と同方式）。ハーネス `[SafePatch]` が先祖返りを防ぐ。
- C17-2 `CustomSong.MusicNames`: WAV は再生（`CreateAudioClip` RIFF 判別）・長さ（`MediaDuration.Audio`）とも対応しているのに探索リストが `.ogg` のみで `music.wav` が無視されベース曲音源が流れていた。README でも WAV 対応と案内していた → `.wav` 名追加（`.ogg` 優先）。
- C17-3 `PlayOverlay` ボトルネック: インターオプの `Mathf.*`、`Color`/`Rect`/`Vector2` コンストラクタ、`Rect.x` 等プロパティ、`Color.white` はマネージドコードではなく `il2cpp_runtime_invoke` である。判定バーはティック（最大 32）ごとに毎フレーム `Mathf.Clamp01`・`new Color`・`Image.enabled` ゲッターを呼び、`Update` は毎フレーム `Screen.width/height`・`s_root == null` を読んでいた → `Rgba`/`Vec2`/`Box`（フィールド直接代入）、`MathF`、マネージドフラグ（`s_built`・`s_tickEnabled`・`s_labelShown`）、30フレーム間隔再確認。図形スプライト生成（ピクセルごとに `Mathf`+`new Color`、300×24 なら数万回）もマネージドコード化。
- C17-4 その他ホットパス: `GetDataSet` Postfix が全カテゴリキーで `__instance == null`（Unity 比較）を先に行っていたのをキー比較の後ろへ、`SoundData.FromHEAudioClip`（効果音ごと）・`DetermineRunning` 解除（毎フレーム）の `== null` を `is null` へ。`BuildNameBanners` ログは `DiagnosticLogs=1` のときのみ。
- 確認のみで直さなかった点: プレビュー音源をメインスレッドで `File.ReadAllBytes` で読むコスト（ファイルあたり 1回、LRU 8個キャッシュ — 大きい WAV は選曲時に一瞬引っ掛かり得る。非同期化は HEAudio 側のスレッドセーフ性を実機確認後）、BMS 変換キャッシュスタンプに `info.txt`（lanes）が抜けている点（`info.txt` は起動時 1回のみ読むため再起動が必要 — 既存動作と同じ）。
- 検証: ビルド・ハーネスはゲーム PC で実行（結果は下確認項目・コミットメッセージ参照）。**インゲーム実機はこのビルドでは未確認。**

## 第18次（2026-11-24）: v1.3.0 ゲーム PC ビルド・ハーネス実測検証 + 境界値補強

検証: Release/Debug ビルド警告・エラー 0件、ハーネス終了コード 0（`[SafePatch]` 含む全項目通過）。**インゲーム実機実行はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C18-1 | `PlayOverlay.Build` | 第17次で追加したマネージドフラグ `s_labelShown = false` と異なり `NewText` 直後の `TextMeshProUGUI.enabled` はデフォルト `true` のため初判定前の初期状態が食い違う | `Build()` で `s_label.enabled = false; s_labelShadow.enabled = false;` 明示初期化 |
| C18-2 | `MediaDuration.ReadWav` | WAV ファイルで `data` チャンクが `fmt ` より先に出ると `byteRate == 0` で即時 `null` 返却、`fmt ` チャンク末尾境界未検査 | `byteRate`・`dataLen` を独立記録し順序不問で両方揃えば計算、`body + 16 <= len` 検査 + 回帰テスト（`data`-first WAV）追加 |
| C18-3 | `BmsConverter.Parse` | `#SETRANDOM n` の指定分岐値 `n` を無視し常に 1 固定、ディレクティブが `StartsWith` のため接頭辞が重なる非標準ヘッダ誤認の恐れ、`headerOnly` スキャン時の `#RANDOM` 警告重複出力 | `#SETRANDOM n` 分岐値反映、空白/タブ/行末境界検査（`IsDirective`）、`headerOnly` 警告省略 + 回帰テスト（`BmsSetRandom`）追加 |
| U18-1 | `SafePatcher.cs` | 第17次クラウドコミット（`4d32c8c`）に `using MelonLoader;` が抜け `[assembly: HarmonyDontPatchAll]` コンパイルエラー（CS0246）、`ApplyAll` 重複呼び出しガードなし | `using MelonLoader;` 追加、`s_applied` ガードおよび `harmony`/`assembly` null 防御追加 |

## 第19次（2026-11-25）: オフライン独立実行コミット（decf3b7）監査 → v1.4.0

対象: 第18次以降に入った `decf3b7`（Steam/サーバーバイパス・カーテンパッチ、1,067行）とその影響を受けた既存経路。残りのファイルは第18次結果の上で再確認。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（新規 `[Offline]`・`JsonMapFile`・`SongOwnership` 含む）。`[Offline]` はゲート 1行を意図的に消したビルドで失敗することまで確認（変異テスト）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C19-1 | `SteamBypassPatches` 全体（38クラス） | バイパスがゲートなしで全ユーザーに適用: Steam で通常起動しても SDK 初期化・ログインが省略されサーバーエラーポップアップが隠された | `Offline.Enabled`（config `OfflineMode`、デフォルト 0、起動時 1回読込）のときのみ動作。ハーネス `[Offline]` がゲート漏れ・`[OfflineOnly]` 漏れを捕捉 |
| C19-2 | `SongInfo.IsAvailable/IsNotOwned/IsLock/IsNewSongMarkTarget` | カスタム曲確認を消し全公式曲を無条件アンロック — 未所有有料 DLC 曲まで開く（ゲームに `DlcProductIdCollection` 存在） | カスタム曲のみ固定値。公式曲はオンラインで純正結果を `SongOwnership`（`UserData\PLATiNALAB\song_ownership.json`）に記録し、オフラインでは記録値再現・記録なしならロック |
| C19-3 | `OfflineSession` `RequestGameStart`/`RenewGameSession`/`SendGameEnd` | 公式曲も常時ローカル処理 → オンラインユーザーの公式曲記録がサーバーへ行かない。`CustomSongsAllowed` 確認削除、`SendGameEnd` フック停止時にカスタム曲結果がサーバーへ行き得る状態（`LastStarted` 判定削除 — 第11次修正の回帰） | 公式曲ローカル処理は `OfflineMode=1` 時のみ。カスタム曲判定・`LastStarted` フォールバック・`CustomSongsAllowed` 確認復元 |
| C19-4 | `Application.Quit` Prefix | 無条件 `false` → ゲームメニューの終了が動かなくなる | オフラインモードでログイン完了前またはエラーポップアップ遮断後 15秒以内のみ遮断（`Offline.ShouldBlockQuit`） |
| C19-5 | オフラインプロファイル | 作者の Steam ID・ニックネームが公開 DLL にハードコード | `OfflineUserId`/`OfflineNickname` 設定（デフォルト `PLAYER`） |
| C19-6 | `CurtainBypassPatches` | オンラインでもカーテンを強制オフ（純正演出破損の恐れ）。`DetailViewerManager.SetSong`（曲切替ごと）ごとにシーン全体 `FindObjectsOfType` 2回 — 選曲スクロールボトルネック | カーテン整理はオフラインモードのみ。`SetSong` 経路は前回整理から 1秒以内ならスキップ。`SectionController.Initialize`（カスタム譜面防御）は維持 |
| C19-7 | 所有記録フックの曲 ID 読み取り（新コードボトルネック防止） | 判定ゲッターは曲ごとに複数回呼ばれ、ゲッター（`il2cpp_runtime_invoke`+文字列割り当て）で ID を読むと曲数分コストが積もる | `CustomSongs.ReadSongIdCached`: バッキングフィールドの IL2CPP 文字列ポインタでキャッシュ、ポインタが同じでも内容再比較（割り当てなし）でアドレス再利用誤認防止、自己検証 32件はゲッターと照合。保存は変更 3秒後にメインスレッドで 1回 + 終了時 |
| C19-8 | `song_ids.json` 読み書き | 破損復旧・置換保存ロジックが `CustomSongs` のみにあり新ファイルで再利用不可 | `JsonMapFile` へ共用化（ハーネス回帰テスト: `.bak` 生成、`.corrupt` 退避後復旧、バックアップまで破損時は初期化、最小値フィルタ） |
| C19-9 | `SongOwnershipStore` コンストラクタ（ハーネスが見つけた新コード欠陥） | 範囲外ビットのみの項目が空記録として残る | マスク後 0 なら破棄 |

設計決定（オーナー確認、2026-11-25）: オフラインモードはオプトイン、公式曲所持判定はオンライン記録再現。未所持の有料曲を開く機能は公開リリースに入れない。

確認項目（インゲーム）:
- `OfflineMode=0` + Steam: ログイン・公式曲記録送信・メニュー終了が純正通りか、選曲画面を開いて終了すると `song_ownership.json` ができるか、選曲スクロール体感速度（所有記録 Postfix 追加）。
- `OfflineMode=1`: Steam なしで起動 → 所持曲のみ開放、未所持曲ロック、リザルト画面、カーテン整理、メニュー終了（ログイン後・エラー 15秒後）動作。

## 第20次（2026-11-25）: v1.4.0 全体再監査 → v1.4.1

対象: `mod/` 27ファイルのうち第19次新規・変更経路（`OfflineMode`・`SteamBypassPatches`・`CurtainBypassPatches`・`SongOwnership(Store)`・`JsonMapFile`・`ModHealth`・`CustomSongPatches` 所持判定）を精読し、残りは第19次結果の上でホットパスのみ再確認。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[HarmonyPatch]` 71・`[PatchArgs]` 78・`[Required]` 10+7・`[Offline]` 44 含む全項目失敗 0）。新規 `[Required]` オフライン照合は名前 1つを意図的に間違えたビルド（`SteamAPI.InitExx`）で失敗することまで確認（変異テスト）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C20-1 | `ModHealth`（アップデート耐性） | 必須パッチ点検がカスタム曲経路のみ見ていた。`OfflineMode=1` で Steam SDK・ログインバイパスパッチがアップデートで抜けると（`SafePatcher` がそのクラスのみスキップ）原因ログなく起動失敗・ログイン待機 | `s_offlineRequiredPatches` 7種をオフラインモード時のみ点検し `[Health] 오프라인 모드 필수 패치 누락` + 対処法（`OfflineMode=0`）ログ。カスタム曲注入は止めない。ハーネス `[Required]` が名前照合 |
| C20-2 | `Offline.ShouldBlockQuit`（アップデート耐性） | 「ログイン完了前」判定が `LoginAndLoadProfile` バイパス成功または `SongSelectDirector.Awake` でのみ解除。アップデートで両フックとも止まるとメニュー終了が永久に遮断 | 起動後 180秒経過でブート完了とみなす + 警告ログ |
| C20-3 | `Application.Quit` | `Quit()` のみパッチ — ゲームが `Quit(int)` を使う（またはアップデートで変える）とオフライン実行がエラーでそのまま終了 | `Application_QuitExitCode_Patch` 追加（同ポリシー、`[OfflineOnly]`） |
| C20-4 | `CurtainBypassManager`（ボトルネック） | 第19次スロットル後も選曲スクロール中に 1秒ごとシーン全体 `FindObjectsOfType` 2回 | 直前整理で残留カーテン 0個なら `s_sceneClean` → 次のシーン遷移信号（`Awake`・`OnSceneVisible`・`Leave`）まで `SetSong` 経路スキャン省略 |
| C20-5 | `SteamBypassPatches` ログ（ボトルネック） | オフラインでは全 API 呼び出しが失敗しダミー応答・エラーポップアップ遮断ログが呼び出しごとに `Latest.log` へ出力（ソーシャルランキングは曲送りのたび呼ばれ得る） | ダミー応答成功ログ 10種は `Offline.LogOnce`、エラーポップアップ遮断警告 7か所は `Offline.WarnThrottled`（キーあたり 10秒、省略件数表示） |
| C20-6 | `JsonMapFile.Write`（データ耐性） | `File.Replace` 非対応ボリューム（FAT32・ネットワーク・一部同期フォルダ）や `.bak` ロック時に保存自体が失敗 → `song_ownership.json` は 3秒ごとリトライのみ反復 | 失敗時は `.bak` コピー + 上書き移動で保存、警告ログ |

確認のみで直さなかった点:
- `JsonMapFile.TryRead` はキーを `OrdinalIgnoreCase` で読む。大文字小文字だけ異なる公式曲 ID があれば所持記録が合算され得るが確認事例なし — `song_ids.json`（フォルダ名、Windows 大文字小文字無視）と共用のため維持。
- オンラインでサーバー所持情報が届く前に判定ゲッターが呼ばれると一時的な値が記録され得る。値が変われば上書きするため選曲画面を一度正常表示してから終了すれば正しい値が残る（README 推奨順と同じ）。
- 初回実装の `ConcurrentDictionary.GetOrAdd` ラムダが `CS0656` を出した → ラムダなし形式で作成（`AGENTS.md` Dead Ends に追加）。

確認項目（インゲーム）: `AGENTS.md` §7 の第20次項目。

## 第21次（2026-11-26）: 第20次で浅く見たファイル精読 → v1.4.2

対象: 第20次はオフライン経路中心だった。今回は `AddressableKeyRedirect`・`OfflineSession`・`PlayAssist`・`CustomMedia`・`CustomCharts`・`CustomSongs` 判定経路・`PlayOverlay` 更新／生成経路を精読した。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Layout]` 366・`[Body]` 536 含む全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C21-1 | `CustomSongs.IsCustomSong`（ボトルネック） | 接頭辞 `hwa_` が合えば登録有無を見るため毎回 `SongInfo.Id` ゲッター（`il2cpp_runtime_invoke` + 文字列割り当て）を呼んでいた。カスタム曲は `IsAvailable/IsNotOwned/IsLock/IsHidden` 判定ゲッターごとにこの経路を通る | 第19次のポインタキャッシュ `ReadSongIdCached` で読む |
| C21-2 | `CustomSongs.ReadSongIdCached`（ボトルネック） | キャッシュ照会・保存ごとに `lock` 2回。判定ゲッターはロードスレッドからも呼ばれ競合の恐れ | `ConcurrentDictionary` でロックフリー読み取り |
| C21-3 | `CustomMedia.GetCover`（ボトルネック） | 選曲画面でバナー更新のたびカスタムカバーごとに `File.GetLastWriteTimeUtc`（ディスクメタデータ照会） | 同一カバーは 1秒以内なら stat なしでキャッシュ返却（ホットリロードは最大 1秒遅れで反映） |
| C21-4 | `PlayOverlay.Update`/`Build`（アップデート耐性・リーク） | アップデートで uGUI/TMP メンバーが変わり `Build()` が途中で失敗すると、作りかけのルート GameObject が毎フレーム増え続けた。更新失敗時は `WarnOnce` でログを減らすだけで例外は毎フレーム投げ続けた | `Build` 失敗時にルート破棄（`DestroyRoot`）。120フレーム連続エラーなら今回実行中はオーバーレイを無効化し `[PlayOverlay] … 연속 오류` エラーログ |

確認のみで直さなかった点:
- `CustomCharts.ToStream` は `MemoryStream` 生成失敗時に空ストリームを返す（元へ戻さない）。インターオプ `MemoryStream` コンストラクタが壊れれば既に他経路も壊れるため維持。
- `AddressableKeyRedirect.Prefix` はカスタムキーごとに置換文字列を新しく IL2CPP 文字列で作る。プレイあたり数件なのでキャッシュしない。
- `InGameSettingManager.Save`・`BGAPlayer.SetClip` の Unity `== null` は保存・プレイ開始時 1回なので維持。

確認項目（インゲーム）: `AGENTS.md` §7 の第21次項目。

## 第22次（2026-11-26）: ゲームアップデート（Build 26909943）実測対応・Addressables 探索短絡・プレビュー整理強化 → v1.4.3

対象: ゲームアップデートで変更されたバイナリ指紋確認、`AddressableKeyRedirect` キー探索経路、`CustomMedia` プレビューライフサイクル、`PlayOverlay` 曲切替初期化。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[HarmonyPatch]` 72件・`[PatchArgs]` 79件・`[Fingerprint]` 更新通過等全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C22-1 | `ModHealth.TestedBuildId` / `TestedGameAssemblySize`（指紋更新） | ゲームアップデートで Steam マニフェスト `buildid` が `26909943`、`GameAssembly.dll` サイズが `107,589,120` バイトに変わりハーネス `[Fingerprint]` 失敗および起動時警告発生 | 最新ビルド基準（`26909943` / `107589120`）へ更新し指紋検証通過 |
| C22-2 | `CustomSongs.FindIdIn`（ボトルネック） | `Addressables.Locate` で全アセット（数百〜数千個）ロードごとに呼ばれるのに接頭辞確認なしで `s_songsByIdLengthDesc` 配列全体を線形探索 | `text.Contains(IdPrefix)` 短絡を先に確認し非カスタムアセットロード時は O(1) で配列走査完全省略 |
| C22-3 | `CustomMedia.PreviewSong` / `PreviewSoundController.Stop`（状態リーク防止） | `PreviewSoundController.Play` のみフックし `Stop` がなく、プレビュー停止後も `PreviewSong` が前カスタム曲として残留し音源キャッシュ放出遮断および公式ベース曲プレビュー時に前カスタム音源再生の危険 | `PreviewSoundController.Stop` Prefix フックを追加し `CustomMedia.PreviewSong = null;` で安全に初期化 |
| C22-4 | `PlayOverlay.Reset`（初期化安定性） | `Reset()` 時に判定リストは空にするが `s_labelShown` フラグが維持され、曲リスタート時に 1フレーム前曲の最終判定テキストがちらつく可能性 | `Reset()` で `s_labelShown = false;` 明示初期化 |

確認項目（インゲーム）: `AGENTS.md` §7 の第22次項目。

## 第23次（2026-11-27）: BMS 変速互換性・ロングノートキーワード正規化・I/O およびコレクション深層最適化 → v1.4.4

対象: `BmsConverter` チャンネルパースおよびキー音役割判定、`CustomCharts` スタンプ生成 I/O、`MediaDuration` WAV チャンク防御、`OfflineSession` 計算式 null 防御、`PlayOverlay` ティック期限処理。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[HarmonyPatch]` 72件・`[PatchArgs]` 79件・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C23-1 | `BmsConverter.Parse`（BMS 互換性バグ） | `#WAV` に 3桁キー（001〜999）があると `width=3` になり、BMS 仕様上常に 2桁キー（`#BPMxx`）の 08 チャンネル（BPM 変更）まで 3桁ずつ切られ変速が欠落・破損 | `int w = (channel == "03" \|\| channel == "08") ? 2 : width;` で 08 チャンネルも 2桁幅固定 |
| C23-2 | `BmsConverter.RoleOf`（キー音マッチング漏れ） | `"hold start"`、`"holdstart"` のみ一致させ譜面作者が多用するアンダースコア／ハイフン（`hold_start`, `hold-start`, `long_start`, `hold_end`）が通常単ノート扱い | 空白・アンダースコア・ハイフンを除いた正規化文字列（`normalized`）で検査し幅広い命名に対応 |
| C23-3 | `CustomCharts.StampOf`（I/O ボトルネック） | `File.Exists` と `File.GetLastWriteTimeUtc` を連続呼び出ししファイルあたり 2回システムコール発生 | `File.Exists` を省き直接 `GetLastWriteTimeUtc` 呼び出し（ファイル不在時 0 処理）で stat ディスクシステムコール 50% 削減 |
| C23-4 | `MediaDuration.ReadWav`（無限ループ防御） | 異常チャンクや `size` オーバーフローで `nextPos <= pos` になる場合無限ループの危険 | `if (nextPos <= pos) break;` 安全装置追加 |
| C23-5 | `OfflineSession.ComputeAccuracy`（防御的コーディング） | `request.Judge` が null のとき `AccuracyV2Formula` 呼び出しで NRE の恐れ | `request?.Judge == null ? 0 : ...` null ガード追加 |
| C23-6 | `PlayOverlay.UpdateJudgmentBar`（GC/コレクション最適化） | 期限切れティックが全体のとき `RemoveRange(0, expired)` は不要な配列要素コピーを誘発 | `expired >= s_history.Count ? s_history.Clear() : ...` で O(1) クリア |

確認項目（インゲーム）: `AGENTS.md` §7 の第23次項目。

## 第24次（2026-11-27）: BGA 絶対パス安定化・VRAM リーク遮断・所有権ロックフリー化・BMS 安定ソート → v1.4.5

対象: `CustomMedia` ビデオパスおよびカバースプライト VRAM 管理、`SongOwnershipStore` ロック競合解消、`BmsConverter` パース順保証、`CustomSongs` 曲番号範囲検証。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[HarmonyPatch]` 72件・`[PatchArgs]` 79件・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C24-1 | `CustomMedia.Apply`（BGA 再生失敗バグ） | `new Uri(path).AbsoluteUri` を使うとファイルパスに `#`（シャープ）・空白等がある際 URL エンコード（`%23`, `%20`）され Windows Media Foundation バックエンドがファイルを開けない | Unity 公式標準推奨通り `Path.GetFullPath(path)` を直接渡し特殊文字/空白/Unicode パス再生保証 |
| C24-2 | `CustomMedia.GetCover`（GPU VRAM リーク） | `Texture2D` 生成後 `Sprite.Create` 段階で例外が出るとテクスチャインスタンスが孤立し VRAM リーク誘発 | `try-catch` で囲み `Sprite.Create` 例外時に生成済み `tex` を明示 `Destroy(tex)` 保証 |
| C24-3 | `SongOwnershipStore`（選曲ホットパスボトルネック） | オフラインモード選曲画面で全曲の所持状態を反復照会する際 `lock (_lock)` で同期されスレッド競合誘発 | `ConcurrentDictionary<string, int>` を用い読み取り（`TryGet`）を完全ロックフリー化 |
| C24-4 | `BmsConverter.BmsObject`（ソート不安定性） | `List<T>.Sort()` は不安定ソートのため同一位置・チャンネル上のオブジェクト前後関係が無作為に入れ替わる危険 | `BmsObject` にパース順 `Index` を追加し比較時にインデックスまで照合して安定ソート保証 |
| C24-5 | `CustomSongs.LoadSongIdMap`（オーバーフロー防御） | 異常または破損した曲番号が入ると `PatternIndex = 990000 + number * 10 + i` 計算時に整数オーバーフローの危険 | `v is >= 1 and <= 99999` 範囲妥当性検証フィルタ追加 |

確認項目（インゲーム）: `AGENTS.md` §7 の第24次項目。

## 第25次（2026-11-28）: 時間計測スロットル安定性・タイマーアンダーフロー防止 → v1.4.6

対象: `CustomCharts` カスタム譜面ディレクトリキャッシング、`CurtainBypassPatches` カーテン整理スロットル。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[HarmonyPatch]` 72件・`[PatchArgs]` 79件・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C25-1 | `CustomCharts.HasCustomChartFiles`（スロットルバグ） | `s_customFilesCheckedAt` 初期値が `long.MinValue` のとき `now - Volatile.Read(...)` 演算で算術オーバーフロー／アンダーフローにより初回呼び出しスロットリング判定がずれる恐れ | `last` をローカルにスナップショットし安全な差分比較へ正規化 |
| C25-2 | `CurtainBypassManager.DismissAllCurtains`（スロットルバグ） | `s_lastScanTick` 初期値が `long.MinValue / 2` のとき `now - Interlocked.Read(...)` 演算でスロットル判定が異常通過／スキップする恐れ | `last` をローカルにスナップショットし安定した間隔比較へ整理 |

確認項目（インゲーム）: `AGENTS.md` §7 の第25次項目。

## 第26次（2026-11-29）: スロットルオーバーフロー・オーバーレイラベル残留回帰修正・セクション判別無割り当て化・BMS 防御およびドキュメント同期 → v1.4.7

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 6個）。第25次スロットル変更部、第22次オーバーレイリセット部、`CurtainBypassPatches` 譜面判別、`BmsConverter` 異常 BPM/キー幅、`CustomSongs` 譜面 JSON 防御、ドキュメントビルド ID・統計一致有無。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 BMS 回帰テスト含む、`[Guarded]` 86・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C26-1 | `CustomCharts.HasCustomChartFiles`（致命的バグ、第25次回帰） | 初期値 `long.MinValue` に対し `now - last` が 64ビット符号付き整数オーバーフローで負数になり `< 5000` 条件が常に真 → `DumpCharts=false` 時に既存曲カスタム譜面（`CustomCharts\*.json`）を一度もスキャンしない | `last != long.MinValue && now - last < CustomFilesCacheTtlMs` で初期未照会状態を明示分離 |
| C26-2 | `PlayOverlay.Reset`（UI バグ、第22次回帰） | `s_labelShown = false` のみ下げ実際の `s_label`/`s_labelShadow.enabled` を切らず、前判定テキスト表示中の状態でリトライ／曲開始すると `else if (s_labelShown)` 分岐に入れず新曲初ノートまで前テキストが画面に残る | `Reset()` で `s_built && s_labelShown` 時に `s_label`/`s_labelShadow.enabled = false` で実際の表示状態も併せて同期 |
| C26-3 | `CurtainBypassPatches` `SectionController_Initialize_Patch`（ボトルネック・マジックナンバー） | `patternInfo.PatternIndex >= 990000 \|\| CustomSongs.IsCustomId(patternInfo.GroupId)` とマジックナンバーを使い通常曲ごとに `GroupId` マネージド文字列を割り当て | `CustomSongs.IsCustom(patternInfo)`（`NativeField` 無割り当て高速パス）に統合 |
| C26-4 | `BmsConverter.Parse`（データ耐性） | `#BPMxx` に `Infinity`/`NaN`/負数が入るとそのまま `BpmTable` に保存され `Infinity > 0` が真になり JSON シリアライズ例外の恐れ。`#WAV` 1桁誤記キーがあると幅が 1 になり得る | `#BPMxx` に `b > 0 && !double.IsInfinity(b)` フィルタ適用、オブジェクト幅 `Math.Max(2, ...)` 保証 |
| C26-5 | `CustomSongs.PrepareChart`（データ耐性） | ユーザー `chart.json` の `bgms` 配列に `null` や非オブジェクト要素があると `b!["sound"]` で例外発生 | `if (b is JsonObject bo) bo["sound"] = baseSound;` で安全ガード |
| C26-6 | ドキュメントおよびハーネス（`README`, `PROGRESS`, `docs/hooks`, `PureLogicTests`） | 旧バージョンビルド ID（`25981392`）・旧パッチ統計（`26個`, `71個`）・`PreviewSoundController.Stop` 漏れ・`Save` Finalizer 未反映 | 最新ビルド（`26909943`）および実測数値全面同期、`PureLogicTests` に `#BPMxx` 異常値・3桁 WAV+08チャンネル・`hold_start`/`hold-end` 回帰テスト追加 |

確認項目（インゲーム）: `AGENTS.md` §7 の第26次項目。

## 第27次（2026-11-29）: 負数初期タイムスタンプ全数整理・BMS 数値無割り当て・オフラインリフレクションフォールバック強化 → v1.4.8

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。時間計測スロットル（`CurtainBypassPatches`, `OfflineMode`）、`BmsConverter` 数値パース・無割り当て化・`#LNOBJ` 比較、`CustomCharts.Sanitize` 文字列割り当て除去、`SteamBypassPatches` オフラインプロファイル／報酬マップアップデート耐性、`CustomSongs`・`PlayOverlay` 防御/キャッシュ。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 `ReadDouble`/`PositionAfterSeconds` 防御テスト含む、`[Guarded]` 88・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 39・`[GuardKey]` IsDisabled 76 / Fail 69 / Guarded 80・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C27-1 | `CurtainBypassPatches`, `OfflineMode`（タイマー初期値） | `s_lastScanTick`・`s_lastBlockedErrorTick`・`WarnThrottled` に `long.MinValue / 2` 負数初期値が残り算術差分パターンが符号付き整数オーバーフロー／アンダーフローに脆弱 | 初期値を `0` に統一し `last > 0 && now - last < ...` で未初期化状態を明示分離 |
| C27-2 | `BmsConverter` `TryDouble`・`PositionAfterSeconds`・`Convert`（データ耐性） | `TryDouble` が `NaN`/`Infinity` を弾かず、`PositionAfterSeconds` が負数/`NaN` キーを許容し、`#LNOBJ` 比較が大文字小文字一致（`==`）のみ依存 | `TryDouble` に `NaN`/`Infinity` 遮断追加、`PositionAfterSeconds` に `p >= 0` フィルタリング、`#LNOBJ` 比較に `OrdinalIgnoreCase` 適用 |
| C27-3 | `BmsConverter.ReadDouble`・`CustomCharts.Sanitize`（ボトルネック・割り当て除去） | `ReadDouble` が全数値ノードに `ToJsonString()` を割り当て、`Sanitize` が正常キーにも毎回 `StringBuilder` を生成 | `TryGetValue<double/int/long>` 無割り当て優先パスおよび `IndexOfAny` 正常キー無割り当て短絡追加 |
| C27-4 | `SteamBypassPatches`（`UserSurface.GetUserProfile`・`RewardManager.Load`）（アップデート耐性） | `UserProfile.Nickname`/`PlayerCode` と `RewardManager._newRewardMap` を直接代入のみで処理しアップデート時フォールバック経路なし | `[Guarded]` 直接経路 + `UpdateResilience` リフレクションフォールバックへ分離しハーネス `[Reflect]` 検証へ編入 |
| C27-5 | `CustomSongs.IsCustomSong`・`PlayOverlay.ShapeSprite`（短絡・キャッシュ） | 登録曲 0個時の `IsCustomSong` 短絡補強および `ShapeSprite` キャッシュ上限（64）超過時一括破棄頻度緩和 | `s_byId.Count == 0` 短絡追加、`s_shapeSprites` 上限を 128 へ引き上げ |
| C27-6 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | `ReadDouble` 新経路と `PositionAfterSeconds` 異常キー防御回帰テストおよび第27次統計・ドキュメント最新化が必要 | `PureLogicTests` 回帰ケース追加および全ドキュメント v1.4.8・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第27次項目。

## 第28次（2026-11-29）: オフラインログイン・プロローグフック隔離・ホットパス重複除去・テンプレート/メディア防御 → v1.4.9

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`SteamBypassPatches` のオフラインセッション・プロローグ隔離、`CustomSongs`・`AddressableKeyRedirect`・`PlayOverlay` ホットパス最適化、`BmsConverter`・`MediaDuration`・`MakeFirstNoteChart` 防御。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 `#LNOBJ`・Ogg ヘッダテスト含む、`[Guarded]` 89・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 39・`[GuardKey]` IsDisabled 78 / Fail 71 / Guarded 82・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C28-1 | `SteamBypassPatches`（`LoginProcedure`・`TitleDirector`）（アップデート耐性） | `SetupOfflineSession` が `LoginAndLoadProfile` と同じ `[Guarded]` キーを使い `RuntimeDatabase` フィールド 1つ変わっただけでログインパッチ全体が止まる危険、`LoadNextScene` 失敗時に `CompletedTask` 返却も中断 | `LoginProcedure.SetupOfflineSession`, `TitleDirector.LoadNextSceneDirect` へキー・隔離メソッドを分離し本体パッチ（`SuccessResult`・`CompletedTask`）保護 |
| C28-2 | `CustomSongs.IsCustomSong`・`AddressableKeyRedirect.Prefix`（ボトルネック・重複） | カスタム曲判定時に `IsCustomSong` が `TryReadPointer` で読んだ `idPtr` を捨て `ReadSongIdCached` で再読込、`Locate` でネイティブスキャン通過後にマネージド文字列 `Contains` 再検査および曲 0個未短絡 | `ResolveSongIdFromPtr(idPtr)` 分離で重複ネイティブ照会除去、`CustomSongs.HasSongs` 短絡および `confirmedHasPrefix` で重複 `Contains` 省略 |
| C28-3 | `PlayOverlay` `UpdateJudgmentBar`・`UpdateKeyViewer`（毎フレーム短絡） | ティック・ラベルがすべて空の待機区間やキー未バインド状態でも毎フレームループ・バッファ点検実行 | 待機状態（`s_history.Count == 0 && s_ticks.Count == 0 && !s_labelShown`）および `labels.Length == 0 && s_keys.Count == 0` 早期短絡 |
| C28-4 | `CustomSongs.MakeFirstNoteChart`（テンプレート譜面安定性） | 異常負数/`NaN`/`Infinity` ノート位置フィルタ不在および `endPosition` が初ノートより短いときの早期終了の恐れ | 正常位置フィルタリング（`pos >= 0`）および最小 `endPosition >= Math.Ceiling(firstPos) + 2` 保証 |
| C28-5 | `BmsConverter` `#LNOBJ`・`MediaDuration` `ReadOgg`/`FindBox`（データ防御） | `#LNOBJ` 長さ不一致およびロングノート区間内孤立 `openHold` の可能性、破損 Ogg 先頭ページバージョン未確認 | `width` 基準 `#LNOBJ` 正規化および重複 `openHold` 整理、Ogg 先頭ページバージョン（`headBuf[4] == 0`）および MP4 `size <= 0` 検証強化 |
| C28-6 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | `#LNOBJ` 小文字/余剰長および Ogg 非標準ヘッダ回帰テストと第28次統計反映が必要 | `PureLogicTests` 回帰テスト追加および全ドキュメント v1.4.9・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第28次項目。

## 第29次（2026-11-29）: BMS・設定パース防御・文字列割り当て除去・オフラインセッション個別リフレクションフォールバック → v1.5.0

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`BmsConverter` `#WAV` 事前分類・引用符/`NaN` 防御、`CustomSongs` 重複難易度・`FindIdIn` 探索、`ModConfig` `#RGB`/`#RGBA`・クランプ、`PlayOverlay` `KeyLabel` キャッシュ、`SteamBypassPatches` オフラインセッション・`LoginOutcome` フォールバック。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 `#WAV` 引用符・`NaN` 防御テスト含む、`[Guarded]` 95・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 44・`[GuardKey]` IsDisabled 84 / Fail 77 / Guarded 88・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C29-1 | `SteamBypassPatches`（`LoginProcedure`・`LoginSurface`）（アップデート耐性） | `RuntimeDatabase` 5プロパティが単一メソッドに束ねられ 1つ変わるだけで残りの設定が全スキップ、`new LoginOutcome(bool, string, bool)` コンストラクタ変更時フォールバック不在 | 5プロパティをそれぞれ独立 `[Guarded]` + `UpdateResilience` リフレクションフォールバックへ分離、`LoginOutcome` 動的コンストラクタ探索フォールバック追加 |
| C29-2 | `BmsConverter.Convert`・`CustomSongs.FindIdIn`・`PlayOverlay.KeyLabel`（性能・割り当て除去） | BMS 変換ループがノートごとに `RoleOf`（`ToLowerInvariant`+`Replace` 3回）で一時文字列を多数割り当て、`FindIdIn` 全文字列再検索、`KeyLabel` 毎回 P/Invoke | `#WAV` キー別役割/BGM 有無事前キャッシュ、`IndexOf(IdPrefix)` 位置ベース検索、`s_keyLabelCache` キャッシング |
| C29-3 | `CustomSong.Load`（重複難易度防御） | `info.txt` に同一難易度／多言語別名重複記載時に `s_byKey` 衝突および重複譜面注入 | 正規化後重複難易度除去および警告ログ出力 |
| C29-4 | `BmsConverter` `#WAV`/`#LNOBJ`・`PositionAfterSeconds`（データ防御） | ダブルクォート（`"`）囲み `#WAV` ファイル名一致失敗、`PositionAfterSeconds` へ `NaN`/`Infinity` 流入の恐れ | パース時両端ダブルクォート除去および `startPos`/`seconds` `NaN`/`Infinity` 防御 |
| C29-5 | `ModConfig.ColorOf`（設定入力防御） | `#RGB`/`#RGBA` 短縮 16進未対応および `R,G,B,A` 範囲超過/`NaN` 値無クランプ | `#RGB`/`#RGBA` 対応、`NaN`/`Infinity` 遮断および `[0, 1]` チャンネルクランプ適用 |
| C29-6 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | `#WAV` 引用符および `PositionAfterSeconds` `NaN` 防御テストと第29次統計反映が必要 | `PureLogicTests` 回帰テスト追加および全ドキュメント v1.5.0・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第29次項目。

## 第30次（2026-11-29）: BMS スパン無割り当て・単一パス精製・カテゴリ/長さリフレクション隔離 → v1.5.1

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`BmsConverter` チャンネル空白/BPM 範囲/スパン分類、`CustomSongs` メディア長上限、`JsonMapFile` 空白キー・一時ファイル整理、`TextSanitizer` 単一パス、`ModConfig`/`PlayOverlay` 位置整数コード化、`CustomSongPatches` カテゴリキー/譜面長隔離。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 BMS 空白/BPM 範囲・`JsonMapFile` 空白キーテスト含む、`[Guarded]` 97・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 46・`[GuardKey]` IsDisabled 86 / Fail 79 / Guarded 90・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C30-1 | `CustomSongPatches`（`CategoryCacheFactory`・`DetermineRunning`）（アップデート耐性） | ロギング用 `SongCategoryKey` が `AddCategory` に束ねられ変わると `custom` カテゴリ追加自体が失敗、`DurationMicroSec` 直接アクセス失敗時フォールバック不在 | `CategoryCacheFactory.ReadSongCategoryKey`, `PatternPlayer.ReadDurationDirect` へ分離 + `UpdateResilience` リフレクションフォールバック追加 |
| C30-2 | `BmsConverter.ClassifyFileRole`・`TextSanitizer.Sanitize`（割り当て/スキャン最適化） | `#WAV` 項目ごとに `ToLowerInvariant`+`Replace` 3回割り当て、`TextSanitizer` が正常文字列を 3回反復走査 | `stackalloc char` 単一パススパン正規化適用、`Sanitize` 事前検査を単一ループへ統合 |
| C30-3 | `ModConfig.JudgmentBarSideCode`・`PlayOverlay`（毎フレーム最適化） | `UpdateJudgmentBar` で毎フレーム `JudgmentBarSide` 文字列を 2回大文字小文字無視比較 | `ModConfig` ロード時に整数コード（`0/1/2`）計算および毎フレーム整数比較使用 |
| C30-4 | `BmsConverter.Parse`・`CustomSongs.ExtendToMediaLength`（データ防御） | チャンネルデータ空白によるスライスずれおよび極端 BPM 数値暴走の危険、破損ヘッダの超長時間メディア長（`> 7200s`）流入の恐れ | チャンネルデータ空白除去・BPM 範囲（`0.1〜100000`）制限、メディア長有効範囲（`0 < s <= 7200`）制限 |
| C30-5 | `JsonMapFile`（`TryRead`・`Write`）（ストレージ安定性） | 空白のみの JSON キー許容および保存例外時に `.tmp` 一時ファイル残留の恐れ | `!string.IsNullOrWhiteSpace(k)` フィルタリングおよび `Write` 失敗時 `.tmp` 整理 |
| C30-6 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | BMS 空白/範囲・`JsonMapFile` 空白キーテストと第30次統計反映が必要 | `PureLogicTests` 回帰ケース追加および全ドキュメント v1.5.1・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第30次項目。

## 第31次（2026-11-29）: BMS 空スロット無割り当てパース・BGA/スコア リフレクションフォールバック・メディアフィルタ → v1.5.2

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`BmsConverter` 空スロット無割り当て/`#WAV`/`#BPM` キー精製、`CustomSongs.PrepareChart` `baseSound`・最小長防御、`MediaDuration.Cached` 共通フィルタ、`EncodingHelper` 空ファイル短絡、`PlayOverlay` ティックループ、`CustomMedia` BGA/`OfflineSession` スコアリフレクションフォールバック。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 192分割 BMS・空ファイルエンコーディングテスト含む、`[Guarded]` 98・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 49・`[GuardKey]` IsDisabled 88 / Fail 81 / Guarded 91・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C31-1 | `CustomMedia` `BGAPlayer`・`OfflineSession` `FinalScore`（アップデート耐性） | `bga._videoPlayer` および `request.Score`/`FinalScore` 直接アクセス失敗時リフレクションフォールバック不在 | `BGAPlayer.GetVideoPlayerDirect`, `OfflineSession.ReadFinalScoreDirect` へ分離 + `UpdateResilience` リフレクションフォールバック追加 |
| C31-2 | `BmsConverter.Parse`・`EncodingHelper`・`PlayOverlay`（性能・割り当て除去） | BMS パース時に数万個 `"00"` 空スロットごとに `Substring`+`ToUpperInvariant` 割り当て、空ファイルも `MemoryStream` 生成、非活性ティックスロット先読み | `IsAllZero(ReadOnlySpan<char>)` 先検査で `"00"` 割り当て 0化、空ファイル即時返却、`i >= activeCount` 先分岐 |
| C31-3 | `CustomSongs.PrepareChart`・`MediaDuration.Cached`・`BmsConverter`（データ防御） | `baseRoot["bgms"][0]` のみ確認および `endPosition <= 0` 防御不在、`Cached` 異常長保存の恐れ、`#WAV`/`#BPM` 空キーの可能性 | 有効 `sound` 巡回探索・最小 `endPosition = 10`、`Cached` `<= 0`/`NaN`/`Infinity` 遮断、キー トリム・空キー防御 |
| C31-4 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | 192分割大量 `"00"` スロット・空ファイルエンコーディング回帰テストと第31次統計反映が必要 | `PureLogicTests` 回帰ケース追加および全ドキュメント v1.5.2・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第31次項目。

## 第32次（2026-11-29）: BMS チャンネル/スライス無割り当て・Stamp タプル化・SectionRecords/譜面収集隔離 → v1.5.3

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`BmsConverter` `#PLAYLEVEL` 実数丸め・デフォルト拍子警告除外・チャンネル/スライス割り当て除去、`CustomCharts` `Stamp` 値タプル化、`CustomSongs` レベル・ベース譜面収集隔離、`ModConfig` 引用符・カンマ小数点互換、`OfflineSession` `SectionRecords` リフレクションフォールバック。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 `#PLAYLEVEL` 丸め・デフォルト拍子テスト含む、`[Guarded]` 100・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 51・`[GuardKey]` IsDisabled 90 / Fail 83 / Guarded 93・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C32-1 | `OfflineSession` `EnsureSectionRecords`・`CustomSongs` `CollectBasePatterns`（アップデート耐性） | `SectionRecords` 直接アクセス失敗時フォールバック不在、`CollectBasePatterns`（`LineModeType`）が `Inject` 本体に束縛 | 各々独立 `[Guarded]` キー + `UpdateResilience` リフレクションフォールバック / `basePattern` フォールバックへ隔離 |
| C32-2 | `BmsConverter.Parse`・`CustomCharts.StampOf`（割り当て除去） | チャンネル/スライスごとに `Substring`+`ToUpperInvariant` 二重割り当て、譜面キャッシュ照会ごとに `params string[]`+`StringBuilder` 割り当て | `InternChannel` 定数返却・`SliceUpper` 1回割り当て、`CachedChart.Stamp` 値タプル転換 |
| C32-3 | `BmsConverter`・`CustomSongs`・`ModConfig`（パース互換性） | `#PLAYLEVEL 9.5` 実数型無視、`#00102:1.0` 4/4 デフォルト拍子誤警告、設定値引用符/カンマ小数点未対応 | `TryPlayLevel` 四捨五入（`1〜99`）、`meter == 1.0` 除外、`Trim('"')` および `Float` カンマ正規化 |
| C32-4 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | `#PLAYLEVEL` 丸め・デフォルト拍子回帰テストと第32次統計反映が必要 | `PureLogicTests` 回帰ケース追加および全ドキュメント v1.5.3・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第32次項目。

## 第33次（2026-11-30）: オーバーレイ待機短絡修正・BMS 負数小節/重複レーン修正・静的キャッシュ上限・HookGuard 短絡昇格 → v1.5.4

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`PlayOverlay` 活性ティック短絡/`-0.0 ms` 防止、`BmsConverter` 負数小節/重複レーン、`CustomSongs` ID 番号枯渇フォールバック、静的キャッシュ/ログ上限、`CustomMedia` `UnityEngine.Object` 参照比較化、`OfflineSession` 4経路 `HookGuard` 昇格。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 12件・`[PureLogic]` 負数小節/重複レーンテスト含む、`[Guarded]` 100・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 51・`[GuardKey]` IsDisabled 94 / Fail 87 / Guarded 93 / 報告専用 11・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C33-1 | `PlayOverlay.UpdateJudgmentBar`・`Reset`（UI バグ） | `s_ticks` プールリストサイズが 0 にならず初ノート以降の待機短絡が無効化、リトライ時に活性ティック残留および `-0.0 ms` 表示の恐れ | `s_activeTickCount` 導入し短絡・リセット同期、`\|ms\| < 0.05` 時に `0` 正規化 |
| C33-2 | `BmsConverter` `Parse`・`Convert`, `CustomSongs.Scan`（パース/ID バグ） | `#-0111:01` 負数小節通過、`lanes` 重複時に前レーン上書き、99999 超過時に次回起動で ID 不一致 | `NumberStyles.None` 適用、`Distinct` 重複除去、`1..99999` 空き番号フォールバック探索 |
| C33-3 | `HookGuard`・`ModConfig`・`PlayOverlay`・`AddressableKeyRedirect`・`CustomMedia`・`CustomSongPatches`・`OfflineMode`（メモリ） | 静的ログ/警告/ラベルキャッシュコレクションに上限がなく長時間実行時に無限蓄積の恐れ | コレクション別上限（256〜1024）適用 |
| C33-4 | `CustomMedia`（`GetClip`・`GetCover`・`BGAPlayer.SetClip`）（ホットパス） | `UnityEngine.Object` に `== null`/`!= null`（`il2cpp_runtime_invoke`）呼び出し | `is null` / `is not null` マネージド参照比較へ置換 |
| C33-5 | `OfflineSession`（`ComputeAccuracy`・`ComputeMastery`・`FillSnapshot`・`SetEmptyResponseArrays`）（アップデート耐性） | 報告専用 `[Guarded]` 状態のためアップデートで壊れた際に毎曲終了ごと反復例外発生 | `HookGuard.IsDisabled` 短絡および `HookGuard.Fail` 報告接続 |
| C33-6 | ハーネス・ドキュメント（`PureLogicTests`, `Program`, `PROGRESS`, `AGENTS`, `chart_format`） | 負数小節/重複レーン・特殊空白テストと第33次統計反映が必要 | 回帰ケース追加および全ドキュメント v1.5.4・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第33次項目。

## 第34次（2026-11-30）: 譜面ストリーム遅延コピー・拡張子スパン・BMS ヘッダ隔離・設定二重スタンプ・判定ロギング隔離 → v1.5.5

対象: 全ファイル監査（`mod/` 29個、`tools/` 6個、ドキュメント 7個）。`CustomCharts` 元ストリーム遅延読取、`BmsConverter.FindFor` 存在ガード/スパン拡張子比較、`CustomSong.Load` `TryParseHeader` 隔離、`ModConfig` 二重スタンプ、`PlayOverlay` キャッシュ整理順/参照比較、`PlayAssist` ロギングプロパティ隔離。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 `FindFor` 不在フォルダ/大文字拡張子テスト含む、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 52・`[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / 報告専用 11・`[Fingerprint]` 全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C34-1 | `CustomCharts.Process`（ボトルネック・不要コピー） | キャッシュヒット・既存曲オーバーライド時も毎回元ストリームを `ReadAll` で IL2CPP→マネージド配列コピー | `TryEnsureOriginalBytes` 遅延読取でキャッシュミス/ダンプ時のみコピー |
| C34-2 | `BmsConverter.FindFor`・`CustomSong.Load`（安定性・割り当て） | フォルダ削除時に `DirectoryNotFoundException`、拡張子ごとに文字列割り当て、破損 `.bms` ヘッダが曲全体ロードを中断 | `Directory.Exists`/例外ガード・`HasBmsExtension` スパン比較、`TryParseHeader` 隔離 |
| C34-3 | `ModConfig.Load`（ホットリロード精度） | `LastWriteTimeUtc.Ticks` のみ比較し同一秒内再保存・FAT32 環境で変更検知漏れの恐れ | `(Ticks, Length)` 二重スタンプ比較へ改善 |
| C34-4 | `PlayOverlay`（`FindFont`・`ShapeSprite`）（ちらつき・参照比較） | `SetRect` 途中でキャッシュ一括整理時に直前生成スプライト破棄の恐れ、`!= null` IL2CPP 呼び出し残存 | `ClearShapeSpritesIfFull` 配置前呼び出しおよび `is not null && !WasCollected` 統一 |
| C34-5 | `PlayAssist.ProcessJudgeResult`（アップデート耐性） | ロギング用 `TimingOffsetMilliseconds` が `Handle` 本体に束縛され変わると判定バー・オールパーフェクト全体が停止 | `PlayAssist.ReadTimingOffset` `[Guarded]` + `UpdateResilience` フォールバックへ分離 |
| C34-6 | ハーネス・ドキュメント（`PureLogicTests`, `PROGRESS`, `AGENTS`, `chart_format`） | `FindFor` 不在フォルダ/大文字拡張子回帰テストと第34次統計反映が必要 | 回帰テスト追加および全ドキュメント v1.5.5・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第34次項目。

## 第35次（2026-11-30）: Build 26909943 (Unity 6000.3.28f1) 実インターオプ対応 & ハーネス SHA-512 検証追加 → v1.5.6

対象: ゲーム Build `26909943`（Unity `6000.3.28f1`）実実行で再生成された `Il2CppAssemblies`（165アセンブリ、32,368型）基準ビルド/バインディング失敗原因解消および再発防止。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[名前パターン]` 漏れ 0・誤検出 0、`[Guarded]` 101件失敗 0、`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Reflect]` 52・`[GuardKey]` IsDisabled 95 / Fail 88 / Guarded 94 / 報告専用 11・`[Fingerprint]` `GameAssemblyHash` SHA-512 含む失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C35-1 | `mod/PLATiNALAB.Mod.csproj`・`SteamBypassPatches`（`SetDbNicknameDirect`） | Unity `6000.3.28f1` ビルドで `RuntimeDatabase.UserNickname` が `Il2CppR3.ReactiveProperty<string>` に変わり `Il2CppR3.dll` が追加され `CS0012` およびランタイム `MissingMethodException` 発生 | `Il2CppR3.dll` 参照追加および新インターオプ基準再コンパイル |
| C35-2 | `SteamBypassPatches`（`SetDbUserIdDirect`・`SetReactiveValue`） | `RuntimeDatabase.UserId` が `string` から `UserId(Il2CppSystem.Guid)` に変わり `CS0029` およびランタイム `MissingMethodException` 発生 | `BuildOfflineUserGuidString` 追加し `UserId(new Il2CppSystem.Guid(...))` 代入およびリフレクションフォールバックの `Guid` ラッピング対応 |
| C35-3 | `InteropNames.s_typePatterns` | 新 `Il2CppR3.dll` の C# `file`-scoped 型（`_LiveList_<65hex>__...`）1件が `[名前パターン]` から漏れ | `^_.+_[0-9A-Fa-f]{64,}__` 正規表現追加（漏れ 0・誤検出 0） |
| C35-4 | `tools/interop-harness/Program.cs`（`VerifyFingerprint`） | ゲームアップデート後に MelonLoader を回さず旧版 `Il2CppAssemblies` が残っているときもハーネスが通る死角 | `Config.cfg` `GameAssemblyHash` vs `GameAssembly.dll` SHA-512 一致検査追加（未生成時失敗） |
| C35-5 | `Core.cs`・ドキュメント（`AGENTS`, `PROGRESS`, `README`, `CHANGELOG`, `hooks`） | Unity バージョン `6000.3.25f1` 表記残存および `v1.5.6` 反映が必要 | `1.5.6` バージョンアップおよび `6000.3.28f1`・第35次ハーネス結果同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第35次項目。

## 第36次（2026-11-30）: オートプレイ/BMS/オーバーレイ/メディア/リフレクション/ヘルス/ハーネス改善 → v1.5.7

対象: 全数コード・ハーネス監査（`mod/` 29個、`tools/` 6個、ドキュメント 6個）。`PlayAssist` `ReadIsScorable` 例外隔離、`BmsConverter` `PitchNote`/キーフィルタ修正、`PlayOverlay` スプライト余裕・符号一貫性・待機 `Time.time` 短絡、`CustomSong` 空メタガード、`CustomMedia` 破損クリップ破棄・`IsDisabled` 短絡、`UpdateResilience` 正常 `null` フォールバック遮断、`ModHealth` オーバーロード別必須パッチ区分、`CustomSongs.TryCheckCustomOrReadId` ネイティブ読取統合、ハーネス `Evaluate`/フォールバック/DLL 欠落失敗強化。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[名前パターン]`・`[パターン+形状]`・`[全体]` 漏れ 0・誤検出 0、ラムダ 47/47・621/621、`[PureLogic]` 新規 `#WAVCMD`/`#WAVVOL`・ピッチ自動レーンテスト含む失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 必須 11種 + オフライン必須 8種・`[Layout]` 393・`[Body]` 588・`[Reflect]` 52・`[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / 報告専用 10・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C36-1 | `PlayAssist.ApplyAutoPlay` | `ReadIsScorable()` が `AutoPlayHook` `try/catch` 内にあり `IsScorable` バインディング失敗時に `AutoPlayHook` が無効化され `RestoreAutoPlay()` が `Extra.AutoPlay` を戻せない | `ReadIsScorable()` を `IsScorableHook` `try/catch` へ分離後に `RestoreAutoPlay()` 呼び出し |
| C36-2 | `BmsConverter`（`Parse`・`Convert`） | `#WAVCMD`/`#WAVVOL` 等ディレクティブがスライス幅を 3 に膨らませる、`Role.Pitch` がレーン検査の後ろにあり非レーンチャンネルのピッチノートが無視されピッチ専用チャンネルが自動レーンに含まれる | 2・3桁英数字スロット ID フィルタリング（`WAVCMD`/`WAVVOL` 除外）、`Role.Pitch` を `!inLane` より先に処理し自動レーン対象からピッチ専用チャンネル除外 |
| C36-3 | `PlayOverlay.UpdateJudgmentBar`・`ClearShapeSpritesIfFull` | レイアウト配置中に 4個スプライト生成時キャッシュ初期化で直前生成スプライト破棄の恐れ、`displayMs` が `0f` のとき `(SLOW)` が付く恐れ、待機フレームでも `Time.time` 呼び出し | `ClearShapeSpritesIfFull(reserve: 4)` 適用、`FAST`/`SLOW` 符号を `displayMs` 基準へ統一、`s_hasPending` 導入後に `Time.time` を早期短絡の後ろへ移動 |
| C36-4 | `CustomSong.Load`・`CustomMedia`（`GetClip`・`CreateAudioClip`） | `info.txt` 空値がデフォルト値・BMS フォールバックを上書き、`SetClipData` 失敗時に空 `HEAudioClip` が `s_clips` にキャッシュ、`GetClip` が `IsDisabled` 確認前にディスク読取 | `!string.IsNullOrWhiteSpace` ガード追加、`!okBytes \|\| !okFormat` 時に `DestroyClip` 後 `null` 返却および `GetClip` 入口で `HookGuard.IsDisabled` 確認 |
| C36-5 | `UpdateResilience`・`ModHealth`・`CustomSongPatches` | プロパティが正常に `null` を返しても `FindBacking` を再実行、`PatternParser.Parse`/`Application.Quit` オーバーロード未区分、選曲スクロールごとに `SongInfo.Id` ネイティブフィールドを 2回読取 | `TryGetRaw` 分離 + `TryCast` の `null` 許容型成功処理、`ModHealth`・ハーネスにパラメータ型シグネチャ比較追加、`CustomSongs.TryCheckCustomOrReadId` で 1回照会へ統合 |
| C36-6 | `tools/interop-harness/Program.cs`・整理・ドキュメント | `Evaluate` 失敗・`FindModDll() == null` が終了コード 0 で通過し `Config.cfg` 正規表現不一致時の fallback 漏れ、未使用 `using` および空白残存 | `Evaluate` 戻り値および `FindModDll() == null` 失敗反映、SHA-512 不一致時警告後に時刻比較フォールバック、`PureLogicTests` 回帰追加、`using`/ドキュメント v1.5.7 同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第36次項目。

## 第37次（2026-12-01）: ファイルスタンプ/BOM/I/O 単一オープン/アポストロフィ/マップ書込直列化 → v1.5.8

対象: ファイル・エンコーディング・メディア・譜面パイプライン監査（`MediaDuration`, `CustomMedia`, `CustomCharts`, `EncodingHelper`, `TextSanitizer`, `JsonMapFile`, `PureLogicTests`, `Program`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 13件、`[PureLogic]` UTF-32 LE BOM・`MediaDuration` 不在/同一秒サイズ変更テスト含む失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 395・`[Body]` 592・`[Reflect]` 52・`[GuardKey]` IsDisabled 95 / Fail 90 / Guarded 94 / 報告専用 10・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C37-1 | `MediaDuration`（`Cached`・`ReadAudio`） | 不在ファイルの `LastWriteTimeUtc` が non-zero で `null` 永久キャッシュ + 同一秒サイズ変更未検知、`ReadAudio` が WAV/OGG ファイルを 2回オープン | `FileInfo.Exists`・`(Ticks, Length)` スタンプ適用、`FileStream` 1回オープン・巻き戻し渡し |
| C37-2 | `CustomMedia`・`CustomCharts` | `GetLastWriteTimeUtc.Ticks` 単独スタンプで同一秒上書き未検知、`DestroyClip`/`DestroySprite` に `== null` 残存 | `(Ticks, Length)` 二重スタンプ・不在早期返却および `is null`/`is not null` 統一 |
| C37-3 | `EncodingHelper`（`DetectEncoding`・`ReadAllLinesSafe`） | 4バイト UTF-32 LE BOM が UTF-16 LE BOM に先取りされる、I/O 失敗時に重複ファイル読取 | UTF-32 LE/BE BOM 優先検査およびメモリバイトベースデコードフォールバック分離 |
| C37-4 | `TextSanitizer`・`JsonMapFile.Write` | ドキュメント記載の `ʼ`（U+02BC）が置換ロジックから欠落、`.tmp` 書込ロックおよびオプションキャッシュ不在 | `ʼ` 4か所反映、`s_writeLock` および静的 `JsonSerializerOptions` 再利用 |
| C37-5 | ハーネス・ドキュメント（`PureLogicTests`, `Program`, `AGENTS`, `PROGRESS`, `chart_format`） | 新規エッジケース回帰テストと第37次監査結果反映が必要 | 回帰テスト 3種追加および全ドキュメント v1.5.8・最新ハーネス数値同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第37次項目。

## 第38次（2026-12-01）: 報告専用 `[Guarded]` 4種短絡昇格・ホットパス参照比較・原子的状態遷移 → v1.5.9

対象: アップデート耐性およびマルチスレッドホットパス監査（`OfflineSession`, `CustomSongPatches`, `PlayAssist`, `PlayOverlay`, `ModHealth`, `DiagnosticPatches`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 399・`[Body]` 592・`[Reflect]` 52・`[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / 報告専用 6・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C38-1 | `OfflineSession`（`CreateRecordDirect`・`ReadMasteryRawDirect`・`CreateEmptySectionRecords`） | 報告専用状態のためアップデートでシグネチャが変わると毎プレイ終了ごと反復例外発生 | `HookGuard.IsDisabled`/`Fail` 短絡昇格、`CreateEmptySectionRecords` `object` 返却で非 `[Guarded]` 結合遮断 |
| C38-2 | `CustomSongPatches.TextResource`（`SetTextRenderTypeDirect`） | 5カテゴリ スロット生成中 1回失敗しても毎スロット例外反復 | `SetTextRenderTypeDirectHook` `IsDisabled`/`Fail` 短絡接続 |
| C38-3 | `CustomSongPatches`・`PlayAssist`・`PlayOverlay` ホットパス 5か所 | `DetermineRunning`・`GetDataSet`・`Save`・`ProcessJudgeResult`・`ProcessInputEvent` に Unity `== null`/`!= null`（`il2cpp_runtime_invoke`）残存 | `is null` / `is not null && !WasCollected` マネージド参照比較へ置換 |
| C38-4 | `ModHealth`・`DiagnosticPatches`（スレッドセーフ性） | マルチスレッド競合時に重複無効化ログ・重複診断パッチの可能性、`Core.Patcher == null` ガード不在 | `Interlocked.Exchange` 原子的フラグ遷移および `Core.Patcher == null` 防御追加 |

確認項目（インゲーム）: `AGENTS.md` §7 の第38次項目。

## 第39次（2026-12-01）: BMS 変換・カスタム曲・オーバーレイ VRAM 整理・GUID オフライン設定・仕様同期 → v1.5.10

対象: BMS 変換器・カスタム曲・オーバーレイ・設定・オフラインモード・ドキュメント整合性全数監査（`BmsConverter`, `CustomSongs`, `PlayOverlay`, `ModConfig`, `OfflineMode`, `PureLogicTests`, `docs/hooks.md`, `AGENTS.md`, `PROGRESS.md`, `CHANGELOG.md`, `docs/chart_format.md`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 13件、`[PureLogic]` `#BPMCMD`/LNTYPE 1/変速ソートテスト含む失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 399・`[Body]` 591・`[Reflect]` 52・`[GuardKey]` IsDisabled 99 / Fail 94 / Guarded 94 / 報告専用 6・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C39-1 | `BmsConverter`（`Parse`・`Convert`・`PositionAfterSeconds`・`NoteChannel`） | `#BPMCMD` 等非スロットディレクティブが `BpmTable` に流入、`NoteChannel` が LNTYPE 1 ごとに文字列割り当て、`initialBpm <= 0` 防御および同値キーソート基準不在 | 2桁スロットフィルタ（`bpmKey.Length == 2 && IsValidWavSlotId`）、静的定数スイッチマッピング、`initialBpm` 130 フォールバック、`(pos, order, bpm)` 安定ソート適用 |
| C39-2 | `CustomSongs`（`CustomSong.Load`・`FindAvailableSongNumber`・`PrepareChart`） | 不正長/重複 `lanes` 通過、`FindAvailableSongNumber` が `reserved` 番号を連続スキップできない、空 `bgms` 生成時に `sound` が `null` | `lanes` 長さ 2・重複フィルタ、`while` 予約番号スキップ、`baseSound ?? ""` 適用 |
| C39-3 | `PlayOverlay`（`ShapeSprite`・`DestroyRoot`） | `Sprite.Create` 例外時に生成された `Texture2D` VRAM リーク、`DestroyRoot` 後リスト/状態キャッシュ残留 | `catch` 内 `Texture2D` 破棄および `DestroyRoot` 状態/リスト初期化 |
| C39-4 | `ModConfig`・`OfflineMode`（`OfflineUserId`・`SteamId64`） | `UserId(Guid)` 導入後も `ModConfig` が 64ビット数値のみ許容し、GUID 設定時に `SteamId64` が `0` を返却 | GUID 形式許容追加および非数値時デフォルト 64ビット Steam ID フォールバック返却 |
| C39-5 | `docs/hooks.md`・ハーネス・全ドキュメント | `PatternParser.Parse(Stream)` 必須表記および `Application.Quit` 8種表記漏れ、第39次回帰テスト・ドキュメント同期が必要 | `hooks.md` 必須パッチ一覧一致、`PureLogicTests` 第39次テスト追加、全ドキュメント v1.5.10 同期 |

確認項目（インゲーム）: `AGENTS.md` §7 の第39次項目。

## 第40次（2026-12-02）: 報告専用 `[Guarded]` 6種完全解消（0種達成）・`SendGameEnd` 流出遮断・ハーネスゲート補強 → v1.5.11

対象: 残余報告専用 `[Guarded]` 6種およびオフライン/ハーネス精度全数監査（`CustomSongs`, `OfflineSession`, `CustomSongPatches`, `SteamBypassPatches`, `OfflineCheck`, `Program`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 405・`[Body]` 600・`[Reflect]` 52・`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 報告専用 0・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C40-1 | `CustomSongs`・`OfflineSession`・`CustomSongPatches`・`SteamBypassPatches`（アップデート耐性） | 報告専用 `[Guarded]` 6種（`Of`、`BuildLocalRecord`、`CreateEndGameResponse`、`CreateFallback`、`TextResource`、`CreateRewardMapFallback`）が `HookGuard.IsDisabled` 短絡なく露出 | 6種すべて非 `[Guarded]` 短絡ラッパー + `HookGuard.Fail` 報告へ昇格し報告専用 0種達成 |
| C40-2 | `OfflineSession.SendGameEnd`（カスタム流出遮断） | `PatternInfo.PatternIndex` が事前点検で止まると `SendGameEnd` が `IsCustom` 呼び出し後に例外/フォールバック競合の恐れ、`BuildLocalRecord`・`Success`・`NetworkError` 短絡分離不十分 | `HookGuard.IsDisabled(CustomSongs.PatternIndexHook)` 先検査で即座に `LastStarted != null` 分岐、`BuildLocalRecord`/`Success`/`NetworkError` 短絡分離 |
| C40-3 | `OfflineSession`・`SteamBypassPatches`（フォールバック/GUID/リフレクション） | 動的コンストラクタ探索が宣言順のみに依存、`BuildOfflineUserGuidString` に RFC 4122 バージョンビット不在、`SetReactiveValue` `Value` 探索時に `AmbiguousMatchException` の余地 | パラメータ個数降順ソート、RFC 4122 v5/バリアントビット設定、`DeclaredOnly` 階層探索適用 |
| C40-4 | `tools/interop-harness`（`OfflineCheck`・`Program`） | `OfflineCheck` が `Finalizer` を検査対象から除外、`VerifyHarmonyPatch` がターゲット解消前に `PatchedKeys` へ事前登録 | `Finalizer` ゲート検査追加および `RecordResolved` 内部へ `PatchedKeys` 登録移動 |

確認項目（インゲーム）: `docs/handover/next-steps.md` の第40次項目。

## 第41次（2026-12-02）: ホットパス `ConcurrentDictionary` ロック競合除去・`CustomMedia` 並行性・原子的状態遷移 → v1.5.12

対象: 並行性・ホットパスロック競合・IL2CPP 呼び出し削減全数監査（`OfflineMode`, `HookGuard`, `CustomSongPatches`, `CustomMedia`, `CurtainBypassPatches`, `NativeAccess`, `SafePatcher`, `ModHealth`, `PlayAssist`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 405・`[Body]` 600・`[Reflect]` 52・`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 報告専用 0・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C41-1 | `CustomMedia`（`GetCover`・`GetClip`・`CreateAudioClip`・`LoadImage`・`SetUrl`） | `GetCover` がディスク読取前に `s_failedCovers` を事前記録し同時ロード時に正常カバーが失敗と誤認され得る、早期 `Evict*` で失敗時に既存キャッシュ破壊、`RIFF` のみ確認 | `LoadImage` 失敗直後のみ `s_failedCovers` 記録、早期 `Evict*` 除去、`RIFF`+`WAVE` 確認、`IsBindingFailure \|\| EntryPointNotFoundException` icall 永久切替および参照比較統一 |
| C41-2 | `OfflineMode`・`HookGuard`・`CustomSongPatches`・`CustomMedia`（`ConcurrentDictionary`） | `LogOnce`・`Fail`・`GetPatternFileName`・`TryReplace` が登録済みキーでも `.Count`（全セグメントロック）を先に評価 | `!dict.ContainsKey(key)` 先検査で重複キーの全体ロック除去 |
| C41-3 | `OfflineMode`・`NativeAccess`・`SafePatcher`・`ModHealth`・`PlayAssist` | `volatile bool`/非原子カウンタがマルチスレッドで重複書込・重複ログを誘発する恐れ、`NativeStrings.TryGetChars` 長さ上限不在 | `Interlocked.Exchange`/`Volatile.Read` 原子遷移統一および `length <= 1_000_000` ガード追加 |
| C41-4 | `CurtainBypassPatches`（`DismissInternal`・`Leave`） | `c.gameObject` 反復プロパティ照会および既に無効化されたカーテンへの重複 `SetActive(false)` | `gameObject` ローカルキャッシング、`WasCollected` ガード、`go.activeSelf` 確認後無効化 |

確認項目（インゲーム）: `docs/handover/next-steps.md` の第41次項目。

## 第42次（2026-12-02）: `ModConfig` 共有違反保護・`EncodingHelper`/`JsonMapFile`/`TextSanitizer` 精緻化 → v1.5.13

対象: 設定・エンコーディング・JSON ストレージ・テキスト正規化パイプライン監査（`EncodingHelper`, `ModConfig`, `JsonMapFile`, `TextSanitizer`, `PureLogicTests`, `Program`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 16件、`[PureLogic]` UTF-32 BE/ロックファイル/`null` ルートテスト含む失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 406・`[Body]` 602・`[Reflect]` 52・`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 報告専用 0・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C42-1 | `EncodingHelper`・`ModConfig.Load`（設定初期化バグ） | ファイル共有違反等 I/O 失敗時に `ReadAllLinesSafe` が空配列を返し `ResetToDefaults()` で既存設定が吹き飛ぶ | `TryReadAllLines` で I/O エラー分離し失敗時は既存設定・スタンプ維持、`s_utf32Be` 静的キャッシング |
| C42-2 | `ModConfig`（`OfflineUserId`・`Int`・`ColorOf`） | `0` Steam ID および `Guid.Empty` 許容、`Int`/`ColorOf` にカルチャ・空白許容（`HexNumber`）の緩さ | `id64 > 0`/`g != Guid.Empty` 検証、`NumberStyles.Integer`/`AllowHexSpecifier` + `InvariantCulture` 統一 |
| C42-3 | `JsonMapFile`（`TryReadCore`・`LoadWithRecovery`・`Write`） | `"null"` ルート JSON が空マップ成功扱い、I/O ロック失敗時に正常ファイルまで `.corrupt` 移動の危険、単一ファイル名 `Directory.CreateDirectory` 例外 | `parsed == null` 破損扱い、`isIoError` 分離し `.corrupt` 移動防止、`!string.IsNullOrEmpty(dir)` ガード |
| C42-4 | `TextSanitizer`・ハーネス | 空白専用入力時に原文空白維持、正規表現重複文字クラス、新規エッジケーステスト不在 | 空白専用入力 `string.Empty` 統一、正規表現簡素化、`PureLogicTests`・`VerifyTextSanitizer`（16件）拡張 |

確認項目（インゲーム）: `docs/handover/next-steps.md` の第42次項目。

## 第43次（2026-12-02）: BMS ネスト分岐スタック・1-ULP 重複統合・Chart/Media I/O・割り当て最適化 → v1.5.14

対象: BMS 変換・譜面ロード・カスタム曲注入・メディア長解析監査（`BmsConverter`, `CustomCharts`, `CustomSongs`, `MediaDuration`, `PureLogicTests`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 16件、`[PureLogic]` ネスト `#IF`/`#WAV000`/1-ULP 統合/超過チャンク WAV テスト含む失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 406・`[Body]` 602・`[Reflect]` 52・`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 報告専用 0・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C43-1 | `BmsConverter`（`Parse`・`IsValidWavSlotId`・`Convert`・`InternChannel`） | ネスト `#RANDOM`/`#IF` 内部の `#ENDIF`/`#ELSE` が外側スキップ状態を解除、`#WAV000` スロット許容、1-ULP 差の重複ノート未統合、17・57・2x・6x 割り当て | `randomStack`/`ifStack` スタック追跡、`IsAllZero(key)` 遮断、O(5) `1e-9` 統合、`InternChannel` 拡張 |
| C43-2 | `CustomCharts`（`s_*Cache`・`Process`・`Parse(Stream)`） | 大文字小文字区別キャッシュキー、`ChartPath` 重複照会・空 `bytes` パース、`Parse(Stream)` 単独経路で `Current?.Key` 未確認 | `OrdinalIgnoreCase` キャッシュ、`ChartPath` 1回キャッシング・空データガード・`CreateDirectory(DumpDir)`、`Parse(Stream)` カスタムキー・`Mark("Parse")` 反映 |
| C43-3 | `CustomSongs`（`Inject`・`ExtendToMediaLength`） | ベース譜面探索時に全パス文字列置換、ループ内 `baseSong.Id` 反復 IL2CPP 呼び出し、`bgms[0]` 非オブジェクト未防御 | `BasePatternKey` 部分文字列短絡、`s_baseSongId` 伝達、最初の有効 `JsonObject` 探索・`bgmPos < 0` 防御 |
| C43-4 | `MediaDuration`（`ReadWav`・`ReadOgg`・`ReadMp4`・`FindBox`） | 未使用 `ReadWav(string)` 残存、ヘッダ読取ごとに `byte[]` ヒープ割り当て、WAV 超過チャンク早期終了不十分、Ogg 末尾探索 64KB 制限 | `ReadFully(..., Span<byte>)` + `stackalloc`、`nextPos > len` 中断、Ogg 末尾逆探索 128KB 拡張 |

確認項目（インゲーム）: `docs/handover/next-steps.md` の第43次項目。

## 第44次（2026-12-02）: PlayOverlay 遅延フォント・ウィンドウ最小化保護・UpdateResilience インデクサ/enum 補強・ハーネス診断パッチ検査 → v1.5.15

対象: UI オーバーレイ安定性・リフレクションユーティリティ・リリーススクリプト・ハーネス・ドキュメント完結監査（`PlayOverlay`, `UpdateResilience`, `release.ps1`, `Program.cs`, `README.md`, `docs/hooks.md`, `docs/chart_format.md`, `PROGRESS.md`, `AGENTS.md`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 16件、`[PureLogic]` 失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 407・`[Body]` 603（フック本体 85）・`[Diag]` 5・`[NativeField]` 2・`[BmsFind]` 8・`[Reflect]` 52・`[GuardKey]` IsDisabled 108 / Fail 100 / Guarded 94 / 報告専用 0・`[Mark]` 4・`[Fingerprint]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C44-1 | `PlayOverlay`（`LoadRanges`・`BindKeys`・`Update`・`DestroyRoot`・`EnsureFontApplied`） | `LoadRanges` 範囲比較が `NaN` を通過、`BindKeys` 途中例外時に不完全状態残留、ウィンドウ最小化（0x0）中のレイアウト計算および外部破棄時のフィールド未整理、初期フォント欠落後の遅延復旧不在、判定ラベルカルチャ依存 | `NaN` 遮断比較、ローカル変数構成後原子置換、`s_screenW/H < 1f` 保護および `DestroyRoot` 前 UI 参照初期化、`EnsureFontApplied` 遅延復旧、`CultureInfo.InvariantCulture` ラベルフォーマット |
| C44-2 | `UpdateResilience`（`FindPropertyUncached`・`FindBackingUncached`・`ConvertValue`・`TryCast`・`WrapAction`） | インデクサプロパティ（`Item[int]`）誤一致の余地、`double`/`float`→enum 変換時 `ArgumentException`、`WrapAction` に `is null` 未統一 | `GetIndexParameters().Length == 0` フィルタ、`Enum.GetUnderlyingType` 経由変換、`is null` 参照比較統一 |
| C44-3 | `tools/release.ps1`・`tools/interop-harness/Program.cs` | `git status --porcelain` 配列検査の緩さおよび `-GameRoot` 環境変数汚染、`VerifyMethodBodies` が `DiagnosticPatches` 手動パッチ入口を未検査 | `@(git status --porcelain).Count -gt 0` および `try/finally` 環境復元、`DiagnosticPatches.Log*` 入口 `[Body]` 検査追加（フック本体 80 → 85） |
| C44-4 | ドキュメント一式（`README`, `hooks`, `chart_format`, `PROGRESS`, `AGENTS`, `next-steps`, `CHANGELOG`） | GUID `OfflineUserId`・ネスト `#RANDOM`/`#IF`・`docs/handover/` 構造・`Parse(Stream)` カスタムフォールバック・第44次ハーネス実測数値反映が必要 | 全ドキュメント v1.5.15 完結同期 |

確認項目（インゲーム）: `docs/handover/next-steps.md` の第44次項目。

## 第45次（2026-12-05）: アセンブリバインディング隔離・`SendGameEnd` 流出遮断・BMS 分岐/Ogg LOH/オンラインロックフリー・ハーネス/ドキュメント完結 → v1.5.16

対象: 全数コード・ハーネス・ビルドスクリプト監査（`HookGuard`, `OfflineSession`, `UpdateResilience`, `CustomMedia`, `CustomSongs`, `CustomSongPatches`, `BmsConverter`, `MediaDuration`, `TextSanitizer`, `ModConfig`, `OfflineMode`, `SongOwnershipStore`, `PlayOverlay`, `PlayAssist`, `CurtainBypassPatches`, `SteamBypassPatches`, `AddressableKeyRedirect`, `JsonMapFile`, `Program.cs`, `ReflectCheck.cs`, `OfflineCheck.cs`, `PureLogicTests.cs`, `release.ps1`）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[TextSanitizer]` 19件、`[PureLogic]` 失敗 0、`[Guarded]` 101・`[HarmonyPatch]` 72・`[PatchArgs]` 79・`[Required]` 11+8・`[Layout]` 409・`[Body]` 611（フック本体 85）・`[Diag]` 5・`[NativeField]` 2・`[BmsFind]` 8・`[Reflect]` 52・`[GuardKey]` IsDisabled 109 / Fail 100 / Guarded 94 / 報告専用 0・`[Mark]` 4・`[ModHelpers]` 失敗 0・`[Fingerprint]` 失敗 0・`[SafePatch]` 失敗 0・`[Offline]` 44）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C45-1 | `HookGuard`・`OfflineSession`・`UpdateResilience`・`CurtainBypassPatches`・`SteamBypassPatches`（アップデート耐性） | `IsBindingFailure` が `FileLoadException`/`InvalidProgramException`/アセンブリ `FileNotFoundException` とラップ例外を見逃し、後続 `required: true` 昇格漏れ、`SendGameEnd` `IsCustom` 直後 `PatternIndexHook` 再確認および `ComputeAccuracy`/`ComputeMastery` null ガード不在、`FindPropertyUncached` が `AmbiguousMatchException` 時にベース探索中断、未使用パッチ引数（`SetSong`・`SectionController.Initialize`・`FromHEAudioClip`）および `SetReactiveValue` インデクサ/コンストラクタ例外未保護 | バインディング失敗例外拡張・`Precheck` `FileNotFoundException` 隔離・`required` 昇格保証、`SendGameEnd` 再確認・`CreateEndGameResponse` 隔離・null ガード、`FindDeclaredProperty` 導入および先頭 `_`/`m_*` バッキング候補追加、未使用パッチ引数除去および `SetReactiveValue` 保護 |
| C45-2 | `BmsConverter`・`TextSanitizer`・`CustomSongs`・`CustomSongPatches`・`CustomMedia`・`MediaDuration`（パース/メディア安定性） | スキップ `#IF` 内 `#RANDOM`/`#ENDRANDOM` スタック汚染、非オーディオチャンネル（`03`〜`09`）が BGM 開始・ゴーストピッチノート誘発および 3桁 WAV 時 `09` 漏れ、極端 BPM `Infinity` 返却、Ogg `header_type` 予約ビット未検査、`\u200B` 正規化順により `"don\u200B'\u200Bt"` 未矯正、`CustomSong` 全角区切り・null ID・`endPosition` `Infinity` 未防御、`GetCover` `File.ReadAllBytes` 未保護・失敗カバー毎呼び出し stat | `randomDepth` スタック追跡・非オーディオチャンネル隔離・`09` 2桁固定・極端 BPM/Ogg 予約ビット防御、`\u200B` 先行正規化、全角区切り/カンマ・null ID・`endPosition` ガード、`ds is null` ガード、`GetCover` I/O `try/catch` および失敗 1秒 stat スロットル |
| C45-3 | `MediaDuration`・`SongOwnershipStore`・`OfflineMode`・`CustomMedia`・`PlayOverlay`・`PlayAssist`・`ModConfig`・`SteamBypassPatches`（ボトルネック/並行性） | `ReadOgg` 毎呼び出し 128KB LOH 割り当て、オンライン `SongOwnershipStore.Record` 毎回 `lock`、`SteamId64` 毎呼び出しパース、`GetCoverSprite` 二重照会および `GetClip` ロック内 `MediaSlot` I/O、`PlayOverlay.FindFont` クールダウン中 IL2CPP 呼び出しおよび `RegisterHit` NaN/フォント再確認/2048px 上限不在、`s_warned`・`PlayAssist.s_overriding`・`Offline.Initialized` 非原子性、`Application.Quit` ログスパムの恐れ | `ArrayPool<byte>.Shared` 適用、ロックフリー高速パスおよび原子遷移（`Interlocked`/`Volatile`）統一、`Init()` 1回 `SteamId64` パース、`GetCoverSprite` 1回照会・`GetClip` ロック外パス照会、`Environment.TickCount64` クールダウン短絡・NaN/上限防御、`ConcurrentDictionary`・`WarnThrottled` 適用 |
| C45-4 | `tools/interop-harness`（`Program`, `ReflectCheck`, `OfflineCheck`, `PureLogicTests`） | `[PatchArgs]` 戻り値型/`Prefix` `__result` `ref`/`__state` 型未検査、`[Diag]` ハンドラ未検査、`[NativeField]` MOD 全体個数未照合、`[GuardKey]` 報告専用 0種未強制、`HookGuard`/`UpdateResilience` 単体テストおよび第45次回帰テスト不在 | 戻り値/`ref`/`__state`/`[Diag]`/`[NativeField]` 検査補強、`[GuardKey]` 報告専用 0種失敗強制、`[ModHelpers]` 単体検証および非オーディオチャンネル/極端 BPM/Ogg 予約ビット回帰テスト追加 |
| C45-5 | `tools/release.ps1`・`.gitignore`・ドキュメント一式 | 検証実行時に空 `dist/` 生成およびローカルタグ/一時ノート整理不在、`.gitignore` LF 混在、`README`/`hooks`/第45次監査・ハーネス数値同期が必要 | `dist/` 生成を `-Publish` 後ろへ移動およびローカルタグ検査・一時ファイル整理、CRLF 統一、全ドキュメント v1.5.16 同期 |

確認項目（インゲーム）: `docs/handover/next-steps.md` の第45次項目。

## 第46次（2026-12-09）: セッション・判定パッチ精読 — `custom` カテゴリドナーセット再試行・P.A.T.C.H. null ガード → v1.5.17

対象: `OfflineSession`（443行）・`CustomSongPatches`（448行）全数精読（10回連続監査の第1回、回ごとにファイル束を分けて精読）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Layout]` 416・`[Body]` 611・`[GuardKey]` 報告専用 0 含む全項目失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C46-1 | `SongCategoryResourceCollection_GetDataSet_Patch` | カテゴリ UI が `all` リソースより先に描画されるとドナーセットなしで作ったセット（背景・色なし）を `s_dataSet` に永久キャッシュ → custom ラベルが実行中ずっと空板 | `s_lastCreateHadDonor` でドナー有無を記録、なければ 2秒間隔最大 5回再生成（失敗時は前セット維持） |
| C46-2 | `OfflineSession.ComputeMastery` | `patternInfo` が null なら `MasteryV2Formula.CalcFromPatternInfo` が NRE → 非バインディング例外のためリザルトごとに警告 | null なら 0 |
| C46-3 | `SongInfo_IsNewSongMarkTarget_Patch` | キー `"EncryptedBool"` 文字列リテラル 2か所（ルール 6: キーは const 1か所） | `const string Hook` |

確認のみで直さなかった点:
- `SendGameEnd` でカスタム曲なのにフック自体が止まっている場合、`__result` をデフォルト値（`default(UniTask)`）にして純正を止める。リザルト画面が異常になり得るがカスタムスコアをサーバーに送らないことが優先のため維持。
- `PatternPlayer.DetermineRunning` 保留フラグはメイン・入力の 2スレッドが同時に立てたり消したりし得るが、実際の終了信号を消しても次回呼び出し（`CurrentTime >= EndAt`）でゲームが立て直すため自己回復する。

## 第47次（2026-12-09）: `CustomSongs` 精読 — 曲一覧重複注入防止・破損譜面フォールバック → v1.5.18

対象: `CustomSongs.cs`（1,041行）全数精読（10回連続監査の第2回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Guarded]` 102・`[Layout]` 417・`[Body]` 614・`[GuardKey]` 報告専用 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C47-1 | `Inject` | 「既に注入済み」判定が譜面リストのみ見ている。譜面リストのみ再構成されると曲リスト（`SongInfoCollection`）に同じカスタム `SongInfo` が重複追加される | 注入時に 1回曲リストの `hwa_` ID を集め（`ReadExistingCustomIds`、`[Guarded]`）あれば `SongInfo` 追加省略 |
| C47-2 | `PrepareChart(byte[]…)` | custom JSON パース失敗時に壊れたバイトをそのまま返却 → ゲーム `PatternParser` がロード中に例外 | ベース譜面の `MakeFirstNoteChart` テンプレートで代替（テンプレートも失敗すればベース譜面） |
| C47-3 | `Scan` | `.git` 等の隠しフォルダが空曲として登録され番号・一覧を占有 | `.` で始まるフォルダ除外 |
| C47-4 | `CustomSong.Load` | 難易度 10個超過分が警告なしで欠落 | 除外一覧とともに警告 |

確認のみで直さなかった点: `MediaSlot` の 5秒 TTL は複数スレッドが同時に期限切れを見るとディスク照会が重複し得るが `File.Exists` 数回なので無視。

## 第48次（2026-12-09）: `BmsConverter` 精読 — 2P チャンネルフォールバック・`PLAYLEVEL` 表記 → v1.5.19

対象: `BmsConverter.cs`（730行）全数精読（10回連続監査の第3回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 2種含む失敗 0、`[Layout]` 418）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C48-1 | `Convert` レーン自動選択 | デフォルト順が 1P チャンネルのみのため 2P 側にのみ配置した譜面は全ノートが「無視したオブジェクト」に落ちる（ノート 0個） | 1P レーンが 0個のときのみ 2P 順へフォールバック + 警告 |
| C48-2 | `TryPlayLevel` | 整数・実数表記のみ認定 → `12+`・`Lv.7`・`★5` がレベル 1 | 最初の数字塊（最大 6桁、前が `-` なら拒否）を 1〜99 へ |

確認のみで直さなかった点:
- ヘッダのみ読む際（`ParseHeader`）もファイル全体を読む。BMS はヘッダがデータの後に来ても有効なため早期終了しない。
- `info.txt` の未知キーも `TryPlayLevel` でレベル候補になるが、難易度名と同じキーしか使わないため影響なし。
- ハーネスソース編集時にシェル heredoc 内の `'\n'` が実改行に変わり CS1010 が出た（スクリプトファイルで回避）。

## 第49次（2026-12-09）: `PlayOverlay` 精読 — フォーカス喪失時キービューア固着・入力スレッド IL2CPP 呼び出し除去 → v1.5.20

対象: `PlayOverlay.cs`（888行）全数精読（10回連続監査の第4回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Layout]` 420・`[Body]` 615）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C49-1 | キービューア押下状態 | フォーカスを失うと離鍵入力が来ず枠が押されたまま固着 | `CheckFocus`: `RecheckFrames`（30）ごとに `Application.isFocused` を読み失った瞬間に `s_pressed` 全解除 |
| C49-2 | `ProcessInputEvent` Prefix（入力スレッド） | キーイベントごとに `player.LineMode` `runtime_invoke` | `s_boundPlayer`（ポインタ）一致時は省略、`Reset` でクリア |

確認のみで直さなかった点:
- 判定ティック期限切れは `Time.time` 基準のため一時停止中はティックが消えない（ポーズ画面で最後の判定を見られるため維持）。
- `OverlayScale` を頻繁に変えると図形スプライトキャッシュが最大 128個まで溜まる（超過時一括破棄、既存動作）。

## 第50次（2026-12-09）: `CustomMedia`・`MediaDuration` 精読 — フラグメント MP4 長さ・`byteRate` 0 WAV → v1.5.21

対象: `CustomMedia.cs`（595行）・`MediaDuration.cs`（251行）全数精読（10回連続監査の第5回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 新規 2件含む失敗 0、`[Body]` 616）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C50-1 | `MediaDuration.ReadMp4` | フラグメント MP4 は `mvhd.duration` が 0 または未定（全ビット 1）→ null → `endPosition` 延長失敗 | `ReadMehdDuration`: `moov/mvex/mehd` の `fragment_duration` を同一 timescale で使用 |
| C50-2 | `MediaDuration.ReadWav` | `byteRate` 0 の WAV → 長さ null | `sampleRate × blockAlign` フォールバック |

確認のみで直さなかった点:
- `SoundData.FromHEAudioClip` Prefix はカスタム曲選択中の効果音ごとに `audioClip.name`（IL2CPP 文字列）を読む。クリップポインタでキャッシュすると Addressables 解放後のポインタ再利用時に誤認の恐れがあるため維持。
- カバーは原解像度のままテクスチャ化する（24個 LRU）。4K カバーを多用すると VRAM が増えるが縮小経路（GPU コピー）はインターオプ危険が大きいため保留。
- `VideoPlayer.url` に `#`・`%` を含むパスを渡した際の挙動は実機未確認。

## 第51次（2026-12-09）: オフライン系列精読 — 反復エラーによる終了永久遮断解消 → v1.5.22

対象: `OfflineMode.cs`（210行）・`SongOwnershipStore.cs`（79行）・`SteamBypassPatches.cs`（1,146行）・`CurtainBypassPatches.cs`（277行）精読（10回連続監査の第6回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Offline]` 44ゲート含む失敗 0）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C51-1 | `Offline.ShouldBlockQuit` | `APIServerError`・`ShowErrorForCode` 等非致命エラーバイパスも `NoteBlockedError` で 15秒窓を更新 → オフライン選曲画面のように API 失敗が周期的だとメニュー終了がずっと遮断 | 遮断された `Quit` 時刻を記憶し 1.5〜15秒以内の再要求は許可（ゲームのエラー終了は 1回呼び出し、ユーザーは再度押す） |

確認のみで直さなかった点:
- どのエラーポップアップが実際に終了へ繋がるかは ISIL で確認しようとしたがこのゲームの ISIL ダンプがない（`ModdingSupportTool dump-isil` 未実行）。そのため `NoteBlockedError` 呼び出し対象を減らす代わりに再要求許可で解決。
- `StoryManager.IsStoryRead` はオフラインで全ストーリーを既読として返す（プロローグスキップ設計、既存動作）。
- カーテン整理・`SongOwnershipStore` は問題なし。

## 第52次（2026-12-09）: `ModConfig`・`EncodingHelper`・`TextSanitizer` 精読 — 設定行末コメント・全角区切り → v1.5.23

対象: `ModConfig.cs`（341行）・`EncodingHelper.cs`（231行）・`TextSanitizer.cs`（105行）全数精読（10回連続監査の第7回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C52-1 | `ModConfig.Load` | `キー=値 # 説明` 形式が値解釈失敗 → デフォルト値 | `StripInlineComment`: 空白/タブ後ろの `#`・`//` から除去 |
| C52-2 | `ModConfig.Load` | 区切りが `=` のみ → `AutoPlay＝1` 無視 | `=`・`＝` 両方 |
| C52-3 | `OfflineNickname` | 特殊空白・引用符未正規化 | `TextSanitizer.Sanitize` 後 32文字制限 |

確認のみで直さなかった点:
- `StripInlineComment` はハーネス単体テストを入れていない: `ModConfig` 静的初期化が Unity `Color` コンストラクタ（IL2CPP）を呼びハーネス（純粋 .NET）で型初期化に失敗する。
- `EncodingHelper`: 壊れたバイト 1個で候補から落ちる厳格採点、全部無効なら CP949 — 既存設計維持。`TextSanitizer`: 問題なし。
- シェル heredoc が `'\t'` を実タブに置換する事象が再発（第48次の `'\n'` と同原因、スクリプトファイルで回避）。

## 第53次（2026-12-09）: インフラ層精読 — 保存フォールバック警告反復除去 → v1.5.24

対象: `HookGuard`（133行）・`UpdateResilience`（256行）・`NativeAccess`（145行）・`InteropNames`（250行）・`SafePatcher`（53行）・`ModHealth`（209行）・`JsonMapFile`（120行）・`Core`（57行）精読（10回連続監査の第8回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C53-1 | `JsonMapFile.Write` フォールバック | `File.Replace` 不可ボリュームで保存ごとに同じ警告（所有記録は変更 3秒後ごとに保存） | `s_replaceWarned`（書込ロック内）でパスごとに 1回 |

確認のみで直さなかった点（この層は第45次までの監査で概ね整っており今回見つかった実欠陥は 1件のみ）:
- `NativeField` は 1クラスのみキャッシュする。異なるクラスのオブジェクトが交互に来ると毎回フィールドを再探索するが、対象（`SongInfo`・`PatternInfo`）に派生クラスがないため実際には起きない。
- `HookGuard` の非バインディング例外警告キーにメッセージが入り最大 512種まで残り得る（上限あり、維持）。
- `ModHealth.LogBuildId` は `GameRoot\..\..\appmanifest_3430470.acf` のみ見る。コピー環境は `GameAssembly.dll` サイズ指紋が補完する。

## 第54次（2026-12-09）: `CustomCharts`・`AddressableKeyRedirect`・`PlayAssist`・`DiagnosticPatches` 精読 — 難易度別譜面キャッシュ → v1.5.25

対象: `CustomCharts.cs`（393行）・`AddressableKeyRedirect.cs`（182行）・`PlayAssist.cs`（277行）・`DiagnosticPatches.cs`（85行）精読（10回連続監査の第9回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C54-1 | `CustomCharts.Process` キャッシュ | キーがファイルパスのみ。`FindFor` の「最初の BMS」フォールバック・`chart.json` 共用ファイルを複数難易度が共有するとベース譜面（難易度別ベースパターン）が異なるのに最初の結果を再利用 | `CacheKey(path, chart)` = パス + `GameDifficulty` |

確認のみで直さなかった点:
- `IResourceLocator.Locate` Prefix はカスタムキーごとに `FindIdIn`・`Replace`・`ManagedStringToIl2Cpp` を新規実行する。曲開始あたり数十件でキャッシュ利得が小さく、IL2CPP 文字列ポインタは GC ルートなしでキャッシュできないため維持。
- `PlayAssist`: 判定バーはオールパーフェクト強制前の元判定を表示する（意図）。オートプレイ復元・保存経路は問題なし。
- `DiagnosticPatches`: 問題なし。

## 第55次（2026-12-09）: ハーネス・リリーススクリプト・ドキュメント精読 — 配布直後アセット検証・10回連続監査まとめ → v1.5.26

対象: `tools/release.ps1`（98行）、`tools/interop-harness`（4ファイル 2,527行）、`AGENTS.md`・`docs/handover/*`・`PROGRESS.md`・`CHANGELOG.md`（10回連続監査の第10回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0、`release.ps1` PowerShell 構文解析エラー 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C55-1 | `release.ps1 -Publish` | `gh release create` 成功後にアセットを確認しない（これまでは別途手動確認） | `gh release view --json assets` でアセット存在・サイズ照合、異なれば失敗 |
| C55-2 | `docs/handover/next-steps.md` | 第51次で ISIL ダンプがなく保留した調査が未記録 | ダンプコマンドと確認すべきメソッドを次ステップに記録 |

### 第46〜55次要約
| 回次 | バージョン | 要点 |
|---|---|---|
| 46 | 1.5.17 | `custom` カテゴリドナーセット再試行、P.A.T.C.H. null ガード |
| 47 | 1.5.18 | カスタム `SongInfo` 重複注入防止、破損譜面 → 初ノートテンプレート |
| 48 | 1.5.19 | BMS 2P チャンネルフォールバック、`PLAYLEVEL` `12+`・`Lv.7` |
| 49 | 1.5.20 | キービューアフォーカス喪失固着、入力スレッド `LineMode` 呼び出し除去 |
| 50 | 1.5.21 | フラグメント MP4（`mehd`）・`byteRate` 0 WAV 長さ |
| 51 | 1.5.22 | オフラインメニュー終了永久遮断 → 再要求許可 |
| 52 | 1.5.23 | config 行末コメント・全角 `＝` |
| 53 | 1.5.24 | 保存フォールバック警告反復除去 |
| 54 | 1.5.25 | 譜面変換キャッシュキーに難易度 |
| 55 | 1.5.26 | 配布直後アセット検証 |

第45次までの監査によりインフラ層（第53次）の実欠陥は 1件のみだった。残存リスクの大部分はインゲーム実機確認項目である（`next-steps.md` 第46〜54次）。

## 第56次（2026-12-10）: `CustomSongs` 精読 — `info.txt` キーの特殊空白 → v1.5.27

対象: `CustomSongs.cs`（1,088行）全数精読（第56〜65次 10回連続監査の第1回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C56-1 | `CustomSong.Load` キー正規化 | `Replace(" ", "")` のみのためタブ・全角空白・NBSP・ZWSP が混じったキー（`곡　제목`）がどの `case` にも合わず値が警告なしで捨てられる（IME で書いた中国語・日本語 `info.txt` で頻発） | `TextSanitizer.NormalizeKey`（ハーネスがリンクする純粋ファイルに配置）: `char.IsWhiteSpace`・U+200B・U+FEFF 除去 + 小文字 |
| C56-2 | ハーネス | 回次ごとの純粋ロジック回帰を入れる場所がテストごとに散在 | `PureLogicTests.TestAuditRegressions` 新設（以後の回次がここに積む） |

確認のみで直さなかった点:
- `info.txt` 値の行末コメント（`bpm = 180 # main`）は剥がさない: タイトル・アーティストに `#` が正常に入り得るため（`Song #2`）、`config.txt`（第52次）と同じルールを適用するとタイトルが切れる。
- `CustomSong.Load`・`Scan` ログが難易度ごとに `BmsConverter.FindFor`（フォルダ列挙）を 2回呼ぶ。起動時 1回のみのため維持。
- `Inject` の「既に注入」確認は最初の譜面番号 1つのみ見る。最初の曲が消された場合は `Scan` が起動時 1回のみのため実行中には起きない。
- シェル heredoc が `\t`・ZWSP を実文字に変えてしまう問題が再発（第48・52次と同原因）。エスケープを含むコードはファイルに書いたスクリプトで投入する。

## 第57次（2026-12-10）: `ModConfig`・`CustomSongPatches` 精読 — 設定キー空白・全角空白コメント・カテゴリログ反復 → v1.5.28

対象: `ModConfig.cs`（359行）・`CustomSongPatches.cs`（478行）精読（第56〜65次 10回連続監査の第2回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C57-1 | `ModConfig.Apply` | `key.ToLowerInvariant()` のみのため `Auto Play`・`OfflineMode　`（キー内・末尾の全角空白は `Trim` が消すがキー内空白は残る）が未知キーとして無視 | `TextSanitizer.NormalizeKey`（第56次）で比較、警告文言は元のキー |
| C57-2 | `StripInlineComment` | コメント前空白として `' '`・`'\t'` のみ認定 → IME 全角空白後ろの `#` は値の一部 | `char.IsWhiteSpace`。関数を `TextSanitizer` へ移しハーネステスト 7件（第52次未検証解消） |
| C57-3 | `CategoryCacheFactory_CreateAll_Patch.AddCategory` | `CreateAll` が選曲画面進入ごとに新リストを作り追加ログ + カテゴリ一覧（キャッシュごとに `GetType().Name`・`SongCategoryKey` ゲッター）が進入ごと反復 | 実行あたり初回 + `DiagnosticLogs=1` 時のみ |

確認のみで直さなかった点:
- `DetermineRunning` 保留: 長さを読めない（0）なら `EndAt` が負数のため保留しない — 1ノートテンプレート曲が早く終わり得るが曲が止まらない安全な方向のため維持。
- `GetDataSet` ドナーセット再試行（第46次）・`IsLock`/`IsNewSongMarkTarget` 共有キー `EncryptedBool`: 問題なし。

## 第58次（2026-12-10）: `BmsConverter` 精読 — 非オーディオチャンネル値の `#WAV` 誤解釈 → v1.5.29

対象: `BmsConverter.cs`（755行）全数精読（第56〜65次 10回連続監査の第3回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（回帰テスト: チャンネル判定 20件 + BGA レイヤー2・地雷混在 BMS 変換 1件）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C58-1 | `IsNonAudioChannel` | 03・04・06・07・08・09 のみ非オーディオとみなし `0A`（BGA レイヤー2）・`0B〜0E`（不透明度）・`D1〜E9`（地雷、値 = ダメージ）・`SC` 等は `#WAV` 番号と解釈 → BGM 開始判定（`isMusic`）・ピッチノート（`Role.Pitch` はレーン無関係追加）が汚染 | オーディオチャンネル = `01` または先頭文字 `1〜6`（1x・2x ノート、3x・4x 透明、5x・6x LN）のみ、残りはすべて非オーディオ |

確認のみで直さなかった点:
- ヘッダ区切りは半角空白・タブのみ（`#TITLE　曲名` は無視）。BMS 仕様上区切りが半角空白であり、全角空白を入れると `#TITLE曲` のような詰めたヘッダと区別できないため維持。
- `#EXBPMxx`（LR2 拡張）は読まない。使う譜面が稀で同じ値が通常 `#BPMxx` にも入っている。
- 透明ノート（3x・4x）はレーンにないため `無視したオブジェクト` として数える（意図）。

## 第59次（2026-12-10）: `CustomMedia`・`MediaDuration` 精読 — カバー読取失敗反復 → v1.5.30

対象: `CustomMedia.cs`（595行）・`MediaDuration.cs`（285行）精読（第56〜65次 10回連続監査の第4回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C59-1 | `CustomMedia.GetCover` | `File.ReadAllBytes` 失敗は `s_failedCovers` に記録されず（デコード失敗のみ記録）`GetCoverSprite` 呼び出しごとに stat + 全読取 + 警告 — ロックされたカバー 1枚で選曲画面フレームごとにディスク I/O・ログ暴走 | 失敗リストに `ReadFailedStamp(0,-2)` として記録 → 既存 1秒スロットル適用、スタンプが実ファイルと異なるため 1秒後再試行（ロック解除時復旧）。警告はパスあたり初回失敗 1回 |

確認のみで直さなかった点:
- `MediaDuration`: Opus（`OpusHead`）Ogg は長さを読めず「Ogg Vorbis/WAV のみ対応」警告が出る。ゲーム `HEAudio` が Opus を再生するか確認できておらず（この環境に `ilspycmd` なし）長さだけ読むよう広げなかった — 再生できない形式に対応しているように見せないため。
- 連結（chained）Ogg は末尾ページ通し番号が先頭ストリームと異なり長さを読めない（稀、警告で判明）。
- `GetClip` 読取失敗も反復警告が出得るが、ベース曲 ID を含むクリップ名のときのみ（プレビュー・曲開始）呼ばれ頻度が低いため維持。

## 第60次（2026-12-10）: `PlayOverlay` 精読 — フォント探索バックオフ・`0.0ms` 表示 → v1.5.31

対象: `PlayOverlay.cs`（915行）全数精読（第56〜65次 10回連続監査の第5回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C60-1 | `FindFont` | フォントが見つからないと 3秒固定クールダウンで `FindObjectOfType<LocalizeTMPFont>`・`FindObjectOfType<TextMeshProUGUI>`（シーン全体走査）をプレイ中ずっと反復 → 周期的フレーム引っ掛かり | 失敗ごとに間隔 2倍（3s → 6 → 12 → … 最大 60s）、見つかれば 3s へ初期化 |
| C60-2 | 判定ラベル | 表示値 0.0ms を `displayMs >= 0` で FAST・`+` 扱い | `> 0` FAST、`< 0` SLOW、0 なら `JUST`（符号なし） |

確認のみで直さなかった点:
- キービューア色は枠状態が変わったときのみ塗り直すためプレイ途中で設定を変えても次回押下から反映される。設定は曲開始ごとに読み直し `Reset` が描画キャッシュを空にするため実使用上問題なし。
- `ClearShapeSpritesIfFull` が使用中スプライトを破棄し得るが同関数が `s_barLayoutValid=false` で次フレームに再割り当てする（1フレーム四角表示、128種超過時のみ）。
- 第17・21・44・49次ルール（毎フレーム IL2CPP 呼び出し禁止、120フレーム連続エラー遮断、フォーカス喪失解除）はそのまま守られている。

## 第61次（2026-12-10）: `SteamBypassPatches` 精読 — プロローグスキップ失敗時無限待機 → v1.5.32

対象: `SteamBypassPatches.cs`（1,146行）精読（第56〜65次 10回連続監査の第6回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Offline]` 44件・`[GuardKey]` 整合）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C61-1 | `TitleDirector_LoadPrologueScene_Patch` | `LoadNextScene("MainMenu")` が失敗またはキー無効でも純正をスキップし `UniTask.CompletedTask` 返却 → どのシーンもロードされずタイトルで永久停止（オフライン保存原則「単純完了返却禁止 = 無限待機防御」違反） | `TryLoadNextScene` が bool を返し、遷移を要求したときのみ純正省略。失敗時は `LogOnce` 後純正（プロローグ）実行 |

確認のみで直さなかった点:
- `StorySequenceDirector.AskTutorialAndProceed` も完了のみ返す。名前上「尋ねて進行」だが第28次実機でオフライン起動が確認されており、ダンプに本体がなく「進行」がこのメソッド内にあるか静的に確認できない → ISIL ダンプ確保後確認（`next-steps` 第55次項目と併せて）。
- `LoginSurface.CreateOutcome` リフレクションフォールバックが全失敗すると `Success(null)` を返す。直接経路（`new LoginOutcome(true, ニックネーム, true)`）がハーネス `[Guarded]` で検証され、フォールバックまで壊れるケースはアップデート後再ビルド段階で露呈する。
- `IsStoryRead` は全ストーリーを既読として返す（オフライン専用、サーバー進行度なし） — 既存設計維持。

## 第62次（2026-12-10）: オフライン系列精読 — ロックされた記録ファイル上書き（データ消失） → v1.5.33

対象: `OfflineSession.cs`（444行）・`OfflineMode.cs`（228行）・`CurtainBypassPatches.cs`（277行）・`SongOwnershipStore.cs`（79行）・`JsonMapFile.cs`（126行）精読（第56〜65次 10回連続監査の第7回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（回帰: 排他ロックファイル → `Unreadable`・`.corrupt` 未生成、`MergeMissing` 優先順位）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C62-1 | `JsonMapFile.LoadWithRecovery` | ロック（I/O エラー）+`.bak` なしが破損と同じ `Reset` として報告され呼び出し側で区別不能 | `LoadResult.Unreadable` 追加（ロックなら `.corrupt` 移動もしない — 既存動作） |
| C62-2 | `SongOwnership.Load/Tick/Flush` | 起動時ロックされた所有記録を空ストアで開始 → オンライン判定数個が記録されると 3秒後 `Flush` がファイル全体をその一部で上書き = 以前所有記録消失 → オフラインで所持曲ロック | `Unreadable` なら `s_pendingMerge`: `Tick` が 5秒ごと `TryRead` → `SongOwnershipStore.MergeMissing`（今回実行記録優先、空判定のみ埋める）。マージ前は `Flush` が書かない |
| C62-3 | `CustomSongs.Scan` | `song_ids.json` ロック時に空マップで番号を振り直し保存 → 既存 `hwa_NNN`・`PatternIndex` が変わる | `Unreadable` なら今回実行のみ仮番号、保存省略 + 警告 |

確認のみで直さなかった点:
- `OfflineSession.SendGameEnd`: フックキー停止状態のカスタム曲は `__result` デフォルト値（完了した null 結果）で純正を止める — 「カスタム曲はいかなる場合もサーバーに送らない」という第45次設計優先。
- `CurtainBypassManager`: 第20次スキャン省略・1秒スロットル正常、`SectionController.Initialize` 防御正常。
- `Offline.ShouldBlockQuit`（第51次再要求許可）・`WarnThrottled`: 問題なし。

## 第63次（2026-12-10）: インフラ層再点検 — フレームループ例外隔離・ロック内ディスク確認除去 → v1.5.34

対象: `Core.cs`・`ModHealth.cs`（209行）・`UpdateResilience.cs`（256行）・`HookGuard.cs`（133行）・`AddressableKeyRedirect.cs`（182行）精読、`docs/hooks.md` と `[HarmonyPatch]` ターゲット 69種記載照合（第56〜65次 10回連続監査の第8回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[Mark]` 4種照合維持）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C63-1 | `Core.OnUpdate` | `SongOwnership.Tick` が隔離されず想定外例外で MelonLoader が毎フレームエラー記録（ログ暴走・フレームコスト） | 段階別 try、失敗時は 5秒休んで再試行、警告 3回まで |
| C63-2 | `ModHealth.ReportPlay` | `song.MusicPath`/`VideoPath`（キャッシュ期限切れ時最大 12回 `File.Exists`）を `s_lock` 内で呼び出し → `Mark`（オーディオ・ロードスレッド）が待機 | ロック内では `s_fired` 4種のみ読みパス確認はロック外 |

確認のみで直さなかった点:
- `docs/hooks.md`: コードの `[HarmonyPatch]` ターゲット 69種（重複除去）がすべて記載されている。
- `UpdateResilience`: フィールド → プロパティ順探索（第11次）・キャッシュ（見つからない結果含む）・enum/`IConvertible` 変換正常。
- `AddressableKeyRedirect.Prefix`: 非カスタムキーはクラスポインタ比較 + ネイティブ接頭辞検査で割り当てなく終了する（第54次判断維持）。

## 第64次（2026-12-10）: テキスト入力層再点検 — エンコーディング検知最終フォールバック → v1.5.35

対象: `CustomCharts.cs`（譜面置換・BMS 変換・キャッシュ）・`EncodingHelper.cs`（231行）精読（第56〜65次 10回連続監査の第9回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0（`[PureLogic]` 失敗 0件、Latin-1 フォールバック・CP949 回帰テスト追加）。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C64-1 | `EncodingHelper.DetectCodePage` | 949/932/936/950 がすべて不可（例: `0xE9` 後ろ ASCII）でも初期値 949 を返し西欧文字が化ける | 全候補不可なら Windows-1252（`Latin1CodePage`） |

確認のみで直さなかった点:
- `CustomCharts`: BMS 変換失敗時 JSON フォールバック、`HasCustomChartFiles` 5秒 TTL、元バイトキャッシュ — 異常なし。
- `EncodingHelper`: UTF-32 BOM を UTF-16 LE より先に検査、厳格 UTF-8 検証（冗長エンコーディング拒否）維持。

## 第65次（2026-12-10）: ハーネス・リリーススクリプト・ドキュメント再点検 — リリースノート BOM・10回連続監査まとめ → v1.5.36

対象: `tools/release.ps1`・`tools/interop-harness`（`PureLogicTests.TestAuditRegressions` 第56〜64次回帰含む）・`AGENTS.md`・`docs/handover/*`（第56〜65次 10回連続監査の第10回）。
検証: Release ビルド警告・エラー 0件、ハーネス終了コード 0、配布直後アセットサイズ照合。**インゲーム実機はこのビルドでは未確認。**

| # | 箇所 | 問題 | 修正 |
|---|---|---|---|
| C65-1 | `release.ps1` リリースノート | PS 5.1 `Set-Content -Encoding utf8` が BOM を付け GitHub リリース本文が U+FEFF で始まる（`gh release view v1.5.35 --json body` で `EF BB BF` 確認） | `[IO.File]::WriteAllText` + `UTF8Encoding($false)` |

確認のみで直さなかった点:
- 公開済みの v1.5.27〜v1.5.35 リリース本文の BOM はそのまま置く（表示に影響なし、公開リリース修正はユーザー確認事項）。
- 第64次コミットタイトルに「`64차 감사 —`」が 2回入った（プッシュ済み履歴のため書き換えない）。
- `release.ps1` スクリプトファイル自体の BOM は PS 5.1 が韓国語文字列を読むのに必要なため維持。

### 第56〜65次要約
| 回次 | バージョン | 要点 |
|---|---|---|
| 56 | 1.5.27 | `info.txt` キーの特殊空白（全角・NBSP・ZWSP）正規化 |
| 57 | 1.5.28 | 設定キー空白・全角空白コメント、カテゴリログ反復 |
| 58 | 1.5.29 | BMS 非オーディオチャンネル（BGA レイヤー・地雷等）`#WAV` 誤解釈 |
| 59 | 1.5.30 | カバー読取失敗反復（スロットル・警告 1回） |
| 60 | 1.5.31 | オーバーレイフォント探索指数バックオフ、`0.0ms` `(JUST)` |
| 61 | 1.5.32 | プロローグスキップ失敗時無限待機 → 純正実行 |
| 62 | 1.5.33 | ロックされた所有記録・曲番号ファイル上書き（データ消失）防止 |
| 63 | 1.5.34 | フレームループ例外隔離、ロック内ディスク確認除去 |
| 64 | 1.5.35 | エンコーディング検知最終フォールバック Windows-1252 |
| 65 | 1.5.36 | リリースノート BOM 除去 |

第56〜65次はすべてオフラインビルド・ハーネスでのみ検証した。残存リスクはインゲーム実機確認項目である（`next-steps.md` 第56〜64次行）。

---

## 第66次（2026-12-10）: スプライト生成メッシュ最適化（`SpriteMeshType.FullRect`） → v1.5.37

対象: `CustomMedia.cs`・`PlayOverlay.cs`。

- **修正:** `CustomMedia.GetCoverSprite` と `PlayOverlay.GetShapeSprite` の `Sprite.Create` に `SpriteMeshType.FullRect` を明示し、`Tight` アルファ輪郭メッシュ計算によるメインスレッド CPU 負荷を除去。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第67次（2026-12-10）: BMS レーン選択 LINQ・重複リスト割り当て除去 → v1.5.38

対象: `BmsConverter.cs`。

- **修正:** `BmsConverter.Convert` のレーンチャンネル選別（`laneChannels`, `DefaultChannelOrder`, `DefaultChannelOrder2P`）から LINQ `Where`/`Select`/`Distinct`/`Take`/`ToList` チェーンを除去し `HashSet` + `CollectMatchedChannels` + `RemoveRange` で単一パス化。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第68次（2026-12-10）: `CustomSongs` スキャン・難易度割当 LINQ 除去 → v1.5.39

対象: `CustomSongs.cs`。

- **修正:** `Scan` のフォルダフィルタ・ソートおよび難易度マッチング（`validDifficulties`・`unmatched`）から LINQ（`Where`/`OrderBy`/`FirstOrDefault`/`ToList`）を直接ループと `List.Sort` へ置換。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第69次（2026-12-10）: BMS 探索 LINQ 除去およびカバーテクスチャ生存検査 → v1.5.40

対象: `BmsConverter.cs`・`CustomMedia.cs`。

- **修正:** `BmsConverter.FindFor` の LINQ チェーンを `List.Sort` 単一パスへ転換、`CustomMedia.GetCoverSprite` キャッシュヒット時に `Sprite.texture` の `WasCollected` 確認追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第70次（2026-12-10）: `BmsConverter`・`CustomSongs` スキャン/ソート LINQ 除去 → v1.5.41

対象: `BmsConverter.cs`・`CustomSongs.cs`。

- **修正:** `BmsConverter.FindFor` の `FirstOrDefault()` をインデックスアクセスへ転換し、`CustomSongs` 難易度一覧パース（`Select`）と `s_songsByIdLengthDesc` ソート（`OrderByDescending`/`ToArray`）を直接ループおよび `Array.Sort` へ置換。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第71次（2026-12-10）: リフレクションフォールバックコンストラクタソート・譜面フォルダ確認 LINQ 除去 → v1.5.42

対象: `OfflineSession.cs`・`SteamBypassPatches.cs`・`CustomCharts.cs`。

- **修正:** `FreeModePlayRecordV2`/`LoginOutcome` 動的コンストラクタフォールバックの `OrderByDescending` を `Array.Sort` へ置換し、`CustomCharts.HasCustomChartFiles` の `.Any()` を `GetEnumerator().MoveNext()` へ転換。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第72次（2026-12-10）: `ModHealth` マニフェストストリーミング・パラメータシグネチャ `StringBuilder` 転換 → v1.5.43

対象: `ModHealth.cs`・`AddressableKeyRedirect.cs`。

- **修正:** `ModHealth.LogBuildId` を `File.ReadLines` 早期終了方式へ変更し、`CheckRequiredPatches` と `AddressableKeyRedirect.Describe` のパラメータ一覧組合せを `StringBuilder` へ転換して LINQ 割り当てを除去。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第73次（2026-12-10）: `CurtainBypassPatches` カーテン整理・Leave ハンドラ共通化 → v1.5.44

対象: `CurtainBypassPatches.cs`。

- **修正:** `DismissInternal` の `AiringCurtain`/`FadingCurtain` 重複整理ループと `HandleLeave` 重複ロジックを `DismissCurtainComponent`/`HandleLeaveComponent` ヘルパーへ統合。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第74次（2026-12-10）: `CustomMedia.GetCover` キャッシュヒット全経路 `Sprite.texture` 生存検査 → v1.5.45

対象: `CustomMedia.cs`。

- **修正:** `IsSpriteAlive` ヘルパーを導入し、`GetCover` の 1秒スロットルヒット・スタンプ一致ヒット・競合確認の 3経路すべてで `Sprite` と `Sprite.texture` の `WasCollected` を一貫検査するよう補強。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第75次（2026-12-10）: `PlayOverlay.ShapeSprite` テクスチャ生存検査および残留スプライト整理 → v1.5.46

対象: `PlayOverlay.cs`。

- **修正:** `ShapeSprite` キャッシュヒット時に `Sprite.texture` の `WasCollected` も併せて確認し、テクスチャが回収されたスプライトは `Destroy` 後キャッシュから除去するよう補強。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第76次（2026-12-10）: `CustomSongPatches` ドナーセット再試行時 `ScriptableObject` リーク防止 → v1.5.47

対象: `CustomSongPatches.cs`。

- **修正:** `SongCategoryResourceCollection.GetDataSet` Postfix で `retryDonor` により `s_dataSet` を差し替える際、既存 `ScriptableObject` を `Destroy` し、`CreateFallback` の `donor` に `WasCollected` 検査を追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第77次（2026-12-10）: `JsonMapFile` ストリームデシリアライズ転換および警告集合上限 → v1.5.48

対象: `JsonMapFile.cs`。

- **修正:** `TryReadCore` を `File.ReadAllText` の代わりに `File.OpenRead` ストリームデシリアライズへ転換して中間文字列割り当てを除去し、`s_replaceWarned` に 128個上限を追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第78次（2026-12-10）: `UpdateResilience` 変換ヘルパー統合およびリフレクションキャッシュ上限 → v1.5.49

対象: `UpdateResilience.cs`。

- **修正:** `ConvertValue`/`TryCast<T>` の重複 enum・`IConvertible` 変換を `TryConvertToUnderlying` へ統合し、`s_propertyCache`/`s_backingCache` に 512個上限を追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第79次（2026-12-10）: `NativeStrings` null ガードおよび `ModConfig` 行トリム最適化 → v1.5.50

対象: `NativeAccess.cs`・`ModConfig.cs`。

- **修正:** `NativeStrings.Contains`/`StartsWith` に `string.IsNullOrEmpty` ガードを追加し、`ModConfig.Load` で BOM なし行の重複 `.Trim()` を除去。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第80次（2026-12-10）: `EncodingHelper` フォールバック例外防御および行リスト初期容量算定 → v1.5.51

対象: `EncodingHelper.cs`。

- **修正:** `TryReadAllLines` の UTF-8 フォールバック経路を `try/catch` で囲み例外漏出を防ぎ、`ReadLinesFromBytes` の `List<string>` 初期容量をバイト長ベースで事前確保。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第81次（2026-12-10）: `BmsConverter`・`CustomSongs` 残存 LINQ 完全除去 → v1.5.52

対象: `BmsConverter.cs`・`CustomSongs.cs`。

- **修正:** `BmsConverter.Convert` の拍子変更小節ソート/レーンログと `CustomSongs.Scan` の譜面要約ログから `OrderBy`/`Select` LINQ を `List.Sort` と `StringBuilder` へ置換。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第82次（2026-12-10）: `PlayOverlay.s_pending` `Queue<HitTick>` O(1) 転換 → v1.5.53

対象: `PlayOverlay.cs`。

- **修正:** `s_pending` を `List<HitTick>` から `Queue<HitTick>(MaxPending)` へ転換し、上限超過時の先頭除去とメインスレッドドレインを O(1) 演算へ改善。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第83次（2026-12-10）: `CustomSongs.Load` `info.txt` 行トリム・`Contains` LINQ 除去および `hooks.md` 同期 → v1.5.54

対象: `CustomSongs.cs`・`docs/hooks.md`。

- **修正:** `CustomSongs.Load` で BOM なし行の重複 `.Trim()` を除去し、`lanes.Contains` の LINQ 比較子オーバーロードを `List<string>.Contains` へ転換、`docs/hooks.md` 検証基準バージョン更新。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第84次（2026-12-10）: `OfflineSession` 重複例外処理整理および監査ドキュメント最新化 → v1.5.55

対象: `OfflineSession.cs`・`AGENTS.md`・`docs/update_resilience_audit.md`。

- **修正:** `BuildLocalRecord` の `EnsureSectionRecords` 重複外側 `try/catch` を除去し、`AGENTS.md` と監査履歴ドキュメントへ第70〜84次要約を反映。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第85次（2026-12-10）: `CustomCharts` IL2CPP ラッパー `WasCollected` ガード補強 → v1.5.56

対象: `CustomCharts.cs`。

- **修正:** `TryGetCustomKey`・`ReadVanillaKey` の `PatternPlayer`/`PatternInfo` と `ProcessPlayer`・`Process`・`TryRewind`・`ReadAll` の `Il2CppSystem.IO.Stream` に `is null || WasCollected` ガードを追加しネイティブ回収後の参照外しを遮断。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第86次（2026-12-10）: `CustomMedia` 音源ホットパスロック除去および `BGAPlayer` `WasCollected` 防御 → v1.5.57

対象: `CustomMedia.cs`。

- **修正:** `SoundData.FromHEAudioClip` の `s_seen.ContainsKey`/`Count` 二重照会を `Volatile.Read(ref s_seenCount)` + 単一 `TryAdd` へ置換し毎音源生成時のバケットロックを除去、`BGAPlayer_SetClip_Patch.Apply` に `bga.WasCollected` ガード追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第87次（2026-12-10）: `CustomSongPatches` `WasCollected` 防御およびログカウンタ最適化 → v1.5.58

対象: `CustomSongPatches.cs`。

- **修正:** `PatternPlayer_DetermineRunning_HoldEnd_Patch` の `TryHold`・`Release`・`CreateState`、`PatternInfo_GetPatternFileName_Patch`、`CategoryCacheFactory_CreateAll_Patch` に `WasCollected` ガードを補強し、`PatternInfo_GetPatternFileName_Patch` の `s_logged.ContainsKey`/`Count` を `Volatile.Read(ref s_loggedCount)` + 単一 `TryAdd` へ改善。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第88次（2026-12-10）: `CustomSongs` `WasCollected` 防御および残存 LINQ/重複照会除去 → v1.5.59

対象: `CustomSongs.cs`。

- **修正:** `OfDirect`・`TryReadCustomOrId`・`Inject` に `WasCollected` ガードを追加し、`Scan` の `idMap.Values.Max()` LINQ をループへ置換、`ResolveSongIdFromPtr` の重複 `ContainsKey` 照会を除去。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第89次（2026-12-10）: `AddressableKeyRedirect` `WasCollected` ガードおよびネイティブ呼び出し順改善 → v1.5.60

対象: `AddressableKeyRedirect.cs`。

- **修正:** `Prefix` の `key == null` を `key is null || key.WasCollected` へ置換し、`Il2CppClassPointerStore<string>.NativeClassPtr` 検査を `il2cpp_object_get_class` 呼び出しより前に行うよう調整。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第90次（2026-12-10）: `SteamBypassPatches` オフラインオブジェクト `WasCollected` 防御 → v1.5.61

対象: `SteamBypassPatches.cs`。

- **修正:** `TrySetupOfflineSession`（`RuntimeDatabase`）・`SetProfileFields`（`UserProfile`）・`EnsureRewardMap`（`RewardManager`）・`TryLoadNextScene`（`TitleDirector`）に `WasCollected` ガードを追加しネイティブ回収後参照外しによるフック無効化を遮断。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第91次（2026-12-10）: `OfflineSession` 結果・譜面オブジェクト `WasCollected` 防御 → v1.5.62

対象: `OfflineSession.cs`。

- **修正:** `SendGameEnd_Patch.Prefix`・`FinalScore`・`EnsureSectionRecords`・`ComputeAccuracy`・`ComputeMastery` に `WasCollected` ガードを追加し回収済み IL2CPP オブジェクト参照外しを遮断。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第92次（2026-12-10）: `OfflineMode` ログホットパスロック除去および `FilePath` キャッシング → v1.5.63

対象: `OfflineMode.cs`。

- **修正:** `Offline.LogOnce` の `s_logged.ContainsKey`/`Count` を `Volatile.Read(ref s_loggedCount)` + 単一 `TryAdd` へ置換し、`LogOnce`/`WarnThrottled` に `string.IsNullOrEmpty(key)` ガード追加および `SongOwnership.FilePath` を `static readonly` としてキャッシング。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第93次（2026-12-10）: `PlayAssist` 設定・判定オブジェクト `WasCollected` 防御 → v1.5.64

対象: `PlayAssist.cs`。

- **修正:** `TryEnableAutoPlayDirect`・`TrySetExtraRaw`・`InGameSettingManager_Save_Patch` の `InGameSettingManager`/`ExtraScheme` および `PatternPlayer_ProcessJudgeResult_Patch.Handle` の `JudgeResult` に `WasCollected` ガードを追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第94次（2026-12-10）: `PlayOverlay` キービューア `WasCollected` 防御および `Vec2`/整理補強 → v1.5.65

対象: `PlayOverlay.cs`。

- **修正:** `HandleInput`・`BindKeys` に `WasCollected` ガードを追加し、`UpdateKeyViewer` の `Vector2.zero`/`one` を `Vec2` へ置換、`ClearShapeSpritesIfFull` の `Destroy` を `try/catch` で保護。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第95次（2026-12-10）: `MediaDuration` WAV `byteRate` オーバーフロー防止およびキャッシュ照会整理 → v1.5.66

対象: `MediaDuration.cs`。

- **修正:** `ReadWav` のフォールバック `byteRate` 計算を `ulong` へ拡張し 32ビット乗算オーバーフローを防ぎ、`Cached` の重複 `ContainsKey` 照会を除去。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第96次（2026-12-10）: `TextSanitizer`・`ModConfig` キー・色パース無割り当て経路改善 → v1.5.67

対象: `TextSanitizer.cs`・`ModConfig.cs`。

- **修正:** `TextSanitizer.NormalizeKey` に既に正規化されたキーを無割り当てで通過させる高速パスを追加し、`ModConfig.ColorOf` の 16進パースを `v[1..]` から `v.AsSpan(1)` へ転換。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第97次（2026-12-10）: `HookGuard`・`UpdateResilience` 空キー/回収オブジェクト防御および警告カウンタ最適化 → v1.5.68

対象: `HookGuard.cs`・`UpdateResilience.cs`。

- **修正:** `HookGuard` の `IsDisabled`/`FailCore` に空キーガードと `Volatile.Read(ref s_warnedCount)` + 単一 `TryAdd` を適用し、`UpdateResilience.SafeSetFieldOrProperty`/`SafeGetFieldOrProperty` に `Il2CppObjectBase.WasCollected` ガードを追加。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第98次（2026-12-10）: `DiagnosticPatches`・`ModHealth` 回収オブジェクトおよび空理由防御 → v1.5.69

対象: `DiagnosticPatches.cs`・`ModHealth.cs`。

- **修正:** `LogUpdatePostProcess`・`LogCustomCategory` の `AbstractPreFilteredCache` および `RawData`/`PostProcessData` に `WasCollected` ガードを追加し、`ModHealth.DisableCustomSongs` に空理由文字列フォールバックを適用。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

---

## 第99次（2026-12-10）: `CurtainBypassPatches`・`JsonMapFile` 防御補強および第85〜99次監査要約最新化 → v1.5.70

対象: `CurtainBypassPatches.cs`・`JsonMapFile.cs`・`AGENTS.md`・`docs/update_resilience_audit.md`。

- **修正:** `CurtainBypassManager.DismissInternal` の `FindObjectsOfType` 配列に `WasCollected` ガードを追加し、`JsonMapFile.Write` に `map == null` ガードを追加、`AGENTS.md` と監査要約表を最新化。
- **検証:** Release ビルド（警告 0）およびオフラインインターオプハーネス全通過。インゲーム実機は未実行。

## 第120〜125次（2026-12-17）: フルコース 5回反復（v1.6.20 → v1.7.0 → v1.7.1）

第120次は単独監査（v1.6.20）、第121〜125次は「フルコース（①監査 ②アップデート耐性 ③ボトルネック ④ドキュメント ⑤ビルド・検証 ⑥清掃 ⑦コミット・プッシュ）」を 5回反復した記録である。リリースは第125次のみ 1回出す。回ごとに前回見ていないファイルを担当し、直すものがなければ「変更なし」として残す。

| 回次 | 対象 | ① 監査・改善 | ② アップデート耐性 | ③ ボトルネック |
|---|---|---|---|---|
| 120 | `PlayOverlay.JudgmentBar`・`CustomMedia`・`PROGRESS.md` | `LoadRanges` null 検査を割り当て前へ、`GetClip` `Song?.MusicPath` ガード | — | `LoadRanges` 不要割り当て除去 |
| 121 | 基盤ファイル（`Core`・`ModConfig`・`JsonMapFile`・`SongOwnershipStore`・`SafePatcher`・`HookGuard`・`ModHealth`・`EncodingHelper`・`TextSanitizer`・`InteropNames`・`NativeAccess`・`UpdateResilience`・`DiagnosticPatches`）・`release.ps1`・`CHANGELOG` | `ModConfig.Text` 32文字切り詰めがサロゲートペアを真っ二つにしていた問題を修正、`[1.7.0]` ロールオーバー理由文言訂正 | 変更なし（ビルド指紋・マニフェスト二重確認・`[Guarded]` 事前 JIT 装備済み） | 変更なし（ガード・キャッシュ経路ともロックフリー/無割り当て確認） |
| 122 | BMS・譜面・メディア（`BmsConverter`・`BmsConverter.Convert`・`CustomCharts`・`MediaDuration`・`CustomSongModel`）・`README` info.txt 表 | `#LNOBJ` がホールド前の単ノートをホールド越しに伸ばしていた問題を修正、前ノートのない `#LNOBJ` もペアなしオブジェクトとして集計、回帰テスト `BmsLnObjAfterHold` 追加 | 変更なし（変換器はゲーム型無関係、`CustomCharts` のゲームメンバーアクセスは既に `[Guarded]` 2種で隔離済み） | 変更なし（変換結果は譜面・音源・映像スタンプ + 難易度キーでキャッシュ、通常曲は 5秒 TTL フォルダ確認で短絡） |
| 123 | カスタム曲注入・メディア・キー置換（`CustomSongs`・`CustomSongs.Injection`・`CustomSongPatches`・`CustomMedia`・`CustomMedia.Patches`・`AddressableKeyRedirect`） | `Inject` の「既に注入済み」判定を初曲初譜面 1つ → 登録済みカスタム譜面番号全体へ拡張（初譜面が難易度キーを取れないと一覧再構成時に残り譜面が重複注入され得た）、譜面リスト要素 null・回収ガード | ハーネス `[Catalog]` 新設: Addressables `catalog.bin` でベース譜面ファイル名（`BasePatternKey`）存在・公式キーの `hwa_`+数字不在を確認（名前を故意に変え失敗 2件・終了コード 1 確認） | 変更なし（`Locate` は UTF-16 ネイティブ接頭辞短絡、カバー・音源は LRU + スタンプキャッシュ、`FindIdIn` はカスタムキーでのみ曲数分 `IndexOf`） |
| 124 | オフライン層（`OfflineMode`・`OfflineSession`・`SteamBypassPatches`・`.Endpoints`・`.GameFlow`・`CurtainBypassPatches`） | `Application.Quit` 遮断警告の「2秒後に再度押してください」案内が 2回押し許可のないブート分岐でも出ていたのを分岐別案内に修正、`LoginOutcome` 生成全失敗時の無ログ null → 警告 1回 | ハーネス `[Scene]` 新設: プロローグスキップ対象シーン名を定数 `MainMenuScene` に抜き `globalgamemanagers` ビルドシーン一覧にあるか確認（名前を故意に変え失敗・終了コード 1 確認） | 変更なし（エラーポップアップ警告はキーあたり 10秒スロットル、カーテンスキャンはシーン遷移信号 + 1秒スロットル、所有記録保存は 3秒遅延メインスレッド） |
| 125 | プレイ補助・オーバーレイ（`PlayAssist`・`PlayOverlay`・`.JudgmentBar`・`.KeyViewer`）・ハーネス（`OfflineCheck`・`ReflectCheck`）・csproj・`release.ps1` → **v1.7.1 配布** | ハーネス `[Offline]` がゲート呼び出しを IL どこからでも探していたのを「最初のメソッド呼び出しがゲート」に絞り込み（ルール 8 の「1行目」通り、ゲート前に呼び出しを入れ失敗・終了コード 1 確認）。`PlayAssist`・`PlayOverlay` は変更なし | 変更なし（`JudgmentTimingMap` アンボクシングは sanity 検査 + デフォルトフォールバック、キー配列は `[Guarded]` `BindKeys`） | 変更なし（オーバーレイは配置・文字変更時のみ IL2CPP 設定、待機判定がなければ `Time.time` も省略） |

### 第100〜119次要約（2026-12-16、マイナーバージョンロールオーバー v1.6.0〜v1.6.19）
| 回次 | バージョン | 要点 |
|---|---|---|
| 100 | 1.6.0 | `BmsConverter` 3桁 `#BPMxxx` チャンネル `08` 先頭 `"000"` 幅判別バグ修正、LINQ 除去および回帰テスト追加 |
| 101 | 1.6.1 | `CustomSongs` ロックフリーカウンタ・`SongIdMapPath` キャッシングおよび `CustomSongs.Injection` `WasCollected` ガード補強 |
| 102 | 1.6.2 | `CustomChart.Key` 遅延キャッシング・`CustomSong` LINQ 除去および `CustomCharts` 空ストリーム/`WasCollected` ガード |
| 103 | 1.6.3 | `CustomMedia` 空パス/`WasCollected`/`Sprite.Create` テクスチャリーク防御および `afterDispose` `WasCollected` ガード |
| 104 | 1.6.4 | `CustomSongPatches` ドナーセット・配列・カテゴリ走査 `WasCollected` ガード補強および Unity `==`/`!=` 呼び出し除去 |
| 105 | 1.6.5 | `OfflineSession` `SendGameEnd`・`SectionRecords`・`Snapshot`・`Response` `WasCollected` ガード補強 |
| 106 | 1.6.6 | `Offline.WarnThrottled` ロックフリーカウンタ転換および `SongOwnership` 空キー・空辞書短絡 |
| 107 | 1.6.7 | `SteamBypassPatches` `RuntimeDatabase` リアクティブプロパティ単一照会・`WasCollected` ガードおよび未使用 `using` 整理 |
| 108 | 1.6.8 | `SteamBypassPatches.Endpoints` `LoginOutcome`/`UserProfile` `WasCollected` ガードおよび未使用 `using` 整理 |
| 109 | 1.6.9 | `SteamBypassPatches.GameFlow` `RewardManager` `WasCollected` ガード、`TutorialLauncher` `Offline.LogOnce` 統一および `using` 整理 |
| 110 | 1.6.10 | `AddressableKeyRedirect` リダイレクトログ ロックフリーカウンタ転換および `SectionController` `WasCollected` ガード |
| 111 | 1.6.11 | `PlayOverlay` ロックフリー `WarnOnce`・`Vec2` 転換および `DestroyRoot`・TMP フォント探索 `WasCollected` ガード |
| 112 | 1.6.12 | `PlayOverlay.JudgmentBar`・`KeyViewer` `WasCollected`/テクスチャリーク防御および未使用 `using` 整理 |
| 113 | 1.6.13 | `ModConfig.FilePath` キャッシング・ロックフリー `WarnOnce` 転換および `PlayAssist.ForcePerfect` `WasCollected` ガード |
| 114 | 1.6.14 | `UpdateResilience` ロックフリーキャッシュ・`WrapAction` `WasCollected`、`HookGuard` 無割り当て `Disabled`・null 防御、`NativeField` 空理由フォールバック |
| 115 | 1.6.15 | `ModHealth` 正規表現事前コンパイル・`ReportPlay` 遅延割り当て、`SafePatcher`・`DiagnosticPatches` 防御補強 |
| 116 | 1.6.16 | `MediaDuration` ロックフリーキャッシュ、`InteropNames` `Span` 無割り当て・null ガード、`EncodingHelper`・`JsonMapFile` 空入力ガード |
| 117 | 1.6.17 | `tools/release.ps1` パッチバージョン 50 以上マイナーロールオーバーガード追加および `Core.OnApplicationQuit` `InPlay` 解除 |
| 118 | 1.6.18 | オフラインハーネス（`PureLogicTests`・`Program.ModChecks`）空入力・null 例外回帰テスト補強 |
| 119 | 1.6.19 | 全ドキュメント（`AGENTS.md`・`docs/handover/`・`docs/hooks.md`・`docs/chart_format.md`・`docs/update_resilience_audit.md`）最新化および最終整理 |

### 第85〜99次要約
| 回次 | バージョン | 要点 |
|---|---|---|
| 85 | 1.5.56 | `CustomCharts` IL2CPP ラッパー（`PatternPlayer`/`PatternInfo`/`Stream`）`WasCollected` ガード補強 |
| 86 | 1.5.57 | `CustomMedia` 音源ホットパス `ConcurrentDictionary.Count` ロック除去および `BGAPlayer` `WasCollected` 防御 |
| 87 | 1.5.58 | `CustomSongPatches` `DetermineRunning`・`CreateAll` `WasCollected` 防御およびログカウンタ最適化 |
| 88 | 1.5.59 | `CustomSongs` `WasCollected` 防御および `Scan` LINQ/キャッシュ重複照会除去 |
| 89 | 1.5.60 | `AddressableKeyRedirect` `key` `WasCollected` ガードおよび `NativeClassPtr` 呼び出し順改善 |
| 90 | 1.5.61 | `SteamBypassPatches` オフラインオブジェクト（`RuntimeDatabase`/`UserProfile`/`RewardManager`/`TitleDirector`）`WasCollected` 防御 |
| 91 | 1.5.62 | `OfflineSession` 結果・譜面オブジェクト `WasCollected` 防御 |
| 92 | 1.5.63 | `Offline.LogOnce` ホットパスロック除去、空キーガードおよび `SongOwnership.FilePath` キャッシング |
| 93 | 1.5.64 | `PlayAssist` 設定・判定オブジェクト `WasCollected` 防御 |
| 94 | 1.5.65 | `PlayOverlay` キービューア `WasCollected` 防御、`Vec2` 転換およびスプライト整理例外防御 |
| 95 | 1.5.66 | `MediaDuration` WAV `byteRate` `ulong` オーバーフロー防止およびキャッシュ重複照会除去 |
| 96 | 1.5.67 | `TextSanitizer.NormalizeKey` 無割り当て高速パスおよび `ModConfig.ColorOf` `AsSpan` 転換 |
| 97 | 1.5.68 | `HookGuard` 空キー/警告カウンタ最適化および `UpdateResilience` `WasCollected` 早期返却 |
| 98 | 1.5.69 | `DiagnosticPatches` `WasCollected` 防御および `ModHealth.DisableCustomSongs` 空理由フォールバック |
| 99 | 1.5.70 | `CurtainBypassPatches` 配列 `WasCollected` ガード、`JsonMapFile.Write` null マップ防御およびドキュメント最新化 |

### 第70〜84次要約
| 回次 | バージョン | 要点 |
|---|---|---|
| 70 | 1.5.41 | `BmsConverter.FindFor`/`CustomSongs` スキャン・ソート LINQ 除去 |
| 71 | 1.5.42 | `OfflineSession`/`SteamBypassPatches` コンストラクタソート・`CustomCharts` フォルダ確認 LINQ 除去 |
| 72 | 1.5.43 | `ModHealth` マニフェストストリーミング読取・パラメータシグネチャ `StringBuilder` 転換 |
| 73 | 1.5.44 | `CurtainBypassPatches` カーテン整理・Leave ハンドラ共通化 |
| 74 | 1.5.45 | `CustomMedia.GetCover` キャッシュヒット全経路 `Sprite.texture` 生存検査統一 |
| 75 | 1.5.46 | `PlayOverlay.ShapeSprite` テクスチャ生存検査および残留スプライト整理 |
| 76 | 1.5.47 | `CustomSongPatches` ドナーセット再試行 `ScriptableObject` リーク防止 |
| 77 | 1.5.48 | `JsonMapFile` ストリームデシリアライズ転換および警告集合上限 |
| 78 | 1.5.49 | `UpdateResilience` 変換ヘルパー統合およびリフレクションキャッシュ上限 |
| 79 | 1.5.50 | `NativeStrings` null ガードおよび `ModConfig` 行トリム最適化 |
| 80 | 1.5.51 | `EncodingHelper` UTF-8 フォールバック例外防御および行リスト初期容量算定 |
| 81 | 1.5.52 | `BmsConverter`/`CustomSongs` 残存 LINQ 完全除去 |
| 82 | 1.5.53 | `PlayOverlay.s_pending` `Queue<HitTick>` O(1) 転換 |
| 83 | 1.5.54 | `CustomSongs.Load` 行トリム・`Contains` LINQ 除去および `hooks.md` 同期 |
| 84 | 1.5.55 | `OfflineSession` 重複 `try/catch` 整理および `AGENTS.md`・監査要約最新化 |

## ゲームアップデート後の確認手順

1. MelonLoader がインターオプを再生成したか見る。
2. MOD を再ビルドする。名前・シグネチャ変更はほとんど**コンパイルエラー**として現れる。
3. `Latest.log` で `[Health]` 行を見る: ビルド ID、`GameAssembly.dll` ファイル指紋（マニフェストが偽りの場合があり別途確認）、`[Init] ... 실패`、`필수 패치 정상`、Locate 件数警告。`[HookGuard] 훅 바인딩 사전 점검`（失敗したフック一覧）、`[KeyRedirect]` のパッチ一覧・`완화 조건` 警告・`네이티브 문자열 검사 자체 검증`、`[Native] ... 자체 검증`/`관리 경로로 전환`、`[SafePatcher] … 적용 실패`（第17次から自動 PatchAll の代わりにクラス単位適用 — 失敗したクラス名がそのまま出る）、`OfflineMode=1` なら `[Health] 오프라인 모드 필수 패치`（第20次）も検索する。
   - オフラインで先に見るには `tools/interop-harness` で `dotnet run -c Release`（ゲーム実行不要、終了コード 0 なら合格）: コンパイラ生成判別漏れ・誤検出 0、Locate 厳格条件 3件、`[Guarded]` JIT・`[HarmonyPatch]` ターゲット・`[Required]` 失敗 0、`[Layout]`・`[Body]`・`[Diag]`・`[NativeField]` 失敗 0、`[Reflect]`（リフレクションフォールバック名が新インターオプでも見つかるか）・`[GuardKey]` 失敗 0、`[Catalog]`（ベース譜面ファイル名 `FourLines_Easy` が Addressables カタログにそのままあるか、第123次）・`[Scene]`（オフラインプロローグスキップが遷移する `MainMenu` シーンがビルドシーン一覧にあるか、第124次）失敗 0 を確認する。`[Reflect]` 失敗は「直接経路が壊れたときに支えてくれるフォールバックも壊れた」という意味のため、直接経路がまだ正常でも名前を直す。アップデートでゲーム enum が struct になったり record でなくなったりするなど「再ビルドなしで動いていた MOD がクラスごと壊れる」変化は `[Layout]`・`[Body]` が新インターオプ基準で再度捕捉する。
4. 検証基準ビルドを `ModHealth.TestedBuildId` と `TestedGameAssemblySize`（= `GameAssembly.dll` バイト数）に更新する（Locate 件数が変わっていれば `TestedLocateCount` も）。ハーネス `[Fingerprint]` が更新すべき値を出力し、更新前には失敗する。必須パッチ一覧（`s_requiredPatches`）を変えた場合はハーネス `[Required]` が通るかも確認する。
5. カスタム曲を最後までプレイする: カバー/BGM/BGA → 判定 → リザルト画面。シーン終了時に `[Health] ... 핵심 훅 호출 정상` を確認する。
