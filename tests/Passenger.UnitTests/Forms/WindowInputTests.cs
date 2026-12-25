using System.Runtime.InteropServices;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>The windows of a Windows Forms program where a system shows them (src/Passenger.Win32's WindowSystem): what a person does
/// reaches the window Windows would give it to, as the messages and in the order Windows gives them, and the system shows what the
/// program made. The system is played here; no window is shown.</summary>
public sealed unsafe class WindowInputTests
{
    private const uint Popup = 0x80000000, Child = 0x40000000, Visible = 0x10000000, Overlapped = 0x00CF0000, DoubleClicks = 0x8;
    private const int Show = 5;

    private static readonly Dictionary<uint, string> Names = new()
    {
        [Wm.Activate] = "activate", [Wm.SetFocus] = "focus", [Wm.KillFocus] = "no focus", [Wm.Close] = "close", [Wm.MouseActivate] = "activates", [Wm.ParentNotify] = "parent told", [Wm.CaptureChanged] = "capture lost",
        [Wm.MouseMove] = "move", [Wm.LeftButtonDown] = "down", [Wm.LeftButtonUp] = "up", [Wm.LeftButtonDoubleClick] = "double", [Wm.RightButtonUp] = "right up", [Wm.ContextMenu] = "menu", [Wm.MouseWheel] = "wheel",
        [Wm.MouseLeave] = "leave", [Wm.KeyDown] = "key", [Wm.KeyUp] = "key up", [Wm.Char] = "char", [Wm.SystemKeyDown] = "alt key", [Wm.SystemChar] = "alt char", [Wm.User] = "posted", [Wm.Paint] = "paint",
        [Wm.SystemCommand] = "command", [Wm.Size] = "size",
    };

    /// <summary>What the windows of the running test were told, and the names they go by.</summary>
    private static readonly List<string> Log = [];
    private static readonly Dictionary<nint, string> Known = [];
    private static bool eats;

    private PlayedSystem system = new();
    private readonly string made = "Asked" + Guid.NewGuid().ToString("N");

    [Fact]
    public void What_a_person_does_reaches_the_window_windows_gives_it_to() => Cases.All(
        ("A press goes to the child under it once its window is in front", () => Alone(A_press_goes_to_the_child_under_it_once_its_window_is_in_front)),
        ("Only a second press near the first is a double click", () => Alone(Only_a_second_press_near_the_first_is_a_double_click)),
        ("The mouse a window holds goes to it wherever it is and the one it left is told once the next has heard of it", () => Alone(The_mouse_a_window_holds_goes_to_it_wherever_it_is_and_the_one_it_left_is_told_once_the_next_has_heard_of_it)),
        ("A window that lets go of the mouse is told where it was before what the person did since", () => Alone(A_window_that_lets_go_of_the_mouse_is_told_where_it_was_before_what_the_person_did_since)),
        ("A wheel and a right click nothing takes are passed to the window round it", () => Alone(A_wheel_and_a_right_click_nothing_takes_are_passed_to_the_window_round_it)),
        ("A key goes to the window with the keys and what it types comes right behind it", () => Alone(A_key_goes_to_the_window_with_the_keys_and_what_it_types_comes_right_behind_it)),
        ("A key is down to a program from its own message on and to one that asks of this moment at once", () => Alone(A_key_is_down_to_a_program_from_its_own_message_on_and_to_one_that_asks_of_this_moment_at_once)),
        ("What is posted comes before what a person did and that before painting", () => Alone(What_is_posted_comes_before_what_a_person_did_and_that_before_painting)),
        ("A window a modal one stands over takes nothing and a press on it brings that forward", () => Alone(A_window_a_modal_one_stands_over_takes_nothing_and_a_press_on_it_brings_that_forward)),
        ("Each thread has its own window with the keys and the last of them all is in front", () => Alone(Each_thread_has_its_own_window_with_the_keys_and_the_last_of_them_all_is_in_front)),
        ("The system shows what the program made and a place it gives is not asked back of it", () => Alone(The_system_shows_what_the_program_made_and_a_place_it_gives_is_not_asked_back_of_it)),
        ("A window made large fills what its screen leaves free and goes back to where it stood", () => Alone(A_window_made_large_fills_what_its_screen_leaves_free_and_goes_back_to_where_it_stood)));

    /// <summary>Runs a case with windows and a system of its own.</summary>
    private void Alone(Action check)
    {
        WindowSystem.It = system = new PlayedSystem();
        fixed (char* name = made)
        {
            ClassDescribed described = new() { Style = DoubleClicks, Procedure = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Procedure, ClassName = name };
            WindowCalls.RegisterClassW(&described);
        }
        try
        {
            check();
        }
        finally
        {
            eats = false;
            Array.ForEach([.. Known.Keys], window => WindowCalls.DestroyWindow(window));
            Known.Clear();
            Log.Clear();
            WindowSystem.It = null;
        }
    }

    /// <summary>The system as the program sees it: what it was asked to show, last of each window.</summary>
    private sealed class PlayedSystem : WindowSystem
    {
        public Dictionary<nint, ShownWindow> Windows { get; } = [];
        public List<string> Asked { get; } = [];

        public override IReadOnlyList<ShownScreen> Screens { get; } = [new(new Rect(0, 0, 1600, 1000), new Rect(0, 30, 1600, 1000), 2), new(new Rect(1600, 0, 2600, 800), new Rect(1600, 0, 2600, 800), 1)];

        public override void Ask(FilesAsked asked, Action<FilesChosen> answered) => answered(new FilesChosen([], null));

        public override void Put(ShownWindow window)
        {
            Windows[window.Handle] = window;
            Asked.Add("put");
        }

        public override void Front(nint window) => Asked.Add("front");

        public override void Icon(nint window, SKBitmap? icon)
        {
        }

        public override void Draw(nint window, SKBitmap pixels, SKRectI part, float scale) => Asked.Add($"draw {part.Width}x{part.Height} at {scale}");

        public override void Cursor(int? cursor)
        {
        }

        public override void End(nint window) => Asked.Add("end");
    }

    [UnmanagedCallersOnly]
    private static nint Procedure(nint window, uint message, nint w, nint l)
    {
        const int ActivateAndEat = 2;
        if (Known.TryGetValue(window, out string? name) && Names.TryGetValue(message, out string? said))
        {
            string told = message switch
            {
                Wm.MouseMove or Wm.LeftButtonDown or Wm.LeftButtonUp or Wm.LeftButtonDoubleClick => $" {(short)l},{(short)(l >> 16)} {w:X}", Wm.Char or Wm.SystemChar or Wm.KeyDown or Wm.KeyUp or Wm.SystemKeyDown => $" {w:X}",
                Wm.Activate => $" {w}", Wm.MouseWheel => $" {(short)(w >> 16)}", Wm.Size => $" {w}", Wm.SystemCommand => $" {w:X}", _ => string.Empty,
            };
            Log.Add($"{name} {said}{told}");
        }
        return message == Wm.MouseActivate && eats ? ActivateAndEat : MessageCalls.DefWindowProcW(window, message, w, l);
    }

    private nint Make(string name, uint style, int x, int y, int width, int height, nint parent = 0)
    {
        fixed (char* type = made, text = name)
        {
            nint window = WindowCalls.CreateWindowExW(0, type, text, style, x, y, width, height, parent, 0, 0, 0);
            Known[window] = name;
            return window;
        }
    }

    /// <summary>A window of 400 by 300 units inside its frame at 100, 100 on the screen, shown, with two children side by side.</summary>
    private (nint Top, nint One, nint Two) Shown()
    {
        Rect whole = new(100, 100, 500, 400);
        WindowCalls.AdjustWindowRectEx(&whole, Overlapped, 0, 0);
        nint top = Make("top", Overlapped, whole.Left, whole.Top, whole.Width, whole.Height);
        nint one = Make("one", Child | Visible, 10, 10, 100, 50, top);
        nint two = Make("two", Child | Visible, 120, 10, 100, 50, top);
        WindowCalls.ShowWindow(top, Show);
        Told();
        return (top, one, two);
    }

    /// <summary>Takes every message there is as a program's loop does; what the windows were told meanwhile.</summary>
    private static string Told()
    {
        Message message;
        while (MessageCalls.PeekMessageW(&message, 0, 0, 0, 1) != 0)
        {
            MessageCalls.TranslateMessage(&message);
            MessageCalls.DispatchMessageW(&message);
        }
        string told = string.Join(" | ", Log);
        Log.Clear();
        return told;
    }

    private static void Press(nint top, int x, int y, bool down, PointerButton button = PointerButton.Left) => Heard.Pressed(top, new Point(x, y), HeldKeys.None, button, down);

    private void A_press_goes_to_the_child_under_it_once_its_window_is_in_front()
    {
        (nint top, _, _) = Shown();
        Heard.Activated(top, false);
        Assert.Equal("top activate 0 | top no focus", Told());
        Press(top, 15, 20, down: true);
        Press(top, 15, 20, down: false);
        Assert.Equal("top parent told | one activates | top activates | top activate 2 | top focus | one down 5,10 1 | one up 5,10 0", Told());
        Press(top, 55, 20, down: true);
        // In front already, it is asked all the same.
        Assert.Equal("top parent told | one activates | top activates | one down 45,10 1", Told());
        Heard.Activated(top, false);
        Told();
        eats = true;
        Press(top, 15, 20, down: true);
        Assert.Equal("top parent told | one activates", Told().Split(" | top activate 2")[0]);
    }

    private void Only_a_second_press_near_the_first_is_a_double_click()
    {
        (nint top, _, _) = Shown();
        foreach (int x in new[] { 15, 16, 16, 40 })
        {
            Press(top, x, 20, down: true);
            Press(top, x, 20, down: false);
        }
        string[] presses = [.. Told().Split(" | ").Where(each => each.StartsWith("one d", StringComparison.Ordinal))];
        Assert.Equal(["one down 5,10 1", "one double 6,10 1", "one down 6,10 1", "one down 30,10 1"], presses);
    }

    private void The_mouse_a_window_holds_goes_to_it_wherever_it_is_and_the_one_it_left_is_told_once_the_next_has_heard_of_it()
    {
        (nint top, nint one, _) = Shown();
        Heard.Moved(top, new Point(15, 20), HeldKeys.None);
        Told();
        InputCalls.Tracking leaves = new() { Asked = 2, Window = one };
        InputCalls.TrackMouseEvent(&leaves);
        Heard.Moved(top, new Point(125, 20), HeldKeys.None);
        Assert.Equal("two move 5,10 0 | one leave", Told());
        InputCalls.SetCapture(one);
        InputCalls.TrackMouseEvent(&leaves);
        Heard.Moved(top, new Point(-50, 900), HeldKeys.Shift);
        Heard.Left(top);
        Assert.Equal("one move -60,890 4", Told());
        InputCalls.ReleaseCapture();
        Assert.Equal("one capture lost | one leave", Told());
        Heard.Moved(top, new Point(1, 1), HeldKeys.None);
        Heard.Moved(top, new Point(2, 2), HeldKeys.None);
        Heard.Moved(top, new Point(3, 3), HeldKeys.None);
        Assert.Equal("top move 3,3 0", Told());
    }

    /// <summary>What a quick hand did before a button lets go of the mouse waits behind it: the window is told of the place the thread heard
    /// of last, before all of that. Told of it after, it would light up again with the mouse gone, or swallow the move to the next.</summary>
    private void A_window_that_lets_go_of_the_mouse_is_told_where_it_was_before_what_the_person_did_since()
    {
        (nint top, nint one, _) = Shown();
        InputCalls.Tracking leaves = new() { Asked = 2, Window = one };
        foreach ((string name, Action since, string told) in new (string, Action, string)[]
        {
            ("nothing", () => { }, "one move 5,10 0"),
            ("a press", () => Press(top, 15, 20, down: true), "one move 5,10 0 | top parent told | one activates | one down 5,10 1"),
            ("a move", () => Heard.Moved(top, new Point(125, 20), HeldKeys.None), "two move 5,10 0 | one leave"),
            ("a move and a press", () =>
            {
                Heard.Moved(top, new Point(125, 20), HeldKeys.None);
                Press(top, 125, 20, down: true);
            }, "two move 5,10 0 | one leave | top parent told | two activates | two down 5,10 1"),
        })
        {
            Heard.Moved(top, new Point(15, 20), HeldKeys.None);
            Told();
            InputCalls.TrackMouseEvent(&leaves);
            InputCalls.SetCapture(one);
            since();
            InputCalls.ReleaseCapture();
            string heard = Told().Replace("top activates | ", string.Empty, StringComparison.Ordinal);
            Assert.True(heard == $"one capture lost | {told}", $"{name} since: {heard}");
            Press(top, 125, 20, down: false);
            Heard.Moved(top, new Point(15, 20), HeldKeys.None);
            Told();
        }
    }

    private void A_wheel_and_a_right_click_nothing_takes_are_passed_to_the_window_round_it()
    {
        (nint top, _, _) = Shown();
        Heard.Turned(top, new Point(15, 20), HeldKeys.None, -120, across: false);
        Assert.Equal("one wheel -120 | top wheel -120", Told());
        Press(top, 15, 20, down: false, PointerButton.Right);
        Assert.Equal("one right up | one menu | top menu", Told());
    }

    private void A_key_goes_to_the_window_with_the_keys_and_what_it_types_comes_right_behind_it()
    {
        (nint top, nint one, _) = Shown();
        InputCalls.SetFocus(one);
        Told();
        Heard.Key(top, 'A', HeldKeys.None, true, "a");
        Heard.Key(top, 'A', HeldKeys.None, false, string.Empty);
        Heard.Key(top, 'C', HeldKeys.Control, true, "c");
        Heard.Key(top, 'X', HeldKeys.Alt, true, "x");
        Heard.Key(top, 0x14, HeldKeys.None, true, string.Empty);
        Assert.Equal("one key 41 | one char 61 | one key up 41 | one key 43 | one char 3 | one alt key 58 | one alt char 78 | one command F100 | one key 14", Told());
    }

    private void A_key_is_down_to_a_program_from_its_own_message_on_and_to_one_that_asks_of_this_moment_at_once()
    {
        const int Shift = 0x10, LeftShift = 0xA0;
        (nint top, _, _) = Shown();
        Heard.Key(top, 'A', HeldKeys.None, true, "a");
        Heard.Key(top, LeftShift, HeldKeys.Shift, true, string.Empty);
        Message message;
        MessageCalls.GetMessageW(&message, 0, Wm.KeyDown, Wm.LastKey);
        Assert.True(InputCalls.GetKeyState(Shift) >= 0, "Shift reads as down at the message of the key pressed before it");
        Assert.True(InputCalls.GetAsyncKeyState(Shift) < 0, "Shift reads as up while it is held");
        MessageCalls.GetMessageW(&message, 0, Wm.KeyDown, Wm.LastKey);
        Assert.True(message.W == Shift && InputCalls.GetKeyState(Shift) < 0 && InputCalls.GetKeyState(LeftShift) < 0, "Shift reads as up at its own message");
    }

    private void What_is_posted_comes_before_what_a_person_did_and_that_before_painting()
    {
        (nint top, nint one, _) = Shown();
        PaintCalls.InvalidateRect(one, null, 0);
        Heard.Moved(top, new Point(15, 20), HeldKeys.None);
        MessageCalls.PostMessageW(one, Wm.User, 0, 0);
        Assert.Equal("one posted | one move 5,10 0 | one paint", Told());
        Message message;
        Heard.Moved(top, new Point(16, 20), HeldKeys.None);
        Assert.True(MessageCalls.PeekMessageW(&message, 0, Wm.KeyDown, Wm.LastKey, 1) == 0, "a move of the mouse is given to one who asks for keys alone");
        Assert.True(MessageCalls.PeekMessageW(&message, 0, 0, 0, 0) != 0 && message.Number == Wm.MouseMove, "a move of the mouse is lost to one who asked for keys alone");
        Assert.Equal("one move 6,10 0", Told());
    }

    private void A_window_a_modal_one_stands_over_takes_nothing_and_a_press_on_it_brings_that_forward()
    {
        (nint top, _, _) = Shown();
        nint dialog = Make("dialog", Popup | Visible, 200, 200, 100, 80, top);
        WindowCalls.EnableWindow(top, 0);
        Assert.True(system.Windows[top] is { IsEnabled: false } && system.Windows[dialog] is { Owner: { } owner, Frame: ShownFrame.None } && owner == top, "the system doesn't show the dialog as one its owner waits for");
        Told();
        Press(top, 15, 20, down: true);
        Heard.CloseAsked(top);
        Assert.Equal("top activate 0 | dialog activate 1 | dialog focus", Told());
        // The system's word of what it had in front before the dialog came up, which arrives only now.
        Heard.Activated(top, true);
        Heard.Activated(top, false);
        Told();
        Assert.True(WindowCalls.GetActiveWindow() == dialog && InputCalls.GetFocus() == dialog, "the window a dialog stands over takes the front and the keys from it");
        WindowCalls.EnableWindow(top, 1);
        WindowCalls.DestroyWindow(dialog);
        Known.Remove(dialog);
        Told();
        Assert.True(WindowCalls.GetActiveWindow() == top, "a closed dialog leaves the front to no one, not to its owner");
    }

    private void Each_thread_has_its_own_window_with_the_keys_and_the_last_of_them_all_is_in_front()
    {
        (nint top, nint one, _) = Shown();
        InputCalls.SetFocus(one);
        Told();
        nint other = 0, itsFocus = 0, taken = -1;
        Thread second = new(() =>
        {
            other = Make("other", Overlapped, 0, 0, 200, 100);
            WindowCalls.ShowWindow(other, Show);
            itsFocus = InputCalls.GetFocus();
            taken = InputCalls.SetFocus(one);
        });
        second.Start();
        second.Join();
        Assert.True(itsFocus == other && taken == 0, "a thread's window has the keys of another's");
        Assert.Equal(other, WindowCalls.GetForegroundWindow());
        Assert.Equal("other focus", Told().Split(" | ").Single(each => each == "other focus"));
        Assert.True(InputCalls.GetFocus() == 0 && WindowCalls.GetActiveWindow() == 0, "a thread's window keeps the keys once another thread's is in front");
        Known.Remove(other);
    }

    private void The_system_shows_what_the_program_made_and_a_place_it_gives_is_not_asked_back_of_it()
    {
        (nint top, _, _) = Shown();
        ShownWindow shown = system.Windows[top];
        Assert.True(shown is { IsShown: true, Title: "top", Frame: ShownFrame.Sizable, CanClose: true, CanMaximize: true, IsListed: true, Place: { Left: 100, Top: 100, Width: 400, Height: 300 } }, $"the system is told {shown}");
        Assert.Contains("draw 800x600 at 2", system.Asked);
        system.Asked.Clear();
        Heard.Placed(top, new Rect(300, 200, 800, 700));
        Told();
        Rect client, whole;
        WindowCalls.GetClientRect(top, &client);
        WindowCalls.GetWindowRect(top, &whole);
        Assert.True((client.Width, client.Height, system.Asked.Contains("put"), system.Asked.Contains("draw 1000x1000 at 2")) == (500, 500, false, true) && whole.Left < 300, $"sized by the system it is {client.Width}x{client.Height}: {string.Join(", ", system.Asked)}");
        Heard.Placed(top, new Rect(300, 200, 301, 201));
        Told();
        Assert.True(system.Windows[top].Place.Width > 1, "a window sized under its least by the system is left so");
        Heard.Scaled(top, 1);
        system.Asked.Clear();
        Told();
        Assert.Contains(system.Asked, asked => asked.EndsWith(" at 1", StringComparison.Ordinal));
        Heard.CloseAsked(top);
        Assert.Equal("top command F060 | top close", string.Join(" | ", Told().Split(" | ").Take(2)));
        Assert.Contains("end", system.Asked);
    }

    private void A_window_made_large_fills_what_its_screen_leaves_free_and_goes_back_to_where_it_stood()
    {
        const int Maximize = 3, Minimize = 6, Restore = 9, LeftToSystem = int.MinValue;
        Rect one, other;
        WindowCalls.GetWindowRect(Make("placed", Overlapped, LeftToSystem, 0, 200, 100), &one);
        WindowCalls.GetWindowRect(Make("placed next", Overlapped, LeftToSystem, 0, 200, 100), &other);
        Assert.True(one.Left > 0 && other.Left > one.Left, "windows that leave their place to the system stand on one another, or at the screen's edge");
        (nint top, _, _) = Shown();
        Rect before, client;
        WindowCalls.GetWindowRect(top, &before);
        WindowCalls.ShowWindow(top, Maximize);
        WindowCalls.GetClientRect(top, &client);
        Assert.True(system.Windows[top].State == ShownState.Maximized && client.Width == 1600 && WindowCalls.IsZoomed(top) != 0, $"made large it is {client.Width} wide on a screen of 1600");
        Told();
        Heard.Stands(top, ShownState.Minimized);
        Assert.Equal("top size 1", Told().Split(" | ")[0]);
        Assert.True(WindowCalls.IsIconic(top) != 0, "a window the system made small is not small to the program");
        WindowCalls.ShowWindow(top, Restore);
        Rect after;
        WindowCalls.GetWindowRect(top, &after);
        Assert.True((after.Left, after.Top, after.Width, after.Height) == (before.Left, before.Top, before.Width, before.Height), "a window made itself again stands elsewhere than it did");
        WindowCalls.ShowWindow(top, Minimize);
        Assert.Equal(ShownState.Minimized, system.Windows[top].State);
        Point far = new(1700, 100);
        MonitorDescribed screen = new() { Size = 40 };
        Assert.True(SystemCalls.GetMonitorInfoW(SystemCalls.MonitorFromPoint(far, 0), &screen) != 0 && screen.Whole.Left == 1600, "a point of the second screen is on the first");
    }
}
