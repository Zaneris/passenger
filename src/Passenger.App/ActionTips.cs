using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>An action button's tip (the toolbar's, a tool window's) that names its action's shortcut ("Step Over (F10)") as
/// the keymap in force has it, or words that name it (a tool window's empty text, a box's placeholder): said again as the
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

    /// <summary>Gives a block, a box's placeholder or a link's words naming an action's keys, made from the keys' display,
    /// null while nothing runs it.</summary>
    public static void SetWords(Control control, string action, Func<string?, Words> words) => Say(control, action, keys => words(keys(action)));

    /// <summary>Gives a block words naming several actions' keys (a tool window's empty text naming each way to fill it),
    /// made from each one's keys' display as <c>keys(action)</c> gives it, null while nothing runs that one.</summary>
    public static void SetWords(Control control, Func<Func<string, string?>, Words> words) => Say(control, null, words);

    /// <summary>An action's name with its keys after it, as every tip and empty text names them, or the name alone while
    /// nothing runs it.</summary>
    public static Words Named(Words name, string? keys) => keys is null ? name : SharedWords.WithKeys(name, keys);

    /// <summary>The action whose keys a control's tip names, or null for one with no such tip.</summary>
    public static string? ActionOf(Control control) => control.GetValue(TipProperty)?.Action;

    private static void Say(Control control, string? action, Func<Func<string, string?>, Words> words)
    {
        if (control.GetValue(TipProperty) is null)
        {
            control.AttachedToVisualTree += (_, _) => Show(control);
        }
        control.SetValue(TipProperty, new Tip(action, string.Empty, words));
        Show(control);
    }

    /// <summary>The control's tip as the keymap in force has its action's keys now, or null for one with no such tip.</summary>
    public static string? Of(Control control) => Said(control)?.Shown;

    /// <summary>The control's tip as <see cref="Of"/> says it, as Words.</summary>
    public static Words? Said(Control control) => control.GetValue(TipProperty) is { Text: null, Action: { } action } tip
        ? tip.About is { } about ? SharedWords.Explained(Named(tip.Words, Keys(action)), about) : Named(tip.Words, Keys(action))
        : null;

    /// <summary>An action's keys in words as the keymap in force has them now (<see cref="KeyWords"/>), those of the action
    /// whose keys it takes where it takes another's (<see cref="AppActions.KeysIn"/>), or null while nothing runs it: for
    /// words said once (a status), which no later keymap changes.</summary>
    public static string? Keys(string action) => KeyWords.Of(AppActions.Keymap(), AppActions.KeysIn(action));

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
        if (control.GetValue(TipProperty) is { Text: { } words })
        {
            // Through ShownWords, so a change of language says these words again, never those the control was made with.
            AvaloniaProperty? shown = control switch
            {
                TextBox => TextBox.PlaceholderTextProperty,
                TextBlock => TextBlock.TextProperty,
                ContentControl => ContentControl.ContentProperty,
                _ => null,
            };
            if (shown is not null)
            {
                ShownWords.Set(control, shown, words(Keys));
            }
        }
        else if (!ActionButtons.IsWorking(control))
        {
            ShownWords.Set(control, ToolTip.TipProperty, Said(control));
        }
    }

    private sealed record Tip(string? Action, Words Words, Func<Func<string, string?>, Words>? Text)
    {
        /// <summary>What to know of the action, under its name in the tip.</summary>
        public Words? About { get; init; }
    }
}
