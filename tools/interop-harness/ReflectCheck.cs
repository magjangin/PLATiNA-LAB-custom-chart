// [Reflect] 리플렉션 폴백 이름 검증 (11차 감사).
// UpdateResilience.SafeSetFieldOrProperty / SafeGetFieldOrProperty에 넘기는 문자열 멤버 이름은 직접 경로가 깨졌을 때만 쓰이므로
// 이름 오타나 업데이트로 사라진 멤버가 실기에서 가장 늦게 드러난다. 모드 IL을 스택 시뮬레이션해 호출부마다
// (대상 인자의 정적 타입, 이름 문자열)을 뽑고, 모드 자신의 UpdateResilience.CanResolve로 인터롭 타입에서 찾히는지 확인한다.
// 자기 인자를 그대로 넘기는 메서드(SetSongField, CopyMember 등)는 "이름 전달 래퍼"로 인식해 그 호출부를 대신 검사한다.
using System.Reflection;
using Slot = IlCallSites.Slot;

static class ReflectCheck
{
    sealed record Sink(int Target, int Name, bool Write);

    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static int Run(Assembly modAsm, string interopDir)
    {
        var ur = modAsm.GetType("PLATiNALAB.Mod.UpdateResilience");
        var canResolve = ur?.GetMethod("CanResolve", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        if (canResolve == null)
        {
            Console.WriteLine("   [FAIL Reflect] UpdateResilience.CanResolve를 찾지 못함");
            return 1;
        }

        // 자기 검증: CanResolve가 항상 true/false가 되는 퇴행을 막는다. SongCatalog.Entry.Id는 getter만 있어
        // 인터롭 백킹 프로퍼티(_Id_k__BackingField)로만 쓸 수 있다 — 10차까지의 필드 전용 탐색은 여기서 false였다.
        var songEntry = Type.GetType("Il2CppPlatinaLab.DataModel.Catalog.SongCatalog+Entry, Il2CppPlatinaLab.DataModel", throwOnError: false);
        if (songEntry == null
            || !(bool)canResolve.Invoke(null, new object[] { songEntry, "Id", true })
            || (bool)canResolve.Invoke(null, new object[] { songEntry, "__no_such_member__", false }))
        {
            Console.WriteLine("   [FAIL Reflect] CanResolve 자기 검증 실패 (SongCatalog.Entry.Id 쓰기 = true, 없는 이름 = false 기대)");
            return 1;
        }

        var sinks = new Dictionary<MethodBase, List<Sink>>();
        foreach (var m in ur.GetMethods(All))
        {
            if (m.Name == "SafeSetFieldOrProperty") sinks[m] = new() { new Sink(0, 1, true) };
            else if (m.Name == "SafeGetFieldOrProperty") sinks[m] = new() { new Sink(0, 1, false) };
        }

        var methods = PLATiNALAB.Mod.InteropNames.SafeGetTypes(modAsm)
            .SelectMany(t => t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All)))
            .Where(m => !m.IsAbstract && m.GetMethodBody() != null && m.DeclaringType != ur)
            .ToList();
        var sites = methods.ToDictionary(m => m, IlCallSites.Of);

        FindNameForwarders(sites, sinks);

        int checkedCount = 0, failed = 0;
        foreach (var (m, calls) in sites)
        foreach (var (callee, args) in calls)
        {
            if (!sinks.TryGetValue(Normalize(callee), out var list)) continue;
            foreach (var s in list)
            {
                if (s.Target >= args.Length || s.Name >= args.Length) continue;
                var name = args[s.Name];
                var target = args[s.Target];
                if (name.Literal == null && name.Arg >= 0 && target.Arg >= 0 && sinks.ContainsKey(m)) continue; // 래퍼 본문
                checkedCount++;
                var error = FindNameError(canResolve, interopDir, name.Literal, target.Type, s.Write);
                if (error == null) continue;
                failed++;
                Console.WriteLine($"   [FAIL Reflect] {m.DeclaringType?.Name}.{m.Name} → {callee.Name}{error}");
            }
        }
        int wrappers = sinks.Count(kv => kv.Key.DeclaringType != ur);
        Console.WriteLine($"[Reflect] 리플렉션 폴백 이름 검증: 호출부 {checkedCount}개(이름 전달 래퍼 {wrappers}개) 중 실패 {failed}개");
        return checkedCount == 0 ? 1 : failed;
    }

    /// <summary>자기 인자를 그대로 이름·대상으로 넘기는 메서드를 찾아 sinks에 더한다(고정점까지 반복).</summary>
    static void FindNameForwarders(Dictionary<MethodBase, List<(MethodBase callee, Slot[] args)>> sites, Dictionary<MethodBase, List<Sink>> sinks)
    {
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var (m, calls) in sites)
            foreach (var (callee, args) in calls)
            {
                if (!sinks.TryGetValue(Normalize(callee), out var list)) continue;
                foreach (var s in list.ToArray())
                {
                    if (s.Target >= args.Length || s.Name >= args.Length) continue;
                    var name = args[s.Name];
                    var target = args[s.Target];
                    if (name.Literal != null || name.Arg < 0 || target.Arg < 0) continue;
                    var wrapper = sinks.TryGetValue(m, out var existing) ? existing : sinks[m] = new();
                    var sink = new Sink(target.Arg, name.Arg, s.Write);
                    if (!wrapper.Contains(sink)) { wrapper.Add(sink); changed = true; }
                }
            }
        }
    }

    /// <returns>문제가 없으면 null, 있으면 로그에 이어 붙일 설명</returns>
    static string FindNameError(MethodInfo canResolve, string interopDir, string name, Type type, bool write)
    {
        if (name == null)
            return ": 이름이 문자열 상수가 아님 (오프라인 검증 불가 — 호출부에 상수로 두거나 래퍼로 분리)";
        if (type == null || type == typeof(object) || !IsInterop(type, interopDir))
            return $"(\"{name}\"): 대상의 정적 타입이 인터롭 타입이 아님 ({type?.FullName ?? "불명"})";
        try
        {
            if ((bool)canResolve.Invoke(null, new object[] { type, name, write })) return null;
        }
        catch (Exception e) { return $": CanResolve 예외: {e.InnerException?.Message ?? e.Message}"; }
        return $": {type.Name}에서 '{name}'({(write ? "쓰기" : "읽기")})를 찾지 못함";
    }

    /// <summary>
    /// [GuardKey] HookGuard 키 정합성 (10차 감사의 수작업 전수 대조를 기계화).
    /// HookGuard.IsDisabled(키)는 그 키가 [Guarded] 이름이거나 어딘가에서 HookGuard.Fail(키)로 보고될 때만 true가 될 수 있다.
    /// 둘 다 아니면 오타 등으로 단락이 절대 일어나지 않아, 업데이트 후 매 호출 예외가 반복된다.
    /// 반대로 HookGuard.Fail(키)로 끄는 키를 IsDisabled로 단락하는 곳이 없으면, 꺼진 뒤에도 매 호출 예외가 반복되므로 실패로 본다.
    /// 키가 문자열 상수가 아니면(자기 인자 전달 래퍼 제외) 검증할 수 없으므로 실패로 본다.
    /// </summary>
    public static int RunGuardKeys(Assembly modAsm)
    {
        var hg = modAsm.GetType("PLATiNALAB.Mod.HookGuard");
        if (hg == null) { Console.WriteLine("   [FAIL GuardKey] HookGuard 타입 없음"); return 1; }
        var types = PLATiNALAB.Mod.InteropNames.SafeGetTypes(modAsm);
        var guarded = new HashSet<string>();
        foreach (var t in types)
        foreach (var m in t.GetMethods(All))
        foreach (var d in m.GetCustomAttributesData())
            if (d.AttributeType.Name == "GuardedAttribute" && d.ConstructorArguments.Count > 0 && d.ConstructorArguments[0].Value is string k)
                guarded.Add(k);

        var methods = types.SelectMany(t => t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All)))
            .Where(m => !m.IsAbstract && m.GetMethodBody() != null && m.DeclaringType != hg).ToList();
        var checks = new List<(string where, string key)>();
        var failKeys = new HashSet<string>();
        int failed = 0;
        foreach (var m in methods)
        foreach (var (callee, args) in IlCallSites.Of(m))
        {
            if (callee.DeclaringType != hg || (callee.Name != "IsDisabled" && callee.Name != "Fail") || args.Length == 0) continue;
            var key = args[0];
            var where = $"{m.DeclaringType?.Name}.{m.Name} → HookGuard.{callee.Name}";
            if (key.Literal == null)
            {
                if (key.Arg >= 0) continue; // 키를 인자로 받는 공통 헬퍼: 그 호출부의 상수는 [Guarded]/Fail 쪽에서 드러난다
                failed++;
                Console.WriteLine($"   [FAIL GuardKey] {where}: 키가 문자열 상수가 아님");
                continue;
            }
            if (callee.Name == "Fail") failKeys.Add(key.Literal);
            else checks.Add((where, key.Literal));
        }
        foreach (var (where, key) in checks)
        {
            if (guarded.Contains(key) || failKeys.Contains(key)) continue;
            failed++;
            Console.WriteLine($"   [FAIL GuardKey] {where}(\"{key}\"): [Guarded]·HookGuard.Fail 어디에도 없는 키 — 이 단락은 절대 켜지지 않음");
        }
        var checkedKeys = new HashSet<string>(checks.Select(c => c.key));
        // Fail로 끄기만 하고 IsDisabled로 단락하지 않는 키: 꺼진 뒤에도 매 호출 같은 바인딩 예외가 반복된다 (9·10차 U9-3·U10-2·U10-3 유형)
        foreach (var k in failKeys.Where(k => !checkedKeys.Contains(k)).OrderBy(k => k))
        {
            failed++;
            Console.WriteLine($"   [FAIL GuardKey] '{k}': HookGuard.Fail로 끄지만 IsDisabled로 단락하는 곳이 없음 — 꺼진 뒤에도 매 호출 예외 반복");
        }
        var reportOnlyKeys = guarded.Where(k => !checkedKeys.Contains(k)).OrderBy(k => k).ToList();
        int reportOnly = reportOnlyKeys.Count;
        foreach (var k in reportOnlyKeys)
        {
            failed++;
            Console.WriteLine($"   [FAIL GuardKey] '{k}': [Guarded]가 있지만 HookGuard.IsDisabled 단락이 없음 (보고 전용 금지)");
        }
        Console.WriteLine($"[GuardKey] HookGuard 키 정합성: IsDisabled 호출 {checks.Count}개·Fail 키 {failKeys.Count}종·[Guarded] 키 {guarded.Count}종(보고 전용 {reportOnly}종) 중 실패 {failed}개");
        return checks.Count == 0 ? 1 : failed;
    }

    /// <summary>
    /// [Mark] ModHealth.Mark(키)와 ReportPlay의 s_fired.Contains(키)가 서로 맞는지.
    /// ReportPlay가 확인하는 키를 아무도 Mark하지 않으면 매 플레이 "훅 미호출" 거짓 경고가, Mark만 하고 확인하지 않으면 죽은 표시가 된다.
    /// </summary>
    public static int RunMarkKeys(Assembly modAsm)
    {
        var health = modAsm.GetType("PLATiNALAB.Mod.ModHealth");
        var report = health?.GetMethod("ReportPlay", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (report == null) { Console.WriteLine("   [FAIL Mark] ModHealth.ReportPlay 없음"); return 1; }
        var marked = new HashSet<string>();
        var checkedKeys = new HashSet<string>();
        int failed = 0;
        foreach (var t in PLATiNALAB.Mod.InteropNames.SafeGetTypes(modAsm))
        foreach (var m in t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All)))
        {
            if (m.IsAbstract || m.GetMethodBody() == null) continue;
            foreach (var (callee, args) in IlCallSites.Of(m))
            {
                if (callee.DeclaringType == health && callee.Name == "Mark" && args.Length == 1)
                {
                    if (args[0].Literal != null) marked.Add(args[0].Literal);
                    else { failed++; Console.WriteLine($"   [FAIL Mark] {t.Name}.{m.Name}: Mark 키가 문자열 상수가 아님"); }
                }
                else if (m == report && callee.Name == "Contains" && args.Length == 2 && args[1].Literal != null)
                    checkedKeys.Add(args[1].Literal);
            }
        }
        foreach (var k in checkedKeys.Where(k => !marked.Contains(k)))
        {
            failed++;
            Console.WriteLine($"   [FAIL Mark] ReportPlay가 확인하는 '{k}'를 Mark하는 곳이 없음 (매 플레이 거짓 경고)");
        }
        foreach (var k in marked.Where(k => !checkedKeys.Contains(k)))
        {
            failed++;
            Console.WriteLine($"   [FAIL Mark] Mark(\"{k}\")를 ReportPlay가 확인하지 않음 (죽은 표시)");
        }
        Console.WriteLine($"[Mark] 핵심 훅 호출 표시 키 대조: Mark {marked.Count}종·ReportPlay {checkedKeys.Count}종 중 실패 {failed}개");
        return checkedKeys.Count == 0 ? 1 : failed;
    }

    static MethodBase Normalize(MethodBase m) => m is MethodInfo mi && mi.IsGenericMethod ? mi.GetGenericMethodDefinition() : m;

    static bool IsInterop(Type t, string interopDir)
    {
        try { return string.Equals(Path.GetDirectoryName(t.Assembly.Location), interopDir, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
}
