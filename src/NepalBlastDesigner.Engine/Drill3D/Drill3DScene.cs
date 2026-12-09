using System.Numerics;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine.Drill3D;

/// <summary>What a 3D line segment stands for. The view picks colour and weight from this.</summary>
public enum Drill3DSegmentKind
{
    HoleAxis,
    BottomCharge,
    ColumnCharge,
    Stemming,
    ShellRing,
    ShellLine,
    PreviousRing
}

/// <summary>One line in the scene. Coordinates are local face coordinates in metres: X right, Y up, Z along the advance (into the rock).</summary>
public readonly record struct Drill3DSegment(
    Drill3DSegmentKind Kind,
    HoleGroupType Group,
    int HoleIndex,
    int DelayNumber,
    double DelayTimeMs,
    double ChargeKg,
    Vector3 A,
    Vector3 B)
{
    public bool IsHoleSegment => Kind <= Drill3DSegmentKind.Stemming;
    public float Length => Vector3.Distance(A, B);
}

/// <summary>A hole collar on the face plane (z = 0), for the dots and the legend.</summary>
public readonly record struct Drill3DCollar(int HoleIndex, string HoleId, HoleGroupType Group, bool IsEmpty, int DelayNumber, double ChargeKg, Vector3 Position, Vector3 Toe);

/// <summary>Plain drawing data for the 3D view. Built from stored hole fields only; nothing is recomputed.</summary>
public sealed class Drill3DScene
{
    public IReadOnlyList<Drill3DSegment> Segments { get; init; } = [];
    public IReadOnlyList<Drill3DCollar> Collars { get; init; } = [];
    /// <summary>Depth of the toe plane (largest stored BottomAdvance), metres.</summary>
    public double ToeDepth { get; init; }
    public double MaxChargeKg { get; init; }
    public int MaxDelayNumber { get; init; }
    public Vector3 BoundsMin { get; init; }
    public Vector3 BoundsMax { get; init; }

    public IEnumerable<Vector3> BoundsCorners()
    {
        for (int i = 0; i < 8; i++)
            yield return new Vector3((i & 1) == 0 ? BoundsMin.X : BoundsMax.X, (i & 2) == 0 ? BoundsMin.Y : BoundsMax.Y, (i & 4) == 0 ? BoundsMin.Z : BoundsMax.Z);
    }
}
