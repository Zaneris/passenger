using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace SqlServerAsks;

/// <summary>Asks a server the batches of a file of cases, in turn over one connection, and writes what each was told: its columns
/// with their types, its rows, how many rows each statement changed, and its errors. A batch is a line, and the lines after it
/// that begin with a space; CALL name | @a Int 5 | @b NVarChar(20) x out | @r return is a procedure called by its name, as a client does it, and
/// TOGETHER one | @a Int 5 || CALL name | @b Int 6 several commands in one message, as a data adapter sends its rows (SqlBatch).</summary>
public static partial class Telling
{
    private const string Call = "CALL ", Together = "TOGETHER ";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static IEnumerable<string> Batches(string cases)
    {
        StringBuilder batch = new();
        foreach (string line in cases.ReplaceLineEndings("\n").Split('\n').Append("end"))
        {
            if (line.StartsWith(' '))
            {
                batch.Append('\n').Append(line);
                continue;
            }
            if (batch.Length > 0)
            {
                yield return batch.ToString();
            }
            batch.Clear();
            batch.Append(line.StartsWith("--", StringComparison.Ordinal) ? string.Empty : line);
        }
    }

    /// <summary>What a batch was told, a line for each part of it.</summary>
    public static List<string> Tell(SqlConnection connection, string batch)
    {
        List<string> told = [];
        connection.InfoMessage += Said;
        if (batch.StartsWith(Together, StringComparison.Ordinal))
        {
            using SqlBatch several = new(connection);
            foreach (string each in batch[Together.Length..].Split("||", StringSplitOptions.TrimEntries))
            {
                (string text, CommandType type, SqlParameter[] given) = Parted(each);
                SqlBatchCommand one = new(text) { CommandType = type };
                one.Parameters.AddRange(given);
                several.BatchCommands.Add(one);
            }
            Read(several.ExecuteReader, told);
            told.AddRange(several.BatchCommands.Cast<SqlBatchCommand>().Select(each => $"  count {each.RecordsAffected}"));
            told.AddRange(several.BatchCommands.Cast<SqlBatchCommand>().SelectMany(each => Back(each.Parameters)));
        }
        else
        {
            using SqlCommand command = new(batch, connection);
            SqlParameter[] given = [];
            (command.CommandText, command.CommandType, given) = batch.StartsWith(Call, StringComparison.Ordinal) ? Parted(batch) : (batch, CommandType.Text, given);
            command.Parameters.AddRange(given);
            command.StatementCompleted += Counted;
            Read(command.ExecuteReader, told);
            command.StatementCompleted -= Counted;
            told.AddRange(Back(command.Parameters));
        }
        connection.InfoMessage -= Said;
        return told;

        // But for what a connection is in now, told in another way as well, and two warnings nothing goes by: of a NULL summed, and of a procedure not made yet.
        void Said(object sender, SqlInfoMessageEventArgs e) => told.AddRange(e.Errors.Cast<SqlError>().Where(each => each.Number is not (5701 or 5703 or 8153 or 2007)).Select(each => $"  said {each.Number}, {each.Class}: {Masked(each.Message)}"));

        void Counted(object? sender, StatementCompletedEventArgs e) => told.Add($"  count {e.RecordCount}");
    }

    private static void Read(Func<SqlDataReader> asks, List<string> told)
    {
        try
        {
            using SqlDataReader reader = asks();
            do
            {
                if (reader.FieldCount > 0)
                {
                    told.Add("  " + string.Join(", ", reader.GetColumnSchema().Select(Column)));
                }
                while (reader.Read())
                {
                    told.Add("  | " + string.Join(" | ", Enumerable.Range(0, reader.FieldCount).Select(i => Value(reader.GetSqlValue(i)))));
                }
            }
            while (reader.NextResult());
        }
        catch (SqlException e)
        {
            told.AddRange(e.Errors.Cast<SqlError>().Select(each => $"  error {each.Number}, {each.Class}: {Masked(each.Message)}"));
        }
    }

    private static IEnumerable<string> Back(SqlParameterCollection given) => given.Cast<SqlParameter>().Where(each => each.Direction != ParameterDirection.Input).Select(each => $"  {each.ParameterName} = {(each.SqlValue is { } value ? Value(value) : "nothing")}");

    /// <summary>A command with parameters as a case writes it: a statement, or a procedure after CALL.</summary>
    private static (string Text, CommandType Type, SqlParameter[] Given) Parted(string command)
    {
        bool isCall = command.StartsWith(Call, StringComparison.Ordinal);
        string[] parts = (isCall ? command[Call.Length..] : command).Split('|', StringSplitOptions.TrimEntries);
        return (parts[0], isCall ? CommandType.StoredProcedure : CommandType.Text, [.. parts[1..].Select(Parameter)]);
    }

    /// <summary>A parameter as a case writes it: its name, its type, what it is given (~ for a blank, NULL, nothing for none; a VarBinary's bytes by their figures) and which way it goes.</summary>
    private static SqlParameter Parameter(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts is [var status, "return"])
        {
            return new SqlParameter(status, SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        }
        string[] type = parts[1].Split('(', ')');
        bool isBack = parts[^1] == "out";
        string? given = parts.Length > (isBack ? 3 : 2) ? parts[2].Replace('~', ' ') : null;
        SqlParameter made = new(parts[0], Enum.Parse<SqlDbType>(type[0])) { Direction = !isBack ? ParameterDirection.Input : given is null ? ParameterDirection.Output : ParameterDirection.InputOutput, Value = given switch { null or "NULL" => given is null ? null : DBNull.Value, _ when type[0] == nameof(SqlDbType.UniqueIdentifier) => Guid.Parse(given), _ when type[0] is nameof(SqlDbType.VarBinary) or nameof(SqlDbType.Binary) => Convert.FromHexString(given), _ => given } };
        made.Size = type.Length > 1 ? int.Parse(type[1], Invariant) : made.Size;
        return made;
    }

    private static string Column(DbColumn column)
    {
        string type = column.DataTypeName!;
        string more = type switch
        {
            "decimal" => $"({column.NumericPrecision},{column.NumericScale})",
            "time" or "datetime2" or "datetimeoffset" => $"({column.NumericScale})",
            "varchar" or "nvarchar" or "char" or "nchar" or "varbinary" or "binary" => column.IsLong == true || column.ColumnSize == int.MaxValue ? "(max)" : $"({column.ColumnSize})",
            _ => string.Empty,
        };
        return $"{(column.ColumnName.Length == 0 ? "?" : column.ColumnName)} {type}{more}{(column.AllowDBNull == false ? " not null" : string.Empty)}{(column.IsIdentity == true ? " identity" : string.Empty)}";
    }

    private static string Value(object value) => value switch
    {
        INullable { IsNull: true } or DBNull => "NULL",
        SqlString text => $"'{Shown(text.Value)}'",
        SqlDateTime moment => moment.Value.ToString("yyyy-MM-dd HH:mm:ss.fff", Invariant),
        DateTime moment => moment.ToString("yyyy-MM-dd HH:mm:ss.fffffff", Invariant),
        TimeSpan time => time.ToString("c", Invariant),
        SqlDouble number => number.Value.ToString("R", Invariant),
        SqlSingle number => number.Value.ToString("R", Invariant),
        SqlBinary bytes => "0x" + Convert.ToHexString(bytes.Value),
        SqlMoney money => money.ToSqlDecimal().ToString(),
        _ => Convert.ToString(value, Invariant) ?? string.Empty,
    };

    private static string Shown(string text) => text.ReplaceLineEndings("\\n");

    /// <summary>A message without the numbers a server makes up for a constraint it names itself.</summary>
    private static string Masked(string message) => Shown(MadeUp().Replace(message, "__#"));

    [GeneratedRegex("__[0-9A-F]{8,16}(?=['\"])", RegexOptions.CultureInvariant)]
    private static partial Regex MadeUp();
}
