using System.Globalization;

namespace NepalBlastDesigner.Core;

/// <summary>How an input reaches the design. The engine test
/// <c>InputGuideTests</c> perturbs every input and checks it behaves as its category says.</summary>
public enum InputUse
{
    /// <summary>Changes the hole layout, hole lengths, charges or delays.</summary>
    Pattern,
    /// <summary>Changes design checks, warnings or predictions (vibration, damage,
    /// fragmentation, cut recommendation), but not the hole layout.</summary>
    Checks,
    /// <summary>Places the pattern in project coordinates for drawings and exports.</summary>
    Placement,
    /// <summary>Calculated from other inputs; change the source inputs instead.</summary>
    Derived,
    /// <summary>Printed on drawings, schedules and reports. No calculation reads it.</summary>
    Report,
    /// <summary>Stored with the project for reference. No calculation, drawing or report reads it.</summary>
    RecordOnly,
    /// <summary>No longer read. Kept so older project files still open.</summary>
    Retired,
    /// <summary>Workflow state (dialog confirmed), not an engineering value.</summary>
    Workflow
}

/// <summary>One input as the engineer sees it: label, unit, typical range, help text, and what
/// the calculation does with it.</summary>
public sealed record InputGuideEntry(
    string Key,
    string Label,
    string Unit,
    double? TypicalMin,
    double? TypicalMax,
    InputUse Use,
    string UsedFor,
    string Help)
{
    /// <summary>"Label, unit" as shown in the dialogs; record-only inputs say so in the caption.</summary>
    public string Caption
    {
        get
        {
            string caption = string.IsNullOrEmpty(Unit) ? Label : $"{Label}, {Unit}";
            return Use switch
            {
                InputUse.RecordOnly => caption + " (record only)",
                InputUse.Retired => caption + " (not used)",
                _ => caption
            };
        }
    }

    /// <summary>Typical range as text, or an empty string when the input has none.</summary>
    public string RangeText
    {
        get
        {
            if (TypicalMin is null && TypicalMax is null) return "";
            string unit = string.IsNullOrEmpty(Unit) ? "" : " " + Unit;
            if (TypicalMin is not null && TypicalMax is not null) return $"{Num(TypicalMin.Value)} to {Num(TypicalMax.Value)}{unit}";
            return TypicalMin is not null ? $"at least {Num(TypicalMin.Value)}{unit}" : $"at most {Num(TypicalMax!.Value)}{unit}";
        }
    }

    /// <summary>Full tooltip: help, unit, typical range and how the calculation uses the value.</summary>
    public string Tooltip
    {
        get
        {
            List<string> lines = [Help];
            if (!string.IsNullOrEmpty(Unit)) lines.Add("Unit: " + Unit);
            string range = RangeText;
            if (range.Length > 0) lines.Add("Typical range: " + range);
            lines.Add(DesignInputGuide.UseTitle(Use) + ": " + UsedFor);
            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>True when the value lies outside the typical range (a prompt to check, not an error).</summary>
    public bool IsOutsideTypicalRange(double value) =>
        double.IsFinite(value) && ((TypicalMin is double min && value < min) || (TypicalMax is double max && value > max));

    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>
/// The single list of design inputs: label, unit, typical range, help text and how each one is
/// used. The input dialogs read it for captions and tooltips, so a label, unit or help text is
/// changed here and nowhere else. Keys are <see cref="DesignInput"/> property names, and
/// <c>Explosive.</c> + the <see cref="ExplosiveProduct"/> property name for product data.
/// Typical ranges are guidance for the engineer, not validation limits; the dialogs keep their
/// own hard limits.
/// </summary>
public static class DesignInputGuide
{
    public const string ExplosivePrefix = "Explosive.";

    private const string PatternVCut = "V-cut (wedge) designs only.";

    public static IReadOnlyList<InputGuideEntry> Entries { get; } = Build();

    private static readonly Dictionary<string, InputGuideEntry> ByKey =
        Entries.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);

    public static InputGuideEntry? Find(string? key) =>
        !string.IsNullOrEmpty(key) && ByKey.TryGetValue(key, out InputGuideEntry? entry) ? entry : null;

    public static string UseTitle(InputUse use) => use switch
    {
        InputUse.Pattern => "Sets the pattern",
        InputUse.Checks => "Used in checks and predictions",
        InputUse.Placement => "Positions the pattern",
        InputUse.Derived => "Calculated from other inputs",
        InputUse.Report => "Shown on drawings and reports",
        InputUse.RecordOnly => "Record only, not used in any calculation",
        InputUse.Retired => "No longer used",
        InputUse.Workflow => "Workflow status",
        _ => use.ToString()
    };

    private static List<InputGuideEntry> Build()
    {
        List<InputGuideEntry> e = [];
        void Add(string key, string label, string unit, double? min, double? max, InputUse use, string usedFor, string help) =>
            e.Add(new InputGuideEntry(key, label, unit, min, max, use, usedFor, help));

        // ---- Workflow flags -------------------------------------------------------------
        foreach ((string key, string what) in new[]
        {
            ("SectionDefinitionConfirmed", "tunnel section"),
            ("RockMassQualityConfirmed", "rock mass quality"),
            ("DrillingDetailsConfirmed", "drilling details"),
            ("ExplosiveDetailsConfirmed", "explosive details"),
            ("FiringDetailsConfirmed", "firing details")
        })
        {
            Add(key, $"{char.ToUpperInvariant(what[0])}{what[1..]} confirmed", "", null, null, InputUse.Workflow,
                "readiness checklist only.", $"Set when the {what} dialog is confirmed. A new project starts unconfirmed.");
        }

        // ---- Project and drawing identity ------------------------------------------------
        Add("ProjectName", "Project name", "", null, null, InputUse.Report, "title block, reports and exports.", "Name of the hydropower or tunnel project.");
        Add("TunnelName", "Tunnel / shaft", "", null, null, InputUse.Report, "title block, reports and exports.", "Name of the tunnel, adit or shaft being driven.");
        Add("Chainage", "Chainage label", "", null, null, InputUse.Report, "title block and reports.", "Chainage as printed, for example CH 1+250. The numeric chainage below positions the face.");
        Add("DesignDate", "Design date", "", null, null, InputUse.Report, "title block and reports.", "Date of this design issue.");
        Add("DrawingNo", "Drawing number", "", null, null, InputUse.Report, "title block and exports.", "Drawing register number.");
        Add("Revision", "Revision", "", null, null, InputUse.Report, "title block and exports.", "Drawing revision letter or number.");
        Add("PreparedBy", "Prepared by", "", null, null, InputUse.Report, "title block and reports.", "Engineer who prepared the design.");
        Add("CheckedBy", "Checked by", "", null, null, InputUse.Report, "title block and reports.", "Engineer who checked the design.");
        Add("ApprovedBy", "Approved by", "", null, null, InputUse.Report, "title block and reports.", "Engineer who approved the design for use.");

        // ---- Placement in project coordinates ---------------------------------------------
        Add("ChainageMeters", "Chainage", "m", 0, null, InputUse.Placement, "face position along the alignment (hole coordinates in DXF/CSV).", "Distance of this face from chainage 0 along the tunnel axis.");
        Add("OriginX", "0 chainage X (easting)", "m", null, null, InputUse.Placement, "project-grid hole coordinates in drawings and exports.", "Project-grid easting of chainage 0 on the tunnel axis.");
        Add("OriginY", "0 chainage Y (northing)", "m", null, null, InputUse.Placement, "project-grid hole coordinates in drawings and exports.", "Project-grid northing of chainage 0 on the tunnel axis.");
        Add("OriginZ", "0 chainage Z (elevation)", "m", null, null, InputUse.Placement, "project-grid hole coordinates in drawings and exports.", "Elevation of chainage 0 on the tunnel axis (axis level of the section origin).");
        Add("AzimuthDegrees", "Tunnel drive azimuth", "deg", 0, 360, InputUse.Pattern,
            "project-grid hole coordinates, and the angle between the drive and the dominant joint set, which sets the structural correction of charges, contour spacing and round length.",
            "Bearing of the drive direction, clockwise from grid north.");
        Add("GradientPercent", "Gradient", "%", -15, 15, InputUse.Placement, "face elevation at the chainage above (project-grid Z).", "Tunnel gradient, positive uphill in the drive direction.");

        // ---- Tunnel section --------------------------------------------------------------
        Add("GeometryType", "Section shape", "", null, null, InputUse.Pattern, "section outline, contour and lifter layout.", "Standard section type (horseshoe, D, circular, rectangular, shafts).");
        Add("Width", "Section width", "m", 2, 16, InputUse.Pattern, "section outline, face area and every hole position.", "Excavated width of the design section (theoretical line, without overbreak).");
        Add("Height", "Section height", "m", 2, 16, InputUse.Pattern, "section outline, face area and every hole position.", "Excavated height from invert to crown.");
        Add("ArchRadius", "Arch / crown radius", "m", 0.5, 12, InputUse.Pattern, "crown curve of arched and circular sections.", "Radius of the crown arch. Must fit the width and height, or the section is rejected with a message.");
        Add("SidewallHeight", "Sidewall height", "m", null, null, InputUse.Derived, "the section is rebuilt from width, height and radii; this value is kept from the section dialog for display.", "Height of the vertical or curved sidewall up to the springline.");
        Add("InvertDish", "Invert dish depth", "m", 0, 1.5, InputUse.Pattern, "invert curve of curved and circular horseshoe sections.", "Depth of the curved invert below the corners. Ignored for a flat invert.");
        Add("SidewallRadius", "Sidewall radius", "m", 2, 40, InputUse.Pattern, "curved sidewalls of the curved horseshoe section.", "Radius of the curved sidewalls.");
        Add("FlatInvert", "Flat invert", "", null, null, InputUse.Pattern, "lifter row along a flat or dished invert.", "Tick for a flat floor; clear it for a dished invert.");
        Add("Advance", "Planned round advance (drilled depth)", "m", 0.5, 5.5, InputUse.Pattern,
            "hole lengths, cut design, charges and the drilling-depth limits.",
            "Planned drilled depth of the round. The engine may cap it at the relief-hole or drilling limit and says so in the warnings.");
        Add("ContourQualityTargetSetting", "Contour quality target", "", null, null, InputUse.RecordOnly,
            "not yet read by the charging engine. Contour charging is set by Contour charging mode in Drilling & Cut.",
            "Intended perimeter quality (normal, smooth, presplit). Stored with the design for the record.");
        Add("SimulationDetail", "Simulation detail", "", null, null, InputUse.Workflow,
            "mesh size of the Simulation tab only. It changes no hole, charge, delay or check.",
            "Mesh resolution for the Simulation tab: Coarse, Normal or Fine. Fine is slower (about 4x Normal) but resolves cracks better.");
        Add("SimulationScope", "Simulation scope", "", null, null, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Which charged holes the Simulation tab fires: Whole round (default), Cut and stoping, or Cut only. Stoping includes the auxiliary easer holes; the row nearest the contour, contour and lifter holes are left unloaded in the smaller scopes. Quicker for a first check. Engineering choice, no published default.");
        Add("SimulationPulseRiseTimeUs", "Pulse rise time (simulation)", "us", 10, 200, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Rise time constant of the Duvall-type borehole pressure pulse (Duvall 1953). Default 50 us is an engineering approximation, not site calibrated; no published range is claimed.");
        Add("SimulationPulseDecayTimeUs", "Pulse decay time (simulation)", "us", 200, 5000, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Decay time constant of the Duvall-type borehole pressure pulse (Duvall 1953). Default 1000 us is an engineering approximation, not site calibrated; no published range is claimed.");
        Add("SimulationDecouplingGamma", "Decoupling exponent gamma (simulation)", "", 1.2, 1.4, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Gas expansion exponent in the decoupling pressure reduction (d_c/d_h)^(2 gamma). Default 1.2; Jimeno, Jimeno and Carcedo (1995) and Persson, Holmberg and Lee (1994) use 1.2 to 1.4.");
        Add("SimulationTensileDif", "Tensile strength increase (simulation)", "", 1, 3, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Dynamic increase factor on the tensile strength for the strain-rate effect. Default 1.0 (static, conservative). Rock tensile strength rises with strain rate (Zhang and Zhao 2014, Rock Mech Rock Eng 47(4); DIF review in ROCDYN-3, 2018); factors above 1 are a user choice.");
        Add("SimulationWindowAfterDelayMs", "Window after each delay (simulation)", "ms", 5, 50, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Simulated time after each distinct charged delay before the quiet time is skipped. Default 10 ms, enough for the waves to cross the model about twice (engineering approximation).");
        Add("SimulationOuterBoundary", "Outer boundary (simulation)", "", null, null, InputUse.Workflow,
            "the Simulation tab only. It changes no hole, charge, delay or check.",
            "Non-reflecting (default) lets stress waves leave the model; Fixed holds the outer edge and reflects them (OpenCourant /BCS/NRF or /BCS).");
        Add("OverbreakAllowance", "Overbreak allowance", "m", 0, 0.5, InputUse.Checks, "overbreak and excavated-volume checks.", "Expected average overbreak beyond the theoretical line.");
        Add("ExcavationMethod", "Excavation method", "", null, null, InputUse.Checks, "Auto cut recommendation (shaft sinking) and reports.", "Full face, top heading and bench, pilot and slash, or shaft sinking.");

        // ---- Geology ----------------------------------------------------------------------
        Add("RockType", "Rock type", "", null, null, InputUse.Checks, "blastability class, fragmentation prediction and Auto cut recommendation.", "Dominant rock type at the face.");
        Add("GeologyInputModelType", "Geology input model", "", null, null, InputUse.RecordOnly, "stored with the geology record.", "Which kind of geology data was available when this was entered.");
        Add("GeologyProfileName", "Geology profile name", "", null, null, InputUse.RecordOnly, "stored with the geology record.", "Name of this geology profile, for example the mapped reach.");
        Add("LithologyDescription", "Lithology description", "", null, null, InputUse.RecordOnly, "stored with the geology record.", "Free-text description of the rock at the face.");
        Add("WeatheringGrade", "Weathering grade", "", null, null, InputUse.Report, "geology tables in reports and exports.", "Weathering grade (ISRM): fresh to residual soil.");
        Add("RockDensityGcm3", "Rock density", "g/cm3", 2.2, 3.2, InputUse.Checks, "fragmentation prediction (specific gravity term of the blastability index).", "Bulk density of intact rock.");
        Add("UCS", "Uniaxial compressive strength (UCS)", "MPa", 5, 300, InputUse.Checks, "blastability and fragmentation predictions, Auto cut recommendation; also enough on its own to compute.", "Intact rock UCS from tests or point-load correlation.");
        Add("TensileStrengthMpa", "Tensile strength", "MPa", 1, 25, InputUse.Checks, "critical damage PPV, only when Critical damage PPV is set to 0.", "Intact rock tensile strength (Brazilian test).");
        Add("YoungsModulusGpa", "Young's modulus", "GPa", 5, 100, InputUse.Checks, "critical damage PPV, only when Critical damage PPV is set to 0.", "Intact rock Young's modulus.");
        Add("PWaveVelocityMS", "P-wave velocity", "m/s", 1500, 7000, InputUse.Checks, "critical damage PPV, only when Critical damage PPV is set to 0.", "Rock mass P-wave velocity. 0 = use 4500 m/s.");
        Add("PoissonsRatio", "Poisson's ratio", "", 0.1, 0.4, InputUse.RecordOnly, "stored with the geology record.", "Intact rock Poisson's ratio.");
        Add("Mi", "Hoek-Brown mi", "", 4, 35, InputUse.RecordOnly, "stored with the geology record.", "Hoek-Brown intact rock constant mi.");
        Add("DisturbanceFactorD", "Disturbance factor D", "", 0, 1, InputUse.RecordOnly, "stored with the geology record.", "Hoek-Brown blast disturbance factor D.");
        Add("ProtodyakonovF", "Protodyakonov f", "", 1, 20, InputUse.Checks, "hardness term of the blastability index and Auto cut recommendation.", "Protodyakonov strength coefficient f (about UCS / 10).");
        Add("RMR", "RMR (Bieniawski 1989)", "", 0, 100, InputUse.Pattern, "rock constant c of the V-cut method, and the rock class and charge demand when the rock input basis is RMR.", "Rock Mass Rating. 0 = not logged.");
        Add("QValue", "Q value", "", 0.001, 1000, InputUse.Pattern, "rock class I-VI, which sets the charge demand and specific-charge target when the rock input basis is Q.", "Barton Q. 0 = not logged.");
        Add("RockMassQualityClass", "Rock mass quality class", "I-VI", 1, 6, InputUse.Pattern, "charge demand and specific-charge target when the rock input basis is Rock class (Direct).", "0 = not chosen. 1-6 = class chosen by the engineer.");
        Add("RockMassQualityBasis", "Rock input basis", "", null, null, InputUse.Pattern, "chooses which input sets the charge demand: rock class I-VI, Q, RMR or the blastability class (Good/Medium/Poor). The others are checked against it and warn when they disagree.", "Q, RMR, Direct (rock class) or Blastability. Blank = old project file: rock class, then Q, then RMR.");
        Add("RockMassQualityOverrideReason", "Rock class override reason", "", null, null, InputUse.RecordOnly, "stored with the rock class.", "Why the engineer chose a class different from Q or RMR.");
        Add("RQD", "RQD", "%", 0, 100, InputUse.Derived, "Q is computed from RQD, Jn, Jr, Ja, Jw and SRF in Q logging; the design uses Q.", "Rock Quality Designation.");
        Add("Jn", "Joint set number Jn", "", 0.5, 20, InputUse.Derived, "part of Q (Q logging).", "Barton joint set number.");
        Add("Jr", "Joint roughness number Jr", "", 0.5, 4, InputUse.Derived, "part of Q (Q logging).", "Barton joint roughness number.");
        Add("Ja", "Joint alteration number Ja", "", 0.75, 20, InputUse.Derived, "part of Q (Q logging).", "Barton joint alteration number.");
        Add("Jw", "Joint water reduction Jw", "", 0.05, 1, InputUse.Derived, "part of Q (Q logging).", "Barton joint water reduction factor.");
        Add("SRF", "Stress reduction factor SRF", "", 0.5, 400, InputUse.Derived, "part of Q (Q logging).", "Barton stress reduction factor.");
        Add("JointSpacing", "Joint spacing", "m", 0.02, 3, InputUse.Checks, "joint-spacing term of the fragmentation prediction (changes at 0.1 m and 1 m).", "Mean spacing of the dominant joint set.");
        Add("JointPersistenceM", "Joint persistence", "m", null, null, InputUse.RecordOnly, "stored with the joint record.", "Trace length of the dominant joint set.");
        Add("JointApertureMm", "Joint aperture", "mm", null, null, InputUse.RecordOnly, "stored with the joint record.", "Typical joint opening.");
        Add("JointRoughness", "Joint roughness", "", null, null, InputUse.RecordOnly, "stored with the joint record.", "Description of joint wall roughness.");
        Add("JointInfilling", "Joint infilling", "", null, null, InputUse.RecordOnly, "stored with the joint record.", "Joint infill material.");
        Add("DominantDipDirectionDeg", "Dominant dip direction (DD)", "deg", 0, 360, InputUse.Pattern, "structural correction (with the drive azimuth): cut, stoping and contour charge, contour spacing and round length; also the fragmentation prediction.", "Dip direction of the dominant foliation or joint set. Leave blank if not mapped.");
        Add("DominantDipAngleDeg", "Dominant dip angle (DA)", "deg", 0, 90, InputUse.Pattern, "structural correction: cut, stoping and contour charge, contour spacing and round length; also the fragmentation prediction.", "Dip angle of the dominant foliation or joint set. Leave blank if not mapped.");
        Add("DominantStructureWeight", "Relative importance of the dominant set", "0-1", 0, 1, InputUse.RecordOnly, "stored with the joint record; the dominant set is always used.", "Importance of the dominant set relative to other sets.");
        Add("MajorLithologicalContacts", "Major lithological contacts in the face", "count", 0, 5, InputUse.Checks, "a review warning (W046) when one or more contacts are recorded.", "Number of major rock-type contacts crossing the face.");
        Add("Groundwater", "Groundwater", "", null, null, InputUse.Checks, "explosive water-resistance and electric-detonator warnings, Auto cut recommendation.", "Water condition at the face.");
        Add("IsFoliated", "Foliated / anisotropic", "", null, null, InputUse.Checks, "structural checks; a foliated face needs the dominant DD/DA.", "Tick when the rock has a strong foliation or schistosity.");
        Add("SqueezingRisk", "Squeezing tendency", "", null, null, InputUse.Checks, "blastability class and review warnings.", "Tick when the ground shows squeezing behaviour.");
        Add("GeologyNotes", "Geology notes", "", null, null, InputUse.RecordOnly, "stored with the project.", "Free-text geology notes.");

        // ---- Drilling and cut --------------------------------------------------------------
        Add("DrillingEquipment", "Drilling equipment", "", null, null, InputUse.Checks, "Auto cut recommendation and drilling checks.", "Boom jumbo, jackhammer, shaft drill or wagon drill.");
        Add("BlastDesignMethod", "Blast design method", "", null, null, InputUse.Pattern, "which design method builds the pattern (NTNU parallel cut or Swedish V-cut).", "Production design method.");
        Add("CutMethod", "Cut method", "", null, null, InputUse.Pattern, "cut type: parallel (burn) cut or V-cut. Auto picks one from section, rock and equipment.", "Cut used to open the round.");
        Add("HoleDiameter", "Blast hole diameter", "mm", 32, 64, InputUse.Pattern, "burden, spacing, charge concentration and every charged hole.", "Drill bit diameter for charged holes.");
        Add("EmptyHoleDiameter", "Empty (relief) hole diameter", "mm", 64, 152, InputUse.Pattern, "parallel cut geometry and the maximum advance it can pull. Parallel-cut designs only.", "Reamed diameter of the uncharged relief holes.");
        Add("EmptyHoleCount", "Relief hole count (0 = automatic)", "", 0, 4, InputUse.Pattern, "parallel cut geometry and pull. 0 = chosen automatically. Parallel-cut designs only.", "Number of uncharged relief holes in the cut.");
        Add("SkillLevel", "Drilling skill level", "", null, null, InputUse.Pattern, "the NTNU length correction kbl (Figs. 3.10/3.11), so zone burdens and spacings and the necessary number of holes.", "Crew and jumbo skill: Low, Medium or High (NTNU 2A-05 sec. 3.31). Medium is the mean of the Low and High curves.");
        Add("ContourQuality", "Contour quality requirement", "", null, null, InputUse.Pattern, "NTNU contour spacing (contour blasting adds the 0.7 m / 15 d smooth-blasting cap, OD-9) and the necessary number of holes in the closure check (W140): water tunnel -5 %, product quality 0 %, contour blasting +8 %.", "NTNU 2A-05 sec. 3.31: water tunnel (protrusions tolerated), product quality, or contour blasting specified.");
        Add("SprClass", "Blastability class (charge demand)", "", null, null, InputUse.Pattern, "the NTNU charge demand when the rock input basis is Blastability; otherwise it is set from Q, RMR or the rock class.", "NTNU blastability (charge demand) class: Good, Medium or Poor.");
        Add("MaxPracticalDepth", "Maximum practical drilling depth", "m", 1, 6, InputUse.Pattern, "caps the round advance to what the rig can drill.", "Deepest hole the rig and steel can drill reliably.");
        Add("CollaringErrorM", "Collaring error", "m", 0, 0.1, InputUse.Pattern, "burden reduction for drilling deviation in the parallel cut. Parallel-cut designs only.", "Expected collar position error.");
        Add("AngularDeviationMPerM", "Angular deviation", "m/m", 0, 0.05, InputUse.Pattern, "burden reduction for drilling deviation in the parallel cut. Parallel-cut designs only.", "Expected hole alignment error per metre drilled.");
        Add("BoundaryClearanceM", "Boundary clearance", "m", 0.2, 0.7, InputUse.Checks, "keeps the V-cut collars off the wall (wide V) and the drilling-length limit for V-cuts.", "Clear distance kept between cut collars and the section wall.");
        Add("VCutAngleAxisDeg", "V-cut angle to tunnel axis (wide V only)", "deg", 15, 35, InputUse.Pattern, "wedge hole inclination of the wide-apex V. " + PatternVCut, "Angle of each wedge hole to the tunnel axis.");
        Add("VCutStyle", "V-cut style", "", null, null, InputUse.Pattern, "near-parallel Nepal field V or wide-apex textbook V. " + PatternVCut, "Auto uses the Nepal field V below 25 m2 of face.");
        Add("DrillingAccuracyPercent", "Drilling accuracy", "%", 1, 6, InputUse.Checks, "Auto cut recommendation, deviation warning (W005) and the fragmentation prediction.", "Expected hole deviation as a percentage of hole length.");
        Add("LookoutAngle", "Lookout angle", "deg", 0, 6, InputUse.Pattern, "outward angle of contour and lifter holes, and where their bottoms land.", "Outward angle of perimeter holes so the next round has room for the drill.");

        // ---- Explosive and charging -----------------------------------------------------------
        Add("ExplosiveProductId", "Library product id", "", null, null, InputUse.RecordOnly, "links the product to the local library; the design uses the product data itself.", "Library record of the selected product.");
        Add("CouplingRatio", "Coupling ratio", "", null, null, InputUse.Derived, "cartridge diameter / hole diameter, shown for information.", "Ratio of cartridge to hole diameter.");
        Add("StemLength", "Default stem length", "m", 0.2, 1.5, InputUse.RecordOnly,
            "only the starting stem of a hole you add by hand. The engine sets each designed hole's stem from the method rules (see the Method Trace).",
            "Uncharged length at the collar.");
        Add("CutChargeMultiplier", "Cut charge multiplier", "x", 0.5, 1.5, InputUse.Pattern, "cut hole charges.", "Engineer-approved factor on the method's cut charge. Keep 1.00 unless field results support a change.");
        Add("StopingChargeMultiplier", "Stoping charge multiplier", "x", 0.5, 1.5, InputUse.Pattern, "stoping hole charges.", "Engineer-approved factor on the method's stoping charge.");
        Add("ContourChargeMultiplier", "Contour charge multiplier", "x", 0.5, 1.5, InputUse.Pattern, "contour hole charges.", "Engineer-approved factor on the method's contour charge.");
        Add("LifterChargeMultiplier", "Lifter charge multiplier", "x", 0.5, 1.5, InputUse.Pattern, "lifter hole charges.", "Engineer-approved factor on the method's lifter charge.");
        Add("ContourChargingMode", "Contour charging mode", "", null, null, InputUse.Pattern, "contour hole charge and stem.", "Auto = smooth blasting for the Nepal field V-cut and DoED practice otherwise.");

        // ---- Firing and vibration ----------------------------------------------------------------
        Add("DetonatorSystem", "Detonator system", "", null, null, InputUse.Checks, "electric-detonator warning in wet ground and the drawing note. Delay times come from the detonator catalogue.", "Electric, non-electric (shock tube) or electronic.");
        Add("CutIntervalMs", "Cut delay interval", "ms", 50, 100, InputUse.Pattern,
            "time between cut holes on the MS series; 0 uses the method default (parallel cut 50 ms, V-cut 75 ms).",
            "Allowed 0 (method default), 50, 75 or 100 ms. NTNU 2A-05 sec. 5.11 gives 50-100 ms; Sandvik gives 75-100 ms as normal; Holmberg advises against less than 100 ms without trials.");
        Add("DelayInterval", "Delay interval", "ms", null, null, InputUse.Retired, "delay times always come from the detonator catalogue (MS 25 ms, LP 250 ms per number).", "Old nominal delay interval.");
        Add("ZoneChargingPlan", "Explosive per zone", "", null, null, InputUse.Pattern, "charges of each zone (cut, stoping, contour, lifters) when a zone uses a product other than the main explosive (ENG-23).", "Optional product, and optional separate bottom product, for each charging zone. Empty = the main explosive everywhere.");
        Add("MaxChargePerDelay", "Maximum charge per delay", "kg", 1, 100, InputUse.Pattern, "splits delays so no delay exceeds this charge, and the vibration check.", "Largest charge allowed to fire on one delay number.");
        Add("DetonatorSeriesSnapshot", "Detonator series snapshot", "", null, null, InputUse.Pattern, "delay times of a shipped MS or LP series, as saved with the design, so a library update does not change them (DAT-6).", "Filled by the program from the selected series. Not edited by hand.");
        Add("MsDetonatorSeriesId", "Short-delay (MS) detonator series", "", null, null, InputUse.Pattern, "delay times and labels of the cut and early holes (ENG-21). The generic series keeps the program's own times.", "Supplier MS series from the detonator catalogue, or Custom to type one from the datasheet.");
        Add("LpDetonatorSeriesId", "Long-period (LP) detonator series", "", null, null, InputUse.Pattern, "delay times and labels of the later holes (ENG-21). The generic series keeps the program's own times.", "Supplier LP series from the detonator catalogue, or Custom to type one from the datasheet.");
        Add("CustomMsSeriesDefinition", "Custom MS series", "", null, null, InputUse.Pattern, "delay times when the MS series is Custom.", "Delay numbers and times from the supplier datasheet as number=ms pairs, e.g. 1=25, 2=50.");
        Add("CustomLpSeriesDefinition", "Custom LP series", "", null, null, InputUse.Pattern, "delay times when the LP series is Custom.", "Delay numbers and times from the supplier datasheet as number=ms pairs, e.g. 1=100, 2=200.");
        Add("UseSiteDelayStock", "Design with site delay stock", "", null, null, InputUse.Pattern, "limits the firing plan to the delay numbers listed as site stock.", "Tick when only some delay numbers are in the magazine.");
        Add("SiteStockMsNumbers", "MS delay numbers on site", "", null, null, InputUse.Pattern, "MS numbers the firing plan may use when site stock is ticked.", "Numbers and ranges, e.g. 1-10, 12, 15. Empty = every number of the series.");
        Add("SiteStockLpNumbers", "LP delay numbers on site", "", null, null, InputUse.Pattern, "LP numbers the firing plan may use when site stock is ticked.", "Numbers and ranges, e.g. 1-12. Empty = every number of the series.");
        Add("DrillRigId", "Drill rig (catalogue)", "", null, null, InputUse.RecordOnly, "records which catalogue rig filled the drilling inputs; the filled values are what the design reads.", "Rig picked from the drill rig catalogue; empty = entered by hand.");
        Add("RockCatalogId", "Rock (catalogue)", "", null, null, InputUse.RecordOnly, "records which catalogue rock filled the rock inputs; the filled values are what the design reads.", "Rock picked from the Nepal rock catalogue; empty = entered by hand.");
        Add("VibrationDistance", "Distance to the nearest structure", "m", 10, 1000, InputUse.Checks, "PPV prediction (scaled distance).", "Distance from the face to the structure being protected.");
        Add("PpvSiteConstantK", "Site PPV constant K", "", 100, 2000, InputUse.Checks, "PPV prediction PPV = K (R / sqrt Q)^-alpha.", "Site-law constant from monitoring, or a published default.");
        Add("PpvAttenuationAlpha", "PPV attenuation exponent alpha", "", 1, 2.5, InputUse.Checks, "PPV prediction PPV = K (R / sqrt Q)^-alpha.", "Site-law attenuation exponent.");
        Add("PpvLimit", "PPV limit", "mm/s", 2, 100, InputUse.Checks, "vibration pass/fail check and the allowed charge per delay.", "Allowed peak particle velocity at the structure.");
        Add("MuckingOversizeLimitM", "Mucking oversize limit", "m", 0.2, 1.5, InputUse.Checks, "predicted oversize percentage and the coarse-fragmentation warning.", "Largest block the mucking equipment handles without secondary breaking.");
        Add("DamageCriticalPpvMms", "Critical damage PPV (0 = from rock properties)", "mm/s", 0, 2000, InputUse.Checks,
            "damage zone radius around each hole. 0 = derive it from tensile strength, P-wave velocity and Young's modulus.",
            "PPV above which new cracks form in the rock mass (Holmberg-Persson).");
        Add("DamagePpvConstantK", "Damage model constant k", "", 0.2, 2, InputUse.Checks, "Holmberg-Persson near-field PPV (PPV in m/s).", "Near-field site constant k of the Holmberg-Persson model.");
        Add("DamagePpvExponentA", "Damage model charge exponent a", "", 0.5, 1, InputUse.Checks, "Holmberg-Persson near-field PPV.", "Charge exponent a of the Holmberg-Persson model.");
        Add("DamagePpvExponentB", "Damage model distance exponent b", "", 1, 2, InputUse.Checks, "Holmberg-Persson near-field PPV.", "Distance exponent b of the Holmberg-Persson model.");
        Add("DamageChargeSegmentLengthM", "Damage model segment length", "m", 0.01, 0.2, InputUse.Checks, "numerical integration step of the damage model.", "Length of each charge element when integrating the column.");

        // ---- Explosive product --------------------------------------------------------------------
        void AddX(string key, string label, string unit, double? min, double? max, InputUse use, string usedFor, string help) =>
            Add(ExplosivePrefix + key, label, unit, min, max, use, usedFor, help);
        AddX("Id", "Library id", "", null, null, InputUse.RecordOnly, "library bookkeeping.", "Local library id.");
        AddX("IsUserDefined", "User-defined product", "", null, null, InputUse.RecordOnly, "library bookkeeping.", "Set for products entered by the user.");
        AddX("Manufacturer", "Manufacturer", "", null, null, InputUse.Report, "charging schedule and reports.", "Explosive manufacturer.");
        AddX("ProductName", "Product name", "", null, null, InputUse.Checks, "the warning that names a product that is not datasheet verified (DAT-9), the charging schedule and reports.", "Product name as on the datasheet.");
        AddX("ExplosiveType", "Explosive type", "", null, null, InputUse.Pattern, "charging rules: ANFO and bulk emulsion are charged differently from cartridges.", "Cartridge emulsion, slurry, dynamite, ANFO, bulk emulsion.");
        AddX("VerificationStatus", "Verification status", "", null, null, InputUse.Checks, "a review warning when product data is not datasheet verified.", "How far the product data has been checked against the datasheet.");
        AddX("DatasheetReference", "Datasheet reference", "", null, null, InputUse.Report, "product table in reports.", "Datasheet number or title.");
        AddX("DatasheetDate", "Datasheet date", "", null, null, InputUse.Report, "product table in reports.", "Issue date of the datasheet.");
        AddX("Density", "Explosive density", "kg/m3", 800, 1600, InputUse.Pattern, "charge concentration (kg/m) and every hole charge.", "Density of the explosive in the cartridge or as loaded.");
        AddX("CartridgeDiameter", "Cartridge diameter", "mm", 17, 50, InputUse.Pattern, "charge concentration (kg/m) and every hole charge.", "Cartridge diameter; must not exceed the hole diameter.");
        AddX("CartridgeLength", "Cartridge length", "mm", 200, 600, InputUse.Pattern, "cartridge counts per hole, only when cartridge mass is 0 (mass is then worked out from length, diameter and density).", "Length of one cartridge.");
        AddX("CartridgeMass", "Cartridge mass", "kg", 0.05, 3, InputUse.Pattern, "cartridge counts per hole.", "Mass of one cartridge.");
        AddX("RWS", "Relative weight strength (RWS)", "% ANFO", 60, 130, InputUse.Pattern, "burden and charge in both methods (strength relative to ANFO).", "Weight strength relative to ANFO = 100.");
        AddX("VOD", "Velocity of detonation (VOD)", "m/s", 2500, 6500, InputUse.Report, "product table in reports.", "Datasheet VOD.");
        AddX("SpecificEnergy", "Specific energy", "MJ/kg", 2, 6, InputUse.Report, "product table in reports.", "Datasheet explosion energy.");
        AddX("RBS", "Relative bulk strength (RBS)", "% ANFO", 80, 200, InputUse.Report, "product table in reports.", "Bulk strength relative to ANFO = 100.");
        AddX("GasVolume", "Gas volume", "L/kg", 700, 1100, InputUse.Report, "product table in reports.", "Datasheet gas volume.");
        AddX("WaterResistance", "Water resistance", "", null, null, InputUse.Checks, "warning when the product is used in flowing water.", "Datasheet water resistance.");
        AddX("WetHoleSuitable", "Wet-hole suitable", "", null, null, InputUse.Report, "product table in reports.", "Product may be used in wet holes.");
        AddX("UndergroundSuitable", "Underground suitable", "", null, null, InputUse.Report, "product table in reports.", "Product is approved for underground use.");
        AddX("FumesClass", "Fumes class", "", null, null, InputUse.Report, "product table in reports.", "Datasheet fumes class.");
        AddX("CriticalDiameterMm", "Critical diameter", "mm", null, null, InputUse.Report, "record of the datasheet value; no calculation reads it.", "Smallest diameter at which the product detonates reliably, if the datasheet gives it. 0 = not given.");
        AddX("MinHoleDiameterMm", "Minimum recommended hole diameter", "mm", null, null, InputUse.Report, "record of the datasheet value; no calculation reads it.", "Smallest hole diameter the supplier recommends, if the datasheet gives it. 0 = not given.");
        AddX("ShelfLifeAndStorage", "Shelf life and storage", "", null, null, InputUse.RecordOnly, "stored with the product.", "Shelf life and storage notes from the datasheet.");
        AddX("Supplier", "Supplier / importer", "", null, null, InputUse.RecordOnly, "stored with the product.", "Supplier or importer of the product.");
        AddX("CountryOfManufacture", "Country of manufacture", "", null, null, InputUse.RecordOnly, "stored with the product.", "Country where the product is made.");
        AddX("DatasheetRevision", "Datasheet revision", "", null, null, InputUse.Report, "product table in reports.", "Revision or issue of the datasheet.");
        AddX("EnteredBy", "Entered by", "", null, null, InputUse.RecordOnly, "stored with the product.", "Who entered the row.");
        AddX("EnteredOn", "Entered on", "", null, null, InputUse.RecordOnly, "stored with the product.", "Date the row was entered (yyyy-mm-dd).");
        AddX("CheckedBy", "Checked by", "", null, null, InputUse.RecordOnly, "stored with the product.", "Second person who checked the values against the datasheet.");
        AddX("Notes", "Product notes", "", null, null, InputUse.RecordOnly, "stored with the product.", "Free-text product notes.");

        return e;
    }
}
