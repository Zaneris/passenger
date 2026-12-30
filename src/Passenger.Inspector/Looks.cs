using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Passenger.Core;

namespace Passenger.Inspector;

/// <summary>How Avalonia draws an element (<see cref="ElementLook"/>), for whoever can't see the picture: what cuts it off
/// for good, and the words in it with the room they ask for. Linked into MAUI's previewer, which draws with Avalonia
/// too.</summary>
internal static class Looks
{
    /// <summary>An element's look in <paramref name="top"/>, what <paramref name="apart"/> says is another element of the file
    /// telling its own words.</summary>
    public static ElementLook Of(Visual element, Visual top, Func<Visual, bool> apart)
    {
        (LookBox? seen, LookBox? inView) = LookRoom.Of(BoxIn(element, top), Around(element, top));
        List<LookWords> words = [];
        Stack<Visual> left = new([element]);
        while (left.TryPop(out Visual? at))
        {
            if (WordsOf(at, top) is { } said)
            {
                words.Add(said);
                continue;
            }
            foreach (Visual child in at.GetVisualChildren().Reverse().Where(c => c is { IsVisible: true, Opacity: > 0 } && !apart(c)))
            {
                left.Push(child);
            }
        }
        return new ElementLook
        {
            Seen = seen,
            InView = inView,
            Words = words.Count == 0 ? null : words,
            Disabled = element is InputElement { IsEffectivelyEnabled: false } ? true : null,
            Used = element is not TopLevel && element is InputElement { IsHitTestVisible: true } and ({ Focusable: true } or TextBlock) ? true : null,
        };
    }

    private static LookBox BoxIn(Visual visual, Visual top) => BoxIn(visual, new Rect(visual.Bounds.Size), top);

    private static LookBox BoxIn(Visual visual, Rect part, Visual top)
    {
        Rect box = visual == top ? part : visual.TransformToVisual(top) is { } matrix ? part.TransformToAABB(matrix) : default;
        return new LookBox(box.X, box.Y, box.Width, box.Height);
    }

    /// <summary>What an element lies in, from the nearest out to the top.</summary>
    private static IEnumerable<LookHolder> Around(Visual element, Visual top)
    {
        for (Visual? at = element.GetVisualParent(); at is not null; at = at == top ? null : at.GetVisualParent())
        {
            ScrollContentPresenter? scrolls = at as ScrollContentPresenter;
            yield return new LookHolder(BoxIn(at, top), at.ClipToBounds || at == top, scrolls?.CanHorizontallyScroll == true, scrolls?.CanVerticallyScroll == true);
        }
    }

    /// <summary>The words a visual draws itself, a text block's or a text box's; null for one that draws none.</summary>
    private static LookWords? WordsOf(Visual visual, Visual top)
    {
        switch (visual)
        {
            // What is typed scrolls in its box, so it asks for no more room; a password is as long as it is shown.
            case TextPresenter { Text.Length: > 0 } typed:
                string shown = typed.PasswordChar is not '\0' and var dot ? new string(dot, typed.Text.Length) : typed.Text;
                return new LookWords(shown, BoxIn(typed, top), typed.FontSize) { Bold = IsBold(typed.FontWeight) };
            case TextBlock block when (block.Inlines is { Count: > 0 } inlines ? inlines.Text : block.Text) is { Length: > 0 } text && !string.IsNullOrWhiteSpace(text):
                (double? wide, double? high) = Asks(block, text);
                return new LookWords(text, BoxIn(block, Drawn(block), top), block.FontSize) { Bold = IsBold(block.FontWeight), AsksWidth = wide, AsksHeight = high };
            default:
                return null;
        }
    }

    /// <summary>The part of a text block its lines are drawn in, which is less than its box where the text is short.</summary>
    private static Rect Drawn(TextBlock block)
    {
        IReadOnlyList<TextLine> lines = block.TextLayout.TextLines;
        double from = lines.Select(line => line.Start).DefaultIfEmpty(0).Min();
        double to = lines.Select(line => line.Start + line.Width).DefaultIfEmpty(0).Max();
        return new Rect(block.Padding.Left + from, block.Padding.Top, Math.Max(0, to - from), block.TextLayout.Height).Intersect(new Rect(block.Bounds.Size));
    }

    private static bool? IsBold(FontWeight weight) => weight >= FontWeight.Bold ? true : null;

    /// <summary>The width a text block's words ask for on their lines and the height of them all, where its box gives less:
    /// one trimmed is laid out whole to ask.</summary>
    private static (double? Width, double? Height) Asks(TextBlock block, string text)
    {
        TextLayout laid = block.TextLayout;
        Size room = block.Bounds.Size.Deflate(block.Padding);
        double wide = laid.TextLines.Any(line => line.HasCollapsed)
            ? new TextLayout(text, new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, null).WidthIncludingTrailingWhitespace
            : laid.TextLines.Select(line => line.Width).DefaultIfEmpty(0).Max();
        // Wrapped and still too wide is one long word; trimmed at its last line, a text that lacks height.
        return (wide > room.Width + LookRoom.Least && (block.TextWrapping == TextWrapping.NoWrap || laid.TextLines.Count == 1) ? wide : null, laid.Height > room.Height + LookRoom.Least ? laid.Height : null);
    }
}
