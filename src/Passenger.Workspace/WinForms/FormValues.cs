using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A property's value typed as its type converter writes it (in the person's culture), made the value the classic
/// designer writes for it: a string, a character, a truth or a number as a literal (a small or a long integer cast in a
/// qualified file, a decimal by its bits), an enum's member by name or its flags ored in their order, a point, size or padding
/// made of its numbers, a colour by its name, the system's colour by SystemColors', else by its parts, a font by its family,
/// size and styles, a moment by its parts, a cursor by Cursors' member, a value of no type of its own (a Tag) as its text.
/// Null for a text its type does not read so, or a type the model does not write (a picture, a reference to a component).</summary>
public static class FormValues
{
    /// <summary>The colours Windows draws its own parts in, which the designer writes as SystemColors' members.</summary>
    private static readonly HashSet<string> SystemColours = new(StringComparer.Ordinal)
    {
        "ActiveBorder", "ActiveCaption", "ActiveCaptionText", "AppWorkspace", "ButtonFace", "ButtonHighlight", "ButtonShadow", "Control", "ControlDark",
        "ControlDarkDark", "ControlLight", "ControlLightLight", "ControlText", "Desktop", "GradientActiveCaption", "GradientInactiveCaption", "GrayText",
        "Highlight", "HighlightText", "HotTrack", "InactiveBorder", "InactiveCaption", "InactiveCaptionText", "Info", "InfoText", "Menu", "MenuBar",
        "MenuHighlight", "MenuText", "ScrollBar", "Window", "WindowFrame", "WindowText",
    };

    /// <summary>The integer types the designer writes through a cast in a qualified file, by their names and their C# keywords.</summary>
    private static readonly Dictionary<string, string> Cast = new(StringComparer.Ordinal)
    {
        ["Byte"] = "byte", ["SByte"] = "sbyte", ["Int16"] = "short", ["UInt16"] = "ushort", ["Int64"] = "long",
    };

    public static DesignerValue? Of(DesignProperty property, string text, bool qualified, CultureInfo culture)
    {
        if (property.TypeWritten is not { } type)
        {
            return null;
        }
        if (property.Enum)
        {
            return Enumerated(property, type, text, qualified);
        }
        return property.Type switch
        {
            "String" => Literal("string", text),
            "Boolean" when bool.TryParse(text, out bool truth) => Literal("bool", truth ? "true" : "false"),
            "Int32" when int.TryParse(text, NumberStyles.Integer, culture, out int number) => FormModel.Number(number),
            "Byte" or "SByte" or "Int16" or "UInt16" or "Int64" when long.TryParse(text, NumberStyles.Integer, culture, out long number) && Holds(property.Type, number) =>
                Narrowed(property.Type, number, qualified),
            "UInt32" when uint.TryParse(text, NumberStyles.Integer, culture, out uint number) => Literal("uint", number.ToString(CultureInfo.InvariantCulture)),
            "Single" when float.TryParse(text, NumberStyles.Float, culture, out float number) && float.IsFinite(number) =>
                Signed("float", number.ToString(CultureInfo.InvariantCulture)),
            "Double" when double.TryParse(text, NumberStyles.Float, culture, out double number) && double.IsFinite(number) =>
                Signed("double", number.ToString("R", CultureInfo.InvariantCulture)),
            "Decimal" when decimal.TryParse(text, NumberStyles.Number, culture, out decimal number) => Bits(number),
            "Point" or "Size" when Numbers(text, culture, 2) is [var first, var second] => FormModel.Pair(type, first, second),
            "PointF" or "SizeF" when Fractions(text, culture) is [var first, var second] =>
                new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [Signed("float", first), Signed("float", second)] },
            "Padding" when Numbers(text, culture, 1) is [var all] => new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [FormModel.Number(all)] },
            "Padding" when Numbers(text, culture, 4) is [var left, var top, var right, var bottom] => left == top && top == right && right == bottom
                ? new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [FormModel.Number(left)] }
                : new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [FormModel.Number(left), FormModel.Number(top), FormModel.Number(right), FormModel.Number(bottom)] },
            "Char" when text.Length == 1 => Literal("char", text),
            "DateTime" when DateTime.TryParse(text, culture, DateTimeStyles.None, out DateTime moment) => Moment(type, moment),
            "Cursor" when Named(property, text) is { } cursor => new DesignerValue(DesignerValueKinds.Name) { Name = $"{type}s.{cursor}" },
            // A value of any type its converter reads as text (a Tag) is that text.
            "Object" when !property.ReadOnly => Literal("string", text),
            "Color" => Colour(property, type, text, qualified, culture),
            "Font" => Typeface(type, text, qualified, culture),
            _ => null,
        };
    }

    /// <summary>The value of the property's own list a text names, its letters' case aside; null for one it lists none of.</summary>
    private static string? Named(DesignProperty property, string text) => property.Choices?.FirstOrDefault(c => string.Equals(c, text.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A moment as Windows Forms' converter makes one in code: its parts to the millisecond.</summary>
    private static DesignerValue Moment(string type, DateTime moment) => new(DesignerValueKinds.New)
    {
        Type = type,
        Arguments = [.. ((int[])[moment.Year, moment.Month, moment.Day, moment.Hour, moment.Minute, moment.Second, moment.Millisecond]).Select(FormModel.Number)],
    };

    /// <summary>The flags a flags value's text names, in its order.</summary>
    public static IEnumerable<string> FlagsOf(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A flags value's text with one of its flags turned on or off, the others as they are; None where none is left.</summary>
    public static string Flagged(DesignProperty property, string flag, bool on)
    {
        HashSet<string> held = [.. FlagsOf(property.Text).Where(f => f != flag), .. on ? [flag] : Array.Empty<string>()];
        return string.Join(", ", (property.Flags ?? []).Where(held.Contains)) is { Length: > 0 } text ? text : "None";
    }

    /// <summary>A value with one of its parts given anew (a Location's X), made whole of its parts as listed: a padding's of
    /// its four sides, its All alone where that is the part given, a font's of its family, size, unit, styles, character set
    /// and writing; a part of a value set in place (<see cref="DesignProperty.Content"/>, a button's FlatAppearance) its own.</summary>
    public static DesignerValue? OfPart(DesignProperty whole, string part, string text, bool qualified, CultureInfo culture)
    {
        if (whole.Parts is not { } parts)
        {
            return null;
        }
        if (whole.Content)
        {
            return parts.FirstOrDefault(p => p.Name == $"{whole.Name}.{part}") is { } own ? Of(own, text, qualified, culture) : null;
        }
        string Part(string name) => name == part ? text : parts.FirstOrDefault(p => p.Name == $"{whole.Name}.{name}")?.Text ?? string.Empty;
        string separator = culture.TextInfo.ListSeparator + " ";
        return whole.Type switch
        {
            "Point" => Of(whole, string.Join(separator, Part("X"), Part("Y")), qualified, culture),
            "Size" => Of(whole, string.Join(separator, Part("Width"), Part("Height")), qualified, culture),
            "Padding" when part == "All" => Of(whole, text, qualified, culture),
            "Padding" => Of(whole, string.Join(separator, Part("Left"), Part("Top"), Part("Right"), Part("Bottom")), qualified, culture),
            "Font" when whole.TypeWritten is { } type && float.TryParse(Part("Size"), NumberStyles.Float, culture, out float size) && float.IsFinite(size) && size > 0
                && byte.TryParse(Part("GdiCharSet"), NumberStyles.Integer, culture, out byte characters) && bool.TryParse(Part("GdiVerticalFont"), out bool vertical)
                && Part("Name") is { Length: > 0 } family && Part("Unit") is { Length: > 0 } unit
                => Font(type, family, size, [.. FontStyles.Skip(1).Where(s => bool.TryParse(Part(s), out bool on) && on)], unit, characters, vertical, qualified),
            _ => null,
        };
    }

    private static DesignerValue Literal(string type, string text) => new(DesignerValueKinds.Literal) { Type = type, Text = text };

    /// <summary>A number as code writes it: a negative one as its magnitude negated.</summary>
    private static DesignerValue Signed(string type, string text) =>
        text.StartsWith('-') ? new DesignerValue(DesignerValueKinds.Negate) { Arguments = [Literal(type, text[1..])] } : Literal(type, text);

    /// <summary>Whether an integer's type goes as far as a number: code giving it more doesn't build.</summary>
    private static bool Holds(string type, long number) => type switch
    {
        "Byte" => number is >= byte.MinValue and <= byte.MaxValue,
        "SByte" => number is >= sbyte.MinValue and <= sbyte.MaxValue,
        "Int16" => number is >= short.MinValue and <= short.MaxValue,
        "UInt16" => number is >= ushort.MinValue and <= ushort.MaxValue,
        _ => true,
    };

    /// <summary>A small or long integer: cast in a qualified file, as CodeDOM writes it; bare in any other.</summary>
    private static DesignerValue Narrowed(string type, long number, bool qualified)
    {
        DesignerValue literal = Signed("int", number.ToString(CultureInfo.InvariantCulture));
        return qualified ? new DesignerValue(DesignerValueKinds.Cast) { Type = Cast[type], Arguments = [literal] } : literal;
    }

    /// <summary>A decimal as the designer makes one, of its bits.</summary>
    private static DesignerValue Bits(decimal number) => new(DesignerValueKinds.New)
    {
        Type = "decimal",
        Arguments = [new DesignerValue(DesignerValueKinds.Array) { Type = "int", Arguments = [.. decimal.GetBits(number).Select(FormModel.Number)] }],
    };

    /// <summary>Whole numbers a text lists, apart by the culture's separator, as many as asked; null for any other text.</summary>
    private static int[]? Numbers(string text, CultureInfo culture, int count)
    {
        string[] parts = text.Split(culture.TextInfo.ListSeparator, StringSplitOptions.TrimEntries);
        int[] numbers = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, culture, out numbers[i]))
            {
                return null;
            }
        }
        return numbers.Length == count ? numbers : null;
    }

    /// <summary>Two finite numbers a text lists, apart by the culture's separator, in invariant text; null for any other text.</summary>
    private static string[]? Fractions(string text, CultureInfo culture)
    {
        string[] parts = text.Split(culture.TextInfo.ListSeparator, StringSplitOptions.TrimEntries);
        string[] numbers = new string[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!float.TryParse(parts[i], NumberStyles.Float, culture, out float number) || !float.IsFinite(number))
            {
                return null;
            }
            numbers[i] = number.ToString(CultureInfo.InvariantCulture);
        }
        return numbers.Length == 2 ? numbers : null;
    }

    /// <summary>A value as its type converter writes it in the invariant culture, as a .resx keeps it, which <see cref="Of"/>
    /// reads back in that culture: a string as it is, a truth as True or False, a number, an enum's names (its flags apart by
    /// commas), a point's, a size's or a padding's numbers, a font's family and size in points and its style. Null for a value
    /// of no such text.</summary>
    public static string? Text(DesignProperty property, DesignerValue value)
    {
        DesignerValue bare = value is { Kind: DesignerValueKinds.Cast, Arguments: [var cast] } ? cast : value;
        if (property.Enum)
        {
            return Members(bare) is { Count: > 0 } members ? string.Join(", ", members) : null;
        }
        return property.Type switch
        {
            "String" => bare is { Kind: DesignerValueKinds.Literal, Type: "string" } ? bare.Text ?? string.Empty : null,
            "Char" => bare is { Kind: DesignerValueKinds.Literal, Type: "char", Text: { } character } ? character : null,
            "Boolean" => bare is { Kind: DesignerValueKinds.Literal, Type: "bool", Text: var truth } ? truth == "true" ? "True" : "False" : null,
            "Int32" or "Byte" or "SByte" or "Int16" or "UInt16" or "Int64" or "UInt32" or "Single" or "Double" => Number(bare),
            "Decimal" => DecimalOf(bare),
            "Point" or "Size" => FormModel.PairOf(bare) is var (first, second) ? Invariant($"{first}, {second}") : null,
            "PointF" or "SizeF" => bare is { Kind: DesignerValueKinds.New, Arguments: [var first, var second] } && Number(first) is { } x && Number(second) is { } y ? $"{x}, {y}" : null,
            "Padding" => bare switch
            {
                { Kind: DesignerValueKinds.New, Arguments: [var all] } when FormModel.WholeOf(all) is int side => Invariant($"{side}, {side}, {side}, {side}"),
                { Kind: DesignerValueKinds.New, Arguments: [var left, var top, var right, var bottom] } when FormModel.WholeOf(left) is int l && FormModel.WholeOf(top) is int t
                    && FormModel.WholeOf(right) is int r && FormModel.WholeOf(bottom) is int b => Invariant($"{l}, {t}, {r}, {b}"),
                _ => null,
            },
            "Font" => bare is { Kind: DesignerValueKinds.New, Arguments: { Count: >= 2 } font } && font[0] is { Kind: DesignerValueKinds.Literal, Type: "string", Text: { } family }
                && Number(font[1]) is { } points
                ? $"{family}, {points}{(font.Count > 3 && Members(font[3]) is [var unit] ? UnitText(unit) : "pt")}{(font.Count > 2 && Members(font[2] is { Kind: DesignerValueKinds.Cast, Arguments: [var styled] } ? styled : font[2]) is { Count: > 0 } styles && styles is not ["Regular"]
                    ? $", style={string.Join(", ", styles)}" : string.Empty)}"
                : null,
            _ => null,
        };
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>The units of a font's size, each as Windows Forms' font converter writes it after the size and reads it there.</summary>
    private static readonly (string Unit, string Text)[] Units =
        [("Point", "pt"), ("Display", "display"), ("Document", "doc"), ("Inch", "in"), ("Millimeter", "mm"), ("Pixel", "px"), ("World", "world")];

    private static string UnitText(string unit) => (Array.Find(Units, u => u.Unit == unit) is { Text: { } text } ? text : null) ?? Units[0].Text;

    /// <summary>A number's literal as invariant text, a negative one with its sign; null for any other value.</summary>
    private static string? Number(DesignerValue value) => value switch
    {
        { Kind: DesignerValueKinds.Literal, Type: "int" or "uint" or "long" or "float" or "double", Text: { } digits } => digits,
        { Kind: DesignerValueKinds.Cast, Arguments: [var cast] } => Number(cast),
        { Kind: DesignerValueKinds.Negate, Arguments: [var negated] } when Number(negated) is { } digits => $"-{digits}",
        _ => null,
    };

    /// <summary>A decimal as invariant text: its literal (<c>12.5m</c>, or another number's), or the bits Windows Forms writes
    /// one by (<c>new decimal(new int[] { 5, 0, 0, 0 })</c>); null for any other value, or bits no decimal has.</summary>
    private static string? DecimalOf(DesignerValue value)
    {
        switch (value)
        {
            case { Kind: DesignerValueKinds.Literal, Type: "decimal", Text: { } digits }:
                return digits;
            case { Kind: DesignerValueKinds.Negate, Arguments: [var negated] } when DecimalOf(negated) is { } digits:
                return $"-{digits}";
            case { Kind: DesignerValueKinds.New, Type: "decimal" or "Decimal" or "System.Decimal", Arguments: [{ Kind: DesignerValueKinds.Array, Arguments: { Count: 4 } bits }] }
                when bits.Select(FormModel.WholeOf).ToList() is var whole && whole.All(b => b is not null):
                try
                {
                    return new decimal([.. whole.Select(b => b!.Value)]).ToString(CultureInfo.InvariantCulture);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            default:
                return Number(value);
        }
    }

    /// <summary>The members an enum's value names, by their last names, flags in the order they are ored.</summary>
    private static List<string>? Members(DesignerValue value) => value switch
    {
        { Kind: DesignerValueKinds.Name, Name: { } name } => [name[(name.LastIndexOf('.') + 1)..]],
        { Kind: DesignerValueKinds.Or, Arguments: [var left, var right] } when Members(left) is { } before && Members(right) is { } after => [.. before, .. after],
        _ => null,
    };

    /// <summary>An enum's member by name, or its flags ored in the order its type declares them; its None by name.</summary>
    private static DesignerValue? Enumerated(DesignProperty property, string type, string text, bool qualified)
    {
        DesignerValue Member(string name) => new(DesignerValueKinds.Name) { Name = $"{type}.{name}" };
        string trimmed = text.Trim();
        if (property.Choices?.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) is { } chosen)
        {
            return Member(chosen);
        }
        if (property.Flags is not { } flags)
        {
            return null;
        }
        List<string> named = [];
        foreach (string word in FlagsOf(trimmed))
        {
            if (flags.FirstOrDefault(f => string.Equals(f, word, StringComparison.OrdinalIgnoreCase)) is not { } flag)
            {
                return null;
            }
            named.Add(flag);
        }
        List<string> ordered = [.. flags.Where(named.Contains)];
        if (ordered.Count == 0)
        {
            return null;
        }
        DesignerValue ored = ordered.Skip(1).Aggregate(Member(ordered[0]), (left, flag) => new DesignerValue(DesignerValueKinds.Or) { Arguments = [left, Member(flag)] });
        return qualified && ordered.Count > 1 ? new DesignerValue(DesignerValueKinds.Cast) { Type = type, Arguments = [ored] } : ored;
    }

    /// <summary>A font as the text Windows Forms' font converter reads it ("Segoe UI, 12pt", "Consolas, 10pt, style=Bold, Italic"),
    /// as its designer writes one: its family, its size in its unit, and its style where it has one; null for one of no unit it knows.</summary>
    private static DesignerValue? Typeface(string type, string text, bool qualified, CultureInfo culture)
    {
        string[] parts = text.Split(culture.TextInfo.ListSeparator, StringSplitOptions.TrimEntries);
        if (parts is not [{ Length: > 0 } family, var sized, .. var rest] || Array.Find(Units, u => sized.EndsWith(u.Text, StringComparison.OrdinalIgnoreCase)) is not { Unit: { } unit, Text: { } written }
            || !float.TryParse(sized[..^written.Length], NumberStyles.Float, culture, out float size) || !float.IsFinite(size) || size <= 0)
        {
            return null;
        }
        List<string> styles = [];
        foreach (string part in rest)
        {
            string word = part.StartsWith("style=", StringComparison.OrdinalIgnoreCase) ? part["style=".Length..].Trim() : part;
            if (FontStyles.FirstOrDefault(s => string.Equals(s, word, StringComparison.OrdinalIgnoreCase)) is not { } style)
            {
                return null;
            }
            styles.Add(style);
        }
        return Font(type, family, size, styles, unit, DefaultCharacters, vertical: false, qualified);
    }

    /// <summary>The character set a font made of its name takes, which its code then leaves unsaid.</summary>
    private const byte DefaultCharacters = 1;

    /// <summary>A font as Windows Forms' converter makes one in code: its family and size, then as many of its style, its unit,
    /// its character set and its vertical writing as the last of them that is not its default needs.</summary>
    private static DesignerValue Font(string type, string family, float size, IReadOnlyCollection<string> styles, string unit, byte characters, bool vertical, bool qualified)
    {
        string space = type.Contains('.') ? type[..(type.LastIndexOf('.') + 1)] : string.Empty;
        List<DesignerValue> styled = [.. FontStyles.Skip(1).Where(styles.Contains).Select(s => new DesignerValue(DesignerValueKinds.Name) { Name = $"{space}FontStyle.{s}" })];
        DesignerValue? ored = styled.Count == 0 ? null : styled.Skip(1).Aggregate(styled[0], (left, right) => new DesignerValue(DesignerValueKinds.Or) { Arguments = [left, right] });
        int given = vertical ? 6 : characters != DefaultCharacters ? 5 : unit != "Point" ? 4 : ored is not null ? 3 : 2;
        List<DesignerValue> arguments = [Literal("string", family), Signed("float", size.ToString(CultureInfo.InvariantCulture))];
        if (given > 2)
        {
            arguments.Add(ored is null ? new DesignerValue(DesignerValueKinds.Name) { Name = $"{space}FontStyle.Regular" }
                : qualified && styled.Count > 1 ? new DesignerValue(DesignerValueKinds.Cast) { Type = $"{space}FontStyle", Arguments = [ored] } : ored);
        }
        if (given > 3)
        {
            arguments.Add(new DesignerValue(DesignerValueKinds.Name) { Name = $"{space}GraphicsUnit.{unit}" });
        }
        if (given > 4)
        {
            arguments.Add(Narrowed("Byte", characters, qualified));
        }
        if (given > 5)
        {
            arguments.Add(Literal("bool", "true"));
        }
        return new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = arguments };
    }

    /// <summary>A font's styles in their flags' order, the plain one first.</summary>
    private static readonly string[] FontStyles = ["Regular", "Bold", "Italic", "Underline", "Strikeout"];

    /// <summary>A colour by its name (the system's by SystemColors'), else made of its parts, its alpha first where it is not
    /// opaque; a qualified file's parts each an int of a byte, as CodeDOM writes them.</summary>
    private static DesignerValue? Colour(DesignProperty property, string type, string text, bool qualified, CultureInfo culture)
    {
        string trimmed = text.Trim();
        string space = type.Contains('.') ? type[..type.LastIndexOf('.')] + "." : string.Empty;
        if (SystemColours.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) is { } system)
        {
            return new DesignerValue(DesignerValueKinds.Name) { Name = $"{space}SystemColors.{system}" };
        }
        if (property.Choices?.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            return new DesignerValue(DesignerValueKinds.Name) { Name = $"{type}.{named}" };
        }
        int[]? parts = Numbers(trimmed, culture, 3) ?? Numbers(trimmed, culture, 4);
        if (parts is null || parts.Any(p => p is < 0 or > 255))
        {
            return null;
        }
        int[] given = parts is [255, var r, var g, var b] ? [r, g, b] : parts;
        DesignerValue Part(int part) => qualified
            ? new DesignerValue(DesignerValueKinds.Cast) { Type = "int", Arguments = [new DesignerValue(DesignerValueKinds.Cast) { Type = "byte", Arguments = [FormModel.Number(part)] }] }
            : FormModel.Number(part);
        return new DesignerValue(DesignerValueKinds.Call) { Name = $"{type}.FromArgb", Arguments = [.. given.Select(Part)] };
    }
}
