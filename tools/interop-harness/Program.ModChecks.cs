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

    /// <summary>
    /// [Catalog] 커스텀 곡 주입이 기대는 게임 리소스 이름을 Addressables 카탈로그(&lt;게임&gt;_Data\StreamingAssets\aa\catalog.bin|json)에서 확인한다 (123차).
    /// - CustomSongs.BasePatternKey: 커스텀 패턴이 복제하고 차트 로드를 통과시키는 기반 패턴 파일명. 업데이트로 이름이 바뀌면 게임 로그에
    ///   "기반 패턴 … 없음" 경고 한 줄만 남고 커스텀 곡 전체가 빠지므로, 인터롭 검사로는 안 잡히는 이 문자열 의존을 오프라인에서 먼저 잡는다.
    /// - CustomSongs.IdPrefix + 숫자(hwa_NNN): 공식 리소스 키가 커스텀 곡 ID 모양을 쓰면 AddressableKeyRedirect가 공식 리소스까지 치환할 수 있다.
    /// 카탈로그의 키·파일명은 평문(UTF-8)으로 들어 있다 (Build 26909943 catalog.bin 실측: "FourLines_Easy.ppp" 1건, "hwa_" 0건).
    /// </summary>
    static int VerifyCatalog(Assembly modAsm)
    {
        var songs = modAsm.GetType("PLATiNALAB.Mod.CustomSongs");
        string Const(string name) =>
            songs?.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue() as string;
        var baseKey = Const("BasePatternKey");
        var prefix = Const("IdPrefix");
        if (string.IsNullOrEmpty(baseKey) || string.IsNullOrEmpty(prefix))
        {
            Console.WriteLine("   [FAIL Catalog] CustomSongs.BasePatternKey/IdPrefix 상수를 찾지 못함");
            return 1;
        }
        string catalog = null;
        try
        {
            foreach (var data in Directory.GetDirectories(Game, "*_Data"))
            {
                foreach (var name in new[] { "catalog.bin", "catalog.json" })
                {
                    var p = Path.Combine(data, "StreamingAssets", "aa", name);
                    if (File.Exists(p)) { catalog = p; break; }
                }
                if (catalog != null) break;
            }
        }
        catch (Exception e) { Console.WriteLine($"   (게임 폴더 탐색 실패: {e.Message})"); }
        if (catalog == null)
        {
            Console.WriteLine($"   [WARN Catalog] Addressables 카탈로그(*_Data\\StreamingAssets\\aa\\catalog.bin|json)를 찾지 못해 대조를 생략합니다 ({Game})");
            Console.WriteLine("[Catalog] Addressables 카탈로그 대조 생략, 실패 0개");
            return 0;
        }
        var bytes = File.ReadAllBytes(catalog);
        int failed = 0;
        // "FourLines_Easy." — 확장자(.ppp)까지는 묶지 않되 다른 이름(FourLines_EasyPlus 등)의 접두사로만 걸리지 않게 '.'까지 본다
        var baseNeedle = System.Text.Encoding.UTF8.GetBytes(baseKey + ".");
        int baseHits = CountOccurrences(bytes, baseNeedle, _ => true);
        if (baseHits == 0)
        {
            failed++;
            Console.WriteLine($"   [FAIL Catalog] 기반 패턴 '{baseKey}.*'이 카탈로그에 없음 — 게임 업데이트로 패턴 파일명이 바뀌었으면 CustomSongs.BasePatternKey를 갱신하세요 ({Path.GetFileName(catalog)})");
        }
        var prefixNeedle = System.Text.Encoding.UTF8.GetBytes(prefix);
        int idLikeHits = CountOccurrences(bytes, prefixNeedle, end => end < bytes.Length && bytes[end] is >= (byte)'0' and <= (byte)'9');
        if (idLikeHits > 0)
        {
            failed++;
            Console.WriteLine($"   [FAIL Catalog] 공식 리소스 키에 커스텀 곡 ID 모양('{prefix}' + 숫자)이 {idLikeHits}건 — AddressableKeyRedirect가 공식 리소스를 치환할 수 있으니 CustomSongs.IdPrefix를 바꾸세요");
        }
        Console.WriteLine($"[Catalog] Addressables 카탈로그 대조(기반 패턴 '{baseKey}' {baseHits}건, '{prefix}'+숫자 {idLikeHits}건) 실패 {failed}개");
        return failed;
    }

    /// <summary>
    /// [Scene] 모드가 이름으로 부르는 게임 씬이 빌드 씬 목록에 있는지 (124차). 오프라인 모드의 프롤로그 스킵은
    /// TitleDirector.LoadNextScene(TitleDirector_LoadPrologueScene_Patch.MainMenuScene)으로 넘어가는데, 씬 이름이 바뀌면
    /// 예외 없이 아무 씬으로도 넘어가지 않아 타이틀에서 멈출 수 있다(61차). 빌드 씬 경로는 *_Data\globalgamemanagers에
    /// 평문("Assets/PlatinaLab/Scenes/Menu/MainMenu.unity")으로 들어 있다 (Build 26909943 실측 1건).
    /// </summary>
    static int VerifySceneNames(Assembly modAsm)
    {
        var scene = modAsm.GetType("PLATiNALAB.Mod.TitleDirector_LoadPrologueScene_Patch")
            ?.GetField("MainMenuScene", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue() as string;
        if (string.IsNullOrEmpty(scene))
        {
            Console.WriteLine("   [FAIL Scene] TitleDirector_LoadPrologueScene_Patch.MainMenuScene 상수를 찾지 못함");
            return 1;
        }
        string ggm = null;
        try
        {
            foreach (var data in Directory.GetDirectories(Game, "*_Data"))
            {
                var p = Path.Combine(data, "globalgamemanagers");
                if (File.Exists(p)) { ggm = p; break; }
            }
        }
        catch (Exception e) { Console.WriteLine($"   (게임 폴더 탐색 실패: {e.Message})"); }
        if (ggm == null)
        {
            Console.WriteLine($"   [WARN Scene] *_Data\\globalgamemanagers를 찾지 못해 씬 이름 대조를 생략합니다 ({Game})");
            Console.WriteLine("[Scene] 빌드 씬 이름 대조 생략, 실패 0개");
            return 0;
        }
        var bytes = File.ReadAllBytes(ggm);
        int hits = CountOccurrences(bytes, System.Text.Encoding.UTF8.GetBytes("/" + scene + ".unity"), _ => true);
        int failed = 0;
        if (hits == 0)
        {
            failed++;
            Console.WriteLine($"   [FAIL Scene] 빌드 씬 목록에 '{scene}.unity'가 없음 — 오프라인 프롤로그 스킵이 넘어갈 씬 이름(TitleDirector_LoadPrologueScene_Patch.MainMenuScene)을 갱신하세요");
        }
        Console.WriteLine($"[Scene] 빌드 씬 이름 대조('{scene}' {hits}건) 실패 {failed}개");
        return failed;
    }

    /// <summary>needle이 나오는 횟수 (accept는 일치 구간 바로 뒤 인덱스로 추가 조건을 본다).</summary>
    static int CountOccurrences(byte[] haystack, byte[] needle, Func<int, bool> accept)
    {
        int count = 0, from = 0;
        while (from <= haystack.Length - needle.Length)
        {
            int idx = haystack.AsSpan(from).IndexOf(needle);
            if (idx < 0) break;
            int at = from + idx;
            if (accept(at + needle.Length)) count++;
            from = at + 1;
        }
        return count;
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
