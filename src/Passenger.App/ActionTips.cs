using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>An action button's tip (the toolbar's, a tool window's) that names its action's shortcut ("Step Over (F10)") as
/// the keymap in force has it, or words that name it (an empty state's link, a box's placeholder): said again as the
/// window follows a changed keymap (another keymap chosen, a shortcut set) or language and as the control is shown again,
/// so it never names keys that no longer run it. A place that takes another action's keys for its own names those
/// (<see cref="AppActions.KeysIn"/>).</summary>
public static class ActionTips
{
    private static readonly AttachedProperty<Tip?> TipProperty = AvaloniaProperty.RegisterAttached<Control, Tip?>("Tip", typeof(ActionTips));

    /// <summary>Gives a control the tip of an action named in words, and those words, without the keys, as the name a
    /// screen reader says for it; with <paramref name="about"/>, what to know of it before it is pressed (what it costs) on
    /// a line of its own under them.</summary>
    public static void Set(Control control, string action, Words words, Words? about = null)
    {
        ShownWords.Set(control, AutomationProperties.NameProperty, words);
        if (control.GetValue(TipProperty) is null)
        {
            // A hidden tool window's buttons are out of the tree when the keymap changes.
            control.AttachedToVisualTree += (_, _) => Show(control);
        }
        control.SetValue(TipProperty, new Tip(action, words, null) { About = about });
        Show(control);
    }

    /// <summary>Says <paramref name="about"/> under a control's action tip, on a line of its own after the action's name and
    /// keys (what waits for it), or takes those words away with null; a control with no action tip is left as it is.</summary>
    public static void About(Control control, Words? about)
    {
        if (control.GetValue(TipProperty) is { Text: null } tip)
        {
            control.SetValue(TipProperty, tip with { About = about });
            Show(control);
        }
    }

    /// <summary>Has a control with an action's tip say what a press on it comes to now, in its tip and as its name, with the
    /// keys of the action it runs then; what is said under them stays.</summary>
    public static void Rename(Control control, ProgramButton now)
    {
        if (control.GetValue(TipProperty) is { Text: null } tip && (tip.Action != now.Action || !Equals(tip.Words, now.Said)))
        {
            ShownWords.Set(control, AutomationProperties.NameProperty, now.Said);
            control.SetValue(TipProperty, tip with { Action = now.Action, Words = now.Said });
            Show(control);
        }
    }

    /// <summary>Gives a block, a box's placeholder or a link's words naming an action's keys, made from the keys' display,
    /// null while nothing runs it.</summary>
    public static void SetWords(Control control, string action, Func<Words?, Words> words) => Say(control, action, keys => words(keys(action)));

    /// <summary>Gives a box's placeholder words naming an action's keys, as <see cref="SetWords(Control, string, Func{Words?, Words})"/>
    /// does, and <paramref name="shorter"/> in their place wherever the whole would end in an ellipsis in the box's room,
    /// the whole words its tip then: chosen again as the box's width, the keymap or the language changes.</summary>
    public static void SetWords(TextBox box, string action, Func<Words?, Words> words, Func<Words?, Words> shorter)
    {
        // Given words anew (a filter renamed), the box already follows its width.
        bool follows = box.GetValue(TipProperty) is { Shorter: not null };
        Say(box, action, keys => words(keys(action)), keys => shorter(keys(action)));
        if (!follows)
        {
            box.SizeChanged += (_, change) =>
            {
                if (change.WidthChanged)
                {
                    Show(box);
                }
            };
        }
    }

    /// <summary>An action's name with its keys after it, as every tip and empty text names them, or the name alone while
    /// nothing runs it.</summary>
    public static Words Named(Words name, Words? keys) => keys is null ? name : SharedWords.WithKeys(name, keys);

    /// <summary>The action whose keys a control's tip names, or null for one with no such tip.</summary>
    public static string? ActionOf(Control control) => control.GetValue(TipProperty)?.Action;

    private static void Say(Control control, string action, Func<Func<string, Words?>, Words> words, Func<Func<string, Words?>, Words>? shorter = null)
    {
        if (control.GetValue(TipProperty) is null)
        {
            control.AttachedToVisualTree += (_, _) => Show(control);
        }
        control.SetValue(TipProperty, new Tip(action, string.Empty, words) { Shorter = shorter });
        Show(control);
    }

    /// <summary>The control's tip as the keymap in force has its action's keys now, or null for one with no such tip.</summary>
    public static string? Of(Control control) => Said(control)?.Shown;

    /// <summary>The control's tip as <see cref="Of"/> says it, as Words.</summary>
    public static Words? Said(Control control) => control.GetValue(TipProperty) is { Text: null } tip
        ? tip.About is { } about ? SharedWords.Explained(Named(tip.Words, Keys(tip.Action)), about) : Named(tip.Words, Keys(tip.Action))
        : null;

    /// <summary>An action's keys in words as the keymap in force has them now (<see cref="KeyWords"/>), those of the action
    /// whose keys it takes where it takes another's (<see cref="AppActions.KeysIn"/>), or null while nothing runs it: for
    /// words said once (a status), which no later keymap changes.</summary>
    public static Words? Keys(string action) => KeyWords.Of(AppActions.Keymap(), AppActions.KeysIn(action));

    /// <summary>Every such tip shown under a window said again, after the keymap or the language in force changed.</summary>
    public static void Follow(Visual within)
    {
        foreach (Control control in within.GetVisualDescendants().OfType<Control>().Where(c => c.GetValue(TipProperty) is not null))
        {
            Show(control);
        }
    }

    /// <summary>The tip in force, unless the button is showing its work's stage, which <see cref="ActionButtons"/> puts back.</summary>
    private static void Show(Control control)
    {
        if (control.GetValue(TipProperty) is { Text: { } words } tip)
        {
            // Through ShownWords, so a change of language says these words again, never those the control was made with.
            AvaloniaProperty? shown = control switch
            {
                TextBox => TextBox.PlaceholderTextProperty,
                TextBlock => TextBlock.TextProperty,
                ContentControl => ContentControl.ContentProperty,
                _ => null,
            };
            if (shown is null)
            {
                return;
            }
            Words whole = words(Keys);
            Words? cut = tip.Shorter is { } shorter && control is TextBox box && !Fits(box, whole.Shown) ? shorter(Keys) : null;
            ShownWords.Set(control, shown, cut ?? whole);
            if (tip.Shorter is not null)
            {
                ShownWords.Set(control, ToolTip.TipProperty, cut is null ? null : whole);
            }
        }
        else if (!ActionButtons.IsWorking(control))
        {
            ShownWords.Set(control, ToolTip.TipProperty, ToolButtons.Refusing(control, Said(control)));
        }
    }

    /// <summary>Whether a box's placeholder of <paramref name="words"/> stands whole in the room for its text as last laid
    /// out, measured as its placeholder block sets words; true before the box is laid out, as a later width asks again.</summary>
    private static bool Fits(TextBox box, string words)
    {
        if (box.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(v => v.Name == TextPart) is not { Bounds.Width: > 0 } room
            || room.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(b => b.Name == PlaceholderPart) is not { } placeholder)
        {
            return true;
        }
        using TextLayout measured = new(words, new Typeface(placeholder.FontFamily, placeholder.FontStyle, placeholder.FontWeight, placeholder.FontStretch),
            placeholder.FontSize, null, letterSpacing: placeholder.LetterSpacing);
        return measured.WidthIncludingTrailingWhitespace <= room.Bounds.Width - placeholder.Margin.Left - placeholder.Margin.Right;
    }

    /// <summary>The block a box's template shows its placeholder in, inside the part its text scrolls in.</summary>
    private const string PlaceholderPart = "PART_Placeholder";

    private const string TextPart = "PART_ScrollViewer";

    private sealed record Tip(string Action, Words Words, Func<Func<string, Words?>, Words>? Text)
    {
        /// <summary>What to know of the action, under its name in the tip.</summary>
        public Words? About { get; init; }

        /// <summary>A box's placeholder where its whole words do not fit (<see cref="Fits"/>).</summary>
        public Func<Func<string, Words?>, Words>? Shorter { get; init; }
    }
}
