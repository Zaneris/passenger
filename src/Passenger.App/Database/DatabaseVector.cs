using System.Globalization;
using System.Text;
using Passenger.App.Tables;

namespace Passenger.App.Database;

/// <summary>A value of SQL Server's vector type: its base type as SQL Server names it, how many values it holds, and those
/// values as the JSON array SQL Server reads as a vector, which a cell shows and copies and a file of rows holds
/// (<see cref="IJsonValue"/>), and SQL Server converts when it is inserted as text. Its type, the same in every cell of its
/// column, is its column's (<see cref="Type"/>).</summary>
public sealed record DatabaseVector(string BaseType, int Dimensions, string Json) : IJsonValue
{
    private const string Float32 = "float32";
    private const string Float16 = "float16";

    /// <summary>A float32 vector, each value the shortest decimal that reads back as itself.</summary>
    public static DatabaseVector Of(ReadOnlySpan<float> values)
    {
        StringBuilder json = Begun(values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            Number(json, i, values[i]);
        }
        return new DatabaseVector(Float32, values.Length, json.Append(']').ToString());
    }

    /// <summary>A float16 vector, each value widened to a float32 first, as exactly as it is held, then written as one is.</summary>
    public static DatabaseVector Of(ReadOnlySpan<Half> values)
    {
        StringBuilder json = Begun(values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            Number(json, i, (float)values[i]);
        }
        return new DatabaseVector(Float16, values.Length, json.Append(']').ToString());
    }

    /// <summary>Its type as SQL Server declares a column of it, as in vector(3, float32).</summary>
    public string Type => TypeOf(Dimensions, BaseType);

    /// <summary>A vector type as SQL Server declares a column of it, its base type written, float32's too.</summary>
    public static string TypeOf(int dimensions, string baseType) => $"vector({dimensions.ToString(CultureInfo.InvariantCulture)}, {baseType})";

    public override string ToString() => Json;

    private static StringBuilder Begun(int count) => new StringBuilder(2 + count * 12).Append('[');

    private static void Number(StringBuilder json, int at, float value)
    {
        if (at > 0)
        {
            json.Append(',');
        }
        Span<char> written = stackalloc char[32];
        if (value.TryFormat(written, out int length, default, CultureInfo.InvariantCulture))
        {
            json.Append(written[..length]);
        }
        else
        {
            json.Append(value.ToString(CultureInfo.InvariantCulture));
        }
    }
}
