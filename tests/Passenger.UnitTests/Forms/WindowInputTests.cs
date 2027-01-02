using System.Globalization;
using System.Runtime.InteropServices;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>The windows of a Windows Forms program where a system shows them (src/Passenger.Win32's WindowSystem): what a person does
/// reaches the window Windows would give it to, as the messages and in the order Windows gives them, and the system shows what the
/// program made. The system is played here; no window is shown.</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class WindowInputTests
{
    private const uint Popup = 0x80000000, Child = 0x40000000, Visible = 0x10000000, Overlapped = 0x00CF0000, DoubleClicks = 0x8;
    private const int Show = 5, LinkUsed = 0x70B;

    private static readonly Dictionary<uint, string> Names = new()
    {
        [Wm.Activate] = "activate", [Wm.SetFocus] = "focus", [Wm.KillFocus] = "no focus", [Wm.Close] = "close", [Wm.MouseActivate] = "activates", [Wm.ParentNotify] = "parent told", [Wm.CaptureChanged] = "capture lost",
        [Wm.MouseMove] = "move", [Wm.LeftButtonDown] = "down", [Wm.LeftButtonUp] = "up", [Wm.LeftButtonDoubleClick] = "double", [Wm.RightButtonUp] = "right up", [Wm.ContextMenu] = "menu", [Wm.MouseWheel] = "wheel",
        [Wm.MouseLeave] = "leave", [Wm.KeyDown] = "key", [Wm.KeyUp] = "key up", [Wm.Char] = "char", [Wm.SystemKeyDown] = "alt key", [Wm.SystemChar] = "alt char", [Wm.User] = "posted", [Wm.Paint] = "paint",
        [Wm.SystemCommand] = "command", [Wm.Size] = "size", [Wm.StartComposition] = "composes", [Wm.Composition] = "composed", [Wm.EndComposition] = "composes no more", [Wm.VerticalScroll] = "scrolls",
    };

    /// <summary>What the windows of the running test were told, and the names they go by.</summary>
    private static readonly List<string> Log = [];
    private static readonly Dictionary<nint, string> Known = [];
    private static bool eats;

    /// <summary>What a program does as a control of its window first tells it something (WM_NOTIFY) of this number.</summary>
    private static (int What, Action Does)? hears;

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
        ("Alt let go opens the menu only where no key went down since, in a text box too", () => Alone(Alt_let_go_opens_the_menu_only_where_no_key_went_down_since_in_a_text_box_too)),
        ("What a key types goes to the window a program turned the key to", () => Alone(What_a_key_types_goes_to_the_window_a_program_turned_the_key_to)),
        ("A key a program posts types as one that is pressed, and one that is pressed types once", () => Alone(A_key_a_program_posts_types_as_one_that_is_pressed_and_one_that_is_pressed_types_once)),
        ("A key is down to a program from its own message on and to one that asks of this moment at once", () => Alone(A_key_is_down_to_a_program_from_its_own_message_on_and_to_one_that_asks_of_this_moment_at_once)),
        ("What is posted comes before what a person did and that before painting", () => Alone(What_is_posted_comes_before_what_a_person_did_and_that_before_painting)),
        ("A window a modal one stands over takes nothing and a press on it brings that forward", () => Alone(A_window_a_modal_one_stands_over_takes_nothing_and_a_press_on_it_brings_that_forward)),
        ("Each thread has its own window with the keys and the last of them all is in front", () => Alone(Each_thread_has_its_own_window_with_the_keys_and_the_last_of_them_all_is_in_front)),
        ("What an input method composes comes as messages of its own before what it came to is typed", () => Alone(What_an_input_method_composes_comes_as_messages_of_its_own_before_what_it_came_to_is_typed)),
        ("Nothing is composed in a password or where a program took that away until it gives it back", () => Alone(Nothing_is_composed_in_a_password_or_where_a_program_took_that_away_until_it_gives_it_back)),
        ("The caret lies over what the system shows and never in what the program drew", () => Alone(The_caret_lies_over_what_the_system_shows_and_never_in_what_the_program_drew)),
        ("The caret goes on and off by its clock and wakes no thread where nobody sees it", () => Alone(The_caret_goes_on_and_off_by_its_clock_and_wakes_no_thread_where_nobody_sees_it)),
        ("What is open under a box takes the keys it asks for and a press beside it does nothing but close it", () => Alone(What_is_open_under_a_box_takes_the_keys_it_asks_for_and_a_press_beside_it_does_nothing_but_close_it)),
        ("A tip comes up quietly under the mouse that rests and lets it through", () => Alone(A_tip_comes_up_quietly_under_the_mouse_that_rests_and_lets_it_through)),
        ("What moves in a part of a window takes only the children there with it", () => Alone(What_moves_in_a_part_of_a_window_takes_only_the_children_there_with_it)),
        ("A scroll bar holds the mouse and tells its window what is asked of it", () => Alone(A_scroll_bar_holds_the_mouse_and_tells_its_window_what_is_asked_of_it)),
        ("The system shows what the program made and a place it gives is not asked back of it", () => Alone(The_system_shows_what_the_program_made_and_a_place_it_gives_is_not_asked_back_of_it)),
        ("A text whose changes are laid out by themselves stands as one laid out whole", () => Alone(A_text_whose_changes_are_laid_out_by_themselves_stands_as_one_laid_out_whole)),
        ("A rich text box has its scroll bar where its text needs one, however often that changes", () => Alone(A_rich_text_box_has_its_scroll_bar_where_its_text_needs_one_however_often_that_changes)),
        ("A Mac's Command takes back what was typed, once, and deletes a line in every text box", () => Alone(A_Macs_Command_takes_back_what_was_typed_once_and_deletes_a_line_in_every_text_box)),
        ("In a text past what 16 bits count each place is the character it is", () => Alone(In_a_text_past_what_16_bits_count_each_place_is_the_character_it_is)),
        ("A line added to a long text costs what one added to a short text does", () => Alone(A_line_added_to_a_long_text_costs_what_one_added_to_a_short_text_does)),
        ("A frame drawn over a list that loses items goes on and goes away", () => Alone(A_frame_drawn_over_a_list_that_loses_items_goes_on_and_goes_away)),
        ("What was dragged over another program and back drops nothing where nothing takes it", () => Alone(What_was_dragged_over_another_program_and_back_drops_nothing_where_nothing_takes_it)),
        ("A date's year, month and day are typed in the calendar they are shown in", () => Alone(A_dates_year_month_and_day_are_typed_in_the_calendar_they_are_shown_in)),
        ("A date past its culture's calendar is shown, and a calendar names the months it numbers", () => Alone(A_date_past_its_cultures_calendar_is_shown_and_a_calendar_names_the_months_it_numbers)),
        ("A scroll bar by itself is shown and hidden by ShowScrollBar", () => Alone(A_scroll_bar_by_itself_is_shown_and_hidden_by_ShowScrollBar)),
        ("What completes a word is what it has beyond the match", What_completes_a_word_is_what_it_has_beyond_the_match),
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
            (eats, hears) = (false, null);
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

        /// <summary>What was shown last, and where a person was last said to type.</summary>
        public SKBitmap? Picture { get; private set; }

        public Rect? TypesAt { get; private set; }

        public SKRectI Changed { get; private set; }

        public override void Draw(nint window, SKBitmap pixels, SKRectI part, SKRectI changed, float scale)
        {
            Changed = changed;
            Asked.Add($"draw {part.Width}x{part.Height} at {scale}");
            Picture?.Dispose();
            Picture = new SKBitmap(part.Width, part.Height);
            Assert.True(pixels.ExtractSubset(Picture, part), "the part shown is no part of the picture");
            Picture = Picture.Copy();
        }

        public override void Caret(nint window, Rect? place) => TypesAt = place;

        public override void Cursor(int? cursor)
        {
        }

        public DragWay? Way { get; set; }

        public override DragWay? Drags() => Way;

        public override void End(nint window) => Asked.Add("end");
    }

    [UnmanagedCallersOnly]
    private static nint Procedure(nint window, uint message, nint w, nint l)
    {
        const int ActivateAndEat = 2;
        if (message == Wm.Notify && ((Notice*)l)->What == LinkUsed)
        {
            // ENLINK, packed: what was done, and the first and the last of the address.
            Log.Add($"link {*(uint*)(l + 24):X} {*(int*)(l + 44)}-{*(int*)(l + 48)}");
        }
        if (message == Wm.Notify && hears is var (what, does) && ((Notice*)l)->What == what)
        {
            hears = null;
            does();
        }
        if (Known.TryGetValue(window, out string? name) && Names.TryGetValue(message, out string? said))
        {
            string told = message switch
            {
                Wm.MouseMove or Wm.LeftButtonDown or Wm.LeftButtonUp or Wm.LeftButtonDoubleClick => $" {(short)l},{(short)(l >> 16)} {w:X}", Wm.Char or Wm.SystemChar or Wm.KeyDown or Wm.KeyUp or Wm.SystemKeyDown => $" {w:X}",
                Wm.Activate => $" {w}", Wm.MouseWheel => $" {(short)(w >> 16)}", Wm.Size => $" {w}", Wm.VerticalScroll => $" {w & 0xFFFF} {w >> 16}", Wm.Composition => $" {Desk.Mine.Input.Composed}", Wm.SystemCommand => $" {w:X}", _ => string.Empty,
            };
            Log.Add($"{name} {said}{told}");
        }
        return message == Wm.MouseActivate && eats ? ActivateAndEat : MessageCalls.DefWindowProcW(window, message, w, l);
    }

    private nint Make(string name, uint style, int x, int y, int width, int height, nint parent = 0, string? of = null)
    {
        fixed (char* type = of ?? made, text = name)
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

    private void What_an_input_method_composes_comes_as_messages_of_its_own_before_what_it_came_to_is_typed()
    {
        const int Packet = 0xE7;
        (nint top, nint one, nint two) = Shown();
        InputCalls.SetFocus(one);
        Told();
        Heard.Composed(top, "k", 1);
        Heard.Composed(top, "ka", 2);
        Heard.Composed(top, string.Empty, 0);
        Heard.Key(top, Packet, HeldKeys.None, true, "か");
        Heard.Composed(top, string.Empty, 0);
        Assert.Equal($"one composes | one composed (k, 1) | one composed (ka, 2) | one composes no more | one key {Packet:X} | one char {(int)'か':X}", Told());
        Heard.Composed(top, "n", 1);
        Told();
        InputCalls.SetFocus(two);
        Told();
        Assert.True(Desk.Mine.Input.Composed.Text.Length == 0, "what was composed in one window goes on in the next");
        Heard.Composed(top, "o", 1);
        Assert.Equal("two composes | two composed (o, 1)", Told());
    }

    private void A_tip_comes_up_quietly_under_the_mouse_that_rests_and_lets_it_through()
    {
        const int Size = 72, HolderAt = 8, IdAt = 16, WordsAt = 48;
        const uint OfWindow = 0x1, HearsItself = 0x10;
        const nint Comes = 1;
        (nint top, nint one, _) = Shown();
        InputCalls.SetFocus(one);
        Window tip = Desk.Of(Make("tip", 0, 0, 0, 0, 0, top, of: "tooltips_class32"))!;
        byte* tool = stackalloc byte[Size];
        new Span<byte>(tool, Size).Clear();
        fixed (char* words = "What the first is")
        {
            (*(uint*)(tool + sizeof(int)), *(nint*)(tool + HolderAt), *(nint*)(tool + IdAt), *(nint*)(tool + WordsAt)) = (OfWindow | HearsItself, one, one, (nint)words);
            Desk.Send(tip, Ttm.AddTool, 0, (nint)tool);
        }
        Heard.Moved(top, new Point(15, 20), HeldKeys.None);
        Told();
        Assert.False(tip.IsVisible, "a tip comes up before the mouse has rested");
        Desk.Send(tip, Wm.Timer, Comes);
        Told();
        ShownWindow shown = system.Windows[tip.Handle];
        Assert.True(tip.IsVisible && shown is { IsShown: true, IsQuiet: true, IsTopmost: true } && Desk.Foreground == top && Desk.Focus == one, "a tip is not shown over the others, or takes the front or the keys");
        // The mouse goes down on to the tip itself, which hides what is under it from nobody.
        Heard.Pressed(tip.Handle, new Point(1, 1), HeldKeys.None, PointerButton.Left, true);
        Assert.Contains("one down", Told(), StringComparison.Ordinal);
        Assert.False(tip.IsVisible, "a tip stays as what it is of is pressed");
        Heard.Pressed(top, new Point(15, 20), HeldKeys.None, PointerButton.Left, false);
        Heard.Moved(top, new Point(125, 20), HeldKeys.None);
        Told();
        Heard.Moved(top, new Point(15, 20), HeldKeys.None);
        Told();
        Desk.Send(tip, Wm.Timer, Comes);
        Assert.True(tip.IsVisible, "a tip comes once and never again");
        Heard.Left(top);
        Told();
        Assert.False(tip.IsVisible, "a tip stays once the mouse is on none of the program's windows");
    }

    /// <summary>Whatever the program asks for a password, which Windows Forms asks nothing for where the keyboard's language is English.</summary>
    private void Nothing_is_composed_in_a_password_or_where_a_program_took_that_away_until_it_gives_it_back()
    {
        (nint top, _, _) = Shown();
        nint plain = Make("plain", Child | Visible, 10, 80, 100, 20, top, of: "Edit"), secret = Make("secret", Child | Visible | EditStyle.Password, 10, 110, 100, 20, top, of: "Edit");
        Assert.True(Composes(plain), "nothing can be composed in a text box");
        nint context = ShellCalls.ImmAssociateContext(plain, 0);
        Assert.False(Composes(plain), "what a program took away is still composed in");
        ShellCalls.ImmAssociateContext(plain, context);
        Assert.True(Composes(plain), "what a program gave back is composed in no more");
        Assert.False(Composes(secret), "a password is composed where it can be read");
        ShellCalls.ImmAssociateContext(secret, ShellCalls.ImmCreateContext());
        Assert.False(Composes(secret), "a password is composed as the program gave it a context");
        MessageCalls.SendMessageW(secret, Em.SetPasswordChar, 0, 0);
        Assert.True(Composes(secret), "a password shown in plain letters is still none to compose in");
        MessageCalls.SendMessageW(secret, Em.SetPasswordChar, '*', 0);
        Assert.False(Composes(secret), "a text made a password as it had the keys is composed where it can be read");

        bool Composes(nint box)
        {
            InputCalls.SetFocus(box);
            Told();
            return system.TypesAt is not null;
        }
    }

    private void The_caret_lies_over_what_the_system_shows_and_never_in_what_the_program_drew()
    {
        const int Wide = 2, High = 12, At = 20, InOne = 10;
        (nint top, nint one, _) = Shown();
        Told();
        Assert.Equal(1, InputCalls.CreateCaret(one, 0, Wide, High));
        InputCalls.SetCaretPos(At, At);
        Told();
        Assert.True(system.TypesAt is { Left: InOne + At, Top: InOne + At }, $"an input method is told {system.TypesAt} of a caret put in its place before it shows");
        SKColor ground = Pixel(InOne + At, InOne + At);
        InputCalls.ShowCaret(one);
        Told();
        Assert.True(system.TypesAt is { } place && (place.Left, place.Top, place.Width, place.Height) == (InOne + At, InOne + At, Wide, High), $"a person types at {system.TypesAt}");
        SKColor turned = Pixel(InOne + At, InOne + At);
        Assert.Equal(new SKColor((byte)~ground.Red, (byte)~ground.Green, (byte)~ground.Blue, ground.Alpha), turned);
        Assert.Equal(ground, Pixel(InOne + At + Wide, InOne + At));
        Assert.Equal(ground, Desk.Of(top)!.Pixels!.Bitmap.GetPixel(2 * (InOne + At + Desk.Of(top)!.Client.Left), 2 * (InOne + At + Desk.Of(top)!.Client.Top)));
        // A window within the first, scrolled so far up that its caret is above the one that holds it.
        const int Up = -30, Into = 25;
        nint inner = Make("inner", Child | Visible, 0, Up, 80, 60, one);
        InputCalls.CreateCaret(inner, 0, Wide, High);
        InputCalls.SetCaretPos(Into, 0);
        InputCalls.ShowCaret(inner);
        Told();
        Assert.Equal(Pixel(InOne + Into - Wide, 1), Pixel(InOne + Into, 1));
        InputCalls.SetCaretPos(Into, -Up);
        Told();
        Assert.NotEqual(Pixel(InOne + Into - Wide, InOne + 1), Pixel(InOne + Into, InOne + 1));
        InputCalls.DestroyCaret();
        Told();
        Assert.Equal(ground, Pixel(InOne + At, InOne + At));
        Assert.True(system.TypesAt is null, "a person types where there is no caret any more");

        // The screen has two pixels to a unit.
        SKColor Pixel(int x, int y) => system.Picture!.GetPixel(2 * x, 2 * y);
    }

    /// <summary>A clock the test sets, in milliseconds.</summary>
    private sealed class SetClock : TimeProvider
    {
        public long Now { get; set; }

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => Now;
    }

    private void The_caret_goes_on_and_off_by_its_clock_and_wakes_no_thread_where_nobody_sees_it()
    {
        const int Hide = 0, Minimize = 6, Restore = 9, InWindow = 30;
        SetClock clock = new();
        Caret caret = Desk.Mine.Caret;
        caret.Clock = clock;
        try
        {
            (nint top, nint one, _) = Shown();
            SKColor ground = Pixel();
            InputCalls.CreateCaret(one, 0, 2, 12);
            InputCalls.SetCaretPos(InWindow - 10, InWindow - 10);
            InputCalls.ShowCaret(one);
            foreach ((int goes, bool isOn) in new[] { (0, true), (Caret.Blink - 1, true), (1, false), (Caret.Blink - 1, false), (1, true), (Caret.Blink, false) })
            {
                clock.Now += goes;
                Told();
                Assert.True(Pixel() != ground == isOn, $"at {clock.Now} the caret is {(isOn ? "off" : "on")}");
            }
            Assert.True((system.Changed.Width, system.Changed.Height) == (4, 24), $"for the caret alone {system.Changed} is drawn again");
            InputCalls.SetCaretPos(InWindow - 10, InWindow - 10);
            Told();
            Assert.True(Pixel() != ground, "a caret put somewhere does not show at once");
            foreach ((string what, Action unseen, Action seen) in new (string, Action, Action)[]
            {
                ("hidden", () => WindowCalls.ShowWindow(top, Hide), () => WindowCalls.ShowWindow(top, Show)),
                ("made small", () => WindowCalls.ShowWindow(top, Minimize), () => WindowCalls.ShowWindow(top, Restore)),
            })
            {
                unseen();
                Told();
                Rests(what);
                seen();
                Told();
                Assert.True(caret.Due is not null, $"the caret of a window that was {what} goes on and off no more");
            }
            // Its picture is gone, and nothing has drawn it again yet.
            Passenger.Win32.Shown.Scaled(Desk.Of(top)!, 1);
            Rests("not drawn yet");
        }
        finally
        {
            caret.Clock = TimeProvider.System;
        }

        void Rests(string what)
        {
            const int AWhile = 20;
            clock.Now += 2 * Caret.Blink;
            // Whatever woke it before is heard first.
            Desk.Mine.Wait(0);
            Assert.True(caret.Due is null && !Desk.Mine.Wait(AWhile), $"the caret of a window that is {what} wakes its thread");
        }

        SKColor Pixel() => system.Picture!.GetPixel(2 * InWindow, 2 * InWindow);
    }

    private void A_Macs_Command_takes_back_what_was_typed_once_and_deletes_a_line_in_every_text_box()
    {
        const uint Multiline = 0x4;
        const HeldKeys Command = HeldKeys.Control | HeldKeys.Command;
        (nint top, _, _) = Shown();
        foreach ((string what, string type, uint style) in new[] { ("several lines", "Edit", Multiline), ("a line", "Edit", 0u), ("a rich box", "RICHEDIT50W", Multiline) })
        {
            nint box = Make(string.Empty, Child | Visible | style, 10, 80, 200, 60, top, of: type);
            InputCalls.SetFocus(box);
            Array.ForEach(['h', 'e', 'l', 'l', 'o'], letter => Strike(char.ToUpperInvariant(letter), HeldKeys.None, letter.ToString()));
            Holds("hello", "typing");
            TakesBack();
            Holds(string.Empty, "Command+Z");
            // A rich box goes back step by step, and has another key for the way forth.
            if (type == "Edit")
            {
                TakesBack();
                Holds("hello", "a second Command+Z");
                Desk.Send(Desk.Of(box)!, Em.SetSel, 1, 4);
                Strike('A', HeldKeys.None, "a");
                Holds("hao", "typing over what is chosen");
                TakesBack();
                Holds("hello", "Command+Z after that");
                // What an app sends itself from a shortcut, its Command still held.
                Heard.Key(top, 0x5B, Command, true, string.Empty);
                Told();
                Desk.Send(Desk.Of(box)!, Em.SetSel, 5, 5);
                Desk.Send(Desk.Of(box)!, Wm.Char, '\b');
                Holds("hell", "a Backspace the app sends while Command is held");
            }
            else
            {
                Strike('A', HeldKeys.None, "a");
                Strike('B', HeldKeys.None, "b");
            }
            Desk.Send(Desk.Of(box)!, Em.SetSel, 9, 9);
            Strike(VirtualKey.Backspace, Command, "\b");
            Holds(string.Empty, "Command+Backspace");
            WindowCalls.DestroyWindow(box);

            void Holds(string text, string after) => Assert.True(Desk.Of(box)!.Text == text, $"{what}: after {after} it holds '{Desk.Of(box)!.Text}' and not '{text}', so what a person wrote is changed");
        }

        void TakesBack() => Strike('Z', Command, "\u001A");

        void Strike(int key, HeldKeys held, string types)
        {
            Heard.Key(top, key, held, true, types);
            Heard.Key(top, key, held, false, string.Empty);
            Told();
        }
    }

    private void What_is_open_under_a_box_takes_the_keys_it_asks_for_and_a_press_beside_it_does_nothing_but_close_it()
    {
        (nint top, nint one, _) = Shown();
        InputCalls.SetFocus(one);
        DropWindow drop = DropWindow.Of(Desk.Of(one)!)!;
        drop.IsKept = true;
        nint within = Make("within", Child | Visible, 1, 1, 40, 30, drop.Window.Handle);
        drop.Fit(Desk.Of(one)!, 40, 30, around: 1);
        Rect stands = drop.Window.Bounds, box = Desk.Of(one)!.Bounds;
        Assert.Equal((Desk.Of(one)!.ClientCorner.Y + box.Height, 42, 32), (stands.Top, stands.Width, stands.Height));
        int closed = 0;
        // Beside it on the second child, each round elsewhere, or the second would be a double click.
        foreach ((bool hasKeys, int beside) in new[] { (true, 125), (false, 165) })
        {
            closed = 0;
            drop.Show(hasKeys ? Desk.Of(within) : null, () => closed++);
            Told();
            Assert.True(system.Windows[drop.Window.Handle].IsQuiet && Desk.Foreground == top, "what opens under a box comes in front");
            Heard.Key(top, 'A', HeldKeys.None, true, "a");
            Heard.Key(top, 'A', HeldKeys.None, false, string.Empty);
            string keys = hasKeys ? "within" : "one";
            Assert.Equal($"{keys} key 41 | {keys} char 61 | {keys} key up 41", Told());
            Press(drop.Window.Handle, 5, 5, down: true);
            Press(drop.Window.Handle, 5, 5, down: false);
            Assert.True(Told().Contains("within down", StringComparison.Ordinal) && closed == 0, "a press in it closes it or goes elsewhere");
            // Pressed at once, before the system has it shown: it tells of the window under it.
            Point corner = Desk.Of(top)!.ClientCorner;
            (int onIt, int down) = (drop.Window.Bounds.Left + 20 - corner.X, drop.Window.Bounds.Top + 20 - corner.Y);
            Press(top, onIt, down, down: true);
            Press(top, onIt, down, down: false);
            Assert.True(Told().Contains("within down", StringComparison.Ordinal) && closed == 0, "a press on what is open closes it where the system has yet to show it");
            Press(top, beside, 15, down: true);
            Press(top, beside, 15, down: false);
            string there = Told();
            Assert.True(!there.Contains("two down", StringComparison.Ordinal) && !drop.Window.IsVisible && closed == 1, $"a press beside it goes on to what is there: {there}");
            Assert.True(there.Contains("two up", StringComparison.Ordinal), $"what lies there isn't told of the button coming up, as Windows tells it: {there}");
            Press(top, beside, 15, down: true);
            Press(top, beside, 15, down: false);
            Assert.Contains("two down", Told(), StringComparison.Ordinal);
            InputCalls.SetFocus(one);
            Told();
        }
        // A person takes the window elsewhere by its title bar, which nobody here hears pressed.
        closed = 0;
        drop.Show(null, () => closed++);
        Rect place = system.Windows[top].Place;
        Heard.Placed(top, place.Offset(40, 30));
        Told();
        Assert.True(closed == 1 && !drop.Window.IsVisible, "what is open under a box stays where the box was as its window is moved");
        Heard.Placed(top, place);
        Told();
        // One whose window is gone while it is open keeps no press from the others.
        drop.Show(null, () => closed++);
        WindowCalls.DestroyWindow(drop.Window.Handle);
        Told();
        Press(top, 205, 15, down: true);
        Press(top, 205, 15, down: false);
        Assert.Contains("two down", Told(), StringComparison.Ordinal);
    }

    private void What_moves_in_a_part_of_a_window_takes_only_the_children_there_with_it()
    {
        const uint Children = 1;
        const int Up = -7;
        (nint top, nint one, nint two) = Shown();
        Rect before = Desk.Of(one)!.Bounds, beside = Desk.Of(two)!.Bounds, part = new(0, 0, 115, 300);
        SystemCalls.ScrollWindowEx(top, 0, Up, &part, null, 0, null, Children);
        Assert.Equal((before.Top + Up, beside.Top), (Desk.Of(one)!.Bounds.Top, Desk.Of(two)!.Bounds.Top));
        SystemCalls.ScrollWindowEx(top, 0, Up, null, null, 0, null, Children);
        Assert.Equal((before.Top + Up + Up, beside.Top + Up), (Desk.Of(one)!.Bounds.Top, Desk.Of(two)!.Bounds.Top));
    }

    private void A_scroll_bar_holds_the_mouse_and_tells_its_window_what_is_asked_of_it()
    {
        const uint Bar = 0x00200000;
        const int Arrow = 17, Right = 95;
        (nint top, _, _) = Shown();
        nint long1 = Make("long", Child | Visible | Bar, 0, 80, 100, 134, top);
        Scrolling range = new() { Asked = 7, Least = 0, Most = 99, Page = 10 };
        SystemCalls.SetScrollInfo(long1, 1, &range, 1);
        Told();
        Press(top, Right, 80 + 130, down: true);
        Press(top, Right, 80 + 130, down: false);
        Assert.Equal("1 0 | 8 0", Scrolled());
        Press(top, Right, 80 + 60, down: true);
        Press(top, Right, 80 + 60, down: false);
        Assert.Equal("3 0 | 8 0", Scrolled());
        // A little past its end the thumb is at its last place, and far past it back where it was.
        foreach ((int past, int comesTo) in new[] { (6, 90), (90, 0) })
        {
            Press(top, Right, 80 + Arrow + 5, down: true);
            Heard.Moved(top, new Point(Right, 80 + 134 + past), HeldKeys.None);
            Press(top, Right, 80 + 134 + past, down: false);
            Assert.EndsWith($"{comesTo} | 4 {comesTo} | 8 0", Scrolled(), StringComparison.Ordinal);
        }
        // Over ranges as wide as 32 bits hold as well.
        foreach ((int least, int most) in new[] { (0, int.MaxValue), (int.MinValue, int.MaxValue), (int.MinValue, 0), (-2, int.MaxValue) })
        {
            Scrolling wide = range with { Least = least, Most = most, Position = least };
            Assert.Equal(least, SystemCalls.SetScrollInfo(long1, 1, &wide, 1));
            Told();
            Press(top, Right, 80 + 100, down: true);
            Press(top, Right, 80 + 100, down: false);
            Assert.Equal("3 0 | 8 0", Scrolled());
            Press(top, Right, 80 + Arrow + 5, down: true);
            Heard.Moved(top, new Point(Right, 80 + 134 + 6), HeldKeys.None);
            Press(top, Right, 80 + 134 + 6, down: false);
            int last = (ushort)(most - (range.Page - 1));
            Assert.EndsWith($"{last} | 4 {last} | 8 0", Scrolled(), StringComparison.Ordinal);
        }
        Assert.True(Desk.Capture == 0, "the bar holds the mouse though its button is up");

        static string Scrolled()
        {
            const string Mark = "long scrolls ";
            return string.Join(" | ", Told().Split(" | ").Where(told => told.StartsWith(Mark, StringComparison.Ordinal)).Select(told => told[Mark.Length..]));
        }
    }

    private void A_text_whose_changes_are_laid_out_by_themselves_stands_as_one_laid_out_whole()
    {
        const uint Several = EditStyle.Multiline | Style.VerticalScroll;
        string[] words = ["one ", "two, ", "\r\n", "\r\n", "a longer word ", "unbreakablyandunreasonablylongword", " ", "\t", "x", "www.example.org "];
        nint top = Make("top", Overlapped | Visible, 0, 0, 600, 400);
        foreach (string type in new[] { "Edit", "RICHEDIT50W" })
        {
            (nint kept, nint whole) = (Make("kept", Child | Visible | Several, 0, 0, 150, 100, top, type), Make("whole", Child | Visible | Several, 200, 0, 150, 100, top, type));
            Random random = new(20);
            for (int round = 0; round < 400; round++)
            {
                int length = Desk.Of(kept)!.Text.Length, at = random.Next(length + 1), gone = random.Next(3) == 0 ? random.Next(Math.Min(60, length - at + 1)) : 0;
                string put = string.Concat(Enumerable.Range(0, random.Next(4)).Select(_ => words[random.Next(words.Length)]));
                MessageCalls.SendMessageW(kept, Em.SetSel, at, at + gone);
                fixed (char* text = put)
                {
                    MessageCalls.SendMessageW(kept, Em.ReplaceSel, 1, (nint)text);
                }
                fixed (char* text = Desk.Of(kept)!.Text)
                {
                    MessageCalls.SendMessageW(whole, Wm.SetText, 0, (nint)text);
                }
                Assert.True(Lines(kept) == Lines(whole), $"after change {round} of a {type}, {gone} characters gone at {at} and '{put}' put there, its lines are\n{Lines(kept)}\nand would be\n{Lines(whole)}");
            }
        }

        static string Lines(nint box) => string.Join(' ', Enumerable.Range(0, (int)MessageCalls.SendMessageW(box, Em.GetLineCount, 0, 0)).Select(line => (int)MessageCalls.SendMessageW(box, Em.LineIndex, line, 0)).Select(from => $"{from}+{MessageCalls.SendMessageW(box, Em.LineLength, from, 0)}"));
    }

    private void A_rich_text_box_has_its_scroll_bar_where_its_text_needs_one_however_often_that_changes()
    {
        const int Width = 200;
        nint top = Make("top", Overlapped | Visible, 0, 0, 600, 400);
        nint made = Make("log", Child | Visible | EditStyle.Multiline | Style.VerticalScroll, 0, 0, Width, 100, top, "RICHEDIT50W");
        Window box = Desk.Of(made)!;
        string few = "a word", many = string.Concat(Enumerable.Repeat("a line\n", 50));
        foreach (string text in new[] { few, many, few, many })
        {
            fixed (char* words = text)
            {
                MessageCalls.SendMessageW(made, Wm.SetText, 0, (nint)words);
            }
            Assert.True(box.Has(Style.VerticalScroll) == (text == many), $"a text of {text.Length} characters has {(text == many ? "no" : "a")} scroll bar");
            Assert.True(box.Client.Width < Width == (text == many), $"a text of {text.Length} characters has {box.Client.Width} of {Width} for its lines");
        }
    }

    private void In_a_text_past_what_16_bits_count_each_place_is_the_character_it_is()
    {
        const uint Several = EditStyle.Multiline | Style.VerticalScroll, HearsLinks = 0x04000000;
        const int Lines = 2500, Within = 5, Beside = 400;
        const string Address = "https://example.org/there";
        string text = string.Concat(Enumerable.Range(0, Lines).Select(line => $"line {line:0000} of a log, as long as this one is\n")) + $"see {Address} for more\nthe last line";
        Assert.True(text.Length > 100_000);
        nint top = Make("top", Overlapped | Visible, 0, 0, 600, 400);
        nint made = Make("log", Child | Visible | Several, 0, 0, 400, 200, top, "RICHEDIT50W");
        MessageCalls.SendMessageW(made, Em.SetEventMask, 0, (nint)HearsLinks);
        MessageCalls.SendMessageW(made, Em.AutoUrlDetect, 1, 0);
        fixed (char* words = text)
        {
            MessageCalls.SendMessageW(made, Wm.SetText, 0, (nint)words);
        }
        MessageCalls.SendMessageW(made, Em.SetSel, text.Length, text.Length);
        MessageCalls.SendMessageW(made, Em.ScrollCaret, 0, 0);
        int address = text.IndexOf(Address, StringComparison.Ordinal);
        foreach (int character in new[] { address, address + Within, text.Length - Within, text.Length - 200 })
        {
            Point at = PlaceOf(character);
            Assert.Equal(character, (int)MessageCalls.SendMessageW(made, Em.CharFromPos, 0, (nint)(&at)));
        }
        Assert.Equal(-1, MessageCalls.SendMessageW(made, Em.GetSel, 0, 0));

        // The address pressed, and the paragraph under it by a third press.
        Point pressed = PlaceOf(address + Within);
        (int x, int y) = (pressed.X + 1, pressed.Y + Within);
        Told();
        Press(top, x, y, down: true);
        Assert.Contains($"link {Wm.LeftButtonDown:X} {address}-{address + Address.Length}", Told(), StringComparison.Ordinal);
        Press(top, x, y, down: false);
        Press(top, x, y, down: true);
        Press(top, x, y, down: false);
        Press(top, x, y, down: true);
        Press(top, x, y, down: false);
        Told();
        int* chosen = stackalloc int[2];
        MessageCalls.SendMessageW(made, Em.ExGetSel, 0, (nint)chosen);
        int from = text.LastIndexOf('\n', address) + 1;
        Assert.Equal((from, text.IndexOf('\n', address) + 1), (chosen[0], chosen[1]));

        // A plain box chooses by a press as far in, though it can't tell a program of it.
        nint plain = Make("plain", Child | Visible | Several, Beside, 0, 180, 200, top, "Edit");
        string lines = text.Replace("\n", "\r\n", StringComparison.Ordinal);
        fixed (char* words = lines)
        {
            MessageCalls.SendMessageW(plain, Wm.SetText, 0, (nint)words);
        }
        MessageCalls.SendMessageW(plain, Em.SetSel, lines.Length, lines.Length);
        MessageCalls.SendMessageW(plain, Em.ScrollCaret, 0, 0);
        nint place = MessageCalls.SendMessageW(plain, Em.PosFromChar, lines.Length - Within, 0);
        Press(top, Beside + (short)place, (short)(place >> 16) + Within, down: true);
        Press(top, Beside + (short)place, (short)(place >> 16) + Within, down: false);
        Told();
        MessageCalls.SendMessageW(plain, Em.GetSel, (nint)chosen, (nint)(chosen + 1));
        Assert.Equal((lines.Length - Within, lines.Length - Within), (chosen[0], chosen[1]));

        Point PlaceOf(int character)
        {
            Point at;
            MessageCalls.SendMessageW(made, Em.PosFromChar, (nint)(&at), character);
            return at;
        }
    }

    private void A_line_added_to_a_long_text_costs_what_one_added_to_a_short_text_does()
    {
        const uint Several = EditStyle.Multiline | Style.VerticalScroll;
        const int Short = 30, Long = 3000, Added = 20;
        nint top = Make("top", Overlapped | Visible, 0, 0, 600, 400);
        foreach (string type in new[] { "Edit", "RICHEDIT50W" })
        {
            Assert.Equal(Steps(type, Short), Steps(type, Long));
        }

        // What so many lines cost as a program writes a log, each at the end, in the box's steps.
        int Steps(string type, int before)
        {
            nint made = Make("log", Child | Visible | Several, 0, 0, 300, 100, top, type);
            EditBox box = Builtin.Of<EditBox>(Desk.Of(made))!;
            Say(string.Concat(Enumerable.Range(1000, before).Select(line => $"12:34 line {line} of a log\r\n")));
            _ = MessageCalls.SendMessageW(made, Em.GetLineCount, 0, 0);
            int steps = box.Steps;
            for (int i = 0; i < Added; i++)
            {
                Say($"12:35 line {1000 + i} more\r\n");
            }
            return box.Steps - steps;

            void Say(string words)
            {
                int length = Desk.Of(made)!.Text.Length;
                MessageCalls.SendMessageW(made, Em.SetSel, length, length);
                fixed (char* text = words)
                {
                    MessageCalls.SendMessageW(made, Em.ReplaceSel, 0, (nint)text);
                }
            }
        }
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

    private void Alt_let_go_opens_the_menu_only_where_no_key_went_down_since_in_a_text_box_too()
    {
        (nint top, nint one, _) = Shown();
        nint text = Make("text", Child | Visible, 10, 80, 100, 20, top, of: "Edit");
        foreach (nint window in new[] { one, text })
        {
            InputCalls.SetFocus(window);
            Told();
            Heard.Key(top, VirtualKey.RightAlt, HeldKeys.Alt, true, string.Empty);
            Heard.Key(top, VirtualKey.RightAlt, HeldKeys.None, false, string.Empty);
            Assert.EndsWith("top command F100", Told());
            // AltGr and Q on a German keyboard, as X11 tells them.
            Heard.Key(top, VirtualKey.RightAlt, HeldKeys.Alt, true, string.Empty);
            Heard.Key(top, 'Q', HeldKeys.None, true, "@");
            Heard.Key(top, 'Q', HeldKeys.None, false, string.Empty);
            Heard.Key(top, VirtualKey.RightAlt, HeldKeys.None, false, string.Empty);
            Assert.DoesNotContain("command", Told());
        }
        Assert.Equal("@text", Desk.Of(text)?.Text);
    }

    private void What_a_key_types_goes_to_the_window_a_program_turned_the_key_to()
    {
        (nint top, nint one, nint two) = Shown();
        InputCalls.SetFocus(one);
        Told();
        Heard.Key(top, 'R', HeldKeys.None, true, "r");
        Message message;
        Assert.NotEqual(0, MessageCalls.PeekMessageW(&message, 0, 0, 0, 1));
        message.Window = two;
        MessageCalls.TranslateMessage(&message);
        MessageCalls.DispatchMessageW(&message);
        Assert.Equal("two key 52 | two char 72", Told());
    }

    private void A_key_a_program_posts_types_as_one_that_is_pressed_and_one_that_is_pressed_types_once()
    {
        const int Shift = 0x10, Packet = 0xE7;
        (nint top, nint one, _) = Shown();
        InputCalls.SetFocus(one);
        Told();
        MessageCalls.PostMessageW(one, Wm.KeyDown, 'N', 1);
        Assert.Equal("one key 4E | one char 6E", Told());
        // What it types may come apart from the key: nothing is made up for it meanwhile.
        Heard.Key(top, 'N', HeldKeys.None, true, string.Empty);
        Assert.Equal("one key 4E", Told());
        Heard.Key(top, Packet, HeldKeys.None, true, "n");
        Assert.Equal("one key E7 | one char 6E", Told());
        // Nor is what comes late a key: its going up would end what the key before it began.
        Heard.Key(top, 'N', HeldKeys.None, true, string.Empty);
        Heard.Typed(top, "n");
        Assert.Equal("one key 4E | one char 6E", Told());
        // One whose characters the program took out of the queue, as a KeyDown that suppresses it has done, types nothing later either; the next key does.
        Heard.Key(top, 'N', HeldKeys.None, true, string.Empty);
        Message message;
        Assert.NotEqual(0, MessageCalls.PeekMessageW(&message, 0, Wm.KeyDown, Wm.KeyDown, 1));
        Assert.Equal(0, MessageCalls.PeekMessageW(&message, 0, Wm.Char, Wm.Char, 1));
        Heard.Typed(top, "n");
        // Typed on meanwhile: that is the next key's, and stays.
        Heard.Key(top, '1', HeldKeys.None, true, string.Empty);
        Heard.Typed(top, "1");
        Assert.Equal(0, MessageCalls.PeekMessageW(&message, 0, Wm.Char, Wm.Char, 1));
        Assert.Equal("one key 31 | one char 31", Told());
        Heard.Key(top, 'N', HeldKeys.None, true, string.Empty);
        Heard.Typed(top, "n");
        Assert.Equal("one key 4E | one char 6E", Told());
        Heard.Key(top, Shift, HeldKeys.Shift, true, string.Empty);
        Told();
        MessageCalls.PostMessageW(one, Wm.KeyDown, 'N', 1);
        Assert.Equal("one key 4E | one char 4E", Told());
        Heard.Key(top, Shift, HeldKeys.None, false, string.Empty);
        Told();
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
        const int Extended = -20, ToolWindow = 0x80;
        const uint Reframed = 0x1 | 0x2 | 0x4 | 0x10 | 0x20;
        WindowCalls.SetWindowLongPtrW(top, Extended, ToolWindow);
        WindowCalls.SetWindowPos(top, 0, 0, 0, 0, 0, Reframed);
        Told();
        Assert.True(system.Windows[top] is { CanMinimize: false, CanMaximize: false, CanClose: true }, $"a tool window's frame is told of buttons it has none of on Windows: {system.Windows[top]}");
        Heard.CloseAsked(top);
        Assert.Equal("top command F060 | top close", string.Join(" | ", Told().Split(" | ").Take(2)));
        Assert.Contains("end", system.Asked);
    }

    /// <summary>A way out to other programs that is over one of them, and then over the program's own windows again, where the button goes up.</summary>
    private sealed class OutAndBack(Action comesBack, Action letsGo) : DragWay
    {
        private int asked;

        public override bool IsLetGo => false;

        public override uint? Over(Func<Clipped> what, uint wants, uint allowed)
        {
            const uint Copies = 1;
            switch (asked++)
            {
                case 0:
                    comesBack();
                    return Copies;
                case 1:
                    letsGo();
                    return null;
                default:
                    return null;
            }
        }

        public override void Drop(uint allowed, Action<uint> done) => Assert.Fail("something is dropped on another program though the mouse came back");

        public override void End()
        {
        }
    }

    private void A_frame_drawn_over_a_list_that_loses_items_goes_on_and_goes_away()
    {
        const uint InRows = 0x1, HasWords = 0x1;
        const int ItemSize = 88, WordsAt = 24, Items = 6, IsOther = -101;
        nint top = Shown().Top, list = Make("list", Child | Visible | InRows, 10, 70, 300, 200, top, "SysListView32");
        byte* given = stackalloc byte[ItemSize];
        for (int i = -1; i < Items; i++)
        {
            fixed (char* words = $"Item {i}")
            {
                new Span<byte>(given, ItemSize).Clear();
                // A column first (LVCOLUMN: that it has a width and words, those), then the items.
                (*(uint*)given, *(int*)(given + (i < 0 ? 8 : 4)), *(nint*)(given + (i < 0 ? 16 : WordsAt))) = (i < 0 ? 0x6u : HasWords, i < 0 ? 90 : i, (nint)words);
                Desk.Send(Desk.Of(list)!, i < 0 ? Lvm.InsertColumn : Lvm.InsertItem, 0, (nint)given);
            }
        }
        Rect row = new(0, 0, 0, 0);
        Desk.Send(Desk.Of(list)!, Lvm.GetItemRect, Items - 1, (nint)(&row));
        hears = (IsOther, () =>
        {
            for (int i = 0; i < Items / 2; i++)
            {
                Desk.Send(Desk.Of(list)!, Lvm.DeleteItem, Desk.Send(Desk.Of(list)!, Lvm.GetItemCount) - 1);
            }
        });
        // From the ground below the rows up over them, and back down.
        Point Of(int x, int y) => new(10 + x, 70 + y);
        Press(top, Of(200, row.Bottom + 15).X, Of(200, row.Bottom + 15).Y, down: true);
        foreach (int y in new[] { row.Bottom + 5, row.Top + 5, row.Top - 30, row.Top - 60, row.Bottom + 15 })
        {
            Heard.Moved(top, Of(20, y), HeldKeys.None);
            // Moves with nothing between them are one, to the last place.
            Heard.Key(top, VirtualKey.Control, HeldKeys.None, down: false, string.Empty);
        }
        Press(top, Of(200, row.Bottom + 15).X, Of(200, row.Bottom + 15).Y, down: false);
        Told();
        Assert.True(hears is null, "the frame touched no item, so the list lost none");
        Assert.Equal(Items / 2, Desk.Send(Desk.Of(list)!, Lvm.GetItemCount));
        Assert.Equal(0, Desk.Send(Desk.Of(list)!, Lvm.GetSelectedCount));
        Assert.Equal(0, Desk.Capture);
        Press(top, Of(20, 40).X, Of(20, 40).Y, down: true);
        Press(top, Of(20, 40).X, Of(20, 40).Y, down: false);
        Told();
        Assert.Equal(1, Desk.Send(Desk.Of(list)!, Lvm.GetSelectedCount));
    }

    private void What_was_dragged_over_another_program_and_back_drops_nothing_where_nothing_takes_it()
    {
        const uint Copies = 1;
        nint top = Shown().Top;
        Press(top, 20, 20, down: true);
        Told();
        system.Way = new OutAndBack(() => Heard.Moved(top, new Point(300, 200), HeldKeys.None), () => Press(top, 300, 200, down: false));
        Heard.Moved(top, new Point(30, 30), HeldKeys.None);
        nint data, source;
        Assert.Equal(Results.Ok, ComCalls.Made(new ClippedData(new Clipped("dragged")), typeof(IDataHeld).GUID, &data));
        Assert.Equal(Results.Ok, ComCalls.Made(new DraggedBySystem(mayDrop: true), typeof(IDragged).GUID, &source));
        uint done = Copies;
        int ended = ComCalls.DoDragDrop(data, source, Copies, &done);
        Marshal.Release(data);
        Marshal.Release(source);
        Assert.True((ended, done) == (Dragging.Drops, 0u), $"a drag let go of over nothing ended with {ended:X}, and {done} was done with it");
        Told();
        // Away from the first press, or it is the second of a double click.
        Press(top, 90, 50, down: true);
        Assert.Contains("one down", Told());
    }

    private void A_dates_year_month_and_day_are_typed_in_the_calendar_they_are_shown_in()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        nint top = Shown().Top;
        DateTime day = new(2026, 3, 5);
        ushort* time = stackalloc ushort[8];
        try
        {
            foreach (string name in new[] { "en-US", "th-TH", "fa-IR", "ar-SA" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                Calendar calendar = CultureInfo.CurrentCulture.DateTimeFormat.Calendar;
                (int year, int month, int of) = (calendar.GetYear(day), calendar.GetMonth(day), calendar.GetDayOfMonth(day));
                foreach ((string form, string typed, DateTime comes) in new[]
                {
                    ("yyyy", $"{year}", day), ("yyyy", $"{year + 1}", calendar.AddYears(day, 1)), ("yyyy", $"{(year + 1) % 100:00}", calendar.AddYears(day, 1)), ("MM", $"{month:00}", day),
                    ("MM", "01", calendar.AddMonths(day, 1 - month)), ("dd", $"{of:00}", day), ("dd", "20", day.AddDays(20 - of)),
                })
                {
                    nint box = Make("date", Child | Visible, 10, 100, 150, 30, top, "SysDateTimePick32");
                    fixed (char* given = form)
                    {
                        Desk.Send(Desk.Of(box)!, Common.DateSetFormat, 0, (nint)given);
                    }
                    MonthView.Write(day, time);
                    Desk.Send(Desk.Of(box)!, Common.DateSetTime, 0, (nint)time);
                    InputCalls.SetFocus(box);
                    foreach (char digit in typed)
                    {
                        Desk.Send(Desk.Of(box)!, Wm.Char, digit);
                    }
                    Desk.Send(Desk.Of(box)!, Wm.KeyDown, VirtualKey.Right);
                    Desk.Send(Desk.Of(box)!, Common.DateGetTime, 0, (nint)time);
                    Assert.True(MonthView.Read(time).Date == comes.Date, $"{typed} typed as {form} under {name} made {day:O} {MonthView.Read(time):O}, and not {comes:O}");
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private void A_date_past_its_cultures_calendar_is_shown_and_a_calendar_names_the_months_it_numbers()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        nint top = Shown().Top;
        ushort* time = stackalloc ushort[8];
        char* text = stackalloc char[32];
        try
        {
            foreach ((string name, int year, string written) in new[] { ("ar-SA", 1890, "1890"), ("ar-SA", 2200, "2200"), ("fa-IR", 2026, "1404"), ("th-TH", 1890, "2433"), ("en-US", 1890, "1890") })
            {
                CultureInfo culture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                DateTime day = new(year, 2, 5);
                MonthView.Write(day, time);
                nint box = Make("date", Child | Visible, 10, 100, 150, 30, top, "SysDateTimePick32"), months = Make("months", Child | Visible, 10, 140, 300, 250, top, "SysMonthCal32");
                fixed (char* form = "yyyy")
                {
                    Desk.Send(Desk.Of(box)!, Common.DateSetFormat, 0, (nint)form);
                }
                Desk.Send(Desk.Of(box)!, Common.DateSetTime, 0, (nint)time);
                Desk.Send(Desk.Of(box)!, Wm.GetText, 32, (nint)text);
                Assert.Equal(written, new string(text));
                Desk.Send(Desk.Of(months)!, Common.MonthSetSel, 0, (nint)time);
                PaintCalls.UpdateWindow(top);
                PaintCalls.UpdateWindow(months);
                CultureInfo of = CultureDates.OfMonths(culture);
                Assert.True(of.DateTimeFormat.Calendar.GetMonth(day) == 2 && of.DateTimeFormat.Calendar.GetDayOfMonth(day) == 5, $"a calendar under {name} names other months than its days are of");
                WindowCalls.DestroyWindow(box);
                WindowCalls.DestroyWindow(months);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private void A_scroll_bar_by_itself_is_shown_and_hidden_by_ShowScrollBar()
    {
        nint bar = Make("bar", Child | Visible, 10, 10, 20, 100, Shown().Top, "ScrollBar");
        foreach (int shows in new[] { 0, 1, 0 })
        {
            Assert.Equal(1, SystemCalls.ShowScrollBar(bar, 2, shows));
            Assert.Equal(shows, WindowCalls.IsWindowVisible(bar));
        }
    }

    private static void What_completes_a_word_is_what_it_has_beyond_the_match()
    {
        foreach ((string word, string typed, string rest) in new[] { ("e\u0301tude", "\u00E9t", "ude"), ("\u00E9tude", "e\u0301t", "ude"), ("\uFB01le.txt", "file", ".txt"), ("file.txt", "\uFB01l", "e.txt"), ("Report", "rep", "ort"), ("same", "same", "") })
        {
            Assert.Equal(rest, Completing.Rest(word, typed));
        }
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
        // The system says where it stands large, and the program has it be itself again before that is heard.
        WindowCalls.ShowWindow(top, Maximize);
        Heard.Placed(top, system.Windows[top].Place.Offset(0, 31), ShownState.Maximized);
        WindowCalls.ShowWindow(top, Restore);
        Told();
        WindowCalls.GetWindowRect(top, &after);
        Assert.True((after.Left, after.Top, after.Width, after.Height) == (before.Left, before.Top, before.Width, before.Height), "a window made itself again is told of where it stood large, which an app that remembers its place keeps");
        // By the system's hand alone, which puts it back before it says that it is itself again, as a Mac does.
        Rect stood = system.Windows[top].Place;
        Heard.Stands(top, ShownState.Maximized);
        Told();
        Heard.Placed(top, stood);
        Heard.Stands(top, ShownState.Normal);
        Told();
        Assert.True(system.Windows[top].State == ShownState.Normal, "the system is never answered that its window is itself again, and has it down as large");
        WindowCalls.ShowWindow(top, Minimize);
        Assert.Equal(ShownState.Minimized, system.Windows[top].State);
        Point far = new(1700, 100);
        MonitorDescribed screen = new() { Size = 40 };
        Assert.True(SystemCalls.GetMonitorInfoW(SystemCalls.MonitorFromPoint(far, 0), &screen) != 0 && screen.Whole.Left == 1600, "a point of the second screen is on the first");
    }
}
