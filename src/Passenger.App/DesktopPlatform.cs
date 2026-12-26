using System.Diagnostics;
using Avalonia;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The platform a person's Passenger draws its windows on: the system's own, as Avalonia detects it, with the
/// options its windows take on X11 (<see cref="X11"/>) and on Windows (<see cref="Win32"/>). Every AppBuilder that shows a
/// window takes it, as one nobody sees takes <see cref="HeadlessPlatform"/>.</summary>
public static class DesktopPlatform
{
    public static AppBuilder UseDesktopPlatform(this AppBuilder builder)
    {
        string? unshown = null;
        if (OperatingSystem.IsWindows())
        {
            using Process self = Process.GetCurrentProcess();
            unshown = Unshown(self.SessionId, Environment.UserInteractive);
        }
        if (unshown is not null)
        {
            IdeErrors.Write($"Drawing by software: {unshown}, so no GPU surface can be made for a window there");
        }
        return builder.UsePlatformDetect().With(X11()).With(Win32(unshown)).AfterPlatformServicesSetup(_ =>
        {
            if (ComposedKeys.Keep() is { } why)
            {
                IdeErrors.Write(why);
            }
        }).WithSystemTheme();
    }

    /// <summary>X11's options: a window extended into its frame, for the merged title bar (TitleBars), and on the software
    /// path each window's framebuffer kept from frame to frame, a bitmap of the window's size in pixels, so a frame draws
    /// only what changed and allocates no framebuffer of its own.</summary>
    public static X11PlatformOptions X11() =>
#pragma warning disable AVALONIA_X11_CSD // X11 extends a window into its frame only with this on: the merged title bar (TitleBars).
        new() { EnableDrawnDecorations = true, UseRetainedFramebuffer = true };
#pragma warning restore AVALONIA_X11_CSD

    /// <summary>Windows' options: Avalonia's own, but where the session shows no window (<see cref="Unshown"/>) its software
    /// renderer alone, as a GPU device starts there but no window's surface can be made, and a GPU path once started is
    /// never left for software.</summary>
    public static Win32PlatformOptions Win32(string? unshown) =>
        unshown is null ? new() : new() { RenderingMode = [Win32RenderingMode.Software] };

    /// <summary>Why a Windows process's session shows no window, in the log's words: session 0, or a window station with no
    /// display (a scheduled task's or a service's, run with nobody signed in); null where its windows are shown.</summary>
    public static string? Unshown(int session, bool interactive) =>
        session == 0 ? "this process runs in Windows' session 0, which shows no window"
        : !interactive ? "this process's window station has no display, as a scheduled task's or a service's run with nobody signed in"
        : null;
}
