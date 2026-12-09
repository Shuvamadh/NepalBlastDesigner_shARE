using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.Export;

public sealed record BlastParameterRow(
    int Order,
    string Name,
    string Delay,
    double AverageLengthM,
    int HoleCount,
    string Explosive,
    string Cartridge,
    double AverageCartridges,
    double AverageChargeKg,
    double TotalChargeKg,
    string Remarks,
    string DetonatorNo,
    string DelayMsLabel,
    double DrilledM,
    double TotalCartridges);

public static class EngineeringBlastParameterSchedule
{
    public static IReadOnlyList<BlastParameterRow> Build(BlastDesign design)
    {
        List<(int Order, string Name, List<BlastHole> Holes, string Remarks)> zones = [];
        List<BlastHole> all = design.Pattern.Holes;

        List<BlastHole> relief = all.Where(h => h.Group == HoleGroupType.Empty).ToList();
        if (relief.Count > 0)
            zones.Add((0, "Relief / empty holes", relief, "Uncharged relief opening"));

        Dictionary<int, CutStageSummary> cutStages = DesignEngine.SummarizeCutStages(design)
            .Where(s => s.DelayNumber > 0)
            .GroupBy(s => s.DelayNumber)
            .ToDictionary(g => g.Key, g => g.First());
        foreach (IGrouping<int, BlastHole> stage in all
                     .Where(h => h.Group == HoleGroupType.Cut)
                     .GroupBy(h => h.DelayNumber)
                     .OrderBy(g => g.Key))
        {
            string delay = stage.Key > 0 ? $"D{stage.Key}" : "Cut";
            CutStageSummary? summary = cutStages.GetValueOrDefault(stage.Key);
            zones.Add((10 + stage.Key, summary?.StageName ?? $"Cut stage {delay}", stage.ToList(), summary?.Notes ?? "Staged cut opening"));
        }

        AddZone(zones, 30, "Auxiliary / easer holes", all.Where(h => h.Group == HoleGroupType.Auxiliary), "Transition from cut to production field");
        AddZone(zones, 40, "Stoping / production holes", all.Where(h => h.Group == HoleGroupType.Stoping), "Main production breakage");
        AddZone(zones, 50, "Wall contour holes", all.Where(h => h.Group == HoleGroupType.Contour && !IsCrown(h)), "Controlled wall perimeter");
        AddZone(zones, 60, "Roof contour holes", all.Where(h => h.Group == HoleGroupType.Contour && IsCrown(h)), "Smooth-blast crown perimeter");
        AddZone(zones, 70, "Floor / lifter holes", all.Where(h => h.Group == HoleGroupType.Lifter), "Invert and floor breakage");

        // ENG-23: each zone row prints its own product (the main explosive when no plan entry exists).
        return zones
            .OrderBy(z => z.Order)
            .Select(z =>
            {
                BlastHole? first = z.Holes.FirstOrDefault(h => !h.IsEmpty);
                ExplosiveProduct product = first == null
                    ? design.Input.ExplosiveSnapshot
                    : design.Input.ProductFor(ZoneChargingPlanExtensions.ZoneOf(first));
                string explosive = ProductStatus.NameWithStatus(product);
                string cartridge = product.CartridgeDiameter > 0
                    ? $"{product.CartridgeDiameter.ToString("F0", CultureInfo.InvariantCulture)} x {product.CartridgeLength.ToString("F0", CultureInfo.InvariantCulture)}"
                    : "Bulk";
                double cartridgeMass = product.CartridgeMass > 0
                    ? product.CartridgeMass
                    : product.Density * Math.PI * Math.Pow(product.CartridgeDiameter / 2000.0, 2) * product.CartridgeLength / 1000.0;
                return BuildRow(z.Order, z.Name, z.Holes, z.Remarks, explosive, cartridge, cartridgeMass);
            })
            .ToList();
    }

    private static void AddZone(
        List<(int Order, string Name, List<BlastHole> Holes, string Remarks)> zones,
        int order,
        string name,
        IEnumerable<BlastHole> holes,
        string remarks)
    {
        List<BlastHole> list = holes.ToList();
        if (list.Count > 0) zones.Add((order, name, list, remarks));
    }

    private static BlastParameterRow BuildRow(
        int order,
        string name,
        List<BlastHole> holes,
        string remarks,
        string explosive,
        string cartridge,
        double cartridgeMass)
    {
        bool uncharged = holes.All(h => h.IsEmpty || h.ChargeKg <= 0);
        string delay = uncharged
            ? "Relief"
            : string.Join(", ", holes
                .Where(h => !h.IsEmpty)
                .OrderBy(h => h.DelayTimeMs)
                .Select(DelayReviewCsvExporter.FormatDetonatorLabel)
                .Where(label => !string.IsNullOrWhiteSpace(label))
                .Distinct());
        string delayMsLabel = uncharged
            ? "-"
            : string.Join(", ", holes
                .Where(h => !h.IsEmpty)
                .Select(h => h.DelayTimeMs)
                .Where(ms => ms > 0)
                .Select(ms => Math.Round(ms).ToString("F0", CultureInfo.InvariantCulture))
                .Distinct()
                .OrderBy(ms => double.Parse(ms, CultureInfo.InvariantCulture)));
        double averageCartridges = holes.Average(h =>
        {
            double assigned = h.BottomCartridgeCount + h.ColumnCartridgeCount;
            return assigned > 0 ? assigned : cartridgeMass > 0 ? h.ChargeKg / cartridgeMass : 0;
        });
        double totalCartridges = holes.Sum(h =>
        {
            double assigned = h.BottomCartridgeCount + h.ColumnCartridgeCount;
            return assigned > 0 ? assigned : cartridgeMass > 0 ? h.ChargeKg / cartridgeMass : 0;
        });

        return new BlastParameterRow(
            order,
            name,
            string.IsNullOrWhiteSpace(delay) ? "-" : delay,
            holes.Average(h => h.Length),
            holes.Count,
            uncharged ? "-" : explosive,
            uncharged ? "-" : cartridge,
            uncharged ? 0 : averageCartridges,
            holes.Average(h => h.ChargeKg),
            holes.Sum(h => h.ChargeKg),
            remarks,
            string.IsNullOrWhiteSpace(delay) ? "-" : delay,
            string.IsNullOrWhiteSpace(delayMsLabel) ? "-" : delayMsLabel,
            holes.Sum(h => h.Length),
            uncharged ? 0 : totalCartridges);
    }

    private static bool IsCrown(BlastHole hole) =>
        hole.Remarks.Contains("crown", StringComparison.OrdinalIgnoreCase) ||
        hole.Remarks.Contains("roof", StringComparison.OrdinalIgnoreCase);
}
