using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Every tag and badge beside what a row or a page says, made one way (Shell.axaml's <c>Border.tag</c>,
/// <c>Border.kindBadge</c> and <c>Border.initials</c>): a tag's words at the caption's step, muted unless it is given a
/// colour, on a ground only where it is given one, a method's alone bold; a symbol kind's letter on its colour; a solution's
/// initials, both marks rather than words, which a screen reader hears nothing of. UiRulesTests refuses their classes named
/// anywhere else.</summary>
public static class Tags
{
    /// <summary>How wide and tall a symbol kind's badge is, in every list.</summary>
    public const double KindSize = 16;

    /// <summary>A tag of words (transitive, a Git ref, a health, Not installed): muted, else in <paramref name="colour"/>'s
    /// token; on <paramref name="ground"/>'s token where it is given one. Its words end in an ellipsis where it is held
    /// narrower than they are.</summary>
    public static Border Of(string? words, string? colour = null, string? ground = null) =>
        Around(new TextBlock { Text = words, TextTrimming = TextTrimming.CharacterEllipsis }, colour, ground);

    /// <summary>A tag of words that cut themselves their own way (a ref's, <see cref="Vcs.RefWords"/>), otherwise as
    /// <see cref="Of"/> makes one.</summary>
    public static Border Around(TextBlock text, string? colour = null, string? ground = null)
    {
        text.Classes.Add(StyleClasses.Caption);
        text.VerticalAlignment = VerticalAlignment.Center;
        if (colour is null)
        {
            text.Classes.Add(StyleClasses.Muted);
        }
        else
        {
            text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(colour));
        }
        Border tag = new() { Classes = { StyleClasses.Tag }, VerticalAlignment = VerticalAlignment.Center, Child = text };
        if (ground is not null)
        {
            tag.Bind(Border.BackgroundProperty, tag.GetResourceObservable(ground));
        }
        return tag;
    }

    /// <summary>A tag of words said in the person's language, said again as the language changes, as
    /// <see cref="Of"/> makes one.</summary>
    public static Border Said(Passenger.Core.Words words, string? colour = null, string? ground = null)
    {
        Border tag = Of(null, colour, ground);
        ShownWords.Set(WordsOf(tag), TextBlock.TextProperty, words);
        return tag;
    }

    /// <summary>An HTTP method's tag: its name in the code font, bold at the badge's step and centred, every method's tag one
    /// least width so the paths after them line up; its colour set by the row (<see cref="WordsOf"/>).</summary>
    public static Border Method(string method)
    {
        TextBlock text = new TextBlock { Classes = { StyleClasses.BadgeText }, Text = method, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.InCodeFont();
        return new Border { Classes = { StyleClasses.Tag }, MinWidth = MethodWidth, VerticalAlignment = VerticalAlignment.Center, Child = text };
    }

    /// <summary>The least width of a method's tag: DELETE's.</summary>
    private const double MethodWidth = 52;

    /// <summary>The words a tag shows, for a row to change.</summary>
    public static TextBlock WordsOf(Border tag) => tag.Child is DockPanel { Children: [RowIcon, TextBlock marked] } ? marked : (TextBlock)tag.Child!;

    /// <summary>A tag of <see cref="Around"/>'s marked by an icon before its words, in <paramref name="colour"/>'s token (a
    /// remote's branch in the Git log's label): the mark, hidden until the row that shows the tag shows it.</summary>
    public static RowIcon Mark(Border tag, string icon, string colour)
    {
        TextBlock words = WordsOf(tag);
        RowIcon mark = RowIcon.Glyph(icon);
        mark.ForegroundKey = colour;
        mark.Margin = new Thickness(0, 0, MarkGap, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.IsVisible = false;
        DockPanel.SetDock(mark, Dock.Left);
        tag.Child = null;
        tag.Child = new DockPanel { Children = { mark, words } };
        return mark;
    }

    /// <summary>The room a tag's mark takes before its words, its gap from them in it.</summary>
    public const double MarkRoom = RowIcon.GlyphSize + MarkGap;

    private const double MarkGap = Gaps.Hair;

    /// <summary>A symbol kind's badge (Go to Symbol, completion): its letter in the badges' text colour, on a ground the row
    /// gives by its kind.</summary>
    public static Border Kind(out TextBlock letter)
    {
        letter = new TextBlock { Classes = { StyleClasses.BadgeText }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        letter.Bind(TextBlock.ForegroundProperty, letter.GetResourceObservable(TokenKeys.BadgeText));
        AutomationProperties.SetAccessibilityView(letter, AccessibilityView.Raw);
        return new Border { Width = KindSize, Height = KindSize, Classes = { StyleClasses.KindBadge }, VerticalAlignment = VerticalAlignment.Center, Child = letter };
    }

    /// <summary>A control's number in its form's Tab order, over the form's drawing: on the accent once it was given one now.</summary>
    public static Border Number()
    {
        TextBlock number = new() { Classes = { StyleClasses.BadgeText }, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(number, AccessibilityView.Raw);
        return new Border { Classes = { StyleClasses.Tag, StyleClasses.TabNumber }, Child = number };
    }

    /// <summary>A solution's initials on a badge (a recent one's on the Welcome screen).</summary>
    public static Border Initials(out TextBlock letters)
    {
        letters = new TextBlock { Classes = { StyleClasses.BadgeText } };
        AutomationProperties.SetAccessibilityView(letters, AccessibilityView.Raw);
        return new Border { Classes = { StyleClasses.Initials }, VerticalAlignment = VerticalAlignment.Center, Child = letters };
    }
}
