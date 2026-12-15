using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Passenger.App.Vcs;

/// <summary>A ref's name as its label says it: cut from its start where it has less room than it takes, so its end stays,
/// the part that tells one branch or tag from another ("…0-3075"). One named with its remote first gives its remote's name
/// up for its start (<see cref="Shorter"/>, "o/glyphs"), which then stays before the cut ("o/…3075"), so a remote's name is
/// never cut in its middle. <see cref="TextBlock.Text"/> stays the whole name.</summary>
public sealed class RefWords : TextBlock
{
    public RefWords() => TextTrimming = TextTrimming.LeadingCharacterEllipsis;

    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <summary>The name as it first gives way, and how many of its characters stay before a cut: with its remote's start in
    /// the remote's place, or a tag's without its mark; null for a name cut as it is.</summary>
    public (string Words, int Kept)? Shorter
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateMeasure();
            }
        }
    }

    protected override TextLayout CreateTextLayout(string? text)
    {
        TextLayout whole = base.CreateTextLayout(text);
        if (Shorter is not { } shorter || whole.TextLines is not [{ HasCollapsed: true }, ..])
        {
            return whole;
        }
        whole.Dispose();
        Size room = GetMaxSizeFromConstraint();
        return new TextLayout(shorter.Words, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize, Foreground,
            textTrimming: new TextLeadingPrefixTrimming("…", shorter.Kept), maxWidth: room.Width, maxHeight: room.Height, maxLines: 1);
    }
}
