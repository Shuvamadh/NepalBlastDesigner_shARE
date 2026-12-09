using NepalBlastDesigner.Core;

// VAL-7: shared DesignInput builders and the assertion helper for test files outside Program.cs.
// Program.cs keeps its tests as top-level local functions, which other files cannot call, so every
// new test file used to bring its own builder (ten copies by 2026-11-30). New test files use these.
// The values are the same as Program.cs CompactInput / OutcomeInput / ShapeInput; change them in
// one place only, and never to make a test pass.
internal static class TestInputs
{
    /// <summary>3.8 x 3.8 m inverted D, 45 mm holes, 2 x 102 mm relief, 32 mm cartridges, 3.0 m round.</summary>
    public static DesignInput Compact(CutMethod cutMethod) => new()
    {
        ProjectName = "Engine Guard",
        TunnelName = "Compact Inverted D",
        Chainage = "CH 0+000",
        GeometryType = GeometryType.DShapeTunnel,
        Width = 3.8,
        Height = 3.8,
        Advance = 3.0,
        HoleDiameter = 45,
        EmptyHoleDiameter = 102,
        EmptyHoleCount = 2,
        ExplosiveSnapshot = new ExplosiveProduct
        {
            Density = 1150,
            CartridgeDiameter = 32,
            RWS = 80,
            VOD = 4500
        },
        SprClass = SprBlastability.Medium,
        CutMethod = cutMethod,
        BlastDesignMethod = BlastDesignMethod.NTNU,
        LookoutAngle = 3,
        MaxChargePerDelay = 20,
        RockType = RockType.Gneiss,
        UCS = 80
    };

    /// <summary>General case: any shape and size, Q 4 / RMR 55 / UCS 80 gneiss, max depth 4.5 m.</summary>
    public static DesignInput Outcome(CutMethod cutMethod, BlastDesignMethod method, GeometryType geometry, double width, double height, double advance) => new()
    {
        ProjectName = "Engine Guard",
        TunnelName = "Predicted Outcome",
        Chainage = "CH 0+000",
        GeometryType = geometry,
        Width = width,
        Height = height,
        ArchRadius = geometry == GeometryType.DShapeTunnel ? Math.Max(width, height) : width / 2.0,
        SidewallHeight = Math.Max(0.5, height - width / 2.0),
        Advance = advance,
        HoleDiameter = 45,
        EmptyHoleDiameter = 102,
        EmptyHoleCount = 2,
        ExplosiveSnapshot = new ExplosiveProduct
        {
            Density = 1150,
            CartridgeDiameter = 32,
            RWS = 80,
            VOD = 4500
        },
        SprClass = SprBlastability.Medium,
        CutMethod = cutMethod,
        BlastDesignMethod = method,
        DrillingEquipment = cutMethod == CutMethod.Wedge ? DrillingEquipment.Jackhammer : DrillingEquipment.BoomJumbo,
        LookoutAngle = 3,
        MaxPracticalDepth = 4.5,
        MaxChargePerDelay = 20,
        RockType = RockType.Gneiss,
        QValue = 4,
        RMR = 55,
        UCS = 80
    };

    /// <summary>Outcome() with the method matched to the cut and the extra radii each shape needs.</summary>
    public static DesignInput Shape(GeometryType geometry, double width, double height, double advance, CutMethod cutMethod)
    {
        DesignInput input = Outcome(cutMethod, cutMethod == CutMethod.Wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU,
            geometry, width, height, advance);
        if (geometry == GeometryType.CurvedHorseshoeTunnel)
        {
            input.ArchRadius = width * 0.45;
            input.SidewallRadius = width * 0.80;
            input.InvertDish = 0.35;
            input.FlatInvert = false;
        }
        else if (geometry == GeometryType.CircularHorseshoeTunnel)
        {
            input.ArchRadius = width / 2.0;
            input.SidewallHeight = Math.Max(1.0, height - width / 2.0);
            input.InvertDish = 0.25;
            input.FlatInvert = false;
        }
        else if (geometry == GeometryType.CircularTunnel)
        {
            input.ArchRadius = Math.Min(width, height) / 2.0;
            input.SidewallHeight = 0;
            input.InvertDish = 0;
            input.FlatInvert = false;
        }

        return input;
    }

    /// <summary>The three faces of the VAL-6 stress family (about 15, 35 and 59 m2 horseshoes).</summary>
    public static readonly (double Width, double Height)[] StressFaces = [(4.3, 4.0), (6.4, 6.15), (8.6, 7.76)];
}

internal static class Check
{
    /// <summary>Same contract as Program.cs Assert: a failed check throws and the runner reports FAIL.</summary>
    public static void That(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>Runs <paramref name="action"/> and fails the test with the exception text if it throws.</summary>
    public static void DoesNotThrow(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"{what} threw {ex.GetType().Name}: {ex.Message}", ex);
        }
    }
}
