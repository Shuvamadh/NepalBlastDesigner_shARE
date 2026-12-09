namespace NepalBlastDesigner.Core;

/// <summary>
/// Explosive products whose values are transcribed from the manufacturer's published technical data
/// sheet (EXPLOSIVE_DATABASE_STANDARD.md: "actual product parameters only from current official
/// datasheets"). DAT-5: the rows are data, not code; they are the DatasheetVerified rows of
/// <c>Library/explosive_products.csv</c>. Values a datasheet does not publish stay 0 and are named in
/// Notes; they are never estimated. Generic "Template" products cover products not listed there.
/// </summary>
public static class ExplosiveCatalog
{
    /// <summary>Datasheet products, numbered from <paramref name="firstId"/>.</summary>
    public static List<ExplosiveProduct> DatasheetProducts(int firstId)
    {
        List<ExplosiveProduct> products = [.. LibraryData.ExplosiveProducts().Where(p => p.VerificationStatus == VerificationStatus.DatasheetVerified)];
        for (int i = 0; i < products.Count; i++) products[i].Id = firstId + i;
        return products;
    }
}
