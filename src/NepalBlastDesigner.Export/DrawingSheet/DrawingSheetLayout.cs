using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;
using static NepalBlastDesigner.Export.SheetBuilder;

namespace NepalBlastDesigner.Export;

/// <summary>
/// EXP-4: lays a stored <see cref="BlastDesign"/> out as an A3 landscape engineering drawing sheet.
/// Only stored values are drawn; nothing is recomputed. The arrangement is our own layout following
/// common engineering-drawing practice.
/// </summary>
public static class DrawingSheetLayout
{
    public static readonly int[] FaceScales = [25, 50, 75, 100, 200];
    private static readonly int[] FallbackScales = [250, 500, 1000];

    // Line weights by role (SheetWeights is the single source of the numbers).
    private static readonly SheetStroke Dim = new(SheetWeights.Dimension, SheetColor.Black);
    private static readonly SheetStroke Rule = new(SheetWeights.TableRule, SheetColor.Black);
    private static readonly SheetStroke TableFrame = new(SheetWeights.TableFrame, SheetColor.Black);
    private static readonly SheetStroke ViewFrame = new(SheetWeights.ViewFrame, SheetColor.Black);
    private static readonly SheetStroke Symbol = new(SheetWeights.Symbol, SheetColor.Black);
    private static readonly SheetStroke Profile = new(SheetWeights.Profile, SheetColor.Black);
    private static readonly SheetStroke Border = new(SheetWeights.Border, SheetColor.Black);
    private static readonly SheetStroke Chain = new(SheetWeights.CentreLine, SheetColor.Blue, SheetWeights.ChainDash);
    private static readonly SheetStroke Dashed = new(SheetWeights.Dimension, SheetColor.DarkGrey, SheetWeights.HiddenDash);

    // Frame geometry (mm): 20 mm filing margin on the left, 7 mm elsewhere, 5 mm zone band inside.
    private const double OuterX = 20, OuterY = 7, OuterR = 413, OuterB = 290;
    private const double ZoneBand = 5;
    private const double InnerX = OuterX + ZoneBand, InnerY = OuterY + ZoneBand, InnerR = OuterR - ZoneBand, InnerB = OuterB - ZoneBand;
    private const double Pad = 3;
    private const double LeftX = InnerX + Pad, LeftR = 212, RightX = 219, RightR = InnerR - Pad;
    private const double ColW = RightR - RightX;
    private const double TitleZoneH = 13, FaceFrameH = 146;

    private static readonly HoleGroupType[] GroupOrder =
        [HoleGroupType.Empty, HoleGroupType.Cut, HoleGroupType.Stoping, HoleGroupType.Auxiliary, HoleGroupType.Contour, HoleGroupType.Lifter];

    public const string ManualEditNote = "This design contains manual hole edits made after Compute; it no longer follows the computed method pattern and must be checked by the engineer.";

    public static string GroupName(HoleGroupType g) => g switch
    {
        HoleGroupType.Empty => "Relief (empty)",
        HoleGroupType.Cut => "Cut",
        HoleGroupType.Stoping => "Stoping / helpers",
        HoleGroupType.Contour => "Contour",
        HoleGroupType.Lifter => "Lifter",
        HoleGroupType.Auxiliary => "Auxiliary",
        _ => g.ToString()
    };

    public static DrawingSheet Build(BlastDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        DrawingSheet sheet = new();
        SheetBuilder b = new(sheet);
        DesignInput input = design.Input;
        IReadOnlyList<ProfilePoint> profile = TunnelSectionCatalog.Build(input).SampledBoundary;

        DrawWatermark(b, OutputStamp.Watermark(design));
        DrawFrame(b);

        // Each view frame is followed by its title zone (drawn under the view, ISO practice).
        SheetRegion faceR = new("FaceView", LeftX, InnerY + Pad, LeftR - LeftX, FaceFrameH);
        double secTop = faceR.Bottom + TitleZoneH + 2;
        SheetRegion secR = new("LongitudinalView", LeftX, secTop, LeftR - LeftX, InnerB - Pad - TitleZoneH - secTop);
        sheet.Regions.Add(faceR);
        sheet.Regions.Add(secR);
        int faceScale = 0, secScale = 0;
        if (profile.Count >= 3)
        {
            faceScale = DrawFaceView(b, sheet, design, profile, faceR);
            secScale = DrawLongitudinal(b, design, profile, secR);
        }
        sheet.SectionScaleDenominator = secScale;

        // Right column: the title block is pinned to the bottom, the rest flows from the top.
        double titleH = 54;
        double titleY = InnerB - Pad - titleH;
        double revY = titleY - 3 - 24;
        double sigH = 14;
        double sigY = revY - 3 - sigH;

        double y = InnerY + Pad;
        y = DrawChargingTable(b, sheet, design, y) + 3;
        y = DrawTotalsAndLegend(b, sheet, design, y) + 3;
        DrawNotes(b, sheet, design, y, sigY - 3);
        DrawSignatures(b, sheet, input, sigY, sigH);
        DrawRevisionTable(b, sheet, input, revY);
        DrawTitleBlock(b, sheet, design, titleY, titleH, faceScale, secScale);
        return sheet;
    }

    /// <summary>EXP-5: drawn first, so the drawing stays readable on top of it.</summary>
    private static void DrawWatermark(SheetBuilder b, string stamp)
    {
        if (stamp.Length == 0) return;
        SheetColor tint = new(255, 205, 205);
        double length = 330, angle = 30, rad = angle * Math.PI / 180;
        double h = length / StrokeFont.WidthMm(stamp, 1);
        h = Math.Min(h, 70);
        double cx = DrawingSheet.WidthMm / 2 + h / 2 * Math.Sin(rad), cy = DrawingSheet.HeightMm / 2 + h / 2 * Math.Cos(rad);
        b.Text(cx, cy, stamp, h, true, SheetTextAnchor.Middle, tint, angle, "stamp");
    }

    // ------------------------------------------------------------------ frame

    private static void DrawFrame(SheetBuilder b)
    {
        b.Rect(OuterX, OuterY, OuterR - OuterX, OuterB - OuterY, Symbol, tag: "border-outer");
        b.Rect(InnerX, InnerY, InnerR - InnerX, InnerB - InnerY, Border, tag: "border-inner");
        const int cols = 8, rows = 6;
        double cw = (InnerR - InnerX) / cols, rh = (InnerB - InnerY) / rows;
        for (int i = 0; i < cols; i++)
        {
            double x = InnerX + i * cw;
            if (i > 0)
            {
                b.Line(x, OuterY, x, InnerY, Rule);
                b.Line(x, InnerB, x, OuterB, Rule);
            }
            string n = (i + 1).ToString(CultureInfo.InvariantCulture);
            b.Text(x + cw / 2, OuterY + 3.6, n, HSmall, false, SheetTextAnchor.Middle, tag: "zone");
            b.Text(x + cw / 2, InnerB + 3.6, n, HSmall, false, SheetTextAnchor.Middle, tag: "zone");
        }
        for (int j = 0; j < rows; j++)
        {
            double yy = InnerY + j * rh;
            if (j > 0)
            {
                b.Line(OuterX, yy, InnerX, yy, Rule);
                b.Line(InnerR, yy, OuterR, yy, Rule);
            }
            string l = ((char)('A' + j)).ToString();
            b.Text(OuterX + ZoneBand / 2, yy + rh / 2 + HSmall / 2, l, HSmall, false, SheetTextAnchor.Middle, tag: "zone");
            b.Text(InnerR + ZoneBand / 2, yy + rh / 2 + HSmall / 2, l, HSmall, false, SheetTextAnchor.Middle, tag: "zone");
        }
    }

    // ------------------------------------------------------------------ face view

    private static int DrawFaceView(SheetBuilder b, DrawingSheet sheet, BlastDesign design, IReadOnlyList<ProfilePoint> profile, SheetRegion region)
    {
        b.Rect(region.X, region.Y, region.W, region.H, ViewFrame, tag: "face-frame");
        double minX = profile.Min(p => p.X), maxX = profile.Max(p => p.X);
        double minY = profile.Min(p => p.Y), maxY = profile.Max(p => p.Y);
        double spanX = Math.Max(0.1, maxX - minX), spanY = Math.Max(0.1, maxY - minY);

        double boxX = region.X + 6, boxY = region.Y + 11;
        double boxW = region.W - 12 - 16, boxH = region.H - 11 - 12;
        int scale = ChooseScale(spanX, spanY, boxW, boxH);
        double k = 1000.0 / scale;
        double ox = boxX + boxW / 2 - (minX + maxX) / 2 * k;
        double oy = boxY + boxH / 2 + (minY + maxY) / 2 * k;
        sheet.Face = new FaceViewInfo(scale, ox, oy);

        DrawViewTitle(b, region, "FACE VIEW - LOOKING IN DIRECTION OF ADVANCE", $"SCALE 1:{scale}");
        DrawScaleBar(b, region.Right - 4, region.Y + 9.5, scale);

        SheetPoint P(double x, double y) => sheet.Face.ToSheet(x, y);
        List<SheetPoint> poly = profile.Select(p => P(p.X, p.Y)).ToList();
        double left = P(minX, 0).X, right = P(maxX, 0).X, top = P(0, maxY).Y, bottom = P(0, minY).Y;

        double cx = P(0, 0).X;
        b.Line(cx, top - 6, cx, bottom + 6, Chain, "centre-line");
        b.Text(cx, top - 7.4, "CL", HSmall, true, SheetTextAnchor.Middle, SheetColor.Blue);
        b.Line(left - 6, bottom, right + 6, bottom, Chain, "floor-datum");
        b.Text(cx + 4, bottom + 3.4, "FLOOR DATUM", HLabel, false, SheetTextAnchor.Start, SheetColor.Blue);

        b.Poly(poly, true, Profile, null, "profile");

        List<(BlastHole H, SheetPoint C, double R)> placed = [];
        foreach (BlastHole h in design.Pattern.Holes.OrderBy(h => h.Y).ThenBy(h => h.X))
            placed.Add((h, P(h.X, h.Y), Math.Max(1.0, h.Diameter / 2.0 / scale)));
        foreach ((BlastHole h, SheetPoint c, double r) in placed) DrawHoleSymbol(b, h.Group, c.X, c.Y, r, "hole:" + h.HoleId);
        PlaceHoleLabels(b, placed, poly);

        b.HDim(left, right, bottom + 8.5, bottom, FormatM(spanX), HSmall);
        b.VDim(top, bottom, right + 11, right, FormatM(spanY), HSmall);
        return scale;
    }

    /// <summary>View title centred under its frame, underlined, with a 2.5 mm second line (scale).</summary>
    private static void DrawViewTitle(SheetBuilder b, SheetRegion region, string title, string sub)
    {
        double cx = region.X + region.W / 2, baseY = region.Bottom + 6.8;
        double h = HLarge;
        // Shrink only if the title would not fit the view width.
        while (h > HMed && StrokeFont.WidthMm(title, h) > region.W - 8) h -= 0.1;
        b.Text(cx, baseY, title, h, false, SheetTextAnchor.Middle, null, 0, "viewtitle");
        double half = StrokeFont.WidthMm(title, h) / 2 + 1.5;
        b.Line(cx - half, baseY + 1.5, cx + half, baseY + 1.5, new SheetStroke(SheetWeights.TableRule, SheetColor.Black), "viewtitle-rule");
        b.Text(cx, baseY + 5.6, sub, HSmall, false, SheetTextAnchor.Middle, null, 0, "viewsub");
    }

    private static int ChooseScale(double spanXm, double spanYm, double boxW, double boxH, bool extended = false)
    {
        foreach (int s in (extended ? [25, 50, 75, 100, 150, 200] : FaceScales).Concat(FallbackScales))
            if (spanXm * 1000.0 / s <= boxW && spanYm * 1000.0 / s <= boxH) return s;
        return FallbackScales[^1];
    }

    private static void DrawScaleBar(SheetBuilder b, double rightX, double baselineY, int scale)
    {
        double[] lengths = [1, 2, 5, 10, 20];
        double len = lengths[0];
        foreach (double l in lengths) if (l * 1000.0 / scale <= 52) len = l;
        double wmm = len * 1000.0 / scale;
        double x0 = rightX - wmm;
        int segs = len <= 2 ? (int)len : 5;
        double sw = wmm / segs;
        double top = baselineY - 2.2;
        for (int i = 0; i < segs; i++)
            b.Poly([new(x0 + i * sw, top), new(x0 + (i + 1) * sw, top), new(x0 + (i + 1) * sw, baselineY), new(x0 + i * sw, baselineY)],
                true, Dim, i % 2 == 0 ? SheetColor.Black : SheetColor.White, "scalebar");
        b.Text(x0, top - 1.2, "0", HLabel, false, SheetTextAnchor.Middle);
        for (int i = 1; i < segs; i++)
            b.Text(x0 + i * sw, top - 1.2, F(len / segs * i, "0.#"), HLabel, false, SheetTextAnchor.Middle);
        b.Text(x0 + wmm, top - 1.2, $"{F(len, "0")} m", HLabel, false, SheetTextAnchor.Middle);
    }

    /// <summary>Hole symbols (UI-25 set): relief = open circle with cross, cut = filled circle, stoping = filled triangle (apex up),
    /// contour = filled circle with white core ring, lifter = filled square, auxiliary = filled diamond.</summary>
    internal static void DrawHoleSymbol(SheetBuilder b, HoleGroupType group, double cx, double cy, double r, string tag)
    {
        SheetStroke s = Symbol;
        switch (group)
        {
            case HoleGroupType.Empty:
                b.Items.Add(new SheetCircle(cx, cy, r, s, SheetColor.White, tag));
                b.Items.Add(new SheetLine(cx - r, cy, cx + r, cy, Dim, tag));
                b.Items.Add(new SheetLine(cx, cy - r, cx, cy + r, Dim, tag));
                break;
            case HoleGroupType.Contour:
                b.Items.Add(new SheetCircle(cx, cy, r, s, SheetColor.Black, tag));
                b.Items.Add(new SheetCircle(cx, cy, r * 0.5, new SheetStroke(0.2, SheetColor.White), null, tag));
                break;
            case HoleGroupType.Lifter:
                b.Items.Add(new SheetPolyline([new(cx - r, cy - r), new(cx + r, cy - r), new(cx + r, cy + r), new(cx - r, cy + r)], true, s, SheetColor.Black, tag));
                break;
            case HoleGroupType.Stoping:
                b.Items.Add(new SheetPolyline([new(cx, cy - r * 1.35), new(cx + r * 1.25, cy + r * 0.9), new(cx - r * 1.25, cy + r * 0.9)], true, s, SheetColor.Black, tag));
                break;
            case HoleGroupType.Auxiliary:
                double d = r * 1.3;
                b.Items.Add(new SheetPolyline([new(cx, cy - d), new(cx + d, cy), new(cx, cy + d), new(cx - d, cy)], true, s, SheetColor.Black, tag));
                break;
            default:
                b.Items.Add(new SheetCircle(cx, cy, r, s, SheetColor.Black, tag));
                break;
        }
    }

    private static readonly double[] LabelAngles = [0, -35, 35, -90, 90, 180, -145, 145, -60, 60, -120, 120, -15, 15, -165, 165];
    private static readonly double[] LabelDistances = [0, 3, 6, 9.5, 13.5];

    /// <summary>Greedy label placement: hole number over delay number, next to the symbol when there is room,
    /// otherwise pushed out along a thin leader. Labels avoid symbols, other labels and the profile line.</summary>
    private static void PlaceHoleLabels(SheetBuilder b, List<(BlastHole H, SheetPoint C, double R)> holes, List<SheetPoint> profile)
    {
        const double gap = 0.6, lineGap = 0.5;
        List<(double X0, double Y0, double X1, double Y1)> taken = holes
            .Select(h => (h.C.X - h.R - 0.3, h.C.Y - h.R - 0.3, h.C.X + h.R + 0.3, h.C.Y + h.R + 0.3)).ToList();
        SheetStroke leader = new(SheetWeights.Leader, SheetColor.Grey);
        // Most crowded holes choose first.
        IEnumerable<(BlastHole H, SheetPoint C, double R)> order = holes
            .OrderBy(h => holes.Where(o => o.H != h.H).Min(o => (o.C.X - h.C.X) * (o.C.X - h.C.X) + (o.C.Y - h.C.Y) * (o.C.Y - h.C.Y)));
        foreach ((BlastHole h, SheetPoint c, double r) in order)
        {
            string id = h.HoleId;
            string delay = h.IsEmpty ? "" : DetLabel(h);
            double w = Math.Max(HelveticaMetrics.WidthMm(id, true, HMicro), delay.Length > 0 ? HelveticaMetrics.WidthMm(delay, false, HMicro) : 0);
            double hh = delay.Length > 0 ? HMicro * 2 + lineGap : HMicro;
            double bestScore = double.MaxValue, bx = 0, by = 0, bdist = 0, bAng = 0;
            foreach (double dist in LabelDistances)
            {
                for (int ai = 0; ai < LabelAngles.Length; ai++)
                {
                    double ang = LabelAngles[ai] * Math.PI / 180, dx = Math.Cos(ang), dy = Math.Sin(ang);
                    double reach = r + gap + dist;
                    double x = c.X + dx * (reach + w / 2) - w / 2, y = c.Y + dy * (reach + hh / 2) - hh / 2;
                    double score = dist * 1.5 + ai * 0.05;
                    foreach ((double X0, double Y0, double X1, double Y1) t in taken)
                    {
                        double ox = Math.Min(x + w, t.X1) - Math.Max(x, t.X0);
                        double oy = Math.Min(y + hh, t.Y1) - Math.Max(y, t.Y0);
                        if (ox > 0 && oy > 0) score += ox * oy + 5;
                    }
                    if (!PointInPolygon(x + w / 2, y + hh / 2, profile)) score += 12;
                    for (int i = 0, j = profile.Count - 1; i < profile.Count; j = i++)
                        if (SegmentHitsRect(profile[j], profile[i], x - 0.3, y - 0.3, x + w + 0.3, y + hh + 0.3)) { score += 25; break; }
                    if (score < bestScore) { bestScore = score; bx = x; by = y; bdist = dist; bAng = ang; }
                }
                if (bestScore < 1) break;
            }
            taken.Add((bx - 0.2, by - 0.2, bx + w + 0.2, by + hh + 0.2));
            if (bdist > 0)
            {
                double px = Math.Clamp(c.X, bx, bx + w), py = Math.Clamp(c.Y, by, by + hh);
                double len = Math.Sqrt((px - c.X) * (px - c.X) + (py - c.Y) * (py - c.Y));
                if (len > r + 0.2)
                    b.Line(c.X + (px - c.X) / len * (r + 0.2), c.Y + (py - c.Y) / len * (r + 0.2), px, py, leader, "leader:" + h.HoleId);
            }
            double ly = by + HMicro;
            b.Text(bx, ly, id, HMicro, true, SheetTextAnchor.Start, SheetColor.Black, 0, "holeno:" + h.HoleId);
            if (delay.Length > 0)
                b.Text(bx, ly + lineGap + HMicro, delay, HMicro, false, SheetTextAnchor.Start, SheetColor.Blue, 0, "delayno:" + h.HoleId);
        }
    }

    private static bool SegmentHitsRect(SheetPoint a, SheetPoint b, double x0, double y0, double x1, double y1)
    {
        // Liang-Barsky clipping test.
        double t0 = 0, t1 = 1, dx = b.X - a.X, dy = b.Y - a.Y;
        double[] p = [-dx, dx, -dy, dy];
        double[] q = [a.X - x0, x1 - a.X, a.Y - y0, y1 - a.Y];
        for (int i = 0; i < 4; i++)
        {
            if (Math.Abs(p[i]) < 1e-12) { if (q[i] < 0) return false; continue; }
            double t = q[i] / p[i];
            if (p[i] < 0) { if (t > t1) return false; if (t > t0) t0 = t; }
            else { if (t < t0) return false; if (t < t1) t1 = t; }
        }
        return true;
    }

    private static bool PointInPolygon(double x, double y, List<SheetPoint> poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if ((poly[i].Y > y) != (poly[j].Y > y) &&
                x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
        }
        return inside;
    }

    // ------------------------------------------------------------------ longitudinal view

    private static int DrawLongitudinal(SheetBuilder b, BlastDesign design, IReadOnlyList<ProfilePoint> profile, SheetRegion region)
    {
        b.Rect(region.X, region.Y, region.W, region.H, ViewFrame, tag: "long-frame");
        List<BlastHole> holes = design.Pattern.Holes;
        double advance = design.Input.Advance;
        double maxDepth = Math.Max(advance, holes.Count == 0 ? 0 : holes.Max(h => h.BottomAdvance));
        double pMinY = profile.Min(p => p.Y), pMaxY = profile.Max(p => p.Y);
        double vMin = holes.Count == 0 ? pMinY : Math.Min(pMinY, holes.Min(h => Math.Min(h.Y, h.BottomY)));
        double vMax = holes.Count == 0 ? pMaxY : Math.Max(pMaxY, holes.Max(h => Math.Max(h.Y, h.BottomY)));
        const double lead = 14;

        double boxX = region.X + 6 + lead, boxY = region.Y + 9;
        double boxW = 62, boxH = region.H - 9 - 19;
        int scale = ChooseScale(maxDepth, vMax - vMin, boxW, boxH, true);
        double k = 1000.0 / scale;
        double faceX = boxX;
        double yTop = boxY + (boxH - (vMax - vMin) * k) / 2;
        double Ys(double v) => yTop + (vMax - v) * k;
        double Xs(double depth) => faceX + depth * k;

        DrawViewTitle(b, region, "LONGITUDINAL VIEW", $"SCALE 1:{scale} - HOLES PROJECTED ON THE CENTRE-LINE PLANE (STORED DEPTH AND TOE)");


        double pTop = Ys(pMaxY), pBot = Ys(pMinY);
        b.Line(faceX - lead, pTop, faceX, pTop, Profile, "roof");
        b.Line(faceX - lead, pBot, faceX, pBot, Profile, "floor");
        b.Line(faceX, pTop, faceX, pBot, Profile, "face-line");
        b.Text(faceX - 1.5, pTop - 1.5, "TUNNEL", HLabel, false, SheetTextAnchor.End, SheetColor.DarkGrey);
        b.Text(faceX + 1.5, pTop - 1.5, "FACE", HLabel, false, SheetTextAnchor.Start, SheetColor.DarkGrey);

        double xAdv = Xs(advance);
        b.Line(xAdv, pTop - 4, xAdv, pBot + 4, Chain, "advance-plane");
        b.Line(faceX, pTop, xAdv, pTop, Dashed, "profile-top");
        b.Line(faceX, pBot, xAdv, pBot, Dashed, "profile-bottom");

        SheetStroke fine = new(SheetWeights.Leader, SheetColor.Grey);
        SheetStroke strong = new(SheetWeights.Symbol, SheetColor.DarkGrey);
        foreach (BlastHole h in holes.OrderBy(h => h.Group is HoleGroupType.Contour or HoleGroupType.Lifter ? 1 : 0))
        {
            bool perimeter = h.Group is HoleGroupType.Contour or HoleGroupType.Lifter;
            b.Line(faceX, Ys(h.Y), Xs(h.BottomAdvance), Ys(h.BottomY), perimeter ? strong : fine, "longhole:" + h.HoleId);
        }
        foreach (BlastHole h in holes)
            b.Items.Add(new SheetCircle(Xs(h.BottomAdvance), Ys(h.BottomY), 0.45, null, SheetColor.Black, "toe:" + h.HoleId));

        double lowest = Math.Max(pBot, Ys(vMin));
        b.HDim(faceX, xAdv, lowest + 9, lowest + 2, $"Round length {FormatM(advance)}", HSmall, Xs(maxDepth));
        if (maxDepth - advance > 0.005)
            b.HDim(faceX, Xs(maxDepth), lowest + 15.5, lowest + 2, $"Deepest toe {FormatM(maxDepth)}", HSmall);
        double xr = Xs(maxDepth) + 14;
        b.VDim(pTop, pBot, xr, xr - 10, FormatM(pMaxY - pMinY), HSmall);
        DrawLengthTable(b, design, region, xr + 12, boxY);
        return scale;
    }

    // ------------------------------------------------------------------ UI-58: fit-to-cell text helpers

    private const string Ellipsis = "...";   // UI-58: the stroke font has no U+2026 glyph, three full stops are used.
    private const double MinTextFactor = 0.7, MinWrapFactor = 0.7, WrapGap = 0.6, WrapMargin = 1.4;

    private static double TextW(string t, double h) => StrokeFont.WidthMm(t, h);

    /// <summary>UI-58: cuts <paramref name="t"/> so that it plus "..." fits <paramref name="maxW"/> at height <paramref name="h"/>.</summary>
    private static string TruncateToFit(string t, double h, double maxW)
    {
        if (TextW(t, h) <= maxW) return t;
        while (t.Length > 0 && TextW(t.TrimEnd() + Ellipsis, h) > maxW) t = t[..^1];
        t = t.TrimEnd();
        return TextW(t + Ellipsis, h) <= maxW ? t + Ellipsis : "";
    }

    /// <summary>
    /// UI-58 rule for one cell: (1) one line at the normal height if it fits; (2) else one line shrunk down to 70 %
    /// (a single smaller line reads better than two cramped ones in a 5.7 mm row); (3) else two lines at 100 %..80 % of
    /// the height when the row is tall enough; (4) else, at 70 %, two lines (if the row allows) or one line, cut with
    /// "..." so that nothing ever leaves the cell.
    /// </summary>
    private static (List<string> Lines, double Size) FitLines(SheetBuilder b, string? text, double h, double maxW, double rowH)
    {
        string t = SheetBuilder.Clean(text);
        if (t.Length == 0 || TextW(t, h) <= maxW) return ([t], h);
        bool canWrap = t.Contains(' ');
        bool TwoLinesFit(double s) => 2 * s + WrapGap <= rowH - WrapMargin;
        double min = h * MinTextFactor;
        for (double s = h; s >= min - 1e-9; s -= 0.1)
            if (TextW(t, s) <= maxW) return ([t], s);
        if (canWrap)
            for (double s = h; s >= h * MinWrapFactor - 1e-9; s -= 0.1)
            {
                if (!TwoLinesFit(s)) continue;
                List<string> w = b.Wrap(t, maxW, s, false);
                if (w.Count <= 2 && w.All(l => TextW(l, s) <= maxW)) return (w, s);
            }
        if (canWrap && TwoLinesFit(min))
        {
            List<string> w = b.Wrap(t, maxW, min, false);
            if (w.Count >= 2)
            {
                string second = TruncateToFit(string.Join(" ", w.Skip(1)), min, maxW);
                return ([TruncateToFit(w[0], min, maxW), second], min);
            }
        }
        return ([TruncateToFit(t, min, maxW)], min);
    }

    /// <summary>UI-58: draws a fitted cell text. <paramref name="x"/> is the left edge for Start, the centre for Middle, the right edge for End.</summary>
    private static void FitText(SheetBuilder b, double x, double yTop, double rowH, string? text, double h, double maxW,
        SheetTextAnchor anchor, bool bold = false, SheetColor? color = null)
    {
        (List<string> lines, double s) = FitLines(b, text, h, maxW, rowH);
        if (lines.Count == 0 || (lines.Count == 1 && lines[0].Length == 0)) return;
        double lead = s + WrapGap;
        double block = s + (lines.Count - 1) * lead;
        double ty = yTop + rowH / 2 - block / 2 + s;
        foreach (string l in lines)
        {
            if (l.Length > 0) b.Text(x, ty, l, s, bold, anchor, color);
            ty += lead;
        }
    }

    /// <summary>UI-58: a row of ruled cells whose texts can never overrun (see <see cref="FitLines"/>).</summary>
    private static void FitRow(SheetBuilder b, double x, double y, double[] widths, double rowH, string[] texts, double textH,
        SheetStroke grid, bool indentFirst = false)
    {
        double cx = x;
        for (int i = 0; i < widths.Length; i++)
        {
            b.Rect(cx, y, widths[i], rowH, grid);
            if (i < texts.Length && !string.IsNullOrEmpty(texts[i]))
            {
                if (indentFirst && i == 0)
                    FitText(b, cx + 6.5, y, rowH, texts[i], textH, widths[i] - 7.5, SheetTextAnchor.Start);
                else
                    FitText(b, cx + widths[i] / 2, y, rowH, texts[i], textH, widths[i] - 2, SheetTextAnchor.Middle);
            }
            cx += widths[i];
        }
    }

    /// <summary>UI-58: title-block field (label top-left, value below) with a value that always fits.</summary>
    private static void FitField(SheetBuilder b, double x, double y, double w, double h, string label, string value)
    {
        b.Rect(x, y, w, h, Rule);
        b.Text(x + 1.5, y + 3.6, label, HSmall, false, SheetTextAnchor.Start);
        (List<string> lines, double s) = FitLines(b, value, HMed, w - 4, 0);
        // UI-58: a title-block value (status, drawing number...) must stay whole: shrink further (to half height)
        // before falling back to the ellipsis.
        string whole = SheetBuilder.Clean(value);
        if (lines.Count == 1 && lines[0] != whole)
            for (double t = s; t >= HMed * 0.5 - 1e-9; t -= 0.1)
                if (TextW(whole, t) <= w - 4) { lines = [whole]; s = t; break; }
        if (lines.Count > 0 && lines[0].Length > 0) b.Text(x + 2, y + h - 1.6, lines[0], s, false, SheetTextAnchor.Start);
    }

    /// <summary>Stored hole length, toe depth and angle per group, beside the longitudinal view.</summary>
    private static void DrawLengthTable(SheetBuilder b, BlastDesign design, SheetRegion region, double x0, double y0)
    {
        double avail = region.Right - 4 - x0;
        if (avail < 70 || design.Pattern.Holes.Count == 0) return;
        double w = Math.Min(100, avail);
        double[] cw = [0.27 * w, 0.10 * w, 0.19 * w, 0.28 * w, 0.16 * w];
        const double titleH = 5.5, headH = 9.5, rowH = 5.5;
        b.BlockTitle(x0, y0, w, titleH, "LENGTH AND TOE DEPTH BY GROUP");
        double y = y0 + titleH;
        FitRow(b, x0, y, cw, headH, ["GROUP", "NO.", "LENGTH m", "TOE DEPTH m", "ANGLE deg"], HMed, Rule);
        y += headH;
        double top = y;
        foreach (HoleGroupType g in GroupOrder)
        {
            List<BlastHole> hs = design.Pattern.Holes.Where(h => h.Group == g).ToList();
            if (hs.Count == 0) continue;
            FitRow(b, x0, y, cw, rowH,
                [GroupName(g), hs.Count.ToString(CultureInfo.InvariantCulture), Range(hs.Select(h => h.Length), "0.00"),
                 Range(hs.Select(h => h.BottomAdvance), "0.00"), Range(hs.Select(h => h.Angle), "0.#")], HSmall, Rule);
            y += rowH;
        }
        b.Rect(x0, top - headH, w, y - top + headH, TableFrame);
        LookoutAngleResult lo = design.LookoutAngleResult;
        string remark = (lo.LookoutAngleDeg > 0
            ? $"Look-out angle {F(lo.LookoutAngleDeg, "0.0")} deg, toe offset {F(lo.ToeOffsetM, "0.00")} m (stored design values). "
            : "") + $"Longest hole {FormatM(design.Pattern.Holes.Max(h => h.Length))}. Toe depth is measured along the tunnel axis from the face plane.";
        double ty = y + 5;
        foreach (string line in b.Wrap(remark, w, HSmall, false))
        {
            b.Text(x0, ty, line, HSmall, false, SheetTextAnchor.Start, SheetColor.DarkGrey);
            ty += 4;
        }
    }

    // ------------------------------------------------------------------ right column blocks

    public static string Range(IEnumerable<double> values, string fmt)
    {
        List<double> v = values.ToList();
        if (v.Count == 0) return "-";
        string lo = F(v.Min(), fmt), hi = F(v.Max(), fmt);
        return lo == hi ? lo : lo + (lo.StartsWith('-') || hi.StartsWith('-') ? " to " : " - ") + hi;
    }

    private static string DetLabel(BlastHole h) => string.IsNullOrWhiteSpace(h.DetonatorLabel) ? h.DelayNumber.ToString(CultureInfo.InvariantCulture) : h.DetonatorLabel;

    private static bool SameExplosive(ExplosiveProduct a, ExplosiveProduct b) =>
        ReferenceEquals(a, b) ||
        (a.Id == b.Id && a.Manufacturer == b.Manufacturer && a.ProductName == b.ProductName &&
         a.CartridgeDiameter.Equals(b.CartridgeDiameter) && a.Density.Equals(b.Density) && a.ExplosiveType == b.ExplosiveType);

    /// <summary>Products a charged hole loads: its zone product, plus the zone's separate bottom product when set.</summary>
    private static IEnumerable<ExplosiveProduct> ProductsOfHole(DesignInput input, BlastHole h)
    {
        ChargeZone zone = ZoneChargingPlanExtensions.ZoneOf(h);
        yield return input.ProductFor(zone);
        ExplosiveProduct? bottom = input.BottomProductFor(zone);
        if (bottom != null) yield return bottom;
    }

    /// <summary>Distinct products of all charged holes, in first-use order; the index + 1 is the sheet key (E1, E2 ...).</summary>
    private static List<ExplosiveProduct> KeyedProducts(BlastDesign design)
    {
        List<ExplosiveProduct> list = [];
        foreach (BlastHole h in design.Pattern.Holes.Where(h => !h.IsEmpty))
            foreach (ExplosiveProduct p in ProductsOfHole(design.Input, h))
                if (!list.Any(x => SameExplosive(x, p))) list.Add(p);
        return list;
    }

    private static string ProductKey(List<ExplosiveProduct> keyed, ExplosiveProduct p) =>
        "E" + (keyed.FindIndex(x => SameExplosive(x, p)) + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>Short EXPLOSIVE cell: "E1 - 32 mm" for one cartridge product, "E1 / E2" when a group uses several.</summary>
    private static string ExplosiveCell(DesignInput input, List<ExplosiveProduct> keyed, List<BlastHole> charged)
    {
        List<ExplosiveProduct> used = [];
        foreach (BlastHole h in charged)
            foreach (ExplosiveProduct p in ProductsOfHole(input, h))
                if (!used.Any(x => SameExplosive(x, p))) used.Add(p);
        if (used.Count == 0) return "-";
        if (used.Count > 1) return string.Join(" / ", used.Select(p => ProductKey(keyed, p)));
        ExplosiveProduct only = used[0];
        bool cartridge = only.ExplosiveType is ExplosiveType.CartridgeEmulsion or ExplosiveType.Slurry or ExplosiveType.GelatinDynamite or ExplosiveType.Permitted;
        string key = ProductKey(keyed, only);
        return cartridge && only.CartridgeDiameter > 0 ? key + " - " + F(only.CartridgeDiameter, "0.#") + " mm" : key;
    }

    private static double DrawChargingTable(SheetBuilder b, DrawingSheet sheet, BlastDesign design, double y0)
    {
        double[] cw = [36, 9, 13, 17, 44, 22, 15, 30];   // UI-58: EXPLOSIVE 32 -> 44 mm (sum stays 186 = ColW)
        string[] head = ["GROUP", "NO.", "DIA. mm", "LENGTH m", "EXPLOSIVE", "CHARGE kg/hole", "STEM m", "DETONATORS"];
        List<ExplosiveProduct> keyed = KeyedProducts(design);
        const double titleH = 5.5, headH = 10, rowH = 5.7;
        double y = y0;
        b.BlockTitle(RightX, y, ColW, titleH, "CHARGING TABLE BY HOLE GROUP");
        y += titleH;
        FitRow(b, RightX, y, cw, headH, head, HMed, Rule);
        y += headH;
        foreach (HoleGroupType g in GroupOrder)
        {
            List<BlastHole> hs = design.Pattern.Holes.Where(h => h.Group == g).ToList();
            if (hs.Count == 0) continue;
            bool empty = g == HoleGroupType.Empty;
            List<BlastHole> charged = hs.Where(h => !h.IsEmpty).ToList();
            string det = "-";
            if (charged.Count > 0)
            {
                string l1 = DetLabel(charged.OrderBy(h => h.DelayNumber).First()), l2 = DetLabel(charged.OrderBy(h => h.DelayNumber).Last());
                det = l1 == l2 ? l1 : l1 + " - " + l2;
            }
            string[] cells =
            [
                GroupName(g), hs.Count.ToString(CultureInfo.InvariantCulture), Range(hs.Select(h => h.Diameter), "0.#"),
                Range(hs.Select(h => h.Length), "0.00"), empty ? "-" : ExplosiveCell(design.Input, keyed, charged),
                empty ? "-" : Range(hs.Select(h => h.ChargeKg), "0.00"), empty ? "-" : Range(hs.Select(h => h.StemLength), "0.00"), det
            ];
            FitRow(b, RightX, y, cw, rowH, cells, HSmall, Rule, indentFirst: true);
            DrawHoleSymbol(b, g, RightX + 3.2, y + rowH / 2, 1.0, "groupglyph");
            y += rowH;
        }
        int detonators = design.Pattern.Holes.Count(h => !h.IsEmpty);
        b.Rect(RightX, y, ColW, rowH, Rule);
        double x = RightX;
        string[] totals = ["TOTAL", design.TotalHoles.ToString(CultureInfo.InvariantCulture)];
        for (int i = 0; i < 2; i++)
        {
            b.Line(x + cw[i], y, x + cw[i], y + rowH, Rule);
            FitText(b, x + cw[i] / 2, y, rowH, totals[i], HSmall, cw[i] - 2, SheetTextAnchor.Middle, true);
            x += cw[i];
        }
        double mergedW = cw[2] + cw[3] + cw[4] + cw[5] + cw[6];
        b.Line(x + mergedW, y, x + mergedW, y + rowH, Rule);
        FitText(b, x + mergedW / 2, y, rowH,
            $"Drilling {F(design.TotalDrillingMetres, "0.0")} m   |   Explosive {F(design.TotalExplosiveKg, "0.00")} kg",
            HSmall, mergedW - 2, SheetTextAnchor.Middle, true);
        x += mergedW;
        FitText(b, x + cw[7] / 2, y, rowH, detonators + " pcs", HSmall, cw[7] - 2, SheetTextAnchor.Middle, true);
        y += rowH;
        b.Rect(RightX, y0 + titleH, ColW, y - y0 - titleH, TableFrame);
        // Explosive key directly under the table: the full product name with its status, once per product.
        const double keyPitch = 3.9;
        double ky = y + 1.2;
        for (int i = 0; i < keyed.Count; i++)
        {
            string text = $"E{(i + 1).ToString(CultureInfo.InvariantCulture)} = {ProductStatus.NameWithStatus(keyed[i])}";
            foreach (string line in b.Wrap(text, ColW - 4, HSmall, false))
            {
                b.Text(RightX + 1.5, ky + 2.6, line, HSmall, false, SheetTextAnchor.Start);
                ky += keyPitch;
            }
        }
        if (keyed.Count > 0) y = ky + 0.4;
        sheet.Regions.Add(new SheetRegion("ChargingTable", RightX, y0, ColW, y - y0));
        return y;
    }

    private static double DrawTotalsAndLegend(SheetBuilder b, DrawingSheet sheet, BlastDesign d, double y0)
    {
        double half = (ColW - 4) / 2;
        const double titleH = 5.5, rowH = 4.3;
        int charged = d.Pattern.Holes.Count(h => !h.IsEmpty);
        (string, string)[] rows =
        [
            ("Total holes", d.TotalHoles.ToString(CultureInfo.InvariantCulture)),
            ("Charged / relief holes", $"{charged} / {d.Pattern.Holes.Count - charged}"),
            ("Detonators", charged.ToString(CultureInfo.InvariantCulture)),
            ("Drilling", $"{F(d.TotalDrillingMetres, "0.0")} m"),
            ("Explosive", $"{F(d.TotalExplosiveKg, "0.00")} kg"),
            ("Face area", $"{F(d.FaceArea, "0.00")} m²"),
            ("Round length", $"{F(d.Input.Advance, "0.00")} m"),
            ("Excavation volume", $"{F(d.ExcavationVolume, "0.0")} m³"),
            ("Specific charge", $"{F(d.SpecificCharge, "0.00")} kg/m³"),
            ("Specific drilling", $"{F(d.SpecificDrilling, "0.00")} m/m³"),
            ("Max charge per delay", $"{F(d.MaxChargePerDelayActual, "0.00")} kg"),
        ];
        double y = y0;
        b.BlockTitle(RightX, y, half, titleH, "ROUND TOTALS");
        y += titleH;
        foreach ((string name, string value) in rows)
        {
            b.Rect(RightX, y, half, rowH, Rule);
            b.Line(RightX + half * 0.6, y, RightX + half * 0.6, y + rowH, Rule);
            FitText(b, RightX + 1.5, y, rowH, name, HSmall, half * 0.6 - 3, SheetTextAnchor.Start);
            FitText(b, RightX + half - 1.5, y, rowH, value, HSmall, half * 0.4 - 3, SheetTextAnchor.End, true);
            y += rowH;
        }
        double totalsBottom = y;
        sheet.Regions.Add(new SheetRegion("Totals", RightX, y0, half, totalsBottom - y0));

        double lx = RightX + half + 4;
        double ly = y0;
        b.BlockTitle(lx, ly, half, titleH, "LEGEND");
        ly += titleH;
        double legendTop = ly;
        const double lrow = 4.4;
        ly += 0.8;
        foreach (HoleGroupType g in GroupOrder.Where(g => d.Pattern.Holes.Any(h => h.Group == g)))
        {
            DrawHoleSymbol(b, g, lx + 5, ly + lrow / 2, 1.3, "legend:" + g);
            b.Text(lx + 11, ly + lrow / 2 + HSmall / 2, GroupName(g), HSmall, false, SheetTextAnchor.Start);
            ly += lrow;
        }
        b.Line(lx + 2, ly + 2.8, lx + 8, ly + 2.8, Profile);
        b.Text(lx + 11, ly + 2.8 + HSmall / 2, "Theoretical profile", HSmall, false, SheetTextAnchor.Start);
        ly += lrow;
        b.Line(lx + 2, ly + 2.8, lx + 8, ly + 2.8, Chain);
        b.Text(lx + 11, ly + 2.8 + HSmall / 2, "Centre-line / datum", HSmall, false, SheetTextAnchor.Start);
        ly += lrow;
        b.Text(lx + 2, ly + 3.2, "Hole no.", HSmall, false, SheetTextAnchor.Start);
        b.Text(lx + 2, ly + 3.2 + HSmall + 1.1, "Delay no.", HSmall, false, SheetTextAnchor.Start, SheetColor.Blue);
        b.Text(lx + 24, ly + 3.2, "upper line of label", HSmall, false, SheetTextAnchor.Start);
        b.Text(lx + 24, ly + 3.2 + HSmall + 1.1, "lower line of label", HSmall, false, SheetTextAnchor.Start);
        ly += 9.5;
        b.Rect(lx, legendTop, half, ly - legendTop, TableFrame);
        sheet.Regions.Add(new SheetRegion("Legend", lx, y0, half, ly - y0));
        return Math.Max(totalsBottom, ly);
    }

    private static void DrawNotes(SheetBuilder b, DrawingSheet sheet, BlastDesign design, double y0, double maxBottom)
    {
        const double titleH = 5.5;
        b.BlockTitle(RightX, y0, ColW, titleH, "NOTES");
        string detNote = design.Input.DetonatorSystem == DetonatorSystem.NonElectric
            ? "Delay numbers: plain numbers are MS series, Roman numerals are LP series."
            : "Delay labels follow the selected detonator stock.";
        // Only what a reader of the sheet needs and the legend does not already say. The disclaimer and status
        // line are mandatory on every output; the two general notes are added only while they fit, so the list can
        // never run into the signature row.
        string[] mandatory =
        [
            Branding.DisclaimerText,
            $"{OutputStamp.StatusLine(design)}. {OutputStamp.ProgramLine}. {OutputStamp.LibraryLine}.",
            .. design.HasManualEdits ? [ManualEditNote] : Array.Empty<string>()
        ];
        string[] optional =
        [
            "Dimensions in metres; coordinates relative to the tunnel centre-line.",
            detNote
        ];
        const double minPitch = 3.3;
        double room = maxBottom - (y0 + titleH + 1.5) - 1.5;
        double wrapW0 = ColW - 10;
        double Need(IEnumerable<string> list) => list.Sum(nt => b.Wrap(nt, wrapW0, HSmall, false).Count * minPitch + 0.8);
        List<string> kept = [.. mandatory];
        foreach (string extra in optional)
            if (Need([.. kept, extra]) <= room) kept.Add(extra);
        string[] notes = [.. kept];
        double y = y0 + titleH + 1.5;
        double wrapW = ColW - 10;
        List<List<string>> wrapped = notes.Select(nt => b.Wrap(nt, wrapW, HSmall, false)).ToList();
        int totalLines = wrapped.Sum(l => l.Count);
        // Largest line pitch (down to 3.3 mm) at which every kept note fits.
        double pitch = 3.9;
        while (pitch > 3.3 && totalLines * pitch + notes.Length * 0.8 > maxBottom - y - 1.5) pitch -= 0.1;
        double spare = maxBottom - y - 1.5 - totalLines * pitch;
        double gapBetween = Math.Clamp(spare / notes.Length, 0.6, 3.2);
        int n = 1;
        foreach (List<string> lines in wrapped)
        {
            b.Text(RightX + 2, y + 2.6, n + ".", HSmall, false, SheetTextAnchor.Start);
            double ty = y + 2.6;
            foreach (string line in lines)
            {
                b.Text(RightX + 8, ty, line, HSmall, false, SheetTextAnchor.Start);
                ty += pitch;
            }
            y += lines.Count * pitch + gapBetween;
            n++;
        }
        b.Rect(RightX, y0 + titleH, ColW, maxBottom - y0 - titleH, TableFrame);
        sheet.Regions.Add(new SheetRegion("Notes", RightX, y0, ColW, maxBottom - y0));
    }

    private static void DrawSignatures(SheetBuilder b, DrawingSheet sheet, DesignInput input, double y0, double h)
    {
        double w = ColW / 3;
        (string Role, string Name)[] roles = [("PREPARED BY", input.PreparedBy), ("CHECKED BY", input.CheckedBy), ("APPROVED BY", input.ApprovedBy)];
        for (int i = 0; i < 3; i++)
        {
            double x = RightX + i * w;
            b.Rect(x, y0, w, h, Rule);
            b.Text(x + 1.5, y0 + 3.6, roles[i].Role, HSmall, false, SheetTextAnchor.Start);
            b.Text(x + 1.5, y0 + 7.0, "SIGNATURE / DATE", HSmall, false, SheetTextAnchor.Start);
            b.Line(x + 3, y0 + h - 5.2, x + w - 3, y0 + h - 5.2, Dim);
            {
                (List<string> nl, double ns) = FitLines(b, roles[i].Name, HSmall, w - 3, 0);   // UI-58
                if (nl[0].Length > 0) b.Text(x + 1.5, y0 + h - 1.6, nl[0], ns, false, SheetTextAnchor.Start);
            }
        }
        sheet.Regions.Add(new SheetRegion("Signatures", RightX, y0, ColW, h));
    }

    private static void DrawRevisionTable(SheetBuilder b, DrawingSheet sheet, DesignInput input, double y0)
    {
        double[] cw = [16, 28, 102, ColW - 146];
        const double rowH = 6;
        FitRow(b, RightX, y0, cw, rowH, ["REV.", "DATE", "DESCRIPTION", "BY"], HMed, Rule);
        FitRow(b, RightX, y0 + rowH, cw, rowH,
            [input.Revision, input.DesignDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Blast round design - drawing sheet issue", input.PreparedBy], HSmall, Rule);
        FitRow(b, RightX, y0 + rowH * 2, cw, rowH, ["", "", "", ""], HSmall, Rule);
        FitRow(b, RightX, y0 + rowH * 3, cw, rowH, ["", "", "", ""], HSmall, Rule);
        b.Rect(RightX, y0, ColW, rowH * 4, TableFrame);
        sheet.Regions.Add(new SheetRegion("Revisions", RightX, y0, ColW, rowH * 4));
    }

    private static void DrawTitleBlock(SheetBuilder b, DrawingSheet sheet, BlastDesign design, double y0, double h, int faceScale, int secScale)
    {
        DesignInput i = design.Input;
        double x0 = RightX, w = ColW;
        b.Rect(x0, y0, w, h, null, SheetColor.White, "titleblock");
        double y = y0;
        FitField(b, x0, y, w, 10, "PROJECT", i.ProjectName);
        y += 10;
        FitField(b, x0, y, 96, 10, "TUNNEL / STRUCTURE", i.TunnelName);
        FitField(b, x0 + 96, y, 45, 10, "CHAINAGE", i.Chainage);
        FitField(b, x0 + 141, y, w - 141, 10, "CUT METHOD", BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed));
        y += 10;
        b.Rect(x0, y, w, 14, Rule);
        b.Text(x0 + 1.5, y + 3.6, "DRAWING TITLE", HSmall, false, SheetTextAnchor.Start);
        b.TextFit(x0 + w / 2, y + 11.2, "BLAST ROUND - DRILLING AND CHARGING PLAN", HTitle, false, SheetTextAnchor.Middle, w - 6);
        y += 14;
        double[] cw = [48, 16, 64, 20, ColW - 148];
        string scaleText = faceScale > 0 ? $"FACE 1:{faceScale} / LONG. 1:{secScale}" : "-";
        string[] l4 = ["DRAWING NO.", "REV.", "SCALE", "SHEET", "DATE"];
        string[] v4 = [i.DrawingNo, i.Revision, scaleText, "1 of 1", i.DesignDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)];
        double x = x0;
        for (int c = 0; c < cw.Length; c++) { FitField(b, x, y, cw[c], 10, l4[c], v4[c]); x += cw[c]; }
        y += 10;
        double[] cw5 = [44, 44, 44, ColW - 132];
        string[] l5 = ["PREPARED BY", "CHECKED BY", "APPROVED BY", "UNITS / STATUS"];
        // UI-58: units go on the label line so the status ("Draft - manual edits") keeps its full size and is never cut.
        string[] v5 = [i.PreparedBy, i.CheckedBy, DesignApproval.ApproverText(design), DesignApproval.ShortStatus(design)];
        x = x0;
        for (int c = 0; c < cw5.Length; c++) { FitField(b, x, y, cw5[c], 10, l5[c], v5[c]); x += cw5[c]; }
        b.Text(x - 1.5, y + 3.6, "m / kg / ms", HMicro, false, SheetTextAnchor.End);
        b.Rect(x0, y0, w, h, Border, null, "titleblock-frame");
        sheet.Regions.Add(new SheetRegion("TitleBlock", x0, y0, w, h));
    }

    private static string FormatM(double v) => F(v, "0.00") + " m";
}
