// 오프라인 인터롭 하네스 — 게임을 실행하지 않고 MelonLoader가 만든 인터롭 어셈블리로 검증한다.
//   dotnet run -c Release            : InteropNames 신호별 누락·오탐, 람다 메서드 판별, Locate 엄격 조건 후보 수, 모드 [Guarded]/[HarmonyPatch]/[Required]/[Layout]/[Body]/[Diag]/[NativeField]/[BmsFind]/[Reflect]/[GuardKey]/[Mark]/[Fingerprint]/[Catalog]/[Scene]/[SafePatch]/[Offline] 검증 (종료 코드 0 = 통과)
//   dotnet run -c Release -- interop|logic|mod : 그 묶음만. 셋은 서로 기대지 않으므로 나란히 돌리면 전체보다 빨리 끝난다(먼저 dotnet build 한 번, 그다음 --no-build)
//   dotnet run -c Release -- explore : 컴파일러 생성 타입의 멤버(프로퍼티) 이름 빈도 (멤버 모양 신호 조사용)
// 정답 기준: 인터롭 [ObfuscatedName]의 원래 이름(마지막 중첩 이름)에 '<'가 있거나, 이름에 '<'가 그대로 남은 타입.
// 게임 경로는 환경 변수 PLATINALAB_GAME, 모드 DLL 경로는 PLATINALAB_MOD로 바꿀 수 있다.
global using System.Runtime.CompilerServices;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using PLATiNALAB.Mod;

namespace PLATiNALAB.Mod { internal static class Core { internal static class Log { public static void Warning(string s) => Console.WriteLine("W " + s); public static void Msg(string s) => Console.WriteLine(s); } } }

static partial class P
{
    static readonly string Game = Environment.GetEnvironmentVariable("PLATINALAB_GAME") ?? @"H:\steam\steamapps\common\PLATiNA LAB";
    static readonly string Interop = Path.Combine(Game, "MelonLoader", "Il2CppAssemblies");
    static readonly string Net6 = Path.Combine(Game, "MelonLoader", "net6");
    static int Main(string[] args)
    {
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            foreach (var dir in new[] { Interop, Net6 })
            {
                var p = Path.Combine(dir, name.Name + ".dll");
                if (File.Exists(p)) return ctx.LoadFromAssemblyPath(p);
            }
            return null;
        };
        var asms = Directory.GetFiles(Interop, "*.dll").Select(f => { try { return AssemblyLoadContext.Default.LoadFromAssemblyPath(f); } catch { return null; } }).Where(a => a != null).ToList();
        if (args.Length > 0 && args[0] == "explore") { Explore(asms); return 0; }
        var checks = new (string Name, Func<bool> Run)[]
        {
            ("interop", () => Evaluate(asms)),
            ("logic", () => VerifyTextSanitizer() & PureLogicTests.RunAll()),
            ("mod", () => VerifyModAssembly(asms)),
        };
        var unknown = args.Where(a => checks.All(c => c.Name != a)).ToList();
        if (unknown.Count > 0)
        {
            Console.WriteLine($"모르는 인자: {string.Join(" ", unknown)} (쓸 수 있는 것: explore {string.Join(" ", checks.Select(c => c.Name))})");
            return 2;
        }
        bool ok = true;
        foreach (var (name, run) in checks)
        {
            if (args.Length > 0 && !args.Contains(name)) continue;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool passed = run();
            ok &= passed;
            Console.WriteLine($"[하네스] {name}: {(passed ? "통과" : "실패")} ({watch.Elapsed.TotalSeconds:0.0}초)");
        }
        return ok ? 0 : 1;
    }

    /// <summary>곡 제목·아티스트 정규화 회귀 검사 (따옴표를 축약형으로 오인해 붙이던 문제 포함).</summary>
    static bool VerifyTextSanitizer()
    {
        var cases = new (string input, string expected)[]
        {
            ("you'  re", "you're"),
            ("don ' t", "don't"),
            ("it ' s", "it's"),
            ("o ' clock", "o'clock"),
            ("Don’t Stop", "Don't Stop"),
            ("don ʼ t", "don't"),
            ("Rock 'n' Roll", "Rock 'n' Roll"),
            ("He said 'hello' world", "He said 'hello' world"),
            ("the 'S' rank", "the 'S' rank"),
            ("  double   space  ", "double space"),
            ("どりーむもーど", "どりーむもーど"),
            ("Hello\u3000\u3000World\u200B", "Hello World"),
            ("'", "'"),
            ("   ", ""),
            (null, ""),
            ("Don‘t Stop", "Don't Stop"),
            ("don\u200B'\u200Bt", "don't"),
            ("you'\u200Bre", "you're"),
            ("\u200B   \u200B", ""),
        };
        int failed = 0;
        foreach (var (input, expected) in cases)
        {
            var actual = TextSanitizer.Sanitize(input);
            if (actual == expected) continue;
            failed++;
            Console.WriteLine($"   [FAIL TextSanitizer] '{input}' -> '{actual}' (기대 '{expected}')");
        }
        Console.WriteLine($"[TextSanitizer] {cases.Length}건 중 실패 {failed}건");
        return failed == 0;
    }

    static string Last(string original) { int plus = original.LastIndexOf('+'); return plus >= 0 ? original[(plus + 1)..] : original; }

    static void Explore(List<Assembly> asms)
    {
        var memberNames = new Dictionary<string, int>();
        int shown = 0;
        foreach (var a in asms)
        foreach (var t in InteropNames.SafeGetTypes(a))
        {
            var orig = InteropNames.OriginalName(t);
            if (orig == null || Last(orig).IndexOf('<') < 0) continue;
            var names = new List<string>();
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                names.Add("P:" + p.Name + "=" + (InteropNames.OriginalName(p) ?? ""));
                var key = Regex.Replace(p.Name, @"\d+", "N");
                memberNames[key] = memberNames.GetValueOrDefault(key) + 1;
            }
            if (shown++ < 12) Console.WriteLine($"{t.FullName}  [{Last(orig)}]\n   " + string.Join(" ", names.Take(12)));
        }
        Console.WriteLine("--- 컴파일러 생성 타입의 프로퍼티 이름 빈도 (숫자=N)");
        foreach (var kv in memberNames.OrderByDescending(k => k.Value).Take(40)) Console.WriteLine($"{kv.Value,6} {kv.Key}");
    }

    static string FindModDll()
    {
        var env = Environment.GetEnvironmentVariable("PLATINALAB_MOD");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;

        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var candidates = new[]
        {
            Path.Combine(repoRoot, "mod", "bin", "Release", "net6.0", "PLATiNALAB.Mod.dll"),
            Path.Combine(repoRoot, "mod", "bin", "Debug", "net6.0", "PLATiNALAB.Mod.dll"),
            Path.Combine(Game, "Mods", "PLATiNALAB.Mod.dll"),
        };
        return candidates.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    static bool VerifyModAssembly(List<Assembly> interopAsms)
    {
        var modPath = FindModDll();
        if (modPath == null)
        {
            Console.WriteLine("   [FAIL ModAssembly] 모드 DLL 없음 — 먼저 `dotnet build mod\\PLATiNALAB.Mod.csproj -c Release`로 빌드하세요");
            return false;
        }
        Console.WriteLine($"모드 검증 대상: {modPath}");
        var modAsm = AssemblyLoadContext.Default.LoadFromAssemblyPath(modPath);

        int failed = VerifyPatches(modAsm) + VerifyGuardedMethods(modAsm)
            + VerifyRequiredPatches(modAsm, "s_requiredPatches", "필수 패치")
            + VerifyRequiredPatches(modAsm, "s_offlineRequiredPatches", "오프라인 필수 패치")
            + VerifyFieldLayout(modAsm) + VerifyMethodBodies(modAsm) + VerifyDiagnosticTargets(modAsm, interopAsms) + VerifyBmsFindFor(modAsm)
            + ReflectCheck.Run(modAsm, Interop) + ReflectCheck.RunGuardKeys(modAsm) + ReflectCheck.RunMarkKeys(modAsm)
            + VerifyModHelpers(modAsm) + VerifyFingerprint(modAsm) + VerifyCatalog(modAsm) + VerifySceneNames(modAsm)
            + VerifySafePatcher(modAsm) + OfflineCheck.Run(modAsm);
        return failed == 0;
    }

    /// <summary>[HarmonyPatch] 타깃이 게임에 있는지, 패치 메서드의 인자가 타깃에 묶이는지.</summary>
    static int VerifyPatches(Assembly modAsm)
    {
        int count = 0, failed = 0, argMethods = 0, argFailed = 0;
        foreach (var type in InteropNames.SafeGetTypes(modAsm))
        foreach (var data in type.GetCustomAttributesData())
        {
            if (data.AttributeType.Name != "HarmonyPatch" && data.AttributeType.Name != "HarmonyPatchAttribute") continue;
            count++;
            if (VerifyHarmonyPatch(type, data, out var target, out var error))
            {
                argFailed += VerifyPatchMethodParameters(type, target, ref argMethods);
                continue;
            }
            failed++;
            Console.WriteLine($"   [FAIL HarmonyPatch] {type.FullName}: {error}");
        }
        Console.WriteLine($"[HarmonyPatch] 타깃 존재 검증: {count}개 중 실패 {failed}개");
        Console.WriteLine($"[PatchArgs] Harmony 패치 인자 바인딩 검증: 메서드 {argMethods}개 중 실패 {argFailed}개");
        return count == 0 ? 1 : failed + argFailed;
    }

    /// <summary>[Guarded] 메서드가 지금 인터롭으로 JIT되는지.</summary>
    static int VerifyGuardedMethods(Assembly modAsm)
    {
        int count = 0, failed = 0;
        foreach (var type in InteropNames.SafeGetTypes(modAsm))
        {
            MethodInfo[] methods;
            try { methods = type.GetMethods(DeclaredMembers); } catch { continue; }
            foreach (var m in methods)
            {
                var guard = m.GetCustomAttributesData().FirstOrDefault(d => d.AttributeType.Name == "GuardedAttribute" && d.ConstructorArguments.Count > 0);
                if (guard?.ConstructorArguments[0].Value is not string hook || m.ContainsGenericParameters) continue;
                count++;
                try { RuntimeHelpers.PrepareMethod(m.MethodHandle); }
                catch (Exception e)
                {
                    failed++;
                    Console.WriteLine($"   [FAIL Guarded] {type.FullName}.{m.Name} ({hook}): {e.GetType().Name}: {e.Message}");
                }
            }
        }
        Console.WriteLine($"[Guarded] 사전 JIT 검증: {count}개 중 실패 {failed}개");
        return count == 0 ? 1 : failed;
    }

    /// <summary>
    /// ModHealth의 필수 패치 이름이 모두 실제 [HarmonyPatch] 타깃과 일치하는지. 오타·리팩토링으로 어긋나면 게임에서 항상
    /// "필수 패치 누락"으로 커스텀 곡이 꺼지거나 오프라인 사용자에게 늘 오류가 뜨므로 먼저 잡는다. VerifyPatches 뒤에 불러야 한다.
    /// </summary>
    static int VerifyRequiredPatches(Assembly modAsm, string fieldName, string label)
    {
        var health = modAsm.GetType("PLATiNALAB.Mod.ModHealth");
        if (health?.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not string[] required)
        {
            Console.WriteLine($"   [FAIL Required] ModHealth.{fieldName}를 찾지 못함");
            return 1;
        }
        var missing = required.Where(name => !PatchedKeys.Contains(name)).ToList();
        foreach (var name in missing) Console.WriteLine($"   [FAIL Required] {label} '{name}'에 대응하는 [HarmonyPatch]가 없음");
        Console.WriteLine($"[Required] {label} 이름 대조: {required.Length}개 중 실패 {missing.Count}개");
        return missing.Count;
    }

    /// <summary>MelonLoader 자동 PatchAll은 한 패치 클래스가 실패하면 뒤 클래스를 모두 건너뛴다 → 반드시 꺼져 있어야 한다.</summary>
    static int VerifySafePatcher(Assembly modAsm)
    {
        int failed = 0;
        if (!modAsm.GetCustomAttributesData().Any(d => d.AttributeType.Name == "HarmonyDontPatchAllAttribute"))
        {
            failed++;
            Console.WriteLine("   [FAIL SafePatch] [assembly: HarmonyDontPatchAll]이 없음 — 자동 PatchAll이 켜져 훅 하나가 깨지면 뒤 패치가 전부 빠진다");
        }
        if (modAsm.GetType("PLATiNALAB.Mod.SafePatcher") == null)
        {
            failed++;
            Console.WriteLine("   [FAIL SafePatch] SafePatcher 타입이 없음 — 패치가 하나도 적용되지 않는다");
        }
        Console.WriteLine($"[SafePatch] 자동 PatchAll 꺼짐·SafePatcher 존재 검사, 실패 {failed}개");
        return failed;
    }
}
