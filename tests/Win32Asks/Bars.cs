using System.Globalization;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a window is told as its scroll bars are pressed, held and dragged, and as a bar that is a window of its own is, by the system's own
/// mouse (SendInput): each code (SB_) with its place. Where one is told again while the button is held, only that it is, as how often is the
/// clock's.</summary>
internal static unsafe class Bars
{
    private const uint Overlapped = 0x00CF0000, Child = 0x40000000, Visible = 0x10000000, Across = 0x00100000, Down = 0x00200000, HorizontalScroll = 0x114, VerticalScroll = 0x115;
    private const int LeftDown = 0x2, LeftUp = 0x4, Bar = 17, Wide = 200, High = 217;

    private static readonly List<string> Log = [];
    private static bool follows;

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nint Proc(nint window, uint message, nint w, nint l)
    {
        if (message is HorizontalScroll or VerticalScroll)
        {
            string told = $"{(message == VerticalScroll ? "down" : "across")}{(l != 0 ? " own" : "")}({w & 0xFFFF},{(w >> 16) & 0xFFFF})";
            if (Log.Count == 0 || Log[^1] != told)
            {
                Log.Add(told);
            }
            if (follows && (w & 0xFFFF) is 4 or 5)
            {
                SCROLLINFO placed = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 4, Pos = (int)((w >> 16) & 0xFFFF) };
                SetScrollInfo(l != 0 ? l : window, l != 0 ? 2 : message == VerticalScroll ? 1 : 0, &placed, 1);
            }
        }
        return DefWindowProcW(window, message, w, l);
    }

    private static void Each(string asked, Action does)
    {
        Clicks.Pump();
        Log.Clear();
        Clicks.Hand(does);
        Program.Tell(asked, string.Join(' ', Log));
    }

    private static void Set(nint window, int bar, int position)
    {
        SCROLLINFO given = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 7, Min = 0, Max = 99, Page = 10, Pos = position };
        SetScrollInfo(window, bar, &given, 1);
    }

    private static int Position(nint window, int bar)
    {
        SCROLLINFO asked = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 4 };
        GetScrollInfo(window, bar, &asked);
        return asked.Pos;
    }

    private static void Hold(int milliseconds)
    {
        Clicks.Mouse(LeftDown);
        for (int i = 0; i < milliseconds / 10; i++)
        {
            Clicks.Pump(1);
        }
        Clicks.Mouse(LeftUp);
    }

    public static void Ask()
    {
        fixed (char* name = "Scrolled")
        {
            WNDCLASSW described = new() { Proc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Proc, Name = name, Background = 16 };
            RegisterClassW(&described);
        }
        nint top = CreateWindowExW(0x8, "Scrolled", "top", Overlapped | Visible, 200, 200, 420, 360, 0, 0, 0, 0);
        nint window = CreateWindowExW(0, "Scrolled", "scrolled", Child | Visible | Across | Down, 10, 10, Wide + Bar, High, top, 0, 0, 0);
        nint own = CreateWindowExW(0, "SCROLLBAR", null, Child | Visible | 1, 300, 10, Bar, Wide, top, 7, 0, 0);
        Set(window, 0, 0);
        Set(window, 1, 0);
        Set(own, 2, 0);
        Clicks.At(top, 250, 250);
        Clicks.Press();
        (int right, int tall) = (Wide + (Bar / 2), High - Bar);
        void Thumb(int to, int aside = 0) => Clicks.Step(() => Clicks.At(window, right + aside, to), () => Log.Count);
        Each("press the arrow down", () => { Clicks.At(window, right, tall - 5); Clicks.Press(); });
        Each("where it stands", () => Log.Add(Position(window, 1).ToString(CultureInfo.InvariantCulture)));
        Each("hold the arrow down", () => Hold(900));
        Each("press the arrow up", () => { Clicks.At(window, right, 5); Clicks.Press(); });
        Each("press below the thumb", () => { Clicks.At(window, right, 120); Clicks.Press(); });
        Set(window, 1, 60);
        Each("press above the thumb", () => { Clicks.At(window, right, 40); Clicks.Press(); });
        Set(window, 1, 0);
        foreach (bool moves in new[] { false, true })
        {
            follows = moves;
            string how = moves ? ", which moves with it" : "";
            Set(window, 1, 0);
            Each($"drag the thumb{how}", () => { Clicks.At(window, right, Bar + 5); Clicks.Mouse(LeftDown); Clicks.Pump(1); Thumb(Bar + 25); Thumb(Bar + 55); Clicks.Mouse(LeftUp); });
            Each($"where that left it{how}", () => Log.Add(Position(window, 1).ToString(CultureInfo.InvariantCulture)));
            Set(window, 1, 0);
            Each($"drag it past the end{how}", () => { Clicks.At(window, right, Bar + 5); Clicks.Mouse(LeftDown); Clicks.Pump(1); Thumb(tall + 60); Clicks.Mouse(LeftUp); });
            Set(window, 1, 0);
            Each($"drag it and far aside{how}", () => { Clicks.At(window, right, Bar + 5); Clicks.Mouse(LeftDown); Clicks.Pump(1); Thumb(Bar + 55); Thumb(Bar + 55, 400); Clicks.Mouse(LeftUp); });
        }
        follows = true;
        foreach ((string way, int step) in new[] { ("aside", 10), ("aside the other way", -10), ("past its end", 4), ("before its start", -4) })
        {
            bool along = way.Contains("its", StringComparison.Ordinal);
            int last = 0;
            for (int i = 1; i <= 24; i++)
            {
                Set(window, 1, 50);
                Log.Clear();
                Clicks.Hand(() =>
                {
                    Clicks.At(window, right, 100);
                    Clicks.Mouse(LeftDown);
                    Clicks.Pump(1);
                    Clicks.At(window, along ? right : right + (step * i), !along ? 130 : (step > 0 ? tall : 0) + (step * i));
                    Clicks.Pump(1);
                    Clicks.Mouse(LeftUp);
                });
                if (Log.Exists(each => each.StartsWith("down(4,50)", StringComparison.Ordinal)))
                {
                    break;
                }
                last = step * i;
            }
            Program.Tell($"how far {way} a thumb is still dragged", last);
        }
        Set(window, 0, 0);
        Each("press the arrow to the right", () => { Clicks.At(window, Wide - 5, tall + (Bar / 2)); Clicks.Press(); });
        Each("press right of the thumb", () => { Clicks.At(window, 120, tall + (Bar / 2)); Clicks.Press(); });
        Each("press the corner", () => { Clicks.At(window, right, tall + (Bar / 2)); Clicks.Press(); });
        Each("press the arrow down of one of its own", () => { Clicks.At(own, Bar / 2, Wide - 5); Clicks.Press(); });
        Each("press below the thumb of one of its own", () => { Clicks.At(own, Bar / 2, 120); Clicks.Press(); });
        Each("drag the thumb of one of its own", () => { Clicks.At(own, Bar / 2, Bar + 5); Clicks.Mouse(LeftDown); Clicks.Pump(1); Clicks.At(own, Bar / 2, Bar + 55); Clicks.Pump(2); Clicks.Mouse(LeftUp); });
        Set(window, 1, 0);
        Each("press right on its thumb and let go", () => { Clicks.At(window, right, Bar + 5); Clicks.Press(); });
        SCROLLINFO short1 = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 0xF, Min = 0, Max = 5, Page = 10 };
        SetScrollInfo(window, 1, &short1, 1);
        Each("press the arrow of one that has nowhere to go", () => { Clicks.At(window, right, tall - 5); Clicks.Press(); });
        // SCROLLBARINFO: its size, its place, how long an arrow is, where the thumb begins and ends.
        const int Numbers = 15, Line = 5, ThumbAt = 6, ThumbEnds = 7, OfItself = -4, OfWindow = -5;
        int* told = stackalloc int[Numbers];
        foreach (int high in new[] { 20, 34, 38, 40, 41, 42, 43, 44, 45, 47, 50, 52, 60, 80, 200 })
        {
            nint measured = CreateWindowExW(0, "SCROLLBAR", null, Child | Visible | 1, 340, 10, Bar, high, top, 8, 0, 0);
            foreach (int page in new[] { 1, 10, 60 })
            {
                SCROLLINFO given = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 7, Min = 0, Max = 99, Page = (uint)page, Pos = 30 };
                SetScrollInfo(measured, 2, &given, 1);
                told[0] = Numbers * sizeof(int);
                Program.Tell($"parts of one {high} high, {page} shown of a hundred", GetScrollBarInfo(measured, OfItself, told) == 0 ? "none" : $"arrow {told[Line]} thumb {told[ThumbAt]}-{told[ThumbEnds]}");
            }
            DestroyWindow(measured);
            nint sided = CreateWindowExW(0, "Scrolled", "sided", Child | Visible | Down, 340, 10, Bar + 20, high, top, 0, 0, 0);
            foreach (int page in new[] { 1, 10, 60 })
            {
                SCROLLINFO given = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 7, Min = 0, Max = 99, Page = (uint)page, Pos = 30 };
                SetScrollInfo(sided, 1, &given, 1);
                Program.Tell($"parts of a window's {high} high, {page} shown of a hundred", GetScrollBarInfo(sided, OfWindow, told) == 0 ? "none" : $"arrow {told[Line]} thumb {told[ThumbAt]}-{told[ThumbEnds]}");
            }
            DestroyWindow(sided);
        }
        foreach (int high in new[] { 52, 45, 40, 34, 28, 20 })
        {
            nint brief = CreateWindowExW(0, "SCROLLBAR", null, Child | Visible | 1, 340, 10, Bar, high, top, 8, 0, 0);
            Set(brief, 2, 50);
            Each($"press the foot of one {high} high", () => { Clicks.At(brief, Bar / 2, high - 3); Clicks.Press(); });
            Each($"press the head of one {high} high", () => { Clicks.At(brief, Bar / 2, 3); Clicks.Press(); });
            Each($"press the middle of one {high} high", () => { Clicks.At(brief, Bar / 2, high / 2); Clicks.Press(); });
            DestroyWindow(brief);
        }
        Ranges(top);
        DestroyWindow(top);
    }

    /// <summary>Bars over the widest ranges there may be and at both ends of what 32 bits hold (one wider than int.MaxValue Windows doesn't count right itself): where the thumb is, what a press under it asks for, and where a drag to the middle and past the end comes to.</summary>
    private static void Ranges(nint top)
    {
        const int Numbers = 15, ThumbAt = 6, ThumbEnds = 7, OfItself = -4, High = 200;
        int* told = stackalloc int[Numbers];
        follows = false;
        foreach ((int least, int most) in new[] { (0, int.MaxValue), (0, int.MaxValue - 1), (int.MinValue, int.MinValue + 100), (int.MaxValue - 100, int.MaxValue) })
        {
            foreach ((uint page, int position) in new[] { (1u, 0), (10u, least), (10u, most) })
            {
                nint bar = CreateWindowExW(0, "SCROLLBAR", null, Child | Visible | 1, 340, 10, Bar, High, top, 8, 0, 0);
                SCROLLINFO given = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 7, Min = least, Max = most, Page = page, Pos = position };
                int placed = SetScrollInfo(bar, 2, &given, 1);
                told[0] = Numbers * sizeof(int);
                string thumb = GetScrollBarInfo(bar, OfItself, told) == 0 ? "none" : $"{told[ThumbAt]}-{told[ThumbEnds]}";
                SCROLLINFO held = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 7 };
                GetScrollInfo(bar, 2, &held);
                string range = $"from {least} to {most}, {page} shown at {position}";
                Program.Tell($"a bar {range}", $"placed {placed}, held {held.Min} to {held.Max} with {held.Page} at {held.Pos}, thumb {thumb}");
                Each($"a press by its foot {range}", () => { Clicks.At(bar, Bar / 2, High - Bar - 2); Clicks.Press(); });
                int grip = (told[ThumbAt] + told[ThumbEnds]) / 2;
                Each($"its thumb dragged to the middle {range}", () =>
                {
                    Clicks.At(bar, Bar / 2, grip);
                    Clicks.Mouse(LeftDown);
                    Clicks.Pump(1);
                    Clicks.At(bar, Bar / 2, High / 2);
                    Clicks.Pump(1);
                    Log.Add($"at {Dragged()}");
                    Clicks.At(bar, Bar / 2, High - 1);
                    Clicks.Pump(1);
                    Log.Add($"at {Dragged()}");
                    Clicks.Mouse(LeftUp);
                });
                DestroyWindow(bar);

                int Dragged()
                {
                    SCROLLINFO asked = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 0x10 };
                    GetScrollInfo(bar, 2, &asked);
                    return asked.Track;
                }
            }
        }
    }
}
