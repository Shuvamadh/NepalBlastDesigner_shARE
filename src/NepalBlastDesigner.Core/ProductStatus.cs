namespace NepalBlastDesigner.Core;

/// <summary>
/// DAT-9: the status rules of docs/BETA_PLAN_2026-12-04.md sec. 7.2, in one place.
/// Datasheet verified or supplier confirmed: no warning. User defined or template: a warning naming the product.
/// Retired: the design does not calculate. A template product, or a retired one, blocks approval.
/// </summary>
public static class ProductStatus
{
    /// <summary>Wording of EXPLOSIVE_DATABASE_STANDARD.md, shown beside every product on screen and on the sheet.</summary>
    public static string Label(VerificationStatus status) => status switch
    {
        VerificationStatus.DatasheetVerified => "Datasheet verified",
        VerificationStatus.SupplierConfirmed => "Supplier confirmed",
        VerificationStatus.UserDefined => "User defined",
        VerificationStatus.TemplateUnverified => "Template - verify before use",
        VerificationStatus.Retired => "Retired / not for use",
        _ => status.ToString()
    };

    /// <summary>Short form for narrow table cells.</summary>
    public static string ShortLabel(VerificationStatus status) => status switch
    {
        VerificationStatus.DatasheetVerified => "datasheet verified",
        VerificationStatus.SupplierConfirmed => "supplier confirmed",
        VerificationStatus.UserDefined => "user defined",
        VerificationStatus.TemplateUnverified => "TEMPLATE",
        VerificationStatus.Retired => "RETIRED",
        _ => status.ToString()
    };

    /// <summary>"Maker - Product [status]" for pickers, grids and the library list.</summary>
    public static string WithStatus(ExplosiveProduct product) => $"{product} [{Label(product.VerificationStatus)}]";

    /// <summary>"Product (status)" for sheets and reports. The maker is left out where space is short.</summary>
    public static string NameWithStatus(ExplosiveProduct product) =>
        $"{(string.IsNullOrWhiteSpace(product.ProductName) ? product.ExplosiveType.ToString() : product.ProductName)} ({Label(product.VerificationStatus)})";

    /// <summary>"Product [short status]" for a narrow cell of the charging table.</summary>
    public static string NameWithShortStatus(ExplosiveProduct product) =>
        $"{(string.IsNullOrWhiteSpace(product.ProductName) ? product.ExplosiveType.ToString() : product.ProductName)} [{ShortLabel(product.VerificationStatus)}]";

    /// <summary>True for user defined and template products: a warning that names the product.</summary>
    public static bool NeedsWarning(VerificationStatus status) => status is VerificationStatus.UserDefined or VerificationStatus.TemplateUnverified;

    /// <summary>True for a template or retired product: the design cannot be approved.</summary>
    public static bool BlocksApproval(VerificationStatus status) => status is VerificationStatus.TemplateUnverified or VerificationStatus.Retired;

    /// <summary>Products that make the design stop: the retired ones among those in use.</summary>
    public static IEnumerable<ExplosiveProduct> Retired(DesignInput input) =>
        input.ProductsInUse().Where(p => p.VerificationStatus == VerificationStatus.Retired);

    /// <summary>Every distinct product of the design with its status, for a sheet note: "A (Datasheet verified); B (User defined)".</summary>
    public static string Summary(DesignInput input) => string.Join("; ", input.ProductsInUse().Select(NameWithStatus));
}
