using System.Runtime.InteropServices;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Keys the system tells the program of wherever the person is: a Mac's hot keys, and on Linux an X server's, or below a Wayland
/// desktop its portal's (<see cref="PortalKeys"/>), as the X server hears of them there only while a program that uses X has the keys.</summary>
internal abstract class SystemKeys
{
    /// <summary>The system's, made as the first key is asked for, on the windows' thread.</summary>
    public static SystemKeys Made() => OperatingSystem.IsMacOS() ? new MacKeys() : Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } ? new PortalKeys() : new XKeys();

    public abstract KeyTaken Take(int number, int key, HeldKeys held, bool withSystems);

    public abstract void LetGo(int number);
}

/// <summary>What the system made of a key asked for, which the program's thread waits for a moment.</summary>
internal sealed class KeyAnswer
{
    private static readonly TimeSpan AMoment = TimeSpan.FromSeconds(2);

    private readonly ManualResetEventSlim done = new();
    private KeyTaken taken = KeyTaken.InFront;

    public void Is(KeyTaken what)
    {
        taken = what;
        done.Set();
    }

    public KeyTaken Wait() => done.Wait(AMoment) ? taken : KeyTaken.InFront;
}

/// <summary>A Mac's hot keys (Carbon's, which no newer way has taken the place of): they need no permission of the person's, and another program that has one keeps it.</summary>
internal sealed unsafe partial class MacKeys : SystemKeys
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const uint Keyboard = 0x6B657962, HotkeyPressed = 5, Direct = 0x2D2D2D2D, HotkeyId = 0x686B6964, Ours = 0x5061734B;

    [StructLayout(LayoutKind.Sequential)]
    private struct Named
    {
        public uint Of;
        public uint Number;
    }

    private readonly Dictionary<int, nint> taken = [];

    public MacKeys()
    {
        Named* pressed = stackalloc Named[1] { new Named { Of = Keyboard, Number = HotkeyPressed } };
        nint handler;
        _ = InstallEventHandler(GetApplicationEventTarget(), (nint)(delegate* unmanaged<nint, nint, nint, int>)&Heard, 1, pressed, 0, &handler);
    }

    [UnmanagedCallersOnly]
    private static int Heard(nint next, nint told, nint given)
    {
        Named which;
        if (GetEventParameter(told, Direct, HotkeyId, null, (nuint)sizeof(Named), null, &which) == 0 && which.Of == Ours)
        {
            Win32.Heard.Hotkey((int)which.Number);
        }
        return 0;
    }

    public override KeyTaken Take(int number, int key, HeldKeys held, bool withSystems)
    {
        const uint Command = 0x100, Shift = 0x200, Option = 0x800, Control = 0x1000;
        if (KeyPlaces.OnMac(key, MacLayout.Typed) is not { } place)
        {
            return KeyTaken.InFront;
        }
        uint with = (held.HasFlag(HeldKeys.Shift) ? Shift : 0) | (held.HasFlag(HeldKeys.Control) ? Control : 0) | (held.HasFlag(HeldKeys.Alt) ? Option : 0) | (withSystems ? Command : 0);
        nint made;
        if (RegisterEventHotKey(place, with, new Named { Of = Ours, Number = (uint)number }, GetApplicationEventTarget(), 0, &made) != 0)
        {
            return KeyTaken.Refused;
        }
        taken[number] = made;
        return KeyTaken.Everywhere;
    }

    public override void LetGo(int number)
    {
        if (taken.Remove(number, out nint made))
        {
            _ = UnregisterEventHotKey(made);
        }
    }

    [LibraryImport(Carbon)]
    private static partial nint GetApplicationEventTarget();

    [LibraryImport(Carbon)]
    private static partial int InstallEventHandler(nint target, nint handler, uint count, Named* kinds, nint given, nint* made);

    [LibraryImport(Carbon)]
    private static partial int GetEventParameter(nint told, uint name, uint type, uint* actualType, nuint room, nuint* actualSize, void* into);

    [LibraryImport(Carbon)]
    private static partial int RegisterEventHotKey(uint place, uint with, Named id, nint target, uint options, nint* made);

    [LibraryImport(Carbon)]
    private static partial int UnregisterEventHotKey(nint made);
}

/// <summary>An X server's keys, on a connection of their own that a thread listens to: grabbed on the root window, once for each lock that may be on.</summary>
internal sealed unsafe partial class XKeys : SystemKeys
{
    private const string Library = "libxcb.so.1";
    private const ushort Shift = 1, CapsLock = 2, Control = 4, Alt = 8, NumLock = 0x10, Super = 0x40, Matter = Shift | Control | Alt | Super;

    private static readonly ushort[] Locks = [0, CapsLock, NumLock, CapsLock | NumLock];

    private readonly nint connection;
    private readonly uint root;
    private readonly Dictionary<uint, byte> places = [];
    private readonly Dictionary<(byte Place, ushort With), int> taken = [];

    public XKeys()
    {
        try
        {
            int screen;
            connection = xcb_connect(0, &screen);
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            return;
        }
        if (xcb_connection_has_error(connection) != 0)
        {
            xcb_disconnect(connection);
            connection = 0;
            return;
        }
        // xcb_setup_t: the first and the last of the keyboard's places; the first screen begins with its root.
        const int FirstPlace = 34, LastPlace = 35, Reply = 32;
        byte* setup = xcb_get_setup(connection);
        (byte first, byte last) = (setup[FirstPlace], setup[LastPlace]);
        root = *(uint*)xcb_setup_roots_iterator(setup).Data;
        byte* told = xcb_get_keyboard_mapping_reply(connection, xcb_get_keyboard_mapping(connection, first, (byte)(last - first + 1)), 0);
        if (told != null)
        {
            // Behind the reply's head, so many meanings of each place in turn: the first is what it types by itself, and a digit of the keypad is the second of its key.
            int each = told[1];
            for (int meaning = 0; meaning < Math.Min(each, 2); meaning++)
            {
                for (int at = 0; at <= last - first; at++)
                {
                    places.TryAdd(((uint*)(told + Reply))[(at * each) + meaning], (byte)(first + at));
                }
            }
            NativeMemory.Free(told);
        }
        new Thread(Listen) { IsBackground = true, Name = "Hot keys" }.Start();
    }

    private void Listen()
    {
        const int Pressed = 2, LetGo = 3, TimeAt = 4, WithAt = 28;
        (byte Place, uint Time) up = default;
        for (byte* told = xcb_wait_for_event(connection); told != null; told = xcb_wait_for_event(connection))
        {
            (int kind, byte place, uint time, ushort with) = (told[0] & 0x7F, told[1], *(uint*)(told + TimeAt), *(ushort*)(told + WithAt));
            NativeMemory.Free(told);
            int number;
            lock (taken)
            {
                number = kind == Pressed ? taken.GetValueOrDefault((place, (ushort)(with & Matter))) : 0;
            }
            if (number != 0)
            {
                // A key that is held is told as let go of and pressed again in one moment.
                Heard.Hotkey(number, isRepeat: up == (place, time));
            }
            up = kind == LetGo ? (place, time) : default;
        }
    }

    public override KeyTaken Take(int number, int key, HeldKeys held, bool withSystems)
    {
        const byte Goes = 1;
        if (connection == 0 || KeyPlaces.OnX(key) is not { } sign || !(places.TryGetValue(sign, out byte place) || (sign == KeyPlaces.Point && places.TryGetValue(KeyPlaces.Comma, out place))))
        {
            return KeyTaken.InFront;
        }
        ushort with = (ushort)((held.HasFlag(HeldKeys.Shift) ? Shift : 0) | (held.HasFlag(HeldKeys.Control) ? Control : 0) | (held.HasFlag(HeldKeys.Alt) ? Alt : 0) | (withSystems ? Super : 0));
        // With Num Lock off the keypad's digits are other keys, as Windows has them too.
        foreach (ushort on in Locks.Where(lit => !KeyPlaces.IsOfNumLock(key) || (lit & NumLock) != 0))
        {
            void* refused = xcb_request_check(connection, xcb_grab_key_checked(connection, 0, root, (ushort)(with | on), place, Goes, Goes));
            if (refused != null)
            {
                NativeMemory.Free(refused);
                Release(place, with);
                return KeyTaken.Refused;
            }
        }
        lock (taken)
        {
            taken[(place, with)] = number;
        }
        // Under Wayland the X server hears of a key only where the desktop hands it one.
        return Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } ? KeyTaken.InFront : KeyTaken.Everywhere;
    }

    public override void LetGo(int number)
    {
        lock (taken)
        {
            foreach ((byte place, ushort with) in taken.Where(each => each.Value == number).Select(each => each.Key).ToArray())
            {
                taken.Remove((place, with));
                Release(place, with);
            }
        }
    }

    private void Release(byte place, ushort with)
    {
        foreach (ushort on in Locks)
        {
            _ = xcb_ungrab_key(connection, place, root, (ushort)(with | on));
        }
        _ = xcb_flush(connection);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Screens
    {
        public void* Data;
        public int Rest;
        public int Index;
    }

    [LibraryImport(Library)]
    private static partial nint xcb_connect(nint display, int* screen);

    [LibraryImport(Library)]
    private static partial int xcb_connection_has_error(nint connection);

    [LibraryImport(Library)]
    private static partial void xcb_disconnect(nint connection);

    [LibraryImport(Library)]
    private static partial byte* xcb_get_setup(nint connection);

    [LibraryImport(Library)]
    private static partial Screens xcb_setup_roots_iterator(byte* setup);

    [LibraryImport(Library)]
    private static partial uint xcb_get_keyboard_mapping(nint connection, byte first, byte count);

    [LibraryImport(Library)]
    private static partial byte* xcb_get_keyboard_mapping_reply(nint connection, uint asked, nint error);

    [LibraryImport(Library)]
    private static partial byte* xcb_wait_for_event(nint connection);

    [LibraryImport(Library)]
    private static partial uint xcb_grab_key_checked(nint connection, byte ownerHears, uint window, ushort with, byte place, byte pointer, byte keyboard);

    [LibraryImport(Library)]
    private static partial uint xcb_ungrab_key(nint connection, byte place, uint window, ushort with);

    [LibraryImport(Library)]
    private static partial void* xcb_request_check(nint connection, uint asked);

    [LibraryImport(Library)]
    private static partial int xcb_flush(nint connection);
}
