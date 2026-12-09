using System.Drawing.Drawing2D;
using System.Drawing.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-4: GDI+ renderer of the backend-neutral <see cref="DrawingSheet"/> model.</summary>
internal static class DrawingSheetGdiRenderer
{
    private const string FontName = "Arial"; // metric-compatible with Helvetica, so widths match the PDF/SVG

    /// <summary>Draws the whole sheet; (0,0) of the graphics is the sheet's top-left corner.</summary>
    public static void Render(Graphics g, DrawingSheet sheet, float pxPerMm, float? minPenMm = null)
    {
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(pxPerMm, pxPerMm);
        float minWidth = minPenMm ?? 1f / pxPerMm;
        FontFamily family = CreateFamily();
        try
        {
            foreach (SheetPrimitive p in sheet.Items)
            {
                switch (p)
                {
                    case SheetLine l:
                        using (Pen pen = MakePen(l.Stroke, minWidth)) g.DrawLine(pen, (float)l.X1, (float)l.Y1, (float)l.X2, (float)l.Y2);
                        break;
                    case SheetPolyline pl when pl.Points.Count >= 2:
                        {
                            PointF[] pts = pl.Points.Select(q => new PointF((float)q.X, (float)q.Y)).ToArray();
                            if (pl.Fill is { } f && pl.Closed)
                            {
                                using SolidBrush br = new(ToColor(f));
                                g.FillPolygon(br, pts);
                            }
                            if (pl.Stroke is not null)
                            {
                                using Pen pen = MakePen(pl.Stroke, minWidth);
                                if (pl.Closed) g.DrawPolygon(pen, pts); else g.DrawLines(pen, pts);
                            }
                            break;
                        }
                    case SheetCircle c:
                        {
                            RectangleF r = new((float)(c.Cx - c.R), (float)(c.Cy - c.R), (float)(2 * c.R), (float)(2 * c.R));
                            if (c.Fill is { } f)
                            {
                                using SolidBrush br = new(ToColor(f));
                                g.FillEllipse(br, r);
                            }
                            if (c.Stroke is not null)
                            {
                                using Pen pen = MakePen(c.Stroke, minWidth);
                                g.DrawEllipse(pen, r);
                            }
                            break;
                        }
                    case SheetArc a:
                        {
                            using Pen pen = MakePen(a.Stroke, minWidth);
                            g.DrawArc(pen, (float)(a.Cx - a.R), (float)(a.Cy - a.R), (float)(2 * a.R), (float)(2 * a.R), (float)-a.StartDeg, (float)-a.SweepDeg);
                            break;
                        }
                    case SheetText t:
                        DrawText(g, family, t);
                        break;
                }
            }
        }
        finally
        {
            family.Dispose();
            g.Restore(state);
        }
    }

    private static FontFamily CreateFamily()
    {
        try { return new FontFamily(FontName); }
        catch (ArgumentException) { return new FontFamily(GenericFontFamilies.SansSerif); }
    }

    private static Color ToColor(SheetColor c) => Color.FromArgb(c.R, c.G, c.B);

    private static Pen MakePen(SheetStroke s, float minWidth)
    {
        float w = Math.Max((float)s.WidthMm, minWidth);
        Pen pen = new(ToColor(s.Color), w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (s.DashMm is { Length: > 0 })
        {
            pen.DashPattern = s.DashMm.Select(d => (float)(d / w)).ToArray(); // GDI+ dash lengths are in pen widths
            pen.DashCap = DashCap.Flat;
        }
        return pen;
    }

    /// <summary>EXP-7: single-stroke lettering, identical to the SVG/PDF writers (round-capped polylines, pen = cap height / 10).</summary>
    private static void DrawText(Graphics g, FontFamily family, SheetText t)
    {
        _ = family;
        using Pen pen = new(ToColor(t.Color), (float)StrokeFont.StrokeWidthMm(t.HeightMm))
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        foreach (StrokePath sp in StrokeFont.Layout(t.Text, t.X, t.Y, t.HeightMm, t.Anchor, t.RotationDeg))
        {
            if (sp.Points.Count < 2) continue;
            g.DrawLines(pen, sp.Points.Select(p => new PointF((float)p.X, (float)p.Y)).ToArray());
        }
    }

    /// <summary>Renders the sheet on white paper at the requested pixel width (A3 landscape aspect).</summary>
    public static Bitmap RenderBitmap(DrawingSheet sheet, int widthPx)
    {
        float scale = widthPx / (float)DrawingSheet.WidthMm;
        int heightPx = (int)Math.Round(DrawingSheet.HeightMm * scale);
        Bitmap bmp = new(widthPx, heightPx);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        Render(g, sheet, scale);
        return bmp;
    }
}

/// <summary>EXP-4: fit-to-panel preview of the drawing sheet (white paper on grey).</summary>
internal sealed class DrawingSheetPreviewControl : Control
{
    private DrawingSheet? _sheet;
    private string _message = "No design computed yet.";
    private bool _stale;

    public DrawingSheetPreviewControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(150, 154, 160);
        Dock = DockStyle.Fill;
    }

    public DrawingSheet? Sheet => _sheet;

    public bool Stale
    {
        get => _stale;
        set { if (_stale == value) return; _stale = value; Invalidate(); }
    }

    public void SetSheet(DrawingSheet? sheet, string message = "")
    {
        _sheet = sheet;
        if (message.Length > 0) _message = message;
        Invalidate();
    }

    private static void DrawStaleBanner(Graphics g, float x, float y, float w, float h)
    {
        using Font font = new("Segoe UI", Math.Max(12f, w / 22f), FontStyle.Bold, GraphicsUnit.Pixel);
        const string text = "STALE - RECOMPUTE";
        SizeF size = g.MeasureString(text, font);
        RectangleF band = new(x + w * 0.1f, y + h / 2 - size.Height * 0.8f, w * 0.8f, size.Height * 1.6f);
        using (SolidBrush back = new(Color.FromArgb(225, 245, 245, 245))) g.FillRectangle(back, band);
        using SolidBrush ink = new(Color.FromArgb(95, 100, 105));
        g.DrawString(text, font, ink, band.X + (band.Width - size.Width) / 2, band.Y + (band.Height - size.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_sheet is null)
        {
            TextRenderer.DrawText(e.Graphics, _message, Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        const int margin = 14;
        float availW = Math.Max(40, ClientSize.Width - 2 * margin), availH = Math.Max(40, ClientSize.Height - 2 * margin);
        float scale = (float)Math.Min(availW / DrawingSheet.WidthMm, availH / DrawingSheet.HeightMm);
        float w = (float)DrawingSheet.WidthMm * scale, h = (float)DrawingSheet.HeightMm * scale;
        float x = (ClientSize.Width - w) / 2, y = (ClientSize.Height - h) / 2;
        using (SolidBrush shadow = new(Color.FromArgb(90, 0, 0, 0)))
            e.Graphics.FillRectangle(shadow, x + 4, y + 4, w, h);
        e.Graphics.FillRectangle(Brushes.White, x, y, w, h);
        GraphicsState state = e.Graphics.Save();
        e.Graphics.TranslateTransform(x, y);
        DrawingSheetGdiRenderer.Render(e.Graphics, _sheet, scale);
        e.Graphics.Restore(state);
        if (_stale) DrawStaleBanner(e.Graphics, x, y, w, h);
    }
}

/// <summary>EXP-4: the "Drawing Sheet" tab - toolbar with Export PDF / Export SVG above the preview.</summary>
internal sealed class DrawingSheetPanel : UserControl
{
    private readonly DrawingSheetPreviewControl _preview = new();
    private readonly Button _pdf = new() { Text = "Export PDF", AutoSize = true };
    private readonly Button _svg = new() { Text = "Export SVG", AutoSize = true };
    private readonly Button _print = new() { Text = "Print", AutoSize = true };
    private BlastDesign? _design;

    /// <summary>Set by MainForm: returns true when the design is current (recomputing after asking if it was stale).</summary>
    public Func<bool>? ExportGuard { get; set; }
    public bool Stale { get => _preview.Stale; set => _preview.Stale = value; }

    public DrawingSheetPanel()
    {
        FlowLayoutPanel bar = new()
        {
            Dock = DockStyle.Top,
            Height = 34,
            Padding = new Padding(6, 4, 6, 2),
            WrapContents = false
        };
        _pdf.Click += (_, _) => Export("PDF files (*.pdf)|*.pdf", ".pdf", DrawingSheetPdfWriter.Write);
        _svg.Click += (_, _) => Export("SVG files (*.svg)|*.svg", ".svg", DrawingSheetSvgWriter.Write);
        bar.Controls.Add(_pdf);
        bar.Controls.Add(_svg);
        _print.Click += (_, _) => PrintSheet();
        bar.Controls.Add(_print);
        Controls.Add(_preview);
        Controls.Add(bar);
        _pdf.Enabled = _svg.Enabled = _print.Enabled = false;
    }

    public DrawingSheet? CurrentSheet => _preview.Sheet;

    public void LoadDesign(BlastDesign design)
    {
        _design = design;
        try
        {
            _preview.SetSheet(DrawingSheetLayout.Build(design));
            _pdf.Enabled = _svg.Enabled = _print.Enabled = true;
        }
        catch (Exception ex)
        {
            _preview.SetSheet(null, "Drawing sheet unavailable: " + ex.Message);
            _pdf.Enabled = _svg.Enabled = _print.Enabled = false;
        }
    }

    /// <summary>Prints the sheet on A3 landscape, scaled to the printable area, through the same GDI+ renderer.</summary>
    private void PrintSheet()
    {
        if (ExportGuard is not null && !ExportGuard()) return;
        if (_design is null) return;
        try
        {
            DrawingSheet sheet = DrawingSheetLayout.Build(_design);
            using System.Drawing.Printing.PrintDocument doc = new() { DocumentName = "Blast round drawing sheet" };
            doc.DefaultPageSettings.Landscape = true;
            foreach (System.Drawing.Printing.PaperSize size in doc.PrinterSettings.PaperSizes)
                if (size.Kind == System.Drawing.Printing.PaperKind.A3) { doc.DefaultPageSettings.PaperSize = size; break; }
            doc.PrintPage += (_, e) =>
            {
                if (e.Graphics is null) return;
                RectangleF area = e.PageSettings.PrintableArea; // hundredths of an inch
                float areaW = area.Width / 100f * 25.4f, areaH = area.Height / 100f * 25.4f;
                float k = Math.Min(areaW / (float)DrawingSheet.WidthMm, areaH / (float)DrawingSheet.HeightMm);
                e.Graphics.PageUnit = GraphicsUnit.Millimeter;
                e.Graphics.ScaleTransform(k, k);
                DrawingSheetGdiRenderer.Render(e.Graphics, sheet, 1f, 0.1f);
                e.HasMorePages = false;
            };
            using PrintDialog dialog = new() { Document = doc, UseEXDialog = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) doc.Print();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Print failed: " + ex.Message, "Drawing Sheet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Export(string filter, string ext, Action<string, DrawingSheet> write)
    {
        if (ExportGuard is not null && !ExportGuard()) return;
        if (_design is null) return;
        using SaveFileDialog dialog = new()
        {
            Filter = filter,
            DefaultExt = ext.TrimStart('.'),
            FileName = $"{_design.Input.DrawingNo}_rev{_design.Input.Revision}_drawing_sheet{ext}"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            write(dialog.FileName, DrawingSheetLayout.Build(_design));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Export failed: " + ex.Message, "Drawing Sheet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
