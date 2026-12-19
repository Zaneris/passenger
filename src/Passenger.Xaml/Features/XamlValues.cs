using System.Globalization;
using System.Numerics;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>What a value written as text is read as, where the framework refuses one it can't read.</summary>
public enum XamlTextKind
{
    Number,
    WholeNumber,

    /// <summary>WinUI's x:Phase: a whole number from 0, in digits alone.</summary>
    Phase,
    Thickness,

    /// <summary>A corner radius of one, two or four numbers, as Avalonia reads one.</summary>
    CornerRadius,

    /// <summary>A corner radius of one or four numbers, as WPF reads one.</summary>
    CornerRadiusOneOrFour,
    GridLength,
    Point,
    RelativePoint,
    Vector,

    /// <summary>A size of two numbers, as Avalonia reads one.</summary>
    Size,

    /// <summary>A size of Empty or two numbers from 0, as WPF reads one.</summary>
    SizeOrEmpty,

    /// <summary>A rectangle of four numbers, as Avalonia reads one.</summary>
    Rect,

    /// <summary>A rectangle of Empty or four numbers whose width and height are from 0, as WPF reads one.</summary>
    RectOrEmpty,

    /// <summary>A matrix of six numbers, or nine with its perspective, as Avalonia reads one.</summary>
    Matrix,

    /// <summary>A matrix of Identity or six numbers, as WPF reads one.</summary>
    MatrixOrIdentity,
    TimeSpan,

    /// <summary>WPF's duration: Automatic, Forever or a time span from 0.</summary>
    Duration,
}

/// <summary>A value its framework can't read: the kind it fails to be read as, the text that fails (the whole value or, in a
/// list of grid lengths, the first entry that does), and, for a whole number past what its type holds, the least and most
/// it holds.</summary>
public sealed record XamlRefusal(XamlTextKind Kind, string Text, (Int128 Least, Int128 Most)? Range = null);

/// <summary>A number, thickness, corner radius, grid length (and Avalonia's lists of them), point, vector, size, rectangle,
/// matrix, time span or WPF's duration written as text, read as the project's own framework reads it: Avalonia's as its
/// compiler parses it (AVLN1000, AVLN2005) or, for a rectangle, as its Parse does as the view loads, WPF's as its type
/// converters do, a length's units and Auto included; and WinUI's x:Phase. Another dialect's, or another type's, is not
/// read here; a nullable one is read as the type it holds.</summary>
public static class XamlValues
{
    private const NumberStyles Decimal = NumberStyles.Float | NumberStyles.AllowThousands;

    private static readonly string[] WpfUnits = ["px", "in", "cm", "pt"];

    /// <summary>The least and most each whole-number type holds.</summary>
    private static readonly Dictionary<string, (Int128 Least, Int128 Most)> Wholes = new(StringComparer.Ordinal)
    {
        ["System.Byte"] = (byte.MinValue, byte.MaxValue),
        ["System.SByte"] = (sbyte.MinValue, sbyte.MaxValue),
        ["System.Int16"] = (short.MinValue, short.MaxValue),
        ["System.UInt16"] = (ushort.MinValue, ushort.MaxValue),
        ["System.Int32"] = (int.MinValue, int.MaxValue),
        ["System.UInt32"] = (uint.MinValue, uint.MaxValue),
        ["System.Int64"] = (long.MinValue, long.MaxValue),
        ["System.UInt64"] = (ulong.MinValue, ulong.MaxValue),
    };

    /// <summary>What of <paramref name="value"/>, read after a <c>{}</c> escape, fails to be read, and as what, for a property
    /// of <paramref name="type"/> (its full name) in the dialect, read by <paramref name="converter"/> where its property
    /// names one; null where it is read, or where the type, the converter or the dialect is not one read here. Its text is
    /// trimmed, but where the value is read once its outer space is gone (<c>" {}12"</c>), the space being what fails.</summary>
    public static XamlRefusal? Refused(XamlDialect dialect, string type, string value, string? converter = null) =>
        QuotedTrimmed(value, written => RefusalOf(dialect, type, MarkupExtension.Unescaped(written), converter));

    /// <summary>The full name of the type a property's value is read as: a <c>Nullable&lt;T&gt;</c>'s <c>T</c>, as both
    /// frameworks read one, else the type itself, a name source writes (<c>Size</c>) resolved where the project's types do.</summary>
    public static string ReadAs(TypeSystem types, TypeRef type)
    {
        TypeRef held = type is { IsArray: false, Name: "System.Nullable`1", Arguments: [{ } of] } ? of : type;
        return types.Resolve(held)?.FullName ?? held.Name;
    }

    /// <summary>Why WinUI's x:Phase refuses <paramref name="value"/>, its text trimmed as <see cref="Refused"/> trims it;
    /// null where it is a whole number from 0.</summary>
    public static XamlRefusal? PhaseRefused(string value) => QuotedTrimmed(value, written =>
        !BigInteger.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out BigInteger phase) ? new XamlRefusal(XamlTextKind.Phase, written)
        : phase > int.MaxValue ? new XamlRefusal(XamlTextKind.Phase, written, (0, int.MaxValue))
        : null);

    /// <summary>A refusal's text trimmed, but where the value is read once its outer space is gone, the space being what
    /// fails.</summary>
    private static XamlRefusal? QuotedTrimmed(string value, Func<string, XamlRefusal?> refusalOf)
    {
        if (refusalOf(value) is not { } refused)
        {
            return null;
        }
        return refusalOf(value.Trim()) is null ? refused : refused with { Text = refused.Text.Trim() };
    }

    private static XamlRefusal? RefusalOf(XamlDialect dialect, string type, string value, string? converter) => dialect switch
    {
        AvaloniaDialect when converter is null => Avalonia(type, value),
        WpfDialect when converter is null or "System.Windows.LengthConverter" or "System.Windows.FontSizeConverter" => Wpf(type, value),
        _ => null,
    };

    /// <summary>The full name of the type converter a property's [TypeConverter] names on its CLR property, field, or an
    /// attached property's setter or getter, where WPF's own carry theirs (<c>Canvas.GetLeft</c>); null where none does.</summary>
    public static string? ConverterOf(XamlProperty property)
    {
        ClrMember? getter = property.IsAttached
            ? property.Owner.Members.FirstOrDefault(m => m.Kind == MemberKind.Method && m.IsStatic && m.Name == "Get" + property.Name && m.Parameters.Count == 1)
            : null;
        ClrAttribute? named = new[] { property.ClrProperty, property.Field, property.Setter, getter }.Select(m => m?.Attributes.FirstOrDefault(a => a.ShortName == "TypeConverter"))
            .FirstOrDefault(a => a is not null);
        return named?.Arguments.FirstOrDefault() switch
        {
            null when named is null => null,
            TypeRef type => type.Name,
            string name => name.Split(',')[0].Trim(),
            _ => "?",
        };
    }

    private static XamlRefusal? Avalonia(string type, string value) => type switch
    {
        "System.Double" or "System.Single" => Unless(Number(value), XamlTextKind.Number, value),
        "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16" or "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64"
            => WholeNumber(type, value, hex: false),
        "Avalonia.Thickness" => Unless(Tokens(value) is { Count: 1 or 2 or 4 } numbers && numbers.All(Number), XamlTextKind.Thickness, value),
        "Avalonia.CornerRadius" => Unless(Tokens(value) is { Count: 1 or 2 or 4 } numbers && numbers.All(Number), XamlTextKind.CornerRadius, value),
        "Avalonia.Point" => Unless(Tokens(value) is { Count: 2 } numbers && numbers.All(Number), XamlTextKind.Point, value),
        "Avalonia.Vector" => Unless(Tokens(value) is { Count: 2 } numbers && numbers.All(Number), XamlTextKind.Vector, value),
        "Avalonia.RelativePoint" => Unless(RelativePoint(value), XamlTextKind.RelativePoint, value),
        "Avalonia.Controls.GridLength" => Unless(AvaloniaGridLength(value), XamlTextKind.GridLength, value),
        "Avalonia.Controls.RowDefinitions" or "Avalonia.Controls.ColumnDefinitions"
            => value.Split([',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(entry => !AvaloniaGridLength(entry)) is { } entry
                ? new XamlRefusal(XamlTextKind.GridLength, entry)
                : null,
        "Avalonia.Size" => Unless(Tokens(value) is { Count: 2 } numbers && numbers.All(Number), XamlTextKind.Size, value),
        "Avalonia.Rect" => Unless(Tokens(value) is { Count: 4 } numbers && numbers.All(Number), XamlTextKind.Rect, value),
        "Avalonia.Matrix" => Unless(AvaloniaMatrix(value), XamlTextKind.Matrix, value),
        "System.TimeSpan" => Unless(AvaloniaTimeSpan(value.Trim()), XamlTextKind.TimeSpan, value),
        _ => null,
    };

    private static XamlRefusal? Wpf(string type, string value) => type switch
    {
        "System.Double" or "System.Single" => Unless(WpfLength(value), XamlTextKind.Number, value),
        "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16" or "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64"
            => WholeNumber(type, value, hex: true),
        "System.Windows.Thickness" => Unless(Tokens(value) is { Count: 1 or 2 or 4 } lengths && lengths.All(WpfLength), XamlTextKind.Thickness, value),
        "System.Windows.CornerRadius" => Unless(Tokens(value) is { Count: 1 or 4 } numbers && numbers.All(Number), XamlTextKind.CornerRadiusOneOrFour, value),
        "System.Windows.Point" => Unless(Tokens(value) is { Count: 2 } numbers && numbers.All(Number), XamlTextKind.Point, value),
        "System.Windows.Vector" => Unless(Tokens(value) is { Count: 2 } numbers && numbers.All(Number), XamlTextKind.Vector, value),
        "System.Windows.GridLength" => Unless(WpfGridLength(value.Trim()), XamlTextKind.GridLength, value),
        "System.Windows.Size" => Unless(WpfSized(value, 2), XamlTextKind.SizeOrEmpty, value),
        "System.Windows.Rect" => Unless(WpfSized(value, 4), XamlTextKind.RectOrEmpty, value),
        "System.Windows.Media.Matrix" => Unless(Tokens(value) is ["Identity"] || (Tokens(value) is { Count: 6 } numbers && numbers.All(Number)), XamlTextKind.MatrixOrIdentity, value),
        "System.TimeSpan" => Unless(TimeSpan.TryParse(value.Trim(), CultureInfo.InvariantCulture, out _), XamlTextKind.TimeSpan, value),
        "System.Windows.Duration" => Unless(value.Trim() is "Automatic" or "Forever"
            || (TimeSpan.TryParse(value.Trim(), CultureInfo.InvariantCulture, out TimeSpan span) && span >= TimeSpan.Zero), XamlTextKind.Duration, value),
        _ => null,
    };

    private static XamlRefusal? Unless(bool read, XamlTextKind kind, string value) => read ? null : new XamlRefusal(kind, value);

    private static bool Number(string text) => double.TryParse(text, Decimal, CultureInfo.InvariantCulture, out _);

    /// <summary>Why a whole number is refused, a number past what its type holds naming the least and most it holds; null
    /// where it is read, around any space, in .NET's invariant digits.</summary>
    private static XamlRefusal? WholeNumber(string type, string value, bool hex)
    {
        (Int128 Least, Int128 Most) range = Wholes[type];
        string text = value.Trim();
        // WPF's integer converters read 0x, &h and # as hexadecimal, as TypeConverter does; Avalonia's compiler does not.
        if (hex && (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || text.StartsWith("&h", StringComparison.OrdinalIgnoreCase) || text.StartsWith('#')))
        {
            return Hexadecimal(type, text[(text[0] == '#' ? 1 : 2)..]) switch
            {
                HexRead.Read => null,
                HexRead.Past => new XamlRefusal(XamlTextKind.WholeNumber, value, range),
                _ => new XamlRefusal(XamlTextKind.WholeNumber, value),
            };
        }
        if (!BigInteger.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out BigInteger number))
        {
            return new XamlRefusal(XamlTextKind.WholeNumber, value);
        }
        return number < range.Least || number > range.Most ? new XamlRefusal(XamlTextKind.WholeNumber, value, range) : null;
    }

    private enum HexRead
    {
        Read,
        Past,
        Unread,
    }

    /// <summary>How a whole number's digits after its hexadecimal mark read as WPF's converters read them: by .NET's own
    /// reading of base 16, which takes a second 0x and a sign of its own that no number style does.</summary>
    private static HexRead Hexadecimal(string type, string digits)
    {
        try
        {
            object read = type switch
            {
                "System.Byte" => Convert.ToByte(digits, 16),
                "System.SByte" => Convert.ToSByte(digits, 16),
                "System.Int16" => Convert.ToInt16(digits, 16),
                "System.UInt16" => Convert.ToUInt16(digits, 16),
                "System.UInt32" => Convert.ToUInt32(digits, 16),
                "System.Int64" => Convert.ToInt64(digits, 16),
                "System.UInt64" => Convert.ToUInt64(digits, 16),
                _ => Convert.ToInt32(digits, 16),
            };
            return read is null ? HexRead.Unread : HexRead.Read;
        }
        catch (FormatException)
        {
            return HexRead.Unread;
        }
        catch (OverflowException)
        {
            return HexRead.Past;
        }
        catch (ArgumentException)
        {
            return HexRead.Unread;
        }
    }

    /// <summary>The parts of a value as both frameworks' tokenizers read a struct's: apart by one comma or by spaces, a part
    /// left empty (<c>1,,2</c>, a comma first or last) refusing it; null where one is.</summary>
    private static List<string>? Tokens(string value)
    {
        List<string> tokens = [];
        int at = 0;
        bool afterComma = false;
        while (true)
        {
            while (at < value.Length && char.IsWhiteSpace(value[at]))
            {
                at++;
            }
            if (at == value.Length)
            {
                return afterComma ? null : tokens;
            }
            if (value[at] == ',')
            {
                return null;
            }
            int start = at;
            while (at < value.Length && value[at] != ',' && !char.IsWhiteSpace(value[at]))
            {
                at++;
            }
            tokens.Add(value[start..at]);
            while (at < value.Length && char.IsWhiteSpace(value[at]))
            {
                at++;
            }
            afterComma = at < value.Length && value[at] == ',';
            if (afterComma)
            {
                at++;
            }
        }
    }

    /// <summary>A size's or rectangle's parts as WPF's Parse reads them: Empty alone, or as many numbers as it takes, its
    /// last two (a width and height) never below 0.</summary>
    private static bool WpfSized(string value, int count) =>
        Tokens(value) is ["Empty"] || (Tokens(value) is { } numbers && numbers.Count == count && numbers.All(Number) && numbers.TakeLast(2).All(n => !(Read(n) < 0)));

    private static double Read(string number) => double.Parse(number, Decimal, CultureInfo.InvariantCulture);

    /// <summary>A matrix as Avalonia's Parse reads one: six numbers, then up to three more read in turn while each is one,
    /// the first that isn't ending the reading, and nothing after the last read.</summary>
    private static bool AvaloniaMatrix(string value)
    {
        if (Tokens(value) is not { Count: >= 6 and <= 9 } parts || !parts.Take(6).All(Number))
        {
            return false;
        }
        int read = 6;
        while (read < parts.Count && read < 9)
        {
            read++;
            if (!Number(parts[read - 1]))
            {
                break;
            }
        }
        return read == parts.Count;
    }

    /// <summary>A time span as Avalonia's compiler reads one: .NET's invariant reading of one, else, with no colon, a number
    /// of seconds a time span holds.</summary>
    private static bool AvaloniaTimeSpan(string text)
    {
        if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out _))
        {
            return true;
        }
        if (text.Contains(':', StringComparison.Ordinal) || !double.TryParse(text, Decimal, CultureInfo.InvariantCulture, out double seconds))
        {
            return false;
        }
        try
        {
            TimeSpan.FromSeconds(seconds);
        }
        catch (OverflowException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
        return true;
    }

    private static bool RelativePoint(string value)
    {
        if (Tokens(value) is not { Count: 2 } parts || parts[0].EndsWith('%') != parts[1].EndsWith('%'))
        {
            return false;
        }
        return parts.All(p => Number(p.TrimEnd('%')) && p.Count(c => c == '%') <= 1);
    }

    /// <summary>A grid length as Avalonia's GridLength.Parse reads one: Auto in any case and as written, a share
    /// (<c>*</c>, <c>2*</c>) or pixels, never less than none, nor endless.</summary>
    private static bool AvaloniaGridLength(string text)
    {
        if (text.Equals("Auto", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        string number = text.EndsWith('*') ? text[..^1].Trim() : text;
        if (number.Length == 0 && text.EndsWith('*'))
        {
            return true;
        }
        return double.TryParse(number, Decimal, CultureInfo.InvariantCulture, out double length) && length >= 0 && double.IsFinite(length);
    }

    /// <summary>A length as WPF's LengthConverter reads one: Auto, or a number with px, in, cm or pt after it, a unit with
    /// none before it read as nothing.</summary>
    private static bool WpfLength(string text)
    {
        string trimmed = text.Trim();
        if (trimmed.Equals("Auto", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        string number = WithoutUnit(trimmed);
        return number.Length == 0 || Number(number);
    }

    /// <summary>A grid length as WPF's GridLengthConverter reads one: Auto, a share (<c>*</c>, <c>2*</c>) or a length with
    /// its unit, any number but NaN or an endless one, a negative too, which only the property it is given refuses.</summary>
    private static bool WpfGridLength(string text)
    {
        if (text.Equals("Auto", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        bool share = !text.EndsWith("px", StringComparison.OrdinalIgnoreCase) && text.EndsWith('*');
        string number = share ? text[..^1] : WithoutUnit(text);
        if (number.Length == 0)
        {
            return share;
        }
        return double.TryParse(number, Decimal, CultureInfo.InvariantCulture, out double length) && double.IsFinite(length);
    }

    private static string WithoutUnit(string text) =>
        WpfUnits.FirstOrDefault(u => text.EndsWith(u, StringComparison.OrdinalIgnoreCase)) is { } unit ? text[..^unit.Length] : text;
}
