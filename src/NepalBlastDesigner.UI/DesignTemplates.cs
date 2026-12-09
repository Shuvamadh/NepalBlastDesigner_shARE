using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

public sealed record DesignTemplate(
    string Name,
    string Description,
    DesignInput Input,
    bool IsBuiltIn = false,
    string? FilePath = null);

public static class DesignTemplates
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    // Lazily built once; NepalStandardsCatalog.ExplosivePresets() is cheap.
    public static IReadOnlyList<DesignTemplate> BuiltIn { get; } = BuildBuiltIn();

    public static string GetUserTemplatesFolder() => NepalBlastDesigner.Data.AppPaths.TemplatesFolder;

    /// <summary>User templates; a file that cannot be read is logged and reported in <paramref name="problems"/>.</summary>
    public static List<DesignTemplate> LoadUserTemplates(out List<string> problems)
    {
        problems = [];
        string folder = GetUserTemplatesFolder();
        if (!Directory.Exists(folder)) return [];
        List<DesignTemplate> list = [];
        foreach (string file in Directory.GetFiles(folder, "*.nbtpl"))
        {
            try
            {
                SavedTemplate saved = JsonSerializer.Deserialize<SavedTemplate>(File.ReadAllText(file), JsonOptions)
                    ?? throw new JsonException("The file is empty.");
                if (saved.Name is null || saved.Input is null) throw new JsonException("The file is not a template.");
                list.Add(new DesignTemplate(saved.Name, saved.Description ?? "", saved.Input, IsBuiltIn: false, file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                CrashLog.Write(ex);
                problems.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }
        return list;
    }

    /// <summary>Writes a template file. Throws when it cannot be written; the caller tells the user.</summary>
    public static void SaveUserTemplate(string name, string description, DesignInput input)
    {
        string folder = GetUserTemplatesFolder();
        Directory.CreateDirectory(folder);
        string slug = new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ')
                                     .Take(40).ToArray())
                         .Trim()
                         .Replace(' ', '_');
        string file = Path.Combine(folder, $"{slug}_{DateTime.Now:yyyyMMdd_HHmmss}.nbtpl");
        File.WriteAllText(file, JsonSerializer.Serialize(new SavedTemplate(name, description, input), JsonOptions));
    }

    // --- Private helpers ---

    private sealed record SavedTemplate(string Name, string Description, DesignInput Input);

    private static IReadOnlyList<DesignTemplate> BuildBuiltIn()
    {
        // Use the standard Nepal 32 mm emulsion preset (DoED Table 3-28 mid-range values).
        ExplosiveProduct emul32 = NepalStandardsCatalog.ExplosivePresets()
                                      .First(p => p.CartridgeDiameter == 32);

        return
        [
            // 1 — Headrace tunnel (most common Nepal hydropower section)
            new(
                "Headrace tunnel — 4.5 m horseshoe, medium rock",
                "4.5 m × 4.5 m horseshoe section, 3.0 m advance, medium blastability " +
                "(mixed gneiss/phyllite). Standard Nepal hydropower headrace profile. " +
                "Parallel cut (NTNU), emulsion 32 mm.",
                new DesignInput
                {
                    ProjectName    = "Headrace Tunnel",
                    TunnelName     = "Headrace",
                    GeometryType   = GeometryType.HorseshoeTunnel,
                    Width          = 4.5,
                    Height         = 4.5,
                    Advance        = 3.0,
                    SprClass       = SprBlastability.Medium,
                    RockMassQualityBasis = RockBasis.Blastability, // ENG-28: the class above is the engineer's choice and drives the design
                    BlastDesignMethod = BlastDesignMethod.NTNU,
                    CutMethod      = CutMethod.BurnParallel,
                    HoleDiameter   = 45,
                    EmptyHoleDiameter = 102,
                    MaxPracticalDepth = 4.5,
                    UCS            = 50,
                    Groundwater    = GroundwaterCondition.Damp,
                    ExplosiveSnapshot = emul32,
                    DetonatorSystem   = DetonatorSystem.NonElectric,
                },
                IsBuiltIn: true),

            // 2 — Access adit (short-round, V-cut)
            new(
                "Adit — 3.8 m inverted-D, medium rock, V-cut",
                "3.8 m × 3.8 m inverted-D section, 1.8 m advance (V-cut limit ≤ 0.5 W). " +
                "Typical short-round access adit or drainage drive. " +
                "V-cut (Holmberg/Langefors), emulsion 32 mm.",
                new DesignInput
                {
                    ProjectName    = "Access Adit",
                    TunnelName     = "Adit",
                    GeometryType   = GeometryType.DShapeTunnel,
                    Width          = 3.8,
                    Height         = 3.8,
                    Advance        = 1.8,
                    SprClass       = SprBlastability.Medium,
                    RockMassQualityBasis = RockBasis.Blastability, // ENG-28: the class above is the engineer's choice and drives the design
                    BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
                    CutMethod      = CutMethod.Wedge,
                    HoleDiameter   = 45,
                    MaxPracticalDepth = 4.0,
                    UCS            = 50,
                    Groundwater    = GroundwaterCondition.Damp,
                    ExplosiveSnapshot = emul32,
                    DetonatorSystem   = DetonatorSystem.NonElectric,
                },
                IsBuiltIn: true),

            // 3 — Large powerhouse cavern heading (hard rock, high charge demand)
            new(
                "Powerhouse cavern heading — 10 m horseshoe, hard rock",
                "10 m × 8 m horseshoe section, 4.0 m advance. Hard/competent rock " +
                "(granite/gneiss — Poor blastability = high charge demand in NTNU). " +
                "Large Nepal hydropower powerhouse approach. Parallel cut (NTNU), emulsion 32 mm.",
                new DesignInput
                {
                    ProjectName    = "Powerhouse Cavern",
                    TunnelName     = "Powerhouse heading",
                    GeometryType   = GeometryType.HorseshoeTunnel,
                    Width          = 10.0,
                    Height         = 8.0,
                    Advance        = 4.0,
                    SprClass       = SprBlastability.Poor, // granite/gneiss = high charge demand
                    RockMassQualityBasis = RockBasis.Blastability, // ENG-28: the class above is the engineer's choice and drives the design
                    QValue         = 0, RMR = 0, // ENG-28: not logged, so nothing contradicts the chosen blastability class
                    BlastDesignMethod = BlastDesignMethod.NTNU,
                    CutMethod      = CutMethod.BurnParallel,
                    HoleDiameter   = 45,
                    EmptyHoleDiameter = 102,
                    MaxPracticalDepth = 5.0,
                    UCS            = 80,
                    Groundwater    = GroundwaterCondition.Damp,
                    ExplosiveSnapshot = emul32,
                    DetonatorSystem   = DetonatorSystem.NonElectric,
                },
                IsBuiltIn: true),

            // 4 — Small pilot / drainage (soft/fractured rock, V-cut)
            new(
                "Small pilot / drainage — 3 m circular, weak rock, V-cut",
                "3 m × 3 m circular section, 1.5 m advance (V-cut limit). Weak/fractured rock " +
                "(phyllite/schist — Good blastability = low charge demand in NTNU). " +
                "Small pilot heading or drainage tunnel. V-cut (Holmberg/Langefors), emulsion 32 mm.",
                new DesignInput
                {
                    ProjectName    = "Drainage Tunnel",
                    TunnelName     = "Pilot / drainage",
                    GeometryType   = GeometryType.CircularTunnel,
                    Width          = 3.0,
                    Height         = 3.0,
                    Advance        = 1.5,
                    SprClass       = SprBlastability.Good, // phyllite/schist = low charge demand
                    RockMassQualityBasis = RockBasis.Blastability, // ENG-28: the class above is the engineer's choice and drives the design
                    QValue         = 0, RMR = 0, // ENG-28: not logged, so nothing contradicts the chosen blastability class
                    BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
                    CutMethod      = CutMethod.Wedge,
                    HoleDiameter   = 45,
                    MaxPracticalDepth = 4.0,
                    UCS            = 25,
                    Groundwater    = GroundwaterCondition.Damp,
                    ExplosiveSnapshot = emul32,
                    DetonatorSystem   = DetonatorSystem.NonElectric,
                },
                IsBuiltIn: true),
        ];
    }
}
