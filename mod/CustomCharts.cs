using System.Text.Json.Nodes;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPlatinaLab.Main.InGame;
using Il2CppPlatinaLab.Main.PatternData;
using MelonLoader.Utils;

namespace PLATiNALAB.Mod;

/// <summary>
/// 커스텀 차트 로더.
/// 게임 패턴은 PPPScheme JSON 스트림으로 PatternParser.Parse에 들어온다.
/// - hwa\ 커스텀 곡은 곡 폴더의 차트로 교체 (CustomSongs)
/// - 기존 곡: UserData/PLATiNALAB/CustomCharts/{key}.json 이 있으면 그 내용으로 교체
/// - 원본 차트 덤프(UserData/PLATiNALAB/ChartDump)는 형식 조사용이라 기본 꺼짐.
///   UserData/MelonPreferences.cfg의 [PLATiNALAB] DumpCharts = true 로 켠다.
/// 차트·음원·영상 파일의 수정 시간을 확인하여 변경 시에만 재변환/재로드하므로 (핫리로드 지원 및 불필요한 I/O 병목 제거)
/// 게임 재시작 없이 수정 → 재플레이로 확인 가능.
/// </summary>
internal static class CustomCharts
{
    public static readonly string Root = Path.Combine(MelonEnvironment.UserDataDirectory, "PLATiNALAB");
    public static readonly string DumpDir = Path.Combine(Root, "ChartDump");
    public static readonly string CustomDir = Path.Combine(Root, "CustomCharts");

    private static MelonLoader.MelonPreferences_Entry<bool> s_dumpCharts;
    private static bool DumpEnabled => s_dumpCharts?.Value ?? false;

    // Parse(PatternPlayer, Stream)이 내부에서 Parse(Stream)을 부를 경우 중복 처리 방지
    [ThreadStatic] internal static bool Handling;

    /// <summary>
    /// 변환 결과 캐시. Stamp는 차트 파일과, 결과에 영향을 주는 음원·영상(endPosition 연장)의 수정 시간을 합친 값이다.
    /// 차트만 비교하면 music.ogg/video.mp4를 바꿨을 때 이전 길이로 만든 차트가 계속 쓰였다.
    /// Parse가 로딩 스레드에서 불릴 수 있어 lock으로 보호한다.
    /// </summary>
    private sealed class CachedChart
    {
        public ((long Ticks, long Length) S1, (long Ticks, long Length) S2, (long Ticks, long Length) S3) Stamp;
        public byte[] Data;
    }
    private const int MaxChartCache = 32;
    private static readonly object s_cacheLock = new();
    private static readonly Dictionary<string, CachedChart> s_bmsCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, CachedChart> s_jsonCache = new(StringComparer.OrdinalIgnoreCase);

    private static bool TryGetCache(
        Dictionary<string, CachedChart> cache,
        string key,
        ((long Ticks, long Length) S1, (long Ticks, long Length) S2, (long Ticks, long Length) S3) stamp,
        out byte[] data)
    {
        lock (s_cacheLock)
        {
            if (cache.TryGetValue(key, out var cached) && cached.Stamp == stamp) { data = cached.Data; return true; }
        }
        data = null;
        return false;
    }

    private static void StoreCache(
        Dictionary<string, CachedChart> cache,
        string key,
        ((long Ticks, long Length) S1, (long Ticks, long Length) S2, (long Ticks, long Length) S3) stamp,
        byte[] data)
    {
        lock (s_cacheLock)
        {
            if (cache.Count >= MaxChartCache && !cache.ContainsKey(key)) cache.Clear();
            cache[key] = new CachedChart { Stamp = stamp, Data = data };
        }
    }

    /// <summary>
    /// 커스텀 곡 변환 캐시 키 = 파일 경로 + 게임 난이도 (54차). 결과는 기반 차트(난이도마다 다른 기반 패턴, bgms·bgaPosition 차용)에
    /// 따라 달라지는데, 예전에는 파일 경로만 키로 써서 여러 난이도가 같은 BMS·chart.json을 공유하면 먼저 플레이한 난이도의
    /// 기반 차트로 만든 결과가 다른 난이도에도 쓰였다.
    /// </summary>
    private static string CacheKey(string path, CustomChart chart) => $"{path}|{chart.GameDifficulty}";

    /// <summary>파일이 바뀌었는지 보는 도장(수정 시각·크기). 없거나 못 읽으면 (0, -1).</summary>
    internal static (long Ticks, long Length) FileStamp(string path)
    {
        if (string.IsNullOrEmpty(path)) return (0, -1);
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists ? (fi.LastWriteTimeUtc.Ticks, fi.Length) : (0, -1);
        }
        catch { return (0, -1); }
    }

    private static ((long Ticks, long Length) S1, (long Ticks, long Length) S2, (long Ticks, long Length) S3) StampOf(
        string p1, string p2 = null, string p3 = null) =>
        (FileStamp(p1), FileStamp(p2), FileStamp(p3));

    public static void Init()
    {
        var category = MelonLoader.MelonPreferences.CreateCategory("PLATiNALAB");
        s_dumpCharts = category.CreateEntry("DumpCharts", false, description: "플레이한 원본 차트를 UserData/PLATiNALAB/ChartDump에 JSON으로 저장");
        if (DumpEnabled)
        {
            Directory.CreateDirectory(DumpDir);
            Core.Log.Msg($"[CustomCharts] 차트 덤프 켜짐: {DumpDir}");
        }
    }

    private const string CustomKeyHook = "PatternParser.Parse.CustomKey";
    private const string VanillaKeyHook = "PatternParser.Parse.VanillaKey";

    private const long CustomFilesCacheTtlMs = 5000;
    private static long s_customFilesCheckedAt = long.MinValue;
    private static volatile bool s_hasCustomFiles;

    private static bool HasCustomChartFiles()
    {
        long now = Environment.TickCount64;
        long last = Volatile.Read(ref s_customFilesCheckedAt);
        if (last != long.MinValue && now - last < CustomFilesCacheTtlMs)
            return s_hasCustomFiles;
        bool has;
        try
        {
            if (Directory.Exists(CustomDir))
            {
                using var e = Directory.EnumerateFiles(CustomDir, "*.json").GetEnumerator();
                has = e.MoveNext();
            }
            else has = false;
        }
        catch { has = false; }
        s_hasCustomFiles = has;
        Volatile.Write(ref s_customFilesCheckedAt, now);
        return has;
    }

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(CustomKeyHook, required: true)]
    private static string TryGetCustomKey(PatternPlayer player) =>
        player is null || player.WasCollected ? null : CustomSongs.Of(player.PlayPattern)?.Key;

    [MethodImpl(MethodImplOptions.NoInlining), Guarded(VanillaKeyHook)]
    private static string ReadVanillaKey(PatternPlayer player)
    {
        if (player is null || player.WasCollected) return null;
        var pattern = player.PlayPattern;
        if (!pattern.IsValid) return null;
        var entry = pattern.Entry;
        if (entry is null || entry.WasCollected) return null;
        var raw = entry.Filepath;
        if (string.IsNullOrEmpty(raw)) return null;
        // 패턴 파일명은 곡마다 고유하지 않다 (실측: 서로 다른 곡이 모두 FourLines_Easy.ppp) → 곡 ID를 붙인다.
        // 리소스 주소도 Data/Patterns/{songId}/{file} 구조.
        var file = Path.GetFileNameWithoutExtension(raw.Replace('\\', '/'));
        return Sanitize($"{entry.GroupId}__{file}");
    }

    public static Il2CppSystem.IO.Stream ProcessPlayer(PatternPlayer player, Il2CppSystem.IO.Stream original)
    {
        if (original is null || original.WasCollected) return original;

        // 커스텀 곡: RequestGameStart에서 설정된 Current를 우선 사용하고, 없을 때만 PlayPattern을 격리 조회
        string customKey = CustomSongs.Current?.Key;
        if (customKey == null && CustomSongs.Injected && !HookGuard.IsDisabled(CustomKeyHook))
        {
            try { customKey = TryGetCustomKey(player); }
            catch (Exception e) { HookGuard.Fail(CustomKeyHook, e, required: true); }
        }
        if (customKey != null)
        {
            var replaced = Process(customKey, original);
            ModHealth.Mark("Parse");
            return replaced;
        }

        // 일반 곡 빠른 경로: 덤프도 꺼져 있고 CustomCharts 폴더에 오버라이드 JSON도 없으면 IL2CPP 문자열 조회 자체를 생략
        if (!DumpEnabled && !HasCustomChartFiles()) return original;

        string key = null;
        if (!HookGuard.IsDisabled(VanillaKeyHook))
        {
            try { key = ReadVanillaKey(player); }
            catch (Exception e) { HookGuard.Fail(VanillaKeyHook, e); }
        }
        return Process(key, original);
    }

    internal static void WriteAllBytesAtomic(string path, byte[] data)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
    }

    private static string Sanitize(string s) => TextSanitizer.SanitizeFileName(s);

    /// <summary>스트림 전체를 관리 배열로 읽는다. 실패하면 null (호출부가 원본 되감기로 처리).</summary>
    private static byte[] ReadAll(Il2CppSystem.IO.Stream stream)
    {
        if (stream is null || stream.WasCollected) return null;
        Il2CppSystem.IO.MemoryStream ms = null;
        try
        {
            ms = new Il2CppSystem.IO.MemoryStream();
            stream.CopyTo(ms);
            // Il2CppStructArray를 LINQ ToArray로 옮기면 요소마다 가상 인덱서를 거친다 → 네이티브 버퍼를 Span으로 한 번에 복사
            return ms.ToArray().AsSpan().ToArray();
        }
        catch (Exception e)
        {
            Core.Log.Warning($"[CustomCharts] 스트림 읽기 예외: {e.Message}");
            return null;
        }
        finally
        {
            try { if (ms is not null && !ms.WasCollected) ms.Dispose(); } catch { }
        }
    }

    private static bool TryRewind(Il2CppSystem.IO.Stream stream)
    {
        try
        {
            if (stream is null || stream.WasCollected || !stream.CanSeek) return false;
            stream.Position = 0;
            return true;
        }
        catch { return false; }
    }

    internal static Il2CppSystem.IO.Stream ToStream(byte[] bytes)
    {
        try
        {
            if (bytes == null || bytes.Length == 0) return new Il2CppSystem.IO.MemoryStream();
            return new Il2CppSystem.IO.MemoryStream(new Il2CppStructArray<byte>(bytes));
        }
        catch (Exception e)
        {
            Core.Log.Error($"[CustomCharts] MemoryStream 생성 실패: {e.Message}");
            return new Il2CppSystem.IO.MemoryStream();
        }
    }

    /// <summary>
    /// 필요할 때만 원본 스트림을 관리 바이트 배열로 읽는다(지연 읽기).
    /// 반환값이 false면 읽기에 실패했으나 원본 스트림을 처음으로 되감았으므로 호출부가 original을 그대로 돌려줄 수 있다.
    /// </summary>
    private static bool TryEnsureOriginalBytes(Il2CppSystem.IO.Stream original, ref byte[] bytes, ref bool attempted)
    {
        if (attempted) return bytes != null;
        attempted = true;
        bytes = ReadAll(original);
        if (bytes != null) return true;
        // 예전에는 빈 배열로 이어가서, 오버라이드가 없는 일반 곡도 빈 차트 스트림으로 바뀌었다.
        // 원본을 처음으로 되감을 수 있으면 원본 그대로 돌려준다.
        if (TryRewind(original)) return false;
        bytes = Array.Empty<byte>();
        return true;
    }

    /// <summary>
    /// 원본 스트림을 덤프하고, 커스텀 파일이 있으면 교체된 스트림을 돌려준다.
    /// 교체할 때는 원본을 반드시 끝까지 읽는다: 빌드 27621406부터 원본이 복호화 스트림(CryptoStream)이라, 안 읽은 채 게임이 닫으면
    /// "Bad PKCS7 padding" 예외로 로딩이 끝나지 않는다 (2026-12-23 실측: 캐시를 쓰는 두 번째 플레이부터 곡 소개 화면에서 멈춤).
    /// </summary>
    public static Il2CppSystem.IO.Stream Process(string key, Il2CppSystem.IO.Stream original)
    {
        if (original is null || original.WasCollected) return original;
        byte[] bytes = null;
        bool attempted = false;
        var result = ProcessCore(key, original, ref bytes, ref attempted);
        if (!attempted && !ReferenceEquals(result, original)) ReadAll(original);
        return result;
    }

    private static Il2CppSystem.IO.Stream ProcessCore(string key, Il2CppSystem.IO.Stream original, ref byte[] bytes, ref bool attempted)
    {
        var song = CustomSongs.ByKey(key);
        var safeKey = !string.IsNullOrEmpty(key) ? Sanitize(key) : null;
        var candidateOverride = !string.IsNullOrEmpty(safeKey) ? Path.Combine(CustomDir, safeKey + ".json") : null;
        var customPath = candidateOverride != null && TextSanitizer.IsPathWithinDirectory(CustomDir, candidateOverride)
            ? candidateOverride
            : null;

        var hasOverride = customPath != null && File.Exists(customPath);

        // 일반 곡: 덤프도 꺼져 있고 교체할 커스텀 차트도 없으면 원본 스트림을 그대로 돌려준다.
        if (song == null && !DumpEnabled && !hasOverride)
            return original;

        if (song != null)
            return ProcessCustomSongChart(song, original, ref bytes, ref attempted);

        if (DumpEnabled)
        {
            if (!TryEnsureOriginalBytes(original, ref bytes, ref attempted)) return original;
            TryDumpOriginal(safeKey, bytes);
        }

        if (hasOverride && TryProcessOverrideChart(key, customPath, out var overrideStream))
            return overrideStream;

        return attempted ? ToStream(bytes) : original;
    }

    private static Il2CppSystem.IO.Stream ProcessCustomSongChart(CustomChart song, Il2CppSystem.IO.Stream original, ref byte[] bytes, ref bool attempted)
    {
        // hwa\ 곡 폴더: BMS가 있으면 변환(핫리로드 지원 + 캐싱), JSON보다 우선
        var bms = song.BmsPath;
        if (bms != null && File.Exists(bms) && TryProcessBmsChart(song, bms, original, ref bytes, ref attempted, out var bmsStream))
            return bmsStream;

        var chartPath = song.ChartPath;
        if (!File.Exists(chartPath) && !EnsureChartTemplate(chartPath, original, ref bytes, ref attempted))
            return original;

        return TryProcessJsonChart(song, chartPath, original, ref bytes, ref attempted);
    }

    private static bool TryProcessBmsChart(
        CustomChart song,
        string bms,
        Il2CppSystem.IO.Stream original,
        ref byte[] bytes,
        ref bool attempted,
        out Il2CppSystem.IO.Stream result)
    {
        try
        {
            var stamp = StampOf(bms, song.Song.MusicPath, song.Song.VideoPath);
            var bmsKey = CacheKey(bms, song);
            if (TryGetCache(s_bmsCache, bmsKey, stamp, out var cachedData))
            {
                result = ToStream(cachedData);
                return true;
            }
            if (!TryEnsureOriginalBytes(original, ref bytes, ref attempted))
            {
                result = original;
                return true;
            }

            var music = song.Song.MusicPath != null ? Path.GetFileName(song.Song.MusicPath) : "music.ogg";
            var baseObj = bytes.Length > 0 ? JsonNode.Parse(JsonMapFile.StripUtf8Bom(bytes)) as JsonObject : null;
            var converted = BmsConverter.Convert(BmsConverter.Parse(bms), music, song.Song.Lanes, baseObj);
            var chart = CustomSongs.PrepareChart(converted, baseObj, song);
            StoreCache(s_bmsCache, bmsKey, stamp, chart);
            Core.Log.Msg($"[CustomCharts] 커스텀 곡 BMS 적용: {song.Key} '{song.Song.Title}' ← {Path.GetFileName(bms)} ({chart.Length} bytes)");
            result = ToStream(chart);
            return true;
        }
        catch (Exception e)
        {
            Core.Log.Error($"[CustomCharts] {bms} 변환 실패, JSON 차트로 진행: {e}");
            result = null;
            return false;
        }
    }

    /// <summary>chart.json이 없으면 기반 차트에서 첫 노트만 남긴 템플릿을 만들어 둔다. 실패해도 원본 되감기가 필요할 때만 false.</summary>
    private static bool EnsureChartTemplate(string chartPath, Il2CppSystem.IO.Stream original, ref byte[] bytes, ref bool attempted)
    {
        if (!TryEnsureOriginalBytes(original, ref bytes, ref attempted)) return false;
        try
        {
            var template = CustomSongs.MakeFirstNoteChart(bytes);
            if (template.Length > 0)
            {
                WriteAllBytesAtomic(chartPath, template);
                Core.Log.Msg($"[CustomCharts] 첫 노트 차트 생성: {chartPath}");
            }
        }
        catch (Exception e) { Core.Log.Error($"[CustomCharts] 첫 노트 차트 생성 실패: {e.Message}"); }
        return true;
    }

    private static Il2CppSystem.IO.Stream TryProcessJsonChart(
        CustomChart song,
        string chartPath,
        Il2CppSystem.IO.Stream original,
        ref byte[] bytes,
        ref bool attempted)
    {
        try
        {
            var stamp = StampOf(chartPath, song.Song.MusicPath, song.Song.VideoPath);
            var jsonKey = CacheKey(chartPath, song);
            if (TryGetCache(s_jsonCache, jsonKey, stamp, out var cachedData)) return ToStream(cachedData);
            if (!TryEnsureOriginalBytes(original, ref bytes, ref attempted)) return original;

            var chart = CustomSongs.PrepareChart(EncodingHelper.ReadAllBytesShared(chartPath), bytes, song);
            StoreCache(s_jsonCache, jsonKey, stamp, chart);
            Core.Log.Msg($"[CustomCharts] 커스텀 곡 차트 적용: {song.Key} '{song.Song.Title}' ({chart.Length} bytes)");
            return ToStream(chart);
        }
        catch (Exception e)
        {
            Core.Log.Error($"[CustomCharts] {chartPath} 읽기/파싱 실패, 기반 차트 사용: {e.Message}");
            if (!TryEnsureOriginalBytes(original, ref bytes, ref attempted)) return original;
            return ToStream(bytes);
        }
    }

    private static void TryDumpOriginal(string safeKey, byte[] bytes)
    {
        var dumpName = !string.IsNullOrEmpty(safeKey) ? safeKey : $"unknown_{bytes.Length}";
        var dumpPath = Path.Combine(DumpDir, dumpName + ".json");
        if (!TextSanitizer.IsPathWithinDirectory(DumpDir, dumpPath))
        {
            Core.Log.Warning($"[CustomCharts] 덤프 경로가 지정 폴더를 벗어나 건너뜁니다: {dumpName}");
            return;
        }
        try
        {
            Directory.CreateDirectory(DumpDir);
            if (!File.Exists(dumpPath)) WriteAllBytesAtomic(dumpPath, bytes);
        }
        catch (Exception e) { Core.Log.Warning($"[CustomCharts] 덤프 실패: {e.Message}"); }
    }

    private static bool TryProcessOverrideChart(string key, string customPath, out Il2CppSystem.IO.Stream result)
    {
        try
        {
            var stamp = StampOf(customPath);
            if (TryGetCache(s_jsonCache, customPath, stamp, out var cachedData))
            {
                result = ToStream(cachedData);
                return true;
            }

            var custom = EncodingHelper.ReadAllBytesShared(customPath);
            StoreCache(s_jsonCache, customPath, stamp, custom);
            Core.Log.Msg($"[CustomCharts] 커스텀 차트 적용: {key} ({custom.Length} bytes)");
            result = ToStream(custom);
            return true;
        }
        catch (Exception e)
        {
            Core.Log.Error($"[CustomCharts] 커스텀 차트 읽기 실패, 원본 사용: {e.Message}");
            result = null;
            return false;
        }
    }
}

[HarmonyPatch(typeof(PatternParser), nameof(PatternParser.Parse), typeof(PatternPlayer), typeof(Il2CppSystem.IO.Stream))]
internal static class PatternParser_Parse_PlayerStream_Patch
{
    private const string Hook = "PatternParser.Parse(Player,Stream)";

    private static void Prefix(PatternPlayer patternPlayer, ref Il2CppSystem.IO.Stream patternStream)
    {
        if (HookGuard.IsDisabled(Hook)) return;
        try
        {
            patternStream = CustomCharts.ProcessPlayer(patternPlayer, patternStream);
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e, required: CustomSongs.Current != null))
                Core.Log.Error($"[CustomCharts] Parse(Player,Stream) 처리 실패: {e}");
        }
        CustomCharts.Handling = true;
    }

    private static void Finalizer() => CustomCharts.Handling = false;
}

[HarmonyPatch(typeof(PatternParser), nameof(PatternParser.Parse), typeof(Il2CppSystem.IO.Stream))]
internal static class PatternParser_Parse_Stream_Patch
{
    private const string Hook = "PatternParser.Parse(Stream)";

    private static void Prefix(ref Il2CppSystem.IO.Stream patternStream)
    {
        if (CustomCharts.Handling || HookGuard.IsDisabled(Hook)) return;
        try
        {
            var key = CustomSongs.Current?.Key;
            patternStream = CustomCharts.Process(key, patternStream);
            if (key != null) ModHealth.Mark("Parse");
        }
        catch (Exception e)
        {
            if (!HookGuard.Fail(Hook, e, required: CustomSongs.Current != null))
                Core.Log.Error($"[CustomCharts] Parse(Stream) 처리 실패: {e}");
        }
    }
}
