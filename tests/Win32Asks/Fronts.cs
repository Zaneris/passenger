using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Which window has the front and which the keys, as calls and windows shown, hidden, disabled and ended move them, within
/// one thread and between two: asked of each thread by itself, as which program Windows has in front is not this one's to say.</summary>
internal static class Fronts
{
    private const uint Popup = 0x80000000, Child = 0x40000000, Visible = 0x10000000, Overlapped = 0x00CF0000;
    private const int Hidden = 0, ShownAsItself = 1, Shown = 5, ShownBehind = 8, Restored = 9;

    private static string Have() => $"active {Windows.Say(GetActiveWindow())} focus {Windows.Say(GetFocus())}";

    private static void Each(string asked, Action does)
    {
        Windows.Taken();
        does();
        string[] told = [.. Windows.Taken().Split(' ').Where(each => each.Contains("ACTIVATE(", StringComparison.Ordinal) || each.Contains("FOCUS(", StringComparison.Ordinal))];
        Program.Tell(asked, $"{Have()}: {string.Join(' ', told)}");
    }

    public static void Ask()
    {
        Windows.Register();
        nint first = Windows.Make("first", Overlapped, 0, 100, 100, 300, 200, 0);
        nint one = Windows.Make("one", Child | Visible, 0, 10, 10, 50, 20, first);
        nint two = Windows.Make("two", Child | Visible, 0, 70, 10, 50, 20, first);
        nint second = Windows.Make("second", Overlapped, 0, 200, 200, 300, 200, 0);
        nint popup = Windows.Make("popup", Popup, 0, 220, 220, 60, 60, second);
        Each("show behind", () => ShowWindow(first, ShownBehind));
        Each("show", () => ShowWindow(first, Shown));
        Each("focus one", () => SetFocus(one));
        Each("focus two", () => SetFocus(two));
        Each("focus two again", () => SetFocus(two));
        Each("show another", () => ShowWindow(second, Shown));
        Each("activate the first", () => SetActiveWindow(first));
        Each("focus none", () => SetFocus(0));
        Each("focus a child of the first", () => SetFocus(one));
        Each("to the top, not activated", () => SetWindowPos(second, 0, 0, 0, 0, 0, 0x13));
        Each("to the top", () => SetWindowPos(second, 0, 0, 0, 0, 0, 0x3));
        Each("show its popup", () => ShowWindow(popup, Shown));
        Each("hide the popup", () => ShowWindow(popup, Hidden));
        Each("show its popup again", () => ShowWindow(popup, Shown));
        Each("disable its owner", () => EnableWindow(second, 0));
        Each("end the popup of a disabled one", () => DestroyWindow(popup));
        Each("enable it again", () => EnableWindow(second, 1));
        Each("activate it", () => SetActiveWindow(second));
        Each("hide it", () => ShowWindow(second, Hidden));
        Each("focus one again", () => SetFocus(one));
        Each("disable the one with the keys", () => EnableWindow(one, 0));
        Each("focus one disabled", () => SetFocus(one));
        Each("enable that again", () => EnableWindow(one, 1));
        Each("focus it", () => SetFocus(one));
        Each("end the one with the keys", () => DestroyWindow(one));
        nint inner = Windows.Make("inner", Child | Visible, 0, 2, 2, 20, 10, two);
        Each("focus one within another", () => SetFocus(inner));
        Each("hide it with the keys", () => ShowWindow(inner, Hidden));
        Each("show it again", () => ShowWindow(inner, Shown));
        Each("focus it once more", () => SetFocus(inner));
        Each("hide the one round it", () => ShowWindow(two, Hidden));
        Each("show the one round it", () => ShowWindow(two, Shown));
        Each("focus it a last time", () => SetFocus(inner));
        Each("disable the one round it", () => EnableWindow(two, 0));
        EnableWindow(two, 1);
        Each("focus it after that", () => SetFocus(inner));
        Each("end it with the keys", () => DestroyWindow(inner));
        ShowWindow(second, ShownBehind);
        Each("show one shown behind as itself", () => ShowWindow(second, ShownAsItself));
        Each("restore one that is itself", () => ShowWindow(first, Restored));
        Apart(first, two);
        ShowWindow(second, Hidden);
        SetActiveWindow(first);
        SetFocus(two);
        Each("end the last", () => DestroyWindow(first));
        DestroyWindow(second);
        Windows.Unregister();
    }

    /// <summary>Another thread's window beside the first's: what each has, and what neither can give or take of the other's.</summary>
    private static void Apart(nint first, nint two)
    {
        SetFocus(two);
        Windows.Taken();
        Thread other = new(() =>
        {
            nint apart = Windows.Make("apart", Overlapped, 0, 300, 300, 200, 100, 0);
            Program.Tell("on another thread, before it shows", Have());
            ShowWindow(apart, Shown);
            Program.Tell("on another thread", Have());
            Program.Tell("another's focus", $"{Windows.Say(SetFocus(two))} {Have()}");
            Program.Tell("another's front", $"{Windows.Say(SetActiveWindow(first))} {Have()}");
            Program.Tell("another's mouse", $"{Windows.Say(SetCapture(two))} {Windows.Say(GetCapture())}");
            DestroyWindow(apart);
        });
        other.Start();
        // A window waits for its thread to answer what another's tells it.
        while (!other.Join(5))
        {
            Windows.Pump();
        }
        Windows.Taken();
    }
}
