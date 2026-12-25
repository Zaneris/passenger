using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The gutter: the host's columns left of the line numbers, the numbers, the host's columns right of them and the
/// folds' chevrons against the code. The numbers keep a margin each side (<see cref="GutterPadLeft"/>,
/// <see cref="GutterPadRight"/>) that the columns beside them take first. A press on the gutter is offered to each column
/// in turn, left to right, and one none takes is the host's (<see cref="GutterClicked"/>); a column draws only the lines on
/// screen, the outermost first, so one reaching into its neighbour nearer the numbers is drawn over it.</summary>
public sealed partial class CodeEditor
{
    private IReadOnlyList<IGutterColumn> leftColumns = [];
    private IReadOnlyList<IGutterColumn> rightColumns = [];

    /// <summary>The room left and right of the numbers, as the columns there last measured themselves.</summary>
    private (double Left, double Right) columnRoom = (GutterPadLeft, GutterPadRight);

    private GutterFrame? gutterFrame;
    private LineTints? lineTints;

    /// <summary>Over the rows, the host's control standing in the gutter beside a line (<see cref="Stand"/>): a layer of its
    /// own, so the control's coming, moving and going lays out it alone and draws no row again.</summary>
    private readonly Canvas standing = new();
    private (Control Control, IGutterColumn Column, int Line)? stands;

    /// <summary>The column a press was taken to drag by, while it drags.</summary>
    private IGutterColumn? dragging;

    /// <summary>The brushes the columns draw with, by token: the look's own, by which a change is told, and its immutable
    /// copy, drawn with.</summary>
    private readonly Dictionary<string, (IBrush Found, IBrush Drawn)> gutterBrushes = [];
    private readonly Dictionary<(string Key, double Scale, bool Bold), TextRunProperties> gutterRuns = [];
    private readonly Dictionary<(string Key, double Thickness, PenLineCap Cap, PenLineJoin Join), IPen> gutterPens = [];
    private readonly Dictionary<Color, IBrush> gutterColours = [];
    private readonly FrameKept<(string Text, string Key, double Scale, bool Bold), TextLine> gutterLabels = new();

    /// <summary>The face the columns' texts are laid out in (its family, size and ligatures) and how many there have been:
    /// a column's font is another only as the face changes, whatever else a new look changes.</summary>
    private (Typeface Face, double Size, bool Ligatures, int Count) gutterFace;

    /// <summary>How many texts the columns have had laid out to measure them: what a new face costs them.</summary>
    public long GutterLabelsMeasured { get; private set; }

    /// <summary>Sets the host's columns: those left of the numbers, outermost first, and those right of them, nearest first.</summary>
    public void SetGutterColumns(IReadOnlyList<IGutterColumn> left, IReadOnlyList<IGutterColumn> right)
    {
        foreach (IGutterColumn column in Columns())
        {
            column.Changed -= OnColumnChanged;
        }
        leftColumns = left;
        rightColumns = right;
        foreach (IGutterColumn column in Columns())
        {
            column.Changed += OnColumnChanged;
        }
        MeasureColumns();
        InvalidateArrange();
        Redraw();
    }

    /// <summary>Every column, left to right.</summary>
    private IEnumerable<IGutterColumn> Columns() => leftColumns.Concat(rightColumns);

    private void OnColumnChanged(object? sender, EventArgs e)
    {
        if (MeasureColumns())
        {
            InvalidateArrange();
        }
        Redraw();
    }

    /// <summary>Measures the columns at the font in force: whether the room they take changed.</summary>
    private bool MeasureColumns()
    {
        GutterFont font = GutterFontNow();
        double left = 0;
        double right = 0;
        for (int i = 0; i < leftColumns.Count; i++)
        {
            left += leftColumns[i].Width(font);
        }
        for (int i = 0; i < rightColumns.Count; i++)
        {
            right += rightColumns[i].Width(font);
        }
        (double Left, double Right) room = (Math.Max(GutterPadLeft, left), Math.Max(GutterPadRight, right));
        if (room == columnRoom)
        {
            return false;
        }
        columnRoom = room;
        return true;
    }

    /// <summary>A column's strip: its left edge, in the editor's coordinates, and its width.</summary>
    internal (double Left, double Width) StripOf(IGutterColumn target)
    {
        GutterFont font = GutterFontNow();
        return In(leftColumns, columnRoom.Left, font, target) ?? In(rightColumns, NumbersRight + columnRoom.Right, font, target) ?? (0, 0);

        // The columns of a side laid from its right edge leftward.
        static (double Left, double Width)? In(IReadOnlyList<IGutterColumn> columns, double x, GutterFont font, IGutterColumn target)
        {
            for (int i = columns.Count - 1; i >= 0; i--)
            {
                double width = columns[i].Width(font);
                x -= width;
                if (columns[i] == target)
                {
                    return (x, width);
                }
            }
            return null;
        }
    }

    /// <summary>Offers a press to the columns from the <paramref name="from"/>th, left to right, until one takes it: whether
    /// one did. One taken to drag holds the pointer until it lets go.</summary>
    private bool PressColumns(GutterClick click, IPointer? pointer, int from = 0)
    {
        int index = 0;
        foreach (IGutterColumn column in Columns())
        {
            if (index++ < from)
            {
                continue;
            }
            (double left, double width) = StripOf(column);
            switch (column.Press(new GutterPress(click, click.Position.X - left, width)))
            {
                case GutterAnswer.Taken:
                    return true;
                case GutterAnswer.Dragging:
                    dragging = column;
                    drag = new Drag(DragMode.Gutter, click.Line, click.Position);
                    pointer?.Capture(this);
                    HeldDrag.Begin(this, () =>
                    {
                        (dragging, drag) = (null, default);
                        column.Abandon();
                        Redraw();
                    });
                    return true;
            }
        }
        return false;
    }

    /// <summary>The drag a column took let go: one that came to nothing is the click it began as, which the columns after it
    /// and then the host hear.</summary>
    private void DropColumn(IGutterColumn column, KeyModifiers modifiers, Point at)
    {
        dragging = null;
        GutterClick click = new(drag.Anchor, modifiers, at, Context: false);
        (double left, double width) = StripOf(column);
        bool done = column.Drop(new GutterPress(click, at.X - left, width));
        Redraw();
        if (!done && !PressColumns(click, null, Columns().TakeWhile(c => c != column).Count() + 1))
        {
            GutterClicked?.Invoke(this, click);
        }
    }

    /// <summary>Stands a host's control over a column's strip beside a line's first row (from zero), as wide as the strip and as
    /// tall as the row, moved with it as the text scrolls; hidden with no line. One control at a time; a
    /// pointer over it asks for no card of the gutter's.</summary>
    public void Stand(Control control, IGutterColumn column, int? line)
    {
        stands = line is { } at ? (control, column, at) : null;
        if (line is not null && control.Parent != standing)
        {
            standing.Children.Clear();
            standing.Children.Add(control);
        }
        if (stands is null)
        {
            control.IsVisible = false;
            return;
        }
        PlaceStanding();
    }

    /// <summary>The standing control put where its line's first row stands now, hidden where a fold hides the line.</summary>
    private void PlaceStanding()
    {
        if (stands is not { } stand)
        {
            return;
        }
        (double left, double width) = StripOf(stand.Column);
        bool shown = ShowsNumbers && width > 0 && stand.Line < document.Snapshot.LineCount && !IsHidden(stand.Line);
        if (shown)
        {
            (stand.Control.Width, stand.Control.Height) = (width, metrics.LineHeight);
            Canvas.SetLeft(stand.Control, left);
            Canvas.SetTop(stand.Control, TopOf(stand.Line) - scroll.Y);
        }
        stand.Control.IsVisible = shown;
    }

    internal double GutterTopOf(int line) => TopOf(line) - gutterTop;

    internal double GutterBottomOf(int line) => BottomOf(line) - gutterTop;

    internal bool GutterHides(int line) => IsHidden(line);

    private void RefreshNumberHover()
    {
        if (HoveredNumberLine() != frameHoveredNumberLine)
        {
            RequestFrame();
        }
    }

    private int HoveredNumberLine()
    {
        if (!ShowsNumbers || drag.Mode != DragMode.None || pointer is not { } at
            || at.X < columnRoom.Left || at.X >= NumbersRight || at.Y < 0 || at.Y >= Bounds.Height)
        {
            return -1;
        }
        (int line, int row) = Rows.LineOfRow(RowAtY(at.Y));
        return row == 0 && line < document.Snapshot.LineCount ? line : -1;
    }

    /// <summary>A token's brush in the look in force, immutable, kept until the look changes; transparent for one the look
    /// lacks.</summary>
    internal IBrush GutterBrush(string key)
    {
        if (!gutterBrushes.TryGetValue(key, out (IBrush Found, IBrush Drawn) brush))
        {
            IBrush found = Tokens.Brush(this, key);
            gutterBrushes[key] = brush = (found, found.ToImmutable());
        }
        return brush.Drawn;
    }

    /// <summary>A pen of a token's brush in the look in force, kept until the look changes, immutable as a frame keeps it.</summary>
    internal IPen GutterPen(string key, double thickness, PenLineCap cap, PenLineJoin join)
    {
        if (!gutterPens.TryGetValue((key, thickness, cap, join), out IPen? pen))
        {
            gutterPens[(key, thickness, cap, join)] = pen = new ImmutablePen((IImmutableBrush)GutterBrush(key).ToImmutable(), thickness, lineCap: cap, lineJoin: join);
        }
        return pen;
    }

    /// <summary>A colour's brush, kept for the colours the screen shows, a few hundred at most.</summary>
    internal IBrush GutterColour(Color colour)
    {
        if (!gutterColours.TryGetValue(colour, out IBrush? brush))
        {
            if (gutterColours.Count >= 256)
            {
                gutterColours.Clear();
            }
            gutterColours[colour] = brush = new ImmutableSolidColorBrush(colour);
        }
        return brush;
    }


    /// <summary>Whether a brush the columns drew with is another in the resources now (a colour scheme laid over them).</summary>
    private bool GutterBrushesChanged()
    {
        foreach ((string key, (IBrush found, IBrush _)) in gutterBrushes)
        {
            if (!ReferenceEquals(Tokens.Brush(this, key), found))
            {
                return true;
            }
        }
        return false;
    }

    internal TextLine GutterLabel(string text, string key, double scale, bool bold) =>
        gutterLabels.TryGet((text, key, scale, bold), out TextLine? label) ? label : gutterLabels.Add((text, key, scale, bold), Format(text, [], GutterRun(key, scale, bold)));

    private TextRunProperties GutterRun(string key, double scale, bool bold)
    {
        if (!gutterRuns.TryGetValue((key, scale, bold), out TextRunProperties? run))
        {
            IBrush brush = GutterBrush(key);
            gutterRuns[(key, scale, bold)] = run = scale == 1 && !bold ? RunWith(brush)
                : new GenericTextRunProperties(new Typeface(FontFamily, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), FontSize * scale,
                    foregroundBrush: brush, fontFeatures: ligatures ? null : NoLigatures);
        }
        return run;
    }

    /// <summary>Lets go of the brushes, runs and labels the columns drew with, and measures them again, for a new look or font.</summary>
    private void ForgetGutterLook()
    {
        gutterBrushes.Clear();
        gutterRuns.Clear();
        gutterPens.Clear();
        gutterFrame?.ForgetShapes();
        gutterLabels.Clear();
        if (!gutterFace.Face.Equals(Typeface) || gutterFace.Size != FontSize || gutterFace.Ligatures != ligatures)
        {
            gutterFace = (Typeface, FontSize, ligatures, gutterFace.Count + 1);
        }
        MeasureColumns();
    }

    /// <summary>The font in force as the columns are asked their widths by it.</summary>
    private GutterFont GutterFontNow() => new(metrics.CharWidth, metrics.LineHeight, this, gutterFace.Count);

    /// <summary>How wide a label of the columns' draws in the editor's font, laid out as <see cref="GutterLabel"/> lays it.</summary>
    internal double GutterLabelWidth(string text)
    {
        GutterLabelsMeasured++;
        using TextLine line = Format(text, [], numberRuns.Other);
        return line.WidthIncludingTrailingWhitespace;
    }

    /// <summary>The tints the columns lay behind the lines on screen, asked for once a frame.</summary>
    private LineTints TintsOf(int first, int last)
    {
        LineTints tints = lineTints ??= new LineTints(this);
        tints.Begin(first, last);
        if (ShowsNumbers && last >= first)
        {
            for (int i = 0; i < leftColumns.Count; i++)
            {
                leftColumns[i].Tint(tints);
            }
            for (int i = 0; i < rightColumns.Count; i++)
            {
                rightColumns[i].Tint(tints);
            }
        }
        return tints;
    }

    /// <summary>The gutter beside a row the frame shows, at the top of the row's visual, clipped to it: the columns, as
    /// one line's frame, then on a line's first row the fold's chevron and its number unless a column covered it. A
    /// wrapped line's other rows and the rows above a line draw what the columns draw down beside them.</summary>
    private void DrawGutterRow(DrawingContext context, int row, int line, bool firstRow)
    {
        if (!ShowsNumbers)
        {
            return;
        }
        double lineHeight = metrics.LineHeight;
        using DrawingContext.PushedState clip = context.PushClip(new Rect(0, 0, frameGutter, lineHeight));
        double right = NumbersRight;
        gutterTop = row * lineHeight;
        GutterFrame frame = gutterFrame ??= new GutterFrame(this);
        frame.Begin(context, right, lineHeight, lineHeight, metrics.CharWidth, line, line, frameText!.LineCount);
        if (firstRow)
        {
            frame.Shown.Add(new GutterLine(line, 0) { NumberHovered = line == frameHoveredNumberLine });
        }
        GutterFont font = GutterFontNow();
        double x = right + columnRoom.Right;
        for (int i = rightColumns.Count - 1; i >= 0; i--)
        {
            double width = rightColumns[i].Width(font);
            x -= width;
            frame.Strip(x, width);
            rightColumns[i].Draw(frame);
        }
        x = columnRoom.Left;
        for (int i = leftColumns.Count - 1; i >= 0; i--)
        {
            x -= leftColumns[i].Width(font);
        }
        for (int i = 0; i < leftColumns.Count; i++)
        {
            double width = leftColumns[i].Width(font);
            frame.Strip(x, width);
            leftColumns[i].Draw(frame);
            x += width;
        }
        if (firstRow)
        {
            DrawFoldMarkers(context, line, frameGutter);
        }
        foreach (GutterLine shown in frame.Lines)
        {
            if (frame.Covers(shown.Line))
            {
                continue;
            }
            bool current = caretLines.Contains(shown.Line);
            (int value, bool from) = NumberOf(shown.Line, frameNumberedFrom);
            // Found without a closure made for each number each frame.
            if (!numbers.TryGet((value, current), out TextLine? number))
            {
                number = numbers.Add((value, current), Format(value.ToString(CultureInfo.InvariantCulture), [], current ? numberRuns.Current : numberRuns.Other));
            }
            double y = shown.Top + (lineHeight - number.Height) / 2;
            // The line the distances count from stands at the numbers' left, its own number told apart from them.
            number.Draw(context, new Point(from ? columnRoom.Left : right - number.WidthIncludingTrailingWhitespace, y));
        }
        frame.End();
    }

    /// <summary>The line relative numbers count from in the frame shown, and its row among the lines left showing; no line
    /// (-1) while each line shows its own number.</summary>
    private (int Line, int Row) frameNumberedFrom = (-1, 0);

    /// <summary>The line relative numbers count from, with its row among the lines left showing, a closed fold one row as
    /// Vim's j and k count it: the main caret's line, visual mode's cursor's while it shows its selections, the fold's for a
    /// line a closed fold hides; no line (-1) while each line shows its own number.</summary>
    private (int Line, int Row) NumberedFrom(TextSnapshot text)
    {
        if (lineNumbers != LineNumbering.Relative)
        {
            return (-1, 0);
        }
        int caret = Math.Min(vim?.VisualCursor(selections) ?? selections.Primary.Caret, text.Length);
        FoldLines folds = Folding;
        int line = folds.Shown(text.GetLineFromOffset(caret));
        return (line, folds.RowOf(line));
    }

    /// <summary>The number a line's first row shows, and whether it is the line relative numbers count from
    /// (<paramref name="from"/>): its own number, from one, or under relative numbering how many lines it stands from that
    /// line, which shows its own.</summary>
    private (int Number, bool From) NumberOf(int line, (int Line, int Row) from) =>
        from.Line < 0 ? (line + 1, false) : line == from.Line ? (line + 1, true) : (Math.Abs(Folding.RowOf(line) - from.Row), false);

    /// <summary>The number the gutter shows beside a line's first row as the carets stand now; null with no numbers.</summary>
    internal int? NumberShown(int line) => ShowsNumbers ? NumberOf(line, NumberedFrom(document.Snapshot)).Number : null;
}
