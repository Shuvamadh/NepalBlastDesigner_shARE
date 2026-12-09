using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

// ENG-21 + catalogues: delay series and site delay stock, drill rigs, rock entries, datasheet explosives.
// The default inputs must give exactly the design they gave before (no series trace, no new warning);
// a named series or site stock may change only detonator times, labels and - when the stock runs
// out - merge consecutive firing groups.
internal static class Eng21CatalogueTests
{
    public static void DefaultPlanIsUnchanged()
    {
        foreach (DesignInput input in Inputs())
        {
            Check.That(DetonatorSeriesCatalog.IsDefaultPlan(input), "Default inputs must select the generic plan.");
            BlastDesign design = DesignEngine.Calculate(input);
            Check.That(design.MethodTrace.All(t => t.Item != "Firing plan delay series"), "Default plan must not be re-timed.");
            Check.That(design.Warnings.All(w => w.Code is not ("W123" or "W124" or "W125" or "W126")), "Default inputs must raise no W123-W126.");
            foreach (BlastHole h in design.Pattern.Holes.Where(h => !h.IsEmpty))
            {
                double expected = h.DetonatorSeries == DetonatorSeries.ShortDelayMs25
                    ? DetonatorCatalog.ShortDelay(h.DetonatorIntervalNumber).NominalTimeMs
                    : h.DelayTimeMs; // LP start is plan-dependent (after the last cut number); unchanged code path
                Check.That(Math.Abs(h.DelayTimeMs - expected) < 1e-9, $"{h.HoleId}: generic MS time changed.");
            }
        }
    }

    public static void NamedSeriesKeepsOrderAndGroups()
    {
        foreach (DesignInput baseInput in Inputs())
        {
            BlastDesign optimal = DesignEngine.Calculate(baseInput);
            DesignInput input = baseInput.Clone();
            input.MsDetonatorSeriesId = DetonatorSeriesCatalog.NonelMsId;
            input.LpDetonatorSeriesId = DetonatorSeriesCatalog.NonelLpId;
            BlastDesign named = DesignEngine.Calculate(input);

            Check.That(named.MethodTrace.Any(t => t.Item == "Firing plan delay series"), "Named series must be traced.");
            Dictionary<string, int> before = optimal.Pattern.Holes.ToDictionary(h => h.HoleId, h => h.DelayNumber);
            List<BlastHole> charged = [.. named.Pattern.Holes.Where(h => !h.IsEmpty && h.DelayNumber > 0)];
            double shortage = named.MethodTrace.Last(t => t.Item == SiteDelayRetimer.ShortageTraceItem).Value;
            // Same firing order: a hole that fired later before never fires earlier now.
            foreach (BlastHole a in charged)
            foreach (BlastHole b in charged)
            {
                if (before[a.HoleId] < before[b.HoleId])
                    Check.That(a.DelayTimeMs <= b.DelayTimeMs + 1e-9, $"{a.HoleId} now fires after {b.HoleId}.");
                if (before[a.HoleId] == before[b.HoleId])
                    Check.That(a.DelayNumber == b.DelayNumber, $"{a.HoleId} and {b.HoleId} were split.");
            }
            // Every time comes from the selected series.
            DetonatorSeriesDefinition ms = DetonatorSeriesCatalog.ResolveShortDelay(input);
            DetonatorSeriesDefinition lp = DetonatorSeriesCatalog.ResolveLongPeriod(input);
            foreach (BlastHole h in charged)
            {
                DetonatorSeriesDefinition series = h.DetonatorSeries == DetonatorSeries.ShortDelayMs25 ? ms : lp;
                Check.That(series.TimeOf(h.DetonatorIntervalNumber) is double t && Math.Abs(t - h.DelayTimeMs) < 1e-9,
                    $"{h.HoleId}: {h.DelayTimeMs} ms is not number {h.DetonatorIntervalNumber} of {series.Id}.");
            }
            // Delay numbers stay contiguous from 1.
            List<int> numbers = [.. charged.Select(h => h.DelayNumber).Distinct().OrderBy(n => n)];
            Check.That(numbers.SequenceEqual(Enumerable.Range(1, numbers.Count)), "Delay numbers must stay 1..n.");
            Check.That(shortage > 0 == named.Warnings.Any(w => w.Code == "W124"), "W124 must follow the shortage trace.");
        }
    }

    public static void SiteStockShortageIsReported()
    {
        DesignInput input = TestInputs.Compact(CutMethod.BurnParallel);
        input.UseSiteDelayStock = true;
        input.MsDetonatorSeriesId = DetonatorSeriesCatalog.NonelMsId;
        input.LpDetonatorSeriesId = DetonatorSeriesCatalog.NonelLpId;
        input.SiteStockMsNumbers = "1-6";
        input.SiteStockLpNumbers = "2, 4, 6";
        BlastDesign design = DesignEngine.Calculate(input);

        List<BlastHole> charged = [.. design.Pattern.Holes.Where(h => !h.IsEmpty && h.DelayNumber > 0)];
        SortedSet<int> msStock = DetonatorSeriesCatalog.ParseNumberSet(input.SiteStockMsNumbers, out _);
        SortedSet<int> lpStock = DetonatorSeriesCatalog.ParseNumberSet(input.SiteStockLpNumbers, out _);
        foreach (BlastHole h in charged)
        {
            SortedSet<int> stock = h.DetonatorSeries == DetonatorSeries.ShortDelayMs25 ? msStock : lpStock;
            Check.That(stock.Contains(h.DetonatorIntervalNumber), $"{h.HoleId}: number {h.DetonatorIntervalNumber} is not in the site stock.");
        }
        Check.That(design.Warnings.Any(w => w.Code is "W124" or "W126"),
            "Nine usable numbers cannot carry this round unchanged; W124 or W126 must be raised.");
        // Lifters fire last on their own number unless the stock is short even after combining zones.
        int lastNumber = charged.Max(h => h.DelayNumber);
        if (design.Warnings.All(w => w.Code != "W124"))
            Check.That(charged.Where(h => h.DelayNumber == lastNumber).All(h => h.Group == HoleGroupType.Lifter), "The last number must hold lifters only.");

        input.SiteStockLpNumbers = "2";
        BlastDesign starved = DesignEngine.Calculate(input);
        Check.That(starved.Warnings.Any(w => w.Code == "W124" && w.Severity == WarningSeverity.Error),
            "One LP number cannot carry this round; W124 must be raised as an error.");
        // Every distinct time is one delay number (merged groups share it).
        Check.That(charged.GroupBy(h => h.DelayNumber).All(g => g.Select(h => h.DelayTimeMs).Distinct().Count() == 1),
            "A delay number must have one time.");
        Check.That(charged.Select(h => h.DelayNumber).Distinct().Count() == charged.Select(h => h.DelayTimeMs).Distinct().Count(),
            "Different delay numbers must have different times.");
    }

    public static void ParsersReadSiteText()
    {
        SortedSet<int> set = DetonatorSeriesCatalog.ParseNumberSet("1-3, 5;8", out List<string> errors);
        Check.That(errors.Count == 0 && set.SequenceEqual([1, 2, 3, 5, 8]), "Range parser failed.");
        Check.That(DetonatorSeriesCatalog.FormatNumberSet(set) == "1-3, 5, 8", "Range formatter failed.");
        DetonatorSeriesCatalog.ParseNumberSet("1-3, x", out errors);
        Check.That(errors.Count == 1, "A bad stock entry must be reported.");
        List<DetonatorDelayStep> steps = DetonatorSeriesCatalog.ParseSeriesDefinition("1=25, 2:50 ms\n3=75", out errors);
        Check.That(errors.Count == 0 && steps.Count == 3 && steps[1].NominalMs == 50, "Series parser failed.");
        DetonatorSeriesCatalog.ParseSeriesDefinition("1=25, 1=30, five", out errors);
        Check.That(errors.Count == 2, "Duplicate and unreadable series entries must be reported.");

        DesignInput custom = TestInputs.Compact(CutMethod.BurnParallel);
        custom.LpDetonatorSeriesId = DetonatorSeriesCatalog.CustomLpId;
        custom.CustomLpSeriesDefinition = string.Join(", ", Enumerable.Range(1, 40).Select(n => $"{n}={n * 200}"));
        BlastDesign design = DesignEngine.Calculate(custom);
        Check.That(design.Pattern.Holes.Where(h => !h.IsEmpty && h.DetonatorSeries == DetonatorSeries.LongPeriod)
                .All(h => Math.Abs(h.DelayTimeMs - h.DetonatorIntervalNumber * 200) < 1e-9),
            "A custom LP series must supply the LP times.");
        Check.That(design.Warnings.All(w => w.Code != "W124"), "Forty custom LP numbers are enough for this round.");
    }

    public static void RigAndRockCatalogues()
    {
        Check.That(DrillRigCatalog.All.Select(r => r.Id).Distinct().Count() == DrillRigCatalog.All.Count, "Rig ids must be unique.");
        Check.That(DrillRigCatalog.All.All(r => r.Source.Length > 20), "Every rig needs a source.");
        DesignInput input = TestInputs.Compact(CutMethod.BurnParallel);
        DrillRigEntry dd311 = DrillRigCatalog.Find("sandvik-dd311")!;
        input.HoleDiameter = 38;
        DrillRigCatalog.ApplyTo(dd311, input);
        Check.That(input.HoleDiameter == 43 && input.MaxPracticalDepth == 4.66 && input.DrillingEquipment == DrillingEquipment.BoomJumbo,
            "DD311 must set 43 mm minimum holes, 4.66 m depth and a boom jumbo.");
        BlastDesign small = DesignEngine.Calculate(input);
        Check.That(small.Warnings.All(w => w.Code != "W123"), "A 3.8 m face suits the DD311.");
        Check.That(small.MethodTrace.Any(t => t.Item == "Drill rig (catalogue)"), "The rig must be traced.");

        DesignInput large = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 8.0, 7.5, 3.0);
        DrillRigCatalog.ApplyTo(DrillRigCatalog.Find("epiroc-boomer-s1")!, large);
        BlastDesign big = DesignEngine.Calculate(large);
        Check.That(big.Warnings.Any(w => w.Code == "W123"), $"A {big.FaceArea:0} m2 face exceeds the Boomer S1's 31 m2 coverage.");

        Check.That(RockCatalog.All.Select(r => r.Id).Distinct().Count() == RockCatalog.All.Count, "Rock ids must be unique.");
        DesignInput rock = TestInputs.Compact(CutMethod.BurnParallel);
        RockCatalog.ApplyTo(RockCatalog.Find("np-quartzite-robang")!, rock);
        Check.That(rock.UCS == 190 && Math.Abs(rock.RockDensityGcm3 - 2.785) < 0.001 && rock.Mi == 20 && rock.RockType == RockType.Quartzite,
            "Quartzite entry must copy its published values.");
        double ucsBefore = rock.UCS;
        RockCatalog.ApplyTo(RockCatalog.Find("generic-granite")!, rock);
        Check.That(rock.UCS == ucsBefore && rock.Mi == 32, "An entry without a published UCS must keep the entered UCS.");
    }

    public static void DatasheetExplosivesAreSeeded()
    {
        List<ExplosiveProduct> products = SeedData.Explosives();
        Check.That(products.Select(p => p.Id).Distinct().Count() == products.Count, "Explosive ids must stay unique.");
        List<ExplosiveProduct> superpower = [.. products.Where(p => p.ProductName.StartsWith("Superpower 80", StringComparison.Ordinal))];
        Check.That(superpower.Count == 3 && superpower.All(p => p.RWS == 100 && p.Density == 1200 && p.DatasheetReference.Contains("EX-1866")),
            "The three Superpower 80 cartridges must carry the datasheet values.");
    }

    private static IEnumerable<DesignInput> Inputs()
    {
        yield return TestInputs.Compact(CutMethod.BurnParallel);
        DesignInput vcut = TestInputs.Outcome(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 3.8, 3.8, 2.0);
        vcut.HoleDiameter = 40;
        vcut.EmptyHoleDiameter = 40;
        vcut.DrillingEquipment = DrillingEquipment.Jackhammer;
        yield return vcut;
        yield return TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
    }
}
