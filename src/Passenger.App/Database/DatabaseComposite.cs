using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Passenger.App.Tables;

namespace Passenger.App.Database;

/// <summary>How a database writes a value made of others: PostgreSQL's arrays as {1,2,3}, DuckDB's lists as [1, 2, 3] and
/// its structs and maps as {'a': 1} and {a=1}, ClickHouse's arrays, tuples and maps as [1,2,3], (1,'a') and {'a':1}.</summary>
public enum CompositeNotation
{
    Postgres,
    DuckDb,
    ClickHouse,
}

/// <summary>A value made of others as a database returns it (an array or a list; DuckDB's struct and map, ClickHouse's
/// tuple and map): shown, copied and written into a file of rows as its database writes it (<see cref="Text"/>, which it
/// reads back), and into a JSON file as the JSON array or object it is (<see cref="Json"/>).</summary>
public sealed record DatabaseComposite(string Text, string Json) : IJsonValue
{
    /// <summary>A driver's value made of others as its database writes it; null where the value is no such one (text, bytes).</summary>
    public static DatabaseComposite? Of(object value, CompositeNotation notation)
    {
        if (!IsComposite(value, notation))
        {
            return null;
        }
        object made = Made(value, notation);
        StringBuilder text = new();
        Write(text, made, notation);
        return new DatabaseComposite(text.ToString(), JsonRows.Of(made));
    }

    public override string ToString() => Text;

    /// <summary>Whether a driver's value is one made of others: Npgsql's arrays, DuckDB's lists, structs and maps, and
    /// ClickHouse's arrays (an Array(UInt8) read as bytes), tuples and maps; never one of a driver's own types whose text
    /// is its database's (Npgsql's path, its tsvector).</summary>
    private static bool IsComposite(object value, CompositeNotation notation) => notation switch
    {
        CompositeNotation.Postgres => value is Array and not (byte[] or char[]),
        CompositeNotation.DuckDb => value is IList or IDictionary && value is not (byte[] or char[]),
        _ => value is Array and not char[] || value is ITuple or IDictionary,
    };

    /// <summary>The value as every writer reads it alike: an array of several dimensions an array of arrays, a struct's
    /// fields by name, a map's entries, a tuple's items, ClickHouse's bytes numbers.</summary>
    private static object Made(object value, CompositeNotation notation) => value switch
    {
        byte[] numbers => numbers.Select(b => (object?)(int)b).ToArray(),
        Array { Rank: > 1 } grid => Dimension(grid, 0, new int[grid.Rank], notation),
        IDictionary<string, object> fields => fields.ToDictionary(f => f.Key, f => Element(f.Value, notation)),
        IDictionary entries => entries.Keys.Cast<object>().ToDictionary(k => Element(k, notation)!, k => Element(entries[k], notation)),
        ITuple tuple => new Tupled([.. Enumerable.Range(0, tuple.Length).Select(i => Element(tuple[i], notation))]),
        IEnumerable items => items.Cast<object?>().Select(e => Element(e, notation)).ToArray(),
        _ => value,
    };

    private static object? Element(object? value, CompositeNotation notation) => value switch
    {
        null => null,
        Stream stream => BytesOf(stream),
        _ when IsComposite(value, notation) => Made(value, notation),
        _ => value,
    };

    /// <summary>A stream's bytes, as DuckDB reads a BLOB.</summary>
    internal static byte[] BytesOf(Stream stream)
    {
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static object?[] Dimension(Array grid, int rank, int[] at, CompositeNotation notation)
    {
        object?[] made = new object?[grid.GetLength(rank)];
        for (int i = 0; i < made.Length; i++)
        {
            at[rank] = grid.GetLowerBound(rank) + i;
            made[i] = rank == grid.Rank - 1 ? Element(grid.GetValue(at), notation) : Dimension(grid, rank + 1, at, notation);
        }
        return made;
    }

    private static void Write(StringBuilder text, object? value, CompositeNotation notation)
    {
        switch (value)
        {
            case null:
                text.Append("NULL");
                return;
            case Dictionary<string, object?> fields when notation == CompositeNotation.DuckDb:
                Entries(text, fields.Select(f => KeyValuePair.Create<object, object?>(f.Key, f.Value)), notation, named: true);
                return;
            case Dictionary<string, object?> fields:
                Entries(text, fields.Select(f => KeyValuePair.Create<object, object?>(f.Key, f.Value)), notation, named: false);
                return;
            case Dictionary<object, object?> entries:
                Entries(text, entries, notation, named: false);
                return;
            case Tupled tuple:
                Items(text, tuple.Items, notation, '(', ')');
                return;
            case object?[] items:
                Items(text, items, notation, notation == CompositeNotation.Postgres ? '{' : '[', notation == CompositeNotation.Postgres ? '}' : ']');
                return;
            default:
                text.Append(Scalar(value, notation));
                return;
        }
    }

    private static void Items(StringBuilder text, object?[] items, CompositeNotation notation, char open, char close)
    {
        text.Append(open);
        for (int i = 0; i < items.Length; i++)
        {
            text.Append(i == 0 ? string.Empty : notation == CompositeNotation.DuckDb ? ", " : ",");
            Write(text, items[i], notation);
        }
        text.Append(close);
    }

    /// <summary>A struct's or map's entries: DuckDB's struct as {'a': 1}, its fields' names always quoted, its map as {a=1},
    /// and ClickHouse's map as {'a':1}.</summary>
    private static void Entries(StringBuilder text, IEnumerable<KeyValuePair<object, object?>> entries, CompositeNotation notation, bool named)
    {
        text.Append('{');
        bool first = true;
        foreach ((object key, object? value) in entries)
        {
            text.Append(first ? string.Empty : notation == CompositeNotation.DuckDb ? ", " : ",");
            first = false;
            if (named)
            {
                text.Append('\'').Append(Escaped(Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty)).Append("': ");
            }
            else
            {
                Write(text, key, notation);
                text.Append(notation == CompositeNotation.DuckDb ? "=" : ":");
            }
            Write(text, value, notation);
        }
        text.Append('}');
    }

    /// <summary>A value among others as its database writes it: a number bare (a floating one's exponent in lower case, and
    /// a whole one's point kept by DuckDB), true and false (PostgreSQL's t and f), bytes as PostgreSQL's hex, and the rest
    /// as its text, quoted where its database quotes it.</summary>
    private static string Scalar(object value, CompositeNotation notation) => value switch
    {
        bool truth when notation == CompositeNotation.Postgres => truth ? "t" : "f",
        bool truth => truth ? "true" : "false",
        double or float when notation == CompositeNotation.DuckDb => Whole(Floating(value)),
        double or float => Floating(value),
        byte[] bytes when notation == CompositeNotation.Postgres => Quoted("\\x" + Convert.ToHexStringLower(bytes), notation),
        byte[] bytes when notation == CompositeNotation.DuckDb => Quoted(Blob(bytes), notation),
        _ when RowValues.IsNumber(value) => RowValues.Text(value)!,
        _ => Quoted(RowValues.Text(value) ?? string.Empty, notation),
    };

    /// <summary>A BLOB as DuckDB writes one: each printable ASCII character as itself, any other byte as \xNN.</summary>
    private static string Blob(byte[] bytes)
    {
        StringBuilder text = new(bytes.Length);
        foreach (byte b in bytes)
        {
            if (b is >= 0x20 and < 0x7f && b != (byte)'\\')
            {
                text.Append((char)b);
            }
            else
            {
                text.Append("\\x").Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }
        return text.ToString();
    }

    private static string Floating(object value) => (RowValues.Text(value) ?? string.Empty).Replace('E', 'e');

    private static string Whole(string number) => number.AsSpan().IndexOfAny(".eIN") < 0 ? number + ".0" : number;

    /// <summary>Text as its database writes it among others: PostgreSQL quotes it in " where it is empty, NULL or holds white
    /// space or what ends an element, its " and \ escaped; DuckDB in ' where it is empty, NULL, begins or ends in white
    /// space or holds what ends one, its ' and \ escaped; ClickHouse always in ', its ' and \ escaped.</summary>
    private static string Quoted(string text, CompositeNotation notation)
    {
        bool quoted = notation switch
        {
            CompositeNotation.Postgres => text.Length == 0 || text.Equals("NULL", StringComparison.OrdinalIgnoreCase) || text.AsSpan().IndexOfAny("{},\"\\ \t\n\r\v\f") >= 0,
            CompositeNotation.DuckDb => text.Length == 0 || text.Equals("NULL", StringComparison.OrdinalIgnoreCase) || char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1])
                || text.AsSpan().IndexOfAny(":=,{}()'\"[]") >= 0,
            _ => true,
        };
        if (!quoted)
        {
            return text;
        }
        return notation == CompositeNotation.Postgres
            ? "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\""
            : "'" + Escaped(text) + "'";
    }

    private static string Escaped(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);

    /// <summary>A tuple's items, which ClickHouse writes in brackets and a JSON file as an array.</summary>
    private sealed class Tupled(object?[] items) : IEnumerable<object?>
    {
        public object?[] Items { get; } = items;

        public IEnumerator<object?> GetEnumerator() => ((IEnumerable<object?>)Items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
