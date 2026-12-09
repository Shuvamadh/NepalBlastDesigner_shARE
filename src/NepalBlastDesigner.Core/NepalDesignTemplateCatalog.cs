namespace NepalBlastDesigner.Core;

/// <summary>
/// One design-basis "template card" (V6 S7/S8 §3, click 2 of the three-click flow). Selecting a
/// template fills geology/drilling/explosive/firing as one confirmed set - every group's
/// <c>*Confirmed</c> flag is set true by <see cref="Build"/>, and every value is marked
/// <see cref="VerificationStatus.TemplateUnverified"/> where that concept applies (the explosive
/// snapshot) or documented inline as a guideline-derived default where it doesn't (geology/
/// drilling/firing fields have no per-field provenance flag on <see cref="DesignInput"/> today).
/// Shape/size still comes from click 1 - <see cref="SuggestedWidth"/>/<see cref="SuggestedHeight"/>
/// are shown on the card only and never override what click 1 already set.
/// </summary>
public sealed record NepalDesignTemplate(
    string Id,
    string Name,
    string Description,
    string Citation,
    double SuggestedWidth,
    double SuggestedHeight,
    Func<DesignInput> Build);

/// <summary>
/// The six Nepal design-basis templates (V6 S7/S8 §3). Grounded in DoED Tables 6-5/6-7/3-28,
/// the seeded Nepal rock-unit regions, FR-01 class advance sheets, the FR-07 gallery round, and
/// Lee et al. 2002 V-cut field data - each already cited elsewhere in this codebase
/// (<see cref="BlastabilityMapper"/>, <see cref="NepalStandardsCatalog"/>,
/// <see cref="VCutFieldChargeCatalog"/>). Every template is a COMPLETE <see cref="DesignInput"/>
/// basis; nothing here tunes an engine formula - these are starting presets an engineer reviews
/// and edits, exactly like the existing UI-layer DesignTemplates.BuiltIn records, just organized
/// around Nepal's own rock classes/advance practice instead of generic examples.
/// </summary>
public static class NepalDesignTemplateCatalog
{
    private const string ClassMappingCitation = "DoED Nepal Table 6-5 (blastability by rock type) / Table 6-7 (Q/RMR class boundaries)";
    private const string Fr01AdvanceCitation = "FR-01 class advance-per-round field sheet (per-class practical advance)";
    private const string LeeVCutCitation = VCutFieldChargeCatalog.LeeCitation;

    public static IReadOnlyList<NepalDesignTemplate> Templates { get; } = BuildAll();

    private static ExplosiveProduct Emulsion(double diameterMm) =>
        NepalStandardsCatalog.ExplosivePresets().First(p => p.CartridgeDiameter == diameterMm);

    private static void Confirm(DesignInput input)
    {
        input.SectionDefinitionConfirmed = true;
        input.RockMassQualityConfirmed = true;
        input.DrillingDetailsConfirmed = true;
        input.ExplosiveDetailsConfirmed = true;
        input.FiringDetailsConfirmed = true;
    }

    private static IReadOnlyList<NepalDesignTemplate> BuildAll() =>
    [
        new("T1", "HRT — Higher Himalaya Gneiss (Class II, Boomer, Parallel)",
            "Gneiss, fresh to slightly weathered, Class II (Q~15, RMR~65), damp, foliated. Boom jumbo, " +
            "45 mm holes, 102 mm relief (auto), max 4.5 m depth, parallel/NTNU cut. Emulsion 32 mm, " +
            "non-electric MS 1-20 + LP 1-10, 25 kg/delay. Advance 3.0 m.",
            $"{ClassMappingCitation}; {Fr01AdvanceCitation} (Class II)",
            6.2, 5.8,
            () =>
            {
                DesignInput input = new()
                {
                    ProjectName = "Headrace Tunnel", TunnelName = "HRT",
                    GeometryType = GeometryType.HorseshoeTunnel, Width = 6.2, Height = 5.8, ArchRadius = 3.1,
                    Advance = 3.0, RockMassQualityClass = 2, RockMassQualityBasis = "Q",
                    QValue = 15, RMR = 65, RockType = RockType.Gneiss, WeatheringGrade = WeatheringGrade.SlightlyWeathered,
                    Groundwater = GroundwaterCondition.Damp, IsFoliated = true,
                    SprClass = BlastabilityMapper.ChargeDemandFromRockClass(2),
                    DrillingEquipment = DrillingEquipment.BoomJumbo, HoleDiameter = 45, EmptyHoleDiameter = 102,
                    MaxPracticalDepth = 4.5, CutMethod = CutMethod.BurnParallel, BlastDesignMethod = BlastDesignMethod.NTNU,
                    ExplosiveSnapshot = Emulsion(32), DetonatorSystem = DetonatorSystem.NonElectric,
                    DelayInterval = 25, MaxChargePerDelay = 25
                };
                Confirm(input);
                return input;
            }),

        new("T2", "HRT — Lesser Himalaya Phyllite (Class IV, Boomer, Parallel short)",
            "Phyllite, moderately weathered, Class IV (Q~0.5, RMR~30), wet, foliated, weak-zone flag. " +
            "Boom jumbo, 45 mm holes, 102 mm relief (auto), parallel cut. Wet-hole emulsion 32 mm, MS+LP. " +
            "Advance 2.0 m (FR-01 Class IV practice - shorter round for weaker ground).",
            $"{ClassMappingCitation}; {Fr01AdvanceCitation} (Class IV)",
            5.5, 5.2,
            () =>
            {
                DesignInput input = new()
                {
                    ProjectName = "Headrace Tunnel", TunnelName = "HRT (weak zone)",
                    GeometryType = GeometryType.HorseshoeTunnel, Width = 5.5, Height = 5.2, ArchRadius = 2.75,
                    Advance = 2.0, RockMassQualityClass = 4, RockMassQualityBasis = "Q",
                    QValue = 0.5, RMR = 30, RockType = RockType.Phyllite, WeatheringGrade = WeatheringGrade.ModeratelyWeathered,
                    Groundwater = GroundwaterCondition.Wet, IsFoliated = true, SqueezingRisk = true,
                    SprClass = BlastabilityMapper.ChargeDemandFromRockClass(4),
                    DrillingEquipment = DrillingEquipment.BoomJumbo, HoleDiameter = 45, EmptyHoleDiameter = 102,
                    MaxPracticalDepth = 3.5, CutMethod = CutMethod.BurnParallel, BlastDesignMethod = BlastDesignMethod.NTNU,
                    ExplosiveSnapshot = Emulsion(32), DetonatorSystem = DetonatorSystem.NonElectric,
                    DelayInterval = 25, MaxChargePerDelay = 20
                };
                Confirm(input);
                return input;
            }),

        new("T3", "Adit — Mid-Himalaya Schist (Class III, Jackhammer, V-cut)",
            "Schist, Class III (Q~3, RMR~50), damp. Jackhammer, 38 mm holes, max 2.4 m depth, V-cut " +
            "(Holmberg/Langefors). Emulsion 32 mm, MS+LP. Advance 1.5 m (<= 0.5*W, V-cut advance limit).",
            $"{ClassMappingCitation}; V-cut advance <= 0.5*W (Langefors/Holmberg practical limit)",
            3.8, 3.8,
            () =>
            {
                DesignInput input = new()
                {
                    ProjectName = "Access Adit", TunnelName = "Adit",
                    GeometryType = GeometryType.DShapeTunnel, Width = 3.8, Height = 3.8, ArchRadius = 2.2,
                    Advance = 1.5, RockMassQualityClass = 3, RockMassQualityBasis = "Q",
                    QValue = 3, RMR = 50, RockType = RockType.Schist, WeatheringGrade = WeatheringGrade.SlightlyWeathered,
                    Groundwater = GroundwaterCondition.Damp, IsFoliated = true,
                    SprClass = BlastabilityMapper.ChargeDemandFromRockClass(3),
                    DrillingEquipment = DrillingEquipment.Jackhammer, HoleDiameter = 38, MaxPracticalDepth = 2.4,
                    CutMethod = CutMethod.Wedge, BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
                    ExplosiveSnapshot = Emulsion(32), DetonatorSystem = DetonatorSystem.NonElectric,
                    DelayInterval = 25, MaxChargePerDelay = 15
                };
                Confirm(input);
                return input;
            }),

        new("T4", "Small gallery — Siwalik/weak rock (Class V, Jackhammer, V-cut short)",
            "Mudstone/sandstone, highly weathered, Class V (Q~0.05), wet-dripping, squeezing flag. " +
            "Jackhammer, 38 mm holes, V-cut. Wet-hole emulsion 25/32 mm, MS+LP. Advance 1.2 m - short-round " +
            "warnings active (very poor ground, DoED Class V charging basis).",
            $"{ClassMappingCitation} (Class V); DoED Table 6-9 Class V charging basis for very poor ground",
            3.0, 2.8,
            () =>
            {
                DesignInput input = new()
                {
                    ProjectName = "Drainage Gallery", TunnelName = "Small gallery",
                    GeometryType = GeometryType.CircularTunnel, Width = 3.0, Height = 2.8, ArchRadius = 1.5,
                    Advance = 1.2, RockMassQualityClass = 5, RockMassQualityBasis = "Q",
                    QValue = 0.05, RockType = RockType.Other, WeatheringGrade = WeatheringGrade.HighlyWeathered,
                    Groundwater = GroundwaterCondition.Dripping, SqueezingRisk = true,
                    SprClass = BlastabilityMapper.ChargeDemandFromRockClass(5),
                    DrillingEquipment = DrillingEquipment.Jackhammer, HoleDiameter = 38, MaxPracticalDepth = 2.0,
                    CutMethod = CutMethod.Wedge, BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
                    ExplosiveSnapshot = Emulsion(25), DetonatorSystem = DetonatorSystem.NonElectric,
                    DelayInterval = 25, MaxChargePerDelay = 10
                };
                Confirm(input);
                return input;
            }),

        new("T5", "Large HRT/CAV — Quartzite/Granite (Class I, Boomer, Parallel)",
            "Quartzite, fresh, Class I (Q~50, RMR~85), dry. Boom jumbo, 45 mm holes (51 mm option noted " +
            "separately), 102 mm relief x2 (auto), parallel/NTNU cut. Emulsion 32 mm, MS+LP; PPV limit set " +
            "to the software default (25 mm/s) - NOTE: no citable lined-tunnel-specific PPV limit exists in " +
            "this codebase's sources (VibrationLimitCatalog explicitly lists \"Lined tunnel\" as an omitted " +
            "entry after checking IS 4880 Part II and DoED Table 4-2) - this is a disclosed engineering " +
            "default, not a citation, and must be reviewed against the actual project's vibration criteria. " +
            "Advance 3.5 m (relief-capped for the larger relief-hole set).",
            $"{ClassMappingCitation} (Class I); relief-hole sizing per NtnuMethodEngine auto-count",
            10.0, 8.0,
            () =>
            {
                DesignInput input = new()
                {
                    ProjectName = "Powerhouse Cavern Approach", TunnelName = "Large HRT/CAV",
                    GeometryType = GeometryType.HorseshoeTunnel, Width = 10.0, Height = 8.0, ArchRadius = 5.0,
                    Advance = 3.5, RockMassQualityClass = 1, RockMassQualityBasis = "Q",
                    QValue = 50, RMR = 85, RockType = RockType.Quartzite, WeatheringGrade = WeatheringGrade.Fresh,
                    Groundwater = GroundwaterCondition.Dry,
                    SprClass = BlastabilityMapper.ChargeDemandFromRockClass(1),
                    DrillingEquipment = DrillingEquipment.BoomJumbo, HoleDiameter = 45, EmptyHoleDiameter = 102,
                    EmptyHoleCount = 0, MaxPracticalDepth = 5.0, CutMethod = CutMethod.BurnParallel,
                    BlastDesignMethod = BlastDesignMethod.NTNU, ExplosiveSnapshot = Emulsion(32),
                    DetonatorSystem = DetonatorSystem.NonElectric, DelayInterval = 25, MaxChargePerDelay = 25,
                    PpvLimit = 25 // disclosed default - see template Citation/Description, not a lined-tunnel citation
                };
                Confirm(input);
                return input;
            }),

        new("T6", "Circular shaft — Gneiss (Class III, Shaft drill, Parallel rings)",
            "Gneiss, Class III, damp. Shaft drill, 45 mm holes, shaft-sinking geometry, parallel rings " +
            "(CutMethod.ShaftSpecific). Emulsion 32 mm, MS+LP. Advance 2.0 m.",
            $"{ClassMappingCitation} (Class III, no measured Q/RMR - engineer-selected class per input model)",
            4.0, 4.0,
            () =>
            {
                DesignInput input = new()
                {
                    ProjectName = "Shaft", TunnelName = "Circular shaft",
                    GeometryType = GeometryType.CircularShaft, Width = 4.0, Height = 4.0, ArchRadius = 2.0,
                    Advance = 2.0, RockMassQualityClass = 3, RockMassQualityBasis = "Direct",
                    RockMassQualityOverrideReason = "Shaft template default - no face Q/RMR logging available at template selection time.",
                    RockType = RockType.Gneiss, WeatheringGrade = WeatheringGrade.SlightlyWeathered,
                    Groundwater = GroundwaterCondition.Damp,
                    SprClass = BlastabilityMapper.ChargeDemandFromRockClass(3),
                    DrillingEquipment = DrillingEquipment.ShaftDrill, HoleDiameter = 45, MaxPracticalDepth = 3.0,
                    CutMethod = CutMethod.ShaftSpecific, BlastDesignMethod = BlastDesignMethod.NTNU,
                    ExplosiveSnapshot = Emulsion(32), DetonatorSystem = DetonatorSystem.NonElectric,
                    DelayInterval = 25, MaxChargePerDelay = 20
                };
                Confirm(input);
                return input;
            })
    ];
}
