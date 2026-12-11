namespace NepalBlastDesigner.Simulation;

/// <summary>One piece of the solver timeline: design interval [DesignStartMs, DesignEndMs] maps 1:1 onto solver time from SolverStartMs.</summary>
public sealed record TimelineSegment(double DesignStartMs, double DesignEndMs, double SolverStartMs)
{
    public double LengthMs => DesignEndMs - DesignStartMs;
    public double SolverEndMs => SolverStartMs + LengthMs;
}

/// <summary>
/// Piecewise-linear map between design time (delay times) and solver time ("quiet-time compression").
/// Each distinct charged delay gets a window of <c>windowAfterDelayMs</c> (or the gap to the next delay when
/// shorter); the quiet time beyond the window is not simulated. Inside a window solver time advances at the same
/// rate as design time, so frame times inside a window are exact. Pure and deterministic.
/// Engineering approximation: stress waves leave through the non-reflecting boundary within the window; rock
/// movement and gas flow between delays are not modelled.
/// </summary>
public sealed class SolverTimeline
{
    private const double Eps = 1e-9;
    /// <summary>Tolerance for frame times read back from single-precision solver output (1 microsecond).</summary>
    private const double FrameTolMs = 1e-3;

    public IReadOnlyList<TimelineSegment> Segments { get; }
    /// <summary>End of the simulated design time, ms.</summary>
    public double DesignEndMs { get; }
    /// <summary>Total simulated (solver) time, ms.</summary>
    public double SolverEndMs => Segments.Count == 0 ? 0 : Segments[^1].SolverEndMs;
    /// <summary>Design time at which the solver clock starts, ms (the old TimeOffsetMs).</summary>
    public double OffsetMs => Segments.Count == 0 ? 0 : Segments[0].DesignStartMs;
    /// <summary>Design time not simulated: design end minus solver end (idle before the first segment included).</summary>
    public double SkippedMs => Math.Max(0, DesignEndMs - SolverEndMs);
    /// <summary>Window length requested after each delay, ms (0 when not compressing).</summary>
    public double WindowMs { get; }
    public bool Compressed { get; }

    private SolverTimeline(IReadOnlyList<TimelineSegment> segments, double designEndMs, double windowMs, bool compressed)
    {
        Segments = segments;
        DesignEndMs = designEndMs;
        WindowMs = windowMs;
        Compressed = compressed;
    }

    /// <summary>
    /// Build the timeline. <paramref name="skipIdleBeforeFirst"/> starts the solver clock at the first charged delay
    /// (otherwise the idle time from 0 to the first delay is simulated). Delays at or after <paramref name="endMs"/> are ignored.
    /// With <paramref name="compress"/> false the timeline is one segment (the legacy behaviour).
    /// </summary>
    public static SolverTimeline Build(IEnumerable<double> chargedDelaysMs, double endMs, double windowAfterDelayMs, bool compress, bool skipIdleBeforeFirst)
    {
        double[] delays = chargedDelaysMs.Where(d => d < endMs - Eps).Select(d => Math.Max(0, d)).Distinct().OrderBy(d => d).ToArray();
        double first = delays.Length > 0 ? delays[0] : 0;
        double start = skipIdleBeforeFirst && delays.Length > 0 ? first : 0;
        double window = Math.Max(0, windowAfterDelayMs);
        List<TimelineSegment> segs = [];
        if (!compress || delays.Length == 0 || window <= 0)
        {
            if (endMs - start > Eps) segs.Add(new TimelineSegment(start, endMs, 0));
            return new SolverTimeline(segs, endMs, compress ? window : 0, false);
        }
        double solver = 0;
        void Add(double a, double b)
        {
            if (b - a <= Eps) return;
            // merge with the previous segment when contiguous in design time
            if (segs.Count > 0 && Math.Abs(segs[^1].DesignEndMs - a) < Eps)
                segs[^1] = segs[^1] with { DesignEndMs = b };
            else
                segs.Add(new TimelineSegment(a, b, solver));
            solver += b - a;
        }
        if (!skipIdleBeforeFirst) Add(0, first);
        for (int i = 0; i < delays.Length; i++)
        {
            double next = i + 1 < delays.Length ? delays[i + 1] : endMs;
            Add(delays[i], Math.Min(delays[i] + window, next));
        }
        return new SolverTimeline(segs, endMs, window, true);
    }

    /// <summary>Solver time for a design time. Times in a skipped interval map to the end of the preceding window.</summary>
    public double ToSolverMs(double designMs)
    {
        if (Segments.Count == 0) return 0;
        if (designMs <= Segments[0].DesignStartMs) return 0;
        double s = 0;
        foreach (TimelineSegment seg in Segments)
        {
            if (designMs < seg.DesignStartMs) return s;                    // inside the skipped gap before this segment
            if (designMs <= seg.DesignEndMs) return seg.SolverStartMs + (designMs - seg.DesignStartMs);
            s = seg.SolverEndMs;
        }
        return s;
    }

    /// <summary>
    /// Design time for a solver time (exact inside windows). A time on a window boundary belongs to the window that
    /// ends there, so the last frame of a window reports the window's end.
    /// </summary>
    public double ToDesignMs(double solverMs)
    {
        if (Segments.Count == 0) return solverMs;
        if (solverMs <= 0) return Segments[0].DesignStartMs;
        foreach (TimelineSegment seg in Segments)
            if (solverMs <= seg.SolverEndMs + FrameTolMs)
                return Math.Min(seg.DesignEndMs, seg.DesignStartMs + Math.Max(0, solverMs - seg.SolverStartMs));
        TimelineSegment last = Segments[^1];
        return last.DesignEndMs + (solverMs - last.SolverEndMs);
    }

    /// <summary>True when the design time lies inside a simulated window.</summary>
    public bool IsSimulated(double designMs) =>
        Segments.Any(s => designMs >= s.DesignStartMs - Eps && designMs <= s.DesignEndMs + Eps);
}
