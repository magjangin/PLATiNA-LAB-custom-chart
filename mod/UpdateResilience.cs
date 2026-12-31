using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace PLATiNALAB.Mod;

/// <summary>
/// 게임 버전 업데이트 및 컴파일러 백킹 필드/시그니처 변경에 대응하기 위한 업데이트 내성(Update Resilience) 유틸리티.
/// </summary>
internal static class UpdateResilience
{
    private const BindingFlags DeclaredInstanceFlags =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private const int MaxCacheEntries = 512;

    // 판정 훅(게임 루프 스레드)과 메인 스레드가 함께 쓴다. 못 찾은 결과(null)도 저장해 매번 다시 탐색하지 않는다.
    private static readonly ConcurrentDictionary<(Type, string), PropertyInfo> s_propertyCache = new();
    private static readonly object s_propertyCacheLock = new();
    private static int s_propertyCacheCount;
    private static readonly ConcurrentDictionary<(Type, string, bool), MemberInfo> s_backingCache = new();
    private static readonly object s_backingCacheLock = new();
    private static int s_backingCacheCount;

    /// <summary>
    /// 프로퍼티 또는 백킹 멤버를 찾아 안전하게 값을 설정한다.
    /// 1. 상속 계층을 포함한 public/non-public 프로퍼티 setter 시도
    /// 2. 백킹 멤버 이름 후보(_X_k__BackingField, &lt;X&gt;k__BackingField, _x, _X, m_X, X)를 필드 → 프로퍼티 순으로 검색.
    ///    Il2CppInterop은 IL2CPP 필드를 관리 필드가 아니라 같은 이름의 <b>프로퍼티</b>로 노출하므로(예: Song._Id_k__BackingField),
    ///    필드만 찾으면 인터롭 타입에서는 백킹 폴백이 한 번도 성공하지 못한다 (11차 감사에서 발견).
    /// </summary>
    public static bool SafeSetFieldOrProperty(object target, string memberName, object value)
    {
        if (target == null || string.IsNullOrEmpty(memberName)) return false;
        if (target is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase il2 && il2.WasCollected) return false;
        var type = target.GetType();

        var prop = FindProperty(type, memberName);
        if (prop != null && prop.CanWrite && TrySet(prop, target, value)) return true;

        var backing = FindBacking(type, memberName, write: true);
        return backing != null && TrySet(backing, target, value);
    }

    /// <summary>
    /// 프로퍼티 또는 백킹 멤버에서 값을 안전하게 읽어온다.
    /// </summary>
    public static T SafeGetFieldOrProperty<T>(object target, string memberName, T defaultValue = default)
    {
        if (target == null || string.IsNullOrEmpty(memberName)) return defaultValue;
        if (target is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase il2 && il2.WasCollected) return defaultValue;
        var type = target.GetType();

        var prop = FindProperty(type, memberName);
        if (prop != null && prop.CanRead && TryGetRaw(prop, target, out var raw))
            return TryCast(raw, out T value) ? value : defaultValue;

        var backing = FindBacking(type, memberName, write: false);
        return backing != null && TryGetRaw(backing, target, out raw) && TryCast(raw, out T bval) ? bval : defaultValue;
    }

    /// <summary>
    /// 인스턴스 없이 타입만으로 폴백이 이 이름을 찾을 수 있는지 (SafeSet/SafeGet과 같은 탐색).
    /// tools/interop-harness의 [Reflect] 검증이 호출부의 정적 타입·문자열 이름으로 이 메서드를 불러, 이름 오타나
    /// 업데이트로 사라진 멤버를 게임 실행 없이 잡는다 (폴백은 직접 경로가 깨졌을 때만 돌기 때문에 실기에서는 늦게 드러난다).
    /// </summary>
    internal static bool CanResolve(Type type, string memberName, bool write)
    {
        if (type == null || string.IsNullOrEmpty(memberName)) return false;
        var prop = FindProperty(type, memberName);
        if (prop != null && (write ? prop.CanWrite : prop.CanRead)) return true;
        return FindBacking(type, memberName, write) != null;
    }

    private static bool TrySet(MemberInfo member, object target, object value)
    {
        try
        {
            switch (member)
            {
                case PropertyInfo p: p.SetValue(target, ConvertValue(value, p.PropertyType)); return true;
                case FieldInfo f: f.SetValue(target, ConvertValue(value, f.FieldType)); return true;
            }
        }
        catch { }
        return false;
    }

    private static bool TryGetRaw(MemberInfo member, object target, out object raw)
    {
        try
        {
            raw = member switch
            {
                PropertyInfo p => p.GetValue(target),
                FieldInfo f => f.GetValue(target),
                _ => null,
            };
            return true;
        }
        catch { }
        raw = null;
        return false;
    }

    private static object ConvertValue(object value, Type targetType)
    {
        if (value == null || targetType.IsInstanceOfType(value)) return value;
        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        return TryConvertToUnderlying(value, underlying, out var converted) ? converted : value;
    }

    private static bool TryCast<T>(object raw, out T value)
    {
        if (raw == null)
        {
            value = default;
            return !typeof(T).IsValueType || Nullable.GetUnderlyingType(typeof(T)) != null;
        }
        if (raw is T direct) { value = direct; return true; }
        var underlying = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (TryConvertToUnderlying(raw, underlying, out var converted))
        {
            value = (T)converted;
            return true;
        }
        value = default;
        return false;
    }

    private static bool TryConvertToUnderlying(object raw, Type underlying, out object converted)
    {
        try
        {
            if (underlying.IsEnum)
            {
                if (raw is string s)
                {
                    converted = Enum.Parse(underlying, s, ignoreCase: true);
                    return true;
                }
                var rawNum = raw is IConvertible
                    ? Convert.ChangeType(raw, Enum.GetUnderlyingType(underlying), CultureInfo.InvariantCulture)
                    : raw;
                converted = Enum.ToObject(underlying, rawNum);
                return true;
            }
            if (raw is IConvertible && typeof(IConvertible).IsAssignableFrom(underlying))
            {
                converted = Convert.ChangeType(raw, underlying, CultureInfo.InvariantCulture);
                return true;
            }
        }
        catch { }
        converted = null;
        return false;
    }

    private static void CacheWithLimit<TKey, TValue>(
        ConcurrentDictionary<TKey, TValue> cache,
        object cacheLock,
        ref int count,
        TKey key,
        TValue value)
    {
        lock (cacheLock)
        {
            if (count >= MaxCacheEntries)
            {
                cache.Clear();
                count = 0;
            }
            if (cache.TryAdd(key, value)) count++;
        }
    }

    private static PropertyInfo FindProperty(Type type, string memberName)
    {
        var key = (type, memberName);
        if (s_propertyCache.TryGetValue(key, out var cached)) return cached;
        var found = FindPropertyUncached(key);
        CacheWithLimit(s_propertyCache, s_propertyCacheLock, ref s_propertyCacheCount, key, found);
        return found;
    }

    private static PropertyInfo FindPropertyUncached((Type Type, string Name) key)
    {
        for (var cur = key.Type; cur != null && cur != typeof(object); cur = cur.BaseType)
        {
            var prop = FindDeclaredProperty(cur, key.Name, requireWrite: null);
            if (prop != null) return prop;
        }
        return null;
    }

    private static PropertyInfo FindDeclaredProperty(Type type, string name, bool? requireWrite)
    {
        try
        {
            var prop = type.GetProperty(name, DeclaredInstanceFlags);
            if (prop != null && prop.GetIndexParameters().Length == 0 && MatchesAccess(prop, requireWrite))
                return prop;
        }
        catch (AmbiguousMatchException)
        {
            // 같은 이름의 인덱서 오버로드가 여럿 있을 때 비인덱서 프로퍼티를 놓치지 않도록 직접 순회한다
            try
            {
                foreach (var p in type.GetProperties(DeclaredInstanceFlags))
                {
                    if (p.Name == name && p.GetIndexParameters().Length == 0 && MatchesAccess(p, requireWrite))
                        return p;
                }
            }
            catch { }
        }
        catch { }
        return null;
    }

    private static bool MatchesAccess(PropertyInfo prop, bool? requireWrite) =>
        requireWrite == null || (requireWrite.Value ? prop.CanWrite : prop.CanRead);

    /// <summary>
    /// 백킹 멤버 이름 후보를 상속 계층까지 필드 → 프로퍼티 순으로 찾는다. 프로퍼티는 쓰기/읽기 가능한 것만 돌려준다.
    /// 인터롭 타입은 IL2CPP 필드를 프로퍼티로, 순수 관리 타입은 필드로 노출하므로 둘 다 본다.
    /// </summary>
    private static MemberInfo FindBacking(Type type, string memberName, bool write)
    {
        var key = (type, memberName, write);
        if (s_backingCache.TryGetValue(key, out var cached)) return cached;
        var found = FindBackingUncached(key);
        CacheWithLimit(s_backingCache, s_backingCacheLock, ref s_backingCacheCount, key, found);
        return found;
    }

    private static MemberInfo FindBackingUncached((Type Type, string Name, bool Write) key)
    {
        var name = key.Name;
        var candidates = new List<string>(10);
        void Add(string c) { if (!candidates.Contains(c)) candidates.Add(c); }
        Add($"_{name}_k__BackingField");
        Add($"<{name}>k__BackingField");
        Add($"_{char.ToLowerInvariant(name[0])}{name[1..]}");
        Add($"_{name}");
        Add($"m_{name}");
        if (name[0] != '_')
            Add($"m_{char.ToLowerInvariant(name[0])}{name[1..]}");
        Add(name);
        if (name[0] == '_' && name.Length > 1)
        {
            var trimmed = name.TrimStart('_');
            if (trimmed.Length > 0)
            {
                var pascal = $"{char.ToUpperInvariant(trimmed[0])}{trimmed[1..]}";
                Add($"_{trimmed}_k__BackingField");
                Add($"<{trimmed}>k__BackingField");
                Add($"_{pascal}_k__BackingField");
                Add($"<{pascal}>k__BackingField");
                Add($"m_{trimmed}");
                Add($"m_{pascal}");
                Add(trimmed);
                Add(pascal);
            }
        }
        for (var cur = key.Type; cur != null && cur != typeof(object); cur = cur.BaseType)
        {
            foreach (var candidate in candidates)
            {
                FieldInfo field = null;
                try { field = cur.GetField(candidate, DeclaredInstanceFlags); } catch { }
                if (field != null && !(key.Write && (field.IsInitOnly || field.IsLiteral))) return field;
                var prop = FindDeclaredProperty(cur, candidate, key.Write);
                if (prop != null) return prop;
            }
        }
        return null;
    }

    /// <summary>
    /// Il2Cpp Action을 호출하는 람다를 만들어 before/원본/after 실행을 각각 try-catch로 감싼다.
    /// 인터롭을 통해 관리 코드로 올라온 예외(Il2CppException 등)만 경고로 남기며, 네이티브 크래시(AV 등)는 막지 못한다.
    /// 클로저가 original 프록시를 참조하긴 하지만, 이 래퍼를 GC 수명 문제의 대책으로 검증한 적은 없다.
    /// </summary>
    public static Il2CppSystem.Action WrapAction(Il2CppSystem.Action original, Action before = null, Action after = null)
    {
        if (original is null && before is null && after is null) return null;

        return (Il2CppSystem.Action)(() =>
        {
            try { before?.Invoke(); } catch (Exception e) { Core.Log.Warning($"[Resilience] Action Before 래퍼 예외: {e.Message}"); }
            try { if (original is not null && !original.WasCollected) original.Invoke(); } catch (Exception e) { Core.Log.Warning($"[Resilience] Action 원본 대리자 실행 예외: {e.Message}"); }
            try { after?.Invoke(); } catch (Exception e) { Core.Log.Warning($"[Resilience] Action After 래퍼 예외: {e.Message}"); }
        });
    }
}
