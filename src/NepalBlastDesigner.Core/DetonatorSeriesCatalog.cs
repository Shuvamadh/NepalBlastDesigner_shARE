using System.Globalization;

namespace NepalBlastDesigner.Core;

/// <summary>Which half of a firing plan a series serves: short-delay (cut) or long-period (production, contour, lifters).</summary>
public enum DetonatorSeriesKind { ShortDelay, LongPeriod }

/// <summary>One detonator number of a series and its nominal firing time.</summary>
public sealed record DetonatorDelayStep(int Number, double NominalMs);

/// <summary>A named delay series: every number with its nominal time, and where the times come from.</summary>
public sealed record DetonatorSeriesDefinition(
    string Id,
    string DisplayName,
    DetonatorSeriesKind Kind,
    IReadOnlyList<DetonatorDelayStep> Steps,
    string Source)
{
    public bool IsGeneric => Id is DetonatorSeriesCatalog.GenericMsId or DetonatorSeriesCatalog.GenericLpId;
    public bool IsCustom => Id is DetonatorSeriesCatalog.CustomMsId or DetonatorSeriesCatalog.CustomLpId;

    public double? TimeOf(int number) => Steps.FirstOrDefault(s => s.Number == number)?.NominalMs;

    public override string ToString() => DisplayName;
}

/// <summary>
/// ENG-21: detonator delay series the firing plan can use, plus the parser for the delay numbers a
/// site actually has in its magazine ("site stock").
///
/// Rules (docs/TICKETS_2026-11.md ENG-21): the generic MS25/LP250 pair is the default and reproduces
/// the pre-ENG-21 times exactly; it matches no supplier. Other series are listed only with a source.
/// A supplier series that is not listed here is entered by the user as a custom series, copied from
/// the supplier datasheet or the detonator box. Never invent a series.
/// </summary>
public static class DetonatorSeriesCatalog
{
    public const string GenericMsId = "generic-ms25";
    public const string GenericLpId = "generic-lp250";
    public const string NonelMsId = "nonel-ms25";
    public const string NonelLpId = "nonel-lp100";
    public const string CustomMsId = "custom-ms";
    public const string CustomLpId = "custom-lp";

    private const int GenericCount = 60;

    public static IReadOnlyList<DetonatorSeriesDefinition> ShortDelaySeries(DesignInput? input = null) =>
    [
        GenericMs(),
        .. Shipped(DetonatorSeriesKind.ShortDelay),
        Custom(CustomMsId, DetonatorSeriesKind.ShortDelay, input?.CustomMsSeriesDefinition ?? "")
    ];

    public static IReadOnlyList<DetonatorSeriesDefinition> LongPeriodSeries(DesignInput? input = null) =>
    [
        GenericLp(),
        .. Shipped(DetonatorSeriesKind.LongPeriod),
        Custom(CustomLpId, DetonatorSeriesKind.LongPeriod, input?.CustomLpSeriesDefinition ?? "")
    ];

    // DAT-5: the named series with a source (Library/detonator_series.csv). The generic pair stays in code:
    // it is computed from the DoED-based DetonatorCatalog constants and matches no supplier.
    private static IEnumerable<DetonatorSeriesDefinition> Shipped(DetonatorSeriesKind kind) =>
        LibraryData.DetonatorSeries().Concat(UserSeries).Where(s => s.Kind == kind);

    private static IReadOnlyList<DetonatorSeriesDefinition> _userSeries = [];

    /// <summary>ENG-21 / DAT-6: series the user imported (kept in the user library file by the Data project, which sets this at
    /// start-up and after an import). They are listed after the shipped series and resolve by id like them. A project still
    /// keeps its own copy (<see cref="Pin"/>), so it opens on a machine that does not have the series.</summary>
    public static IReadOnlyList<DetonatorSeriesDefinition> UserSeries
    {
        get => _userSeries;
        set => _userSeries = value ?? [];
    }

    /// <summary>The ids no imported series may take: the shipped series, the generic pair and the custom pair.</summary>
    public static IReadOnlyCollection<string> ReservedIds() =>
        [GenericMsId, GenericLpId, CustomMsId, CustomLpId, .. LibraryData.DetonatorSeries().Select(s => s.Id)];

    // DAT-6: a series saved with the design (DesignInput.DetonatorSeriesSnapshot) governs over the library's current row.
    public static DetonatorSeriesDefinition ResolveShortDelay(DesignInput input) =>
        Snapshot(input, input.MsDetonatorSeriesId, DetonatorSeriesKind.ShortDelay)
        ?? ShortDelaySeries(input).FirstOrDefault(s => s.Id.Equals(input.MsDetonatorSeriesId, StringComparison.OrdinalIgnoreCase))
        ?? GenericMs();

    public static DetonatorSeriesDefinition ResolveLongPeriod(DesignInput input) =>
        Snapshot(input, input.LpDetonatorSeriesId, DetonatorSeriesKind.LongPeriod)
        ?? LongPeriodSeries(input).FirstOrDefault(s => s.Id.Equals(input.LpDetonatorSeriesId, StringComparison.OrdinalIgnoreCase))
        ?? GenericLp();

    private static DetonatorSeriesDefinition? Snapshot(DesignInput input, string id, DetonatorSeriesKind kind) =>
        input.DetonatorSeriesSnapshot?.FirstOrDefault(s => s.Kind == kind && s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// DAT-6: stores a copy of the selected shipped MS and LP series on the input. A series already stored for the
    /// selected id is kept (so a later library update does not change it); entries for series no longer selected are
    /// dropped. The generic and custom series need no copy: the first is computed, the second lives on the input.
    /// </summary>
    public static void Pin(DesignInput input)
    {
        List<DetonatorSeriesDefinition> kept = [];
        foreach ((string id, DetonatorSeriesKind kind) in new[] { (input.MsDetonatorSeriesId, DetonatorSeriesKind.ShortDelay), (input.LpDetonatorSeriesId, DetonatorSeriesKind.LongPeriod) })
        {
            if (string.IsNullOrEmpty(id) || id is GenericMsId or GenericLpId or CustomMsId or CustomLpId) continue;
            DetonatorSeriesDefinition? def = Snapshot(input, id, kind)
                ?? Shipped(kind).FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (def is not null) kept.Add(def);
        }
        input.DetonatorSeriesSnapshot = kept;
    }

    /// <summary>True when the firing plan uses only the generic series and no site stock: today's plan, unchanged.</summary>
    public static bool IsDefaultPlan(DesignInput input) =>
        !input.UseSiteDelayStock &&
        ResolveShortDelay(input).Id == GenericMsId &&
        ResolveLongPeriod(input).Id == GenericLpId;

    private static DetonatorSeriesDefinition GenericMs() =>
        new(GenericMsId, "Generic MS, 25 ms per number (matches no supplier)", DetonatorSeriesKind.ShortDelay,
            Enumerable.Range(1, GenericCount).Select(n => new DetonatorDelayStep(n, DetonatorCatalog.ShortDelay(n).NominalTimeMs)).ToList(),
            DetonatorCatalog.Source + " - generic series, matches no supplier");

    private static DetonatorSeriesDefinition GenericLp() =>
        new(GenericLpId, "Generic LP, 500 + 250 ms per number (matches no supplier)", DetonatorSeriesKind.LongPeriod,
            Enumerable.Range(1, GenericCount).Select(n => new DetonatorDelayStep(n, DetonatorCatalog.LongPeriod(n).NominalTimeMs)).ToList(),
            DetonatorCatalog.Source + " - generic series, matches no supplier");

    private static DetonatorSeriesDefinition Custom(string id, DetonatorSeriesKind kind, string definition) =>
        new(id, kind == DetonatorSeriesKind.ShortDelay ? "Custom MS series (from my supplier datasheet)" : "Custom LP series (from my supplier datasheet)",
            kind, ParseSeriesDefinition(definition, out _),
            "User-entered series from the supplier datasheet or detonator box label - the engineer is responsible for these times");

    /// <summary>
    /// Parses "number=ms" pairs separated by commas, semicolons or new lines, e.g. "1=25, 2=50, 3=75".
    /// "number:ms" is accepted too. Unreadable parts are reported in <paramref name="errors"/>.
    /// </summary>
    public static List<DetonatorDelayStep> ParseSeriesDefinition(string? text, out List<string> errors)
    {
        errors = [];
        Dictionary<int, double> steps = [];
        foreach (string raw in Split(text))
        {
            string[] parts = raw.Split(new[] { '=', ':' }, 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 &&
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= 0 &&
                double.TryParse(parts[1].Replace("ms", "", StringComparison.OrdinalIgnoreCase).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) && ms >= 0)
            {
                if (steps.ContainsKey(number)) errors.Add($"Number {number} is listed twice.");
                steps[number] = ms;
            }
            else
            {
                errors.Add($"Cannot read '{raw}'. Write number=ms, for example 3=75.");
            }
        }
        return steps.OrderBy(p => p.Key).Select(p => new DetonatorDelayStep(p.Key, p.Value)).ToList();
    }

    /// <summary>
    /// Parses the delay numbers a site has in stock: single numbers and ranges, e.g. "1-10, 12, 15".
    /// An empty text means "nothing entered" and returns an empty set.
    /// </summary>
    public static SortedSet<int> ParseNumberSet(string? text, out List<string> errors)
    {
        errors = [];
        SortedSet<int> numbers = [];
        foreach (string raw in Split(text))
        {
            string[] range = raw.Split('-', 2, StringSplitOptions.TrimEntries);
            if (range.Length == 2 &&
                int.TryParse(range[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int from) &&
                int.TryParse(range[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int to) &&
                from >= 0 && to >= from && to - from <= 200)
            {
                for (int n = from; n <= to; n++) numbers.Add(n);
            }
            else if (range.Length == 1 && int.TryParse(range[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int single) && single >= 0)
            {
                numbers.Add(single);
            }
            else
            {
                errors.Add($"Cannot read '{raw}'. Use numbers and ranges, for example 1-10, 12, 15.");
            }
        }
        return numbers;
    }

    /// <summary>Formats a number set back to the compact range form, e.g. {1,2,3,5} -> "1-3, 5".</summary>
    public static string FormatNumberSet(IEnumerable<int> numbers)
    {
        List<int> sorted = numbers.Distinct().OrderBy(n => n).ToList();
        List<string> parts = [];
        int i = 0;
        while (i < sorted.Count)
        {
            int j = i;
            while (j + 1 < sorted.Count && sorted[j + 1] == sorted[j] + 1) j++;
            parts.Add(j > i ? $"{sorted[i]}-{sorted[j]}" : sorted[i].ToString(CultureInfo.InvariantCulture));
            i = j + 1;
        }
        return string.Join(", ", parts);
    }

    private static IEnumerable<string> Split(string? text) =>
        (text ?? "").Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
