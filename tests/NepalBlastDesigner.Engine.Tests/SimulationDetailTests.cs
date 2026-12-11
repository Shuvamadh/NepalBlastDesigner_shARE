using System.Text.Json;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Simulation;

// The Simulation detail design input: mesh-size mapping, persistence and "changes no engineering output".
internal static class SimulationDetailTests
{
    public static void MappingValues()
    {
        (SimulationDetail d, double near, double far)[] expected =
            [(SimulationDetail.Coarse, 0.03, 0.25), (SimulationDetail.Normal, 0.02, 0.15), (SimulationDetail.Fine, 0.01, 0.10)];
        foreach ((SimulationDetail d, double near, double far) in expected)
        {
            SimulationSettings s = SimulationSettings.FromDesign(new DesignInput { SimulationDetail = d });
            Check.That(s.Detail == d && s.MeshSizeNearHoleM == near && s.MeshSizeFarM == far, $"{d}: {s.MeshSizeNearHoleM}/{s.MeshSizeFarM}");
            Check.That(s.OuterMarginM == new SimulationSettings().OuterMarginM, "everything else stays default");
        }
        Check.That(new DesignInput().SimulationDetail == SimulationDetail.Normal, "default is Normal");
    }

    public static void JsonRoundTripAndOldFile()
    {
        DesignInput input = new() { SimulationDetail = SimulationDetail.Fine };
        string json = JsonSerializer.Serialize(input, ProjectJson.Options);
        Check.That(json.Contains("\"SimulationDetail\":\"Fine\""), "written as a name");
        Check.That(JsonSerializer.Deserialize<DesignInput>(json, ProjectJson.Options)!.SimulationDetail == SimulationDetail.Fine, "round trip");
        Check.That(input.Clone().SimulationDetail == SimulationDetail.Fine, "clone keeps it");

        string old = System.Text.RegularExpressions.Regex.Replace(json, "\"SimulationDetail\":\"Fine\",?", "");
        Check.That(!old.Contains("SimulationDetail"), "test setup: field removed");
        Check.That(JsonSerializer.Deserialize<DesignInput>(old, ProjectJson.Options)!.SimulationDetail == SimulationDetail.Normal, "old file loads as Normal");
    }

    public static void ChangesNoEngineeringOutput()
    {
        DesignInput a = TestInputs.Compact(CutMethod.BurnParallel);
        DesignInput b = TestInputs.Compact(CutMethod.BurnParallel);
        b.SimulationDetail = SimulationDetail.Fine;
        BlastDesign da = DesignEngine.Calculate(a), db = DesignEngine.Calculate(b);
        Check.That(da.TotalHoles == db.TotalHoles && da.TotalExplosiveKg == db.TotalExplosiveKg && da.Pattern.Holes.Count == db.Pattern.Holes.Count, "design unchanged");
    }
}
