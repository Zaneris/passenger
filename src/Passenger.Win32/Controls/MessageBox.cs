using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A message box: a window like the program's own with the system's buttons in it, which has the thread's messages until a
/// person has answered it, as the program that asks waits for that. What stands in it, where, and what each way of answering
/// comes to is as Windows has it (tests/Win32Asks' boxes): places are whole dialog units made into pixels.</summary>
internal sealed unsafe class MessageBox : SystemControl
{
    /// <summary>A button by its number, which is the answer it gives (IDOK and its like), and its words.</summary>
    private readonly record struct Choice(int Id, string Text);

    private const int Ok = 1, Cancel = 2, Abort = 3, Retry = 4, Ignore = 5, Yes = 6, No = 7, HelpAsked = 9, TryAgain = 10, Continue = 11;

    /// <summary>What a box is asked to be (MB_).</summary>
    private const uint ButtonsMask = 0xF, IconMask = 0xF0, HelpButton = 0x4000, OfTheWholeTask = 0x2000, OverAll = 0x1000, StaysOnTop = 0x40000, RightAligned = 0x80000, RightToLeft = 0x100000;

    /// <summary>The places in it, in pixels before they are made whole units: the text's with an icon and without, between two buttons,
    /// and between the text and them.</summary>
    private const int Margin = 11, Top = 23, IconAt = 21, TextAt = 62, IconRoom = 34, Beside = 29, BesideAlone = 41, MostAcross = 411, ButtonWidth = 75, BetweenButtons = 8, BesideWords = 10, ButtonHeight = 23, ToButtons = 31, Below = 33, AtRight = 15;

    private readonly Window? owner;
    private readonly bool isPlain;
    private readonly List<Window> buttons = [];

    /// <summary>The button that has the keys while the box does, and has them back when the box does.</summary>
    private Window? current;
    private int? answer;

    /// <summary>The grounds of a box over a dark window, which Windows leaves light there: a white box over a dark form is what people
    /// complain of.</summary>
    private static readonly GdiBrush DarkPage = new(new SKColor(0xFF2B2B2B)) { IsStock = true }, DarkFoot = new(new SKColor(0xFF202020)) { IsStock = true };
    private static readonly nint DarkGround = Handles.Add(DarkPage), DarkFootGround = Handles.Add(DarkFoot);

    private MessageBox(Window window, Window? owner, bool isPlain, bool isDark) : base(window) => (this.owner, this.isPlain, IsDark) = (owner, isPlain, isDark);

    public bool IsDark { get; }

    /// <summary>Whether its buttons' letters are marked: while Alt is held, as Windows shows them unless a person has it always do so.</summary>
    public bool MarksLetters { get; private set; }

    protected override bool TakesKeys => false;

    /// <summary>The box a window is; null for any other.</summary>
    public static MessageBox? Of(nint window) => Desk.Of(window)?.State as MessageBox;

    /// <summary>Shows a box and answers with what the person chose; 0 for one that can't be.</summary>
    public static int Ask(nint over, string text, string? caption, uint kind)
    {
        Window? owner = Desk.Of(over);
        Choice[] choices = ChoicesOf(kind);
        if ((over != 0 && owner is null) || choices.Length == 0)
        {
            return 0;
        }
        const int ShownAsItself = 1;
        nint font = Handles.Add(new GdiFont(FontDescribed.Of("Segoe UI", -Margin, 400, italic: false)));
        Window[] held = owner is not null ? [owner] : (kind & OfTheWholeTask) != 0 ? [.. Desk.Tops.Where(top => top.Thread == Environment.CurrentManagedThreadId && top.IsVisible)] : [];
        held = [.. held.Where(each => each.IsEnabled)];
        Array.ForEach(held, each => WindowKeeper.Enable(each, false));
        MessageBox box = Make(owner, text, caption ?? BoxWords.Of(BoxWords.Error), kind, choices, font, Desk.Active);
        WindowCalls.ShowWindow(box.Window.Handle, ShownAsItself);
        box.buttons[0].Id = box.isPlain ? Cancel : box.buttons[0].Id;
        Window first = box.buttons.ElementAtOrDefault((int)((kind >> 8) & 3)) ?? box.buttons[0];
        box.current = first;
        Desk.FocusOn(first.Handle);
        box.Run(first);
        Array.ForEach(held, each => WindowKeeper.Enable(each, true));
        WindowCalls.DestroyWindow(box.Window.Handle);
        Handles.Remove(font);
        return box.answer ?? 0;
    }

    /// <summary>EndDialog: answers in the person's place. One with OK alone answers so whatever it is told.</summary>
    public void End(int with) => answer ??= isPlain ? Ok : with;

    private static Choice[] ChoicesOf(uint kind)
    {
        Choice cancel = new(Cancel, BoxWords.Of(BoxWords.Cancel));
        // OK alone is what Escape and the frame's own close come to, so it has Cancel's number, once the box is there.
        Choice[] choices = (kind & ButtonsMask) switch
        {
            0 => [new(Ok, BoxWords.Of(BoxWords.Ok))], 1 => [new(Ok, BoxWords.Of(BoxWords.Ok)), cancel], 2 => [new(Abort, BoxWords.Of(BoxWords.Abort)), new(Retry, BoxWords.Of(BoxWords.Retry)), new(Ignore, BoxWords.Of(BoxWords.Ignore))],
            3 => [new(Yes, BoxWords.Of(BoxWords.Yes)), new(No, BoxWords.Of(BoxWords.No)), cancel], 4 => [new(Yes, BoxWords.Of(BoxWords.Yes)), new(No, BoxWords.Of(BoxWords.No))], 5 => [new(Retry, BoxWords.Of(BoxWords.Retry)), cancel],
            6 => [cancel, new(TryAgain, BoxWords.Of(BoxWords.TryAgain)), new(Continue, BoxWords.Of(BoxWords.Continue))], _ => [],
        };
        return choices.Length > 0 && (kind & HelpButton) != 0 ? [.. choices, new(HelpAsked, BoxWords.Of(BoxWords.Help))] : choices;
    }

    private static int Units(double pixels, int to, int of) => (int)Math.Round(pixels * to / of, MidpointRounding.AwayFromZero);

    /// <summary>A place across as so many whole units, four to six pixels; and one down, eight to thirteen.</summary>
    private static int Across(int pixels) => Units(Units(pixels, 4, 6), 6, 4);

    private static int Down(int pixels) => Units(Units(pixels, 8, 13), 13, 8);

    private static MessageBox Make(Window? owner, string text, string caption, uint kind, Choice[] choices, nint font, nint before)
    {
        const uint ToTheRight = 0x1000;
        const uint Styles = Style.Popup | Style.Caption | Style.SystemMenu | Style.ClipSiblings | 0x1C5, PartStyles = Style.Child | Style.Visible, Group = 0x20000, TabStop = 0x10000;
        // Its words as written, and drawn as an edit box breaks them (SS_NOPREFIX, SS_EDITCONTROL).
        const uint TextStyles = PartStyles | Group | 0x2080, IconStyles = PartStyles | Group | StaticText.Icon;
        const int Unnamed = 0xFFFF, IconId = 20, EmptyText = 3, MostText = MostAcross - BesideAlone + 1, UnitAcross = 6, IconSize = 32, CaptionHeight = 12, BesideCaption = 44;
        uint format = TextFormat.WordBreak | TextFormat.ExpandTabs | TextFormat.NoPrefix | TextFormat.EditControl | TextFormat.CalculateOnly;
        Face face = Handles.Of<GdiFont>(font)!.Face;
        nint icon = (kind & IconMask) switch { 0x10 => 32513, 0x20 => 32514, 0x30 => 32515, 0x40 => 32516, _ => 0 };
        int left = icon == 0 ? Margin : TextAt, beside = icon == 0 ? BesideAlone : TextAt + Beside;
        Lines lines = new(face, text, new Rect(0, 0, icon == 0 ? MostText : MostAcross - beside, int.MaxValue), format);
        // Windows' buttons are of one width, which English words fit: with longer ones they grow, all of a box alike.
        int wide = Math.Max(ButtonWidth, choices.Max(each => face.Width(each.Text.Replace("&", string.Empty, StringComparison.Ordinal), kerned: false)) + (2 * BesideWords)), step = wide + BetweenButtons;
        // A line broken at a space counts that too.
        int widest = lines.WidestOf(kerned: false) + 1 + (lines.Height > face.Height * text.ReplaceLineEndings("\n").Split('\n').Length ? face.Width(" ", kerned: false) : 0);
        int high = text.Length == 0 ? EmptyText : lines.Height + 1, content = icon == 0 ? high : Math.Max(high, IconRoom);
        int across = Math.Max(Math.Min(MostAcross, Math.Max(widest + beside, new GdiFont(FontDescribed.Of("Segoe UI", -CaptionHeight, 400, italic: false)).Face.Width(caption, kerned: false) + BesideCaption)), (choices.Length * step) + BetweenButtons + Margin + AtRight);
        int buttonsAt = Top + content + ToButtons;
        Rect whole = new(0, 0, Across(across), Down(buttonsAt + Below));
        uint extended = ExtendedStyle.ControlParent | ExtendedStyle.DialogFrame | 0x100 | ((kind & (StaysOnTop | OverAll)) != 0 ? ExtendedStyle.Topmost : 0) | ((kind & RightAligned) != 0 ? ToTheRight : 0) | ((kind & RightToLeft) != 0 ? ExtendedStyle.RightToLeft : 0);
        WindowCalls.AdjustWindowRectEx(&whole, Styles, 0, extended);
        Rect screen = Screen.All[owner is null ? 0 : Screen.IndexOf(owner.Top.Bounds)].Work;
        Creating asked = new()
        {
            Style = Styles, ExtendedStyle = extended, Parent = owner?.Handle ?? 0, Width = whole.Width, Height = whole.Height,
            X = screen.Left + ((screen.Width - whole.Width) / 2), Y = screen.Top + ((screen.Height - whole.Height) / 2),
        };
        Window window = Named("#32770", caption, asked);
        MessageBox box = new(window, owner, (kind & ButtonsMask) == 0, isDark: (owner ?? Desk.Of(before))?.Top.IsDark == true);
        window.State = box;
        int first = across - AtRight - (choices.Length * step) + BetweenButtons, chosen = (int)((kind >> 8) & 3);
        chosen = chosen < choices.Length ? chosen : 0;
        for (int i = 0; i < choices.Length; i++)
        {
            uint style = PartStyles | TabStop | (i == 0 ? Group : 0) | (i == chosen ? ButtonStyle.DefaultPush : ButtonStyle.Push);
            Window button = Part("Button", choices[i].Text, style, choices[i].Id, Across(first + (i * step)), Down(buttonsAt), wide, ButtonHeight);
            button.Theme = box.IsDark ? DarkParts.ThemeOfControls : null;
            box.buttons.Add(button);
        }
        if (icon != 0)
        {
            Desk.Send(Part("Static", string.Empty, IconStyles, IconId, IconAt, Top, IconSize, IconSize), StaticText.SetIcon, IconCalls.LoadIconW(0, icon));
        }
        int width = (int)Math.Ceiling((across - beside) * 4.0 / UnitAcross);
        int down = Down(Top + Math.Max(0, (content - high) / 2));
        Part("Static", text, TextStyles | ((kind & (RightAligned | RightToLeft)) != 0 ? 2u : 0), Unnamed, Across(left) + ((kind & RightAligned) != 0 ? AtRight : 0), down, Units(width, UnitAcross, 4), Down(high));
        return box;

        Window Part(string type, string words, uint style, int id, int x, int y, int partWidth, int partHeight)
        {
            uint partExtended = ExtendedStyle.NoParentNotify | (id == Unnamed && (kind & RightAligned) != 0 ? ToTheRight : 0);
            Window part = Named(type, words, new Creating { Style = style, ExtendedStyle = partExtended, Parent = window.Handle, Menu = id, X = x, Y = y, Width = partWidth, Height = partHeight });
            if ((style & StaticText.KindMask) != StaticText.Icon || type != "Static")
            {
                Desk.Send(part, Wm.SetFont, font);
            }
            return part;
        }
    }

    private static Window Named(string type, string text, Creating asked)
    {
        fixed (char* name = type, words = text)
        {
            asked.Class = name;
            asked.Name = words;
            return WindowKeeper.Create(Builtin.Classes[type], text, asked) ?? throw new InvalidOperationException($"no window of {type} could be made");
        }
    }

    /// <summary>The thread's messages until the box is answered; a quit meant for the program's own loop is left for that, and the box
    /// ends with its default answer.</summary>
    private void Run(Window byDefault)
    {
        while (answer is null && !Window.Destroyed)
        {
            Message message;
            if (MessageCalls.GetMessageW(&message, 0, 0, 0) == 0)
            {
                Desk.Mine.Quit((int)message.W);
                End((int)byDefault.Id);
            }
            else if (Desk.Of(message.Window) is not { } to || (to != Window && !to.IsUnder(Window)) || !Pressed(message))
            {
                MessageCalls.TranslateMessage(&message);
                MessageCalls.DispatchMessageW(&message);
            }
        }
    }

    /// <summary>Whether a key means something to the box itself: to go from button to button, to choose the one with the keys, to leave
    /// it, or a button's own letter, with Alt or without.</summary>
    private bool Pressed(in Message message)
    {
        const int Left = 0x25, Right = 0x27, Up = 0x26;
        if (message.Number is Wm.Char or Wm.SystemChar)
        {
            return ByLetter((char)message.W);
        }
        if (message is { Number: Wm.KeyDown or Wm.KeyUp or Wm.SystemKeyDown or Wm.SystemKeyUp, W: VirtualKey.Alt })
        {
            Mark(message.Number is Wm.KeyDown or Wm.SystemKeyDown);
            return true;
        }
        if (message.Number is not (Wm.KeyDown or Wm.SystemKeyDown))
        {
            return false;
        }
        int at = Math.Max(0, buttons.FindIndex(each => each.Handle == Desk.Focus));
        switch ((int)message.W)
        {
            case VirtualKey.Tab:
                Go(at + (Desk.Mine.Input.Ask(VirtualKey.Shift) < 0 ? -1 : 1));
                return true;
            case Right or VirtualKey.Down:
                Go(at + 1);
                return true;
            case Left or Up:
                Go(at - 1);
                return true;
            case VirtualKey.Enter:
                Choose((int)buttons[at].Id);
                return true;
            case VirtualKey.Escape:
                Leave();
                return true;
            case >= 'A' and <= 'Z':
                return ByLetter((char)message.W);
            default:
                return false;
        }
    }

    private void Mark(bool letters)
    {
        if (MarksLetters != letters)
        {
            MarksLetters = letters;
            buttons.ForEach(each => Painter.Invalidate(each));
        }
    }

    private void Go(int to)
    {
        Window next = buttons[((to % buttons.Count) + buttons.Count) % buttons.Count];
        foreach (Window each in buttons)
        {
            Desk.Send(each, Bm.SetStyle, (nint)((each.Style & ~ButtonStyle.KindMask & 0xFFFF) | (each == next ? ButtonStyle.DefaultPush : ButtonStyle.Push)), 1);
        }
        current = next;
        Desk.FocusOn(next.Handle);
    }

    private bool ByLetter(char letter)
    {
        Window? named = buttons.Find(each => each.Text.IndexOf('&', StringComparison.Ordinal) is >= 0 and int mark && mark + 1 < each.Text.Length && char.ToUpperInvariant(each.Text[mark + 1]) == char.ToUpperInvariant(letter));
        if (named is not null)
        {
            Choose((int)named.Id);
        }
        return named is not null;
    }

    /// <summary>Escape and the frame's own close: a box with no Cancel stays until one of its buttons is chosen.</summary>
    private void Leave()
    {
        if (buttons.Exists(each => each.Id == Cancel))
        {
            End(Cancel);
        }
    }

    private void Choose(int id)
    {
        if (id != HelpAsked)
        {
            End(id);
            return;
        }
        const uint HelpMessage = 0x53;
        HelpFor asked = new() { Size = (uint)sizeof(HelpFor), OfWindow = 1, Id = HelpAsked, Window = Window.Handle, Mouse = KeysNow.At };
        if (owner is { Destroyed: false })
        {
            Desk.Send(owner, HelpMessage, 0, (nint)(&asked));
        }
    }

    /// <summary>HELPINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct HelpFor
    {
        public uint Size;
        public int OfWindow, Id;
        public nint Window, Context;
        public Point Mouse;
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const uint DefaultOf = Wm.User;
        const int HasDefault = 0x534B;
        switch (message)
        {
            case Wm.Activate when current is not null:
                Mark(letters: false);
                if ((w & 0xFFFF) != 0)
                {
                    Desk.FocusOn(current.Handle);
                }
                return 0;
            case Wm.Command:
                Choose((int)(w & 0xFFFF));
                return 0;
            case Wm.Close:
                Leave();
                return 0;
            case Wm.ColorStatic when IsDark && DeviceContext.Of(w) is { } drawn:
                drawn.State.TextColor = SKColors.White;
                return DarkGround;
            case Wm.ColorButton when IsDark:
                return DarkFootGround;
            case Wm.ColorStatic:
                return SystemColors.Brush(SystemColor.Window);
            case DefaultOf:
                int id = (int)(buttons.Find(each => (each.Style & ButtonStyle.KindMask) == ButtonStyle.DefaultPush) ?? buttons[0]).Id;
                return WindowKeeper.Pair(isPlain ? Ok : id, HasDefault);
            default:
                return null;
        }
    }

    /// <summary>The text's ground, and the buttons' below it.</summary>
    protected override void Draw(DeviceContext context)
    {
        const int AboveButtons = 6;
        int foot = buttons.Count == 0 ? Client.Height : Units(Units(buttons[0].Bounds.Top, 8, 13) - AboveButtons, 13, 8);
        Fill(new Rect(0, 0, Client.Width, foot), DarkPage, SystemColor.Window);
        Fill(new Rect(0, foot, Client.Width, Client.Height), DarkFoot, SystemColor.ButtonFace);

        void Fill(Rect area, GdiBrush dark, int light)
        {
            if ((IsDark ? dark : SystemColors.BrushOf(SystemColors.Brush(light))) is { } ground)
            {
                context.Fill(area, ground);
            }
        }
    }
}
