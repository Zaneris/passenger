using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A stretch of words a click follows: where it begins and ends among them, and what it leads to (a page's
/// address, a symbol's key), which the words hand to <see cref="SelectableWords.Follow"/>.</summary>
public readonly record struct WordsLink(int Start, int End, object Target);

/// <summary>Words to read and copy (code, a Markdown page's, a value in Details), laid out a rounding error wider than
/// the width they measured where they are given that width: the text's formatter sums a line's advances with an error of
/// its own, so given its own measured width (as a box sized to them gives it wherever that width falls on a pixel at the
/// scale in force, code's at 1.25 and 2) it wraps the line's last word to a line there is no height for, cutting the words
/// short. Their links (<see cref="WordLinks"/>) are one way everywhere: the hand and an underline over the one the pointer
/// is on, a click on it that selected nothing following it, and the one the keys stepped to ringed (<see cref="Stepped"/>).</summary>
public class SelectableWords : SelectableTextBlock
{
    /// <summary>A millionth of a unit: far above a line's error in summing its advances, far below a pixel at any scale.</summary>
    private const double RoundingError = 1e-6;

    /// <summary>The pointer over a link, made once for every block: a move over one makes none.</summary>
    private static Cursor? hand;

    /// <summary>The width the words last measured, before the layout rounded it.</summary>
    private double measured;

    private IReadOnlyList<WordsLink> links = [];

    /// <summary>The link the pointer is on, underlined; null for none.</summary>
    private WordsLink? pointed;

    /// <summary>The link the keys stepped to (<see cref="Stepped"/>); null for none.</summary>
    private WordsLink? stepped;

    /// <summary>The link a press began on, followed where the press ends as a click on it.</summary>
    private WordsLink? pressed;

    private readonly bool breaksAtParts;

    /// <summary>Words breaking at their parts take their text with the breaks in it.</summary>
    static SelectableWords() => TextProperty.OverrideMetadata<SelectableWords>(new StyledPropertyMetadata<string?>(
        coerce: (words, text) => words is SelectableWords { breaksAtParts: true } && text is not null ? TrimmedTip.Parted(text) : text));

    /// <summary>A link stepped to is ringed in the theme's focus colour as the words draw, drawn again as the theme changes;
    /// a copy of words breaking at their parts leaves the breaks out.</summary>
    public SelectableWords()
    {
        Tokens.Follow(this, InvalidateVisual);
        AddHandler(CopyingToClipboardEvent, (_, copying) =>
        {
            if (breaksAtParts && SelectedText is { } selected && selected.Contains(TrimmedTip.PartBreak, StringComparison.Ordinal))
            {
                copying.Handled = true;
                IdeErrors.Observe(ClipboardText.CopyAsync(this, selected.Replace(TrimmedTip.PartBreak.ToString(), string.Empty, StringComparison.Ordinal)));
            }
        });
    }

    /// <summary>Words that, where <paramref name="breaksAtParts"/>, wrap between a name's or an address's parts
    /// (<see cref="TrimmedTip.Parted"/>), a long host at its dots rather than inside a label, wherever they must wrap.</summary>
    public SelectableWords(bool breaksAtParts) : this() => this.breaksAtParts = breaksAtParts;

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    /// <summary>The stretches a click follows, by their place in the words as drawn.</summary>
    public IReadOnlyList<WordsLink> WordLinks
    {
        get => links;
        set
        {
            links = value;
            if (pointed is { } link && !value.Contains(link))
            {
                Hover(null);
            }
        }
    }

    /// <summary>Follows a link clicked; nothing without.</summary>
    public Action<WordsLink>? Follow { get; set; }

    /// <summary>The link the keys stepped to among words that hold them (a card's Tab), which Enter follows: underlined as
    /// the pointer's is and ringed as what has the keys is (<see cref="FocusRing"/>); null for none.</summary>
    public WordsLink? Stepped
    {
        get => stepped;
        set
        {
            if (stepped != value)
            {
                stepped = value;
                // The ring stands outside the words it surrounds, at a line's start, its end and the first line's top past them all.
                ClipToBounds = value is null;
                InvalidateVisual();
            }
        }
    }

    /// <summary>Selects the words whole, as Select All does, in the menu or by its keys: a block's whole where the words are
    /// a part of one.</summary>
    public virtual void SelectWhole() => SelectAll();

    /// <summary>A link's words, as drawn.</summary>
    public string TextOf(WordsLink link) => ((Inlines is { Count: > 0 } runs ? runs.Text : Text) ?? string.Empty)[link.Start..link.End];

    /// <summary>Where a link is drawn among the words, every line of it within.</summary>
    public Rect BoundsOf(WordsLink link) =>
        TextLayout.HitTestTextRange(link.Start, link.End - link.Start).Aggregate(default(Rect), (all, run) => all == default ? run : all.Union(run))
            .Translate(new Vector(Padding.Left, Padding.Top));

    /// <summary>The link drawn at a point of the words, or null: the one whose words are drawn there, on any of its lines.</summary>
    public WordsLink? WordLinkAt(Point point)
    {
        if (links.Count == 0)
        {
            return null;
        }
        Point inText = point - new Point(Padding.Left, Padding.Top);
        // Not the hit's IsInside, which is false below a block's first line.
        int at = TextLayout.HitTestPoint(inText).TextPosition;
        foreach (WordsLink link in links)
        {
            if (at >= link.Start && at < link.End && TextLayout.HitTestTextRange(link.Start, link.End - link.Start).Any(drawn => drawn.Contains(inText)))
            {
                return link;
            }
        }
        return null;
    }

    /// <summary>Where a link's first word is drawn among the words, for a click on it.</summary>
    public Point PointOf(WordsLink link) =>
        TextLayout.HitTestTextRange(link.Start, link.End - link.Start).First().Center + new Point(Padding.Left, Padding.Top);

    protected override Size MeasureOverride(Size availableSize)
    {
        Size size = base.MeasureOverride(availableSize);
        measured = size.Width;
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize) =>
        base.ArrangeOverride(Math.Abs(finalSize.Width - measured) < RoundingError ? finalSize.WithWidth(measured + RoundingError) : finalSize);

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        base.RenderTextLayout(context, origin);
        if (Foreground is not { } ink)
        {
            return;
        }
        if (pointed is { } link)
        {
            Underline(link);
        }
        if (stepped is { } held)
        {
            if (held != pointed)
            {
                Underline(held);
            }
            Pen ring = new(Tokens.Brush(this, TokenKeys.Focus), FocusRing.RingWidth);
            foreach (Rect run in TextLayout.HitTestTextRange(held.Start, held.End - held.Start))
            {
                context.DrawRectangle(null, ring, new RoundedRect(run.Translate(origin).Inflate(FocusRing.RingWidth / 2), FocusRing.RingWidth));
            }
        }

        void Underline(WordsLink under)
        {
            Pen pen = new(ink);
            foreach (Rect run in TextLayout.HitTestTextRange(under.Start, under.End - under.Start))
            {
                double y = origin.Y + run.Bottom - 1;
                context.DrawLine(pen, new Point(origin.X + run.Left, y), new Point(origin.X + run.Right, y));
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        pressed = e.ClickCount == 1 && e.KeyModifiers == KeyModifiers.None && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            ? WordLinkAt(e.GetPosition(this)) : null;
        base.OnPointerPressed(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (links.Count == 0)
        {
            return;
        }
        WordsLink? link = WordLinkAt(e.GetPosition(this));
        if (pressed is not null && (pressed != link || SelectionStart != SelectionEnd))
        {
            pressed = null;
        }
        Hover(link);
    }

    protected override void OnTapped(TappedEventArgs e)
    {
        base.OnTapped(e);
        WordsLink? link = pressed;
        pressed = null;
        if (link is { } chosen && SelectionStart == SelectionEnd && chosen == WordLinkAt(e.GetPosition(this)))
        {
            e.Handled = true;
            Follow?.Invoke(chosen);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        pressed = null;
        Hover(null);
        base.OnPointerExited(e);
    }

    /// <summary>The pointer now on <paramref name="link"/>, or on none: its hand and underline drawn again only where that
    /// changed.</summary>
    private void Hover(WordsLink? link)
    {
        if (pointed == link)
        {
            return;
        }
        pointed = link;
        if (link is null)
        {
            ClearValue(CursorProperty);
        }
        else
        {
            Cursor = hand ??= new Cursor(StandardCursorType.Hand);
        }
        InvalidateVisual();
    }
}
