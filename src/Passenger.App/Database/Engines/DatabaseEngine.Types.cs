using System.Globalization;

namespace Passenger.App.Database;

/// <summary>What a column's type takes, where its name says so surely.</summary>
public enum ColumnTakes
{
    WholeNumber,
    Number,
    TrueOrFalse,
    Date,
    DateAndTime,
    Time,
    Guid,

    /// <summary>Bytes, which a file holds as Base64 or 0x-hex.</summary>
    Bytes,
}

/// <summary>How an engine's SQL writes values and types: a value as a literal (<see cref="SqlInserts"/>), and the type
/// proposed for a new column of imported values (<see cref="ImportTypes"/>); and what a type surely takes (<see cref="ColumnFit"/>).</summary>
public abstract partial class DatabaseEngine
{
    /// <summary>True or false as a literal.</summary>
    public virtual string TruthLiteral(bool truth) => truth ? "TRUE" : "FALSE";

    /// <summary>Bytes as a literal.</summary>
    public virtual string BytesLiteral(byte[] bytes) => $"X'{Convert.ToHexString(bytes)}'";

    /// <summary>Whether an array's, a tuple's or a map's text is its literal, where others read theirs from a string.</summary>
    public virtual bool WritesComposites => false;

    /// <summary>A string literal of text whose single quotes are already doubled.</summary>
    public virtual string StringLiteral(string inside) => "'" + inside + "'";

    /// <summary>The type of a column of text, the widest it holds.</summary>
    public virtual string TextType => "TEXT";

    public virtual string BooleanType => "BOOLEAN";

    public virtual string IntegerType => "BIGINT";

    /// <summary>The most digits a decimal number's type holds.</summary>
    public virtual int MostPrecision => 38;

    public virtual string DecimalType(int precision, int scale) =>
        $"DECIMAL({precision.ToString(CultureInfo.InvariantCulture)},{scale.ToString(CultureInfo.InvariantCulture)})";

    public virtual string DateType => "DATE";

    /// <summary>The type of a moment, one with its offset where <paramref name="zoned"/>.</summary>
    public virtual string TimestampType(bool zoned) => "DATETIME";

    /// <summary>Whether a column of the type named keeps a moment as written and leaves its offset from UTC out, saying nothing, where others turn it to
    /// their own time or refuse it.</summary>
    public virtual bool DropsOffset(string type) => false;

    /// <summary>What a column of the type named surely takes; null for one whose values only the database can judge (a
    /// domain's, an array's, one that holds any).</summary>
    public virtual ColumnTakes? Takes(string type) => null;

    /// <summary>Whether a column of the type named holds text, so empty text too, by its name; no array of it does.</summary>
    public virtual bool IsText(string type) => !type.EndsWith(']') && TextNames.Any(name => type.Contains(name, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] TextNames = ["char", "text", "string", "clob"];

    /// <summary>Whether a column of numbers may read a text as one, a <paramref name="whole"/> one with no fraction: false only
    /// where it surely doesn't.</summary>
    public virtual bool ReadsNumber(string text, bool whole)
    {
        string value = text.Trim().Replace("_", string.Empty, StringComparison.Ordinal);
        string unsigned = value.TrimStart('+', '-');
        if (unsigned.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || unsigned.StartsWith("0o", StringComparison.OrdinalIgnoreCase)
            || unsigned.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
        {
            return unsigned.Length > 2 && unsigned.AsSpan(2).IndexOfAnyExcept(HexDigits) < 0;
        }
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? !whole || double.IsInteger(number)
            : !whole && unsigned.Equals("inf", StringComparison.OrdinalIgnoreCase);
    }

    private static readonly System.Buffers.SearchValues<char> HexDigits = System.Buffers.SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>Whether it keeps in a column a value that is none of its type, saying nothing, where others refuse it.</summary>
    public virtual bool KeepsUnfitValues => false;
}
