using System.Drawing.Printing;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-13: each export button writes what its caption says. Print sends the Round Sheet to a printer.</summary>
public sealed partial class MainForm
{
    private void ExportOutputPagePdf() => OpenExportDialog(ExportDeliverableId.RoundSheetPdf);

    private void ExportDxf() => OpenExportDialog(ExportDeliverableId.Dxf);

    private void ExportCsvSet() => OpenExportDialog(ExportDeliverableId.CsvSet);

    private void ExportReport() => OpenExportDialog(ExportDeliverableId.ReportSet);

    /// <summary>
    /// EXP-14: one dialog for every export button. The deliverable of the button is ticked. The dialog runs the same
    /// writers the old buttons ran (ExportDxfTo, ExportCsvSetTo, ExportReportSetTo, the Round Sheet PDF and the print job).
    /// </summary>
    private void OpenExportDialog(ExportDeliverableId preTick)
    {
        RunCommand("Export", () =>
        {
            if (_design is null)
            {
                _statusText.Text = "Compute a design first.";
                if (!UnattendedMode) MessageBox.Show(this, "Compute a design first.", "Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!EnsureDesignCurrentForExport()) return;

            ExportDeliverablesContext context = new()
            {
                Design = _design,
                DesignStale = _designStale,
                Settings = _projectSettings,
                FileName = ExportFileName,
                PreTick = preTick,
                Print = PrintRoundSheetCore,
                Writers = new()
                {
                    [ExportDeliverableId.RoundSheetPdf] = path => { ExportRoundSheetPdfTo(path); return [path]; },
                    [ExportDeliverableId.Dxf] = path => { ExportDxfTo(path); return [path]; },
                    [ExportDeliverableId.CsvSet] = ExportCsvSetTo,
                    [ExportDeliverableId.ReportSet] = ExportReportSetTo,
                }
            };
            using ExportDeliverablesDialog dialog = new(context);
            dialog.ShowDialog(this);
            if (dialog.WrittenFiles.Count > 0)
                _statusText.Text = $"Exported {dialog.WrittenFiles.Count} file(s) to {Path.GetDirectoryName(dialog.WrittenFiles[0])}";
        });
    }

    internal void ExportRoundSheetPdfTo(string path)
    {
        _outputPage.SavePatternPdf(path);
        _statusText.Text = $"Round Sheet PDF exported: {path}";
    }

    internal void ExportDxfTo(string path)
    {
        DxfExporter.Write(path, _design!, _canvas.GetConstructionEntities());
        _statusText.Text = $"DXF exported: {path}";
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

    /// <summary>Writes the full report set (HTML, PDF, DXF, CSV tables, decision-support JSON, manifest) named after <paramref name="htmlPath"/>.</summary>
    internal IReadOnlyList<string> ExportReportSetTo(string htmlPath)
    {
        string basePath = Path.Combine(Path.GetDirectoryName(htmlPath) ?? ".", Path.GetFileNameWithoutExtension(htmlPath));
        IReadOnlyList<string> files = ReportSetExporter.Write(
            basePath,
            _design!,
            _fieldResults,
            MergeExplosiveProducts([.. _explosiveProducts, ReadCurrentExplosiveProduct()]),
            MergeNepalRockUnits([.. _nepalRockUnits, ReadCurrentNepalRockUnit()]),
            _calibrationSuggestions,
            r => QualityForFieldResult(r).ToString(),
            _canvas.GetConstructionEntities());
        _statusText.Text = $"Exported report set: {Path.GetFileName(basePath)}.*";
        return files;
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
        RunCommand("Print", () => PrintRoundSheetCore());
    }

    /// <summary>Shows the print dialog and prints the Round Sheet. Returns what happened, in words.</summary>
    private string PrintRoundSheetCore()
    {
        using PrintDocument document = BuildRoundSheetPrintDocument();
        using PrintDialog dialog = new() { Document = document, UseEXDialog = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return "Print cancelled";
        document.Print();
        _statusText.Text = $"Round Sheet sent to {document.PrinterSettings.PrinterName}.";
        return $"\u2713  sent to {document.PrinterSettings.PrinterName}";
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
