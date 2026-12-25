using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Passenger.Text;

namespace Passenger.App;

/// <summary>A row's name in a list a query narrows, one control in every such list (Go to File, Symbol and Everything, File
/// Structure, Recent Files, the Switcher, the open tabs, Find Action, a choice): the characters the query found it by bold
/// (<see cref="FuzzyMatch.Places"/>). The query is its list's (<see cref="QueryProperty"/>), so a row that stays while more is
/// typed follows it. The bold is the layout's alone: runs of its own would take the words' text from them.</summary>
public sealed class FoundName : TextBlock
{
    /// <summary>What a list's rows were found by, inherited by the names in them.</summary>
    public static readonly AttachedProperty<string> QueryProperty =
        AvaloniaProperty.RegisterAttached<FoundName, Control, string>("Query", string.Empty, inherits: true);

    public FoundName()
    {
        VerticalAlignment = VerticalAlignment.Center;
        TextTrimming = TextTrimming.CharacterEllipsis;
    }

    /// <summary>The characters bold now, by their places in the name.</summary>
    public IReadOnlyList<TextRange> Found { get; private set; } = [];

    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <summary>Has a list's rows show what they were found by.</summary>
    public static void SetQuery(Control list, string query) => list.SetValue(QueryProperty, query);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == QueryProperty)
        {
            Found = FuzzyMatch.Places(GetValue(QueryProperty), Text ?? string.Empty);
            InvalidateTextLayout();
        }
    }

    protected override TextLayout CreateTextLayout(string? text)
    {
        if (Found.Count == 0)
        {
            return base.CreateTextLayout(text);
        }
        GenericTextRunProperties bold = new(new Typeface(FontFamily, FontStyle, FontWeight.Bold, FontStretch, FontVariations), FontSize, TextDecorations, Foreground, fontFeatures: FontFeatures);
        Size room = GetMaxSizeFromConstraint();
        return new TextLayout(text, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize, Foreground, textTrimming: TextTrimming,
            flowDirection: FlowDirection, maxWidth: room.Width, maxHeight: room.Height, lineHeight: LineHeight, letterSpacing: LetterSpacing, maxLines: 1, fontFeatures: FontFeatures,
            textStyleOverrides: [.. Found.Select(place => new ValueSpan<TextRunProperties>(place.Start, place.Length, bold))]);
    }
}
