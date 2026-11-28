using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>The Keyboard Shortcut dialog (Add Keyboard Shortcut): the action and where it is, the first keystroke's
/// field, Second stroke and its field, and below them, as the keys are pressed, the actions the shortcut is "Already
/// assigned to". OK (or Enter once the first field holds a keystroke) closes it with the shortcut; Cancel or Escape
/// with null.</summary>
public sealed class KeyboardShortcutDialog : ShortcutDialog
{
    public KeyboardShortcutDialog(Words action, Words where, Func<Shortcut, IReadOnlyList<(Words Title, Words Where)>> conflictsOf)
        : base(SettingsWords.KeyboardShortcutTitle)
    {
        Keys = new ShortcutPanel(SettingsWords.SecondStrokeColon);
        Keys.Changed += (_, _) => ShortcutChanged(Keys.Shortcut is { } shortcut ? conflictsOf(shortcut) : []);
        Frame(action, where, Keys);
        Opened += (_, _) => Dispatcher.UIThread.Post(() => Keys.First.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>The first and second keystrokes' fields and the box between them.</summary>
    public ShortcutPanel Keys { get; }

    protected override object? Chosen => Keys.Shortcut;
}
