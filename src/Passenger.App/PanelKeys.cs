using Avalonia.Controls;

namespace Passenger.App;

/// <summary>Gives the system's panel for files the keys as it comes up on Linux. A window manager gives a new window the keys only where a
/// person used its program after the one in front, by the times both keep; the panel's keeps that of the panel before, so from the second on
/// it came up in front without them, and what was typed went nowhere (#3713). Shared with Passenger.FormsWindows.</summary>
public static class PanelKeys
{
    /// <summary>The window of X11 a panel is asked over; none elsewhere, where the panel has the keys.</summary>
    public static nint Over(TopLevel window) => OperatingSystem.IsLinux() && window.TryGetPlatformHandle() is { HandleDescriptor: "XID", Handle: var handle } ? handle : 0;

    /// <summary>Asks with a panel over a window, which is followed until the panel is there.</summary>
    public static async Task<T> AskAsync<T>(nint over, Func<Task<T>> ask)
    {
        if (over == 0)
        {
            return await ask();
        }
        using CancellationTokenSource ended = new();
        Task follows = FollowAsync(over, ended.Token);
        try
        {
            return await ask();
        }
        finally
        {
            await ended.CancelAsync();
            await follows;
        }
    }

    /// <summary>Looks for the first window over ours that was not there before, and gives it the keys where ours still has them: a person who has
    /// gone to another program meanwhile keeps that.</summary>
    private static async Task FollowAsync(nint over, CancellationToken ended)
    {
        TimeSpan between = TimeSpan.FromMilliseconds(50);
        const int Most = 200;
        nint display = 0;
        try
        {
            display = Xlib.OpenDisplay(0);
            if (display == 0)
            {
                return;
            }
            HashSet<nint> before = [.. Panels(display, over)];
            for (int i = 0; i < Most; i++)
            {
                await Task.Delay(between, ended);
                if (Panels(display, over).FirstOrDefault(window => !before.Contains(window)) is var panel and not 0)
                {
                    if (Windows(display, "_NET_ACTIVE_WINDOW") is [var front, ..] && front == over)
                    {
                        Activate(display, panel, over);
                    }
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The panel was answered, or never came.
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // No X11 here, so no window of its is followed.
        }
        finally
        {
            if (display != 0)
            {
                Xlib.CloseDisplay(display);
            }
        }
    }

    private static nint[] Panels(nint display, nint over) => [.. Windows(display, "_NET_CLIENT_LIST").Where(window => Xlib.GetTransientForHint(display, window, out nint parent) != 0 && parent == over)];

    /// <summary>The windows a property of the screen's names, as window managers keep them.</summary>
    private static unsafe nint[] Windows(nint display, string property)
    {
        const nint Window = 33, MostLongs = 4096;
        const int Whole = 32;
        if (Xlib.GetWindowProperty(display, Xlib.DefaultRootWindow(display), Xlib.InternAtom(display, property, 0), 0, MostLongs, 0, Window, out _, out int format, out nuint count, out _, out nint data) != 0 || data == 0)
        {
            return [];
        }
        try
        {
            return format == Whole ? new ReadOnlySpan<nint>((void*)data, (int)count).ToArray() : [];
        }
        finally
        {
            Xlib.Free(data);
        }
    }

    /// <summary>Asks the window manager for it, as a program does for its own; with no time given it is as of now.</summary>
    private static void Activate(nint display, nint panel, nint over)
    {
        const int ClientMessage = 33, Whole = 32;
        const long SubstructureNotify = 1 << 19, SubstructureRedirect = 1 << 20;
        Xlib.ClientMessage message = new()
        {
            Type = ClientMessage, SendEvent = 1, Display = display, Window = panel, MessageType = Xlib.InternAtom(display, "_NET_ACTIVE_WINDOW", 0), Format = Whole, Data0 = 1, Data2 = over,
        };
        Xlib.SendEvent(display, Xlib.DefaultRootWindow(display), 0, SubstructureNotify | SubstructureRedirect, ref message);
        Xlib.Flush(display);
    }
}
