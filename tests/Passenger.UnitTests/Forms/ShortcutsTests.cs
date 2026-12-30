using System.ComponentModel;
using System.Globalization;
using Passenger.WindowsForms;

namespace Passenger.UnitTests.Forms;

/// <summary>A menu's keys as a Mac's menus write them, of Windows Forms' own numbers.</summary>
public sealed class ShortcutsTests
{
    private const int Shift = 0x10000, Control = 0x20000, Alt = 0x40000;

    [Flags]
    private enum Keys
    {
        None = 0, Tab = 9, D3 = 0x33, N = 'N', S = 'S', Add = 0x6B, F6 = 0x75, F12 = 0x7B,
    }

    [Theory]
    [InlineData(Control | 'N', "⌘N")]
    [InlineData(Control | Shift | 'S', "⇧⌘S")]
    [InlineData(Shift | Alt | Control | 'S', "⌥⇧⌘S")]
    [InlineData(Alt | 'S', "⌥S")]
    [InlineData((int)Keys.F12, "F12")]
    [InlineData(Control | 0xBC, "⌘,")]
    [InlineData(Control | 0xBB, "⌘+")]
    [InlineData(Control | 0xDB, "⌘[")]
    [InlineData(Control | 0x2E, "⌘⌦")]
    [InlineData(Alt | 0x25, "⌥←")]
    [InlineData(Control | 0x0D, "⌘↩")]
    [InlineData(Shift | 0x1B, "⇧⎋")]
    // With Command these are macOS' own, or go by Control as the others do beside them.
    [InlineData(Control | (int)Keys.Tab, "⌃⇥")]
    [InlineData(Control | Shift | (int)Keys.Tab, "⌃⇧⇥")]
    [InlineData(Control | (int)Keys.F6, "⌃F6")]
    // Without a sign of its own: as Windows Forms names it.
    [InlineData(Control | (int)Keys.Add, "⌘Add")]
    public void A_menus_keys_are_written_as_a_Mac_writes_them(int keys, string shown) =>
        Assert.Equal(shown, Shortcuts.OnMac(TypeDescriptor.GetConverter(typeof(Keys)), CultureInfo.InvariantCulture, (Keys)keys));
}
