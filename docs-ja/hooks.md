[한국어](../docs/hooks.md) · [English](../docs-en/hooks.md) · [日本語](hooks.md) · [简体中文](../docs-zh-CN/hooks.md)

> このドキュメントは韓国語版の翻訳です。

# PLATiNA LAB フック仕様書（Hooks）

Unity 6（`6000.3.28f1`）IL2CPP ベースのアセンブリ（`Il2CppPlatinaLab.Main.dll`, `Il2CppPlatinaLab.DataModel.dll`, `Il2CppHighendGames.HEAudio.dll`, `Il2CppR3.dll`, `Unity.Addressables.dll`）で現在 MOD が実際にフックしているメソッドの一覧です。

> **検証基準:** Build `26909943`（`GameAssembly.dll` 107,589,120 バイト）、v1.7.1、`[HarmonyPatch]` 72件（オフライン専用 44件含む）+ 動的 `Locate` 3件 + 選択診断パッチ 5件。
> **必須パッチ（`ModHealth.s_requiredPatches`）**は太字（**必須**）で表記しています。必須パッチが 1つでも欠落するとカスタム楽曲の注入が自動で無効になります。

---

## 1. 譜面パース & Addressables リソースアドレス置換

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `PatternParser` | **`Parse(PatternPlayer, Stream)`**（**必須**） | Prefix + Finalizer（`CustomCharts.cs`） | カスタム楽曲（BMS/JSON）および既存楽曲の譜面オーバーライド用ストリーム置換 |
| `PatternParser` | **`Parse(Stream)`**（**必須**） | Prefix（`CustomCharts.cs`） | `Parse(PatternPlayer, Stream)` 経由以外の単独ストリームパース処理（`CustomSongs.Current?.Key` カスタム楽曲置換含む） |
| `IResourceLocator` 実装 3種（`DynamicResourceLocator`, `ResourceLocationMap`, `ContentCatalogData+ResourceLocator`） | **`Locate(Object, Type, out IList)`**（**必須**、動的パッチ） | Prefix（`AddressableKeyRedirect.cs`） | 文字列キー内のカスタム楽曲 ID（`hwa_NNN`）をベース楽曲 ID に置換（UTF-16 ネイティブ高速パス） |

---

## 2. カスタム楽曲注入、カテゴリ & ロックバイパス

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `SongListBuilder` | **`BuildNameBanners()`**（**必須**） | Prefix（`CustomSongPatches.cs`） | `SongDataManager` への `hwa\` カスタム楽曲・譜面注入をトリガー |
| `CategoryCacheFactory` | `CreateAll()` | Postfix（`CustomSongPatches.cs`） | 選曲画面に `custom` カテゴリタブを追加 |
| `SongCategoryResourceCollection` | `GetDataSet(string)` | Postfix（`CustomSongPatches.cs`） | `custom` カテゴリ UI リソースセットを生成（`CreateDirect` + リフレクションフォールバック） |
| `SongInfo` | **`IsHiddenFromDefaultList`**（Getter、**必須**） | Prefix（`CustomSongPatches.cs`） | カスタム楽曲の非表示解除（`false`） |
| `SongInfo` | **`IsAvailable()`**（**必須**） | Prefix + Postfix（`CustomSongPatches.cs`） | カスタム楽曲は `true`。公式楽曲: オンライン時は純正結果を `SongOwnership` に記録、`OfflineMode=1` 時は記録値を再現（なければ `false`） |
| `SongInfo` | **`IsNotOwned()`**（**必須**） | Prefix + Postfix（`CustomSongPatches.cs`） | カスタム楽曲は `false`。公式楽曲: オンライン記録 / オフライン再現（なければ `true` = 未所持） |
| `SongInfo` | **`IsLock()`**（**必須**） | Prefix + Postfix（`CustomSongPatches.cs`） | カスタム楽曲は `EncryptedBool false`。公式楽曲: オンライン記録 / オフライン再現（なければロック状態） |
| `SongInfo` | **`IsNewSongMarkTarget()`**（**必須**） | Prefix（`CustomSongPatches.cs`） | カスタム楽曲および `OfflineMode=1` の公式楽曲は `EncryptedBool false`（サーバー NEW 情報なし）、オンライン公式楽曲は純正動作 |
| `PatternInfo` | `GetPatternFileName()` | Postfix（`CustomSongPatches.cs`） | カスタム譜面のリソースファイル名をベース譜面ファイル名として返却 |
| `PatternPlayer` | `DetermineRunning()` | Prefix + Finalizer（`CustomSongPatches.cs`） | カスタム楽曲で譜面終端（`DurationMicroSec - 3s`）までクリア演出を保留 |

---

## 3. カスタムメディア（カバー・BGM／プレビュー・BGA）

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `CoverManager` | `GetCoverSprite(string)` | Postfix（`CustomMedia.Patches.cs`） | カスタム楽曲カバー画像置換（LRU 24件キャッシュ、Unity 6 icall 二重ラッパー） |
| `PreviewSoundController` | `Play(string)` | Prefix（`CustomMedia.Patches.cs`） | プレビュー中のカスタム楽曲を追跡しメディアキャッシュを更新 |
| `PreviewSoundController` | `Stop()` | Prefix（`CustomMedia.Patches.cs`） | プレビュー停止時に残留 `PreviewSong` 参照を即時解除（音源汚染・キャッシュ解放ブロック防止） |
| `SoundData` | `FromHEAudioClip(HEAudioClip, bool, Action)` | Prefix（`CustomMedia.Patches.cs`、未使用 `isLooping` 引数未バインド） | プレビュー・インゲーム BGM を `music.ogg`/`music.wav` ベースの `HEAudioClip` に置換（LRU 8件キャッシュ） |
| `BGAPlayer` | `SetClip(...)` | Postfix（`CustomMedia.Patches.cs`） | カスタム楽曲 BGA を `video.mp4` URL モードに切替（Unity 6 `set_url_Injected` 二重ラッパー） |

---

## 4. オフラインセッション（サーバー通信遮断 & ローカルリザルト）

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `InGameSurface` | **`RequestGameStart(int)`**（**必須**） | Prefix（`OfflineSession.cs`） | カスタム譜面（および `OfflineMode=1` の全譜面）開始時にサーバー呼び出しを遮断しローカルセッションを発行 |
| `InGameSurface` | **`RenewGameSession(string)`**（**必須**） | Prefix（`OfflineSession.cs`） | ローカルセッショントークン（または `OfflineMode=1`）の更新要求をローカル成功レスポンスで処理 |
| `InGameSurface` | **`SendGameEnd(GameEndResult, PatternInfo)`**（**必須**） | Prefix（`OfflineSession.cs`） | カスタム楽曲（および `OfflineMode=1` の全楽曲）の結果サーバー送信を遮断し、`AccuracyV2Formula`/`MasteryV2Formula` でローカル結果を生成。フックが無効化されても `LastStarted` がカスタムならサーバーに送信しない |
| `PlayDirector` | `Exit(bool)` | Prefix + Postfix（`OfflineSession.cs`） | 楽曲退出時にオーバーレイ・オートプレイ・現在楽曲状態を整理 |

---

## 5. プレイ補助 & オーバーレイ（オートプレイ・オールパーフェクト・判定バー・キービューア）

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `PlayDirector` | `Awake()` | Prefix（`PlayAssist.cs`） | `config.txt` ホットリロード、オーバーレイ初期化、オートプレイ適用（`IsScorable` 安全装置含む） |
| `PlayDirector` | `OnDestroy()` | Postfix（`PlayAssist.cs`） | オーバーレイ無効化、オートプレイ復元、`ModHealth.ReportPlay()` 呼び出し |
| `InGameSettingManager` | `Save()` | Prefix + Finalizer（`PlayAssist.cs`） | オートプレイの一時適用値がゲーム設定ファイルに保存されないよう保存前後で復元／再適用（例外発生時も Finalizer で復旧保証） |
| `PatternPlayer` | `ProcessJudgeResult(JudgeResult)` | Prefix（`PlayAssist.cs`） | 判定バー誤差収集およびカスタム楽曲専用オールパーフェクト（`PerfectHigh`）適用 |
| `PatternPlayer` | `ProcessTickResult(JudgmentType)` | Prefix（`PlayAssist.cs`） | カスタム楽曲専用ロングノートティック・オールパーフェクト（`PerfectHigh`）適用 |
| `PatternPlayer` | `ProcessInputEvent(InputEvent)` | Prefix（`PlayOverlay.KeyViewer.cs`） | キービューア用生キーコード入力状態を収集 |

*参考（`JudgmentType` 列挙型）*: `Undefined`(0), `PerfectHigh`(1), `Perfect`(2), `Great`(3), `Good`(4), `Miss`(5)。

---

## 6. 選択診断パッチ（`DiagnosticPatches.cs`、`DiagnosticLogs=1` のときのみ手動適用）

通常時はフックせず、`SaveCustomKey\config.txt` で `DiagnosticLogs=1` を有効にしたときのみ `AccessTools.TypeByName` で個別適用されます。

- `PlayDirector.TrySaveScoreAndGameOver`（Prefix）
- `ErrorDialogCollection.APIServerError`（Prefix）
- `InGameSettingHelper.IsScorable`（Postfix）
- `PatternPlayer.SetPatternDataToPlay`（Prefix）
- `AbstractPreFilteredCache.UpdatePostProcessData`（Postfix）

---

## 7. オフライン独立実行モード（`OfflineMode=1` のときのみ、`[OfflineOnly]`）

すべての Prefix/Postfix 先頭行で `Offline.Enabled`（起動時に一度読み込んだ値）を確認し、無効であればゲーム純正処理をそのまま実行します。ハーネス `[Offline]` がビルド済み DLL の IL 内でこの確認があるか、Steam／プラットフォーム型を対象とするパッチに `[OfflineOnly]` が付いているかを検査します。

オフライン必須パッチ（`ModHealth.s_offlineRequiredPatches`、**8種**: `SteamAPI.Init`/`InitEx`/`RestartAppIfNecessary`, `LoginProcedure.LoginAndLoadProfile`, `Platform.GetAuthToken`, `ErrorDialogCollection.ShowNotLoggedInDialogAndRestart`, `Application.Quit()`/`Quit(Int32)`）が欠落すると、`OfflineMode=1` 時に起動ログへ `[Health] 오프라인 모드 필수 패치 누락` が残ります（カスタム楽曲の注入は無効化しません）。ハーネス `[Required]` がこの名前も照合します（第20・36次）。

| 対象 | パッチ / ファイル | 役割 |
| :--- | :--- | :--- |
| `SteamAPI.Init` / `InitEx` / `RestartAppIfNecessary` / `IsSteamRunning` / `RunCallbacks`, `SteamUser.GetSteamID` / `BLoggedOn` / `GetAuthTicketForWebApi`, `InteropHelp.TestIfAvailableClient`, `Platform.PlatformUserId` / `GetAuthToken` | Prefix（`SteamBypassPatches.cs`） | Steam クライアントなしで SDK 初期化・ユーザー ID を成功扱い（`OfflineUserId`） |
| `LoginProcedure.LoginAndLoadProfile`, `LoginInitialize.Init`, `LoginSurface.LoginSteam`, `UserSurface.GetUserProfile` / `GetUnlockedFeatures`, `ContentsSurface.GetContentsAvailability` | Prefix（`SteamBypassPatches.cs` / `.Endpoints.cs`） | ログイン成功 + `RuntimeDatabase` オフラインプロファイル（`OfflineNickname`）、アンロック機能・カタログ権限は空レスポンス。ログイン完了時に `Offline.NoteBootCompleted` |
| `RewardManager.Load` / `FetchAllUnlockStates`, `PersonalAgendaToastBoardFriendsPage.FetchFocusInfoViaAPI`, `SocialSurface.GetScoreRecordsOfFocusedUsers` / `GetFollowingList` | Prefix（`SteamBypassPatches.GameFlow.cs`） | 報酬・ソーシャル API を完了済みの空結果に（無限待機防止）。成功ログはフックごとに 1回（`Offline.LogOnce`） |
| `HttpRequestInterceptor.IsCriticalError` / `HandleCriticalError`, `ErrorDialogCollection.FatalAPIServerError` / `APIServerError` / `ShowErrorForCode`(int・SurfaceResult) / `ShowNotLoggedInDialogAndRestart` / `ShowMaintenanceDialogAndQuit` | Prefix（`SteamBypassPatches.Endpoints.cs`） | サーバーエラーポップアップ・再起動・終了を遮断。遮断のたびに `Offline.NoteBlockedError`、警告ログはキーごとに 10秒に 1回（`Offline.WarnThrottled`） |
| `Application.Quit()` / `Quit(int)` | Prefix（`SteamBypassPatches.GameFlow.cs`） | `Offline.ShouldBlockQuit`: ログイン完了前（起動後最大 180秒）またはエラー遮断後 15秒以内（そのうち 1.5秒後に再終了した場合は許可、第51次）のときのみ遮断（ユーザーのメニュー終了は許可）。`Quit(int)` は第20次追加。遮断警告は分岐別に終了可能条件を案内（第124次） |
| `StoryManager.IsPrologueFirstHalfRead` / `IsPrologueSecondHalfRead` / `IsStoryRead`, `TitleDirector.LoadPrologueScene`, `TutorialLauncher.Enter`, `StorySequenceDirector.AskTutorialAndProceed` / `LoadTutorialScene` | Prefix（`SteamBypassPatches.GameFlow.cs`） | プロローグ・チュートリアルをスキップ |
| `AiringCurtainController.Leave`, `FadingCurtainController.Leave`, `SongSelectDirector.Awake` / `OnSceneVisible`, `DetailViewerManager.SetSong` | Postfix（`CurtainBypassPatches.cs`、`SetSong` 引数未バインド） | 閉じたまま残った `ACCESSING..` カーテンを無効化。`SetSong` 経路は 1秒に 1回に制限し、直前の整理で残留カーテンがなければ次のシーン遷移信号（`Awake`・`OnSceneVisible`・`Leave`）までシーン全体探索をスキップ（第20次） |
| `SectionController.Initialize` | Prefix（`CurtainBypassPatches.cs`、モード不問、`patternInfo` のみバインド） | カスタム譜面（セクションキャッシュなし）は初期化をスキップ |

---

## 8. 初期解析後に不採用となった候補（参考）

- `PatternPlayer.SetMainTrackToPlay` / `PreviewSoundController` ローダー / `SoundData..ctor`: パッチ未発火または IL2CPP バックエンド初期化失敗 → `SoundData.FromHEAudioClip` で代替。
- `PlayDirector.LoadGame`: `LoadTargetPattern` にインライン化され未発火 → `IResourceLocator.Locate` キー置換で代替。
- `InGameSettingHelper.IsAutoPlayMode` / `InputStateMachine.Interpret`: 呼び出し側へインライン化 → `ExtraScheme.SetExtra` / `PatternPlayer.ProcessInputEvent` で代替。
- `PatternPlayer.EvaluateVideo` / `UpdateFastSlow`: `BGAPlayer.SetClip` / `ProcessJudgeResult` で十分なため未使用。
