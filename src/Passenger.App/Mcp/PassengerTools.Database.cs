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

    [McpServerTool(Name = McpTools.DatabaseRead, Title = "DB Deck's databases", ReadOnly = true), Description(
        "DB Deck's connections, read-only. Alone: each connection with its kind, database and where it was found. " +
        "With connection (its name): its databases and each schema's tables, views and routines, and the folder's files DuckDB reads by the paths a query names; with table too ([schema.]name, a routine's or a file's), " +
        "its columns, keys, indexes and triggers, and a view's, routine's or trigger's definition; with sql, a query's rows (at most rows; MongoDB's in its shell's words, db.orders.find({…})), " +
        "any statement but a read refused. database_read reads another database of the connection's server.")]
    public Task<object> Database(string? connection = null, string? database = null, string? table = null, string? sql = null, int rows = 100,
        CancellationToken cancel = default) => OnUi<object>(cancel, async () =>
    {
        DatabaseController controller = window.Database;
        AgentCall.Say("Finding the folder's database connections");
        // Looked at every 50 ms: the folder's database files are those its walk lists.
        await Until(() => !Session.Index.IsWalking, IndexLimit, cancel);
        await window.DatabasesFoundAsync().WaitAsync(cancel);
        IReadOnlyList<DatabaseSource> sources = controller.Sources;
        if (connection is null)
        {
            TellMarksGone(controller, sources);
            return new DatabaseConnections([.. sources.Select(s => new DatabaseConnectionInfo(Masked(s.Named.English), s.Engine.Title.English, Masked(s.Database),
                s.Found ?? "made by hand", s.Mark == DatabaseMark.None ? null : s.Mark.ToString()))]);
        }
        DatabaseSource named = Readable(controller, sources, connection);
        // Read-only on the database's side too: DuckDB's in its read-only transaction, the person's console writing on beside it.
        DatabaseSource reading = (database is { Length: > 0 } other ? named.In(other) : named) with { Mark = DatabaseMark.ReadOnly };
        string? folder = Session.Folder;
        Func<string, string> mask = said => ContainerSecrets.InSaid(said, folder);
        AgentCall.Say($"Reading {named.Named.English}");
        controller.Hold(named);
        // Not held: the agent's answer, which its call waits for; nothing drawn changes.
        return sql is not null ? await BackgroundWork.Unheld(() => QueryAsync(reading, sql, Math.Clamp(rows, 1, MostRows), mask, folder, cancel), cancel)
            : table is not null ? await BackgroundWork.Unheld(() => DescribeAsync(reading, table, mask, cancel), cancel)
            : HeldHolds(await BackgroundWork.Unheld(() => HoldsAsync(reading, cancel), cancel));
    });

    /// <summary>The connection of a name as an agent may read it: refused where none or several have the name, where it waits
    /// for the folder's trust or for the person, and where it is a file the agent doesn't reach.</summary>
    private DatabaseSource Readable(DatabaseController controller, IReadOnlyList<DatabaseSource> sources, string connection)
    {
        DatabaseSource named = ConnectionNames.By(sources, connection) switch
        {
            [var only] => only,
            [] => throw new InvalidOperationException($"No connection {connection} in DB Deck: {McpTools.DatabaseRead} with no connection lists them, each by a name of its own"),
            var several => throw new InvalidOperationException($"Several connections of DB Deck are named {connection}: {string.Join("; ", several.Select(s => Masked(s.Named.English)))}. Give one of these names whole"),
        };
        TellMarksGone(controller, [named]);
        if (window.WhyNotOpened(named) is { } why)
        {
            throw new InvalidOperationException(why.English);
        }
        if (window.WhyNotAgentsConnection(named) is { } written)
        {
            throw new RefusedException(written);
        }
        // A database file as its engine opens it, a relative path from Passenger's own working folder.
        if (named.Engine.IsFile && named.Engine.FileOf(named.ConnectionString) is { Length: > 0 } and not ":memory:" and var file
            && Path.GetFullPath(file) is var full && !(FoundPaths.Askable(full, Session.Folder is { } open ? [open] : []) && Reaches(PathNames.Canonical(full), changes: false)))
        {
            throw new RefusedException(Refusals.OutOfReach(full, Session.Folder, changes: false));
        }
        return named;
    }

    /// <summary>Has the answer say which of these connections the folder's shared file no longer marks as the person last saw
    /// them, until they close the notice of it.</summary>
    private void TellMarksGone(DatabaseController controller, IEnumerable<DatabaseSource> sources)
    {
        string[] gone = [.. sources.Where(s => controller.MarkGone(s) != DatabaseMark.None).Select(s => $"{Masked(s.Named.English)} was marked {controller.MarkGone(s)}")];
        if (gone.Length > 0 && AgentCall.Current is { } told)
        {
            told.ToldToo = $"{string.Join("; ", gone)} until the folder's shared connections took it off: ask the person before anything is written there.";
        }
    }

    /// <summary>A connection's databases, and each schema of the one it opens with its tables (which of them are partitioned,
    /// a partition standing under its table as DB Deck's tree has it), views and routines, and the folder's files DuckDB
    /// reads, each by the full path a query names it by.</summary>
    private static async Task<DatabaseHolds> HoldsAsync(DatabaseSource source, CancellationToken cancel)
    {
        IReadOnlyList<string> databases = await Reading(() => DatabaseClient.DatabasesAsync(source, cancel), source);
        IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)> schemas = await Reading(() => DatabaseClient.ObjectsAsync(source, cancel), source);
        return new DatabaseHolds(source.Database, databases, [.. schemas.Select(s => new DatabaseSchemaInfo(s.Schema,
            [.. s.Objects.Where(o => o.Kind == DatabaseObjectKind.Table).Select(o => o.Name)],
            [.. s.Objects.Where(o => o.Kind == DatabaseObjectKind.View).Select(o => o.Name)],
            [.. s.Objects.Where(o => o.Kind == DatabaseObjectKind.Routine).Select(o => o.Detail.Length > 0 ? $"{o.Name} ({o.Detail})" : o.Name)],
            s.Objects.Where(o => o.Kind == DatabaseObjectKind.File).Select(o => DuckDbFiles.PathOf(source.Folder, o.Name)).ToArray() is { Length: > 0 } files ? files : null)
        {
            Partitioned = Some([.. s.Objects.Where(o => o.Partitions is not null).Select(o => o.Name)]),
        })]);
    }

    /// <summary>A list an answer leaves out where it holds nothing.</summary>
    private static IReadOnlyList<string>? Some(IReadOnlyList<string> list) => list.Count > 0 ? list : null;

    /// <summary>A connection's overview held within <see cref="AgentAnswers.MostCharacters"/>: whole where it fits; else the
    /// server's databases and the schemas share the room (<see cref="AgentAnswers.Shares"/>), the first databases and schemas
    /// whole and the next schemas named alone (<see cref="AgentAnswers.Grouped"/>), the first of those with as many of its
    /// tables, views, routines and files as the room left takes, its more saying what it left out and how to read it.</summary>
    private static DatabaseHolds HeldHolds(DatabaseHolds holds)
    {
        if (Size(holds) <= AgentAnswers.MostCharacters)
        {
            return holds;
        }
        IReadOnlyList<DatabaseSchemaInfo> schemas = holds.Schemas;
        int room = Room(holds with { Databases = [], Schemas = [] });
        int[] shares = AgentAnswers.Shares([Need(holds.Databases), Need(schemas)], room);
        int databases = AgentAnswers.Fitting(holds.Databases, Size, shares[0]);
        room -= Need(holds.Databases.Take(databases));
        (int whole, int named) = AgentAnswers.Grouped(schemas, Size, s => Size(Named(s)), room);
        List<DatabaseSchemaInfo> kept = [.. schemas.Take(whole)];
        string? partLeft = null;
        if (named > 0)
        {
            DatabaseSchemaInfo[] alone = [.. schemas.Skip(whole + 1).Take(named - 1).Select(Named)];
            (DatabaseSchemaInfo part, partLeft) = Part(schemas[whole], room - Need(kept) - Need(alone) - 1);
            kept.Add(part);
            kept.AddRange(alone);
        }
        string[] said =
        [
            .. new[]
            {
                partLeft,
                named > 1 ? string.Create(CultureInfo.InvariantCulture, $"{named - 1:N0} {Plural.Noun(named - 1, "schema")} named alone") : null,
                Left(holds.Databases.Count - databases, "database"),
                Left(schemas.Count - whole - named, "schema"),
            }.OfType<string>(),
        ];
        return said.Length == 0 ? holds : holds with
        {
            Databases = [.. holds.Databases.Take(databases)],
            Schemas = kept,
            More = $"{Plural.Listed(said)}: table ([schema.]name) describes one, and sql reads them from the database's own catalog",
        };

        // A schema named alone, its objects left to the catalog.
        static DatabaseSchemaInfo Named(DatabaseSchemaInfo schema) => new(schema.Schema, null, null, null, null);

        static int Need<T>(IEnumerable<T> list) => list.Sum(entry => Size(entry) + 1);

        static string? Left(int left, string noun) =>
            left == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{left:N0} more {Plural.Noun(left, noun)} left out");
    }

    /// <summary>A schema's tables, then its views, routines and files, as many as fit within <paramref name="room"/>
    /// characters, and the words of what it left out (null for nothing).</summary>
    private static (DatabaseSchemaInfo Part, string? Left) Part(DatabaseSchemaInfo schema, int room)
    {
        room -= Size(new DatabaseSchemaInfo(schema.Schema, [], [], [], []));
        List<string> said = [];
        IReadOnlyList<string> tables = Within(schema.Tables, "table");
        IReadOnlyList<string> views = Within(schema.Views, "view");
        IReadOnlyList<string> routines = Within(schema.Routines, "routine");
        IReadOnlyList<string>? files = schema.Files is null ? null : Within(schema.Files, "file");
        return (new DatabaseSchemaInfo(schema.Schema, tables, views, routines, files is { Count: 0 } ? null : files)
            {
                Partitioned = Some([.. (schema.Partitioned ?? []).Intersect(tables)]),
            },
            said.Count == 0 ? null : $"{Plural.Listed(said)}{(schema.Schema.Length > 0 ? $" of {schema.Schema}" : string.Empty)} left out");

        IReadOnlyList<string> Within(IReadOnlyList<string>? names, string noun)
        {
            IReadOnlyList<string> all = names ?? [];
            int count = AgentAnswers.Fitting(all, Size, room);
            room -= all.Take(count).Sum(name => Size(name) + 1);
            if (count < all.Count)
            {
                said.Add(string.Create(CultureInfo.InvariantCulture, $"{all.Count - count:N0} more {Plural.Noun(all.Count - count, noun)}"));
            }
            return count == all.Count ? all : [.. all.Take(count)];
        }
    }

    /// <summary>A table's or view's columns, keys, indexes and triggers, or a routine, found by its name with or without its
    /// schema, a partition too, a folder's file DuckDB reads by its path too; a view's, routine's and trigger's definition as
    /// Show DDL reads it, where its database speaks SQL; a partitioned table's partitions with their bounds, and a partition's table.</summary>
    private static async Task<object> DescribeAsync(DatabaseSource source, string table, Func<string, string> mask, CancellationToken cancel)
    {
        IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)> schemas = await Reading(() => DatabaseClient.ObjectsAsync(source, cancel), source);
        List<(DatabaseObject Object, DatabaseObject? Of)> listed = [];
        foreach (DatabaseObject named in schemas.SelectMany(s => s.Objects))
        {
            Add(named, null);
        }
        DatabaseObject[] objects = [.. listed.Select(l => l.Object)
            .Where(o => o.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.Routine or DatabaseObjectKind.File)];
        DatabaseObject found = objects.FirstOrDefault(o => o.Schema.Length > 0 && $"{o.Schema}.{o.Name}" == table) ?? objects.FirstOrDefault(o => o.Name == table)
            ?? objects.FirstOrDefault(o => o.Kind == DatabaseObjectKind.File && PathNames.Same(DuckDbFiles.PathOf(source.Folder, o.Name), table))
            ?? objects.FirstOrDefault(o => $"{o.Schema}.{o.Name}".Equals(table, StringComparison.OrdinalIgnoreCase) || o.Name.Equals(table, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{source.Database} has no table, view or routine {table}");
        string name = Named(found);
        bool defined = source.Engine.SpeaksSql;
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
            found.Kind == DatabaseObjectKind.View ? await Definition(new DatabaseObjectRef(DatabaseObjectKind.View, found.Schema, found.Name)) : null)
        {
            Partitions = found.Partitions?.Select(p => $"{Named(p)} · {p.Detail}").ToArray(),
            PartitionOf = listed.First(l => ReferenceEquals(l.Object, found)).Of is { } of ? Named(of) : null,
        };

        // An object, and each partition under it with its table.
        void Add(DatabaseObject named, DatabaseObject? of)
        {
            listed.Add((named, of));
            foreach (DatabaseObject partition in named.Partitions ?? [])
            {
                Add(partition, named);
            }
        }

        static string Named(DatabaseObject named) => named.Schema.Length > 0 ? $"{named.Schema}.{named.Name}" : named.Name;
    }

    /// <summary>A query's results, each statement's rows to <paramref name="most"/> within what an answer holds, a value in a
    /// column whose name says it holds a secret masked; a statement that is not a read (a setting or a batch's flow too)
    /// refused before any runs, and what reads held to it by its server too (<see cref="HeldReads"/>).</summary>
    private static async Task<object> QueryAsync(DatabaseSource source, string sql, int most, Func<string, string> mask, string? folder, CancellationToken cancel)
    {
        if (HeldReads.WhyNot(source.Kind) is { } why)
        {
            throw new InvalidOperationException(why);
        }
        List<string> runs = SqlText.Runs(sql, source.Kind);
        if (runs.Count == 0)
        {
            throw new InvalidOperationException("sql holds no statement");
        }
        foreach (string run in runs)
        {
            if (source.Engine.RunsShell)
            {
                // What the shell cannot read is said as it says it, not as a change of data.
                await Reading(() => Task.FromResult(DocumentShell.Parse(run)), source);
            }
            if (source.Engine.QueriesAsSql && !SqlText.ReadSurely(run, source.Kind, HeldReads.Usual(source.Kind)))
            {
                throw new InvalidOperationException($"\"{mask(AgentAnswers.Line(run.ReplaceLineEndings(" "), 1))}\" {HeldReads.WriteSurely}");
            }
            if (SqlText.EffectOf(run, source.Kind, HeldReads.Usual(source.Kind)) is var effect and > SqlEffect.Reads)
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
            await HeldReads.RunAsync(source, runs, most, results.Add, cancel);
            return true;
        }, source);
        int room = AgentAnswers.MostCharacters / Math.Max(1, results.Count);
        // The secrets known once the rows are in, as opening the connection may have told more, read once for all of them.
        mask = ContainerSecrets.Masking(folder);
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
public sealed record DatabaseHolds(string Database, IReadOnlyList<string> Databases, IReadOnlyList<DatabaseSchemaInfo> Schemas)
{
    /// <summary>What it left out to stay within an answer's length, and how to read it; null where it holds everything.</summary>
    public string? More { get; init; }
}

/// <summary>A schema's tables, views and routines by name, and the folder's files DuckDB reads by their full paths (null for
/// none); a schema named alone, its objects left out, has none of them.</summary>
public sealed record DatabaseSchemaInfo(string Schema, IReadOnlyList<string>? Tables, IReadOnlyList<string>? Views, IReadOnlyList<string>? Routines, IReadOnlyList<string>? Files)
{
    /// <summary>Those of its tables that are partitioned, whose partitions a table's own read lists; null for none.</summary>
    public IReadOnlyList<string>? Partitioned { get; init; }
}

/// <summary>A table, view or routine: its name, kind, columns, keys, indexes and triggers, and a view's or routine's definition.</summary>
public sealed record DatabaseTableInfo(string Name, string Kind, IReadOnlyList<DatabaseColumnInfo> Columns, IReadOnlyList<string> Keys, IReadOnlyList<string> Indexes,
    IReadOnlyList<DatabaseTriggerInfo> Triggers, string? Definition)
{
    /// <summary>A partitioned table's partitions, each by its full name and bound; null for a table that is not partitioned.</summary>
    public IReadOnlyList<string>? Partitions { get; init; }

    /// <summary>A partition's table by its full name; null for any other.</summary>
    public string? PartitionOf { get; init; }
}

/// <summary>A trigger: its name, when it fires, and its definition.</summary>
public sealed record DatabaseTriggerInfo(string Name, string When, string? Definition);

/// <summary>A column: its name and type, false where it takes no null, and whether it is in the primary key or generated.</summary>
public sealed record DatabaseColumnInfo(string Name, string Type, bool? Nullable, bool? Primary, bool? Generated);

/// <summary>A statement's results: the statement, its failure, and each result set's rows.</summary>
public sealed record DatabaseQueryResult(string Statement, string? Error, IReadOnlyList<DatabaseRowsInfo> Sets);

/// <summary>A result set: its columns, its rows as text (null for a null), and what it left out.</summary>
public sealed record DatabaseRowsInfo(IReadOnlyList<string> Columns, IReadOnlyList<string?[]> Rows, string? More);
