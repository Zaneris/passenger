using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.App.LiveTree;

/// <summary>What the Live Visual Tree shows a running program's tree from: an Avalonia or WPF app's inspector
/// (<see cref="LiveApp"/>), a Godot game's remote debug connection (<see cref="Godot.GodotGame"/>), or a Unity Editor's Play
/// mode through Passenger's package (<see cref="Unity.UnityPlayMode"/>). Its state, name,
/// framework and process, its tree, and an element's details; events on the UI thread.</summary>
public interface ILiveTreeSource
{
    /// <summary>Its run configuration's name.</summary>
    string Name { get; }

    LiveAppState State { get; }

    /// <summary>Why it was refused, once it was.</summary>
    Words? Problem { get; }

    int? ProcessId { get; }

    /// <summary>What it runs on, as the window's status line says it once it is up.</summary>
    string Framework { get; }

    event EventHandler? StateChanged;

    /// <summary>Its tree changed: elements came or went.</summary>
    event EventHandler? TreeChanged;

    Task<AppTree> TreeAsync();

    Task<ElementDetails> DetailsAsync(long element);
}

/// <summary>A source that tells what its elements say (a button's caption, a text), read for the elements asked alone, so a
/// tree of thousands costs only the rows in sight.</summary>
public interface ILiveTexts
{
    /// <summary>What each element says, a line; one that says nothing left out.</summary>
    Task<IReadOnlyDictionary<long, string>> TextsAsync(IReadOnlyList<long> elements);
}

/// <summary>A source whose elements are a game engine's scene's nodes (a Godot game's, a Unity Editor's Play mode): each
/// chosen in the tree alone, with its properties alone shown, never styles or layout.</summary>
public interface ILiveScene : ILiveTreeSource;

/// <summary>A game's loop Pause Game Loop holds and lets go where the window follows no game (<see cref="ILiveGame"/>): a Unity
/// Editor played from here through the Visual Studio Editor package alone, whose messages tell nothing back, so it stands as
/// last asked and runs no single frame.</summary>
public interface IUntoldLoop
{
    /// <summary>The name its words say it by.</summary>
    string Name { get; }

    /// <summary>Whether it was last asked to hold.</summary>
    bool Held { get; }

    /// <summary>Why Next Frame cannot run one frame of it.</summary>
    Words WhyNoStep { get; }

    /// <summary>Asks it to hold, or to go on; a <see cref="LiveAppException"/> where it cannot be asked.</summary>
    Task HoldAsync(bool held);
}

/// <summary>A game whose loop the Live Visual Tree holds at its frame and runs a frame at a time, the debugger not breaking
/// in, whose audio Mute Game Audio mutes while it plays on, and in which Select Element picks an element by a click and
/// outlines the one chosen: a Godot game, a Unity Editor's Play mode. Events on the UI thread.</summary>
public interface ILiveGame : ILiveScene
{
    /// <summary>Why its loop is not Passenger's to hold now (the editor playing it holds it), or null.</summary>
    Words? EditorHolds { get; }

    /// <summary>Whether its loop is held at its frame.</summary>
    bool LoopHeld { get; }

    /// <summary>Its loop was held or let go, or its frames counted.</summary>
    event EventHandler? LoopChanged;

    /// <summary>Holds its loop at the frame it is at, or lets it go on: the frames it has run then, where it can say.</summary>
    Task<long?> HoldLoopAsync(bool held);

    /// <summary>Runs one frame of its loop held, held again after it: the frames it has run then.</summary>
    Task<long> StepAsync();

    /// <summary>Whether its audio is muted, the game playing on silent.</summary>
    bool AudioMuted { get; }

    /// <summary>Its audio was muted or let play.</summary>
    event EventHandler? AudioChanged;

    /// <summary>Mutes its audio, or lets it play, done once the game is told.</summary>
    Task MuteAudioAsync(bool muted);

    /// <summary>Whether a click in it picks an element now, as Select Element asked, rather than reaching the game.</summary>
    bool Picking { get; }

    /// <summary>The picks heard so far: an agent's click compares it before and after.</summary>
    int Picks { get; }

    /// <summary>The element the last pick found; null for none, or before a pick.</summary>
    LivePick? LastPicked { get; }

    /// <summary>A click in it picked an element, or none there (null), while it picked; one element a pick, after which the
    /// game takes its own input again, as it does not after a click that picked none.</summary>
    event EventHandler<LivePick?>? ElementPicked;

    /// <summary>Has a click in it pick an element, among its 3D ones where <paramref name="in3D"/> and it picks those apart, or
    /// takes picking off; the element picked outlined in <paramref name="outline"/>'s colour (red, green, blue from 0 to 1).</summary>
    Task PickAsync(bool on, bool in3D, (double Red, double Green, double Blue) outline);

    /// <summary>Outlines an element in it as one picked is, or takes the outline away (null).</summary>
    Task OutlineAsync(long? element, (double Red, double Green, double Blue) outline);

    /// <summary>What Select Element on says to do in it, picking among its 3D elements where <paramref name="in3D"/>.</summary>
    Words PickHow(bool in3D);

    /// <summary>What a click that picked nothing says.</summary>
    Words NothingPicked { get; }

    /// <summary>Why a click that picked nothing found none there, once it looked at the point; null where it cannot say.</summary>
    Task<Words?> MissedAsync();
}

/// <summary>An element a click in a game picked: its id in the game's tree and its type.</summary>
public sealed record LivePick(long Id, string Type);

/// <summary>A source whose elements' properties can be set as it runs, from the text the person types.</summary>
public interface ILiveTreeValues
{
    /// <summary>Why a property shown cannot be set, or null when it can.</summary>
    Words? WhyNotSet(long element, PropertyValue value);

    /// <summary>Sets a property of an element to the value a text gives, as its type reads it; throws a
    /// <see cref="LiveAppException"/> saying why it could not.</summary>
    Task SetAsync(long element, PropertyValue value, string text);
}

/// <summary>The editors a source gives the Properties page's rows in place of a value's text, where one fits its value (a
/// Godot game's colours, ranges, enums, vectors, check boxes and resources): a cell made once with each row.</summary>
public interface ILiveValueCells
{
    LiveValueCell Make();
}

/// <summary>A row's editor, in the value's column, and its note under the row in place of where the value comes from (a
/// value changed, with Keep), shown for each property the row is handed.</summary>
public abstract class LiveValueCell
{
    public abstract Avalonia.Controls.Control Editor { get; }

    public abstract Avalonia.Controls.Control Note { get; }

    /// <summary>Shows a property of an element: whether the editor takes the place of the value's text, and whether the note
    /// takes the place of its source.</summary>
    public abstract (bool Edits, bool Notes) Show(long element, PropertyValue value);
}

/// <summary>A game whose engine's counters the Live Visual Tree says on its line under the buttons and charts (its
/// monitors): a Godot game's, which it sends each second, a Unity Editor's Play mode's, read each second while the window
/// shows them. Events on the UI thread.</summary>
public interface IMonitoredGame : ILiveGame
{
    /// <summary>The frames its loop has run, once counted.</summary>
    long? Frame { get; }

    /// <summary>Its counters in a line of words, as last read; null before.</summary>
    Words? MonitorsSaid { get; }

    /// <summary>Its counters as last read, as readings a chart takes; none before.</summary>
    IReadOnlyList<Passenger.Profiler.MetricReading> MonitorReadings { get; }

    /// <summary>Its counters came, about once a second.</summary>
    event EventHandler? MonitorsChanged;

    /// <summary>What its charts say before its first counters come, and once they have: how they come.</summary>
    (Words Waiting, Words Coming) MonitorsCome { get; }

    /// <summary>Whether the window shows its counters: a game read only while they show is read from now, or no longer; one
    /// that sends its own sends them regardless.</summary>
    void ShowMonitors(bool shown);
}
