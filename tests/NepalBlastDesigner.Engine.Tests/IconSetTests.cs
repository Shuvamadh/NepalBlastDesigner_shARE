using System.Text.Json;
using System.Text.RegularExpressions;
using NepalBlastDesigner.UI;

// UI icon set: the SVG path parser is exact on the compact forms icons.json uses, and every IconId has a JSON entry whose
// geometry sits on the 24-unit grid. The WinForms rendering itself is covered by the UI smoke (--smoke-icon-factory).
internal static class IconSetTests
{
    private static string IconsJsonPath() => Path.Combine(VerifyMatrix.FindRepoRoot(), "src", "NepalBlastDesigner.UI", "Resources", "icons.json");

    public static void ParserHandlesCompactForms()
    {
        // "1.2.5" is 1.2 then .5; "-.9" is a negative fraction; "1e-3" is an exponent; implicit repeated pairs become linetos.
        IReadOnlyList<SvgSegment> s = SvgPathParser.Parse("M1.2.5L3 4 5 6h-.9v1e-3z");
        Check.That(s.Count == 6, $"Expected 6 segments, got {s.Count}.");
        Check.That(s[0] == SvgSegment.Move(1.2, 0.5), "Compact '1.2.5' must read as 1.2 and 0.5.");
        Check.That(s[2] == SvgSegment.Line(5, 6), "Implicit repeated lineto pair was lost.");
        Check.That(s[3] == SvgSegment.Line(4.1, 6), "Relative h with '-.9' is wrong.");
        Check.That(Math.Abs(s[4].Y1 - 6.001) < 1e-9, "Relative v with '1e-3' is wrong.");
        Check.That(s[5].Kind == SvgSegmentKind.Close, "z must close.");

        // Relative moveto with implicit pairs turns into relative linetos.
        IReadOnlyList<SvgSegment> m = SvgPathParser.Parse("m1 1 2 2");
        Check.That(m[1] == SvgSegment.Line(3, 3), "Implicit pair after relative m must be a relative lineto.");
    }

    public static void ParserSmoothCurvesReflectControlPoints()
    {
        // s after a c reflects the previous second control point; s with no previous curve uses the current point.
        IReadOnlyList<SvgSegment> s = SvgPathParser.Parse("M0 0C1 2 3 2 4 0s3-2 4 0");
        Check.That(Math.Abs(s[2].X1 - 5) < 1e-9 && Math.Abs(s[2].Y1 + 2) < 1e-9, "Smooth cubic did not reflect the control point.");
        IReadOnlyList<SvgSegment> t = SvgPathParser.Parse("M0 0S2 2 4 0");
        Check.That(t[1].X1 == 0 && t[1].Y1 == 0, "S without a previous curve must start at the current point.");
    }

    public static void ParserArcsAreCircular()
    {
        // The tunnel arch: half circle of radius 8 from (4,11.5) to (20,11.5), sweep 1 = over the top (y decreases).
        IReadOnlyList<SvgSegment> s = SvgPathParser.Parse("M4 11.5a8 8 0 0 1 16 0");
        (double minX, double minY, double maxX, double maxY) = SvgPathParser.Bounds(s);
        Check.That(Math.Abs(minX - 4) < 1e-6 && Math.Abs(maxX - 20) < 1e-6, $"Arch x extent wrong: {minX}..{maxX}.");
        Check.That(Math.Abs(minY - 3.5) < 1e-3 && Math.Abs(maxY - 11.5) < 1e-6, $"Arch y extent wrong: {minY}..{maxY}.");
        foreach (SvgSegment seg in s.Where(x => x.Kind == SvgSegmentKind.Cubic))
        {
            double d = Math.Sqrt((seg.X3 - 12) * (seg.X3 - 12) + (seg.Y3 - 11.5) * (seg.Y3 - 11.5));
            Check.That(Math.Abs(d - 8) < 1e-6, "Arc end point is not on the circle.");
        }

        // Packed arc flags ("0116") and a radius too small for the chord (scaled up per F.6.6) still parse.
        IReadOnlyList<SvgSegment> packed = SvgPathParser.Parse("M0 0a8 8 0 0116 0");
        Check.That(packed.Count > 1 && Math.Abs(packed[^1].X3 - 16) < 1e-9, "Packed flags were not read.");
        IReadOnlyList<SvgSegment> small = SvgPathParser.Parse("M0 0A1 1 0 0 1 10 0");
        (_, double smallMinY, _, _) = SvgPathParser.Bounds(small);
        Check.That(Math.Abs(smallMinY + 5) < 1e-3, "Too-small arc radius must be scaled to a half circle.");

        // A large-arc circle written as two arcs (as icons.json does) stays within its bounding square.
        (double cMinX, double cMinY, double cMaxX, double cMaxY) = SvgPathParser.Bounds(SvgPathParser.Parse("M6 7a2 2 0 1 0 4 0a2 2 0 1 0 -4 0z"));
        Check.That(Math.Abs(cMinX - 6) < 1e-6 && Math.Abs(cMaxX - 10) < 1e-6 && Math.Abs(cMinY - 5) < 1e-3 && Math.Abs(cMaxY - 9) < 1e-3, $"Circle bounds wrong: {cMinX},{cMinY},{cMaxX},{cMaxY}.");
    }

    public static void ParserRejectsUnsupportedInput()
    {
        foreach (string bad in new[] { "M1 1X2 2", "L1 1", "M1" })
        {
            bool threw = false;
            try { SvgPathParser.Parse(bad); } catch (FormatException) { threw = true; }
            Check.That(threw, $"Parser accepted invalid path \"{bad}\".");
        }
    }

    public static void EveryIconIdHasGeometryOnTheGrid()
    {
        string source = File.ReadAllText(Path.Combine(VerifyMatrix.FindRepoRoot(), "src", "NepalBlastDesigner.UI", "IconFactory.cs"));
        Match block = Regex.Match(source, @"enum IconId\s*\{(?<body>[^}]*)\}");
        Check.That(block.Success, "Could not find the IconId enum.");
        string[] ids = [.. block.Groups["body"].Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)];
        Check.That(ids.Length > 0, "IconId enum is empty.");

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(IconsJsonPath()));
        string[] roles = ["ink", "accent", "cut", "stoping", "contour", "lifter", "ok", "warn", "error"];
        foreach (string id in ids)
        {
            Check.That(doc.RootElement.TryGetProperty(id, out JsonElement paths) && paths.GetArrayLength() > 0, $"icons.json has no entry for IconId.{id}.");
            foreach (JsonElement p in paths.EnumerateArray())
            {
                string role = p.GetProperty("role").GetString() ?? "";
                Check.That(roles.Contains(role), $"IconId.{id}: unknown role '{role}'.");
                (double minX, double minY, double maxX, double maxY) = SvgPathParser.Bounds(SvgPathParser.Parse(p.GetProperty("d").GetString() ?? ""));
                Check.That(minX >= -0.5 && minY >= -0.5 && maxX <= 24.5 && maxY <= 24.5, $"IconId.{id}: path leaves the 24-unit grid ({minX:0.##},{minY:0.##})-({maxX:0.##},{maxY:0.##}).");
            }
        }

        int extra = doc.RootElement.EnumerateObject().Count(o => !ids.Contains(o.Name));
        Check.That(extra == 0, $"icons.json holds {extra} entries that are not IconId members.");
    }
}
