using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Which of a program's windows lies over which, the front one first, as they are shown, activated, pressed and owned by one another; and which one a point they share is on,
/// by which Windows Forms tells whether a button was let go of over itself.</summary>
internal static unsafe partial class Stacked
{
    private const uint Popup = 0x80000000, Overlapped = 0x00CF0000, Topmost = 0x8, Child = 0x40000000, Visible = 0x10000000;
    private const int Shown = 5, ShownBehind = 8, Large = 3, Restored = 9;
    private const nint InFront = 0, AtTheBack = 1, OverAll = -1, NotOverAll = -2;

    private static readonly List<nint> All = [];

    [LibraryImport("user32")] private static partial nint WindowFromPoint(POINT point);

    public static void Ask()
    {
        Windows.Register();
        nint first = Made("first", Overlapped, 0, 100, 100, 400, 300), second = Made("second", Overlapped, 0, 150, 150, 400, 300), third = Made("third", Overlapped, 0, 200, 200, 400, 300);
        nint owned = Made("owned", Overlapped, 0, 250, 250, 200, 150, first), within = Made("within", Popup, 0, 260, 260, 100, 80, owned);
        Each("the first shown", () => ShowWindow(first, Shown));
        Each("the second", () => ShowWindow(second, Shown));
        Each("the third", () => ShowWindow(third, Shown));
        Each("the first activated", () => SetActiveWindow(first));
        Each("its owned one shown", () => ShowWindow(owned, Shown));
        Each("that one's shown", () => ShowWindow(within, Shown));
        Each("the second activated", () => SetActiveWindow(second));
        Each("the first activated, which owns", () => SetActiveWindow(first));
        Each("the third activated", () => SetActiveWindow(third));
        Each("the innermost activated", () => SetActiveWindow(within));
        Each("the second activated again", () => SetActiveWindow(second));
        Each("the owned one activated", () => SetActiveWindow(owned));
        Each("a press on the first", () => Press(first, 5, 60));
        Each("a press on the third, over its edge", () => Press(third, 380, 250));
        Each("a press on the one in front", () => Press(third, 380, 250));
        Each("the second to the front, not activated", () => SetWindowPos(second, InFront, 0, 0, 0, 0, 0x13));
        Each("the first to the back", () => SetWindowPos(first, AtTheBack, 0, 0, 0, 0, 0x13));
        Each("the second over all", () => SetWindowPos(second, OverAll, 0, 0, 0, 0, 0x13));
        Each("the third activated below it", () => SetActiveWindow(third));
        Each("the first activated below it", () => SetActiveWindow(first));
        Each("the second no more over all", () => SetWindowPos(second, NotOverAll, 0, 0, 0, 0, 0x13));
        Each("the third activated once more", () => SetActiveWindow(third));
        Each("the second made large", () => ShowWindow(second, Large));
        Each("and itself again", () => ShowWindow(second, Restored));
        nint behind = Made("behind", Overlapped, 0, 120, 120, 400, 300);
        Each("one shown behind", () => ShowWindow(behind, ShownBehind));
        nint tip = Made("tip", Popup, Topmost, 300, 300, 50, 50);
        Each("one over all shown behind", () => ShowWindow(tip, ShownBehind));
        Each("the first activated below that", () => SetActiveWindow(first));
        nint one = Windows.Make("one", Child | Visible, 0, 10, 10, 200, 200, first);
        nint two = Windows.Make("two", Child | Visible, 0, 20, 20, 200, 200, first);
        All.AddRange([one, two]);
        Each("a press on a child", () => Press(two, 150, 150));
        Owners([("first", first), ("second", second), ("third", third), ("owned", owned), ("within", within), ("one", one)]);
        All.ForEach(each => _ = Of(each) ? DestroyWindow(each) : 0);
        Windows.Unregister();
    }

    /// <summary>A window given another owner after it was made, as Windows Forms does with each menu it opens: itself among them, and one that it owns, by which the owners would go round.</summary>
    private static void Owners((string Name, nint Window)[] all)
    {
        const int OwnerAt = -8;
        const uint Owner = 4;
        nint Of(string name) => all.Single(each => each.Name == name).Window;
        string Named(nint window) => window == 0 ? "none" : all.FirstOrDefault(each => each.Window == window).Name ?? "another";
        foreach ((string window, string owner) in new[] { ("second", "third"), ("second", "second"), ("first", "within"), ("first", "owned"), ("third", "second"), ("owned", "owned"), ("within", "third"), ("within", "one"), ("second", ""), ("within", "") })
        {
            Marshal.SetLastSystemError(0);
            nint before = SetWindowLongPtrW(Of(window), OwnerAt, owner.Length == 0 ? 0 : Of(owner));
            int error = Marshal.GetLastSystemError();
            Program.Tell($"{window} owned by {(owner.Length == 0 ? "none" : owner)}", $"{Named(before)} {error}; owner {Named(GetWindow(Of(window), Owner))}");
        }
    }

    [LibraryImport("user32")] private static partial int IsWindow(nint window);

    private static bool Of(nint window) => IsWindow(window) != 0;

    private static nint Made(string name, uint style, uint extended, int x, int y, int width, int height, nint owner = 0)
    {
        nint made = Windows.Make(name, style, extended, x, y, width, height, owner);
        All.Add(made);
        return made;
    }

    private static void Press(nint window, int x, int y)
    {
        Typing.MoveOver(window, x, y);
        Lists.Press();
        Typing.Pump(20);
    }

    /// <summary>The order among those of this program that are shown, by asking each for the one below it; and whose the point 310,310 is, which all of them but one share.</summary>
    private static void Each(string asked, Action does)
    {
        const uint First = 0, Next = 2;
        Program.At = asked;
        does();
        Windows.Pump();
        List<string> order = [];
        for (nint at = GetWindow(All[0], First); at != 0; at = GetWindow(at, Next))
        {
            if (All.Contains(at) && IsWindowVisible(at) != 0)
            {
                order.Add(Windows.Say(at));
            }
        }
        Program.Tell(asked, $"{string.Join(' ', order)}; at 310,310 {Windows.Say(WindowFromPoint(new POINT { X = 310, Y = 310 }))}, active {Windows.Say(GetActiveWindow())}");
        Windows.Taken();
    }
}
