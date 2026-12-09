using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

public static class GeologyNormalizer
{
    public static GeologyDesignBasis Normalize(DesignInput input)
    {
        GeologyDesignBasis basis = new()
        {
            ProfileName = string.IsNullOrWhiteSpace(input.GeologyProfileName) ? "Default geology model" : input.GeologyProfileName,
            SourceInputModel = input.GeologyInputModelType.ToString(),
            RockType = input.RockType.ToString(),
            LithologyDescription = input.LithologyDescription,
            WeatheringGrade = input.WeatheringGrade.ToString(),
            GroundwaterCondition = input.Groundwater.ToString(),
            RockDensityGcm3 = Positive(input.RockDensityGcm3),
            UnitWeightKnM3 = input.RockDensityGcm3 > 0 ? Math.Round(input.RockDensityGcm3 * 9.81, 2) : null,
            UcsMpa = Positive(input.UCS),
            TensileStrengthMpa = Positive(input.TensileStrengthMpa),
            YoungsModulusGpa = Positive(input.YoungsModulusGpa),
            PoissonsRatio = Positive(input.PoissonsRatio),
            PWaveVelocityMS = Positive(input.PWaveVelocityMS),
            Mi = Positive(input.Mi),
            DisturbanceFactorD = input.DisturbanceFactorD,
            Rqd = Positive(input.RQD),
            Rmr = Positive(input.RMR),
            QValue = Positive(input.QValue),
            ProtodyakonovF = Positive(input.ProtodyakonovF),
            TunnelDriveAzimuthDeg = input.AzimuthDegrees,
            // Read-only display of the resolved Langefors rock constant c (FABLE5 F5 input-honesty
            // pass) - DesignInput.RockConstantC was a dead input, retired; this reports what the
            // strict engines actually use instead of an unused editable field.
            RockConstantC = HolmbergRockConstant.Resolve(input, [])
        };

        if (basis.QValue is null && input.RQD > 0 && input.Jn > 0 && input.Jr > 0 && input.Ja > 0 && input.Jw > 0 && input.SRF > 0)
        {
            basis.QValue = Math.Round((input.RQD / input.Jn) * (input.Jr / input.Ja) * (input.Jw / input.SRF), 3);
            basis.DerivedValues.Add(new DerivedValueRecord { Name = "Q", Value = basis.QValue.Value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), Source = "Computed from RQD/Jn/Jr/Ja/Jw/SRF", Confidence = "Medium" });
        }

        AddDominantDiscontinuity(input, basis);
        foreach (DiscontinuitySet set in basis.DiscontinuitySets)
        {
            set.OrientationResult = StructuralOrientationAnalyzer.Analyse(input.AzimuthDegrees, set);
        }

        basis.StructuralAdjustment = CombineStructuralAdjustments(basis.DiscontinuitySets);
        basis.CutChargeCorrectionFactor = basis.StructuralAdjustment.CutChargeFactor;
        basis.StopingChargeCorrectionFactor = basis.StructuralAdjustment.StopingChargeFactor;
        basis.ContourChargeCorrectionFactor = basis.StructuralAdjustment.ContourChargeFactor;
        basis.ContourSpacingCorrectionFactor = basis.StructuralAdjustment.ContourSpacingFactor;
        basis.RoundLengthCorrectionFactor = basis.StructuralAdjustment.RoundLengthFactor;
        basis.SpacingCorrectionFactor = input.JointSpacing > 0 && input.JointSpacing < 0.35 ? 0.90 : 1.00;
        basis.BurdenCorrectionFactor = input.JointSpacing > 0 && input.JointSpacing < 0.35 ? 0.95 : 1.00;

        basis.BlastabilityClass = Blastability(input);
        basis.PullRiskClass = basis.StructuralAdjustment.PullFactor < 0.9 ? "High" : basis.StructuralAdjustment.PullFactor < 0.98 ? "Moderate" : "Low";
        basis.OverbreakRiskClass = basis.StructuralAdjustment.RmrOrientationAdjustment <= -10 ? "High" : basis.StructuralAdjustment.RmrOrientationAdjustment <= -5 ? "Moderate" : "Low";
        basis.SpecificChargeClass = input.UCS > 100 ? "High demand" : input.UCS < 35 ? "Low to moderate demand" : "Moderate demand";
        basis.ConfidenceScore = ConfidenceScore(input, basis);
        if (basis.ConfidenceScore < 0.55)
        {
            basis.Warnings.Add(new("W045", WarningSeverity.Info, // ENG-29: optional data, Rock phase only
                "Derived geology values have low confidence.", "Review geology model before approving blast design."));
        }

        if (input.MajorLithologicalContacts > 0)
        {
            basis.Warnings.Add(new("W046", WarningSeverity.Info, "Multiple lithological contacts are recorded in the face.", "Specific charge and fragmentation may be affected; any increase requires engineer approval."));
        }

        if (Math.Abs(basis.ContourChargeCorrectionFactor - 1.0) > 0.001 ||
            Math.Abs(basis.CutChargeCorrectionFactor - 1.0) > 0.001 ||
            Math.Abs(basis.ContourSpacingCorrectionFactor - 1.0) > 0.001)
        {
            basis.Warnings.Add(new("W047", WarningSeverity.Info, "Structural correction from the dominant joint orientation changed charge or contour spacing (applied; RMR89, Bieniawski 1989 orientation class with engineering-approximation magnitudes, see Method Trace).", "Review the zone charge summary and confirm the correction with field results before approval."));
        }

        if (basis.RoundLengthCorrectionFactor < 0.98)
        {
            basis.Warnings.Add(new("W048", WarningSeverity.Warning, "Structural correction shortened the planned round (applied; see Method Trace).", "Check that the dominant joint orientation is correct; the round is shortened because steep structures parallel to the drive (RMR89 very unfavourable) reduce pull."));
        }

        return basis;
    }

    private static void AddDominantDiscontinuity(DesignInput input, GeologyDesignBasis basis)
    {
        bool hasOrientation = !double.IsNaN(input.DominantDipDirectionDeg) && !double.IsNaN(input.DominantDipAngleDeg);
        if (input.IsFoliated && !hasOrientation)
        {
            basis.MissingCriticalInputs.Add("Dominant foliation/joint DD/DA");
            basis.Warnings.Add(new("W040", WarningSeverity.Info, // ENG-29: optional structural data not entered
                "Dominant foliation/joint orientation is required for structural blast correction.", "Enter dip direction and dip angle in the geology model."));
            return;
        }

        if (!hasOrientation) return;
        if (input.DominantDipDirectionDeg < 0 || input.DominantDipDirectionDeg >= 360 || input.DominantDipAngleDeg < 0 || input.DominantDipAngleDeg > 90)
        {
            basis.Warnings.Add(new("W041", WarningSeverity.Warning, "Discontinuity orientation input is outside the normal DD/DA range.", "Check dip direction 0-360 degrees and dip angle 0-90 degrees."));
        }
        basis.DiscontinuitySets.Add(new DiscontinuitySet
        {
            SetId = "J1",
            SetType = input.IsFoliated ? "foliation" : "joint",
            DipDirectionDeg = input.DominantDipDirectionDeg,
            DipAngleDeg = input.DominantDipAngleDeg,
            SpacingM = input.JointSpacing,
            PersistenceM = input.JointPersistenceM,
            ApertureMm = input.JointApertureMm,
            Roughness = input.JointRoughness,
            Infilling = input.JointInfilling,
            Weathering = input.WeatheringGrade.ToString(),
            WaterCondition = input.Groundwater.ToString(),
            IsDominant = true,
            IsFoliation = input.IsFoliated,
            RelativeWeight = Math.Clamp(input.DominantStructureWeight, 0, 1)
        });
    }

    private static StructuralBlastAdjustment CombineStructuralAdjustments(IEnumerable<DiscontinuitySet> sets)
    {
        List<StructuralOrientationResult> results = sets
            .Where(s => s.IsDominant || s.RelativeWeight > 0.5)
            .Select(s => s.OrientationResult)
            .Where(r => !string.IsNullOrWhiteSpace(r.StrikeRelationToTunnel))
            .ToList();
        if (results.Count == 0) return new StructuralBlastAdjustment();

        StructuralOrientationResult controlling = results.OrderBy(r => r.RmrOrientationAdjustment).ThenBy(r => r.PullFactor).First();
        return new StructuralBlastAdjustment
        {
            PullFactor = controlling.PullFactor,
            OverbreakFactor = controlling.OverbreakFactor,
            CutChargeFactor = controlling.CutChargeFactor,
            StopingChargeFactor = controlling.StopingChargeFactor,
            ContourChargeFactor = controlling.ContourChargeFactor,
            ContourSpacingFactor = controlling.ContourSpacingFactor,
            RoundLengthFactor = controlling.RoundLengthFactor,
            VulnerableSide = controlling.VulnerableSide,
            OrientationClass = controlling.OrientationClass,
            RmrOrientationAdjustment = controlling.RmrOrientationAdjustment,
            Notes = controlling.Notes.ToList()
        };
    }

    private static string Blastability(DesignInput input)
    {
        if (input.SqueezingRisk || input.RockType is RockType.Phyllite or RockType.Slate) return "Difficult / structure controlled";
        if (input.UCS >= 100 || input.ProtodyakonovF >= 10) return "Hard";
        if (input.UCS <= 35 || input.QValue < 1) return "Weak to blocky";
        return "Medium";
    }

    private static double ConfidenceScore(DesignInput input, GeologyDesignBasis basis)
    {
        double score = 0.25;
        if (input.UCS > 0) score += 0.12;
        if (input.RMR > 0) score += 0.12;
        if (input.QValue > 0) score += 0.12;
        if (input.RQD > 0) score += 0.08;
        if (input.JointSpacing > 0) score += 0.08;
        if (basis.DiscontinuitySets.Count > 0) score += 0.18;
        return Math.Clamp(score, 0, 1);
    }

    private static double? Positive(double value) => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value) ? value : null;
}
