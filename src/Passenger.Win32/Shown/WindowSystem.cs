using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What shows the program's top windows to a person, as windows of the system it runs on; none where they live in memory
/// alone, drawn for whoever asks for their pictures. Each call comes from the window's own thread and never waits for the
/// system's, and what is handed over is a value or is copied before the call returns. What the system hears of a window it
/// says to <see cref="Heard"/>, from any thread.</summary>
internal abstract class WindowSystem
{
    /// <summary>The system in force, set before the program makes its first window and kept from then on.</summary>
    public static WindowSystem? It { get; set; }

    /// <summary>The screens there are, the first the main one.</summary>
    public abstract IReadOnlyList<ShownScreen> Screens { get; }

    /// <summary>Shows a window as told, or changes the one it shows to be so.</summary>
    public abstract void Put(ShownWindow window);

    /// <summary>Brings a window to the front and gives it the keys.</summary>
    public abstract void Front(nint window);

    /// <summary>A window's picture for its title bar and wherever the system lists windows; none for the system's own.</summary>
    public abstract void Icon(nint window, SKBitmap? icon);

    /// <summary>What a window shows from now on: that part of its pixels, so many of them to a unit.</summary>
    public abstract void Draw(nint window, SKBitmap pixels, SKRectI part, float scale);

    /// <summary>The mouse's look over the program's windows: one of the system's cursors by its number (IDC_), or none.</summary>
    public abstract void Cursor(int? cursor);

    public abstract void End(nint window);

    /// <summary>Asks the person for files or folders with the system's own panel over a window; the answer comes later, on any thread.</summary>
    public abstract void Ask(FilesAsked asked, Action<FilesChosen> answered);
}

/// <summary>One screen in the units windows are placed in, 96 an inch: all of it, what the system's bars leave free, and how many
/// pixels it has to a unit.</summary>
internal readonly record struct ShownScreen(Rect Whole, Rect Work, float Scale);

/// <summary>The frame the system gives a window: none, one of a fixed size, or one it is sized by.</summary>
internal enum ShownFrame
{
    None,
    Fixed,
    Sizable,
}

internal enum ShownState
{
    Normal,
    Minimized,
    Maximized,
}

/// <summary>A top window as a person sees it: where what the program draws of it stands, in units and without the system's
/// frame, and what the system's frame says and lets one do.</summary>
internal sealed record ShownWindow(nint Handle, bool IsShown, Rect Place, string Title)
{
    /// <summary>The shown window it stays in front of; zero for none.</summary>
    public nint Owner { get; init; }

    public ShownFrame Frame { get; init; }

    public ShownState State { get; init; }

    /// <summary>Whether it was shown without taking the front, as a menu or a tip is.</summary>
    public bool IsQuiet { get; init; }

    /// <summary>Whether its title bar is a tool window's, low and with nothing but a way to close it.</summary>
    public bool IsTool { get; init; }

    public bool CanMinimize { get; init; }

    public bool CanMaximize { get; init; }

    public bool CanClose { get; init; }

    /// <summary>Whether the system lists it among the windows one switches between.</summary>
    public bool IsListed { get; init; }

    public bool IsTopmost { get; init; }

    /// <summary>Whether it takes the mouse and the keys: one a modal window stands over does not.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>How much of it hides what is behind, from 0 to 1.</summary>
    public double Opacity { get; init; }

    /// <summary>The least and the most it may be sized to; zero where nothing holds it.</summary>
    public Size Least { get; init; }

    public Size Most { get; init; }
}
