using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a program does with the mouse and the keys itself, as a person would (SendInput, and Windows Forms' SendKeys over it): it
/// reaches the program's own windows as a person's hands do, and no other program's. The mouse is moved only where no system shows
/// the windows, as a system's own is not a program's to move.</summary>
[Answers]
internal static unsafe class SentCalls
{
    private const uint Mouse = 0, Keyboard = 1;

    /// <summary>INPUT, a mouse's; a key's number and flags lie where the mouse's place does.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Sent
    {
        public uint Kind;
        private readonly uint padding;
        public int X, Y, Data;
        public uint Does, Time;
        public nint Extra;
    }

    public static int SetCursorPos(int x, int y)
    {
        if (WindowSystem.It is not null)
        {
            Failures.Same(nameof(SetCursorPos));
            return 1;
        }
        Heard.OnScreen(new PointerMoved(InputCalls.OnScreen(new Point(x, y))));
        return 1;
    }

    public static uint SendInput(uint count, Sent* given, int size)
    {
        for (uint i = 0; i < count; i++)
        {
            switch (given[i].Kind)
            {
                case Mouse:
                    Use(given[i]);
                    break;
                case Keyboard:
                    ushort* key = (ushort*)&given[i].X;
                    Press(key[0], (char)key[1], *(uint*)&given[i].Y);
                    break;
            }
        }
        return count;
    }

    private static void Use(in Sent mouse)
    {
        const uint Moves = 0x1, Turns = 0x800, TurnsAcross = 0x1000, Absolute = 0x8000;
        const int Whole = 0x10000;
        uint does = mouse.Does;
        if ((does & Moves) != 0)
        {
            Rect screen = Screen.Together;
            Point at = KeysNow.At;
            _ = (does & Absolute) != 0 ? SetCursorPos(screen.Left + (int)((long)mouse.X * screen.Width / Whole), screen.Top + (int)((long)mouse.Y * screen.Height / Whole)) : SetCursorPos(at.X + mouse.X, at.Y + mouse.Y);
        }
        foreach ((uint down, PointerButton button) in ((uint, PointerButton)[])[(0x2, PointerButton.Left), (0x8, PointerButton.Right), (0x20, PointerButton.Middle), (0x80, mouse.Data == 1 ? PointerButton.Back : PointerButton.Forward)])
        {
            if ((does & down) != 0)
            {
                Heard.OnScreen(new PointerPressed(KeysNow.At, button, IsDown: true));
            }
            if ((does & (down << 1)) != 0)
            {
                Heard.OnScreen(new PointerPressed(KeysNow.At, button, IsDown: false));
            }
        }
        if ((does & (Turns | TurnsAcross)) != 0)
        {
            Heard.OnScreen(new WheelTurned(KeysNow.At, mouse.Data, (does & TurnsAcross) != 0));
        }
    }

    private static void Press(int key, char scan, uint does)
    {
        const uint Up = 0x2, Unicode = 0x4;
        const int Character = 0xE7;
        if (Desk.Foreground == 0)
        {
            Failures.Tell("the keys a program sends itself (SendKeys, SendInput) reach its own windows alone: what it types while another program's is in front is let go");
        }
        HeldKeys held = KeysNow.Held;
        string text = (does & Unicode) != 0 ? scan.ToString() : held.HasFlag(HeldKeys.Control | HeldKeys.Alt) ? string.Empty : TextOf(key, held.HasFlag(HeldKeys.Shift));
        Heard.Key(Desk.Foreground, (does & Unicode) != 0 ? Character : key, held, (does & Up) == 0, text);
    }

    /// <summary>What a key types on a US keyboard, the layout every program is told it has (GetKeyboardLayout).</summary>
    internal static string TextOf(int key, bool shift)
    {
        const int FirstPad = 0x60, LastPad = 0x69, FirstSign = 0xBA;
        const string PadSigns = "*+,-./", Digits = ")!@#$%^&*(", Signs = ";=,-./`", ShiftedSigns = ":+<_>?~", Brackets = "[\\]'", ShiftedBrackets = "{|}\"";
        int sign = key - FirstSign, bracket = key - VirtualKey.OpenBracket;
        return key switch
        {
            >= 'A' and <= 'Z' => (shift ? (char)key : char.ToLowerInvariant((char)key)).ToString(),
            >= '0' and <= '9' => (shift ? Digits[key - '0'] : (char)key).ToString(),
            >= FirstPad and <= LastPad => ((char)('0' + key - FirstPad)).ToString(),
            >= VirtualKey.Multiply and <= VirtualKey.Divide => PadSigns[key - VirtualKey.Multiply].ToString(),
            VirtualKey.Space => " ",
            _ when sign >= 0 && sign < Signs.Length => (shift ? ShiftedSigns : Signs)[sign].ToString(),
            _ when bracket >= 0 && bracket < Brackets.Length => (shift ? ShiftedBrackets : Brackets)[bracket].ToString(),
            _ => string.Empty,
        };
    }
}
