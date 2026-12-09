namespace NepalBlastDesigner.Core;

/// <summary>
/// ENG-28: the values of <see cref="DesignInput.RockMassQualityBasis"/>. The basis says which rock input
/// governs the charge demand; the others are only checked against it. The empty string is a legacy
/// project file (resolution order: class, Q, RMR).
/// </summary>
public static class RockBasis
{
    public const string Legacy = "";
    public const string Q = "Q";
    public const string Rmr = "RMR";
    public const string Direct = "Direct";
    public const string Blastability = "Blastability";

    public static readonly string[] All = [Legacy, Q, Rmr, Direct, Blastability];

    public static bool IsKnown(string? basis) => Array.IndexOf(All, basis ?? "") >= 0;
}
