using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>user32's messages: sent, posted, taken and given to their windows, with timers, hooks and the procedures behind a
/// window's own.</summary>
[Answers]
internal static unsafe class MessageCalls
{
    private static readonly Dictionary<string, uint> Registered = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The first number a message or a clipboard's format registered by name may have.</summary>
    private const uint FirstRegistered = 0xC000;

    public static uint RegisterWindowMessageW(char* name) => NumberOf(new string(name));

    /// <summary>The number of a message by its name, the same for each who asks.</summary>
    internal static uint NumberOf(string name)
    {
        lock (Registered)
        {
            return Registered.TryGetValue(name, out uint found) ? found : Registered[name] = FirstRegistered + (uint)Registered.Count;
        }
    }

    public static uint RegisterClipboardFormatW(char* name) => RegisterWindowMessageW(name);

    public static int GetClipboardFormatNameW(uint format, char* into, int room) => NameOf(format) is { } name ? Strings.Put(name, into, room) : 0;

    /// <summary>The name a number was registered by; null for none.</summary>
    internal static string? NameOf(uint number)
    {
        lock (Registered)
        {
            return Registered.FirstOrDefault(each => each.Value == number).Key;
        }
    }

    [HandsOn]
    public static nint SendMessageW(nint handle, uint message, nint w, [HasText] nint l) => Desk.Of(handle) is { } window ? Desk.Send(window, message, w, l) : 0;

    /// <summary>SendMessage as a library names it with no letter; text it gives is .NET's own there, UTF-8, so a message that carries
    /// some is given it as Windows' own procedures read it.</summary>
    [HandsOn]
    public static nint SendMessage(nint handle, uint message, nint w, nint l)
    {
        const uint CueBanner = 0x1501, ComboCueBanner = 0x1703;
        if (message is not (Wm.SetText or CueBanner or ComboCueBanner) || l == 0)
        {
            return SendMessageW(handle, message, w, l);
        }
        fixed (char* text = Marshal.PtrToStringUTF8(l))
        {
            return SendMessageW(handle, message, w, (nint)text);
        }
    }

    public static nint SendMessageTimeoutW(nint handle, uint message, nint w, [HasText] nint l, uint flags, uint timeout, nint* answer)
    {
        if (Desk.Of(handle) is null)
        {
            return 0;
        }
        nint answered = SendMessageW(handle, message, w, l);
        if (answer != null)
        {
            *answer = answered;
        }
        return 1;
    }

    /// <summary>Sends a message and has the caller told of the answer (SENDASYNCPROC) once it next looks for messages.</summary>
    public static int SendMessageCallbackW(nint handle, uint message, nint w, [HasText] nint l, delegate* unmanaged<nint, uint, nint, nint, void> told, nint data)
    {
        if (Desk.Of(handle) is null)
        {
            return 0;
        }
        TellAnswer(handle, message, SendMessageW(handle, message, w, l), told, data);
        return 1;
    }

    internal static void TellAnswer(nint handle, uint message, nint answer, delegate* unmanaged<nint, uint, nint, nint, void> told, nint data) => Desk.Mine.Tell(() => told(handle, message, data, answer));

    /// <summary>A message left for a window's thread, or for the calling thread where it names no window.</summary>
    public static int PostMessageW(nint handle, uint message, nint w, nint l)
    {
        Window? window = Desk.Of(handle);
        if (handle != 0 && window is null)
        {
            return 0;
        }
        (window is null ? Desk.Mine : Desk.Queue(window.Thread)).Post(new Message { Window = handle, Number = message, W = w, L = l, Time = Ticks.Now });
        return 1;
    }

    public static int PostThreadMessageW(uint thread, uint message, nint w, nint l)
    {
        Desk.Queue((int)thread).Post(new Message { Number = message, W = w, L = l, Time = Ticks.Now });
        return 1;
    }

    public static void PostQuitMessage(int code) => Desk.Mine.Quit(code);

    [HandsOn]
    public static nint CallWindowProcW(delegate* unmanaged<nint, uint, nint, nint, nint> procedure, nint window, uint message, nint w, nint l)
    {
        Desk.Mine.Input.LeftOver(message, w);
        return procedure == null ? 0 : Desk.Call((nint)procedure, window, message, w, l);
    }

    public static int GetMessageW(Message* into, nint window, uint first, uint last)
    {
        Message message;
        while (!Take(window, first, last, forGood: true, out message))
        {
            Desk.Mine.Wait(-1);
        }
        *into = message;
        return message.Number == Wm.Quit ? 0 : 1;
    }

    /// <summary>The next message no hook refuses; one that is refused is gone, whether it was to be taken or only looked at.</summary>
    private static bool Take(nint window, uint first, uint last, bool forGood, out Message message)
    {
        while (Desk.Mine.Take(window, first, last, forGood, out message))
        {
            if (HookCalls.Lets(ref message, forGood))
            {
                return true;
            }
            if (!forGood)
            {
                Desk.Mine.Take(window, message.Number, message.Number, remove: true, out _);
            }
        }
        return false;
    }

    public static int PeekMessageW(Message* into, nint window, uint first, uint last, uint how)
    {
        const uint Remove = 1;
        bool found = Take(window, first, last, (how & Remove) != 0, out Message message);
        *into = message;
        return found ? 1 : 0;
    }

    public static int TranslateMessage(Message* message) => Desk.Mine.Input.Translate(*message) ? 1 : 0;

    internal static nint Dispatch(Message message)
    {
        if (message.Number == Wm.Timer && message.L != 0)
        {
            ((delegate* unmanaged<nint, uint, nint, uint, void>)message.L)(message.Window, Wm.Timer, message.W, Ticks.Now);
            return 0;
        }
        if (Desk.Of(message.Window) is not { } window)
        {
            return 0;
        }
        try
        {
            return Desk.Deliver(window, message.Number, message.W, message.L);
        }
        // Windows' kernel is what has a window painted.
        catch (Exception thrown) when (message.Number == Wm.Paint && Failures.Ends(nameof(DispatchMessageW), thrown))
        {
            throw;
        }
    }

    [HandsOn]
    public static nint DispatchMessageW(Message* message) => Dispatch(*message);

    [HandsOn]
    public static nint DispatchMessageA(Message* message) => Dispatch(*message);

    public static int WaitMessage()
    {
        Desk.Mine.Wait(-1);
        return 1;
    }

    /// <summary>Waits for a message, or for one of some events: no handle of another's is one here, so only for the time asked.</summary>
    public static uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint timeout, uint mask, uint flags)
    {
        const uint TimedOut = 258;
        return Desk.Mine.Wait(timeout > int.MaxValue ? -1 : (int)timeout) ? count : TimedOut;
    }

    private static MessageQueue QueueOf(nint window) => Desk.Of(window) is { } held ? Desk.Queue(held.Thread) : Desk.Mine;

    public static nint SetTimer(nint window, nint id, uint every, nint procedure) => window != 0 && Desk.Of(window) is null ? 0 : QueueOf(window).Start(window, id, (int)Math.Min(every, int.MaxValue), procedure);

    public static int KillTimer(nint window, nint id) => QueueOf(window).Stop(window, id) ? 1 : 0;

    /// <summary>What a screen reader would hear is told to nobody.</summary>
    [Same]
    public static nint SetWinEventHook(uint first, uint last, nint module, nint procedure, uint process, uint thread, uint flags) => Handles.Add(new EventsHeard());

    public static int UnhookWinEvent(nint hook) => Handles.Of<EventsHeard>(hook) is not null && Handles.Remove(hook) ? 1 : 0;

    private sealed class EventsHeard;

    public static void NotifyWinEvent(uint what, nint window, int id, int child)
    {
        if (ScreenReader.Listens && Desk.Of(window) is { } changed)
        {
            ScreenReader.Drawn(changed.Top);
        }
    }

    public static nint DefWindowProcW(nint handle, uint message, nint w, nint l)
    {
        Desk.Mine.Input.LeftOver(message, w);
        return Desk.Of(handle) is { } window ? DefaultProcedure.Answer(window, message, w, l) : 0;
    }
}
