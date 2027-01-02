using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Functions of windows, drawing and keys that programs call by hand and Windows Forms does without (#3595).</summary>
[Answers]
internal static unsafe class ByHandWindowCalls
{
    /// <summary>Shows a window or hides it, at once: what moves meanwhile is for the eye alone.</summary>
    public static int AnimateWindow(nint window, uint milliseconds, uint how)
    {
        const uint Hides = 0x10000, Activates = 0x20000;
        const int Hide = 0, Show = 5, ShowNoActivate = 8;
        if (Desk.Of(window) is not { } shown || shown.IsVisible == ((how & Hides) == 0))
        {
            return 0;
        }
        WindowCalls.ShowWindow(window, (how & Hides) != 0 ? Hide : (how & Activates) != 0 ? Show : ShowNoActivate);
        return 1;
    }

    public static int ShowWindowAsync(nint window, int command) => WindowCalls.ShowWindow(window, command);

    /// <summary>Asks the desktop for the person's eye, which ends it by itself once the window is in front; one that is there is asked for nothing.</summary>
    /// <returns>Whether its bar is lit up, as it is in front.</returns>
    public static int FlashWindow(nint window, int inverts)
    {
        if (Desk.Of(window) is not { } flashed)
        {
            return 0;
        }
        if (Desk.Active == window)
        {
            return 1;
        }
        WindowSystem.It?.Call(flashed.Top.Handle, inverts != 0);
        return 0;
    }

    /// <summary>FLASHWINFO: its size, the window, and how; an end to it (FLASHW_STOP) is no way at all.</summary>
    public static int FlashWindowEx(nint* told) => told == null ? 0 : FlashWindow(told[1], *(int*)(told + 2));

    private static nint held;

    /// <summary>One window at a time is not drawn anew until it is let go of, and then whole.</summary>
    public static int LockWindowUpdate(nint window)
    {
        nint before = Interlocked.Exchange(ref held, window);
        if (window != 0 && before != 0)
        {
            held = before;
            return 0;
        }
        if (Desk.Of(window) is { } still)
        {
            still.IsStill = true;
        }
        if (Desk.Of(before) is { } freed)
        {
            freed.IsStill = false;
            Painter.Invalidate(freed, children: true, frame: true);
        }
        return 1;
    }

    /// <summary>Whether the desktop puts windows' pictures together itself, as every one does.</summary>
    public static int DwmIsCompositionEnabled(int* isSo)
    {
        *isSo = 1;
        return Results.Ok;
    }

    /// <summary>A window's frame isn't drawn into it: a shadow a program asks for so is the system's to give.</summary>
    [Same]
    public static int DwmExtendFrameIntoClientArea(nint window, void* margins) => Results.Ok;

    /// <summary>What the desktop does itself about a window's messages: nothing, as no program draws its frame here.</summary>
    public static int DwmDefWindowProc(nint window, uint message, nint w, nint l, nint* answer) => 0;

    /// <summary>The words of a control by its number within a window.</summary>
    public static int SetDlgItemTextW(nint window, int id, char* text) => WindowCalls.GetDlgItem(window, id) is not 0 and nint item ? WindowCalls.SetWindowTextW(item, text) : 0;

    public static uint GetDlgItemTextW(nint window, int id, char* into, int most)
    {
        if (WindowCalls.GetDlgItem(window, id) is not 0 and nint item)
        {
            return (uint)WindowCalls.GetWindowTextW(item, into, most);
        }
        if (into != null && most > 0)
        {
            *into = '\0';
        }
        return 0;
    }

    /// <summary>Waits until there is a message, as no handle of another's is one here, and no longer than asked: a caret that blinks ends no wait.</summary>
    public static uint MsgWaitForMultipleObjects(uint count, nint* handles, int all, uint milliseconds, uint mask)
    {
        const uint TimedOut = 258;
        long until = milliseconds > int.MaxValue ? long.MaxValue : Ticks.Whole + milliseconds;
        while (!Desk.Mine.Take(0, 0, 0, remove: false, out _))
        {
            long left = until - Ticks.Whole;
            if (left <= 0)
            {
                return TimedOut;
            }
            Desk.Mine.Wait(left > int.MaxValue ? -1 : (int)left);
        }
        return count;
    }

    private sealed class DevicesHeard;

    /// <summary>A window told as devices come and go: the system tells a program none of that here.</summary>
    public static nint RegisterDeviceNotificationW(nint window, void* what, uint how)
    {
        Failures.Tell("a window that asks to hear of devices as they come and go hears of none");
        return Handles.Add(new DevicesHeard());
    }

    public static int UnregisterDeviceNotification(nint heard) => Handles.Of<DevicesHeard>(heard) is not null && Handles.Remove(heard) ? 1 : 0;

    /// <summary>The desktop's own window, which is no program's here.</summary>
    public static nint GetShellWindow() => 0;

    [StructLayout(LayoutKind.Sequential)]
    internal struct CursorTold
    {
        public uint Size;
        public uint Flags;
        public nint Cursor;
        public Point At;
    }

    public static int GetCursorInfo(CursorTold* into)
    {
        (into->Flags, into->Cursor, into->At) = (1, InputCalls.GetCursor(), KeysNow.At);
        return 1;
    }

    /// <summary>The color of a point of what is drawn on (a COLORREF); all ones for one that is outside.</summary>
    public static uint GetPixel(nint context, int x, int y)
    {
        const uint Outside = 0xFFFFFFFF;
        if (DeviceContext.Of(context) is not { } drawn)
        {
            return Outside;
        }
        if (drawn.Window == Desk.Desktop)
        {
            (drawn, x, y) = (Painter.Screened(new Rect(x, y, x + 1, y + 1)), 0, 0);
        }
        if (drawn.Visible is { } shows && !shows.Contains(x + drawn.Offset.X, y + drawn.Offset.Y))
        {
            return Outside;
        }
        // The middle of it, where the surface is drawn finer than the program counts.
        (float across, float down) = ((x + drawn.Offset.X + 0.5f) * drawn.Surface.Scale, (y + drawn.Offset.Y + 0.5f) * drawn.Surface.Scale);
        SKBitmap pixels = drawn.Surface.Bitmap;
        if (across < 0 || down < 0 || across >= pixels.Width || down >= pixels.Height)
        {
            return Outside;
        }
        // What the program wrote into the bits itself is there as well.
        Handles.Of<GdiBitmap>(drawn.State.Bitmap)?.Read(y + drawn.Offset.Y, y + drawn.Offset.Y + 1);
        SKColor color = pixels.GetPixel((int)across, drawn.Surface.RowAt((int)down));
        return (uint)(color.Red | (color.Green << 8) | (color.Blue << 16));
    }

    public static uint SetPixel(nint context, int x, int y, uint color)
    {
        DeviceContext.Of(context)?.Fill(new Rect(x, y, x + 1, y + 1), Contexts.ColorOf(color));
        return GetPixel(context, x, y);
    }

    /// <summary>A key's number by its place on the keyboard, or the other way round, or what it types without others held: on a US keyboard, the one every program is
    /// told it has.</summary>
    public static uint MapVirtualKeyW(uint code, uint how)
    {
        const uint ToPlace = 0, ToKey = 1, ToLetter = 2, ToKeyOfSide = 3, ToPlaceOfSide = 4;
        return how switch
        {
            ToPlace or ToPlaceOfSide => (uint)Math.Max(0, Array.IndexOf(Places, (byte)code)),
            ToKey or ToKeyOfSide => code < Places.Length ? Places[code] : 0u,
            ToLetter => SentCalls.TextOf((int)code, shift: false) is [var letter] ? char.ToUpperInvariant(letter) : 0u,
            _ => 0,
        };
    }

    public static uint MapVirtualKeyExW(uint code, uint how, nint layout) => MapVirtualKeyW(code, how);

    /// <summary>The key that types a letter, with 1 above it where Shift goes with it; all ones where none does.</summary>
    public static short VkKeyScanW(ushort letter)
    {
        const int Shift = 0x100, Keys = 0xDF;
        for (int key = VirtualKey.Space; key <= Keys; key++)
        {
            foreach (bool shift in (ReadOnlySpan<bool>)[false, true])
            {
                if (key is < 0x60 or > 0x6F && SentCalls.TextOf(key, shift) is [var typed] && typed == letter)
                {
                    return (short)(key | (shift ? Shift : 0));
                }
            }
        }
        return (char)letter is '\r' or '\t' or '\b' or '\u001B' ? (short)letter : (short)-1;
    }

    public static short VkKeyScanExW(ushort letter, nint layout) => VkKeyScanW(letter);

    /// <summary>The place of the key that types a letter of the console's old code page, with 1 in the upper half where Shift goes with it; all ones where none does.</summary>
    public static uint OemKeyScan(ushort letter)
    {
        const uint ToPlace = 0, NoKey = uint.MaxValue;
        const int Key = 0xFF, Shift = 0x100, LastOfAll = 0x7E;
        // The code page and .NET's letters are the same up to here; past it a US keyboard has none.
        return letter is >= ' ' and <= LastOfAll && VkKeyScanW(letter) is var typed and not -1 ? MapVirtualKeyW((uint)(typed & Key), ToPlace) | ((typed & Shift) != 0 ? 1u << 16 : 0) : NoKey;
    }

    /// <summary>Keeps the person's own keys and mouse from every program, which Windows lets only an administrator's do; SendKeys asks for it and goes on without.</summary>
    public static int BlockInput(int blocks)
    {
        Failures.Same(nameof(BlockInput));
        return LastError.Is(LastError.AccessDenied);
    }

    /// <summary>The keys of a US keyboard by the numbers of their places (set 1): Escape, the digits, and row by row.</summary>
    private static readonly byte[] Places =
    [
        0, 0x1B, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x30, 0xBD, 0xBB, 0x08, 0x09, 0x51, 0x57, 0x45, 0x52, 0x54, 0x59, 0x55, 0x49, 0x4F, 0x50, 0xDB, 0xDD, 0x0D, 0x11, 0x41, 0x53,
        0x44, 0x46, 0x47, 0x48, 0x4A, 0x4B, 0x4C, 0xBA, 0xDE, 0xC0, 0x10, 0xDC, 0x5A, 0x58, 0x43, 0x56, 0x42, 0x4E, 0x4D, 0xBC, 0xBE, 0xBF, 0xA1, 0x6A, 0x12, 0x20, 0x14, 0x70, 0x71, 0x72, 0x73, 0x74,
        0x75, 0x76, 0x77, 0x78, 0x79, 0x90, 0x91, 0x24, 0x26, 0x21, 0x6D, 0x25, 0x0C, 0x27, 0x6B, 0x23, 0x28, 0x22, 0x2D, 0x2E, 0x2C, 0, 0xE2, 0x7A, 0x7B,
    ];

    /// <summary>A key pressed or let go of, as by a person's hand: in the program's own windows.</summary>
    public static void keybd_event(byte key, byte place, uint does, nint extra)
    {
        const uint Keyboard = 1;
        SentCalls.Sent sent = new() { Kind = Keyboard };
        ushort* told = (ushort*)&sent.X;
        (told[0], told[1], *(uint*)&sent.Y) = (key, place, does & ~0x4u);
        SentCalls.SendInput(1, &sent, sizeof(SentCalls.Sent));
    }

    public static void mouse_event(uint does, uint x, uint y, uint data, nint extra)
    {
        SentCalls.Sent sent = new() { X = (int)x, Y = (int)y, Data = (int)data, Does = does };
        SentCalls.SendInput(1, &sent, sizeof(SentCalls.Sent));
    }
}
