using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Passenger.App.Vcs;

/// <summary>A ref's name as its label says it: cut from its start where it has less room than it takes, so its end stays,
/// the part that tells one branch or tag from another ("…0-3075"). One named with its remote first gives its remote's name
/// up for its start ("o/glyphs"), which then stays before the cut ("o/…3075"), so a remote's name is never cut in its
/// middle. <see cref="TextBlock.Text"/> is the name as git says it, which a screen reader hears.</summary>
public sealed class RefWords : TextBlock
{
    public RefWords() => TextTrimming = TextTrimming.LeadingCharacterEllipsis;

    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <summary>The words the label draws, whole: a tag's and a lone remote's branch's own name, its mark saying which it is;
    /// and those it first gives way to where its remote is named, with how many of their characters stay before a cut.</summary>
    public (string Words, (string Words, int Kept)? Shorter) Drawn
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
        TextLayout whole = base.CreateTextLayout(Drawn.Words ?? text);
        if (Drawn.Shorter is not { } shorter || whole.TextLines is not [{ HasCollapsed: true }, ..])
        {
            return whole;
        }
        whole.Dispose();
        Size room = GetMaxSizeFromConstraint();
        return new TextLayout(shorter.Words, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations), FontSize, Foreground,
            textTrimming: new TextLeadingPrefixTrimming("…", shorter.Kept), maxWidth: room.Width, maxHeight: room.Height, maxLines: 1);
    }
}
