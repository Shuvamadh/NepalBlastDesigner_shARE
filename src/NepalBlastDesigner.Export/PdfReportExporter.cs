using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export.CalcNote;

namespace NepalBlastDesigner.Export;

/// <summary>Report PDF = the Mathcad-style calculation note (EXP-13): inputs with symbols and units, each formula
/// symbolically, the numbers substituted and the result, with its published source; summary tiles, charts and tables.
/// Every page carries the status, the version, the library version and the full disclaimer (EXP-6).</summary>
public static class PdfReportExporter
{
    public static void Write(string path, BlastDesign design) => File.WriteAllBytes(path, BuildBytes(design));

    public static byte[] BuildBytes(BlastDesign design) => CalcNotePdfRenderer.Render(CalcNoteBuilder.Build(design));
}
