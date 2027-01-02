using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>A thread's messages: those posted, those sent to it from other threads, what the person does to its windows, its timers,
/// its quit.</summary>
internal sealed class MessageQueue
{
    /// <summary>The least a timer waits (USER_TIMER_MINIMUM).</summary>
    private const int LeastTimer = 10;

    /// <summary>How long a message sent to another thread waits for it.</summary>
    public TimeSpan MostSent { get; set; } = TimeSpan.FromSeconds(5);

    private readonly Lock gate = new();
    private readonly LinkedList<Message> posted = [];
    private readonly Queue<Action> sent = [];
    private readonly Dictionary<(nint Window, nint Id), Timer> timers = [];
    private readonly AutoResetEvent woken = new(false);
    private int nextTimer = 0x7000;
    private int? quit;

    private sealed record Timer(long Set, int Every, nint Procedure)
    {
        /// <summary>When it falls due, by the clock it was set by.</summary>
        public long Due => Set + (Every * Stopwatch.Frequency / 1000);

        public int Left => Math.Max(0, Every - (int)Stopwatch.GetElapsedTime(Set).TotalMilliseconds);
    }

    /// <summary>The thread it is of, which makes it, and that thread's number.</summary>
    public Thread Owner { get; } = System.Threading.Thread.CurrentThread;

    public int Thread => Owner.ManagedThreadId;

    /// <summary>What the person does to the thread's windows, and which of them has the keys, the front and the mouse.</summary>
    public ThreadInput Input { get; } = new();

    public Caret Caret { get; } = new();

    /// <summary>How often this thread has looked for a message or run what was sent to it: while that stays, one piece of the program runs by itself.</summary>
    public long Turns { get; private set; }

    public void Wake() => woken.Set();

    /// <summary>Something the person did, from any thread.</summary>
    public void Add(Input input)
    {
        Input.Add(input);
        woken.Set();
    }

    /// <summary>Something to be run here as this thread next looks for a message, not waited for.</summary>
    public void Tell(Action call)
    {
        lock (gate)
        {
            sent.Enqueue(call);
        }
        woken.Set();
    }

    public void Post(Message message)
    {
        lock (gate)
        {
            posted.AddLast(message);
        }
        woken.Set();
    }

    public void Quit(int code)
    {
        quit = code;
        woken.Set();
    }

    /// <summary>A message another thread sends, run here as this thread next looks for one; 0 where it doesn't in time. Windows waits for ever, and runs one where the thread waits
    /// for the sender, which nothing here does. One given up is never run: what it was to read or write is its sender's again.</summary>
    public nint Send(Func<nint> call)
    {
        const int Lies = 0, Runs = 1, GivenUp = 2;
        ManualResetEventSlim done = new();
        (nint answer, int stands) = (0, Lies);
        Tell(() =>
        {
            if (Interlocked.CompareExchange(ref stands, Runs, Lies) != Lies)
            {
                return;
            }
            try
            {
                answer = call();
            }
            finally
            {
                done.Set();
            }
        });
        if (!done.Wait(MostSent))
        {
            if (Interlocked.CompareExchange(ref stands, GivenUp, Lies) == Lies)
            {
                return 0;
            }
            done.Wait();
        }
        return answer;
    }

    /// <summary>Waits here for something another thread does, and answers what is asked of this one meanwhile, so neither waits for the other; no message is taken.</summary>
    public void WaitFor(Task done)
    {
        done.GetAwaiter().OnCompleted(Wake);
        while (!done.IsCompleted)
        {
            RunSent();
            if (!done.IsCompleted)
            {
                woken.WaitOne();
            }
        }
        // What came meanwhile is still to be looked at.
        Wake();
    }

    /// <summary>A timer begun, or begun again under its id: the id, one of the system's where it has no window.</summary>
    public nint Start(nint window, nint id, int every, nint procedure)
    {
        lock (gate)
        {
            id = window == 0 && !timers.ContainsKey((0, id)) ? ++nextTimer : id;
            timers[(window, id)] = new Timer(Stopwatch.GetTimestamp(), Math.Max(LeastTimer, every), procedure);
        }
        woken.Set();
        return id == 0 ? 1 : id;
    }

    public bool Stop(nint window, nint id)
    {
        lock (gate)
        {
            return timers.Remove((window, id));
        }
    }

    /// <summary>A destroyed window's messages and timers let go.</summary>
    public void Forget(nint window)
    {
        Input.Forget(window);
        if (Caret.Window?.Handle == window)
        {
            Caret.End();
        }
        lock (gate)
        {
            for (LinkedListNode<Message>? node = posted.First; node is not null;)
            {
                LinkedListNode<Message>? next = node.Next;
                if (node.Value.Window == window)
                {
                    posted.Remove(node);
                }
                node = next;
            }
            foreach ((nint, nint) key in timers.Keys.Where(key => key.Window == window).ToArray())
            {
                timers.Remove(key);
            }
        }
    }

    /// <summary>The next message for a window and what it holds (every window of the thread for zero) in a range of numbers, in
    /// the system's order: one sent runs at once, then one posted, what the person did, the quit, a window to paint, a timer due.</summary>
    public bool Take(nint window, uint first, uint last, bool remove, out Message message)
    {
        Turns++;
        RunSent();
        Caret.Look();
        PagePlaces.Look();
        Shown.DrawMine(atOnce: false);
        Window? within = Desk.Of(window);
        bool every = first == 0 && last == 0;
        bool Asked(uint number) => every || (number >= first && number <= last);
        lock (gate)
        {
            for (LinkedListNode<Message>? node = posted.First; node is not null; node = node.Next)
            {
                if (Asked(node.Value.Number) && (window == 0 || node.Value.Window == window || (within is not null && Desk.Of(node.Value.Window)?.IsUnder(within) == true)))
                {
                    message = node.Value;
                    if (remove)
                    {
                        posted.Remove(node);
                    }
                    return true;
                }
            }
        }
        if (Input.Take(window, within, first, last, remove, out message))
        {
            return true;
        }
        if ((quit ?? (IsOver || Desk.AreLoopsOver ? 0 : null)) is int code)
        {
            message = new Message { Number = Wm.Quit, W = code };
            quit = remove ? null : quit;
            return true;
        }
        if (Asked(Wm.Paint) && Painter.Waiting(Environment.CurrentManagedThreadId, within) is { } waiting)
        {
            message = new Message { Window = waiting.Handle, Number = Wm.Paint };
            return true;
        }
        if (TakeTimer(window, Asked(Wm.Timer), remove, out message))
        {
            return true;
        }
        Shown.DrawMine(atOnce: true);
        ScreenReader.Look();
        return false;
    }

    /// <summary>The timer that has been due the longest, so one whose program works longer than its time keeps none of the others from their turn.</summary>
    private bool TakeTimer(nint window, bool asked, bool remove, out Message message)
    {
        if (asked)
        {
            lock (gate)
            {
                ((nint Window, nint Id) Key, Timer Timer)? first = null;
                foreach (((nint Window, nint Id) key, Timer timer) in timers)
                {
                    if (timer.Left == 0 && (window == 0 || key.Window == window) && (first is null || timer.Due < first.Value.Timer.Due))
                    {
                        first = (key, timer);
                    }
                }
                if (first is { } due)
                {
                    if (remove)
                    {
                        timers[due.Key] = due.Timer with { Set = Stopwatch.GetTimestamp() };
                    }
                    message = new Message { Window = due.Key.Window, Number = Wm.Timer, W = due.Key.Id, L = due.Timer.Procedure };
                    return true;
                }
            }
        }
        message = default;
        return false;
    }

    private void RunSent()
    {
        while (true)
        {
            Action? call;
            lock (gate)
            {
                if (!sent.TryDequeue(out call))
                {
                    return;
                }
            }
            Turns++;
            call();
        }
    }

    /// <summary>What is to be done once this thread waits for a message in the middle of what it is asked now: it has a question to the person, or a loop of its own.</summary>
    public Action? Asks { get; set; }

    /// <summary>Whether the thread waits for a message, as another thread sees it: also while one lies there for it that woke it, as it runs on only once the system lets it.</summary>
    public bool IsWaiting { get => Volatile.Read(ref isWaiting); private set => Volatile.Write(ref isWaiting, value); }

    private bool isWaiting;

    /// <summary>Which of its waits this is.</summary>
    private long wait;

    /// <summary>Which of its waits the thread rests in, as another thread sees it: it does nothing, and nothing lies there for it to do. Null where it does or something does. The same
    /// one asked twice, it did nothing in between either.</summary>
    public long? Rest
    {
        get
        {
            lock (gate)
            {
                return isWaiting && posted.Count == 0 && sent.Count == 0 && quit is null && timers.Values.All(timer => timer.Left > 0) ? wait : null;
            }
        }
    }

    /// <summary>Whether its windows are being told, or were, that the program ends: from then on each loop of the thread is over at once, but none before, as what a form does then would be
    /// lost.</summary>
    public bool IsOver { get; set; }

    /// <summary>Whether the thread has made a window, as one does that has something to show.</summary>
    public bool HasMade { get; set; }

    /// <summary>How its thread takes the screen's dots an inch (DPI_AWARENESS_CONTEXT), and whether its windows may have children that take them otherwise.</summary>
    public nint Awareness { get; set; } = DpiCalls.Unaware;

    public bool IsMixed { get; set; }

    /// <summary>Waits for a message to come or a timer to fall due, at most so long in milliseconds (forever for -1); whether one did.</summary>
    public bool Wait(int most)
    {
        Asks?.Invoke();
        int asked = most;
        lock (gate)
        {
            foreach (Timer timer in timers.Values)
            {
                most = Sooner(most, timer.Left);
            }
        }
        most = Input.RestsIn is int rests ? Sooner(most, rests) : most;
        most = Caret.Due is int blinks ? Sooner(most, blinks) : most;
        most = ScreenReader.Due is int due ? Sooner(most, due) : most;
        lock (gate)
        {
            wait++;
            IsWaiting = true;
        }
        try
        {
            return woken.WaitOne(most) || most != asked;
        }
        finally
        {
            lock (gate)
            {
                IsWaiting = false;
            }
        }

        static int Sooner(int most, int due) => most < 0 ? due : Math.Min(most, due);
    }
}
