using System.Globalization;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>
/// Builds the Mathcad-style calculation note (<see cref="CalcNoteDocument"/>) from a computed <see cref="BlastDesign"/>.
/// Every number comes from the engine (BlastDesign fields, MethodTrace, pattern holes); the builder only arranges them
/// and substitutes them into the published formula. A step whose trace entry is missing is skipped, never printed as zero.
/// Where the engine uses a TUNDRA rule or a Nepal practice value, the note says so next to the value.
/// </summary>
public static partial class CalcNoteBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // One canonical spelling per work, so the reference list deduplicates.
    private const string RcApprox = "TUNDRA engineering approximation";
    private const string NtnuRef = "NTNU 2A-05 (2006)";
    private const string Zb06 = "Zare & Bruland (2006)";
    private const string Holm82 = "Holmberg (1982)";
    private const string Phl94 = "Persson, Holmberg & Lee (1994), ch. 19";
    private const string Lk63 = "Langefors & Kihlström (1963)";
    private const string Jim95 = "Jimeno et al. (1995), ch. 22";
    private const string Lee02 = "Lee et al. (2002)";
    private const string Olof90 = "Olofsson (1990)";
    private const string DoedPractice = "Nepal practice (DoED Table 3-26), reference only";

    public static CalcNoteDocument Build(BlastDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        using InvariantCultureScope culture = InvariantCultureScope.Enter();
        Ctx c = new(design);

        List<CalcSection> sections =
        [
            new("1", "Scope and summary", Guard("Summary", () => SummaryBlocks(c))),
            new("2", "Design inputs", Guard("Design inputs", () => InputBlocks(c)), true),
            new("3", "Rock mass and its effect on the design", Guard("Rock mass", () => RockBlocks(c))),
            new("4", "Tunnel section", Guard("Geometry", () => GeometryBlocks(c))),
            new("5", c.VCut ? "Cut design (wedge / V-cut)" : "Cut design (NTNU parallel cut)",
                Guard("Cut design", () => c.VCut ? VCutBlocks(c) : NtnuCutBlocks(c))),
            new("6", "Burden, spacing and layout by group",
                Guard("Production zones", () => c.VCut ? VCutZoneBlocks(c) : NtnuZoneBlocks(c))),
            new("7", "Charging by hole group", Guard("Charging", () => ChargingBlocks(c))),
            new("8", "Round totals and specific values", Guard("Totals", () => TotalsBlocks(c))),
            new("9", "Firing and vibration", Guard("Firing", () => FiringVibrationBlocks(c))),
            new("10", "Fragmentation and perimeter damage", Guard("Fragmentation", () => FragmentationBlocks(c))),
            new("11", "Schedules", Guard("Schedules", () => TableBlocks(c)), true),
            new("A", "Appendix - formula trace (design audit)", Guard("Formula trace", () => TraceAppendix(c)), true)
        ];
        sections = Renumber(sections);
        sections = Annotate(sections);
        if (BuildTraceMap(sections) is { } map)
        {
            CalcSection s1 = sections[0];
            List<CalcBlock> blocks = s1.Blocks.ToList();
            int at = blocks.FindIndex(x => x is CalcSubheading { Title: "Warnings" });
            if (at < 0) at = blocks.Count;
            blocks.Insert(at, new CalcSubheading("", "Traceability map"));
            blocks.Insert(at + 1, map with { Id = "summary.tracemap" });
            sections[0] = s1 with { Blocks = Renumber([s1 with { Blocks = blocks }])[0].Blocks };
        }

        return new CalcNoteDocument(
            $"{Branding.ProductName} Blast Design Calculation Note",
            c.VCut ? "Swedish wedge / V-cut method after Langefors and Holmberg" : "NTNU parallel-cut method after Zare and Bruland",
            TitleBlock(c),
            sections,
            OutputStamp.Lines(design),
            OutputStamp.Watermark(design));
    }

    /// <summary>Marker text a failed block leaves behind; tests assert it never appears.</summary>
    public const string FailureMarker = "could not be generated";

    private static IReadOnlyList<CalcBlock> Guard(string what, Func<List<CalcBlock>> build)
    {
        try { return build(); }
        catch (Exception ex)
        {
            return [new CalcParagraph($"({what} {FailureMarker}: {Txt(ex.GetType().Name)}.)", true)];
        }
    }

    /// <summary>Sub-headings are numbered here, in document order, so no block carries a hard-coded number.</summary>
    private static List<CalcSection> Renumber(List<CalcSection> sections) =>
        sections.Select(sec =>
        {
            int k = 0;
            return sec with { Blocks = sec.Blocks.Select(b => b is CalcSubheading h ? h with { Number = $"{sec.Number}.{++k}" } : b).ToList() };
        }).ToList();

    private static List<CalcBlock> FiringVibrationBlocks(Ctx c)
    {
        List<CalcBlock> b = FiringBlocks(c);
        b.Add(new CalcSubheading("", "Vibration"));
        b.AddRange(VibrationBlocks(c));
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Context and trace lookup
    // ---------------------------------------------------------------------------------------------------------------

    private sealed class Ctx
    {
        public readonly BlastDesign D;
        public readonly DesignInput In;
        public readonly Trace T;
        public readonly bool VCut;
        /// <summary>Drill depth as displayed in the cut section (computed from the shown inputs); 0 until set.</summary>
        public double LShown;

        public Ctx(BlastDesign d)
        {
            D = d;
            In = d.Input;
            T = new Trace(d.MethodTrace);
            VCut = d.MethodModel == MethodModel.SwedishLangefors;
        }

        public double A => D.FaceArea;
        public double Vol => D.ExcavationVolume;
        /// <summary>Advance as applied by the engine: V = A x I.</summary>
        public double I => A > 0 && Vol > 0 ? Vol / A : In.Advance;
        public ExplosiveProduct P => In.ExplosiveSnapshot;
        public double Dm => In.HoleDiameter / 1000.0;
        public List<BlastHole> Holes => D.Pattern.Holes;
        public List<BlastHole> Charged => Holes.Where(h => !h.IsEmpty).ToList();
        public double Qmax => D.MaxChargePerDelayActual;
        public double QAllow
        {
            get
            {
                if (T.Get("PPV allowable charge per delay") is { } e && e.Value > 0) return e.Value;
                return DesignEngine.MaxChargePerDelayForPpvLimit(In);
            }
        }
        public double L => LShown > 0 ? LShown
            : T.Val("Four-section cut drill depth L") ?? T.Val("Drill depth reduced for V-cut apex limit") ?? T.Val("Drill depth (axial)")
              ?? (Holes.Any(h => h.Group == HoleGroupType.Stoping) ? Holes.Where(h => h.Group == HoleGroupType.Stoping).Average(h => h.Length) : 0);
        public double Qf => T.Val("Available fully coupled cartridge concentration qf") ?? T.Val("Available charge concentration") ?? 0;
        /// <summary>q_f from the explosive itself (rho pi d_c^2 / 4), unrounded.</summary>
        public double QfExact => P.Density * Math.PI * Math.Pow(P.CartridgeDiameter / 1000.0, 2) / 4.0;
    }

    /// <summary>One place that finds trace entries by Item: exact name first, then prefix (never a "cross-check" variant).</summary>
    private sealed class Trace(IReadOnlyList<DesignTraceEntry> items)
    {
        public IReadOnlyList<DesignTraceEntry> Items => items;

        public DesignTraceEntry? Get(string name)
        {
            DesignTraceEntry? exact = items.FirstOrDefault(t => string.Equals(t.Item.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (exact is not null && IsFinite(exact.Value)) return exact;
            return items.FirstOrDefault(t => t.Item.Trim().StartsWith(name, StringComparison.OrdinalIgnoreCase)
                                             && !t.Item.Contains("cross-check", StringComparison.OrdinalIgnoreCase)
                                             && IsFinite(t.Value));
        }

        public double? Val(string name) => Get(name)?.Value;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Formatting helpers
    // ---------------------------------------------------------------------------------------------------------------

    private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

    /// <summary>Significant-digit formatting, trailing zeros trimmed, never an exponent.</summary>
    private static string Sig(double v, int sig = 4)
    {
        if (!IsFinite(v)) return "-";
        if (v == 0) return "0";
        int mag = (int)Math.Floor(Math.Log10(Math.Abs(v)));
        int dec = Math.Clamp(sig - 1 - mag, 0, 8);
        string s = Math.Round(v, dec).ToString("F" + dec.ToString(Inv), Inv);
        if (s.Contains('.')) s = s.TrimEnd('0').TrimEnd('.');
        return s == "-0" ? "0" : s;
    }

    /// <summary>The value as it is printed (rounded to sig digits), so later lines reproduce from what the reader sees.</summary>
    private static double Shown(double v, int sig = 4) => double.TryParse(Sig(v, sig), NumberStyles.Float, Inv, out double r) ? r : v;

    private static string F(double v, int digits = 2) => IsFinite(v) ? v.ToString("F" + digits.ToString(Inv), Inv) : "-";
    private static string N(int v) => v.ToString(Inv);

    private static bool Close(double computed, double engine, double tol = 0.03) =>
        IsFinite(computed) && IsFinite(engine) && Math.Abs(computed - engine) <= tol * Math.Max(Math.Abs(engine), 1e-9) + 1e-9;

    /// <summary>Plain text made safe inside \text{...}.</summary>
    private static string Txt(string s) =>
        new(s.Where(ch => ch is not ('\\' or '{' or '}' or '^' or '_' or '$')).ToArray());

    private static string Squash(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();

    /// <summary>Trace unit to markup ("kg/m3" -> "kg/m^{3}", "kg/sm3" -> "kg/m^{3}", "-" -> "").</summary>
    private static string U(string unit)
    {
        if (string.IsNullOrWhiteSpace(unit) || unit.Trim() == "-") return "";
        string u = unit.Trim().Replace("sm3", "m3", StringComparison.Ordinal);
        u = Regex.Replace(u, @"(?<=[a-z])([23])(?![\d{])", "^{$1}");
        return u;
    }

    /// <summary>DoED figures are Nepal practice data, never a design basis: label every part that cites them.</summary>
    private static string Src(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return "TUNDRA engine (computed)";
        if (!source.Contains("DoED", StringComparison.OrdinalIgnoreCase)) return source.Trim();
        IEnumerable<string> parts = source.Split(';')
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .Select(p => p.Contains("DoED", StringComparison.OrdinalIgnoreCase) && !p.Contains("reference only", StringComparison.OrdinalIgnoreCase)
                ? $"Nepal practice ({Squash(p)}), reference only"
                : p);
        return string.Join("; ", parts);
    }

    private static bool IsDoed(string? s) => s is not null && s.Contains("DoED", StringComparison.OrdinalIgnoreCase);

    private static CalcStep St(string title, string symbol, string expression, string substituted, string result, string unit,
        string source, string note = "", CalcCheck? check = null, string[]? uses = null) =>
        new(title, symbol, expression, substituted, result, unit, Src(source), note, check, uses);

    private static void Add(List<CalcBlock> list, CalcStep? step)
    {
        if (step is not null) list.Add(step);
    }

    private static string Num(double v, int sig = 4) => Sig(v, sig);

    /// <summary>"HorseshoeTunnel" -> "Horseshoe tunnel"; the few names that need a hyphen or diacritic are listed.</summary>
    private static string Words(string pascal)
    {
        switch (pascal)
        {
            case "NonElectric": return "Non-electric";
            case "LangeforsKihlstrom": return "Langefors-Kihlström";
            case "DShapeTunnel": return "D-shape tunnel";
            case "DSectionTunnel": return "D-section tunnel";
            case "NTNU": return "NTNU";
            case "SmoothBlasting": return "Smooth blasting";
            case "DoedPractice": return "Nepal practice (DoED)";
            case "Nepal25mmPractice": return "Nepal 25 mm practice";
            case "NepalField": return "Nepal field";
            case "WideApex": return "Wide apex";
        }
        string s = Regex.Replace(pascal, @"(?<=[a-z0-9])(?=[A-Z])", " ");
        return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
    }

    private static string ExplosiveName(ExplosiveProduct p) => ProductStatus.NameWithStatus(p).Replace("User defined", "user defined", StringComparison.Ordinal);

    /// <summary>Delay label as drawn: digits = MS series, Roman numerals = LP series -> "MS-6" / "LP-3".</summary>
    private static string DelayName(string label)
    {
        label = (label ?? "").Trim();
        if (label.Length == 0 || label == "-" || label.Equals("Relief", StringComparison.OrdinalIgnoreCase)) return label.Length == 0 ? "-" : label;
        if (label.StartsWith("MS-", StringComparison.OrdinalIgnoreCase) || label.StartsWith("LP-", StringComparison.OrdinalIgnoreCase)) return label.ToUpperInvariant();
        if (label.All(char.IsDigit)) return "MS-" + label;
        if (label.All(ch => "IVXLivxl".Contains(ch))) return "LP-" + N(Roman(label));
        return label;
    }

    private static int Roman(string s)
    {
        Dictionary<char, int> v = new() { ['I'] = 1, ['V'] = 5, ['X'] = 10, ['L'] = 50 };
        int total = 0;
        s = s.ToUpperInvariant();
        for (int i = 0; i < s.Length; i++)
        {
            int cur = v[s[i]];
            total += i + 1 < s.Length && v[s[i + 1]] > cur ? -cur : cur;
        }
        return total;
    }

    private static string DelayNames(string labels) =>
        string.Join(", ", (labels ?? "").Split(new[] { ',', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(DelayName));

    private static string HoleDelay(BlastHole h) => h.IsEmpty || h.DelayNumber <= 0 ? "Relief" : DelayName(DelayReviewCsvExporter.FormatDetonatorLabel(h));

    // ---------------------------------------------------------------------------------------------------------------
    // Title block
    // ---------------------------------------------------------------------------------------------------------------

    private static IReadOnlyList<CalcKeyValue> TitleBlock(Ctx c)
    {
        DesignInput i = c.In;
        BlastDesign d = c.D;
        return
        [
            new("Project", i.ProjectName),
            new("Tunnel / shaft", i.TunnelName),
            new("Chainage", i.Chainage),
            new("Drawing / revision", $"{i.DrawingNo} Rev. {i.Revision}"),
            new("Design date", i.DesignDate.ToString("yyyy-MM-dd", Inv)),
            new("Prepared by", i.PreparedBy),
            new("Checked by", i.CheckedBy),
            new("Approved by", DesignApproval.IsApproved(d) ? DesignApproval.ApproverText(d) : "—"),
            new("Design status", DesignApproval.StatusText(d)),
            new("Geometry", $"{Words(i.GeometryType.ToString())}, {F(i.Width, 2)} m × {F(i.Height, 2)} m, area {F(d.FaceArea, 2)} m²"),
            new("Design method", BlastDesignMethodCatalog.Get(i.BlastDesignMethod).DisplayName),
            new("Cut", BlastDesignMethodCatalog.DisplayCut(d.CutMethodUsed))
        ];
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 1 Summary
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> SummaryBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        b.Add(new CalcParagraph(ScopeText(c)));
        b.Add(AssumptionsTable(c));
        if (FacePlot(c) is { } plot) b.Add(plot);

        b.Add(new CalcSubheading("", "Results and checks"));
        b.Add(SummaryChecksTable(c));
        b.Add(new CalcSubheading("", "Design basis"));
        b.Add(DesignBasisTable(c));
        b.Add(new CalcSubheading("", "Warnings"));
        b.Add(WarningsTable(c));
        return b;
    }

    private static string ScopeText(Ctx c)
    {
        DesignInput i = c.In;
        BlastDesign d = c.D;
        string s1 = $"Blast round for a {Words(i.GeometryType.ToString()).ToLowerInvariant()} section {F(i.Width, 2)} × {F(i.Height, 2)} m (A = {F(d.FaceArea, 2)} m²), advance {F(c.I, 2)} m, " +
                    $"Q = {Sig(i.QValue, 3)}, RMR = {Sig(i.RMR, 3)}.";
        string s2 = $"{(c.VCut ? "Swedish wedge / V-cut" : "NTNU parallel cut")}, {F(i.HoleDiameter, 0)} mm holes, {ExplosiveName(i.ExplosiveSnapshot)}, {Words(i.DetonatorSystem.ToString()).ToLowerInvariant()} detonators.";
        return s1 + " " + s2;
    }

    private static CalcTable AssumptionsTable(Ctx c)
    {
        List<IReadOnlyList<string>> rows = [];
        if (c.VCut)
        {
            rows.Add(["Cut", "V-cut, apex ≥ 60°, advance ≤ W/2 (Holmberg 1982; Olofsson 1990)"]);
            rows.Add(["Burden, spacing", "Langefors and Kihlström (1963); contour after Persson, Holmberg & Lee (1994)"]);
            rows.Add(["Charging", "Cut by Lee et al. (2002) Eq. 7; other groups by the Nepal practice rule (DoED Table 3-26), reference only"]);
        }
        else
        {
            rows.Add(["Cut", "NTNU parallel cut, stage by stage with R_e ≥ 1.8 (NTNU 2A-05 (2006) ch. 3, sec. 6.12)"]);
            rows.Add(["Burden, spacing", "NTNU 2A-05 (2006) Tables 3.2 and 3.3, corrected by k_bl and f_E"]);
            rows.Add(["Charging", "NTNU 2A-05 (2006) sec. 4.2, Table 6.1; contour after Persson, Holmberg & Lee (1994)"]);
            rows.Add(["Medium class", "Mean of the Poor and Good curves; Medium skill is the mean of Low and High (TUNDRA interpolation)"]);
        }
        rows.Add(["Firing", "MS series for the cut, LP series for the rest (Nepal practice, DoED Table 3-28), reference only"]);
        rows.Add(["Vibration", "Square-root scaled distance, site constants K and α (Siskind et al. 1980)"]);
        rows.Add(["Specific values", "Per solid m³ of excavation, V = A · I"]);
        rows.Add(["DoED Nepal guideline", "Reference only; never the design basis"]);
        return new CalcTable("Methods and assumptions", ["Item", "Basis"], rows, [], [1.6, 7]);
    }

    private static (double target, double band)? SpecificChargeTarget(Ctx c)
    {
        DesignTraceEntry? e = c.T.Get("Specific charge target");
        if (e is null || e.Value <= 0) return null;
        return (e.Value, c.VCut ? 30 : 25);
    }

    /// <summary>Stage 1 ratio (parsed from its trace text) and stage 2 ratio: the sec. 6.12 expansion check.</summary>
    private static double? MinExpansionRatio(Ctx c)
    {
        List<double> r = [];
        if (c.T.Items.FirstOrDefault(t => t.Item.StartsWith("Cut stage 1 hole 0", StringComparison.Ordinal)) is { } s1
            && Regex.Match(s1.Formula, @"ratio ([\d.]+)") is { Success: true } m1)
            r.Add(double.Parse(m1.Groups[1].Value, Inv));
        if (c.T.Val("Cut stage 2 expansion control") is { } s2) r.Add(s2);
        return r.Count == 0 ? null : r.Min();
    }

    private static CalcTable SummaryChecksTable(Ctx c)
    {
        BlastDesign d = c.D;
        DesignInput inp = c.In;
        List<IReadOnlyList<string>> rows = [];
        void Row(string item, string value, string limit, string result, string basis) => rows.Add([item, value, limit, result, basis]);

        Row("Total holes (charged + relief)", $"{N(d.TotalHoles)} ({N(c.Charged.Count)} charged)", "-", "-", "Pattern");
        Row("Total explosive", $"{F(d.TotalExplosiveKg, 2)} kg", "-", "-", "Sum of hole charges");
        Row("Total drilling", $"{F(d.TotalDrillingMetres, 1)} m", "-", "-", "Sum of hole lengths");
        Row("Face area / advance / volume", $"{F(d.FaceArea, 2)} m² / {F(c.I, 2)} m / {F(d.ExcavationVolume, 1)} m³", "-", "-", "V = A × I");
        if (inp.Advance > 0 && Math.Abs(c.I - inp.Advance) > 0.005 * inp.Advance)
            Row("Advance requested / achieved", $"{F(inp.Advance, 2)} / {F(c.I, 2)} m", "achieved ≥ requested", "Review: advance reduced",
                c.VCut ? "Apex-angle limit of the V-cut" : "Pull limit of the cut");

        if (SpecificChargeTarget(c) is { } t)
        {
            double dev = (d.SpecificCharge / t.target - 1) * 100;
            bool ok = Math.Abs(dev) <= t.band;
            Row("Specific charge", $"{F(d.SpecificCharge, 2)} kg/m³", $"{F(t.target, 2)} kg/m³ ±{F(t.band, 0)} % (TUNDRA review band)",
                ok ? "Within review band" : $"Outside review band ({(dev >= 0 ? "+" : "")}{F(dev, 0)} %)",
                c.VCut ? "V-cut field records" : "NTNU 2A-05 (2006) Fig. 4.1 × k_bl");
        }
        else Row("Specific charge", $"{F(d.SpecificCharge, 2)} kg/m³", "-", "-", "Q_tot / (A × I)");

        if (c.T.Get("DoED Table 6-9") is { } doed)
            Row("Specific charge, Nepal practice (DoED Table 6-9), reference only", $"{F(d.SpecificCharge, 2)} kg/m³", $"{F(doed.Value, 2)} kg/m³ (reference only)", "Cross-check only", "DoED Table 6-9, quantity estimation");

        Row("Specific drilling", $"{F(d.SpecificDrilling, 2)} m/m³", "-", "-", "sum(l_h) / (A × I)");
        Row("Charge concentration (round average)", $"{F(d.ChargeConcentration, 3)} kg/m", "-", "-", "Q_tot / sum(l_h)");

        if (inp.MaxChargePerDelay > 0)
            Row("Max charge per delay vs input limit", $"{F(d.MaxChargePerDelayActual, 2)} kg", $"{F(inp.MaxChargePerDelay, 1)} kg", d.MaxChargePerDelayActual <= inp.MaxChargePerDelay + 1e-9 ? "Pass" : "Fail", "Input limit");
        if (c.QAllow > 0)
            Row("Max charge per delay vs PPV-allowable charge", $"{F(d.MaxChargePerDelayActual, 2)} kg", $"{F(c.QAllow, 2)} kg", d.MaxChargePerDelayActual <= c.QAllow + 1e-9 ? "Pass" : "Fail", "Square-root scaled distance");
        if (d.PpvLimit > 0)
            Row("Estimated PPV", $"{F(d.PpvEstimate, 2)} mm/s", $"{F(d.PpvLimit, 1)} mm/s", d.IsPpvWithinLimit ? "Pass" : "Fail", "Siskind et al. (1980)");
        else
            Row("Estimated PPV", $"{F(d.PpvEstimate, 2)} mm/s", "no limit entered", "-", "Siskind et al. (1980)");

        if (c.T.Get("NTNU closure: deviation") is { } dev8)
            Row("Closure: actual vs necessary holes", $"{(dev8.Value >= 0 ? "+" : "")}{F(dev8.Value, 1)} %", "TUNDRA ±10 %; NTNU 2A-05 (2006) sec. 3.47: max 5 %",
                Math.Abs(dev8.Value) <= 5 ? "Within both" : Math.Abs(dev8.Value) <= 10 ? "Within TUNDRA tolerance, exceeds the book's 5 %" : "Outside both", "NTNU 2A-05 (2006) sec. 3.47");
        if (c.T.Get("Supplied relief-hole area") is { } sup && c.T.Get("Required relief-hole area") is { } req)
            Row("Relief-hole area supplied vs required", $"{F(sup.Value, 0)} cm²", $"{F(req.Value, 0)} cm²", sup.Value + 1e-9 >= req.Value ? "Pass" : "Review", "NTNU 2A-05 (2006) Fig. 3.7");
        if (!c.VCut && MinExpansionRatio(c) is { } rmin)
            Row("Cut expansion ratio R_e, stages 1-2", F(rmin, 2), "≥ 1.8", rmin >= 1.8 ? "Pass" : "Review", "NTNU 2A-05 (2006) sec. 6.12");
        if (c.T.Get("V-cut apex angle") is { } apex)
            Row("V-cut apex angle", $"{F(apex.Value, 1)}°", "≥ 60°", apex.Value >= 60 - 1e-6 ? "Pass" : "Review", "Holmberg (1982)");
        double ovb = d.PredictedOutcomes.Damage.OverbreakIndicator;
        if (ovb > 0)
            Row("Contour overbreak indicator OI", F(ovb, 2), "≤ 1.0", ovb <= 1.0 ? "Pass" : "Review", "TUNDRA index");
        Row("Warnings", N(d.Warnings.Count), "-", d.Warnings.Any(w => w.Severity == WarningSeverity.Error) ? "Errors present" : d.Warnings.Count > 0 ? "Review" : "None", "See below");

        return new CalcTable("Summary results and checks", ["Quantity / check", "Value", "Limit / target", "Result", "Basis"], rows, [],
            [3.2, 2.2, 2.8, 2.4, 2.6]);
    }

    private static CalcTable WarningsTable(Ctx c)
    {
        List<IReadOnlyList<string>> rows = c.D.Warnings.Select(w => (IReadOnlyList<string>)[w.Code, w.Severity.ToString(), w.Message, w.Recommendation]).ToList();
        if (rows.Count == 0) rows.Add(["-", "-", "No warnings.", ""]);
        return new CalcTable("Warnings and checks", ["Code", "Severity", "Message", "Recommendation"], rows, [], [0.8, 1, 5, 4], false, null, 7.5);
    }

    private static CalcTable DesignBasisTable(Ctx c)
    {
        BlastDesign d = c.D;
        DesignInput i = c.In;
        string explosive = i.HasZonePlan()
            ? i.ZoneProductSummary(p => p.Manufacturer + " - " + ExplosiveName(p))
            : i.ExplosiveSnapshot.Manufacturer + " - " + ExplosiveName(i.ExplosiveSnapshot);
        CutRecommendationResult r = d.CutRecommendation;
        List<IReadOnlyList<string>> rows =
        [
            ["Geometry", Words(i.GeometryType.ToString()), "Area", F(d.FaceArea, 2) + " m²"],
            ["Advance", F(c.I, 2) + " m", "Excavation volume", F(d.ExcavationVolume, 2) + " m³"],
            ["Rock", Words(i.RockType.ToString()), "RMR / Q", $"{F(i.RMR, 0)} / {F(i.QValue, 2)}"],
            ["Equipment", Words(i.DrillingEquipment.ToString()), "Cut method", BlastDesignMethodCatalog.DisplayCut(d.CutMethodUsed)],
            ["Blast design method", BlastDesignMethodCatalog.Get(i.BlastDesignMethod).DisplayName, "Recommended cut", BlastDesignMethodCatalog.DisplayCut(r.RecommendedMethod)],
            ["Blastability class", d.GeologyBasis.BlastabilityClass, "Cut recommendation", r.Reason],
            ["Explosive", explosive, "Detonator", Words(i.DetonatorSystem.ToString())],
            ["Azimuth", F(i.AzimuthDegrees, 1) + "°", "Gradient", F(i.GradientPercent, 2) + " %"]
        ];
        return new CalcTable("Design basis", ["Item", "Value", "Item", "Value"], rows, [], [2.2, 3.4, 2.2, 3.4]);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Face plot
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcFacePlot? FacePlot(Ctx c)
    {
        List<ChartPoint> profile = [];
        try
        {
            foreach (ProfilePoint p in TunnelSectionCatalog.Build(c.In).SampledBoundary)
                if (IsFinite(p.X) && IsFinite(p.Y)) profile.Add(new ChartPoint(p.X, p.Y));
        }
        catch (ArgumentException) { return null; }
        if (profile.Count < 3) return null;
        if (profile[0] != profile[^1]) profile.Add(profile[0]);

        List<FaceHole> holes = c.Holes
            .Where(h => IsFinite(h.X) && IsFinite(h.Y))
            .Select(h => new FaceHole(h.X, h.Y,
                h.Diameter > 0 ? h.Diameter : h.IsEmpty ? c.In.EmptyHoleDiameter : c.In.HoleDiameter,
                RoundCadPalette.ForGroup(h.Group), h.IsEmpty, h.HoleId))
            .ToList();
        // Relief holes are drawn and listed by the renderer itself: one legend entry only, same order and symbols in both notes.
        List<(string Label, string ColorHex)> legend = GroupOrder
            .Where(g => g != HoleGroupType.Empty && c.Holes.Any(h => h.Group == g))
            .Select(g => ($"{GroupName(g)} ({c.Holes.Count(h => h.Group == g)})", RoundCadPalette.ForGroup(g)))
            .ToList();
        return new CalcFacePlot($"Face view, {c.In.Chainage}: {c.Holes.Count} holes, dimensions in metres", profile, holes, legend);
    }

    private static readonly HoleGroupType[] GroupOrder =
        [HoleGroupType.Empty, HoleGroupType.Cut, HoleGroupType.Auxiliary, HoleGroupType.Stoping, HoleGroupType.Contour, HoleGroupType.Lifter];

    private static string GroupName(HoleGroupType g) => g switch
    {
        HoleGroupType.Empty => "Relief",
        _ => g.ToString()
    };

    // ---------------------------------------------------------------------------------------------------------------
    // 2 Inputs
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcInput I(string desc, string sym, string value, string unit, string source = "Input") =>
        new(desc, sym, value, unit, Src(source));

    private static CalcInput I(string desc, string sym, double value, string unit, string source = "Input", int sig = 4) =>
        new(desc, sym, Sig(value, sig), unit, Src(source));

    private static List<CalcBlock> InputBlocks(Ctx c)
    {
        DesignInput i = c.In;
        ExplosiveProduct p = i.ExplosiveSnapshot;
        List<CalcBlock> b = [];

        List<CalcInput> geo =
        [
            I("Section type", "\\text{type}", Words(i.GeometryType.ToString()), ""),
            I("Section width", "W", i.Width, "m"),
            I("Section height", "H", i.Height, "m")
        ];
        if (i.ArchRadius > 0) geo.Add(I("Arch radius", "r_{arch}", i.ArchRadius, "m"));
        if (i.SidewallHeight > 0) geo.Add(I("Sidewall height", "H_{sw}", i.SidewallHeight, "m"));
        geo.Add(I("Requested advance per round", "I_{req}", i.Advance, "m"));
        geo.Add(I("Overbreak allowance", "\\Delta_{ob}", i.OverbreakAllowance, "m"));
        geo.Add(I("Excavation method", "\\text{method}", Words(i.ExcavationMethod.ToString()), ""));
        geo.Add(I("Chainage", "\\text{CH}", i.Chainage, ""));
        geo.Add(I("Drive azimuth", "\\theta_{az}", i.AzimuthDegrees, "\\deg"));
        geo.Add(I("Gradient", "g", i.GradientPercent, "%"));
        b.Add(new CalcInputGroup("Geometry and setting-out", geo));

        string rockSource = i.RockCatalogId.Length > 0 && RockCatalog.Find(i.RockCatalogId) is not null ? "Rock library" : "Input";
        List<CalcInput> rock =
        [
            I("Rock type", "\\text{rock}", Words(i.RockType.ToString()), "", rockSource),
            I("Weathering grade", "\\text{W}", Words(i.WeatheringGrade.ToString()), "", rockSource),
            I("Rock density", "\\rho_{r}", i.RockDensityGcm3, "g/cm^{3}", rockSource),
            I("Uniaxial compressive strength", "UCS", i.UCS, "MPa", rockSource),
            I("Tensile strength", "\\sigma_{t}", i.TensileStrengthMpa, "MPa", rockSource)
        ];
        if (i.ProtodyakonovF > 0) rock.Add(I("Protodyakonov strength coefficient", "f_{P}", i.ProtodyakonovF, "-", rockSource));
        rock.Add(I("Rock mass rating", "RMR", i.RMR, "-", rockSource));
        rock.Add(I("Rock-mass quality (Q-value)", "Q_{rm}", i.QValue, "-", rockSource));
        if (i.RockMassQualityClass is >= 1 and <= 6) rock.Add(I("Rock class entered", "\\text{class}", RomanClass[i.RockMassQualityClass], "", "Input"));
        rock.Add(I("Rock quality designation", "RQD", i.RQD, "%", rockSource));
        rock.Add(I("Joint spacing", "s_{j}", i.JointSpacing, "m", rockSource));
        if (!double.IsNaN(i.DominantDipDirectionDeg) && !double.IsNaN(i.DominantDipAngleDeg))
        {
            rock.Add(I(i.IsFoliated ? "Foliation dip direction" : "Joint set dip direction", "DD", i.DominantDipDirectionDeg, "\\deg", rockSource));
            rock.Add(I(i.IsFoliated ? "Foliation dip angle" : "Joint set dip angle", "DA", i.DominantDipAngleDeg, "\\deg", rockSource));
        }
        rock.Add(I("Groundwater", "\\text{GW}", Words(i.Groundwater.ToString()), "", rockSource));
        rock.Add(I("NTNU blastability class (SPR)", "\\text{SPR}", i.SprClass.ToString(), "", NtnuRef + ", sec. 3.1"));
        rock.Add(I("Drilling skill level (k_bl curve)", "\\text{skill}", i.SkillLevel.ToString(), "", NtnuRef + ", Fig. 3.10"));
        b.Add(new CalcInputGroup("Rock mass", rock));

        string rigSource = i.DrillRigId.Length > 0 && DrillRigCatalog.Find(i.DrillRigId) is not null ? "Drill rig library" : "Input";
        List<CalcInput> drilling =
        [
            I("Drilling equipment", "\\text{rig}", Words(i.DrillingEquipment.ToString()), "", rigSource),
            I("Charged hole diameter", "d_{mm}", i.HoleDiameter, "mm", rigSource),
            I("Relief (empty) hole diameter", "d_{g,mm}", i.EmptyHoleDiameter, "mm", rigSource),
            I("Relief hole count (0 = automatic)", "n_{r,in}", N(i.EmptyHoleCount), "", "Input"),
            I("Maximum practical drill depth", "L_{max}", i.MaxPracticalDepth, "m", rigSource),
            I("Collaring error", "e_{c}", i.CollaringErrorM, "m", "Input"),
            I("Angular drilling deviation", "e_{a}", i.AngularDeviationMPerM, "m/m", "Input"),
            I("Drilling accuracy", "\\text{acc}", i.DrillingAccuracyPercent, "%", "Input"),
            I("Lookout angle", "\\lambda", i.LookoutAngle, "\\deg", "Input"),
            I("Boundary clearance", "c_{b}", i.BoundaryClearanceM, "m", "Input"),
            I("Contour quality class", "\\text{CQ}", Words(i.ContourQuality.ToString()), "", NtnuRef + ", sec. 3.31")
        ];
        if (c.VCut)
        {
            drilling.Add(I("V-cut style", "\\text{V}", Words(i.VCutStyle.ToString()), "", "Input"));
            drilling.Add(I("V-cut half-angle from axis", "\\theta_{V}", i.VCutAngleAxisDeg, "\\deg", "Input"));
        }
        b.Add(new CalcInputGroup("Drilling", drilling));

        string productSource = p.IsUserDefined
            ? $"Input (user-defined; {ProductStatus.Label(p.VerificationStatus)})"
            : $"Explosive library [{ProductStatus.Label(p.VerificationStatus)}]";
        List<CalcInput> expl =
        [
            I("Explosive product", "\\text{product}", ExplosiveName(p), "", productSource),
            I("Explosive density", "\\rho", p.Density, "kg/m^{3}", productSource),
            I("Cartridge diameter", "d_{c,mm}", p.CartridgeDiameter, "mm", productSource),
            I("Cartridge length", "l_{c}", p.CartridgeLength, "mm", productSource),
            I("Cartridge mass", "m_{c}", p.CartridgeMass, "kg", productSource),
            I("Velocity of detonation", "VOD", p.VOD, "m/s", productSource),
            I("Relative weight strength (ANFO = 100)", "RWS", p.RWS, "-", productSource),
            I("Coupling ratio", "\\phi", i.CouplingRatio, "-"),
            I("Contour charging mode", "\\text{mode}", Words(i.ContourChargingMode.ToString()), "", Phl94),
            I("Detonator system", "\\text{det}", Words(i.DetonatorSystem.ToString()), "", "Input"),
            I("Cut interval (0 = method default)", "\\Delta t_{cut,in}", N(i.CutIntervalMs), "ms", "Input"),
            I("Maximum charge per delay", "Q_{lim}", i.MaxChargePerDelay, "kg", "Input")
        ];
        if (i.HasZonePlan())
            expl.Add(I("Zone product plan", "\\text{zones}", i.ZoneProductSummary(ExplosiveName), "", "Input (per-zone products)"));
        foreach ((double v, string desc, string sym) in new[]
                 {
                     (i.CutChargeMultiplier, "Cut charge multiplier", "m_{cut,in}"), (i.LifterChargeMultiplier, "Lifter charge multiplier", "m_{lift,in}"),
                     (i.StopingChargeMultiplier, "Stoping charge multiplier", "m_{stop,in}"), (i.ContourChargeMultiplier, "Contour charge multiplier", "m_{cont,in}")
                 })
            if (Math.Abs(v - 1) > 1e-9) expl.Add(I(desc, sym, v, "-", "Input"));
        b.Add(new CalcInputGroup("Explosive and initiation", expl));

        b.Add(new CalcInputGroup("Vibration and damage",
        [
            I("Receiver distance", "R", i.VibrationDistance, "m"),
            I("Site constant", "K", i.PpvSiteConstantK, "mm/s", "Input (site-calibrated)"),
            I("Attenuation exponent", "\\alpha", i.PpvAttenuationAlpha, "-", "Input (site-calibrated)"),
            I("PPV limit", "PPV_{lim}", i.PpvLimit, "mm/s", "Input"),
            I("Mucking oversize limit", "x_{o}", i.MuckingOversizeLimitM, "m", "Input"),
            I("Damage critical PPV", "V_{crit}", i.DamageCriticalPpvMms, "mm/s", "Input"),
            I("Damage model constants k, a, b", "k, a, b", $"{Sig(i.DamagePpvConstantK)}, {Sig(i.DamagePpvExponentA)}, {Sig(i.DamagePpvExponentB)}", "-", "Holmberg & Persson (1979)"),
            I("Damage charge segment length", "\\Delta L", i.DamageChargeSegmentLengthM, "m", "Input")
        ]));
        b.Add(new CalcSubheading("", "Derived parameters"));
        b.Add(St("Charged hole diameter in metres", "d", "\\frac{d_{mm}}{1000}", $"\\frac{{{Sig(i.HoleDiameter)}}}{{1000}}", Sig(i.HoleDiameter / 1000.0, 4), "m", "Unit conversion"));
        if (i.EmptyHoleDiameter > 0)
            b.Add(St("Relief hole diameter in metres", "d_{g}", "\\frac{d_{g,mm}}{1000}", $"\\frac{{{Sig(i.EmptyHoleDiameter)}}}{{1000}}", Sig(i.EmptyHoleDiameter / 1000.0, 4), "m", "Unit conversion"));
        b.Add(St("Cartridge diameter in metres", "d_{c}", "\\frac{d_{c,mm}}{1000}", $"\\frac{{{Sig(p.CartridgeDiameter)}}}{{1000}}", Sig(p.CartridgeDiameter / 1000.0, 4), "m", "Unit conversion"));
        if (p.RWS > 0)
            b.Add(St("Relative weight strength", "s", "\\frac{RWS}{100}", $"\\frac{{{Sig(p.RWS)}}}{{100}}", Sig(p.RWS / 100.0, 3), "-", Lk63, "ANFO = 1."));
        AddChargeConcentration(c, b);
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 3 Geometry
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> GeometryBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        AddFig(b, () => SectionDrawing(c));
        if (c.A > 0)
            b.Add(St("Face area", "A", "", $"\\text{{{Txt(Words(c.In.GeometryType.ToString()))}, W = {Sig(c.In.Width)} m, H = {Sig(c.In.Height)} m}}",
                Sig(c.A), "m^{2}", "TUNDRA section catalogue", "Polygon area of the theoretical profile.", null, ["W", "H"]));
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 6 Totals
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> TotalsBlocks(Ctx c)
    {
        BlastDesign d = c.D;
        List<CalcBlock> b = [];
        double sumL = d.Pattern.Holes.Sum(h => h.Length);
        int charged = c.Charged.Count(h => h.ChargeKg > 0);
        string eng = "TUNDRA engine (computed)";

        if (c.A > 0 && c.Vol > 0)
            b.Add(St("Excavation volume per round", "V", "A \\cdot I", $"{Sig(c.A)} \\cdot {Sig(c.I)}", Sig(c.Vol), "m^{3}", "TUNDRA section catalogue", "I is the advance applied after the method's limit."));
        b.Add(St("Holes placed", "N_{h}", "", $"\\text{{all groups, Table: layout by group}}", N(d.TotalHoles), "-", eng));
        b.Add(St("Charged holes", "N_{ch}", "", "\\text{relief holes excluded}", N(charged), "-", eng));
        b.Add(St("Total explosive", "Q_{tot}", "\\Sigma Q_{h}", $"\\text{{sum over {N(charged)} charged holes}}", Sig(d.TotalExplosiveKg), "kg", eng));
        int cartridges = (int)c.Charged.Where(h => h.ChargeKg > 0).Sum(h => Math.Ceiling(h.BottomCartridgeCount - 1e-6) + Math.Ceiling(h.ColumnCartridgeCount - 1e-6));
        if (cartridges > 0)
            b.Add(St("Cartridges to issue", "N_{cart}", "\\Sigma \\text{ceil}(n_{c})", "\\text{rounded up per hole}", N(cartridges), "-", eng));
        b.Add(St("Total drilled length", "\\Sigma l", "\\Sigma l_{h}", $"\\text{{sum over {N(d.TotalHoles)} holes}}", Sig(sumL), "m", eng));
        if (c.Vol > 0)
        {
            double calcQ = d.TotalExplosiveKg / c.Vol;
            (double target, double band)? tgt = SpecificChargeTarget(c);
            CalcCheck? chk = tgt is null ? null
                : new CalcCheck($"target {Sig(tgt.Value.target, 3)} kg/m³ ±{F(tgt.Value.band, 0)} %",
                    Math.Abs(d.SpecificCharge - tgt.Value.target) <= tgt.Value.band / 100.0 * tgt.Value.target ? CheckState.Pass : CheckState.Warn);
            b.Add(St("Specific charge", "q", "\\frac{Q_{tot}}{A \\cdot I}", Close(calcQ, d.SpecificCharge, 0.01) ? $"\\frac{{{Sig(d.TotalExplosiveKg)}}}{{{Sig(c.A)} \\cdot {Sig(c.I)}}}" : "",
                Sig(d.SpecificCharge), "kg/m^{3}", eng, "", chk));
            if (SpecificChargeTarget(c) is not null)
                b.AddRange(c.VCut ? VCutTargetBlocks(c) : NtnuTargetBlocks(c));
            double calcD = sumL / c.Vol;
            b.Add(St("Specific drilling", "q_{d}", "\\frac{\\Sigma l}{A \\cdot I}", Close(calcD, d.SpecificDrilling, 0.01) ? $"\\frac{{{Sig(sumL)}}}{{{Sig(c.A)} \\cdot {Sig(c.I)}}}" : "",
                Sig(d.SpecificDrilling), "m/m^{3}", eng));
        }
        if (sumL > 0)
            b.Add(St("Mean charge concentration", "q_{avg}", "\\frac{Q_{tot}}{\\Sigma l}", Close(d.TotalExplosiveKg / sumL, d.ChargeConcentration, 0.01) ? $"\\frac{{{Sig(d.TotalExplosiveKg)}}}{{{Sig(sumL)}}}" : "",
                Sig(d.ChargeConcentration), "kg/m", eng));

        if (c.T.Get("DoED Table 6-9") is { } doed)
            b.Add(St("Nepal practice quantity estimate (DoED Table 6-9), reference only", "q_{DoED}", "", $"\\text{{face {Sig(c.A, 3)} m², {Txt(c.In.SprClass.ToString())}}}", Sig(doed.Value), "kg/m^{3}",
                "DoED Table 6-9",
                "Cross-check only: not the design basis, not the target, never changes the pattern."));
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 7 Vibration
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> VibrationBlocks(Ctx c)
    {
        DesignInput i = c.In;
        BlastDesign d = c.D;
        List<CalcBlock> b = [];
        bool valid = i.VibrationDistance > 0 && i.PpvSiteConstantK > 0 && i.PpvAttenuationAlpha > 0;
        if (!valid)
        {
            b.Add(new CalcParagraph("Receiver distance, K and α must be above zero; no vibration steps.", true));
            return b;
        }
        const string law = "Siskind et al. (1980), USBM RI 8507";
        double qAllow = c.QAllow;
        if (qAllow > 0 && i.PpvLimit > 0)
        {
            b.Add(St("Allowable charge per delay", "Q_{allow}", "R^{2} \\cdot (\\frac{PPV_{lim}}{K})^{\\frac{2}{\\alpha}}",
                $"{Sig(i.VibrationDistance)}^{{2}} \\cdot (\\frac{{{Sig(i.PpvLimit)}}}{{{Sig(i.PpvSiteConstantK)}}})^{{\\frac{{2}}{{{Sig(i.PpvAttenuationAlpha)}}}}}",
                Sig(qAllow), "kg", law, "Inverse of the scaled-distance law.",
                new CalcCheck($"Q_max {Sig(d.MaxChargePerDelayActual, 3)} kg ≤ Q_allow", d.MaxChargePerDelayActual <= qAllow + 1e-9 ? CheckState.Pass : CheckState.Fail)));
        }
        if (d.MaxChargePerDelayActual > 0)
        {
            double sd = i.VibrationDistance / Math.Sqrt(d.MaxChargePerDelayActual);
            b.Add(St("Scaled distance", "SD", "\\frac{R}{\\sqrt{Q_{max}}}", $"\\frac{{{Sig(i.VibrationDistance)}}}{{\\sqrt{{{Sig(d.MaxChargePerDelayActual)}}}}}", Sig(sd), "m/kg^{1/2}", law));
            if (d.PpvEstimate > 0)
                b.Add(St("Predicted peak particle velocity", "PPV", "K \\cdot (\\frac{R}{\\sqrt{Q_{max}}})^{-\\alpha}",
                    $"{Sig(i.PpvSiteConstantK)} \\cdot (\\frac{{{Sig(i.VibrationDistance)}}}{{\\sqrt{{{Sig(d.MaxChargePerDelayActual)}}}}})^{{-{Sig(i.PpvAttenuationAlpha)}}}",
                    Sig(d.PpvEstimate), "mm/s", law, "",
                    i.PpvLimit > 0 ? new CalcCheck($"PPV ≤ {Sig(i.PpvLimit)} mm/s", d.IsPpvWithinLimit ? CheckState.Pass : CheckState.Fail) : null));
        }
        AddFig(b, () => PpvChart(c));
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 8 Fragmentation and damage
    // ---------------------------------------------------------------------------------------------------------------

    private const string KuzRamSrc = "Cunningham (1983), Kuz-Ram model";

    private static List<CalcBlock> FragmentationBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        FragmentationPrediction f = c.D.PredictedOutcomes.Fragmentation;
        bool haveFrag = f.MeanFragmentXmM > 0 && f.UniformityIndexN > 0;

        b.Add(new CalcSubheading("8.1", "Rock factor and Kuz-Ram fragmentation"));
        b.Add(new CalcParagraph("Kuz-Ram was calibrated on bench blasting: indicative for a tunnel round.", true));
        if (c.T.Get("Blastability index BI") is { } bi)
        {
            string parts = string.Join(" + ", new[] { "BI rock-mass description RMD", "BI joint plane spacing JPS", "BI joint plane orientation JPO", "BI specific gravity influence SGI", "BI hardness H" }
                .Select(n => c.T.Get(n)).Where(e => e is not null).Select(e => Sig(e!.Value, 4)));
            b.Add(St("Blastability index", "BI", "0.5 \\cdot (RMD + JPS + JPO + SGI + H_{BI})", parts.Length > 0 ? $"0.5 \\cdot ({parts})" : "", Sig(bi.Value), "-",
                "TUNDRA rock factor after Lilly (1986) (engineering approximation)",
                "TUNDRA scales differ from Lilly's table; BI feeds only A_r."));
            if (c.T.Get("Predicted rock factor A") is { } a && a.Formula.Contains("0.12", StringComparison.Ordinal))
                b.Add(St("Rock factor", "A_{r}", "0.12 \\cdot BI", Close(0.12 * bi.Value, a.Value, 0.03) ? $"0.12 \\cdot {Sig(bi.Value)}" : "", Sig(a.Value), "-", "Cunningham (1983), Kuz-Ram model"));
        }
        else if (f.RockFactorA > 0)
            b.Add(St("Rock factor", "A_{r}", "", "", Sig(f.RockFactorA), "-", "Cunningham (1983), Kuz-Ram model", "Fallback from the blastability class.", null, ["D_{ch}"]));

        if (c.T.Get("Predicted mean fragment Xm") is { } xm && haveFrag)
        {
            if (c.Charged.Count(h => h.ChargeKg > 0) > 0)
                b.Add(St("Mean charge per charged hole", "Q_{mean}", "\\frac{Q_{tot}}{N_{ch}}", $"\\frac{{{Sig(c.D.TotalExplosiveKg)}}}{{{N(c.Charged.Count(h => h.ChargeKg > 0))}}}",
                    Sig(c.D.TotalExplosiveKg / c.Charged.Count(h => h.ChargeKg > 0), 4), "kg", "TUNDRA engine (computed)"));
            Match m = Regex.Match(xm.Formula, @"K=([\d.]+) kg/m3, Qavg=([\d.]+) kg");
            string subst = "";
            if (m.Success && f.RockFactorA > 0 && c.P.RWS > 0
                && double.TryParse(m.Groups[1].Value, NumberStyles.Float, Inv, out double kk) && double.TryParse(m.Groups[2].Value, NumberStyles.Float, Inv, out double qq))
            {
                double calc = f.RockFactorA * Math.Pow(kk, -0.8) * Math.Pow(qq, 1.0 / 6.0) * Math.Pow(115.0 / c.P.RWS, 19.0 / 30.0);
                if (Close(calc / 100.0, xm.Value, 0.03))
                    subst = $"{Sig(f.RockFactorA)} \\cdot {m.Groups[1].Value}^{{-0.8}} \\cdot {m.Groups[2].Value}^{{\\frac{{1}}{{6}}}} \\cdot (\\frac{{115}}{{{Sig(c.P.RWS)}}})^{{\\frac{{19}}{{30}}}}";
            }
            b.Add(St("Mean fragment size (Kuznetsov)", "X_{m}", "A_{r} \\cdot q^{-0.8} \\cdot Q_{mean}^{\\frac{1}{6}} \\cdot (\\frac{115}{RWS})^{\\frac{19}{30}}", subst, Sig(xm.Value * 100), "cm", "Kuznetsov (1973)",
                $"X_m = {Sig(xm.Value)} m."));
        }
        if (c.T.Get("Predicted uniformity index n") is { } n && haveFrag)
        {
            string bs = c.VCut ? "B" : "V_{stop}", ss = c.VCut ? "S" : "E_{stop}";
            b.Add(St("Drilling deviation", "W_{d}", "I \\cdot acc", "", Sig(c.I * c.In.DrillingAccuracyPercent / 100.0, 3), "m", KuzRamSrc, "Advance × drilling accuracy.", null, ["I", "\\text{acc}"]));
            b.Add(St("Uniformity index (Cunningham)", "n_{u}", $"(2.2 - \\frac{{14 \\cdot {bs}}}{{d_{{mm}}}}) \\cdot \\sqrt{{\\frac{{1 + {ss}/{bs}}}{{2}}}} \\cdot (1 - \\frac{{W_{{d}}}}{{{bs}}}) \\cdot \\frac{{l_{{h}}}}{{I_{{req}}}}", "", Sig(n.Value), "-", KuzRamSrc,
                "Limited by the engine to 0.45 to 3.0; I_req stands in for bench height."));
        }
        if (haveFrag && f.CharacteristicSizeXcM > 0)
        {
            double calcXc = f.MeanFragmentXmM / Math.Pow(0.693, 1.0 / f.UniformityIndexN);
            b.Add(St("Characteristic size (Rosin-Rammler)", "X_{c}", "\\frac{X_{m}}{0.693^{\\frac{1}{n_{u}}}}",
                Close(calcXc, f.CharacteristicSizeXcM, 0.03) ? $"\\frac{{{Sig(f.MeanFragmentXmM)}}}{{0.693^{{\\frac{{1}}{{{Sig(f.UniformityIndexN)}}}}}}}" : "", Sig(f.CharacteristicSizeXcM), "m", KuzRamSrc));
            if (f.P80M > 0)
            {
                double calc80 = f.CharacteristicSizeXcM * Math.Pow(Math.Log(5.0), 1.0 / f.UniformityIndexN);
                b.Add(St("80 % passing size", "P_{80}", "X_{c} \\cdot (\\ln 5)^{\\frac{1}{n_{u}}}",
                    Close(calc80, f.P80M, 0.03) ? $"{Sig(f.CharacteristicSizeXcM)} \\cdot (\\ln 5)^{{\\frac{{1}}{{{Sig(f.UniformityIndexN)}}}}}" : "", Sig(f.P80M), "m", KuzRamSrc,
                    f.P50M > 0 ? $"P_50 = X_m = {Sig(f.P50M, 3)} m." : ""));
            }
            b.Add(St("Oversize fraction", "P_{ov}", "100 \\cdot e^{-(x_{o}/X_{c})^{n_{u}}}",
                Close(100 * Math.Exp(-Math.Pow(c.In.MuckingOversizeLimitM / f.CharacteristicSizeXcM, f.UniformityIndexN)), f.OversizePercent, 0.05) || f.OversizePercent < 0.05
                    ? $"100 \\cdot e^{{-({Sig(c.In.MuckingOversizeLimitM)}/{Sig(f.CharacteristicSizeXcM)})^{{{Sig(f.UniformityIndexN)}}}}}" : "",
                Sig(f.OversizePercent, 3), "%", KuzRamSrc, $"Fines below 0.025 m: {Sig(f.FinesPercent, 3)} %."));
        }
        AddFig(b, () => FragmentationChart(c));

        b.Add(new CalcSubheading("8.2", "Perimeter damage (Holmberg and Persson)"));
        DamagePrediction dm = c.D.PredictedOutcomes.Damage;
        DesignInput inp = c.In;
        const string hp = "Holmberg & Persson (1979)";
        bool any = dm.CutDamageRadiusM > 0 || dm.StopingDamageRadiusM > 0 || dm.ContourDamageRadiusM > 0;
        if (any)
        {
            const string ppvLaw = "PPV = k \\cdot (\\Sigma q_{i} \\cdot \\Delta L_{i} \\cdot ((z - z_{i})^{2} + r^{2})^{-\\frac{b}{2a}})^{a}";
            double first = dm.CutDamageRadiusM > 0 ? dm.CutDamageRadiusM : dm.StopingDamageRadiusM > 0 ? dm.StopingDamageRadiusM : dm.ContourDamageRadiusM;
            string firstName = dm.CutDamageRadiusM > 0 ? "cut" : dm.StopingDamageRadiusM > 0 ? "stoping" : "contour";
            double wr = dm.ContourDamageRadiusM > 0 ? dm.ContourDamageRadiusM : first;
            string wn = dm.ContourDamageRadiusM > 0 ? "contour" : firstName;
            b.Add(St($"Damage radius, {wn} zone", $"R_{{d,{wn}}}", "r \\text{ where } PPV(r) = V_{crit}", ppvLaw, Sig(wr, 3), "m", hp,
                $"PPV(r) = V_crit = {Sig(inp.DamageCriticalPpvMms)} mm/s; estimate, calibrate on site.", null, ["V_{crit}"]));
            List<IReadOnlyList<string>> rows = [];
            if (dm.CutDamageRadiusM > 0) rows.Add(["Cut", Sig(dm.CutDamageRadiusM, 3)]);
            if (dm.StopingDamageRadiusM > 0) rows.Add(["Stoping", Sig(dm.StopingDamageRadiusM, 3)]);
            if (dm.ContourDamageRadiusM > 0) rows.Add(["Contour", Sig(dm.ContourDamageRadiusM, 3)]);
            b.Add(new CalcTable("Damage radius R_d by zone, m", ["Zone", "R_d, m"], rows, [1], [2, 1.2]));
        }
        if (dm.ContourDamageRadiusM > 0 && dm.ContourBurdenM > 0)
            b.Add(St("Contour overbreak indicator", "OI", $"\\frac{{R_{{d,{(dm.ContourDamageRadiusM > 0 ? "contour" : "cont")}}}}}{{{(c.VCut ? "B_{cont}" : "V_{cont}")}}}", $"\\frac{{{Sig(dm.ContourDamageRadiusM, 4)}}}{{{Sig(dm.ContourBurdenM, 4)}}}", Sig(dm.OverbreakIndicator, 3), "-",
                RcApprox, "TUNDRA index; above 1 flags likely overbreak.", new CalcCheck("OI ≤ 1.0", dm.OverbreakIndicator <= 1.0 ? CheckState.Pass : CheckState.Warn)));
        if (!any) b.Add(new CalcParagraph("No damage-radius results are available for this design.", true));
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 9 Schedules
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> TableBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        b.Add(new CalcSubheading("", "Engineering blast parameter schedule"));
        b.AddRange(ParameterScheduleBlocks(c));
        b.Add(new CalcSubheading("", "Hole group summary"));
        b.Add(GroupSummaryTable(c));
        b.Add(new CalcSubheading("", "Charge combinations"));
        b.Add(ChargeCombinationsTable(c));
        b.Add(new CalcSubheading("", "Firing delay review"));
        b.Add(new CalcParagraph("MS-n millisecond series, LP-n long-period series.", true));
        b.Add(DelayReviewTable(c));
        b.Add(new CalcSubheading("", "Field material and approval record"));
        b.Add(FieldRecordTable(c));
        b.Add(new CalcSubheading("", "Drillhole schedule"));
        b.Add(DrillholeTable(c));
        return b;
    }

    private static string StageName(Ctx c, string name, string delay)
    {
        if (name.StartsWith("Auxiliary", StringComparison.Ordinal)) return c.VCut ? "Auxiliary holes (spreaders, easers, row nearest the contour)" : "Row nearest the contour";
        Match ntnu = Regex.Match(name, @"^NTNU cut stage (\d+)");
        if (ntnu.Success) return $"Cut stage {ntnu.Groups[1].Value}";
        if (Regex.IsMatch(name, @"^Cut stage D\d+"))
        {
            // the second hole group of a stage that fires on a later interval: take its stage number from the trace
            string first = delay.Split(',')[0].Trim();
            DesignTraceEntry? e = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item, @"^\s*Cut stage \d+ split 2") && t.Formula.StartsWith(DelayName(first) + " ", StringComparison.Ordinal));
            if (e is not null) return $"Cut stage {Regex.Match(e.Item, @"stage (\d+)").Groups[1].Value} (second interval)";
            return "Cut stage (later interval)";
        }
        if (name.StartsWith("Wedge / V-cut stage", StringComparison.Ordinal)) return "V-cut stage";
        return name;
    }

    private static List<CalcBlock> ParameterScheduleBlocks(Ctx c)
    {
        BlastDesign d = c.D;
        List<BlastParameterRow> src = EngineeringBlastParameterSchedule.Build(d).ToList();
        bool singleProduct = src.Where(r => r.Explosive != "-").Select(r => r.Explosive + "|" + r.Cartridge).Distinct().Count() <= 1;
        List<IReadOnlyList<string>> rows = [];
        int seq = 1;
        foreach (BlastParameterRow r in src)
        {
            string delay = r.Delay == "Relief" ? "Relief" : DelayNames(r.Delay);
            string name = StageName(c, r.Name, r.Delay);
            if (c.VCut && name == "V-cut stage" && Regex.Match(r.Remarks, @"wedge (.*)$") is { Success: true } rm)
            {
                string t = rm.Groups[1].Value.Trim();
                name = char.ToUpperInvariant(t[0]) + t[1..];
            }
            string remark = r.Name.StartsWith("Relief", StringComparison.Ordinal) ? "Uncharged" :
                r.Name.StartsWith("Auxiliary", StringComparison.Ordinal) || r.Name.StartsWith("NTNU cut", StringComparison.Ordinal) || r.Name.StartsWith("Cut stage", StringComparison.Ordinal) || r.Name.StartsWith("Wedge", StringComparison.Ordinal) ? "" : r.Remarks;
            string cart = r.AverageCartridges > 0 ? F(r.AverageCartridges, 1) : "-";
            List<string> row = [N(seq++), name, delay, F(r.AverageLengthM, 2), N(r.HoleCount)];
            if (!singleProduct) { row.Add(r.Explosive.Replace("User defined", "user defined", StringComparison.Ordinal)); row.Add(r.Cartridge); }
            row.Add(cart);
            row.Add(r.AverageChargeKg > 0 ? F(r.AverageChargeKg, 2) : "-");
            row.Add(r.TotalChargeKg > 0 ? F(r.TotalChargeKg, 2) : "-");
            row.Add(remark);
            rows.Add(row);
        }
        List<string> total = ["", "TOTAL", "", "", N(d.TotalHoles)];
        if (!singleProduct) { total.Add(""); total.Add(""); }
        total.Add(""); total.Add(""); total.Add(F(d.TotalExplosiveKg, 2));
        total.Add($"Area {F(d.FaceArea, 2)} m²; advance {F(c.I, 2)} m; specific charge {F(d.SpecificCharge, 2)} kg/m³");
        rows.Add(total);

        List<string> header = ["No.", "Hole zone / stage", "Delay", "Depth m", "Holes"];
        List<double> weights = [0.6, 3.4, 1.6, 1, 0.8];
        List<int> numeric = [0, 3, 4];
        if (!singleProduct) { header.Add("Explosive"); header.Add("Cartridge mm"); weights.Add(3); weights.Add(1.4); }
        header.AddRange(["Cart. / hole", "Charge / hole kg", "Subtotal kg", "Remarks"]);
        weights.AddRange([1, 1.2, 1.2, 4]);
        int k0 = header.Count - 4;
        numeric.AddRange([k0, k0 + 1, k0 + 2]);

        List<CalcBlock> blocks = [];
        string explosive = ExplosiveName(c.In.ExplosiveSnapshot);
        string cartridge = src.FirstOrDefault(r => r.Cartridge != "-" && r.Cartridge != "Bulk")?.Cartridge ?? "";
        if (singleProduct)
            blocks.Add(new CalcParagraph($"Explosive in all zones: {explosive}{(cartridge.Length > 0 ? $", cartridge {cartridge.Replace(" x ", " × ", StringComparison.Ordinal)} mm" : "")}. Cartridge counts as computed.", true));
        blocks.Add(new CalcTable("Engineering blast parameter schedule", header, rows, numeric, weights, true, null, 7));
        return blocks;
    }

    private static CalcTable GroupSummaryTable(Ctx c)
    {
        List<IGrouping<HoleGroupType, BlastHole>> groups = c.Holes.GroupBy(h => h.Group).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal).ToList();
        List<IReadOnlyList<string>> rows = groups.Select(g => (IReadOnlyList<string>)
        [
            GroupName(g.Key), N(g.Count()), F(g.Sum(h => h.Length), 1), F(g.Sum(h => h.ChargeKg), 2), F(g.Sum(h => h.BottomChargeKg), 2), F(g.Sum(h => h.ColumnChargeKg), 2)
        ]).ToList();
        List<string?> colors = groups.Select(g => (string?)RoundCadPalette.ForGroup(g.Key)).ToList();
        return new CalcTable("Hole group summary", ["Group", "Hole count", "Drilling m", "Charge kg", "Bottom kg", "Column kg"], rows, [1, 2, 3, 4, 5],
            null, false, colors, 8);
    }

    private static CalcTable ChargeCombinationsTable(Ctx c)
    {
        List<IReadOnlyList<string>> rows = c.Holes.Where(h => !string.IsNullOrWhiteSpace(h.ChargeCombinationId))
            .GroupBy(h => h.ChargeCombinationId).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (IReadOnlyList<string>)
            [
                g.Key, N(g.Count()), string.Join(", ", g.Select(h => GroupName(h.Group)).Distinct().OrderBy(v => v, StringComparer.Ordinal)),
                F(g.Average(h => h.BottomChargeKg), 2), F(g.Average(h => h.ColumnChargeKg), 2), F(g.Average(h => h.BottomChargeLength), 2),
                F(g.Average(h => h.ColumnChargeLength), 2), F(g.Average(h => h.BottomCartridgeCount), 1), F(g.Average(h => h.ColumnCartridgeCount), 1)
            ]).ToList();
        if (rows.Count == 0) rows.Add(["-", "0", "-", "0", "0", "0", "0", "0", "0"]);
        return new CalcTable("Charge combinations",
            ["ID", "Holes", "Groups", "Bottom kg / hole", "Column kg / hole", "Bottom len m", "Column len m", "Bottom cartridges", "Column cartridges"],
            rows, [1, 3, 4, 5, 6, 7, 8], null, false, null, 8);
    }

    private static CalcTable DelayReviewTable(Ctx c)
    {
        List<IReadOnlyList<string>> rows = DelayReviewCsvExporter.BuildRows(c.D).Select(r => (IReadOnlyList<string>)
        [
            N(r.Sequence), r.DelayNumber > 0 ? DelayNames(r.DetonatorLabel) : "Relief", F(r.TimeMs, 1), N(r.HoleCount),
            F(r.ChargeKg, 2), F(r.PpvMmPerSecond, 2), Regex.Replace(r.HoleIds ?? "", @"\s*[,;]\s*", ", "),
            $"Q {(r.MaxChargeOk ? "ok" : "over")}, PPV {(r.PpvOk ? "ok" : "over")}" + (string.IsNullOrWhiteSpace(r.SequenceCheck) || r.SequenceCheck == "OK" ? "" : ", " + r.SequenceCheck)
        ]).ToList();
        if (rows.Count == 0) rows.Add(["-", "-", "-", "0", "0", "0", "-", "No charged holes."]);
        return new CalcTable("Firing delay review",
            ["Seq", "Delay", "Time ms", "Holes", "Charge kg", "PPV mm/s", "Hole IDs", "Checks"],
            rows, [0, 2, 3, 4, 5], [0.5, 1, 0.9, 0.7, 0.9, 0.9, 5, 2.2], false, null, 7);
    }

    private static CalcTable FieldRecordTable(Ctx c)
    {
        BlastDesign d = c.D;
        DesignInput i = c.In;
        int charged = c.Holes.Count(h => !h.IsEmpty && h.ChargeKg > 0);
        int relief = c.Holes.Count(h => h.IsEmpty);
        int ms = c.Charged.Where(h => HoleDelay(h).StartsWith("MS-", StringComparison.Ordinal)).Select(h => h.DetonatorIntervalNumber).Distinct().Count();
        int lp = c.Charged.Where(h => HoleDelay(h).StartsWith("LP-", StringComparison.Ordinal)).Select(h => h.DetonatorIntervalNumber).Distinct().Count();
        List<IReadOnlyList<string>> rows =
        [
            ["Main explosive", F(d.TotalExplosiveKg, 2) + " kg", "", "", i.HasZonePlan() ? i.ZoneProductSummary(ExplosiveName) : ExplosiveName(i.ExplosiveSnapshot)],
            ["Charged blast holes", N(charged), "", "", "Relief holes excluded"],
            ["Relief / empty holes", N(relief), "", "", "No charge"],
            ["MS delay intervals", N(ms), "", "", "MS-n on the drawing"],
            ["LP delay intervals", N(lp), "", "", "LP-n on the drawing"],
            ["Drilling metres", F(d.TotalDrillingMetres, 1) + " m", "", "", "Verify against field drilling log"],
            ["Round approval", DesignApproval.StatusText(d), "", "", "Engineer review required before field use"],
            ["Prepared / checked / approved", $"{i.PreparedBy} / {i.CheckedBy} / {(DesignApproval.IsApproved(d) ? i.ApprovedBy : "—")}", "", "", "Signatures to be completed on site copy"]
        ];
        return new CalcTable("Field material and approval record", ["Record item", "Design quantity", "Issued", "Used", "Returned / remarks"], rows, [], [2.5, 3, 1.2, 1.2, 4]);
    }

    /// <summary>Short role of a hole for the schedule: the stage / pair it belongs to; never a truncated engine remark.</summary>
    private static string HoleRole(BlastHole h)
    {
        string r = h.Remarks ?? "";
        Match m = Regex.Match(r, @"cut stage (\d+)", RegexOptions.IgnoreCase);
        if (m.Success) return $"Cut stage {m.Groups[1].Value}";
        m = Regex.Match(r, @"V pair (\d+)", RegexOptions.IgnoreCase);
        if (m.Success) return $"V pair {m.Groups[1].Value}";
        if (r.Contains("spreader", StringComparison.OrdinalIgnoreCase)) return "Cut spreader";
        return h.IsManual ? "Manual" : "";
    }

    private static CalcTable DrillholeTable(Ctx c)
    {
        List<IReadOnlyList<string>> rows = [];
        List<string?> colors = [];
        foreach (BlastHole h in c.Holes)
        {
            rows.Add([h.HoleId, GroupName(h.Group), F(h.X, 3), F(h.Y, 3), F(h.Length, 2), F(h.Diameter, 0), F(h.ChargeKg, 2), h.ChargeCombinationId,
                HoleDelay(h), F(h.DelayTimeMs, 1), F(h.StemLength, 2), HoleRole(h)]);
            colors.Add(RoundCadPalette.ForGroup(h.Group));
        }
        if (rows.Count == 0) { rows.Add(["-", "-", "", "", "", "", "", "", "", "", "", "No holes."]); colors.Add(null); }
        return new CalcTable("Drillhole schedule",
            ["Hole", "Group", "X m", "Y m", "Length m", "Dia mm", "Charge kg", "Comb.", "Delay", "Time ms", "UL m", "Role"],
            rows, [2, 3, 4, 5, 6, 9, 10], [1.1, 1.3, 1, 1, 0.95, 0.8, 1, 0.9, 1, 1, 0.9, 2.2], false, colors, 6.5);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Appendix
    // ---------------------------------------------------------------------------------------------------------------

    private static readonly (Regex Pattern, string Replacement)[] Scrub =
    [
        (new(@"\s*\(read by the ENG-\d+[^)]*\)", RegexOptions.CultureInvariant), ""),
        (new(@"\bENG-\d+ layout rule\b", RegexOptions.CultureInvariant), "TUNDRA layout rule"),
        (new(@"\(OD-\d+ / DoED\)", RegexOptions.CultureInvariant), "(Nepal practice)"),
        (new(@",?\s*owner decision OD-\d+ \(\d{4}-\d\d-\d\d\)", RegexOptions.CultureInvariant), ""),
        (new(@";?\s*roadmap OD-\d+ option [A-Z]", RegexOptions.CultureInvariant), ""),
        (new(@";?\s*user-approved \d{4}-\d\d-\d\d", RegexOptions.CultureInvariant), ""),
        (new(@"\s*\(0a7de02\)", RegexOptions.CultureInvariant), ""),
        (new(@"\s*\(ntnu41_extractor\.py[^)]*\)", RegexOptions.CultureInvariant), ""),
        (new(@"\s*-?\s*see FABLE\d* F\d+", RegexOptions.CultureInvariant), ""),
        (new(@"FABLE\d*\s+F\d+[^;|]*", RegexOptions.CultureInvariant), "TUNDRA input check"),
        (new(@"warning W\d{3} when", RegexOptions.CultureInvariant), "flagged when"),
        (new(@"\(W\d{3} retired[^)]*\)", RegexOptions.CultureInvariant), ""),
        (new(@"\bW\d{3}\b", RegexOptions.CultureInvariant), "the warning"),
        (new(@"[;,]?\s*\(?\bENG-\d+\b\)?", RegexOptions.CultureInvariant), ""),
        (new(@"AGENTS\.md", RegexOptions.CultureInvariant), "the project rules"),
        (new(@"\(?DesignInput\.\w+\)?", RegexOptions.CultureInvariant), ""),
        (new(@"input\.\w+", RegexOptions.CultureInvariant), "the entered value"),
        (new(@"qFull\*\w*Multiplier", RegexOptions.CultureInvariant), "q_f"),
        (new(@"\*?\w*ChargeMultiplier", RegexOptions.CultureInvariant), ""),
        (new(@"sum\(ChargeKg\)", RegexOptions.CultureInvariant), "sum(hole charges)"),
        (new(@"\bqFull\b", RegexOptions.CultureInvariant), "q_f"),
        (new(@"\bqCutGeometryBasis\b", RegexOptions.CultureInvariant), "cut geometry basis"),
        (new(@"\bqCutLeeEq3\b", RegexOptions.CultureInvariant), "q_cut (Lee Eq. 3)"),
        (new(@"\bqCut\b", RegexOptions.CultureInvariant), "q_cut"),
        (new(@"\bBuildParallelCut\b", RegexOptions.CultureInvariant), "the parallel-cut layout"),
        (new(@"UI_SPEC_V4_FINAL section \d+;?\s*", RegexOptions.CultureInvariant), ""),
        (new(@"\bPATTERN_GEOMETRY_REWRITE_SPEC\.md\b", RegexOptions.CultureInvariant), "TUNDRA layout rule"),
        (new(@"\bBlastabilityMapper\b", RegexOptions.CultureInvariant), "class mapping"),
        (new(@"\bChargeKg\b", RegexOptions.CultureInvariant), "charge"),
        (new(@"\s{2,}", RegexOptions.CultureInvariant), " "),
        (new(@";\s*;", RegexOptions.CultureInvariant), ";"),
        (new(@"\(\s*\)", RegexOptions.CultureInvariant), ""),
    ];

    private static readonly Regex DropSegment = new(@"pixel|digitiz|extractor|reading error|anchors every|fit residual|Validated against|axis-fit|axes calibrated",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Appendix text without ticket ids, code names or digitizer residuals; the engineering content is kept.</summary>
    private static string Sanitize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        IEnumerable<string> segs = s.Split(';').Where(seg => !DropSegment.IsMatch(seg));
        string t = string.Join(";", segs);
        foreach ((Regex p, string r) in Scrub) t = p.Replace(t, r);
        return t.Trim().Trim(';').Trim();
    }

    private static List<CalcBlock> TraceAppendix(Ctx c)
    {
        List<CalcBlock> b = [];
        if (c.T.Items.Count == 0)
        {
            b.Add(new CalcParagraph("No formula trace entries recorded.", true));
            return b;
        }
        b.Add(new CalcParagraph("Engine trace, internal identifiers removed. Rows citing the Nepal DoED guideline are reference only.", true));
        List<IReadOnlyList<string>> rows = [];
        int k = 1;
        foreach (DesignTraceEntry e in c.T.Items)
            rows.Add([N(k++), e.Item.Trim(), IsFinite(e.Value) ? Sig(e.Value, 6) : "-", e.Unit, AppendixFormula(e), AppendixSource(e)]);
        b.Add(new CalcTable("Formula trace (design audit)", ["#", "Item", "Value", "Unit", "Formula", "Source"], rows, [0, 2], [0.5, 3, 1, 0.8, 6, 4], false, null, 6));
        return b;
    }

    /// <summary>The trace Formula text as displayed in the appendix (internal identifiers removed).</summary>
    public static string AppendixFormula(DesignTraceEntry e) => Sanitize(e.Formula);

    private static string AppendixSource(DesignTraceEntry e)
    {
        string s = Src(Sanitize(e.Source));
        if (IsDoed(e.Item) && !s.Contains("reference only", StringComparison.OrdinalIgnoreCase))
            s = "Nepal practice (DoED), reference only; " + s;
        return s;
    }
}
