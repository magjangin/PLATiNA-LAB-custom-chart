[한국어](../docs/chart_format.md) · [English](chart_format.md) · [日本語](../docs-ja/chart_format.md) · [简体中文](../docs-zh-CN/chart_format.md)

> This is a translation of the Korean document.

# PLATiNA LAB Chart (PPP) Format & Custom Chart Guide

Initial dump measurement: 2026-10-30, `FourLines_Easy` (`Build 25981392`); current verification baseline: `Build 27621406` (v1.10.0).

## Usage
1. Set `DumpCharts = true` under `[PLATiNALAB]` in `UserData\MelonPreferences.cfg` and play a song once -> creates `UserData\PLATiNALAB\ChartDump\{patternKey}.json` (MelonLoader logs `원본 차트: {patternKey}`).
2. Copy and edit that file -> save as `UserData\PLATiNALAB\CustomCharts\{patternKey}.json`.
3. Playing the same song/difficulty replaces the chart (log: `커스텀 차트 적용`). The file is re-read on every play, so no game restart is needed.
   - To restore the original chart, delete or rename the file in `CustomCharts`.

Pattern key = `{songID}__{FilePath filename}`. Example: `wits_biz__FourLines_Easy`. (Filenames alone collide across songs.)
Custom songs (`hwa\<songFolder>\`) use `.bms/.bme/.bml/.pms` or `chart_<difficulty>.json` / `chart.json` inside the song folder; if neither exists, a template chart containing only the first note is generated automatically.

## JSON Structure (`System.Text.Json`, camelCase)
```json
{
  "initialBpm": 165,
  "ignoreShifts": false,
  "bars":   {},            // { "measure": {"numerator":3,"denominator":4} } measure length for that measure only (the next one is 4/4 again)
  "bpms":   {},            // { "position": bpm } BPM changes
  "stops":  {},            // not read by the game (see "stops" below)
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

## Position Unit
- `measureNumber + fractionWithinMeasure` (double). In 4/4 time, `2.25` = beat 2 of measure 2.
- BGM starts at `position: 1` -> the start of measure 1 corresponds to 0 seconds in the audio.
- Seconds conversion in 4/4 with constant BPM: `(position - 1) × 4 × 60 / bpm`.
  (Matches BMS tick conversion: 1 measure = 4 beats = `240 / bpm` seconds.)

## Sections
- Used for the section bar on the song-select screen and the per-section results. They do not affect judgment or timing.
- `name` is one of the game's section types (`NOTES`, `DRILL`, `JACKS`, `BASS`, `STREAM`, `LONG`, `CHAOS`, `DOUBLE`, `STAIR`, `POLY`, `MIX`, `TRICK`, `SWING`); `startPosition` is the start position in measures.
- Official songs in build `27621406` have five sections. If a custom chart has fewer, the mod keeps splitting the longest section in half until the count matches (v1.8.0). BMS files have no sections, so they get five `NOTES` sections.

## Notes
- `key`: Lanes 1–4 (for FourLines). `keys` is an array of the same value (likely for simultaneous input) — set both to match.
- Long notes: `endPosition` holds the end position, and `ticks` lists judgment tick positions. Measured original charts use 1/16-measure intervals from start up to just before end.
- Short notes: both `endPosition` and `ticks` are `null`.
- `type`: All measured original notes are `0`. Meaning of other values is unconfirmed.

## Creating Charts with BMS (`hwa\` song folders)
If `.bms` (or `.bme/.bml/.pms`) exists in the song folder, BMS is converted on every play instead of using a JSON chart (no game restart required).
Per difficulty, a BMS whose filename contains the difficulty name (`hard.bms`, `song_hard.bms`, etc.) is used; otherwise the first BMS in alphabetical order is used.
Search priority is exact name -> normalized name -> alias (`BmsConverter.DifficultyAliases`). English names and aliases must match a whole English word in the filename (split by digits, symbols, and spaces); Korean and Chinese aliases match as substrings. (Before 2026-11-18, substring matching caused `over`'s alias `ex` to match `next_hard.bms`. Regression check: harness `[BmsFind]`.)

- Position: `PPP position = BMS measure + 1 + tick / ticksPerMeasure` -> `time = (position - 1) × 240 / bpm`. Start of BMS measure 000 = 0 seconds in audio.
- Note type is determined by the `#WAV` filename.

| WAV File | PPP Note |
| --- | --- |
| `ShortNote.wav` (and any other names) | Short note |
| `LongNote 홀드 시작.wav` -> `LongNote 홀드 끝.wav` (same channel) | Long note (`endPosition` + 1/16-measure `ticks`) |
| `PitchNote.wav` | Pitch note (`key: 255`, channel-independent) |

- Standard long notes (`#LNTYPE 1` channels 51–59, 61–69, and `#LNOBJ`) are also supported. `#LNOBJ` extends only the **immediately preceding short note** on the same channel into a long note end — if a hold (WAV name or LNTYPE 1) is in between or no preceding note exists, it is counted as an unmatched end with only a warning logged (v1.7.1).
- Lanes: Specify lane 1–4 channels in `info.txt`, e.g., `lanes = 16,11,12,13` (if 5 or more are listed, only the first 4 are used with a warning). If omitted, the first 4 used channels in BMSE screen order (`16, 11, 12, 13, 14, 15, 18, 19`) are selected. If no notes exist on 1P channels, it falls back to 2P channels (`26, 21, 22, 23, 24, 25, 28, 29`) with a warning (v1.5.19).
- Level: When `#PLAYLEVEL` or `info.txt` level values include non-digits like `12+`, `Lv.7`, `★5`, the first digit group is used (clamped to 1–99, v1.5.19).
- The position of the audio object pointing to the song's audio (`music.ogg`) becomes the BGM start position (excluding non-audio channels `03`/`04`/`06`/`07`/`08`/`09`). If absent, defaults to position 1.
- Object IDs support both 2-digit and 3-digit keys (determined by `#WAV` key length, excluding reserved slots `00`/`000`). The BPM change (`03`) channel is fixed at 2 digits; extended BPM (`08`) and STOP (`09`, since v1.10.0) channels automatically distinguish 3-digit vs 2-digit (including leading `000` slots) when 3-digit `#BPMxxx` / `#STOPxxx` entries are defined (v1.6.0).
- `#RANDOM`/`#IF`/`#ELSEIF`/`#ELSE`/`#ENDIF`(`#IFEND`)/`#ENDRANDOM` handle nested blocks via a stack: `#RANDOM` converts only **branch 1**, and `#SETRANDOM N` converts only the specified branch `N` (falling back to branch 1 if invalid, with a warning log). `#RANDOM`/`#ENDRANDOM` inside a skipped `#IF` block are isolated from the outer branch stack. `#ELSE` is entered only when no prior branch in the same block was taken. `#SWITCH`/`#CASE`/`#SKIP`/`#DEF`/`#ENDSW` work the same way: only from `#CASE` 1 (`N` for `#SETSWITCH N`) up to `#SKIP` is read, or `#DEF` when no case matches (v1.13.7).
- Overlapping notes at the same position and lane are merged into one (warning logged). If a short note and a long note start overlap, the long note (the longer one) is kept.
- `#BPM` values `<= 0` are ignored and default to 130.
- Song end (`endPosition`) is extended to audio/video duration + 1 second, applying BPM changes (`bpms`), measure lengths (`bars`) and stops per segment.
- Audio duration only supports Ogg Vorbis and WAV. If unreadable, a warning is logged and `endPosition` is not extended, so the song may end early.
- BPM changes (channels `03`, `08`) are converted to `bpms` and excluded from note and BGM start detection. Keysounds and BGA (`04`/`06`/`07`) are not supported.
- **Measure lengths (`#mmm02:0.75`) become `bars` (v1.9.0).** The fractional part of a position is relative to the length of that measure, so note positions do not change. The game truncates one beat to whole microseconds, so the converter prefers common denominators (4, 8, 16 …) and picks the fraction with the smallest error. Up to 0.1 ms of error per measure is accepted, so hundreds of consecutive measures with a length that is not an exact fraction (e.g. `0.3333`) drift slightly (about 60 ms over 900 measures).
- **Stops (`#STOPxx n` + channel `09`, n/192 of a measure) become slow segments (v1.9.0).** The game format has no stop field, so 1/2048 of a measure after the stop the converter inserts a very slow BPM segment 1/768 of a measure long (longer for long stops). A note at the stop position is judged before the stop, and a BPM change at the same position is applied first.
- Check the conversion result in MelonLoader logs: `[BMS] ... 노트 N (롱 N, 피치 N), 레인 [...]`.

## PitchNote
A short note with PPP `key` = 255. The game's `PatternParser.GetNotes` copies `key` directly into `NoteEntity.HorizontalIndex`, and `PatternPlayer.PopulateNotes` creates a `PitchNote` if `HorizontalIndex == 0xFF`, or `ShortNote(time, HorizontalIndex)` otherwise (confirmed by GameAssembly disassembly).
Long notes (with `endPosition`) cannot be pitch notes.
