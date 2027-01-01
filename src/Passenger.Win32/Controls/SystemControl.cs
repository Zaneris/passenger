using SkiaSharp;

namespace Passenger.Win32;

/// <summary>One of the system's own controls: what its window class keeps of it, answers and draws. It draws in the font it is
/// given, on the ground its holder gives it (WM_CTLCOLOR), and what it does not answer the system does.</summary>
internal abstract unsafe class SystemControl(Window window)
{
    /// <summary>The version of the common controls these answer as: the themed ones.</summary>
    private const int Version = 6;

    private bool draws = true;

    public Window Window { get; } = window;

    protected nint FontHandle { get; private set; } = Stock.SystemHandle;

    protected virtual Face Face => (Handles.Of<GdiFont>(FontHandle) ?? Stock.System).Face;

    protected Rect Client => new(0, 0, Window.Client.Width, Window.Client.Height);

    /// <summary>The line round it where it has a sunken edge; null for the look before themes.</summary>
    protected virtual ControlEdge? Edge => null;

    /// <summary>Whether it is still a shown window while it is told not to draw itself, as those are that keep it for themselves.</summary>
    protected virtual bool KeepsShown => false;

    /// <summary>Whether a press on it gives it the keys.</summary>
    protected virtual bool TakesKeys => true;

    /// <summary>What a message comes to; null for one its class leaves to the system.</summary>
    protected abstract nint? Answer(uint message, nint w, nint l);

    protected abstract void Draw(DeviceContext context);

    protected virtual void FontChanged()
    {
    }

    /// <summary>Whether what is in it has tips of its own, each asked for as it comes up.</summary>
    protected virtual bool HasTips => false;

    /// <summary>Which of what is in it, by its number, a point is on; null for none.</summary>
    protected virtual nint? PartAt(Point at) => null;

    /// <summary>The tips a program gives it in place of its own.</summary>
    protected nint GivenTips { get; private set; }

    private ToolTips? tips;
    private nint? tipped;

    protected nint TakeTips(nint given)
    {
        if (tips is { Window.Destroyed: false } own)
        {
            WindowKeeper.Destroy(own.Window);
        }
        (GivenTips, tips) = (given, null);
        return 0;
    }

    /// <summary>What is in it went on under a mouse at rest, as by its wheel: a tip that shows is another part's then, and goes.</summary>
    protected void Slid()
    {
        if (tipped is not null && HasTips)
        {
            Point at = Desk.Mine.Input.At, corner = Window.ClientCorner;
            Tips(new Point(at.X - corner.X, at.Y - corner.Y));
        }
    }

    /// <summary>The mouse goes over it: another part of it has a tip of its own.</summary>
    private void Tips(Point at)
    {
        if (PartAt(at) is var part && part == tipped)
        {
            return;
        }
        tips ??= GivenTips == 0 ? ToolTips.For(Window) : null;
        tipped = part;
        ToolTips.Anew(Window, part);
    }

    private bool isBehind;

    /// <summary>What changed is seen to only once something is asked of it, or it is drawn: many changes one after another cost as much as one.</summary>
    protected void Later()
    {
        isBehind = true;
        Repaint();
    }

    /// <summary>Sees to what changed, before a message that may tell of it or need it.</summary>
    protected virtual void CatchUp()
    {
    }

    /// <summary>Whether a message is one of those that change it one after another, or needs nothing of what they changed.</summary>
    protected virtual bool Fills(uint message) => false;

    public nint Take(uint message, nint w, nint l)
    {
        if (isBehind && !Fills(message))
        {
            isBehind = false;
            CatchUp();
            isBehind = false;
        }
        switch (message)
        {
            case Wm.SetFont:
                FontHandle = w == 0 ? Stock.SystemHandle : w;
                FontChanged();
                Repaint();
                return 0;
            case Wm.GetFont:
                return FontHandle == Stock.SystemHandle ? 0 : FontHandle;
            case Wm.SetRedraw when KeepsShown:
                draws = w != 0;
                return 0;
            case Wm.Paint:
                Painting painting;
                nint context = w != 0 ? w : PaintCalls.BeginPaint(Window.Handle, &painting);
                try
                {
                    Drawn(context);
                }
                finally
                {
                    if (w == 0)
                    {
                        PaintCalls.EndPaint(Window.Handle, &painting);
                    }
                }
                return 0;
            case Wm.PrintClient:
                Drawn(w);
                return 0;
            case Wm.EraseBackground:
                return 1;
            case Wm.NcPaint when Edge is { } edge:
                Frames.Draw(Window, edge);
                return 0;
            case Wm.Print when Edge is { } edge:
                return DefaultProcedure.Print(Window, w, (uint)l, edge);
            case Wm.Enable:
                Repaint();
                return 0;
            case Wm.ThemeChanged:
                Painter.Invalidate(Window, frame: true);
                return 0;
            case Common.SetVersion or Common.GetVersion:
                return Version;
            case Wm.KeyDown when w == VirtualKey.F1:
                // No control has a use of its own for it.
                return DefaultProcedure.Answer(Window, message, w, l);
            case Wm.MouseMove when HasTips:
                Tips(new Point((short)l, (short)(l >> 16)));
                break;
            case Wm.MouseLeave:
                tipped = null;
                break;
            case Wm.Destroy when tips is { Window.Destroyed: false } own:
                WindowKeeper.Destroy(own.Window);
                break;
        }
        if (message is Wm.LeftButtonDown or Wm.LeftButtonDoubleClick && TakesKeys)
        {
            InputCalls.SetFocus(Window.Handle);
        }
        if (Answer(message, w, l) is { } answer)
        {
            return answer;
        }
        // A control's own message, or one every common control shares.
        if (message is (>= 0xB0 and <= 0xFF) or (>= 0x140 and <= 0x1FF) or (>= Wm.User and <= Common.LastOfAll))
        {
            Failures.Tell($"a control of the class {Window.Class.Name} does not know message 0x{message:X}");
        }
        return DefaultProcedure.Answer(Window, message, w, l);
    }

    private void Drawn(nint context)
    {
        if (draws && DeviceContext.Of(context) is { } held)
        {
            int saved = held.Save();
            held.State.Font = FontHandle;
            held.State.BackMode = DeviceContextState.Transparent;
            try
            {
                Draw(held);
            }
            finally
            {
                held.Restore(saved);
            }
        }
    }

    /// <summary>Has itself drawn again, all of it.</summary>
    protected void Repaint() => Painter.Invalidate(Window);

    protected void Tell(int what) => Desk.Notify(Window, what);

    /// <summary>The ground its holder gives it, which sets its text's color with it; a system color's where it gives none.</summary>
    protected GdiBrush Ground(DeviceContext context, uint message, int color) => Handles.Of<GdiBrush>(Desk.Tell(Window, message, context.Handle, Window.Handle)) ?? SystemColors.BrushOf(SystemColors.Brush(color))!;

    /// <summary>Has its holder draw a row of it, in a state besides being greyed (WM_DRAWITEM).</summary>
    protected void Ask(DeviceContext context, uint kind, int row, uint state, Rect at, nint data)
    {
        int saved = context.Save();
        DrawingItem asked = new()
        {
            Kind = kind, Id = (uint)Window.Id, Item = (uint)row, Action = OwnerDrawn.DrawEntire, State = state | (Window.IsEnabled ? 0 : OwnerDrawn.Disabled), Window = Window.Handle, Context = context.Handle, Area = at, Data = data,
        };
        Desk.Tell(Window, Wm.DrawItem, Window.Id, (nint)(&asked));
        context.Restore(saved);
    }

    /// <summary>Whether what the keys are at in it is marked: it has them, and the person uses the keys.</summary>
    protected bool MarksFocus => Desk.Focus == Window.Handle && (Window.Unmarked & Marks.Focus) == 0;

    /// <summary>Whether what it writes is read from the right, as the program says.</summary>
    protected uint ReadsAs => Window.HasExtended(ExtendedStyle.RightToLeft) ? TextFormat.FromRight : 0;

    /// <summary>How its words are drawn as to the letter that Alt goes by: marked only for who uses the keys.</summary>
    protected uint LettersAs => (Window.Unmarked & Marks.Letters) == 0 ? 0 : TextFormat.HidePrefix;

    /// <summary>What an owner that draws a row is told of the two.</summary>
    protected uint OwnersMarks => ((Window.Unmarked & Marks.Focus) == 0 ? 0 : OwnerDrawn.NoFocusMark) | ((Window.Unmarked & Marks.Letters) == 0 ? 0 : OwnerDrawn.NoLetters);

    /// <summary>The dotted line round what the keys are at, two pixels wide as Windows has it.</summary>
    protected static void MarkFocus(DeviceContext context, Rect at, SKColor? between = null) => context.Draw(canvas =>
    {
        Shapes.Dotted(canvas, at, between);
        Shapes.Dotted(canvas, new Rect(at.Left + 1, at.Top + 1, at.Right - 1, at.Bottom - 1), between);
    });

    /// <summary>Text in its font, laid out as DrawText does.</summary>
    protected void Write(DeviceContext context, string text, Rect area, uint format, SKColor? color = null, TabStops? stops = null)
    {
        SKColor before = context.State.TextColor;
        context.State.TextColor = color ?? before;
        new Lines(Face, text, area, format | ReadsAs, stops: stops).Draw(context);
        context.State.TextColor = before;
    }

    /// <summary>What a scroll bar goes through: how much there is, how much of that shows at once, and whether the bar stays where all of it shows.</summary>
    protected readonly record struct Extent(int Most, int Page, bool Kept = false)
    {
        public bool NeedsBar => Kept || Page < Most;

        /// <summary>A place to scroll to, held to what there is.</summary>
        public int Within(int place) => Math.Clamp(place, 0, Math.Max(0, Most - Page));
    }

    /// <summary>Decides both of its scroll bars at once. Each takes room from the other, and what it holds may stand otherwise in less room, so that one's coming makes the other needed and
    /// its going not: asked of what there is now, the two may take turns without end. So it begins with none, the one down comes first, and none that has come goes again.</summary>
    /// <param name="holds">What there is to go through in a room, across and down; null for a bar it never has.</param>
    /// <returns>The same for the room that is left.</returns>
    protected (Extent? Across, Extent? Down) Settle(Func<Size, (Extent? Across, Extent? Down)> holds)
    {
        const uint Both = Style.HorizontalScroll | Style.VerticalScroll;
        uint bars = 0;
        (Extent? Across, Extent? Down) held = holds(Left());
        // Down, across, and down once more, which the one across may have made needed.
        foreach (uint next in new[] { Style.VerticalScroll, Style.HorizontalScroll, Style.VerticalScroll })
        {
            if ((bars & next) == 0 && (next == Style.VerticalScroll ? held.Down : held.Across) is { NeedsBar: true })
            {
                bars |= next;
                held = holds(Left());
            }
        }
        if ((Window.Style & Both) != bars)
        {
            Window.Style = (Window.Style & ~Both) | bars;
            WindowKeeper.Reframe(Window);
        }
        return held;

        Size Left()
        {
            Rect inner = Frames.Inner(new Rect(0, 0, Window.Bounds.Width, Window.Bounds.Height), (Window.Style & ~Both) | bars, Window.ExtendedStyle);
            return new Size(inner.Width, inner.Height);
        }
    }

    /// <summary>Has a scroll bar show where it is scrolled to.</summary>
    protected void Scrolls(bool upright, Extent held, int position)
    {
        ScrollBar bar = Window.Bars[upright ? 1 : 0];
        (bar.Least, bar.Most, bar.Page, bar.Position, bar.Disabled) = (0, Math.Max(0, held.Most - 1), held.Page, position, held.Page >= held.Most);
        Window.FrameWaits |= Window.IsShown;
    }
}

/// <summary>The lines round a themed control with a sunken edge: its outer one, an inner one, and the outer one's foot, so many pixels high.</summary>
internal readonly record struct ControlEdge(uint Line, uint Inner, uint Foot, int FootHeight = 1);
