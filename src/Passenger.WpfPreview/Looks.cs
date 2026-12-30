using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Passenger.Core;

namespace Passenger.WpfPreview;

/// <summary>How WPF draws an element (<see cref="ElementLook"/>), for whoever can't see the picture: what cuts it off for
/// good, and the words in it with the room they ask for.</summary>
internal static class Looks
{
    /// <summary>An element's look in <paramref name="root"/>, whose top lies <paramref name="top"/> down the picture, what
    /// <paramref name="apart"/> says is another element of the file telling its own words.</summary>
    public static ElementLook Of(UIElement element, FrameworkElement root, double top, Func<Visual, bool> apart)
    {
        (LookBox? seen, LookBox? inView) = LookRoom.Of(BoxIn(element, root, top), Around(element, root, top));
        List<LookWords> words = [];
        Stack<Visual> left = new([element]);
        while (left.Count > 0)
        {
            Visual at = left.Pop();
            if (WordsOf(at, root, top) is { } said)
            {
                words.Add(said);
                continue;
            }
            for (int i = VisualTreeHelper.GetChildrenCount(at) - 1; i >= 0; i--)
            {
                if (VisualTreeHelper.GetChild(at, i) is Visual child && child is not UIElement { IsVisible: false } && !apart(child))
                {
                    left.Push(child);
                }
            }
        }
        return new ElementLook
        {
            Seen = seen,
            InView = inView,
            Words = words.Count == 0 ? null : words,
            Disabled = element.IsEnabled ? null : true,
            Used = element.IsHitTestVisible && element is TextBlock or Label or ButtonBase or TextBoxBase or PasswordBox or Selector or RangeBase ? true : null,
        };
    }

    private static LookBox BoxIn(UIElement element, FrameworkElement root, double top) => BoxIn(element, new Rect(element.RenderSize), root, top);

    private static LookBox BoxIn(UIElement element, Rect part, FrameworkElement root, double top)
    {
        Rect box = element == root ? part : element.TransformToAncestor(root).TransformBounds(part);
        return new LookBox(box.X, top + box.Y, box.Width, box.Height);
    }

    /// <summary>What an element lies in, from the nearest out to the picture's root.</summary>
    private static IEnumerable<LookHolder> Around(UIElement element, FrameworkElement root, double top)
    {
        for (DependencyObject? at = element == root ? null : VisualTreeHelper.GetParent(element); at is not null; at = at == root ? null : VisualTreeHelper.GetParent(at))
        {
            if (at is UIElement holder)
            {
                ScrollContentPresenter? scrolls = at as ScrollContentPresenter;
                // WPF clips what is laid out larger than its room too, by the layout's own clip.
                yield return new LookHolder(BoxIn(holder, root, top), holder.ClipToBounds || at == root || scrolls is not null || VisualTreeHelper.GetClip(holder) is not null,
                    scrolls?.CanHorizontallyScroll == true, scrolls?.CanVerticallyScroll == true);
            }
        }
    }

    /// <summary>The words a visual draws itself, a text block's, a text box's or a password box's dots; null for one that draws none.</summary>
    private static LookWords? WordsOf(Visual visual, FrameworkElement root, double top)
    {
        switch (visual)
        {
            case TextBox { Text.Length: > 0 } box:
                return new LookWords(box.Text, BoxIn(box, root, top), box.FontSize) { Bold = IsBold(box.FontWeight) };
            case PasswordBox { Password.Length: > 0 } secret:
                return new LookWords(new string(secret.PasswordChar, secret.Password.Length), BoxIn(secret, root, top), secret.FontSize);
            case TextBlock block when !string.IsNullOrWhiteSpace(block.Text):
                (double? wide, double? high, Rect drawn) = Asks(block);
                return new LookWords(block.Text, BoxIn(block, drawn, root, top), block.FontSize) { Bold = IsBold(block.FontWeight), AsksWidth = wide, AsksHeight = high };
            default:
                return null;
        }
    }

    private static bool? IsBold(FontWeight weight) => weight >= FontWeights.Bold ? true : null;

    /// <summary>The width a text block's words ask for on one line, or the height of them all where they wrap, where its box gives
    /// less; and the part of the block they are drawn in.</summary>
    private static (double? Width, double? Height, Rect Drawn) Asks(TextBlock block)
    {
        Size room = new(Math.Max(0, block.ActualWidth - block.Padding.Left - block.Padding.Right), Math.Max(0, block.ActualHeight - block.Padding.Top - block.Padding.Bottom));
        FormattedText laid = new(block.Text, System.Globalization.CultureInfo.CurrentCulture, block.FlowDirection,
            new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, Brushes.Black, 1);
        double? wide = null;
        double? high = null;
        if (block.TextWrapping == TextWrapping.NoWrap)
        {
            wide = laid.WidthIncludingTrailingWhitespace > room.Width + LookRoom.Least ? laid.WidthIncludingTrailingWhitespace : null;
        }
        else
        {
            laid.MaxTextWidth = Math.Max(1, room.Width);
            high = laid.Height > room.Height + LookRoom.Least ? laid.Height : null;
        }
        double width = Math.Min(laid.Width, room.Width);
        double from = block.TextAlignment switch { TextAlignment.Center => (room.Width - width) / 2, TextAlignment.Right => room.Width - width, _ => 0 };
        return (wide, high, new Rect(block.Padding.Left + from, block.Padding.Top, width, Math.Min(laid.Height, room.Height)));
    }
}
