using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// UI-27: drawing-sheet integrity (manual-edit note and status), group ranges, and the Stoping symbol.
internal static class Ui27Tests
{
    private static BlastDesign Design(CutMethod cut = CutMethod.BurnParallel) =>
        DesignEngine.Calculate(TestInputs.Outcome(cut, cut == CutMethod.Wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU,
            GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));

    public static void All()
    {
        ManualEditNoteFollowsTheFlag();
        RangeShowsMinAndMaxOnlyWhenValuesDiffer();
        StopingHasItsOwnSymbol();
    }

    private static void ManualEditNoteFollowsTheFlag()
    {
        BlastDesign plain = Design();
        Check.That(!plain.HasManualEdits, "A freshly computed design must not be flagged as hand-edited.");
        DrawingSheet a = DrawingSheetLayout.Build(plain);
        Check.That(!a.Texts.Any(t => t.Text.Contains("manual hole edits")), "No manual-edit note expected on a computed design.");
        Check.That(!a.Texts.Any(t => t.Text.Contains("Draft - manual edits")), "No manual-edit status expected on a computed design.");

        BlastDesign edited = DesignTotals.Recalculate(plain);
        Check.That(edited.HasManualEdits, "Recalculate must set HasManualEdits.");
        DrawingSheet b = DrawingSheetLayout.Build(edited);
        Check.That(b.Texts.Any(t => t.Text.Contains("manual hole edits")), "Manual-edit note missing from the sheet notes.");
        Check.That(b.Texts.Any(t => t.Text.Contains("Draft - manual edits")), "Status field must say 'Draft - manual edits'.");
        Check.That(b.Regions.All(r => r.Right <= 413 && r.Bottom <= 290), "Regions must stay inside the frame with the extra note.");
    }

    private static void RangeShowsMinAndMaxOnlyWhenValuesDiffer()
    {
        Check.That(DrawingSheetLayout.Range([3.1, 3.1], "0.00") == "3.10", "Equal values must print once.");
        Check.That(DrawingSheetLayout.Range([3.1, 3.4, 3.25], "0.00") == "3.10 - 3.40", "Differing values must print 'min - max'.");
        Check.That(DrawingSheetLayout.Range([-3, 5], "0.#") == "-3 to 5", "A negative bound must not read as a double minus.");
        Check.That(DrawingSheetLayout.Range([], "0.00") == "-", "No values print a dash.");

        // Wedge cut holes are angled and of unequal length: the Cut row must show a range, not a single value.
        BlastDesign wedge = Design(CutMethod.Wedge);
        List<BlastHole> cut = wedge.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        if (cut.Select(h => Math.Round(h.Length, 2)).Distinct().Count() > 1)
        {
            string expected = DrawingSheetLayout.Range(cut.Select(h => h.Length), "0.00");
            Check.That(DrawingSheetLayout.Build(wedge).Texts.Any(t => t.Text == expected), $"Charging table must carry the cut length range '{expected}'.");
        }
    }

    private static void StopingHasItsOwnSymbol()
    {
        DrawingSheet sheet = DrawingSheetLayout.Build(Design());
        SheetPolyline? tri = sheet.Items.OfType<SheetPolyline>().FirstOrDefault(p => p.Tag == "legend:Stoping");
        Check.That(tri is not null && tri.Points.Count == 3, "Stoping legend symbol must be a triangle.");
        Check.That(sheet.Items.Any(p => p is SheetCircle c && c.Tag == "legend:Cut"), "Cut legend symbol must stay a circle.");
    }
}
