using System.Globalization;
using System.Text.RegularExpressions;

namespace Passenger.App.Migrations;

/// <summary>Whether a column's new database type holds every value of its old one, from the types' names as migrations write
/// them (nvarchar(100), decimal(18,2), double precision): the well-known widenings of SQL Server, PostgreSQL and MySQL
/// lose nothing, a shorter length or a smaller size narrows it, and a change between any other two may lose some.</summary>
public static partial class EfColumnTypes
{
    /// <summary>One name for each type databases or their versions call by several.</summary>
    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["integer"] = "int", ["numeric"] = "decimal", ["dec"] = "decimal", ["character varying"] = "varchar", ["character"] = "char",
        ["national character varying"] = "nvarchar", ["double precision"] = "double", ["timestamp without time zone"] = "timestamp",
    };

    /// <summary>Text types by what they hold: those of one code page, then those of any character; text without a length
    /// holds what a varchar does.</summary>
    private static readonly string[] CodePage = ["char", "varchar"];

    private static readonly string[] AnyCharacter = ["nchar", "nvarchar"];

    private static readonly string[] Unbounded = ["text", "mediumtext", "longtext"];

    /// <summary>Whole numbers' types, each holding every value of those before it, and the digits each may have.</summary>
    private static readonly (string Name, int Digits)[] Whole = [("bit", 1), ("tinyint", 3), ("smallint", 5), ("int", 10), ("bigint", 19)];

    /// <summary>Other changes that lose nothing, whatever sizes they name.</summary>
    private static readonly HashSet<(string From, string To)> Widened =
    [
        ("real", "float"), ("real", "double"), ("float", "double"), ("smallint", "real"), ("smallint", "double"), ("int", "double"),
        ("date", "datetime2"), ("date", "timestamp"), ("smalldatetime", "datetime"), ("smalldatetime", "datetime2"),
    ];

    /// <summary>The digits after a second a datetime keeps, which a datetime2 needs as many of.</summary>
    private const int DatetimeDigits = 3;

    /// <summary>What a decimal of no size given holds at least in every database: ten digits before its point.</summary>
    private const int UnsizedDigits = 10;

    /// <summary>What a change of a column from one type to another may lose; null for nothing.</summary>
    public static EfLossKind? Lost(string from, string to)
    {
        (string was, int[] had) = Read(from);
        (string now, int[] has) = Read(to);
        if (was == now)
        {
            return Smaller(had, has) ? EfLossKind.Narrowed : null;
        }
        if (Text(was, now))
        {
            return Unbounded.Contains(now) || Length(has) >= Length(had) ? null : EfLossKind.Narrowed;
        }
        int narrow = Array.FindIndex(Whole, t => t.Name == was);
        bool widened = Widened.Contains((was, now))
            || narrow >= 0 && Array.FindIndex(Whole, t => t.Name == now) > narrow
            || narrow >= 0 && now == "decimal" && (has is [var digits, .. var after] ? digits - after.FirstOrDefault() : UnsizedDigits) >= Whole[narrow].Digits
            || (was, now) == ("datetime", "datetime2") && has is not [< DatetimeDigits];
        return widened ? null : EfLossKind.Type;
    }

    /// <summary>Whether text of one type is text of the other, its length aside: never one of any character's put into a code page.</summary>
    private static bool Text(string was, string now) =>
        CodePage.Contains(was) && (CodePage.Contains(now) || AnyCharacter.Contains(now) || Unbounded.Contains(now)) || AnyCharacter.Contains(was) && AnyCharacter.Contains(now);

    private static int Length(int[] sizes) => sizes is [var length, ..] ? length : int.MaxValue;

    /// <summary>Whether sizes hold less than those before them: a decimal's digits before its point go where more are kept
    /// after it, and a size given where there was none may be too small.</summary>
    private static bool Smaller(int[] had, int[] has) => (had, has) switch
    {
        (_, []) => false,
        ([var digits, var after], [var most, var kept]) => kept < after || most - kept < digits - after,
        _ => had.Length != has.Length || has.Zip(had).Any(s => s.First < s.Second),
    };

    /// <summary>A type's name without its sizes, by its one name, and the sizes, max the longest: nvarchar and 100, decimal
    /// and 18, 2.</summary>
    private static (string Name, int[] Sizes) Read(string type)
    {
        Match sized = Sizes().Match(type);
        string name = (sized.Success ? type.Remove(sized.Index, sized.Length) : type).Trim().ToLowerInvariant();
        int[] sizes = !sized.Success ? [] :
            [.. sized.Groups[1].Value.Split(',').Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ? size : int.MaxValue)];
        return (Named.GetValueOrDefault(name, name), sizes);
    }

    [GeneratedRegex(@"\s*\(\s*([^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Sizes();
}
