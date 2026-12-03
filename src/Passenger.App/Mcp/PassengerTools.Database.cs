using System.ComponentModel;
using System.Data.Common;
using System.Globalization;
using ModelContextProtocol.Server;
using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>DB Deck's connections for an agent, read-only by design: its connections, what one holds, a table's
/// columns and keys, and a query's rows, each read on a connection of its own held to reading (the database's read-only
/// session where it has one, in a transaction rolled back), a statement that is not a read refused before any runs, and a
/// database file outside the agent's reach (<see cref="AgentReach"/>) never opened.</summary>
public sealed partial class PassengerTools
{
    /// <summary>The most rows a query answers.</summary>
    private const int MostRows = 1000;

    [McpServerTool(Name = McpTools.Database, ReadOnly = true), Description(
        "DB Deck's connections, read-only. Alone: each connection with its kind, database and where it was found. " +
        "With connection (its name): its databases and each schema's tables, views and routines, and the folder's files DuckDB reads by the paths a query names; with table too ([schema.]name, a routine's or a file's), " +
        "its columns, keys, indexes and triggers, and a view's, routine's or trigger's definition; with sql, a query's rows (at most rows; MongoDB's in its shell's words, db.orders.find({…})), " +
        "any statement but a read refused. database reads another database of the connection's server.")]
    public Task<object> Database(string? connection = null, string? database = null, string? table = null, string? sql = null, int rows = 100,
        CancellationToken cancel = default) => OnUi<object>(cancel, async () =>
    {
        DatabaseController controller = window.Database;
        AgentCall.Say("Finding the folder's database connections");
        await window.DatabasesFoundAsync().WaitAsync(cancel);
        // Connections of one name are each listed, and found, by a name told apart from the others'.
        IReadOnlyList<DatabaseSource> sources = controller.Sources;
        string[] names = [.. DatabaseController.NamesApart(sources).Select(n => n.English)];
        if (connection is null)
        {
            return new DatabaseConnections([.. sources.Select((s, at) => new DatabaseConnectionInfo(Masked(names[at]), DatabaseKinds.Title(s.Kind).English, Masked(s.Database),
                s.Found ?? "made by hand", s.Mark == DatabaseMark.None ? null : s.Mark.ToString()))]);
        }
        int chosen = Array.IndexOf(names, connection) is >= 0 and int exact ? exact : Array.FindIndex(names, n => n.Equals(connection, StringComparison.OrdinalIgnoreCase));
        DatabaseSource named = chosen >= 0 ? sources[chosen]
            : sources.Where(s => s.Name == connection).ToArray() is [var only] ? only
            : throw new InvalidOperationException($"No connection {connection} in DB Deck: {McpTools.Database} with no connection lists them, each by a name of its own");
        if (window.WhyNotOpened(named) is { } why)
        {
            throw new InvalidOperationException(why.English);
        }
        if (window.WhyNotAgentsConnection(named) is { } written)
        {
            throw new RefusedException(written);
        }
        // A database file as its engine opens it, a relative path from Passenger's own working folder.
        if (DatabaseKinds.IsFile(named.Kind) && DatabaseKinds.FileOf(named.Kind, named.ConnectionString) is { Length: > 0 } and not ":memory:" and var file
            && Path.GetFullPath(file) is var full && !(FoundPaths.Askable(full, Session.Folder is { } open ? [open] : []) && Reaches(PathNames.Canonical(full), changes: false)))
        {
            throw new RefusedException(Refusals.OutOfReach(full, Session.Folder, changes: false));
        }
        // Read-only on the database's side too, but DuckDB's file, whose first open's mode holds for every connection (QueryAsync).
        DatabaseSource reading = (database is { Length: > 0 } other ? named.In(other) : named) with { Mark = named.Kind == DatabaseKind.DuckDb ? named.Mark : DatabaseMark.ReadOnly };
        string? folder = Session.Folder;
        Func<string, string> mask = said => ContainerSecrets.InSaid(said, folder);
        AgentCall.Say($"Reading {named.Name}");
        // Not held: the agent's answer, which its call waits for; nothing drawn changes.
        return sql is not null ? await BackgroundWork.Unheld(() => QueryAsync(reading, sql, Math.Clamp(rows, 1, MostRows), mask, cancel), cancel)
            : table is not null ? await BackgroundWork.Unheld(() => DescribeAsync(reading, table, mask, cancel), cancel)
            : await BackgroundWork.Unheld(() => HoldsAsync(reading, cancel), cancel);
    });

    /// <summary>A connection's databases, and each schema of the one it opens with its tables, views and routines, and the
    /// folder's files DuckDB reads, each by the full path a query names it by.</summary>
    private static async Task<object> HoldsAsync(DatabaseSource source, CancellationToken cancel)
    {
        IReadOnlyList<string> databases = await Reading(() => DatabaseClient.DatabasesAsync(source, cancel), source);
        IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)> schemas = await Reading(() => DatabaseClient.ObjectsAsync(source, cancel), source);
        return new DatabaseHolds(source.Database, databases, [.. schemas.Select(s => new DatabaseSchemaInfo(s.Schema,
            [.. s.Objects.Where(o => o.Kind == DatabaseObjectKind.Table).Select(o => o.Name)],
            [.. s.Objects.Where(o => o.Kind == DatabaseObjectKind.View).Select(o => o.Name)],
            [.. s.Objects.Where(o => o.Kind == DatabaseObjectKind.Routine).Select(o => o.Detail.Length > 0 ? $"{o.Name} ({o.Detail})" : o.Name)],
            s.Objects.Where(o => o.Kind == DatabaseObjectKind.File).Select(o => DuckDbFiles.PathOf(source.Folder, o.Name)).ToArray() is { Length: > 0 } files ? files : null))]);
    }

    /// <summary>A table's or view's columns, keys, indexes and triggers, or a routine, found by its name with or without its
    /// schema, a folder's file DuckDB reads by its path too; a view's, routine's and trigger's definition as Show DDL reads
    /// it, where its database speaks SQL.</summary>
    private static async Task<object> DescribeAsync(DatabaseSource source, string table, Func<string, string> mask, CancellationToken cancel)
    {
        IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)> schemas = await Reading(() => DatabaseClient.ObjectsAsync(source, cancel), source);
        DatabaseObject[] objects = [.. schemas.SelectMany(s => s.Objects).Where(o => o.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.Routine or DatabaseObjectKind.File)];
        DatabaseObject found = objects.FirstOrDefault(o => o.Schema.Length > 0 && $"{o.Schema}.{o.Name}" == table) ?? objects.FirstOrDefault(o => o.Name == table)
            ?? objects.FirstOrDefault(o => o.Kind == DatabaseObjectKind.File && PathNames.Same(DuckDbFiles.PathOf(source.Folder, o.Name), table))
            ?? objects.FirstOrDefault(o => $"{o.Schema}.{o.Name}".Equals(table, StringComparison.OrdinalIgnoreCase) || o.Name.Equals(table, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{source.Database} has no table, view or routine {table}");
        string name = found.Schema.Length > 0 ? $"{found.Schema}.{found.Name}" : found.Name;
        bool defined = DatabaseKinds.SpeaksSql(source.Kind);
        async Task<string?> Definition(DatabaseObjectRef of) => defined ? mask(await Reading(() => DatabaseDdl.ReadAsync(source, of, cancel), source)) : null;
        if (found.Kind == DatabaseObjectKind.Routine)
        {
            return new DatabaseTableInfo(name, found.Detail.Length > 0 ? found.Detail : "routine", [], [], [], [],
                await Definition(new DatabaseObjectRef(DatabaseObjectKind.Routine, found.Schema, found.Name, Detail: found.Detail)));
        }
        DatabaseSchema schema = await Reading(() => DatabaseClient.SchemaAsync(source, new DatabaseTable(found.Schema, found.Name), cancel), source);
        List<DatabaseTriggerInfo> triggers = [];
        foreach (DatabasePart trigger in schema.Triggers)
        {
            triggers.Add(new DatabaseTriggerInfo(trigger.Name, trigger.Said, await Definition(new DatabaseObjectRef(DatabaseObjectKind.Trigger, found.Schema, trigger.Name, found.Name))));
        }
        return new DatabaseTableInfo(name, found.Kind switch { DatabaseObjectKind.View => "view", DatabaseObjectKind.File => "file", _ => "table" },
            [.. schema.Columns.Select(c => new DatabaseColumnInfo(c.Name, c.Type, c.Nullable ? null : false, c.Primary ? true : null, c.Generated ? true : null))],
            schema.Keys, [.. schema.Indexes.Select(i => i.Said)], triggers,
            found.Kind == DatabaseObjectKind.View ? await Definition(new DatabaseObjectRef(DatabaseObjectKind.View, found.Schema, found.Name)) : null);
    }

    /// <summary>A query's results, each statement's rows to <paramref name="most"/> within what an answer holds, a value in a
    /// column whose name says it holds a secret masked; a statement that is not a read (a setting or a batch's flow too)
    /// refused before any runs. A DuckDB file is read in DuckDB's read-only transaction, never opened read-only, as its
    /// process holds one instance of a file for every connection, in the first open's mode: the person's console writes on.</summary>
    private static async Task<object> QueryAsync(DatabaseSource source, string sql, int most, Func<string, string> mask, CancellationToken cancel)
    {
        List<string> runs = SqlText.Runs(sql, source.Kind);
        if (runs.Count == 0)
        {
            throw new InvalidOperationException("sql holds no statement");
        }
        foreach (string run in runs)
        {
            if (SqlText.EffectOf(run, source.Kind) is var effect and > SqlEffect.Reads)
            {
                throw new RefusedException(Refusals.AgentsQueryWrites(mask(AgentAnswers.Line(run.ReplaceLineEndings(" "), 1)), effect switch
                {
                    SqlEffect.Session => "sets the session's own or runs a batch's flow",
                    SqlEffect.Transaction => "begins or ends a transaction",
                    SqlEffect.ChangesData => "changes data",
                    _ => "changes the schema",
                }));
            }
        }
        List<SqlResult> results = [];
        await Reading(async () =>
        {
            if (!DatabaseKinds.SpeaksSql(source.Kind))
            {
                await DatabaseClient.RunAsync(source, runs, most, results.Add, cancel);
                return true;
            }
            await using DbConnection held = await DatabaseClient.OpenAsync(source, cancel);
            if (!DatabaseKinds.HasTransactions(source.Kind))
            {
                // ClickHouse holds no transaction: its read-only session (readonly=2) refuses every change itself.
                await DatabaseClient.RunOnAsync(source, held, null, runs, most, results.Add, cancel);
                return true;
            }
            if (source.Kind == DatabaseKind.DuckDb)
            {
                // DuckDB's own read-only transaction refuses any change, whatever its file's instance allows; closing rolls it back.
                await using (DbCommand begin = held.CreateCommand())
                {
                    begin.CommandText = "BEGIN TRANSACTION READ ONLY";
                    await begin.ExecuteNonQueryAsync(cancel);
                }
                await DatabaseClient.RunOnAsync(source, held, null, runs, most, results.Add, cancel);
                return true;
            }
            await using DbTransaction transaction = await held.BeginTransactionAsync(cancel);
            await DatabaseClient.RunOnAsync(source, held, transaction, runs, most, results.Add, cancel);
            await transaction.RollbackAsync(cancel);
            return true;
        }, source);
        int room = AgentAnswers.MostCharacters / Math.Max(1, results.Count);
        return results.Select(r => new DatabaseQueryResult(mask(AgentAnswers.Line(r.Statement.ReplaceLineEndings(" "), 1)), r.Error is { } failed ? mask(failed.English) : null,
            [.. r.Sets.Select(set => Rows(set, room / Math.Max(1, r.Sets.Count), mask))])).ToArray();
    }

    /// <summary>A result set's rows as text within <paramref name="room"/> characters, dates and times in ISO 8601 whatever the
    /// person's own format, a secret column's values masked, and what it left out.</summary>
    private static DatabaseRowsInfo Rows(DatabaseRows set, int room, Func<string, string> mask)
    {
        bool[] secret = [.. set.Columns.Select(c => ContainerSecrets.Secret(c))];
        string?[][] shown = [.. set.Rows.Select(row => row.Select((value, i) => value is null or DBNull or AbsentField ? null : secret[i] ? ContainerSecrets.Masked : Cell(value)).ToArray())];
        (IReadOnlyList<string?[]> kept, string? more) = AgentAnswers.Within(shown, row => row.Sum(v => (v?.Length ?? 4) + 3), room, "row", "ask with fewer columns or a narrower query");
        return new DatabaseRowsInfo(set.Columns, kept, more ?? (set.More ? $"More rows than {set.Rows.Length.ToString(CultureInfo.InvariantCulture)} left unread: ask with rows or a narrower query" : null));

        string Cell(object value) => mask(value switch
        {
            byte[] bytes => $"0x{Convert.ToHexString(bytes, 0, Math.Min(bytes.Length, 64))}{(bytes.Length > 64 ? "…" : string.Empty)}",
            DateTime at => at.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset at => at.ToString("O", CultureInfo.InvariantCulture),
            DateOnly day => day.ToString("O", CultureInfo.InvariantCulture),
            TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
            // A vector cut short keeps its type first, which says how many values it holds.
            DatabaseVector { Json.Length: > AgentAnswers.ValueLength } cut => $"{cut.Type} {AgentAnswers.Cut(cut.Json, AgentAnswers.ValueLength - cut.Type.Length - 1)}",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) is { } text && text.Length > AgentAnswers.ValueLength ? AgentAnswers.Cut(text, AgentAnswers.ValueLength)
                : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        });
    }

    /// <summary>A read of a database, its driver's refusal (a bad statement, no such database, a server not there) the
    /// agent's to act on, its words masked.</summary>
    private static async Task<T> Reading<T>(Func<Task<T>> read, DatabaseSource source)
    {
        try
        {
            return await read();
        }
        catch (Exception error) when (error is DbException or System.Net.Sockets.SocketException or FormatException or ArgumentException or IOException or TimeoutException)
        {
            throw new InvalidOperationException(ContainerSecrets.InSaid(error.Message, known: [source.ConnectionString]), error);
        }
    }
}

/// <summary>DB Deck's connections as an agent reads them.</summary>
public sealed record DatabaseConnections(IReadOnlyList<DatabaseConnectionInfo> Connections);

/// <summary>A connection: its name, kind, the database it opens, where it was found (or made by hand), and its mark.</summary>
public sealed record DatabaseConnectionInfo(string Name, string Kind, string Database, string Found, string? Mark);

/// <summary>What a connection holds: the database it opened, the server's databases, and each schema's objects.</summary>
public sealed record DatabaseHolds(string Database, IReadOnlyList<string> Databases, IReadOnlyList<DatabaseSchemaInfo> Schemas);

/// <summary>A schema's tables, views and routines by name, and the folder's files DuckDB reads by their full paths (null for none).</summary>
public sealed record DatabaseSchemaInfo(string Schema, IReadOnlyList<string> Tables, IReadOnlyList<string> Views, IReadOnlyList<string> Routines, IReadOnlyList<string>? Files);

/// <summary>A table, view or routine: its name, kind, columns, keys, indexes and triggers, and a view's or routine's definition.</summary>
public sealed record DatabaseTableInfo(string Name, string Kind, IReadOnlyList<DatabaseColumnInfo> Columns, IReadOnlyList<string> Keys, IReadOnlyList<string> Indexes,
    IReadOnlyList<DatabaseTriggerInfo> Triggers, string? Definition);

/// <summary>A trigger: its name, when it fires, and its definition.</summary>
public sealed record DatabaseTriggerInfo(string Name, string When, string? Definition);

/// <summary>A column: its name and type, false where it takes no null, and whether it is in the primary key or generated.</summary>
public sealed record DatabaseColumnInfo(string Name, string Type, bool? Nullable, bool? Primary, bool? Generated);

/// <summary>A statement's results: the statement, its failure, and each result set's rows.</summary>
public sealed record DatabaseQueryResult(string Statement, string? Error, IReadOnlyList<DatabaseRowsInfo> Sets);

/// <summary>A result set: its columns, its rows as text (null for a null), and what it left out.</summary>
public sealed record DatabaseRowsInfo(IReadOnlyList<string> Columns, IReadOnlyList<string?[]> Rows, string? More);
