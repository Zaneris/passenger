using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A replacement's box, the Find bar's and Find in Files': one line, Shift+Enter putting a line break into it at
/// the caret, which the replacement writes as the file's own; its tooltip says so, and what a regex's replacement reads.
/// Tab goes to it from the search, then to the buttons that replace, before anything else of what holds them.</summary>
public static class ReplaceBoxes
{
    /// <summary>The key that puts a line break into the box.</summary>
    private static readonly Keystroke BreakKey = new(Key.Enter, KeyModifiers.Shift);

    /// <summary>What the box's tooltip says of what it takes.</summary>
    public static Core.Words Tip { get; } = EditorWords.ReplaceBoxTip(KeyWords.Of(BreakKey));

    /// <summary>Gives a box its Shift+Enter and its tooltip, taken there before the box's own keys.</summary>
    public static void Take(TextBox box)
    {
        ShownWords.Set(box, ToolTip.TipProperty, Tip);
        box.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    /// <summary>The keys' way through what searches and replaces, whatever order its parts are laid in: the search, the
    /// replacement, the buttons that replace, then the rest as it stands, Shift+Tab the same way back.</summary>
    /// <param name="holder">The bar or popup, whose order is its own: in a window's bar the parts after the buttons are its
    /// options, not the first that takes Tab in the window.</param>
    public static void Lead(Control holder, TextBox search, TextBox replacement, params ReadOnlySpan<Button> replace)
    {
        KeyboardNavigation.SetTabNavigation(holder, KeyboardNavigationMode.Local);
        search.TabIndex = 0;
        replacement.TabIndex = 1;
        for (int i = 0; i < replace.Length; i++)
        {
            replace[i].TabIndex = i + 2;
        }
    }

    /// <summary>Whether a key is the box's line break, which a handler of its owner's on the box leaves to it: the
    /// handlers one element has on the way down run last added first.</summary>
    public static bool Breaks(KeyEventArgs e) => Keystroke.From(e) == BreakKey;

    private static void OnKey(object? sender, KeyEventArgs e)
    {
        if (!Breaks(e) || sender is not TextBox box)
        {
            return;
        }
        string text = box.Text ?? string.Empty;
        int start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, text.Length);
        int end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), start, text.Length);
        box.Text = string.Concat(text.AsSpan(0, start), "\n", text.AsSpan(end));
        box.SelectionStart = box.SelectionEnd = box.CaretIndex = start + 1;
        e.Handled = true;
    }
}
