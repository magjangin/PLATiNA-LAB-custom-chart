using System.Reflection;
using PLATiNALAB.Mod;

static partial class P
{
    // ---------------- IL 검사: 훅 본문 직접 참조 / 같은 메서드 try ----------------

    static readonly Dictionary<short, System.Reflection.Emit.OpCode> OpCodesByValue =
        typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)).ToDictionary(o => o.Value);

    /// <summary>메서드 IL이 직접 참조하는 게임(인터롭) 타입·멤버 이름. 상수(enum 값)는 IL에 숫자로 들어가므로 잡히지 않는다(= 타입 로드 없음).</summary>
    static List<string> GameReferences(MethodBase m)
    {
        var result = new List<string>();
        byte[] il;
        try { il = m.GetMethodBody()?.GetILAsByteArray(); } catch { return result; }
        if (il == null) return result;
        Type[] typeArgs = m.DeclaringType?.IsGenericType == true ? m.DeclaringType.GetGenericArguments() : null;
        Type[] methodArgs = m.IsGenericMethod ? m.GetGenericArguments() : null;
        int i = 0;
        while (i < il.Length)
        {
            short value = il[i] == 0xFE && i + 1 < il.Length ? (short)(0xFE00 | il[i + 1]) : il[i];
            if (!OpCodesByValue.TryGetValue(value, out var op)) break;
            i += op.Size;
            switch (op.OperandType)
            {
                case System.Reflection.Emit.OperandType.InlineMethod:
                case System.Reflection.Emit.OperandType.InlineField:
                case System.Reflection.Emit.OperandType.InlineType:
                case System.Reflection.Emit.OperandType.InlineTok:
                {
                    int token = BitConverter.ToInt32(il, i);
                    try
                    {
                        var member = m.Module.ResolveMember(token, typeArgs, methodArgs);
                        var owner = member as Type ?? member.DeclaringType;
                        if (owner != null && MentionsGameType(owner, new HashSet<Type>()))
                            result.Add(member is Type ? owner.FullName : $"{owner.Name}.{member.Name}");
                    }
                    catch { }
                    i += 4;
                    break;
                }
                case System.Reflection.Emit.OperandType.InlineNone: break;
                case System.Reflection.Emit.OperandType.ShortInlineBrTarget:
                case System.Reflection.Emit.OperandType.ShortInlineI:
                case System.Reflection.Emit.OperandType.ShortInlineVar: i += 1; break;
                case System.Reflection.Emit.OperandType.InlineVar: i += 2; break;
                case System.Reflection.Emit.OperandType.InlineI8:
                case System.Reflection.Emit.OperandType.InlineR: i += 8; break;
                case System.Reflection.Emit.OperandType.InlineSwitch: i += 4 + BitConverter.ToInt32(il, i) * 4; break;
                default: i += 4; break;
            }
        }
        return result.Distinct().ToList();
    }

    static bool MentionsGameType(Type t, HashSet<Type> seen)
    {
        if (t.IsByRef || t.IsPointer || t.IsArray) t = t.GetElementType();
        if (t == null || t.IsGenericParameter || !seen.Add(t)) return false;
        if (IsGameAssembly(t.Assembly)) return true;
        return t.IsGenericType && t.GetGenericArguments().Any(a => MentionsGameType(a, seen));
    }

    static bool HasAttribute(MemberInfo m, string name) =>
        m.GetCustomAttributesData().Any(d => d.AttributeType.Name == name || d.AttributeType.Name == name + "Attribute");

    /// <summary>
    /// [Body] 네 규칙을 IL로 확인한다.
    ///   1. 훅 진입점(Prefix/Postfix/Finalizer)은 게임 타입·멤버를 직접 참조하지 않는다 — 참조가 깨지면 훅 본문 JIT가 실패하고,
    ///      Il2CppInterop 트램펄린이 예외를 삼켜 원본 대신 기본값을 돌려주므로 일반 곡까지 그 게임 메서드가 망가진다 (HookGuard 설명).
    ///   2. catch가 있는 메서드가 게임 멤버를 직접 참조하면 그 catch는 바인딩 실패를 못 잡는다 (JIT 단계 예외, .NET 6 실측).
    ///      [Guarded] 메서드는 호출부가 감싸고 시작 시 사전 JIT로 점검하므로 제외한다.
    ///   3. 게임 record의 ==/!= 연산자 호출 금지 (`is null` / `is not null` 사용).
    ///   4. [MethodImpl(NoInlining)]으로 격리한 메서드가 게임 멤버를 직접 참조하면 [Guarded]를 붙여 사전 JIT 점검 대상에 포함해야 한다.
    /// </summary>
    static int VerifyMethodBodies(Assembly modAsm)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        int hooks = 0, tries = 0, noInlines = 0, methods = 0, failed = 0;
        foreach (var type in InteropNames.SafeGetTypes(modAsm))
        {
            bool patchClass = HasAttribute(type, "HarmonyPatch");
            foreach (var m in type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags)))
            {
                if (m.IsAbstract || m.GetMethodBody() == null) continue;
                methods++;
                // 3. 게임 record(SongInfo·PatternInfo 등)의 ==/!= 는 인터롭에서 il2cpp_runtime_invoke다. `x == null`이 모든 곡 판정마다 IL2CPP 왕복이 되고,
                //    연산자가 업데이트로 사라지면 그 메서드가 JIT에서 실패한다 → `is null` / `is not null` (참조 비교, 타입 로드·호출 없음).
                var ops = GameReferences(m).Where(r => r.EndsWith(".op_Equality") || r.EndsWith(".op_Inequality")).ToList();
                if (ops.Count > 0)
                {
                    failed++;
                    Console.WriteLine($"   [FAIL Body] {type.FullName}.{m.Name}: 게임 타입의 ==/!= 연산자 호출 (IL2CPP 호출, `is null` 사용): {string.Join(", ", ops)}");
                }

                bool entry = ((patchClass || type.Name == "AddressableKeyRedirect") && m.Name is "Prefix" or "Postfix" or "Finalizer")
                             || (type.Name == "DiagnosticPatches" && m.Name.StartsWith("Log", StringComparison.Ordinal) && m.Name != "LogCustomCategory");
                bool guarded = HasAttribute(m, "Guarded");
                bool hasCatch = m.GetMethodBody().ExceptionHandlingClauses.Any(c => c.Flags != ExceptionHandlingClauseOptions.Finally);
                bool unguardedNoInline = !guarded && (m.MethodImplementationFlags & MethodImplAttributes.NoInlining) != 0;
                if (!entry && !(hasCatch && !guarded) && !unguardedNoInline) continue;
                // 자기 시그니처(인자·반환)에 이미 있는 게임 타입을 box/stobj 등 타입 토큰으로 쓰는 것은 새 의존성이 아니다
                // (그 타입이 없으면 패치·호출 자체가 먼저 실패한다). 멤버(메서드·필드) 참조는 여전히 검사한다.
                var own = new HashSet<string>(SignatureTypes(m).Select(t => t.FullName));
                var refs = GameReferences(m).Where(r => !own.Contains(r) && !r.EndsWith(".op_Equality") && !r.EndsWith(".op_Inequality")).ToList();
                if (entry) hooks++;
                else if (hasCatch && !guarded) tries++;
                else noInlines++;
                if (refs.Count == 0) continue;
                failed++;
                var rule = entry ? "훅 본문이 게임 멤버를 직접 참조"
                    : (hasCatch && !guarded) ? "catch가 있는 비[Guarded] 메서드가 게임 멤버를 직접 참조 (그 catch는 바인딩 실패를 못 잡음)"
                    : "[NoInlining] 격리 메서드에 [Guarded] 누락 (사전 JIT 점검 대상에서 빠짐)";
                Console.WriteLine($"   [FAIL Body] {type.FullName}.{m.Name}: {rule}: {string.Join(", ", refs.Take(6))}");
            }
        }
        Console.WriteLine($"[Body] 메서드 {methods}개(==/!= 연산자), 훅 본문 {hooks}개, catch 있는 비[Guarded] {tries}개, 비[Guarded] NoInlining {noInlines}개 검사, 실패 {failed}개");
        return failed;
    }

    static IEnumerable<Type> SignatureTypes(MethodBase m)
    {
        var types = m.GetParameters().Select(p => p.ParameterType).ToList();
        if (m is MethodInfo mi) types.Add(mi.ReturnType);
        foreach (var t in types)
        {
            var e = t;
            while (e != null && (e.IsByRef || e.IsPointer || e.IsArray)) e = e.GetElementType();
            if (e != null) yield return e;
        }
    }

    /// <summary>
    /// 모드 타입의 필드가 게임 타입에 묶여 있는지 검사한다 ([Layout]).
    /// 실측(순수 .NET 6.0.36, 타입을 지운 라이브러리로 바꿔치기):
    ///   - 게임 값 타입(enum·struct, Nullable·모드 struct 안에 든 것 포함)을 필드로 가진 클래스는 처음 접근할 때 TypeLoadException → 클래스 전체를 못 쓴다.
    ///   - 정적 필드 초기화에서 게임 타입을 제네릭 인자·배열 요소로 쓰면(new List&lt;게임타입&gt;() 등) TypeInitializationException → 영구히 못 쓴다.
    ///   - 게임 참조 타입 필드(SongInfo 등)와, 그런 필드를 가진 모드 클래스를 제네릭 인자로 쓰는 것은 문제없다.
    /// 그래서 이런 필드를 가진 클래스를 일반 곡 훅(판정·입력·OnUpdate)이 건드리면 업데이트 한 번에 모든 곡의 그 게임 메서드가 망가진다.
    /// 게임 값은 int로 저장하고 쓰는 곳(격리 메서드)에서 변환한다.
    /// </summary>
    static int VerifyFieldLayout(Assembly modAsm)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        int fields = 0, failed = 0;
        foreach (var type in InteropNames.SafeGetTypes(modAsm))
        {
            // 컴파일러가 만든 클로저·상태 머신은 그 메서드가 실행될 때만 로드된다 (메서드 자체는 [Guarded]/JIT 검사 대상)
            if (type.Name.Contains('<') || type.GetCustomAttribute<CompilerGeneratedAttribute>() != null) continue;
            foreach (var f in type.GetFields(flags))
            {
                if (f.Name.Contains('<') && !f.Name.Contains("k__BackingField")) continue;
                fields++;
                var reason = GameTypeDependency(f.FieldType, viaGeneric: false, new HashSet<Type>());
                if (reason == null) continue;
                failed++;
                Console.WriteLine($"   [FAIL Layout] {type.FullName}.{f.Name} : {reason}");
            }
        }
        Console.WriteLine($"[Layout] 게임 타입에 묶인 모드 필드 검사: {fields}개 중 실패 {failed}개");
        return failed;
    }

    /// <summary>게임(인터롭) 어셈블리 중 엔진·BCL이 아닌 것. Unity 엔진·Il2Cpp BCL은 Unity 버전이 같으면 바뀌지 않는다.</summary>
    static bool IsGameAssembly(Assembly a)
    {
        string loc;
        try { loc = a.Location; } catch { return false; }
        if (string.IsNullOrEmpty(loc) || !string.Equals(Path.GetDirectoryName(loc), Interop, StringComparison.OrdinalIgnoreCase)) return false;
        var n = a.GetName().Name ?? "";
        return !(n.StartsWith("UnityEngine") || n.StartsWith("Unity.") || n == "Il2Cppmscorlib" || n.StartsWith("Il2CppSystem") || n.StartsWith("Il2CppMono"));
    }

    /// <summary>
    /// 필드 타입이 레이아웃·초기화 단계에서 게임 타입을 로드해야 하면 그 이유를, 아니면 null.
    /// viaGeneric: 제네릭 인자·배열 요소 안 (참조 타입이어도 인스턴스를 만들 때 로드된다).
    /// </summary>
    static string GameTypeDependency(Type t, bool viaGeneric, HashSet<Type> seen)
    {
        if (t.IsByRef || t.IsPointer) t = t.GetElementType();
        if (t == null || t.IsGenericParameter || !seen.Add(t)) return null;
        if (t.IsArray) return GameTypeDependency(t.GetElementType(), true, seen);
        if (IsGameAssembly(t.Assembly))
        {
            if (viaGeneric) return $"게임 타입 {t.FullName}을 제네릭 인자/배열 요소로 사용 (초기화 시 TypeInitializationException)";
            if (t.IsValueType) return $"게임 값 타입 {t.FullName} (클래스 로드 시 TypeLoadException)";
            return null;
        }
        if (t.IsGenericType)
            foreach (var arg in t.GetGenericArguments())
            {
                var r = GameTypeDependency(arg, true, seen);
                if (r != null) return r;
            }
        // 모드·BCL 값 타입(Nullable, 값 튜플, 모드 struct)은 필드까지 펼쳐 본다. 참조 타입의 필드는 그 객체를 만들 때만 문제가 된다.
        if (t.IsValueType && !t.IsPrimitive && !t.IsEnum)
            foreach (var inner in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var r = GameTypeDependency(inner.FieldType, viaGeneric, seen);
                if (r != null) return r;
            }
        return null;
    }

    static readonly HashSet<string> PatchedKeys = new();

    /// <summary>[HarmonyPatch] 하나가 가리키는 대상. <c>Kind</c>는 Harmony MethodType 값(1 getter, 2 setter, null 보통 메서드).</summary>
    sealed class PatchTarget
    {
        public Type Type;
        public string Method;
        public int? Kind;
        public Type[] Arguments;

        public PatchTarget(CustomAttributeData data)
        {
            foreach (var arg in data.ConstructorArguments)
            {
                if (arg.Value is Type t) Type = t;
                else if (arg.Value is string s) Method = s;
                else if (arg.ArgumentType.IsEnum && arg.Value is int kind) Kind = kind;
                else if (arg.Value is IReadOnlyCollection<CustomAttributeTypedArgument> types) Arguments = ToTypes(types);
            }
            foreach (var named in data.NamedArguments)
            {
                switch (named.MemberName, named.TypedValue.Value)
                {
                    case ("declaringType", Type t): Type = t; break;
                    case ("methodName", string s): Method = s; break;
                    case ("methodType", int kind): Kind = kind; break;
                    case ("argumentTypes", IReadOnlyCollection<CustomAttributeTypedArgument> types): Arguments = ToTypes(types); break;
                }
            }
        }

        static Type[] ToTypes(IReadOnlyCollection<CustomAttributeTypedArgument> types) => types.Select(x => x.Value as Type).ToArray();

        /// <summary>실제 메서드를 찾는다. 못 찾거나 여럿이면 null과 이유.</summary>
        public MethodInfo Resolve(out string error)
        {
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            string name = $"{Type.FullName}.{Method}";
            MethodInfo found;
            if (Kind is 1 or 2)
            {
                bool getter = Kind == 1;
                var prop = Type.GetProperty(Method, any);
                found = (getter ? prop?.GetGetMethod(true) : prop?.GetSetMethod(true)) ?? Type.GetMethod((getter ? "get_" : "set_") + Method, any);
                error = found != null ? null : $"{name} ({(getter ? "Getter" : "Setter")}) 없음";
                return found;
            }
            if (Arguments != null)
            {
                found = Type.GetMethod(Method, any, null, Arguments, null);
                error = found != null ? null : $"{name}({string.Join(", ", Arguments.Select(t => t?.Name ?? "?"))}) 없음";
                return found;
            }
            var matches = Type.GetMethods(any).Where(m => m.Name == Method).ToArray();
            error = matches.Length == 1 ? null
                : matches.Length == 0 ? $"{name} 없음"
                : $"{name} 오버로드 {matches.Length}개 (AmbiguousMatch 위험)";
            return matches.Length == 1 ? matches[0] : null;
        }
    }

    static bool VerifyHarmonyPatch(Type patchClass, CustomAttributeData data, out MethodInfo resolved, out string error)
    {
        resolved = null;
        var target = new PatchTarget(data);
        if (target.Type == null || string.IsNullOrEmpty(target.Method))
        {
            error = "대상 타입 또는 메서드 이름이 비어 있음";
            return false;
        }

        resolved = target.Resolve(out error);
        if (resolved == null) return false;

        // ModHealth의 필수 패치 이름("선언타입.메서드")과 같은 형식으로 기록 (getter/setter는 get_/set_ 접두사)
        // 실제 타깃이 해소된 경우에만 등록해 실패한 패치가 [Required]를 통과하는 오탐을 막는다.
        PatchedKeys.Add($"{target.Type.Name}.{(target.Kind == 1 ? "get_" : target.Kind == 2 ? "set_" : "")}{target.Method}");
        PatchedKeys.Add($"{target.Type.Name}.{resolved.Name}({string.Join(",", resolved.GetParameters().Select(p => p.ParameterType.Name))})");
        return true;
    }

    /// <summary>
    /// [PatchArgs] Harmony Prefix/Postfix/Finalizer의 인자 이름·타입이 대상 메서드 시그니처와 실제로 바인딩되는지 검증한다.
    /// 게임 업데이트로 대상 메서드의 인자 이름이 바뀌면 컴파일도 통과하고 타깃 존재 검사도 통과하지만, 런타임 Harmony 패치 시점에 실패한다.
    /// </summary>
    static int VerifyPatchMethodParameters(Type patchClass, MethodInfo target, ref int checkedMethods)
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var patchMethods = patchClass.GetMethods(declared).Where(m => m.Name is "Prefix" or "Postfix" or "Finalizer").ToArray();
        var prefix = patchMethods.FirstOrDefault(m => m.Name == "Prefix");
        var prefixStateParam = prefix?.GetParameters().FirstOrDefault(p => p.Name == "__state");
        var prefixStateType = prefixStateParam == null ? null
            : (prefixStateParam.ParameterType.IsByRef ? prefixStateParam.ParameterType.GetElementType() : prefixStateParam.ParameterType);
        int failed = 0;

        foreach (var pm in patchMethods)
            failed += VerifySinglePatchMethod(patchClass, pm, target, ref checkedMethods, prefixStateType);
        return failed;
    }

    static int VerifySinglePatchMethod(Type patchClass, MethodInfo pm, MethodInfo target, ref int checkedMethods, Type expectedStateType)
    {
        checkedMethods++;
        int failed = 0;
        void Report(string problem)
        {
            if (problem == null) return;
            failed++;
            Console.WriteLine($"   [FAIL PatchArgs] {patchClass.Name}.{pm.Name}: {problem}");
        }

        Report(ReturnTypeProblem(pm));
        foreach (var p in pm.GetParameters())
        {
            var type = WithoutRef(p.ParameterType);
            Report(p.Name switch
            {
                "__instance" => InstanceProblem(type, target),
                "__result" => ResultProblem(pm, p, type, target),
                "__state" => StateProblem(pm, type, expectedStateType),
                "__originalMethod" or "__exception" or "__runOriginal" or "__args" => null,
                _ => ArgumentProblem(p, type, target),
            });
        }
        return failed;
    }

    static Type WithoutRef(Type type) => type.IsByRef ? type.GetElementType() : type;

    static string ReturnTypeProblem(MethodInfo pm) => pm.Name switch
    {
        "Prefix" when pm.ReturnType != typeof(void) && pm.ReturnType != typeof(bool) => $"Prefix 반환 타입이 void/bool이 아님 ({pm.ReturnType.Name})",
        "Finalizer" when pm.ReturnType != typeof(void) && pm.ReturnType != typeof(Exception) => $"Finalizer 반환 타입이 void/Exception이 아님 ({pm.ReturnType.Name})",
        _ => null,
    };

    static string InstanceProblem(Type type, MethodInfo target)
    {
        if (target.IsStatic) return $"static 대상 {target.DeclaringType?.Name}.{target.Name}에 __instance 사용";
        return target.DeclaringType != null && !type.IsAssignableFrom(target.DeclaringType)
            ? $"__instance 타입 불일치 ({type.Name} vs {target.DeclaringType.Name})"
            : null;
    }

    static string ResultProblem(MethodInfo pm, ParameterInfo p, Type type, MethodInfo target)
    {
        if (target.ReturnType == typeof(void)) return "void 대상에 __result 사용";
        if (pm.Name == "Prefix" && !p.ParameterType.IsByRef) return "Prefix의 __result는 ref여야 반환값을 덮어쓸 수 있음";
        return !type.IsAssignableFrom(target.ReturnType) && !target.ReturnType.IsAssignableFrom(type)
            ? $"__result 타입 불일치 ({type.Name} vs {target.ReturnType.Name})"
            : null;
    }

    static string StateProblem(MethodInfo pm, Type type, Type expectedStateType)
    {
        if (pm.Name == "Prefix") return null;
        if (expectedStateType == null) return $"Prefix에 __state가 없는데 {pm.Name}에서 __state 사용";
        return type.IsAssignableFrom(expectedStateType) ? null : $"__state 타입 불일치 ({type.Name} vs Prefix {expectedStateType.Name})";
    }

    /// <summary>이름으로 묶는 인자와 위치 인자(__0, __1 …).</summary>
    static string ArgumentProblem(ParameterInfo p, Type type, MethodInfo target)
    {
        var targetParams = target.GetParameters();
        ParameterInfo bound;
        if (p.Name.StartsWith("__", StringComparison.Ordinal) && int.TryParse(p.Name.AsSpan(2), out int index))
        {
            if (index < 0 || index >= targetParams.Length)
                return $"위치 인자 {p.Name} 범위 초과 (대상 인자 {targetParams.Length}개)";
            bound = targetParams[index];
        }
        else
        {
            bound = Array.Find(targetParams, x => x.Name == p.Name);
            if (bound == null)
                return $"대상 {target.DeclaringType?.Name}.{target.Name}에 인자 '{p.Name}' 없음 (실제: {string.Join(", ", targetParams.Select(x => x.Name))})";
        }

        var boundType = WithoutRef(bound.ParameterType);
        return !type.IsAssignableFrom(boundType) && !boundType.IsAssignableFrom(type)
            ? $"인자 '{p.Name}' 타입 불일치 ({type.Name} vs {boundType.Name})"
            : null;
    }
}
