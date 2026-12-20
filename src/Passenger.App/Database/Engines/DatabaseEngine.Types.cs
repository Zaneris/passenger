using System.Globalization;

namespace Passenger.App.Database;

/// <summary>How an engine's SQL writes values and types: a value as a literal (<see cref="SqlInserts"/>), and the type
/// proposed for a new column of imported values (<see cref="ImportTypes"/>).</summary>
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
}
