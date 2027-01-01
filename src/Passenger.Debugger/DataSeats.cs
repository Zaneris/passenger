namespace Passenger.Debugger;

/// <summary>Which places data breakpoints ask to watch get one of the processor's few debug registers.</summary>
internal static class DataSeats
{
    /// <summary>The places given a seat of so many: each already watched keeps its own, whatever its turn, then the others in the order
    /// asked. A place asked for more than once takes one.</summary>
    public static HashSet<T> Given<T>(IReadOnlyList<(T Place, bool Watched)> asked, int seats) =>
        [.. asked.Where(a => a.Watched).Concat(asked.Where(a => !a.Watched)).Select(a => a.Place).Distinct().Take(seats)];
}
