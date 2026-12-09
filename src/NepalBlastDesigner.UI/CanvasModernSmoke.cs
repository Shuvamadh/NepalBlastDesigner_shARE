using System.Drawing.Imaging;
using System.Security.Cryptography;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

/// <summary>UI-25 smoke: renders the demo design in the modern Design View (three views, Light and Dark) and checks the sheet path is untouched.</summary>
internal static class CanvasModernSmoke
{
    public static void Run(string outDir)
    {
        ApplicationConfiguration.Initialize();
        Directory.CreateDirectory(outDir);
        BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
        const int w = 1100, h = 760;

        // Interactive Design View: Pattern, Delay (with timing contours), Charging; Light and Dark.
        foreach (CanvasTheme theme in new[] { CanvasTheme.Light, CanvasTheme.Dark })
        {
            foreach (CanvasViewMode mode in Enum.GetValues<CanvasViewMode>())
            {
                using BlastCanvasControl canvas = new() { SheetFurnitureEnabled = false, Width = w, Height = h };
                canvas.CreateControl();
                canvas.LoadDesign(design);
                canvas.SetViewMode(mode);
                canvas.Theme = theme;
                canvas.SetDisplayOption(CanvasDisplayOptions.TimingContours, mode == CanvasViewMode.Delay);
                canvas.SetDisplayOption(CanvasDisplayOptions.LookoutLines, mode == CanvasViewMode.Pattern);
                using Bitmap bmp = canvas.RenderScreenBitmap(w, h);
                bmp.Save(Path.Combine(outDir, $"design_{mode.ToString().ToLowerInvariant()}_{theme.ToString().ToLowerInvariant()}.png"), ImageFormat.Png);
            }
        }

        // "Before": Design View, Light, new options off (no legend, no timing contours).
        string lightOff, darkOn;
        using (BlastCanvasControl canvas = new() { SheetFurnitureEnabled = false, Width = w, Height = h })
        {
            canvas.CreateControl();
            canvas.LoadDesign(design);
            canvas.SetDisplayOption(CanvasDisplayOptions.ScreenLegend, false);
            using Bitmap bmp = canvas.RenderScreenBitmap(w, h);
            bmp.Save(Path.Combine(outDir, "before_design_pattern_light_options_off.png"), ImageFormat.Png);
            lightOff = Hash(bmp);
        }
        using (BlastCanvasControl canvas = new() { SheetFurnitureEnabled = false, Width = w, Height = h })
        {
            canvas.CreateControl();
            canvas.LoadDesign(design);
            canvas.Theme = CanvasTheme.Dark;
            using Bitmap bmp = canvas.RenderScreenBitmap(w, h);
            darkOn = Hash(bmp);
        }
        if (lightOff == darkOn) throw new InvalidOperationException("Canvas modern smoke failed: Dark theme rendered the same pixels as Light.");

        // Exports (DrawToBitmap) always use Light even when the screen theme is Dark.
        using (BlastCanvasControl canvas = new() { SheetFurnitureEnabled = false, Width = w, Height = h })
        {
            canvas.CreateControl();
            canvas.LoadDesign(design);
            using Bitmap light = new(w, h);
            canvas.DrawToBitmap(light, new Rectangle(0, 0, w, h));
            canvas.Theme = CanvasTheme.Dark;
            using Bitmap exported = new(w, h);
            canvas.DrawToBitmap(exported, new Rectangle(0, 0, w, h));
            if (Hash(light) != Hash(exported))
                throw new InvalidOperationException("Canvas modern smoke failed: DrawToBitmap output changed with the Dark theme.");
        }

        // Sheet path (SheetFurnitureEnabled = true) must not move: new options and Dark theme change nothing.
        string sheetOff = SheetHash(design, dark: false, newOptions: false, w, h);
        string sheetOn = SheetHash(design, dark: true, newOptions: true, w, h);
        if (sheetOff != sheetOn)
            throw new InvalidOperationException("Canvas modern smoke failed: the sheet-path bitmap changed when the UI-25 options were switched on.");
        Console.WriteLine($"Canvas modern smoke OK. PNGs in {outDir}. Sheet hash {sheetOff[..16]}.");
    }

    private static string SheetHash(BlastDesign design, bool dark, bool newOptions, int w, int h)
    {
        using BlastCanvasControl canvas = new() { SheetFurnitureEnabled = true, Width = w, Height = h };
        canvas.CreateControl();
        canvas.LoadDesign(design);
        if (newOptions)
        {
            canvas.Theme = dark ? CanvasTheme.Dark : CanvasTheme.Light;
            canvas.SetDisplayOption(CanvasDisplayOptions.TimingContours, true);
            canvas.SetDisplayOption(CanvasDisplayOptions.ScreenLegend, true);
        }
        else
        {
            canvas.SetDisplayOption(CanvasDisplayOptions.ScreenLegend, false);
        }
        using Bitmap bmp = new(w, h);
        canvas.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
        return Hash(bmp);
    }

    private static string Hash(Bitmap bmp)
    {
        using MemoryStream ms = new();
        bmp.Save(ms, ImageFormat.Bmp);
        return Convert.ToHexString(SHA256.HashData(ms.ToArray()));
    }

}
