using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

public static class DesignEngine
{
    /// <summary>Deep clone so Calculate never mutates the caller's DesignInput (FABLE5 F10) -
    /// recomputes are idempotent and UI state cannot change behind the user's back. The strict
    /// engines still resolve/write CutMethod, BlastDesignMethod, and Advance onto this clone;
    /// design.Input exposes the resolved values as before, only the caller's original object is
    /// now left untouched.</summary>
    private static DesignInput CloneInput(DesignInput source) =>
        source.Clone();
    public static ValidationResult Validate(DesignInput input)
    {
        using InvariantCultureScope culture = InvariantCultureScope.Enter(); // INF-40
        ValidationResult result = new();
        if (string.IsNullOrWhiteSpace(input.ProjectName)) result.Errors.Add("Project name is required.");
        if (string.IsNullOrWhiteSpace(input.TunnelName)) result.Errors.Add("Tunnel or shaft name is required.");
        if (input.Width <= 0 || input.Height <= 0 || input.Advance <= 0) result.Errors.Add("Geometry and advance must be greater than zero.");
        if (input.Width > 0 && input.Height > 0)
        {
            try
            {
                TunnelSectionCatalog.Build(input);
            }
            catch (ArgumentException ex)
            {
                result.Errors.Add(ex.Message);
            }
        }
        if (input.HoleDiameter <= 0) result.Errors.Add("Blast hole diameter is required.");
        if (input.ExplosiveSnapshot.Density <= 0 || input.ExplosiveSnapshot.CartridgeDiameter <= 0) result.Errors.Add("Explosive density and cartridge diameter are required.");
        foreach (ExplosiveProduct retired in ProductStatus.Retired(input))
            result.Errors.Add($"The explosive \"{retired.ProductName}\" is retired / not for use. Choose another product; the design is not calculated with it.");
        if (input.RockMassQualityClass is < 1 or > 6 && input.UCS <= 0 && input.RMR <= 0 && input.QValue <= 0)
            result.Errors.Add("Select rock mass Class I-VI or enter at least one rock mass classification or strength value.");
        ValidateRockBasis(input, result);
        ValidateNumericInputs(input, result);
        return result;
    }

    /// <summary>ENG-28: the basis names the input that sets the charge demand, so that input must be present.</summary>
    private static void ValidateRockBasis(DesignInput input, ValidationResult result)
    {
        string basis = input.RockMassQualityBasis ?? "";
        if (!RockBasis.IsKnown(basis))
        {
            result.Errors.Add($"Rock input basis \"{basis}\" is not recognised; use Q, RMR, Direct (rock class) or Blastability.");
            return;
        }
        if (basis == RockBasis.Direct && input.RockMassQualityClass is < 1 or > 6)
            result.Errors.Add("Rock input basis is Direct (rock class), but no rock class I-VI is selected. Select a class or change the basis.");
        if (basis == RockBasis.Q && input.QValue <= 0)
            result.Errors.Add("Rock input basis is Q, but Q is not entered (Q must be greater than 0). Enter Q or change the basis.");
        if (basis == RockBasis.Rmr && input.RMR <= 0)
            result.Errors.Add("Rock input basis is RMR, but RMR is not entered (RMR must be greater than 0). Enter RMR or change the basis.");
    }

    private static readonly System.Reflection.PropertyInfo[] NumericInputProperties = NumericProperties(typeof(DesignInput));
    private static readonly System.Reflection.PropertyInfo[] NumericExplosiveProperties = NumericProperties(typeof(ExplosiveProduct));

    private static System.Reflection.PropertyInfo[] NumericProperties(Type type) =>
        type.GetProperties().Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0 && (p.PropertyType == typeof(double) || p.PropertyType == typeof(int))).ToArray();

    /// <summary>ENG-40: every numeric input must be a real number (NaN is allowed only where it means "not entered")
    /// and inside its hard limit from <see cref="InputLimits"/>. Retired, workflow, record-only and report-only
    /// inputs have no limit and are only checked for NaN and infinity.</summary>
    private static void ValidateNumericInputs(DesignInput input, ValidationResult result)
    {
        foreach (System.Reflection.PropertyInfo p in NumericInputProperties)
            CheckNumeric(p.Name, Convert.ToDouble(p.GetValue(input), CultureInfo.InvariantCulture), result);
        if (input.ExplosiveSnapshot is null) return;
        foreach (System.Reflection.PropertyInfo p in NumericExplosiveProperties)
            CheckNumeric(DesignInputGuide.ExplosivePrefix + p.Name, Convert.ToDouble(p.GetValue(input.ExplosiveSnapshot), CultureInfo.InvariantCulture), result);
    }

    private static void CheckNumeric(string key, double value, ValidationResult result)
    {
        InputGuideEntry? guide = DesignInputGuide.Find(key);
        InputLimit? limit = InputLimits.Find(key);
        bool ranged = limit is not null && guide is not null && guide.Use is not (InputUse.Retired or InputUse.Workflow or InputUse.RecordOnly);
        if (double.IsNaN(value) && limit is { AllowsNaN: true }) return;
        bool ok = double.IsFinite(value) && (!ranged || limit!.Contains(value));
        if (ok) return;
        string label = guide?.Label ?? key;
        string unit = string.IsNullOrEmpty(guide?.Unit) ? "" : " " + guide!.Unit;
        string rule = double.IsFinite(value) ? limit!.Rule : "a finite number" + (limit is { AllowsNaN: true } ? " or left blank" : "");
        result.Errors.Add($"{label} must be {rule} (entered {value.ToString("0.######", CultureInfo.InvariantCulture)}{unit}).");
    }

    public static CutRecommendationResult RecommendCut(DesignInput input) => CutSelector.Recommend(input, GeometryCalculator.Compute(input));

    public static BlastDesign Calculate(DesignInput input)
    {
        using InvariantCultureScope culture = InvariantCultureScope.Enter(); // INF-40
        // The application supports exactly two strict, fully traceable design methods:
        //   - NTNU prediction model for parallel-hole cuts (NtnuMethodEngine)
        //   - Holmberg/Olofsson/Langefors V-cut for wedge cuts (VCutMethodEngine)
        // All compute requests route through these two. The legacy heuristic generator below is
        // retained only for reference and is no longer reachable from this entry point.
        // Clone before any mutation (FABLE5 F10): the caller's input is never written to, so
        // repeated Calculate() calls on the same object are idempotent.
        DesignInput effective = CloneInput(input);
        DetonatorSeriesCatalog.Pin(effective); // DAT-6: the design carries the series times it was computed with
        // ENG-28: one honest resolution of the charge demand from the engineer's chosen basis; other logged
        // inputs are checked against it (warnings below) and never overwrite it.
        BlastabilityMapper.ChargeDemandResolution demand = BlastabilityMapper.ResolveChargeDemand(effective);
        effective.SprClass = demand.Spr;
        if (demand.RockClass is >= 1 and <= 6 && effective.RockMassQualityBasis != RockBasis.Blastability)
            effective.RockMassQualityClass = demand.RockClass;
        // ENG-35: structural orientation factors change the working copy (charge multipliers,
        // planned round) before the cut is chosen; contour spacing is applied in each engine.
        List<DesignTraceEntry> structuralTrace = StructuralCorrection.ApplyToWorkingInput(effective);
        CutMethod requestedProduction = BlastDesignMethodCatalog.NormalizeProductionCut(effective.CutMethod);
        CutMethod effectiveCut = requestedProduction == CutMethod.Auto
            ? CutSelector.Recommend(effective, GeometryCalculator.Compute(effective)).RecommendedMethod
            : requestedProduction;
        // ENG-33: write the resolved cut to the clone before dispatch, so the rules that read input.CutMethod
        // (V-cut review band, compact-heading factor) see the cut that is actually built, not "Auto".
        BlastDesign design;
        if (effectiveCut == CutMethod.Wedge || effective.BlastDesignMethod == BlastDesignMethod.LangeforsKihlstrom)
        {
            effective.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
            effective.CutMethod = CutMethod.Wedge;
            design = VCutMethodEngine.Calculate(effective);
        }
        else
        {
            effective.BlastDesignMethod = BlastDesignMethod.NTNU;
            effective.CutMethod = effectiveCut == CutMethod.SmallReliefParallel ? CutMethod.SmallReliefParallel : CutMethod.BurnParallel;
            design = NtnuMethodEngine.Calculate(effective);
        }
        design.MethodTrace.InsertRange(0, structuralTrace);
        design.MethodTrace.Insert(structuralTrace.Count, new("Charge demand basis", (int)demand.Spr, "-", demand.BasisText,
            "DoED Table 6-7 rock class ranges; NTNU 2A-05 blastability classes"));
        foreach (BlastabilityMapper.ChargeDemandDisagreement d in demand.Disagreements)
            design.Warnings.Add(new(d.IsRockTypeSuggestion ? "W136" : "W135",
                d.IsRockTypeSuggestion ? WarningSeverity.Info : WarningSeverity.Warning, d.Message, d.Recommendation));
        design.MethodTrace.Add(new("Cut method requested and used", 0, "-",
            $"requested {input.CutMethod}, used {design.CutMethodUsed}; routing: Wedge (or method Langefors/Kihlstrom) -> V-cut engine, otherwise parallel-cut (NTNU) engine (SmallReliefParallel keeps its same-size relief-hole cut)",
            "CutSelector score / BlastDesignMethodCatalog routing"));
        AddCatalogueTrace(design);
        return design;
    }

    /// <summary>Records which catalogue rig and rock entry the inputs came from, with their sources. Adds nothing when none was picked.</summary>
    private static void AddCatalogueTrace(BlastDesign design)
    {
        if (DrillRigCatalog.Find(design.Input.DrillRigId) is DrillRigEntry rig)
        {
            design.MethodTrace.Add(new("Drill rig (catalogue)", rig.MaxCoverageM2 ?? 0, "m2 coverage",
                $"{rig.DisplayName}: {rig.Summary()} {rig.Notes}", rig.Source));
        }
        if (RockCatalog.Find(design.Input.RockCatalogId) is RockCatalogEntry rock)
        {
            design.MethodTrace.Add(new("Rock properties (catalogue)", rock.UcsMpa ?? 0, "MPa UCS",
                $"{rock}: {rock.Summary()}. Lab values feed predictions only; pattern density follows the rock mass class", rock.Source));
        }
    }

    public static IReadOnlyList<CutStageSummary> SummarizeCutStages(BlastDesign design)
    {
        List<CutStageSummary> summaries = [];
        List<BlastHole> holes = design.Pattern.Holes;
        ProfilePoint cutCenter = CutCenterFromHoles(holes);
        List<BlastHole> empty = holes.Where(h => h.Group == HoleGroupType.Empty).ToList();
        if (empty.Count > 0)
        {
            summaries.Add(BuildCutStageSummary("Relief / empty holes", 0, 0, empty, cutCenter, "Uncharged relief holes for cut breakout."));
        }

        IEnumerable<IGrouping<string, BlastHole>> cutGroups = holes
            .Where(h => h.Group == HoleGroupType.Cut)
            .GroupBy(CutStageKey)
            .OrderBy(g => CutStageOrder(g.Key, g.Min(h => h.DelayNumber)));

        foreach (IGrouping<string, BlastHole> group in cutGroups)
        {
            int delay = group.Select(h => h.DelayNumber).DefaultIfEmpty(0).Min();
            string stage = CutStageDisplayName(group.Key, delay);
            string note = group.Select(h => CutStageNote(h.Remarks)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Cut-stage blast holes.";
            summaries.Add(BuildCutStageSummary(stage, CutStageOrder(group.Key, delay), delay, group.ToList(), cutCenter, note));
        }

        return summaries;
    }

    public static IReadOnlyList<PatternZoneSummary> SummarizePatternZones(BlastDesign design)
    {
        List<PatternZoneSummary> rows = [];
        TunnelSectionProfile section = TunnelSectionCatalog.Build(design.Input);
        List<BlastHole> cut = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        List<BlastHole> empty = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Empty).ToList();
        List<BlastHole> auxiliary = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Auxiliary).ToList();
        List<BlastHole> lifters = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).ToList();
        List<BlastHole> contours = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        List<BlastHole> crownContours = contours
            .Where(h => h.Remarks.Contains("crown", StringComparison.OrdinalIgnoreCase) || SpatialZone(section, h.X, h.Y) == "crown")
            .ToList();
        List<BlastHole> wallContours = contours.Except(crownContours).ToList();
        List<BlastHole> stoping = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping).ToList();
        ProfilePoint cutCenter = CutCenterFromHoles(design.Pattern.Holes);

        rows.Add(BuildPatternZoneSummary(design, "Cut design", "Charged cut holes", cut, cut.Count > 0 ? cut.Average(h => Distance(h, cutCenter)) : 0, AverageNearestSpacing(cut), CountDistinctRounded(cut.Select(h => (double)h.DelayNumber), 0.1), $"Method: {BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed)}"));
        rows.Add(BuildPatternZoneSummary(design, "Cut design", "Relief / empty holes", empty, 0, AverageNearestSpacing(empty), CountDistinctRounded(empty.Select(h => h.Y), 0.18), $"Empty-hole diameter {design.Input.EmptyHoleDiameter:F0} mm"));
        rows.Add(BuildPatternZoneSummary(design, "Cut design", "Auxiliary easers", auxiliary, AverageNearestSpacing(auxiliary), AverageAxisSpacing(auxiliary, byY: false), CountDistinctRounded(auxiliary.Select(h => (double)h.DelayNumber), 0.1), "Easer holes bridge the cut and production field."));
        rows.Add(BuildPatternZoneSummary(design, "Stoping", "Horizontal production rows", stoping, AverageAxisSpacing(stoping, byY: false), AverageAxisSpacing(stoping, byY: true), CountDistinctRounded(stoping.Select(h => h.Y), 0.35), "Main production holes grouped by approximate rows."));
        rows.Add(BuildPatternZoneSummary(design, "Stoping", "Vertical production columns", stoping, AverageNearestSpacing(stoping), AverageAxisSpacing(stoping, byY: false), CountDistinctRounded(stoping.Select(h => h.X), 0.35), "Column count is approximate because rows may be staggered."));
        rows.Add(BuildPatternZoneSummary(design, "Contour", "Crown / roof contour", crownContours, 0, AverageNearestSpacing(crownContours), CountDistinctRounded(crownContours.Select(h => h.Y), 0.25), "Perimeter-control holes for the crown/roof."));
        rows.Add(BuildPatternZoneSummary(design, "Contour", "Wall contour", wallContours, 0, AverageNearestSpacing(wallContours), CountDistinctRounded(wallContours.Select(h => h.X), 0.25), "Perimeter-control holes for the sidewalls."));
        rows.Add(BuildPatternZoneSummary(design, "Lifters", "Invert / bottom row", lifters, 0, AverageNearestSpacing(lifters), CountDistinctRounded(lifters.Select(h => h.Y), 0.25), "Bottom row for invert breakage and floor cleanup."));

        return rows.Where(r => r.HoleCount > 0 || r.Zone == "Cut design").ToList();
    }

    private static PatternZoneSummary BuildPatternZoneSummary(BlastDesign design, string zone, string subsection, IReadOnlyList<BlastHole> holes, double burden, double spacing, int rowOrDelayCount, string notes)
    {
        // ENG-23: the zone's own product (main explosive when no plan entry exists).
        BlastHole? firstCharged = holes.FirstOrDefault(h => !h.IsEmpty);
        ExplosiveProduct zoneProduct = firstCharged == null
            ? design.Input.ExplosiveSnapshot
            : design.Input.ProductFor(ZoneChargingPlanExtensions.ZoneOf(firstCharged));
        double cartridgeMass = zoneProduct.CartridgeMass > 0
            ? zoneProduct.CartridgeMass
            : LinearChargeKgPerM(zoneProduct) * zoneProduct.CartridgeLength / 1000.0;
        double averageCharge = holes.Count > 0 ? holes.Average(h => h.ChargeKg) : 0;
        double averageCartridges = averageCharge > 0 && cartridgeMass > 0 ? averageCharge / cartridgeMass : 0;
        return new PatternZoneSummary(
            zone,
            subsection,
            holes.Count,
            Math.Round(burden, 3),
            Math.Round(spacing, 3),
            Math.Max(0, rowOrDelayCount),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.Length) : 0, 3),
            Math.Round(averageCharge, 3),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.BottomChargeKg) : 0, 3),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.ColumnChargeKg) : 0, 3),
            Math.Round(holes.Sum(h => h.ChargeKg), 3),
            Math.Round(averageCartridges, 2),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.Diameter) : 0, 1),
            notes);
    }

    private static CutStageSummary BuildCutStageSummary(string stageName, int order, int delayNumber, IReadOnlyList<BlastHole> holes, ProfilePoint cutCenter, string notes)
    {
        double side = MaxSpan(holes);
        double spacing = AverageNearestSpacing(holes);
        double burden = holes.Count > 0 && holes.Any(h => h.Group != HoleGroupType.Empty)
            ? holes.Average(h => Math.Sqrt(Math.Pow(h.X - cutCenter.X, 2) + Math.Pow(h.Y - cutCenter.Y, 2)))
            : 0;

        return new CutStageSummary(
            stageName,
            order,
            delayNumber,
            holes.Count,
            Math.Round(side, 3),
            Math.Round(burden, 3),
            Math.Round(spacing, 3),
            Math.Round(holes.Sum(h => h.ChargeKg), 3),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.ChargeKg) : 0, 3),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.Length) : 0, 3),
            Math.Round(holes.Count > 0 ? holes.Average(h => h.Diameter) : 0, 1),
            notes);
    }

    private static string CutStageKey(BlastHole hole)
    {
        if (hole.Remarks.StartsWith("NTNU incremental cut stage ", StringComparison.OrdinalIgnoreCase))
            return "ntnu_" + hole.Remarks["NTNU incremental cut stage ".Length..].Split(' ', '(')[0];
        if (hole.Remarks.Contains("first square", StringComparison.OrdinalIgnoreCase) ||
            hole.Remarks.Contains("first quadrangle", StringComparison.OrdinalIgnoreCase)) return "burn_1";
        if (hole.Remarks.Contains("second square", StringComparison.OrdinalIgnoreCase) ||
            hole.Remarks.Contains("second quadrangle", StringComparison.OrdinalIgnoreCase)) return "burn_2";
        if (hole.Remarks.Contains("third square", StringComparison.OrdinalIgnoreCase) ||
            hole.Remarks.Contains("third quadrangle", StringComparison.OrdinalIgnoreCase)) return "burn_3";
        if (hole.Remarks.Contains("fourth square", StringComparison.OrdinalIgnoreCase) ||
            hole.Remarks.Contains("fourth quadrangle", StringComparison.OrdinalIgnoreCase)) return "burn_4";
        if (hole.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase)) return $"wedge_{hole.DelayNumber}";
        if (hole.Remarks.Contains("pyramid", StringComparison.OrdinalIgnoreCase)) return $"pyramid_{hole.DelayNumber}";
        return $"cut_{hole.DelayNumber}";
    }

    private static int CutStageOrder(string key, int delayNumber) => key switch
    {
        _ when key.StartsWith("ntnu_", StringComparison.OrdinalIgnoreCase) && int.TryParse(key.AsSpan(5), out int ntnuStage) => ntnuStage,
        "burn_1" => 1,
        "burn_2" => 2,
        "burn_3" => 3,
        "burn_4" => 4,
        _ when key.StartsWith("wedge_", StringComparison.OrdinalIgnoreCase) => 10 + delayNumber,
        _ when key.StartsWith("pyramid_", StringComparison.OrdinalIgnoreCase) => 20 + delayNumber,
        _ => 30 + delayNumber
    };

    private static string CutStageDisplayName(string key, int delayNumber) => key switch
    {
        _ when key.StartsWith("ntnu_", StringComparison.OrdinalIgnoreCase) => $"NTNU cut stage {key[5..]}",
        "burn_1" => "Burn cut first square",
        "burn_2" => "Burn cut second square",
        "burn_3" => "Burn cut third square",
        "burn_4" => "Burn cut fourth square",
        _ when key.StartsWith("wedge_", StringComparison.OrdinalIgnoreCase) => $"Wedge / V-cut stage D{delayNumber}",
        _ when key.StartsWith("pyramid_", StringComparison.OrdinalIgnoreCase) => $"Pyramid / diamond cut stage D{delayNumber}",
        _ => $"Cut stage D{delayNumber}"
    };

    private static string CutStageNote(string remarks)
    {
        if (string.IsNullOrWhiteSpace(remarks)) return "";
        int semicolon = remarks.IndexOf(';', StringComparison.Ordinal);
        return semicolon >= 0 ? remarks[..semicolon] : remarks;
    }

    private static double MaxSpan(IReadOnlyList<BlastHole> holes)
    {
        if (holes.Count < 2) return 0;
        return Math.Max(holes.Max(h => h.X) - holes.Min(h => h.X), holes.Max(h => h.Y) - holes.Min(h => h.Y));
    }

    private static double AverageNearestSpacing(IReadOnlyList<BlastHole> holes)
    {
        if (holes.Count < 2) return 0;
        List<double> nearest = [];
        for (int i = 0; i < holes.Count; i++)
        {
            double min = double.MaxValue;
            for (int j = 0; j < holes.Count; j++)
            {
                if (i == j) continue;
                double distance = Math.Sqrt(Math.Pow(holes[i].X - holes[j].X, 2) + Math.Pow(holes[i].Y - holes[j].Y, 2));
                if (distance < min) min = distance;
            }
            if (min < double.MaxValue) nearest.Add(min);
        }
        return nearest.Count == 0 ? 0 : nearest.Average();
    }

    private static double AverageAxisSpacing(IReadOnlyList<BlastHole> holes, bool byY)
    {
        List<double> values = holes.Select(h => byY ? h.Y : h.X).OrderBy(v => v).ToList();
        if (values.Count < 2) return 0;
        List<double> deltas = [];
        for (int i = 1; i < values.Count; i++)
        {
            double delta = Math.Abs(values[i] - values[i - 1]);
            if (delta > 0.05) deltas.Add(delta);
        }
        return deltas.Count == 0 ? 0 : deltas.Average();
    }

    private static int CountDistinctRounded(IEnumerable<double> values, double tolerance)
    {
        List<double> distinct = [];
        foreach (double value in values.OrderBy(v => v))
        {
            if (distinct.Count == 0 || Math.Abs(value - distinct[^1]) > tolerance) distinct.Add(value);
        }
        return distinct.Count;
    }

    private static double Distance(BlastHole hole, ProfilePoint point) =>
        Math.Sqrt(Math.Pow(hole.X - point.X, 2) + Math.Pow(hole.Y - point.Y, 2));

    private static string SpatialZone(TunnelSectionProfile section, double x, double y)
    {
        (double _, double minY, double _, double maxY) = Bounds(section);
        double ratio = (y - minY) / Math.Max(0.1, maxY - minY);
        if (ratio <= 0.18) return "invert";
        if (ratio >= 0.68) return "crown";
        return "wall";
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) Bounds(TunnelSectionProfile section)
    {
        if (section.SampledBoundary.Count == 0)
        {
            return (-section.Width / 2.0, -section.Height / 2.0, section.Width / 2.0, section.Height / 2.0);
        }
        IEnumerable<ProfilePoint> points = section.SampledBoundary;
        return (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }

    public static void AssignChargeCombinationIds(IEnumerable<BlastHole> holes)
    {
        Dictionary<string, string> ids = new(StringComparer.OrdinalIgnoreCase);
        int next = 0;
        foreach (BlastHole hole in holes.OrderBy(h => h.Group).ThenBy(h => h.BottomChargeKg).ThenBy(h => h.ColumnChargeKg).ThenBy(h => h.BottomChargeLength).ThenBy(h => h.ColumnChargeLength))
        {
            if (hole.IsEmpty || hole.ChargeKg <= 0)
            {
                hole.ChargeCombinationId = "";
                continue;
            }

            string key = ChargeCombinationKey(hole);
            if (!ids.TryGetValue(key, out string? id))
            {
                id = ChargeCombinationLabel(next++);
                ids[key] = id;
            }

            hole.ChargeCombinationId = id;
        }
    }

    private static string ChargeCombinationKey(BlastHole hole) =>
        string.Join("|", [
            Math.Round(hole.BottomChargeKg, 2).ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            Math.Round(hole.ColumnChargeKg, 2).ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            Math.Round(hole.BottomChargeLength, 2).ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            Math.Round(hole.ColumnChargeLength, 2).ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            Math.Round(hole.BottomCartridgeCount, 1).ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
            Math.Round(hole.ColumnCartridgeCount, 1).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
        ]);

    private static string ChargeCombinationLabel(int index)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        if (index < alphabet.Length) return alphabet[index].ToString();
        return alphabet[index % alphabet.Length] + ((index / alphabet.Length) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static double LinearChargeKgPerM(ExplosiveProduct product)
    {
        double d = product.CartridgeDiameter / 1000.0;
        return product.Density * Math.PI * d * d / 4.0;
    }

    private static ProfilePoint CutCenterFromHoles(IEnumerable<BlastHole> holes)
    {
        List<BlastHole> relief = holes.Where(h => h.Group == HoleGroupType.Empty).ToList();
        if (relief.Count > 0) return new ProfilePoint(relief.Average(h => h.X), relief.Average(h => h.Y));
        List<BlastHole> cut = holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        return cut.Count > 0 ? new ProfilePoint(cut.Average(h => h.X), cut.Average(h => h.Y)) : new ProfilePoint(0, 0);
    }

    public static double MaxChargePerDelay(IEnumerable<BlastHole> holes) =>
        holes.Where(h => h.ChargeKg > 0)
            .GroupBy(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber)
            .Select(g => g.Sum(h => h.ChargeKg))
            .DefaultIfEmpty(0)
            .Max();

    public static double EstimatePpv(DesignInput input, double chargePerDelayKg)
    {
        if (chargePerDelayKg <= 0 || input.VibrationDistance <= 0 || input.PpvSiteConstantK <= 0 || input.PpvAttenuationAlpha <= 0) return 0;
        double scaledDistance = input.VibrationDistance / Math.Sqrt(chargePerDelayKg);
        return Math.Round(input.PpvSiteConstantK * Math.Pow(scaledDistance, -input.PpvAttenuationAlpha), 2);
    }

    public static double MaxChargePerDelayForPpvLimit(DesignInput input)
    {
        if (input.PpvLimit <= 0 || input.VibrationDistance <= 0 || input.PpvSiteConstantK <= 0 || input.PpvAttenuationAlpha <= 0) return 0;
        double ratio = input.PpvLimit / input.PpvSiteConstantK;
        if (ratio <= 0) return 0;
        return Math.Round(input.VibrationDistance * input.VibrationDistance * Math.Pow(ratio, 2.0 / input.PpvAttenuationAlpha), 3);
    }
}

public sealed record CutStageSummary(
    string StageName,
    int StageOrder,
    int DelayNumber,
    int HoleCount,
    double SideLengthM,
    double BurdenM,
    double AverageSpacingM,
    double TotalChargeKg,
    double AverageChargeKg,
    double AverageLengthM,
    double AverageDiameterMm,
    string Notes);

public sealed record PatternZoneSummary(
    string Zone,
    string Subsection,
    int HoleCount,
    double BurdenM,
    double SpacingM,
    int RowOrDelayCount,
    double AverageLengthM,
    double AverageChargeKg,
    double AverageBottomChargeKg,
    double AverageColumnChargeKg,
    double TotalChargeKg,
    double AverageCartridgeCount,
    double AverageDiameterMm,
    string Notes);

public sealed record DesignMethodProfile(
    BlastDesignMethod Method,
    string ShortName,
    string Basis,
    double StopingSpacingFactor,
    double ContourSpacingFactor,
    double CutChargeFactor,
    double StopingChargeFactor,
    double ContourChargeFactor,
    double LifterChargeFactor)
{
    public static DesignMethodProfile For(BlastDesignMethod method) => method switch
    {
        BlastDesignMethod.NTNU => new(method, "NTNU", "NTNU/SINTEF tunnelling model style: systematic drill-and-blast planning with strong production and advance focus.", 0.95, 0.95, 1.03, 1.00, 0.95, 1.00),
        BlastDesignMethod.LangeforsKihlstrom => new(method, "Langefors", "Langefors and Kihlstrom burden/charge tradition with burden controlled by rock/explosive strength assumptions.", 1.00, 1.00, 1.00, 1.04, 1.00, 1.04),
        BlastDesignMethod.HolmbergPersson => new(method, "Holmberg", "Holmberg-Persson style controlled blasting emphasis with conservative perimeter charging.", 0.95, 0.85, 0.98, 0.96, 0.78, 0.98),
        BlastDesignMethod.Konya => new(method, "Konya", "Konya empirical burden approach adapted for underground face layout.", 1.05, 1.00, 1.00, 1.02, 1.00, 1.02),
        BlastDesignMethod.SwedishEmpirical => new(method, "Swedish", "Swedish empirical tunnel blasting practice with balanced burden, spacing, and smooth blasting controls.", 0.98, 0.92, 1.00, 0.98, 0.88, 1.00),
        BlastDesignMethod.DoEDNepal => new(method, "DoED Nepal", "Nepal hydropower documentation style: clear blast passport quantities, ED/NED support, and conservative field review.", 0.95, 0.90, 1.02, 1.00, 0.90, 1.02),
        BlastDesignMethod.ZareBrulandComparison => new(method, "Zare-Bruland", "Comparative NTNU/Holmberg/Langefors research style for checking alternate tunnel blast assumptions.", 1.00, 0.95, 1.00, 1.00, 0.92, 1.00),
        BlastDesignMethod.UserDefined => new(method, "User", "User-defined method placeholder. Current v1 applies neutral factors until project calibration constants are approved.", 1.00, 1.00, 1.00, 1.00, 1.00, 1.00),
        _ => new(BlastDesignMethod.NepalAdaptive, "NepalAdaptive", $"{Branding.ShortName} adaptive rule set for Nepal Himalayan hydropower tunnels, ready for local data-driven calibration.", 0.95, 0.90, 1.02, 1.00, 0.88, 1.03)
    };
}

public static class WarningsEngine
{
    // UI-21: codes raised by the method engines and check modules, which Analyse cannot raise.
    // DesignTotals.Recalculate carries these over from the last Compute. W121 is added by ENG-32, W139/W140 by ENG-16.
    private static readonly HashSet<string> NotRaisedByAnalyse = new(StringComparer.OrdinalIgnoreCase)
    {
        "W102", "W103", "W106", "W107", "W108", "W109", "W110", "W111", "W112",
        "W114", "W116", "W119", "W120", "W121",
        "W130", "W139", "W140"
    };

    /// <summary>True when the code comes from a method engine or check module, not from <see cref="Analyse"/>.</summary>
    public static bool IsRaisedByAnalyse(string code) => !NotRaisedByAnalyse.Contains(code);

    /// <summary>
    /// W123 rig mismatch (catalogue rig vs face, hole diameter, round length); W124 site delay stock too
    /// short (groups of different zones share a detonator number and fire together); W125 delay gaps
    /// below the DoED guidance on a site or named series; W126 same-zone groups combined to fit the
    /// stock. All four are silent with the default inputs.
    /// </summary>
    private static void AddCatalogueAndFiringWarnings(BlastDesign design, List<DesignWarning> warnings)
    {
        List<string> rigProblems = DrillRigCatalog.Mismatches(design.Input, design.FaceArea);
        if (rigProblems.Count > 0)
        {
            warnings.Add(new("W123", WarningSeverity.Warning,
                string.Join(" ", rigProblems),
                "Pick a rig that suits the face and holes, plan extra set-ups, or change the hole diameter or round length."));
        }

        double TraceValue(string item) => design.MethodTrace
            .Where(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.Value).DefaultIfEmpty(0).Last();
        double shortage = TraceValue(SiteDelayRetimer.ShortageTraceItem);
        if (shortage > 0)
        {
            warnings.Add(new("W124", WarningSeverity.Error,
                $"The site delay stock is {shortage:0} interval(s) short: some firing groups share a detonator number and fire together.",
                "Add delay numbers to the stock, or reduce the number of firing groups. Check the charge per delay of the shared numbers before use."));
        }
        double combined = TraceValue(SiteDelayRetimer.CombinedTraceItem);
        if (combined > 0)
        {
            warnings.Add(new("W126", WarningSeverity.Warning,
                $"{combined:0} pair(s) of neighbouring firing groups in the same zone were combined onto one detonator number to fit the site delay stock.",
                "Check the charge per delay of the combined numbers against the vibration limit, or add delay numbers to the stock."));
        }
        double shortGaps = TraceValue(SiteDelayRetimer.ShortCutGapTraceItem) + TraceValue(SiteDelayRetimer.ShortProductionGapTraceItem);
        if (shortGaps > 0)
        {
            warnings.Add(new("W125", WarningSeverity.Warning,
                $"{shortGaps:0} delay interval(s) are closer than the DoED guidance (cut at least 60 ms, later intervals 100 ms).",
                "Add delay numbers with longer times to the stock, or use a series with wider steps; check the firing table."));
        }
    }

    public static List<DesignWarning> Analyse(BlastDesign design)
    {
        using InvariantCultureScope culture = InvariantCultureScope.Enter(); // INF-40
        List<DesignWarning> warnings = [];
        DesignInput i = design.Input;
        // ENG-23: with a zone plan every product in use is checked; W001 fires if any product couples too
        // tightly, W118 is about the stoping/pattern basis so it uses the Stoping zone product.
        List<ExplosiveProduct> productsInUse = [.. i.ProductsInUse()];
        ExplosiveProduct stopeProduct = i.ProductFor(ChargeZone.Stoping);
        double coupling = stopeProduct.CartridgeDiameter / Math.Max(1, i.HoleDiameter);
        if (productsInUse.Any(p => p.CartridgeDiameter / Math.Max(1, i.HoleDiameter) > 0.92)) warnings.Add(new("W001", WarningSeverity.Warning, "Coupling ratio is very high.", "Use larger holes or smaller cartridges."));
        // ENG-15: NTNU 2A-05 fixes burden/spacing by blastability only (Zare & Bruland 2006 sec. 4.3)
        // and assumes well-coupled charging - Table 6.1 loads 36 mm cartridges in 48 mm holes (0.75).
        // Looser cartridges deliver less kg/m on the same pattern, so the round under-charges.
        if (design.CutMethodUsed == CutMethod.BurnParallel && stopeProduct.CartridgeDiameter > 0 && coupling < 0.75)
            // ENG-29: Info until the NTNU energy correction fE (ENG-16 option B) replaces it with a trace entry.
            warnings.Add(new("W118", WarningSeverity.Info,
                $"Cartridge coupling {coupling:0.00} is below the NTNU charging basis (0.75, 36 mm in 48 mm holes, 2A-05 Table 6.1).",
                "The NTNU pattern does not add holes for weaker charging, so the round will under-charge. Use larger cartridges or bulk emulsion/ANFO."));
        if (i.EmptyHoleDiameter < 75 && design.CutMethodUsed == CutMethod.BurnParallel) warnings.Add(new("W002", WarningSeverity.Warning, "Empty-hole diameter is small for burn cut.", "Consider wedge cut or drill larger empty holes."));
        if (i.Groundwater == GroundwaterCondition.Flowing && productsInUse.Any(p => p.WaterResistance is WaterResistance.Poor or WaterResistance.Fair)) warnings.Add(new("W003", WarningSeverity.Error, "Explosive may not suit flowing water.", "Use a wet-hole suitable product."));
        if (i.Advance > i.MaxPracticalDepth * 0.9) warnings.Add(new("W004", WarningSeverity.Warning, "Advance is close to practical drilling limit.", "Check drill reach and hole deviation."));
        if (i.DrillingAccuracyPercent > 5 && design.CutMethodUsed == CutMethod.BurnParallel && i.Advance > 2.5) warnings.Add(new("W005", WarningSeverity.Warning, "High deviation risk for long burn cut.", "Reduce advance or use an inclined cut."));
        double faceWidth = Math.Max(0.1, i.Width);
        if (design.CutMethodUsed == CutMethod.Wedge && !VCutMethodEngine.UsedFieldStyle(design) && i.Advance > faceWidth * 0.50) warnings.Add(new("W017", WarningSeverity.Warning, "Planned advance is high for wedge/V-cut geometry.", "V-cut pull is commonly limited to about half the heading width. Reduce advance or use a parallel-hole cut."));
        if (design.CutMethodUsed == CutMethod.Wedge)
        {
            double? builtApexDeg = design.MethodTrace
                .Where(t => t.Item.Equals(VCutMethodEngine.ApexTraceItemName, StringComparison.OrdinalIgnoreCase))
                .Select(t => (double?)t.Value)
                .FirstOrDefault();
            (double apexMin, double apexMax) = VCutMethodEngine.ApexRangeDeg(design);
            if (builtApexDeg is double apex && (apex < apexMin - 1e-6 || apex > apexMax + 1e-6))
            {
                warnings.Add(new("W018", WarningSeverity.Warning,
                    $"Wedge/V-cut apex angle is {apex:0.#} deg, outside the {apexMin:0}-{apexMax:0} deg range.",
                    "Increase collar spread, reduce advance, or use a baby/double V arrangement after engineering review."));
            }
        }
        AddCatalogueAndFiringWarnings(design, warnings);
        // ENG-29: W006 repeats the engineer's own flag, so it is an Info reminder, not a finding.
        if (i.SqueezingRisk) warnings.Add(new("W006", WarningSeverity.Info, "Squeezing ground risk is flagged.", "Use shorter rounds and support quickly."));
        double peakDelay = design.MaxChargePerDelayActual > 0 ? design.MaxChargePerDelayActual : DesignEngine.MaxChargePerDelay(design.Pattern.Holes);
        double ppvAllowableCharge = DesignEngine.MaxChargePerDelayForPpvLimit(i);
        TracePpvAllowableCharge(design, ppvAllowableCharge);
        if (peakDelay > i.MaxChargePerDelay) warnings.Add(new("W007", WarningSeverity.Warning, "Charge per delay exceeds entered limit.", "Split the delay group."));
        // DAT-9 / plan 7.2: datasheet verified and supplier confirmed products carry no warning; user defined and template ones name the product.
        if (productsInUse.Any(p => ProductStatus.NeedsWarning(p.VerificationStatus)))
            warnings.Add(new("W008", WarningSeverity.Info,
                "Explosive data is not datasheet verified: " + string.Join("; ", productsInUse.Where(p => ProductStatus.NeedsWarning(p.VerificationStatus)).Select(ProductStatus.NameWithStatus)) + ".",
                "Verify supplier datasheet before approval."));
        if (design.TotalHoles < 6) warnings.Add(new("W009", WarningSeverity.Warning, "Pattern has very few holes.", "Check geometry inputs."));
        if (design.SpecificCharge > 3.5) warnings.Add(new("W010", WarningSeverity.Warning, "Specific charge is unusually high.", "Verify charge inputs."));
        // W117 added 2026-08-22 (AUDIT_2026-08-22_OPUS_FRESH_REVIEW.md finding N1): AGENTS.md's
        // domain invariant says specific charge is typically 0.8-2.5 kg/m3 and to warn outside
        // this - only the high side (W010, >3.5) was ever implemented. An undercharged round can
        // leave sockets/bootlegs with unexploded material in the next face - this is the
        // safety-adjacent gap, not a style nit. Threshold matches the invariant's own stated
        // lower bound; do not raise it to silence a specific design without fixing the design.
        if (design.SpecificCharge < 0.8) warnings.Add(new("W117", WarningSeverity.Warning, "Specific charge is unusually low - risk of an undercharged, unpulled round.", "Verify charge/burden inputs; sockets or bootlegs with unexploded material can result if this design is used as-is."));
        // W104 retired (FABLE5 F2): the separate DoED-only +/-30% check is unified into W106,
        // which now reviews both the DoED Table 6-9 band and the NTNU envelope band from the
        // single target hierarchy computed in SpecificChargeTargetCalculator. Do not reuse W104.
        warnings.AddRange(AnalyseGeologyClassConsistency(design));
        AddDoedHardRockLowSpecificChargeWarning(design, warnings);
        if (i.IsFoliated) warnings.Add(new("W011", WarningSeverity.Info, "Foliated rock may affect contour quality.", "Use decoupled contour charges and monitor overbreak."));
        if (i.DetonatorSystem == DetonatorSystem.Electric && i.Groundwater == GroundwaterCondition.Flowing) warnings.Add(new("W012", WarningSeverity.Warning, "Electric detonators in wet conditions require special checks.", "Review initiation safety."));
        if (design.PpvLimit > 0 && design.PpvEstimate > design.PpvLimit)
        {
            string recommendation = ppvAllowableCharge > 0
                ? $"Reduce charge per delay below about {ppvAllowableCharge:0.##} kg, increase delay separation, or review site vibration constants."
                : "Reduce charge per delay, increase delay separation, or review site vibration constants.";
            warnings.Add(new(
                "W013",
                WarningSeverity.Warning,
                $"Estimated PPV exceeds entered limit ({design.PpvEstimate:0.##} vs {design.PpvLimit:0.##} mm/s).",
                recommendation));
        }
        // ENG-29: say so when the vibration check cannot run, instead of passing it silently.
        if (i.PpvLimit > 0 && (i.VibrationDistance <= 0 || i.PpvSiteConstantK <= 0 || i.PpvAttenuationAlpha <= 0))
        {
            warnings.Add(new("W142", WarningSeverity.Warning,
                "The vibration (PPV) check could not be evaluated because the distance to the structure, site constant K or attenuation exponent is missing.",
                "Enter the distance to the nearest structure and the site PPV constants, or set the PPV limit to 0 if no structure needs protection."));
        }
        if (!BlastDesignMethodCatalog.SupportsCut(i.BlastDesignMethod, design.CutMethodUsed))
        {
            string method = BlastDesignMethodCatalog.Get(i.BlastDesignMethod).DisplayName;
            string cut = BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed);
            warnings.Add(new("W014", WarningSeverity.Warning, $"Selected blast design method does not support {cut}.", $"{method} supports: {BlastDesignMethodCatalog.SupportedCutsText(i.BlastDesignMethod)}. Change the cut, select Auto, or use Nepal adaptive/user-defined method after engineering review."));
        }
        CutMethod requestedCut = BlastDesignMethodCatalog.NormalizeProductionCut(i.CutMethod);
        if (requestedCut != CutMethod.Auto && requestedCut != design.CutMethodUsed)
        {
            string method = BlastDesignMethodCatalog.Get(i.BlastDesignMethod).DisplayName;
            warnings.Add(new(
                "W019",
                WarningSeverity.Warning,
                $"Requested {BlastDesignMethodCatalog.DisplayCut(requestedCut)} was changed to {BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed)}.",
                $"{method} supports: {BlastDesignMethodCatalog.SupportedCutsText(i.BlastDesignMethod)}. Review Project Settings > Design Methods or choose Auto recommend."));
        }
        warnings.AddRange(AnalysePatternQuality(design));
        warnings.AddRange(AnalysePatternGeometry(design));
        warnings.AddRange(design.GeologyBasis.Warnings);
        warnings.AddRange(design.DrillingLengthLimit.Warnings);
        warnings.AddRange(design.LookoutAngleResult.Warnings);
        StructuralBlastAdjustment adjustment = design.GeologyBasis.StructuralAdjustment;
        foreach (DiscontinuitySet set in design.GeologyBasis.DiscontinuitySets)
        {
            StructuralOrientationResult orientation = set.OrientationResult;
            if (orientation.OrientationClass == "very unfavourable")
            {
                warnings.Add(new("W042", WarningSeverity.Warning, "Steep foliation/joints are parallel to the tunnel axis (RMR89 very unfavourable, -12).", "Poor pull risk; reduce round length or improve cut relief."));
            }
            if (orientation.OrientationClass == "unfavourable")
            {
                warnings.Add(new("W043", WarningSeverity.Warning, "Joints strike across the drive and dip against the advance (RMR89 unfavourable, -10).", "Review burden at the face and overbreak risk; engineering judgement and field mapping."));
            }
            if (!string.IsNullOrWhiteSpace(orientation.VulnerableSide) && orientation.VulnerableSide != "none")
            {
                warnings.Add(new("W044", WarningSeverity.Warning, $"Structure dips toward {orientation.VulnerableSide}.", "Asymmetric overbreak risk; use side-specific contour adjustment and field mapping."));
            }
        }
        if (adjustment.RoundLengthFactor <= 0.9 + 1e-9 && design.CutMethodUsed == CutMethod.BurnParallel)
        {
            warnings.Add(new("W049", WarningSeverity.Warning, "Selected blast method is not recommended for the structural condition.", "Review cut choice; steep parallel structures may need reduced advance or improved relief."));
        }
        return warnings;
    }

    private static void TracePpvAllowableCharge(BlastDesign design, double allowableChargeKg)
    {
        if (allowableChargeKg <= 0) return;
        if (design.MethodTrace.Any(t => t.Item.Equals("PPV allowable charge per delay", StringComparison.OrdinalIgnoreCase))) return;
        DesignInput input = design.Input;
        design.MethodTrace.Add(new(
            "PPV allowable charge per delay",
            allowableChargeKg,
            "kg",
            $"Q_allow = D^2*(PPV_limit/K)^(2/alpha); D={input.VibrationDistance:0.###} m, K={input.PpvSiteConstantK:0.###}, alpha={input.PpvAttenuationAlpha:0.###}",
            "OSMRE BIVDEP 2.0 documentation: square-root scaled distance SD2 = distance / sqrt(charge weight per delay); site PPV law"));
    }

    /// <summary>
    /// ENG-15 Option A (warning only - no charge changes): Class I/II DoED Nepal rock
    /// (RockMassQualityClass 1-2). ENG-25/OD-8: advisory cites DoED Table 6-9 only (the withdrawn
    /// field-practice basis is removed). If the achieved specific charge is more than 25% below the Table 6-9 value for this rock
    /// class and face area, flag it for review - this never adjusts the charge/pattern itself.
    /// </summary>
    private static void AddDoedHardRockLowSpecificChargeWarning(BlastDesign design, List<DesignWarning> warnings)
    {
        DesignInput input = design.Input;
        int rockClass = BlastabilityMapper.ResolveRockClass(input);
        if (rockClass is not (1 or 2)) return;
        if (design.SpecificCharge <= 0 || design.FaceArea <= 0) return;

        double doed = DoedPowderFactorCatalog.EstimateByRockClass(design.FaceArea, input.SprClass, rockClass);
        if (doed <= 0) return;
        if (design.SpecificCharge >= 0.75 * doed) return;

        string classLabel = rockClass == 1 ? "I" : "II";
        design.MethodTrace.Add(new(
            "DoED hard-rock low specific-charge review (Class I/II)",
            Math.Round(design.SpecificCharge, 3), "kg/m3",
            $"Achieved specific charge {design.SpecificCharge:0.###} kg/m3 vs DoED Table 6-9 Class {classLabel} value {doed:0.###} kg/m3 at {design.FaceArea:0.#} m2 - more than 25% below",
            DoedPowderFactorCatalog.Citation)); // ENG-25/OD-8: DoED Table 6-9 only

        warnings.Add(new(
            "W115",
            // Owner 2026-12-07: DoED values are a secondary citation and not cross-referenced to NTNU, so a
            // DoED-only comparison is an advisory (Info), never a Warning on its own.
            WarningSeverity.Info,
            $"Specific charge {design.SpecificCharge:F2} kg/m3 is well below DoED Nepal Table 6-9 for Class {classLabel} rock at {design.FaceArea:F0} m2 ({doed:F2} kg/m3).",
            "DoED Table 6-9 is a quantity-estimation guideline (secondary citation, engineering approximation); check the design against the NTNU specific-charge target (W106) before changing the pattern."));
    }

    private static IEnumerable<DesignWarning> AnalyseGeologyClassConsistency(BlastDesign design)
    {
        DesignInput input = design.Input;
        if (input.QValue <= 0 || input.RMR <= 0) yield break;

        int qClass = BlastabilityMapper.RockClassFromQ(input.QValue);
        int rmrClass = BlastabilityMapper.RockClassFromRmr(input.RMR);
        int difference = Math.Abs(qClass - rmrClass);
        if (difference < 2) yield break;

        design.MethodTrace.Add(new("DoED Q/RMR rock-class consistency", difference, "class steps",
            $"Q={input.QValue:0.###} maps to class {qClass}; RMR={input.RMR:0.#} maps to class {rmrClass}",
            "DoED Table 6-7 rock class ranges; Barton Q-system; Bieniawski RMR"));
        yield return new DesignWarning(
            "W113",
            WarningSeverity.Warning,
            $"Q and RMR imply different DoED rock classes (Q class {qClass}, RMR class {rmrClass}).",
            "Review face mapping and classification inputs. The DoED powder-factor cross-check uses Q when available, so inconsistent Q/RMR can change the warning basis.");
    }

    private static IEnumerable<DesignWarning> AnalysePatternQuality(BlastDesign design)
    {
        List<DesignWarning> warnings = [];
        TunnelSectionProfile section;
        try
        {
            section = TunnelSectionCatalog.Build(design.Input);
        }
        catch (ArgumentException)
        {
            return warnings;
        }

        double minChargedSpacing = Math.Clamp(8.0 * design.Input.HoleDiameter / 1000.0, 0.24, 0.42);
        double minEmptySpacing = Math.Clamp(design.Input.EmptyHoleDiameter / 1000.0 * 0.85, 0.07, 0.20);
        List<BlastHole> holes = design.Pattern.Holes;
        // ENG-29: W087 is retired - it duplicated W072 (collar outside the section), which also names the holes.

        int lowBoundaryClearance = holes
            .Where(h => h.Group is not HoleGroupType.Contour and not HoleGroupType.Lifter)
            .Count(h => TunnelSectionCatalog.SignedDistanceToBoundary(section, h.X, h.Y) < Math.Max(0.08, design.Input.HoleDiameter / 1000.0 * 2.0));
        if (lowBoundaryClearance > 0)
        {
            warnings.Add(new("W088", WarningSeverity.Warning, $"{lowBoundaryClearance} internal hole(s) are close to the excavation boundary.", "Check burden to contour and increase boundary clearance if needed."));
        }

        // Cut<->Cut pairs are checked against a physically-derived drillability floor (one hole
        // diameter plus twice the stated collaring error), not the wider production-zone
        // spacing: a dense four-section burn cut is deliberately the tightest zone on the face.
        double cutClusterFloor = design.Input.HoleDiameter / 1000.0 + 2 * design.Input.CollaringErrorM;
        int closePairs = CountClosePairs(holes.Where(h => !h.IsEmpty).ToList(),
            (a, b) => a.Group == HoleGroupType.Cut && b.Group == HoleGroupType.Cut ? cutClusterFloor : minChargedSpacing,
            IsIntentionalClosePair);
        if (closePairs > 0)
        {
            warnings.Add(new("W089", WarningSeverity.Warning, $"{closePairs} charged-hole pair(s) are closer than the minimum practical collar spacing.", $"Minimum checked spacing is {minChargedSpacing:F2} m for production holes, {cutClusterFloor:F3} m within the cut cluster (drillability floor: hole diameter + 2x collaring error). Review cut/easer/stoping overlap."));
        }

        int closeEmptyPairs = CountClosePairs(holes.Where(h => h.IsEmpty).ToList(), (_, _) => minEmptySpacing, (_, _) => false);
        if (closeEmptyPairs > 0)
        {
            warnings.Add(new("W090", WarningSeverity.Info, $"{closeEmptyPairs} relief-hole pair(s) are closely spaced.", $"This may be intentional for parallel-hole cut relief; checked threshold is {minEmptySpacing:F2} m."));
        }

        int duplicateDelays = holes
            .Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .GroupBy(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber)
            .Count(g => g.Select(h => h.Group).Distinct().Count() > 3 && g.Sum(h => h.ChargeKg) > design.Input.MaxChargePerDelay * 0.85);
        if (duplicateDelays > 0)
        {
            warnings.Add(new("W091", WarningSeverity.Info, "Some delay groups combine many zones near the charge-per-delay limit.", "Consider splitting the delay group if vibration control is critical."));
        }

        return warnings;
    }

    private static int CountClosePairs(IReadOnlyList<BlastHole> holes, Func<BlastHole, BlastHole, double> thresholdFor, Func<BlastHole, BlastHole, bool> ignorePair)
    {
        int count = 0;
        for (int i = 0; i < holes.Count; i++)
        {
            for (int j = i + 1; j < holes.Count; j++)
            {
                if (ignorePair(holes[i], holes[j])) continue;
                double dx = holes[i].X - holes[j].X;
                double dy = holes[i].Y - holes[j].Y;
                if (Math.Sqrt(dx * dx + dy * dy) < thresholdFor(holes[i], holes[j]))
                {
                    count++;
                }
            }
        }

        return count;
    }

    // S9 (c) fix (2026-08-23): Cut<->Cut used to be exempted wholesale, which meant W089 could
    // never fire on undrillable cut-quadrangle collisions. Only Cut<->Empty (relief) pairs are
    // deliberately close by design; Cut<->Cut is checked against cutClusterFloor above instead.
    private static bool IsIntentionalClosePair(BlastHole a, BlastHole b) =>
        (a.Group == HoleGroupType.Cut && b.IsEmpty) || (b.Group == HoleGroupType.Cut && a.IsEmpty);

    private static IEnumerable<DesignWarning> AnalysePatternGeometry(BlastDesign design)
    {
        List<DesignWarning> warnings = [];
        TunnelSectionProfile section;
        try
        {
            section = TunnelSectionCatalog.Build(design.Input);
        }
        catch (ArgumentException ex)
        {
            warnings.Add(new("W070", WarningSeverity.Error, "Tunnel section geometry could not be rebuilt for pattern checks.", ex.Message));
            return warnings;
        }

        List<BlastHole> holes = design.Pattern.Holes;
        if (holes.Count == 0)
        {
            warnings.Add(new("W071", WarningSeverity.Error, "No drillholes were generated.", "Check geometry, cut selection, drilling diameter, and explosive inputs."));
            return warnings;
        }

        List<BlastHole> outside = holes
            .Where(h => !TunnelSectionCatalog.Contains(section, h.X, h.Y))
            .ToList();
        if (outside.Count > 0)
        {
            string sample = string.Join(", ", outside.Take(5).Select(h => string.IsNullOrWhiteSpace(h.HoleId) ? h.Group.ToString() : h.HoleId));
            warnings.Add(new("W072", WarningSeverity.Error, $"{outside.Count} drillhole collar(s) are outside the tunnel boundary.", $"Review generated pattern around the section boundary. First affected holes: {sample}."));
        }

        // ENG-29: W073 is retired - it duplicated W089 (charged collars too close), which uses the
        // drillability floor inside the cut cluster and states the thresholds.

        List<BlastHole> contour = holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        List<BlastHole> lifters = holes.Where(h => h.Group == HoleGroupType.Lifter).ToList();
        if (contour.Count == 0)
        {
            warnings.Add(new("W074", WarningSeverity.Warning, "No contour holes were generated.", "Review section geometry and contour spacing because perimeter control will be missing."));
        }
        else
        {
            int crown = contour.Count(h => h.Remarks.Contains("crown", StringComparison.OrdinalIgnoreCase) || Zone(section, h.X, h.Y) == "crown");
            int wall = contour.Count(h => h.Remarks.Contains("wall", StringComparison.OrdinalIgnoreCase) || Zone(section, h.X, h.Y) == "wall");
            if (crown == 0) warnings.Add(new("W075", WarningSeverity.Warning, "No crown contour holes were generated.", "Review crown classification and contour spacing before issuing the blast drawing."));
            if (wall == 0) warnings.Add(new("W076", WarningSeverity.Warning, "No wall contour holes were generated.", "Review wall classification and contour spacing before issuing the blast drawing."));

            double expectedMinimum = Math.Max(4, section.Perimeter / Math.Max(0.75, 15 * design.Input.HoleDiameter / 1000.0) * 0.35);
            if (contour.Count < expectedMinimum)
            {
                warnings.Add(new("W077", WarningSeverity.Info, "Contour hole count is low for the generated perimeter.", "Review contour spacing and whether wall/crown perimeter control is sufficient."));
            }
        }

        if (!IsShaft(design.Input.GeometryType) && lifters.Count == 0)
        {
            warnings.Add(new("W078", WarningSeverity.Warning, "No lifter holes were generated for the tunnel invert.", "Review invert shape, lifter spacing, and the selected section geometry."));
        }

        // ENG-29: a shaft has no invert (W078 already skips shafts), so W079 does not apply there either.
        List<BlastHole> liftersOutsideInvert = IsShaft(design.Input.GeometryType) ? [] : lifters.Where(h => Zone(section, h.X, h.Y) != "invert").ToList();
        if (liftersOutsideInvert.Count > 0)
        {
            warnings.Add(new("W079", WarningSeverity.Warning, "Some lifter holes are not close to the invert zone.", "Review lifter placement relative to the local section coordinates and invert shape."));
        }

        int maxCutDelay = holes.Where(h => h.Group == HoleGroupType.Cut).Select(h => h.DelayNumber).DefaultIfEmpty(0).Max();
        int minStopingDelay = holes.Where(h => h.Group == HoleGroupType.Stoping).Select(h => h.DelayNumber).DefaultIfEmpty(int.MaxValue).Min();
        int minContourDelay = contour.Select(h => h.DelayNumber).DefaultIfEmpty(int.MaxValue).Min();
        int minLifterDelay = lifters.Select(h => h.DelayNumber).DefaultIfEmpty(int.MaxValue).Min();
        if (maxCutDelay > 0 && minStopingDelay != int.MaxValue && maxCutDelay >= minStopingDelay)
        {
            warnings.Add(new("W080", WarningSeverity.Warning, "Cut delays do not fire before the stoping holes.", "Review delay assignment because the cut should create relief before production holes fire."));
        }
        if (minStopingDelay != int.MaxValue && minContourDelay != int.MaxValue && minStopingDelay >= minContourDelay)
        {
            warnings.Add(new("W081", WarningSeverity.Warning, "Contour delays are not after the stoping sequence.", "Review delay assignment and perimeter-control firing order."));
        }
        if (minContourDelay != int.MaxValue && minLifterDelay != int.MaxValue && minContourDelay >= minLifterDelay)
        {
            warnings.Add(new("W082", WarningSeverity.Info, "Lifter delays are not later than contour delays.", "Review firing order for invert cleanup and perimeter control."));
        }

        List<BlastHole> charged = holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).ToList();
        List<BlastHole> missingChargeCombination = charged.Where(h => string.IsNullOrWhiteSpace(h.ChargeCombinationId)).ToList();
        if (missingChargeCombination.Count > 0)
        {
            warnings.Add(new("W083", WarningSeverity.Warning, $"{missingChargeCombination.Count} charged hole(s) do not have a charge-combination ID.", $"Recompute or refresh the charge plan before issuing drawings. First affected holes: {SampleHoles(missingChargeCombination)}."));
        }

        List<BlastHole> missingDelay = charged.Where(h => h.DelayNumber <= 0).ToList();
        if (missingDelay.Count > 0)
        {
            warnings.Add(new("W084", WarningSeverity.Warning, $"{missingDelay.Count} charged hole(s) do not have a valid delay number.", $"Assign firing delays before final export. First affected holes: {SampleHoles(missingDelay)}."));
        }

        List<BlastHole> chargedEmpty = holes
            .Where(h => h.IsEmpty && (h.ChargeKg > 0 || h.BottomChargeKg > 0 || h.ColumnChargeKg > 0 || !string.IsNullOrWhiteSpace(h.ChargeCombinationId)))
            .ToList();
        if (chargedEmpty.Count > 0)
        {
            warnings.Add(new("W085", WarningSeverity.Error, $"{chargedEmpty.Count} empty/relief hole(s) contain charging data.", $"Empty relief holes must remain uncharged. First affected holes: {SampleHoles(chargedEmpty)}."));
        }

        List<BlastHole> unchargedBlastHoles = holes
            .Where(h => !h.IsEmpty && h.Group is HoleGroupType.Cut or HoleGroupType.Stoping or HoleGroupType.Contour or HoleGroupType.Lifter && h.ChargeKg <= 0)
            .ToList();
        if (unchargedBlastHoles.Count > 0)
        {
            warnings.Add(new("W086", WarningSeverity.Warning, $"{unchargedBlastHoles.Count} blast hole(s) have no explosive charge.", $"Confirm these holes are intentionally uncharged or revise the charge plan. First affected holes: {SampleHoles(unchargedBlastHoles)}."));
        }

        return warnings;
    }

    private static string SampleHoles(IEnumerable<BlastHole> holes) =>
        string.Join(", ", holes.Take(5).Select(Label));

    private static string Zone(TunnelSectionProfile section, double x, double y)
    {
        (double minY, double maxY) = BoundsY(section);
        ProfilePoint nearest = TunnelSectionCatalog.NearestBoundaryPoint(section, x, y);
        string tag = nearest.Tag.ToLowerInvariant();
        if (tag.Contains("invert", StringComparison.Ordinal) || tag.Contains("bottom", StringComparison.Ordinal)) return "invert";
        if (nearest.Y <= minY + (maxY - minY) * 0.16) return "invert";
        if (tag.Contains("wall", StringComparison.Ordinal) || tag.Contains("sidewall", StringComparison.Ordinal)) return "wall";
        if (nearest.Y >= minY + (maxY - minY) * 0.72) return "crown";
        if (tag.Contains("crown", StringComparison.Ordinal) && nearest.Y >= minY + (maxY - minY) * 0.52) return "crown";
        return "wall";
    }

    private static (double MinY, double MaxY) BoundsY(TunnelSectionProfile section)
    {
        if (section.SampledBoundary.Count == 0) return (-section.Height / 2.0, section.Height / 2.0);
        return (section.SampledBoundary.Min(p => p.Y), section.SampledBoundary.Max(p => p.Y));
    }

    private static string Label(BlastHole hole) => string.IsNullOrWhiteSpace(hole.HoleId) ? hole.Group.ToString() : hole.HoleId;

    private static bool IsShaft(GeometryType type) => type is GeometryType.CircularShaft or GeometryType.RectangularShaft;
}
