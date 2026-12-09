using System.Reflection;

namespace NepalBlastDesigner.Core;

/// <summary>INF-26: the one place that knows which build this is. Used by the title bar, About, the crash log and every output.</summary>
public static class BuildInfo
{
    private static readonly string Informational =
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Product version, for example "0.9.0-beta.1".</summary>
    public static string Version { get; } = Informational.Split('+')[0];

    /// <summary>First seven characters of the git commit, or "unknown" when the build had no repository.</summary>
    public static string Commit { get; } = ShortCommit(Informational);

    /// <summary>The vNNN of the published folder, or "dev" for a build that was not published by the release script.</summary>
    public static string BuildId { get; } =
        typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildId")?.Value ?? "dev";

    /// <summary>For example "RoundCAD 0.9.0-beta.1 (build v188, f604a41)".</summary>
    public static string Display { get; } = $"{Branding.ProductName} {Version} (build {BuildId}, {Commit})";

    private static string ShortCommit(string informational)
    {
        int plus = informational.IndexOf('+');
        string commit = plus < 0 ? "" : informational[(plus + 1)..];
        return commit.Length == 0 ? "unknown" : commit[..Math.Min(7, commit.Length)];
    }
}
