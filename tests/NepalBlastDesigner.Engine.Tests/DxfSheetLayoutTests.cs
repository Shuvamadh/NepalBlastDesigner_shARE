using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// DXF sheet layout: every block (title, face view, summary column, tables, H-H / V-V sections, charge
// combinations, notes, title-block table) must sit inside the frame and no two blocks may overlap, for faces
// from about 3 m to 12 m wide and both cut methods.
internal static class DxfSheetLayoutTests
{
    private const double Tolerance = 1e-6;

    public static void Run()
    {
        (string Name, DesignInput Input)[] faces =
        [
            ("parallel 3.2x3.0", TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 3.2, 3.0, 2.0)),
            ("wedge 3.8x3.8", WedgeInput(3.8, 3.8, 2.0)),
            ("parallel 6.2x5.8", TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 5.8, 3.5)),
            ("parallel 6.4x6.15", TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.6)),
            ("wedge 8.0x7.0", WedgeInput(8.0, 7.0, 3.0)),
            ("parallel 10x8", TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 10.0, 8.0, 4.0)),
            ("parallel 12x10", TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 12.0, 10.0, 4.0)),
        ];

        foreach ((string name, DesignInput input) in faces)
        {
            BlastDesign design = DesignEngine.Calculate(input);
            DxfSheetLayout layout = DxfExporter.BuildLayout(design, []);
            Check.That(layout.Dxf.Contains("CHARGE COMBINATIONS", StringComparison.Ordinal), $"{name}: DXF lost the CHARGE COMBINATIONS table.");
            Check.That(layout.Dxf == DxfExporter.BuildString(design), $"{name}: BuildString and BuildLayout disagree.");
            string[] required = ["HEADER", "FACE", "SUMMARY", "LEGEND", "BLAST_PARAMETERS", "DELAYS", "CHARGE_COMBINATIONS", "NOTES", "TITLE_TABLE"];
            foreach (string block in required)
            {
                Check.That(layout.Blocks.Any(b => b.Name == block), $"{name}: block {block} missing from the layout.");
            }

            DxfBlockBox f = layout.Frame;
            foreach (DxfBlockBox b in layout.Blocks)
            {
                Check.That(b.MinX >= f.MinX - Tolerance && b.MaxX <= f.MaxX + Tolerance && b.MinY >= f.MinY - Tolerance && b.MaxY <= f.MaxY + Tolerance,
                    $"{name}: block {b.Name} {Fmt(b)} is outside the frame {Fmt(f)}.");
            }
            for (int i = 0; i < layout.Blocks.Count; i++)
            {
                for (int j = i + 1; j < layout.Blocks.Count; j++)
                {
                    DxfBlockBox a = layout.Blocks[i], b = layout.Blocks[j];
                    bool overlap = a.MinX < b.MaxX - Tolerance && b.MinX < a.MaxX - Tolerance && a.MinY < b.MaxY - Tolerance && b.MinY < a.MaxY - Tolerance;
                    Check.That(!overlap, $"{name}: blocks {a.Name} {Fmt(a)} and {b.Name} {Fmt(b)} overlap.");
                }
            }

            // Independent check on the written DXF: every point of every entity (frame lines excepted) is inside the frame.
            CheckEntitiesInsideFrame(name, layout);

            if (name is "parallel 6.2x5.8" or "wedge 3.8x3.8")
            {
                Console.WriteLine($"  DXF layout {name}: frame {Fmt(f)}");
                foreach (DxfBlockBox b in layout.Blocks) Console.WriteLine($"    {b.Name,-20} {Fmt(b)}");
            }
        }
    }

    private static DesignInput WedgeInput(double width, double height, double advance)
    {
        DesignInput input = TestInputs.Outcome(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, width, height, advance);
        input.HoleDiameter = 40;
        input.EmptyHoleDiameter = 40;
        input.DrillingEquipment = DrillingEquipment.Jackhammer;
        return input;
    }

    private static string Fmt(DxfBlockBox b) => string.Create(CultureInfo.InvariantCulture, $"[{b.MinX:F2},{b.MinY:F2} .. {b.MaxX:F2},{b.MaxY:F2}]");

    private static void CheckEntitiesInsideFrame(string name, DxfSheetLayout layout)
    {
        string[] lines = layout.Dxf.Replace("\r\n", "\n").Split('\n');
        DxfBlockBox f = layout.Frame;
        string type = "", layer = "";
        double x1 = 0, y1 = 0, x2 = 0, y2 = 0, size = 0, angle = 0;
        string text = "";
        bool inEntities = false;

        void Flush()
        {
            if (!inEntities || type.Length == 0 || layer == "FRAME") { Reset(); return; }
            List<(double X, double Y)> pts = [];
            if (type == "LINE") { pts.Add((x1, y1)); pts.Add((x2, y2)); }
            else if (type == "CIRCLE") { pts.Add((x1 - size, y1 - size)); pts.Add((x1 + size, y1 + size)); }
            else if (type == "TEXT")
            {
                double w = 0.6 * size * text.Length, rad = angle * Math.PI / 180.0;
                pts.Add((x1, y1));
                pts.Add((x1 + w * Math.Cos(rad), y1 + w * Math.Sin(rad)));
            }
            foreach ((double X, double Y) p in pts)
            {
                Check.That(p.X >= f.MinX - Tolerance && p.X <= f.MaxX + Tolerance && p.Y >= f.MinY - Tolerance && p.Y <= f.MaxY + Tolerance,
                    $"{name}: {type} on layer {layer} at ({p.X:F2},{p.Y:F2}) is outside the frame {Fmt(f)}.");
            }
            Reset();
        }
        void Reset() { type = ""; layer = ""; x1 = y1 = x2 = y2 = size = angle = 0; text = ""; }

        for (int i = 0; i + 1 < lines.Length; i += 2)
        {
            string code = lines[i].Trim(), value = lines[i + 1];
            if (code == "0")
            {
                Flush();
                if (value == "ENDSEC") inEntities = false;
                else if (value is "LINE" or "CIRCLE" or "TEXT") type = value;
                continue;
            }
            if (code == "2" && value == "ENTITIES") { inEntities = true; continue; }
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
            switch (code)
            {
                case "8": layer = value; break;
                case "10": x1 = d; break;
                case "20": y1 = d; break;
                case "11": x2 = d; break;
                case "21": y2 = d; break;
                case "40": size = d; break;
                case "50": angle = d; break;
                case "1": text = value; break;
            }
        }
        Flush();
    }
}
