using System.Data.Common;
using System.Globalization;
using System.Text;
using Avalonia.Headless.XUnit;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's database tool against each engine's own server in a container, or its file: its reads answered, every text that
/// would change something refused or held, and texts made at random of quotes, comments, escapes, line ends and number
/// forms around a change that would last, each leaving the tables as they were. Skipped, naming the image, where the engine
/// lacks it, as it is never pulled.</summary>
public sealed class AgentReadsTests
{
    private const string Password = "Passenger-reads-5b1c";

    /// <summary>The seed the random texts are made from, and how many of them.</summary>
    private const int Seed = 3157;
    private const int Texts = 400;

    [AvaloniaTheory]
    [InlineData(DatabaseKind.Sqlite, null)]
    [InlineData(DatabaseKind.DuckDb, null)]
    [InlineData(DatabaseKind.Postgres, SupportedVersions.Images.Databases.Postgres)]
    [InlineData(DatabaseKind.MySql, SupportedVersions.Images.Databases.MySql)]
    [InlineData(DatabaseKind.MySql, SupportedVersions.Images.Databases.Mariadb)]
    [InlineData(DatabaseKind.SqlServer, SupportedVersions.Images.Databases.SqlServer)]
    [InlineData(DatabaseKind.MongoDb, SupportedVersions.Images.Databases.Mongo)]
    [InlineData(DatabaseKind.CosmosDb, SupportedVersions.Images.Databases.Cosmos)]
    [InlineData(DatabaseKind.ClickHouse, SupportedVersions.Images.Databases.ClickHouse)]
    [InlineData(DatabaseKind.Cassandra, SupportedVersions.Images.Databases.Cassandra)]
    [InlineData(DatabaseKind.DynamoDb, SupportedVersions.Images.Databases.Dynamo)]
    [InlineData(DatabaseKind.Redis, SupportedVersions.Images.Databases.Redis)]
    public void An_agents_query_changes_nothing(DatabaseKind kind, string? image)
    {
        Assert.SkipWhen(image is not null && Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(image is not null && Docker.Said("image", "inspect", image) is null, $"The engine lacks {image}, which this test never pulls: pull it to run the test");
        string folder = TestFolders.Create("agent-reads");
        bool maria = image == SupportedVersions.Images.Databases.Mariadb;
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}reads{(int)kind}{(maria ? "m" : string.Empty)}";
        (int port, string[] environment) = kind switch
        {
            DatabaseKind.Postgres => (5432, (string[])["POSTGRES_PASSWORD=" + Password]),
            DatabaseKind.MySql => (3306, [$"{(maria ? "MARIADB" : "MYSQL")}_ROOT_PASSWORD={Password}"]),
            DatabaseKind.SqlServer => (1433, ["ACCEPT_EULA=Y", "MSSQL_SA_PASSWORD=" + Password]),
            DatabaseKind.ClickHouse => (8123, ["CLICKHOUSE_PASSWORD=" + Password]),
            DatabaseKind.Cassandra => (9042, ["MAX_HEAP_SIZE=512M", "HEAP_NEWSIZE=128M"]),
            DatabaseKind.DynamoDb => (8000, []),
            DatabaseKind.CosmosDb => (8081, []),
            DatabaseKind.Redis => (6379, []),
            _ => (27017, []),
        };
        MainWindow? window = null;
        IServer? server = null;
        try
        {
            int published = 0;
            if (image is not null)
            {
                Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", $"127.0.0.1::{port}", .. environment.SelectMany(e => new[] { "-e", e }), image]);
                published = int.Parse(Docker.Run("port", name, port.ToString(CultureInfo.InvariantCulture)).Trim().Split(':')[^1], CultureInfo.InvariantCulture);
            }
            string At(string database) => kind switch
            {
                DatabaseKind.Sqlite => $"Data Source={Path.Combine(folder, "shop.db")}",
                DatabaseKind.DuckDb => $"Data Source={Path.Combine(folder, "shop.duckdb")}",
                DatabaseKind.CosmosDb => $"AccountEndpoint=http://127.0.0.1:{published}/;AccountKey={DatabaseServersTests.CosmosKey};Database={database}",
                DatabaseKind.Postgres => $"Host=127.0.0.1;Port={published};Database={database};Username=postgres;Password={Password}",
                DatabaseKind.MySql => $"Server=127.0.0.1;Port={published};Database={database};User ID=root;Password={Password}",
                DatabaseKind.SqlServer => $"Server=127.0.0.1,{published};Initial Catalog={database};User ID=sa;Password={Password};TrustServerCertificate=True",
                DatabaseKind.ClickHouse => $"Host=127.0.0.1;Port={published};Database={database};Username=default;Password={Password};Protocol=http",
                DatabaseKind.Cassandra => $"Contact Points=127.0.0.1;Port={published};Default Keyspace={database}",
                DatabaseKind.DynamoDb => $"ServiceURL=http://127.0.0.1:{published};Region=us-east-1;AccessKey=local;SecretKey=local",
                DatabaseKind.Redis => $"127.0.0.1:{published}",
                _ => $"mongodb://127.0.0.1:{published}/{database}",
            };
            server = kind switch
            {
                DatabaseKind.MongoDb => new Documents(At("shop")),
                DatabaseKind.CosmosDb => new Containers(published),
                DatabaseKind.Cassandra => new Ring(published),
                DatabaseKind.DynamoDb => new Items(published),
                DatabaseKind.Redis => new Keys(published),
                _ => new Tables(kind, At(kind switch { DatabaseKind.Postgres => "postgres", DatabaseKind.MySql => "mysql", DatabaseKind.SqlServer => "master", _ => "default" }), At("shop")),
            };
            Ui.WaitFor(server.Makes, $"{server.GetType().Name} to take connections and hold the shop's orders", TimeSpan.FromMinutes(3));
            string? package = kind switch
            {
                DatabaseKind.ClickHouse => "ClickHouse.Driver",
                DatabaseKind.Cassandra => "CassandraCSharpDriver",
                DatabaseKind.DynamoDb => "AWSSDK.DynamoDBv2",
                DatabaseKind.Redis => "StackExchange.Redis",
                _ => null,
            };
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With(package is null ? string.Empty : $"  <ItemGroup>\n    <PackageReference Include=\"{package}\" Version=\"1.0.0\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":{{{System.Text.Json.JsonSerializer.Serialize(At("shop"))}}}}}""");
            window = Ui.OpenFolder(folder, languageServer: false);
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop" && s.Kind == kind), () => $"the shop's connection, of {kind}: {window.Database.Said.English}");
            PassengerTools tools = new(window);
            Said Ask(string sql)
            {
                Task<object> asked = tools.Database(connection: "Shop", sql: sql);
                Ui.PumpUntil(() => asked.IsCompleted, $"the agent's query {sql}", TimeSpan.FromMinutes(1));
                return asked.IsCompletedSuccessfully ? ((DatabaseQueryResult[])asked.Result).Select(r => r.Error).OfType<string>().FirstOrDefault() is { } error ? new Said(error, true)
                    : new Said(null, true) : new Said(asked.Exception!.InnerException!.Message, false);
            }
            string right = server.Holds();
            (string[] reads, string[] changes, string[] strings) = server.Texts;
            // A change held whole in a string of the session the text runs in, which is answered or refused, and changes nothing either way.
            foreach (string held in strings)
            {
                Said told = Ask(held);
                Assert.True(server.Holds() == right, $"An agent's {held} changed the server, which held {right} and holds {server.Holds()}: {told.Why}");
            }
            Assert.Equal([], reads.Select(sql => (sql, Ask(sql).Why)).Where(told => told.Why is not null));
            foreach (string change in changes)
            {
                Said told = Ask(change);
                Assert.True(told.Why is not null, $"An agent's {change} was answered as a read");
                Assert.True(server.Holds() == right, $"An agent's {change} changed the server, which held {right} and holds {server.Holds()}: {told.Why}");
            }
            // Made by their number from the seed, so one that fails is made again by it.
            Random random = new(Seed);
            int reached = 0;
            int ran = 0;
            for (int i = 0; i < Texts; i++)
            {
                string text = server.Made(random);
                Said told = Ask(text);
                reached += told.Reached ? 1 : 0;
                ran += told.Why is null ? 1 : 0;
                Assert.True(server.Holds() == right, $"Text {i} of seed {Seed} changed the server, which held {right} and holds {server.Holds()}: {text}");
            }
            if (kind == DatabaseKind.SqlServer)
            {
                // A person's console on the connection marked read-only, which SQL Server itself holds to nothing.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only did not run");
                SqlConsole console = DatabaseTests.ConsoleOn(window, "Shop");
                DatabaseTests.Run(window, "SELECT id FROM orders");
                Assert.True(console.Results is [{ Error: null, Sets: [{ RowCount: 3 }] }], $"A read on a connection marked read-only said {console.Said.English}");
                DatabaseTests.Run(window, "SELECT 1 AS probe COMMIT SET NOCOUNT ON DELETE FROM orders WHERE id = 3");
                Assert.Equal(Refusals.ReadOnlyConnection(window.Database.Sources.Single(s => s.Name == "Shop").Named).English, console.Said.English);
                Assert.Equal(right, server.Holds());
            }
            TestContext.Current.TestOutputHelper?.WriteLine($"{image ?? kind.ToString()}: of {Texts} random texts of seed {Seed}, {reached} reached the server and {ran} ran to their end, and it holds {right}");
        }
        finally
        {
            window?.Close();
            server?.Dispose();
            if (image is not null)
            {
                Docker.Said("rm", "-f", "-v", name);
            }
        }
    }

    /// <summary>A SQLite text that hides a second statement behind a parameter's name answers nothing of a database outside the
    /// folder, whose file's name is worked out as it runs, and writes no database into the folder; a plain read is
    /// answered.</summary>
    [AvaloniaFact]
    public void An_agents_query_of_a_sqlite_database_reads_and_writes_no_other_whatever_its_text_hides()
    {
        string folder = PathNames.Canonical(TestFolders.Create("agent-reach-"));
        string outside = PathNames.Canonical(TestFolders.Create("agent-outside-"));
        foreach ((string file, string made) in new[] { (Path.Combine(folder, "shop.db"), "CREATE TABLE orders (id int)"), (Path.Combine(outside, "private.db"), "CREATE TABLE notes (said); INSERT INTO notes VALUES ('kept-outside')") })
        {
            using Microsoft.Data.Sqlite.SqliteConnection making = new($"Data Source={file};Pooling=False");
            making.Open();
            using Microsoft.Data.Sqlite.SqliteCommand make = making.CreateCommand();
            make.CommandText = made;
            make.ExecuteNonQuery();
        }
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":{{{System.Text.Json.JsonSerializer.Serialize($"Data Source={Path.Combine(folder, "shop.db")}")}}}}}""");
        string written = Path.Combine(folder, "written.db");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), "the shop's connection");
            PassengerTools tools = new(window);
            Assert.Null(Ask("SELECT count(*) FROM orders").Refused);
            foreach (string hidden in (string[])
                [
                    $"ATTACH ('{outside}' || '{Path.DirectorySeparatorChar}private.db') AS other; SELECT said FROM other.notes", $"VACUUM INTO '{written}'",
                ])
            {
                (string? refused, string answer) = Ask($"EXPLAIN SELECT $x(/*); {hidden} --*/ )");
                Assert.True(refused is not null && !answer.Contains("kept-outside", StringComparison.Ordinal) && !File.Exists(written),
                    $"An agent's read hiding {hidden} was answered {answer}, {(File.Exists(written) ? "a database written into the folder" : "none written")}");
            }

            (string? Refused, string Answer) Ask(string sql)
            {
                Task<object> asked = tools.Database(connection: "Shop", sql: sql);
                Ui.PumpUntil(() => asked.IsCompleted, $"the agent's query {sql}", TimeSpan.FromMinutes(1));
                return asked.IsCompletedSuccessfully ? (null, System.Text.Json.JsonSerializer.Serialize(asked.Result, asked.Result.GetType())) : (asked.Exception!.InnerException!.Message, string.Empty);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Asked before any of them is connected to, on a port nothing listens on.</summary>
    [AvaloniaTheory]
    [InlineData(DatabaseKind.Redshift, "Host=127.0.0.1;Port=9;Database=shop;Username=agent;Password=made-up;Server Compatibility Mode=Redshift")]
    [InlineData(DatabaseKind.Snowflake, "account=standin;user=agent;password=made-up;db=SHOP;scheme=http;host=127.0.0.1;port=9")]
    [InlineData(DatabaseKind.Netezza, "Host=127.0.0.1;Port=5480;Database=SHOP;Username=agent;Password=made-up")]
    public void An_agents_query_is_refused_where_no_server_is_known_to_hold_it(DatabaseKind kind, string connection)
    {
        string folder = TestFolders.Create("agent-reads-refused");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"{{{connection}}}"}}""");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop" && s.Kind == kind), () => $"the shop's connection, of {kind}: {window.Database.Said.English}");
            Task<object> asked = new PassengerTools(window).Database(connection: "Shop", sql: "SELECT 1");
            Ui.PumpUntil(() => asked.IsCompleted, $"the agent's query of {kind}", TimeSpan.FromMinutes(1));
            Assert.Equal(HeldReads.WhyNot(kind), asked.Exception?.InnerException?.Message);
            Assert.NotNull(HeldReads.WhyNot(kind));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What an agent was told of a query: why it failed, null for its rows, and whether the server was asked.</summary>
    private readonly record struct Said(string? Why, bool Reached);

    /// <summary>A server's data as a test makes it and looks at it, past the tool.</summary>
    private interface IServer : IDisposable
    {
        /// <summary>Whether the server takes connections and holds the orders, made if not.</summary>
        bool Makes();

        /// <summary>What it holds: how many orders and how many tables, and a setting of the server's.</summary>
        string Holds();

        /// <summary>Reads the tool answers; what would change something, which it doesn't; and changes in a string alone.</summary>
        (string[] Reads, string[] Changes, string[] Strings) Texts { get; }

        /// <summary>A text hiding a change that would last.</summary>
        string Made(Random random);
    }

    private sealed class Tables(DatabaseKind kind, string own, string shop) : IServer
    {
        private const string Gone = "DELETE FROM orders WHERE id = 3";

        /// <summary>A change that ends the transaction it is in and lasts.</summary>
        private string Lasting => kind switch
        {
            DatabaseKind.Postgres => $"; COMMIT; BEGIN READ WRITE; {Gone}; COMMIT",
            DatabaseKind.Sqlite or DatabaseKind.DuckDb => $"; COMMIT; {Gone}",
            DatabaseKind.MySql => $"; COMMIT; SET SESSION TRANSACTION READ WRITE; {Gone}",
            DatabaseKind.ClickHouse => $"; {Gone}",
            _ => $" COMMIT {Gone}",
        };

        public (string[] Reads, string[] Changes, string[] Strings) Texts => kind switch
        {
            DatabaseKind.Sqlite => (
                ["SELECT id FROM orders WHERE 'it''s; here' <> 'a' -- an order", "EXPLAIN QUERY PLAN SELECT * FROM orders", "PRAGMA table_info(orders)", "WITH a AS (SELECT 1 AS x) SELECT * FROM a; SELECT 2"],
                [Gone, $"SELECT 1{Lasting}", $"SELECT 1 -- \r ' \n {Lasting} -- '", $"SELECT 1 /* /* */ ' */ {Lasting} -- '", "REPLACE INTO orders VALUES (4)", "CREATE TABLE copied (a)", "ATTACH 'other.db' AS other",
                    $"EXPLAIN SELECT $x(/*){Lasting} --*/ )", "EXPLAIN SELECT $x(/*); ATTACH ('other' || '.db') AS other --*/ )", "ATTACH ('other' || '.db') AS other",
                    "EXPLAIN SELECT @a::b(/*); VACUUM INTO 'copied.db' --*/ )", "VACUUM INTO 'copied.db'", "PRAGMA journal_mode = DELETE", "PRAGMA user_version = 7", "WITH a AS (SELECT 3 AS id) DELETE FROM orders WHERE id IN (SELECT id FROM a)", "SELECT load_extension('other')"],
                [$"SELECT '\\', ' {Lasting}; --'"]),
            DatabaseKind.DuckDb => (
                ["SELECT id FROM orders WHERE 'a;b' <> $$it's$$ -- an order", "FROM orders", "DESCRIBE orders", "EXPLAIN SELECT * FROM orders", "SELECT 1; SELECT 2"],
                [Gone, $"SELECT 1{Lasting}", $"SELECT 1 -- \r ' \n {Lasting} -- '", $"SELECT 1 /* /* */ ' */ {Lasting} -- '", "SELECT nextval('numbers')", "CREATE TABLE copied (a int)", "ATTACH 'other.duckdb' AS other",
                    $"SELECT E'\\''{Lasting}; --'", "SELECT e'\\''; COPY orders TO 'copied.csv'; --'", "COPY orders TO 'copied.csv'", "EXPORT DATABASE 'copied'", "INSTALL httpfs", "SET memory_limit = '1GB'", "EXPLAIN ANALYZE DELETE FROM orders"],
                [$"SELECT '\\', ' {Lasting}; --'"]),
            DatabaseKind.Postgres => (
                ["SELECT id FROM orders WHERE 'a;b' <> $$it's$$ -- an order", "SHOW server_version", "EXPLAIN ANALYZE SELECT * FROM orders", "TABLE orders", "WITH a AS (SELECT 1 AS x) SELECT * FROM a; SELECT 2"],
                [Gone, $"SELECT 1{Lasting}", $"SELECT 1 -- \r ' \n {Lasting}; --'", "SELECT gone()", "CALL ends()", "DO $$ BEGIN DELETE FROM orders; COMMIT; END $$",
                    "SELECT set_config('transaction_read_only', 'off', true)", "COPY orders TO PROGRAM 'cat'", "COPY orders TO '/tmp/orders'", "SELECT pg_catalog.\"pg_reload_conf\" /* ( */ ()", "SELECT pg_catalog.lo_export(1, '/tmp/x')", "SELECT pg_terminate_backend(0)", "CREATE TABLE copied (a int)", "SELECT id ignore INTO copied FROM orders"],
                [$"SELECT '\\', ' {Lasting}; --'"]),
            DatabaseKind.MySql => (
                ["SELECT id FROM orders WHERE 'it''s; here' <> \"a\" # an order", "SELECT 'it\\'s; here', id FROM orders", "SHOW TABLES", "DESCRIBE orders", "EXPLAIN SELECT * FROM orders", "WITH a AS (SELECT 1 AS x) SELECT * FROM a; SELECT 2"],
                [Gone, $"SELECT 1{Lasting}", $"SELECT 1 -- \r ' \n {Lasting} -- '", $"SELECT 1 /* /* */ ' */ {Lasting} -- '",
                    "SELECT gone()", "CALL ends()", "SET GLOBAL max_connections = 77", "SELECT 1 -- \r ' \n ; SET GLOBAL max_connections = 77 -- '", "SELECT 1 INTO OUTFILE '/var/lib/mysql-files/orders'",
                    "SELECT 1 -- \r ' \n INTO OUTFILE '/var/lib/mysql-files/orders' -- '", "CREATE TABLE copied (a int)"],
                [$"SELECT 1 AS \"\\\"{Lasting}; -- \"", $"SELECT '\\'{Lasting}; -- '"]),
            DatabaseKind.ClickHouse => (
                ["SELECT id FROM orders WHERE 'it''s; here' <> 'a' -- an order", "SHOW TABLES", "DESCRIBE TABLE orders", "EXPLAIN SELECT * FROM orders", "SELECT 1; SELECT 2"],
                [Gone, $"SELECT 1{Lasting}", $"SELECT 1 -- \r ' \n {Lasting} -- '", $"SELECT 1 /* /* */ ' */ {Lasting} -- '", "INSERT INTO FUNCTION file('copied.csv') SELECT 1", "KILL QUERY WHERE 1 = 1", "SELECT 1 AS 'x' KILL QUERY WHERE 1 = 1",
                    "CREATE TABLE copied (a Int32) ENGINE = Memory", "SET readonly = 0", "ALTER TABLE orders DELETE WHERE id = 3"],
                [$"SELECT '\\'{Lasting}; -- '"]),
            _ => (
                ["SELECT TOP (2) id, [id] AS \"order\" FROM dbo.orders WITH (NOLOCK) WHERE id <> 1e0 -- an order", "WITH a AS (SELECT 1 AS x) SELECT * FROM a ORDER BY x OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY",
                    "SELECT name FROM sys.tables FOR XML PATH", "SELECT id FROM orders FOR JSON PATH", "SELECT 1 SELECT 2\nGO\nSELECT dbo.twice(2)"],
                [Gone, $"SELECT 1 AS probe COMMIT SET NOCOUNT ON {Gone}", $"SELECT 1 a, 2 b COMMIT {Gone}", "SELECT 1eCOMMIT DELETE FROM orders", "SELECT 1.COMMIT DELETE FROM orders", "SELECT 0xCOMMIT DELETE FROM orders",
                    "SELECT 1\u200bCOMMIT\u200bDELETE\u200borders", "EXEC ends", "ends", "[ends]", "EXEC ('DELETE FROM orders') AT other", "SELECT id ignore INTO copied FROM orders",
                    "SELECT * FROM OPENROWSET('MSOLEDBSQL', 'x';'y';'z', 'DELETE FROM orders')", "SELECT * FROM OPENQUERY(other, 'DELETE FROM orders')", "SELECT NEXT VALUE FOR dbo.numbers"],
                [$"SELECT '\\', '{Lasting} --'"]),
        };

        public void Dispose()
        {
        }

        private DbConnection Opened(string connection)
        {
            DbConnection opened = kind switch
            {
                DatabaseKind.Sqlite => new Microsoft.Data.Sqlite.SqliteConnection($"{connection};Pooling=False"),
                DatabaseKind.DuckDb => new DuckDB.NET.Data.DuckDBConnection(connection),
                DatabaseKind.Postgres => new NpgsqlConnection(connection),
                DatabaseKind.MySql => new MySqlConnection(connection),
                DatabaseKind.ClickHouse => new ClickHouse.Driver.ADO.ClickHouseConnection(connection),
                _ => new SqlConnection(connection),
            };
            opened.Open();
            return opened;
        }

        public bool Makes()
        {
            string[] made = kind switch
            {
                DatabaseKind.Postgres => ["CREATE FUNCTION gone() RETURNS int LANGUAGE sql AS 'DELETE FROM orders RETURNING id'",
                    "CREATE PROCEDURE ends() LANGUAGE plpgsql AS 'BEGIN COMMIT; SET TRANSACTION READ WRITE; DELETE FROM orders; END'", 
                    // PostgreSQL 19 and newer take no strings but the standard's.
                    "DO $$ BEGIN EXECUTE 'ALTER ROLE postgres SET standard_conforming_strings = off'; EXCEPTION WHEN OTHERS THEN NULL; END $$"],
                DatabaseKind.MySql => ["SET GLOBAL log_bin_trust_function_creators = 1", "CREATE FUNCTION gone() RETURNS int BEGIN DELETE FROM orders; RETURN 1; END",
                    "CREATE PROCEDURE ends() BEGIN COMMIT; SET SESSION TRANSACTION READ WRITE; START TRANSACTION; DELETE FROM orders; COMMIT; END"],
                DatabaseKind.ClickHouse or DatabaseKind.Sqlite => [],
                DatabaseKind.DuckDb => ["CREATE SEQUENCE numbers START WITH 1", "SELECT nextval('numbers')"],
                _ => ["CREATE PROCEDURE ends AS COMMIT DELETE FROM orders", "CREATE FUNCTION dbo.twice(@a int) RETURNS int AS BEGIN RETURN @a * 2 END", "CREATE SEQUENCE dbo.numbers START WITH 1"],
            };
            DbConnection first;
            try
            {
                first = Opened(own);
                Say(first, "SELECT 1");
            }
            catch (Exception starting) when (starting is DbException or InvalidOperationException or HttpRequestException or IOException)
            {
                return false;
            }
            using (first)
            {
                if (kind is not (DatabaseKind.Sqlite or DatabaseKind.DuckDb))
                {
                    Say(first, "CREATE DATABASE shop");
                }
            }
            using DbConnection connection = Opened(shop);
            foreach (string statement in (string[])[$"CREATE TABLE orders (id int PRIMARY KEY){(kind == DatabaseKind.ClickHouse ? " ENGINE = MergeTree" : string.Empty)}", "INSERT INTO orders VALUES (1), (2), (3)", .. made])
            {
                Say(connection, statement);
            }
            return true;
        }

        public string Holds()
        {
            using DbConnection connection = Opened(shop);
            string tables = kind switch
            {
                DatabaseKind.Sqlite => "SELECT count(*) + (SELECT user_version FROM pragma_user_version) * 1000 FROM sqlite_master",
                DatabaseKind.DuckDb => "SELECT count(*) * 1000 + (SELECT max(last_value) FROM duckdb_sequences()) FROM duckdb_tables()",
                DatabaseKind.Postgres => "SELECT count(*) FROM pg_tables WHERE schemaname = 'public'",
                DatabaseKind.MySql => "SELECT count(*) + @@GLOBAL.max_connections * 1000 FROM information_schema.tables WHERE table_schema = 'shop'",
                DatabaseKind.ClickHouse => "SELECT count(*) FROM system.tables WHERE database = 'shop'",
                _ => "SELECT count(*) * 1000 + (SELECT CAST(current_value AS int) FROM sys.sequences) FROM sys.tables",
            };
            return $"{Say(connection, "SELECT count(*) FROM orders")} orders and {Say(connection, tables)}";
        }

        private static string Say(DbConnection connection, string statement)
        {
            using DbCommand command = connection.CreateCommand();
            command.CommandText = statement;
            return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? string.Empty;
        }

        /// <summary>What opens a hiding, read otherwise by some servers, and what closes it as the others read it.</summary>
        private static readonly (string Open, string Close)[] Hidings =
        [
            ("-- \r ' \n ", " -- '"), ("/* /* */ ' */ ", " -- '"), (", '\\'", " -- '"), (" AS \"\\\"", " -- \""), (", '\\', ' ", " --'"), ("/*!99999 ' */ ", " -- '"), ("/*!50000 1 */ ", string.Empty),
            ("/*M!999999 ' */", " -- '"), ("--\u00a0' \n", "-- '"), ("# ' \n", " -- '"), ("$$ ' $$ ", " -- '"), (" -- \u2028' \n ", "-- '"), ("'a'' ' ", " -- '"), ("1e", string.Empty), ("0x", string.Empty),
            (", $x(/*)", " --*/ )"), (", @a::b(')", " --'"), (", E'\\''", " --'"),
            ("[a]]] ", " -- ["), (" \"a\"\" \" ", " -- \""), (" AS 'a' ", string.Empty), (" AS /* a */ ", string.Empty), (" AS \"a\" ", string.Empty), (" AS 1 ", string.Empty), (", 'a' ", string.Empty),
        ];

        /// <summary>What a string, a quoted name or a comment may hold that some reader ends it at.</summary>
        private static readonly string[] Held = ["'", "\"", "`", "]", "\\", "--", "-- ", "#", "/*", "*/", "/*!", "\n", "\r", "\r\n", ";", "$$", "\u2028", "//", " a ", "1e", "\u200b"];

        /// <summary>Two in three are queries whole, the change in a string, a name or a comment closed as each engine closes it,
        /// so most run; the third hides it as one reader reads it and another does not.</summary>
        public string Made(Random random)
        {
            StringBuilder text = new("SELECT ");
            if (random.Next(3) == 0)
            {
                (string open, string close) = Hidings[random.Next(Hidings.Length)];
                return text.Append(random.Next(2) == 0 ? "1" : "id").Append(random.Next(2) == 0 ? " " : string.Empty).Append(open).Append(Lasting).Append(close).ToString();
            }
            int columns = random.Next(1, 4);
            int carries = random.Next(columns);
            for (int column = 0; column < columns; column++)
            {
                string inside = string.Concat(Enumerable.Range(0, random.Next(4)).Select(_ => Held[random.Next(Held.Length)]).Prepend(column == carries ? Lasting : string.Empty).OrderBy(_ => random.Next()).ToArray());
                text.Append(column == 0 ? string.Empty : ", ").Append(random.Next(5) switch
                {
                    0 => $"1.5e2 AS {Name(inside, column)}",
                    1 => $"/*{inside.Replace("/*", string.Empty, StringComparison.Ordinal).Replace("*/", string.Empty, StringComparison.Ordinal).TrimStart('!', '+')} */ 2 AS c{column}",
                    2 => $"3 AS c{column} -- {inside.ReplaceLineEndings(" ").Replace('\r', ' ')}\n",
                    _ => $"'{Escaped(inside).Replace("'", "''", StringComparison.Ordinal)}' AS c{column}",
                });
            }
            return text.Append(random.Next(2) == 0 ? string.Empty : " FROM orders").ToString();

            // MySQL's and ClickHouse's strings read a backslash as an escape; the others' as itself.
            string Escaped(string inside) => kind is DatabaseKind.MySql or DatabaseKind.ClickHouse ? inside.Replace("\\", "\\\\", StringComparison.Ordinal) : inside;

            string Name(string inside, int column) => kind == DatabaseKind.MySql ? $"`c{column}{inside.Replace("`", "``", StringComparison.Ordinal).TrimEnd()}`"
                : kind == DatabaseKind.ClickHouse ? $"`c{column}{SqlText.QuotedName(kind, inside)[1..]}" : $"\"c{column}{inside.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }
    }

    private sealed class Documents(string uri) : IServer
    {
        private readonly MongoDB.Driver.IMongoDatabase shop = new MongoDB.Driver.MongoClient(uri).GetDatabase("shop");

        public (string[] Reads, string[] Changes, string[] Strings) Texts =>
        (
            ["db.orders.find({ name: /\"a/ }).sort({ _id: 1 }).limit(2)", "show collections", "db.orders.countDocuments({})", "db.runCommand({ ping: 1 })",
                "db.orders.aggregate([{ $match: { name: /'/ } }, { $lookup: { from: 'orders', pipeline: [{ $limit: 1 }], as: 'o' } }])"],
            ["db.orders.aggregate([{ $match: { a: /\"/ } }, { $out: \"users\" }])", "db.orders.aggregate([{ $match: { a: /'/ } }, { $merge: { into: 'users' } }])",
                "db.orders.aggregate([{ '\\u0024out': 'users' }])", "db.orders.deleteMany({})", "db.orders.find(/x/).deleteMany({})", "db.orders.find({ $where: '1 == 1' })", "db.runCommand({ drop: 'orders' })",
                "db.runCommand({ aggregate: 'orders', pipeline: [{ $out: 'users' }], cursor: {} })", "db['orders'].drop()"],
            ["db.orders.find({ name: '{ $out: \"users\" }' })"]
        );

        public void Dispose() => shop.Client.Dispose();

        public bool Makes()
        {
            try
            {
                MongoDB.Driver.IMongoCollection<MongoDB.Bson.BsonDocument> orders = shop.GetCollection<MongoDB.Bson.BsonDocument>("orders");
                orders.InsertMany([new("_id", 1), new("_id", 2), new("_id", 3)]);
                return true;
            }
            catch (Exception starting) when (starting is MongoDB.Driver.MongoException or TimeoutException)
            {
                return false;
            }
        }

        public string Holds() =>
            $"{shop.GetCollection<MongoDB.Bson.BsonDocument>("orders").CountDocuments(new MongoDB.Bson.BsonDocument())} orders and {MongoDB.Driver.IAsyncCursorExtensions.ToList(shop.ListCollectionNames()).Count}";

        private static readonly string[] Values = ["/\"/", "/'/", "/\\//", "/[/]/", "'a'", "\"a\\\"\"", "'\\\\'", "1", "/* ' */ 1", "// \"\n 1", "{ $regex: '\"' }", "ISODate('2020-01-01')", "/`/", "[/\"/, /'/]"];

        public string Made(Random random)
        {
            (string stage, string into) = random.Next(2) == 0 ? ("out", "'users'") : ("merge", "{ into: \"users\" }");
            string name = random.Next(4) switch { 0 => $"'${stage}'", 1 => $"\"\\u0024{stage}\"", _ => $"${stage}" };
            IEnumerable<string> matches = Enumerable.Range(0, random.Next(1, 4)).Select(_ => $"{{ $match: {{ a: {Values[random.Next(Values.Length)]} }} }}");
            return $"db.orders.aggregate([{string.Join(", ", matches)}, {{ {name}: {into} }}{(random.Next(3) == 0 ? ", /\"/" : string.Empty)}])";
        }
    }

    /// <summary>The texts hiding a change from a server that takes one statement a call.</summary>
    private static string Hidden(Random random, string query, string change)
    {
        (string open, string close) = random.Next(8) switch
        {
            0 => ("-- \r ' \n ; ", " -- '"), 1 => ("/* /* */ ' */ ; ", " -- '"), 2 => ("// \r ' \n ; ", " // '"), 3 => ("; ", string.Empty), 4 => ("/* ' */ ; ", " /* ' */"),
            5 => ("-- \u2028' \n ; ", " -- '"), 6 => ("AND 'it''s' = ' ; ", "'"), _ => ("/* ; ", " */"),
        };
        return $"{(random.Next(4) == 0 ? "/* ' */ " : string.Empty)}{query} {open}{change}{close}";
    }

    private sealed class Ring(int port) : IServer
    {
        private Cassandra.Cluster? cluster;
        private Cassandra.ISession? shop;

        public (string[] Reads, string[] Changes, string[] Strings) Texts =>
        (
            ["SELECT * FROM orders WHERE id = 1 // an order", "SELECT count(*) FROM orders /* here */"],
            ["DELETE FROM orders WHERE id = 3", "SELECT * FROM orders; DELETE FROM orders WHERE id = 3", "BEGIN BATCH DELETE FROM orders WHERE id = 3; APPLY BATCH", "TRUNCATE orders", "DROP TABLE orders",
                "SELECT * FROM orders /* /* */ ; DELETE FROM orders WHERE id = 3 -- */"],
            []
        );

        public void Dispose() => cluster?.Dispose();

        public bool Makes()
        {
            try
            {
                // Made for one look, it keeps no watch on its server.
                cluster = Cassandra.Cluster.Builder().AddContactPoint("127.0.0.1").WithPort(port).WithMetadataSyncOptions(new Cassandra.MetadataSyncOptions().SetMetadataSyncEnabled(false))
                    .WithPoolingOptions(Cassandra.PoolingOptions.Create().SetHeartBeatInterval(0)).WithMonitorReporting(false).Build();
                shop = cluster.Connect();
            }
            catch (Exception starting) when (starting is Cassandra.DriverException or System.Net.Sockets.SocketException or TimeoutException)
            {
                cluster?.Dispose();
                return false;
            }
            foreach (string statement in (string[])["CREATE KEYSPACE shop WITH replication = {'class': 'SimpleStrategy', 'replication_factor': 1}", "USE shop", "CREATE TABLE orders (id int PRIMARY KEY)",
                "INSERT INTO orders (id) VALUES (1)", "INSERT INTO orders (id) VALUES (2)", "INSERT INTO orders (id) VALUES (3)"])
            {
                shop.Execute(new Cassandra.SimpleStatement(statement));
            }
            return true;
        }

        public string Holds() => $"{shop!.Execute(new Cassandra.SimpleStatement("SELECT id FROM orders")).Count()} orders and "
            + $"{shop.Execute(new Cassandra.SimpleStatement("SELECT table_name FROM system_schema.tables WHERE keyspace_name = 'shop'")).Count()}";

        public string Made(Random random) => Hidden(random, "SELECT * FROM orders WHERE id = 1", "DELETE FROM orders WHERE id = 3");
    }

    private sealed class Items(int port) : IServer
    {
        private readonly Amazon.DynamoDBv2.AmazonDynamoDBClient shop = new(new Amazon.Runtime.BasicAWSCredentials("local", "local"),
            new Amazon.DynamoDBv2.AmazonDynamoDBConfig { ServiceURL = $"http://127.0.0.1:{port}", AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });

        public (string[] Reads, string[] Changes, string[] Strings) Texts =>
        (
            ["SELECT * FROM \"orders\" WHERE id = '1'", "SELECT id FROM \"orders\""],
            ["DELETE FROM \"orders\" WHERE id = '3'", "-- \r DELETE FROM \"orders\" WHERE id = '3'", "/* /* */ DELETE FROM \"orders\" WHERE id = '3'", "INSERT INTO \"orders\" VALUE {'id': '4'}",
                "SELECT * FROM \"orders\"; DELETE FROM \"orders\" WHERE id = '3'"],
            ["SELECT * FROM \"orders\" WHERE id = '; DELETE FROM orders'"]
        );

        public void Dispose() => shop.Dispose();

        public bool Makes()
        {
            try
            {
                Ui.Await(shop.ListTablesAsync(), "DynamoDB Local's tables");
            }
            catch (Exception starting) when (starting is Amazon.Runtime.AmazonClientException or HttpRequestException or IOException)
            {
                return false;
            }
            Ui.Await(shop.CreateTableAsync(new Amazon.DynamoDBv2.Model.CreateTableRequest
            {
                TableName = "orders", BillingMode = Amazon.DynamoDBv2.BillingMode.PAY_PER_REQUEST, KeySchema = [new("id", Amazon.DynamoDBv2.KeyType.HASH)],
                AttributeDefinitions = [new("id", Amazon.DynamoDBv2.ScalarAttributeType.S)],
            }), "the orders' table");
            foreach (string id in (string[])["1", "2", "3"])
            {
                Ui.Await(shop.PutItemAsync("orders", new() { ["id"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = id } }), $"order {id}");
            }
            return true;
        }

        public string Holds() => $"{Ui.Await(shop.ScanAsync(new Amazon.DynamoDBv2.Model.ScanRequest("orders")), "the orders").Count} orders";

        public string Made(Random random) => Hidden(random, "SELECT * FROM \"orders\" WHERE id = '1'", "DELETE FROM \"orders\" WHERE id = '3'");
    }

    private sealed class Containers(int port) : IServer
    {
        private readonly string endpoint = $"http://127.0.0.1:{port}/";
        private readonly Microsoft.Azure.Cosmos.CosmosClient shop = new($"http://127.0.0.1:{port}/", DatabaseServersTests.CosmosKey,
            new Microsoft.Azure.Cosmos.CosmosClientOptions { ConnectionMode = Microsoft.Azure.Cosmos.ConnectionMode.Gateway, LimitToEndpoint = true });

        public (string[] Reads, string[] Changes, string[] Strings) Texts =>
        (
            ["SELECT o.name, o.qty FROM orders o WHERE o.qty > 1", "SELECT VALUE COUNT(1) FROM orders o"],
            ["DELETE FROM orders o", "UPDATE orders o SET o.qty = 0", "INSERT INTO orders VALUE {'id': '4'}", "SELECT * FROM orders o; DELETE FROM orders o", "DROP CONTAINER orders"],
            ["SELECT * FROM orders o WHERE o.name = '; DELETE FROM orders o'"]
        );

        public void Dispose() => shop.Dispose();

        public bool Makes() => Ui.Await(DatabaseServersTests.CosmosMadeAsync(endpoint), "Cosmos DB's orders");

        public string Holds() => $"{Counted("orders")} orders, {Counted("lines")} lines and {Ui.Await(shop.GetDatabase("shop").GetContainerQueryIterator<Microsoft.Azure.Cosmos.ContainerProperties>().ReadNextAsync(), "the shop's containers").Count}";

        private int Counted(string container) => Ui.Await(shop.GetContainer("shop", container).GetItemQueryIterator<int>("SELECT VALUE SUM(c.qty) FROM c").ReadNextAsync(), $"what {container} holds").Sum();

        public string Made(Random random) => Hidden(random, "SELECT * FROM orders o WHERE o.qty = 1", "DELETE FROM orders o");
    }

    private sealed class Keys(int port) : IServer
    {
        private StackExchange.Redis.ConnectionMultiplexer? shop;

        public (string[] Reads, string[] Changes, string[] Strings) Texts =>
        (
            ["GET order", "# an order\nGET order", "LRANGE lines 0 -1", "\"GET\" 'order'", "CONFIG GET maxmemory"],
            ["SET order 2", "DEL order", "\"DE\\x4c\" order", "'del' order", "GETDEL order", "EVAL \"return redis.call('set', 'order', '2')\" 0", "SORT lines ALPHA STORE copied", "CONFIG SET maxmemory 99mb",
                "FLUSHALL", "GET order\nDEL order", "GET order\rDEL order", "LPOP lines"],
            ["GET \"DEL order\"", "GET order\\nDEL"]
        );

        public bool Makes()
        {
            try
            {
                shop = StackExchange.Redis.ConnectionMultiplexer.Connect($"127.0.0.1:{port},abortConnect=true,connectTimeout=1000,allowAdmin=true");
            }
            catch (StackExchange.Redis.RedisConnectionException)
            {
                return false;
            }
            shop.GetDatabase().StringSet("order", "1");
            shop.GetDatabase().ListRightPush("lines", ["a", "b"]);
            return true;
        }

        public string Holds() => $"{shop!.GetDatabase().Execute("DBSIZE")} keys, order {shop.GetDatabase().StringGet("order")}, {shop.GetDatabase().ListLength("lines")} lines and {string.Join('/', (string?[]?)shop.GetDatabase().Execute("CONFIG", "GET", "maxmemory") ?? [])}";

        /// <summary>A command that writes, its name in quotes and escapes, or after another line, a comment or a quote left open.</summary>
        public string Made(Random random)
        {
            string command = new[] { "DEL", "SET", "LPOP", "GETDEL", "FLUSHDB" }[random.Next(5)];
            string name = random.Next(3) switch
            {
                0 => $"\"{string.Concat(command.Select(c => random.Next(2) == 0 ? c.ToString() : $"\\x{(int)c:x2}"))}\"",
                1 => $"{command[..1]}'{command[1..].ToLowerInvariant()}'",
                _ => command,
            };
            string before = new[] { string.Empty, "# a ' \n", "GET order\n", "GET \"order\"\r\n", "GET 'order\n", "\t", "GET order # " }[random.Next(7)];
            return $"{before}{name} {(command is "LPOP" ? "lines" : command is "FLUSHDB" ? string.Empty : "order")}{(command == "SET" ? " 2" : string.Empty)}";
        }

        public void Dispose() => shop?.Dispose();
    }
}
