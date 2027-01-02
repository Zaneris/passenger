namespace Passenger.Win32;

/// <summary>What became of a key asked of the system for a program, whatever has the keys.</summary>
internal enum KeyTaken
{
    /// <summary>The system tells of it wherever the person is.</summary>
    Everywhere,

    /// <summary>It gives no program such a key, or only among some: the program hears of it while a window of its own is in front.</summary>
    InFront,

    /// <summary>The person is asked whether it may, and until they agree it is as <see cref="InFront"/>, which is told where that is all it comes to.</summary>
    Asked,

    /// <summary>Another program has it.</summary>
    Refused,
}

/// <summary>Keys a program hears of wherever the person is (RegisterHotKey): asked of the system, and where that gives none, taken from what comes to the program's own
/// windows. Each press is one message to the window, or the thread, that asked.</summary>
[Answers]
internal static class HotkeyCalls
{
    private const uint Alt = 1, Control = 2, Shift = 4, Windows = 8, All = Alt | Control | Shift | Windows, NoRepeat = 0x4000;

    /// <summary>How it is told of, before why.</summary>
    public const string InFrontAlone = "a key the program asked for wherever the person is comes to it only while one of its windows is in front";

    /// <summary>One in force: whose it is, by the number the program gave it, what is held with which key, and whether it is told of once however long it is held.</summary>
    private sealed record Hotkey(int Number, nint Window, int Id, int Thread, uint With, int Key, bool IsOnce);

    private static readonly List<Hotkey> InForce = [];
    private static int made;

    public static int RegisterHotKey(nint window, int id, uint with, uint key)
    {
        bool isOnce = (with & NoRepeat) != 0;
        with &= All;
        if (window != 0 && Desk.Of(window) is null)
        {
            return 0;
        }
        lock (InForce)
        {
            // One whose window is gone is nobody's any more.
            foreach (Hotkey gone in InForce.Where(each => each.Window != 0 && Desk.Of(each.Window) is null).ToArray())
            {
                LetGo(gone);
            }
            if (InForce.Exists(each => each.With == with && each.Key == (int)key))
            {
                return 0;
            }
            int number = ++made;
            KeyTaken taken = WindowSystem.It?.TakeKey(number, (int)key, HeldOf(with), (with & Windows) != 0) ?? KeyTaken.InFront;
            if (taken == KeyTaken.Refused)
            {
                return 0;
            }
            if (taken == KeyTaken.InFront && WindowSystem.It is not null)
            {
                Failures.Tell($"{InFrontAlone}: this desktop gives no program more");
            }
            InForce.Add(new Hotkey(number, window, id, Desk.Of(window)?.Thread ?? Environment.CurrentManagedThreadId, with, (int)key, isOnce));
            return 1;
        }
    }

    public static int UnregisterHotKey(nint window, int id)
    {
        lock (InForce)
        {
            Hotkey[] own = [.. InForce.Where(each => each.Window == window && each.Id == id && (window != 0 || each.Thread == Environment.CurrentManagedThreadId))];
            Array.ForEach(own, LetGo);
            return own.Length > 0 ? 1 : 0;
        }
    }

    private static void LetGo(Hotkey key)
    {
        InForce.Remove(key);
        // Whatever it gave: under Wayland a key is taken of the X server though it tells of it in front alone.
        WindowSystem.It?.LetGoOfKey(key.Number);
    }

    private static HeldKeys HeldOf(uint with) => ((with & Shift) != 0 ? HeldKeys.Shift : 0) | ((with & Control) != 0 ? HeldKeys.Control : 0) | ((with & Alt) != 0 ? HeldKeys.Alt : 0);

    /// <summary>The system says one was pressed.</summary>
    /// <param name="isRepeat">Whether it is held since it was told of before.</param>
    internal static void Pressed(int number, bool isRepeat)
    {
        lock (InForce)
        {
            if (InForce.Find(each => each.Number == number) is { } key && !(isRepeat && key.IsOnce))
            {
                Tell(key);
            }
        }
    }

    /// <summary>Whether a key that came to one of the program's windows is one it asked for, which is told and goes no further.</summary>
    internal static bool Takes(int key, HeldKeys held, bool isRepeat)
    {
        const HeldKeys Matter = HeldKeys.Shift | HeldKeys.Control | HeldKeys.Alt;
        lock (InForce)
        {
            if (InForce.Find(each => each.Key == key && (each.With & Windows) == 0 && HeldOf(each.With) == (held & Matter)) is not { } asked)
            {
                return false;
            }
            if (!(isRepeat && asked.IsOnce))
            {
                Tell(asked);
            }
            return true;
        }
    }

    private static void Tell(Hotkey key) =>
        Desk.Queue(key.Thread).Post(new Message { Window = key.Window, Number = Wm.HotKey, W = key.Id, L = (nint)(key.With | ((uint)key.Key << 16)), Time = Ticks.Now, At = KeysNow.At });
}
