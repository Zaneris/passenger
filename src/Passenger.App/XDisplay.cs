using Passenger.Core;

namespace Passenger.App;

/// <summary>Whether a Linux start has an X display to open its window on, asked of Xlib as Avalonia's X11 platform asks it
/// (the display DISPLAY names, opened) before that platform is set up, which ends the process on an exception where
/// none opens: a start that shows a window says the <see cref="Unreached"/> in words and ends instead
/// (<see cref="Program"/>), and an agent's relay about to start one refuses its call (<see cref="Mcp.McpProxy"/>). A
/// Passenger nobody sees needs no display, and never asks.</summary>
internal static class XDisplay
{
    /// <summary>Why no window can open here: what DISPLAY names, null where it is not set; whether a Wayland compositor
    /// is named, whose session gives an X display through Xwayland alone; whether Xlib itself is not installed.</summary>
    internal sealed record Unreached(string? Named, bool Wayland, bool NoLibrary)
    {
        /// <summary>What a person is told of it: what Passenger looked for, and what gives it a display.</summary>
        public Words Said => this switch
        {
            { NoLibrary: true } => CommandLineWords.NoXlib,
            { Named: { } display } => CommandLineWords.DisplayUnreachable(Words.Verbatim(display)),
            { Wayland: true } => CommandLineWords.NoDisplayOnWayland,
            _ => CommandLineWords.NoDisplaySet,
        };
    }

    /// <summary>Why this process can open no window, or null where its display opens, and off Linux, whose systems
    /// alone take a window's display from the environment.</summary>
    public static Unreached? Lack()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }
        string? named = Environment.GetEnvironmentVariable(NoDisplay.X11) is { Length: > 0 } display ? display : null;
        try
        {
            // As Avalonia begins, so a display opened here is opened as its own will be.
            Xlib.InitThreads();
            nint opened = Xlib.OpenDisplay(0);
            if (opened != 0)
            {
                Xlib.CloseDisplay(opened);
                return null;
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return new Unreached(named, Wayland: false, NoLibrary: true);
        }
        // The socket a Passenger nobody sees names in a compositor's place is no session's.
        bool wayland = Environment.GetEnvironmentVariable(NoDisplay.Wayland) is { Length: > 0 } socket && socket != NoDisplay.Nowhere;
        return new Unreached(named, wayland, NoLibrary: false);
    }
}
