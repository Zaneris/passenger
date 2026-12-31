using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Controls;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Drags what a program has to other programs' windows on an X server, by the protocol those go by (XDND). It is a source of its own, with a connection and an unseen window nobody
/// else has: what the others answer comes there, so Avalonia, whose own source takes the mouse and the keys from the program, hears nothing of it. It is known as the drag's from the first
/// moment: where X's windows are guests of Wayland (Xwayland), the server says the button is up once the mouse comes to another program's window, unless it knew of a drag by then, and a
/// second one that says it drags ends the first.</summary>
internal sealed unsafe partial class XDrag : DragWay
{
    /// <summary>How long another program may say nothing once something is dropped on it: it may read much of it first, each part of which counts anew.</summary>
    private static readonly TimeSpan ToAnswer = TimeSpan.FromSeconds(5);

    /// <summary>The program's own windows by their numbers on the server.</summary>
    private static readonly ConcurrentDictionary<nint, bool> Own = new();

    private readonly record struct Target(nint Window, nint Proxy, int Version);

    private readonly Lock gate = new();
    private readonly nint server;
    private readonly nint root;
    private readonly nint window;
    private readonly nint selection;
    private readonly Dictionary<string, nint> atoms = new(StringComparer.Ordinal);

    /// <summary>The server's own clock as the drag began, and how long ago that was here: what is asked of the others is dated by it.</summary>
    private readonly nint began;
    private readonly long since = Stopwatch.GetTimestamp();

    private XOffer? offer;
    private Target? over;

    /// <summary>A place told is answered before another is told: the newest waits.</summary>
    private bool isAsked;
    private (int X, int Y, uint Wants)? told;
    private (int X, int Y, uint Wants)? waits;

    /// <summary>What the window it is over would do with it.</summary>
    private uint takes;

    /// <summary>GNOME tells an X program nothing where a program of its own refuses what is dropped. The server has the button up once the mouse is over one of its own windows
    /// again; till then it is held, over none of them, and stands still. So it does as well where the desktop itself is under it, where a person may rest a while: on the dock, till
    /// a window comes forward.</summary>
    private static readonly TimeSpan ToHear = TimeSpan.FromMilliseconds(200), ToRest = TimeSpan.FromSeconds(3);

    /// <summary>Whether the server is a guest of Wayland's, and since when it has the button up, or the mouse still and over nothing.</summary>
    private readonly bool isGuest;
    private long? upSince, stillSince;
    private (int X, int Y) stood;

    public override bool IsLetGo => (upSince is { } up && Stopwatch.GetElapsedTime(up) > ToHear) || (stillSince is { } still && Stopwatch.GetElapsedTime(still) > ToRest);

    private Action<uint>? done;
    private uint may;
    private bool isDropped;
    private bool isEnded;
    private long heard;

    /// <summary>A window of the program's stands on the server, or no longer.</summary>
    public static void Know(TopLevel? top, bool isThere)
    {
        if (OperatingSystem.IsLinux() && top?.TryGetPlatformHandle() is { HandleDescriptor: "XID", Handle: var number })
        {
            _ = isThere ? Own.TryAdd(number, true) : Own.TryRemove(number, out _);
        }
    }

    /// <summary>One for something dragged from now on; null where the program's windows are no X server's.</summary>
    public static XDrag? Begin() => Own.IsEmpty || XOpenDisplay(0) is not (not 0 and nint server) ? null : new XDrag(server);

    private XDrag(nint server)
    {
        this.server = server;
        root = XDefaultRootWindow(server);
        window = XCreateSimpleWindow(server, root, -1, -1, 1, 1, 0, 0, 0);
        selection = Atom("XdndSelection");
        began = Clock();
        // Told in fours of bytes, of which the asking itself takes a few.
        const int Four = 4, Asking = 64, Most = 1024 * 1024;
        nint takesAtOnce = XExtendedMaxRequestSize(server) is not 0 and nint large ? large : XMaxRequestSize(server);
        atOnce = (int)Math.Min(Most, (takesAtOnce - Asking) * Four);
        int code, first, error;
        isGuest = XQueryExtension(server, "XWAYLAND", &code, &first, &error) != 0;
        _ = XSetSelectionOwner(server, selection, window, 0);
        _ = XSync(server, 0);
        new Thread(Serve) { IsBackground = true, Name = "What is dragged to other programs" }.Start();
    }

    /// <summary>The server's time, which it tells with any change of a window.</summary>
    private nint Clock()
    {
        nint* e = stackalloc nint[Longs];
        _ = XSelectInput(server, window, ChangesOfParts);
        Put(window, "PASSENGER_DRAG", Atom("INTEGER"), []);
        _ = XWindowEvent(server, window, ChangesOfParts, e);
        _ = XSelectInput(server, window, 0);
        return e[6];
    }

    private nint Now => began + (nint)Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    private nint Atom(string name)
    {
        if (!atoms.TryGetValue(name, out nint atom))
        {
            atoms[name] = atom = XInternAtom(server, name, 0);
        }
        return atom;
    }

    public override uint? Over(Func<Clipped> what, uint wants, uint allowed)
    {
        bool isNew;
        lock (gate)
        {
            if (Under(out _, out _) is not { } found)
            {
                Leave();
                return null;
            }
            isNew = offer is null && found.Window != 0;
        }
        // The program's own code makes it, and nothing of here is held meanwhile.
        XOffer? made = isNew ? new XOffer(what()) : null;
        lock (gate)
        {
            Offer(made);
            if (Under(out int x, out int y) is not { } found)
            {
                Leave();
                return null;
            }
            Target? now = found.Window == 0 || offer?.Names.Any() != true ? null : found;
            if (now != over)
            {
                Leave();
                Enter(now);
            }
            // Told while the mouse rests too, as Windows does: some answer for the place before, and some scroll by it.
            if (over is not null)
            {
                waits = (x, y, wants);
                Tell();
            }
            Hear();
            return takes & allowed;
        }
    }

    public override void Drop(uint allowed, Action<uint> done)
    {
        lock (gate)
        {
            (this.done, may, heard) = (done, allowed, Stopwatch.GetTimestamp());
            if (!isAsked)
            {
                Drop();
            }
        }
    }

    public override void End()
    {
        lock (gate)
        {
            isEnded = true;
            AnswerEarly();
            if (!isDropped)
            {
                Leave();
            }
            _ = XSetSelectionOwner(server, selection, 0, 0);
            _ = XSync(server, 0);
        }
    }

    /// <summary>The window under the mouse that takes drops, one of no number where none does; null for one of the program's own.</summary>
    private Target? Under(out int x, out int y)
    {
        nint found, child, parent = root;
        int inX, inY;
        uint held;
        fixed (int* toX = &x, toY = &y)
        {
            _ = XQueryPointer(server, root, &found, &child, toX, toY, &inX, &inY, &held);
        }
        const uint Buttons = 0x700;
        upSince = (held & Buttons) != 0 ? null : upSince ?? Stopwatch.GetTimestamp();
        stillSince = !isGuest || child != 0 || stood != (x, y) ? null : stillSince ?? Stopwatch.GetTimestamp();
        stood = (x, y);
        // Where a desktop frames its programs' windows, one lies in its frame; what a window has in it of others' matters no more.
        while (child != 0)
        {
            if (Own.ContainsKey(child))
            {
                return null;
            }
            nint proxy = Read(child, "XdndProxy") is not 0 and nint other && Read(other, "XdndProxy") == other ? other : child;
            const int Least = 3, Newest = 5;
            if (Read(proxy, "XdndAware") is >= Least and nint version)
            {
                return new Target(child, proxy, Math.Min((int)version, Newest));
            }
            (parent, nint within) = (child, 0);
            _ = XTranslateCoordinates(server, root, parent, x, y, &inX, &inY, &within);
            child = within;
        }
        return default(Target);
    }

    /// <summary>The first number of a window's part; 0 for none.</summary>
    private nint Read(nint of, string part)
    {
        nint type, count, after;
        nint* data = null;
        int format;
        if (XGetWindowProperty(server, of, Atom(part), 0, 1, 0, 0, &type, &format, &count, &after, &data) != 0 || data == null)
        {
            return 0;
        }
        const int Words = 32;
        nint read = format == Words && count > 0 ? *data : 0;
        _ = XFree(data);
        return read;
    }

    private void Offer(XOffer? made)
    {
        if (made is not null && offer is null)
        {
            offer = made;
            Put(window, "XdndTypeList", Atom("ATOM"), [.. made.Names.Select(Atom)]);
            AnswerEarly();
        }
    }

    private void AnswerEarly()
    {
        early.ForEach(asked => Give(asked.To, asked.Target, asked.Part, asked.At));
        early.Clear();
    }

    private void Enter(Target? now)
    {
        const int VersionAt = 24, First = 3;
        (over, told, waits, isAsked, takes) = (now, null, null, false, 0);
        if (now is { } entered)
        {
            nint[] kinds = [.. offer!.Names.Select(Atom)], first = [.. kinds.Take(First), 0, 0, 0];
            Send(entered, "XdndEnter", ((nint)entered.Version << VersionAt) | (kinds.Length > First ? 1 : 0), first[0], first[1], first[2]);
        }
    }

    private void Leave()
    {
        if (over is { } left)
        {
            Send(left, "XdndLeave", 0, 0, 0, 0);
        }
        (over, told, waits, isAsked, takes) = (null, null, null, false, 0);
    }

    /// <summary>Tells the window of the newest place, unless it owes an answer to the one before.</summary>
    private void Tell()
    {
        const int Half = 16;
        if (over is { } target && waits is var (x, y, wants) && !isAsked)
        {
            (told, waits, isAsked) = (waits, null, true);
            Send(target, "XdndPosition", 0, ((nint)x << Half) | (nint)(ushort)y, Now, ActionOf(wants));
        }
    }

    private void Drop()
    {
        if (over is { } target && takes != 0)
        {
            isDropped = true;
            Send(target, "XdndDrop", 0, Now, 0, 0);
            return;
        }
        Leave();
        Finish(0);
    }

    private void Finish(uint did)
    {
        (Action<uint>? tells, done, over) = (done, null, null);
        tells?.Invoke(did & may);
    }

    private const uint Copy = 1, Move = 2, Link = 4;

    private nint ActionOf(uint does) => Atom(does switch { Move => "XdndActionMove", Link => "XdndActionLink", _ => "XdndActionCopy" });

    /// <summary>What an action is among what the program knows; one of the other program's own leaves what is dragged as it is, as copying does.</summary>
    private uint DoneBy(nint action) => action == Atom("XdndActionMove") ? Move : action == Atom("XdndActionLink") ? Link : Copy;

    private void Send(Target to, string what, nint b, nint c, nint d, nint e) => Send(to.Proxy, to.Window, Atom(what), window, b, c, d, e);
}
