using System.Reflection;
using PLATiNALAB.Mod;

static partial class P
{
    /// <summary>[Diag] DiagnosticPatches.s_targets의 문자열 타깃 5종과 Prefix/Postfix 핸들러 바인딩을 검증.</summary>
    static int VerifyDiagnosticTargets(Assembly modAsm, List<Assembly> interopAsms)
    {
        var diagType = modAsm.GetType("PLATiNALAB.Mod.DiagnosticPatches");
        var targets = diagType?.GetField("s_targets", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as Array;
        if (targets == null || targets.Length == 0)
        {
            Console.WriteLine("   [FAIL Diag] DiagnosticPatches.s_targets를 찾지 못함");
            return 1;
        }
        const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const BindingFlags declaredStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        int failed = 0, dummyChecked = 0;
        foreach (var item in targets)
        {
            var t = item.GetType();
            var typeName = t.GetField("Item1")?.GetValue(item) as string;
            var methodName = t.GetField("Item2")?.GetValue(item) as string;
            var prefixName = t.GetField("Item3")?.GetValue(item) as string;
            var postfixName = t.GetField("Item4")?.GetValue(item) as string;
            var resolved = interopAsms.Select(a => a.GetType(typeName, throwOnError: false)).FirstOrDefault(x => x != null);
            if (resolved == null)
            {
                failed++;
                Console.WriteLine($"   [FAIL Diag] 타입 없음: {typeName}");
                continue;
            }
            var matches = resolved.GetMethods(any).Where(m => m.Name == methodName).ToArray();
            if (matches.Length != 1)
            {
                failed++;
                Console.WriteLine($"   [FAIL Diag] {typeName}.{methodName}: 일치 메서드 {matches.Length}개");
                continue;
            }
            foreach (var (kind, hookName) in new[] { ("Prefix", prefixName), ("Postfix", postfixName) })
            {
                if (hookName == null) continue;
                var pm = diagType.GetMethod(hookName, declaredStatic);
                if (pm == null)
                {
                    failed++;
                    Console.WriteLine($"   [FAIL Diag] DiagnosticPatches.{hookName} ({kind}) 메서드를 찾지 못함");
                    continue;
                }
                failed += VerifySinglePatchMethod(diagType, pm, matches[0], ref dummyChecked, expectedStateType: null);
            }
        }
        Console.WriteLine($"[Diag] 선택 진단 패치 타깃 검증: {targets.Length}개 중 실패 {failed}개");
        return failed;
    }

    /// <summary>[NativeField] NativeField가 오프셋 직접 읽기에 쓰는 백킹 필드가 인터롭에 존재하고 모드 전체 NativeField 개수와 일치하는지 검증.</summary>
    static int VerifyNativeFields(Assembly modAsm, List<Assembly> interopAsms)
    {
        var expected = new (string typeName, string backingField)[]
        {
            ("Il2CppPlatinaLab.Main.Catalog.Scheme.Song.SongInfo", "_Id_k__BackingField"),
            ("Il2CppPlatinaLab.Main.Catalog.Scheme.Song.PatternInfo", "_PatternIndex_k__BackingField"),
        };
        const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        int failed = 0;
        foreach (var (typeName, backingField) in expected)
        {
            var resolved = interopAsms.Select(a => a.GetType(typeName, throwOnError: false)).FirstOrDefault(x => x != null);
            if (resolved == null)
            {
                failed++;
                Console.WriteLine($"   [FAIL NativeField] 타입 없음: {typeName}");
                continue;
            }
            var ptrField = resolved.GetField("NativeFieldInfoPtr_" + backingField, any);
            var prop = resolved.GetProperty(backingField, any);
            if (ptrField == null && prop == null)
            {
                failed++;
                Console.WriteLine($"   [FAIL NativeField] {typeName}에 {backingField} 백킹 필드 없음");
            }
        }
        int actualCount = 0;
        foreach (var t in InteropNames.SafeGetTypes(modAsm))
            foreach (var f in t.GetFields(declared))
                if (f.FieldType.FullName == "PLATiNALAB.Mod.NativeField") actualCount++;
        if (actualCount != expected.Length)
        {
            failed++;
            Console.WriteLine($"   [FAIL NativeField] 모드 내 NativeField 필드 {actualCount}개 ≠ 하네스 검증 목록 {expected.Length}개");
        }
        Console.WriteLine($"[NativeField] 네이티브 직접 읽기 백킹 필드 검증: {expected.Length}개 중 실패 {failed}개");
        return failed;
    }

    /// <summary>[ModHelpers] HookGuard.IsBindingFailure·UpdateResilience 핵심 분기 단위 검증.</summary>
    static int VerifyModHelpers(Assembly modAsm)
    {
        int failed = 0;
        var hg = modAsm.GetType("PLATiNALAB.Mod.HookGuard");
        var isBind = hg?.GetMethod("IsBindingFailure", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (isBind == null)
        {
            Console.WriteLine("   [FAIL ModHelpers] HookGuard.IsBindingFailure 없음");
            return 1;
        }
        var bindingCases = new (string label, Exception ex, bool expected)[]
        {
            ("MissingMethod", new MissingMethodException("m"), true),
            ("MissingField", new MissingFieldException("f"), true),
            ("TypeLoad", new TypeLoadException("t"), true),
            ("EntryPointNotFound", new EntryPointNotFoundException("ep"), true),
            ("BadImageFormat", new BadImageFormatException("bad"), true),
            ("FileLoad", new FileLoadException("fl"), true),
            ("InvalidProgram", new InvalidProgramException("ip"), true),
            ("AssemblyFileNotFound", new FileNotFoundException("missing", "Il2CppR3, Version=0.0.0.0, Culture=neutral"), true),
            ("WrappedTIE", new TargetInvocationException(new MissingMethodException("inner")), true),
            ("WrappedTypeInit", new TypeInitializationException("Foo", new FileNotFoundException("missing", "Il2CppR3, Version=0.0.0.0, Culture=neutral")), true),
            ("DiskFileNotFound", new FileNotFoundException("missing", @"C:\hwa\cover.png"), false),
            ("IOException", new IOException("io"), false),
            ("NullRef", new NullReferenceException("nre"), false),
            ("NullException", null, false),
        };
        foreach (var (label, ex, expected) in bindingCases)
        {
            bool actual = (bool)isBind.Invoke(null, new object[] { ex })!;
            if (actual == expected) continue;
            failed++;
            Console.WriteLine($"   [FAIL ModHelpers] IsBindingFailure({label})={actual} (기대 {expected})");
        }

        var ur = modAsm.GetType("PLATiNALAB.Mod.UpdateResilience");
        var safeGet = ur?.GetMethod("SafeGetFieldOrProperty", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        var safeSet = ur?.GetMethod("SafeSetFieldOrProperty", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        var canResolve = ur?.GetMethod("CanResolve", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (safeGet == null || safeSet == null || canResolve == null)
        {
            Console.WriteLine("   [FAIL ModHelpers] UpdateResilience 메서드 없음");
            return failed + 1;
        }

        var obj = new HarnessDerivedIndexer();
        var gotTag = (string)safeGet.MakeGenericMethod(typeof(string)).Invoke(null, new object[] { obj, "Tag", null });
        if (gotTag != "init")
        {
            failed++;
            Console.WriteLine($"   [FAIL ModHelpers] 인덱서 뒤 베이스 Tag 읽기='{gotTag}' (기대 'init')");
        }
        bool setTagOk = (bool)safeSet.Invoke(null, new object[] { obj, "Tag", "updated" })!;
        if (!setTagOk || obj.Tag != "updated")
        {
            failed++;
            Console.WriteLine($"   [FAIL ModHelpers] 인덱서 뒤 베이스 Tag 쓰기={setTagOk}, Tag='{obj.Tag}'");
        }
        bool setEnumOk = (bool)safeSet.Invoke(null, new object[] { obj, "Mode", 2.0 })!;
        if (!setEnumOk || obj.Mode != HarnessMode.Two)
        {
            failed++;
            Console.WriteLine($"   [FAIL ModHelpers] double→enum 변환={setEnumOk}, Mode={obj.Mode}");
        }

        var backing = new HarnessBackingTarget();
        bool canUnderscore = (bool)canResolve.Invoke(null, new object[] { typeof(HarnessBackingTarget), "_secret", true })!;
        bool setSecretOk = (bool)safeSet.Invoke(null, new object[] { backing, "_secret", "ok" })!;
        var gotSecret = (string)safeGet.MakeGenericMethod(typeof(string)).Invoke(null, new object[] { backing, "_secret", null });
        if (!canUnderscore || !setSecretOk || gotSecret != "ok")
        {
            failed++;
            Console.WriteLine($"   [FAIL ModHelpers] 선행 '_' 백킹 해석 can={canUnderscore} set={setSecretOk} got='{gotSecret}'");
        }

        Console.WriteLine($"[ModHelpers] HookGuard·UpdateResilience 단위 검증: 실패 {failed}개");
        return failed;
    }

    /// <summary>
    /// [BmsFind] 난이도별 BMS 선택 회귀 (BmsConverter.FindFor를 빈 임시 폴더에서 리플렉션으로 호출, 게임 의존 없음).
    /// 예전 부분 문자열 매칭은 over의 별칭 "ex"가 "next_hard.bms"에 걸려 hard 차트를 over로 썼다.
    /// </summary>
    static int VerifyBmsFindFor(Assembly modAsm)
    {
        var find = modAsm.GetType("PLATiNALAB.Mod.BmsConverter")?.GetMethod("FindFor", BindingFlags.Public | BindingFlags.Static);
        if (find == null) { Console.WriteLine("   [FAIL BmsFind] BmsConverter.FindFor 없음"); return 1; }
        var cases = new (string[] files, string difficulty, string expected)[]
        {
            (new[] { "hwa2.bms" }, "easy", "hwa2.bms"),                                   // 이름 매칭 없음 → 첫 BMS
            (new[] { "next_hard.bms", "song_over.bms" }, "over", "song_over.bms"),        // "ex"가 next에 걸리면 안 됨
            (new[] { "space.bms", "song_sp.bms" }, "plus", "song_sp.bms"),                // "sp"가 space에 걸리면 안 됨
            (new[] { "a_ez.bms", "b_easy.bms" }, "easy", "b_easy.bms"),                   // 정확한 이름이 별칭보다 우선
            (new[] { "song[EZ].bms", "song[HD].bms" }, "hard", "song[HD].bms"),
            (new[] { "song_hard2.bme", "song_easy2.bme" }, "hard", "song_hard2.bme"),     // 숫자에서 낱말을 끊음
            (new[] { "曲_简单.bms", "曲_困难.bms" }, "hard", "曲_困难.bms"),                 // 중국어 별칭은 부분 문자열
            (new[] { "곡 하드.bms", "곡 이지.bms" }, "easy", "곡 이지.bms"),
        };
        int failed = 0;
        foreach (var (files, difficulty, expected) in cases)
        {
            var dir = Path.Combine(Path.GetTempPath(), "platinalab-harness-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (var f in files) File.WriteAllText(Path.Combine(dir, f), "");
                var actual = find.Invoke(null, new object[] { dir, difficulty }) as string;
                if (Path.GetFileName(actual ?? "") == expected) continue;
                failed++;
                Console.WriteLine($"   [FAIL BmsFind] {difficulty} in [{string.Join(", ", files)}] → '{Path.GetFileName(actual ?? "")}' (기대 '{expected}')");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
        Console.WriteLine($"[BmsFind] 난이도별 BMS 선택 {cases.Length}건 중 실패 {failed}건");
        return failed;
    }
}

internal enum HarnessMode { Zero = 0, One = 1, Two = 2 }

internal class HarnessBaseTag
{
    public string Tag { get; set; } = "init";
    public HarnessMode Mode { get; set; } = HarnessMode.Zero;
}

internal sealed class HarnessDerivedIndexer : HarnessBaseTag
{
    [IndexerName("Tag")]
    public string this[int index] => $"i:{index}";

    [IndexerName("Tag")]
    public string this[string key] => $"s:{key}";
}

internal sealed class HarnessBackingTarget
{
#pragma warning disable CS0649, CS0169
    private string _Secret_k__BackingField;
#pragma warning restore CS0649, CS0169
}
