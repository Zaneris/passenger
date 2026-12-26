using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a program hooks into (SetWindowsHookEx): each hook is told of what comes, the newest first and the older ones by it, and may refuse it. Programs move and
/// name a message box so, and hear keys and the mouse before their windows do.</summary>
[Answers]
internal static unsafe class HookCalls
{
    /// <summary>WH_: messages taken from the queue, messages sent, what becomes of windows, the mouse, keys, answers to messages sent, and the last two whatever thread.</summary>
    internal const int OfKeys = 2, OfTaken = 3, OfSent = 4, OfWindows = 5, OfMouse = 7, OfAnswered = 12, OfAllKeys = 13, OfAllMouse = 14;

    /// <summary>What a hook on windows is told of (HCBT_).</summary>
    internal const int Stands = 1, Makes = 3, Ends = 4, Fronts = 5, Commands = 8, Focuses = 9;

    /// <summary>What is typed for every program, kept or played back, which Windows refuses a program by now.</summary>
    private const int Records = 0, PlaysBack = 1;

    private const int Kinds = 16;

    /// <summary>One hook, by the thread it is on: 0 for every one of the program's.</summary>
    private sealed record Hook(int Kind, nint Procedure, int Thread, int Maker);

    /// <summary>Those of each kind, the newest first, made anew at each change, so one may go while it is called.</summary>
    private static readonly Hook[][] Set = [.. Enumerable.Repeat(Array.Empty<Hook>(), Kinds)];
    private static readonly Lock Changing = new();

    /// <summary>The hook that is told on this thread now.</summary>
    [ThreadStatic]
    private static Hook? told;

    public static nint SetWindowsHookExW(int kind, nint procedure, nint module, uint thread)
    {
        const int Filter = -1;
        if (kind is < Filter or >= Kinds - 1)
        {
            return LastError.Is(LastError.WrongHookKind);
        }
        if (kind is Records or PlaysBack)
        {
            // SendKeys tries it first and sends the keys itself where it is refused; taken and never called, it would be waited for without end.
            return LastError.Is(LastError.AccessDenied);
        }
        bool isOfAll = kind is OfAllKeys or OfAllMouse;
        if (thread == 0 && module == 0 && !isOfAll)
        {
            return LastError.Is(LastError.NoModule);
        }
        if (isOfAll)
        {
            Failures.Tell("a hook on every program's keys or mouse hears of them while one of the program's own windows has them: no system here gives a program more unasked");
        }
        else if (kind is not (OfKeys or OfTaken or OfSent or OfWindows or OfMouse or OfAnswered))
        {
            Failures.Tell($"a hook of kind {kind} is taken and never called");
        }
        // A thread by .NET's old name for it (AppDomain.GetCurrentThreadId) is the system's number, which is none of ours: the one that asks is meant.
        int mine = Environment.CurrentManagedThreadId;
        Hook made = new(kind, procedure, thread == 0 ? 0 : Desk.HasQueue((int)thread) ? (int)thread : mine, mine);
        if (kind >= 0)
        {
            lock (Changing)
            {
                Set[kind] = [made, .. Set[kind]];
            }
        }
        return Handles.Add(made);
    }

    public static int UnhookWindowsHookEx(nint hook)
    {
        if (Handles.Of<Hook>(hook) is not { } gone || !Handles.Remove(hook))
        {
            return LastError.Is(LastError.WrongHook);
        }
        if (gone.Kind >= 0)
        {
            lock (Changing)
            {
                Set[gone.Kind] = [.. Set[gone.Kind].Where(each => !ReferenceEquals(each, gone))];
            }
        }
        return 1;
    }

    /// <summary>Tells the next older hook of the kind under way, whichever a program names.</summary>
    public static nint CallNextHookEx(nint hook, int code, nint w, nint l) => told is { } now ? Tell(now.Kind, now, code, w, l) : 0;

    internal static bool Has(int kind) => Set[kind].Length > 0;

    /// <summary>Tells the hooks of a kind on this thread; what they give back, 0 where there is none.</summary>
    private static nint Tell(int kind, Hook? after, int code, nint w, nint l)
    {
        int here = Environment.CurrentManagedThreadId;
        Hook[] all = Set[kind];
        Hook? next = all.Skip(after is null ? 0 : Array.IndexOf(all, after) + 1).FirstOrDefault(each => each.Thread == 0 || each.Thread == here);
        if (next is null)
        {
            return 0;
        }
        // One on every program's keys is told on the thread that made it, which takes its messages.
        if (kind is OfAllKeys or OfAllMouse && next.Maker != here)
        {
            return Desk.Queue(next.Maker).Send(() => Call(next, code, w, l));
        }
        return Call(next, code, w, l);
    }

    private static nint Call(Hook hook, int code, nint w, nint l)
    {
        Hook? before = told;
        told = hook;
        try
        {
            return ((delegate* unmanaged<int, nint, nint, nint>)hook.Procedure)(code, w, l);
        }
        finally
        {
            told = before;
        }
    }

    /// <summary>Whether what becomes of a window may: no hook refuses it.</summary>
    internal static bool May(int what, nint w, nint l = 0) => !Has(OfWindows) || Tell(OfWindows, null, what, w, l) == 0;

    /// <summary>CBT_CREATEWND and CBTACTIVATESTRUCT: what a window is made of, and by what one comes to the front.</summary>
    internal static bool MayMake(Window window, Creating* asked)
    {
        nint* about = stackalloc nint[2] { (nint)asked, 0 };
        return May(Makes, window.Handle, (nint)about);
    }

    internal static bool MayFront(Window window, bool byPress)
    {
        // Windows names the window itself as the one in front already.
        nint* about = stackalloc nint[2] { byPress ? 1 : 0, window.Handle };
        return May(Fronts, window.Handle, (nint)about);
    }

    /// <summary>A message on its way to a window of this thread, and what the window answers: hooks are told of both and change neither.</summary>
    internal static nint Around(Window window, uint message, nint w, nint l)
    {
        if (Has(OfSent))
        {
            nint* sent = stackalloc nint[4] { l, w, (nint)message, window.Handle };
            Tell(OfSent, null, 0, 0, (nint)sent);
        }
        nint answer = Desk.Deliver(window, message, w, l);
        if (Has(OfAnswered))
        {
            nint* answered = stackalloc nint[5] { answer, l, w, (nint)message, window.Handle };
            Tell(OfAnswered, null, 0, 0, (nint)answered);
        }
        return answer;
    }

    /// <summary>KBDLLHOOKSTRUCT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyTold
    {
        public uint Key, Place, How, Time;
        public nint Extra;
    }

    /// <summary>MOUSEHOOKSTRUCTEX and MSLLHOOKSTRUCT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseTold
    {
        public Point At;
        public nint Window;
        public uint Part;
        public nint Extra;
        public uint Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AnyMouseTold
    {
        public Point At;
        public uint Data, How, Time;
        public nint Extra;
    }

    /// <summary>A message the program is about to take, or to look at: keys and the mouse go by the hooks on those first, then every message by the hooks on messages,
    /// which may change it.</summary>
    /// <returns>Whether it is still the program's: one a hook refuses is gone.</returns>
    internal static bool Lets(ref Message message, bool forGood)
    {
        const int LooksOnly = 3;
        const uint Wheel = 0x20A, SideWheel = 0x20E, FirstOfFrame = 0xA0, LastOfFrame = 0xAD, FirstMouse = 0x200, ToMouse = FirstMouse - FirstOfFrame;
        if (message.Number is Wm.KeyDown or Wm.KeyUp or Wm.SystemKeyDown or Wm.SystemKeyUp)
        {
            if (forGood && Has(OfAllKeys))
            {
                const uint WithAlt = 0x20, Up = 0x80;
                KeyTold key = new()
                {
                    Key = (uint)message.W, Place = (uint)(message.L >> 16) & 0xFF, Time = message.Time,
                    How = ((uint)(message.L >> 24) & 1) | (message.Number is Wm.SystemKeyDown or Wm.SystemKeyUp ? WithAlt : 0) | (message.Number is Wm.KeyUp or Wm.SystemKeyUp ? Up : 0),
                };
                if (Tell(OfAllKeys, null, 0, (nint)message.Number, (nint)(&key)) != 0)
                {
                    return false;
                }
            }
            if (Has(OfKeys) && Tell(OfKeys, null, forGood ? 0 : LooksOnly, message.W, message.L) != 0)
            {
                return false;
            }
        }
        else if (message.Number is >= FirstMouse and <= SideWheel or >= FirstOfFrame and <= LastOfFrame)
        {
            bool isOfFrame = message.Number <= LastOfFrame;
            uint data = message.Number is Wheel or SideWheel ? (uint)message.W & 0xFFFF0000 : 0;
            if (forGood && Has(OfAllMouse))
            {
                AnyMouseTold any = new() { At = message.At, Data = data, Time = message.Time };
                if (Tell(OfAllMouse, null, 0, (nint)(isOfFrame ? message.Number + ToMouse : message.Number), (nint)(&any)) != 0)
                {
                    return false;
                }
            }
            if (Has(OfMouse))
            {
                MouseTold mouse = new() { At = message.At, Window = message.Window, Part = isOfFrame ? (uint)message.W : Hit.Client, Data = data };
                if (Tell(OfMouse, null, forGood ? 0 : LooksOnly, (nint)message.Number, (nint)(&mouse)) != 0)
                {
                    return false;
                }
            }
        }
        if (Has(OfTaken))
        {
            Message seen = message;
            Tell(OfTaken, null, 0, forGood ? 1 : 0, (nint)(&seen));
            message = seen;
        }
        return true;
    }
}
