[한국어](../docs/hooks.md) · [English](../docs-en/hooks.md) · [日本語](hooks.md) · [简体中文](../docs-zh-CN/hooks.md)

> このドキュメントは韓国語版の翻訳です。

# PLATiNA LAB フック仕様書（Hooks）

Unity 6（`6000.3.28f1`）IL2CPP ベースのアセンブリ（`Il2CppPlatinaLab.Main.dll`, `Il2CppPlatinaLab.DataModel.dll`, `Il2CppHighendGames.HEAudio.dll`, `Il2CppR3.dll`, `Unity.Addressables.dll`）で現在 MOD が実際にフックしているメソッドの一覧です。

> **検証基準:** Build `27621406`（`GameAssembly.dll` 110,165,504 バイト）、v1.10.0、`[HarmonyPatch]` 68件（オフライン専用 45件含む）+ 動的 `Locate` 3件 + 選択診断パッチ 4件。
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
| `PatternRepository` | **`BuildPatterns()`**（**必須**） | Prefix（`CustomSongPatches.cs`） | ゲームが楽曲索引を作る直前に、元のカタログ（`SongCatalog`・`PatternCatalog`・`SongMetaDataCatalog`）の配列へ `hwa\` カスタム楽曲を追加する |
| `SongService` | **`ApplyUserSongs(...)`**（**必須**） | Prefix（`SongAvailability.cs`） | サーバーから届いた所持楽曲の辞書に、カスタム楽曲を「利用可能・所持」として追加。公式楽曲はオンライン時に状態を `SongOwnership` へ記録（`OfflineMode=1` では記録を `ApplyOfflineDirect` で再現、なければロック） |
| `SongListCategoryDataManager` | `CreateCaches(...)` | Prefix（`CustomSongPatches.cs`） | 選曲画面に `custom` カテゴリタブを追加 |
| `SectionCache` | **`Init()`**（**必須**） | Postfix (`CustomSections.cs`) | ゲームが区間テーブル（パターン番号 → 区間配列）を読み込んだ直後に、カスタムパターンの区間を追加する。登録がないとリザルト画面が例外で止まる |
| `SongCategoryResourceCollection` | `GetDataSet(string)` | Postfix（`CustomSongPatches.cs`） | `custom` カテゴリ UI リソースセットを生成（`CreateDirect` + リフレクションフォールバック） |

---

## 3. カスタムメディア（カバー・BGM／プレビュー・BGA）

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `CoverManager` | `GetCoverSprite(string)` | Postfix（`CustomMedia.Patches.cs`） | カスタム楽曲カバー画像置換（LRU 24件キャッシュ、Unity 6 icall 二重ラッパー） |
| `CoverManager` | `Display(...)` | Prefix（`CustomMedia.Patches.cs`） | 選曲・詳細画面のカバーにカスタム画像を直接表示（非同期ロードを取り消してスプライトを指定） |
| `PreviewSoundController` | `Play(string)` | Prefix（`CustomMedia.Patches.cs`） | プレビュー中のカスタム楽曲を追跡しメディアキャッシュを更新 |
| `PreviewSoundController` | `Stop()` | Prefix（`CustomMedia.Patches.cs`） | プレビュー停止時に残留 `PreviewSong` 参照を即時解除（音源汚染・キャッシュ解放ブロック防止） |
| `SoundData` | `FromHEAudioClip(HEAudioClip, bool, Action)` | Prefix（`CustomMedia.Patches.cs`、未使用 `isLooping` 引数未バインド） | プレビュー・インゲーム BGM を `music.ogg`/`music.wav` ベースの `HEAudioClip` に置換（LRU 8件キャッシュ） |
| `SoundData` | `Dispose()` | Prefix + Postfix（`SoundReleaseGuard.cs`） | ゲームが同じ音源を二重に解放するのを防ぐ。二度目の解放が同じ場所に新しく割り当てられた別の音を止め、リトライ後にまれに曲だけ鳴らなくなっていた（ゲーム本体の不具合。公式曲にも適用） |
| `BGAPlayer` | `SetClip(...)` | Postfix（`CustomMedia.Patches.cs`） | カスタム楽曲 BGA を `video.mp4` URL モードに切替（Unity 6 `set_url_Injected` 二重ラッパー） |

---

## 4. オフラインセッション（サーバー通信遮断 & ローカルリザルト）

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `InGameSurface` | **`RequestGameStart(int)`**（**必須**） | Prefix（`OfflineSession.cs`） | カスタム譜面（および `OfflineMode=1` の全譜面）開始時にサーバー呼び出しを遮断しローカルセッションを発行 |
| `InGameSurface` | **`RenewGameSession(string)`**（**必須**） | Prefix（`OfflineSession.cs`） | ローカルセッショントークン（または `OfflineMode=1`）の更新要求をローカル成功レスポンスで処理 |
| `InGameSurface` | **`SendGameEnd(GameEndResult, Pattern)`**（**必須**） | Prefix（`OfflineSession.cs`） | カスタム楽曲（および `OfflineMode=1` の全楽曲）の結果サーバー送信を遮断し、`AccuracyV2Formula`/`MasteryV2Formula` でローカル結果を生成。フックが無効化されても `LastStarted` がカスタムならサーバーに送信しない |
| `PlayDirector` | `Exit(bool)` | Prefix + Postfix（`OfflineSession.cs`） | 楽曲退出時にオーバーレイ・オートプレイ・現在楽曲状態を整理 |

---

## 5. プレイ補助 & オーバーレイ（オートプレイ・オールパーフェクト・判定バー・キービューア）

| クラス | メソッド | パッチ位置 / ファイル | 役割 |
| :--- | :--- | :--- | :--- |
| `PlayDirector` | `Awake()` | Prefix（`PlayAssist.cs`） | `config.txt` ホットリロード、オーバーレイ初期化、オートプレイ準備（カスタム楽曲・`OfflineMode=1` のみ） |
| `PlayDirector` | `OnDestroy()` | Postfix（`PlayAssist.cs`） | オーバーレイ無効化、オートプレイ停止、`ModHealth.ReportPlay()` 呼び出し |
| `PatternPlayer` | `ProcessJudgeResult(JudgeResult)` | Prefix（`PlayAssist.cs`） | 判定バー誤差収集およびカスタム楽曲専用オールパーフェクト（`PerfectHigh`）適用 |
| `PatternPlayer` | `ProcessTickResult(JudgmentType)` | Prefix（`PlayAssist.cs`） | カスタム楽曲専用ロングノートティック・オールパーフェクト（`PerfectHigh`）適用 |
| `PatternPlayer` | `ProcessInputEvent(InputEvent)` | Prefix（`PlayOverlay.KeyViewer.cs`） | キービューア用生キーコード入力状態を収集 |

- **オートプレイ:** ゲームの Extra 設定がビルド `27621406` で削除されたため、フックではなく `PlayAssist.Update`（毎フレーム）が `PatternPlayer.EnqueueInput(キー, 押下, ノーツ時刻)` を直接呼ぶ。判定は渡した時刻で計算されるのでフレームレートに左右されない。

*参考（`JudgmentType` 列挙型）*: `Undefined`(0), `PerfectHigh`(1), `Perfect`(2), `Great`(3), `Good`(4), `Miss`(5)。

---

## 6. 選択診断パッチ（`DiagnosticPatches.cs`、`DiagnosticLogs=1` のときのみ手動適用）

通常時はフックせず、`SaveCustomKey\config.txt` で `DiagnosticLogs=1` を有効にしたときのみ `AccessTools.TypeByName` で個別適用されます。

- `PlayDirector.TrySaveScoreAndGameOver`（Prefix）
- `ErrorDialogCollection.APIServerError`（Prefix）
- `PatternPlayer.SetPatternDataToPlay`（Prefix）
- `SongListQuery.Filter`（Postfix）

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
| `AiringCurtainController.Leave`, `FadingCurtainController.Leave`, `SongSelectDirector.Awake` / `OnSceneVisible`, `SongSelectDirector.RefreshSongView` | Postfix（`CurtainBypassPatches.cs`、`RefreshSongView` 引数未バインド） | 閉じたまま残った `ACCESSING..` カーテンを無効化。`RefreshSongView` 経路は 1秒に 1回に制限し、直前の整理で残留カーテンがなければ次のシーン遷移信号（`Awake`・`OnSceneVisible`・`Leave`）までシーン全体探索をスキップ（第20次） |

---

## 8. 初期解析後に不採用となった候補（参考）

- `PatternPlayer.SetMainTrackToPlay` / `PreviewSoundController` ローダー / `SoundData..ctor`: パッチ未発火または IL2CPP バックエンド初期化失敗 → `SoundData.FromHEAudioClip` で代替。
- `PlayDirector.LoadGame`: `LoadTargetPattern` にインライン化され未発火 → `IResourceLocator.Locate` キー置換で代替。
- `InputStateMachine.Interpret`: 呼び出し側へインライン化 → `PatternPlayer.ProcessInputEvent` で代替。
- `PatternPlayer.EvaluateVideo` / `UpdateFastSlow`: `BGAPlayer.SetClip` / `ProcessJudgeResult` で十分なため未使用。
