using Passenger.App;
using Passenger.App.Database;

namespace Passenger.Tests;

public sealed partial class DatabaseServersTests
{
    /// <summary>Each index of a table, dropped and made again from the script DB Deck shows of it, is the one it was, by what its server says of it; and a table with a generated
    /// column, virtual or stored, or with an index of a kind not written, is made again by its own.</summary>
    private static void MadeAgain(MainWindow window, DatabaseKind kind, string connection, bool maria, Action<string> opened)
    {
        (string Name, string Made)[] indexes = kind switch
        {
            DatabaseKind.SqlServer =>
            [
                ("filtered", "CREATE UNIQUE INDEX filtered ON indexed (a) WHERE a IS NOT NULL"), ("columnar", "CREATE NONCLUSTERED COLUMNSTORE INDEX columnar ON indexed (a, c) WHERE c > 5"),
                ("wide", "CREATE INDEX wide ON indexed (b DESC, a) INCLUDE (c) WITH (FILLFACTOR = 80, PAD_INDEX = ON, DATA_COMPRESSION = PAGE)"),
                ("once", "CREATE UNIQUE INDEX once ON indexed (c) WITH (IGNORE_DUP_KEY = ON)"), ("resting", "CREATE INDEX resting ON indexed (c, a); ALTER INDEX resting ON indexed DISABLE"),
            ],
            DatabaseKind.Postgres => [("partial", "CREATE UNIQUE INDEX partial ON indexed (lower(b) DESC) INCLUDE (a) WHERE a > 5")],
            _ =>
            [
                ("prefixed", "CREATE UNIQUE INDEX prefixed ON indexed (b(10), a)"), ("words", "CREATE FULLTEXT INDEX words ON indexed (c)"), ("places", "CREATE SPATIAL INDEX places ON indexed (g)"),
                ("falling", "CREATE INDEX falling ON indexed (a DESC, b) COMMENT 'it''s KEY `x`, here'"), .. maria ? [] : ((string, string)[])[("lowered", "CREATE INDEX lowered ON indexed ((lower(b)))")],
            ],
        };
        Execute(kind, connection, kind switch
        {
            DatabaseKind.SqlServer => "CREATE TABLE indexed (id int NOT NULL PRIMARY KEY, a int NULL, b varchar(20) NULL, c int NULL, d xml NULL)",
            DatabaseKind.Postgres => "CREATE TABLE indexed (id int PRIMARY KEY, a int, b text, total int GENERATED ALWAYS AS (a * 2) VIRTUAL, kept int GENERATED ALWAYS AS (a + 1) STORED, first int DEFAULT 7)",
            _ => "CREATE TABLE indexed (id int PRIMARY KEY, a int, b varchar(200), c text, g point NOT NULL)",
        });
        foreach ((string _, string made) in indexes)
        {
            Execute(kind, connection, made);
        }
        opened("indexed");
        Ui.Await(window.DatabaseExplorer.ToggleAsync(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "indexed")), "indexed to open");
        DatabaseTests.Open(window, "Indexes");
        string before = Described();
        foreach ((string name, string _) in indexes)
        {
            string script = Shown(DatabaseNodeKind.Index, name);
            Execute(kind, connection, kind == DatabaseKind.Postgres ? $"DROP INDEX {name}" : $"DROP INDEX {name} ON indexed");
            Assert.NotEqual(before, Described());
            Run(script);
            Assert.Equal((name, before), (name, Described()));
        }
        if (kind == DatabaseKind.SqlServer)
        {
            // One of a kind no script is written of is refused by itself, and a comment in its table's, all of it, whatever its name holds.
            Execute(kind, connection, "CREATE PRIMARY XML INDEX [in\nxml] ON indexed (d)");
            (string script, string whole) = (Shown(DatabaseNodeKind.Table, "indexed"), Described());
            Assert.Contains(script.Split('\n'), line => line == "-- " + Refusals.IndexNotWritten(index: "in xml", kind: "XML").English);
            Execute(kind, connection, "DROP TABLE indexed");
            Run(script);
            Execute(kind, connection, "CREATE PRIMARY XML INDEX [in\nxml] ON indexed (d)");
            Assert.Equal(whole, Described());
        }
        if (kind == DatabaseKind.Postgres)
        {
            string table = Shown(DatabaseNodeKind.Table, "indexed");
            Execute(kind, connection, "DROP TABLE indexed");
            Run(table);
            Assert.Equal(before, Described());
            Execute(kind, connection, "INSERT INTO indexed (id, a) VALUES (1, 5)");
            Assert.Equal("10 6 7", Said(kind, connection, "SELECT total || ' ' || kept || ' ' || first FROM indexed"));
        }

        void Run(string script)
        {
            foreach (string statement in script.Split(kind == DatabaseKind.SqlServer ? "\nGO" : ";\n").Where(part => part.Trim().Length > 0))
            {
                Execute(kind, connection, statement);
            }
        }

        // An index has a row for each of its columns.
        string Shown(DatabaseNodeKind node, string name)
        {
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.First(r => r.Kind == node && (r.Title == name || r.Title.StartsWith(name + " ", StringComparison.Ordinal))));
            Assert.True(window.Perform(AppActions.DatabaseShowDdl), $"Show DDL of {name} did not run: {window.Status}");
            Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith($"{name}.sql", StringComparison.Ordinal) == true && !window.Database.Busy, () => window.Database.Said.English);
            return window.EditorArea.Active!.Text.Snapshot.ToString();
        }

        // What the server itself says of the table's indexes and columns.
        string Described()
        {
            if (kind == DatabaseKind.MySql)
            {
                using System.Data.Common.DbConnection asks = Opened(kind, connection);
                using System.Data.Common.DbCommand shows = asks.CreateCommand();
                shows.CommandText = "SHOW CREATE TABLE indexed";
                using System.Data.Common.DbDataReader reader = shows.ExecuteReader();
                Assert.True(reader.Read());
                return string.Join('\n', reader.GetString(1).Split('\n').Select(line => line.TrimEnd(',')).Order(StringComparer.Ordinal));
            }
            return Said(kind, connection, kind == DatabaseKind.Postgres
                ? "SELECT (SELECT string_agg(indexdef, E'\\n' ORDER BY indexname) FROM pg_indexes WHERE tablename = 'indexed') || E'\\n' || (SELECT string_agg(attname || ' ' || attgenerated::text, ',' ORDER BY attname) "
                    + "FROM pg_attribute WHERE attrelid = 'indexed'::regclass AND attnum > 0 AND NOT attisdropped)"
                : "SELECT (SELECT i.name, i.type_desc, i.is_unique, i.filter_definition, i.is_padded, i.fill_factor, i.ignore_dup_key, i.is_disabled, c.name AS named, ic.is_descending_key, ic.is_included_column, ic.key_ordinal, "
                    + "(SELECT MIN(p.data_compression_desc) FROM sys.partitions p WHERE p.object_id = i.object_id AND p.index_id = i.index_id) AS packed FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id "
                    + "AND ic.index_id = i.index_id JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE i.object_id = OBJECT_ID('indexed') ORDER BY i.name, c.name FOR JSON PATH)")!;
        }
    }
}
