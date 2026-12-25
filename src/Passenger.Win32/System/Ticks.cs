using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>The time as Windows counts it for its messages and its programs: milliseconds since some start, round again past 32
/// bits.</summary>
internal static class Ticks
{
    private static readonly long Second = Stopwatch.Frequency / 1000;

    public static uint Now => (uint)Whole;

    /// <summary>The same, which never comes round.</summary>
    public static long Whole => Stopwatch.GetTimestamp() / Second;
}
