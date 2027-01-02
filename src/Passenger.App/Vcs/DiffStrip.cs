using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Rendering;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A change between two panes: its top and bottom on each, in the strip's coordinates, and its colour.</summary>
public readonly record struct DiffBand(int Index, double LeftTop, double LeftBottom, double RightTop, double RightBottom, ChangeMarkKind Kind);

/// <summary>The strip between two panes of a diff or a merge: each change a band from its lines on the left to its lines
/// on the right, tinted by its kind, with the button whose arrow takes it (pointing away from the icons' side) and beside
/// it the one whose X ignores it, or whose plus stages it and minus unstages it, while what made the strip allows them,
/// each named by its tip, which names the keys of the action doing its work at the caret where one does. Only the changes
/// in view are read and have buttons (<see cref="InView"/>), so a diff of thousands scrolls as lightly as one of a few;
/// <see cref="Refresh"/> follows a scroll or a change of the bands. It takes no press but on its buttons, so a drag
/// anywhere else on it moves the divider it stands over (<see cref="DiffLines.Divide"/>).</summary>
public sealed class DiffStrip : Control, ICustomHitTest
{
    private const double IconSize = 9;

    /// <summary>How far round its icon a button takes the pointer.</summary>
    private const double Reach = 3;

    /// <summary>How far from the icons' end the second icon stands.</summary>
    private const double FarOffset = 18;

    /// <summary>How far past the strip's top or foot a band may stand and still have its icon or button in it.</summary>
    private const double Beyond = 2 * IconSize;

    /// <summary>A band's two buttons, the arrow's and the one beside it (the X, or the stage button).</summary>
    private static readonly bool[] Ignoring = [false, true];

    private readonly Func<IEnumerable<DiffBand>> bands;
    private readonly MergeSide iconSide;
    private readonly CodeEditor pane;
    private readonly Func<bool> takes;
    private readonly bool ignores;
    private readonly Func<DiffBand, bool, (Words Words, Words? Keys)> tip;
    private readonly Action<DiffBand, bool, KeyModifiers> pressed;
    private readonly string? arrowAction;
    private readonly Func<DiffBand, bool?>? staged;
    private readonly string? stageAction;
    private readonly List<BandButton> buttons = [];

    /// <param name="iconSide">The side whose end has the icons, the arrow pointing away from it; <paramref name="pane"/> is its pane.</param>
    /// <param name="tip">What a change's arrow (false) or other button (true) does, and the keys that do it at the caret.</param>
    /// <param name="pressed">A click on a change's arrow (false) or other button (true), with the keys held.</param>
    /// <param name="staged">In place of the X, a stage button: whether the index holds the change (a minus), or null for none.</param>
    /// <param name="arrowAction">The action doing an arrow's work at the caret, whose keys its tip names; <paramref name="stageAction"/> a stage button's.</param>
    public DiffStrip(Func<IEnumerable<DiffBand>> bands, MergeSide iconSide, CodeEditor pane, Func<bool> takes, bool ignores,
        Func<DiffBand, bool, (Words Words, Words? Keys)> tip, Action<DiffBand, bool, KeyModifiers> pressed,
        string? arrowAction = null, Func<DiffBand, bool?>? staged = null, string? stageAction = null)
    {
        this.arrowAction = arrowAction;
        this.staged = staged;
        this.stageAction = stageAction;
        this.bands = bands;
        this.iconSide = iconSide;
        this.pane = pane;
        this.takes = takes;
        this.ignores = ignores;
        this.tip = tip;
        this.pressed = pressed;
        ClipToBounds = true;
        SizeChanged += (_, _) => Place();
        // Its colours are the theme's as it draws, so a change of theme draws it again.
        Tokens.Follow(this, InvalidateVisual);
    }

    public bool HitTest(Point point) => false;

    /// <summary>The bands drawn again and their buttons put beside them, after a scroll or a change of the bands.</summary>
    public void Refresh()
    {
        InvalidateVisual();
        Place();
    }

    /// <summary>The bands of <paramref name="count"/> changes, each made by <paramref name="band"/> in order down both
    /// panes, that stand in the strip now: the first found by halving, the rest read until they pass its foot, so a scroll
    /// reads the changes in view alone, however many the diff has and however its lines wrap.</summary>
    public IEnumerable<DiffBand> InView(int count, Func<int, DiffBand> band)
    {
        double foot = Bounds.Height + Beyond;
        for (int i = Sorted.FirstAtOrAfter(count, band, static (made, at) => Lowest(made(at)), -Beyond); i < count; i++)
        {
            DiffBand shown = band(i);
            if (Math.Min(shown.LeftTop, shown.RightTop) > foot)
            {
                yield break;
            }
            yield return shown;
        }
    }

    /// <summary>Where a band's lower end stands, on whichever pane it reaches further down.</summary>
    private static double Lowest(DiffBand band) => Math.Max(band.LeftBottom, band.RightBottom);

    /// <summary>Each band in view, tinted and edged in its change's colour: closed at the panes' edges only while its arrow
    /// is drawn in it, as a band one line high each side is otherwise an empty box.</summary>
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Tokens.Brush(this, TokenKeys.Editor_Background), new Rect(Bounds.Size));
        double width = Bounds.Width;
        bool boxed = takes();
        foreach (DiffBand band in bands())
        {
            if (Math.Max(band.LeftBottom, band.RightBottom) < -IconSize || Math.Min(band.LeftTop, band.RightTop) > Bounds.Height + IconSize)
            {
                continue;
            }
            (string tint, string edge) = Colours(band.Kind);
            Pen pen = new(Tokens.Brush(this, edge), 1);
            context.DrawGeometry(Tokens.Brush(this, tint), boxed ? pen : null, Shape(band, width));
            if (boxed)
            {
                continue;
            }
            StreamGeometry edges = new();
            using (StreamGeometryContext path = edges.Open())
            {
                path.BeginFigure(new Point(0, band.LeftTop), false);
                path.CubicBezierTo(new Point(width / 2, band.LeftTop), new Point(width / 2, band.RightTop), new Point(width, band.RightTop));
                path.EndFigure(false);
                path.BeginFigure(new Point(0, band.LeftBottom), false);
                path.CubicBezierTo(new Point(width / 2, band.LeftBottom), new Point(width / 2, band.RightBottom), new Point(width, band.RightBottom));
                path.EndFigure(false);
            }
            context.DrawGeometry(null, pen, edges);
        }
    }

    /// <summary>A band as it is drawn across a strip <paramref name="width"/> wide, each edge curving from one pane's
    /// lines to the other's.</summary>
    public static Geometry Shape(DiffBand band, double width)
    {
        StreamGeometry shape = new();
        using StreamGeometryContext path = shape.Open();
        path.BeginFigure(new Point(0, band.LeftTop), true);
        path.CubicBezierTo(new Point(width / 2, band.LeftTop), new Point(width / 2, band.RightTop), new Point(width, band.RightTop));
        path.LineTo(new Point(width, band.RightBottom));
        path.CubicBezierTo(new Point(width / 2, band.RightBottom), new Point(width / 2, band.LeftBottom), new Point(0, band.LeftBottom));
        path.EndFigure(true);
        return shape;
    }

    /// <summary>The band of the change of <paramref name="index"/> while it stands in the strip.</summary>
    public DiffBand? BandOf(int index) => bands().Where(b => b.Index == index).Select(b => (DiffBand?)b).FirstOrDefault();

    /// <summary>A change's tint and its edge's colour, which its icons are drawn in.</summary>
    private static (string Tint, string Edge) Colours(ChangeMarkKind kind) => kind switch
    {
        ChangeMarkKind.Conflict => (TokenKeys.Diff_Conflict, TokenKeys.Vcs_Conflict),
        ChangeMarkKind.Added => (TokenKeys.Diff_Added, TokenKeys.Vcs_Added),
        ChangeMarkKind.Deleted => (TokenKeys.Diff_Deleted, TokenKeys.Vcs_Deleted),
        _ => (TokenKeys.Diff_Modified, TokenKeys.Vcs_Modified),
    };

    /// <summary>Where the change of <paramref name="index"/> has its arrow or X, or null while it has none or stands out of
    /// the strip (<see cref="InView"/>).</summary>
    public Rect? Icon(int index, bool ignore) =>
        bands().Where(b => b.Index == index).Select(b => Icon(b, ignore)).FirstOrDefault();

    /// <summary>A band's arrow or X (or stage button) beside its first line at the icons' end, the arrow nearest the pane
    /// and the other after it: on one line, moved down or up only as far as keeps both whole inside the band where it
    /// curves from one pane's lines to the other's, else each as far as keeps it whole.</summary>
    private Rect? Icon(DiffBand band, bool ignore)
    {
        if (!Shows(band, ignore))
        {
            return null;
        }
        (double top, double bottom) = iconSide == MergeSide.Left ? (band.LeftTop, band.LeftBottom) : (band.RightTop, band.RightBottom);
        double y = top + Math.Min(pane.LineHeight / 2, Math.Max((IconSize / 2) + 1, (bottom - top) / 2));
        (double Over, double Under) own = Room(band, ignore);
        (double Over, double Under) other = Shows(band, !ignore) ? Room(band, !ignore) : own;
        (double over, double under) = (Math.Max(own.Over, other.Over), Math.Min(own.Under, other.Under));
        if (over > under)
        {
            (over, under) = own;
        }
        if (over <= under)
        {
            y = Math.Clamp(y, over, under);
        }
        return new Rect(XOf(ignore), y - (IconSize / 2), IconSize, IconSize);
    }

    private bool Shows(DiffBand band, bool ignore) => ignore ? ignores || staged?.Invoke(band) is not null : takes();

    /// <summary>Where the arrow's (false) or other icon's left side stands.</summary>
    private double XOf(bool ignore)
    {
        double offset = ignore ? FarOffset : 4;
        return iconSide == MergeSide.Left ? offset : Bounds.Width - offset - IconSize;
    }

    /// <summary>Between which heights an icon's middle may stand with the icon whole inside the band over its own stretch
    /// of the strip's width.</summary>
    private (double Over, double Under) Room(DiffBand band, bool ignore)
    {
        double x = XOf(ignore);
        double over = Math.Max(EdgeAt(band.LeftTop, band.RightTop, x), EdgeAt(band.LeftTop, band.RightTop, x + IconSize));
        double under = Math.Min(EdgeAt(band.LeftBottom, band.RightBottom, x), EdgeAt(band.LeftBottom, band.RightBottom, x + IconSize));
        return (over + (IconSize / 2) + 1, under - (IconSize / 2) - 1);
    }

    /// <summary>The height at <paramref name="x"/> of a band's edge drawn from <paramref name="left"/> to
    /// <paramref name="right"/> as <see cref="Shape"/> curves it, whose x rises with the curve's parameter.</summary>
    private double EdgeAt(double left, double right, double x)
    {
        double width = Bounds.Width;
        if (width <= 0 || left == right)
        {
            return left;
        }
        (double low, double high) = (0.0, 1.0);
        for (int step = 0; step < 24; step++)
        {
            double t = (low + high) / 2;
            if (width * ((1.5 * t * (1 - t)) + (t * t * t)) < x)
            {
                low = t;
            }
            else
            {
                high = t;
            }
        }
        double at = (low + high) / 2;
        return left + ((right - left) * ((3 * at * at) - (2 * at * at * at)));
    }

    /// <summary>What one of the strip's buttons says it does to the change it stands beside, its keys left out; null for any other
    /// button.</summary>
    public Words? SaidBy(Button button) => buttons.FirstOrDefault(each => each.Button == button)?.Said;

    /// <summary>A button beside each icon in view, the buttons made once and taken again by whichever change stands where
    /// each goes.</summary>
    private void Place()
    {
        int used = 0;
        double height = Bounds.Height;
        foreach (DiffBand band in bands())
        {
            foreach (bool ignore in Ignoring)
            {
                if (Icon(band, ignore) is not { } icon || icon.Bottom + Reach < 0 || icon.Top - Reach > height)
                {
                    continue;
                }
                BandButton button = used < buttons.Count ? buttons[used] : Made();
                used++;
                int mark = !ignore ? (iconSide == MergeSide.Left ? 1 : -1) : staged?.Invoke(band) is not { } held ? 0 : held ? BandGlyph.Minus : BandGlyph.Plus;
                button.Show(band, ignore, mark, Colours(band.Kind).Edge, icon.Inflate(Reach), tip, ignore ? stageAction : arrowAction);
            }
        }
        for (int i = used; i < buttons.Count; i++)
        {
            buttons[i].Button.IsVisible = false;
        }
        InvalidateArrange();
    }

    private BandButton Made()
    {
        BandButton made = new(IconSize, Reach, pressed);
        LogicalChildren.Add(made.Button);
        VisualChildren.Add(made.Button);
        buttons.Add(made);
        return made;
    }

    /// <summary>Its size is what holds it gives it, whatever its buttons'.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (BandButton button in buttons)
        {
            button.Button.Measure(button.At.Size);
        }
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (BandButton button in buttons)
        {
            button.Button.Arrange(button.At);
        }
        return finalSize;
    }

    /// <summary>A button of the changes in view: the arrow or X of whichever change it stands beside, which a click takes or
    /// ignores with the keys held as it is let go.</summary>
    private sealed class BandButton
    {
        private readonly BandGlyph glyph;
        private DiffBand band;
        private KeyModifiers held;

        public BandButton(double size, double reach, Action<DiffBand, bool, KeyModifiers> pressed)
        {
            glyph = new BandGlyph { Width = size, Height = size };
            // Named for the change it stands beside as it is shown; as tall as the change's line, not a bar's.
            Button = ToolButtons.Of(glyph, string.Empty);
            Button.Width = Button.Height = size + (2 * reach);
            Button.MinHeight = 0;
            Button.AddHandler(InputElement.PointerReleasedEvent, (_, e) => held = e.KeyModifiers, RoutingStrategies.Tunnel);
            Button.Click += (_, _) =>
            {
                KeyModifiers keys = held;
                held = KeyModifiers.None;
                pressed(band, Ignore, keys);
            };
        }

        public Button Button { get; }

        /// <summary>The change it stands beside, by its place among the changes; -1 before it stands beside one.</summary>
        public int Index { get; private set; } = -1;

        public bool Ignore { get; private set; }

        /// <summary>What it is drawn as (<see cref="BandGlyph"/>).</summary>
        public int Mark { get; private set; }

        /// <summary>What it does to that change.</summary>
        public Words? Said { get; private set; }

        /// <summary>Where it stands in the strip.</summary>
        public Rect At { get; private set; }

        /// <summary>Stands beside a change's icon at <paramref name="at"/> drawn as <paramref name="mark"/> says, named for
        /// that change and drawn in its colour, its tip naming <paramref name="action"/>'s keys where it does that action's work.</summary>
        public void Show(DiffBand shown, bool ignore, int mark, string edge, Rect at, Func<DiffBand, bool, (Words Words, Words? Keys)> tip, string? action)
        {
            band = shown;
            if (Index != shown.Index || Ignore != ignore || Mark != mark)
            {
                Index = shown.Index;
                Ignore = ignore;
                Mark = mark;
                (Words words, Words? keys) = tip(shown, ignore);
                Said = words;
                if (action is not null)
                {
                    ActionTips.Set(Button, action, words);
                }
                else
                {
                    ToolButtons.Tip(Button, words, keys);
                }
            }
            glyph.Show(mark, edge);
            At = at;
            Button.IsVisible = true;
        }
    }

    /// <summary>A band button's icon in its change's colour: ">>" from the left, "<<" from the right (the lines toward the
    /// other pane), the X, or the stage button's plus or minus.</summary>
    private sealed class BandGlyph : Control
    {
        public const int Plus = 2;
        public const int Minus = 3;

        /// <summary>Which way the arrow points, 1 rightward and -1 leftward; 0 for the X, <see cref="Plus"/> or <see cref="Minus"/>.</summary>
        private int pointing;
        private string edge = TokenKeys.Vcs_Modified;

        public BandGlyph() => Tokens.Follow(this, InvalidateVisual);

        public void Show(int toward, string colour)
        {
            if (toward != pointing || colour != edge)
            {
                pointing = toward;
                edge = colour;
                InvalidateVisual();
            }
        }

        public override void Render(DrawingContext context)
        {
            Pen pen = new(Tokens.Brush(this, edge), 1.6, lineCap: PenLineCap.Round);
            Rect icon = new(Bounds.Size);
            if (pointing == 0)
            {
                Rect x = icon.Deflate(1);
                context.DrawLine(pen, x.TopLeft, x.BottomRight);
                context.DrawLine(pen, x.TopRight, x.BottomLeft);
                return;
            }
            if (pointing is Plus or Minus)
            {
                context.DrawLine(pen, new Point(icon.X, icon.Center.Y), new Point(icon.Right, icon.Center.Y));
                if (pointing == Plus)
                {
                    context.DrawLine(pen, new Point(icon.Center.X, icon.Y), new Point(icon.Center.X, icon.Bottom));
                }
                return;
            }
            for (int k = 0; k < 2; k++)
            {
                double x = pointing > 0 ? icon.X + (k * 4.5) : icon.Right - (k * 4.5);
                context.DrawLine(pen, new Point(x, icon.Y), new Point(x + (pointing * 4), icon.Center.Y));
                context.DrawLine(pen, new Point(x + (pointing * 4), icon.Center.Y), new Point(x, icon.Bottom));
            }
        }
    }
}
