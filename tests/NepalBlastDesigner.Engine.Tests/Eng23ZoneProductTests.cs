using System.Globalization;
using System.Text.Json;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

// ENG-23: each zone (cut, stoping, row nearest contour, contour, lifters) can use its own explosive
// product and bottom product via DesignInput.ZoneChargingPlan. An empty plan changes nothing.
internal static class Eng23ZoneProductTests
{
    /// <summary>Single registration point in Program.cs.</summary>
    public static void Run()
    {
        EmptyPlanIsIdentical();
        ContourProductChangesOnlyContour();
        BottomProductChangesOnlyBottomCharge();
        PlanSurvivesCloneAndProjectJson();
        WarningsConsiderZoneProducts();
    }

    private static string Fingerprint(BlastDesign d)
    {
        System.Text.StringBuilder sb = new();
        sb.Append(d.TotalExplosiveKg.ToString("R", CultureInfo.InvariantCulture)).Append('|');
        foreach (BlastHole h in d.Pattern.Holes)
            sb.Append(h.ChargeKg.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.BottomChargeKg.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.BottomCartridgeCount.ToString("R", CultureInfo.InvariantCulture)).Append(';');
        sb.Append('|');
        foreach (DesignTraceEntry t in d.MethodTrace)
            sb.Append(t.Item).Append('~').Append(t.Value.ToString("R", CultureInfo.InvariantCulture)).Append('~')
              .Append(t.Unit).Append('~').Append(t.Formula).Append('~').Append(t.Source).Append('\n');
        return sb.ToString();
    }

    private static List<(string Name, DesignInput Input)> EmptyPlanCases()
    {
        List<(string, DesignInput)> cases = [];
        foreach (NepalDesignTemplate t in NepalDesignTemplateCatalog.Templates) cases.Add((t.Id, t.Build()));
        DesignInput a = new() { BlastDesignMethod = BlastDesignMethod.NTNU, CutMethod = CutMethod.BurnParallel };
        DesignInput b = new() { BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom, CutMethod = CutMethod.Wedge };
        cases.Add(("default NTNU", a));
        cases.Add(("default Langefors", b));
        return cases;
    }

    private static void EmptyPlanIsIdentical()
    {
        foreach ((string name, DesignInput input) in EmptyPlanCases())
        {
            DesignInput plain = input.Clone();
            DesignInput nullPlan = input.Clone();
            foreach (ChargeZone z in Enum.GetValues<ChargeZone>())
                nullPlan.ZoneChargingPlan.Add(new ZoneCharging { Zone = z, Product = null, BottomProduct = null });
            Check.That(!nullPlan.HasZonePlan(), $"{name}: null entries must not count as a plan.");
            Check.That(Fingerprint(DesignEngine.Calculate(plain)) == Fingerprint(DesignEngine.Calculate(nullPlan)),
                $"{name}: a plan of null products changed the design.");
            Check.That(!DesignEngine.Calculate(plain).MethodTrace.Any(t => t.Item.StartsWith("Zone product", StringComparison.Ordinal)),
                $"{name}: an empty plan must not add Zone product trace items.");
        }
    }

    private static ExplosiveProduct Emulsion25() =>
        NepalStandardsCatalog.ExplosivePresets().First(p => p.CartridgeDiameter == 25 && p.ExplosiveType == ExplosiveType.CartridgeEmulsion);

    private static DesignInput Base(BlastDesignMethod method)
    {
        DesignInput i = TestInputs.Outcome(method == BlastDesignMethod.NTNU ? CutMethod.BurnParallel : CutMethod.Wedge,
            method, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
        i.BlastDesignMethod = method;
        return i;
    }

    private static double[] KgByZone(BlastDesign d, ChargeZone zone) =>
        [.. d.Pattern.Holes.Where(h => !h.IsEmpty && ZoneChargingPlanExtensions.ZoneOf(h) == zone).Select(h => h.ChargeKg)];

    private static void ContourProductChangesOnlyContour()
    {
        foreach (BlastDesignMethod method in new[] { BlastDesignMethod.NTNU, BlastDesignMethod.LangeforsKihlstrom })
        {
            DesignInput baseInput = Base(method);
            BlastDesign before = DesignEngine.Calculate(baseInput.Clone());
            DesignInput planned = baseInput.Clone();
            planned.ZoneChargingPlan.Add(new ZoneCharging { Zone = ChargeZone.Contour, Product = Emulsion25() });
            BlastDesign after = DesignEngine.Calculate(planned);

            double[] c0 = KgByZone(before, ChargeZone.Contour), c1 = KgByZone(after, ChargeZone.Contour);
            Check.That(c0.Length > 0 && c0.Length == c1.Length, $"{method}: contour hole count changed.");
            Check.That(c1.Sum() < c0.Sum(), $"{method}: a 25 mm contour product should lower contour kg ({c1.Sum():0.00} vs {c0.Sum():0.00}).");
            foreach (ChargeZone z in new[] { ChargeZone.Cut, ChargeZone.Stoping, ChargeZone.Lifter, ChargeZone.RowNearestContour })
                Check.That(KgByZone(before, z).SequenceEqual(KgByZone(after, z)), $"{method}: {z} per-hole kg changed.");
            DesignTraceEntry? zt = after.MethodTrace.FirstOrDefault(t => t.Item == "Zone product: Contour");
            Check.That(zt != null && zt.Value > 0, $"{method}: missing 'Zone product: Contour' trace.");
            Check.That(!after.MethodTrace.Any(t => t.Item == "Zone product: Cut"), $"{method}: unexpected Cut zone trace.");
        }
    }

    private static void BottomProductChangesOnlyBottomCharge()
    {
        DesignInput baseInput = Base(BlastDesignMethod.LangeforsKihlstrom);
        BlastDesign before = DesignEngine.Calculate(baseInput.Clone());
        DesignInput planned = baseInput.Clone();
        ExplosiveProduct bottom = NepalStandardsCatalog.ExplosivePresets().First(p => p.CartridgeDiameter == 40);
        planned.ZoneChargingPlan.Add(new ZoneCharging { Zone = ChargeZone.Stoping, BottomProduct = bottom });
        BlastDesign after = DesignEngine.Calculate(planned);

        List<BlastHole> b0 = before.Pattern.Holes, b1 = after.Pattern.Holes;
        Check.That(b0.Count == b1.Count, "Bottom product changed the hole count.");
        bool anyChanged = false;
        for (int k = 0; k < b0.Count; k++)
        {
            if (ZoneChargingPlanExtensions.ZoneOf(b0[k]) != ChargeZone.Stoping || b0[k].IsEmpty)
            {
                Check.That(b0[k].BottomChargeKg == b1[k].BottomChargeKg && b0[k].ColumnChargeKg == b1[k].ColumnChargeKg,
                    "A hole outside the Stoping zone changed.");
                continue;
            }
            Check.That(b0[k].ColumnChargeKg == b1[k].ColumnChargeKg, "Stoping column charge changed.");
            if (b0[k].BottomChargeKg != b1[k].BottomChargeKg) anyChanged = true;
        }
        Check.That(anyChanged, "A larger bottom product must change the Stoping bottom charge.");
        Check.That(after.MethodTrace.Any(t => t.Item == "Zone product: Stoping"), "Missing 'Zone product: Stoping' trace.");

        DesignInput ntnu = Base(BlastDesignMethod.NTNU);
        ntnu.ZoneChargingPlan.Add(new ZoneCharging { Zone = ChargeZone.Stoping, BottomProduct = bottom });
        BlastDesign n = DesignEngine.Calculate(ntnu);
        Check.That(n.MethodTrace.Any(t => t.Item == "Zone bottom product not applied: Stoping"),
            "The NTNU path must trace that the bottom product is not used.");
    }

    private static void PlanSurvivesCloneAndProjectJson()
    {
        DesignInput input = Base(BlastDesignMethod.NTNU);
        input.ZoneChargingPlan.Add(new ZoneCharging { Zone = ChargeZone.Contour, Product = Emulsion25(), BottomProduct = Emulsion25() });
        DesignInput clone = input.Clone();
        Check.That(clone.ZoneChargingPlan.Count == 1 && clone.ZoneChargingPlan[0].Zone == ChargeZone.Contour &&
            clone.ZoneChargingPlan[0].Product?.CartridgeDiameter == 25 && !ReferenceEquals(clone.ZoneChargingPlan[0], input.ZoneChargingPlan[0]),
            "Clone() must deep-copy the plan.");

        string dir = Path.Combine(Path.GetTempPath(), "nbd_eng23_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "p.nbdproj");
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Input = input }).GetAwaiter().GetResult();
            ProjectDocument back = store.LoadProjectAsync(path).GetAwaiter().GetResult();
            Check.That(back.Input != null && back.Input.ZoneChargingPlan.Count == 1 &&
                back.Input.ZoneChargingPlan[0].Zone == ChargeZone.Contour &&
                back.Input.ZoneChargingPlan[0].Product?.CartridgeDiameter == 25 &&
                back.Input.ZoneChargingPlan[0].BottomProduct != null, "The plan did not survive the project round trip.");

            // An old file without ZoneChargingPlan loads with an empty plan.
            string oldPath = Path.Combine(dir, "old.nbdproj");
            JsonSerializerOptions o = ProjectJson.IndentedOptions;
            string json = JsonSerializer.Serialize(new ProjectDocument { Input = Base(BlastDesignMethod.NTNU) }, o);
            Check.That(json.Contains("ZoneChargingPlan"), "Sanity: the current serializer writes the plan.");
            json = System.Text.RegularExpressions.Regex.Replace(json, "\"ZoneChargingPlan\":\\s*\\[\\s*\\],?", "");
            Check.That(!json.Contains("ZoneChargingPlan"), "Test setup: could not strip the plan.");
            File.WriteAllText(oldPath, json);
            ProjectDocument old = store.LoadProjectAsync(oldPath).GetAwaiter().GetResult();
            Check.That(old.Input != null && old.Input.ZoneChargingPlan != null && old.Input.ZoneChargingPlan.Count == 0,
                "An old file must load with an empty plan.");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void WarningsConsiderZoneProducts()
    {
        DesignInput input = Base(BlastDesignMethod.NTNU);
        input.Groundwater = GroundwaterCondition.Flowing;
        input.ExplosiveSnapshot.WaterResistance = WaterResistance.Good;
        input.ExplosiveSnapshot.VerificationStatus = VerificationStatus.DatasheetVerified;
        BlastDesign clean = DesignEngine.Calculate(input.Clone());
        Check.That(!WarningsEngine.Analyse(clean).Any(w => w.Code == "W003" || w.Code == "W008"), "Baseline must not raise W003/W008.");

        ExplosiveProduct poor = Emulsion25();
        poor.WaterResistance = WaterResistance.Poor;
        poor.VerificationStatus = VerificationStatus.TemplateUnverified;
        DesignInput planned = input.Clone();
        planned.ZoneChargingPlan.Add(new ZoneCharging { Zone = ChargeZone.Contour, Product = poor });
        planned.ZoneChargingPlan.Add(new ZoneCharging { Zone = ChargeZone.Lifter, Product = poor });
        List<DesignWarning> w = WarningsEngine.Analyse(DesignEngine.Calculate(planned));
        Check.That(w.Count(x => x.Code == "W003") == 1, "A poor-water-resistance zone product must raise W003 exactly once.");
        Check.That(w.Count(x => x.Code == "W008") == 1, "An unverified zone product must raise W008 exactly once.");
    }
}
