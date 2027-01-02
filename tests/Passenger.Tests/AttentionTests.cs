using System.Runtime.InteropServices;
using Passenger.App;
using Passenger.App.Godot;

namespace Passenger.Tests;

/// <summary>What Passenger asks of an X server for the person's attention, read back from the window as a window manager reads
/// it. The server is Xvfb's, drawing to memory; without it the test skips.</summary>
[Collection(Beside.Name)]
public sealed partial class AttentionTests
{
    private const string Library = "libX11.so.6";

    /// <summary>XWMHints' InputHint and XUrgencyHint.</summary>
    private const long TakesKeys = 1, Urgent = 1L << 8;

    [Fact]
    public async Task A_window_asks_with_the_urgency_hint_whether_or_not_it_has_hints_of_its_own_and_takes_it_back()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The urgency hint is X11's, which Passenger draws on under Linux alone");
        string? name = await VirtualDisplays.OpenAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(name is null, "Xvfb is not installed, so no X server draws to memory here");
        AsksAndTakesBack(name);
    }

    private static unsafe void AsksAndTakesBack(string server)
    {
        nint display = XOpenDisplay(server);
        Assert.True(display != 0, $"No X server could be opened at {server}");
        nint window = XCreateSimpleWindow(display, XDefaultRootWindow(display), 0, 0, 100, 100, 0, 0, 0);
        try
        {
            Assert.True(Hints(display, window) is null, "A new window has hints already, so the case of Avalonia's windows, which have none, isn't tried");
            Assert.True(Attention.SetUrgency(display, window, true), "The window was given no hints");
            Assert.True(Hints(display, window) == Urgent, "A window with no hints of its own asks for nobody: GNOME shows no notice of a stop behind another window");
            Assert.True(Attention.SetUrgency(display, window, false), "The window's hints could not be taken back");
            Assert.True(Hints(display, window) == 0, "The window asks still once the person came to it");

            long* own = (long*)XAllocWMHints();
            *own = TakesKeys;
            XSetWMHints(display, window, (nint)own);
            XFree((nint)own);
            Assert.True(Attention.SetUrgency(display, window, true) && Hints(display, window) == (TakesKeys | Urgent), "Asking lost what the window's hints said before");
            Assert.True(Attention.SetUrgency(display, window, false) && Hints(display, window) == TakesKeys, "Taking the request back lost what the window's hints said before");
        }
        finally
        {
            XDestroyWindow(display, window);
            XCloseDisplay(display);
        }
    }

    /// <summary>The flags of a window's hints; null where it has none.</summary>
    private static unsafe long? Hints(nint display, nint window)
    {
        long* hints = (long*)XGetWMHints(display, window);
        if (hints is null)
        {
            return null;
        }
        long flags = *hints;
        XFree((nint)hints);
        return flags;
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XOpenDisplay(string name);

    [LibraryImport(Library)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(Library)]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport(Library)]
    private static partial nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nuint borderColour, nuint background);

    [LibraryImport(Library)]
    private static partial int XDestroyWindow(nint display, nint window);

    [LibraryImport(Library)]
    private static partial nint XAllocWMHints();

    [LibraryImport(Library)]
    private static partial nint XGetWMHints(nint display, nint window);

    [LibraryImport(Library)]
    private static partial int XSetWMHints(nint display, nint window, nint hints);

    [LibraryImport(Library)]
    private static partial int XFree(nint data);
}
