using System.Data.Common;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Npgsql;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Database;

/// <summary>A file of rows to import: where it is, whether it is JSON (else CSV), a CSV's separator and whether its first
/// row names its columns.</summary>
public sealed record ImportFile(string Path, bool Json, char Separator, bool Header)
{
    /// <summary>The encoding the person reads it in, where it is open in an editor; null for the one its bytes tell (<see cref="ReadThrough"/>).</summary>
    public Encoding? Encoding { get; init; }

    /// <summary>A file's format as its name says it: JSON for .json, .jsonl and .ndjson, else CSV, a .tsv's at its tabs.</summary>
    public static ImportFile Of(string path, char separator) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".json" or ".jsonl" or ".ndjson" => new ImportFile(path, true, ',', true),
        ".tsv" => new ImportFile(path, false, '\t', true),
        _ => new ImportFile(path, false, separator, true),
    };
}

/// <summary>A file's column as an import takes it: its name, the table's column it goes into (null: passed over), and that
/// column's type: its own, or the one a new table gives it.</summary>
public sealed record ImportColumn(string Name, string? Into, string Type)
{
    /// <summary>Whether its days written in figures come before their months, or after (false); null where the database reads each as it stands.</summary>
    public bool? DayFirst { get; init; }
}

/// <summary>An import as the person chose it: the file, the table, whether to make it, and each of the file's columns.</summary>
public sealed record ImportChoice(ImportFile File, DatabaseTable Table, bool Made, IReadOnlyList<ImportColumn> Columns)
{
    /// <summary>What is done with a row holding a value that doesn't fit its column.</summary>
    public UnfitRow Unfit { get; init; }

    /// <summary>The file's columns whose dates are written in both orders (<see cref="DateOrder.IsMixed"/>), which the database reads each as it can.</summary>
    public IReadOnlyList<string> MixedDates { get; init; } = [];

    /// <summary>Whether it writes the same rows into the same columns as another, whatever is done with those that don't fit.</summary>
    public bool Writes(ImportChoice other) => File == other.File && Table == other.Table && Made == other.Made && Columns.SequenceEqual(other.Columns);
}

/// <summary>What an import does with a row holding a value that doesn't fit its column (<see cref="ColumnFit"/>).</summary>
public enum UnfitRow
{
    /// <summary>Ends there, nothing written.</summary>
    Stops,
    LeftOut,

    /// <summary>Gives the value to the database as its text, which keeps or refuses it.</summary>
    Written,
}

/// <summary>How many of a file's rows hold a value that doesn't fit its column, and why the first of them don't, by their
/// places in the file, counting from 1.</summary>
public sealed record UnfitRows(long Count, IReadOnlyList<(long Row, Words Why)> First)
{
    /// <summary>The order of days and months of each of the file's columns that goes into a date's, by its place.</summary>
    public IReadOnlyDictionary<int, DateOrder> Dates { get; init; } = new Dictionary<int, DateOrder>();
}

/// <summary>How many rows an import wrote, and how many it left out.</summary>
public readonly record struct ImportedRows(long Written, long LeftOut);

/// <summary>The first rows of a file, its columns' names and the rows' cells as text, and each column's first values (a
/// JSON member's from wherever it first comes), which a new table's types are proposed from.</summary>
public sealed record ImportPreview(IReadOnlyList<string> Columns, IReadOnlyList<string?[]> Rows)
{
    public IReadOnlyList<IReadOnlyList<string>> Samples { get; init; } = [];
}

/// <summary>A row the database or its column's type refused: its place in the file, counting from 1, and why.</summary>
public sealed class ImportRefused(long row, Words why) : Exception(why.English), IWordedFailure
{
    public long Row { get; } = row;

    public Words Why { get; } = why;
}

/// <summary>A CSV's or JSON file's rows written into a table, read from the file as they come, in one transaction where the
/// database allows (a new MySQL table is made before it, as its DDL commits, and dropped again where a row is refused): the
/// first row the database refuses, or one that doesn't fit where the choice is to stop there, ends it and nothing is written.</summary>
public static class RowImport
{
    /// <summary>How often <see cref="RunAsync"/> tells its progress, in rows.</summary>
    public const int Told = 1000;

    /// <summary>How many rows go to a server in one round trip.</summary>
    public const int BatchRows = 250;

    private const string Savepoint = "passenger_import";

    /// <summary>A cell's value as its parameter takes it, and whether PostgreSQL reads it as a literal of its column's type.</summary>
    private readonly record struct Cell(object Value, bool Literal);

    /// <summary>The first <paramref name="count"/> rows of a file and its columns: a CSV's first row's names where it has a
    /// header, else column1 and on; every member a JSON file's rows name, the whole file read for them as it comes, in the
    /// order they first come, each with its first <paramref name="count"/> values.</summary>
    public static async Task<ImportPreview> PreviewAsync(ImportFile file, int count, CancellationToken cancel)
    {
        List<string?[]> rows = [];
        List<string> names = [];
        Encoding encoding = ReadThrough.EncodingOf(file.Path, file.Encoding, cancel);
        if (file.Json)
        {
            List<IReadOnlyList<(string Name, string? Value)>> read = [];
            Dictionary<string, List<string>> samples = new(StringComparer.Ordinal);
            await foreach (IReadOnlyList<(string Name, string? Value)> row in JsonRecords.ReadAsync(() => ReadThrough.OpenUtf8(file.Path, encoding), cancel))
            {
                if (read.Count < count)
                {
                    read.Add(row);
                }
                foreach ((string name, string? value) in row)
                {
                    if (!samples.TryGetValue(name, out List<string>? values))
                    {
                        names.Add(name);
                        values = samples[name] = [];
                    }
                    if (value is not null && values.Count < count)
                    {
                        values.Add(value);
                    }
                }
            }
            rows.AddRange(read.Select(row => names.Select(n => row.FirstOrDefault(m => m.Name == n).Value).ToArray()));
            return new ImportPreview(names, rows) { Samples = [.. names.Select(n => (IReadOnlyList<string>)samples[n])] };
        }
        using StreamReader reader = ReadThrough.Open(file.Path, encoding);
        CsvRecords records = new(reader, file.Separator);
        string?[]? header = file.Header ? records.Next() : null;
        while (rows.Count < count && records.Next() is { } record)
        {
            rows.Add(record);
        }
        int width = Math.Max(header?.Length ?? 0, rows.Count == 0 ? 0 : rows.Max(r => r.Length));
        names.AddRange(Named(header, width));
        return new ImportPreview(names, rows)
        {
            Samples = [.. Enumerable.Range(0, width).Select(i => (IReadOnlyList<string>)[.. rows.Select(r => i < r.Length ? r[i] : null).OfType<string>()])],
        };
    }

    /// <summary>A CSV's columns by its first row where that names them, column1 and on for one it doesn't.</summary>
    private static IEnumerable<string> Named(string?[]? header, int width) => Enumerable.Range(0, width).Select(i => header is not null && i < header.Length && header[i] is { Length: > 0 } name
        ? name : $"column{(i + 1).ToString(CultureInfo.InvariantCulture)}");

    /// <summary>Each row of the file, its cells in the order of <paramref name="columns"/> (a JSON member it lacks is none), read as they come; refused where the
    /// file names other columns than those by now, or the same in another order.</summary>
    private static async IAsyncEnumerable<string?[]> RowsAsync(ImportFile file, IReadOnlyList<string> columns, [EnumeratorCancellation] CancellationToken cancel)
    {
        Encoding encoding = ReadThrough.EncodingOf(file.Path, file.Encoding, cancel);
        if (file.Json)
        {
            Dictionary<string, int> at = columns.Select((name, i) => (name, i)).ToDictionary(c => c.name, c => c.i, StringComparer.Ordinal);
            await foreach (IReadOnlyList<(string Name, string? Value)> row in JsonRecords.ReadAsync(() => ReadThrough.OpenUtf8(file.Path, encoding), cancel))
            {
                string?[] cells = new string?[columns.Count];
                foreach ((string name, string? value) in row)
                {
                    cells[at.TryGetValue(name, out int place) ? place : throw Moved()] = value;
                }
                yield return cells;
            }
            yield break;
        }
        using StreamReader reader = ReadThrough.Open(file.Path, encoding);
        CsvRecords records = new(reader, file.Separator);
        if (file.Header && records.Next() is { } header && !Named(header, Math.Max(header.Length, columns.Count)).SequenceEqual(columns))
        {
            throw Moved();
        }
        long line = 0;
        while (Next() is { } record)
        {
            cancel.ThrowIfCancellationRequested();
            yield return record;
        }

        // Its bytes were all read as its encoding was found, so the file is another one by now.
        string?[]? Next()
        {
            line++;
            try
            {
                return records.Next();
            }
            catch (DecoderFallbackException)
            {
                throw new UnreadBytesException(file.Path, line);
            }
        }

        RefusedException Moved() => new(Refusals.ImportColumnsMoved(Path.GetFileName(file.Path)));
    }

    /// <summary>The rows of a file holding a value that doesn't fit the column it goes into, or more cells than the file has columns, the whole file read for
    /// them, the first <paramref name="named"/> with why, and the order its dates are written in, which all of its rows tell together.</summary>
    public static async Task<UnfitRows> CheckAsync(DatabaseKind kind, ImportFile file, IReadOnlyList<ImportColumn> columns, int named, CancellationToken cancel)
    {
        (int Place, ColumnFit Fit)[] judged = [.. Fits(kind, columns).Where(c => c.Fit.Judges)];
        // A database that keeps any text in any column keeps a date as it is written.
        Dictionary<int, DateOrder> dates = judged.Where(c => c.Fit.IsDated && !kind.Engine.KeepsUnfitValues).ToDictionary(c => c.Place, _ => new DateOrder());
        long count = 0;
        List<(long Row, Words Why)> first = [];
        long row = 0;
        await foreach (string?[] cells in RowsAsync(file, [.. columns.Select(c => c.Name)], cancel))
        {
            row++;
            foreach ((int place, DateOrder order) in dates)
            {
                order.See(place < cells.Length ? cells[place] : null);
            }
            if (WhyUnfit(judged, cells, columns.Count) is { } why)
            {
                count++;
                if (first.Count < named)
                {
                    first.Add((row, why));
                }
            }
        }
        return new UnfitRows(count, first) { Dates = dates };
    }

    /// <summary>The fit of each of the table's columns a file's column goes into, with the file's column's place.</summary>
    public static IEnumerable<(int Place, ColumnFit Fit)> Fits(DatabaseKind kind, IReadOnlyList<ImportColumn> columns) =>
        Enumerable.Range(0, columns.Count).Where(i => columns[i].Into is not null).Select(i => (i, new ColumnFit(kind, columns[i].Into!, columns[i].Type, inFile: true)));

    /// <summary>Why the first of a row's cells that doesn't fit its column doesn't, or those past the file's <paramref name="columns"/> that hold anything; null
    /// where all do.</summary>
    private static Words? WhyUnfit((int Place, ColumnFit Fit)[] fits, string?[] cells, int columns)
    {
        if (cells.Skip(columns).Any(cell => !string.IsNullOrEmpty(cell)))
        {
            return Refusals.ImportCellsBeyond(cells.Length - columns, TextCuts.To(Containers.ContainerSecrets.InSaid(string.Join(", ", cells.Skip(columns))), 61));
        }
        foreach ((int place, ColumnFit fit) in fits)
        {
            if (place < cells.Length && !fit.Fits(cells[place]))
            {
                return fit.WhyNot(cells[place]);
            }
        }
        return null;
    }

    /// <summary>Writes the file's rows into the table as <paramref name="choice"/> maps them, telling
    /// <paramref name="progress"/> of every <see cref="Told"/> rows; how many it wrote and left out. A row refused throws
    /// <see cref="ImportRefused"/>, nothing written.</summary>
    public static async Task<ImportedRows> RunAsync(DatabaseSource source, ImportChoice choice, Action<long> progress, CancellationToken cancel)
    {
        DatabaseKind kind = source.Kind;
        string table = DatabaseClient.Full(source, choice.Table);
        int[] places = [.. Enumerable.Range(0, choice.Columns.Count).Where(i => choice.Columns[i].Into is not null)];
        ImportColumn[] mapped = [.. places.Select(i => choice.Columns[i])];
        (int Place, ColumnFit Fit)[] fits = [.. Fits(kind, choice.Columns)];
        long leftOut = 0;
        if (mapped.Length == 0)
        {
            throw new RefusedException(Refusals.NoColumnImported);
        }
        string make = $"CREATE TABLE {table} ({string.Join(", ", mapped.Select(c => $"{SqlText.QuotedName(kind, c.Into!)} {c.Type}"))})";
        if (!kind.Engine.HasTransactions)
        {
            throw new RefusedException(Refusals.NoImport(kind.Engine.Title));
        }
        await using DbConnection connection = await DatabaseClient.OpenAsync(source, cancel);
        using CancellationTokenRegistration interrupt = DatabaseClient.Interrupt(connection, cancel);
        // A CREATE TABLE that commits its transaction is made before it, and dropped where nothing is written.
        bool madeApart = choice.Made && kind.Engine.SchemaChangesCommit;
        if (madeApart)
        {
            await ExecuteAsync(make, null);
        }
        long row = 0;
        try
        {
            await using DbTransaction transaction = await connection.BeginTransactionAsync(cancel);
            if (choice.Made && !madeApart)
            {
                await ExecuteAsync(make, transaction);
            }
            string columns = string.Join(", ", mapped.Select(c => SqlText.QuotedName(kind, c.Into!)));
            (Type Type, string Name)[] types = await TypesAsync(columns, transaction);
            string inserting = $"INSERT INTO {table} ({columns}) VALUES ({string.Join(", ", mapped.Select((_, i) => DatabaseClient.Placed(connection, Named(i), i).Written))})";
            await using DbCommand insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandTimeout = 0;
            insert.CommandText = inserting;
            DbParameter[] parameters = [.. mapped.Select((_, i) =>
            {
                DbParameter parameter = insert.CreateParameter();
                parameter.ParameterName = DatabaseClient.Placed(connection, Named(i), i).Bound;
                insert.Parameters.Add(parameter);
                return parameter;
            })];
            // A server's rows go in batches, a savepoint before each to find a refused row again where its driver names none.
            bool batched = connection.CanCreateBatch && transaction.SupportsSavepoints;
            List<(long Row, Cell[] Values)> pending = [];
            await foreach (string?[] cells in RowsAsync(choice.File, [.. choice.Columns.Select(c => c.Name)], cancel))
            {
                row++;
                if (choice.Unfit != UnfitRow.Written && WhyUnfit(fits, cells, choice.Columns.Count) is { } why)
                {
                    if (choice.Unfit == UnfitRow.LeftOut)
                    {
                        leftOut++;
                        continue;
                    }
                    // A row the batch before it holds may be refused first.
                    await FlushAsync();
                    throw new ImportRefused(row, why);
                }
                Cell[] values = new Cell[mapped.Length];
                for (int i = 0; i < mapped.Length; i++)
                {
                    string? text = places[i] < cells.Length ? cells[places[i]] : null;
                    values[i] = Valued(mapped[i].DayFirst is { } dayFirst ? DatedText.YearBefore(text, dayFirst) ?? text : text, types[i]);
                }
                if (batched)
                {
                    pending.Add((row, values));
                    if (pending.Count == BatchRows)
                    {
                        await FlushAsync();
                    }
                }
                else
                {
                    await OneAsync(row, values);
                }
                if (row % Told == 0)
                {
                    progress(row);
                }
            }
            await FlushAsync();

            // The rows waiting written in one round trip; the one refused named by the batch's command its driver names, else
            // found by writing them again one at a time from the savepoint before them.
            async Task FlushAsync()
            {
                if (pending.Count == 0)
                {
                    return;
                }
                await transaction.SaveAsync(Savepoint, cancel);
                await using DbBatch batch = connection.CreateBatch();
                batch.Transaction = transaction;
                batch.Timeout = 0;
                foreach ((long _, Cell[] values) in pending)
                {
                    DbBatchCommand command = batch.CreateBatchCommand();
                    command.CommandText = inserting;
                    for (int i = 0; i < values.Length; i++)
                    {
                        DbParameter parameter = insert.CreateParameter();
                        parameter.ParameterName = DatabaseClient.Placed(connection, Named(i), i).Bound;
                        Give(parameter, values[i], types[i].Name);
                        command.Parameters.Add(parameter);
                    }
                    batch.BatchCommands.Add(command);
                }
                try
                {
                    await batch.ExecuteNonQueryAsync(cancel);
                }
                catch (DbException refused) when (!cancel.IsCancellationRequested)
                {
                    if (refused.BatchCommand is { } named && batch.BatchCommands.IndexOf(named) is >= 0 and int at)
                    {
                        throw new ImportRefused(pending[at].Row, RefusedException.Of(refused));
                    }
                    await transaction.RollbackAsync(Savepoint, cancel);
                    foreach ((long again, Cell[] values) in pending)
                    {
                        await OneAsync(again, values);
                    }
                    throw new ImportRefused(pending[0].Row, RefusedException.Of(refused));
                }
                await ReleaseAsync();
                pending.Clear();
            }

            async Task OneAsync(long at, Cell[] values)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    Give(parameters[i], values[i], types[i].Name);
                }
                try
                {
                    await insert.ExecuteNonQueryAsync(cancel);
                }
                catch (DbException refused) when (!cancel.IsCancellationRequested)
                {
                    throw new ImportRefused(at, RefusedException.Of(refused));
                }
            }

            // A savepoint let go of once its batch is written, as PostgreSQL slows past a few dozen held; SQL Server keeps them.
            async Task ReleaseAsync()
            {
                try
                {
                    await transaction.ReleaseAsync(Savepoint, cancel);
                }
                catch (NotSupportedException)
                {
                    IdeLog.Write(IdeLog.Ide, "Database import: the provider keeps its savepoints, which its transaction ends with.");
                }
            }
            await DatabaseClient.CommitAsync(source, connection, transaction);
            return new ImportedRows(row - leftOut, leftOut);
        }
        catch (Exception failed) when (madeApart && failed is DbException or ImportRefused or OperationCanceledException or FormatException or IOException
            or System.Text.Json.JsonException)
        {
            await using DbCommand drop = connection.CreateCommand();
            drop.CommandText = $"DROP TABLE {table}";
            await drop.ExecuteNonQueryAsync(CancellationToken.None);
            throw;
        }

        async Task ExecuteAsync(string sql, DbTransaction? transaction)
        {
            await using DbCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancel);
        }

        // Each column's .NET type and database type, as an empty read of them gives them.
        async Task<(Type Type, string Name)[]> TypesAsync(string columns, DbTransaction transaction)
        {
            await using DbCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"SELECT {columns} FROM {table} WHERE 1=0";
            await using DbDataReader reader = await command.ExecuteReaderAsync(cancel);
            string[] names = DatabaseClient.Types(reader);
            return [.. Enumerable.Range(0, reader.FieldCount).Select(i => (reader.GetFieldType(i), names[i]))];
        }

        // A cell's value, its text where its column's .NET type does not read it: PostgreSQL's a literal of its column's type.
        Cell Valued(string? text, (Type Type, string Name) type)
        {
            if (text is null)
            {
                return new Cell(DBNull.Value, false);
            }
            Type wanted = Wanted(type);
            return wanted != typeof(string) && ImportTypes.TryConvert(text, wanted, out object value) ? new Cell(value, false) : new Cell(text, kind.Engine.SpeaksPostgres);
        }

        // Bytes as bytes; the rest as its engine takes a value of the column.
        Type Wanted((Type Type, string Name) type) => ImportTypes.IsBinary(type.Type, type.Name) ? typeof(byte[]) : kind.Engine.ImportedAs(type.Type, type.Name);

        void Give(DbParameter parameter, Cell cell, string type)
        {
            if (parameter is NpgsqlParameter literal)
            {
                literal.ResetDbType();
                if (cell.Literal)
                {
                    literal.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
                }
            }
            parameter.Value = cell.Value;
            source.Sql.Fit(parameter, type, compared: false);
        }

        static string Named(int column) => $"p{column.ToString(CultureInfo.InvariantCulture)}";
    }
}
