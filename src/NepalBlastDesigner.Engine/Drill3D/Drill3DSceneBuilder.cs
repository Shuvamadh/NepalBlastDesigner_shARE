using System.Numerics;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine.Drill3D;

/// <summary>
/// Builds the 3D drawing data from a calculated design. Collars sit on the face plane (z = 0), toes at the stored
/// BottomX / BottomY / BottomAdvance. Charge segments are laid out from the stored lengths: bottom charge from the toe,
/// then column charge, with stemming from the collar. The look-out is carried by toe versus collar.
/// </summary>
public static class Drill3DSceneBuilder
{
    private const int MaxLongitudinalLines = 16;

    public static Drill3DScene Build(BlastDesign design, bool includePreviousRound = true)
    {
        List<Drill3DSegment> segments = [];
        List<Drill3DCollar> collars = [];
        IReadOnlyList<BlastHole> holes = design.Pattern.Holes;
        double toeDepth = 0;
        double maxCharge = 0;
        int maxDelay = 0;

        for (int i = 0; i < holes.Count; i++)
        {
            BlastHole h = holes[i];
            Vector3 collar = new((float)h.X, (float)h.Y, 0f);
            Vector3 toe = new((float)h.BottomX, (float)h.BottomY, (float)h.BottomAdvance);
            toeDepth = Math.Max(toeDepth, h.BottomAdvance);
            maxCharge = Math.Max(maxCharge, h.ChargeKg);
            maxDelay = Math.Max(maxDelay, h.DelayNumber);
            collars.Add(new Drill3DCollar(i, h.HoleId, h.Group, h.IsEmpty, h.DelayNumber, h.ChargeKg, collar, toe));

            segments.Add(Seg(Drill3DSegmentKind.HoleAxis, h, i, collar, toe));
            if (h.IsEmpty || h.Length <= 1e-9) continue;

            // Pieces are laid along the stored hole length, clamped so they can never exceed the hole.
            double bottom = Math.Clamp(h.BottomChargeLength, 0, h.Length);
            double column = Math.Clamp(h.ColumnChargeLength, 0, h.Length - bottom);
            double stem = Math.Clamp(h.StemLength, 0, h.Length - bottom - column);
            Vector3 At(double metresFromCollar) => Vector3.Lerp(collar, toe, (float)(metresFromCollar / h.Length));
            if (bottom > 1e-9) segments.Add(Seg(Drill3DSegmentKind.BottomCharge, h, i, At(h.Length - bottom), toe));
            if (column > 1e-9) segments.Add(Seg(Drill3DSegmentKind.ColumnCharge, h, i, At(h.Length - bottom - column), At(h.Length - bottom)));
            if (stem > 1e-9) segments.Add(Seg(Drill3DSegmentKind.Stemming, h, i, collar, At(stem)));
        }

        // Tunnel shell from the sampled section boundary (the same frame as the hole X, Y).
        IReadOnlyList<ProfilePoint> boundary = TunnelSectionCatalog.Build(design.Input).SampledBoundary;
        float zFace = 0f;
        float zToe = (float)toeDepth;
        AddRing(segments, boundary, zFace, Drill3DSegmentKind.ShellRing);
        AddRing(segments, boundary, zToe, Drill3DSegmentKind.ShellRing);
        AddLongitudinal(segments, boundary, zFace, zToe, Drill3DSegmentKind.ShellLine, MaxLongitudinalLines);
        if (includePreviousRound && design.Input.Advance > 1e-9)
        {
            float zPrev = -(float)design.Input.Advance;
            AddRing(segments, boundary, zPrev, Drill3DSegmentKind.PreviousRing);
            AddLongitudinal(segments, boundary, zPrev, zFace, Drill3DSegmentKind.PreviousRing, 8);
        }

        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Drill3DSegment s in segments)
        {
            min = Vector3.Min(min, Vector3.Min(s.A, s.B));
            max = Vector3.Max(max, Vector3.Max(s.A, s.B));
        }
        if (segments.Count == 0) { min = Vector3.Zero; max = Vector3.One; }

        return new Drill3DScene
        {
            Segments = segments,
            Collars = collars,
            ToeDepth = toeDepth,
            MaxChargeKg = maxCharge,
            MaxDelayNumber = maxDelay,
            BoundsMin = min,
            BoundsMax = max
        };
    }

    private static Drill3DSegment Seg(Drill3DSegmentKind kind, BlastHole h, int index, Vector3 a, Vector3 b) =>
        new(kind, h.Group, index, h.DelayNumber, h.DelayTimeMs, h.ChargeKg, a, b);

    private static void AddRing(List<Drill3DSegment> list, IReadOnlyList<ProfilePoint> boundary, float z, Drill3DSegmentKind kind)
    {
        for (int i = 0; i < boundary.Count; i++)
        {
            ProfilePoint p = boundary[i], q = boundary[(i + 1) % boundary.Count];
            if (Math.Abs(p.X - q.X) < 1e-12 && Math.Abs(p.Y - q.Y) < 1e-12) continue;
            list.Add(new Drill3DSegment(kind, HoleGroupType.Contour, -1, 0, 0, 0, new Vector3((float)p.X, (float)p.Y, z), new Vector3((float)q.X, (float)q.Y, z)));
        }
    }

    private static void AddLongitudinal(List<Drill3DSegment> list, IReadOnlyList<ProfilePoint> boundary, float z0, float z1, Drill3DSegmentKind kind, int maxLines)
    {
        if (boundary.Count == 0 || z1 - z0 < 1e-6f) return;
        int count = Math.Min(maxLines, boundary.Count);
        for (int k = 0; k < count; k++)
        {
            ProfilePoint p = boundary[(int)((long)k * boundary.Count / count)];
            list.Add(new Drill3DSegment(kind, HoleGroupType.Contour, -1, 0, 0, 0,
                new Vector3((float)p.X, (float)p.Y, z0), new Vector3((float)p.X, (float)p.Y, z1)));
        }
    }
}
