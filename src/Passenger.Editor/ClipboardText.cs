using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace Passenger.Editor;

/// <summary>The system's clipboard, written and read one way wherever Passenger puts words there for the person to paste
/// elsewhere (an editor's or a terminal's Copy, a menu's, a table's cells, a command to run) or takes what they copied:
/// through the clipboard of the window a control is shown in, doing nothing where it is shown in none. UiRulesTests fails a
/// clipboard reached any other way.</summary>
public static class ClipboardText
{
    /// <summary>A text was put on the clipboard, by which control.</summary>
    public static event Action<Visual, string>? Copied;

    /// <summary>Puts <paramref name="text"/> on the clipboard of the window <paramref name="from"/> is shown in; whether it
    /// had one to put it on.</summary>
    public static async Task<bool> CopyAsync(Visual from, string text)
    {
        if (TopLevel.GetTopLevel(from)?.Clipboard is not { } clipboard)
        {
            return false;
        }
        await clipboard.SetTextAsync(text);
        Copied?.Invoke(from, text);
        return true;
    }

    /// <summary>The words on the clipboard; null where it holds none, or <paramref name="from"/> is shown in no window.</summary>
    public static async Task<string?> ReadAsync(Visual from) =>
        TopLevel.GetTopLevel(from)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
}
