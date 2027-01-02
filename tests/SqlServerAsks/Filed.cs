using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

namespace SqlServerAsks;

/// <summary>All that is in a database, written the same way whoever is asked: a real server, whose file is kept with it, or the server in an app
/// that has read that file.</summary>
public static class Filed
{
    /// <summary>A text longer than this is told by its length and a sum of it, and so are the rows of a table of more than so many.</summary>
    private const int LongText = 100, ManyRows = 300;

    /// <summary>Has a server make a database of a script and tell what is in it, and keeps its file as the server leaves it, closed.</summary>
    public static void Make(string server, string script, string into)
    {
        string name = Path.GetFileNameWithoutExtension(script);
        using SqlConnection connection = new(server);
        connection.Open();
        Do($"IF DB_ID('{name}') IS NOT NULL DROP DATABASE [{name}]");
        Do($"CREATE DATABASE [{name}]");
        connection.ChangeDatabase(name);
        foreach (string batch in File.ReadAllText(script).ReplaceLineEndings("\n").Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries))
        {
            Do(batch);
        }
        using SqlCommand places = new("SELECT physical_name FROM sys.database_files WHERE file_id = 1; SELECT CAST(DATABASEPROPERTYEX(DB_NAME(), 'Version') AS int)", connection);
        string file;
        int version;
        using (SqlDataReader told = places.ExecuteReader())
        {
            told.Read();
            file = told.GetString(0);
            told.NextResult();
            told.Read();
            version = told.GetInt32(0);
        }
        string kept = Path.Combine(into, $"{name}-{version}");
        File.WriteAllLines(kept + ".txt", Tell(connection));
        connection.ChangeDatabase("master");
        Do($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE");
        Do($"EXEC sp_detach_db '{name}', 'true'");
        using SqlCommand read = new($"SELECT * FROM OPENROWSET(BULK '{file}', SINGLE_BLOB) AS f", connection) { CommandTimeout = 100 };
        using GZipStream packed = new(File.Create(kept + ".mdf.gz"), CompressionLevel.SmallestSize);
        packed.Write((byte[])read.ExecuteScalar());

        void Do(string sql)
        {
            using SqlCommand command = new(sql, connection) { CommandTimeout = 100 };
            command.ExecuteNonQuery();
        }
    }

    public static IEnumerable<string> Tell(DbConnection connection)
    {
        List<(string Shown, string Quoted)> tables = [];
        using (DbCommand names = connection.CreateCommand())
        {
            names.CommandText = "SELECT SCHEMA_NAME(schema_id), name FROM sys.tables";
            using DbDataReader told = names.ExecuteReader();
            while (told.Read())
            {
                (string schema, string name) = (told.GetString(0), told.GetString(1));
                tables.Add((schema == "dbo" ? name : $"{schema}.{name}", $"{Quoted(schema)}.{Quoted(name)}"));
            }
        }
        foreach ((string shown, string quoted) in tables.OrderBy(each => each.Shown, StringComparer.Ordinal))
        {
            yield return shown;
            using DbCommand all = connection.CreateCommand();
            all.CommandText = $"SELECT * FROM {quoted}";
            using DbDataReader told = all.ExecuteReader();
            yield return "  " + string.Join(", ", told.GetColumnSchema().Select(each => $"{each.ColumnName} {each.DataTypeName} {each.ColumnSize} {each.NumericPrecision} {each.NumericScale}{(each.AllowDBNull == true ? string.Empty : " not null")}{(each.IsIdentity == true ? " identity" : string.Empty)}"));
            List<string> rows = [];
            while (told.Read())
            {
                rows.Add("  | " + string.Join(" | ", Enumerable.Range(0, told.FieldCount).Select(i => Shown(told.GetProviderSpecificValue(i)))));
            }
            // A table has its rows in no order of its own.
            rows.Sort(StringComparer.Ordinal);
            foreach (string row in rows.Count <= ManyRows ? rows : [$"  {rows.Count} rows, {Sum(Encoding.UTF8.GetBytes(string.Join('\n', rows)))}"])
            {
                yield return row;
            }
        }
    }

    private static string Quoted(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    private static string Sum(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..24];

    /// <summary>A value by its very bits where they aren't those of its text.</summary>
    private static string Shown(object value) => value switch
    {
        DBNull or INullable { IsNull: true } => "NULL",
        SqlString { Value.Length: > LongText } text => $"{text.Value.Length} letters, {Sum(Encoding.Unicode.GetBytes(text.Value))}",
        SqlString text => $"'{text.Value}'",
        SqlBinary { Length: > LongText } bytes => $"{bytes.Length} bytes, {Sum(bytes.Value)}",
        SqlBinary bytes => $"0x{Convert.ToHexString(bytes.Value)}",
        SqlDateTime moment => FormattableString.Invariant($"{moment.DayTicks}:{moment.TimeTicks}"),
        DateTime moment => FormattableString.Invariant($"{moment.Ticks}"),
        TimeSpan time => FormattableString.Invariant($"{time.Ticks}"),
        SqlDouble number => BitConverter.DoubleToInt64Bits(number.Value).ToString("X16", System.Globalization.CultureInfo.InvariantCulture),
        SqlSingle number => BitConverter.SingleToInt32Bits(number.Value).ToString("X8", System.Globalization.CultureInfo.InvariantCulture),
        SqlMoney money => money.ToSqlDecimal().ToString(),
        _ => value.ToString()!,
    };
}
