using System.Drawing.Printing;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-13: each export button writes what its caption says. Print sends the Round Sheet to a printer.</summary>
public sealed partial class MainForm
{
    private void ExportOutputPagePdf()
    {
        if (!ReadyToExport("Export PDF")) return;
        if (!ExportService.TryPickSavePath(this, "PDF engineering sheet (*.pdf)|*.pdf", ExportFileName("round_sheet", ".pdf"), out string path)) return;
        RunCommand("Export PDF", () =>
        {
            _outputPage.SavePatternPdf(path);
            _statusText.Text = $"Round Sheet PDF exported: {path}";
        });
    }

    private void ExportDxf()
    {
        if (!ReadyToExport("Export DXF")) return;
        if (!ExportService.TryPickSavePath(this, "DXF drawing (*.dxf)|*.dxf", ExportFileName("blast_pattern", ".dxf"), out string path)) return;
        RunCommand("Export DXF", () => ExportDxfTo(path));
    }

    internal void ExportDxfTo(string path)
    {
        DxfExporter.Write(path, _design!, _canvas.GetConstructionEntities());
        _statusText.Text = $"DXF exported: {path}";
    }

    private void ExportCsvSet()
    {
        if (!ReadyToExport("Export CSV Set")) return;
        if (!ExportService.TryPickSavePath(this, "CSV tables (*.csv)|*.csv", ExportFileName("blast_design", ".csv"), out string path)) return;
        RunCommand("Export CSV Set", () =>
        {
            IReadOnlyList<string> files = ExportCsvSetTo(path);
            if (!UnattendedMode)
                MessageBox.Show(this, $"Exported {files.Count} CSV files:\n{string.Join("\n", files.Select(Path.GetFileName))}", "CSV Set", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    /// <summary>Writes the CSV tables of the report set, named after <paramref name="csvPath"/>. Returns the files.</summary>
    internal IReadOnlyList<string> ExportCsvSetTo(string csvPath)
    {
        string basePath = Path.Combine(Path.GetDirectoryName(csvPath) ?? ".", Path.GetFileNameWithoutExtension(csvPath));
        IReadOnlyList<string> files = ReportSetExporter.WriteCsvSet(
            basePath,
            _design!,
            _fieldResults,
            MergeExplosiveProducts([.. _explosiveProducts, ReadCurrentExplosiveProduct()]),
            MergeNepalRockUnits([.. _nepalRockUnits, ReadCurrentNepalRockUnit()]),
            _calibrationSuggestions,
            r => QualityForFieldResult(r).ToString(),
            _canvas.GetConstructionEntities());
        _statusText.Text = $"Exported {files.Count} CSV files: {Path.GetFileName(basePath)}*.csv";
        return files;
    }

    private void ExportReport() => RunCommand("Export Report", ExportReportCore);

    private void ExportReportCore()
    {
        if (_design is null) Compute();
        if (_design is null) return;
        if (!EnsureDesignCurrentForExport()) return;

        if (!ExportService.TryPickSavePath(this, "HTML report (*.html)|*.html", ExportFileName("blast_report", ".html"), out string htmlPath)) return;

        string basePath = Path.Combine(Path.GetDirectoryName(htmlPath) ?? ".", Path.GetFileNameWithoutExtension(htmlPath));
        IReadOnlyList<string> files = ReportSetExporter.Write(
            basePath,
            _design,
            _fieldResults,
            MergeExplosiveProducts([.. _explosiveProducts, ReadCurrentExplosiveProduct()]),
            MergeNepalRockUnits([.. _nepalRockUnits, ReadCurrentNepalRockUnit()]),
            _calibrationSuggestions,
            r => QualityForFieldResult(r).ToString(),
            _canvas.GetConstructionEntities());
        _statusText.Text = $"Exported report set: {Path.GetFileName(basePath)}.*";
        MessageBox.Show($"Exported report set with {files.Count} files:\n{basePath}.*", "Report Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>True when a current design is there to export. Says why when it is not.</summary>
    private bool ReadyToExport(string title)
    {
        if (_design is null)
        {
            _statusText.Text = "Compute a design first.";
            if (!UnattendedMode) MessageBox.Show(this, "Compute a design first.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        return EnsureDesignCurrentForExport();
    }

    private string ExportFileName(string what, string extension)
    {
        DesignInput input = _design?.Input ?? _input;
        return SafeFileName($"{input.ProjectName}_{input.TunnelName}_{input.Chainage}_{what}") + extension;
    }

    private void PrintRoundSheet()
    {
        if (!ReadyToExport("Print")) return;
        RunCommand("Print", () =>
        {
            using PrintDocument document = BuildRoundSheetPrintDocument();
            using PrintDialog dialog = new() { Document = document, UseEXDialog = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            document.Print();
            _statusText.Text = $"Round Sheet sent to {document.PrinterSettings.PrinterName}.";
        });
    }

    /// <summary>The Round Sheet on one landscape page (A3 when the printer has it), scaled to the printable area.</summary>
    internal PrintDocument BuildRoundSheetPrintDocument()
    {
        PrintDocument document = new() { DocumentName = ExportFileName("round_sheet", "") };
        document.DefaultPageSettings.Landscape = true;
        foreach (PaperSize size in document.PrinterSettings.PaperSizes)
            if (size.Kind == PaperKind.A3) { document.DefaultPageSettings.PaperSize = size; break; }
        document.PrintPage += (_, e) =>
        {
            if (e.Graphics is null) return;
            using Bitmap sheet = _outputPage.RenderRoundSheet(new Size(3600, 2546)); // about 220 dpi on A3
            RectangleF area = e.PageSettings.PrintableArea; // hundredths of an inch, portrait orientation
            if (e.PageSettings.Landscape) area = new RectangleF(area.Y, area.X, area.Height, area.Width);
            float k = Math.Min(area.Width / sheet.Width, area.Height / sheet.Height);
            SizeF drawn = new(sheet.Width * k, sheet.Height * k);
            // The origin of the page graphics is the corner of the printable area.
            e.Graphics.DrawImage(sheet, (area.Width - drawn.Width) / 2f, (area.Height - drawn.Height) / 2f, drawn.Width, drawn.Height);
            e.HasMorePages = false;
        };
        return document;
    }
}
