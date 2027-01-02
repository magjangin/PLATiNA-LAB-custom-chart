using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using PLATiNALAB.Mod;

static partial class P
{
    const BindingFlags DeclaredMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    static int s_strictLocateCount = -1;

    /// <summary>컴파일러 생성 타입·람다 판별(InteropNames)을 원래 이름([ObfuscatedName])으로 채점한다.</summary>
    static bool Evaluate(List<Assembly> asms)
    {
        bool ok = ScoreTypeNames(asms);
        // 람다 본문 메서드: 이름에 _b__/_g__가 있는 메서드가 모두 판별되는지
        foreach (var name in new[] { "Unity.Addressables", "Il2CppPlatinaLab.Main" }) ok &= CheckLambdaMethods(asms, name);
        s_strictLocateCount = CountStrictLocate(asms);
        return ok;
    }

    static bool IsUnityModule(Type t) => t.Assembly.GetName().Name.StartsWith("UnityEngine.", StringComparison.Ordinal);

    static bool ScoreTypeNames(List<Assembly> asms)
    {
        var sets = new (string Label, InteropNames.Signals Signals)[] {
            ("이름 패턴", InteropNames.Signals.NamePattern),
            ("멤버 모양", InteropNames.Signals.MemberShape),
            ("패턴+모양", InteropNames.Signals.NamePattern | InteropNames.Signals.MemberShape),
            ("전체", InteropNames.Signals.All),
        };
        var types = asms.SelectMany(a => InteropNames.SafeGetTypes(a)).ToList();
        int positives = 0, unnamed = 0;
        var kinds = new SortedDictionary<string, int>();
        var miss = sets.ToDictionary(s => s.Label, s => new List<string>());
        var fp = sets.ToDictionary(s => s.Label, s => new List<string>());
        foreach (var t in types)
        {
            var orig = InteropNames.OriginalName(t);
            bool truth = (orig != null && Last(orig).IndexOf('<') >= 0) || t.Name.IndexOf('<') >= 0 || t.Name.StartsWith("__StaticArrayInitTypeSize");
            bool isMethodStore = t.Name.StartsWith("MethodInfoStoreGeneric_");
            // MelonLoader 0.7.5의 인터롭 생성기(Il2CppInterop 1.6.0)는 게임에서 빠졌다가 되살린 유니티 타입에 [ObfuscatedName]을 붙이지 않는다.
            // 정답을 알 수 없으니 채점에서 뺀다. 유니티 모듈만 빼고, 게임 어셈블리에서 특성이 사라지면 그대로 오탐으로 잡힌다.
            if (!truth && orig == null && IsUnityModule(t) && !isMethodStore && Detects(t, InteropNames.Signals.NamePattern))
            {
                unnamed++;
                continue;
            }
            if (truth)
            {
                positives++;
                var kind = KindOf(Last(orig ?? t.Name)) + (Detects(t, InteropNames.Signals.MemberShape) ? " O" : " X");
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            }
            foreach (var (label, signals) in sets)
            {
                bool got = Detects(t, signals);
                if (truth && !got) miss[label].Add($"{t.FullName} [{Last(orig ?? t.Name)}]");
                if (!truth && got && !isMethodStore) fp[label].Add(t.FullName + " <" + InteropNames.ReasonSelf(t, signals) + ">");
            }
        }
        Console.WriteLine("멤버 모양 신호 종류별(O=판별): " + string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}")));
        Console.WriteLine($"어셈블리 {asms.Count}개, 타입 {types.Count}개, 컴파일러 생성 타입(정답) {positives}개, 원래 이름이 없어 뺀 유니티 타입 {unnamed}개");
        bool ok = asms.Count > 0 && positives > 0;
        foreach (var (label, signals) in sets)
        {
            Console.WriteLine($"[{label}] 누락 {miss[label].Count}, 오탐 {fp[label].Count}");
            foreach (var m in miss[label].Take(6)) Console.WriteLine("   누락 " + m);
            foreach (var m in fp[label].Take(12)) Console.WriteLine("   오탐 " + m);
            if (fp[label].Count > 0) ok = false;
            if (signals != InteropNames.Signals.MemberShape && miss[label].Count > 0) ok = false;
        }
        return ok;
    }

    static bool Detects(Type t, InteropNames.Signals signals) => InteropNames.ReasonSelf(t, signals) != InteropNames.Signals.None;

    static string KindOf(string original)
        => original.StartsWith("<>c__DisplayClass") ? "클로저"
         : original == "<>c" || original.StartsWith("<>c__") || original.StartsWith("<>c`") ? "람다 캐시"
         : original.EndsWith(">d") || Regex.IsMatch(original, @">d__\d+") ? "상태 머신" : "기타";

    static bool CheckLambdaMethods(List<Assembly> asms, string assemblyName)
    {
        var assembly = asms.FirstOrDefault(x => x.GetName().Name == assemblyName);
        if (assembly == null)
        {
            Console.WriteLine($"   [FAIL Evaluate] 어셈블리 '{assemblyName}' 없음");
            return false;
        }
        var lambdas = InteropNames.SafeGetTypes(assembly).SelectMany(t => t.GetMethods(DeclaredMembers)).Where(m => Regex.IsMatch(m.Name, "_[bg]__")).ToList();
        int caught = lambdas.Count(InteropNames.IsCompilerGenerated);
        Console.WriteLine($"{assemblyName}: 람다/로컬 함수 이름 메서드 {lambdas.Count}개 중 {caught}개 판별");
        return lambdas.Count > 0 && caught == lambdas.Count;
    }

    /// <summary>AddressableKeyRedirect가 훅을 걸 메서드를 고르는 엄격 조건을 그대로 재현해 센다.</summary>
    static int CountStrictLocate(List<Assembly> asms)
    {
        var found = new List<string>();
        int skipped = 0;
        foreach (var a in asms.Where(x => x.GetName().Name.IndexOf("Addressables", StringComparison.OrdinalIgnoreCase) >= 0))
        foreach (var t in InteropNames.SafeGetTypes(a))
        {
            if (t.IsInterface || t.ContainsGenericParameters) continue;
            foreach (var m in t.GetMethods(DeclaredMembers & ~BindingFlags.Static))
            {
                if (m.Name != "Locate" || m.IsAbstract || m.ContainsGenericParameters) continue;
                if (InteropNames.IsCompilerGenerated(m)) { skipped++; continue; }
                if (InteropNames.IsIl2CppInterfaceOrAbstract(m)) continue;
                var ps = m.GetParameters();
                if (ps.Length == 3 && ps[0].ParameterType.FullName == "Il2CppSystem.Object" && m.ReturnType == typeof(bool) && ps[1].ParameterType.Name == "Type" && ps[2].ParameterType.IsByRef)
                    found.Add(t.FullName);
            }
        }
        Console.WriteLine($"Locate 엄격 조건 {found.Count}건 (컴파일러 생성 제외 {skipped}): {string.Join(", ", found)}");
        return found.Count;
    }
}
