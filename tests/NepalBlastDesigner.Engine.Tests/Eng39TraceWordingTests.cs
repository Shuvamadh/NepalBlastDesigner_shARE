using System.Reflection;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-39: every trace source is a checked published reference or is labelled as an engineering
// approximation / secondary citation. No trace, warning, catalog citation or source literal may say
// "not independently", "unverified" or "not re-opened".
internal static class Eng39TraceWordingTests
{
    private static readonly string[] Banned = ["not independently", "unverified", "not re-opened", "not reopened"];

    private static string? Bad(string? text) =>
        text is null ? null : Banned.FirstOrDefault(b => text.Contains(b, StringComparison.OrdinalIgnoreCase));

    private static void CheckText(List<string> hits, string where, string? text)
    {
        string? b = Bad(text);
        if (b is not null) hits.Add($"{where}: '{b}' in \"{text}\"");
    }

    public static void TracesWarningsAndCatalogsAreClean()
    {
        List<DesignInput> inputs =
        [
            TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5),
            TestInputs.Compact(CutMethod.BurnParallel),
            TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5, CutMethod.Wedge),
            TestInputs.Outcome(CutMethod.Wedge, BlastDesignMethod.HolmbergPersson, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5),
        ];
        // Same-size relief: relief-hole diameter equal to the blasthole diameter.
        DesignInput same = TestInputs.Outcome(CutMethod.SmallReliefParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
        same.EmptyHoleDiameter = same.HoleDiameter;
        inputs.Add(same);

        List<string> hits = [];
        int traces = 0;
        for (int i = 0; i < inputs.Count; i++)
        {
            BlastDesign d = DesignEngine.Calculate(inputs[i]);
            foreach (DesignTraceEntry t in d.MethodTrace)
            {
                traces++;
                CheckText(hits, $"case {i} trace '{t.Item}' Source", t.Source);
                CheckText(hits, $"case {i} trace '{t.Item}' Formula", t.Formula);
            }
            foreach (DesignWarning w in d.Warnings)
            {
                CheckText(hits, $"case {i} warning {w.Code} Message", w.Message);
                CheckText(hits, $"case {i} warning {w.Code} Recommendation", w.Recommendation);
            }
        }
        Check.That(traces > 0, "ENG-39: the sample designs must produce trace entries.");

        foreach (WarningCodeEntry e in WarningCodeCatalog.All)
        {
            CheckText(hits, $"catalog {e.Code} Source", e.Source);
            CheckText(hits, $"catalog {e.Code} Meaning", e.Meaning);
            CheckText(hits, $"catalog {e.Code} Fix", e.Fix);
        }

        // Every public/internal const string in the Core catalogs (citations).
        foreach (Type type in typeof(DesignInput).Assembly.GetTypes())
            foreach (FieldInfo f in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                if (f.IsLiteral && f.FieldType == typeof(string))
                    CheckText(hits, $"const {type.Name}.{f.Name}", (string?)f.GetRawConstantValue());

        Check.That(hits.Count == 0, "ENG-39 banned wording found:\n" + string.Join("\n", hits));
    }

    public static void SourceLiteralsAreClean()
    {
        string srcDir = Path.Combine(VerifyMatrix.FindRepoRoot(), "src");
        Regex literal = new("\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.Compiled);
        List<string> hits = [];
        int files = 0;
        foreach (string file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            files++;
            string[] lines = File.ReadAllLines(file);
            for (int n = 0; n < lines.Length; n++)
            {
                if (lines[n].TrimStart().StartsWith("//")) continue; // comments are not string literals
                foreach (Match m in literal.Matches(lines[n]))
                    CheckText(hits, $"{Path.GetRelativePath(srcDir, file)}:{n + 1}", m.Value);
            }
        }
        Check.That(files > 10, "ENG-39: the source scan must find the src files.");
        Check.That(hits.Count == 0, "ENG-39 banned wording in string literals:\n" + string.Join("\n", hits));
    }
}
