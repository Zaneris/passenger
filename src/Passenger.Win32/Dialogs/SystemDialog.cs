using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A dialog of the system's own that a program calls up with one function, as those for a color, a font or a printer are: a window like the
/// program's others with the system's controls in it, each by the number Windows gives it, so a hook of the program's finds them. It has the
/// thread's messages until a person has answered it, and a hook hears each before it does.</summary>
internal abstract unsafe class SystemDialog : SystemControl
{
    public const int Ok = 1, Cancel = 2, HelpAsked = 0x40E;

    protected const int Margin = 12, ButtonWidth = 80, ButtonHeight = 23, Between = 8, FieldHeight = 23;

    /// <summary>Styles every part has, those a person goes to by Tab, and the first of a group the arrows go through.</summary>
    protected const uint PartStyles = Style.Child | Style.Visible, TabStop = 0x10000, Group = 0x20000;

    private const uint InitDialog = 0x110;

    private static readonly GdiBrush DarkPage = new(new SKColor(0xFF202020)) { IsStock = true }, DarkField = new(new SKColor(0xFF2B2B2B)) { IsStock = true };
    private static readonly nint DarkGround = Handles.Add(DarkPage), DarkFieldGround = Handles.Add(DarkField);

    private readonly delegate* unmanaged<nint, uint, nint, nint, nint> hook;
    private readonly nint font;

    /// <summary>The structure the program asked with, which its hook is told of.</summary>
    private readonly nint asked;
    private nint last;
    private bool? answer;

    /// <summary>The window that waits for it, which takes nothing meanwhile.</summary>
    private Window? held;

    protected SystemDialog(Window window, Window? owner, nint asked, nint hook) : base(window)
    {
        const int Letters = -12;
        this.hook = (delegate* unmanaged<nint, uint, nint, nint, nint>)hook;
        (Owner, this.asked, IsDark) = (owner, asked, (owner ?? Desk.Of(Desk.Active))?.Top.IsDark == true);
        font = Handles.Add(new GdiFont(FontDescribed.Of("Segoe UI", Letters, 400, italic: false)));
        window.State = this;
        Marks.Start(window);
    }

    protected Window? Owner { get; }

    protected bool IsDark { get; }

    protected override bool TakesKeys => false;

    protected override Face Face => Handles.Of<GdiFont>(font)!.Face;

    protected SKColor Ink => IsDark ? new SKColor(DarkParts.Ink) : SystemColors.Of(SystemColor.WindowText);

    /// <summary>The window of one, with nothing in it yet and no size.</summary>
    protected static Window Frame(Window? owner, string title)
    {
        const uint Styles = Style.Popup | Style.Caption | Style.SystemMenu | Style.ClipSiblings | 0xC4, WindowEdge = 0x100;
        return Named("#32770", title, new Creating { Style = Styles, ExtendedStyle = ExtendedStyle.ControlParent | ExtendedStyle.DialogFrame | WindowEdge, Parent = owner?.Handle ?? 0 });
    }

    /// <summary>A window of one of the system's own classes.</summary>
    public static Window Named(string type, string text, Creating asked)
    {
        fixed (char* name = type, words = text)
        {
            asked.Class = name;
            asked.Name = words;
            return WindowKeeper.Create(Builtin.Classes[type], text, asked) ?? throw new InvalidOperationException($"no window of {type} could be made");
        }
    }

    protected void Fit(int width, int height) => Fit(Window, Owner, new Size(width, height));

    /// <summary>Gives a dialog's client area a size: as it is made, over the middle of a place, or of the screen its owner is on; about its own corner after.</summary>
    public static void Fit(Window dialog, Window? owner, Size client, Rect? over = null)
    {
        Rect whole = new(0, 0, client.Width, client.Height);
        WindowCalls.AdjustWindowRectEx(&whole, dialog.Style, 0, dialog.ExtendedStyle);
        Rect screen = Screen.All[Screen.IndexOf((dialog.IsVisible ? dialog : owner?.Top ?? dialog).Bounds)].Work, about = over ?? screen;
        int left = dialog.IsVisible ? dialog.Bounds.Left : about.Left + ((about.Width - whole.Width) / 2), top = dialog.IsVisible ? dialog.Bounds.Top : about.Top + ((about.Height - whole.Height) / 2);
        left = Math.Max(screen.Left, Math.Min(left, screen.Right - whole.Width));
        top = Math.Max(screen.Top, Math.Min(top, screen.Bottom - whole.Height));
        WindowKeeper.Put(dialog, 0, new Rect(left, top, left + whole.Width, top + whole.Height), Place.NoZOrder | Place.NoActivate);
    }

    protected Window Part(string type, string text, uint style, int id, Rect at, uint extended = 0)
    {
        Window part = Named(type, text, new Creating { Style = PartStyles | style, ExtendedStyle = ExtendedStyle.NoParentNotify | extended, Parent = Window.Handle, Menu = id, X = at.Left, Y = at.Top, Width = at.Width, Height = at.Height });
        if (IsDark)
        {
            part.Theme = DarkParts.ThemeOfControls;
            if (part.State is ComboBox combo)
            {
                combo.PassTheme();
            }
        }
        Desk.Send(part, Wm.SetFont, font);
        return part;
    }

    /// <summary>Words that say what stands under or beside them; their letter, with Alt, goes to what comes next.</summary>
    protected Window Label(string text, Rect at, int id = 0xFFFF, uint style = 0) => Part("Static", text, style, id, at);

    protected Window Button(string text, int id, Rect at, uint style = ButtonStyle.Push) => Part("Button", text, TabStop | style, id, at);

    /// <summary>The row at its foot, which ends it: OK and Cancel at its right end, and Help where a program has some, out of sight elsewhere.</summary>
    protected void Foot(int y, int end, int button, int helpAt, bool hasHelp)
    {
        Button(BoxWords.Of(BoxWords.Ok), Ok, new Rect(end - (2 * button) - Between, y, end - button - Between, y + ButtonHeight), ButtonStyle.DefaultPush | Group);
        Button(BoxWords.Of(BoxWords.Cancel), Cancel, new Rect(end - button, y, end, y + ButtonHeight));
        Button(BoxWords.Of(BoxWords.Help), HelpAsked, new Rect(helpAt, y, helpAt + button, y + ButtonHeight));
        Hide(HelpAsked, !hasHelp);
        Fit(end + Margin, y + ButtonHeight + Margin);
    }

    /// <summary>Has a part be out of sight and of reach, where it is asked to.</summary>
    protected void Hide(int id, bool isGone)
    {
        if (isGone && Item(id) is { } part)
        {
            WindowKeeper.Enable(part, false);
            WindowKeeper.Show(part, false);
        }
    }

    /// <summary>How wide words are drawn, without the mark of their letter.</summary>
    protected int Wide(string text) => Face.Width(text.Replace("&", string.Empty, StringComparison.Ordinal), kerned: true);

    /// <summary>The width that buttons of one row all have: Windows' own, or more where a language's words need it.</summary>
    protected int WidthOf(params string[] buttons)
    {
        const int BesideWords = 10;
        return Math.Max(ButtonWidth, buttons.Max(Wide) + (2 * BesideWords));
    }

    protected Window? Item(int id) => Window.Children.Find(child => child.Id == id);

    protected nint Send(int id, uint message, nint w = 0, nint l = 0) => Item(id) is { } part ? Desk.Send(part, message, w, l) : 0;

    /// <summary>What an item says; a combo box what its field does.</summary>
    protected string TextOf(int id)
    {
        char[] text = new char[Send(id, Wm.GetTextLength) + 1];
        fixed (char* into = text)
        {
            return new string(text, 0, (int)Send(id, Wm.GetText, text.Length, (nint)into));
        }
    }

    protected void Write(int id, string text)
    {
        fixed (char* words = text)
        {
            Send(id, Wm.SetText, 0, (nint)words);
        }
    }

    /// <summary>Gives a combo box its rows, in place of those it has.</summary>
    protected void Fill(int id, IEnumerable<string> rows)
    {
        Send(id, Cb.ResetContent);
        foreach (string row in rows)
        {
            fixed (char* text = row)
            {
                Send(id, Cb.AddString, 0, (nint)text);
            }
        }
    }

    /// <summary>Says why it can't be agreed to, and goes to what is to be put right.</summary>
    protected bool Refused(string why, int id)
    {
        const uint Warning = 0x30;
        MessageBox.Ask(Window.Handle, why, Window.Text, Warning);
        DialogKeys.Go(Window, Item(id)!);
        return false;
    }

    /// <summary>What the hook answers to a message; 0 where there is none.</summary>
    protected nint Hooked(uint message, nint w, nint l) => hook == null ? 0 : Desk.Call((nint)hook, Window.Handle, message, w, l);

    /// <summary>Shows it and has the thread's messages until it is answered: whether the person agreed. A quit meant for the program's own loop is left for that.</summary>
    protected bool Run(Window first)
    {
        const int ShownAsItself = 1;
        held = Owner is { IsEnabled: true } ? Owner : null;
        if (held is not null)
        {
            WindowKeeper.Enable(held, false);
        }
        if (Hooked(InitDialog, first.Handle, asked) != 0)
        {
            Desk.FocusOn(first.Handle);
        }
        last = Desk.Of(Desk.Focus) is { } chosen && chosen.IsUnder(Window) ? chosen.Handle : first.Handle;
        WindowCalls.ShowWindow(Window.Handle, ShownAsItself);
        Desk.FocusOn(last);
        while (answer is null && !Window.Destroyed)
        {
            Message message;
            if (MessageCalls.GetMessageW(&message, 0, 0, 0) == 0)
            {
                Desk.Mine.Quit((int)message.W);
                End(0);
            }
            else if (!DialogKeys.Take(Window, message))
            {
                MessageCalls.TranslateMessage(&message);
                MessageCalls.DispatchMessageW(&message);
            }
        }
        End(0);
        WindowKeeper.Destroy(Window);
        Handles.Remove(font);
        return answer == true;
    }

    /// <summary>EndDialog: answers in the person's place, 0 as Cancel does. It is out of sight at once, and gone once its loop hears of it.</summary>
    public void End(nint with)
    {
        answer ??= with != 0;
        if (held is not null)
        {
            WindowKeeper.Enable(held, true);
            held = null;
        }
        if (!Window.Destroyed)
        {
            WindowKeeper.Show(Window, false);
        }
    }

    /// <summary>What a person chose or changed: a part by its number and what it tells of itself.</summary>
    protected abstract void Heard(int id, int what);

    /// <summary>Whether what was chosen is taken as the person agrees.</summary>
    protected abstract bool Agrees();

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const uint HasDefault = 0x534B0000;
        if (Hooked(message, w, l) is not 0 and nint done)
        {
            return done;
        }
        switch (message)
        {
            case Wm.Activate when (w & 0xFFFF) == 0:
                last = Desk.Of(Desk.Focus) is { } left && left.IsUnder(Window) ? left.Handle : last;
                return 0;
            case Wm.Activate:
                Desk.FocusOn(last);
                return 0;
            case Wm.Close:
                Desk.Send(Window, Wm.Command, Cancel);
                return 0;
            case Wm.Command when (w & 0xFFFF) == Cancel:
                End(0);
                return 0;
            case Wm.Command when (w & 0xFFFF) == Ok:
                if (Agrees())
                {
                    End(1);
                }
                return 0;
            case Wm.Command when (w & 0xFFFF) == HelpAsked:
                Desk.Send(Owner ?? Window, MessageCalls.NumberOf("commdlg_help"), Window.Handle, asked);
                return 0;
            case Wm.Command:
                Heard((int)(w & 0xFFFF), (int)(w >> 16) & 0xFFFF);
                return 0;
            case DialogKeys.GetDefault:
                return (nint)HasDefault | Ok;
            case Wm.ColorStatic or Wm.ColorButton when IsDark && DeviceContext.Of(w) is { } drawn:
                drawn.State.TextColor = Ink;
                return DarkGround;
            case Wm.ColorEdit or Wm.ColorListBox when IsDark && DeviceContext.Of(w) is { } drawn:
                drawn.State.TextColor = Ink;
                return DarkFieldGround;
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context) => context.Fill(Client, IsDark ? DarkPage : SystemColors.BrushOf(SystemColors.Brush(SystemColor.ButtonFace))!);
}
