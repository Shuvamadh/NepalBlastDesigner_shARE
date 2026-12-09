using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;

namespace NepalBlastDesigner.UI;

/// <summary>
/// DAT-6: the user library shared by all projects (products and rock units the user entered, merged with the shipped
/// library), the project snapshot of the rows a design uses, and the note shown when a library row has changed since.
/// DAT-9: the status text shown beside every product.
/// </summary>
public sealed partial class MainForm
{
    /// <summary>Shipped plus user rows. A damaged user library is left as it is and the shipped rows are used.</summary>
    private static List<ExplosiveProduct> StartupProducts()
    {
        UserLibrary.PublishFromFile(); // ENG-21: imported detonator series are available to the pickers and the firing plan
        try { return UserLibrary.Load().MergedProducts(); }
        catch (InvalidDataException) { return SeedData.Explosives(); }
    }

    private static List<NepalRockUnit> StartupRockUnits()
    {
        try { return UserLibrary.Load().MergedRockUnits(); }
        catch (InvalidDataException) { return SeedData.NepalRockUnits(); }
    }

    /// <summary>Writes products to the user library so every later project sees them. Never overwrites a file it cannot read.</summary>
    private bool StoreInUserLibrary(IEnumerable<ExplosiveProduct> products, IEnumerable<NepalRockUnit>? rockUnits = null)
    {
        try
        {
            UserLibrary library = UserLibrary.Load();
            foreach (ExplosiveProduct p in products.Where(p => !string.IsNullOrWhiteSpace(p.ProductName))) library.Upsert(p, enteredBy: Environment.UserName);
            foreach (NepalRockUnit r in rockUnits ?? []) library.Upsert(r);
            library.Save();
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _statusText.Text = "Not saved to the user library: " + ex.Message;
            return false;
        }
    }

    /// <summary>Library rows for the pickers: the user library plus rows only this project has (older project files).</summary>
    private List<ExplosiveProduct> LibraryPlusProjectRows(IEnumerable<ExplosiveProduct> projectRows)
    {
        List<ExplosiveProduct> library = StartupProducts();
        int next = library.Count == 0 ? 1 : library.Max(p => p.Id) + 1;
        foreach (ExplosiveProduct row in projectRows)
        {
            if (string.IsNullOrWhiteSpace(row.ProductName) || library.Any(p => UserLibrary.Key(p) == UserLibrary.Key(row))) continue;
            if (library.Any(p => p.Id == row.Id)) row.Id = next++;
            library.Add(row);
        }
        return library;
    }

    /// <summary>The rows of the library this project uses, saved with it. The design values themselves are in the input.</summary>
    private List<ExplosiveProduct> ProjectSnapshotProducts() =>
        MergeExplosiveProducts([.. _input.ProductsInUse(), .. _design?.Input.ProductsInUse() ?? []]);

    /// <summary>After a project is opened: says which library rows differ from the saved ones. Nothing is applied.</summary>
    private void ShowLibraryDriftNotes()
    {
        IReadOnlyList<string> notes = LibraryDrift.Notes(_input, StartupProducts());
        if (notes.Count == 0) return;
        _statusText.Text += " | " + notes[0] + (notes.Count > 1 ? $" (+{notes.Count - 1} more)" : "");
    }

    private static void FormatProductWithStatus(object? sender, ListControlConvertEventArgs e)
    {
        if (e.ListItem is ExplosiveProduct p) e.Value = ProductStatus.WithStatus(p);
    }
}
