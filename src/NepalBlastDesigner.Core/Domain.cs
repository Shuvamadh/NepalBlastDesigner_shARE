using System.Globalization;

namespace NepalBlastDesigner.Core;

public enum GeometryType
{
    HorseshoeTunnel,
    DShapeTunnel,
    CircularTunnel,
    RectangularTunnel,
    CircularShaft,
    RectangularShaft,
    CustomPolyline,
    DSectionTunnel,
    ModifiedHorseshoeTunnel,
    CircularHorseshoeTunnel,
    CurvedHorseshoeTunnel
}
public enum ExcavationMethod { FullFace, TopHeadingAndBench, PilotAndSlash, ShaftSinking }
public enum RockType { Gneiss, Schist, Quartzite, Phyllite, Slate, Limestone, Dolomite, Granite, Amphibolite, Mixed, Other }
public enum WeatheringGrade { Fresh, SlightlyWeathered, ModeratelyWeathered, HighlyWeathered, CompletelyWeathered, Residual }
public enum GroundwaterCondition { Dry, Damp, Wet, Dripping, Flowing }
public enum DrillingEquipment { BoomJumbo, Jackhammer, ShaftDrill, WagonDrill, Other }
/// <summary>Cut type. SmallReliefParallel (appended so saved numeric values keep their meaning) is a
/// parallel-hole (cylinder) cut whose uncharged relief holes are drilled with the same bit as the
/// charged holes, for sites without a reamer (Langefors &amp; Kihlstrom 1978 ch. 8).</summary>
public enum CutMethod { Auto, BurnParallel, Wedge, Pyramid, Fan, ShaftSpecific, SmallReliefParallel }
/// <summary>V-cut drilling style. NepalField = near-parallel field V (close collars, ~85 deg to face,
/// full round depth) as drawn in the owner's Nepali project designs; WideApex = textbook V with
/// apex >= 60 deg (Holmberg 1982; Olofsson 1990). Auto = NepalField below 25 m2 face area.</summary>
public enum VCutStyle { Auto, NepalField, WideApex }
public enum DetonatorSystem { Electric, NonElectric, Electronic }
public enum BlastDesignMethod { NepalAdaptive, NTNU, LangeforsKihlstrom, HolmbergPersson, Konya, SwedishEmpirical, DoEDNepal, ZareBrulandComparison, UserDefined }
public enum ExplosiveType { CartridgeEmulsion, Slurry, GelatinDynamite, ANFO, BulkEmulsion, Permitted, Other }
public enum HoleGroupType { Cut, Empty, Stoping, Contour, Lifter, Auxiliary }
/// <summary>Contour (perimeter) hole charging basis. DoedPractice = DoED Roof rule (Tables 3-26/3-27,
/// bottom qf/L6 + column 0.36*qf). SmoothBlasting = decoupled/spaced full-column string charge,
/// q = max(90*d^2, product minimum), per Persson/Holmberg/Lee 1994 ch.19. Nepal25mmPractice =
/// field-verified 25 mm cartridge contour practice (~0.35-0.40 kg/m, FR-01/shaft references).
/// Auto (default, appended last so saved projects keep their stored values) = SmoothBlasting on every
/// design path (Persson, Holmberg and Lee 1994 ch. 19, q = max(90*d^2, 0.35*qFull) decoupled string;
/// owner decision 2026-12: DoED's 0.36*qf column is 2-3x heavier than smooth-blasting practice).
/// Select DoedPractice explicitly to reproduce the DoED roof rule.</summary>
public enum ContourChargingMode { DoedPractice, SmoothBlasting, Nepal25mmPractice, Auto }
public enum WaterResistance { Poor, Fair, Good, Excellent }
public enum VerificationStatus { DatasheetVerified, SupplierConfirmed, UserDefined, TemplateUnverified, Retired }
public enum ApprovalStatus { Draft, PendingReview, Approved, Superseded, Rejected, Deferred }
public enum WarningSeverity { Info, Warning, Error }
public enum SqueezingClass { None, Low, Moderate, High, Severe }
public enum BlastabilityClass { Easy, Medium, Hard, VeryHard, Blocky, Squeezing }
public enum PerimeterSensitivity { Low, Moderate, High }
public enum PerimeterQuality { Poor, Fair, Good, Excellent }
public enum FragmentationQuality { Fine, Medium, Coarse, Boulder }
public enum DataQualityGrade { A, B, C, D, X }
/// <summary>What a field result is (DAT-2). Production is the default, so a file written before the
/// property existed loads as Production. Only Production results calibrate.</summary>
public enum RecordType { Production, Trial, Excluded }
public enum ConstructionEntityType { Line, Curve, Circle }
// GsiHoekBrown retired as a selectable input model (S9 b, 2026-08-24); member kept for
// backward .nbdproj deserialization only - no UI picker or switch arm references it.
public enum GeologyInputModelType { DirectRockProperties, RmrParameters, QSystemParameters, GsiHoekBrown, ProtodyakonovF, NepalHimalayanPreset, CombinedAdvanced }
/// <summary>NTNU blastability classes (SPR index, Johannessen 1973 qualitative description).</summary>
public enum SprBlastability { Good, Medium, Poor }
/// <summary>Contour quality class of the NTNU closure check (2A-05 sec. 3.31): the necessary number of holes is
/// reduced by up to 5 % for a water tunnel and raised by up to 8 % for contour blasting (smooth walls).</summary>
public enum ContourQualityClass { WaterTunnel, ProductQuality, ContourBlasting }
/// <summary>V6 S7 §4 shape-dialog field. NOT YET consumed by any engine calculation - captured
/// so the requested perimeter-control intent is recorded from click 1, pending the engine wiring
/// that ties it to contour spacing/charge (a later task; do not infer engine behavior from this
/// flag without a citable basis).</summary>
public enum ContourQualityTarget { Normal, Smooth, Presplit }
public enum MethodModel { NtnuModel, SwedishLangefors }

/// <summary>Mesh resolution of the Simulation tab: a numerical-resolution choice, not an engineering value. Does not change the blast design.</summary>
public enum SimulationDetail { Coarse, Normal, Fine }

/// <summary>Which charged holes the Simulation tab loads: only the cut group, cut plus stoping, or every charged hole. A numerical-scope choice for quicker checks; does not change the blast design.</summary>
public enum SimulationScope { WholeRound, CutAndStoping, CutOnly }

/// <summary>Outer model boundary of the simulation: non-reflecting (waves leave) or fixed (all displacements held, waves reflect).</summary>
public enum SimulationOuterBoundary { NonReflecting, Fixed }

public sealed class AppProject
{
    public string ProjectName { get; set; } = "Nepal Hydropower Project";
    public string TunnelName { get; set; } = "Headrace Tunnel";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime ModifiedAt { get; set; } = DateTime.Now;
    public ProjectSettings Settings { get; set; } = new();
}

public sealed class ProjectSettings
{
    public string OrganizationName { get; set; } = "";
    public string ProjectCode { get; set; } = "";
    public string Location { get; set; } = "";
    public string OwnerClient { get; set; } = "";
    public string Contractor { get; set; } = "";
    public string Designer { get; set; } = "";
    public string UnitSystem { get; set; } = "Metric";
    public string LengthUnit { get; set; } = "meters";
    public string StressUnit { get; set; } = "MPa";
    public string MassUnit { get; set; } = "kg";
    public string TimeUnit { get; set; } = "seconds";
    public string CoordinateSystem { get; set; } = "Project Grid";
    public double DefaultOriginX { get; set; } = 500000;
    public double DefaultOriginY { get; set; } = 3100000;
    public double DefaultOriginZ { get; set; } = 1000;
    public double DefaultAzimuthDegrees { get; set; } = 90;
    public double DefaultGradientPercent { get; set; }
    public GeometryType DefaultGeometryType { get; set; } = GeometryType.HorseshoeTunnel;
    public double DefaultWidth { get; set; } = 6.2;
    public double DefaultHeight { get; set; } = 6.5;
    public double DefaultAdvance { get; set; } = 3.0;
    public DrillingEquipment DefaultDrillingEquipment { get; set; } = DrillingEquipment.BoomJumbo;
    public BlastDesignMethod DefaultBlastDesignMethod { get; set; } = BlastDesignMethod.NTNU;
    public CutMethod DefaultCutMethod { get; set; } = CutMethod.Auto;
    public DetonatorSystem DefaultDetonatorSystem { get; set; } = DetonatorSystem.NonElectric;
    public string DefaultPpvStructurePreset { get; set; } = "Surface dwelling / nearby infrastructure or utilities | 90-1500 m";
    public double DefaultPpvSiteConstantK { get; set; } = 700;
    public double DefaultPpvAttenuationAlpha { get; set; } = 1.6;
    public double DefaultVibrationDistance { get; set; } = 100;
    public double DefaultPpvLimit { get; set; } = 50;
    public double DefaultMaxChargePerDelay { get; set; } = 25;
    public bool RequireEngineerApprovalForExports { get; set; } = true;
    public bool IncludeDecisionSupportJson { get; set; } = true;
    public string DrawingSheetSize { get; set; } = "A1 Landscape";
    public string DrawingScale { get; set; } = "Auto Fit";
    public string ReportLanguage { get; set; } = "English";
    public bool EnableLocalLearning { get; set; } = true;
    public int MinimumCalibrationRounds { get; set; } = 5;
    public bool AllowAnonymizedExport { get; set; } = false;
    public string Notes { get; set; } = "";
}

public sealed class ConstructionPoint
{
    public double X { get; set; }
    public double Y { get; set; }

    public ConstructionPoint()
    {
    }

    public ConstructionPoint(double x, double y)
    {
        X = x;
        Y = y;
    }
}

public sealed class ConstructionEntity
{
    public ConstructionEntityType Type { get; set; }
    public List<ConstructionPoint> Points { get; set; } = [];
    public string Layer { get; set; } = "CONSTRUCTION";
    public string Notes { get; set; } = "";
}

public sealed class DesignInput
{
    /// <summary>Deep copy (DAT-3): the one clone used by the engine, the UI binders and the dialogs.</summary>
    public DesignInput Clone() => ProjectJson.DeepClone(this);

    // V4 readiness acknowledgements. Values are persisted with the design basis; changing a
    // related dialog sets its flag, while New Project starts with all five unconfirmed.
    public bool SectionDefinitionConfirmed { get; set; }
    public bool RockMassQualityConfirmed { get; set; }
    public bool DrillingDetailsConfirmed { get; set; }
    public bool ExplosiveDetailsConfirmed { get; set; }
    public bool FiringDetailsConfirmed { get; set; }
    public string ProjectName { get; set; } = "Nepal Hydropower Project";
    public string TunnelName { get; set; } = "Headrace Tunnel";
    public string Chainage { get; set; } = "CH 0+000";
    public double ChainageMeters { get; set; }
    public double OriginX { get; set; } = 500000;
    public double OriginY { get; set; } = 3100000;
    public double OriginZ { get; set; } = 1000;
    public double AzimuthDegrees { get; set; } = 90;
    public double GradientPercent { get; set; }
    public DateTime DesignDate { get; set; } = DateTime.Today;
    public string DrawingNo { get; set; } = "DB-001";
    public string Revision { get; set; } = "A";
    public string PreparedBy { get; set; } = "Design Engineer";
    public string CheckedBy { get; set; } = "Reviewer";
    public string ApprovedBy { get; set; } = "";
    public GeometryType GeometryType { get; set; } = GeometryType.HorseshoeTunnel;
    public double Width { get; set; } = 6.2;
    public double Height { get; set; } = 6.5;
    public double ArchRadius { get; set; }
    public double SidewallHeight { get; set; }
    public double InvertDish { get; set; }
    public double SidewallRadius { get; set; }
    public bool FlatInvert { get; set; } = true;
    public double Advance { get; set; } = 3.0;
    /// <summary>Requested perimeter-control intent from the shape dialog (V6 S7 §4). Not yet
    /// consumed by the charging engine - see <see cref="ContourQualityTarget"/>.</summary>
    public ContourQualityTarget ContourQualityTargetSetting { get; set; } = ContourQualityTarget.Normal;
    public double OverbreakAllowance { get; set; } = 0.1;
    /// <summary>Mesh resolution of the Simulation tab. Read only by the simulation; changes no design output. Old files without it load as Normal.</summary>
    public SimulationDetail SimulationDetail { get; set; } = SimulationDetail.Normal;
    // ---- Simulation options (read only by the Simulation tab; none changes a design output; old files load the defaults) ----
    /// <summary>Which charged holes are loaded in the simulation (default whole round).</summary>
    public SimulationScope SimulationScope { get; set; } = SimulationScope.WholeRound;
    /// <summary>Rise time constant of the borehole pressure pulse, microseconds.</summary>
    public double SimulationPulseRiseTimeUs { get; set; } = 50.0;
    /// <summary>Decay time constant of the borehole pressure pulse, microseconds.</summary>
    public double SimulationPulseDecayTimeUs { get; set; } = 1000.0;
    /// <summary>Decoupling exponent gamma in the pressure reduction (d_c/d_h)^(2 gamma).</summary>
    public double SimulationDecouplingGamma { get; set; } = 1.2;
    /// <summary>Dynamic increase factor on the tensile strength (strain-rate effect); 1.0 = static strength.</summary>
    public double SimulationTensileDif { get; set; } = 1.0;
    /// <summary>Simulated time after each distinct charged delay, ms.</summary>
    public double SimulationWindowAfterDelayMs { get; set; } = 10.0;
    /// <summary>Outer model boundary condition.</summary>
    public SimulationOuterBoundary SimulationOuterBoundary { get; set; } = SimulationOuterBoundary.NonReflecting;
    public ExcavationMethod ExcavationMethod { get; set; } = ExcavationMethod.FullFace;
    public RockType RockType { get; set; } = RockType.Gneiss;
    public GeologyInputModelType GeologyInputModelType { get; set; } = GeologyInputModelType.CombinedAdvanced;
    public string GeologyProfileName { get; set; } = "Default geology model";
    public string LithologyDescription { get; set; } = "";
    public WeatheringGrade WeatheringGrade { get; set; } = WeatheringGrade.SlightlyWeathered;
    public double RockDensityGcm3 { get; set; } = 2.7;
    public double TensileStrengthMpa { get; set; } = 5.5;
    public double YoungsModulusGpa { get; set; } = 25;
    public double PoissonsRatio { get; set; } = 0.25;
    public double PWaveVelocityMS { get; set; }
    public double Mi { get; set; } = 10;
    public double DisturbanceFactorD { get; set; }
    public double UCS { get; set; } = 80;
    public double ProtodyakonovF { get; set; } = 8;
    public double RMR { get; set; } = 55;
    public double QValue { get; set; } = 4;
    /// <summary>
    /// Owner-defined rock-mass quality class I-VI used by the V4 workflow. Zero means resolve
    /// the class from Q/RMR. Class VI uses the Class V DoED powder-factor row and escalated review.
    /// </summary>
    public int RockMassQualityClass { get; set; }
    /// <summary>ENG-28: which input governs the charge demand (see <see cref="RockBasis"/>): "Q", "RMR",
    /// "Direct" (rock class I-VI), "Blastability" (SprClass chosen directly), or "" for old project files
    /// (class, then Q, then RMR). The other inputs are checked against it, never used to overwrite it.</summary>
    public string RockMassQualityBasis { get; set; } = "";
    /// <summary>Required reason text when the engineer overrides the Q/RMR-resolved class
    /// with a direct Class I-VI pick in the Rock Mass Quality dialog. V6 S7 §5.2.</summary>
    public string RockMassQualityOverrideReason { get; set; } = "";
    public double RQD { get; set; } = 65;
    public double Jn { get; set; } = 6;
    public double Jr { get; set; } = 2;
    public double Ja { get; set; } = 2;
    public double Jw { get; set; } = 1;
    public double SRF { get; set; } = 2.5;
    public double JointSpacing { get; set; } = 0.7;
    public double JointPersistenceM { get; set; } = 3.0;
    public double JointApertureMm { get; set; } = 1.0;
    public string JointRoughness { get; set; } = "Slightly rough";
    public string JointInfilling { get; set; } = "None";
    public double DominantDipDirectionDeg { get; set; } = double.NaN;
    public double DominantDipAngleDeg { get; set; } = double.NaN;
    public double DominantStructureWeight { get; set; } = 1.0;
    public int MajorLithologicalContacts { get; set; }
    public GroundwaterCondition Groundwater { get; set; } = GroundwaterCondition.Damp;
    public bool IsFoliated { get; set; } = true;
    public bool SqueezingRisk { get; set; }
    public string GeologyNotes { get; set; } = "";
    public DrillingEquipment DrillingEquipment { get; set; } = DrillingEquipment.BoomJumbo;
    public BlastDesignMethod BlastDesignMethod { get; set; } = BlastDesignMethod.NTNU;
    /// <summary>Default 45 mm: standard jumbo/jackhammer practice in Nepali hydropower tunnels.</summary>
    public double HoleDiameter { get; set; } = 45;
    public double EmptyHoleDiameter { get; set; } = 102;
    /// <summary>Number of uncharged relief holes in the parallel cut. 0 = auto from diameter.</summary>
    public int EmptyHoleCount { get; set; }
    /// <summary>NTNU blastability class (SPR). The single geology input that drives pattern density.</summary>
    public SprBlastability SprClass { get; set; } = SprBlastability.Medium;
    /// <summary>Drilling crew skill level of the NTNU 2A-05 kbl inset (Figs. 3.10/3.11): drives the drilled-length
    /// correction of burden/spacing and the closure check. Medium = mean of the plotted Low and High curves.</summary>
    public DrillingSkillLevel SkillLevel { get; set; } = DrillingSkillLevel.Medium;
    /// <summary>Contour quality class of the NTNU closure check (2A-05 sec. 3.31). Default ProductQuality: factor 1.00,
    /// the assumption of the 2A-05 curves themselves (roadmap OD-6 recommendation).</summary>
    public ContourQualityClass ContourQuality { get; set; } = ContourQualityClass.ProductQuality;
    public double MaxPracticalDepth { get; set; } = 4.5;
    public double CollaringErrorM { get; set; } = 0.03;
    public double AngularDeviationMPerM { get; set; } = 0.02;
    public double BoundaryClearanceM { get; set; } = 0.4;
    public double VCutAngleAxisDeg { get; set; } = 25;
    public VCutStyle VCutStyle { get; set; } = VCutStyle.Auto;
    public double DrillingAccuracyPercent { get; set; } = 2.5;
    public double LookoutAngle { get; set; } = 2;
    public int ExplosiveProductId { get; set; }
    public ExplosiveProduct ExplosiveSnapshot { get; set; } = ExplosiveProduct.UserDefined();
    /// <summary>DAT-6: copy of the detonator series (MS and LP, shipped ones only) the design uses, so a library update
    /// never changes the delay times of a saved design. Filled by <see cref="DetonatorSeriesCatalog.Pin"/>.</summary>
    public List<DetonatorSeriesDefinition> DetonatorSeriesSnapshot { get; set; } = [];
    /// <summary>ENG-23: optional per-zone product (and bottom product) overrides. Empty = every zone
    /// uses <see cref="ExplosiveSnapshot"/>. Old project files without it load as empty.</summary>
    public List<ZoneCharging> ZoneChargingPlan { get; set; } = [];
    public double CouplingRatio { get; set; } = 0.71;
    public double StemLength { get; set; } = 0.8;
    public double CutChargeMultiplier { get; set; } = 1.0;
    public double StopingChargeMultiplier { get; set; } = 1.0;
    public double ContourChargeMultiplier { get; set; } = 1.0;
    public ContourChargingMode ContourChargingMode { get; set; } = ContourChargingMode.Auto;
    public double LifterChargeMultiplier { get; set; } = 1.0;
    public DetonatorSystem DetonatorSystem { get; set; } = DetonatorSystem.NonElectric;
    /// <summary>Time between cut holes on the MS series, ms (ENG-17b). 0 = method default (NTNU parallel cut 50 ms, V-cut 75 ms).
    /// Allowed explicit values 50, 75 or 100 (multiples of the 25 ms MS step inside NTNU 2A-05 sec. 5.11's 50-100 ms band).</summary>
    public int CutIntervalMs { get; set; }
    /// <summary>[retired UI-6 2026-09-24; kept so old project files load] Delay times now always
    /// come from DetonatorCatalog (MS 25 ms/number, LP 250 ms/number) via DetonatorPlanEngine, not
    /// from this nominal interval. No live code path reads this for delay-time computation.</summary>
    public double DelayInterval { get; set; } = 25;
    public double MaxChargePerDelay { get; set; } = 25;
    /// <summary>ENG-21: short-delay (cut) series id from <see cref="DetonatorSeriesCatalog"/>. The generic default keeps today's times.</summary>
    public string MsDetonatorSeriesId { get; set; } = DetonatorSeriesCatalog.GenericMsId;
    /// <summary>ENG-21: long-period series id from <see cref="DetonatorSeriesCatalog"/>. The generic default keeps today's times.</summary>
    public string LpDetonatorSeriesId { get; set; } = DetonatorSeriesCatalog.GenericLpId;
    /// <summary>Custom MS series typed from the supplier datasheet, "number=ms" pairs, e.g. "1=25, 2=50".</summary>
    public string CustomMsSeriesDefinition { get; set; } = "";
    /// <summary>Custom LP series typed from the supplier datasheet, "number=ms" pairs, e.g. "1=100, 2=200".</summary>
    public string CustomLpSeriesDefinition { get; set; } = "";
    /// <summary>When true the firing plan uses only the delay numbers listed in the site stock fields.</summary>
    public bool UseSiteDelayStock { get; set; }
    /// <summary>MS delay numbers available on site, e.g. "1-10, 12, 15". Empty = every number of the series.</summary>
    public string SiteStockMsNumbers { get; set; } = "";
    /// <summary>LP delay numbers available on site, e.g. "1-12". Empty = every number of the series.</summary>
    public string SiteStockLpNumbers { get; set; } = "";
    /// <summary>Drill rig picked from <see cref="DrillRigCatalog"/>; empty = no catalogue rig (manual entry).</summary>
    public string DrillRigId { get; set; } = "";
    /// <summary>Rock entry picked from <see cref="RockCatalog"/>; empty = properties entered by hand.</summary>
    public string RockCatalogId { get; set; } = "";
    public double VibrationDistance { get; set; } = 100;
    public double PpvSiteConstantK { get; set; } = 700;
    public double PpvAttenuationAlpha { get; set; } = 1.6;
    public double PpvLimit { get; set; } = 25;
    public double MuckingOversizeLimitM { get; set; } = 0.6;
    public double DamageCriticalPpvMms { get; set; } = 800;
    /// <summary>Holmberg-Persson near-field coefficient k. PPV is evaluated in m/s.</summary>
    public double DamagePpvConstantK { get; set; } = 0.7;
    /// <summary>Holmberg-Persson charge exponent a for the segmented cylindrical-charge model.</summary>
    public double DamagePpvExponentA { get; set; } = 0.7;
    /// <summary>Holmberg-Persson distance exponent b for the segmented cylindrical-charge model.</summary>
    public double DamagePpvExponentB { get; set; } = 1.5;
    /// <summary>Numerical segment length used to integrate the cylindrical charge.</summary>
    public double DamageChargeSegmentLengthM { get; set; } = 0.05;
    public CutMethod CutMethod { get; set; } = CutMethod.Auto;

    public double FaceCenterX()
    {
        double az = AzimuthDegrees * Math.PI / 180.0;
        return OriginX + ChainageMeters * Math.Sin(az);
    }

    public double FaceCenterY()
    {
        double az = AzimuthDegrees * Math.PI / 180.0;
        return OriginY + ChainageMeters * Math.Cos(az);
    }

    public double FaceCenterZ() => OriginZ + ChainageMeters * GradientPercent / 100.0;
}

public sealed class ExplosiveProduct
{
    public int Id { get; set; }
    public string Manufacturer { get; set; } = "User Defined";
    public string ProductName { get; set; } = "Site explosive";
    public ExplosiveType ExplosiveType { get; set; } = ExplosiveType.CartridgeEmulsion;
    public double Density { get; set; } = 1150;
    public double CartridgeDiameter { get; set; } = 32;
    public double CartridgeLength { get; set; } = 250;
    public double CartridgeMass { get; set; } = 0.25;
    public double VOD { get; set; } = 4500;
    public double SpecificEnergy { get; set; } = 3.2;
    public double GasVolume { get; set; } = 900;
    public double RWS { get; set; } = 80;
    public double RBS { get; set; } = 100;
    public WaterResistance WaterResistance { get; set; } = WaterResistance.Good;
    public string FumesClass { get; set; } = "Check datasheet";
    public bool WetHoleSuitable { get; set; } = true;
    public bool UndergroundSuitable { get; set; } = true;
    public string DatasheetReference { get; set; } = "User-defined values";
    public string DatasheetDate { get; set; } = "";
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.UserDefined;
    public string Notes { get; set; } = "";
    public bool IsUserDefined { get; set; } = true;
    // DAT-9: the remaining fields of EXPLOSIVE_DATABASE_STANDARD.md and the audit fields of plan 7.3. 0 or empty = not given.
    /// <summary>Critical diameter, mm, when the datasheet gives one.</summary>
    public double CriticalDiameterMm { get; set; }
    /// <summary>Smallest recommended hole diameter, mm, when the datasheet gives one.</summary>
    public double MinHoleDiameterMm { get; set; }
    public string ShelfLifeAndStorage { get; set; } = "";
    public string Supplier { get; set; } = "";
    public string CountryOfManufacture { get; set; } = "";
    public string DatasheetRevision { get; set; } = "";
    /// <summary>Who entered the row, and when (ISO date).</summary>
    public string EnteredBy { get; set; } = "";
    public string EnteredOn { get; set; } = "";
    /// <summary>The second person who checked the values against the datasheet page.</summary>
    public string CheckedBy { get; set; } = "";

    public static ExplosiveProduct UserDefined() => new();

    public override string ToString() => $"{Manufacturer} - {ProductName}";
}

public sealed class NepalRockUnit
{
    public int Id { get; set; }
    public string GeologicalUnit { get; set; } = "Project rock unit";
    public RockType RockType { get; set; } = RockType.Other;
    public WeatheringGrade WeatheringGrade { get; set; } = WeatheringGrade.SlightlyWeathered;
    public double UCS { get; set; }
    public double RMR { get; set; }
    public double QValue { get; set; }
    public double RQD { get; set; }
    public double JointSpacing { get; set; }
    public GroundwaterCondition Groundwater { get; set; } = GroundwaterCondition.Damp;
    public bool IsFoliated { get; set; } = true;
    public bool SqueezingRisk { get; set; }
    public string SourceReference { get; set; } = "Project database";
    public string Notes { get; set; } = "";

    public override string ToString() =>
        $"{GeologicalUnit} | {RockType} | RMR {RMR:F0} | Q {QValue:F2} | UCS {UCS:F0} MPa";
}

public sealed class BlastDesign
{
    public DesignInput Input { get; init; } = new();
    public BlastPattern Pattern { get; init; } = new();
    public double FaceArea { get; init; }
    public double ExcavationVolume { get; init; }
    public int TotalHoles { get; init; }
    public double TotalDrillingMetres { get; init; }
    public double TotalExplosiveKg { get; init; }
    public double SpecificCharge { get; init; }
    public double SpecificDrilling { get; init; }
    /// <summary>Specific hole (hole/m3) - FR-01-style summary strip metric, FABLE5 P8.</summary>
    public double SpecificHole { get; init; }
    /// <summary>Charge concentration (kg/m) = total explosive / total drilled metres - FR-01-style
    /// summary strip metric, FABLE5 P8. Distinct from per-zone linear charge concentrations
    /// traced in ChargingModule; this is the round-wide average.</summary>
    public double ChargeConcentration { get; init; }
    public double MaxChargePerDelayActual { get; init; }
    public double PpvEstimate { get; init; }
    public bool IsPpvWithinLimit => PpvLimit <= 0 || PpvEstimate <= PpvLimit;
    public double PpvLimit { get; init; }
    public CutMethod CutMethodUsed { get; init; }
    public MethodModel MethodModel { get; init; }
    public CutRecommendationResult CutRecommendation { get; init; } = new();
    public GeologyDesignBasis GeologyBasis { get; init; } = new();
    public DrillingLengthLimitResult DrillingLengthLimit { get; init; } = new();
    public LookoutAngleResult LookoutAngleResult { get; init; } = new();
    public PredictedOutcomes PredictedOutcomes { get; set; } = new();
    public List<DesignWarning> Warnings { get; init; } = [];
    /// <summary>Step-by-step record of every calculated design value with formula and published source.</summary>
    public List<DesignTraceEntry> MethodTrace { get; init; } = [];
    public bool IsComputed { get; init; }
    public DateTime ComputedAt { get; init; } = DateTime.Now;
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.Draft;
    /// <summary>EXP-5: who set the status, when, and why. Read through <see cref="DesignApproval"/>, not directly.</summary>
    public string ApprovalBy { get; set; } = "";
    public DateTime? ApprovalDate { get; set; }
    public string ApprovalNote { get; set; } = "";
    /// <summary>EXP-5: copy of ProjectSettings.RequireEngineerApprovalForExports, so every exporter sees the project's rule.</summary>
    public bool RequiresApproval { get; set; } = true;
    /// <summary>UI-21: true once the hole list was edited by hand after Compute (old project files load as false).</summary>
    public bool HasManualEdits { get; init; }
}

public sealed class BlastPattern
{
    public List<BlastHole> Holes { get; init; } = [];
}

public sealed class BlastHole
{
    public string HoleId { get; set; } = "";
    public HoleGroupType Group { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double RealX { get; set; }
    public double RealY { get; set; }
    public double RealZ { get; set; }
    public double BottomX { get; set; }
    public double BottomY { get; set; }
    public double BottomAdvance { get; set; }
    public double BottomRealX { get; set; }
    public double BottomRealY { get; set; }
    public double BottomRealZ { get; set; }
    public double Length { get; set; }
    public double Diameter { get; set; }
    public double Angle { get; set; }
    public double ChargeKg { get; set; }
    public double BottomChargeKg { get; set; }
    public double ColumnChargeKg { get; set; }
    public double BottomChargeLength { get; set; }
    public double ColumnChargeLength { get; set; }
    public double BottomCartridgeCount { get; set; }
    public double ColumnCartridgeCount { get; set; }
    public string ChargeCombinationId { get; set; } = "";
    public int DelayNumber { get; set; }
    public double DelayTimeMs { get; set; }
    /// <summary>Interval number of the actual detonator series (e.g. 3 for MS-3, 7 for LP-7).</summary>
    public int DetonatorIntervalNumber { get; set; }
    /// <summary>Which detonator series this hole's DetonatorIntervalNumber belongs to; used to
    /// recompute DelayTimeMs from DetonatorCatalog when DelayNumber/interval is edited after
    /// generation (e.g. from the hole editor or schedule grid).</summary>
    public DetonatorSeries DetonatorSeries { get; set; } = DetonatorSeries.ShortDelayMs25;
    /// <summary>Drawing label per Nepal/India convention: plain number for MS (cut), Roman numeral for LP.</summary>
    public string DetonatorLabel { get; set; } = "";
    /// <summary>
    /// Contour-parallel production-ring index. Zero is the row nearest contour;
    /// positive values run inward from the row-nearest ring. Non-production holes use -1.
    /// </summary>
    public int ProductionRingIndex { get; set; } = -1;
    /// <summary>Stable ring role used by layout, delay planning, drawing and verification.</summary>
    public string ProductionRingRole { get; set; } = "";
    /// <summary>Normal offset of the generating ring from the excavation profile, metres.</summary>
    public double ProductionRingOffsetM { get; set; }
    /// <summary>Deterministic equal-arc station order on the production ring.</summary>
    public int ProductionRingStation { get; set; } = -1;
    /// <summary>True for the innermost ring truncated at the cut-envelope shoulders.</summary>
    public bool ProductionRingIsPartial { get; set; }
    /// <summary>Target equal-arc spacing for this ring, metres.</summary>
    public double ProductionRingTargetSpacingM { get; set; }
    /// <summary>Achieved equal-arc station spacing before cut/clearance substitution, metres.</summary>
    public double ProductionRingAchievedSpacingM { get; set; }
    /// <summary>
    /// Fraction of designed ring stations occupied by this ring or by an existing charged-zone
    /// collar that prevents a duplicate at the same station.
    /// </summary>
    public double ProductionRingCoverageRatio { get; set; }
    public double StemLength { get; set; }
    public string Remarks { get; set; } = "";
    public bool IsManual { get; set; }
    public bool IsEmpty => Group == HoleGroupType.Empty;
}

public sealed class CutRecommendationResult
{
    public CutMethod RecommendedMethod { get; set; } = CutMethod.BurnParallel;
    public double Score { get; set; }
    public string Reason { get; set; } = "";
    public List<CutScore> Scores { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public sealed record CutScore(CutMethod Method, double Score, string Reason);
public sealed record DesignWarning(string Code, WarningSeverity Severity, string Message, string Recommendation);

/// <summary>One traceable design value: what was calculated, the value, the formula used, and the published source.</summary>
public sealed record DesignTraceEntry(string Item, double Value, string Unit, string Formula, string Source);

public sealed class PredictedOutcomes
{
    public FragmentationPrediction Fragmentation { get; set; } = new();
    public DamagePrediction Damage { get; set; } = new();
    public VibrationPrediction Vibration { get; set; } = new();
}

public sealed class FragmentationPrediction
{
    public double RockFactorA { get; set; }
    public double MeanFragmentXmM { get; set; }
    public double UniformityIndexN { get; set; }
    public double CharacteristicSizeXcM { get; set; }
    public double P50M { get; set; }
    public double P80M { get; set; }
    public double OversizePercent { get; set; }
    public double FinesPercent { get; set; }
}

public sealed class DamagePrediction
{
    public double CutDamageRadiusM { get; set; }
    public double StopingDamageRadiusM { get; set; }
    public double ContourDamageRadiusM { get; set; }
    public double ContourBurdenM { get; set; }
    public double OverbreakIndicator { get; set; }
    public List<GroupDamagePrediction> GroupRadii { get; set; } = [];
}

public sealed class GroupDamagePrediction
{
    public HoleGroupType Group { get; set; }
    public double DamageRadiusM { get; set; }
    public double AverageLinearChargeKgPerM { get; set; }
    public int EvaluatedHoleCount { get; set; }
}

public sealed class VibrationTestRecord
{
    public DateTime TestDate { get; set; } = DateTime.Today;
    public double DistanceM { get; set; }
    public double ChargePerDelayKg { get; set; }
    public double MeasuredPpvMms { get; set; }
    public string Location { get; set; } = "";
    public string Notes { get; set; } = "";
}

public sealed class VibrationRegressionResult
{
    public bool IsValid { get; set; }
    public int RecordCount { get; set; }
    public double SiteConstantK { get; set; }
    public double AttenuationAlpha { get; set; }
    public double RSquared { get; set; }
    public string Message { get; set; } = "";
}

public sealed class VibrationPrediction
{
    public double PpvMms { get; set; }
    public double ReceiverDistanceM { get; set; }
    public double MaxChargePerDelayKg { get; set; }
    public double LimitMms { get; set; }
}

public sealed class ValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = [];
}

public sealed class FieldResult
{
    public int FieldResultId { get; set; }
    public int BlastRoundId { get; set; }
    /// <summary>Id of the DesignSnapshotRecord this result was fired under (DAT-2). Empty in files written
    /// before 1.7: the result is then not bound to a design and is left out of calibration.</summary>
    public string DesignSnapshotId { get; set; } = "";
    public RecordType RecordType { get; set; } = RecordType.Production;
    public DateTime BlastDate { get; set; } = DateTime.Today;
    public string FaceId { get; set; } = "";
    public string Chainage { get; set; } = "";
    public string ContractorCrew { get; set; } = "";
    public string Shift { get; set; } = "";
    public string DrillJumboType { get; set; } = "";
    public int NumberOfBooms { get; set; }
    public string HoleMarkingMethod { get; set; } = "";
    public double DrillingAccuracyRating { get; set; }
    public double AverageHoleDeviation { get; set; }
    public double DrillingTimeHours { get; set; }
    public double ChargingTimeHours { get; set; }
    public double VentilationTimeHours { get; set; }
    public double MuckingTimeHours { get; set; }
    public double SupportTimeHours { get; set; }
    public double TotalCycleTimeHours => DrillingTimeHours + ChargingTimeHours + VentilationTimeHours + MuckingTimeHours + SupportTimeHours;
    public double PlannedAdvance { get; set; }
    public double ActualAdvance { get; set; }
    public double PullEfficiency { get; set; }
    public double MeasuredOverbreak { get; set; }
    public double MeasuredOverbreakLeftWall { get; set; }
    public double MeasuredOverbreakRightWall { get; set; }
    public double MeasuredCrownOverbreak { get; set; }
    // field-data-capture refinement 2026-09-04
    public double MeasuredP50Mm { get; set; }
    public double MeasuredP80Mm { get; set; }
    public bool UnderbreakObserved { get; set; }
    public PerimeterQuality ContourQualityRating { get; set; } = PerimeterQuality.Fair;
    public FragmentationQuality FragmentationRating { get; set; } = FragmentationQuality.Medium;
    public bool ReblastRequired { get; set; }
    public bool AdditionalSupportRequired { get; set; }
    public double PPVMeasured { get; set; }
    // field-data-capture refinement 2026-09-04
    public double PPVMeasuredDistanceM { get; set; }
    public double MaxChargePerDelayActualKg { get; set; }
    public string WaterConditionAfterBlast { get; set; } = "";
    public string FieldRemarks { get; set; } = "";
    public string VerifiedBy { get; set; } = "";
    public DateTime? VerificationDate { get; set; }
    public bool AbnormalEvent { get; set; }
    public string AbnormalEventNotes { get; set; } = "";
    public double TunnelDriveAzimuthDeg { get; set; }
    public double DominantDipDirectionDeg { get; set; } = double.NaN;
    public double DominantDipAngleDeg { get; set; } = double.NaN;
    public string StrikeRelationToTunnel { get; set; } = "";
    public string DipClass { get; set; } = "";
    public string VulnerableSide { get; set; } = "";
    public double AppliedPullFactor { get; set; } = 1.0;
    public double AppliedOverbreakFactor { get; set; } = 1.0;
    public double AppliedCutChargeFactor { get; set; } = 1.0;
    public double AppliedStopingChargeFactor { get; set; } = 1.0;
    public double AppliedContourChargeFactor { get; set; } = 1.0;
    public double AppliedContourSpacingFactor { get; set; } = 1.0;
    // Post-blast consumption reconciliation (FABLE5 P8 item 5; field format reference:
    // FIELD_BLASTING_PATTERN_REFERENCE_NOTES.md backlog item 5 / section 8 "Post-Blasting Record").
    public double IssuedExplosiveKg { get; set; }
    public double UsedExplosiveKg { get; set; }
    public double ReturnedExplosiveKg { get; set; }
    public int IssuedDetonatorsElectric { get; set; }
    public int UsedDetonatorsElectric { get; set; }
    public int ReturnedDetonatorsElectric { get; set; }
    public int IssuedDetonatorsNonElectric { get; set; }
    public int UsedDetonatorsNonElectric { get; set; }
    public int ReturnedDetonatorsNonElectric { get; set; }
    public double ActualDetonatingCordLengthM { get; set; }
}

public sealed class LearningFeatureSnapshot
{
    public int BlastRoundId { get; set; }
    public GeometryType GeometryType { get; set; }
    public double FaceArea { get; set; }
    public RockType RockType { get; set; }
    public WeatheringGrade WeatheringGrade { get; set; }
    public double RQD { get; set; }
    public double RMR { get; set; }
    public double QValue { get; set; }
    public GroundwaterCondition GroundwaterCondition { get; set; }
    public CutMethod CutMethod { get; set; }
    public ExcavationMethod ExcavationMethod { get; set; }
    public DrillingEquipment DrillingEquipment { get; set; }
    public double PlannedAdvance { get; set; }
    public double PlannedSpecificDrilling { get; set; }
    public double PlannedSpecificCharge { get; set; }
    public int TotalHoleCount { get; set; }
    public int WarningCount { get; set; }
    public double TunnelDriveAzimuthDeg { get; set; }
    public double DominantDipDirectionDeg { get; set; } = double.NaN;
    public double DominantDipAngleDeg { get; set; } = double.NaN;
    public string StrikeRelationToTunnel { get; set; } = "";
    public string DipClass { get; set; } = "";
    public string VulnerableSide { get; set; } = "";
    public double AppliedPullFactor { get; set; } = 1.0;
    public double AppliedOverbreakFactor { get; set; } = 1.0;
    public double AppliedContourChargeFactor { get; set; } = 1.0;
    public double AppliedContourSpacingFactor { get; set; } = 1.0;
}

public sealed class CalibrationSuggestion
{
    public int CalibrationSuggestionId { get; set; }
    public int ProjectId { get; set; }
    public int TunnelId { get; set; }
    public string ParameterName { get; set; } = "";
    public double CurrentValue { get; set; }
    public double SuggestedValue { get; set; }
    public string ConfidenceLevel { get; set; } = "Low";
    public int BasedOnRoundCount { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedDate { get; set; } = DateTime.Now;
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.PendingReview;
    public string ApprovedBy { get; set; } = "";
    public DateTime? ApprovalDate { get; set; }
    public string ApprovalNote { get; set; } = "";
}

public static class Format
{
    public static string Number(double value, int digits = 3) =>
        value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
