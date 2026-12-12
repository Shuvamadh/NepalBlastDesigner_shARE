using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

internal sealed class PhasePropertiesPanel : UserControl
{
    private readonly Label _title = new();
    private readonly FlowLayoutPanel _stack = new();
    private Bitmap? _previewBitmap;

    /// <summary>UI-3: raised when the user applies an in-panel edit. The host applies the edit to
    /// its current DesignInput (the delegate), marks the design stale with the status text and
    /// recomputes. The panel never owns or mutates the input itself.</summary>
    public Action<Action<DesignInput>, string>? ApplyInputEdit { get; set; }

    /// <summary>UI-2: opens the detailed dialog behind a phase ("section", "rock", "drilling",
    /// "explosive", "timing") for inputs the panel does not edit inline.</summary>
    public Action<string>? OpenDetailDialog { get; set; }
    /// <summary>Simulation detail edit: stored in the input and used by the Simulation tab only, so the design is not marked stale.</summary>
    public Action<SimulationDetail>? ApplySimulationDetail { get; set; }
    /// <summary>Edits another simulation option on the input. Like <see cref="ApplySimulationDetail"/> it never stales the blast design.</summary>
    public Action<Action<DesignInput>, string>? ApplySimulationOption { get; set; }

    public PhasePropertiesPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = UiPalette.Panel;
        MinimumSize = new Size(285, 180);

        _title.Dock = DockStyle.Top;
        _title.Height = 28;
        _title.TextAlign = ContentAlignment.MiddleLeft;
        _title.Padding = new Padding(9, 0, 0, 0);
        _title.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _title.ForeColor = UiPalette.Text;
        _title.BackColor = UiPalette.PanelHeader;

        _stack.Dock = DockStyle.Fill;
        _stack.FlowDirection = FlowDirection.TopDown;
        _stack.WrapContents = false;
        _stack.AutoScroll = true;
        _stack.Padding = new Padding(8, 6, 8, 8);
        _stack.BackColor = UiPalette.Panel;

        Controls.Add(_stack);
        Controls.Add(_title);
    }

    public void LoadPhase(DesignPhase phase, DesignInput input, BlastDesign? design, bool stale)
    {
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _stack.SuspendLayout();
        _stack.Controls.Clear();
        _title.Text = $"PHASE {(int)phase}: {phase.DisplayName().ToUpperInvariant()}";

        switch (phase)
        {
            case DesignPhase.Profile:
                BuildProfile(input);
                break;
            case DesignPhase.Rock:
                BuildRock(input);
                break;
            case DesignPhase.Pattern:
                BuildPattern(input, design);
                break;
            case DesignPhase.Charging:
                BuildCharging(input, design);
                break;
            case DesignPhase.Timing:
                BuildTiming(input, design);
                break;
            case DesignPhase.RoundSheet:
                BuildRoundSheet(input, design, stale);
                break;
        }

        _stack.ResumeLayout();
    }

    private void BuildProfile(DesignInput input)
    {
        AddPreview(() => ProfileThumbnailRenderer.RenderProfile(input, new Size(250, 140)));
        AddProfileEditor(input);

        GeometryResult? geometry = TryGeometry(input);
        AddRows("Profile Inputs", [
            ("Shape", TunnelSectionCatalog.DisplayName(input.GeometryType)),
            ("Width", Metres(input.Width)),
            ("Height", Metres(input.Height)),
            ("Advance", Metres(input.Advance)),
            ("Overbreak allowance", Metres(input.OverbreakAllowance)),
            ("Area", geometry is null ? "-" : $"{geometry.Area:0.###} m2"),
            ("Perimeter", geometry is null ? "-" : $"{geometry.Perimeter:0.###} m")
        ]);
    }

    private void BuildRock(DesignInput input)
    {
        int rockClass = input.QValue > 0 ? BlastabilityMapper.RockClassFromQ(input.QValue)
            : input.RMR > 0 ? BlastabilityMapper.RockClassFromRmr(input.RMR)
            : 0;
        double c = ResolveRockConstant(input);
        string pf = ResolvePowderFactor(input);
        AddInfo("Resolved Design Values", $"c = {c:0.###} (Lee/Kim correction) · {(rockClass > 0 ? BlastabilityMapper.DescribeRockClass(rockClass) : "DoED class pending")} · PF target {pf}");
        AddRows("Rock Inputs", [
            ("Rock type", input.RockType.ToString()),
            ("Charge demand", BlastabilityMapper.ResolveChargeDemand(input).BasisText.Replace("Charge demand = ", "")),
            ("Q", ValueOrDash(input.QValue, "0.###")),
            ("RMR", ValueOrDash(input.RMR, "0")),
            ("UCS", $"{input.UCS:0.#} MPa"),
            ("Density", $"{input.RockDensityGcm3:0.##} g/cm3"),
            ("Groundwater", input.Groundwater.ToString()),
            ("Foliated", input.IsFoliated ? "Yes" : "No")
        ]);
        AddRockEditor(input);
    }

    private void BuildPattern(DesignInput input, BlastDesign? design)
    {
        if (design is not null)
        {
            AddPreview(() => ProfileThumbnailRenderer.RenderCutTemplate(design, new Size(250, 135)));
        }
        AddRows("Cut Template", [
            ("Method", input.BlastDesignMethod.ToString()),
            ("Cut", input.CutMethod.ToString()),
            ("Equipment", input.DrillingEquipment.ToString()),
            ("Blasthole dia", $"{input.HoleDiameter:0.#} mm"),
            ("Relief dia/count", $"{input.EmptyHoleDiameter:0.#} mm / {(input.EmptyHoleCount <= 0 ? "auto" : input.EmptyHoleCount.ToString(CultureInfo.InvariantCulture))}"),
            ("Max depth", Metres(input.MaxPracticalDepth)),
            ("Lookout", $"{input.LookoutAngle:0.##} deg")
        ]);
        AddDrillingEditor(input);

        if (design is null)
        {
            AddInfo("Zone Output", "Compute the round to populate burden, spacing, and hole-count rows.");
            return;
        }

        AddRows("Zone Hole Counts", GroupRows(design));
        AddTraceRows(design, ["burden", "spacing", "cut opening", "relief", "contour"]);
    }

    private void BuildCharging(DesignInput input, BlastDesign? design)
    {
        double qf = FullyCoupledKgPerM(input);
        AddRows("Site Inventory", [
            ("Product", string.IsNullOrWhiteSpace(input.ExplosiveSnapshot.ProductName) ? "-" : input.ExplosiveSnapshot.ProductName),
            ("Density", $"{input.ExplosiveSnapshot.Density:0.#} kg/m3"),
            ("Cartridge dia", $"{input.ExplosiveSnapshot.CartridgeDiameter:0.#} mm"),
            ("RWS", $"{input.ExplosiveSnapshot.RWS:0.#} %"),
            ("Computed qf", $"{qf:0.###} kg/m")
        ]);
        AddExplosiveEditor(input);

        if (design is null)
        {
            AddInfo("Charge by Zone", "Compute the round to populate Cut, Stoping, Wall, Contour and Lifter quantities.");
            return;
        }

        AddRows("Charge by Zone", ChargeRows(design));
        AddChargingEditor(input, design);
    }

    // ---- UI-2 phase editors -------------------------------------------------------------------
    private void AddProfileEditor(DesignInput input)
    {
        EditTable table = new("Edit Section");
        NumericUpDown width = table.AddNumber("Width, m", input.Width, 1, 30, 0.05m, 2);
        NumericUpDown height = table.AddNumber("Height, m", input.Height, 1, 30, 0.05m, 2);
        NumericUpDown advance = table.AddNumber("Round advance, m", input.Advance, 0.3m, 8, 0.05m, 2);
        NumericUpDown overbreak = table.AddNumber("Overbreak allowance, m", input.OverbreakAllowance, 0, 1, 0.01m, 2);
        table.AddApply("Apply section", () =>
        {
            double w = (double)width.Value, h = (double)height.Value, a = (double)advance.Value, ob = (double)overbreak.Value;
            ApplyInputEdit?.Invoke(i => ResizeSection(i, w, h, a, ob), $"Section edited in panel: {w:0.00} x {h:0.00} m, advance {a:0.00} m.");
        });
        table.AddButton("Shape gallery...", () => OpenDetailDialog?.Invoke("section"));
        table.AddNote("Shape radii scale with width/height; pick a different shape or edit radii in the gallery.");
        _stack.Controls.Add(table.Root);
    }

    /// <summary>Resize keeps the chosen shape: arch/crown radius scales with width, springline with
    /// height (same proportions the gallery produced); the section is then marked defined.</summary>
    internal static void ResizeSection(DesignInput i, double width, double height, double advance, double overbreak)
    {
        double sx = i.Width > 0 ? width / i.Width : 1.0;
        double sy = i.Height > 0 ? height / i.Height : 1.0;
        if (i.ArchRadius > 0) i.ArchRadius *= sx;
        if (i.SidewallRadius > 0) i.SidewallRadius *= sx;
        if (i.SidewallHeight > 0) i.SidewallHeight *= sy;
        if (i.InvertDish > 0) i.InvertDish *= sy;
        i.Width = width;
        i.Height = height;
        i.Advance = advance;
        i.OverbreakAllowance = overbreak;
        i.SectionDefinitionConfirmed = true;
    }

    private void AddRockEditor(DesignInput input)
    {
        EditTable table = new("Edit Rock Mass");
        ComboBox rockType = table.AddCombo("Rock type", Enum.GetValues<RockType>(), input.RockType);
        NumericUpDown rmr = table.AddNumber("RMR (0 = unset)", input.RMR, 0, 100, 1m, 0);
        NumericUpDown q = table.AddNumber("Q (0 = unset)", input.QValue, 0, 1000, 0.1m, 3);
        NumericUpDown ucs = table.AddNumber("UCS, MPa", input.UCS, 0, 400, 5m, 0);
        ComboBox water = table.AddCombo("Groundwater", Enum.GetValues<GroundwaterCondition>(), input.Groundwater);
        table.AddApply("Apply rock", () =>
        {
            RockType rt = (RockType)rockType.SelectedItem!;
            GroundwaterCondition gw = (GroundwaterCondition)water.SelectedItem!;
            double rmrV = (double)rmr.Value, qV = (double)q.Value, ucsV = (double)ucs.Value;
            ApplyInputEdit?.Invoke(i =>
            {
                i.RockType = rt;
                i.RMR = rmrV;
                i.QValue = qV;
                i.UCS = ucsV;
                i.Groundwater = gw;
                // Same mapping the Rock Mass Quality dialog applies: Q governs when set, else RMR.
                int cls = qV > 0 ? BlastabilityMapper.RockClassFromQ(qV) : rmrV > 0 ? BlastabilityMapper.RockClassFromRmr(rmrV) : i.RockMassQualityClass;
                if (cls is >= 1 and <= 6)
                {
                    i.RockMassQualityClass = cls;
                    if (qV > 0) i.RockMassQualityBasis = RockBasis.Q;        // ENG-28: the basis matches the input that gave the class
                    else if (rmrV > 0) i.RockMassQualityBasis = RockBasis.Rmr;
                    i.SprClass = BlastabilityMapper.ChargeDemandFromRockClass(cls);
                    i.RockMassQualityConfirmed = true;
                }
            }, $"Rock mass edited in panel (RMR {rmrV:0}, Q {qV:0.###}).");
        });
        table.AddButton("Q / RMR logging...", () => OpenDetailDialog?.Invoke("rock"));
        table.AddNote("Rock class follows Q when set, else RMR (DoED classes I-VI -> SPR charge demand).");
        _stack.Controls.Add(table.Root);
    }

    private void AddDrillingEditor(DesignInput input)
    {
        // UI-8: surface the engine's cut recommendation (CutSelector) at selection time; the user
        // keeps the explicit override in the Cut method box below.
        GeometryResult? geometry = TryGeometry(input);
        if (geometry is not null)
        {
            try
            {
                CutRecommendationResult rec = CutSelector.Recommend(input, geometry);
                AddRows("Recommended Cut", [
                    ("Engine recommends", BlastDesignMethodCatalog.DisplayCut(rec.RecommendedMethod)),
                    ("Selected", BlastDesignMethodCatalog.DisplayCut(input.CutMethod))
                ]);
                if (!string.IsNullOrWhiteSpace(rec.Reason)) AddInfo("Why", rec.Reason);
                foreach (string advisory in rec.Warnings) AddInfo("Geology note", advisory);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // Incomplete inputs: no recommendation yet.
            }
        }
        EditTable table = new("Edit Drilling and Cut");
        ComboBox equipment = table.AddCombo("Equipment", Enum.GetValues<DrillingEquipment>(), input.DrillingEquipment);
        ComboBox cut = table.AddCombo("Cut method", new[] { CutMethod.Auto, CutMethod.BurnParallel, CutMethod.SmallReliefParallel, CutMethod.Wedge }, input.CutMethod);
        cut.Format += (_, e) => { if (e.ListItem is CutMethod m) e.Value = BlastDesignMethodCatalog.DisplayCut(m); };
        ComboBox style = table.AddCombo("V-cut style", Enum.GetValues<VCutStyle>(), input.VCutStyle);
        NumericUpDown dia = table.AddNumber("Blasthole dia, mm", input.HoleDiameter, 25, 102, 1m, 0);
        NumericUpDown relief = table.AddNumber("Relief hole dia, mm", input.EmptyHoleDiameter, 25, 200, 1m, 0);
        NumericUpDown reliefN = table.AddNumber("Relief holes (0 = auto)", input.EmptyHoleCount, 0, 6, 1m, 0);
        NumericUpDown depth = table.AddNumber("Max practical depth, m", input.MaxPracticalDepth, 0.5m, 8, 0.1m, 1);
        NumericUpDown lookout = table.AddNumber("Lookout, deg", input.LookoutAngle, 0, 15, 0.5m, 1);
        table.AddApply("Apply drilling", () =>
        {
            DrillingEquipment eq = (DrillingEquipment)equipment.SelectedItem!;
            CutMethod cm = (CutMethod)cut.SelectedItem!;
            VCutStyle vs = (VCutStyle)style.SelectedItem!;
            double d = (double)dia.Value, rd = (double)relief.Value, md = (double)depth.Value, lo = (double)lookout.Value;
            int rn = (int)reliefN.Value;
            ApplyInputEdit?.Invoke(i =>
            {
                i.DrillingEquipment = eq;
                i.CutMethod = cm;
                i.VCutStyle = vs;
                i.HoleDiameter = d;
                i.EmptyHoleDiameter = Math.Max(rd, d);
                i.EmptyHoleCount = rn;
                i.MaxPracticalDepth = Math.Max(md, i.Advance);
                i.LookoutAngle = lo;
                i.DrillingDetailsConfirmed = true;
            }, $"Drilling edited in panel ({cm}, {d:0} mm, {eq}).");
        });
        table.AddButton("Accuracy and more...", () => OpenDetailDialog?.Invoke("drilling"));
        table.AddNote("Max depth is kept at least the round advance; relief diameter at least the blasthole diameter.");
        _stack.Controls.Add(table.Root);
    }

    private void AddExplosiveEditor(DesignInput input)
    {
        EditTable table = new("Edit Explosive");
        NumericUpDown density = table.AddNumber("Density, kg/m3", input.ExplosiveSnapshot.Density, 500, 1600, 10m, 0);
        NumericUpDown cart = table.AddNumber("Cartridge dia, mm", input.ExplosiveSnapshot.CartridgeDiameter, 17, 90, 1m, 0);
        NumericUpDown rws = table.AddNumber("RWS, %", input.ExplosiveSnapshot.RWS, 0, 200, 1m, 0);
        table.AddApply("Apply explosive", () =>
        {
            double de = (double)density.Value, cd = (double)cart.Value, rw = (double)rws.Value;
            ApplyInputEdit?.Invoke(i =>
            {
                i.ExplosiveSnapshot.Density = de;
                i.ExplosiveSnapshot.CartridgeDiameter = Math.Min(cd, i.HoleDiameter);
                i.ExplosiveSnapshot.RWS = rw;
                i.ExplosiveDetailsConfirmed = true;
            }, $"Explosive edited in panel ({de:0} kg/m3, {cd:0} mm, RWS {rw:0} %).");
        });
        table.AddButton("Product library...", () => OpenDetailDialog?.Invoke("explosive"));
        table.AddNote("Cartridge diameter is capped at the blasthole diameter.");
        _stack.Controls.Add(table.Root);
    }

    // ---- UI-3 editable charging table -----------------------------------------------------
    private void AddChargingEditor(DesignInput input, BlastDesign? design)
    {
        EditTable table = new("Edit Charging (per zone)");
        ComboBox mode = table.AddCombo("Contour mode", Enum.GetValues<ContourChargingMode>(), input.ContourChargingMode);
        (string Zone, HoleGroupType Group, double Value)[] zones =
        [
            ("Cut", HoleGroupType.Cut, input.CutChargeMultiplier),
            ("Stoping/easers", HoleGroupType.Stoping, input.StopingChargeMultiplier),
            ("Contour", HoleGroupType.Contour, input.ContourChargeMultiplier),
            ("Lifter", HoleGroupType.Lifter, input.LifterChargeMultiplier)
        ];
        List<NumericUpDown> boxes = [];
        foreach ((string zone, HoleGroupType group, double value) in zones)
        {
            string now = design is null ? "" : ZoneKgNote(design, group);
            boxes.Add(table.AddNumber($"{zone} charge x{now}", value, 0, 3, 0.05m, 2));
        }
        table.AddApply("Apply charging", () =>
        {
            ContourChargingMode m = (ContourChargingMode)mode.SelectedItem!;
            double cut = (double)boxes[0].Value, stope = (double)boxes[1].Value, contour = (double)boxes[2].Value, lifter = (double)boxes[3].Value;
            ApplyInputEdit?.Invoke(i =>
            {
                i.ContourChargingMode = m;
                i.CutChargeMultiplier = cut;
                i.StopingChargeMultiplier = stope;
                i.ContourChargeMultiplier = contour;
                i.LifterChargeMultiplier = lifter;
            }, $"Charging edited in panel (contour {m}; multipliers C/S/P/L {cut:0.##}/{stope:0.##}/{contour:0.##}/{lifter:0.##}).");
        });
        table.AddNote("Multiplier 1.00 = engine rule (DoED / NTNU / smooth blasting per zone). Auto contour = smooth blasting (Persson-Holmberg) on every path; pick DoedPractice for the DoED roof rule.");
        _stack.Controls.Add(table.Root);
    }

    private static string ZoneKgNote(BlastDesign design, HoleGroupType group)
    {
        List<BlastHole> holes = design.Pattern.Holes.Where(h => !h.IsEmpty && (h.Group == group ||
            (group == HoleGroupType.Stoping && h.Group == HoleGroupType.Auxiliary))).ToList();
        return holes.Count == 0 ? "" : $" ({holes.Count} h, {holes.Sum(h => h.ChargeKg):0.#} kg)";
    }

    // ---- UI-3 editable timing / vibration table ----------------------------------------------
    private void AddTimingEditor(DesignInput input)
    {
        EditTable table = new("Edit Timing and Vibration");
        ComboBox system = table.AddCombo("Detonator system", Enum.GetValues<DetonatorSystem>(), input.DetonatorSystem);
        NumericUpDown maxQ = table.AddNumber("Max charge/delay, kg", input.MaxChargePerDelay, 0, 1000, 1m, 1);
        NumericUpDown limit = table.AddNumber("PPV limit, mm/s", input.PpvLimit, 0, 500, 1m, 1);
        NumericUpDown k = table.AddNumber("Site K", input.PpvSiteConstantK, 1, 5000, 10m, 0);
        NumericUpDown alpha = table.AddNumber("Site alpha", input.PpvAttenuationAlpha, 0.5m, 3, 0.05m, 2);
        NumericUpDown dist = table.AddNumber("Distance, m", input.VibrationDistance, 1, 5000, 5m, 1);
        table.AddApply("Apply timing", () =>
        {
            DetonatorSystem sys = (DetonatorSystem)system.SelectedItem!;
            double q = (double)maxQ.Value, lim = (double)limit.Value, kk = (double)k.Value, a = (double)alpha.Value, dd = (double)dist.Value;
            ApplyInputEdit?.Invoke(i =>
            {
                i.DetonatorSystem = sys;
                i.MaxChargePerDelay = q;
                i.PpvLimit = lim;
                i.PpvSiteConstantK = kk;
                i.PpvAttenuationAlpha = a;
                i.VibrationDistance = dd;
                i.FiringDetailsConfirmed = true;
            }, $"Timing edited in panel ({sys}, max {q:0.#} kg/delay, PPV limit {lim:0.#} mm/s).");
        });
        table.AddButton("Detonator dialog...", () => OpenDetailDialog?.Invoke("timing"));
        table.AddNote("Delays are assigned by the detonator plan (MS cut stages, LP rings); max charge/delay splits a delay group when exceeded.");
        _stack.Controls.Add(table.Root);
    }

    private void AddSimulationEditor(DesignInput input)
    {
        ToolTip tip = new() { AutoPopDelay = 20000 };
        EditTable table = new("Simulation");
        ComboBox detail = table.AddCombo("Simulation detail", Enum.GetValues<SimulationDetail>(), input.SimulationDetail);
        tip.SetToolTip(detail, SimulationDetailTip);
        detail.SelectedIndexChanged += (_, _) =>
        {
            if (detail.SelectedItem is SimulationDetail d) ApplySimulationDetail?.Invoke(d);
        };
        ComboBox scope = table.AddCombo("Simulation scope", Enum.GetValues<SimulationScope>(), input.SimulationScope);
        tip.SetToolTip(scope, "Which charged holes are fired: Whole round (default), Cut and stoping, or Cut only. Smaller scopes run faster. Engineering choice, no published default.");
        scope.SelectedIndexChanged += (_, _) =>
        {
            if (scope.SelectedItem is SimulationScope sc) ApplySimulationOption?.Invoke(i => i.SimulationScope = sc, $"Simulation scope set to {sc}.");
        };
        table.AddNote(SimulationDetailTip);
        Button toggle = new() { Text = "Advanced simulation settings  [+]", Dock = DockStyle.Fill, Font = new Font("Segoe UI", 8.25f), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft };
        table.AddControl(toggle, 28);
        _stack.Controls.Add(table.Root);

        EditTable adv = new("Advanced simulation settings");
        adv.Root.Visible = false;
        toggle.Click += (_, _) =>
        {
            adv.Root.Visible = !adv.Root.Visible;
            toggle.Text = adv.Root.Visible ? "Advanced simulation settings  [-]" : "Advanced simulation settings  [+]";
        };
        NumericUpDown Num(string label, double value, decimal min, decimal max, decimal step, int dec, string text, Action<DesignInput, double> set)
        {
            NumericUpDown box = adv.AddNumber(label, value, min, max, step, dec);
            tip.SetToolTip(box, text);
            box.ValueChanged += (_, _) =>
            {
                double v = (double)box.Value;
                ApplySimulationOption?.Invoke(i => set(i, v), $"{label} set to {v:0.##}.");
            };
            return box;
        }
        Num("Pulse rise time, us", input.SimulationPulseRiseTimeUs, 10, 200, 5m, 0,
            "Rise time constant of the borehole pressure pulse. Default 50 us. Engineering approximation of the Duvall (1953) double-exponential pulse; not site calibrated, no published range.",
            (i, v) => i.SimulationPulseRiseTimeUs = v);
        Num("Pulse decay time, us", input.SimulationPulseDecayTimeUs, 200, 5000, 50m, 0,
            "Decay time constant of the borehole pressure pulse. Default 1000 us. Engineering approximation of the Duvall (1953) pulse; not site calibrated, no published range.",
            (i, v) => i.SimulationPulseDecayTimeUs = v);
        Num("Decoupling gamma", input.SimulationDecouplingGamma, 1.2m, 1.4m, 0.05m, 2,
            "Gas expansion exponent in the decoupling pressure reduction (dc/dh)^(2 gamma). Default 1.2; Jimeno, Jimeno and Carcedo (1995) and Persson, Holmberg and Lee (1994) use 1.2 to 1.4.",
            (i, v) => i.SimulationDecouplingGamma = v);
        Num("Tensile strength DIF", input.SimulationTensileDif, 1, 3, 0.1m, 1,
            "Dynamic increase factor on the tensile strength (strain-rate effect). Default 1.0 = static, conservative. Rock tensile strength rises with strain rate (Zhang and Zhao 2014, Rock Mech Rock Eng 47(4)); values above 1 are your choice, not site calibrated.",
            (i, v) => i.SimulationTensileDif = v);
        Num("Window after delay, ms", input.SimulationWindowAfterDelayMs, 5, 50, 1m, 0,
            "Simulated time after each distinct delay before the quiet time is skipped. Default 10 ms, enough for waves to cross the model about twice. Engineering approximation.",
            (i, v) => i.SimulationWindowAfterDelayMs = v);
        ComboBox boundary = adv.AddCombo("Outer boundary", Enum.GetValues<SimulationOuterBoundary>(), input.SimulationOuterBoundary);
        tip.SetToolTip(boundary, "Non-reflecting (default): stress waves leave the model. Fixed: the outer edge is held and waves reflect back, which can add damage a real rock mass would not show.");
        boundary.SelectedIndexChanged += (_, _) =>
        {
            if (boundary.SelectedItem is SimulationOuterBoundary ob) ApplySimulationOption?.Invoke(i => i.SimulationOuterBoundary = ob, $"Simulation outer boundary set to {ob}.");
        };
        adv.AddNote("Hover a field for its meaning, default and source. None of these changes the blast design.");
        _stack.Controls.Add(adv.Root);
    }

    private const string SimulationDetailTip = "Mesh resolution for the Simulation tab. Fine is slower (about 4x Normal) but resolves cracks better.";

    /// <summary>Small two-column editor block matching the panel's read-only tables.</summary>
    private sealed class EditTable
    {
        public TableLayoutPanel Root { get; } = new()
        {
            Width = 260, AutoSize = true, ColumnCount = 2, BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(8, 5, 8, 8), Margin = new Padding(0, 0, 0, 8)
        };

        public EditTable(string title)
        {
            Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            Label header = Cell(title, true);
            header.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            header.BackColor = UiPalette.PanelHeader;
            header.TextAlign = ContentAlignment.MiddleLeft;
            AddFull(header, 24);
        }

        private int NewRow(float height)
        {
            int row = Root.RowCount++;
            Root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            return row;
        }

        private void AddFull(Control c, float height)
        {
            int row = NewRow(height);
            Root.Controls.Add(c, 0, row);
            Root.SetColumnSpan(c, 2);
        }

        public ComboBox AddCombo<T>(string label, T[] values, T current) where T : struct, Enum
        {
            ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.25f) };
            foreach (T v in values) combo.Items.Add(v);
            combo.SelectedItem = current;
            int row = NewRow(26);
            Root.Controls.Add(Cell(label, false), 0, row);
            Root.Controls.Add(combo, 1, row);
            return combo;
        }

        public NumericUpDown AddNumber(string label, double value, decimal min, decimal max, decimal step, int decimals)
        {
            NumericUpDown box = new()
            {
                Dock = DockStyle.Fill, Minimum = min, Maximum = max, Increment = step, DecimalPlaces = decimals,
                Font = new Font("Segoe UI", 8.25f), TextAlign = HorizontalAlignment.Right
            };
            box.Value = Math.Clamp((decimal)(double.IsFinite(value) ? value : 0), min, max);
            int row = NewRow(26);
            Root.Controls.Add(Cell(label, false), 0, row);
            Root.Controls.Add(box, 1, row);
            return box;
        }

        public void AddApply(string text, Action onClick)
        {
            Button button = new() { Text = text, Dock = DockStyle.Right, Width = 120, Font = new Font("Segoe UI", 8.25f, FontStyle.Bold) };
            button.Click += (_, _) => onClick();
            AddFull(button, 30);
        }

        public void AddButton(string text, Action onClick)
        {
            Button button = new() { Text = text, Dock = DockStyle.Right, Width = 150, Font = new Font("Segoe UI", 8.25f) };
            button.Click += (_, _) => onClick();
            AddFull(button, 28);
        }

        public void AddControl(Control c, float height) => AddFull(c, height);

        public void AddNote(string text)
        {
            Label note = new()
            {
                Dock = DockStyle.Fill, Text = text, Font = new Font("Segoe UI", 7.5f), ForeColor = UiPalette.MutedText,
                AutoSize = false
            };
            AddFull(note, 44);
        }
    }

    private void BuildTiming(DesignInput input, BlastDesign? design)
    {
        AddRows("Detonator Stock", [
            ("System", input.DetonatorSystem.ToString()),
            ("MS stock", "1-20 enabled"),
            ("LP stock", "I-XX enabled"),
            ("Max charge/delay", $"{input.MaxChargePerDelay:0.##} kg")
        ]);

        AddSimulationEditor(input);

        VibrationLimitEntry? entry = VibrationLimitCatalog.Entries.Count > 0 ? VibrationLimitCatalog.Entries[0] : null;
        AddRows("PPV Preset", [
            ("Structure", entry?.StructureType ?? "User defined"),
            ("Distance range", entry?.DistanceRange ?? "-"),
            ("Limit", $"{(entry?.RecommendedPpvLimitMmPerSec ?? input.PpvLimit):0.#} mm/s"),
            ("Site law", $"K={input.PpvSiteConstantK:0.#}, alpha={input.PpvAttenuationAlpha:0.##}, D={input.VibrationDistance:0.#} m"),
            ("Predicted PPV", design is null ? "-" : $"{design.PpvEstimate:0.##} mm/s")
        ]);

        if (design is not null)
        {
            AddRows("Delay Summary", design.Pattern.Holes
                .Where(h => !h.IsEmpty)
                .GroupBy(h => h.DetonatorLabel.Length > 0 ? h.DetonatorLabel : h.DelayNumber.ToString(CultureInfo.InvariantCulture))
                .OrderBy(g => g.Min(h => h.DelayTimeMs))
                .Take(12)
                .Select(g => ($"{g.Key} ({g.Min(h => h.DelayTimeMs):0} ms)", $"{g.Count()} holes · {g.Sum(h => h.ChargeKg):0.##} kg"))
                .ToList());
        }
        AddTimingEditor(input);
    }

    private void BuildRoundSheet(DesignInput input, BlastDesign? design, bool stale)
    {
        AddInfo("Round Sheet Composer", "This phase is the print/export view. Working phases keep sheet furniture off the blast face; the Round Sheet assembles the drawing, legend, delay table, sections, summaries, and title block.");
        AddRows("Sheet Status", [
            ("Project", string.IsNullOrWhiteSpace(input.ProjectName) ? "-" : input.ProjectName),
            ("Tunnel", string.IsNullOrWhiteSpace(input.TunnelName) ? "-" : input.TunnelName),
            ("Drawing", $"{input.DrawingNo} Rev {input.Revision}"),
            ("State", design is null ? "Draft" : stale ? "Computed but stale" : "Computed"),
            ("Holes", design is null ? "-" : design.TotalHoles.ToString(CultureInfo.InvariantCulture)),
            ("Explosive", design is null ? "-" : $"{design.TotalExplosiveKg:0.##} kg"),
            ("Specific charge", design is null ? "-" : $"{design.SpecificCharge:0.###} kg/m3")
        ]);
    }

    private void AddPreview(Func<Bitmap> render)
    {
        _previewBitmap = render();
        PictureBox picture = new()
        {
            Width = 260,
            Height = 150,
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = _previewBitmap,
            BackColor = UiPalette.Panel,
            Margin = new Padding(0, 0, 0, 8)
        };
        _stack.Controls.Add(picture);
    }

    private void AddInfo(string title, string text)
    {
        Label label = new()
        {
            Width = 260,
            AutoSize = false,
            Height = 68,
            Text = $"{title}\r\n{text}",
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = UiPalette.Text,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(8),
            Margin = new Padding(0, 0, 0, 8)
        };
        _stack.Controls.Add(label);
    }

    private void AddRows(string title, IReadOnlyList<(string Label, string Value)> rows)
    {
        TableLayoutPanel table = new()
        {
            Width = 260,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(8, 5, 8, 8),
            Margin = new Padding(0, 0, 0, 8)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        Label header = Cell(title, true);
        header.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        header.BackColor = UiPalette.PanelHeader;
        table.Controls.Add(header, 0, row);
        table.SetColumnSpan(header, 2);

        foreach ((string label, string value) in rows)
        {
            row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            table.Controls.Add(Cell(label, false), 0, row);
            table.Controls.Add(Cell(value, true), 1, row);
        }
        _stack.Controls.Add(table);
    }

    private static Label Cell(string text, bool strong) => new()
    {
        Dock = DockStyle.Fill,
        AutoEllipsis = true,
        Text = text,
        TextAlign = strong ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft,
        ForeColor = strong ? UiPalette.Text : UiPalette.MutedText,
        Font = new Font("Segoe UI", 8.25f, strong ? FontStyle.Bold : FontStyle.Regular),
        Padding = new Padding(3, 0, 3, 0)
    };

    private static IReadOnlyList<(string Label, string Value)> GroupRows(BlastDesign design) =>
        [.. design.Pattern.Holes
            .GroupBy(h => h.Group)
            .OrderBy(g => g.Key.ToString())
            .Select(g => (g.Key.ToString(), $"{g.Count()} holes"))];

    private static IReadOnlyList<(string Label, string Value)> ChargeRows(BlastDesign design) =>
        [.. design.Pattern.Holes
            .Where(h => !h.IsEmpty)
            .GroupBy(h => ZoneName(h))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                double bottomKgM = SafeDivide(g.Sum(h => h.BottomChargeKg), g.Sum(h => h.BottomChargeLength));
                double columnKgM = SafeDivide(g.Sum(h => h.ColumnChargeKg), g.Sum(h => h.ColumnChargeLength));
                return (g.Key, $"bottom {bottomKgM:0.###} · column {columnKgM:0.###} kg/m");
            })];

    private void AddTraceRows(BlastDesign design, string[] keywords)
    {
        List<(string Label, string Value)> rows = design.MethodTrace
            .Where(t => keywords.Any(k => t.Item.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .Take(7)
            .Select(t => (t.Item, $"{t.Value} {t.Unit}".Trim()))
            .ToList();
        if (rows.Count > 0) AddRows("Engine B/S Trace", rows);
    }

    private static string ZoneName(BlastHole hole) => hole.Remarks.Contains("wall", StringComparison.OrdinalIgnoreCase)
        ? "Wall"
        : hole.Group switch
        {
            HoleGroupType.Cut => "Cut",
            HoleGroupType.Stoping => "Stoping",
            HoleGroupType.Contour => "Contour",
            HoleGroupType.Lifter => "Lifter",
            HoleGroupType.Auxiliary => "Auxiliary",
            _ => hole.Group.ToString()
        };

    private static GeometryResult? TryGeometry(DesignInput input)
    {
        try { return GeometryCalculator.Compute(input); }
        catch { return null; }
    }

    private static string ResolvePowderFactor(DesignInput input)
    {
        try
        {
            GeometryResult geometry = GeometryCalculator.Compute(input);
            int rockClass = input.QValue > 0 ? BlastabilityMapper.RockClassFromQ(input.QValue)
                : input.RMR > 0 ? BlastabilityMapper.RockClassFromRmr(input.RMR)
                : 3;
            double pf = DoedPowderFactorCatalog.EstimateByRockClass(geometry.Area, input.SprClass, rockClass);
            return $"{pf:0.###} kg/m3 (DoED 6-9)";
        }
        catch
        {
            return "pending";
        }
    }

    private static double ResolveRockConstant(DesignInput input)
    {
        if (input.RMR > 0) return Math.Clamp(0.00573 * input.RMR + 0.057, 0.2, 1.0);
        if (input.QValue > 0) return Math.Clamp(0.00573 * (9.0 * Math.Log(input.QValue) + 44.0) + 0.057, 0.2, 1.0);
        return input.SprClass switch
        {
            SprBlastability.Good => 0.30,
            SprBlastability.Poor => 0.50,
            _ => 0.40
        };
    }

    private static double FullyCoupledKgPerM(DesignInput input)
    {
        double density = input.ExplosiveSnapshot.Density;
        double diameterM = input.ExplosiveSnapshot.CartridgeDiameter / 1000.0;
        return density * Math.PI * diameterM * diameterM / 4.0;
    }

    private static string Metres(double value) => $"{value:0.###} m";

    private static string ValueOrDash(double value, string format) =>
        value > 0 && !double.IsNaN(value) && !double.IsInfinity(value)
            ? value.ToString(format, CultureInfo.InvariantCulture)
            : "-";

    private static double SafeDivide(double numerator, double denominator) =>
        denominator <= 1e-9 ? 0.0 : numerator / denominator;
}
