using System.Runtime.CompilerServices;

// VAL-1: marks a registered test as known-failing until a named ticket lands. The runner runs it and
// prints its output; a failure counts as XFAIL (does not fail the run), an unexpected pass prints XPASS.
internal static class KnownFailing
{
    private static readonly ConditionalWeakTable<Action, string> Tickets = new();

    /// <summary>Wraps <paramref name="test"/> so the runner treats it as KnownFailing("<paramref name="ticket"/>").</summary>
    public static Action Register(string ticket, Action test)
    {
        Action wrapped = () => test();
        Tickets.Add(wrapped, ticket);
        return wrapped;
    }

    public static string? TicketOf(Action test) => Tickets.TryGetValue(test, out string? ticket) ? ticket : null;
}
