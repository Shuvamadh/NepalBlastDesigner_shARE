using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Tier-1 empirical predicted outcomes for every successful blast design.
/// These values are advisory and comparative; they never block compute.
/// </summary>
internal static class PredictedOutcomesModule
{
    private const string SrcKuzRam = "Kuznetsov 1973; Cunningham 1983/1987 Kuz-Ram; Rosin-Rammler";
    private const string SrcLilly = "Lilly 1986 blastability index";
    private const string SrcHp = HolmbergPerssonDamageModel.Source;
    private const string SrcScaledDistance = "OSMRE BIVDEP 2.0; USBM square-root scaled-distance PPV law";
    private const double FinesWarningPercent = 20.0;

    internal static void Apply(BlastDesign design)
    {
        PredictedOutcomes outcomes = new()
        {
            Fragmentation = PredictFragmentation(design),
            Damage = PredictDamage(design),
            Vibration = PredictVibration(design)
        };

        design.PredictedOutcomes = outcomes;
        AddTrace(design, outcomes);
        AddWarnings(design, outcomes);
    }

    private static FragmentationPrediction PredictFragmentation(BlastDesign design)
    {
        double b = TraceValue(design, "Stoping burden B", 0.8);
        double s = TraceValue(design, "Stoping spacing S", 1.1 * b);
        double dMm = Math.Max(1.0, design.Input.HoleDiameter);
        double averageCharge = design.Pattern.Holes
            .Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .Select(h => h.ChargeKg)
            .DefaultIfEmpty(Math.Max(0.1, design.TotalExplosiveKg / Math.Max(1, design.TotalHoles)))
            .Average();
        double powderFactor = Math.Max(0.05, design.SpecificCharge);
        double rws = design.Input.ExplosiveSnapshot.RWS > 0 ? design.Input.ExplosiveSnapshot.RWS : 100.0;
        double rockFactorA = RockFactorA(design.Input);

        double xmCm = rockFactorA * Math.Pow(powderFactor, -0.8) * Math.Pow(averageCharge, 1.0 / 6.0) * Math.Pow(115.0 / rws, 19.0 / 30.0);
        double xmM = xmCm / 100.0;

        double w = Math.Max(0, design.Input.Advance * design.Input.DrillingAccuracyPercent / 100.0);
        double l = design.Pattern.Holes.Where(h => !h.IsEmpty).Select(h => h.Length).DefaultIfEmpty(design.Input.Advance).Average();
        double h = Math.Max(0.1, design.Input.Advance);
        double rawN = (2.2 - 14.0 * b / dMm) * Math.Sqrt((1.0 + s / Math.Max(0.1, b)) / 2.0) * (1.0 - w / Math.Max(0.1, b)) * (l / h);
        double n = Math.Clamp(rawN, 0.45, 3.0);
        double xcM = xmM / Math.Pow(0.693, 1.0 / n);
        double p50 = Percentile(xcM, n, 0.50);
        double p80 = Percentile(xcM, n, 0.80);
        double oversize = RetainedPercent(xcM, n, design.Input.MuckingOversizeLimitM);
        double fines = PassingPercent(xcM, n, 0.025);

        return new FragmentationPrediction
        {
            RockFactorA = Math.Round(rockFactorA, 3),
            MeanFragmentXmM = Math.Round(xmM, 3),
            UniformityIndexN = Math.Round(n, 3),
            CharacteristicSizeXcM = Math.Round(xcM, 3),
            P50M = Math.Round(p50, 3),
            P80M = Math.Round(p80, 3),
            OversizePercent = Math.Round(oversize, 1),
            FinesPercent = Math.Round(fines, 1)
        };
    }

    private static DamagePrediction PredictDamage(BlastDesign design)
    {
        double contourBurden = TraceValue(design, "Contour burden B", TraceValue(design, "Contour spacing S", 0.65) / 0.8);
        double vcrit = CriticalDamagePpv(design.Input);
        List<GroupDamagePrediction> groups = design.Pattern.Holes
            .Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .GroupBy(h => h.Group)
            .Select(g => HolmbergPerssonDamageModel.PredictGroup(design.Input, g, vcrit))
            .OrderBy(g => g.Group)
            .ToList();
        double cutRd = GroupRadius(groups, HoleGroupType.Cut);
        double stopingRd = GroupRadius(groups, HoleGroupType.Stoping);
        double contourRd = GroupRadius(groups, HoleGroupType.Contour);

        return new DamagePrediction
        {
            CutDamageRadiusM = Math.Round(cutRd, 3),
            StopingDamageRadiusM = Math.Round(stopingRd, 3),
            ContourDamageRadiusM = Math.Round(contourRd, 3),
            ContourBurdenM = Math.Round(contourBurden, 3),
            OverbreakIndicator = Math.Round(contourBurden > 0 ? contourRd / contourBurden : 0, 3),
            GroupRadii = groups
        };
    }

    private static VibrationPrediction PredictVibration(BlastDesign design) => new()
    {
        PpvMms = Math.Round(design.PpvEstimate, 3),
        ReceiverDistanceM = Math.Round(design.Input.VibrationDistance, 2),
        MaxChargePerDelayKg = Math.Round(design.MaxChargePerDelayActual, 3),
        LimitMms = Math.Round(design.PpvLimit, 3)
    };

    private static void AddTrace(BlastDesign design, PredictedOutcomes outcomes)
    {
        FragmentationPrediction f = outcomes.Fragmentation;
        DamagePrediction d = outcomes.Damage;
        VibrationPrediction v = outcomes.Vibration;
        double b = TraceValue(design, "Stoping burden B", 0.8);
        double s = TraceValue(design, "Stoping spacing S", 1.1 * b);
        double averageCharge = design.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).Select(h => h.ChargeKg).DefaultIfEmpty(0).Average();

        if (HasBlastabilityIndexBasis(design.Input))
        {
            BlastabilityIndexComponents bic = ComputeBlastabilityIndex(design.Input);
            design.MethodTrace.Add(new("BI rock-mass description RMD", Math.Round(bic.Rmd, 1), "-", "Rock type/Q/RQD description component in BI = 0.5*(RMD+JPS+JPO+SGI+H)", SrcLilly));
            design.MethodTrace.Add(new("BI joint plane spacing JPS", Math.Round(bic.Jps, 1), "-", "Joint-spacing component from mapped joint spacing classes", SrcLilly));
            design.MethodTrace.Add(new("BI joint plane orientation JPO", Math.Round(bic.Jpo, 1), "-", "Orientation component; neutral/default unless foliated or structural orientation is entered", SrcLilly));
            design.MethodTrace.Add(new("BI specific gravity influence SGI", Math.Round(bic.Sgi, 1), "-", "SGI = max(0, 25*specific gravity - 50)", SrcLilly));
            design.MethodTrace.Add(new("BI hardness H", Math.Round(bic.Hardness, 1), "-", "Hardness component from Protodyakonov f or UCS when f is unavailable", SrcLilly));
            design.MethodTrace.Add(new("Blastability index BI", Math.Round(bic.Bi, 1), "-", "BI = 0.5*(RMD+JPS+JPO+SGI+H); used ONLY as the Kuz-Ram rock factor A input, not for specific-charge targets (FABLE5 F2)", SrcLilly));
        }
        design.MethodTrace.Add(new("Predicted rock factor A", f.RockFactorA, "-", "A = 0.12*BI from Lilly BI; fallback A from SPR class when BI is absent", $"{SrcLilly}; {SrcKuzRam}"));
        design.MethodTrace.Add(new("Predicted mean fragment Xm", f.MeanFragmentXmM, "m",
            $"Xm = A*K^-0.8*Q^(1/6)*(115/RWS)^(19/30); K={design.SpecificCharge:0.###} kg/m3, Qavg={averageCharge:0.###} kg",
            SrcKuzRam));
        design.MethodTrace.Add(new("Predicted uniformity index n", f.UniformityIndexN, "-",
            $"n = (2.2-14B/d)*sqrt((1+S/B)/2)*(1-W/B)*(L/H), with B={b:0.###} m, S={s:0.###} m, d={design.Input.HoleDiameter:0.#} mm, W=advance*drilling accuracy",
            SrcKuzRam));
        design.MethodTrace.Add(new("Predicted fragmentation P50", f.P50M, "m", "Rosin-Rammler passing percentile from Xc = Xm/0.693^(1/n)", SrcKuzRam));
        design.MethodTrace.Add(new("Predicted fragmentation P80", f.P80M, "m", "Rosin-Rammler passing percentile; 80% passing size", SrcKuzRam));
        design.MethodTrace.Add(new("Predicted oversize fraction", f.OversizePercent, "%", $"100*R(x) for x = mucking oversize limit {design.Input.MuckingOversizeLimitM:0.###} m", SrcKuzRam));
        design.MethodTrace.Add(new("Predicted fines fraction", f.FinesPercent, "%", "100*(1-R(x)) for x = 0.025 m", SrcKuzRam));
        design.MethodTrace.Add(new("Damage-model coefficient k", Math.Round(design.Input.DamagePpvConstantK, 3), "-", "Engineer-overridable k in PPV = k*(SUM(q_i*DeltaL_i*((z-z_i)^2+r^2)^(-b/(2a))))^a; PPV in m/s", SrcHp));
        design.MethodTrace.Add(new("Damage-model exponent a", Math.Round(design.Input.DamagePpvExponentA, 3), "-", "Charge exponent a in the segmented cylindrical-charge Holmberg-Persson SUM model", SrcHp));
        design.MethodTrace.Add(new("Damage-model exponent b", Math.Round(design.Input.DamagePpvExponentB, 3), "-", "Distance exponent b in the segmented cylindrical-charge Holmberg-Persson SUM model; default 1.5 with K = 700 mm/s (0.7 m/s) and alpha = 0.7 (Holmberg & Persson 1979 for Swedish granite; Jimeno et al. 1995 p.344). Hustrulid & Lu (2002) critique the cylindrical-charge integral used here, so treat the radius as an engineering estimate and calibrate K, a, b on site", SrcHp));
        design.MethodTrace.Add(new("Damage-model segment length", Math.Round(design.Input.DamageChargeSegmentLengthM, 3), "m", "Numerical integration interval DeltaL; bottom and column charges are integrated at their actual kg/m", SrcHp));
        design.MethodTrace.Add(new("Damage critical PPV", Math.Round(CriticalDamagePpv(design.Input), 1), "mm/s", "Engineer-entered critical PPV; converted to m/s before solving PPV(r)=Vcrit", SrcHp));
        design.MethodTrace.Add(new("Predicted cut damage radius", d.CutDamageRadiusM, "m", "Maximum r solving PPV(r)=Vcrit over the actual segmented cut charge column", SrcHp));
        design.MethodTrace.Add(new("Predicted stoping damage radius", d.StopingDamageRadiusM, "m", "Maximum r solving PPV(r)=Vcrit over the actual segmented stoping charge column", SrcHp));
        design.MethodTrace.Add(new("Predicted contour damage radius", d.ContourDamageRadiusM, "m", "Maximum r solving PPV(r)=Vcrit over the actual segmented contour charge column", SrcHp));
        design.MethodTrace.Add(new("Predicted contour overbreak indicator", d.OverbreakIndicator, "-", "Rd(contour) / contour burden; >1 indicates likely overbreak risk", SrcHp));
        design.MethodTrace.Add(new("Predicted PPV outcome", v.PpvMms, "mm/s", "PPV = K_site*(R/sqrt(Qmax delay))^-alpha; same scaled-distance estimate used for W013", SrcScaledDistance));
    }

    private static void AddWarnings(BlastDesign design, PredictedOutcomes outcomes)
    {
        if (outcomes.Fragmentation.P80M > design.Input.MuckingOversizeLimitM)
        {
            design.Warnings.Add(new("W107", WarningSeverity.Info,
                $"Predicted fragmentation P80 is coarser than the mucking oversize limit ({outcomes.Fragmentation.P80M:0.##} m vs {design.Input.MuckingOversizeLimitM:0.##} m).",
                "Review stoping burden/spacing, powder factor, and explosive distribution. This is advisory and does not block compute."));
        }

        if (outcomes.Damage.ContourBurdenM > 0 && outcomes.Damage.ContourDamageRadiusM > outcomes.Damage.ContourBurdenM)
        {
            design.Warnings.Add(new("W108", WarningSeverity.Warning,
                $"Predicted contour damage radius exceeds contour burden ({outcomes.Damage.ContourDamageRadiusM:0.##} m vs {outcomes.Damage.ContourBurdenM:0.##} m).",
                "Overbreak risk: consider reduced or decoupled contour charge, tighter perimeter control, and field verification."));
        }

        if (outcomes.Fragmentation.FinesPercent > FinesWarningPercent)
        {
            design.Warnings.Add(new("W110", WarningSeverity.Info,
                $"Predicted fines fraction is high ({outcomes.Fragmentation.FinesPercent:0.#}% passing 25 mm).",
                "Review powder factor and charge distribution for potential over-crushing. This is advisory and does not block compute."));
        }
    }

    /// <summary>Lilly 1986 blastability index BI = 0.5*(RMD+JPS+JPO+SGI+H). Retained ONLY as the
    /// Kuz-Ram rock factor A = 0.12*BI input (FABLE5 F2) - Lilly's PF = 0.004*BI is a bench-blasting
    /// relation and was removed from specific-charge target-setting; see SpecificChargeTargetCalculator.</summary>
    private readonly record struct BlastabilityIndexComponents(double Rmd, double Jps, double Jpo, double Sgi, double Hardness, double Bi);

    private static bool HasBlastabilityIndexBasis(DesignInput input) =>
        input.RockType != RockType.Other ||
        input.QValue > 0 ||
        input.RMR > 0 ||
        input.RQD > 0 ||
        input.JointSpacing > 0 ||
        input.UCS > 0 ||
        input.ProtodyakonovF > 0;

    private static BlastabilityIndexComponents ComputeBlastabilityIndex(DesignInput input)
    {
        double rmd = RockMassDescription(input);
        double jps = JointPlaneSpacing(input.JointSpacing);
        double jpo = JointPlaneOrientation(input);
        double sgi = SpecificGravityInfluence(input.RockDensityGcm3);
        double hardness = HardnessComponent(input);
        double bi = 0.5 * (rmd + jps + jpo + sgi + hardness);
        return new(rmd, jps, jpo, sgi, hardness, bi);
    }

    private static double RockFactorA(DesignInput input)
    {
        if (HasBlastabilityIndexBasis(input))
        {
            double bi = ComputeBlastabilityIndex(input).Bi;
            if (bi > 0) return Math.Clamp(0.12 * bi, 1.0, 25.0);
        }
        return input.SprClass switch
        {
            SprBlastability.Good => 4.0,
            SprBlastability.Poor => 10.0,
            _ => 7.0
        };
    }

    private static double RockMassDescription(DesignInput input)
    {
        double value = BlastabilityMapper.SuggestFromRockType(input.RockType) switch
        {
            SprBlastability.Poor => 50,
            SprBlastability.Good => 25,
            _ => 35
        };
        if (input.QValue > 0 && input.QValue < 1) value -= 5;
        if (input.QValue >= 10 || input.RQD >= 85) value += 5;
        return Math.Clamp(value, 10, 55);
    }

    private static double JointPlaneSpacing(double spacingM) => spacingM switch
    {
        <= 0 => 30,
        < 0.10 => 10,
        < 0.30 => 20,
        < 1.00 => 30,
        _ => 50
    };

    private static double JointPlaneOrientation(DesignInput input)
    {
        if (!double.IsNaN(input.DominantDipAngleDeg))
        {
            return input.DominantDipAngleDeg < 20 ? 20 : input.DominantDipAngleDeg < 45 ? 30 : 40;
        }
        return input.IsFoliated ? 20 : 30;
    }

    private static double SpecificGravityInfluence(double densityGcm3)
    {
        double sg = densityGcm3 > 0 ? densityGcm3 : 2.65;
        return Math.Clamp(25.0 * sg - 50.0, 0, 30);
    }

    private static double HardnessComponent(DesignInput input)
    {
        if (input.ProtodyakonovF > 0) return Math.Clamp(12.0 * input.ProtodyakonovF, 20, 180);
        return Math.Clamp(0.9 * input.UCS, 20, 180);
    }

    private static double CriticalDamagePpv(DesignInput input)
    {
        if (input.DamageCriticalPpvMms > 0) return input.DamageCriticalPpvMms;
        double cp = input.PWaveVelocityMS > 0 ? input.PWaveVelocityMS : 4500.0;
        double tensile = input.TensileStrengthMpa > 0 ? input.TensileStrengthMpa : 5.0;
        double modulus = input.YoungsModulusGpa > 0 ? input.YoungsModulusGpa : 25.0;
        return Math.Clamp(tensile * cp / modulus, 700, 1000);
    }

    private static double GroupRadius(IEnumerable<GroupDamagePrediction> groups, HoleGroupType group) =>
        groups.FirstOrDefault(g => g.Group == group)?.DamageRadiusM ?? 0;

    private static double Percentile(double xcM, double n, double passingFraction)
    {
        double retained = Math.Clamp(1.0 - passingFraction, 1e-6, 0.999999);
        return xcM * Math.Pow(-Math.Log(retained), 1.0 / Math.Max(0.1, n));
    }

    private static double RetainedPercent(double xcM, double n, double sizeM) =>
        xcM <= 0 ? 0 : 100.0 * Math.Exp(-Math.Pow(sizeM / xcM, Math.Max(0.1, n)));

    private static double PassingPercent(double xcM, double n, double sizeM) =>
        100.0 - RetainedPercent(xcM, n, sizeM);

    private static double TraceValue(BlastDesign design, string item, double fallback)
    {
        DesignTraceEntry? entry = design.MethodTrace.FirstOrDefault(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
        return entry is null ? fallback : entry.Value;
    }
}
