namespace NepalBlastDesigner.Core;

/// <summary>
/// Version of the product, rock and charge library that ships with this build. Printed on every output (EXP-6).
/// DAT-5: the value comes from the embedded library manifest (<c>Library/manifest.json</c>), never from code.
/// </summary>
public static class LibraryInfo
{
    public static string Version => LibraryManifest.Current.Version;

    /// <summary>Date the library files were last changed (ISO 8601, from the manifest).</summary>
    public static string Date => LibraryManifest.Current.Date;
}
