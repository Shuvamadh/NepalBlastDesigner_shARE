using System.Text.Json;
using System.Text.Json.Serialization;

namespace NepalBlastDesigner.Core;

/// <summary>The one JSON configuration for everything that is stored or cloned (DAT-3): the .nbdproj
/// and .nbddb stores, the DesignInput / BlastDesign deep clones and the design snapshots.
/// Enums are written as names, so a file stays readable and survives an enum being reordered.
/// JsonStringEnumConverter still reads integers, so files written before 1.6 (numeric enums) load
/// with the same values. NaN and Infinity are written and read as named literals.</summary>
public static class ProjectJson
{
    /// <summary>Compact form: SQLite rows and in-memory clones.</summary>
    public static JsonSerializerOptions Options { get; } = Create(indented: false);

    /// <summary>Same settings, indented: the .nbdproj file.</summary>
    public static JsonSerializerOptions IndentedOptions { get; } = Create(indented: true);

    private static JsonSerializerOptions Create(bool indented)
    {
        JsonSerializerOptions options = new()
        {
            WriteIndented = indented,
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    /// <summary>Deep copy through JSON. Fails loudly rather than returning the source, so a caller
    /// never mutates the original by mistake.</summary>
    public static T DeepClone<T>(T source) where T : class =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(source, Options), Options)
            ?? throw new InvalidOperationException($"Failed to deep-clone {typeof(T).Name}.");
}
