using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A property's value typed as its type converter writes it (in the person's culture), made the value the classic
/// designer writes for it: a string, a truth or a number as a literal (a small or a long integer cast in a qualified file, a
/// decimal by its bits), an enum's member by name or its flags ored in their order, a point, size or padding made of its
/// numbers, a colour by its name, the system's colour by SystemColors', else by its parts. Null for a text its type does not
/// read so, or a type the model does not write yet (a font, a picture, a reference to a component).</summary>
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
            "Byte" or "SByte" or "Int16" or "UInt16" or "Int64" when long.TryParse(text, NumberStyles.Integer, culture, out long number) =>
                Narrowed(property.Type, number, qualified),
            "UInt32" when uint.TryParse(text, NumberStyles.Integer, culture, out uint number) => Literal("uint", number.ToString(CultureInfo.InvariantCulture)),
            "Single" when float.TryParse(text, NumberStyles.Float, culture, out float number) && float.IsFinite(number) =>
                Signed("float", number.ToString(CultureInfo.InvariantCulture)),
            "Double" when double.TryParse(text, NumberStyles.Float, culture, out double number) && double.IsFinite(number) =>
                Signed("double", number.ToString("R", CultureInfo.InvariantCulture)),
            "Decimal" when decimal.TryParse(text, NumberStyles.Number, culture, out decimal number) => Bits(number),
            "Point" or "Size" when Numbers(text, culture, 2) is [var first, var second] => FormModel.Pair(type, first, second),
            "Padding" when Numbers(text, culture, 1) is [var all] => new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [FormModel.Number(all)] },
            "Padding" when Numbers(text, culture, 4) is [var left, var top, var right, var bottom] => left == top && top == right && right == bottom
                ? new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [FormModel.Number(left)] }
                : new DesignerValue(DesignerValueKinds.New) { Type = type, Arguments = [FormModel.Number(left), FormModel.Number(top), FormModel.Number(right), FormModel.Number(bottom)] },
            "Color" => Colour(property, type, text, qualified, culture),
            "Font" => Typeface(type, text, qualified, culture),
            _ => null,
        };
    }

    /// <summary>A value with one of its parts given anew (a Location's X), made whole of its parts as listed: a padding's of
    /// its four sides, its All alone where that is the part given.</summary>
    public static DesignerValue? OfPart(DesignProperty whole, string part, string text, bool qualified, CultureInfo culture)
    {
        if (whole.Parts is not { } parts)
        {
            return null;
        }
        string Part(string name) => name == part ? text : parts.FirstOrDefault(p => p.Name == $"{whole.Name}.{name}")?.Text ?? string.Empty;
        string separator = culture.TextInfo.ListSeparator + " ";
        return whole.Type switch
        {
            "Point" => Of(whole, string.Join(separator, Part("X"), Part("Y")), qualified, culture),
            "Size" => Of(whole, string.Join(separator, Part("Width"), Part("Height")), qualified, culture),
            "Padding" when part == "All" => Of(whole, text, qualified, culture),
            "Padding" => Of(whole, string.Join(separator, Part("Left"), Part("Top"), Part("Right"), Part("Bottom")), qualified, culture),
            _ => null,
        };
    }

    private static DesignerValue Literal(string type, string text) => new(DesignerValueKinds.Literal) { Type = type, Text = text };

    /// <summary>A number as code writes it: a negative one as its magnitude negated.</summary>
    private static DesignerValue Signed(string type, string text) =>
        text.StartsWith('-') ? new DesignerValue(DesignerValueKinds.Negate) { Arguments = [Literal(type, text[1..])] } : Literal(type, text);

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
        foreach (string word in trimmed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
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
    /// as its designer writes one: its family, its size in points, and its style where it has one; null for another unit.</summary>
    private static DesignerValue? Typeface(string type, string text, bool qualified, CultureInfo culture)
    {
        string[] parts = text.Split(culture.TextInfo.ListSeparator, StringSplitOptions.TrimEntries);
        if (parts is not [{ Length: > 0 } family, var sized, .. var rest] || !sized.EndsWith("pt", StringComparison.OrdinalIgnoreCase)
            || !float.TryParse(sized[..^2], NumberStyles.Float, culture, out float size) || !float.IsFinite(size) || size <= 0)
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
        string styleType = type.Contains('.') ? $"{type[..type.LastIndexOf('.')]}.FontStyle" : "FontStyle";
        List<DesignerValue> styled = [.. FontStyles.Skip(1).Where(styles.Contains).Select(s => new DesignerValue(DesignerValueKinds.Name) { Name = $"{styleType}.{s}" })];
        DesignerValue? ored = styled.Count == 0 ? null : styled.Skip(1).Aggregate(styled[0], (left, right) => new DesignerValue(DesignerValueKinds.Or) { Arguments = [left, right] });
        return new DesignerValue(DesignerValueKinds.New)
        {
            Type = type,
            Arguments =
            [
                Literal("string", family), Signed("float", size.ToString(CultureInfo.InvariantCulture)),
                .. ored is null ? [] : (DesignerValue[])[qualified && styled.Count > 1 ? new DesignerValue(DesignerValueKinds.Cast) { Type = styleType, Arguments = [ored] } : ored],
            ],
        };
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
