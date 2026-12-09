namespace NepalBlastDesigner.Export;

// EXP-7: single-stroke CAD lettering for the drawing sheet.
//
// The glyph data below is the Hershey "Roman Simplex" font (rowmans.jhf, ASCII 32..126). Acknowledgement
// required by its licence: The Hershey Fonts were originally created by Dr. A. V. Hershey while working at the
// U. S. National Bureau of Standards. The format of the Font data in this distribution was originally created by
// James Hurt, Cognition, Inc., 900 Technology Park Drive, Billerica, MA 01821 (mit-eddie!ci-dandelion!hurt).
// Full licence text: HERSHEY_FONT_LICENSE.md in this folder. The data is converted to this own
// representation (not the U.S. NTIS format).

/// <summary>One polyline of a laid-out string, in sheet millimetres (Y down).</summary>
public readonly record struct StrokePath(IReadOnlyList<SheetPoint> Points);

/// <summary>
/// Hershey Roman Simplex stroke font. Each glyph line is "left/right bearing pair, then vertex pairs"
/// (value = char - 'R', " R" = pen up). Hershey cap height is 21 units (y from -12 to +9, baseline at +9).
/// Characters outside ASCII that the sheet uses are composed from base glyphs; anything else draws as "?".
/// </summary>
public static class StrokeFont
{
    public const double CapUnits = 21.0;
    private const int Baseline = 9;

    private sealed record Glyph(double Advance, List<List<(double X, double Y)>> Strokes);

    private static readonly string[] Data =
    [
        "JZ",
        "MWRFRT RRYQZR[SZRY",
        "JZNFNM RVFVM",
        "H]SBLb RYBRb RLOZO RKUYU",
        "H\\PBP_ RTBT_ RYIWGTFPFMGKIKKLMMNOOUQWRXSYUYXWZT[P[MZKX",
        "F^[FI[ RNFPHPJOLMMKMIKIIJGLFNFPGSHVHYG[F RWTUUTWTYV[X[ZZ[X[VYTWT",
        "E_\\O\\N[MZMYNXPVUTXRZP[L[JZIYHWHUISJRQNRMSKSIRGPFNGMIMKNNPQUXWZY[[[\\Z\\Y",
        "MWRHQGRFSGSIRKQL",
        "KYVBTDRGPKOPOTPYR]T`Vb",
        "KYNBPDRGTKUPUTTYR]P`Nb",
        "JZRFRR RMIWO RWIMO",
        "E_RIR[ RIR[R",
        "MWSZR[QZRYSZS\\R^Q_",
        "E_IR[R",
        "MWRYQZR[SZRY",
        "G][BIb",
        "H\\QFNGLJKOKRLWNZQ[S[VZXWYRYOXJVGSFQF",
        "H\\NJPISFS[",
        "H\\LKLJMHNGPFTFVGWHXJXLWNUQK[Y[",
        "H\\MFXFRNUNWOXPYSYUXXVZS[P[MZLYKW",
        "H\\UFKTZT RUFU[",
        "H\\WFMFLOMNPMSMVNXPYSYUXXVZS[P[MZLYKW",
        "H\\XIWGTFRFOGMJLOLTMXOZR[S[VZXXYUYTXQVOSNRNOOMQLT",
        "H\\YFO[ RKFYF",
        "H\\PFMGLILKMMONSOVPXRYTYWXYWZT[P[MZLYKWKTLRNPQOUNWMXKXIWGTFPF",
        "H\\XMWPURRSQSNRLPKMKLLINGQFRFUGWIXMXRWWUZR[P[MZLX",
        "MWRMQNROSNRM RRYQZR[SZRY",
        "MWRMQNROSNRM RSZR[QZRYSZS\\R^Q_",
        "F^ZIJRZ[",
        "E_IO[O RIU[U",
        "F^JIZRJ[",
        "I[LKLJMHNGPFTFVGWHXJXLWNVORQRT RRYQZR[SZRY",
        "E`WNVLTKQKOLNMMPMSNUPVSVUUVS RQKOMNPNSOUPV RWKVSVUXVZV\\T]Q]O\\L[JYHWGTFQFNGLHJJILHOHRIUJWLYNZQ[T[WZYYZX RXKWSWUXV",
        "I[RFJ[ RRFZ[ RMTWT",
        "G\\KFK[ RKFTFWGXHYJYLXNWOTP RKPTPWQXRYTYWXYWZT[K[",
        "H]ZKYIWGUFQFOGMILKKNKSLVMXOZQ[U[WZYXZV",
        "G\\KFK[ RKFRFUGWIXKYNYSXVWXUZR[K[",
        "H[LFL[ RLFYF RLPTP RL[Y[",
        "HZLFL[ RLFYF RLPTP",
        "H]ZKYIWGUFQFOGMILKKNKSLVMXOZQ[U[WZYXZVZS RUSZS",
        "G]KFK[ RYFY[ RKPYP",
        "NVRFR[",
        "JZVFVVUYTZR[P[NZMYLVLT",
        "G\\KFK[ RYFKT RPOY[",
        "HYLFL[ RL[X[",
        "F^JFJ[ RJFR[ RZFR[ RZFZ[",
        "G]KFK[ RKFY[ RYFY[",
        "G]PFNGLIKKJNJSKVLXNZP[T[VZXXYVZSZNYKXIVGTFPF",
        "G\\KFK[ RKFTFWGXHYJYMXOWPTQKQ",
        "G]PFNGLIKKJNJSKVLXNZP[T[VZXXYVZSZNYKXIVGTFPF RSWY]",
        "G\\KFK[ RKFTFWGXHYJYLXNWOTPKP RRPY[",
        "H\\YIWGTFPFMGKIKKLMMNOOUQWRXSYUYXWZT[P[MZKX",
        "JZRFR[ RKFYF",
        "G]KFKULXNZQ[S[VZXXYUYF",
        "I[JFR[ RZFR[",
        "F^HFM[ RRFM[ RRFW[ R\\FW[",
        "H\\KFY[ RYFK[",
        "I[JFRPR[ RZFRP",
        "H\\YFK[ RKFYF RK[Y[",
        "KYOBOb RPBPb ROBVB RObVb",
        "KYKFY^",
        "KYTBTb RUBUb RNBUB RNbUb",
        "JZPLRITL RMORJWO RRJR[",
        "JZJ]Z]",
        "MWSFRGQIQKRLSKRJ",
        "I\\XMX[ RXPVNTMQMONMPLSLUMXOZQ[T[VZXX",
        "H[LFL[ RLPNNPMSMUNWPXSXUWXUZS[P[NZLX",
        "I[XPVNTMQMONMPLSLUMXOZQ[T[VZXX",
        "I\\XFX[ RXPVNTMQMONMPLSLUMXOZQ[T[VZXX",
        "I[LSXSXQWOVNTMQMONMPLSLUMXOZQ[T[VZXX",
        "MYWFUFSGRJR[ ROMVM",
        "I\\XMX]W`VaTbQbOa RXPVNTMQMONMPLSLUMXOZQ[T[VZXX",
        "I\\MFM[ RMQPNRMUMWNXQX[",
        "NVQFRGSFREQF RRMR[",
        "MWRFSGTFSERF RSMS^RaPbNb",
        "IZMFM[ RWMMW RQSX[",
        "NVRFR[",
        "CaGMG[ RGQJNLMOMQNRQR[ RRQUNWMZM\\N]Q][",
        "I\\MMM[ RMQPNRMUMWNXQX[",
        "I\\QMONMPLSLUMXOZQ[T[VZXXYUYSXPVNTMQM",
        "H[LMLb RLPNNPMSMUNWPXSXUWXUZS[P[NZLX",
        "I\\XMXb RXPVNTMQMONMPLSLUMXOZQ[T[VZXX",
        "KXOMO[ ROSPPRNTMWM",
        "J[XPWNTMQMNNMPNRPSUTWUXWXXWZT[Q[NZMX",
        "MYRFRWSZU[W[ ROMVM",
        "I\\MMMWNZP[S[UZXW RXMX[",
        "JZLMR[ RXMR[",
        "G]JMN[ RRMN[ RRMV[ RZMV[",
        "J[MMX[ RXMM[",
        "JZLMR[ RXMR[P_NaLbKb",
        "J[XMM[ RMMXM RM[X[",
        "KYTBRCQDPFPHQJRKSMSOQQ RRCQEQGRISJTLTNSPORSTTVTXSZR[Q]Q_Ra RQSSUSWRYQZP\\P^Q`RaTb",
        "NVRBRb",
        "KYPBRCSDTFTHSJRKQMQOSQ RRCSESGRIQJPLPNQPURQTPVPXQZR[S]S_Ra RSSQUQWRYSZT\\T^S`RaPb",
        "F^IUISJPLONOPPTSVTXTZS[Q RISJQLPNPPQTTVUXUZT[Q[O",
        "KYQFOGNINKOMQNSNUMVKVIUGSFQF",
    ];

    private static readonly Dictionary<char, Glyph> Cache = Build();

    private static Dictionary<char, Glyph> Build()
    {
        Dictionary<char, Glyph> d = [];
        for (int i = 0; i < Data.Length; i++) d[(char)(32 + i)] = Parse(Data[i]);
        Glyph O = d['O'], o = d['o'], u = d['u'], minus = d['-'], plus = d['+'];

        // Superscripts: digit at 60 % size, top aligned with the capital height.
        d['\u00B2'] = Transform(d['2'], 0.6, 0, CapUnits * 0.4);
        d['\u00B3'] = Transform(d['3'], 0.6, 0, CapUnits * 0.4);
        d['\u00B9'] = Transform(d['1'], 0.6, 0, CapUnits * 0.4);
        d['\u00B0'] = Make(14, [Circle(7, 17.2, 3.4).ToList()]);
        d['\u00B7'] = Make(8, [[(4, 7), (4.01, 7)]]);
        d['\u00D7'] = Make(18, [[(3, 4), (15, 16)], [(3, 16), (15, 4)]]);
        d['\u00B1'] = Make(18, [[(9, 7), (9, 17)], [(3.5, 12), (14.5, 12)], [(3.5, 3.5), (14.5, 3.5)]]);
        d['\u2013'] = Make(minus.Advance + 6, [[(1.5, 7.5), (minus.Advance + 4.5, 7.5)]]);
        d['\u2212'] = d['\u2013'];
        d['\u2014'] = Make(26, [[(1, 7.5), (25, 7.5)]]);
        d['\u00D8'] = Overlay(O, [[(O.Advance - 2, 18), (2, 0)]]);
        d['\u00F8'] = Overlay(o, [[(o.Advance - 2, 14), (2, 0)]]);
        // Micro sign: lower-case u with a descender on its left stem.
        d['\u00B5'] = Overlay(u, [[(u.Advance * 0.18, 14), (u.Advance * 0.18, -6)]]);
        _ = plus;
        d['\u00A0'] = d[' '];
        return d;
    }

    private static IEnumerable<(double, double)> Circle(double cx, double cy, double r)
    {
        for (int i = 0; i <= 16; i++) yield return (cx + r * Math.Cos(i * Math.PI / 8), cy + r * Math.Sin(i * Math.PI / 8));
    }

    private static Glyph Make(double advance, List<(double, double)>[] strokes) => new(advance, [.. strokes]);

    private static Glyph Transform(Glyph g, double scale, double dx, double dy) =>
        new(g.Advance * scale, g.Strokes.Select(s => s.Select(p => (p.X * scale + dx, p.Y * scale + dy)).ToList()).ToList());

    private static Glyph Overlay(Glyph g, List<(double, double)>[] extra) => new(g.Advance, [.. g.Strokes, .. extra]);

    private static Glyph Parse(string line)
    {
        int left = line[0] - 'R', right = line[1] - 'R';
        List<List<(double, double)>> strokes = [];
        List<(double, double)>? cur = null;
        for (int i = 2; i + 1 < line.Length; i += 2)
        {
            if (line[i] == ' ' && line[i + 1] == 'R') { cur = null; continue; }
            if (cur is null) { cur = []; strokes.Add(cur); }
            // Hershey Y grows downwards from the glyph origin; flip so the baseline is 0 and up is positive.
            cur.Add((line[i] - 'R' - left, Baseline - (line[i + 1] - 'R')));
        }
        return new Glyph(right - left, strokes.Where(s => s.Count > 0).ToList());
    }

    public static bool Covers(char c) => Cache.ContainsKey(c);

    /// <summary>Characters that can be drawn; everything else is replaced by "?".</summary>
    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return new string(text.Select(c => Covers(c) ? c : '?').ToArray());
    }

    private static Glyph Lookup(char c) => Cache.TryGetValue(c, out Glyph? g) ? g : Cache['?'];

    /// <summary>Advance width of a string in millimetres for the given capital height.</summary>
    public static double WidthMm(string text, double capHeightMm)
    {
        double units = 0;
        foreach (char c in text) units += Lookup(c).Advance;
        return units * capHeightMm / CapUnits;
    }

    public static double WidthMm(string text, bool bold, double capHeightMm) => WidthMm(text, capHeightMm);

    /// <summary>
    /// Lays a string out as polylines. (x, y) is the baseline anchor in sheet mm (Y down); rotationDeg is
    /// counter-clockwise as seen on the sheet (90 = reads upward).
    /// </summary>
    public static List<StrokePath> Layout(string text, double x, double y, double capHeightMm, SheetTextAnchor anchor, double rotationDeg = 0)
    {
        double s = capHeightMm / CapUnits;
        double width = WidthMm(text, capHeightMm);
        double shift = anchor switch { SheetTextAnchor.Middle => -width / 2, SheetTextAnchor.End => -width, _ => 0 };
        double rad = rotationDeg * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
        List<StrokePath> result = [];
        double pen = 0;
        foreach (char c in text)
        {
            Glyph g = Lookup(c);
            foreach (List<(double X, double Y)> stroke in g.Strokes)
            {
                List<SheetPoint> pts = [];
                foreach ((double gx, double gy) in stroke)
                {
                    double lx = shift + (pen + gx) * s, ly = -gy * s; // local: +X along text, +Y down
                    pts.Add(new SheetPoint(x + lx * cos + ly * sin, y - lx * sin + ly * cos));
                }
                result.Add(new StrokePath(pts));
            }
            pen += g.Advance;
        }
        return result;
    }

    /// <summary>ISO 3098 type B pen width for a given capital height.</summary>
    public static double StrokeWidthMm(double capHeightMm) => capHeightMm / 10.0;
}
