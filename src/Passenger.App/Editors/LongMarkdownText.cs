using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A block of Markdown's words too long to lay out whole at a scroll or a change (a rule of thousands of
/// characters): drawn as parts of its whole lines (<see cref="MarkdownLines"/>), each part laid out as it comes into the
/// page's sight or the sight below it, from where the part above it ends, the rest standing as its height estimated from
/// its words. A part far out of sight lets go of its lines, keeping where it ends and how tall it is, so it is laid out
/// again from its own words alone; words changed keep every part the change did not reach. A selection dragged across parts
/// (or a triple click's, the whole block) is the block's, each part showing its share, and Copy takes it whole.</summary>
public sealed class LongMarkdownText : Panel
{
    /// <summary>Words longer than this are drawn in parts: a block of them laid out whole costs a frame a person feels.</summary>
    internal const int Longest = 3_000;

    /// <summary>About how many characters a part is laid out from, so a part costs a frame what a short paragraph does.</summary>
    private const int PartLength = 1_000;

    /// <summary>The width a block is laid out at before it is first given one.</summary>
    private const double FirstWidth = 600;

    private readonly MarkdownPage page;
    private readonly string kind;
    private readonly List<Part> parts = [];
    private MarkdownWords words;
    private double width = double.NaN;
    private Rect sight;
    private bool sighted;
    private bool sightMoved;
    private TextAlignment? aligned;
    private IScrollAnchorProvider? anchors;
    private MarkdownBlocks? blocks;

    /// <summary>A selection across parts, in the block's words; null while none spans parts.</summary>
    private (int From, int To)? across;

    /// <summary>Where the press a drag began from stands in the block's words, -1 for none.</summary>
    private int anchor = -1;

    /// <summary>A part of the words: whole lines from <see cref="Start"/> to <see cref="End"/>, as tall as
    /// <see cref="Height"/>, and its lines while it has them.</summary>
    private sealed class Part(int start, int end, double height)
    {
        public int Start { get; set; } = start;

        public int End { get; set; } = end;

        public double Height { get; set; } = height;

        public MarkdownLines? Lines { get; set; }

        /// <summary>Whether it was laid out since the block last measured it.</summary>
        public bool Fresh { get; set; }
    }

    internal LongMarkdownText(MarkdownWords words, MarkdownPage page, [IdentifierOf(typeof(StyleClasses))] string kind)
    {
        this.words = words;
        this.page = page;
        this.kind = kind;
        EffectiveViewportChanged += OnSight;
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnDragged, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(SelectableTextBlock.CopyingToClipboardEvent, OnCopying);
        AddHandler(LostFocusEvent, (_, _) =>
        {
            if (!IsKeyboardFocusWithin)
            {
                Select(null);
            }
        });
    }

    /// <summary>The words as drawn, every part's.</summary>
    public string Shown => words.Text;

    /// <summary>The parts laid out now, in order.</summary>
    public IReadOnlyList<MarkdownLines> Parts => [.. parts.Where(p => p.Lines is not null).Select(p => p.Lines!)];

    /// <summary>How the words stand across the block, every part's.</summary>
    public TextAlignment TextAlignment
    {
        get => aligned ?? TextAlignment.Left;
        set
        {
            aligned = value;
            foreach (Part part in parts)
            {
                part.Lines?.TextAlignment = value;
            }
        }
    }

    /// <summary>Whether the alignment was given.</summary>
    public bool Aligned => aligned is not null;

    /// <summary>Takes changed words: the parts before the change and those after it that still begin where a line of the
    /// changed words begins are kept, every other laid out again as it comes into sight.</summary>
    internal void Take(MarkdownWords next)
    {
        MarkdownWords before = words;
        Select(null);
        LetGoOfFollowing();
        (int prefix, int suffix) = next.AlikeWith(before);
        int shift = next.Text.Length - before.Text.Length;
        words = next;
        int kept = 0;
        // A part stands while the change begins past the word after it, which its last line could take in.
        while (kept < parts.Count && parts[kept].End < before.Text.Length && WordAfter(before.Text, parts[kept].End) <= prefix)
        {
            parts[kept].Lines?.Take(next, 0);
            kept++;
        }
        List<Part> after = [];
        for (int i = kept; i < parts.Count; i++)
        {
            Part part = parts[i];
            if (part.Start >= before.Text.Length - suffix && part.Start > prefix)
            {
                part.Start += shift;
                part.End += shift;
                part.Lines?.Take(next, shift);
                after.Add(part);
            }
            else if (part.Lines is { } gone)
            {
                LetGo(gone);
            }
        }
        parts.RemoveRange(kept, parts.Count - kept);
        follows = after;
        InvalidateMeasure();
    }

    /// <summary>The parts after a change, kept until the parts laid out again from the change reach one's start.</summary>
    private List<Part> follows = [];

    /// <summary>Where the word after a place ends: past the first space at or after it, the text's end for none.</summary>
    private static int WordAfter(string text, int at)
    {
        int space = text.IndexOf(' ', Math.Min(at, text.Length));
        return space < 0 ? text.Length : space + 1;
    }

    /// <summary>A press in a part: a triple click selects the block, any other begins where a drag across parts selects from.</summary>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<MarkdownLines>(includeSelf: true) is not { } pressed || pressed.Parent != this
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (e.ClickCount >= 3)
        {
            anchor = -1;
            Select((0, words.Text.Length));
            return;
        }
        Select(null, keep: pressed);
        anchor = pressed.Start + Math.Min(pressed.SelectionStart, pressed.SelectionEnd);
    }

    /// <summary>A drag from a part's press: across parts the block's selection, within the part its own.</summary>
    private void OnDragged(object? sender, PointerEventArgs e)
    {
        if (anchor < 0 || e.Pointer.Captured is not MarkdownLines held || held.Parent != this || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        Point at = e.GetPosition(this);
        MarkdownLines? over = null;
        foreach (Part part in parts)
        {
            if (part.Lines is { } lines && (over is null || lines.Bounds.Top <= at.Y))
            {
                over = lines;
            }
        }
        if (over is null || over == held)
        {
            if (across is not null)
            {
                Select(null, keep: held);
            }
            return;
        }
        int hit = over.Start + over.TextLayout.HitTestPoint(at - over.Bounds.Position).TextPosition;
        Select((Math.Min(anchor, hit), Math.Max(anchor, hit)));
    }

    /// <summary>A selection across parts copied whole.</summary>
    private void OnCopying(object? sender, RoutedEventArgs e)
    {
        if (across is (int from, int to) && to > from)
        {
            e.Handled = true;
            IdeErrors.Observe(ClipboardText.CopyAsync(this, words.Text[from..to]));
        }
    }

    /// <summary>The block's selection across parts, each part made showing its share; none clears every part's but
    /// <paramref name="keep"/>'s own.</summary>
    private void Select((int From, int To)? selected, MarkdownLines? keep = null)
    {
        across = selected;
        foreach (Part part in parts)
        {
            if (part.Lines is { } lines && lines != keep)
            {
                Share(part, lines);
            }
        }
    }

    /// <summary>A part's share of the selection across parts, none where there is none.</summary>
    private void Share(Part part, MarkdownLines lines)
    {
        (int from, int to) = across ?? (part.Start, part.Start);
        lines.SetCurrentValue(SelectableTextBlock.SelectionStartProperty, Math.Clamp(from - part.Start, 0, part.End - part.Start));
        lines.SetCurrentValue(SelectableTextBlock.SelectionEndProperty, Math.Clamp(to - part.Start, 0, part.End - part.Start));
    }

    private void OnSight(object? sender, EffectiveViewportChangedEventArgs e)
    {
        sight = e.EffectiveViewport;
        sighted = true;
        sightMoved = true;
        InvalidateMeasure();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        anchors = this.FindAncestorOfType<IScrollAnchorProvider>();
        blocks = this.FindAncestorOfType<MarkdownBlocks>();
        blocks?.Jumping += OnJump;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        OnJump(null, EventArgs.Empty);
        blocks?.Jumping -= OnJump;
        blocks = null;
        anchors = null;
        sighted = false;
    }

    /// <summary>A scroll the page sets: no part anchors it.</summary>
    private void OnJump(object? sender, EventArgs e)
    {
        foreach (Part part in parts)
        {
            if (part.Lines is { } lines)
            {
                anchors?.UnregisterAnchorCandidate(lines);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double across = double.IsFinite(availableSize.Width) ? availableSize.Width : FirstWidth;
        if (across != width)
        {
            // Lines broken at another width end elsewhere at this one.
            width = across;
            Drop(0);
            LetGoOfFollowing();
            follows.Clear();
        }
        Size each = new(width, double.PositiveInfinity);
        // Down to a sight below the one shown, as the page draws its blocks; before any sight, the first part alone.
        double top = sighted ? sight.Top : 0;
        double bottom = sighted ? sight.Bottom + sight.Height : 0;
        double y = 0;
        for (int i = 0; ; i++)
        {
            if (i == parts.Count)
            {
                int start = i == 0 ? 0 : parts[i - 1].End;
                // None past the reach, nor where the sight is below all the block is thought to hold.
                if (start >= words.Text.Length || (i > 0 && (y >= bottom || y + Rest(y) < top)))
                {
                    break;
                }
                parts.Add(Lay(start));
                Follow();
            }
            Part part = parts[i];
            if (part.Lines is null && y + part.Height >= top && y <= bottom)
            {
                Make(part, new MarkdownLines(words, part.Start, part.End, page));
            }
            if (part.Lines is { } lines)
            {
                lines.Measure(each);
                double height = lines.DesiredSize.Height;
                if (!part.Fresh && Math.Abs(height - part.Height) >= 1)
                {
                    // Its look changed where its lines break (the code font): the parts laid out again from it.
                    Drop(i);
                    i--;
                    continue;
                }
                part.Fresh = false;
                part.Height = height;
            }
            y += part.Height;
        }
        if (sighted && sightMoved)
        {
            // Only a scroll lets parts go: typing in one an edit pushed past the reach makes none again.
            sightMoved = false;
            double reach = 2 * sight.Height;
            double at = 0;
            foreach (Part part in parts)
            {
                if (part.Lines is { } lines && (at + part.Height < sight.Top - reach || at > sight.Bottom + reach) && !lines.IsKeyboardFocusWithin)
                {
                    LetGo(lines);
                    part.Lines = null;
                }
                at += part.Height;
            }
        }
        LetGoOfFollowing();
        return new Size(width, y + Rest(y));
    }

    /// <summary>Lets go of the lines of the parts kept after a change that are not taken in yet, past the reach: each is kept
    /// for where it begins alone.</summary>
    private void LetGoOfFollowing()
    {
        foreach (Part waiting in follows)
        {
            if (waiting.Lines is { } lines)
            {
                LetGo(lines);
                waiting.Lines = null;
            }
        }
    }

    /// <summary>Lets go of the parts from one on, their lines too.</summary>
    private void Drop(int from)
    {
        for (int i = from; i < parts.Count; i++)
        {
            if (parts[i].Lines is { } lines)
            {
                LetGo(lines);
            }
        }
        parts.RemoveRange(from, parts.Count - from);
    }

    /// <summary>Lays out the part from a line's start: the lines of the words from there to about a part's length, but the
    /// last, which the words after it could break otherwise; or more where one line is that long.</summary>
    private Part Lay(int start)
    {
        // A part after a change ends where a kept one begins near it, where a line ends there.
        int? keptStart = follows.Count > 0 && follows[0].Start - start <= 2 * PartLength ? follows[0].Start : null;
        for (int length = PartLength; ; length *= 2)
        {
            // With no room a layout breaks no line: the words are one part.
            int limit = width <= 0 ? words.Text.Length : Math.Min(words.Text.Length, Math.Max(start + length, keptStart is { } kept ? kept + (PartLength / 4) : 0));
            MarkdownLines lines = new(words, start, limit, page);
            Part part = new(start, limit, 0) { Fresh = true };
            Make(part, lines);
            if (lines.Lay(width, keptStart) is (int end, double height))
            {
                part.End = end;
                part.Height = height;
                return part;
            }
            LetGo(lines);
        }
    }

    /// <summary>The parts kept after a change taken in where the last part laid out ends at one's start; those it passed
    /// over let go.</summary>
    private void Follow()
    {
        int end = parts[^1].End;
        while (follows.Count > 0 && follows[0].Start < end)
        {
            if (follows[0].Lines is { } gone)
            {
                LetGo(gone);
            }
            follows.RemoveAt(0);
        }
        if (follows.Count > 0 && follows[0].Start == end)
        {
            parts.AddRange(follows);
            follows = [];
        }
    }

    /// <summary>A part's lines among the block's, in the parts' order.</summary>
    private void Make(Part part, MarkdownLines lines)
    {
        part.Lines = lines;
        if (across is not null)
        {
            Share(part, lines);
        }
        lines.Classes.Add(kind);
        if (aligned is { } alignment)
        {
            lines.TextAlignment = alignment;
        }
        int at = 0;
        foreach (Part other in parts)
        {
            if (other == part || other.Start >= part.Start)
            {
                break;
            }
            at += other.Lines is null ? 0 : 1;
        }
        Children.Insert(Math.Min(at, Children.Count), lines);
    }

    private void LetGo(MarkdownLines lines)
    {
        anchors?.UnregisterAnchorCandidate(lines);
        Children.Remove(lines);
    }

    /// <summary>The height of the words past the last part laid out, at the characters a height of the parts laid out
    /// hold, or as the page estimates words before any is.</summary>
    private double Rest(double laid)
    {
        int left = words.Text.Length - (parts.Count == 0 ? 0 : parts[^1].End);
        if (left <= 0)
        {
            return 0;
        }
        int done = parts.Count == 0 ? 0 : parts[^1].End;
        return done > 0 && laid > 0 ? Math.Ceiling(left * laid / done) : MarkdownBlocks.Wrapped(left, width);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        bool anchoring = blocks?.Anchoring ?? false;
        foreach (Part part in parts)
        {
            if (part.Lines is { } lines)
            {
                Rect place = new(0, y, finalSize.Width, part.Height);
                lines.Arrange(place);
                if (anchoring && sighted && place.Intersects(sight))
                {
                    anchors?.RegisterAnchorCandidate(lines);
                }
                else
                {
                    anchors?.UnregisterAnchorCandidate(lines);
                }
            }
            y += part.Height;
        }
        return finalSize;
    }
}

/// <summary>A part of a long block's words, whole lines of it, selectable to copy and its links followed as a block of
/// Markdown's words (<see cref="MarkdownText"/>): laid out through a text source of its own over the block's words, no
/// run made of them, its words shaped once for every layout of it (a selection's, an arrange's) until their look changes.</summary>
public sealed class MarkdownLines : SelectableWords
{
    private readonly TextRunCache shaped = new();
    private readonly Dictionary<int, TextRunProperties> looks = [];
    private MarkdownWords words;
    private int start;
    private int limit;

    internal MarkdownLines(MarkdownWords words, int start, int limit, MarkdownPage page)
    {
        this.words = words;
        this.start = start;
        this.limit = limit;
        TextWrapping = TextWrapping.Wrap;
        Follow = link => page.Follow((Uri)link.Target);
        Tokens.Follow(this, Restyle);
        Show(limit);
    }

    /// <summary>The words as drawn.</summary>
    public string Shown => Text ?? "";

    /// <summary>Where its words begin in the block's.</summary>
    internal int Start => start;

    /// <summary>Where a link's first word is drawn among the lines, for a click on it.</summary>
    public Point PointOf(Uri target) => PointOf(WordLinks.First(l => Equals(l.Target, target)));

    /// <summary>Lays the part out at a width: its lines kept but the last, which the words past it could break otherwise,
    /// unless they end the block, and ending at <paramref name="preferred"/> where one of them does; where it ends and how
    /// tall it is, null where it kept no line.</summary>
    internal (int End, double Height)? Lay(double width, int? preferred)
    {
        using TextLayout laid = Layout(width, 0);
        IReadOnlyList<TextLine> lines = laid.TextLines;
        int keep = limit < words.Text.Length ? lines.Count - 1 : lines.Count;
        (int End, double Height, int Count)? chosen = null;
        int at = start;
        double height = 0;
        for (int i = 0; i < keep; i++)
        {
            at = Math.Min(at + lines[i].Length, limit);
            height += lines[i].Height;
            if (chosen is null || chosen.Value.End != preferred)
            {
                chosen = (at, height, i + 1);
            }
        }
        if (chosen is not { } part)
        {
            return null;
        }
        // The block's last lines hold the rest of its words, however few of them a line without room shows.
        int end = part.Count == keep && limit == words.Text.Length ? limit : part.End;
        MaxLines = end == limit ? 0 : part.Count;
        Show(end);
        return (end, part.Height);
    }

    /// <summary>Takes the block's changed words, its own alike in them, its place moved by <paramref name="shift"/>.</summary>
    internal void Take(MarkdownWords next, int shift)
    {
        words = next;
        start += shift;
        limit += shift;
    }

    /// <summary>Its words to a place, and the links among them.</summary>
    private void Show(int end)
    {
        Text = words.Text[start..end];
        List<WordsLink> mine = [];
        foreach (WordsLink link in words.Links)
        {
            if (link.End > start && link.Start < end)
            {
                mine.Add(new WordsLink(Math.Max(link.Start, start) - start, Math.Min(link.End, end) - start, link.Target));
            }
        }
        WordLinks = mine;
    }

    protected override TextLayout CreateTextLayout(string? text)
    {
        Size room = GetMaxSizeFromConstraint();
        return Layout(room.Width, MaxLines, room.Height);
    }

    private TextLayout Layout(double width, int maxLines, double height = double.PositiveInfinity)
    {
        GenericTextRunProperties plain = new(new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize,
            TextDecorations, Foreground, fontFeatures: FontFeatures);
        GenericTextParagraphProperties paragraph = new(FlowDirection, TextAlignment, true, false, plain, TextWrapping, LineHeight, 0, LetterSpacing);
        return new TextLayout(new Source(this), paragraph, TextTrimming, width, height, maxLines, shaped);
    }

    /// <summary>A look's properties beside the part's own, as a run of it would take them.</summary>
    private TextRunProperties PropertiesOf(MarkdownWords.Look look, bool linked)
    {
        int key = ((int)look << 1) | (linked ? 1 : 0);
        if (looks.TryGetValue(key, out TextRunProperties? made))
        {
            return made;
        }
        bool code = (look & MarkdownWords.Look.Code) != 0;
        FontFamily family = code ? this.TryFindResource(CodeFonts.Key, ActualThemeVariant, out object? font) && font is FontFamily coded ? coded : CodeEditor.CodeFont : FontFamily;
        Typeface typeface = new(family, (look & MarkdownWords.Look.Italic) != 0 ? FontStyle.Italic : FontStyle,
            (look & MarkdownWords.Look.Bold) != 0 ? FontWeight.Bold : FontWeight, FontStretch, FontVariations);
        IBrush? ink = linked ? Tokens.Find(this, TokenKeys.Link) ?? Foreground
            : (look & MarkdownWords.Look.Muted) != 0 ? Tokens.Find(this, TokenKeys.TextMuted) ?? Foreground : Foreground;
        made = new GenericTextRunProperties(typeface, FontSize, (look & MarkdownWords.Look.Underline) != 0 ? Avalonia.Media.TextDecorations.Underline : TextDecorations,
            ink, code ? Tokens.Find(this, TokenKeys.Hover) : null, fontFeatures: FontFeatures);
        looks[key] = made;
        return made;
    }

    /// <summary>Its look changed (the theme, the code font, its own font): shaped again.</summary>
    private void Restyle()
    {
        shaped.Invalidate();
        looks.Clear();
        InvalidateTextLayout();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontSizeProperty || change.Property == FontWeightProperty || change.Property == FontStyleProperty
            || change.Property == FontFamilyProperty || change.Property == FontStretchProperty || change.Property == FontVariationsProperty
            || change.Property == FlowDirectionProperty || change.Property == LetterSpacingProperty || change.Property == TextDecorationsProperty
            || change.Property == FontFeaturesProperty || change.Property == ForegroundProperty)
        {
            Restyle();
        }
    }

    /// <summary>The part's words from the block's, a stretch of one look a run, to the end it is laid out to.</summary>
    private readonly struct Source(MarkdownLines lines) : ITextSource
    {
        public TextRun? GetTextRun(int textSourceIndex)
        {
            int at = lines.start + textSourceIndex;
            if (at >= lines.limit)
            {
                return new TextEndOfParagraph();
            }
            MarkdownWords.Piece piece = lines.words.Pieces[lines.words.PieceAt(at)];
            int end = Math.Min(piece.End, lines.limit);
            return new TextCharacters(lines.words.Text.AsMemory(at, end - at), lines.PropertiesOf(piece.Look, piece.Link is not null));
        }
    }
}
