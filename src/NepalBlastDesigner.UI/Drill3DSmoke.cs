using System.Drawing.Imaging;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

/// <summary>UI-26 smoke: draws the demo design in the 3D view and writes review PNGs.</summary>
internal static class Drill3DSmoke
{
    public static void Run(string outDir)
    {
        ApplicationConfiguration.Initialize();
        BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
        Directory.CreateDirectory(outDir);
        using Drill3DViewControl view = new() { Width = 1600, Height = 1034 };
        view.CreateControl();
        view.LoadDesign(design);
        if (view.Scene is null || view.Scene.Segments.Count < 50)
            throw new InvalidOperationException("3D smoke failed: the scene is empty.");

        foreach (string preset in new[] { "Face", "Side", "Top", "Iso" })
        {
            view.ColourBy = Drill3DColourMode.Group;
            view.SetPreset(preset);
            Save(view, Path.Combine(outDir, $"drill3d_{preset.ToLowerInvariant()}.png"));
        }

        view.SetPreset("Iso");
        view.ColourBy = Drill3DColourMode.Charge;
        Save(view, Path.Combine(outDir, "drill3d_iso_charge.png"));
        view.SetPreset("Side");
        Save(view, Path.Combine(outDir, "drill3d_side_charge.png"));
        view.SetPreset("Iso");
        view.ColourBy = Drill3DColourMode.Delay;
        Save(view, Path.Combine(outDir, "drill3d_iso_delay.png"));
        // Wedge (V-cut): the angled cut holes must read correctly in Side and Iso.
        DesignInput wedgeInput = MainForm.CreateDemoReadyInput();
        wedgeInput.CutMethod = CutMethod.Wedge;
        wedgeInput.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
        view.LoadDesign(DesignEngine.Calculate(wedgeInput));
        view.ColourBy = Drill3DColourMode.Group;
        foreach (string preset in new[] { "Side", "Iso", "Top" })
        {
            view.SetPreset(preset);
            Save(view, Path.Combine(outDir, $"drill3d_wedge_{preset.ToLowerInvariant()}.png"));
        }
        Console.WriteLine($"cam dist {view.Camera.Distance} target {view.Camera.Target} eye {view.Camera.Eye} bounds {view.Scene.BoundsMin} {view.Scene.BoundsMax}");
        Console.WriteLine($"3D smoke OK: {view.Scene.Collars.Count} holes, {view.Scene.Segments.Count} segments, PNGs in {outDir}");
    }

    private static void Save(Drill3DViewControl view, string path)
    {
        using Bitmap bmp = view.RenderToBitmap(1600, 1000);
        bmp.Save(path, ImageFormat.Png);
        if (new FileInfo(path).Length < 5000) throw new InvalidOperationException("3D smoke failed: PNG too small: " + path);
    }
}
