namespace NepalBlastDesigner.Core;

public sealed class GeologyDesignBasis
{
    public string ProfileName { get; set; } = "";
    public string SourceInputModel { get; set; } = "";
    public string RockType { get; set; } = "";
    public string LithologyDescription { get; set; } = "";
    public string WeatheringGrade { get; set; } = "";
    public string GroundwaterCondition { get; set; } = "";
    public double? RockDensityGcm3 { get; set; }
    public double? UnitWeightKnM3 { get; set; }
    public double? UcsMpa { get; set; }
    public double? TensileStrengthMpa { get; set; }
    public double? YoungsModulusGpa { get; set; }
    public double? PoissonsRatio { get; set; }
    public double? PWaveVelocityMS { get; set; }
    public double? Mi { get; set; }
    public double? DisturbanceFactorD { get; set; }
    public double? Rqd { get; set; }
    public double? Rmr { get; set; }
    public double? QValue { get; set; }
    public double? ProtodyakonovF { get; set; }
    public double? RockConstantC { get; set; }
    public double? BlastabilityIndex { get; set; }
    public string BlastabilityClass { get; set; } = "";
    public string SpecificChargeClass { get; set; } = "";
    public string OverbreakRiskClass { get; set; } = "";
    public string PullRiskClass { get; set; } = "";
    public double? TunnelDriveAzimuthDeg { get; set; }
    public List<DiscontinuitySet> DiscontinuitySets { get; set; } = [];
    public StructuralBlastAdjustment StructuralAdjustment { get; set; } = new();
    public double BurdenCorrectionFactor { get; set; } = 1.0;
    public double SpacingCorrectionFactor { get; set; } = 1.0;
    public double CutChargeCorrectionFactor { get; set; } = 1.0;
    public double StopingChargeCorrectionFactor { get; set; } = 1.0;
    public double ContourChargeCorrectionFactor { get; set; } = 1.0;
    public double ContourSpacingCorrectionFactor { get; set; } = 1.0;
    public double RoundLengthCorrectionFactor { get; set; } = 1.0;
    public List<DerivedValueRecord> DerivedValues { get; set; } = [];
    public List<string> MissingCriticalInputs { get; set; } = [];
    public List<DesignWarning> Warnings { get; set; } = [];
    public double ConfidenceScore { get; set; }
}

public sealed class DiscontinuitySet
{
    public string SetId { get; set; } = "";
    public string SetType { get; set; } = "";
    public double? DipDirectionDeg { get; set; }
    public double? DipAngleDeg { get; set; }
    public double? SpacingM { get; set; }
    public double? PersistenceM { get; set; }
    public double? ApertureMm { get; set; }
    public string Roughness { get; set; } = "";
    public string Infilling { get; set; } = "";
    public string Weathering { get; set; } = "";
    public string WaterCondition { get; set; } = "";
    public bool IsDominant { get; set; }
    public bool IsFoliation { get; set; }
    public double RelativeWeight { get; set; } = 1.0;
    public StructuralOrientationResult OrientationResult { get; set; } = new();
}

public sealed class StructuralOrientationResult
{
    public double? StrikeDeg { get; set; }
    public double? StrikeTunnelAngleDeg { get; set; }
    public string StrikeRelationToTunnel { get; set; } = "";
    public string DipClass { get; set; } = "";
    public double? DipDirectionToDriveAngleDeg { get; set; }
    public string DipDirectionRelationToDrive { get; set; } = "";
    public string VulnerableSide { get; set; } = "";
    /// <summary>Bieniawski (1989) RMR89 joint-orientation class: very favourable, favourable, fair, unfavourable, very unfavourable ("" when no orientation).</summary>
    public string OrientationClass { get; set; } = "";
    /// <summary>RMR89 tunnel joint-orientation rating adjustment: 0, -2, -5, -10 or -12.</summary>
    public int RmrOrientationAdjustment { get; set; }
    /// <summary>True when the dip direction points along the advance (dip direction within 90 degrees of the drive azimuth).</summary>
    public bool DrivesWithDip { get; set; }
    public string Basis { get; set; } = "";
    public double PullFactor { get; set; } = 1.0;
    public double OverbreakFactor { get; set; } = 1.0;
    public double CutChargeFactor { get; set; } = 1.0;
    public double StopingChargeFactor { get; set; } = 1.0;
    public double ContourChargeFactor { get; set; } = 1.0;
    public double ContourSpacingFactor { get; set; } = 1.0;
    public double RoundLengthFactor { get; set; } = 1.0;
    public List<string> Notes { get; set; } = [];
}

public sealed class StructuralBlastAdjustment
{
    public double PullFactor { get; set; } = 1.0;
    public double OverbreakFactor { get; set; } = 1.0;
    public double CutChargeFactor { get; set; } = 1.0;
    public double StopingChargeFactor { get; set; } = 1.0;
    public double ContourChargeFactor { get; set; } = 1.0;
    public double ContourSpacingFactor { get; set; } = 1.0;
    public double RoundLengthFactor { get; set; } = 1.0;
    public string VulnerableSide { get; set; } = "";
    public string OrientationClass { get; set; } = "";
    public int RmrOrientationAdjustment { get; set; }
    public List<string> Notes { get; set; } = [];
}

public sealed class DerivedValueRecord
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Source { get; set; } = "";
    public string Confidence { get; set; } = "Medium";
}

public sealed class RockTypeDefinition
{
    public string RockTypeName { get; set; } = "";
    public string Category { get; set; } = "";
    public double TypicalDensityGcm3Min { get; set; }
    public double TypicalDensityGcm3Max { get; set; }
    public double TypicalUcsMpaMin { get; set; }
    public double TypicalUcsMpaMax { get; set; }
    public double TypicalTensileMpaMin { get; set; }
    public double TypicalTensileMpaMax { get; set; }
    public double TypicalYoungsModulusGpaMin { get; set; }
    public double TypicalYoungsModulusGpaMax { get; set; }
    public double TypicalMi { get; set; }
    public string TypicalBlastability { get; set; } = "";
    public string TypicalFoliationSensitivity { get; set; } = "";
    public string TypicalWaterSensitivity { get; set; } = "";
    public string Notes { get; set; } = "";
}

public sealed class DrillingLengthLimitResult
{
    public double RequestedAdvance { get; set; }
    public double MaximumRecommendedAdvance { get; set; }
    public double TotalDeviationM { get; set; }
    public List<DesignWarning> Warnings { get; set; } = [];
}

public sealed class LookoutAngleResult
{
    public double LookoutAngleDeg { get; set; }
    public double HoleLengthM { get; set; }
    public double ToeOffsetM { get; set; }
    public double AllowedOverbreakM { get; set; }
    public List<DesignWarning> Warnings { get; set; } = [];
}
