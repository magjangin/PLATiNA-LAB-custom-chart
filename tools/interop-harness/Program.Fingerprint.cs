using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using PLATiNALAB.Mod;

static partial class P
{
    /// <summary>
    /// [Fingerprint] ModHealth의 검증 기준(Build ID·GameAssembly.dll 크기·Locate 구현체 수)이 지금 설치된 게임과 맞는지.
    /// 업데이트 후 확인 순서 4단계("검증 기준 갱신")를 잊으면 게임 로그의 [Health] 경고가 항상 뜨거나, 반대로 바뀐 게임을
    /// "검증된 빌드"로 착각하게 된다. 불일치는 실패로 보고 갱신할 값을 알려 준다.
    /// </summary>
    static int VerifyFingerprint(Assembly modAsm)
    {
        var health = modAsm.GetType("PLATiNALAB.Mod.ModHealth");
        object Const(string name) => health?.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue();
        var build = Const("TestedBuildId") as string;
        var size = Const("TestedGameAssemblySize") as long?;
        var locate = Const("TestedLocateCount") as int?;
        if (build == null || size == null || locate == null)
        {
            Console.WriteLine("   [FAIL Fingerprint] ModHealth.TestedBuildId/TestedGameAssemblySize/TestedLocateCount 상수를 찾지 못함");
            return 1;
        }

        var errors = new List<string>();
        void Expect(bool ok, string error) { if (!ok) errors.Add(error); }

        var installed = ReadInstalledBuildId();
        Expect(installed == null || installed == build, $"매니페스트 buildid {installed} ≠ ModHealth.TestedBuildId {build}");
        var dll = new FileInfo(Path.Combine(Game, "GameAssembly.dll"));
        if (dll.Exists)
        {
            Expect(dll.Length == size, $"GameAssembly.dll {dll.Length}바이트 ≠ ModHealth.TestedGameAssemblySize {size}");
            var stale = FindStaleInterop(dll);
            Expect(stale == null, stale);
        }
        Expect(s_strictLocateCount < 0 || s_strictLocateCount == locate, $"Locate 엄격 조건 {s_strictLocateCount}건 ≠ ModHealth.TestedLocateCount {locate}");

        foreach (var error in errors) Console.WriteLine("   [FAIL Fingerprint] " + error);
        Console.WriteLine($"[Fingerprint] 검증 기준(빌드 {build}, GameAssembly {size}바이트, Locate {locate}건) 대조 실패 {errors.Count}개");
        return errors.Count;
    }

    static string ReadInstalledBuildId()
    {
        var manifest = Path.GetFullPath(Path.Combine(Game, "..", "..", "appmanifest_3430470.acf"));
        if (!File.Exists(manifest))
        {
            Console.WriteLine($"   (매니페스트 없음, buildid 대조 생략: {manifest})");
            return null;
        }
        var m = Regex.Match(File.ReadAllText(manifest), @"""buildid""\s+""(\d+)""");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <returns>인터롭이 지금 GameAssembly.dll에서 만든 것이 아니면 그 설명, 맞으면 null</returns>
    static string FindStaleInterop(FileInfo dll)
    {
        var cfgPath = Path.Combine(Game, "MelonLoader", "Dependencies", "Il2CppAssemblyGenerator", "Config.cfg");
        if (File.Exists(cfgPath))
        {
            var recorded = Regex.Match(File.ReadAllText(cfgPath), @"GameAssemblyHash\s*=\s*""([0-9A-Fa-f]{128})""");
            if (recorded.Success)
            {
                using var fs = File.OpenRead(dll.FullName);
                using var sha = System.Security.Cryptography.SHA512.Create();
                return string.Equals(recorded.Groups[1].Value, Convert.ToHexString(sha.ComputeHash(fs)), StringComparison.OrdinalIgnoreCase)
                    ? null
                    : "Il2CppAssemblies가 최신 GameAssembly.dll과 불일치 (Config.cfg GameAssemblyHash ≠ 실제 SHA-512) — 게임을 한 번 실행해 인터롭을 재생성하세요";
            }
            Console.WriteLine($"   [WARN Fingerprint] Config.cfg에서 GameAssemblyHash(SHA-512)를 찾지 못해 파일 수정 시각 비교로 폴백합니다 ({cfgPath})");
        }
        var mainInterop = new FileInfo(Path.Combine(Interop, "Il2CppPlatinaLab.Main.dll"));
        return mainInterop.Exists && mainInterop.LastWriteTimeUtc < dll.LastWriteTimeUtc
            ? "Il2CppPlatinaLab.Main.dll 수정 시각이 GameAssembly.dll보다 오래됨 — 게임을 한 번 실행해 인터롭을 재생성하세요"
            : null;
    }
}
