[한국어](../docs/chart_format.md) · [English](../docs-en/chart_format.md) · [日本語](chart_format.md) · [简体中文](../docs-zh-CN/chart_format.md)

> このドキュメントは韓国語版の翻訳です。

# PLATiNA LAB 譜面（PPP）形式 & カスタム譜面ガイド

初期ダンプ実測: 2026-10-30、`FourLines_Easy`（`Build 25981392`）、現在の検証基準: `Build 27621406`（v1.10.0）。

## 使い方
1. `UserData\MelonPreferences.cfg` の `[PLATiNALAB]` セクションで `DumpCharts = true` を設定してから任意の曲を一度プレイ → `UserData\PLATiNALAB\ChartDump\{パターンキー}.json` が生成される（MelonLoader ログに `원본 차트: {パターンキー}` を出力）
2. そのファイルをコピーして編集 → `UserData\PLATiNALAB\CustomCharts\{パターンキー}.json` として保存
3. 同じ曲／難易度をプレイすると置換される（ログ: `커스텀 차트 적용`）。ファイルはプレイごとに再読み込みされるためゲーム再起動は不要。
   - 元に戻すには `CustomCharts` 内のファイルを削除またはリネームする。

パターンキー = `{曲ID}__{FilePath ファイル名}`。例: `wits_biz__FourLines_Easy`。（ファイル名だけでは複数曲で重複する）
カスタム楽曲（`hwa\<曲フォルダ>\`）は曲フォルダ内の `.bms/.bme/.bml/.pms` または `chart_<難易度>.json` / `chart.json` を使用し、どちらもない場合は最初のノートのみを残したテンプレート譜面が自動生成される。

## JSON 構造（`System.Text.Json`, camelCase）
```json
{
  "initialBpm": 165,
  "ignoreShifts": false,
  "bars":   {},            // { "小節番号": {"numerator":3,"denominator":4} } その小節だけの拍子（次の小節は 4/4 に戻る）
  "bpms":   {},            // { "位置": bpm } BPM 変速
  "stops":  {},            // ゲームは読まない（停止は下記参照）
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

## 位置（position）の単位
- `小節番号 + 小節内の割合`（double）。4/4 基準で `2.25` = 2番小節の2拍目。
- BGM は `position: 1` から開始 → 1番小節の先頭が音源 0秒。
- 4/4・固定 BPM 時の秒換算: `(position - 1) × 4 × 60 / bpm`。
  （BMS の tick 換算と同じ: 1小節 = 4拍 = `240 / bpm` 秒）

## 区間（sections）
- 選曲画面の区間バーと、リザルト画面の区間別成績に使われる。判定・タイミングには影響しない。
- `name` はゲームの区間種別名（`NOTES`、`DRILL`、`JACKS`、`BASS`、`STREAM`、`LONG`、`CHAOS`、`DOUBLE`、`STAIR`、`POLY`、`MIX`、`TRICK`、`SWING`）、`startPosition` は開始位置（小節）。
- ビルド `27621406` の公式楽曲は区間が 5 個ある。カスタム譜面の区間がそれより少ない場合、MOD が最も長い区間から半分に分けて数を合わせる（v1.8.0）。BMS には区間がないため `NOTES` 5 個になる。

## ノート
- `key`: レーン 1〜4（FourLines 基準）。`keys` は同じ値の配列（同時押し用とみられる） — 両方揃えて記述する。
- ロングノート: `endPosition` に終端位置、`ticks` に判定ティック位置のリスト。実測した純正譜面は開始から終端直前まで 1/16 小節間隔。
- 単ノート: `endPosition`・`ticks` ともに `null`。
- `type`: 実測した純正譜面はすべて 0。他の値の意味は未確認。

## BMS で譜面を作成する（`hwa\` 曲フォルダ）
曲フォルダに `.bms`（または `.bme/.bml/.pms`）があれば、JSON 譜面の代わりに BMS をプレイごとに変換して使用する（ゲーム再起動不要）。
難易度ごとにファイル名に難易度名を含む BMS（`hard.bms`、`song_hard.bms` など）を使い、なければ名前順で最初の BMS を使う。
探索順は完全一致名 → 正規化名 → 別名（`BmsConverter.DifficultyAliases`）であり、英語名・別名はファイル名の英単語（数字・記号・空白で区切る）全体と一致する必要がある。韓国語・中国語の別名は部分文字列で一致する。（2026-11-18 以前は部分文字列一致だったため `over` の別名 `ex` が `next_hard.bms` に引っ掛かっていた。回帰検査: ハーネス `[BmsFind]`。）

- 位置: `PPP position = BMS 小節 + 1 + tick / 小節 tick 数` → `time = (position - 1) × 240 / bpm`。BMS 000小節の先頭 = 音源 0秒。
- ノートの種類は `#WAV` ファイル名で決まる。

| WAV ファイル | PPP ノート |
| --- | --- |
| `ShortNote.wav`（その他の名前も同様） | 単ノート |
| `LongNote 홀드 시작.wav` → `LongNote 홀드 끝.wav`（同一チャンネル） | ロングノート（`endPosition` + 1/16小節 `ticks`） |
| `PitchNote.wav` | ピッチノート（`key: 255`、チャンネル無関係） |

- 標準ロングノート（`#LNTYPE 1` のチャンネル 51〜59・61〜69、`#LNOBJ`）にも対応。`#LNOBJ` は同一チャンネルの**直前の単ノート**のみをロングノート終端に伸ばす — 間にホールド（WAV 名・LNTYPE 1）があるか前のノートがない場合は、ペアなしの終端として集計し警告ログのみ残す（v1.7.1）。
- レーン: `info.txt` に `lanes = 16,11,12,13` のようにレーン 1〜4 順のチャンネルを記述する（5個以上書いた場合は先頭 4個のみ使用し警告）。未指定の場合は使われたチャンネルを BMSE 画面順（16, 11, 12, 13, 14, 15, 18, 19）で先頭 4個。1P チャンネルにノートが 1つもなければ 2P チャンネル（26, 21, 22, 23, 24, 25, 28, 29）順で拾い警告する（v1.5.19）。
- レベル: `#PLAYLEVEL`・`info.txt` のレベル値が `12+`、`Lv.7`、`★5` のように数字以外の文字を含む場合は最初の数字の塊を使う（1〜99 にクランプ、v1.5.19）。
- 曲音源（`music.ogg`）を指すオーディオオブジェクトの位置が BGM 開始位置となる（非オーディオチャンネル `03`/`04`/`06`/`07`/`08`/`09` は除外）。なければ position 1。
- オブジェクト ID は 2桁・3桁の両方に対応（`#WAV` キー長で判定、`00`/`000` 予約スロット除外）。BPM 変更（`03`）チャンネルは 2桁固定で、拡張 BPM（`08`）・STOP（`09`、v1.10.0 から）チャンネルは 3桁 `#BPMxxx`・`#STOPxxx` が定義されている場合、先頭 `000` スロットを含め 3桁／2桁を自動判別する（v1.6.0）。
- `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`（`#IFEND`）/`#ENDRANDOM` はネストブロックをスタックで処理し、`#RANDOM` は **1番分岐**、`#SETRANDOM N` は指定された `N` 番分岐（無効なら 1番分岐）のみを変換する（警告ログ）。スキップされた `#IF` 内部の `#RANDOM`/`#ENDRANDOM` は外側の分岐スタックから隔離される。`#ELSE` は同じブロックの先行分岐が選ばれなかったときのみ入る。 `#SWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` も同様に、1 番（`#SETSWITCH N` なら `N` 番）の `#CASE` から `#SKIP` までだけを読み、該当がなければ `#DEF` を読む（v1.13.7）。
- 同じ位置・同じレーンに重なったノートは 1つに統合する（警告ログ）。単ノートとロングノート開始が重なった場合はロングノート（長い方）を残す。
- `#BPM` が 0 以下の場合は無視しデフォルト 130 を使用する。
- 曲終端（`endPosition`）は音源・映像の長さ + 1秒まで延長し、その際 BPM 変速（`bpms`）・拍子変更（`bars`）・停止を区間ごとに反映する。
- 音源の長さは Ogg Vorbis と WAV のみ読み取れる。読み取れない場合は警告ログが出て `endPosition` が延長されず、曲が途中で終了することがある。
- BPM 変更（チャンネル 03, 08）は `bpms` に変換し、ノート・BGM 開始探索からは除外する。キー音・BGA（`04`/`06`/`07`）は未対応。
- **小節長（`#mmm02:0.75`）は `bars` に変換する（v1.9.0）。** 位置の小数部は「その小節の長さ」に対する割合なので、ノート位置の式は変わらない。ゲームは 1 拍をマイクロ秒の整数に切り捨てるため、よく使う分母（4、8、16 …）から誤差が最も小さい分数を選ぶ。 1 小節につき 0.1ms までの誤差は許容するため、分数で割り切れない長さ（例: `0.3333`）が数百小節続くと少しずつずれる（900 小節で約 60ms）。
- **停止（`#STOPxx n` + `09` チャンネル、n/192 小節）は低速区間に置き換える（v1.9.0）。** ゲーム形式に停止欄がないため、停止位置の 1/2048 小節後に 1/768 小節（長い停止ではより長く）の非常に遅い BPM 区間を `bpms` に入れる。停止位置のノートは停止前に判定され、同じ位置の BPM 変更は停止より先に適用される。
- 変換結果は MelonLoader ログ `[BMS] ... 노트 N (롱 N, 피치 N), 레인 [...]` で確認できる。

## PitchNote
PPP `key` が 255 の単ノート。ゲーム側の `PatternParser.GetNotes` が `key` をそのまま `NoteEntity.HorizontalIndex` に入れ、`PatternPlayer.PopulateNotes` が `HorizontalIndex == 0xFF` なら `PitchNote`、そうでなければ `ShortNote(time, HorizontalIndex)` を生成する（GameAssembly 逆アセンブルで確認）。
ロングノート（`endPosition` あり）はピッチノートにはなれない。
