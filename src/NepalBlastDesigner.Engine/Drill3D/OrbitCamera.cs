using System.Numerics;

namespace NepalBlastDesigner.Engine.Drill3D;

/// <summary>A projected point: screen position in pixels and the distance along the view direction (metres).</summary>
public readonly record struct ProjectedPoint(float X, float Y, float Depth, bool InFront);

/// <summary>
/// Orbit camera for the 3D drillhole view, plain System.Numerics (no UI types). World frame: X right, Y up, Z into the rock.
/// Yaw 0 / pitch 0 looks along +Z at the face, so the Face preset reproduces the 2D face layout.
/// </summary>
public sealed class OrbitCamera
{
    public const float MaxPitchDegrees = 89f;
    public float YawDegrees { get; set; }
    public float PitchDegrees { get; set; }
    public float Distance { get; set; } = 20f;
    public Vector3 Target { get; set; }
    public float FovDegrees { get; set; } = 32f;

    public Vector3 Eye
    {
        get
        {
            float y = DegToRad(YawDegrees), p = DegToRad(Math.Clamp(PitchDegrees, -MaxPitchDegrees, MaxPitchDegrees));
            Vector3 dir = new(MathF.Sin(y) * MathF.Cos(p), MathF.Sin(p), -MathF.Cos(y) * MathF.Cos(p));
            return Target + dir * Distance;
        }
    }

    /// <summary>Orthonormal camera basis: Forward (view direction), Right, Up.</summary>
    public (Vector3 Forward, Vector3 Right, Vector3 Up) Basis()
    {
        Vector3 f = Vector3.Normalize(Target - Eye);
        Vector3 r = Vector3.Cross(Vector3.UnitY, f);
        if (r.LengthSquared() < 1e-12f) r = Vector3.UnitX;
        r = Vector3.Normalize(r);
        Vector3 u = Vector3.Cross(f, r);
        return (f, r, u);
    }

    /// <summary>World-to-view matrix (columns = right, up, forward) for callers that want one.</summary>
    public Matrix4x4 ViewMatrix
    {
        get
        {
            (Vector3 f, Vector3 r, Vector3 u) = Basis();
            Vector3 e = Eye;
            return new Matrix4x4(
                r.X, u.X, f.X, 0,
                r.Y, u.Y, f.Y, 0,
                r.Z, u.Z, f.Z, 0,
                -Vector3.Dot(r, e), -Vector3.Dot(u, e), -Vector3.Dot(f, e), 1);
        }
    }

    /// <summary>Pixels per metre at the target depth for a viewport of the given height.</summary>
    public float PixelsPerMetre(float viewportHeight) => viewportHeight * 0.5f / MathF.Tan(DegToRad(FovDegrees) * 0.5f) / Distance;

    public ProjectedPoint Project(Vector3 world, float viewportWidth, float viewportHeight)
    {
        (Vector3 f, Vector3 r, Vector3 u) = Basis();
        Vector3 v = world - Eye;
        float depth = Vector3.Dot(v, f);
        float focal = viewportHeight * 0.5f / MathF.Tan(DegToRad(FovDegrees) * 0.5f);
        float k = focal / Math.Max(depth, 0.01f);
        return new ProjectedPoint(viewportWidth * 0.5f + Vector3.Dot(v, r) * k, viewportHeight * 0.5f - Vector3.Dot(v, u) * k, depth, depth > 0.05f);
    }

    public void Orbit(float dxPixels, float dyPixels)
    {
        YawDegrees += dxPixels * 0.4f;
        PitchDegrees = Math.Clamp(PitchDegrees + dyPixels * 0.4f, -MaxPitchDegrees, MaxPitchDegrees);
    }

    public void Pan(float dxPixels, float dyPixels, float viewportHeight)
    {
        (_, Vector3 r, Vector3 u) = Basis();
        float m = 1f / PixelsPerMetre(viewportHeight);
        Target += (-dxPixels * r + dyPixels * u) * m;
    }

    /// <summary>Scales the distance by <paramref name="factor"/> (below 1 zooms in) and keeps the world point under the cursor fixed.</summary>
    public void ZoomAt(float factor, float cursorX, float cursorY, float viewportWidth, float viewportHeight)
    {
        (_, Vector3 r, Vector3 u) = Basis();
        float before = 1f / PixelsPerMetre(viewportHeight);
        float dx = cursorX - viewportWidth * 0.5f, dy = cursorY - viewportHeight * 0.5f;
        Distance = Math.Clamp(Distance * factor, 0.5f, 500f);
        float after = 1f / PixelsPerMetre(viewportHeight);
        Target += (-dx * r + dy * u) * (after - before);
    }

    public void SetPreset(string name)
    {
        switch (name.ToLowerInvariant())
        {
            case "face": YawDegrees = 0; PitchDegrees = 0; break;
            case "side": YawDegrees = 90; PitchDegrees = 0; break;
            case "top": YawDegrees = 0; PitchDegrees = MaxPitchDegrees; break;
            default: YawDegrees = -38; PitchDegrees = 24; break; // Iso
        }
    }

    /// <summary>Centres on the points and picks a distance so they fill the viewport within the margin.</summary>
    public void Fit(IEnumerable<Vector3> points, float viewportWidth, float viewportHeight, float margin = 0.08f)
    {
        Vector3[] pts = points.ToArray();
        if (pts.Length == 0) return;
        Vector3 min = pts[0], max = pts[0];
        foreach (Vector3 p in pts) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        Target = (min + max) * 0.5f;
        float radius = Math.Max(0.5f, (max - min).Length() * 0.5f);
        Distance = radius / MathF.Sin(DegToRad(FovDegrees) * 0.5f);
        for (int iter = 0; iter < 10; iter++)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vector3 p in pts)
            {
                ProjectedPoint q = Project(p, viewportWidth, viewportHeight);
                x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y);
            }
            float fill = Math.Max((x1 - x0) / (viewportWidth * (1 - 2 * margin)), (y1 - y0) / (viewportHeight * (1 - 2 * margin)));
            if (fill > 1e-6f) Distance = Math.Clamp(Distance * fill, 0.5f, 500f);
            // Re-centre: shift the target so the projected box centre lands on the viewport centre.
            float cx = (x0 + x1) * 0.5f - viewportWidth * 0.5f, cy = (y0 + y1) * 0.5f - viewportHeight * 0.5f;
            Pan(-cx, -cy, viewportHeight);
        }
    }

    private static float DegToRad(float d) => d * MathF.PI / 180f;
}
