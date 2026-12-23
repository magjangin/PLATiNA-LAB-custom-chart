using Il2CppInterop.Runtime;

namespace PLATiNALAB.Mod;

/// <summary>
/// IL2CPP 문자열(UTF-16 버퍼)을 관리 문자열로 바꾸지 않고 검사한다.
/// 모든 곡·모든 리소스 로드에서 도는 훅(Locate, 커버)이 커스텀 곡이 아닌 경우를 할당 없이 걸러 내는 데 쓴다.
/// </summary>
internal static class NativeStrings
{
    public static unsafe bool Contains(IntPtr il2cppString, string needle)
    {
        if (string.IsNullOrEmpty(needle)) return false;
        if (!TryGetChars(il2cppString, out var chars, out int length) || length < needle.Length) return false;
        return new ReadOnlySpan<char>(chars, length).IndexOf(needle.AsSpan(), StringComparison.Ordinal) >= 0;
    }

    public static unsafe bool StartsWith(IntPtr il2cppString, string prefix)
    {
        if (string.IsNullOrEmpty(prefix)) return false;
        if (!TryGetChars(il2cppString, out var chars, out int length) || length < prefix.Length) return false;
        return new ReadOnlySpan<char>(chars, prefix.Length).SequenceEqual(prefix.AsSpan());
    }

    /// <summary>IL2CPP 문자열과 관리 문자열이 같은지 (null은 IntPtr.Zero와 같다고 본다). 자체 검증용.</summary>
    public static unsafe bool EqualsManaged(IntPtr il2cppString, string managed)
    {
        if (il2cppString == IntPtr.Zero || managed == null) return il2cppString == IntPtr.Zero && managed == null;
        if (!TryGetChars(il2cppString, out var chars, out int length) || length != managed.Length) return false;
        return new ReadOnlySpan<char>(chars, length).SequenceEqual(managed.AsSpan());
    }

    private static unsafe bool TryGetChars(IntPtr il2cppString, out char* chars, out int length)
    {
        chars = null;
        length = 0;
        if (il2cppString == IntPtr.Zero) return false;
        length = IL2CPP.il2cpp_string_length(il2cppString);
        chars = IL2CPP.il2cpp_string_chars(il2cppString);
        return chars != null && length >= 0 && length <= 1_000_000;
    }
}
