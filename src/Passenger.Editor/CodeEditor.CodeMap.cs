using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Threading;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The code map: a wider scroll bar beside the error stripe drawing the lines the editor shows as blocks in their
/// highlighter's colours, a line on a row of its own however soft wrap breaks it, a closed fold as its one line, each
/// character over the columns it takes in the editor (<see cref="TextNavigation.ColumnAfter(ReadOnlySpan{char}, int, int)"/>).
/// A file whose lines fit shows whole; a longer one's map scrolls with the view in proportion, a slider over the lines in
/// view. A click takes the view to the line under it, a drag scrolls on from there, and its left edge drags its width. One
/// bitmap in the screen's own pixels holds the lines the map shows: a key paints again only the lines it changed, a scroll
/// only those come into view, the rest copied by the line they show (<see cref="CodeMap.Paint"/>).</summary>
public sealed partial class CodeEditor
{
    private readonly CodeMap codeMap;
    private bool showCodeMap;
    private double codeMapWidth = DefaultCodeMapWidth;

    public const double DefaultCodeMapWidth = 90;
    public const double LeastCodeMapWidth = 40;
    public const double MostCodeMapWidth = 300;

    /// <summary>How many characters' room the text keeps beside the map: a narrower editor hides it.</summary>
    private const int LeastTextBesideMap = 40;

    /// <summary>Whether the code map shows beside the error stripe (an editor without the stripe shows none).</summary>
    public bool ShowCodeMap
    {
        get => showCodeMap;
        set
        {
            if (showCodeMap != value)
            {
                showCodeMap = value;
                codeMap.Release();
                mapDrawn = default;
                InvalidateArrange();
                Redraw();
            }
        }
    }

    /// <summary>The map's width, within <see cref="LeastCodeMapWidth"/> and <see cref="MostCodeMapWidth"/>.</summary>
    public double CodeMapWidth
    {
        get => codeMapWidth;
        set
        {
            double width = Math.Clamp(value, LeastCodeMapWidth, MostCodeMapWidth);
            if (codeMapWidth != width)
            {
                codeMapWidth = width;
                codeMap.Forget();
                InvalidateArrange();
                Redraw();
            }
        }
    }

    /// <summary>Raised as a drag of the map's edge ends, with the width it left.</summary>
    public event EventHandler<double>? CodeMapResized;

    /// <summary>Whether the map shows now.</summary>
    internal bool CodeMapShown => MapShows(Bounds.Width);

    /// <summary>Where the map stands, in this control's coordinates; empty while it doesn't show.</summary>
    internal Rect CodeMapArea => CodeMapShown ? codeMap.Bounds : default;

    /// <summary>How many of the map's lines have been painted: a key paints those it changed alone.</summary>
    internal long CodeMapRowsPainted { get; private set; }

    /// <summary>The colour a stripe's mark is drawn in, on the stripe and on the map alike.</summary>
    internal IBrush StripeBrushOf(StripeMark mark) => ErrorStripe.BrushOf(palette, mark);

    /// <summary>How strong the map's blocks are now, eased or not.</summary>
    internal double CodeMapStrength => codeMap.Strength;

    /// <summary>The line the map shows at a height, in this control's coordinates.</summary>
    internal int CodeMapLineAt(double y) => codeMap.LineAt(y - codeMap.Bounds.Y);

    /// <summary>Where the map's slider stands, in this control's coordinates.</summary>
    internal Rect CodeMapSlider => codeMap.SliderRect().Translate(codeMap.Bounds.Position);

    /// <summary>The height in this control's coordinates of the middle of a line's row on the map, or null where the map
    /// doesn't show it.</summary>
    internal double? CodeMapYOf(int line) => codeMap.YOf(line) is { } y ? y + codeMap.Bounds.Y : null;

    private bool MapShows(double width) => showCodeMap && showErrorStripe && ShowScrollBars && codeMapWidth <= MostMapWidth(width);

    /// <summary>The widest the map may be in an editor so wide: the text keeps its room beside it.</summary>
    private double MostMapWidth(double width) => width - GutterWidth - vertical.DesiredSize.Width - (LeastTextBesideMap * metrics.CharWidth);

    /// <summary>The room at the right the text leaves: the scroll bar's, and the map's while it shows.</summary>
    private double RightRoom => vertical.DesiredSize.Width + MapRoom;

    /// <summary>The room the map takes from the text while it shows.</summary>
    private double MapRoom => MapShows(Bounds.Width) ? codeMapWidth : 0;

    private void ArrangeCodeMap(Rect bar)
    {
        bool shows = MapShows(bar.Right);
        codeMap.IsVisible = shows;
        codeMap.Arrange(shows ? new Rect(bar.X - codeMapWidth, bar.Y, codeMapWidth, bar.Height) : default);
    }

    /// <summary>What the map last drew from; it is drawn again, once the frame is done, only when one of these moved.</summary>
    private (TextSnapshot? Text, object? Rows, double Scroll, int Marks, int Caret, long Version, Rect Bounds, double Scaling) mapDrawn;

    private void RefreshMap()
    {
        if (!codeMap.IsVisible)
        {
            return;
        }
        (TextSnapshot? Text, object? Rows, double Scroll, int Marks, int Caret, long Version, Rect Bounds, double Scaling) now =
            (document.Snapshot, Rows, scroll.Y, BuiltMarks().Number, selections.Primary.Caret, codeMap.Version, codeMap.Bounds, codeMap.Scaling);
        if (now == mapDrawn)
        {
            return;
        }
        mapDrawn = now;
        Dispatcher.UIThread.Post(() =>
        {
            codeMap.Paint();
            codeMap.InvalidateVisual();
        });
    }

    private sealed class CodeMap : Control, ICustomHitTest
    {
        /// <summary>A line's height and a column's width at 100%, in the screen's pixels.</summary>
        private const int LineAt1x = 2;

        /// <summary>How far from the left edge a press takes the width.</summary>
        private const double Grip = 4;

        /// <summary>How strong the code's blocks are over the ground at rest: soft, so the code stays the first thing seen
        /// and the slider and the marks stand out.</summary>
        private const double RestStrength = 0.4;

        /// <summary>How strong the blocks are while the pointer is over the map or drags it.</summary>
        private const double HoverStrength = 0.6;

        /// <summary>The blocks' strength, eased between rest and hover. The bitmap holds its blocks whole and is drawn at this
        /// opacity over the ground, so a change only draws again, nothing is painted.</summary>
        private static readonly StyledProperty<double> StrengthProperty =
            AvaloniaProperty.Register<CodeMap, double>(nameof(Strength), RestStrength);

        static CodeMap()
        {
            AffectsRender<CodeMap>(StrengthProperty);
        }

        public double Strength
        {
            get => GetValue(StrengthProperty);
            set => SetValue(StrengthProperty, value);
        }

        /// <summary>How long the caret's mark is, at the map's right edge.</summary>
        private const double CaretMarkLength = 8;

        private const int Painted = -1;
        private const int Blank = -2;

        private static Cursor? resizeCursor;
        private readonly CodeEditor editor;

        private WriteableBitmap? bitmap;
        private int[] pixels = [];
        private int[] spare = [];
        private int width;
        private int height;
        private double scaling = 1;

        /// <summary>A line's height and a column's width in the screen's pixels: whole pixels at every scale, so the blocks
        /// are sharp and keep their size.</summary>
        private int lineDots = LineAt1x;
        private int columnDots = 1;

        /// <summary>The line each of the map's rows shows, from <see cref="first"/>: <see cref="Painted"/> for a row to paint
        /// again, <see cref="Blank"/> for one painted empty past the last line.</summary>
        private int[] shown = [];
        private int[] spareShown = [];
        private int first;
        private readonly Dictionary<int, int> was = [];
        private readonly Dictionary<TokenKind, int> colours = [];
        private int ground;
        private char[] chars = new char[256];

        /// <summary>The ease between rest and hover, CSS's <c>ease</c> over 0.3 s, taken off where the editor stands still
        /// (<see cref="CodeEditor.Eases"/>).</summary>
        private readonly Transitions ease = [new DoubleTransition { Property = StrengthProperty, Duration = TimeSpan.FromSeconds(0.3), Easing = new SplineEasing(0.25, 0.1, 0.25, 1) }];

        private (double Y, double Scroll, double Room)? dragging;
        private (double X, double Width)? resizing;
        private bool over;

        public CodeMap(CodeEditor editor)
        {
            this.editor = editor;
            // A block is a whole number of the screen's pixels drawn at its size: none to smooth.
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        }

        /// <summary>Counts what makes the bitmap paint again with nothing else moved.</summary>
        public long Version { get; private set; }

        public bool HitTest(Point point) => IsVisible && new Rect(Bounds.Size).Contains(point);

        public double Scaling => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

        /// <summary>A map row's height in this control's units.</summary>
        private double RowHeight => lineDots / scaling;

        /// <summary>How many rows the map draws, the last perhaps in part: what a click, a mark and a line's place reach.</summary>
        private int Drawn => Math.Max(1, (int)Math.Ceiling(Bounds.Height / RowHeight));

        /// <summary>How many lines the map has: those the folds leave showing.</summary>
        private int LineCount => editor.Rows.Folds.RowOf(editor.document.Snapshot.LineCount - 1) + 1;

        /// <summary>Where an editor row stands among the map's lines: its line's place, and how far down its rows.</summary>
        private double MapPlaceOf(double editorRow)
        {
            RowMap rows = editor.Rows;
            int whole = Math.Clamp((int)Math.Floor(editorRow), 0, Math.Max(0, rows.Count - 1));
            (int line, int sub) = rows.LineOfRow(whole);
            line = Math.Clamp(line, 0, editor.document.Snapshot.LineCount - 1);
            double within = sub < 0 ? 0 : (sub + (editorRow - whole)) / Math.Max(1, rows.RowsOf(line));
            return rows.Folds.RowOf(line) + Math.Clamp(within, 0, 1);
        }

        /// <summary>The view on the map: where its first row stands among the lines, how many lines it holds, the slider's
        /// top, which moves from the map's top to its foot as the view scrolls from the text's top to its end, and the room
        /// it moves in.</summary>
        private (double Top, double Lines, double SliderTop, double Room) View()
        {
            double line = editor.metrics.LineHeight;
            double topRow = editor.scroll.Y / line;
            double top = MapPlaceOf(topRow);
            // Part of a line where the view holds part of a wrapped one: the slider's least height is its drawing's alone.
            double lines = Math.Max(0, MapPlaceOf(topRow + (editor.Viewport.Height / line)) - top);
            double room = Math.Max(0, Math.Min(Bounds.Height, LineCount * RowHeight) - (lines * RowHeight));
            double max = editor.MaxScrollY;
            return (top, lines, max > 0 ? editor.scroll.Y / max * room : 0, room);
        }

        /// <summary>The first line the map draws: the view's first line stands under the slider's top.</summary>
        private int FirstRow()
        {
            (double top, _, double sliderTop, _) = View();
            int fitting = Math.Max(1, (int)Math.Floor(Bounds.Height / RowHeight));
            return Math.Clamp((int)Math.Round(top - (sliderTop / RowHeight)), 0, Math.Max(0, LineCount - fitting));
        }

        public Rect SliderRect()
        {
            (double top, double lines, _, _) = View();
            double high = Math.Max(RowHeight, lines * RowHeight);
            return new Rect(0, Math.Clamp((top - first) * RowHeight, 0, Math.Max(0, Bounds.Height - high)), Bounds.Width, high);
        }

        public int LineAt(double y)
        {
            int row = Math.Clamp(first + (int)Math.Floor(y / RowHeight), 0, LineCount - 1);
            return editor.Rows.Folds.LineOfRow(row);
        }

        public double? YOf(int line)
        {
            int row = editor.Rows.Folds.RowOf(line) - first;
            return row >= 0 && row < Drawn ? (row + 0.5) * RowHeight : null;
        }

        /// <summary>Every line painted again at the next paint: a new look, text, width or highlighter.</summary>
        public void Forget()
        {
            Array.Fill(shown, Painted);
            colours.Clear();
            Version++;
        }

        /// <summary>Lets go of the bitmap and its pixels: the map is off.</summary>
        public void Release()
        {
            bitmap?.Dispose();
            bitmap = null;
            (pixels, spare, shown, spareShown) = ([], [], [], []);
            colours.Clear();
            Version++;
        }

        /// <summary>The lines [from, to] painted again.</summary>
        public void Forget(int from, int to)
        {
            for (int i = 0; i < shown.Length; i++)
            {
                if (shown[i] >= from && shown[i] <= to)
                {
                    shown[i] = Painted;
                }
            }
            Version++;
        }

        /// <summary>Carries the rows through an edit: the lines it reached painted again, those after it renumbered, their
        /// pixels kept.</summary>
        public void Follow(DocumentChangedEventArgs change)
        {
            if (shown.Length == 0 || change.Edits.Count == 0)
            {
                return;
            }
            int start = int.MaxValue;
            int end = 0;
            foreach (TextEdit edit in change.Edits)
            {
                start = Math.Min(start, edit.Start);
                end = Math.Max(end, edit.Start + edit.Length);
            }
            int from = change.Before.GetLineFromOffset(Math.Min(start, change.Before.Length));
            int to = change.Before.GetLineFromOffset(Math.Min(end, change.Before.Length));
            int moved = change.After.LineCount - change.Before.LineCount;
            for (int i = 0; i < shown.Length; i++)
            {
                if (shown[i] >= from && shown[i] <= to)
                {
                    shown[i] = Painted;
                }
                else if (shown[i] > to)
                {
                    shown[i] += moved;
                }
            }
            Version++;
        }

        /// <summary>Brings the bitmap to the lines the map shows now: a line drawn before is copied from where it was, the
        /// rest painted, each from the highlighter's spans over its own text alone.</summary>
        public void Paint()
        {
            if (!IsVisible || Bounds.Width <= 0 || Bounds.Height <= 0)
            {
                return;
            }
            double now = Scaling;
            int w = Math.Max(1, (int)Math.Round(Bounds.Width * now));
            int h = Math.Max(1, (int)Math.Round(Bounds.Height * now));
            if (w != width || h != height || now != scaling || bitmap is null)
            {
                bitmap?.Dispose();
                (width, height, scaling) = (w, h, now);
                lineDots = Math.Max(LineAt1x, (int)Math.Round(LineAt1x * now));
                columnDots = Math.Max(1, (int)Math.Round(now));
                bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96 * now, 96 * now), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                // A drag of the edge sizes the bitmap at each move: the pixels' arrays are kept while they hold it.
                if (pixels.Length < w * h)
                {
                    pixels = new int[w * h];
                    spare = new int[w * h];
                }
                shown = [];
            }
            if (colours.Count == 0)
            {
                ground = Opaque(editor.palette.Background, null, 1);
            }
            int rows = (int)Math.Ceiling((double)height / lineDots);
            if (spareShown.Length != rows)
            {
                spareShown = new int[rows];
            }
            first = FirstRow();
            FoldLines folds = editor.Rows.Folds;
            int count = LineCount;
            bool same = shown.Length == rows;
            for (int i = 0; i < rows; i++)
            {
                spareShown[i] = first + i < count ? folds.LineOfRow(first + i) : Blank;
                same = same && shown[i] == spareShown[i];
            }
            if (same)
            {
                // The caret, a mark or the slider moved, no line: the bitmap stands.
                return;
            }
            was.Clear();
            for (int i = 0; i < shown.Length; i++)
            {
                if (shown[i] != Painted)
                {
                    was.TryAdd(shown[i], i);
                }
            }
            TextSnapshot text = editor.document.Snapshot;
            for (int i = 0; i < rows; i++)
            {
                int line = spareShown[i];
                int top = i * lineDots;
                int high = Math.Min(lineDots, height - top);
                if (was.TryGetValue(line, out int at) && ((at * lineDots) + high) * width <= pixels.Length)
                {
                    Array.Copy(pixels, at * lineDots * width, spare, top * width, high * width);
                    continue;
                }
                PaintLine(text, line, top, high);
            }
            (pixels, spare) = (spare, pixels);
            (shown, spareShown) = (spareShown, shown);
            using ILockedFramebuffer frame = bitmap!.Lock();
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * width, frame.Address + (y * frame.RowBytes), width);
            }
        }

        /// <summary>A line's blocks: each character over the columns it takes in the editor (a tab to its stop, a wide
        /// character two), in its span's colour, white space left as ground, cut at the map's width.</summary>
        private void PaintLine(TextSnapshot text, int line, int top, int high)
        {
            editor.CodeMapRowsPainted++;
            Array.Fill(spare, ground, top * width, high * width);
            if (line < 0 || line >= text.LineCount)
            {
                return;
            }
            LineSpan span = text.GetLine(line);
            int columns = width / columnDots;
            int length = Read(span);
            editor.CharactersMeasured += length;
            if (length <= 0)
            {
                return;
            }
            if (chars.Length < length)
            {
                chars = new char[Math.Max(length, chars.Length * 2)];
            }
            text.CopyTo(span.Start, chars.AsSpan(0, length));
            IReadOnlyList<SyntaxSpan> spans = editor.highlighter?.GetSpans(text, span.Start, length) ?? [];
            int block = Math.Max(1, high - Math.Max(1, lineDots / 4));
            int tab = Math.Max(1, editor.indent.TabWidth);
            int column = 0;
            int s = 0;
            for (int c = 0; c < length && column < columns;)
            {
                int size = char.IsHighSurrogate(chars[c]) && c + 1 < length ? 2 : 1;
                int next = TextNavigation.ColumnAfter(chars.AsSpan(c, size), column, tab);
                if (!char.IsWhiteSpace(chars[c]) && next > column)
                {
                    int offset = span.Start + c;
                    while (s < spans.Count && spans[s].Start + spans[s].Length <= offset)
                    {
                        s++;
                    }
                    int colour = ColourOf(s < spans.Count && spans[s].Start <= offset ? spans[s].Kind : TokenKind.Text);
                    int from = column * columnDots;
                    int dots = (Math.Min(next, columns) * columnDots) - from;
                    for (int y = 0; y < block; y++)
                    {
                        Array.Fill(spare, colour, ((top + y) * width) + from, dots);
                    }
                }
                column = next;
                c += size;
            }
        }

        /// <summary>How much of a line the map reads: a character takes a column at least, so no more than the map's columns
        /// and one. The map never scrolls sideways, so a long line (a minified file's) costs its width alone, past it
        /// nothing read or drawn; every read of a line's text goes through this.</summary>
        private int Read(LineSpan span) => Math.Max(0, Math.Min(span.Length, (width / columnDots) + 1));

        private int ColourOf(TokenKind kind)
        {
            if (!editor.rainbowBraces && kind is TokenKind.Brace1 or TokenKind.Brace2 or TokenKind.Brace3 or TokenKind.Brace4 or TokenKind.Brace5 or TokenKind.Brace6)
            {
                kind = TokenKind.Text;
            }
            if (!colours.TryGetValue(kind, out int colour))
            {
                colours[kind] = colour = Opaque(editor.palette.Syntax(kind), editor.palette.Background, 1);
            }
            return colour;
        }

        /// <summary>A brush's colour laid over the ground at a strength, as one opaque BGRA pixel; a brush of no one colour
        /// (a theme's gradient) as the ground's own.</summary>
        private static int Opaque(IBrush brush, IBrush? under, double strength)
        {
            if (brush is not ISolidColorBrush solid)
            {
                return under is null ? unchecked((int)0xFF000000) : Opaque(under, null, 1);
            }
            Color top = solid.Color;
            Color back = under is ISolidColorBrush ground ? ground.Color : top;
            double a = top.A / 255.0 * brush.Opacity * strength;
            int Mix(byte f, byte b) => (int)Math.Round((f * a) + (b * (1 - a)));
            return unchecked((int)0xFF000000) | (Mix(top.R, back.R) << 16) | (Mix(top.G, back.G) << 8) | Mix(top.B, back.B);
        }

        public override void Render(DrawingContext context)
        {
            Palette palette = editor.palette;
            context.FillRectangle(palette.Background, new Rect(Bounds.Size));
            if (bitmap is null)
            {
                Paint();
            }
            if (bitmap is not null)
            {
                using (context.PushOpacity(Strength))
                {
                    context.DrawImage(bitmap, new Rect(0, 0, width / scaling, height / scaling));
                }
            }
            // Whole over the soft blocks, in the colours the stripe draws: what a person looks for on the map.
            DrawUnderlines(context, palette);
            DrawMarks(context, palette);
            // Faint, so the lines under it still show their colours: stronger only while the pointer is over it.
            using (context.PushOpacity(over || dragging is not null ? 0.6 : 0.45))
            {
                context.FillRectangle(over || dragging is not null ? palette.MapSliderHover : palette.MapSlider, SliderRect());
            }
            context.FillRectangle(resizing is not null ? palette.MapSliderHover : palette.MapEdge, new Rect(0, 0, 1 / scaling, Bounds.Height));
        }

        /// <summary>The problems on the lines shown, a line under their blocks in their severity's colour as the text
        /// underlines them.</summary>
        private void DrawUnderlines(DrawingContext context, Palette palette)
        {
            MarkerList markers = editor.Markers;
            TextSnapshot text = editor.document.Snapshot;
            if (markers.Count == 0 || shown.Length == 0)
            {
                return;
            }
            int tab = Math.Max(1, editor.indent.TabWidth);
            double column = columnDots / scaling;
            double dot = 1 / scaling;
            // The least severe first, so a severer one drawn over it stands.
            foreach (MarkerKind kind in (ReadOnlySpan<MarkerKind>)[MarkerKind.Info, MarkerKind.Warning, MarkerKind.Error])
            {
                IBrush brush = kind switch
                {
                    MarkerKind.Error => palette.Error,
                    MarkerKind.Warning => palette.Warning,
                    _ => palette.Info,
                };
                for (int r = 0; r < shown.Length; r++)
                {
                    int line = shown[r];
                    if (line < 0 || line >= text.LineCount)
                    {
                        continue;
                    }
                    LineSpan span = text.GetLine(line);
                    int reach = span.Start + Read(span);
                    for (int i = markers.FirstReaching(span.Start); i < markers.Count && markers[i].Range.Start <= reach; i++)
                    {
                        Marker marker = markers[i];
                        if (marker.Kind != kind || marker.Range.End < span.Start)
                        {
                            continue;
                        }
                        int start = Math.Clamp(marker.Range.Start, span.Start, reach);
                        int end = Math.Clamp(marker.Range.End, start, reach);
                        editor.CharactersMeasured += end - span.Start;
                        int from = TextNavigation.ColumnAfter(text, span.Start, start, 0, tab);
                        int to = Math.Max(from + 1, TextNavigation.ColumnAfter(text, start, end, from, tab));
                        double x0 = from * column;
                        if (x0 < Bounds.Width)
                        {
                            context.FillRectangle(brush, new Rect(x0, ((r + 1) * RowHeight) - dot, Math.Min(to * column, Bounds.Width) - x0, dot));
                        }
                    }
                }
            }
        }

        /// <summary>The stripe's marks on the lines shown, from the same list the stripe draws, each on its line's row: a
        /// change down the left edge in its shape, a problem, match or use a band at the right, a bookmark a dot, the caret a
        /// short mark at the right edge.</summary>
        private void DrawMarks(DrawingContext context, Palette palette)
        {
            StripeBuild built = editor.BuiltMarks();
            RowMap rows = editor.Rows;
            double row = RowHeight;
            int last = first + Drawn;
            int MapRowOf(int editorRow) => rows.Folds.RowOf(Math.Max(0, rows.LineOfRow(editorRow).Line));
            // The editor's rows the map shows: a mark outside them is passed over by its row alone.
            int fromRow = rows.RowOf(rows.Folds.LineOfRow(first));
            int toRow = last < LineCount ? rows.RowOf(rows.Folds.LineOfRow(last)) : int.MaxValue;
            for (int i = 0; i < built.Count; i++)
            {
                StripeMark mark = built.Marks[i];
                if (mark.Row + mark.Rows <= fromRow || mark.Row >= toRow)
                {
                    continue;
                }
                int top = MapRowOf(mark.Row);
                int foot = mark.Rows > 1 ? MapRowOf(mark.Row + mark.Rows - 1) : top;
                if (foot < first || top >= last)
                {
                    continue;
                }
                double y = (top - first) * row;
                double high = (foot - top + 1) * row;
                IBrush brush = ErrorStripe.BrushOf(palette, mark);
                Rect drawn = mark.Kind switch
                {
                    StripeMarkKind.Change => ErrorStripe.Drawn(mark, (y, high), new Rect(1, 0, Bounds.Width, Bounds.Height)),
                    StripeMarkKind.Bookmark => new Rect(Bounds.Width - 4, y, 3, Math.Max(3, row)),
                    _ => new Rect(Bounds.Width - 3, y, 3, Math.Max(2, row)),
                };
                if (mark.Kind == StripeMarkKind.Change && ChangeShapes.Of(mark.Change) is ChangeShape.Dashes or ChangeShape.Rails)
                {
                    ErrorStripe.DrawBroken(context, brush, ChangeShapes.Of(mark.Change), drawn);
                    continue;
                }
                context.FillRectangle(brush, drawn);
            }
            int caretRow = MapRowOf(editor.CaretMark().Row);
            if (caretRow >= first && caretRow < last)
            {
                context.FillRectangle(ErrorStripe.BrushOf(palette, editor.CaretMark()),
                    new Rect(Bounds.Width - CaretMarkLength, ((caretRow - first) * row) + (row / 2) - (1 / scaling), CaretMarkLength, 2 / scaling));
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }
            e.Handled = true;
            Point point = e.GetPosition(this);
            e.Pointer.Capture(this);
            if (point.X < Grip)
            {
                double width = editor.codeMapWidth;
                resizing = (e.GetPosition(editor).X, width);
                HeldDrag.Begin(this, () =>
                {
                    resizing = null;
                    editor.CodeMapWidth = width;
                });
                InvalidateVisual();
                return;
            }
            Rect slider = SliderRect();
            if (point.Y < slider.Top || point.Y > slider.Bottom)
            {
                // A press beside the slider takes the view to the line under it, in its middle, and drags on from there.
                double line = editor.metrics.LineHeight;
                double y = (editor.Rows.RowOf(LineAt(point.Y)) * line) - (editor.Viewport.Height / 2) + (line / 2);
                editor.ScrollTo(new Vector(editor.scroll.X, Math.Clamp(y, 0, editor.MaxScrollY)));
            }
            // The room taken once: the slider's height changes as wrapped lines come into view, a drag's measure doesn't.
            dragging = (point.Y, editor.scroll.Y, View().Room);
            Lift();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            Point point = e.GetPosition(this);
            if (resizing is { } resize)
            {
                // No wider than leaves the text its room, so the map never hides under its own drag.
                editor.CodeMapWidth = Math.Min(resize.Width + resize.X - e.GetPosition(editor).X, editor.MostMapWidth(editor.Bounds.Width));
                return;
            }
            if (dragging is { } drag)
            {
                if (drag.Room > 0)
                {
                    double y = drag.Scroll + ((point.Y - drag.Y) / drag.Room * editor.MaxScrollY);
                    editor.ScrollTo(new Vector(editor.scroll.X, Math.Clamp(y, 0, editor.MaxScrollY)));
                }
                return;
            }
            Cursor = point.X < Grip ? resizeCursor ??= new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
            if (!over)
            {
                over = true;
                Lift();
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            over = false;
            Lift();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            End();
            e.Pointer.Capture(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            End();
        }

        private void End()
        {
            if (resizing is not null)
            {
                resizing = null;
                editor.CodeMapResized?.Invoke(editor, editor.codeMapWidth);
            }
            dragging = null;
            Lift();
        }

        /// <summary>The map eased up while the pointer is over it or drags it, back to rest once it is neither.</summary>
        private void Lift()
        {
            Transitions = editor.Eases ? ease : null;
            Strength = over || dragging is not null ? HoverStrength : RestStrength;
            InvalidateVisual();
        }
    }
}
