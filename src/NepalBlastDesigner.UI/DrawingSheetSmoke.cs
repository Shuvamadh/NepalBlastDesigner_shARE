using System.Drawing.Imaging;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-4 smoke: builds the demo design, writes PDF + SVG + a 3000 px preview PNG for visual review.</summary>
internal static class DrawingSheetSmoke
{
    public static void Run(string outDir)
    {
        ApplicationConfiguration.Initialize();
        Directory.CreateDirectory(outDir);
        BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
        Write(outDir, "demo", design);

        // A second, different shape so the layout is not tuned to one design only.
        DesignInput wide = MainForm.CreateDemoReadyInput();
        wide.Width = 8.6;
        wide.Height = 7.76;
        wide.DrawingNo = "DB-WIDE-001";
        Write(outDir, "wide", DesignEngine.Calculate(wide));

        // Wedge (V-cut): angled cut holes must read correctly in the longitudinal view.
        DesignInput wedgeInput = MainForm.CreateDemoReadyInput();
        wedgeInput.CutMethod = CutMethod.Wedge;
        wedgeInput.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
        wedgeInput.DrawingNo = "DB-WEDGE-001";
        BlastDesign wedge = DesignEngine.Calculate(wedgeInput);
        Write(outDir, "wedge", wedge);
        // Same design flagged as hand-edited: notes and status field must say so.
        Write(outDir, "wedge_manual_edits", DesignTotals.Recalculate(wedge));

        // Small face (about 20 holes): checks the layout does not look sparse or broken.
        Write(outDir, "compact", DesignEngine.Calculate(new DesignInput
        {
            ProjectName = "Engine Guard",
            TunnelName = "Compact Inverted D",
            Chainage = "CH 0+000",
            GeometryType = GeometryType.DShapeTunnel,
            Width = 3.8,
            Height = 3.8,
            Advance = 3.0,
            HoleDiameter = 45,
            EmptyHoleDiameter = 102,
            EmptyHoleCount = 2,
            ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
            CutMethod = CutMethod.BurnParallel,
            BlastDesignMethod = BlastDesignMethod.NTNU,
            LookoutAngle = 3,
            MaxChargePerDelay = 20,
            RockType = RockType.Gneiss,
            UCS = 80
        }));

        // Control path: the tab panel builds and paints the same sheet.
        using DrawingSheetPanel panel = new() { Size = new Size(1200, 800) };
        panel.CreateControl();
        panel.LoadDesign(design);
        if (panel.CurrentSheet is null) throw new InvalidOperationException("Drawing sheet smoke failed: panel has no sheet.");
        using Bitmap shot = new(panel.Width, panel.Height);
        panel.DrawToBitmap(shot, new Rectangle(Point.Empty, shot.Size));
        if (!IconFactory.HasInk(shot)) throw new InvalidOperationException("Drawing sheet smoke failed: blank panel.");
    }

    private static void Write(string outDir, string name, BlastDesign design)
    {
        DrawingSheet sheet = DrawingSheetLayout.Build(design);
        string pdf = Path.Combine(outDir, $"drawing_sheet_{name}.pdf");
        string svg = Path.Combine(outDir, $"drawing_sheet_{name}.svg");
        string png = Path.Combine(outDir, $"drawing_sheet_{name}_preview.png");
        DrawingSheetPdfWriter.Write(pdf, sheet);
        DrawingSheetSvgWriter.Write(svg, sheet);
        using (Bitmap bmp = DrawingSheetGdiRenderer.RenderBitmap(sheet, 3000)) bmp.Save(png, ImageFormat.Png);
        byte[] head = new byte[5];
        using (FileStream fs = File.OpenRead(pdf)) fs.ReadExactly(head);
        if (Encoding.ASCII.GetString(head) != "%PDF-") throw new InvalidOperationException("Drawing sheet smoke failed: PDF header.");
        if (new FileInfo(svg).Length < 1000 || new FileInfo(png).Length < 1000)
            throw new InvalidOperationException("Drawing sheet smoke failed: SVG/PNG output too small.");
    }
}
