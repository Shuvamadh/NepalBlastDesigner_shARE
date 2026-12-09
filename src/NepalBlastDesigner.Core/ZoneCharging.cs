namespace NepalBlastDesigner.Core;

/// <summary>ENG-23: blast zones that can carry their own explosive product. "Row nearest contour" is
/// the Auxiliary row whose Remarks contain "second contour"; Stoping includes the auxiliary easers.</summary>
public enum ChargeZone { Cut, Stoping, RowNearestContour, Contour, Lifter }

/// <summary>One per-zone product assignment. Products are full snapshots (like
/// <see cref="DesignInput.ExplosiveSnapshot"/>) so a project file stays self-contained. A null
/// <see cref="Product"/> means "use the main explosive"; a null <see cref="BottomProduct"/> means "no
/// separate bottom-charge product".</summary>
public sealed class ZoneCharging
{
    public ChargeZone Zone { get; set; }
    public ExplosiveProduct? Product { get; set; }
    public ExplosiveProduct? BottomProduct { get; set; }
}

public static class ZoneChargingPlanExtensions
{
    private static ZoneCharging? Entry(DesignInput input, ChargeZone zone) =>
        input.ZoneChargingPlan?.FirstOrDefault(z => z.Zone == zone);

    /// <summary>The product loaded in <paramref name="zone"/>: the plan entry, else the main explosive.</summary>
    public static ExplosiveProduct ProductFor(this DesignInput input, ChargeZone zone) =>
        Entry(input, zone)?.Product ?? input.ExplosiveSnapshot;

    /// <summary>The separate bottom-charge product of <paramref name="zone"/>, or null when none is set.</summary>
    public static ExplosiveProduct? BottomProductFor(this DesignInput input, ChargeZone zone) =>
        Entry(input, zone)?.BottomProduct;

    public static bool HasZonePlan(this DesignInput input) =>
        input.ZoneChargingPlan?.Any(z => z.Product != null || z.BottomProduct != null) == true;

    /// <summary>Distinct products in use, the main explosive first, then zone and bottom products in plan order.</summary>
    public static IEnumerable<ExplosiveProduct> ProductsInUse(this DesignInput input)
    {
        List<ExplosiveProduct> list = [input.ExplosiveSnapshot];
        if (input.ZoneChargingPlan != null)
        {
            foreach (ZoneCharging z in input.ZoneChargingPlan)
            {
                foreach (ExplosiveProduct? p in new[] { z.Product, z.BottomProduct })
                {
                    if (p != null && !list.Any(x => SameProduct(x, p))) list.Add(p);
                }
            }
        }
        return list;
    }

    private static bool SameProduct(ExplosiveProduct a, ExplosiveProduct b) =>
        ReferenceEquals(a, b) ||
        (a.Id == b.Id && a.Manufacturer == b.Manufacturer && a.ProductName == b.ProductName &&
         a.CartridgeDiameter.Equals(b.CartridgeDiameter) && a.Density.Equals(b.Density) && a.ExplosiveType == b.ExplosiveType);

    /// <summary>One-line listing of the product used in every zone ("Cut: X; Stoping: Y; ...") for
    /// reports and drawing notes. Callers print their existing single-product text when
    /// <see cref="HasZonePlan"/> is false.</summary>
    public static string ZoneProductSummary(this DesignInput input, Func<ExplosiveProduct, string>? name = null)
    {
        name ??= p => p.ProductName;
        return string.Join("; ", Enum.GetValues<ChargeZone>().Select(z =>
        {
            string text = name(input.ProductFor(z));
            ExplosiveProduct? bottom = input.BottomProductFor(z);
            if (bottom != null) text += " (bottom: " + name(bottom) + ")";
            return z switch
            {
                ChargeZone.RowNearestContour => "Row nearest contour: ",
                _ => z + ": "
            } + text;
        }));
    }

    public static ChargeZone ZoneOf(BlastHole hole) => hole.Group switch
    {
        HoleGroupType.Cut => ChargeZone.Cut,
        HoleGroupType.Lifter => ChargeZone.Lifter,
        HoleGroupType.Contour => ChargeZone.Contour,
        HoleGroupType.Auxiliary when hole.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase) => ChargeZone.RowNearestContour,
        _ => ChargeZone.Stoping
    };
}
