namespace NepalBlastDesigner.UI;

internal enum DesignPhase
{
    Profile = 1,
    Rock = 2,
    Pattern = 3,
    Charging = 4,
    Timing = 5,
    RoundSheet = 6
}

internal static class DesignPhaseExtensions
{
    public static string DisplayName(this DesignPhase phase) => phase switch
    {
        DesignPhase.Profile => "Profile",
        DesignPhase.Rock => "Rock",
        DesignPhase.Pattern => "Pattern",
        DesignPhase.Charging => "Charging",
        DesignPhase.Timing => "Timing",
        DesignPhase.RoundSheet => "Round Sheet",
        _ => phase.ToString()
    };
}
