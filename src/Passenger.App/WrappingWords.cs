using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Words a person reads that wrap to their room (a note, a problem, a question, a title), every such words' one
/// way: they break only between words, and a word wider than the room (a long compound, a name of no spaces) ends in an
/// ellipsis, whole in its tip (<see cref="TrimmedTip"/>), never broken inside. Their layout is made from their text whole,
/// as TextBlock's own, through its text source, breaks a paragraph's last word wider than its line inside it even where
/// words are to overflow their line; words given as runs keep TextBlock's own. Those in the error's colour say why something
/// was refused or failed, so a screen reader is told them as they come.</summary>
public sealed class WrappingWords : TextBlock
{
    public WrappingWords()
    {
        TextWrapping = TextWrapping.WrapWithOverflow;
        TextTrimming = TextTrimming.CharacterEllipsis;
    }

    /// <summary>A control's content as its template lays it out (a check box's, a radio button's): words given as text as
    /// WrappingWords of them, a control as it is.</summary>
    public static IValueConverter OfContent { get; } = new FuncValueConverter<object?, object?>(content => content is string words ? new WrappingWords { Text = words } : content);

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if ((change.Property == TextProperty || change.Property == IsVisibleProperty) && IsVisible && Text is { Length: > 0 } && Classes.Contains(StyleClasses.Error)
            && this.IsAttachedToVisualTree() && this.FindLogicalAncestorOfType<ListBoxItem>() is null)
        {
            // Once what shows them is done: they may be put in place before the part holding them shows.
            UiThread.Post(() =>
            {
                if (IsEffectivelyVisible && Text is { } said)
                {
                    Announcer.Of(TopLevel.GetTopLevel(this))?.Tell(ShownWords.Of(this, TextProperty) is { } given && given.Shown == said ? given : Words.Verbatim(said), Urgency.Assertive, this);
                }
            });
        }
    }

    /// <summary>What stands in the words' place where the widest of them has no room (a link's title without its keys, which its
    /// tip says); null for words that are cut there.</summary>
    public string? Short { get; init; }

    /// <summary>Whether <see cref="Short"/> stands in their place in the room they have now.</summary>
    public bool IsShort => Short is not null && GetMaxSizeFromConstraint().Width < LeastWidth;

    /// <summary>The least width the words show whole in, broken wherever they may break: their widest word's.</summary>
    public double LeastWidth
    {
        get
        {
            using TextLayout broken = Laid(Text, TextAlignment.Left, TextTrimming.None, new Size(1, double.PositiveInfinity));
            return Math.Ceiling(broken.TextLines.Max(line => line.Width));
        }
    }

    protected override TextLayout CreateTextLayout(string? text)
    {
        if (Inlines is { Count: > 0 })
        {
            return base.CreateTextLayout(text);
        }
        return Laid(IsShort ? Short : text, IsMeasureValid ? TextAlignment : TextAlignment.Left, TextTrimming, GetMaxSizeFromConstraint());
    }

    private TextLayout Laid(string? text, TextAlignment alignment, TextTrimming trimming, Size room) =>
        new(text, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize, Foreground, alignment, TextWrapping, trimming,
            TextDecorations, FlowDirection, room.Width, room.Height, LineHeight, LetterSpacing, MaxLines, FontFeatures);
}
