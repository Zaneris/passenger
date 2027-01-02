using System.Diagnostics;
using System.Runtime.InteropServices;
using Passenger.App.Godot;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>An X server's own mouse and keyboard, moved and pressed by its XTest extension, whose events reach a program as a
/// person's do, and its windows as it has them. No window manager is asked for: a window is sized and closed as one would.</summary>
internal sealed unsafe partial class XHands(string display) : IHands
{
    private const string X = "libX11.so.6", Test = "libXtst.so.6";

    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XOpenDisplay(string name);
    [LibraryImport(X)] private static partial int XCloseDisplay(nint display);
    [LibraryImport(X)] private static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(X)] private static partial int XQueryTree(nint display, nint window, nint* root, nint* parent, nint** children, uint* count);
    [LibraryImport(X)] private static partial int XFetchName(nint display, nint window, byte** name);
    [LibraryImport(X)] private static partial int XFree(void* held);
    [LibraryImport(X)] private static partial int XGetGeometry(nint display, nint window, nint* root, int* x, int* y, uint* width, uint* height, uint* border, uint* depth);
    [LibraryImport(X)] private static partial int XGetWindowAttributes(nint display, nint window, int* into);
    [LibraryImport(X)] private static partial int XTranslateCoordinates(nint display, nint from, nint to, int x, int y, int* toX, int* toY, nint* child);
    [LibraryImport(X)] private static partial nint* XGetImage(nint display, nint window, int x, int y, uint width, uint height, nuint planes, int how);
    [LibraryImport(X)] private static partial int XFree(nint* held);
    [LibraryImport(X)] private static partial int XQueryPointer(nint display, nint window, nint* root, nint* child, int* x, int* y, int* inX, int* inY, uint* held);
    [LibraryImport(X)] private static partial int XResizeWindow(nint display, nint window, uint width, uint height);
    [LibraryImport(X)] private static partial int XSetInputFocus(nint display, nint window, int revert, nint time);
    [LibraryImport(X)] private static partial int XSync(nint display, int discard);
    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XInternAtom(nint display, string name, int only);
    [LibraryImport(X)] private static partial int XSendEvent(nint display, nint window, int propagate, nint mask, nint* e);
    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XStringToKeysym(string name);
    [LibraryImport(X)] private static partial byte XKeysymToKeycode(nint display, nint symbol);
    [LibraryImport(Test)] private static partial int XTestFakeMotionEvent(nint display, int screen, int x, int y, nuint delay);
    [LibraryImport(Test)] private static partial int XTestFakeButtonEvent(nint display, uint button, int down, nuint delay);
    [LibraryImport(Test)] private static partial int XTestFakeKeyEvent(nint display, uint code, int down, nuint delay);

    [LibraryImport(X)] private static partial nint XSetErrorHandler(nint handler);
    [LibraryImport(X)] private static partial int XGetClassHint(nint display, nint window, nint* into);
    [LibraryImport(X)] private static partial int XGetWindowProperty(nint display, nint window, nint name, nint from, nint most, int removes, nint wanted, nint* type, int* format, nint* count, nint* left, nint** all);
    [LibraryImport(X)] private static partial int XSelectInput(nint display, nint window, nint mask);
    [LibraryImport(X)] private static partial int XCheckTypedEvent(nint display, int type, nint* into);
    [LibraryImport(X)] private static partial int XRaiseWindow(nint display, nint window);
    [LibraryImport(X)] private static partial int XMapWindow(nint display, nint window);
    [LibraryImport(X)] private static partial int XMoveWindow(nint display, nint window, int x, int y);
    [LibraryImport(X)] private static partial int XReparentWindow(nint display, nint window, nint into, int x, int y);
    [LibraryImport(X)] private static partial nint XGetSelectionOwner(nint display, nint selection);
    [LibraryImport(X)] private static partial int XConvertSelection(nint display, nint selection, nint target, nint into, nint window, nint time);
    [LibraryImport(X)] private static partial nint XCreateSimpleWindow(nint display, nint within, int x, int y, uint width, uint height, uint border, nuint edge, nuint ground);

    private readonly nint server = Opened(display);

    /// <summary>A window that closes between being listed and being asked about is one that isn't there: Xlib's own answer to that, as to
    /// any error, is to end the process, which runs every other test too.</summary>
    private static nint Opened(string display)
    {
        // Or the server goes three minutes after it was last asked for, whoever draws there.
        VirtualDisplays.Hold();
        XSetErrorHandler((nint)(delegate* unmanaged<nint, nint, int>)&Passed);
        return XOpenDisplay(display) is not 0 and nint opened ? opened : throw new InvalidOperationException($"no X server at {display}");
    }

    [UnmanagedCallersOnly]
    private static int Passed(nint server, nint error) => 0;

    public bool HasManager => false;

    private static Task Done(Action act)
    {
        act();
        return Task.CompletedTask;
    }

    /// <summary>Whether the server shows a window (XWindowAttributes' map_state): it knows one by its title before that.</summary>
    private bool IsShown(nint window)
    {
        const int Room = 64, MapState = 23, Viewable = 2;
        int* told = stackalloc int[Room];
        return XGetWindowAttributes(server, window, told) != 0 && told[MapState] == Viewable;
    }

    private List<(nint Window, SystemWindow Told)> Titled()
    {
        List<(nint, SystemWindow)> found = [];
        nint root, parent;
        nint* children;
        uint count;
        nint whole = XDefaultRootWindow(server);
        if (XQueryTree(server, whole, &root, &parent, &children, &count) != 0)
        {
            for (uint i = 0; i < count; i++)
            {
                byte* name = null;
                int x, y;
                uint width, height, border, depth;
                nint child;
                if (IsShown(children[i]) && XFetchName(server, children[i], &name) != 0 && name != null && XGetGeometry(server, children[i], &root, &x, &y, &width, &height, &border, &depth) != 0
                    && XTranslateCoordinates(server, children[i], whole, 0, 0, &x, &y, &child) != 0)
                {
                    found.Add((children[i], new SystemWindow(Marshal.PtrToStringUTF8((nint)name)!, SKRectI.Create(x, y, (int)width, (int)height), string.Empty, string.Empty)));
                }
                if (name != null)
                {
                    XFree(name);
                }
            }
            XFree(children);
        }
        return found;
    }

    /// <summary>Whether the server shows a window that takes up just that place, whatever its title: one with none can be known by nothing else.</summary>
    public bool Shows(SKRectI place) => ShownAt(place) != 0;

    /// <summary>Puts the window that takes up just that place over every other. Where no window manager runs, the one shown last needn't be.</summary>
    public void Raise(SKRectI place)
    {
        XRaiseWindow(server, ShownAt(place));
        XSync(server, 0);
    }

    private nint ShownAt(SKRectI place)
    {
        nint root, parent, shown = 0;
        nint* children;
        uint count;
        if (XQueryTree(server, XDefaultRootWindow(server), &root, &parent, &children, &count) != 0)
        {
            for (uint i = 0; i < count; i++)
            {
                int x, y;
                uint width, height, border, depth;
                bool isIt = IsShown(children[i]) && XGetGeometry(server, children[i], &root, &x, &y, &width, &height, &border, &depth) != 0 && SKRectI.Create(x, y, (int)width, (int)height) == place;
                shown = isIt ? children[i] : shown;
            }
            XFree(children);
        }
        return shown;
    }

    private nint Named(string title) => Titled().Last(each => each.Told.Title == title).Window;

    public Task<IReadOnlyList<SystemWindow>> WindowsAsync() => Task.FromResult<IReadOnlyList<SystemWindow>>([.. Titled().Select(each => each.Told)]);

    public Task<string> PointerAsync()
    {
        nint root, child;
        int x, y, inX, inY;
        uint held;
        bool here = XQueryPointer(server, XDefaultRootWindow(server), &root, &child, &x, &y, &inX, &inY, &held) != 0;
        nint under = child;
        string over = under == 0 ? "no window" : Titled().Where(each => each.Window == under).Select(each => $"\"{each.Told.Title}\"").FirstOrDefault("a window with no title");
        return Task.FromResult(here ? $"the X server has the pointer at {x},{y} over {over}, buttons {held:X}" : "the X server has the pointer on another screen");
    }

    public Task MoveAsync(int x, int y) => Done(() => Point(x, y));

    private void Point(int x, int y)
    {
        XTestFakeMotionEvent(server, -1, x, y, 0);
        XSync(server, 0);
    }

    private static uint NumberOf(string button) => button switch { "Left" => 1, "Middle" => 2, _ => 3 };

    public Task ButtonAsync(string button, bool down, int x, int y) => Done(() =>
    {
        Point(x, y);
        XTestFakeButtonEvent(server, NumberOf(button), down ? 1 : 0, 0);
        XSync(server, 0);
    });

    public Task TurnAsync(int notches, int x, int y) => Done(() =>
    {
        const uint Up = 4, Down = 5;
        Point(x, y);
        for (int i = 0; i < Math.Abs(notches); i++)
        {
            XTestFakeButtonEvent(server, notches > 0 ? Up : Down, 1, 0);
            XTestFakeButtonEvent(server, notches > 0 ? Up : Down, 0, 0);
        }
        XSync(server, 0);
    });

    public Task KeyAsync(string key, string types, bool control, bool shift) => Done(() =>
    {
        // With no window manager nobody gives a window the keys: the app's last does as one would.
        XSetInputFocus(server, Titled()[^1].Window, 2, 0);
        string? held = control ? "Control_L" : shift ? "Shift_L" : null;
        // X names a letter's key by the small letter, and any other as it is written, as F6.
        string named = key.Length == 1 || key == "Space" ? key.ToLowerInvariant() : key;
        Press(held, down: true);
        Press(named, down: true);
        Press(named, down: false);
        Press(held, down: false);
        XSync(server, 0);
    });

    /// <summary>Gives a window the keys, as one a person goes to has them.</summary>
    public void Front(string title)
    {
        XSetInputFocus(server, Named(title), 2, 0);
        XSync(server, 0);
    }

    /// <summary>Takes the keys from every window, as another program that is gone to does.</summary>
    public void Leave()
    {
        const int Nowhere = 0;
        XSetInputFocus(server, Nowhere, Nowhere, 0);
        XSync(server, 0);
    }

    /// <summary>How high the title bar is that <see cref="Frames"/> puts over a window.</summary>
    public const int TitleBar = 37;

    /// <summary>The windows a frame was put round, each with it, and those that wait for one since a moment.</summary>
    private readonly Dictionary<nint, nint> framed = [];
    private readonly Dictionary<nint, long> waiting = [];

    /// <summary>Does what is asked of a desktop that puts frames round windows (<see cref="Manage"/>), to be called again and again: places and sizes them, and frames and shows each that
    /// comes once it has waited so long.</summary>
    public void Frames(TimeSpan wait)
    {
        const int Asks = 23, Comes = 20, Longs = 24, Which = 5, AtX = 12, Values = 11, Moves = 3, Sizes = 12;
        nint* told = stackalloc nint[Longs];
        XSync(server, 0);
        while (XCheckTypedEvent(server, Asks, told) != 0)
        {
            // Its place and size are whole numbers of half a word each, and which of them are meant comes last.
            int* asked = (int*)told + AtX;
            (nint window, nint meant) = (told[Which], told[Values]);
            nint outer = framed.GetValueOrDefault(window, window);
            if ((meant & Moves) != 0)
            {
                XMoveWindow(server, outer, asked[0], asked[1]);
            }
            if ((meant & Sizes) != 0)
            {
                XResizeWindow(server, window, (uint)asked[2], (uint)asked[3]);
                if (outer != window)
                {
                    XResizeWindow(server, outer, (uint)asked[2], (uint)asked[3] + TitleBar);
                }
            }
            TellPlace(window);
        }
        while (XCheckTypedEvent(server, Comes, told) != 0)
        {
            waiting.TryAdd(told[Which], Stopwatch.GetTimestamp());
        }
        foreach (nint window in waiting.Where(each => Stopwatch.GetElapsedTime(each.Value) >= wait).Select(each => each.Key).ToArray())
        {
            waiting.Remove(window);
            nint root;
            int x, y;
            uint width, height, border, depth;
            if (XGetGeometry(server, window, &root, &x, &y, &width, &height, &border, &depth) != 0)
            {
                framed[window] = XCreateSimpleWindow(server, XDefaultRootWindow(server), x, y, width, height + TitleBar, 0, 0, 0);
                XSelectInput(server, framed[window], ToManager);
                XReparentWindow(server, window, framed[window], 0, TitleBar);
                XMapWindow(server, window);
                XMapWindow(server, framed[window]);
                TellPlace(window);
            }
        }
        XSync(server, 0);
    }

    /// <summary>Tells a window where it stands on the screen, which it can't see from within a frame (ConfigureNotify, sent).</summary>
    private void TellPlace(nint window)
    {
        const int Placed = 22, Longs = 24, OfStructure = 1 << 17;
        if (InnerPlace(window) is not { } place)
        {
            return;
        }
        nint* told = stackalloc nint[Longs];
        new Span<nint>(told, Longs).Clear();
        (told[0], told[4], told[5]) = (Placed, window, window);
        int* at = (int*)(told + 6);
        (at[0], at[1], at[2], at[3]) = (place.Left, place.Top, place.Width, place.Height);
        XSendEvent(server, window, 0, OfStructure, told);
    }

    private SKRectI? InnerPlace(nint window)
    {
        nint root, child;
        int x, y;
        uint width, height, border, depth;
        return XGetGeometry(server, window, &root, &x, &y, &width, &height, &border, &depth) != 0 && XTranslateCoordinates(server, window, XDefaultRootWindow(server), 0, 0, &x, &y, &child) != 0
            ? SKRectI.Create(x, y, (int)width, (int)height) : null;
    }

    /// <summary>Where on the screen the windows with a frame stand, their frames aside.</summary>
    public IReadOnlyList<SKRectI> FramedAt() => [.. framed.Keys.Select(InnerPlace).OfType<SKRectI>()];

    private const nint ToManager = 1 << 20;

    /// <summary>Stands in the place of a desktop's window manager from now on, or no longer: a window a program shows waits for it, as it comes.</summary>
    public void Manage(bool does)
    {
        XSelectInput(server, XDefaultRootWindow(server), does ? ToManager : 0);
        XSync(server, 0);
    }

    /// <summary>The window that waits to be shown, which is held there until <see cref="LetCome"/>, and whether it says that it wants no keys (_NET_WM_USER_TIME, 0), which a desktop
    /// goes by at this moment and no later; null for none.</summary>
    public (nint Window, bool WantsNoKeys)? Coming()
    {
        const int Shown = 20, Which = 5, Longs = 24;
        nint* told = stackalloc nint[Longs];
        XSync(server, 0);
        if (XCheckTypedEvent(server, Shown, told) == 0)
        {
            return null;
        }
        nint type, count, left;
        nint* time = null;
        int format;
        XGetWindowProperty(server, told[Which], XInternAtom(server, "_NET_WM_USER_TIME", 0), 0, 1, 0, 0, &type, &format, &count, &left, &time);
        bool wantsNone = count > 0 && *time == 0;
        if (time != null)
        {
            XFree(time);
        }
        return (told[Which], wantsNone);
    }

    public void LetCome(nint window)
    {
        XMapWindow(server, window);
        XSync(server, 0);
    }

    /// <summary>What a desktop groups a window by, and whether the window has a picture for it to show.</summary>
    public (string? Class, bool HasIcon) Listed(string title)
    {
        const int Named = 2;
        nint window = this.Named(title), type, count, left;
        nint* names = stackalloc nint[Named] { 0, 0 };
        nint* all = null;
        int format;
        XGetClassHint(server, window, names);
        XGetWindowProperty(server, window, XInternAtom(server, "_NET_WM_ICON", 0), 0, 1, 0, 0, &type, &format, &count, &left, &all);
        (string? Class, bool HasIcon) told = (Marshal.PtrToStringUTF8(names[1]), count > 0);
        foreach (nint held in new[] { names[0], names[1], (nint)all })
        {
            if (held != 0)
            {
                XFree((void*)held);
            }
        }
        return told;
    }

    /// <summary>The window what is dragged is told to, and how much of it has come where it comes in parts.</summary>
    private nint asks;
    private int? come;

    /// <summary>Asks a program that drags something for it by a name ("TARGETS" for all it goes by), as GNOME does as soon as it hears of a drag; false where nobody drags yet.</summary>
    public bool AskDragged(string name)
    {
        nint dragged = XInternAtom(server, "XdndSelection", 0);
        if (XGetSelectionOwner(server, dragged) == 0)
        {
            return false;
        }
        (asks, come) = (XCreateSimpleWindow(server, XDefaultRootWindow(server), -1, -1, 1, 1, 0, 0, 0), null);
        XConvertSelection(server, dragged, XInternAtom(server, name, 0), XInternAtom(server, "TOLD", 0), asks, 0);
        XSync(server, 0);
        return true;
    }

    /// <summary>How many names or bytes were told to <see cref="AskDragged"/>, once all are there, those that come in parts taken one by one; null till then.</summary>
    public int? Dragged()
    {
        const int Answered = 31, Longs = 24, Most = 1 << 22;
        nint* told = stackalloc nint[Longs];
        XSync(server, 0);
        if (come is null && XCheckTypedEvent(server, Answered, told) == 0)
        {
            return null;
        }
        nint type, count, left;
        nint* held = null;
        int format;
        XGetWindowProperty(server, asks, XInternAtom(server, "TOLD", 0), 0, Most, 1, 0, &type, &format, &count, &left, &held);
        if (held != null)
        {
            XFree(held);
        }
        if (type == XInternAtom(server, "INCR", 0))
        {
            come = 0;
            return null;
        }
        if (come is null || (type != 0 && count == 0))
        {
            return come ?? (int)count;
        }
        come += (int)count;
        return null;
    }

    /// <summary>Hears from now on what programs ask of a desktop.</summary>
    public void HearAsked()
    {
        const nint ToDesktop = 1 << 19;
        XSelectInput(server, XDefaultRootWindow(server), ToDesktop);
        XSync(server, 0);
    }

    /// <summary>Whether a window asked for the person's eye since it was last looked, or took that back; null for neither.</summary>
    public bool? Asked(string title)
    {
        const int ClientMessage = 33, Longs = 24;
        nint* told = stackalloc nint[Longs];
        XSync(server, 0);
        while (XCheckTypedEvent(server, ClientMessage, told) != 0)
        {
            if (told[4] == Named(title) && told[8] == XInternAtom(server, "_NET_WM_STATE_DEMANDS_ATTENTION", 0))
            {
                return told[7] != 0;
            }
        }
        return null;
    }

    /// <summary>What a program asked a desktop to do with the mouse it holds since it was last looked (_NET_WM_MOVERESIZE's directions): 8 to move a window, 0 to 7 to size it by an
    /// edge, from its top left round; null for neither.</summary>
    public int? AskedAlong()
    {
        const int ClientMessage = 33, Longs = 24, Kind = 5, Direction = 9;
        nint* told = stackalloc nint[Longs];
        XSync(server, 0);
        while (XCheckTypedEvent(server, ClientMessage, told) != 0)
        {
            if (told[Kind] == XInternAtom(server, "_NET_WM_MOVERESIZE", 0))
            {
                return (int)told[Direction];
            }
        }
        return null;
    }

    /// <summary>Keys held together and let go of, by X's names for them, whichever window is in front.</summary>
    public void PressTogether(params ReadOnlySpan<string> names)
    {
        Hold(names);
        LetGo(names);
    }

    /// <summary>Keys pressed one after the other and held, the last of which the server repeats.</summary>
    public void Hold(params ReadOnlySpan<string> names)
    {
        foreach (string name in names)
        {
            Press(name, down: true);
        }
        XSync(server, 0);
    }

    public void LetGo(params ReadOnlySpan<string> names)
    {
        for (int i = names.Length - 1; i >= 0; i--)
        {
            Press(names[i], down: false);
        }
        XSync(server, 0);
    }

    private void Press(string? name, bool down)
    {
        if (name is not null)
        {
            XTestFakeKeyEvent(server, XKeysymToKeycode(server, XStringToKeysym(name)), down ? 1 : 0, 0);
        }
    }

    /// <summary>The color a person sees at a place on the screen.</summary>
    public uint ColorAt(int x, int y)
    {
        const int WholePixels = 2, DataAt = 2, Color = 0xFFFFFF;
        nint* picture = XGetImage(server, XDefaultRootWindow(server), x, y, 1, 1, nuint.MaxValue, WholePixels);
        Assert.True(picture != null, $"the X server has no picture of {x}, {y}");
        // XImage: its width and height, where its first pixel is, and the pixels, in room of their own.
        nint* data = (nint*)picture[DataAt];
        uint color = *(uint*)data & Color;
        _ = XFree(data);
        _ = XFree(picture);
        return color;
    }

    public Task SizeAsync(string title, int width, int height) => Done(() =>
    {
        XResizeWindow(server, Named(title), (uint)width, (uint)height);
        XSync(server, 0);
    });

    public Task StateAsync(string title, string state) => throw new NotSupportedException("no window manager runs here");

    public Task CloseAsync(string title) => Done(() =>
    {
        const int ClientMessage = 33, Longs = 24;
        nint window = Named(title);
        nint* e = stackalloc nint[Longs];
        new Span<nint>(e, Longs).Clear();
        // XClientMessageEvent: type, serial, send_event, display, window, message_type, format, data.
        (*(int*)e, e[4], e[5], *(int*)(e + 6), e[7]) = (ClientMessage, window, XInternAtom(server, "WM_PROTOCOLS", 0), 32, XInternAtom(server, "WM_DELETE_WINDOW", 0));
        XSendEvent(server, window, 0, 0, e);
        XSync(server, 0);
    });

    public void Dispose()
    {
        XCloseDisplay(server);
        VirtualDisplays.Release();
    }
}
