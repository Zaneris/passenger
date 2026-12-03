using System.Globalization;

namespace Passenger.App.Debugging;

/// <summary>The values a debugged program's stops read, to mark those a step changed: each value read at a stop (a row of
/// Variables or a hover card, a value after a line) kept by its frame and the C# that reaches it, and set against what the
/// same expression read in the same frame at the stop before. A frame is known by its thread, its place from the stack's
/// foot and its method (<see cref="FrameOf"/>), so a step into a call, or a recursion's next frame, compares with nothing.</summary>
public sealed class ChangedValues
{
    /// <summary>What the stop before read, by frame and expression.</summary>
    private Dictionary<(string Frame, string Expression), string> before = [];

    /// <summary>What this stop has read so far, by frame and expression.</summary>
    private Dictionary<(string Frame, string Expression), string> now = [];

    /// <summary>The stop <see cref="now"/> is of, as the session counts its stops.</summary>
    private int stop;

    /// <summary>Whether a value read at a stop differs from what its expression read in its frame at the stop just before
    /// it; kept as this stop's, for the next.</summary>
    public bool Changed(int at, string frame, string expression, string value)
    {
        if (at != stop)
        {
            before = at == stop + 1 ? now : [];
            now = [];
            stop = at;
        }
        now[(frame, expression)] = value;
        return before.TryGetValue((frame, expression), out string? was) && was != value;
    }

    /// <summary>A frame as its values are kept: its thread, how far it stands from the stack's foot, and its method.</summary>
    public static string FrameOf(int thread, int fromFoot, string method) => string.Create(CultureInfo.InvariantCulture, $"{thread}:{fromFoot}:{method}");
}
