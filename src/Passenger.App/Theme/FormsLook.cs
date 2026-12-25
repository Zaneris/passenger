using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>How a text typed on a form's design looks: as Windows Forms draws it there, in the form's colours and font, no
/// theme's. A font this machine has none of is Segoe UI's stand-in, which the design is then drawn in; what marks a place on
/// the form is the theme's accent where that shows on the form's ground.</summary>
public static class FormsLook
{
    private static readonly FontFamily Selawik = FallbackFonts.Carry(new FontFamily("avares://Passenger/Fonts#Selawik"));

    /// <summary>Gives a field the look of a text on the form, on the line of the texts beside it; <paramref name="line"/> what
    /// marks a place there (<see cref="Line"/>).</summary>
    public static void Give(TextBox field, DesignField place, IBrush line)
    {
        DesignLook look = place.Look;
        Typeface face = Of(look);
        (field.FontFamily, field.FontWeight, field.FontStyle, field.FontSize) = (face.FontFamily, face.Weight, face.Style, look.Size);
        // An item's text isn't always in its middle.
        double low = place.At.Height - (2 * place.Text.Y) - place.Text.Height;
        field.Padding = new Thickness(place.Text.X, Math.Max(0, -low), 0, Math.Max(0, low));
        field.Foreground = field.CaretBrush = Brush(look.Text);
        // The form's gray for what is off, but never one its ground swallows.
        field.PlaceholderForeground = Brush(ThemeColours.Ratio(look.Faint, look.Ground) >= 4.5 ? look.Faint : ThemeColours.Mix(look.Ground, look.Text, 0.65));
        field.SelectionBrush = line;
        field.SelectionForegroundBrush = Brush(look.Ground);
    }

    public static IBrush Brush(uint argb) => new SolidColorBrush(Color.FromUInt32(argb));

    /// <summary>The theme's <paramref name="accent"/> where it shows on a ground of the form's, else what does there, black or white.</summary>
    public static uint Line(IBrush? accent, uint ground) => accent is ISolidColorBrush { Color: var colour } && ThemeColours.Ratio(colour.ToUInt32(), ground) >= 3 ? colour.ToUInt32()
        : ThemeColours.IsDark(ground) ? 0xFFFFFFFF : 0xFF000000;

    /// <summary>How wide a text of the form's is.</summary>
    public static double Width(string text, DesignLook look)
    {
        using TextLayout layout = new(text, Of(look), look.Size, null);
        return Math.Ceiling(layout.WidthIncludingTrailingWhitespace);
    }

    private static Typeface Of(DesignLook look) =>
        new(WindowFonts.Named(look.Font) ?? Selawik, look.Italic ? FontStyle.Italic : FontStyle.Normal, look.Bold ? FontWeight.Bold : FontWeight.Normal);
}
