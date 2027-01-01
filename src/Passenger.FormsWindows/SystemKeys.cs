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
        if (KeyPlaces.OnMac(key) is not { } place)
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
        const int Pressed = 2, WithAt = 28;
        for (byte* told = xcb_wait_for_event(connection); told != null; told = xcb_wait_for_event(connection))
        {
            (int kind, byte place, ushort with) = (told[0] & 0x7F, told[1], *(ushort*)(told + WithAt));
            NativeMemory.Free(told);
            int number;
            lock (taken)
            {
                number = kind == Pressed ? taken.GetValueOrDefault((place, (ushort)(with & Matter))) : 0;
            }
            if (number != 0)
            {
                Heard.Hotkey(number);
            }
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

/// <summary>Where Windows' keys are for the system: a Mac's numbers of places, and X's signs, of a US keyboard as Windows' own numbers are.</summary>
internal static class KeyPlaces
{
    private const int F1 = 0x70, F24 = 0x87, NumberPad0 = 0x60, NumberPad9 = 0x69, Decimal = 0x6E;

    private static readonly Dictionary<int, uint> Mac = Told(
        "A0 S1 D2 F3 H4 G5 Z6 X7 C8 V9 B11 Q12 W13 E14 R15 Y16 T17 1:18 2:19 3:20 4:21 6:22 5:23 9:25 7:26 8:28 0:29 O31 U32 I34 P35 L37 J38 K40 N45 M46",
        [(0xBB, 24), (0xBD, 27), (0xDD, 30), (0xDB, 33), (0x0D, 36), (0xDE, 39), (0xBA, 41), (0xDC, 42), (0xBC, 43), (0xBF, 44), (0xBE, 47), (0x09, 48), (0x20, 49), (0xC0, 50), (0x08, 51), (0x1B, 53), (0x70, 122), (0x71, 120), (0x72, 99), (0x73, 118), (0x74, 96),
            (0x75, 97), (0x76, 98), (0x77, 100), (0x78, 101), (0x79, 109), (0x7A, 103), (0x7B, 111), (0x7C, 105), (0x7D, 107), (0x7E, 113), (0x24, 115), (0x21, 116), (0x2E, 117), (0x23, 119), (0x22, 121), (0x25, 123), (0x27, 124), (0x28, 125), (0x26, 126),
            (0x60, 82), (0x61, 83), (0x62, 84), (0x63, 85), (0x64, 86), (0x65, 87), (0x66, 88), (0x67, 89), (0x68, 91), (0x69, 92), (0x6E, 65), (0x6A, 67), (0x6B, 69), (0x6F, 75), (0x6D, 78)]);

    private static readonly Dictionary<int, uint> Signs = Told(string.Empty,
        [(0xBB, '='), (0xBD, '-'), (0xDD, ']'), (0xDB, '['), (0xDE, '\''), (0xBA, ';'), (0xDC, '\\'), (0xBC, ','), (0xBF, '/'), (0xBE, '.'), (0x20, ' '), (0xC0, '`'), (0x08, 0xFF08), (0x09, 0xFF09), (0x0D, 0xFF0D), (0x13, 0xFF13), (0x91, 0xFF14), (0x1B, 0xFF1B),
            (0x24, 0xFF50), (0x25, 0xFF51), (0x26, 0xFF52), (0x27, 0xFF53), (0x28, 0xFF54), (0x21, 0xFF55), (0x22, 0xFF56), (0x23, 0xFF57), (0x2C, 0xFF61), (0x2D, 0xFF63), (0x2E, 0xFFFF), (0x6A, 0xFFAA), (0x6B, 0xFFAB), (0x6D, 0xFFAD), (0x6F, 0xFFAF), (0x6E, Point), (0x5D, 0xFF67), (0xE2, '<'),
            (0xA6, 0x1008FF26), (0xA7, 0x1008FF27), (0xA8, 0x1008FF29), (0xA9, 0x1008FF28), (0xAA, 0x1008FF1B), (0xAB, 0x1008FF30), (0xAC, 0x1008FF18), (0xAD, 0x1008FF12), (0xAE, 0x1008FF11), (0xAF, 0x1008FF13), (0xB0, 0x1008FF17),
            (0xB1, 0x1008FF16), (0xB2, 0x1008FF15), (0xB3, 0x1008FF14), (0xB4, 0x1008FF19), (0xB5, 0x1008FF32)]);

    private static Dictionary<int, uint> Told(string letters, (int Key, uint Place)[] others)
    {
        Dictionary<int, uint> told = others.ToDictionary(each => each.Key, each => each.Place);
        foreach (string each in letters.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            told[each[0]] = uint.Parse(each.AsSpan(1).TrimStart(':'), System.Globalization.CultureInfo.InvariantCulture);
        }
        return told;
    }

    /// <summary>The decimal key of the keypad, which some keyboards have a comma on.</summary>
    public const uint Point = 0xFFAE, Comma = 0xFFAC;

    /// <summary>Whether a key is only there while Num Lock is on.</summary>
    public static bool IsOfNumLock(int key) => key is (>= NumberPad0 and <= NumberPad9) or Decimal;

    public static uint? OnMac(int key) => Mac.TryGetValue(key, out uint place) ? place : null;

    /// <summary>The key at one of a Mac's places; 0 for none.</summary>
    public static int KeyAtMacs(uint place) => Mac.FirstOrDefault(each => each.Value == place).Key;

    public static uint? OnX(int key)
    {
        const uint FirstF = 0xFFBE, FirstOfPad = 0xFFB0;
        return key is >= 'A' and <= 'Z' ? (uint)(key - 'A' + 'a') : key is >= '0' and <= '9' ? (uint)key : key is >= F1 and <= F24 ? FirstF + (uint)(key - F1) : key is >= NumberPad0 and <= NumberPad9 ? FirstOfPad + (uint)(key - NumberPad0) : Signs.TryGetValue(key, out uint sign) ? sign : null;
    }
}
