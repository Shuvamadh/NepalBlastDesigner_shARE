using System.Globalization;

namespace NepalBlastDesigner.Core;

/// <summary>
/// INF-40: runs a block of calculation or export code with the invariant culture, so every number written into
/// <c>MethodTrace</c>, warnings and exported files reads the same on every PC ("3.30", "-0.25"), whatever the
/// Windows region (AGENTS.md: InvariantCulture for all number formatting). Use it at a public entry point:
/// <code>using InvariantCultureScope culture = InvariantCultureScope.Enter();</code>
/// The previous culture is restored on dispose, so UI code running after the call still shows the user's format.
/// Scopes nest: an inner scope restores the culture the outer scope set.
/// </summary>
public readonly struct InvariantCultureScope : IDisposable
{
    private readonly CultureInfo? _previous;

    private InvariantCultureScope(CultureInfo previous) => _previous = previous;

    public static InvariantCultureScope Enter()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        return new InvariantCultureScope(previous);
    }

    public void Dispose()
    {
        if (_previous is not null) CultureInfo.CurrentCulture = _previous;
    }
}
