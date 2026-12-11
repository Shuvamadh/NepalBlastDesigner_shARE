using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>
/// CAD-style detail drawings of the calculation note (metres, Y up, black on white): tunnel section, NTNU cut detail,
/// V-cut face view and plan section, and the hole-charging longitudinal section. Every coordinate and dimension is read
/// from the design (profile, hole collars and toes, engine trace); a drawing is dropped when its data are missing.
/// </summary>
public static partial class CalcNoteBuilder
{
    private static ChartPoint Pt(double x, double y) => new(x, y);

    private static DrawPolyline Line(double x0, double y0, double x1, double y1, int weight = 1, LineStyle style = LineStyle.Solid, string? color = null) =>
        new([Pt(x0, y0), Pt(x1, y1)], false, weight, style, color);

    // ---------------------------------------------------------------------------------------------------------------
    // Tunnel section with dimensions
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcBlock? SectionDrawing(Ctx c)
    {
        TunnelSectionProfile prof;
        try { prof = TunnelSectionCatalog.Build(c.In); }
        catch (ArgumentException) { return null; }
        List<ChartPoint> pts = prof.SampledBoundary.Where(p => IsFinite(p.X) && IsFinite(p.Y)).Select(p => Pt(p.X, p.Y)).ToList();
        if (pts.Count < 4) return null;
        if (pts[0] != pts[^1]) pts.Add(pts[0]);
        double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X), minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);

        List<DrawItem> it = [new DrawPolyline(pts, true, 2)];

        // overbreak allowance: dashed offset of the theoretical line
        double ob = c.In.OverbreakAllowance;
        if (ob > 0)
        {
            List<ChartPoint> off = OffsetOutward(pts, ob);
            if (off.Count >= 4) it.Add(new DrawPolyline(off, true, 0, LineStyle.Dashed));
        }

        // centre line
        it.Add(Line(0, minY - 0.7, 0, maxY + 0.9, 0, LineStyle.Center));
        it.Add(new DrawText(0, maxY + 1.0, "CL", 1, 7));

        // crown arc and springline
        bool arched = c.In.GeometryType is GeometryType.HorseshoeTunnel or GeometryType.CurvedHorseshoeTunnel
            or GeometryType.CircularHorseshoeTunnel or GeometryType.CircularTunnel;
        double crownR = prof.Parameters.TryGetValue("CrownRadius", out double cr) ? cr : prof.Parameters.TryGetValue("Radius", out double r0) ? r0 : 0;
        double cy = maxY - crownR;
        if (arched && crownR > 0)
        {
            it.Add(Line(minX - 0.3, cy, maxX + 0.3, cy, 0, LineStyle.Center));
            it.Add(new DrawText(minX - 0.35, cy + 0.08, $"springline {F(cy, 2)}", 2, 6));
            it.Add(new DrawRadius(Pt(0, cy), crownR, 55, $"R {F(crownR, 2)}"));
            it.Add(new DrawCircle(0, cy, 0.08, true, "", null, 0.8));
        }
        else if (prof.Parameters.TryGetValue("SpringlineY", out double sp))
        {
            it.Add(Line(minX - 0.3, sp, maxX + 0.3, sp, 0, LineStyle.Center));
            it.Add(new DrawText(minX - 0.35, sp + 0.08, $"springline {F(sp, 2)}", 2, 6));
        }

        // invert level
        it.Add(new DrawText(0, minY - 0.2, $"invert {F(minY, 2)}", 1, 6));

        // dimensions: overall width below, overall height right, wall height left
        it.Add(new DrawDimension(Pt(minX, minY), Pt(maxX, minY), -0.75, $"W = {F(maxX - minX, 2)}"));
        it.Add(new DrawDimension(Pt(maxX, minY), Pt(maxX, maxY), -0.85, $"H = {F(maxY - minY, 2)}"));
        double invCorner = prof.Parameters.TryGetValue("InvertCornerY", out double ic) ? ic : minY;
        if (arched && crownR > 0 && cy > invCorner + 0.2)
            it.Add(new DrawDimension(Pt(minX, invCorner), Pt(minX, cy), -0.55, $"wall {F(cy - invCorner, 2)}"));
        if (ob > 0) it.Add(new DrawText(minX - 0.15, maxY - 0.6, $"overbreak allowance {F(ob, 2)} (dashed)", 2, 6));
        it.Add(new DrawText(0, (minY + maxY) / 2 - 0.2, $"A = {F(prof.Area, 2)} m²", 1, 8));

        return new CalcDrawing($"Tunnel section, {Words(c.In.GeometryType.ToString()).ToLowerInvariant()}: dimensions in metres, origin at the section insertion point",
            it, 92, "TUNDRA section catalogue", "equal scale");
    }

    /// <summary>Outward offset of a closed polyline (counter-clockwise or clockwise) by a distance, vertex normals from neighbours.</summary>
    private static List<ChartPoint> OffsetOutward(List<ChartPoint> closed, double d)
    {
        List<ChartPoint> p = closed.Take(closed.Count - 1).ToList();
        int n = p.Count;
        double area = 0;
        for (int i = 0; i < n; i++) area += p[i].X * p[(i + 1) % n].Y - p[(i + 1) % n].X * p[i].Y;
        double sign = area >= 0 ? 1 : -1;   // CCW: outward normal is the right-hand normal of the tangent
        List<ChartPoint> res = [];
        for (int i = 0; i < n; i++)
        {
            ChartPoint a = p[(i + n - 1) % n], b = p[(i + 1) % n];
            double tx = b.X - a.X, ty = b.Y - a.Y;
            double len = Math.Sqrt(tx * tx + ty * ty);
            if (len < 1e-12) { res.Add(p[i]); continue; }
            res.Add(Pt(p[i].X + sign * ty / len * d, p[i].Y - sign * tx / len * d));
        }
        res.Add(res[0]);
        return res;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // NTNU cut detail (cf. NTNU 2A-05 Fig. 6.1)
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcBlock? NtnuCutDrawing(Ctx c)
    {
        List<BlastHole> cut = c.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        List<BlastHole> relief = c.Holes.Where(h => h.IsEmpty).ToList();
        if (cut.Count < 3 || relief.Count == 0) return null;

        List<DrawItem> it = [];
        double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
        foreach (BlastHole h in relief.Concat(cut)) { x0 = Math.Min(x0, h.X); x1 = Math.Max(x1, h.X); y0 = Math.Min(y0, h.Y); y1 = Math.Max(y1, h.Y); }
        it.Add(Line(0, y0 - 0.35, 0, y1 + 0.35, 0, LineStyle.Center));

        foreach (BlastHole h in relief)
            it.Add(new DrawCircle(h.X, h.Y, (h.Diameter > 0 ? h.Diameter : c.In.EmptyHoleDiameter) / 1000.0, false, h.HoleId));
        foreach (BlastHole h in cut)
            it.Add(new DrawCircle(h.X, h.Y, (h.Diameter > 0 ? h.Diameter : c.In.HoleDiameter) / 1000.0, true, $"{h.HoleId} / {HoleDelay(h)}"));

        // stage membership from the hole remarks
        Dictionary<int, List<BlastHole>> stage = [];
        foreach (BlastHole h in cut)
            if (System.Text.RegularExpressions.Regex.Match(h.Remarks ?? "", @"cut stage (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m)
            {
                int k = int.Parse(m.Groups[1].Value, Inv);
                if (!stage.TryGetValue(k, out List<BlastHole>? l)) stage[k] = l = [];
                l.Add(h);
            }

        // a: first charged hole to the nearest relief hole (centre to centre), only if it reproduces the traced distance
        double a = c.T.Val("Cut: required charged-to-relief distance") ?? 0;
        if (stage.TryGetValue(1, out List<BlastHole>? s1) && s1.Count > 0 && a > 0)
        {
            BlastHole h0 = s1[0];
            BlastHole nr = relief.OrderBy(r => Dist(r, h0)).First();
            if (Math.Abs(Dist(nr, h0) - a) <= 0.006) it.Add(new DrawDimension(Pt(h0.X, h0.Y), Pt(nr.X, nr.Y), 0.22, $"a = {F(a, 3)}"));
        }
        // V_k: dimension only where a pair of holes (stage k, earlier stage) is exactly V apart
        foreach (int k in stage.Keys.Where(k => k >= 2).OrderBy(k => k))
        {
            double? v = c.T.Items.FirstOrDefault(t => System.Text.RegularExpressions.Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} burden V") && IsFinite(t.Value))?.Value;
            if (v is null) continue;
            List<BlastHole> earlier = cut.Where(h => stage.Any(s => s.Key < k && s.Value.Contains(h))).ToList();
            foreach (BlastHole h in stage[k])
            {
                BlastHole? near = earlier.Where(e => Math.Abs(Dist(e, h) - v.Value) <= 0.006).OrderBy(e => Dist(e, h)).FirstOrDefault();
                if (near is null) continue;
                it.Add(new DrawDimension(Pt(near.X, near.Y), Pt(h.X, h.Y), -0.2, $"V{k} = {F(v.Value, 3)}"));
                break;
            }
        }
        // opening built (centre to centre of the outermost cut holes)
        double cx0 = cut.Min(h => h.X), cx1 = cut.Max(h => h.X), cy0 = cut.Min(h => h.Y), cy1 = cut.Max(h => h.Y);
        if (cx1 - cx0 > 1e-6) it.Add(new DrawDimension(Pt(cx0, y0), Pt(cx1, y0), -0.4, $"{F(cx1 - cx0, 3)}"));
        if (cy1 - cy0 > 1e-6) it.Add(new DrawDimension(Pt(x1, y0), Pt(x1, y1), -0.55, $"{F(y1 - y0, 3)}"));

        return new CalcDrawing($"Cut detail, NTNU parallel cut (cf. NTNU 2A-05 Fig. 6.1): open circles are {Sig(c.In.EmptyHoleDiameter, 3)} mm relief holes, filled circles {Sig(c.In.HoleDiameter, 3)} mm charged holes; labels are hole / delay; dimensions in metres",
            it, 100, NtnuRef + ", Fig. 6.1", "equal scale, hole diameters true");
    }

    private static double Dist(BlastHole a, BlastHole b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------------------------------------------------------------------------------------------------------------
    // V-cut: face view and plan section
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcBlock? VCutFaceDrawing(Ctx c)
    {
        List<BlastHole> cut = c.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        if (cut.Count < 2) return null;
        List<DrawItem> it = [];
        double xmax = cut.Max(h => Math.Abs(h.X)), y0 = cut.Min(h => h.Y), y1 = cut.Max(h => h.Y);
        it.Add(Line(0, y0 - 0.4, 0, y1 + 0.4, 0, LineStyle.Center));
        foreach (BlastHole h in cut)
            it.Add(new DrawCircle(h.X, h.Y, (h.Diameter > 0 ? h.Diameter : c.In.HoleDiameter) / 1000.0, true, $"{h.HoleId} / {HoleDelay(h)}", null, 1.6));
        BlastHole outer = cut.OrderByDescending(h => Math.Abs(h.X)).First();
        it.Add(new DrawDimension(Pt(0, outer.Y), Pt(outer.X, outer.Y), outer.X >= 0 ? -0.3 : 0.3, $"x = {F(Math.Abs(outer.X), 2)}"));
        double? bcut = c.T.Val("V-plane cut burden");
        if (bcut is > 0)
        {
            foreach (BlastHole h in cut.Where(h => h.X < 0))
            {
                BlastHole? n = cut.Where(o => o.X < 0 && o != h && Math.Abs(o.X - h.X) < 0.05 && Math.Abs(Math.Abs(o.Y - h.Y) - bcut.Value) < 0.01).FirstOrDefault();
                if (n is null) continue;
                it.Add(new DrawDimension(Pt(h.X, h.Y), Pt(n.X, n.Y), -0.35, $"B = {F(bcut.Value, 2)}"));
                break;
            }
        }
        it.Add(new DrawText(0, y1 + 0.55, "V-cut holes, face view", 1, 6.5));
        return new CalcDrawing("V-cut, face view: collars of the V pairs (hole / delay); x = collar half-spread, B = vertical spacing of the stacked pairs; metres",
            it, 78, Holm82, "equal scale");
    }

    private static CalcBlock? VCutPlanDrawing(Ctx c)
    {
        List<BlastHole> cut = c.Holes.Where(h => h.Group == HoleGroupType.Cut && h.BottomAdvance > 0.05).ToList();
        if (cut.Count < 2) return null;
        List<DrawItem> it = [];
        double xmax = cut.Max(h => Math.Abs(h.X));
        double depth = cut.Max(h => h.BottomAdvance);
        BlastHole outer = cut.OrderByDescending(h => Math.Abs(h.X)).ThenByDescending(h => h.BottomAdvance).First();
        double adv = c.I;

        it.Add(Line(-xmax - 0.5, 0, xmax + 0.5, 0, 2));
        it.Add(new DrawText(-xmax - 0.5, 0.18, "Face", 0, 7));
        it.Add(Line(0, 0.35, 0, -depth - 0.35, 0, LineStyle.Center));
        // holes, collar to toe; the outermost pair heavy
        foreach (BlastHole h in cut)
        {
            bool isOuter = Math.Abs(Math.Abs(h.X) - Math.Abs(outer.X)) < 0.02 && Math.Abs(h.BottomAdvance - outer.BottomAdvance) < 0.02;
            it.Add(new DrawPolyline([Pt(h.X, 0), Pt(h.BottomX, -h.BottomAdvance)], false, isOuter ? 2 : 1));
        }
        foreach (BlastHole h in cut.Where(h => h.X < 0).GroupBy(h => Math.Round(h.X, 2)).Select(g => g.First()))
            it.Add(new DrawText(h.X, 0, h.HoleId, 1, 5.5, null, true));
        foreach (BlastHole h in cut.Where(h => h.X > 0).GroupBy(h => Math.Round(h.X, 2)).Select(g => g.First()))
            it.Add(new DrawText(h.X, 0, h.HoleId, 1, 5.5, null, true));

        // advance line
        if (adv > 0) it.Add(Line(-xmax - 0.5, -adv, xmax + 0.5, -adv, 0, LineStyle.Dashed));
        // dimensions of the outermost pair
        double xo = Math.Abs(outer.X), side = outer.X >= 0 ? 1 : -1;
        // above the face line: the hole-to-face angle label sits in the wedge below it
        it.Add(new DrawDimension(Pt(0, 0), Pt(side * xo, 0), side * 0.28, $"x = {F(xo, 2)}"));
        it.Add(new DrawDimension(Pt(-side * (xmax + 0.45), 0), Pt(-side * (xmax + 0.45), -outer.BottomAdvance), 0, $"L = {F(outer.BottomAdvance, 2)}"));
        if (adv > 0) it.Add(new DrawDimension(Pt(side * (xmax + 0.45), 0), Pt(side * (xmax + 0.45), -adv), 0, $"I = {F(adv, 2)}"));
        double len = Math.Sqrt(xo * xo + outer.BottomAdvance * outer.BottomAdvance);
        it.Add(new DrawDimension(Pt(side * xo, 0), Pt(outer.BottomX, -outer.BottomAdvance), side * 0.25, $"l = {F(len, 2)}"));
        double apex = 2 * Math.Atan(xo / outer.BottomAdvance) * 180 / Math.PI;
        double toFace = Math.Atan(outer.BottomAdvance / xo) * 180 / Math.PI;
        it.Add(new DrawAngle(Pt(outer.BottomX, -outer.BottomAdvance), Pt(-xo, 0), Pt(xo, 0), 0.45, $"apex {F(apex, 1)}°"));
        it.Add(new DrawAngle(Pt(side * xo, 0), Pt(side * (xo - 0.9), 0), Pt(outer.BottomX, -outer.BottomAdvance), 0.4, $"{F(toFace, 1)}°"));
        return new CalcDrawing($"V-cut, plan section through the outermost V pair (all pairs projected): apex angle, angle of the hole to the face, L drill depth, l hole length, x collar half-spread, I advance (dashed); metres",
            it, 92, Holm82 + "; " + Olof90, "equal scale");
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Hole-charging longitudinal section
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcBlock? ChargingDiagram(Ctx c)
    {
        List<ZoneStat> zs = Zones(c);
        if (zs.Count == 0) return null;
        List<DrawItem> it = [];
        double pitch = 0.62, bar = 0.13;
        double lmax = zs.Max(z => z.Lh);
        for (int k = 0; k < zs.Count; k++)
        {
            ZoneStat z = zs[k];
            double y = -k * pitch;
            string col = RoundCadPalette.ForGroup(GroupOfZone(z.Zone));
            double ul = z.UL, lc = z.ShownLc, lb = z.ShownLb;
            double xs = 0, xc = ul, xb = ul + lc, xe = ul + lc + lb;
            // outline of the hole and charge segments
            it.Add(new DrawPolyline([Pt(0, y), Pt(z.Lh, y), Pt(z.Lh, y + bar), Pt(0, y + bar)], true, 1));
            foreach (double xx in new[] { xc, xb }) if (xx > 1e-6 && xx < z.Lh - 1e-6) it.Add(Line(xx, y, xx, y + bar, 1));
            Hatch(it, xc, xb, y, bar, 0.05, col, false);
            Hatch(it, xb, xe, y, bar, 0.04, col, true);
            // labels and dimensions
            it.Add(new DrawText(-0.12, y + 0.02, ZoneName(c, z.Zone), 2, 6.5));
            it.Add(new DrawText(z.Lh + 0.12, y + 0.02, $"Q = {F(z.Qh, 2)} kg", 0, 6.5));
            if (ul > 0.02) it.Add(new DrawDimension(Pt(xs, y), Pt(xc, y), 0.0 - 0.1, $"UL {F(ul, 2)}"));
            if (lc > 0.02) it.Add(new DrawDimension(Pt(xc, y), Pt(xb, y), -0.1, $"{F(lc, 2)}"));
            if (lb > 0.02) it.Add(new DrawDimension(Pt(xb, y), Pt(xe, y), -0.1, $"{F(lb, 2)}"));
        }
        it.Add(new DrawText(0, 0.3, "collar", 1, 6));
        it.Add(new DrawText(lmax, 0.3, "toe, initiator in the bottom charge", 2, 6));
        return new CalcDrawing("Charging of one hole of each group, collar at left: UL uncharged length, single hatch column charge, cross hatch bottom charge; hole diameter exaggerated; lengths in metres",
            it, 100, NtnuRef + ", sec. 4.2; " + Phl94, "lengths true, diameter not to scale");
    }

    private static void Hatch(List<DrawItem> it, double xa, double xb, double y, double h, double step, string color, bool cross)
    {
        if (xb - xa < 0.02) return;
        for (double x = xa - h + step / 2; x < xb; x += step)
        {
            double sx = Math.Max(x, xa), ex = Math.Min(x + h, xb);
            if (ex <= sx) continue;
            it.Add(new DrawPolyline([Pt(sx, y + (sx - x)), Pt(ex, y + (ex - x))], false, 0, LineStyle.Solid, color));
            if (cross) it.Add(new DrawPolyline([Pt(sx, y + h - (sx - x)), Pt(ex, y + h - (ex - x))], false, 0, LineStyle.Solid, color));
        }
    }
}
