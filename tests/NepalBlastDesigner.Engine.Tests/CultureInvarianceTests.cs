using System.Globalization;
using System.Text;
using System.Text.Json;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// INF-40: the design, its MethodTrace and every export must not depend on the Windows region setting.
// AGENTS.md: "InvariantCulture for all number parsing/formatting (reports are exchanged internationally)".
// Before this test, ~130 interpolated format strings ($"{x:F2}") in Engine/Export wrote "1,53" on a
// comma-decimal machine (de-DE, fr-FR, ...) into trace text, warnings, the HTML passport and DXF
// annotation text. The existing DXF test only parsed numeric group codes, so text entities slipped by.
internal static class CultureInvarianceTests
{
    /// <summary>Single registration point in Program.cs.</summary>
    public static void Run()
    {
        DesignInput[] inputs =
        [
            TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0, CutMethod.BurnParallel),
            TestInputs.Shape(GeometryType.HorseshoeTunnel, 4.3, 4.0, 2.0, CutMethod.Wedge),
            TestInputs.Shape(GeometryType.CircularTunnel, 6.2, 6.2, 3.3, CutMethod.BurnParallel),
        ];

        // A comma-decimal culture with a non-ASCII negative sign and a different group separator, so a
        // leak of any of the three shows up. de-DE alone would miss the negative sign.
        CultureInfo hostile = (CultureInfo)CultureInfo.GetCultureInfo("de-DE").Clone();
        hostile.NumberFormat.NegativeSign = "\u2212";
        hostile.NumberFormat.PercentDecimalSeparator = ",";

        foreach (DesignInput input in inputs)
        {
            string label = $"{input.GeometryType} {input.Width}x{input.Height} {input.CutMethod}";
            Dictionary<string, string> invariant = Outputs(input, CultureInfo.InvariantCulture);
            Dictionary<string, string> local = Outputs(input, hostile);
            foreach ((string name, string expected) in invariant)
            {
                string actual = local[name];
                Check.That(actual == expected,
                    $"{label}: {name} differs under a comma-decimal culture. {FirstDifference(expected, actual)}");
            }
        }
    }

    private static Dictionary<string, string> Outputs(DesignInput input, CultureInfo culture)
    {
        CultureInfo before = CultureInfo.CurrentCulture, beforeUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            DesignInput copy = JsonSerializer.Deserialize<DesignInput>(JsonSerializer.Serialize(input, ProjectJson.Options), ProjectJson.Options)!;
            BlastDesign design = DesignEngine.Calculate(copy);
            return new Dictionary<string, string>
            {
                ["MethodTrace"] = string.Join("\n", design.MethodTrace.Select(t => JsonSerializer.Serialize(t, ProjectJson.Options))),
                ["Warnings"] = string.Join("\n", design.Warnings.Select(w => JsonSerializer.Serialize(w, ProjectJson.Options))),
                ["Design JSON"] = WithoutClock(JsonSerializer.Serialize(design, ProjectJson.Options)),
                ["CSV hole schedule"] = CsvExporter.BuildString(design),
                ["CSV delay review"] = DelayReviewCsvExporter.BuildString(design),
                ["CSV learning features"] = LearningFeatureCsvExporter.BuildString(design),
                ["HTML report"] = HtmlReportExporter.BuildString(design),
                ["DXF"] = DxfExporter.BuildString(design),
                ["Blast parameter schedule"] = string.Join("\n", EngineeringBlastParameterSchedule.Build(design).Select(r => JsonSerializer.Serialize(r, ProjectJson.Options))),
                ["Drawing sheet SVG"] = DrawingSheetSvgWriter.Build(DrawingSheetLayout.Build(design)),
                ["Drawing sheet PDF"] = Latin1(DrawingSheetPdfWriter.BuildBytes(DrawingSheetLayout.Build(design))),
                ["Report PDF"] = Latin1(PdfReportExporter.BuildBytes(design)),
                ["Warnings after a recalculation"] = string.Join("\n", DesignTotals.Recalculate(design).Warnings.Select(w => JsonSerializer.Serialize(w, ProjectJson.Options))),
                ["Validation messages"] = string.Join("\n", DesignEngine.Validate(Broken(copy)).Errors),
            };
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            CultureInfo.CurrentUICulture = beforeUi;
        }
    }

    /// <summary>Out-of-range values, so the validation messages that quote numbers are produced.</summary>
    private static DesignInput Broken(DesignInput input)
    {
        DesignInput broken = JsonSerializer.Deserialize<DesignInput>(JsonSerializer.Serialize(input, ProjectJson.Options), ProjectJson.Options)!;
        broken.Width = 0.75;
        broken.Height = 0.5;
        broken.Advance = 12.5;
        broken.HoleDiameter = 7.5;
        broken.LookoutAngle = -2.5;
        return broken;
    }

    /// <summary>PDF bytes as text; a creation date in the file is masked like ComputedAt.</summary>
    private static string Latin1(byte[] bytes) =>
        System.Text.RegularExpressions.Regex.Replace(Encoding.Latin1.GetString(bytes), @"\(D:[0-9Z+'\-]*\)", "(D:)");

    /// <summary>ComputedAt is the wall clock, not a design value; blank it so two runs compare.</summary>
    private static string WithoutClock(string json) =>
        System.Text.RegularExpressions.Regex.Replace(json, "\"ComputedAt\":\"[^\"]*\"", "\"ComputedAt\":\"\"");

    private static string FirstDifference(string expected, string actual)
    {
        int i = 0;
        while (i < expected.Length && i < actual.Length && expected[i] == actual[i]) i++;
        static string Around(string s, int at)
        {
            int start = Math.Max(0, at - 60);
            return s.Substring(start, Math.Min(s.Length, at + 60) - start).Replace("\n", "\\n").Replace("\r", "\\r");
        }
        return $"First difference at char {i}: invariant \"...{Around(expected, i)}...\" vs local \"...{Around(actual, i)}...\"";
    }
}
