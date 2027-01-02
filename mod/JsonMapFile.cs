using System.Text.Json;

namespace PLATiNALAB.Mod;

/// <summary>
/// UserData\PLATiNALAB 아래의 작은 { "문자열": 정수 } JSON 파일(song_ids.json, song_ownership.json) 공용 읽기/쓰기.
/// 게임·MelonLoader 타입을 쓰지 않아 오프라인 하네스(PureLogicTests)가 그대로 검증한다.
/// - 쓰기: 임시 파일에 쓴 뒤 교체한다 (도중 종료로 본 파일이 잘리지 않게). 직전 본은 .bak으로 남는다.
/// - 읽기: 본 파일이 깨졌으면 .corrupt로 옮겨 남기고 .bak으로 복구한다 (복구했으면 본 파일도 바로 되살린다).
/// </summary>
internal static class JsonMapFile
{
    /// <summary>
    /// Unreadable (62차): 본 파일이 잠겨(I/O 오류) 읽지 못했고 .bak도 없다. 내용은 멀쩡할 수 있으므로 호출부는 이 빈 맵으로
    /// 본 파일을 덮어쓰면 안 된다 (예전에는 Reset과 구분되지 않아, 시작 시 백신·동기화 도구가 잠깐 잠근 것만으로
    /// 이후 저장이 곡 번호·소유 기록 전체를 일부 기록으로 덮어썼다).
    /// RecoveredFromBackupUnreadable: 본 파일이 잠겨(I/O 오류) 읽지 못해 .bak으로 임시 복구함. 본 파일은 멀쩡할 수 있으므로 덮어쓰지 않아야 한다.
    /// </summary>
    public enum LoadResult { Ok, RecoveredFromBackup, Reset, Unreadable, RecoveredFromBackupUnreadable }

    private static readonly JsonSerializerOptions s_writeOptions = new() { WriteIndented = true };
    private static readonly object s_writeLock = new();
    /// <summary>
    /// File.Replace 폴백 경고를 이미 남긴 경로 (53차). FAT32·네트워크 드라이브에서는 저장할 때마다(소유 기록은 변경 3초 뒤마다)
    /// 같은 경고가 반복됐다. 볼륨 특성이라 실행 중에 바뀌지 않으므로 경로마다 한 번만 남긴다. s_writeLock 안에서만 쓴다.
    /// </summary>
    private static readonly HashSet<string> s_replaceWarned = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>파일이 없으면 빈 맵으로 성공. 내용이 깨졌으면 false. 키가 비었거나 값이 <paramref name="minValue"/> 미만인 항목은 버린다.</summary>
    public static bool TryRead(string path, out Dictionary<string, int> map, out string error, int minValue = int.MinValue) =>
        TryReadCore(path, out map, out error, out _, minValue);

    /// <summary>UTF-8 BOM(EF BB BF)이 있으면 건너뛴 슬라이스를 돌려준다 (할당 없음).</summary>
    internal static ReadOnlySpan<byte> StripUtf8Bom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes[3..] : bytes;

    private static bool TryReadCore(string path, out Dictionary<string, int> map, out string error, out bool isIoError, int minValue = int.MinValue)
    {
        map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        error = null;
        isIoError = false;
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return true;
            using var fs = File.OpenRead(path);
            if (fs.Length >= 3)
            {
                Span<byte> bom = stackalloc byte[3];
                int read = fs.Read(bom);
                if (!(read == 3 && bom[0] == 0xEF && bom[1] == 0xBB && bom[2] == 0xBF))
                    fs.Position = 0;
            }
            var parsed = JsonSerializer.Deserialize<Dictionary<string, int>>(fs);
            if (parsed == null)
            {
                error = "JSON 루트가 null입니다";
                return false;
            }
            foreach (var (k, v) in parsed)
                if (!string.IsNullOrWhiteSpace(k) && v >= minValue) map[k] = v;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            isIoError = true;
            error = e.Message;
            return false;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
    }

    /// <summary>
    /// 읽기 + 손상 복구. 본 파일이 깨졌으면 .corrupt로 옮기고 .bak에서 복구한다. 둘 다 안 되면 빈 맵(<see cref="LoadResult.Reset"/>).
    /// 일시적 파일 잠금(I/O 오류)일 때는 정상일 수 있는 본 파일을 .corrupt로 옮기지 않고 .bak 폴백만 시도한다.
    /// <paramref name="warn"/>에는 사람이 읽을 경고가 들어간다 (로거를 받지 않아 하네스에서도 돈다).
    /// </summary>
    public static Dictionary<string, int> LoadWithRecovery(string path, Action<string> warn, out LoadResult result, int minValue = int.MinValue)
    {
        result = LoadResult.Ok;
        if (TryReadCore(path, out var map, out var error, out bool isIoError, minValue)) return map;
        var name = Path.GetFileName(path);
        warn?.Invoke($"{name} 읽기 실패: {error}");
        if (!isIoError)
        {
            try { File.Move(path, path + ".corrupt", overwrite: true); }
            catch (Exception e) { warn?.Invoke($"손상된 {name} 보관 실패: {e.Message}"); }
        }
        if (TryReadCore(path + ".bak", out map, out _, out _, minValue) && map.Count > 0)
        {
            warn?.Invoke(isIoError
                ? $"{name} 잠금/접근 실패로 {name}.bak에서 항목 {map.Count}개를 임시 복구했습니다"
                : $"{name}.bak에서 항목 {map.Count}개를 복구했습니다 (손상 파일: {name}.corrupt)");
            if (!isIoError) Write(path, map, warn);
            result = isIoError ? LoadResult.RecoveredFromBackupUnreadable : LoadResult.RecoveredFromBackup;
            return map;
        }
        warn?.Invoke(isIoError
            ? $"복구할 백업이 없어 {name}을(를) 빈 맵으로 시작합니다 (파일은 그대로 두고 덮어쓰지 않습니다)"
            : $"복구할 백업이 없어 {name}을(를) 새로 시작합니다 (손상 파일: {name}.corrupt)");
        result = isIoError ? LoadResult.Unreadable : LoadResult.Reset;
        return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    public static bool Write(string path, IReadOnlyDictionary<string, int> map, Action<string> warn)
    {
        if (string.IsNullOrEmpty(path) || map == null) return false;
        lock (s_writeLock)
        {
            var tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var json = JsonSerializer.Serialize(map, s_writeOptions);
                File.WriteAllText(tmp, json);
                if (!File.Exists(path)) File.Move(tmp, path);
                else
                {
                    try { File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true); }
                    catch (Exception e) when (e is PlatformNotSupportedException or IOException or UnauthorizedAccessException)
                    {
                        // File.Replace를 지원하지 않는 볼륨(FAT32·네트워크 드라이브·일부 동기화 폴더)이나 .bak이 잠긴 경우 (20차):
                        // 백업은 복사로 남기고 본 파일은 덮어쓰기 이동으로 교체한다 (원자성은 약하지만 저장 자체는 성공시킨다).
                        try { File.Copy(path, path + ".bak", overwrite: true); } catch { /* 백업 실패는 저장을 막지 않는다 */ }
                        File.Move(tmp, path, overwrite: true);
                        if (s_replaceWarned.Count < 128 && s_replaceWarned.Add(path))
                            warn?.Invoke($"{Path.GetFileName(path)}: 교체 저장(File.Replace) 불가 → 덮어쓰기로 저장 ({e.GetType().Name}, 이후 같은 경고 생략)");
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                warn?.Invoke($"{Path.GetFileName(path)} 저장 실패: {e.Message}");
                return false;
            }
        }
    }
}
