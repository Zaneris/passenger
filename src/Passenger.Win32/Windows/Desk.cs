using System.Collections.Concurrent;

namespace Passenger.Win32;

/// <summary>The windows there are: their classes, the top ones in the order they stand, which has the keys, the mouse or the
/// front, their threads' queues, and messages between them.</summary>
internal static unsafe class Desk
{
    private static readonly Lock Gate = new();
    private static readonly List<Window> Standing = [];
    private static readonly ConcurrentDictionary<int, MessageQueue> Queues = new();
    private static int atoms = 0xC000;

    public static ConcurrentDictionary<string, WindowClass> Classes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The window every top one stands on: the whole screen, of the class the system gives it.</summary>
    public static Window Desktop { get; } = MakeDesktop();

    /// <summary>The window of the calling thread that has its keys, the top one it has in front, and the one that holds its mouse.</summary>
    public static nint Focus => Mine.Input.Focus;

    public static nint Active => Mine.Input.Active;

    public static nint Capture => Mine.Input.Capture;

    /// <summary>The top window in front of every thread's; none while another program's is.</summary>
    public static nint Foreground { get; private set; }

    [ThreadStatic] private static MessageQueue? mine;

    /// <summary>The top windows, the front one first.</summary>
    public static Window[] Tops
    {
        get
        {
            lock (Gate)
            {
                return [.. Standing];
            }
        }
    }

    private static Window MakeDesktop()
    {
        Rect screen = new(0, 0, Screen.Width, Screen.Height);
        Window desktop = new() { Class = new WindowClass("#32769", 0, 0, 0, 0, 0, Atom()) { System = true }, Bounds = screen, Client = screen, Style = Style.Visible };
        desktop.Handle = Handles.Add(desktop);
        return desktop;
    }

    public static int Atom() => Interlocked.Increment(ref atoms);

    public static Window? Of(nint handle) => Handles.Of<Window>(handle);

    /// <summary>A thread's queue; one nobody reads for a thread that has none.</summary>
    public static MessageQueue Queue(int thread) => Queues.TryGetValue(thread, out MessageQueue? queue) ? queue : new MessageQueue();

    public static bool HasQueue(int thread) => Queues.ContainsKey(thread);

    /// <summary>The calling thread's queue, made as it is first asked for: a thread's number is given again to one started later.</summary>
    public static MessageQueue Mine => mine ??= Queues[Environment.CurrentManagedThreadId] = new MessageQueue();

    /// <summary>Waits until every thread that has had windows, or that is told of as one that may yet, has ended, but one, and those .NET
    /// ends a program without waiting for: which those are is looked at again and again, as a thread may say so of itself late.</summary>
    public static void WaitForThreads(Thread but, Func<IEnumerable<Thread>> others)
    {
        const int Again = 100;
        while (Queues.Values.Select(queue => queue.Owner).Concat(others()).FirstOrDefault(Holds) is { } thread)
        {
            thread.Join(Again);
        }

        bool Holds(Thread thread) => thread != but && HoldsProgram(thread);
    }

    /// <summary>Whether a thread keeps the program going, as a background one doesn't: .NET has one of its own that waits for messages as long as the program runs.</summary>
    private static bool HoldsProgram(Thread thread) => (thread.ThreadState & (ThreadState.Stopped | ThreadState.Aborted | ThreadState.Background)) == 0;

    /// <summary>Whether nothing more is to be seen of the program unless something new comes to it: a thread of its waits in a loop, none that makes windows does anything or has anything to
    /// do, and no window is shown, on the screen or on its way there. Exact at any moment, however late the system lets a thread run on: each is asked again once the windows are looked
    /// at, and one that shows a window can't rest in one wait before and after.</summary>
    public static bool IsAtRest
    {
        get
        {
            (MessageQueue Queue, long? Wait)[] threads = [.. Queues.Values.Where(queue => HoldsProgram(queue.Owner)).Select(queue => (queue, queue.Rest))];
            return threads.Any(each => each.Wait is not null) && threads.All(each => each.Wait is not null || !each.Queue.HasMade) && !Shown.HasForm && threads.All(each => each.Queue.Rest == each.Wait);
        }
    }

    private static bool Waits(MessageQueue queue) => queue.IsWaiting && HoldsProgram(queue.Owner);

    /// <summary>Whether the program ends whatever it goes on to, as at the end of a session: no window that isn't there yet comes up any more.</summary>
    public static bool IsEnding { get => Volatile.Read(ref isEnding); set => Volatile.Write(ref isEnding, value); }

    private static bool isEnding;

    /// <summary>Whether every window has been told that the program ends, so that a loop begun now is over at once on any thread.</summary>
    public static bool AreLoopsOver => Volatile.Read(ref areLoopsOver);

    private static bool areLoopsOver;

    /// <summary>Has the loops end that threads wait in, every thread's where the program is ending, as Application.Exit does: what the program does after them is still done.</summary>
    public static void EndLoops()
    {
        Volatile.Write(ref areLoopsOver, IsEnding);
        foreach (MessageQueue queue in Queues.Values.Where(queue => IsEnding || Waits(queue)))
        {
            queue.Tell(() => queue.Quit(0));
        }
    }

    /// <summary>The top window a point of the screen is on, the frontmost there that takes the mouse.</summary>
    public static Window? TopAt(Point at) => Tops.FirstOrDefault(top => top.IsVisible && !top.Has(Style.Minimize) && !top.HasExtended(ExtendedStyle.Transparent) && top.IsAt(at));

    /// <summary>The windows a window stands among, the front one first.</summary>
    public static IReadOnlyList<Window> SiblingsOf(Window window) => window.Parent is { } parent ? parent.Children : Tops;

    /// <summary>Puts a window in its place among its siblings: after one of them, or first or last (HWND_).</summary>
    public static void Stand(Window window, nint after)
    {
        lock (Gate)
        {
            List<Window> siblings = window.Parent?.Children ?? Standing;
            siblings.Remove(window);
            int at = after switch
            {
                Place.Top or Place.Topmost or Place.NotTopmost => window.Parent is null ? Below(window) : 0,
                Place.Bottom => siblings.Count,
                _ => Of(after) is { } front && siblings.IndexOf(front) is >= 0 and int found ? found + 1 : 0,
            };
            siblings.Insert(at, window);
        }
    }

    /// <summary>Brings a top window to the front with all that own it and that it owns, those above their owners as they stood, as Windows does whichever of them a person goes
    /// to. By this order a button is known to be let go of over itself, not over a window behind.</summary>
    public static void Raise(Window window)
    {
        lock (Gate)
        {
            Window first = window;
            while (Of(first.Owner) is { } owner)
            {
                first = owner;
            }
            Window[] all = [.. Standing.Where(top => top == first || IsOwnedBy(top, first))];
            all = [.. all.Where(top => IsOwnedBy(top, window)), window, .. all.Where(top => top != window && !IsOwnedBy(top, window))];
            Standing.RemoveAll(all.Contains);
            foreach (Window top in all.Reverse())
            {
                Standing.Insert(Below(top), top);
            }
        }
    }

    /// <summary>The first place a top window may stand at: below those that lie over all others, unless it is one.</summary>
    private static int Below(Window window) => window.HasExtended(ExtendedStyle.Topmost) ? 0 : Standing.TakeWhile(top => top.HasExtended(ExtendedStyle.Topmost)).Count();

    /// <summary>Whether a window would own itself by an owner it is to have, over however many others.</summary>
    public static bool IsInCircle(Window window, nint owner) => Of(owner) is { } of && (of == window || IsOwnedBy(of, window));

    private static bool IsOwnedBy(Window top, Window owner)
    {
        for (Window? at = Of(top.Owner); at is not null; at = Of(at.Owner))
        {
            if (at == owner)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The windows in one as they are now, whatever becomes of them meanwhile on its own thread.</summary>
    public static Window[] ChildrenOf(Window window)
    {
        lock (Gate)
        {
            return [.. window.Children];
        }
    }

    /// <summary>Takes a window from among its siblings.</summary>
    public static void Leave(Window window)
    {
        lock (Gate)
        {
            (window.Parent?.Children ?? Standing).Remove(window);
        }
    }

    /// <summary>A message given to a window's procedure, on the window's thread; 0 where the window is gone.</summary>
    public static nint Send(Window window, uint message, nint w = 0, nint l = 0)
    {
        if (window.Destroyed || window.Procedure == 0)
        {
            return 0;
        }
        return window.Thread != Environment.CurrentManagedThreadId ? Queue(window.Thread).Send(() => Send(window, message, w, l))
            : HookCalls.Has(HookCalls.OfSent) || HookCalls.Has(HookCalls.OfAnswered) ? HookCalls.Around(window, message, w, l) : Deliver(window, message, w, l);
    }

    /// <summary>Gives a window of this thread a message as it takes one from its queue, which no hook on sent ones hears of.</summary>
    public static nint Deliver(Window window, uint message, nint w, nint l) => window.Destroyed || window.Procedure == 0 ? 0 : Call(window.Procedure, window.Handle, message, w, l);

    /// <summary>Calls a window's procedure, whose exceptions are the program's.</summary>
    public static nint Call(nint procedure, nint window, uint message, nint w, nint l)
    {
        try
        {
            return ((delegate* unmanaged<nint, uint, nint, nint, nint>)procedure)(window, message, w, l);
        }
        catch (Exception thrown) when (Failures.Theirs(thrown))
        {
            throw;
        }
    }

    /// <summary>Calls what a program has told of a dialog of tasks, with what it gave along.</summary>
    public static int Call(nint called, nint window, uint what, nint w, nint l, nint with)
    {
        try
        {
            return ((delegate* unmanaged<nint, uint, nint, nint, nint, int>)called)(window, what, w, l, with);
        }
        catch (Exception thrown) when (Failures.Theirs(thrown))
        {
            throw;
        }
    }

    /// <summary>A message a control gives the window it stands in, as each of the system's own does.</summary>
    public static nint Tell(Window control, uint message, nint w, nint l) => Send(control.Parent ?? control, message, w, l);

    /// <summary>WM_COMMAND from a control to the window it stands in: what came of it, its id with it.</summary>
    public static void Notify(Window control, int what) => Tell(control, Wm.Command, (control.Id & 0xFFFF) | ((nint)what << 16), control.Handle);

    /// <summary>The mouse given to a window of the calling thread, or to none: one that had it and loses it to another is told.</summary>
    public static nint CaptureBy(nint handle)
    {
        nint before = Capture;
        Mine.Input.Capture = handle;
        if (before != handle && Of(before) is { } lost)
        {
            Send(lost, Wm.CaptureChanged, 0, handle);
        }
        if (before != 0 && handle == 0)
        {
            Mine.Input.LetGoOfMouse();
            Mine.Wake();
        }
        return before;
    }

    /// <summary>The window in front from now on, each of the two told (WM_NCACTIVATE, WM_ACTIVATE), on its own thread; one of
    /// another thread's that was in front of it is told there. A press of the mouse that brings it there is told apart.</summary>
    public static void Activate(Window window, bool byPress = false)
    {
        if (window.Thread != Environment.CurrentManagedThreadId)
        {
            Queue(window.Thread).Tell(() => Activate(window, byPress));
            return;
        }
        if (window.Destroyed || (Active != window.Handle && !HookCalls.MayFront(window, byPress)))
        {
            return;
        }
        nint front = Foreground;
        Foreground = window.Handle;
        if (Of(front) is { } other && other.Thread != window.Thread)
        {
            Queue(other.Thread).Tell(() =>
            {
                if (Active == front)
                {
                    Deactivate();
                }
            });
        }
        nint before = Active;
        if (before != window.Handle || byPress)
        {
            Raise(window);
        }
        if (before == window.Handle)
        {
            return;
        }
        Mine.Input.Active = window.Handle;
        if (Of(before) is { } was)
        {
            Send(was, Wm.NcActivate, 0);
            Send(was, Wm.Activate, 0, window.Handle);
        }
        if (Active == window.Handle)
        {
            Send(window, Wm.NcActivate, 1);
            Send(window, Wm.Activate, byPress ? 2 : 1, before);
        }
    }

    /// <summary>None of the calling thread's windows is in front any more, nor has the keys.</summary>
    public static void Deactivate()
    {
        (nint before, nint keys) = (Active, Focus);
        Mine.Input.Active = 0;
        Foreground = Foreground == before ? 0 : Foreground;
        if (Of(before) is { } was)
        {
            Send(was, Wm.NcActivate, 0);
            Send(was, Wm.Activate, 0);
        }
        if (Focus == keys && Of(keys) is { } window)
        {
            Mine.Input.FinishComposed();
            Mine.Input.Focus = 0;
            Send(window, Wm.KillFocus);
        }
    }

    /// <summary>A window that no longer shows leaves what it had: one within another the keys to that one, one in front the front to its
    /// owner, else to the next one that can take it.</summary>
    public static void PassOn(Window window)
    {
        if (window.Parent is { } holder)
        {
            if (Focus == window.Handle)
            {
                FocusOn(holder.Handle);
            }
            return;
        }
        if (Active != window.Handle || window.Thread != Environment.CurrentManagedThreadId)
        {
            return;
        }
        Window? next = Of(window.Owner) is { } owner && CanTake(owner.Top) ? owner.Top : Tops.FirstOrDefault(top => CanTake(top) && !top.HasExtended(ExtendedStyle.ToolWindow));
        if (next is null)
        {
            Deactivate();
            return;
        }
        Activate(next);
        Shown.Front(next);

        bool CanTake(Window top) => top != window && top.Thread == window.Thread && top is { IsVisible: true, IsEnabled: true, IsEnding: false } && !top.HasExtended(ExtendedStyle.NoActivate) && !top.Has(Style.Minimize);
    }

    /// <summary>Brings the window a disabled one waits for to the front, the last over it that takes the keys; whether there is one.</summary>
    public static bool ToModal(Window window)
    {
        if (Tops.FirstOrDefault(top => top is { IsVisible: true, IsEnabled: true } && IsOwnedBy(top, window)) is not { } over)
        {
            return false;
        }
        Activate(over);
        Shown.Front(over);
        return true;
    }

    /// <summary>The keys given to a window of the calling thread, or to none, each of the two told; its top window comes to the front
    /// first. The one that had them.</summary>
    public static nint FocusOn(nint handle)
    {
        nint before = Focus;
        if (Of(handle) is { } given && given.Thread != Environment.CurrentManagedThreadId)
        {
            return 0;
        }
        if (before == handle || (handle != 0 && Of(handle) is null))
        {
            return before;
        }
        for (Window? round = Of(handle); round is { IsChild: true }; round = round.Parent)
        {
            if (round.Has(Style.Minimize))
            {
                // Nothing in a window made small within another takes the keys.
                return 0;
            }
        }
        if (Of(handle) is { } asked)
        {
            Activate(asked.Top);
            before = Focus;
        }
        if (before != handle && !HookCalls.May(HookCalls.Focuses, handle, before))
        {
            return 0;
        }
        Mine.Input.FinishComposed();
        Mine.Input.Focus = handle;
        if (Of(handle) is { } gets)
        {
            ScreenReader.Drawn(gets.Top);
        }
        if (Of(before) is { } was)
        {
            Send(was, Wm.KillFocus, handle);
        }
        if (Focus == handle && Of(handle) is { } window)
        {
            Send(window, Wm.SetFocus, before);
        }
        if (Focus == handle)
        {
            Mine.Input.TellComposed();
        }
        return before;
    }

    /// <summary>Forgets a destroyed window wherever it was known.</summary>
    public static void Forget(Window window)
    {
        Leave(window);
        Queue(window.Thread).Forget(window.Handle);
        Foreground = Foreground == window.Handle ? 0 : Foreground;
        Tray.Forget(window.Handle);
        Shown.End(window);
        Interlocked.Decrement(ref window.Class.Windows);
        Handles.Remove(window.Handle);
        window.Pixels?.Dispose();
        window.Pixels = null;
    }
}
