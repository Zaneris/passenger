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

/// <summary>A source whose elements are a game engine's scene's nodes (a Godot game's, a Unity Editor's Play mode): each
/// chosen in the tree alone, with its properties alone shown, never styles or layout.</summary>
public interface ILiveScene : ILiveTreeSource;

/// <summary>A game whose loop the Live Visual Tree holds at its frame and runs a frame at a time, the debugger not breaking
/// in, and whose audio Mute Game Audio mutes while it plays on: a Godot game, a Unity Editor's Play mode. Events on the UI
/// thread.</summary>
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
}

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
