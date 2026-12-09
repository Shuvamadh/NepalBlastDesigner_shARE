using System.Numerics;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Drill3D;
using NepalBlastDesigner.Engine.Geometry;

// UI-26: the 3D drillhole scene draws stored hole fields only - Face preset equals the 2D layout, toe depth, charge lengths, shell rings.
internal static class Ui26Drill3DTests
{
    private static IEnumerable<(string Label, BlastDesign Design)> Designs()
    {
        yield return ("horseshoe burn", DesignEngine.Calculate(TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0)));
        yield return ("horseshoe wedge", DesignEngine.Calculate(TestInputs.Outcome(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0)));
        yield return ("compact D", DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel)));
    }

    public static void RunAll()
    {
        FacePresetReproducesTheTwoDLayout();
        ToeDepthEqualsBottomAdvance();
        ChargeAndStemNeverExceedTheHole();
        ShellRingsAtFaceAndToePlane();
        ZoomKeepsThePointUnderTheCursor();
    }

    private static void FacePresetReproducesTheTwoDLayout()
    {
        foreach ((string label, BlastDesign d) in Designs())
        {
            Drill3DScene scene = Drill3DSceneBuilder.Build(d);
            Check.That(scene.Collars.Count == d.Pattern.Holes.Count, $"{label}: one collar per hole.");
            OrbitCamera cam = new();
            cam.SetPreset("Face");
            cam.Fit(scene.Segments.Where(s => s.Kind != Drill3DSegmentKind.PreviousRing).SelectMany(s => new[] { s.A, s.B }), 1600, 1000);
            ProjectedPoint[] p = scene.Collars.Select(c => cam.Project(c.Position, 1600, 1000)).ToArray();
            BlastHole[] holes = d.Pattern.Holes.ToArray();
            int a = 0, b = 0;
            for (int i = 0; i < holes.Length; i++)
            {
                if (holes[i].X < holes[a].X) a = i;
                if (holes[i].X > holes[b].X) b = i;
            }
            double scale = (p[b].X - p[a].X) / (holes[b].X - holes[a].X);
            Check.That(scale > 1, $"{label}: positive uniform scale expected, got {scale}.");
            for (int i = 0; i < holes.Length; i++)
            {
                double ex = p[a].X + (holes[i].X - holes[a].X) * scale;
                double ey = p[a].Y - (holes[i].Y - holes[a].Y) * scale;
                Check.That(Math.Abs(p[i].X - ex) < 0.05 && Math.Abs(p[i].Y - ey) < 0.05,
                    $"{label}: hole {holes[i].HoleId} projects to ({p[i].X:0.00},{p[i].Y:0.00}) but the 2D layout predicts ({ex:0.00},{ey:0.00}).");
            }
        }
    }

    private static void ToeDepthEqualsBottomAdvance()
    {
        foreach ((string label, BlastDesign d) in Designs())
        {
            Drill3DScene scene = Drill3DSceneBuilder.Build(d);
            foreach (Drill3DCollar c in scene.Collars)
            {
                BlastHole h = d.Pattern.Holes[c.HoleIndex];
                Check.That(Math.Abs(c.Toe.Z - h.BottomAdvance) < 1e-3, $"{label}: {h.HoleId} toe depth {c.Toe.Z} must equal BottomAdvance {h.BottomAdvance}.");
                Check.That(Math.Abs(c.Toe.X - h.BottomX) < 1e-3 && Math.Abs(c.Toe.Y - h.BottomY) < 1e-3, $"{label}: {h.HoleId} toe X/Y must equal the stored BottomX/BottomY.");
                Check.That(c.Position.Z == 0f, $"{label}: collars sit on the face plane.");
            }
            Check.That(Math.Abs(scene.ToeDepth - d.Pattern.Holes.Max(h => h.BottomAdvance)) < 1e-9, $"{label}: scene toe depth is the deepest stored BottomAdvance.");
        }
    }

    private static void ChargeAndStemNeverExceedTheHole()
    {
        foreach ((string label, BlastDesign d) in Designs())
        {
            Drill3DScene scene = Drill3DSceneBuilder.Build(d);
            foreach (IGrouping<int, Drill3DSegment> g in scene.Segments.Where(s => s.Kind is Drill3DSegmentKind.BottomCharge or Drill3DSegmentKind.ColumnCharge or Drill3DSegmentKind.Stemming).GroupBy(s => s.HoleIndex))
            {
                BlastHole h = d.Pattern.Holes[g.Key];
                double sum = g.Sum(s => (double)s.Length);
                Check.That(sum <= h.Length + 1e-3, $"{label}: {h.HoleId} charge + stem {sum:0.000} m exceeds hole length {h.Length:0.000} m.");
                Check.That(!h.IsEmpty, $"{label}: empty hole {h.HoleId} must carry no charge segments.");
            }
        }
    }

    private static void ShellRingsAtFaceAndToePlane()
    {
        foreach ((string label, BlastDesign d) in Designs())
        {
            Drill3DScene scene = Drill3DSceneBuilder.Build(d);
            var rings = scene.Segments.Where(s => s.Kind == Drill3DSegmentKind.ShellRing).ToArray();
            Check.That(rings.Any(s => s.A.Z == 0f && s.B.Z == 0f), $"{label}: a shell ring at z = 0.");
            Check.That(rings.Any(s => Math.Abs(s.A.Z - scene.ToeDepth) < 1e-4 && Math.Abs(s.B.Z - scene.ToeDepth) < 1e-4), $"{label}: a shell ring at the toe depth.");
            Check.That(scene.Segments.Any(s => s.Kind == Drill3DSegmentKind.ShellLine), $"{label}: longitudinal shell lines.");
            Check.That(scene.Segments.Any(s => s.Kind == Drill3DSegmentKind.PreviousRing && s.A.Z < 0), $"{label}: previous-round ring behind the face.");
            Check.That(!Drill3DSceneBuilder.Build(d, includePreviousRound: false).Segments.Any(s => s.Kind == Drill3DSegmentKind.PreviousRing), $"{label}: previous round can be switched off.");
            // Same frame as the holes: every collar lies inside the profile's bounding box.
            var pts = TunnelSectionCatalog.Build(d.Input).SampledBoundary;
            double x0 = pts.Min(p => p.X), x1 = pts.Max(p => p.X), y0 = pts.Min(p => p.Y), y1 = pts.Max(p => p.Y);
            foreach (Drill3DCollar c in scene.Collars)
                Check.That(c.Position.X >= x0 - 0.05 && c.Position.X <= x1 + 0.05 && c.Position.Y >= y0 - 0.05 && c.Position.Y <= y1 + 0.05,
                    $"{label}: collar {c.HoleId} lies outside the section bounds - hole and shell frames differ.");
        }
    }

    private static void ZoomKeepsThePointUnderTheCursor()
    {
        OrbitCamera cam = new() { Distance = 18 };
        cam.SetPreset("Iso");
        Vector3 world = new(1.5f, 0.7f, 1f);
        ProjectedPoint before = cam.Project(world, 1600, 1000);
        // Put the cursor on the world point: pick the plane point at target depth is approximate, so zoom at the projected point of the target plane.
        (_, Vector3 rr, Vector3 uu) = cam.Basis();
        Vector3 onPlane = cam.Target + rr * 1.2f + uu * 0.5f;
        ProjectedPoint c0 = cam.Project(onPlane, 1600, 1000);
        cam.ZoomAt(0.5f, c0.X, c0.Y, 1600, 1000);
        ProjectedPoint c1 = cam.Project(onPlane, 1600, 1000);
        Check.That(Math.Abs(c1.X - c0.X) < 0.5 && Math.Abs(c1.Y - c0.Y) < 0.5, "Zooming at the cursor keeps the point under it fixed.");
        Check.That(before.InFront, "Sample point is in front of the camera.");
    }
}
