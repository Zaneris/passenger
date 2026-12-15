using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>A value of designer code as its property's type converter writes it in the invariant culture: what the design's
/// model reads (<see cref="FormValues.Text"/>), a colour by its name or its parts, a cursor by its name, a component by its
/// field; and a part of a whole value (a point's X, a font's Bold) read from the whole's text.</summary>
public static class Values
{
    public static string? Text(StandInForm form, DesignProperty property, DesignerValue value)
    {
        if (FormValues.Text(property, value) is { } read)
        {
            return read;
        }
        // A picture the form's .resx keeps, as its converter writes one (its type's name, an icon's word).
        if (property.Picture && ResourceRead(value) is { } kept)
        {
            return !form.Resources.ContainsKey(kept) ? "(none)" : property.Type == "Icon" ? "(Icon)" : "System.Drawing.Bitmap";
        }
        return value switch
        {
            { Kind: DesignerValueKinds.Name, Name: FormModel.This } => form.Request.Class[(form.Request.Class.LastIndexOfAny(['.', '+']) + 1)..],
            { Kind: DesignerValueKinds.Name, Name: { } name } when form.Components.Contains(Bare(name)) => Bare(name),
            { Kind: DesignerValueKinds.Name, Name: { } name } when property.Type is "Color" or "Cursor" => name[(name.LastIndexOf('.') + 1)..],
            { Kind: DesignerValueKinds.Call, Name: { } called, Arguments: { } parts } when property.Type == "Color" && called.EndsWith("FromArgb", StringComparison.Ordinal)
                && parts.Select(FormModel.WholeOf).ToList() is var numbers && numbers.All(n => n is not null) => Colour([.. numbers.Select(n => n!.Value)]),
            _ => null,
        };
    }

    /// <summary>The name of the form's .resx value a value is read from (<c>resources.GetObject("pictureBox1.Image")</c>, cast
    /// or not); none for a value not read from there.</summary>
    private static string? ResourceRead(DesignerValue value) =>
        value is { Kind: DesignerValueKinds.Call, Name: { } called, Arguments: [{ Kind: DesignerValueKinds.Literal, Text: { } name }, ..] } && called.EndsWith(".GetObject", StringComparison.Ordinal)
            ? name
            : (value.Arguments ?? []).Select(ResourceRead).FirstOrDefault(n => n is not null);

    /// <summary>A component's field as a value names it, with or without <c>this.</c>.</summary>
    private static string Bare(string name) => name.StartsWith(FormModel.This + ".", StringComparison.Ordinal) ? name[(FormModel.This.Length + 1)..] : name;

    /// <summary>A colour made of its parts as Windows Forms' colour converter writes it: red, green and blue, alpha first where
    /// it is not opaque.</summary>
    private static string Colour(IReadOnlyList<int> parts) => parts.Count switch
    {
        3 => string.Join(", ", parts),
        4 when parts[0] == 255 => string.Join(", ", parts.Skip(1)),
        _ => string.Join(", ", parts),
    };

    /// <summary>Whether a value of a type is made of its parts (a point of its X and Y), whose parts the code sets with it; a
    /// component's or another object's parts are its own.</summary>
    public static bool Made(string type) => type is "Point" or "PointF" or "Size" or "SizeF" or "Padding" or "Rectangle" or "Font";

    /// <summary>A part of a whole value as its type lists it apart, from the whole's invariant text; none for a part of no such
    /// type.</summary>
    public static string? PartOf(string type, string whole, string part)
    {
        string[] numbers = whole.Split(',', StringSplitOptions.TrimEntries);
        return (type, part) switch
        {
            ("Point" or "PointF", "X") or ("Size" or "SizeF", "Width") when numbers.Length == 2 => numbers[0],
            ("Point" or "PointF", "Y") or ("Size" or "SizeF", "Height") when numbers.Length == 2 => numbers[1],
            ("Padding", "Left") when numbers.Length == 4 => numbers[0],
            ("Padding", "Top") when numbers.Length == 4 => numbers[1],
            ("Padding", "Right") when numbers.Length == 4 => numbers[2],
            ("Padding", "Bottom") when numbers.Length == 4 => numbers[3],
            ("Padding", "All") when numbers.Length == 4 => numbers.Distinct().Count() == 1 ? numbers[0] : "-1",
            ("SelectionRange", "Start") when numbers.Length == 2 => numbers[0],
            ("SelectionRange", "End") when numbers.Length == 2 => numbers[1],
            ("Font", _) => FontPart(whole, part),
            _ => null,
        };
    }

    /// <summary>A font's part from its text ("Segoe UI, 9pt, style=Bold"): its family, size, unit, styles and character set.</summary>
    private static string? FontPart(string whole, string part)
    {
        string[] pieces = whole.Split(',', StringSplitOptions.TrimEntries);
        if (pieces.Length < 2)
        {
            return null;
        }
        string sized = pieces[1];
        int digits = sized.TakeWhile(c => char.IsAsciiDigit(c) || c is '.' or '-').Count();
        string unit = sized[digits..];
        HashSet<string> styles = [.. pieces.Skip(2).Select(p => p.StartsWith("style=", StringComparison.Ordinal) ? p["style=".Length..] : p)];
        return part switch
        {
            "Name" => pieces[0],
            "Size" => sized[..digits],
            "Unit" => unit switch
            {
                "px" => "Pixel",
                "in" => "Inch",
                "mm" => "Millimeter",
                "doc" => "Document",
                "world" => "World",
                "display" => "Display",
                _ => "Point",
            },
            "Bold" or "Italic" or "Strikeout" or "Underline" => styles.Contains(part) ? "True" : "False",
            _ => null,
        };
    }
}

/// <summary>A value's invariant text as its type converter writes it in a culture: numbers in the culture's form, the parts of a
/// point, a size, a padding and a font apart by its list separator.</summary>
public static class CultureText
{
    public static string Of(string type, string invariant, CultureInfo culture)
    {
        if (culture.Equals(CultureInfo.InvariantCulture))
        {
            return invariant;
        }
        string separator = culture.TextInfo.ListSeparator;
        return type switch
        {
            "Point" or "Size" or "Padding" or "Rectangle" or "PointF" or "SizeF" => string.Join(separator + " ", invariant.Split(',', StringSplitOptions.TrimEntries).Select(n => Number(n, culture))),
            "Single" or "Double" or "Decimal" => Number(invariant, culture),
            "SelectionRange" => string.Join(separator + " ", invariant.Split(',', StringSplitOptions.TrimEntries).Select(d => Of("DateTime", d, culture))),
            "DateTime" => DateTime.TryParse(invariant, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime moment)
                ? moment.ToString(moment.TimeOfDay == TimeSpan.Zero ? culture.DateTimeFormat.ShortDatePattern : $"{culture.DateTimeFormat.ShortDatePattern} {culture.DateTimeFormat.ShortTimePattern}", culture)
                : invariant,
            "Font" => Font(invariant, separator, culture),
            _ => invariant,
        };
    }

    private static string Number(string invariant, CultureInfo culture) =>
        double.TryParse(invariant, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number.ToString(culture) : invariant;

    private static string Font(string invariant, string separator, CultureInfo culture)
    {
        string[] pieces = invariant.Split(',', StringSplitOptions.TrimEntries);
        if (pieces.Length < 2)
        {
            return invariant;
        }
        int digits = pieces[1].TakeWhile(c => char.IsAsciiDigit(c) || c is '.' or '-').Count();
        string sized = Number(pieces[1][..digits], culture) + pieces[1][digits..];
        return string.Join(separator + " ", [pieces[0], sized, .. pieces.Skip(2)]);
    }
}

/// <summary>The cultures a property naming one offers, this machine's, as Windows Forms lists those of the one it runs on: none
/// first, "(Default)", then each by its name in the person's order.</summary>
public static class MachineCultures
{
    private static (string Language, string Order, bool Displayed, IReadOnlyList<string> Names)? kept;

    /// <param name="displayed">By their names in the language spoken (a form's Language), rather than their codes.</param>
    public static IReadOnlyList<string> Listed(bool displayed)
    {
        (string language, string order) = (CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name);
        if (kept is { } same && (same.Language, same.Order, same.Displayed) == (language, order, displayed))
        {
            return same.Names;
        }
        List<string> names = [.. CultureInfo.GetCultures(CultureTypes.SpecificCultures | CultureTypes.NeutralCultures).Where(c => c.Name.Length > 0).Select(c => displayed ? c.DisplayName : c.Name).Distinct()];
        names.Sort((one, other) => CultureInfo.CurrentCulture.CompareInfo.Compare(one, other, CompareOptions.StringSort));
        kept = (language, order, displayed, ["(Default)", .. names]);
        return kept.Value.Names;
    }
}

/// <summary>A colour's value, alpha first, from its converter's text: a name Windows Forms names (a system colour as Windows
/// gives it), or its parts.</summary>
public static class Colours
{
    public static uint? Argb(CarriedFacts facts, string text)
    {
        // No colour (Color.Empty) is written as nothing.
        if (text.Length == 0)
        {
            return 0;
        }
        if (facts.Facts.Colours.TryGetValue(text, out uint named))
        {
            return named;
        }
        int[] parts = [.. text.Split(',', StringSplitOptions.TrimEntries).Select(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1)];
        return parts switch
        {
            [var r, var g, var b] when parts.All(p => p is >= 0 and <= 255) => 0xFF000000u | (uint)(r << 16) | (uint)(g << 8) | (uint)b,
            [var a, var r, var g, var b] when parts.All(p => p is >= 0 and <= 255) => ((uint)a << 24) | (uint)(r << 16) | (uint)(g << 8) | (uint)b,
            _ => null,
        };
    }
}
