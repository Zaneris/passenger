using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A dialog of tasks (TaskDialogIndirect), laid out as Windows does (<see cref="TaskLayout"/>): it has the thread's messages until a person has answered it, tells the
/// program of all that is done in it, and becomes another page, or grows, as the program says.</summary>
internal sealed unsafe partial class TaskDialog : SystemControl
{
    /// <summary>What it is told (TDM_).</summary>
    private const uint GoOnTo = 0x465, ClickButton = 0x466, SetEndless = 0x467, SetBarState = 0x468, SetBarRange = 0x469, SetBarPosition = 0x46A, RunEndless = 0x46B, SetWords = 0x46C, ClickChoice = 0x46E, EnableButton = 0x46F,
        EnableChoice = 0x470, ClickTick = 0x471, ChangeWords = 0x472, SetShieldOf = 0x473, SetIcon = 0x474;

    /// <summary>What it tells (TDN_).</summary>
    private const int Created = 0, WentOn = 1, ButtonClicked = 2, LinkClicked = 3, Ticked = 4, Destroyed = 5, ChoiceClicked = 6, Constructed = 7, TickClicked = 8, HelpAsked = 9, ToggleClicked = 10;

    /// <summary>The numbers of the parts that are no button of the program's, which are past any of its own a message carries.</summary>
    private const int ToggleId = 0xFFF0, TickId = 0xFFF1, Unnamed = 0xFFFF, FirstChoice = 0xE000;

    private const int Cancel = SystemDialog.Cancel, Help = 9, TickMark = 5;

    private const uint TabStop = 0x10000, Group = 0x20000;

    private static readonly GdiBrush DarkPage = new(new SKColor(0xFF2B2B2B)) { IsStock = true }, DarkFoot = new(new SKColor(0xFF202020)) { IsStock = true };
    private static readonly nint DarkGround = Handles.Add(DarkPage), DarkFootGround = Handles.Add(DarkFoot);

    private readonly nint font;
    private readonly Window? owner;
    private TaskPage page;
    private TaskLayout layout;
    private TaskWords? title, text, more, foot;
    private Window? bar, tick;
    private TaskToggle? toggle;
    private nint last;

    /// <summary>The button Enter presses from what is none itself.</summary>
    private int enters;

    private int? answer;

    private TaskDialog(Window window, Window? owner, TaskPage page, nint font) : base(window)
    {
        (this.owner, this.page, this.font, IsDark) = (owner, page, font, (owner ?? Desk.Of(Desk.Active))?.Top.IsDark == true);
        window.State = this;
        Marks.Start(window);
        layout = Fill();
    }

    public bool IsDark { get; }

    /// <summary>What it says, as a reader hears it with the button that has the keys.</summary>
    public string Said => string.Join(' ', new[] { page.Heading, page.Text, page.IsOpen ? page.More : string.Empty, page.Foot }.Where(words => words.Length > 0).Select(words => TaskWords.Plain(words).ReplaceLineEndings(" ")));

    protected override bool TakesKeys => false;

    protected override Face Face => TaskLayout.Body;

    /// <summary>Shows one and waits: the button that ended it, the choice made, and whether its box was ticked.</summary>
    public static (int Button, int Choice, bool IsTicked) Ask(TaskPage page)
    {
        const uint Styles = Style.Popup | Style.Caption | Style.ClipSiblings | 0x02000000 | 0x284, WindowEdge = 0x100, HasMinimize = 0x20000;
        const int Letters = -12, ShownAsItself = 1, Every = 200;
        Window? owner = Desk.Of(page.Owner);
        nint font = Handles.Add(new GdiFont(FontDescribed.Of("Segoe UI", Letters, 400, italic: false)));
        bool mayBeLeft = page.Has(TaskPage.MayBeLeft) || page.Buttons.Any(each => each.Id == Cancel);
        uint styles = Styles | (mayBeLeft ? Style.SystemMenu : 0) | (page.Has(TaskPage.MayBeSmall) && owner is null ? HasMinimize | Style.SystemMenu : 0);
        uint extended = ExtendedStyle.ControlParent | ExtendedStyle.DialogFrame | WindowEdge | (page.Has(TaskPage.FromRight) ? ExtendedStyle.RightToLeft : 0);
        Window window = SystemDialog.Named("#32770", page.Title ?? Path.GetFileName(Environment.ProcessPath) ?? string.Empty, new Creating { Style = styles, ExtendedStyle = extended, Parent = page.Owner });
        TaskDialog dialog = new(window, owner, page, font);
        SystemDialog.Fit(window, owner, dialog.ClientSize, page.Has(TaskPage.OverItsOwner) ? owner?.Top.Bounds : null);
        page.Tell(window.Handle, Constructed);
        page.Tell(window.Handle, Created);
        Window? held = owner is { IsEnabled: true } ? owner : null;
        if (held is not null)
        {
            WindowKeeper.Enable(held, false);
        }
        if (dialog.answer is null)
        {
            WindowCalls.ShowWindow(window.Handle, ShownAsItself);
            Desk.FocusOn(dialog.last);
            if (Desk.Of(dialog.last) is { } first)
            {
                dialog.Show(first);
            }
            if (page.Has(TaskPage.Ticks))
            {
                MessageCalls.SetTimer(window.Handle, 1, Every, 0);
            }
            dialog.Run();
        }
        if (held is not null)
        {
            WindowKeeper.Enable(held, true);
        }
        if (!window.Destroyed)
        {
            WindowKeeper.Destroy(window);
        }
        dialog.page.Tell(window.Handle, Destroyed);
        Handles.Remove(font);
        return (dialog.answer ?? Cancel, dialog.page.Chosen, dialog.page.HasTick);
    }

    private void Run()
    {
        while (answer is null && !Window.Destroyed)
        {
            Message message;
            if (MessageCalls.GetMessageW(&message, 0, 0, 0) == 0)
            {
                Desk.Mine.Quit((int)message.W);
                answer = Cancel;
            }
            else if (!DialogKeys.Take(Window, message))
            {
                MessageCalls.TranslateMessage(&message);
                MessageCalls.DispatchMessageW(&message);
            }
        }
    }

    /// <summary>Makes the parts of the page there is now, in the order Tab goes through them, and has them stand.</summary>
    private TaskLayout Fill()
    {
        const uint Endless = 8;
        foreach (Window part in Window.Children.ToArray())
        {
            WindowKeeper.Destroy(part);
        }
        (title, text, more, foot, bar, tick, toggle, scroller, scrolled) = (null, null, null, null, null, null, null, null, 0);
        title = Words(page.Heading, TaskLayout.Heading, () => new SKColor(page.Bar?.Ink ?? (IsDark ? 0xFF99C8FF : 0xFF003399)), hasLinks: false);
        title.Under = context => DrawColor(context, layout.Title.Left, layout.Title.Top);
        text = Words(page.Text, TaskLayout.Body, Ink, page.Has(TaskPage.HasLinks));
        more = page.Has(TaskPage.ExpandsFoot) ? null : Words(page.More, TaskLayout.Body, Ink, page.Has(TaskPage.HasLinks));
        if (page.Has(TaskPage.HasBar) || page.Has(TaskPage.HasEndlessBar))
        {
            bar = Part("msctls_progress32", string.Empty, page.Has(TaskPage.HasEndlessBar) ? Endless : 0, Unnamed);
        }
        for (int i = 0; i < page.Choices.Length; i++)
        {
            TaskPage.Choice choice = page.Choices[i];
            Window made = Part("Button", choice.Text, ButtonStyle.AutoRadio | ButtonStyle.Multiline | ButtonStyle.Top | (i == 0 ? Group : 0) | (choice.Id == page.Chosen || (page.Chosen == 0 && i == 0) ? TabStop : 0), FirstChoice + i);
            Desk.Send(made, Bm.SetCheck, choice.Id == page.Chosen ? 1 : 0);
        }
        TaskPage.Choice[] all = [.. page.Links, .. page.Buttons];
        enters = all.Any(each => each.Id == page.Default) ? page.Default : all[0].Id;
        Array.ForEach(page.Links, each => MakeButton(each, isLink: true));
        if (page.More.Length > 0)
        {
            Window made = Part("Static", string.Empty, TabStop | Group, ToggleId);
            made.State = toggle = new TaskToggle(made, () => IsDark);
            toggle.Say(page.IsOpen, page.IsOpen ? page.LessWords : page.MoreWords);
        }
        if (page.Tick.Length > 0)
        {
            tick = Part("Static", page.Tick, ButtonStyle.AutoCheckBox | ButtonStyle.Multiline | TabStop | Group, TickId);
            tick.State = new PushButton(tick) { Begins = new Point(TaskToggle.WordsAt, TickMark) };
            Desk.Send(tick, Wm.SetFont, font);
            Desk.Send(tick, Bm.SetCheck, page.HasTick ? 1 : 0);
        }
        Array.ForEach(page.Buttons, each => MakeButton(each, isLink: false));
        foot = Words(page.Foot, TaskLayout.Body, Ink, page.Has(TaskPage.HasLinks));
        more ??= Words(page.More, TaskLayout.Body, Ink, page.Has(TaskPage.HasLinks));
        return Place(layout = LayOut());

        SKColor Ink() => IsDark ? SKColors.White : SystemColors.Of(SystemColor.WindowText);
    }

    private void MakeButton(TaskPage.Choice asked, bool isLink)
    {
        bool isDefault = asked.Id == enters;
        (string words, string note) = isLink ? asked.Parts : (asked.Text, string.Empty);
        uint kind = isLink ? ButtonStyle.Multiline | (isDefault ? ButtonStyle.DefaultLink : ButtonStyle.Link) : isDefault ? ButtonStyle.DefaultPush : ButtonStyle.Push;
        Window made = Part("Button", words, kind | TabStop | Group, asked.Id);
        fixed (char* under = note)
        {
            Desk.Send(made, PushButton.SetNote, 0, note.Length == 0 ? 0 : (nint)under);
        }
        last = isDefault ? made.Handle : last;
    }

    private TaskWords Words(string words, Face face, Func<SKColor> ink, bool hasLinks)
    {
        Window made = Part("Static", string.Empty, 0, Unnamed);
        TaskWords part = new(made, face, ink, hasLinks) { Pressed = leads => { fixed (char* to = leads) { page.Tell(Window.Handle, LinkClicked, 0, (nint)to); } } };
        made.State = part;
        part.Say(words);
        return part;
    }

    private Window Part(string type, string words, uint style, int id)
    {
        Window part = SystemDialog.Named(type, words, new Creating { Style = Style.Child | Style.Visible | style, ExtendedStyle = ExtendedStyle.NoParentNotify | (page.Has(TaskPage.FromRight) ? ExtendedStyle.RightToLeft : 0), Parent = Window.Handle, Menu = id });
        part.Theme = IsDark ? DarkParts.ThemeOfControls : null;
        Desk.Send(part, Wm.SetFont, font);
        return part;
    }

    /// <summary>Has every part stand where the layout has it, what has no place out of sight.</summary>
    private TaskLayout Place(TaskLayout at)
    {
        // As far as it scrolls now: one grown shorter is scrolled less far, or not at all.
        scrolled = Math.Clamp(scrolled, 0, isCut ? at.Size.Height - Roof : 0);
        Put(title?.Window, at.Title);
        Put(text?.Window, at.Text);
        Put(more?.Window, at.More);
        Put(foot?.Window, at.Foot);
        Put(bar, at.Bar);
        Put(tick, at.Tick);
        Put(toggle?.Window, at.Toggle);
        for (int i = 0; i < page.Choices.Length; i++)
        {
            Put(Item(FirstChoice + i), at.Choices[i]);
        }
        for (int i = 0; i < page.Links.Length; i++)
        {
            Put(Item(page.Links[i].Id), at.Links[i]);
        }
        for (int i = 0; i < page.Buttons.Length; i++)
        {
            Put(Item(page.Buttons[i].Id), at.Buttons[i]);
        }
        PlaceBar(at.Size);
        Repaint();
        return at;

        void Put(Window? part, Rect place)
        {
            if (part is not null)
            {
                WindowKeeper.Put(part, 0, place.Offset(0, -scrolled), Passenger.Win32.Place.NoZOrder | Passenger.Win32.Place.NoActivate);
                WindowKeeper.Show(part, place.Width > 0 && place.Height > 0);
            }
        }
    }

    /// <summary>Lays the page out anew after a change, never narrower than it was, its corner where it is.</summary>
    private void Again()
    {
        layout = Place(LayOut(ClientSize.Width));
        SystemDialog.Fit(Window, owner, ClientSize);
    }

    private Window? Item(int id) => Window.Children.Find(part => part.Id == id);

    /// <summary>A button pressed, by the person or the program: it ends the dialog unless the program says no. Help never does.</summary>
    private void Press(int id)
    {
        if (answer is not null || page.Tell(Window.Handle, ButtonClicked, id) != 0)
        {
            return;
        }
        if (id == Help && page.Buttons.Any(each => each is { Id: Help, IsCommon: true }))
        {
            page.Tell(Window.Handle, HelpAsked);
            return;
        }
        answer = id;
        WindowKeeper.Show(Window, false);
    }

    /// <summary>Escape and the frame's own close, where it may be left without an answer.</summary>
    private void Leave()
    {
        if (page.Has(TaskPage.MayBeLeft) || page.Buttons.Any(each => each is { Id: Cancel, IsEnabled: true }))
        {
            Press(Cancel);
        }
    }

    /// <summary>An arrow: to the nearest part that way, and nowhere where there is none; among the choices to the chosen one, where one is.</summary>
    public void Step(int key)
    {
        if (Desk.Of(Desk.Focus) is not { } from || from.Parent != Window)
        {
            return;
        }
        Marks.Show(Window, Marks.Focus);
        bool isDown = key == VirtualKey.Down, isAcross = key is VirtualKey.Left or VirtualKey.Right, isOnward = isAcross ? key == VirtualKey.Right != page.Has(TaskPage.FromRight) : isDown;
        (int begins, int ends) = Along(from.Bounds, isAcross);
        (int top, int bottom) = Along(from.Bounds, !isAcross);
        Window? to = Window.Children.Where(each => each != from && each is { IsVisible: true, IsEnabled: true, State: PushButton or TaskToggle or TaskWords { HasLinks: true } })
            .Select(each => (each, Way: Along(each.Bounds, isAcross), Beside: Along(each.Bounds, !isAcross)))
            .Where(each => (isOnward ? each.Way.From >= ends : each.Way.To <= begins) && each.Beside.From < bottom && each.Beside.To > top)
            .OrderBy(each => isOnward ? each.Way.From - ends : begins - each.Way.To).ThenBy(each => Math.Abs(each.Beside.From + each.Beside.To - top - bottom)).Select(each => each.each).FirstOrDefault();
        if (to is { Id: >= FirstChoice } && to.Id < FirstChoice + page.Choices.Length && !(from.Id >= FirstChoice && from.Id < FirstChoice + page.Choices.Length))
        {
            to = Window.Children.Find(each => each.Id >= FirstChoice && each.Id < FirstChoice + page.Choices.Length && Desk.Send(each, Bm.GetCheck) != 0) ?? to;
        }
        if (to is not null)
        {
            DialogKeys.Go(Window, to);
        }

        static (int From, int To) Along(Rect place, bool isAcross) => isAcross ? (place.Left, place.Right) : (place.Top, place.Bottom);
    }

    private void Open(bool isOpen)
    {
        page.IsOpen = isOpen;
        toggle?.Say(isOpen, isOpen ? page.LessWords : page.MoreWords);
        Again();
        page.Tell(Window.Handle, ToggleClicked, isOpen ? 1 : 0);
    }

    private void Heard(int id)
    {
        switch (id)
        {
            case ToggleId:
                Open(!page.IsOpen);
                break;
            case TickId:
                page.HasTick = Desk.Send(tick!, Bm.GetCheck) != 0;
                page.Tell(Window.Handle, TickClicked, page.HasTick ? 1 : 0);
                break;
            case >= FirstChoice when id - FirstChoice < page.Choices.Length:
                int chosen = page.Choices[id - FirstChoice].Id;
                if (Desk.Send(Item(id)!, Bm.GetCheck) == 0)
                {
                    // The keys came to it, which chooses it.
                    Desk.Send(Item(id)!, Bm.Click);
                }
                else if (chosen != page.Chosen)
                {
                    page.Chosen = chosen;
                    page.Tell(Window.Handle, ChoiceClicked, chosen);
                }
                break;
            case Cancel:
                Leave();
                break;
            default:
                if (page.Links.Concat(page.Buttons).Any(each => each.Id == id && each.IsEnabled))
                {
                    Press(id);
                }
                break;
        }
    }

    /// <summary>The words of an element (TDE_) as the program changes them; the dialog grows for them where it is to.</summary>
    private void Change(int element, string words, bool isLaidAnew)
    {
        switch (element)
        {
            case 0:
                page.Text = words;
                text?.Say(words);
                break;
            case 1:
                page.More = words;
                more?.Say(words);
                break;
            case 2:
                page.Foot = words;
                foot?.Say(words);
                break;
            case 3:
                page.Heading = words;
                title?.Say(words);
                break;
        }
        if (isLaidAnew)
        {
            Again();
        }
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const uint HasDefault = 0x534B0000;
        switch (message)
        {
            case Wm.Activate when (w & 0xFFFF) == 0:
                last = Desk.Of(Desk.Focus) is { } left && left.IsUnder(Window) ? left.Handle : last;
                return 0;
            case Wm.Activate:
                Desk.FocusOn(last);
                return 0;
            case Wm.Close:
                Leave();
                return 0;
            case Wm.Help:
                page.Tell(Window.Handle, HelpAsked);
                // The window it belongs to hears of it too.
                return owner is { Destroyed: false } ? Desk.Send(owner, message, w, l) : 1;
            case Wm.Command:
                Heard((int)(w & 0xFFFF));
                return 0;
            case Wm.VerticalScroll:
                ScrollBy((int)w & 0xFFFF, (int)(w >> 16) & 0xFFFF);
                return 0;
            case Wm.MouseWheel:
                Turn((short)(w >> 16));
                return 0;
            case Wm.Timer:
                page.Tell(Window.Handle, Ticked, (nint)Ticks.Now);
                return 0;
            case DialogKeys.GetDefault:
                return (nint)HasDefault | (nint)enters;
            case Wm.ColorStatic or Wm.ColorButton:
                bool isFoot = Desk.Of(l) is { } part && layout.Lines.Count > 0 && part.Bounds.Top + scrolled >= layout.Lines[0];
                if (IsDark && DeviceContext.Of(w) is { } drawn)
                {
                    drawn.State.TextColor = SKColors.White;
                    return isFoot ? DarkFootGround : DarkGround;
                }
                return SystemColors.Brush(isFoot ? SystemColor.ButtonFace : SystemColor.Window);
            default:
                return Told(message, w, l);
        }
    }

    private nint? Told(uint message, nint w, nint l)
    {
        switch (message)
        {
            case GoOnTo:
                if (TaskPage.Of((byte*)l) is not { } next)
                {
                    return Results.InvalidArgument;
                }
                page = next;
                layout = Fill();
                SystemDialog.Fit(Window, owner, ClientSize);
                page.Tell(Window.Handle, Constructed);
                page.Tell(Window.Handle, WentOn);
                Desk.FocusOn(last);
                return 0;
            case ClickButton:
                Press((int)w);
                return 0;
            case SetBarState or SetBarRange or SetBarPosition or SetEndless or RunEndless when bar is not null:
                return Bar(message, w, l);
            case SetWords or ChangeWords:
                Change((int)w, l == 0 ? string.Empty : new string((char*)l), message == SetWords);
                return 1;
            case ClickChoice when Array.FindIndex(page.Choices, each => each.Id == (int)w) is >= 0 and int at:
                Desk.Send(Item(FirstChoice + at)!, Bm.Click);
                return 0;
            case EnableButton or EnableChoice:
                Enable((int)w, l != 0, message == EnableChoice);
                return 0;
            case ClickTick when tick is not null:
                Desk.Send(tick, Bm.SetCheck, w != 0 ? 1 : 0);
                Heard(TickId);
                if (l != 0)
                {
                    DialogKeys.Go(Window, tick);
                }
                return 0;
            case SetShieldOf when page.Links.Concat(page.Buttons).FirstOrDefault(each => each.Id == (int)w) is { } shielded:
                shielded.HasShield = l != 0;
                Desk.Send(Item(shielded.Id)!, PushButton.SetShield, 0, l);
                Again();
                return 0;
            case SetIcon:
                (page.Icon, page.FootIcon) = w == 0 ? (l, page.FootIcon) : (page.Icon, l);
                Again();
                return 0;
            default:
                return null;
        }
    }

    private void Enable(int id, bool isOn, bool isChoice)
    {
        TaskPage.Choice[] all = isChoice ? page.Choices : [.. page.Links, .. page.Buttons];
        int at = Array.FindIndex(all, each => each.Id == id);
        if (at >= 0 && Item(isChoice ? FirstChoice + at : id) is { } part)
        {
            all[at].IsEnabled = isOn;
            bool hadKeys = Desk.Focus == part.Handle || last == part.Handle;
            WindowKeeper.Enable(part, isOn);
            TaskPage.Choice? next = isOn || isChoice ? null : Array.Find(all, each => each.IsEnabled);
            enters = next is not null && enters == id ? next.Id : enters;
            if (hadKeys && next is not null && Item(next.Id) is { } goesTo)
            {
                DialogKeys.Go(Window, goesTo);
                last = goesTo.Handle;
            }
        }
    }

    private nint Bar(uint message, nint w, nint l)
    {
        const uint Endless = 8;
        switch (message)
        {
            case SetBarState:
                return Desk.Send(bar!, Common.ProgressSetState, w);
            case SetBarRange:
                return Desk.Send(bar!, Common.ProgressSetRange, l & 0xFFFF, (l >> 16) & 0xFFFF);
            case SetBarPosition:
                return Desk.Send(bar!, Common.ProgressSetPos, w);
            case SetEndless:
                bar!.Style = w != 0 ? bar.Style | Endless : bar.Style & ~Endless;
                Painter.Invalidate(bar);
                return 1;
            default:
                return Desk.Send(bar!, Common.ProgressSetMarquee, w, l);
        }
    }

    /// <summary>Draws the bar of color behind the heading, seen from a place in it; whether there is one.</summary>
    private bool DrawColor(DeviceContext context, int x, int y)
    {
        if (page.Bar is not { } color || layout.Color is not { } place)
        {
            return false;
        }
        using SKShader shader = SKShader.CreateLinearGradient(new SKPoint(-x, 0), new SKPoint(place.Width - x, 0), [new SKColor(color.From), new SKColor(color.To)], SKShaderTileMode.Clamp);
        using SKPaint paint = new() { Shader = shader };
        context.Draw(canvas => canvas.DrawRect(new SKRect(-x, -y, place.Width - x, place.Bottom - y), paint));
        return true;
    }

    protected override void Draw(DeviceContext context)
    {
        const uint Line = 0xFFDFDFDF, LineDark = 0xFF3A3A3A;
        // The foot's own line stands a dot lower than the foot begins; each under it has a light one along it.
        int ends = layout.Lines.Count > 0 ? layout.Lines[0] + 1 - scrolled : Client.Height;
        Ground(new Rect(0, 0, Client.Width, ends), DarkPage, SystemColor.Window);
        Ground(new Rect(0, ends, Client.Width, Client.Height), DarkFoot, SystemColor.ButtonFace);
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            int at = i == 0 ? ends : layout.Lines[i] - scrolled;
            context.Fill(new Rect(0, at, Client.Width, at + 1), new SKColor(IsDark ? LineDark : Line));
            if (i > 0 && !IsDark)
            {
                context.Fill(new Rect(0, at + 1, Client.Width, at + 2), SKColors.White);
            }
        }
        DrawColor(context, 0, scrolled);
        page.MainPicture?.Draw(context, layout.Icon.Offset(0, -scrolled));
        if (layout.FootIcon.Width > 0)
        {
            page.FootPicture?.Draw(context, layout.FootIcon.Offset(0, -scrolled));
        }

        void Ground(Rect area, GdiBrush dark, int light)
        {
            if ((IsDark ? dark : SystemColors.BrushOf(SystemColors.Brush(light))) is { } ground)
            {
                context.Fill(area, ground);
            }
        }
    }
}
