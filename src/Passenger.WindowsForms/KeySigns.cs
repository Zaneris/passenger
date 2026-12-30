using System.Text;

namespace Passenger.WindowsForms;

/// <summary>A shortcut as a Mac's menus write it: the signs of the keys held, in Apple's order, then the key's (⇧⌘S). Control is written as Command, which the layer takes for it, but for
/// the keys a Mac takes for itself with Command. A key without a sign keeps the name Windows Forms has for it.</summary>
internal static class KeySigns
{
    /// <summary>As Windows Forms numbers them (Keys).</summary>
    public const int Shift = 0x10000, Control = 0x20000, Alt = 0x40000, Key = 0xFFFF, F4 = 0x73, F6 = 0x75;

    private const int Tab = 0x09, FirstSign = 0xBA, FirstBracket = 0xDB;

    /// <summary>What has menus write their keys as on Windows on a Mac too, for a program that holds them to Windows' own.</summary>
    public const string AsOnWindows = "Passenger.WindowsForms.KeysAsOnWindows";

    /// <summary>Whether menus write them so here.</summary>
    public static bool AreShown { get; } = OperatingSystem.IsMacOS() && !(AppContext.TryGetSwitch(AsOnWindows, out bool asOnWindows) && asOnWindows);

    /// <summary>Whether a key is the app's with Control itself, and written so: with Command, Tab goes to the next app, and F6 is let through beside it as the other way to the next window.</summary>
    public static bool StaysControl(int key) => key is Tab or F6;

    public static string Of(int keys, Func<int, string?> nameOf)
    {
        // What the keys right of the letters type on a US keyboard, but the one with + on it, which Windows names by that as well.
        const string Signs = ";+,-./`", Brackets = "[\\]'";
        int key = keys & Key, sign = key - FirstSign, bracket = key - FirstBracket;
        bool control = (keys & Control) != 0, stays = StaysControl(key);
        return new StringBuilder().Append(control && stays ? "⌃" : "").Append((keys & Alt) != 0 ? "⌥" : "").Append((keys & Shift) != 0 ? "⇧" : "").Append(control && !stays ? "⌘" : "").Append(key switch
        {
            0x08 => "⌫", Tab => "⇥", 0x0D => "↩", 0x1B => "⎋", 0x21 => "⇞", 0x22 => "⇟", 0x23 => "↘", 0x24 => "↖", 0x25 => "←", 0x26 => "↑", 0x27 => "→", 0x28 => "↓", 0x2E => "⌦",
            _ when sign >= 0 && sign < Signs.Length => Signs[sign].ToString(),
            _ when bracket >= 0 && bracket < Brackets.Length => Brackets[bracket].ToString(),
            _ => nameOf(key),
        }).ToString();
    }
}
