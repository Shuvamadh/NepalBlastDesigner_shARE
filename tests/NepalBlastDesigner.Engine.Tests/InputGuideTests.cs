using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// UI-33: every design input has one guide entry (label, unit, range, help, use), and each entry's
// "use" is checked against the engine. An input listed as setting the pattern must move the
// pattern; one listed as record only must move nothing. This is the guard that stops an input
// from quietly becoming dead, or a "record only" field from quietly starting to change designs.
internal static class InputGuideTests
{
    private static readonly HashSet<string> NotInputs = ["ExplosiveSnapshot"];

    public static void EveryInputHasAGuideEntry()
    {
        List<string> missing = [];
        foreach (PropertyInfo p in typeof(DesignInput).GetProperties().Where(p => p.CanWrite && !NotInputs.Contains(p.Name)))
            if (DesignInputGuide.Find(p.Name) is null) missing.Add(p.Name);
        foreach (PropertyInfo p in typeof(ExplosiveProduct).GetProperties().Where(p => p.CanWrite))
            if (DesignInputGuide.Find(DesignInputGuide.ExplosivePrefix + p.Name) is null) missing.Add(DesignInputGuide.ExplosivePrefix + p.Name);
        Check.That(missing.Count == 0, "Inputs without a guide entry: " + string.Join(", ", missing));

        List<string> stale = DesignInputGuide.Entries.Select(e => e.Key).Where(k => Property(k) is null).ToList();
        Check.That(stale.Count == 0, "Guide entries for properties that do not exist: " + string.Join(", ", stale));

        List<string> duplicate = DesignInputGuide.Entries.GroupBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Check.That(duplicate.Count == 0, "Duplicate guide entries: " + string.Join(", ", duplicate));

        foreach (InputGuideEntry e in DesignInputGuide.Entries)
        {
            Check.That(!string.IsNullOrWhiteSpace(e.Label) && !string.IsNullOrWhiteSpace(e.Help) && !string.IsNullOrWhiteSpace(e.UsedFor), $"{e.Key}: label, help and used-for text are required.");
            Check.That(e.TypicalMin is null || e.TypicalMax is null || e.TypicalMin <= e.TypicalMax, $"{e.Key}: typical minimum is above the maximum.");
        }
    }

    public static void EveryInputIsUsedAsItsGuideSays()
    {
        List<string> failures = [];
        foreach (InputGuideEntry entry in DesignInputGuide.Entries)
        {
            if (entry.Use == InputUse.Derived) continue; // documented as computed elsewhere; no engine claim to test
            // A positive claim ("sets the pattern") needs one case that shows it: a V-cut input
            // cannot move an NTNU design. A negative claim ("record only", "checks only") must hold
            // in every case.
            bool anyPattern = false, anyPlacement = false, anyChecks = false;
            List<string> seen = [];
            foreach ((string scenario, Func<DesignInput> build, Action<DesignInput> change) in Probes(entry))
            {
                DesignInput a = build();
                DesignInput b = build();
                change(b);
                Fingerprint fa = Fingerprint.Of(DesignEngine.Calculate(a), DesignEngine.RecommendCut(a));
                Fingerprint fb = Fingerprint.Of(DesignEngine.Calculate(b), DesignEngine.RecommendCut(b));
                bool pattern = fa.Pattern != fb.Pattern, placement = fa.Placement != fb.Placement, checks = fa.Checks != fb.Checks;
                anyPattern |= pattern;
                anyPlacement |= placement;
                anyChecks |= checks;
                seen.Add($"{scenario}: {(pattern ? "P" : "")}{(placement ? "G" : "")}{(checks ? "C" : "")}{(pattern || placement || checks ? "" : "-")}");
            }
            string? problem = entry.Use switch
            {
                InputUse.Pattern when !anyPattern => "is listed as setting the pattern but did not change it",
                InputUse.Checks when anyPattern => "is listed as checks-only but changed the pattern",
                InputUse.Checks when !anyChecks => "is listed as used in checks but changed nothing",
                InputUse.Placement when anyPattern => "is listed as placement-only but changed the pattern",
                InputUse.Placement when !anyPlacement => "is listed as positioning the pattern but did not move it",
                InputUse.Report or InputUse.RecordOnly or InputUse.Retired or InputUse.Workflow when anyPattern || anyPlacement || anyChecks =>
                    $"is listed as {entry.Use} but changed the design",
                _ => null
            };
            if (problem is not null) failures.Add($"{entry.Key} {problem} ({string.Join(", ", seen)}; P pattern, G placement, C checks)");
        }
        Check.That(failures.Count == 0, "Inputs not used as the guide says:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    // ---- probes ------------------------------------------------------------------------------

    private static DesignInput Ntnu() => TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
    private static DesignInput VCut() => TestInputs.Shape(GeometryType.DShapeTunnel, 4.3, 4.0, 3.0, CutMethod.Wedge);
    private static DesignInput Curved() => TestInputs.Shape(GeometryType.CurvedHorseshoeTunnel, 6.2, 6.5, 3.5, CutMethod.BurnParallel);
    private static DesignInput Foliated()
    {
        DesignInput i = Ntnu();
        i.IsFoliated = true;
        i.DominantDipDirectionDeg = 100;
        i.DominantDipAngleDeg = 60;
        i.JointSpacing = 0.3;
        return i;
    }

    private static Func<DesignInput> With(Func<DesignInput> build, Action<DesignInput> setup) => () => { DesignInput i = build(); setup(i); return i; };

    private static IEnumerable<(string, Func<DesignInput>, Action<DesignInput>)> Probes(InputGuideEntry entry)
    {
        Action<DesignInput> Set(object value) => i => SetValue(i, entry.Key, value);
        (string, Func<DesignInput>, Action<DesignInput>) P(string name, Func<DesignInput> build, object value) => (name, build, Set(value));

        // Inputs whose effect needs a particular case; each override says why.
        switch (entry.Key)
        {
            case "ArchRadius": yield return P("curved", Curved, 2.6); yield break;            // a larger horseshoe radius is (rightly) rejected
            case "Advance": yield return P("ntnu", Ntnu, 2.5); yield break;
            case "GradientPercent": yield return P("ntnu at CH 200", With(Ntnu, i => i.ChainageMeters = 200), 5.0); yield break;
            case "CutIntervalMs": yield return P("ntnu", Ntnu, 100); yield return P("v-cut", VCut, 100); yield break; // only 0, 50, 75, 100 are valid
            case "QValue": yield return P("ntnu", Ntnu, 0.05); yield break;                       // Class V instead of III
            case "RockMassQualityBasis": yield return P("ntnu, Q 4 vs RMR 15", With(Ntnu, i => i.RMR = 15), RockBasis.Rmr); yield break; // legacy order gives class III from Q; basis RMR gives class V
            case "SprClass": yield return P("ntnu, blastability basis", With(Ntnu, i => i.RockMassQualityBasis = RockBasis.Blastability), SprBlastability.Good); yield break;
            case "RockMassQualityClass": yield return P("ntnu", Ntnu, 5); yield return P("v-cut", VCut, 5); yield break; // Class V instead of the Q-resolved III
            case "MaxPracticalDepth": yield return P("ntnu", Ntnu, 2.0); yield break;              // below the 3.5 m advance
            case "ExcavationMethod": yield return P("auto cut", With(Ntnu, i => i.CutMethod = CutMethod.Auto), ExcavationMethod.ShaftSinking); yield break;
            case "AzimuthDegrees": yield return P("foliated", Foliated, 10.0); yield break;           // strike across -> parallel to the drive
            case "DominantDipDirectionDeg": yield return P("foliated", Foliated, 0.0); yield break; // strike across vs along the 90 deg drive
            case "DominantDipAngleDeg": yield return P("foliated", Foliated, 30.0); yield break;    // steep (very favourable, stoping x0.95) -> 20-45 deg (favourable, no factor)
            case "JointSpacing": yield return P("ntnu", Ntnu, 0.05); yield break;
            case "MajorLithologicalContacts": yield return P("ntnu", Ntnu, 2); yield break;
            case "Groundwater": yield return P("ntnu", Ntnu, GroundwaterCondition.Flowing); yield break;
            case "DetonatorSystem": yield return P("flowing water", With(Ntnu, i => i.Groundwater = GroundwaterCondition.Flowing), DetonatorSystem.Electric); yield break;
            case "TensileStrengthMpa" or "YoungsModulusGpa" or "PWaveVelocityMS":
                yield return P("critical PPV derived", With(Ntnu, i => i.DamageCriticalPpvMms = 0), Perturb(GetValue(Ntnu(), entry.Key)!)!); yield break;
            case "MsDetonatorSeriesId": yield return P("ntnu", Ntnu, DetonatorSeriesCatalog.NonelMsId); yield break; // a perturbed id is unknown and falls back to generic
            case "LpDetonatorSeriesId": yield return P("ntnu", Ntnu, DetonatorSeriesCatalog.NonelLpId); yield break;
            case "DetonatorSeriesSnapshot": // DAT-6: a saved copy of the selected series governs over the library row
                yield return P("nonel ms, saved times doubled", With(Ntnu, i => i.MsDetonatorSeriesId = DetonatorSeriesCatalog.NonelMsId),
                    new List<DetonatorSeriesDefinition> { DetonatorSeriesCatalog.ShortDelaySeries().First(s => s.Id == DetonatorSeriesCatalog.NonelMsId) is var d
                        ? d with { Steps = d.Steps.Select(st => st with { NominalMs = st.NominalMs * 2 }).ToList() } : throw new InvalidOperationException() });
                yield break;
            case "CustomMsSeriesDefinition": yield return P("custom ms", With(Ntnu, i => i.MsDetonatorSeriesId = DetonatorSeriesCatalog.CustomMsId), string.Join(", ", Enumerable.Range(1, 20).Select(n => $"{n}={n * 30}"))); yield break;
            case "CustomLpSeriesDefinition": yield return P("custom lp", With(Ntnu, i => i.LpDetonatorSeriesId = DetonatorSeriesCatalog.CustomLpId), string.Join(", ", Enumerable.Range(1, 20).Select(n => $"{n}={n * 300}"))); yield break;
            case "UseSiteDelayStock": yield return P("ntnu, stock MS 1-6", With(Ntnu, i => i.SiteStockMsNumbers = "1-6"), true); yield break;
            case "SiteStockMsNumbers": yield return P("ntnu, site stock", With(Ntnu, i => i.UseSiteDelayStock = true), "1-6"); yield break;
            case "SiteStockLpNumbers": yield return P("ntnu, site stock", With(Ntnu, i => i.UseSiteDelayStock = true), "1-4"); yield break;
            case "ZoneChargingPlan": yield return P("ntnu", Ntnu, new List<ZoneCharging> { new() { Zone = ChargeZone.Contour, Product = NepalStandardsCatalog.ExplosivePresets().First(p => p.CartridgeDiameter == 25 && p.ExplosiveType == ExplosiveType.CartridgeEmulsion) } }); yield break; // a list is not perturbed generically
            case "VCutStyle": yield return P("v-cut", VCut, VCutStyle.WideApex); yield break;
            case "VCutAngleAxisDeg": yield return P("wide v-cut", With(VCut, i => i.VCutStyle = VCutStyle.WideApex), 32.0); yield break;
            case "MuckingOversizeLimitM": yield return P("ntnu", Ntnu, 0.05); yield break;
            case "Explosive.ExplosiveType": yield return P("ntnu", Ntnu, ExplosiveType.ANFO); yield break;
            case "Explosive.CartridgeLength": yield return P("no cartridge mass", With(Ntnu, i => i.ExplosiveSnapshot.CartridgeMass = 0), 500.0); yield break;
            case "Explosive.WaterResistance": yield return P("flowing water", With(Ntnu, i => i.Groundwater = GroundwaterCondition.Flowing), WaterResistance.Poor); yield break;
            case "Explosive.VerificationStatus": yield return P("ntnu", Ntnu, VerificationStatus.DatasheetVerified); yield break;
        }

        // Default: one generic change in each base case. Inputs that only matter for one method
        // are satisfied by the case where they apply; record-only inputs must move nothing in any.
        foreach ((string name, Func<DesignInput> build) in new (string, Func<DesignInput>)[] { ("ntnu", Ntnu), ("v-cut", VCut), ("curved", Curved), ("foliated", Foliated) })
        {
            object? current = GetValue(build(), entry.Key);
            object? next = Perturb(current);
            if (next is not null) yield return P(name, build, next);
        }
    }

    private static object? Perturb(object? value) => value switch
    {
        double x when double.IsNaN(x) => 35.0,
        double x => x == 0 ? 0.5 : x * 1.3 + 0.07,
        int i => i == 0 ? 3 : i + 1,
        bool b => !b,
        string s => s + " (changed)",
        DateTime d => d.AddDays(3),
        Enum e => NextEnum(e),
        _ => null
    };

    private static object NextEnum(Enum e)
    {
        Array values = Enum.GetValues(e.GetType());
        return values.GetValue((Array.IndexOf(values, e) + 1) % values.Length)!;
    }

    private static PropertyInfo? Property(string key) =>
        key.StartsWith(DesignInputGuide.ExplosivePrefix, StringComparison.Ordinal)
            ? typeof(ExplosiveProduct).GetProperty(key[DesignInputGuide.ExplosivePrefix.Length..])
            : typeof(DesignInput).GetProperty(key);

    private static object Target(DesignInput i, string key) =>
        key.StartsWith(DesignInputGuide.ExplosivePrefix, StringComparison.Ordinal) ? i.ExplosiveSnapshot : i;

    private static object? GetValue(DesignInput i, string key) => Property(key)!.GetValue(Target(i, key));

    private static void SetValue(DesignInput i, string key, object value)
    {
        PropertyInfo p = Property(key)!;
        object converted = p.PropertyType == value.GetType() ? value : Convert.ChangeType(value, p.PropertyType, CultureInfo.InvariantCulture);
        p.SetValue(Target(i, key), converted);
    }

    // ---- fingerprints ------------------------------------------------------------------------

    private sealed record Fingerprint(string Pattern, string Placement, string Checks)
    {
        public static Fingerprint Of(BlastDesign d, CutRecommendationResult recommendation)
        {
            StringBuilder pattern = new(), placement = new(), checks = new();
            foreach (BlastHole h in d.Pattern.Holes)
            {
                pattern.Append(CultureInfo.InvariantCulture,
                    $"{h.HoleId}|{h.Group}|{F(h.X)}|{F(h.Y)}|{F(h.BottomX)}|{F(h.BottomY)}|{F(h.Length)}|{F(h.Diameter)}|{F(h.Angle)}|{F(h.ChargeKg)}|{F(h.BottomChargeKg)}|{F(h.ColumnChargeKg)}|{F(h.StemLength)}|{F(h.BottomCartridgeCount)}|{F(h.ColumnCartridgeCount)}|{h.DelayNumber}|{F(h.DelayTimeMs)}|{h.DetonatorLabel};");
                placement.Append(CultureInfo.InvariantCulture, $"{F(h.RealX)}|{F(h.RealY)}|{F(h.RealZ)}|{F(h.BottomRealX)}|{F(h.BottomRealY)}|{F(h.BottomRealZ)};");
            }
            foreach (DesignWarning w in d.Warnings.OrderBy(w => w.Code, StringComparer.Ordinal).ThenBy(w => w.Message, StringComparer.Ordinal))
                checks.Append(w.Code).Append(w.Message).Append(';');
            // Trace values only: trace formula text also echoes names and labels.
            foreach (DesignTraceEntry t in d.MethodTrace) checks.Append(t.Item).Append('=').Append(F(t.Value)).Append(';');
            checks.Append(JsonSerializer.Serialize(d.PredictedOutcomes));
            checks.Append(F(d.PpvEstimate)).Append(F(d.PpvLimit)).Append(F(d.ExcavationVolume));
            // The cut recommendation the dialogs show ("Engine recommends"), not only the cut built.
            checks.Append(recommendation.RecommendedMethod).Append(F(recommendation.Score)).Append(recommendation.Reason);
            foreach (CutScore c in recommendation.Scores) checks.Append(c.Method).Append(F(c.Score)).Append(c.Reason).Append(';');
            GeologyDesignBasis g = d.GeologyBasis;
            checks.Append(JsonSerializer.Serialize(g.StructuralAdjustment));
            checks.Append(g.BlastabilityClass).Append(g.PullRiskClass).Append(g.OverbreakRiskClass).Append(g.SpecificChargeClass).Append(F(g.ConfidenceScore));
            checks.Append(string.Join(",", g.MissingCriticalInputs));
            foreach (DesignWarning w in g.Warnings) checks.Append(w.Code).Append(';');
            return new(pattern.ToString(), placement.ToString(), checks.ToString());
        }

        private static string F(double v) => double.IsNaN(v) ? "NaN" : Math.Round(v, 6).ToString(CultureInfo.InvariantCulture);
    }
}
