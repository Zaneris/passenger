using System.Text.Json.Nodes;
using Passenger.App.State;

namespace Passenger.App.Docking;

/// <summary>Where each tool window was and whether it was open, and the areas' sizes: the person's one layout, kept in
/// the store as each window changed it and opened by every folder. Only the window a person uses keeps it; a headless IDE
/// (a screenshot, an agent's, a test's) starts on the defaults and keeps nothing.</summary>
public sealed record DockLayout : IStateDocument<DockLayout>
{
    /// <summary>The widest an area is kept, past any screen: a size beyond it is the default's.</summary>
    private const double LargestArea = 10000;

    public Dictionary<string, DockedWindow> Windows { get; init; } = [];
    public double LeftWidth { get; init; }
    public double RightWidth { get; init; }
    public double BottomHeight { get; init; }

    /// <summary>The areas' sizes in the wide layout (<see cref="DockHost.IsWide"/>), or null where it has never stood
    /// apart and takes the sizes above.</summary>
    public AreaSizes? Wide { get; init; }

    /// <summary>Whether an earlier version kept it, whose bar had every window's icon from the first
    /// (<see cref="DockedWindow.Came"/>).</summary>
    internal bool IsEarlier => Windows.Values.Any(w => w.Came is null);

    /// <summary>Whether the person arranged its bar, or may have: put a window where it stands or took one off by hand, or the
    /// version that kept it did not say. A window open, or an area sized, arranges none.</summary>
    internal bool ArrangesBar => Windows.Values.Any(w => (w.PlacedByHand, w.ClosedByHand) != (false, false));

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>A window placed where this build has no place (a later build's) stays where it was added, one in a mode it
    /// does not have is docked, and a size or a window's bounds out of reach are the defaults'.</summary>
    public DockLayout Clamped() => this with
    {
        Windows = (Windows ?? []).Where(w => w.Value is { } placed && Enum.IsDefined(placed.Anchor))
            .ToDictionary(w => w.Key, w => w.Value with
            {
                Order = Math.Max(0, w.Value.Order),
                Mode = Enum.IsDefined(w.Value.Mode) ? w.Value.Mode : ToolMode.Docked,
                Bounds = w.Value.Bounds is [_, _, > 0, > 0] ? w.Value.Bounds : null,
            }),
        LeftWidth = Size(LeftWidth),
        RightWidth = Size(RightWidth),
        BottomHeight = Size(BottomHeight),
        Wide = Wide is { } wide ? new AreaSizes(Size(wide.LeftWidth), Size(wide.RightWidth), Size(wide.BottomHeight)) : null,
    };

    private static double Size(double value) => value is >= 0 and <= LargestArea ? value : 0;
}

/// <summary>The side areas' widths and the bottom area's height, as one of the layouts keeps them.</summary>
public sealed record AreaSizes(double LeftWidth, double RightWidth, double BottomHeight);

/// <summary>One tool window's place: its anchor, its order among that anchor's buttons, and whether it was open.</summary>
public sealed record DockedWindow(ToolAnchor Anchor, int Order, bool Shown)
{
    public ToolMode Mode { get; init; }

    /// <summary>A floating or windowed one's window, in screen pixels.</summary>
    public int[]? Bounds { get; init; }

    /// <summary>Closed off its stripe, until it is opened again.</summary>
    public bool Closed { get; init; }

    /// <summary>Whether a window that waits for its first use has come to its stripe (<see cref="ToolWindow.Came"/>); null as an
    /// earlier version kept it, whose windows all stood there until the person closed them.</summary>
    public bool? Came { get; init; }

    /// <summary>Shown once by itself as what it serves first came, never again in this layout.</summary>
    public bool Offered { get; init; }

    /// <summary>Put where it stands by hand, so no theme's default moves it (<see cref="ToolWindow.PlacedByHand"/>); null as
    /// an earlier version kept it, which did not say.</summary>
    public bool? PlacedByHand { get; init; }

    /// <summary>Opened or hidden by hand (<see cref="ToolWindow.OpenedByHand"/>); null as an earlier version kept it.</summary>
    public bool? OpenedByHand { get; init; }

    /// <summary>Closed off its stripe or put back by hand (<see cref="ToolWindow.ClosedByHand"/>); null as an earlier version
    /// kept it.</summary>
    public bool? ClosedByHand { get; init; }
}
