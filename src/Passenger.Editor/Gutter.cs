using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>How the gutter numbers the lines: not at all (and with no gutter), each by its own number, or each by how far
/// it is from the caret's line, the caret's line by its own number, as Vim's number and relativenumber draw them.</summary>
public enum LineNumbering
{
    Off,
    On,
    Relative,
}

/// <summary>A column of the gutter the host fills, which the editor sets beside its line numbers without knowing what it
/// shows: it asks the column's width, has it draw the lines on screen and tint the text behind them, and offers it the
/// presses on the gutter and the drag of one it took (<see cref="CodeEditor.SetGutterColumns"/>). The numbers and the
/// folds' chevrons are the editor's own.</summary>
public interface IGutterColumn
{
    /// <summary>Raised when what it shows changed, its width perhaps with it: the editor draws it again.</summary>
    event EventHandler? Changed;

    /// <summary>Its width at the editor's font, zero while it has nothing to show.</summary>
    double Width(GutterFont font);

    /// <summary>Draws what it shows beside a row on screen, in its strip of the gutter: the frame's line, from the row's
    /// top, clipped to the row.</summary>
    void Draw(GutterFrame frame);

    /// <summary>A press on the gutter at a line, offered to each column in turn until one takes it: what this one does
    /// with it.</summary>
    GutterAnswer Press(GutterPress press);

    /// <summary>The press it took to drag is over a line (from zero).</summary>
    void Drag(int line)
    {
    }

    /// <summary>The drag it took was ended by Escape: what it carried stays where it was, and the release is no click.</summary>
    void Abandon()
    {
    }

    /// <summary>The press it took to drag let go: whether that did something, or was a click after all, which the columns
    /// after it and the host's <see cref="CodeEditor.GutterClicked"/> then hear.</summary>
    bool Drop(GutterPress press) => false;

    /// <summary>The tints it lays behind the text of the lines on screen.</summary>
    void Tint(LineTints tints)
    {
    }
}

/// <summary>What a column did with a press on the gutter.</summary>
public enum GutterAnswer
{
    /// <summary>Not its own: the press goes on to the next column, and past the last to the host.</summary>
    Passed,

    /// <summary>Taken, and done with.</summary>
    Taken,

    /// <summary>Taken to drag: the pointer's moves until it lets go are the column's.</summary>
    Dragging,
}

/// <summary>The editor's font, as a column measures itself by it: equal to another only while what it measures by is the
/// same.</summary>
public readonly record struct GutterFont(double CharWidth, double LineHeight)
{
    private readonly CodeEditor? editor;
    private readonly int face;

    internal GutterFont(double charWidth, double lineHeight, CodeEditor editor, int face)
        : this(charWidth, lineHeight)
    {
        this.editor = editor;
        this.face = face;
    }

    /// <summary>How wide <see cref="GutterFrame.Label"/> draws a text at the font's own size and weight, laid out to tell:
    /// a column keeps the answer for as long as it shows the text in this font. A font of no editor counts
    /// <see cref="CharWidth"/> a character.</summary>
    public double Measure(string text) => text.Length == 0 ? 0 : editor is null ? text.Length * CharWidth : editor.GutterLabelWidth(text);
}

/// <summary>A press on a line's number (from zero), with the keys held and where it was (in the editor's coordinates);
/// <see cref="Context"/> for a right-click.</summary>
public readonly record struct GutterClick(int Line, KeyModifiers Modifiers, Point Position, bool Context);

/// <summary>A press as a column hears it: the click, and how far right of the column's left edge it fell, below zero or past
/// <see cref="Width"/> when it fell on another column.</summary>
public readonly record struct GutterPress(GutterClick Click, double X, double Width)
{
    /// <summary>Whether the press fell on this column's own strip.</summary>
    public bool OnStrip => X >= 0 && X < Width;
}

/// <summary>A line on screen as a column draws beside it: the line (from zero) and the top of its first row, from the top
/// of the row drawn.</summary>
public readonly record struct GutterLine(int Line, double Top)
{
    /// <summary>Whether the pointer is over this line's number.</summary>
    public bool NumberHovered { get; init; }
}

/// <summary>What a mark is drawn with, in the gutter or apart from it (a breakpoint's in a list's row): the drawing context, the
/// height it is sized for, the look's brushes, pens and labels, and the shapes kept from one drawing to the next.</summary>
public interface IMarkFrame
{
    DrawingContext Context { get; }

    double LineHeight { get; }

    IBrush Brush(string key);

    IPen Pen(string key, double thickness, PenLineCap cap = PenLineCap.Flat, PenLineJoin join = PenLineJoin.Miter);

    TextLine Label(string text, string brushKey, double scale = 1, bool bold = false);

    bool TryShape(GutterShape key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out StreamGeometry? shape);

    StreamGeometry AddShape(GutterShape key);

    void DrawShape(StreamGeometry shape, IBrush? brush, IPen? pen, double x, double y);
}

/// <summary>What a column draws with, one row of the gutter at a time: the drawing context, its strip of the gutter, the
/// line beside the row, where any line is from the row's top, and the look's brushes and labels in the editor's font.
/// Kept by the editor from frame to frame, so a frame makes none.</summary>
public sealed class GutterFrame : IMarkFrame
{
    private readonly CodeEditor editor;
    private readonly List<GutterLine> lines = [];
    private readonly HashSet<int> covered = [];
    private readonly FrameKept<GutterShape, StreamGeometry> shapes = new();
    private DrawingContext? context;

    internal GutterFrame(CodeEditor editor)
    {
        this.editor = editor;
    }

    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    public DrawingContext Context => context ?? throw new InvalidOperationException("A gutter frame is read only while it draws.");

    /// <summary>Its strip's left edge and width, in the editor's coordinates.</summary>
    public double Left { get; private set; }

    public double Width { get; private set; }

    /// <summary>Where the line numbers end, in the editor's coordinates.</summary>
    public double NumbersRight { get; private set; }

    /// <summary>The height of what it draws: the row's.</summary>
    public double Height { get; private set; }

    public double LineHeight { get; private set; }

    public double CharWidth { get; private set; }

    /// <summary>The first and last lines (from zero) it draws beside: the row's line.</summary>
    public int First { get; private set; }

    public int Last { get; private set; }

    /// <summary>How many lines the text has.</summary>
    public int LineCount { get; private set; }

    /// <summary>The line of the row it draws beside, if that is the line's first row: a wrapped line's other rows have none.</summary>
    public ReadOnlySpan<GutterLine> Lines => CollectionsMarshal.AsSpan(lines);

    /// <summary>A line's top and the bottom of its last row, from the top of the row it draws beside; a folded line's are its
    /// fold's.</summary>
    public double TopOf(int line) => editor.GutterTopOf(line);

    public double BottomOf(int line) => editor.GutterBottomOf(line);

    /// <summary>Whether a fold hides a line.</summary>
    public bool IsHidden(int line) => editor.GutterHides(line);

    /// <summary>The look's brush for a token (<see cref="TokenKeys"/>), read once for each look; none for a key it lacks.</summary>
    public IBrush Brush(string key) => editor.GutterBrush(key);

    /// <summary>A pen of a token's brush, made once for each look, thickness and ends.</summary>
    public IPen Pen(string key, double thickness, PenLineCap cap = PenLineCap.Flat, PenLineJoin join = PenLineJoin.Miter) =>
        editor.GutterPen(key, thickness, cap, join);

    /// <summary>A brush of a colour the text names (a swatch), kept from frame to frame.</summary>
    public IBrush Brush(Color colour) => editor.GutterColour(colour);

    /// <summary>A shape the columns drew beside a row on screen, of the same kind and size, kept for this one.</summary>
    public bool TryShape(GutterShape key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out StreamGeometry? shape) => shapes.TryGet(key, out shape);

    /// <summary>A shape made at the origin, which a row drawn later draws again wherever it stands then
    /// (<see cref="DrawShape"/>), so a row come into view takes the columns' marks without making them again.</summary>
    public StreamGeometry AddShape(GutterShape key) => shapes.Add(key, new StreamGeometry());

    /// <summary>A shape made at the origin, drawn with its origin at a point of the editor.</summary>
    public void DrawShape(StreamGeometry shape, IBrush? brush, IPen? pen, double x, double y) => CodeEditor.DrawShape(Context, brush, pen, shape, x, y);

    /// <summary>How many shapes the columns have made to draw.</summary>
    internal long ShapesMade => shapes.Made;

    /// <summary>Text in the editor's font, a scale of its size, in a token's colour, kept from frame to frame.</summary>
    public TextLine Label(string text, string brushKey, double scale = 1, bool bold = false) => editor.GutterLabel(text, brushKey, scale, bold);

    /// <summary>Has a line's number give way to what the column draws over it.</summary>
    public void Cover(int line) => covered.Add(line);

    internal bool Covers(int line) => covered.Contains(line);

    internal List<GutterLine> Shown => lines;

    internal void Begin(DrawingContext drawing, double numbersRight, double height, double lineHeight, double charWidth, int first, int last, int lineCount)
    {
        LineCount = lineCount;
        context = drawing;
        covered.Clear();
        NumbersRight = numbersRight;
        Height = height;
        LineHeight = lineHeight;
        CharWidth = charWidth;
        First = first;
        Last = last;
    }

    internal void Strip(double left, double width)
    {
        Left = left;
        Width = width;
    }

    internal void End()
    {
        context = null;
        lines.Clear();
    }

    /// <summary>Starts a frame, letting go of the shapes last drawn before <paramref name="keepFrom"/>.</summary>
    internal void Keep(long frame, long keepFrom) => shapes.Begin(frame, keepFrom);

    /// <summary>Lets go of the shapes kept, for a new look or font.</summary>
    internal void ForgetShapes() => shapes.Clear();
}

/// <summary>A shape a gutter column draws, made at the origin: what it is (the column's own name for it) and how large.</summary>
public readonly record struct GutterShape(string Kind, double Size);

/// <summary>The tints the columns lay behind the text of the lines on screen, one frame at a time: a whole line's, or a
/// stretch of it, drawn only on a line with no tint of its own.</summary>
public sealed class LineTints
{
    private readonly CodeEditor editor;
    private readonly Dictionary<int, IBrush> whole = [];
    private readonly List<(int Line, TextRange Range, IBrush Brush)> parts = [];

    internal LineTints(CodeEditor editor)
    {
        this.editor = editor;
    }

    /// <summary>The first and last lines (from zero) with a row on screen.</summary>
    public int First { get; private set; }

    public int Last { get; private set; }

    /// <summary>The look's brush for a token, as <see cref="GutterFrame.Brush"/> gives it.</summary>
    public IBrush Brush(string key) => editor.GutterBrush(key);

    /// <summary>Tints a whole line, over a tint given it before.</summary>
    public void Line(int line, IBrush brush) => whole[line] = brush;

    /// <summary>Tints a stretch of a line.</summary>
    public void Part(int line, TextRange range, IBrush brush) => parts.Add((line, range, brush));

    internal IBrush? Of(int line) => whole.Count > 0 && whole.TryGetValue(line, out IBrush? brush) ? brush : null;

    internal List<(int Line, TextRange Range, IBrush Brush)> Parts => parts;

    internal void Begin(int first, int last)
    {
        First = first;
        Last = last;
        whole.Clear();
        parts.Clear();
    }
}
