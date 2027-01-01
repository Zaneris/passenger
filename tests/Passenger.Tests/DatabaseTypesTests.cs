using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.App.Tables;
using Passenger.Core;

namespace Passenger.Tests;

public sealed partial class DatabaseServersTests
{
    /// <summary>A column's type, what its first row holds, and the text that goes in; <paramref name="InFile"/> where only a file's is taken, <paramref name="Shown"/>
    /// where the grid shows it as its server writes it, more than .NET's own type holds.</summary>
    private sealed record Typed(string Type, string First, string Text, bool InFile = false, bool Shown = false);

    private static Typed[] TypesOf(DatabaseKind kind) => kind switch
    {
        DatabaseKind.SqlServer =>
        [
            new("bit", "0", "true"), new("tinyint", "1", "255"), new("int", "1", "00501"), new("bigint", "1", "9223372036854775807"), new("decimal(5,2)", "1", "1.005"),
            new("money", "1", "922337203685477.5807"), new("real", "1", "1.1"), new("float", "1", "123456789.123456789"), new("date", "2026-01-01", "0001-01-01"),
            new("datetime", "2026-01-01", "2027-01-01 10:00:00.123"), new("datetime2(7)", "2026-01-01", "2027-01-01 10:00:00.1234567"), new("datetime2(7)", "2026-01-01", "0001-01-01"),
            new("datetime2(7)", "2026-01-01", "9999-12-31 23:59:59.9999999"), new("datetime2(3)", "2026-01-01", "2027-01-01 10:00:00.1235"), new("datetime2(0)", "2026-01-01", "2027-01-01 10:00:00 +02:00"),
            new("smalldatetime", "2026-01-01", "2027-01-01 10:00:29"), new("datetimeoffset(7)", "2026-01-01", "2027-01-01 10:00:00.1234567 +02:00"), new("time(7)", "10:00", "23:59:59.9999999"),
            new("char(5)", "a", "00501"), new("nvarchar(20)", "a", "žluť 😀"), new("nvarchar(max)", "a", "02134"), new("uniqueidentifier", "0f8fad5b-d9cb-469f-a165-70867728950e", "7c9e6679-7425-40de-944b-e07fc1f90ae7"),
            new("xml", "<a/>", "<b>1</b>"), new("varbinary(20)", "0x00", "0x0102FF", InFile: true), new("decimal(38,10)", "1", "1234567890123456789012345678.0123456789", Shown: true),
        ],
        DatabaseKind.Postgres =>
        [
            new("boolean", "false", "true"), new("integer", "1", "00501"), new("numeric", "1", "0.1"), new("double precision", "1", "1e308"), new("date", "2026-01-01", "0001-01-01"),
            new("timestamp", "2026-01-01", "2027-01-01 10:00:00.123456"), new("timestamp", "2026-01-01", "2027-01-01 10:00:00 +02:00"), new("timestamptz", "2026-01-01", "2027-01-01 10:00:00.123456+02"),
            new("time", "10:00", "23:59:59.999999"), new("interval", "1 day", "1 day 02:03:04.5"), new("char(5)", "a", "ab"), new("text", "a", "02134"), new("uuid", "0f8fad5b-d9cb-469f-a165-70867728950e", "7c9e6679-7425-40de-944b-e07fc1f90ae7"),
            new("jsonb", "{}", "{\"a\": 1.50}"), new("int[]", "{1}", "{1,2,NULL}"), new("numeric(40,12)", "1", "1234567890123456789012345678.012345678901", Shown: true),
            new("numeric", "1", "NaN", Shown: true), new("time", "10:00", "24:00", Shown: true), new("interval", "1 day", "3 mons 1 day", Shown: true), new("inet", "10.0.0.1", "10.0.0.1/8", Shown: true),
        ],
        _ =>
        [
            new("tinyint", "1", "-128"), new("int", "1", "00501"), new("bigint unsigned", "1", "18446744073709551615"), new("decimal(10,2)", "1", "1.005"),
            new("decimal(40,12)", "1", "1234567890123456789012345678.012345678901", Shown: true), new("double", "1", "0.1"), new("date", "2026-01-01", "1000-01-01"),
            new("datetime(6)", "2026-01-01", "2027-01-01 10:00:00.123456"), new("datetime", "2026-01-01", "2027-01-01 10:00:00.6"), new("time(6)", "10:00", "-10:00:00"), new("year", "2026", "2027"),
            new("char(5)", "a", "ab"), new("varchar(20)", "a", "00501"), new("text", "a", "a\\b žluť 😀"), new("json", "{}", "{\"a\": 1.50}"), new("enum('a','b')", "a", "b"),
        ],
    };

    /// <summary>A value of every type of a server's, by each way one goes in, a cell written, a row added and a file imported, is what the server itself makes of the same text
    /// as a literal; a row is found again by a key of a type whose values its driver would send otherwise; and its indexes are made again by their scripts.</summary>
    [AvaloniaTheory]
    [InlineData(DatabaseKind.SqlServer, SqlServerImage)]
    [InlineData(DatabaseKind.Postgres, PostgresImage)]
    [InlineData(DatabaseKind.MySql, MySqlImage)]
    [InlineData(DatabaseKind.MySql, MariaDbImage)]
    public void What_goes_into_a_column_is_what_its_server_makes_of_the_text(DatabaseKind kind, string image)
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(Docker.Said("image", "inspect", image) is null, $"The engine lacks {image}, which this test never pulls: pull it to run the test");
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbtypes{kind}{(image == MariaDbImage ? "maria" : string.Empty)}".ToLowerInvariant();
        (int port, string[] environment) = kind switch
        {
            DatabaseKind.Postgres => (5432, (string[])["POSTGRES_PASSWORD=" + Password, "POSTGRES_DB=shop"]),
            DatabaseKind.MySql when image == MySqlImage => (3306, ["MYSQL_ROOT_PASSWORD=" + Password, "MYSQL_DATABASE=shop"]),
            DatabaseKind.MySql => (3306, ["MARIADB_ROOT_PASSWORD=" + Password, "MARIADB_DATABASE=shop"]),
            _ => (1433, ["ACCEPT_EULA=Y", "MSSQL_SA_PASSWORD=" + Password]),
        };
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", $"127.0.0.1::{port}", .. environment.SelectMany(e => new[] { "-e", e }), image]);
            int published = Published(name, port);
            string connection = kind switch
            {
                DatabaseKind.Postgres => $"Host=127.0.0.1;Port={published};Database=shop;Username=postgres;Password={Password}",
                DatabaseKind.MySql => $"Server=127.0.0.1;Port={published};Database=shop;User ID=root;Password={Password}",
                _ => $"Server=127.0.0.1,{published};Initial Catalog=shop;User ID=sa;Password={Password};TrustServerCertificate=True",
            };
            Ui.WaitFor(() => Made(kind, connection), $"{image} to take connections", TimeSpan.FromMinutes(3));

            Typed[] types = TypesOf(kind);
            int[] typed = [.. Enumerable.Range(0, types.Length).Where(i => !types[i].InFile)];
            string Columns(IEnumerable<int> of) => string.Join(", ", of.Select(i => $"c{i} {types[i].Type} NULL"));
            string Literals(Func<Typed, string> text, IEnumerable<int> of) => string.Join(", ", of.Select(i => Literal(types[i], text(types[i]))));
            string Literal(Typed of, string text) => kind == DatabaseKind.SqlServer && of.Type.StartsWith("varbinary", StringComparison.Ordinal) ? text
                : (kind == DatabaseKind.SqlServer ? "N'" : "'") + (kind == DatabaseKind.MySql ? text.Replace("\\", "\\\\", StringComparison.Ordinal) : text) + "'";
            int[] every = [.. Enumerable.Range(0, types.Length)];
            Execute(kind, connection, $"CREATE TABLE told (id int PRIMARY KEY, {Columns(every)})");
            Execute(kind, connection, $"INSERT INTO told VALUES (1, {Literals(t => t.Text, every)})");
            Execute(kind, connection, $"CREATE TABLE filed (id int PRIMARY KEY, {Columns(every)})");
            Execute(kind, connection, $"CREATE TABLE typed (id int PRIMARY KEY, {Columns(typed)})");
            Execute(kind, connection, $"INSERT INTO typed VALUES (1, {Literals(t => t.First, typed)})");
            Execute(kind, connection, "INSERT INTO typed (id) VALUES (2)");

            string folder = TestFolders.Create("database-types");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"{{{connection}}}"}}""");
            MainWindow window = Ui.Keeping(folder, TestFolders.Create("database-types-state"));
            string schema = kind switch { DatabaseKind.SqlServer => "dbo", DatabaseKind.Postgres => "public", _ => "shop" };
            List<string> apart = [];
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
                DatabaseSource shop = window.Database.Sources.Single(s => s.Name == "Shop");
                string file = Path.Combine(folder, "values.csv");
                File.WriteAllText(file, $"id,{string.Join(',', every.Select(i => $"c{i}"))}\n10,{string.Join(',', types.Select(t => $"\"{t.Text.Replace("\"", "\"\"", StringComparison.Ordinal)}\""))}\n");
                Words? Import(string path, string table, bool made, IEnumerable<ImportColumn> columns) => Ui.Await(window.Database.ImportAsync(shop,
                    new ImportChoice(new ImportFile(path, false, ',', true), new DatabaseTable(schema, table), made, [.. columns])), $"the import into {table}", TimeSpan.FromMinutes(1));
                foreach ((string table, bool made) in ((string, bool)[])[("filed", false), ("made", true)])
                {
                    Assert.Null(Import(file, table, made, [new ImportColumn("id", "id", "int"), .. every.Select(i => new ImportColumn($"c{i}", $"c{i}", types[i].Type))])?.English);
                    Compare(table, 10, every);
                }

                // The empty cells of the second row written, and a row added, beside one whose values say what each column holds.
                DatabaseTableTab data = Opened("typed", 2);
                for (int column = 0; column < typed.Length; column++)
                {
                    Write(window, Grid(), (1, column + 1), types[typed[column]].Text);
                }
                Write(window, Grid(), (data.Shown!.RowCount - 1, 0), "11");
                for (int column = 0; column < typed.Length; column++)
                {
                    Write(window, Grid(), (data.Shown.RowCount - 2, column + 1), types[typed[column]].Text);
                }
                Submit(data);
                Compare("typed", 2, typed);
                Compare("typed", 11, typed);
                int written = Enumerable.Range(0, data.Rows!.RowCount).Single(r => data.Rows.Cell(r, 0) == "2");
                string[] copied = CopiedRow(written);
                for (int column = 0; column < typed.Length; column++)
                {
                    if (types[typed[column]].Shown)
                    {
                        string? told = Said(kind, connection, kind == DatabaseKind.SqlServer ? $"SELECT CONVERT(varchar(60), c{typed[column]}) FROM told" : $"SELECT CAST(c{typed[column]} AS {(kind == DatabaseKind.MySql ? "char" : "text")}) FROM told");
                        Assert.Equal((told, told), (data.Rows.Cell(written, column + 1), copied[column]));
                    }
                }
                Assert.True(apart.Count == 0, $"Otherwise than the server itself has it:\n{string.Join('\n', apart)}");

                (string Type, string Key)[] keys = kind switch
                {
                    DatabaseKind.SqlServer => [("datetime2(7)", "2027-01-01 10:00:00.1234567"), ("datetime2(7)", "0001-01-01"), ("datetime", "2027-01-01 10:00:00.123"), ("date", "1700-05-01"), ("char(5)", "ab"), ("decimal(38,10)", "1234567890123456789012345678.0123456789")],
                    DatabaseKind.Postgres => [("char(5)", "ab"), ("timestamp", "2027-01-01 10:00:00.123456"), ("numeric", "0.10"), ("numeric(40,12)", "1234567890123456789012345678.012345678901"),
                        ("money", "12.34"), ("inet", "10.0.0.1/8"), ("jsonb", "{\"a\": 1.50}"), ("int[]", "{1,2}"), ("date", "0001-01-01")],
                    _ => [("datetime(6)", "2027-01-01 10:00:00.123456"), ("char(5)", "ab"), ("decimal(40,12)", "1234567890123456789012345678.012345678901"), ("float", "1.1")],
                };
                foreach (((string type, string key), int at) in keys.Select((key, at) => (key, at)))
                {
                    Execute(kind, connection, $"CREATE TABLE keyed{at} (k {type} NOT NULL PRIMARY KEY, n int)");
                    Execute(kind, connection, $"INSERT INTO keyed{at} VALUES ('{key}', 1)");
                    DatabaseTableTab keyed = Opened($"keyed{at}", 1);
                    Write(window, Grid(), (0, 1), "5");
                    Submit(keyed);
                    Assert.Equal($"{type} {key}: 5", $"{type} {key}: {Said(kind, connection, $"SELECT MAX(n) FROM keyed{at}")}");
                    Grid().Choose((0, 0), (0, 0));
                    Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                    Submit(keyed);
                    Assert.Equal("0", Said(kind, connection, $"SELECT COUNT(*) FROM keyed{at}"));
                }

                if (kind == DatabaseKind.MySql)
                {
                    // A float is written with six digits, so this one's row can't be found by what is shown: said so, never that it was deleted.
                    Execute(kind, connection, "CREATE TABLE rounded (k float NOT NULL PRIMARY KEY, n int)");
                    Execute(kind, connection, "INSERT INTO rounded VALUES (16777217, 1)");
                    DatabaseTableTab rounded = Opened("rounded", 1);
                    Write(window, Grid(), (0, 1), "5");
                    Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                    Ui.WaitFor(() => !rounded.Reading, () => rounded.Said.English, TimeSpan.FromMinutes(1));
                    Assert.Contains(Refusals.RowNotToldApart(key: new RowKey([rounded.Rows!.Rows[0][0]]).ToString(), table: rounded.Table.ToString()).English, rounded.Said.English, StringComparison.Ordinal);
                    Assert.Equal("1", Said(kind, connection, "SELECT n FROM rounded"));
                    Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                }
                // Days first as the import was told, each where its server would read the first month first, if at all.
                string days = Path.Combine(folder, "days.csv");
                File.WriteAllText(days, "id,d\n1,03.04.2025\n2,25.04.2025\n");
                Execute(kind, connection, "CREATE TABLE days (id int PRIMARY KEY, d date NULL)");
                Assert.Null(Import(days, "days", false, [new ImportColumn("id", "id", "int"), new ImportColumn("d", "d", "date") { DayFirst = true }])?.English);
                Assert.Equal("2", Said(kind, connection, "SELECT COUNT(*) FROM days WHERE id = 1 AND d = '2025-04-03' OR id = 2 AND d = '2025-04-25'"));
                if (kind == DatabaseKind.MySql)
                {
                    // A time is whatever the server reads in the same text: 9 is nine seconds, 1130 eleven minutes and thirty.
                    string[] clocks = ["9", "1130", "12:30", "49:00:00", "-01:30:00"];
                    Execute(kind, connection, "CREATE TABLE clocks (id int PRIMARY KEY, t time NULL)");
                    Execute(kind, connection, $"INSERT INTO clocks VALUES (0, '01:00:00'), {string.Join(", ", clocks.Select((t, i) => $"({i + 1}, '{t}')"))}, {string.Join(", ", clocks.Select((_, i) => $"({i + 11}, NULL)"))}");
                    string timed = Path.Combine(folder, "clocks.csv");
                    File.WriteAllText(timed, "id,t\n" + string.Concat(clocks.Select((t, i) => $"{i + 21},{t}\n")));
                    Assert.Null(Import(timed, "clocks", false, [new ImportColumn("id", "id", "int"), new ImportColumn("t", "t", "time")])?.English);
                    DatabaseTableTab clock = Opened("clocks", 16);
                    for (int i = 0; i < clocks.Length; i++)
                    {
                        Write(window, Grid(), (i + 6, 1), clocks[i]);
                    }
                    Submit(clock);
                    Assert.Equal("10", Said(kind, connection, "SELECT COUNT(*) FROM clocks a JOIN clocks b ON b.id IN (a.id + 10, a.id + 20) AND b.t = a.t WHERE a.id BETWEEN 1 AND 5"));
                }
                if (kind == DatabaseKind.SqlServer)
                {
                    // A trigger that writes elsewhere, its rows counted with the statement's own, is no change made elsewhere.
                    Execute(kind, connection, "CREATE TABLE audited (id int PRIMARY KEY, n int); CREATE TABLE heard (id int, n int); INSERT INTO audited VALUES (1, 1), (2, 2)");
                    Execute(kind, connection, "CREATE TRIGGER audit ON audited AFTER UPDATE, DELETE AS INSERT INTO heard SELECT id, n FROM deleted UNION ALL SELECT id, -n FROM deleted");
                    DatabaseTableTab audited = Opened("audited", 2);
                    Write(window, Grid(), (0, 1), "5");
                    Submit(audited);
                    Grid().Choose((1, 0), (1, 0));
                    Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                    Submit(audited);
                    Assert.Equal(("1 5", "4"), (Said(kind, connection, "SELECT STRING_AGG(CONCAT(id, ' ', n), ', ') FROM audited"), Said(kind, connection, "SELECT COUNT(*) FROM heard")));
                }
                MadeAgain(window, kind, connection, image == MariaDbImage, table => _ = Opened(table, 0));
                if (kind == DatabaseKind.SqlServer)
                {
                    // What a column can't hold is the server's to refuse, its row named, and nothing is written.
                    string old = Path.Combine(folder, "old.csv");
                    File.WriteAllText(old, "id,d\n1,2027-01-01\n2,1700-05-01\n");
                    Execute(kind, connection, "CREATE TABLE dated (id int PRIMARY KEY, d datetime NULL)");
                    Words? refused = Import(old, "dated", false, [new ImportColumn("id", "id", "int"), new ImportColumn("d", "d", "datetime")]);
                    Assert.StartsWith(Refusals.RowRefused(2, "old.csv", Words.Verbatim(string.Empty)).English, refused?.English, StringComparison.Ordinal);
                    Assert.Equal("0", Said(kind, connection, "SELECT COUNT(*) FROM dated"));
                }
            }
            finally
            {
                window.Close();
            }

            CellGrid Grid() => window.GetVisualDescendants().OfType<CellGrid>().Single(g => g.Name == "DatabaseTabResults" && g.IsEffectivelyVisible);

            // A row's typed cells as Copy as CSV, and so an export, writes them, none of those looked at holding a comma.
            string[] CopiedRow(int row) => [.. Enumerable.Range(1, Grid().Table!.ColumnCount - 1).Select(column =>
            {
                Grid().Choose((row, column), (row, column));
                return Grid().CopiedAs(AppActions.CopyAsCsv)!.Split(Environment.NewLine)[1];
            })];

            DatabaseTableTab Opened(string table, int rows)
            {
                DatabaseSource shop = window.Database.Sources.Single(s => s.Name == "Shop");
                Ui.Await(window.DatabaseExplorer.ReadAgainAsync(shop, shop.Database), "the connection read again with its new tables");
                // Down to its tables, through the levels its kind of server has.
                foreach ((DatabaseNodeKind level, string title) in ((DatabaseNodeKind, string)[])[(DatabaseNodeKind.Connection, "Shop"), (DatabaseNodeKind.Database, "shop"),
                    (DatabaseNodeKind.Schema, schema), (DatabaseNodeKind.Group, "Tables")])
                {
                    if (window.DatabaseExplorer.Rows.FirstOrDefault(r => r.Kind == level && r.Title == title) is { IsExpanded: false } closed)
                    {
                        Ui.Await(window.DatabaseExplorer.ToggleAsync(closed), $"{title} to open");
                    }
                }
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == table));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Table Data of {table} did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: var read } tab && tab.Table.Name == table && read == rows,
                    () => $"{table}'s rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})", TimeSpan.FromMinutes(1));
                return window.EditorArea.Active!.DatabaseTable!;
            }

            void Submit(DatabaseTableTab data)
            {
                Assert.True(window.Perform(AppActions.DatabaseSubmit), $"Submit did not run: {window.Status}");
                Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English, TimeSpan.FromMinutes(1));
            }

            void Compare(string table, int id, int[] of)
            {
                foreach (int i in of)
                {
                    string text = kind switch
                    {
                        DatabaseKind.SqlServer when types[i].Type == "xml" => $"CONVERT(nvarchar(max), c{i})",
                        DatabaseKind.SqlServer => $"CONVERT(varchar(max), CAST(c{i} AS varbinary(max)), 1)",
                        DatabaseKind.Postgres => $"CAST(c{i} AS text)",
                        _ => $"CAST(c{i} AS char)",
                    };
                    (string? had, string? told) = (Said(kind, connection, $"SELECT {text} FROM {table} WHERE id = {id}"), Said(kind, connection, $"SELECT {text} FROM told WHERE id = 1"));
                    if (had != told)
                    {
                        apart.Add($"{types[i].Type} '{types[i].Text}' in {table} {id}: {had}, where the server has {told}");
                    }
                }
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }
}
