using Avalonia.Input;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>A key by the number Windows gives it (VK_), as the person's layout has it.</summary>
internal static class KeyNumbers
{
    /// <summary>Text that came with no key of its own (VK_PACKET).</summary>
    public const int Packet = 0xE7;

    public const int LeftControl = 0xA2;

    public static int Of(KeyEventArgs e) => e.Key switch
    {
        >= Key.A and <= Key.Z => e.Key - Key.A + 'A',
        >= Key.D0 and <= Key.D9 => e.Key - Key.D0 + '0',
        >= Key.NumPad0 and <= Key.NumPad9 => e.Key - Key.NumPad0 + 0x60,
        >= Key.F1 and <= Key.F24 => e.Key - Key.F1 + 0x70,
        Key.Cancel => 0x03, Key.Back => 0x08, Key.Tab => 0x09, Key.Clear => 0x0C, Key.Enter => 0x0D, Key.Pause => 0x13, Key.CapsLock => 0x14, Key.Escape => 0x1B, Key.Space => 0x20, Key.PageUp => 0x21, Key.PageDown => 0x22,
        Key.End => 0x23, Key.Home => 0x24, Key.Left => 0x25, Key.Up => 0x26, Key.Right => 0x27, Key.Down => 0x28, Key.PrintScreen => 0x2C, Key.Insert => 0x2D, Key.Delete => 0x2E, Key.Help => 0x2F,
        Key.Multiply => 0x6A, Key.Add => 0x6B, Key.Separator => 0x6C, Key.Subtract => 0x6D, Key.Decimal => 0x6E, Key.Divide => 0x6F, Key.NumLock => 0x90, Key.Scroll => 0x91,
        Key.LeftShift => 0xA0, Key.RightShift => 0xA1, Key.LeftCtrl => LeftControl, Key.RightCtrl => 0xA3, Key.LeftAlt => 0xA4, Key.RightAlt => 0xA5, Key.Apps => 0x5D,
        Key.LWin => OperatingSystem.IsMacOS() ? 0xA2 : 0x5B, Key.RWin => OperatingSystem.IsMacOS() ? 0xA3 : 0x5C,
        Key.VolumeMute => 0xAD, Key.VolumeDown => 0xAE, Key.VolumeUp => 0xAF, Key.MediaNextTrack => 0xB0, Key.MediaPreviousTrack => 0xB1, Key.MediaStop => 0xB2, Key.MediaPlayPause => 0xB3,
        Key.OemSemicolon => 0xBA, Key.OemPlus => 0xBB, Key.OemComma => 0xBC, Key.OemMinus => 0xBD, Key.OemPeriod => 0xBE, Key.OemQuestion => 0xBF, Key.OemTilde => 0xC0, Key.OemOpenBrackets => 0xDB, Key.OemPipe => 0xDC,
        Key.OemCloseBrackets => 0xDD, Key.OemQuotes => 0xDE, Key.Oem8 => 0xDF, Key.OemBackslash => 0xE2,
        _ => 0,
    };

    /// <summary>Whether a key is one of those that type on some layout: a letter's, a figure's, a sign's, the space bar's, or one of the number pad's.</summary>
    public static bool Types(int key) => key is 0x20 or (>= 0x30 and <= 0x5A) or (>= 0x60 and <= 0x6F) or (>= 0xBA and <= 0xE2);

    /// <summary>What a key that changes others' meaning holds as it goes down, which the system says only from the next key on.</summary>
    public static HeldKeys HeldBy(int key) => key switch { 0xA0 or 0xA1 => HeldKeys.Shift, LeftControl or 0xA3 => HeldKeys.Control, 0xA4 or 0xA5 => HeldKeys.Alt, _ => HeldKeys.None };
}
