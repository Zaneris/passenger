using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;

namespace Passenger.App;

/// <summary>Words a person reads that wrap to their room (a note, a problem, a question, a title), every such words' one
/// way: they break only between words, and a word wider than the room (a long compound, a name of no spaces) ends in an
/// ellipsis, whole in its tip (<see cref="TrimmedTip"/>), never broken inside. Their layout is made from their text whole,
/// as TextBlock's own, through its text source, breaks a paragraph's last word wider than its line inside it even where
/// words are to overflow their line; words given as runs keep TextBlock's own.</summary>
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

    /// <summary>How wide its widest word stands, each run between two places Unicode's line breaking lets it break (so a
    /// script written without spaces breaks between its characters) measured whole: the least it takes with no word cut;
    /// 0 with no words.</summary>
    public double WidestWord()
    {
        if (string.IsNullOrEmpty(Text))
        {
            return 0;
        }
        Typeface face = new(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations);
        double widest = 0;
        int start = 0;
        LineBreakEnumerator breaks = new(Text.AsSpan());
        while (breaks.MoveNext(out LineBreak at))
        {
            using TextLayout word = new(Text[start..at.PositionMeasure], face, FontSize, null, letterSpacing: LetterSpacing, fontFeatures: FontFeatures);
            widest = Math.Max(widest, word.Width);
            start = at.PositionWrap;
        }
        return Math.Ceiling(widest);
    }

    protected override TextLayout CreateTextLayout(string? text)
    {
        if (Inlines is { Count: > 0 })
        {
            return base.CreateTextLayout(text);
        }
        Size room = GetMaxSizeFromConstraint();
        return new TextLayout(text, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize, Foreground,
            IsMeasureValid ? TextAlignment : TextAlignment.Left, TextWrapping, TextTrimming, TextDecorations, FlowDirection, room.Width, room.Height,
            LineHeight, LetterSpacing, MaxLines, FontFeatures);
    }
}
