using System.Drawing.Text;

namespace Win32Asks;

/// <summary>Which fonts and families of them are equal, however each was come by: programs ask it to see whether a font is the one they had.</summary>
internal static class Families
{
    public static void Ask()
    {
        using InstalledFontCollection installed = new();
        (string Way, FontFamily Made)[] ways =
        [
            ("by its name", new FontFamily("Arial")), ("by its name again", new FontFamily("Arial")), ("by its name in small letters", new FontFamily("arial")), ("by its name in a collection", new FontFamily("Arial", installed)),
            ("of a font", new Font("Arial", 9).FontFamily), ("of a bold font", new Font("Arial", 12, FontStyle.Bold).FontFamily), ("of the collection's own", installed.Families.First(each => each.Name == "Arial")), ("of a font's copy", ((Font)new Font("Arial", 9).Clone()).FontFamily),
        ];
        foreach ((string way, FontFamily made) in ways)
        {
            Program.Tell($"a family {way}", $"{made.Name}, equal to the others {string.Join(' ', ways.Select(other => made.Equals(other.Made) ? "yes" : "no"))}, {(made.GetHashCode() == ways[0].Made.GetHashCode() ? "the same number" : "another number")}");
        }
        Program.Tell("the generic ones", $"{FontFamily.GenericSansSerif.Equals(new FontFamily("Microsoft Sans Serif"))} {FontFamily.GenericSerif.Equals(new FontFamily("Times New Roman"))} {FontFamily.GenericMonospace.Equals(new FontFamily("Courier New"))} {FontFamily.GenericSerif.Equals(new FontFamily(GenericFontFamilies.Serif))}");
        Font one = new("Arial", 9);
        foreach ((string what, Font other) in new (string, Font)[]
        {
            ("made alike", new Font("Arial", 9)), ("its copy", (Font)one.Clone()), ("made of its family", new Font(one.FontFamily, 9)), ("made of it and its style", new Font(one, one.Style)), ("bold", new Font("Arial", 9, FontStyle.Bold)), ("another size", new Font("Arial", 9.5f)),
            ("the same size in pixels", new Font("Arial", 12, GraphicsUnit.Pixel)), ("another set of letters", new Font("Arial", 9, FontStyle.Regular, GraphicsUnit.Point, 2)), ("by its handle", Font.FromHfont(one.ToHfont())), ("another family", new Font("Times New Roman", 9)),
        })
        {
            Program.Tell($"a font and one {what}", $"{one.Equals(other)}, {(one.GetHashCode() == other.GetHashCode() ? "the same number" : "another number")}");
        }
        using Form form = new();
        using Button button = new();
        form.Controls.Add(button);
        Program.Tell("the default font", $"a form's {form.Font.Equals(Control.DefaultFont)}, a button's in it {button.Font.Equals(form.Font)}, the message box's {SystemFonts.MessageBoxFont!.Equals(Control.DefaultFont)}, asked twice {SystemFonts.MessageBoxFont!.Equals(SystemFonts.MessageBoxFont)}, a menu's {SystemFonts.MenuFont!.Equals(SystemInformation.MenuFont)}");
        FontFamily gone = new("Arial");
        gone.Dispose();
        Program.Tell("one disposed of", $"{Saves.Tried(() => _ = gone.Name)}; another still {ways[0].Made.Name}; made again {new FontFamily("Arial").Equals(ways[0].Made)}");
    }
}
