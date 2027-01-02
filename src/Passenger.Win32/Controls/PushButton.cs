using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A button of the system's own drawing: one pressed, a link that does something, a check box, a radio button, or the frame round a group.</summary>
internal sealed partial class PushButton(Window window) : SystemControl(window)
{
    private const string Theme = "BUTTON";

    private const int Glyph = 13;

    private const nint Off = 0, On = 1, Between = 2;

    private nint mark;
    private nint picture;
    private bool isPressed;

    private uint Kind => Window.Style & ButtonStyle.KindMask;

    private bool IsMarked => Kind is ButtonStyle.CheckBox or ButtonStyle.AutoCheckBox or ButtonStyle.ThreeState or ButtonStyle.AutoThreeState || IsRadio;

    private bool IsRadio => Kind is ButtonStyle.Radio or ButtonStyle.AutoRadio;

    protected override bool TakesKeys => Kind != ButtonStyle.Group;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const int Clicked = 0, PressedTwice = 5, Pushed = 4;
        switch (message)
        {
            case Wm.GetDialogCode:
                return Kind switch
                {
                    ButtonStyle.Push or ButtonStyle.Link => DialogCode.Button | DialogCode.OtherButton, ButtonStyle.DefaultPush or ButtonStyle.DefaultLink => DialogCode.Button | DialogCode.DefaultButton, ButtonStyle.Radio or ButtonStyle.AutoRadio => DialogCode.Button | DialogCode.Radio,
                    ButtonStyle.Group => DialogCode.Label, _ => DialogCode.Button,
                };
            case Wm.NcHitTest when Kind == ButtonStyle.Group:
                return Hit.Transparent;
            case Wm.SetText:
                DefaultProcedure.Answer(Window, message, w, l);
                Repaint();
                return 1;
            case Bm.GetCheck:
                return mark;
            case Bm.SetCheck:
                mark = w;
                Repaint();
                return 0;
            case Bm.GetState:
                return mark | (isPressed ? Pushed : 0);
            case Bm.SetState:
                isPressed = w != 0;
                Repaint();
                return 0;
            case Bm.SetStyle:
                Window.Style = (Window.Style & ~0xFFFFu) | ((uint)w & 0xFFFF);
                Repaint();
                return 0;
            case Bm.GetImage:
                return picture;
            case Bm.SetImage:
                nint before = picture;
                picture = l;
                Repaint();
                return before;
            case Wm.LeftButtonDoubleClick when IsRadio:
                // Chosen by the first press already.
                Tell(PressedTwice);
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick when Kind != ButtonStyle.Group:
                Desk.CaptureBy(Window.Handle);
                Press(true);
                return 0;
            case Wm.MouseMove when Desk.Capture == Window.Handle:
                Press(Client.Holds(new Point((short)l, (short)(l >> 16))));
                return 0;
            case Wm.LeftButtonUp when Desk.Capture == Window.Handle:
                bool chosen = isPressed;
                Desk.CaptureBy(0);
                return chosen ? Answer(Bm.Click, 0, 0) : 0;
            case Wm.CaptureChanged:
                Press(false);
                return 0;
            case Wm.KeyDown when w == VirtualKey.Space:
                Press(true);
                return 0;
            case Wm.KeyUp when w == VirtualKey.Space && isPressed:
                Press(false);
                return Answer(Bm.Click, 0, 0);
            case Wm.KillFocus when isPressed && Desk.Capture != Window.Handle:
                // Held down by the space bar as the keys go on: it does what it does all the same.
                Press(false);
                Answer(Bm.Click, 0, 0);
                return null;
            case Wm.SetFocus or Wm.KillFocus:
                Repaint();
                if (message == Wm.SetFocus && IsRadio && mark == Off && InputCalls.GetKeyState(VirtualKey.LeftButton) >= 0)
                {
                    // The keys come to one that isn't chosen as if to choose it.
                    Tell(Clicked);
                }
                return null;
            case Bm.Click:
                mark = Kind switch { ButtonStyle.AutoCheckBox => mark == Off ? On : Off, ButtonStyle.AutoThreeState => (mark + 1) % (Between + 1), ButtonStyle.AutoRadio => On, _ => mark };
                if (Kind == ButtonStyle.AutoRadio)
                {
                    LeaveOthers();
                }
                Repaint();
                Tell(Clicked);
                return 0;
            default:
                return Linked(message, w, l);
        }
    }

    /// <summary>Takes the mark from the others of its group, and the place Tab goes to with it.</summary>
    private void LeaveOthers()
    {
        const uint TabStop = 0x10000;
        foreach (Window each in DialogKeys.GroupOf(Desk.SiblingsOf(Window), Window).Where(each => each.State is PushButton { Kind: ButtonStyle.AutoRadio }))
        {
            each.Style = each == Window ? each.Style | TabStop : each.Style & ~TabStop;
            if (each != Window)
            {
                Desk.Send(each, Bm.SetCheck, Off);
            }
        }
    }

    private void Press(bool pressed)
    {
        if (isPressed != pressed)
        {
            isPressed = pressed;
            Repaint();
        }
    }

    protected override unsafe void Draw(DeviceContext context)
    {
        if (Kind == ButtonStyle.OwnerDrawn)
        {
            DrawingItem asked = new() { Kind = 4, Id = (uint)Window.Id, Action = OwnerDrawn.DrawEntire, State = Window.IsEnabled ? 0 : OwnerDrawn.Disabled, Window = Window.Handle, Context = context.Handle, Area = Client };
            Desk.Tell(Window, Wm.DrawItem, Window.Id, (nint)(&asked));
            return;
        }
        context.Fill(Client, Ground(context, Kind is ButtonStyle.Push or ButtonStyle.DefaultPush ? Wm.ColorButton : Wm.ColorStatic, SystemColor.ButtonFace));
        SKColor ink = Window.IsEnabled ? context.State.TextColor : SystemColors.Of(SystemColor.GrayText);
        if (Kind == ButtonStyle.Group)
        {
            DrawGroup(context, ink);
        }
        else if (IsLink)
        {
            DrawLink(context);
        }
        else if (IsMarked && !Window.Has(ButtonStyle.LikePush))
        {
            DrawMarked(context, ink);
        }
        else
        {
            DrawPush(context, Window.IsEnabled ? SystemColors.Of(SystemColor.ButtonText) : ink);
        }
    }

    /// <summary>How its words stand, from its style: across as it asks or its kind does, down in the middle where it asks nothing.</summary>
    private uint FormatOf(uint across)
    {
        uint asked = Window.Style & ButtonStyle.Center;
        uint format = (asked switch { ButtonStyle.Left => 0, ButtonStyle.Right => TextFormat.Right, ButtonStyle.Center => TextFormat.Center, _ => across }) | LettersAs;
        return Window.Has(ButtonStyle.Multiline) ? format | TextFormat.WordBreak : format | TextFormat.SingleLine;
    }

    /// <summary>The place its words take in a box: as wide as it is, as high as they are, where its style puts them.</summary>
    private Rect PlaceOf(Rect box, uint format)
    {
        int height = Math.Min(box.Height, new Lines(Face, Window.Text, box, format | TextFormat.CalculateOnly).Height);
        int top = (Window.Style & ButtonStyle.Middle) switch { ButtonStyle.Top => box.Top, ButtonStyle.Bottom => box.Bottom - height, _ => box.Top + ((box.Height - height) / 2) };
        return new Rect(box.Left, top, box.Right, top + height);
    }

    private void DrawPush(DeviceContext context, SKColor ink)
    {
        const int Part = 1, Pressed = 3, Disabled = 4, Default = 5, Edge = 3;
        int state = !Window.IsEnabled ? Disabled : isPressed || mark != Off ? Pressed : Kind == ButtonStyle.DefaultPush ? Default : 1;
        context.Draw(canvas => PartDrawing.Draw(canvas, Theme, Part, state, Client, Window.HasDarkTheme));
        ink = !Window.HasDarkTheme ? ink : new SKColor(Window.IsEnabled ? DarkParts.ButtonInk : DarkParts.OffInk);
        uint format = FormatOf(TextFormat.Center);
        Rect within = new(Edge, Edge, Client.Width - Edge, Client.Height - Edge);
        Rect place = PlaceOf(within, format);
        if (hasShield)
        {
            // Beside its words, in the middle with them.
            int wide = Math.Min(within.Width - ShieldRoom, new Lines(Face, Window.Text, within, format | TextFormat.CalculateOnly).WordsWidth), from = within.Left + ((within.Width - wide - ShieldRoom) / 2);
            DrawShield(context, from, (Client.Height - ShieldSize) / 2);
            (place, format) = (place with { Left = from + ShieldRoom }, format & ~TextFormat.Center);
        }
        Write(context, Window.Text, place, format, ink);
        if (MarksFocus)
        {
            MarkFocus(context, within);
        }
    }

    /// <summary>Where the words of a box to tick begin, for one that stands in line with others, its mark before their first line; null for as every other does.</summary>
    public Point? Begins { get; init; }

    private void DrawMarked(DeviceContext context, SKColor ink)
    {
        const int RadioPart = 2, CheckPart = 3, Gap = 3, Aside = 3, StatesOfEach = 4, Pressed = 2, Disabled = 3;
        bool right = Window.Has(ButtonStyle.MarkAtRight);
        int state = 1 + ((int)mark * StatesOfEach) + (!Window.IsEnabled ? Disabled : isPressed ? Pressed : 0);
        int left = right ? Client.Width - Glyph : Begins is null ? 0 : Aside;
        int top = Begins?.Y ?? (Window.Style & ButtonStyle.Middle) switch { ButtonStyle.Top => 1, ButtonStyle.Bottom => Client.Height - Glyph - 1, _ => (Client.Height - Glyph) / 2 };
        context.Draw(canvas => PartDrawing.Draw(canvas, Theme, IsRadio ? RadioPart : CheckPart, state, new Rect(left, top, left + Glyph, top + Glyph), Window.HasDarkTheme));
        uint format = FormatOf(0);
        Rect box = right ? new Rect(0, 0, left - Gap, Client.Height) : new Rect(Begins?.X ?? Glyph + Gap, Begins is { } begins ? begins.Y : 0, Client.Width, Client.Height);
        Rect place = PlaceOf(box, format);
        Write(context, Window.Text, place, format, ink);
        if (MarksFocus && Window.Text.Length > 0)
        {
            int wide = Math.Min(box.Width, new Lines(Face, Window.Text, box, format | TextFormat.CalculateOnly).WordsWidth);
            int from = (format & TextFormat.Right) != 0 ? place.Right - wide : (format & TextFormat.Center) != 0 ? place.Left + ((box.Width - wide) / 2) : place.Left;
            MarkFocus(context, new Rect(Math.Max(0, from - 1), Math.Max(0, place.Top - 1), Math.Min(Client.Width, from + wide + 1), Math.Min(Client.Height, place.Bottom + 1)));
        }
    }

    private void DrawGroup(DeviceContext context, SKColor ink)
    {
        const int Part = 4, TextAt = 9, Beside = 2;
        int width = Face.Width(Window.Text, kerned: true);
        Rect frame = new(0, Face.Height / 2, Client.Width, Client.Height - 1);
        GdiBrush ground = Ground(context, Wm.ColorStatic, SystemColor.ButtonFace);
        context.Draw(canvas => PartDrawing.Draw(canvas, Theme, Part, 1, frame, Window.HasDarkTheme));
        if (width > 0)
        {
            context.Fill(new Rect(TextAt - Beside, 0, TextAt + width + Beside, Face.Height), ground);
            Write(context, Window.Text, new Rect(TextAt, 0, Client.Width, Face.Height), TextFormat.SingleLine | LettersAs, ink);
        }
    }
}
