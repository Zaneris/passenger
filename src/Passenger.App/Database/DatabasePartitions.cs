using System.Data.Common;
using System.Globalization;
using Npgsql;

namespace Passenger.App.Database;

/// <summary>Which of a database's tables are another's partitions, as its server's catalog says: PostgreSQL's, each with
/// its bound, and its partitioned tables, one with no partition yet too. No other database DB Deck reads makes a partition
/// a table of its own. Every list of tables follows it alike (DB Deck's tree, completion, an agent's, the diagram's): a
/// partition stands under its table, never among the tables, wherever the same read lists its table.</summary>
internal sealed class DatabasePartitions
{
    public static readonly DatabasePartitions None = new([], []);

    /// <summary>Each partition's table and bound, by the partition.</summary>
    private readonly Dictionary<(string Schema, string Name), (string Schema, string Name, string Bound)> parents;

    private readonly HashSet<(string Schema, string Name)> partitioned;

    private DatabasePartitions(Dictionary<(string, string), (string, string, string)> parents, HashSet<(string, string)> partitioned)
    {
        this.parents = parents;
        this.partitioned = partitioned;
    }

    /// <summary>Whether a connection's server keeps partitions as tables: PostgreSQL's since 10, whose catalog says so.</summary>
    public static bool Kept(DbConnection connection, DatabaseKind kind) => kind == DatabaseKind.Postgres && connection is NpgsqlConnection { PostgreSqlVersion.Major: >= 10 };

    /// <summary>Reads them on an open connection: a relation of kind p is partitioned, one whose parent is such a table is its
    /// partition.</summary>
    public static async Task<DatabasePartitions> ReadAsync(DbConnection connection, DatabaseKind kind, CancellationToken cancel)
    {
        if (!Kept(connection, kind))
        {
            return None;
        }
        DatabaseRows rows = await DatabaseClient.ReadAsync(connection, "SELECT n.nspname, c.relname, CAST(c.relkind AS text), pn.nspname, p.relname, "
            + "pg_get_expr(c.relpartbound, c.oid) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace LEFT JOIN pg_inherits i ON i.inhrelid=c.oid "
            + "LEFT JOIN pg_class p ON p.oid=i.inhparent AND p.relkind='p' LEFT JOIN pg_namespace pn ON pn.oid=p.relnamespace "
            + "WHERE c.relkind='p' OR p.oid IS NOT NULL", [], cancel, limit: 1_000_000);
        Dictionary<(string, string), (string, string, string)> parents = [];
        HashSet<(string, string)> partitioned = [];
        foreach (object?[] row in rows.Rows)
        {
            (string Schema, string Name) table = (Text(row[0]), Text(row[1]));
            if (Text(row[2]) == "p")
            {
                partitioned.Add(table);
            }
            if (row[4] is string parent)
            {
                parents[table] = (Text(row[3]), parent, Text(row[5]));
            }
        }
        return new DatabasePartitions(parents, partitioned);
    }

    /// <summary>Whether a table stands under its own table rather than among the tables, as <paramref name="lists"/> says the
    /// same read lists its table.</summary>
    public bool StandsUnder(string schema, string name, Func<string, string, bool> lists) =>
        parents.TryGetValue((schema, name), out (string Schema, string Name, string Bound) parent) && lists(parent.Schema, parent.Name);

    /// <summary><paramref name="objects"/> as a list shows them: each partition taken out of them and given under its table,
    /// its bound its detail, where they hold its table; each partitioned table holding its partitions, none at all too.</summary>
    public IReadOnlyList<DatabaseObject> Nested(IReadOnlyList<DatabaseObject> objects)
    {
        if (parents.Count == 0 && partitioned.Count == 0)
        {
            return objects;
        }
        HashSet<(string, string)> tables = [.. objects.Where(o => o.Kind == DatabaseObjectKind.Table).Select(o => (o.Schema, o.Name))];
        ILookup<(string, string), DatabaseObject> under = objects.Where(Under).ToLookup(o => Parent(o).Table);
        // Each partition has one table, so a table that stands among the tables is never reached again below itself.
        return [.. objects.Where(o => !Under(o)).Select(Holding)];

        bool Under(DatabaseObject table) => table.Kind == DatabaseObjectKind.Table && StandsUnder(table.Schema, table.Name, (schema, name) => tables.Contains((schema, name)));

        DatabaseObject Holding(DatabaseObject table) => table.Kind != DatabaseObjectKind.Table || !partitioned.Contains((table.Schema, table.Name)) ? table
            : table with { Partitions = [.. under[(table.Schema, table.Name)].Select(p => Holding(p) with { Detail = Parent(p).Bound })] };

        ((string, string) Table, string Bound) Parent(DatabaseObject partition)
        {
            (string schema, string name, string bound) = parents[(partition.Schema, partition.Name)];
            return ((schema, name), bound);
        }
    }

    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
}
