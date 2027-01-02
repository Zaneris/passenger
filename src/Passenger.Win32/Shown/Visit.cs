using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>Something another program drags over this one's windows, or what this one let go out to them and has come back: the windows that take drops hear
/// of it on their own thread as they do of the program's own dragging. The system's thread waits a moment for what they would do at just that place: where the mouse rests after,
/// some systems ask no more, and drop nothing where the last answer was none. Of a program that takes longer it hears what was said before.</summary>
internal sealed unsafe class Visit
{
    private static readonly Lock Gate = new();
    private static Visit? there;

    /// <summary>The program's own object while the system drags it, and what may be done with it.</summary>
    public static (nint Data, uint Allowed)? Own { get; set; }

    private readonly MessageQueue queue;
    private readonly Func<Clipped> what;
    private readonly uint allowed;
    private nint data;
    private TakesDrops over;
    private (Point At, uint Keys) last;
    private bool isAsked;

    /// <summary>How long a program is waited for, in vain once in a visit at most. Its windows stand still meanwhile, as they do anyway while it is at its answer.</summary>
    private static readonly TimeSpan ToSay = TimeSpan.FromSeconds(1);

    /// <summary>How many places it was told, and up to which of them the windows have said what they would do.</summary>
    private int places;
    private volatile int answered;
    private readonly ManualResetEventSlim says = new();
    private bool isSlow;

    /// <summary>What the window under the mouse would do with it (DROPEFFECT_), as it said last.</summary>
    private volatile uint takes;

    private Visit(Window top, uint allowed, Func<Clipped> what)
    {
        (queue, this.what, this.allowed) = (Desk.Queue(top.Thread), what, Own?.Allowed ?? allowed);
    }

    /// <summary>It is over a top window, at a point of the screen: what would be done with it there as far as is known.</summary>
    public static uint Over(Window top, Point at, uint keys, uint allowed, Func<Clipped> what)
    {
        Visit visit;
        int place;
        lock (Gate)
        {
            visit = there ??= new Visit(top, allowed, what);
            visit.last = (at, keys);
            place = ++visit.places;
            // One that hasn't been heard yet hears of the last place alone.
            if (!visit.isAsked)
            {
                visit.isAsked = true;
                visit.queue.Tell(visit.Goes);
            }
        }
        visit.Await(place);
        return visit.takes;
    }

    /// <summary>Waits until the windows have said what they would do at a place, unless it is their own thread that asks, or they were waited for in vain.</summary>
    private void Await(int place)
    {
        long begun = Stopwatch.GetTimestamp();
        while (!isSlow && queue.Thread != Environment.CurrentManagedThreadId)
        {
            says.Reset();
            if (answered >= place)
            {
                return;
            }
            TimeSpan left = ToSay - Stopwatch.GetElapsedTime(begun);
            isSlow = left <= TimeSpan.Zero || !says.Wait(left);
        }
    }

    public static void Leave() => End(visit => visit.queue.Tell(() => visit.Ends(isDropped: false)));

    /// <summary>It is dropped there: what is done with it, as far as is known.</summary>
    public static uint Drop(Window top, Point at, uint keys, uint allowed, Func<Clipped> what)
    {
        _ = Over(top, at, keys, allowed, what);
        uint done = 0;
        End(visit =>
        {
            done = visit.takes;
            visit.queue.Tell(() => visit.Ends(isDropped: true));
        });
        return done;
    }

    private static void End(Action<Visit> ends)
    {
        lock (Gate)
        {
            if (there is { } visit)
            {
                there = null;
                ends(visit);
            }
        }
    }

    private void Goes()
    {
        (Point at, uint keys, int place) = (default, 0, 0);
        lock (Gate)
        {
            (isAsked, (at, keys), place) = (false, last, places);
        }
        if (data == 0)
        {
            data = Own?.Data ?? 0;
            if (data != 0)
            {
                Marshal.AddRef(data);
            }
            else
            {
                nint made;
                data = ComCalls.Made(new ClippedData(what()), typeof(IDataHeld).GUID, &made) == Results.Ok ? made : 0;
            }
        }
        TakesDrops now = Dragging.TargetAt(at);
        if (now != over)
        {
            Dragging.Leave(ref over);
            over = now;
            _ = over.Target == 0 ? 0 : Dragging.Tell(over, Dragging.Enters, data, keys, at, allowed);
        }
        takes = over.Target == 0 ? 0 : Dragging.Tell(over, Dragging.Over, data, keys, at, allowed);
        answered = place;
        says.Set();
    }

    private void Ends(bool isDropped)
    {
        if (isDropped && takes != 0 && over.Target != 0)
        {
            _ = Dragging.Tell(over, Dragging.Dropped, data, last.Keys, last.At, allowed);
        }
        else
        {
            Dragging.Leave(ref over);
        }
        if (data != 0)
        {
            Marshal.Release(data);
        }
    }
}
