using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;

namespace PLATiNALAB.Mod;

/// <summary>
/// music.ogg / video.mp4의 재생 길이(초)를 파일 헤더에서 읽는다.
/// 게임은 차트 endPosition(→ PatternData.DurationMicroSec)에서 곡을 끝내므로, 커스텀 곡 차트를 미디어 길이에 맞추는 데 쓴다.
/// </summary>
internal static class MediaDuration
{
    private sealed class CacheKeyComparer : IEqualityComparer<(string Kind, string Path)>
    {
        public static readonly CacheKeyComparer Instance = new();
        public bool Equals((string Kind, string Path) x, (string Kind, string Path) y) =>
            string.Equals(x.Kind, y.Kind, StringComparison.Ordinal)
            && string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string Kind, string Path) obj) =>
            HashCode.Combine(
                obj.Kind == null ? 0 : StringComparer.Ordinal.GetHashCode(obj.Kind),
                obj.Path == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path));
    }

    private const int MaxCache = 64;
    private static readonly ConcurrentDictionary<(string Kind, string Path), (long Ticks, long Length, double? Duration)> s_cache = new(CacheKeyComparer.Instance);
    private static readonly object s_cacheLock = new();
    private static int s_cacheCount;

    /// <summary>Ogg Vorbis: 마지막 페이지의 granule position / 식별 헤더의 샘플레이트. 대용량 파일 전체 로드 없이 스트림 앞/뒤만 읽는다.</summary>
    public static double? Ogg(string path) => Cached("ogg", path, ReadOgg);

    /// <summary>
    /// 음원 길이. RIFF 헤더면 WAV, 아니면 Ogg Vorbis로 읽는다 (CustomMedia.CreateAudioClip과 같은 기준).
    /// 한 번 연 FileStream을 되감아 그대로 넘겨 이중 파일 오픈 syscall을 피한다.
    /// 읽지 못하면 null — 호출부가 경고해야 곡이 기반 곡 길이에서 조용히 끝나지 않는다.
    /// </summary>
    public static double? Audio(string path) => Cached("audio", path, ReadAudio);

    private static FileStream OpenSharedRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static double? ReadAudio(string path)
    {
        try
        {
            Span<byte> magic = stackalloc byte[4];
            using var fs = OpenSharedRead(path);
            if (!fs.CanSeek) return null;
            bool isRiff = fs.Read(magic) == 4 && magic.SequenceEqual("RIFF"u8);
            fs.Position = 0;
            return isRiff ? ReadWav(fs) : ReadOgg(fs);
        }
        catch (Exception e) { Core.Log.Warning($"[MediaDuration] 음원 길이 읽기 실패: {e.Message}"); return null; }
    }

    /// <summary>WAV: fmt 청크의 byteRate와 data 청크 크기. data 크기가 0이거나 0xFFFFFFFF(스트리밍 기록)면 파일 끝까지로 본다.</summary>
    private static double? ReadWav(FileStream fs)
    {
        try
        {
            long len = fs.Length;
            if (len < 44) return null;
            Span<byte> hdr = stackalloc byte[12];
            ReadFully(fs, hdr);
            if (!hdr[8..12].SequenceEqual("WAVE"u8)) return null;

            ulong byteRate = 0;
            long dataLen = 0;
            Span<byte> chunk = stackalloc byte[8];
            Span<byte> fmt = stackalloc byte[16];
            long pos = 12;
            while (pos + 8 <= len)
            {
                if (!TryReadWavChunk(fs, len, chunk, fmt, ref pos, ref byteRate, ref dataLen, out var duration)) break;
                if (duration.HasValue) return duration.Value;
            }
        }
        catch (Exception e) { Core.Log.Warning($"[MediaDuration] wav 길이 읽기 실패: {e.Message}"); }
        return null;
    }

    private static bool TryReadWavChunk(
        FileStream fs,
        long fileLen,
        Span<byte> chunk,
        Span<byte> fmt,
        ref long pos,
        ref ulong byteRate,
        ref long dataLen,
        out double? duration)
    {
        duration = null;
        fs.Position = pos;
        ReadFully(fs, chunk);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
        long body = pos + 8;
        if (chunk[..4].SequenceEqual("fmt "u8) && size >= 16 && body + 16 <= fileLen)
        {
            ReadFully(fs, fmt);
            byteRate = BinaryPrimitives.ReadUInt32LittleEndian(fmt[8..]);
            // 50차: byteRate를 0으로 적는 인코더가 있다 → 샘플레이트 × blockAlign으로 계산 (ulong으로 32비트 오버플로 방지)
            if (byteRate == 0)
                byteRate = (ulong)BinaryPrimitives.ReadUInt32LittleEndian(fmt[4..]) * BinaryPrimitives.ReadUInt16LittleEndian(fmt[12..]);
        }
        else if (chunk[..4].SequenceEqual("data"u8))
        {
            dataLen = size == 0 || size == uint.MaxValue || body + size > fileLen ? fileLen - body : size;
        }
        if (byteRate > 0 && dataLen > 0)
        {
            duration = dataLen / (double)byteRate;
            return true;
        }
        long nextPos = body + size + (size & 1); // 청크는 짝수 바이트로 정렬된다
        if (nextPos <= pos || nextPos > fileLen) return false; // 비정상 청크 오버플로/초과 길이 방어
        pos = nextPos;
        return true;
    }

    /// <summary>MP4: moov/mvhd 박스의 duration / timescale.</summary>
    public static double? Mp4(string path) => Cached("mp4", path, ReadMp4);

    private static double? Cached(string kind, string path, Func<string, double?> reader)
    {
        if (string.IsNullOrEmpty(path)) return null;
        long ticks = 0, length = -1;
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) return null;
            ticks = fi.LastWriteTimeUtc.Ticks;
            length = fi.Length;
        }
        catch { return null; }
        var key = (kind, path);
        if (s_cache.TryGetValue(key, out var cached) && cached.Ticks == ticks && cached.Length == length)
            return cached.Duration;

        var dur = reader(path);
        if (dur is { } d && (d <= 0 || double.IsNaN(d) || double.IsInfinity(d))) dur = null;
        var entry = (ticks, length, dur);
        lock (s_cacheLock)
        {
            if (s_cacheCount >= MaxCache)
            {
                s_cache.Clear();
                s_cacheCount = 0;
            }
            if (s_cache.TryAdd(key, entry)) s_cacheCount++;
            else s_cache[key] = entry;
        }
        return dur;
    }

    private static double? ReadOgg(string path)
    {
        try
        {
            using var fs = OpenSharedRead(path);
            if (!fs.CanSeek) return null;
            return ReadOgg(fs);
        }
        catch (Exception e) { Core.Log.Warning($"[MediaDuration] ogg 길이 읽기 실패: {e.Message}"); return null; }
    }

    private static double? ReadOgg(FileStream fs)
    {
        byte[] headBuf = null, tailBuf = null;
        try
        {
            long fileLen = fs.Length;
            if (fileLen < 64) return null;

            // 1. 앞부분(최대 8KB)에서 식별 헤더(\u0001vorbis) 및 샘플레이트 찾기
            int headSize = (int)Math.Min(8192, fileLen);
            headBuf = ArrayPool<byte>.Shared.Rent(headSize);
            ReadFully(fs, headBuf, 0, headSize);
            int vorbis = headBuf.AsSpan(0, headSize).IndexOf("\u0001vorbis"u8);
            if (vorbis < 0 || vorbis + 16 > headSize) return null;
            uint rate = BinaryPrimitives.ReadUInt32LittleEndian(headBuf.AsSpan(vorbis + 12));
            if (rate == 0) return null;
            // 첫 페이지의 비트스트림 일련번호. 끝부분 역탐색에서 오디오 데이터 속 우연한 "OggS" 바이트나
            // 다른 논리 스트림의 페이지를 마지막 페이지로 오인하지 않도록 같은 일련번호만 받는다.
            uint? serial = headSize >= 27 && headBuf[4] == 0 && headBuf.AsSpan(0, 4).SequenceEqual("OggS"u8)
                ? BinaryPrimitives.ReadUInt32LittleEndian(headBuf.AsSpan(14))
                : null;

            // 2. 뒷부분(최대 128KB)에서 마지막 OggS 페이지를 역순 탐색 (ArrayPool로 LOH 할당 방지)
            int tailSize = (int)Math.Min(131072, fileLen);
            fs.Position = fileLen - tailSize;
            tailBuf = ArrayPool<byte>.Shared.Rent(tailSize);
            ReadFully(fs, tailBuf, 0, tailSize);

            var tail = tailBuf.AsSpan(0, tailSize);
            var oggS = "OggS"u8;
            for (int i = tailSize - 27; i >= 0; i--)
            {
                if (tail[i] != (byte)'O' || !tail.Slice(i, 4).SequenceEqual(oggS)) continue;
                // 페이지 헤더 검증: 버전 0, header_type 예약 비트(상위 5비트) 0, 세그먼트 테이블이 버퍼 안에 있음, 같은 논리 스트림
                if (tail[i + 4] != 0 || (tail[i + 5] & 0xF8) != 0 || i + 27 + tail[i + 26] > tailSize) continue;
                if (serial != null && BinaryPrimitives.ReadUInt32LittleEndian(tail.Slice(i + 14)) != serial.Value) continue;
                long granule = BinaryPrimitives.ReadInt64LittleEndian(tail.Slice(i + 6));
                if (granule > 0) return granule / (double)rate;
            }
        }
        catch (Exception e) { Core.Log.Warning($"[MediaDuration] ogg 길이 읽기 실패: {e.Message}"); }
        finally
        {
            if (headBuf != null) ArrayPool<byte>.Shared.Return(headBuf);
            if (tailBuf != null) ArrayPool<byte>.Shared.Return(tailBuf);
        }
        return null;
    }

    private static double? ReadMp4(string path)
    {
        try
        {
            using var fs = OpenSharedRead(path);
            if (!fs.CanSeek) return null;
            var moov = FindBox(fs, 0, fs.Length, "moov"u8);
            if (moov == null) return null;
            var mvhd = FindBox(fs, moov.Value.start, moov.Value.end, "mvhd"u8);
            if (mvhd == null) return null;
            long bodyLen = mvhd.Value.end - mvhd.Value.start;
            if (bodyLen < 20) return null;
            fs.Position = mvhd.Value.start;
            int toRead = (int)Math.Min(32, bodyLen);
            Span<byte> buf = stackalloc byte[toRead];
            ReadFully(fs, buf);
            if (!TryReadVersionedDuration(buf, offsetV0: 16, offsetV1: 24, out ulong dur)) return null;
            uint scale = BinaryPrimitives.ReadUInt32BigEndian(buf[(buf[0] == 1 ? 20 : 12)..]);
            if (scale == 0) return null;
            // 50차: fragmented MP4(OBS 조각 MP4 등)는 mvhd 길이가 0/미정이고 전체 길이가 moov/mvex/mehd에 있다 (같은 timescale)
            if (dur == 0) dur = ReadMehdDuration(fs, moov.Value.start, moov.Value.end);
            return dur == 0 ? null : dur / (double)scale;
        }
        catch (Exception e) { Core.Log.Warning($"[MediaDuration] mp4 길이 읽기 실패: {e.Message}"); }
        return null;
    }

    /// <summary>moov/mvex/mehd의 fragment_duration (version 0: 32비트, 1: 64비트). 없거나 미정이면 0.</summary>
    private static ulong ReadMehdDuration(FileStream fs, long moovStart, long moovEnd)
    {
        var mvex = FindBox(fs, moovStart, moovEnd, "mvex"u8);
        if (mvex == null) return 0;
        var mehd = FindBox(fs, mvex.Value.start, mvex.Value.end, "mehd"u8);
        if (mehd == null) return 0;
        long len = mehd.Value.end - mehd.Value.start;
        if (len < 8) return 0;
        fs.Position = mehd.Value.start;
        Span<byte> b = stackalloc byte[12];
        int toRead = (int)Math.Min(12, len);
        ReadFully(fs, b[..toRead]);
        return TryReadVersionedDuration(b[..toRead], offsetV0: 4, offsetV1: 4, out ulong dur) ? dur : 0;
    }

    /// <summary>ISO/IEC 14496-12 FullBox version 0(32비트) / 1(64비트) 길이 필드. 모든 비트가 1이면 미정(0).</summary>
    private static bool TryReadVersionedDuration(ReadOnlySpan<byte> body, int offsetV0, int offsetV1, out ulong value)
    {
        value = 0;
        if (body.IsEmpty) return false;
        if (body[0] == 1)
        {
            if (body.Length < offsetV1 + 8) return false;
            ulong raw = BinaryPrimitives.ReadUInt64BigEndian(body[offsetV1..]);
            value = raw == ulong.MaxValue ? 0 : raw;
            return true;
        }
        if (body[0] == 0)
        {
            if (body.Length < offsetV0 + 4) return false;
            uint raw = BinaryPrimitives.ReadUInt32BigEndian(body[offsetV0..]);
            value = raw == uint.MaxValue ? 0 : raw;
            return true;
        }
        return false;
    }

    /// <summary>[from, to) 범위에서 박스를 찾아 내용 범위(헤더 제외)를 돌려준다.</summary>
    private static (long start, long end)? FindBox(FileStream fs, long from, long to, ReadOnlySpan<byte> type)
    {
        Span<byte> header = stackalloc byte[16];
        long pos = from;
        while (pos + 8 <= to)
        {
            fs.Position = pos;
            ReadFully(fs, header[..8]);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            int headerSize = 8;
            if (size == 1)
            {
                if (pos + 16 > to) return null;
                ReadFully(fs, header[8..16]);
                ulong wide = BinaryPrimitives.ReadUInt64BigEndian(header[8..]);
                if (wide > (ulong)(to - pos)) return null;
                size = (long)wide;
                headerSize = 16;
            }
            else if (size == 0) size = to - pos;
            if (size < headerSize || size <= 0 || size > to - pos) return null;
            if (header[4..8].SequenceEqual(type)) return (pos + headerSize, pos + size);
            pos += size;
        }
        return null;
    }

    /// <summary>net6에는 Stream.ReadExactly가 없다.</summary>
    private static void ReadFully(Stream s, byte[] buffer, int offset, int count) =>
        ReadFully(s, buffer.AsSpan(offset, count));

    private static void ReadFully(Stream s, Span<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            int n = s.Read(buffer);
            if (n <= 0) throw new EndOfStreamException();
            buffer = buffer[n..];
        }
    }
}
