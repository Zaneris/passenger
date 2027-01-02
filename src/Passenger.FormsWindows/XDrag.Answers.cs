using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Passenger.FormsWindows;

/// <summary>What the other programs say to it and ask of it, heard on a thread of its own: the program's may wait for just the window that asks, where that is another of its own kind.</summary>
internal sealed unsafe partial class XDrag
{
    private const string X = "libX11.so.6";

    private const int Longs = 24, ChangesOfParts = 1 << 22;

    /// <summary>What is longer goes in parts of so many bytes, each once the one before is taken (INCR). As many as the server takes at once, up to what Avalonia sends whole: an app built
    /// on that takes the word that there will be parts for the first of them, and reads nothing.</summary>
    private readonly int atOnce;

    /// <summary>What still goes in parts, by the window and the part of it they go to.</summary>
    private readonly Dictionary<(nint Window, nint Part), (nint Type, byte[] Bytes, int At)> going = [];

    /// <summary>What was asked before anything is offered. GNOME asks what there is as soon as something is dragged, and once only: told that there is nothing, it lets no program read any.</summary>
    private readonly List<(nint To, nint Target, nint Part, nint At)> early = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct Waited
    {
        public int Of;
        public short For, Came;
    }

    private void Serve()
    {
        const int Again = 100;
        const short Reads = 1;
        Waited waits = new() { Of = XConnectionNumber(server), For = Reads };
        while (true)
        {
            _ = poll(&waits, 1, Again);
            lock (gate)
            {
                if (isEnded)
                {
                    _ = XCloseDisplay(server);
                    return;
                }
                Hear();
                if (done is not null && Stopwatch.GetElapsedTime(heard) > ToAnswer)
                {
                    Win32.Failures.Tell("another program said nothing of what was dropped on it, which counts as not taken");
                    if (!isDropped)
                    {
                        Leave();
                    }
                    Finish(0);
                }
            }
        }
    }

    private void Hear()
    {
        const int Changed = 28, Asks = 30, Says = 33;
        nint* e = stackalloc nint[Longs];
        while (XPending(server) > 0)
        {
            _ = XNextEvent(server, e);
            switch (*(int*)e)
            {
                case Asks:
                    heard = Stopwatch.GetTimestamp();
                    Give(e[5], e[7], e[8] != 0 ? e[8] : e[7], e[9]);
                    break;
                case Changed when *(int*)(e + 7) == 1 && going.ContainsKey((e[4], e[5])):
                    heard = Stopwatch.GetTimestamp();
                    GoOn(e[4], e[5]);
                    break;
                case Says when over is { } from && (e[7] == from.Window || e[7] == from.Proxy):
                    heard = Stopwatch.GetTimestamp();
                    Said(from, e[5], e[8], e[9], e[11]);
                    break;
            }
        }
    }

    private void Said(Target from, nint what, nint flags, nint third, nint fifth)
    {
        const int SaysWhatWasDone = 5;
        bool isTaken = (flags & 1) != 0;
        if (what == Atom("XdndStatus") && !isDropped)
        {
            (isAsked, takes) = (false, !isTaken ? 0 : fifth == 0 ? told?.Wants ?? Copy : DoneBy(fifth));
            if (done is not null)
            {
                Drop();
                return;
            }
            Tell();
        }
        else if (what == Atom("XdndFinished") && isDropped)
        {
            Finish(from.Version < SaysWhatWasDone ? takes : isTaken ? DoneBy(third) : 0);
        }
    }

    /// <summary>Gives a window what it asks for by a name, and says that it has it, or that there is none.</summary>
    private void Give(nint to, nint target, nint part, nint at)
    {
        const int Notified = 31;
        if (offer is null && !isEnded)
        {
            early.Add((to, target, part, at));
            return;
        }
        bool isGiven = true;
        if (target == Atom("TARGETS"))
        {
            Put(to, part, Atom("ATOM"), [target, Atom("TIMESTAMP"), .. (offer?.Names ?? []).Select(Atom)]);
        }
        else if (target == Atom("TIMESTAMP"))
        {
            Put(to, part, Atom("INTEGER"), [began]);
        }
        else if (offer?.Names.FirstOrDefault(name => Atom(name) == target) is { } name)
        {
            // TEXT is whatever the owner writes in, which the answer names.
            Give(to, part, name == "TEXT" ? Atom("UTF8_STRING") : target, offer.Of(name)!);
        }
        else
        {
            isGiven = false;
        }
        nint* told = stackalloc nint[Longs];
        new Span<nint>(told, Longs).Clear();
        (*(int*)told, told[4], told[5], told[6], told[7], told[8]) = (Notified, to, selection, target, isGiven ? part : 0, at);
        _ = XSendEvent(server, to, 0, 0, told);
        _ = XFlush(server);
    }

    private void Give(nint to, nint part, nint type, byte[] bytes)
    {
        if (bytes.Length <= atOnce)
        {
            Put(to, part, type, bytes, bytes.Length);
            return;
        }
        going[(to, part)] = (type, bytes, 0);
        _ = XSelectInput(server, to, ChangesOfParts);
        Put(to, part, Atom("INCR"), [bytes.Length]);
    }

    /// <summary>The next part of what goes in several; one of nothing ends them.</summary>
    private void GoOn(nint to, nint part)
    {
        (nint type, byte[] bytes, int at) = going[(to, part)];
        int length = Math.Min(atOnce, bytes.Length - at);
        Put(to, part, type, bytes.AsSpan(at, length), length);
        if (length > 0)
        {
            going[(to, part)] = (type, bytes, at + length);
        }
        else
        {
            going.Remove((to, part));
            _ = XSelectInput(server, to, 0);
        }
        _ = XFlush(server);
    }

    private void Put(nint of, string part, nint type, ReadOnlySpan<nint> numbers) => Put(of, Atom(part), type, numbers);

    private void Put(nint of, nint part, nint type, ReadOnlySpan<nint> numbers)
    {
        const int Words = 32;
        fixed (nint* data = numbers)
        {
            _ = XChangeProperty(server, of, part, type, Words, 0, data, numbers.Length);
        }
    }

    private void Put(nint of, nint part, nint type, ReadOnlySpan<byte> bytes, int length)
    {
        const int Bytes = 8;
        fixed (byte* data = bytes)
        {
            _ = XChangeProperty(server, of, part, type, Bytes, 0, data, length);
        }
    }

    private void Send(nint to, nint about, nint what, nint a, nint b, nint c, nint d, nint e)
    {
        const int Says = 33, Words = 32;
        nint* told = stackalloc nint[Longs];
        new Span<nint>(told, Longs).Clear();
        (*(int*)told, told[4], told[5], *(int*)(told + 6)) = (Says, about, what, Words);
        (told[7], told[8], told[9], told[10], told[11]) = (a, b, c, d, e);
        _ = XSendEvent(server, to, 0, 0, told);
        _ = XFlush(server);
    }

    [LibraryImport(X)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X)]
    private static partial int XCloseDisplay(nint server);

    [LibraryImport(X)]
    private static partial int XConnectionNumber(nint server);

    [LibraryImport(X)]
    private static partial nint XExtendedMaxRequestSize(nint server);

    [LibraryImport(X)]
    private static partial nint XMaxRequestSize(nint server);

    [LibraryImport(X)]
    private static partial nint XDefaultRootWindow(nint server);

    [LibraryImport(X)]
    private static partial nint XCreateSimpleWindow(nint server, nint within, int x, int y, uint width, uint height, uint border, nuint edge, nuint ground);

    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(nint server, string name, int only);

    [LibraryImport(X)]
    private static partial int XSetSelectionOwner(nint server, nint selection, nint window, nint at);

    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int XQueryExtension(nint server, string name, int* code, int* first, int* error);

    [LibraryImport(X)]
    private static partial int XQueryPointer(nint server, nint window, nint* root, nint* child, int* x, int* y, int* inX, int* inY, uint* held);

    [LibraryImport(X)]
    private static partial int XTranslateCoordinates(nint server, nint from, nint to, int x, int y, int* toX, int* toY, nint* child);

    [LibraryImport(X)]
    private static partial int XGetWindowProperty(nint server, nint window, nint part, nint from, nint most, int removes, nint wanted, nint* type, int* format, nint* count, nint* after, nint** data);

    [LibraryImport(X)]
    private static partial int XChangeProperty(nint server, nint window, nint part, nint type, int format, int how, void* data, int count);

    [LibraryImport(X)]
    private static partial int XSelectInput(nint server, nint window, nint mask);

    [LibraryImport(X)]
    private static partial int XSendEvent(nint server, nint window, int propagates, nint mask, nint* e);

    [LibraryImport(X)]
    private static partial int XPending(nint server);

    [LibraryImport(X)]
    private static partial int XNextEvent(nint server, nint* e);

    [LibraryImport(X)]
    private static partial int XWindowEvent(nint server, nint window, nint mask, nint* e);

    [LibraryImport(X)]
    private static partial int XFlush(nint server);

    [LibraryImport(X)]
    private static partial int XSync(nint server, int drops);

    [LibraryImport(X)]
    private static partial int XFree(void* held);

    [LibraryImport("libc")]
    private static partial int poll(Waited* waits, nuint count, int most);
}
