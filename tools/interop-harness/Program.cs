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

    static bool IsUnityModule(Type t) => t.Assembly.GetName().Name.StartsWith("UnityEngine.", StringComparison.Ordinal);

    static bool Evaluate(List<Assembly> asms)
    {
        var sets = new (string, InteropNames.Signals)[] {
            ("이름 패턴", InteropNames.Signals.NamePattern),
            ("멤버 모양", InteropNames.Signals.MemberShape),
            ("패턴+모양", InteropNames.Signals.NamePattern | InteropNames.Signals.MemberShape),
            ("전체", InteropNames.Signals.All),
        };
        var types = asms.SelectMany(a => InteropNames.SafeGetTypes(a)).ToList();
        int positives = 0, total = types.Count, unnamed = 0;
        var kinds = new SortedDictionary<string, int>();
        var miss = sets.ToDictionary(s => s.Item1, s => new List<string>());
        var fp = sets.ToDictionary(s => s.Item1, s => new List<string>());
        foreach (var t in types)
        {
            var orig = InteropNames.OriginalName(t);
            bool truth = (orig != null && Last(orig).IndexOf('<') >= 0) || t.Name.IndexOf('<') >= 0 || t.Name.StartsWith("__StaticArrayInitTypeSize");
            // MelonLoader 0.7.5의 인터롭 생성기(Il2CppInterop 1.6.0)는 게임에서 빠졌다가 되살린 유니티 타입에 [ObfuscatedName]을 붙이지 않는다.
            // 정답을 알 수 없으니 채점에서 뺀다. 유니티 모듈만 빼고, 게임 어셈블리에서 특성이 사라지면 그대로 오탐으로 잡힌다.
            if (!truth && orig == null && IsUnityModule(t) && InteropNames.ReasonSelf(t, InteropNames.Signals.NamePattern) != InteropNames.Signals.None
                && !t.Name.StartsWith("MethodInfoStoreGeneric_"))
            {
                unnamed++;
                continue;
            }
            if (truth)
            {
                var o = Last(orig ?? t.Name);
                var kind = o.StartsWith("<>c__DisplayClass") ? "클로저" : o == "<>c" || o.StartsWith("<>c__") || o.StartsWith("<>c`") ? "람다 캐시"
                    : o.EndsWith(">d") || Regex.IsMatch(o, @">d__\d+") ? "상태 머신" : "기타";
                bool shape = InteropNames.ReasonSelf(t, InteropNames.Signals.MemberShape) != InteropNames.Signals.None;
                var k = kind + (shape ? " O" : " X");
                kinds[k] = kinds.GetValueOrDefault(k) + 1;
            }
            if (truth) positives++;
            foreach (var (label, sig) in sets)
            {
                bool got = InteropNames.ReasonSelf(t, sig) != InteropNames.Signals.None;
                if (truth && !got) miss[label].Add($"{t.FullName} [{Last(orig ?? t.Name)}]");
                if (!truth && got && !t.Name.StartsWith("MethodInfoStoreGeneric_")) fp[label].Add(t.FullName + " <" + InteropNames.ReasonSelf(t, sig) + ">");
            }
        }
        Console.WriteLine("멤버 모양 신호 종류별(O=판별): " + string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}")));
        Console.WriteLine($"어셈블리 {asms.Count}개, 타입 {total}개, 컴파일러 생성 타입(정답) {positives}개, 원래 이름이 없어 뺀 유니티 타입 {unnamed}개");
        bool ok = asms.Count > 0 && positives > 0;
        foreach (var (label, sig) in sets)
        {
            Console.WriteLine($"[{label}] 누락 {miss[label].Count}, 오탐 {fp[label].Count}");
            foreach (var m in miss[label].Take(6)) Console.WriteLine("   누락 " + m);
            foreach (var m in fp[label].Take(12)) Console.WriteLine("   오탐 " + m);
            if (fp[label].Count > 0) ok = false;
            if (sig != InteropNames.Signals.MemberShape && miss[label].Count > 0) ok = false;
        }

        // 람다 본문 메서드 (Unity.Addressables, Il2CppPlatinaLab.Main): 이름에 _b__/_g__가 있는 메서드가 모두 판별되는지
        foreach (var an in new[] { "Unity.Addressables", "Il2CppPlatinaLab.Main" })
        {
            var a = asms.FirstOrDefault(x => x.GetName().Name == an);
            if (a == null)
            {
                Console.WriteLine($"   [FAIL Evaluate] 어셈블리 '{an}' 없음");
                ok = false;
                continue;
            }
            int lambdas = 0, caught = 0;
            foreach (var t in InteropNames.SafeGetTypes(a))
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!Regex.IsMatch(m.Name, "_[bg]__")) continue;
                lambdas++;
                if (InteropNames.IsCompilerGenerated(m)) caught++;
            }
            Console.WriteLine($"{an}: 람다/로컬 함수 이름 메서드 {lambdas}개 중 {caught}개 판별");
            if (lambdas == 0 || caught != lambdas) ok = false;
        }

        // AddressableKeyRedirect 엄격 조건 재현
        var found = new List<string>();
        int skipped = 0;
        foreach (var a in asms.Where(x => x.GetName().Name.IndexOf("Addressables", StringComparison.OrdinalIgnoreCase) >= 0))
        foreach (var t in InteropNames.SafeGetTypes(a))
        {
            if (t.IsInterface || t.ContainsGenericParameters) continue;
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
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
        s_strictLocateCount = found.Count;
        return ok;
    }

    static int s_strictLocateCount = -1;

    /// <summary>
    /// [Fingerprint] ModHealth의 검증 기준(Build ID·GameAssembly.dll 크기·Locate 구현체 수)이 지금 설치된 게임과 맞는지.
    /// 업데이트 후 확인 순서 4단계("검증 기준 갱신")를 잊으면 게임 로그의 [Health] 경고가 항상 뜨거나, 반대로 바뀐 게임을
    /// "검증된 빌드"로 착각하게 된다. 불일치는 실패로 보고 갱신할 값을 알려 준다.
    /// </summary>
    static int VerifyFingerprint(Assembly modAsm)
    {
        var health = modAsm.GetType("PLATiNALAB.Mod.ModHealth");
        object Const(string name) => health?.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue();
        int failed = 0;
        var build = Const("TestedBuildId") as string;
        var size = Const("TestedGameAssemblySize") as long?;
        var locate = Const("TestedLocateCount") as int?;
        if (build == null || size == null || locate == null)
        {
            Console.WriteLine("   [FAIL Fingerprint] ModHealth.TestedBuildId/TestedGameAssemblySize/TestedLocateCount 상수를 찾지 못함");
            return 1;
        }
        var manifest = Path.GetFullPath(Path.Combine(Game, "..", "..", "appmanifest_3430470.acf"));
        if (File.Exists(manifest))
        {
            var m = Regex.Match(File.ReadAllText(manifest), @"""buildid""\s+""(\d+)""");
            if (m.Success && m.Groups[1].Value != build)
            {
                failed++;
                Console.WriteLine($"   [FAIL Fingerprint] 매니페스트 buildid {m.Groups[1].Value} ≠ ModHealth.TestedBuildId {build}");
            }
        }
        else Console.WriteLine($"   (매니페스트 없음, buildid 대조 생략: {manifest})");
        var dll = new FileInfo(Path.Combine(Game, "GameAssembly.dll"));
        if (dll.Exists && dll.Length != size)
        {
            failed++;
            Console.WriteLine($"   [FAIL Fingerprint] GameAssembly.dll {dll.Length}바이트 ≠ ModHealth.TestedGameAssemblySize {size}");
        }
        if (dll.Exists)
        {
            var cfgPath = Path.Combine(Game, "MelonLoader", "Dependencies", "Il2CppAssemblyGenerator", "Config.cfg");
            bool hashChecked = false;
            if (File.Exists(cfgPath))
            {
                var hashMatch = Regex.Match(File.ReadAllText(cfgPath), @"GameAssemblyHash\s*=\s*""([0-9A-Fa-f]{128})""");
                if (hashMatch.Success)
                {
                    hashChecked = true;
                    using var fs = File.OpenRead(dll.FullName);
                    using var sha = System.Security.Cryptography.SHA512.Create();
                    var actualHash = Convert.ToHexString(sha.ComputeHash(fs));
                    if (!string.Equals(hashMatch.Groups[1].Value, actualHash, StringComparison.OrdinalIgnoreCase))
                    {
                        failed++;
                        Console.WriteLine("   [FAIL Fingerprint] Il2CppAssemblies가 최신 GameAssembly.dll과 불일치 (Config.cfg GameAssemblyHash ≠ 실제 SHA-512) — 게임을 한 번 실행해 인터롭을 재생성하세요");
                    }
                }
                else
                {
                    Console.WriteLine($"   [WARN Fingerprint] Config.cfg에서 GameAssemblyHash(SHA-512)를 찾지 못해 파일 수정 시각 비교로 폴백합니다 ({cfgPath})");
                }
            }
            if (!hashChecked)
            {
                var mainInterop = new FileInfo(Path.Combine(Interop, "Il2CppPlatinaLab.Main.dll"));
                if (mainInterop.Exists && mainInterop.LastWriteTimeUtc < dll.LastWriteTimeUtc)
                {
                    failed++;
                    Console.WriteLine("   [FAIL Fingerprint] Il2CppPlatinaLab.Main.dll 수정 시각이 GameAssembly.dll보다 오래됨 — 게임을 한 번 실행해 인터롭을 재생성하세요");
                }
            }
        }
        if (s_strictLocateCount >= 0 && s_strictLocateCount != locate)
        {
            failed++;
            Console.WriteLine($"   [FAIL Fingerprint] Locate 엄격 조건 {s_strictLocateCount}건 ≠ ModHealth.TestedLocateCount {locate}");
        }
        Console.WriteLine($"[Fingerprint] 검증 기준(빌드 {build}, GameAssembly {size}바이트, Locate {locate}건) 대조 실패 {failed}개");
        return failed;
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

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        int guardedCount = 0, guardedFailed = 0;
        int patchCount = 0, patchFailed = 0;
        int patchArgMethods = 0, patchArgFailed = 0;

        foreach (var type in InteropNames.SafeGetTypes(modAsm))
        {
            foreach (var data in type.GetCustomAttributesData())
            {
                if (data.AttributeType.Name != "HarmonyPatch" && data.AttributeType.Name != "HarmonyPatchAttribute") continue;
                patchCount++;
                if (!VerifyHarmonyPatch(type, data, out var target, out var error))
                {
                    patchFailed++;
                    Console.WriteLine($"   [FAIL HarmonyPatch] {type.FullName}: {error}");
                }
                else
                {
                    patchArgFailed += VerifyPatchMethodParameters(type, target, ref patchArgMethods);
                }
            }

            MethodInfo[] methods;
            try { methods = type.GetMethods(flags); } catch { continue; }
            foreach (var m in methods)
            {
                string hook = null;
                foreach (var data in m.GetCustomAttributesData())
                {
                    if (data.AttributeType.Name == "GuardedAttribute" && data.ConstructorArguments.Count > 0)
                    {
                        hook = data.ConstructorArguments[0].Value as string;
                        break;
                    }
                }
                if (hook == null || m.ContainsGenericParameters) continue;
                guardedCount++;
                try { RuntimeHelpers.PrepareMethod(m.MethodHandle); }
                catch (Exception e)
                {
                    guardedFailed++;
                    Console.WriteLine($"   [FAIL Guarded] {type.FullName}.{m.Name} ({hook}): {e.GetType().Name}: {e.Message}");
                }
            }
        }

        Console.WriteLine($"[Guarded] 사전 JIT 검증: {guardedCount}개 중 실패 {guardedFailed}개");
        Console.WriteLine($"[HarmonyPatch] 타깃 존재 검증: {patchCount}개 중 실패 {patchFailed}개");
        Console.WriteLine($"[PatchArgs] Harmony 패치 인자 바인딩 검증: 메서드 {patchArgMethods}개 중 실패 {patchArgFailed}개");

        // ModHealth.s_requiredPatches의 모든 이름이 실제 [HarmonyPatch] 타깃과 일치하는지 (오타·리팩토링으로 어긋나면
        // 게임에서 항상 "필수 패치 누락"으로 커스텀 곡이 꺼지므로 오프라인에서 먼저 잡는다)
        int requiredFailed = 0;
        var healthType = modAsm.GetType("PLATiNALAB.Mod.ModHealth");
        var required = healthType?.GetField("s_requiredPatches", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string[];
        if (required == null)
        {
            requiredFailed++;
            Console.WriteLine("   [FAIL Required] ModHealth.s_requiredPatches를 찾지 못함");
        }
        else
        {
            foreach (var name in required)
                if (!PatchedKeys.Contains(name))
                {
                    requiredFailed++;
                    Console.WriteLine($"   [FAIL Required] 필수 패치 '{name}'에 대응하는 [HarmonyPatch]가 없음");
                }
            Console.WriteLine($"[Required] 필수 패치 이름 대조: {required.Length}개 중 실패 {requiredFailed}개");
        }
        // 20차: OfflineMode=1 필수 패치 목록도 같은 방식으로 대조 (이름이 어긋나면 오프라인 사용자에게 항상 "누락" 오류가 뜬다)
        var offlineRequired = healthType?.GetField("s_offlineRequiredPatches", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string[];
        if (offlineRequired == null)
        {
            requiredFailed++;
            Console.WriteLine("   [FAIL Required] ModHealth.s_offlineRequiredPatches를 찾지 못함");
        }
        else
        {
            int offlineNameFailed = 0;
            foreach (var name in offlineRequired)
                if (!PatchedKeys.Contains(name))
                {
                    offlineNameFailed++;
                    Console.WriteLine($"   [FAIL Required] 오프라인 필수 패치 '{name}'에 대응하는 [HarmonyPatch]가 없음");
                }
            requiredFailed += offlineNameFailed;
            Console.WriteLine($"[Required] 오프라인 필수 패치 이름 대조: {offlineRequired.Length}개 중 실패 {offlineNameFailed}개");
        }
        int layoutFailed = VerifyFieldLayout(modAsm);
        int bodyFailed = VerifyMethodBodies(modAsm);
        int diagFailed = VerifyDiagnosticTargets(modAsm, interopAsms);
        int bmsFailed = VerifyBmsFindFor(modAsm);
        int reflectFailed = ReflectCheck.Run(modAsm, Interop);
        int guardKeyFailed = ReflectCheck.RunGuardKeys(modAsm);
        int markFailed = ReflectCheck.RunMarkKeys(modAsm);
        int helperFailed = VerifyModHelpers(modAsm);
        int fingerprintFailed = VerifyFingerprint(modAsm);
        int catalogFailed = VerifyCatalog(modAsm);
        int sceneFailed = VerifySceneNames(modAsm);
        // [SafePatch] MelonLoader 자동 PatchAll은 한 패치 클래스가 실패하면 뒤 클래스를 모두 건너뛴다 → 반드시 꺼져 있어야 한다 (17차)
        int safePatchFailed = 0;
        if (!modAsm.GetCustomAttributesData().Any(d => d.AttributeType.Name == "HarmonyDontPatchAllAttribute"))
        {
            safePatchFailed++;
            Console.WriteLine("   [FAIL SafePatch] [assembly: HarmonyDontPatchAll]이 없음 — 자동 PatchAll이 켜져 훅 하나가 깨지면 뒤 패치가 전부 빠진다");
        }
        if (modAsm.GetType("PLATiNALAB.Mod.SafePatcher") == null)
        {
            safePatchFailed++;
            Console.WriteLine("   [FAIL SafePatch] SafePatcher 타입이 없음 — 패치가 하나도 적용되지 않는다");
        }
        Console.WriteLine($"[SafePatch] 자동 PatchAll 꺼짐·SafePatcher 존재 검사, 실패 {safePatchFailed}개");
        int offlineFailed = OfflineCheck.Run(modAsm);
        return offlineFailed == 0 && safePatchFailed == 0 && guardedCount > 0 && patchCount > 0 && guardedFailed == 0 && patchFailed == 0 && patchArgFailed == 0 && requiredFailed == 0
            && layoutFailed == 0 && bodyFailed == 0 && diagFailed == 0 && bmsFailed == 0 && reflectFailed == 0 && guardKeyFailed == 0
            && markFailed == 0 && helperFailed == 0 && fingerprintFailed == 0 && catalogFailed == 0 && sceneFailed == 0;
    }
}
