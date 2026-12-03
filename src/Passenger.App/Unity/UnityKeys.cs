using System.Globalization;
using Avalonia.Input;
using Passenger.Inspector;

namespace Passenger.App.Unity;

/// <summary>Keys by the names of Unity's Input System (its Key), which Passenger's package presses in the game a Unity Editor
/// plays: a letter, a function key and most others as Avalonia names them, a digit as DigitN, an arrow as LeftArrow, a key of
/// punctuation by what a US keyboard prints on it, a modifier by its left key, primary by the command key of the system the
/// editor runs on (<see cref="HeldModifiers.Held"/>). The package refuses a name the Input System has no key of.</summary>
internal static class UnityKeys
{
    public static string NameOf(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => string.Create(CultureInfo.InvariantCulture, $"Digit{key - Key.D0}"),
        >= Key.NumPad0 and <= Key.NumPad9 => string.Create(CultureInfo.InvariantCulture, $"Numpad{key - Key.NumPad0}"),
        Key.Back => "Backspace",
        Key.Enter => "Enter",
        Key.PageUp => "PageUp",
        Key.PageDown => "PageDown",
        Key.CapsLock => "CapsLock",
        Key.PrintScreen => "PrintScreen",
        Key.Scroll => "ScrollLock",
        Key.Apps => "ContextMenu",
        Key.Left => "LeftArrow",
        Key.Right => "RightArrow",
        Key.Up => "UpArrow",
        Key.Down => "DownArrow",
        Key.OemMinus => "Minus",
        Key.OemPlus => "Equals",
        Key.OemComma => "Comma",
        Key.OemPeriod => "Period",
        Key.OemQuestion => "Slash",
        Key.OemSemicolon => "Semicolon",
        Key.OemQuotes => "Quote",
        Key.OemOpenBrackets => "LeftBracket",
        Key.OemCloseBrackets => "RightBracket",
        Key.OemPipe => "Backslash",
        Key.OemTilde => "Backquote",
        Key.LWin => "LeftMeta",
        Key.RWin => "RightMeta",
        Key.Add => "NumpadPlus",
        Key.Subtract => "NumpadMinus",
        Key.Multiply => "NumpadMultiply",
        Key.Divide => "NumpadDivide",
        Key.Decimal => "NumpadPeriod",
        _ => key.ToString(),
    };

    public static string NameOf(Modifier modifier) => modifier.Held() switch
    {
        Modifier.Shift => "LeftShift",
        Modifier.Control => "LeftCtrl",
        Modifier.Alt => "LeftAlt",
        _ => "LeftMeta",
    };
}
