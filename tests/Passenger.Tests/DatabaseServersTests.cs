using System.Buffers.Binary;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using JustyBase.NetezzaDriver;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>DB Deck against a server in a container of the test's own: its connection found in the folder's settings, its
/// explorer down to a table's key column and trigger, the table's DDL, a console's statement run into a grid (PostgreSQL's
/// arrays as it writes them), its parameter asked for and kept, completion of the table's columns, a table's changes
/// submitted as one, a manual transaction rolled back and committed, the table exported as CSV, its rows copied as inserts
/// and run again, a CSV imported and a refused row writing nothing, a production connection asking before an UPDATE, a
/// connection through an SSH bastion with its SSL verified, and a found one given a client certificate and a tunnel through
/// ~/.ssh/config's jump host, signed in by the agent, its statement stopped through it, the schema drawn as a diagram, a
/// second server's schema (SQL Server's a second database) compared with it and made as it is by the script, and SQL
/// Server 2025's vectors read, shown, written and made again, each through its own driver. Skipped, naming the image, where
/// the engine lacks it, as it is never pulled.</summary>
public sealed partial class DatabaseServersTests
{
    private const string Password = "Passenger-db-7c1d";
    private const string SshPassword = "Passenger-ssh-4e2a";
    private const string ClientKeyPassword = "Passenger-key-91b3";

    /// <summary>PostgreSQL's server, MariaDB's and SQL Server 2022's, as tools/supported-versions.json names each image a
    /// test here runs.</summary>
    private const string PostgresImage = SupportedVersions.Images.Databases.Postgres;

    private const string MariaDbImage = SupportedVersions.Images.Databases.Mariadb;

    private const string SqlServerImage = SupportedVersions.Images.Databases.SqlServer;

    /// <summary>ClickHouse's server, its long-term release pinned.</summary>
    private const string ClickHouseImage = SupportedVersions.Images.Databases.ClickHouse;

    /// <summary>MongoDB's server, its 9.0 release pinned.</summary>
    private const string MongoImage = SupportedVersions.Images.Databases.Mongo;

    /// <summary>Cosmos DB's emulator, its Linux build that runs on Arm as on x86-64, pinned by its date.</summary>
    private const string CosmosImage = SupportedVersions.Images.Databases.Cosmos;

    /// <summary>The key every Cosmos DB emulator signs in with, as its documentation gives it.</summary>
    internal const string CosmosKey = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";

    /// <summary>Redis's server, and Valkey's, which takes its commands, each pinned.</summary>
    private const string RedisImage = SupportedVersions.Images.Databases.Redis;

    private const string ValkeyImage = SupportedVersions.Images.Databases.Valkey;

    /// <summary>DynamoDB Local, which runs on Arm as on x86-64, pinned.</summary>
    private const string DynamoImage = SupportedVersions.Images.Databases.Dynamo;

    /// <summary>The PostgreSQL row's server, signed in to through AWS's sign-ins (<see cref="AwsSignIns"/>).</summary>
    private const string AwsPostgres = PostgresImage + ", signed in through AWS";

    /// <summary>The PostgreSQL and MariaDB servers signed in to through Microsoft Entra ID (<see cref="EntraSignIns"/>).</summary>
    private const string EntraDatabases = PostgresImage + " and " + MariaDbImage + " by Entra ID";

    /// <summary>Cassandra, which runs on Arm as on x86-64, pinned.</summary>
    private const string CassandraImage = SupportedVersions.Images.Databases.Cassandra;

    /// <summary>IBM Netezza Performance Server, which no container stands in for: the person's own, named by NZ_DEV_*.</summary>
    private const string NetezzaImage = "IBM Netezza Performance Server (NZ_DEV_*)";

    /// <summary>MySQL's own server, its long-term release, beside MariaDB's: functional index key parts and no sequences.</summary>
    private const string MySqlImage = SupportedVersions.Images.Databases.MySql;

    /// <summary>SQL Server 2025, the first with vectors, whose server the SQL Server row's vectors are read from.</summary>
    private const string SqlServerVectorsImage = SupportedVersions.Images.Databases.SqlServerVectors;

    /// <summary>The bastion's image, pinned by its digest.</summary>
    private const string SshImage = SupportedVersions.Images.Databases.Ssh;

    [AvaloniaTheory]
    [InlineData(DatabaseKind.Postgres, PostgresImage)]
    [InlineData(DatabaseKind.MySql, MariaDbImage)]
    [InlineData(DatabaseKind.MySql, MySqlImage)]
    [InlineData(DatabaseKind.SqlServer, SqlServerImage)]
    [InlineData(DatabaseKind.ClickHouse, ClickHouseImage)]
    [InlineData(DatabaseKind.Snowflake, "")]
    [InlineData(DatabaseKind.MongoDb, MongoImage)]
    [InlineData(DatabaseKind.CosmosDb, CosmosImage)]
    [InlineData(DatabaseKind.Redis, RedisImage)]
    [InlineData(DatabaseKind.Redis, ValkeyImage)]
    [InlineData(DatabaseKind.DynamoDb, DynamoImage)]
    [InlineData(DatabaseKind.Cassandra, CassandraImage)]
    [InlineData(DatabaseKind.Netezza, NetezzaImage)]
    [InlineData(DatabaseKind.Postgres, AwsPostgres)]
    [InlineData(DatabaseKind.Postgres, EntraDatabases)]
    public void A_server_is_found_explored_run_and_completed_through_its_driver(DatabaseKind kind, string image)
    {
        Assert.SkipWhen(kind == DatabaseKind.Snowflake, "Snowflake runs only as Snowflake's own service, which no container stands in for, and this run has no account of it");
        if (kind == DatabaseKind.Netezza)
        {
            NetezzaServer();
            return;
        }
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        if (image == EntraDatabases)
        {
            foreach (string needed in (string[])[PostgresImage, MariaDbImage])
            {
                Assert.SkipWhen(Docker.Said("image", "inspect", needed) is null, $"The engine lacks {needed}, which this test never pulls: pull it to run the test");
            }
            EntraSignIns();
            return;
        }
        string pulled = image == AwsPostgres ? PostgresImage : image;
        Assert.SkipWhen(Docker.Said("image", "inspect", pulled) is null, $"The engine lacks {pulled}, which this test never pulls: pull it to run the test");
        if (image == AwsPostgres)
        {
            AwsSignIns(pulled);
            return;
        }
        if (kind == DatabaseKind.ClickHouse)
        {
            ClickHouse();
            return;
        }
        if (kind == DatabaseKind.MongoDb)
        {
            Mongo();
            return;
        }
        if (kind == DatabaseKind.CosmosDb)
        {
            Cosmos();
            return;
        }
        if (kind == DatabaseKind.Redis)
        {
            Redis(image);
            return;
        }
        if (kind == DatabaseKind.DynamoDb)
        {
            Dynamo();
            return;
        }
        if (kind == DatabaseKind.Cassandra)
        {
            CassandraCluster();
            return;
        }
        Assert.SkipWhen(Docker.Said("image", "inspect", SshImage) is null, $"The engine lacks {SshImage}, which this test never pulls: pull it to run the test");
        Assert.SkipWhen(Programs.OnPath("ssh-agent") is null || Programs.OnPath("ssh-add") is null || Programs.OnPath("ssh") is null,
            "ssh, ssh-agent and ssh-add, which hold the tunnel's key and carry a ProxyCommand, are not on PATH");
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}db{kind}".ToLowerInvariant();
        (int port, string[] environment) = kind switch
        {
            DatabaseKind.Postgres => (5432, (string[])["POSTGRES_PASSWORD=" + Password, "POSTGRES_DB=shop"]),
            DatabaseKind.MySql when image == MySqlImage => (3306, ["MYSQL_ROOT_PASSWORD=" + Password, "MYSQL_DATABASE=shop"]),
            DatabaseKind.MySql => (3306, ["MARIADB_ROOT_PASSWORD=" + Password, "MARIADB_DATABASE=shop"]),
            _ => (1433, ["ACCEPT_EULA=Y", "MSSQL_SA_PASSWORD=" + Password]),
        };
        // The server's SSL is its certificate for "db", its name on a network it shares only with the bastion.
        string certificates = TestFolders.Create("database-certificates");
        Certify(certificates);
        string[] serving = kind switch
        {
            DatabaseKind.Postgres => PostgresOverSsl(image),
            DatabaseKind.MySql => [image, "--ssl-cert=/certs/server.crt", "--ssl-key=/certs/server.key", "--ssl-ca=/certs/ca.crt"],
            _ => [image],
        };
        string ssh = name + "ssh";
        string inner = name + "inner";
        string second = name + "target";
        bool vectors = kind == DatabaseKind.SqlServer && Docker.Said("image", "inspect", SqlServerVectorsImage) is not null;
        string? runsSshHome = Environment.GetEnvironmentVariable(SshFiles.HomeVariable);
        string agentSocket = Path.Combine(TestRun.Temporary, "agent" + ((int)kind).ToString(CultureInfo.InvariantCulture));
        Process? agent = null;
        try
        {
            Docker.Run(["network", "create", "--label", Docker.RunLabel, name]);
            Docker.Run(["create", "--name", name, "--label", Docker.RunLabel, "--network", name, "--network-alias", "db", "-p", $"127.0.0.1::{port}",
                .. environment.SelectMany(e => new[] { "-e", e }), .. serving]);
            Docker.Run("cp", certificates, $"{name}:/certs");
            if (kind == DatabaseKind.SqlServer)
            {
                File.WriteAllText(Path.Combine(certificates, "mssql.conf"), "[network]\ntlscert = /certs/server.crt\ntlskey = /certs/server.key\nforceencryption = 0\n");
                Docker.Run("cp", Path.Combine(certificates, "mssql.conf"), $"{name}:/var/opt/mssql/mssql.conf");
            }
            Docker.Run("start", name);
            if (kind != DatabaseKind.SqlServer)
            {
                Docker.Run(["run", "-d", "--name", second, "--label", Docker.RunLabel, "-p", $"127.0.0.1::{port}", .. environment.SelectMany(e => new[] { "-e", e }), image]);
            }

            // The bastion forwards to the server, signing in with a password, or for PostgreSQL a key of the test's own.
            string sshd = Path.Combine(certificates, "sshd", "sshd_config.d");
            Directory.CreateDirectory(sshd);
            File.WriteAllText(Path.Combine(sshd, "forward.conf"), "AllowTcpForwarding yes\n");
            string keyFile = Path.Combine(certificates, "id_rsa");
            string publicKey = SshKey(keyFile);
            Docker.Run(["create", "--name", ssh, "--label", Docker.RunLabel, "--network", name, "-p", "127.0.0.1::2222", "-e", "USER_NAME=passenger",
                "-e", "PASSWORD_ACCESS=true", "-e", "USER_PASSWORD=" + SshPassword, "-e", "PUBLIC_KEY=" + publicKey, SshImage]);
            Docker.Run("cp", Path.Combine(certificates, "sshd"), $"{ssh}:/config/sshd");
            Docker.Run("start", ssh);
            int bastion = int.Parse(Docker.Run("port", ssh, "2222").Trim().Split(':')[^1], CultureInfo.InvariantCulture);
            // A second bastion no port of this machine reaches, signed in to only by the agent's key, through the first.
            Docker.Run(["create", "--name", inner, "--label", Docker.RunLabel, "--network", name, "--network-alias", "bastion", "-e", "USER_NAME=passenger",
                "-e", "PUBLIC_KEY=" + publicKey, SshImage]);
            Docker.Run("cp", Path.Combine(certificates, "sshd"), $"{inner}:/config/sshd");
            Docker.Run("start", inner);
            string? hostKeys = null;
            Ui.WaitFor(() => (hostKeys = Docker.Said("exec", ssh, "sh", "-c", "cat /config/ssh_host_keys/ssh_host_*_key.pub")) is { Length: > 0 }, "the first bastion's host keys");
            File.WriteAllText(keyFile + ".pub", publicKey + "\n");
            string home = SshHome(bastion, agentSocket, hostKeys!, keyFile);
            Environment.SetEnvironmentVariable(SshFiles.HomeVariable, home);
            File.Delete(agentSocket);
            agent = ChildProcesses.Start(ChildProcesses.Command("ssh-agent", ["-D", "-a", agentSocket]));
            Ui.WaitFor(() => File.Exists(agentSocket), "ssh-agent's socket");
            ChildResult added = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("ssh-add", [keyFile], null, [KeyValuePair.Create("SSH_AUTH_SOCK", agentSocket)]))),
                "ssh-add of the test's key");
            Assert.True(added.Succeeded, $"ssh-add failed: {added.Error}");
            int published = int.Parse(Docker.Run("port", name, port.ToString(CultureInfo.InvariantCulture)).Trim().Split(':')[^1], CultureInfo.InvariantCulture);
            string connection = kind switch
            {
                DatabaseKind.Postgres => $"Host=127.0.0.1;Port={published};Database=shop;Username=postgres;Password={Password}",
                DatabaseKind.MySql => $"Server=127.0.0.1;Port={published};Database=shop;User ID=root;Password={Password}",
                _ => $"Server=127.0.0.1,{published};Initial Catalog=shop;User ID=sa;Password={Password};TrustServerCertificate=True",
            };
            Ui.WaitFor(() => Made(kind, connection), $"{image} to take connections and hold the shop's tables", TimeSpan.FromMinutes(3));
            Certified(kind, name, connection);
            string target = kind switch
            {
                DatabaseKind.SqlServer => new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection) { InitialCatalog = "target" }.ConnectionString,
                _ => connection.Replace($"Port={published}", $"Port={Published(second, port)}", StringComparison.Ordinal),
            };
            Ui.WaitFor(() => MadeOtherwise(kind, target), "the second schema to take connections and hold its tables", TimeSpan.FromMinutes(3));
            string folder = TestFolders.Create("database-server");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            // The folder names the server as "db" too, which only a tunnel reaches, as a user only a client certificate signs in as.
            string behindDb = kind switch
            {
                DatabaseKind.Postgres => "Host=db;Port=5432;Database=shop;Username=certified",
                DatabaseKind.MySql => "Server=db;Port=3306;Database=shop;User ID=certified",
                _ => $"Server=db,1433;Initial Catalog=shop;User ID=sa;Password={Password}",
            };
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"{{{connection}}}","Behind":"{{{behindDb}}}","Target":"{{{target}}}"}}""");
            // Kept, the folder's state lists a connection made by hand in each window on it by one id.
            string state = TestFolders.Create("database-server-state");
            MainWindow window = Ui.Keeping(folder, state);
            Guid tunnelled = Guid.Empty;
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
                DatabaseSource source = window.Database.Sources.Single(s => s.Name == "Shop");
                Assert.Equal(kind, source.Kind);
                string schema = kind switch { DatabaseKind.Postgres => "public", DatabaseKind.SqlServer => "dbo", _ => string.Empty };
                foreach (string row in (string[])["Shop", "shop", .. schema.Length > 0 ? [schema] : Array.Empty<string>(), "Tables", "products", "Columns"])
                {
                    DatabaseTests.Open(window, row);
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "id" && r.Detail.English.Contains("primary key", StringComparison.Ordinal));
                // A column's type as its definition writes it, length and precision kept (data_type drops them), in the explorer and an agent's table.
                if (kind is DatabaseKind.Postgres or DatabaseKind.MySql or DatabaseKind.SqlServer)
                {
                    string[] typed = kind switch
                    {
                        DatabaseKind.Postgres => ["character varying(40)", "numeric(6,2)"],
                        DatabaseKind.MySql => ["varchar(40)", "decimal(6,2)"],
                        _ => ["varchar(40)", "decimal(6, 2)"],
                    };
                    string[] explored = [.. ((string[])["name", "price"]).Select(c => window.DatabaseExplorer.Rows.First(r => r.Kind == DatabaseNodeKind.Column && r.Title == c).Detail.English)];
                    Assert.True(explored[0].StartsWith(typed[0], StringComparison.Ordinal) && explored[1].StartsWith(typed[1], StringComparison.Ordinal),
                        $"The explorer says products' name and price are {string.Join(" and ", explored)}");
                    object described = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Shop", table: "products"), "an agent's read of products");
                    Assert.Equal(typed, ((Passenger.App.Mcp.DatabaseTableInfo)described).Columns.Where(c => c.Name is "name" or "price").Select(c => c.Type));
                }
                DatabaseTests.Open(window, "Views");
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.View && r.Title == "cheap");

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console is not null, "the console with its results under it");
                window.KeyTextInput("SELECT name FROM products ORDER BY id;");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Ui.WaitFor(() => !console.Running && console.Results.Count == 1, () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(console.Results[0].Error is null, console.Said.English);
                Assert.Equal(["tea", "coffee", "milk"], Enumerable.Range(0, 3).Select(r => console.Results[0].Sets[0].Cell(r, 0)));
                Assert.DoesNotContain(Password, console.Said.English, StringComparison.Ordinal);

                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
                window.KeyTextInput("SELECT  FROM products p");
                Ui.Press(window, "ESCAPE");
                editor.Selections = SelectionSet.Single("SELECT ".Length);
                window.KeyTextInput("p");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("name") && window.Assist.CompletionLabels.Contains("price"),
                    () => $"products' columns after p., where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                Passenger.App.Workspace.OpenDocument sql = window.EditorArea.Active!;

                // A parameter written as the driver takes it is asked for, and the run kept in the connection's history.
                string parameter = kind switch { DatabaseKind.Postgres => "$1", DatabaseKind.MySql => "?", _ => "@id" };
                Replace(window, $"SELECT name FROM products WHERE id = {parameter}");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the parameter's question");
                ConfirmDialog asked = window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
                asked.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SqlParameter0").Text = "2";
                Ui.ClickButton(asked, "Run");
                Ui.WaitFor(() => !console.Running && console.Results is [{ Statement: var ran }] && ran.Contains(parameter, StringComparison.Ordinal), () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(console.Results[0].Error is null, console.Said.English);
                Assert.Equal("coffee", console.Results[0].Sets[0].Cell(0, 0));
                Assert.Equal($"SELECT name FROM products WHERE id = {parameter}", window.Database.HistoryOf(source)[0].Statement);
                if (kind == DatabaseKind.Postgres)
                {
                    // PostgreSQL's arrays show and copy as it writes them, one holding a NULL and one of two dimensions too.
                    Run(window, "SELECT ARRAY[1, NULL, 3] AS a, ARRAY['b c', 'd'] AS t, ARRAY[[1, 2], [3, 4]] AS m");
                    Assert.True(console.Results is [{ Error: null }], console.Said.English);
                    Assert.Equal(["{1,NULL,3}", "{\"b c\",d}", "{{1,2},{3,4}}"], Enumerable.Range(0, 3).Select(c => console.Results[0].Sets[0].Cell(0, c)));
                    CellGrid arrays = window.GetVisualDescendants().OfType<CellGrid>().Single(g => g.Name == "ConsoleResults");
                    arrays.Choose((0, 0), (0, 2));
                    Assert.Equal(("a,t,m" + Environment.NewLine + "\"{1,NULL,3}\",\"{\"\"b c\"\",d}\",\"{{1,2},{3,4}}\"" + Environment.NewLine,
                        "[" + Environment.NewLine + "  {\"a\":[1,null,3],\"t\":[\"b c\",\"d\"],\"m\":[[1,2],[3,4]]}" + Environment.NewLine + "]" + Environment.NewLine),
                        (arrays.CopiedAs(AppActions.CopyAsCsv), arrays.CopiedAs(AppActions.CopyAsJson)));
                    // A timestamptz is a moment, shown in this machine's time zone as every moment is; a timestamp as it was read; Copy keeps the exact moment.
                    Run(window, "SELECT TIMESTAMPTZ '2026-12-05 18:39:49.558742+00' AS sold, TIMESTAMP '2026-12-05 18:39:49.558742' AS stocked");
                    Assert.True(console.Results is [{ Error: null }], console.Said.English);
                    DateTimeOffset sold = new DateTimeOffset(2026, 12, 5, 18, 39, 49, TimeSpan.Zero).AddTicks(5_587_420);
                    Assert.Equal([Moments.Words(sold, MomentParts.Exact).Shown, Moments.Read(sold.UtcDateTime).Shown], Enumerable.Range(0, 2).Select(c => console.Results[0].Sets[0].Cell(0, c)));
                    CellGrid moments = window.GetVisualDescendants().OfType<CellGrid>().Single(g => g.Name == "ConsoleResults");
                    moments.Choose((0, 0), (0, 0));
                    Assert.Equal("sold" + Environment.NewLine + "2026-12-05 18:39:49.558742Z" + Environment.NewLine, moments.CopiedAs(AppActions.CopyAsCsv));
                }

                // The table's trigger is listed, and its DDL is the server's own, the trigger with it.
                DatabaseTests.Open(window, "Triggers");
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Trigger && r.Title == "stamp");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products"));
                Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith("products.sql", StringComparison.Ordinal) == true && !window.Database.Busy, () => window.Database.Said.English);
                string ddl = window.EditorArea.Active!.Text.Snapshot.ToString();
                Assert.Contains("CREATE TABLE", ddl, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("price", ddl, StringComparison.Ordinal);
                Assert.Contains("stamp", ddl, StringComparison.Ordinal);
                Assert.True(window.EditorArea.Active!.IsReadOnly, "The DDL opened for writing");
                window.EditorArea.Activate(sql);

                // A column the table lacks is marked; a statement is explained as a plan's tree, never run, its costliest step marked.
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                Replace(window, "SELECT nme FROM products WHERE id = 2");
                Ui.WaitFor(() => sql.Markers.Any(m => m.Message.Contains("nme", StringComparison.Ordinal)), () => $"nme marked, where the marks are {string.Join("; ", sql.Markers.Select(m => m.Message))}");
                Replace(window, "UPDATE products SET name = 'planned' WHERE id = 2");
                Ui.WaitFor(() => sql.Markers.Count == 0, () => string.Join("; ", sql.Markers.Select(m => m.Message)));
                Assert.True(window.Perform(AppActions.DatabaseExplain), "Explain Plan did not run");
                Ui.WaitFor(() => !console.Running && console.Plan is not null && console.Planned.StartsWith("UPDATE", StringComparison.Ordinal), () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.Equal("coffee", Names(kind, connection)[1]);
                Replace(window, "SELECT p.name FROM products p WHERE p.price > 1 ORDER BY p.name");
                Assert.True(window.Perform(AppActions.DatabaseExplain), "Explain Plan did not run");
                Ui.WaitFor(() => !console.Running && console.Planned.StartsWith("SELECT", StringComparison.Ordinal), () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.Contains(window.EditorArea.ActiveGroup.Console!.PlanShown, r => r.Costliest);
                if (kind == DatabaseKind.Postgres)
                {
                    Partitioned(window, sql);
                }

                // A cell written, a row deleted and one added wait as changes until Submit writes them as one.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, "products' rows");
                DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
                CellGrid grid = window.GetVisualDescendants().OfType<CellGrid>().Single(g => g.Name == "DatabaseTabResults");
                // A price that is no number is gone to at Submit, nothing asked of the server.
                Write(window, grid, (0, 2), "cheap");
                Words? unfit = data.Shown!.WhyUnfit(0, 2);
                Assert.True(unfit is not null, $"cheap fits a price of the type {data.Schema!.Columns.Single(c => c.Name == "price").Type}");
                Hearing heard = ActionWork.Hear();
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Assert.Equal((true, Refusals.UnfitAt(1, unfit!)), heard.Outcome);
                heard.Ran();
                Ui.Settle();
                Assert.True(grid.Caret == (0, 2) && data is { Reading: false, Edits.IsEmpty: false } && window.Status == Refusals.UnfitAt(1, unfit!).Shown, $"Submit left the grid at {grid.Caret}, saying {window.Status}");
                Assert.True(window.Perform(EditorActions.Undo), "Undo did not run in the table");
                Write(window, grid, (0, 1), "green tea");
                grid.Choose((2, 0), (2, 0));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Assert.True(window.Perform(AppActions.DatabaseAddRow), "Add Row did not run");
                grid.Writing!.Text = "4";
                Ui.Press(window, "ENTER");
                Assert.True(grid.BeginWriting(), "The added row's name could not be written");
                grid.Writing!.Text = "water";
                Ui.Press(window, "ENTER");
                Assert.Equal(["tea", "coffee", "milk"], Names(kind, connection));
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English, TimeSpan.FromMinutes(1));
                Assert.Equal(["green tea", "coffee", "water"], Names(kind, connection));
                // Count Matching Rows asks the server in its own SQL.
                Assert.True(window.Perform(AppActions.DatabaseTableCount), $"Count Matching Rows did not run: {window.Status}");
                Ui.WaitFor(() => data is { Reading: false } && data.Said.English == DatabaseWords.RowsCount(3).English, () => data.Said.English, TimeSpan.FromMinutes(1));
                if (kind == DatabaseKind.Postgres)
                {
                    // A commit whose trigger ends its session, so that the connection breaks in it each time: whether it was written isn't known, and the changes are kept to compare.
                    Execute(kind, connection, "CREATE FUNCTION breaks() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN PERFORM pg_terminate_backend(pg_backend_pid()); PERFORM pg_sleep(60); RETURN NULL; END'");
                    Execute(kind, connection, "CREATE CONSTRAINT TRIGGER breaks AFTER UPDATE ON products DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION breaks()");
                    Write(window, grid, (0, 1), "unknown");
                    Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                    Ui.WaitFor(() => !data.Reading, () => data.Said.English, TimeSpan.FromMinutes(1));
                    Assert.StartsWith(DatabaseWords.WriteUnknown("false", Words.Verbatim("|")).English.Split('|')[0], data.Said.English, StringComparison.Ordinal);
                    Assert.False(data.Edits.IsEmpty, "The changes not known to be written are gone, with nothing to compare");
                    Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                    Execute(kind, connection, "DROP TRIGGER breaks ON products");
                }

                // A console in manual commit holds its transaction until Commit or Rollback.
                window.EditorArea.Activate(sql);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleCommit").SelectedIndex = 1;
                Run(window, "UPDATE products SET name = 'oolong' WHERE id = 1");
                Assert.True(console.InTransaction, console.Said.English);
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                Assert.Equal(["green tea", "coffee", "water"], Names(kind, connection));
                Run(window, "UPDATE products SET name = 'oolong' WHERE id = 1");
                Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                Assert.Equal(["oolong", "coffee", "water"], Names(kind, connection));
                if (kind == DatabaseKind.SqlServer)
                {
                    // A BEGIN TRAN in a batch is counted inside the console's transaction, and Commit writes what both hold.
                    Run(window, "BEGIN TRAN UPDATE products SET name = 'matcha' WHERE id = 1");
                    Assert.True(console.InTransaction, console.Said.English);
                    Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                    Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                    Assert.Equal(["matcha", "coffee", "water"], Names(kind, connection));
                    Execute(kind, connection, "UPDATE products SET name = 'oolong' WHERE id = 1");
                }
                // A change of schema commits by itself in MySQL alone; what follows it can be taken back in every one.
                Replace(window, "CREATE TABLE seen (id int); UPDATE products SET name = 'lost' WHERE id = 2");
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                Ui.WaitFor(() => !console.Running && console.Results.Count > 0 && console.InTransaction, () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(console.Results.All(r => r.Error is null), console.Said.English);
                Words committed = DatabaseWords.EndedInRun(Words.Verbatim(string.Empty), "schema", 1, kind.Engine.Title);
                Assert.True(console.Said.English.Contains(committed.English, StringComparison.Ordinal) == (kind == DatabaseKind.MySql), console.Said.English);
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                Assert.Equal(["oolong", "coffee", "water"], Names(kind, connection));
                if (kind == DatabaseKind.MySql)
                {
                    // It commits before a change of schema that then fails too, but not before one it can't read.
                    Replace(window, "UPDATE products SET name = 'still water' WHERE id = 4; CREATE TABLE seen (id int)");
                    Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                    Ui.WaitFor(() => !console.Running && console.Results.Count == 2, () => console.Said.English, TimeSpan.FromMinutes(1));
                    Assert.True(console.Results[1].Error is not null && !console.InTransaction, console.Said.English);
                    Assert.Contains(committed.English, console.Said.English, StringComparison.Ordinal);
                    Run(window, "UPDATE products SET name = 'lost' WHERE id = 2");
                    Run(window, "CREATE TABLE (");
                    Assert.True(console.Results[0].Error is not null && console.InTransaction, console.Said.English);
                    Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                    Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                    Assert.Equal(["oolong", "coffee", "still water"], Names(kind, connection));
                    Execute(kind, connection, "UPDATE products SET name = 'water' WHERE id = 4");
                    // The person's own savepoints, and a routine's, take back what follows them alone: the transaction goes on.
                    Execute(kind, connection, "CREATE PROCEDURE step_back() BEGIN SAVEPOINT own; UPDATE products SET price = 0 WHERE id = 1; ROLLBACK TO own; END");
                    Replace(window, "UPDATE products SET name = 'decaf' WHERE id = 2; SAVEPOINT a; UPDATE products SET name = 'lost' WHERE id = 4; ROLLBACK TO a; CALL step_back()");
                    Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                    Ui.WaitFor(() => !console.Running && console.Results.Count == 5, () => console.Said.English, TimeSpan.FromMinutes(1));
                    Assert.True(console.Results.All(r => r.Error is null) && console.InTransaction, console.Said.English);
                    Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                    Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                    Assert.Equal(["oolong", "decaf", "water"], Names(kind, connection));
                    Execute(kind, connection, "UPDATE products SET name = 'coffee' WHERE id = 2");
                    Execute(kind, connection, "DROP PROCEDURE step_back");
                    Execute(kind, connection, "DROP TABLE seen");
                }
                if (kind == DatabaseKind.Postgres)
                {
                    // It rolls back a commit after an error without a word, which is never said to have committed.
                    Run(window, "UPDATE products SET name = 'lost' WHERE id = 2");
                    Run(window, "SELECT nothing FROM products");
                    Assert.NotNull(console.Results[0].Error);
                    Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                    Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                    Assert.NotEqual(DatabaseWords.Committed(1, 1).English, console.Said.English);
                    Assert.Equal(["oolong", "coffee", "water"], Names(kind, connection));
                }
                else
                {
                    LoseADeadlock(window, console, kind, connection);
                    Assert.Equal(["oolong", "coffee", "water"], Names(kind, connection));
                }
                window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleCommit").SelectedIndex = 0;

                // The table exports as CSV read from the server; its rows copied as inserts and pasted into the console write them again.
                List<string> told = [];
                window.Actions.Work.Told += (_, outcome) => told.Add(outcome.Said.Shown);
                ListBox tree = window.DatabaseExplorer.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products"));
                Ui.ChooseFromMenu(tree, "Export Data…");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseExportDialog>().Any(d => d.IsVisible), "the export dialog");
                DatabaseExportDialog export = window.OwnedWindows.OfType<DatabaseExportDialog>().Single(d => d.IsVisible);
                string exported = Path.Combine(folder, "products.csv");
                export.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportFile").Text = exported;
                Ui.ClickButton(export, "Export");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 3 rows", StringComparison.Ordinal)), () => string.Join("; ", told), TimeSpan.FromMinutes(1));
                Assert.Equal("id,name,price\r\n1,oolong,2.50\r\n2,coffee,3.50\r\n4,water,\r\n", File.ReadAllText(exported));
                window.EditorArea.Activate(data.Document);
                Ui.Await(data.ReadAgainAsync(), "products read again since the console changed them");
                CellGrid shown = window.GetVisualDescendants().OfType<CellGrid>().Single(g => g.Name == "DatabaseTabResults");
                shown.Focus();
                shown.Choose((0, 0), (2, 2));
                shown.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
                Ui.Settle();
                Ui.Choose(shown.Menu, "Copy As", "SQL Inserts");
                Ui.WaitFor(() => Ui.Clipboard(window)?.Contains("'water', NULL);", StringComparison.Ordinal) == true, () => Ui.Clipboard(window) ?? "nothing on the clipboard");
                Execute(kind, connection, "DELETE FROM products");
                window.EditorArea.Activate(sql);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                editor.Focus();
                editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
                Assert.True(window.Perform(EditorActions.Paste), "Paste did not run in the console");
                Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("INSERT INTO", StringComparison.Ordinal), () => editor.Document.Snapshot.ToString());
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                Ui.WaitFor(() => !console.Running && console.Results.Count > 0, () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(console.Results.All(r => r.Error is null), console.Said.English);
                Assert.Equal(["oolong", "coffee", "water"], Names(kind, connection));

                // A CSV imports into a new table typed from its rows; a row its column's type refuses writes none of the next file.
                File.WriteAllText(Path.Combine(folder, "items.csv"), "code,qty,price,made\nA1,3,2.5,2024-05-01\nB2,12,10,2024-06-30\n");
                // PostgreSQL's numeric takes any price, so its server refuses the third row's qty; the others' decimal(3,1) the second's price.
                File.WriteAllText(Path.Combine(folder, "bad.csv"), "code,qty,price,made\nC3,7,1,2024-01-01\nD4,8,1234.5,2024-01-01\nE5,many,1,2024-01-01\n");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.First(r => r.Kind == DatabaseNodeKind.Group && r.Title == "Tables"));
                Ui.ChooseFromMenu(tree, "Import Data…");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseImportDialog>().Any(d => d.IsVisible), () => window.Database.Said.English, TimeSpan.FromMinutes(1));
                DatabaseImportDialog import = window.OwnedWindows.OfType<DatabaseImportDialog>().Single(d => d.IsVisible);
                import.File = Path.Combine(folder, "items.csv");
                Ui.WaitFor(() => !import.IsReading && import.Columns.Count == 4, () => import.Problem);
                Ui.ClickButton(import, "Import");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Imported 2 rows of items.csv into the new table", StringComparison.Ordinal)), () => string.Join("; ", told), TimeSpan.FromMinutes(1));
                Ui.WaitFor(() => window.DatabaseExplorer.Rows.Any(r => r.Kind == DatabaseNodeKind.Table && r.Title == "items"), "the new table in the tree");
                Assert.Equal("15", Said(kind, connection, "SELECT SUM(qty) FROM items"));
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "items"));
                Ui.ChooseFromMenu(tree, "Import Data…");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseImportDialog>().Any(d => d.IsVisible), () => window.Database.Said.English, TimeSpan.FromMinutes(1));
                import = window.OwnedWindows.OfType<DatabaseImportDialog>().Single(d => d.IsVisible);
                import.File = Path.Combine(folder, "bad.csv");
                Ui.WaitFor(() => !import.IsReading && import.Columns.Count == 4 && import.Columns.All(c => c.Into is not null), () => import.Problem);
                Ui.ClickButton(import, "Import");
                // The third row's qty is asked about first; written as it is, each server refuses a row of its own.
                Ui.WaitFor(() => import.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), () => $"the question about a row that doesn't fit: {import.Problem}", TimeSpan.FromMinutes(1));
                Ui.ClickButton(import.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible), DatabaseWords.WriteAsTheyAre(1).Shown);
                string refused = $"Row {(kind == DatabaseKind.Postgres ? 3 : 2).ToString(CultureInfo.InvariantCulture)} of bad.csv was refused, so nothing was written: ";
                Ui.WaitFor(() => told.Any(t => t.StartsWith(refused, StringComparison.Ordinal)), () => string.Join("; ", told), TimeSpan.FromMinutes(1));
                Assert.Equal("2", Said(kind, connection, "SELECT COUNT(*) FROM items"));

                // A production connection asks before an UPDATE; a read-only one still reads, through the server's own read-only session.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseProduction), "Production Connection did not run");
                Replace(window, "UPDATE products SET name = 'sencha' WHERE id = 1");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the production question");
                Ui.ClickButton(window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible), "Run");
                Ui.WaitFor(() => !console.Running && console.Results is [{ Statement: var ran }] && ran.StartsWith("UPDATE", StringComparison.Ordinal), () => console.Said.English);
                Assert.Equal(["sencha", "coffee", "water"], Names(kind, connection));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                // MySQL's string escaping a quote by a backslash reads too, its session in the usual mode as it runs.
                Run(window, kind == DatabaseKind.MySql ? "SELECT name FROM products WHERE id = 2 AND name <> 'it\\'s'" : "SELECT name FROM products WHERE id = 2");
                Assert.True(console.Results is [{ Error: null }], console.Said.English);
                Assert.Equal("coffee", console.Results[0].Sets[0].Cell(0, 0));

                // A connection made by hand reaches "db" through the bastion, its host key trusted once, its SSL verified.
                Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                T Field<T>(string field) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == field);
                Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)kind;
                Field<TextBox>("DatabaseConnectionName").Text = "Direct";
                Field<TextBox>("DatabaseHost").Text = "db";
                Field<TextBox>("DatabaseName").Text = "shop";
                Field<TextBox>("DatabaseUser").Text = kind switch { DatabaseKind.Postgres => "postgres", DatabaseKind.MySql => "root", _ => "sa" };
                Field<TextBox>("DatabasePassword").Text = Password;
                Field<ComboBox>("DatabaseSsl").SelectedIndex = (int)(kind == DatabaseKind.SqlServer ? SslChoice.VerifyAuthority : SslChoice.VerifyHost);
                Field<TextBox>("DatabaseSslCertificate").Text = Path.Combine(certificates, kind == DatabaseKind.SqlServer ? "server.crt" : "ca.crt");
                Field<CheckBox>("DatabaseSshTunnel").IsChecked = true;
                Field<TextBox>("DatabaseSshHost").Text = "127.0.0.1";
                Field<NumericUpDown>("DatabaseSshPort").Value = bastion;
                Field<TextBox>("DatabaseSshUser").Text = "passenger";
                if (kind == DatabaseKind.Postgres)
                {
                    // The key locked by a passphrase as ssh-keygen locks one, the agent holding it unlocked since before.
                    ChildResult locked = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("ssh-keygen", ["-p", "-q", "-P", string.Empty, "-N", SshPassword, "-f", keyFile]))),
                        "ssh-keygen's lock of the test's key");
                    Assert.True(locked.Succeeded, $"ssh-keygen did not lock the key: {locked.Error}");
                    Field<TextBox>("DatabaseSshKey").Text = keyFile;
                }
                Field<TextBox>("DatabaseSshPassword").Text = SshPassword;
                Ui.ClickButton(dialog, "Test Connection");
                Ui.WaitFor(() => dialog.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible) || !dialog.IsVisible,
                    () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the host key's question", TimeSpan.FromMinutes(1));
                ConfirmDialog trust = dialog.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
                Assert.Contains("SHA256:", string.Join(" ", trust.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)), StringComparison.Ordinal);
                Ui.ClickButton(trust, "Trust");
                Ui.WaitFor(() => Field<Button>("DatabaseConnectionTest").IsEnabled,
                    () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the connection test finished", TimeSpan.FromMinutes(1));
                Assert.True(dialog.IsVisible, "Testing the new SSH password closed the connection dialog");
                Assert.False(Field<TextBlock>("DatabaseConnectionError").IsVisible,
                    Field<TextBlock>("DatabaseConnectionError").Text ?? "Testing the new SSH password failed");
                Assert.Equal(DatabaseWords.ConnectedTo("Direct").Shown, Ui.WordsOf(Field<TextBlock>("DatabaseConnectionProgress")));
                Assert.DoesNotContain(window.Database.Sources, source => source.Name == "Direct");
                // The host key trusted for the test is not asked about again.
                Ui.ClickButton(dialog, "Connect");
                Ui.WaitFor(() => !dialog.IsVisible && window.Database.Sources.Any(s => s.Name == "Direct"), () => window.Database.Said.English);
                DatabaseSource direct = window.Database.Sources.Single(s => s.Name == "Direct");
                Assert.StartsWith("SHA256:", Assert.Single(direct.Tunnel!.HostKeys).Fingerprint, StringComparison.Ordinal);
                Assert.Equal(SshPassword, SystemCredentials.Read(DatabaseController.CredentialService, direct.TunnelAccount));
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == direct.Id));

                // Its settings opened again test it by the secrets kept, and by a password typed over the one kept.
                Assert.True(window.Perform(AppActions.DatabaseConnectionEdit), "Edit Database Connection did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "Direct's settings");
                dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                Ui.ClickButton(dialog, "Test Connection");
                Ui.WaitFor(() => Field<Button>("DatabaseConnectionTest").IsEnabled, "Direct tested as kept", TimeSpan.FromMinutes(1));
                Assert.False(Field<TextBlock>("DatabaseConnectionError").IsVisible, $"Direct was not tested by the secrets kept: {Field<TextBlock>("DatabaseConnectionError").Text}");
                Field<TextBox>("DatabasePassword").Text = "not the password";
                Ui.ClickButton(dialog, "Test Connection");
                Ui.WaitFor(() => Field<Button>("DatabaseConnectionTest").IsEnabled, "Direct tested by another password", TimeSpan.FromMinutes(1));
                Assert.True(Field<TextBlock>("DatabaseConnectionError").IsVisible, "Direct was tested by the password kept, not the one typed");
                Ui.ClickButton(dialog, "Cancel");
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } opened && opened != console, "a console of the connection through the bastion");
                SqlConsole through = window.EditorArea.ActiveGroup.Console!.Console!;
                Replace(window, kind switch
                {
                    DatabaseKind.Postgres => "SELECT CASE WHEN ssl THEN 'encrypted' ELSE 'plain' END FROM pg_stat_ssl WHERE pid = pg_backend_pid()",
                    DatabaseKind.MySql => $"SELECT CASE WHEN LENGTH(VARIABLE_VALUE) > 0 THEN 'encrypted' ELSE 'plain' END FROM {SessionStatus(image)} WHERE VARIABLE_NAME = 'Ssl_cipher'",
                    _ => "SELECT CASE WHEN encrypt_option = 'TRUE' THEN 'encrypted' ELSE 'plain' END FROM sys.dm_exec_connections WHERE session_id = @@SPID",
                });
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => !through.Running && through.Results.Count == 1, () => through.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(through.Results[0].Error is null, $"{through.Said}, running {through.Results[0].Statement}");
                Assert.Equal("encrypted", through.Results[0].Sets[0].Cell(0, 0));
                Assert.DoesNotContain(SshPassword, through.Said.English, StringComparison.Ordinal);

                // Disconnected, an agent's read opens the tunnel again itself, the key's passphrase or the password from the system's store.
                window.Database.Disconnect(direct);
                object read = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Direct", sql: "SELECT name FROM products WHERE id = 2"),
                    "an agent's query through the tunnel", TimeSpan.FromMinutes(1));
                Passenger.App.Mcp.DatabaseQueryResult answer = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(read));
                Assert.True(answer.Error is null, $"An agent's query through the tunnel failed: {answer.Error}");
                Assert.Equal("coffee", answer.Sets[0].Rows[0][0]);

                // A second window on the folder, its agent reading through the tunnel, closed mid-statement leaves this one the tunnel.
                if (kind == DatabaseKind.Postgres)
                {
                    tunnelled = direct.Id;
                    int tunnels = SshTunnels.Opened;
                    MainWindow other = Ui.Keeping(folder, state);
                    try
                    {
                        other.ShowToolWindow(ToolWindowIds.Database);
                        Ui.WaitFor(() => other.Database.Discovered && !other.Database.Busy && other.Database.Find(direct.Id) is not null, () => other.Database.Said.English);
                        object near = Ui.Await(new Passenger.App.Mcp.PassengerTools(other).Database(connection: "Direct", sql: "SELECT name FROM products WHERE id = 2"),
                            "the second window's agent's query through the tunnel", TimeSpan.FromMinutes(1));
                        Assert.Equal("coffee", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(near)).Sets[0].Rows[0][0]);
                        window.EditorArea.Activate(window.EditorArea.TabDocuments.Single(d => d.Name == "Direct.sql"));
                        Replace(window, "SELECT pg_sleep(10)");
                        Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                        // Pumped, not settled: a settled wait would wait for the statement itself to end.
                        Ui.PumpUntil(() => through.Running && Said(kind, connection, "SELECT COUNT(*) FROM pg_stat_activity WHERE query = 'SELECT pg_sleep(10)'") == "1",
                            "SELECT pg_sleep(10) running on the server through the tunnel", TimeSpan.FromSeconds(30));
                    }
                    finally
                    {
                        other.Close();
                    }
                    Ui.WaitFor(() => !through.Running, () => through.Said.English, TimeSpan.FromMinutes(1));
                    Assert.True(through.Results is [{ Error: null }], $"The statement running through the tunnel as the second window closed failed: {through.Said}");
                    window.EditorArea.CodeEditor.Focus();
                    Run(window, "SELECT name FROM products WHERE id = 2");
                    Assert.True(through.Results is [{ Error: null }] && through.Results[0].Sets[0].Cell(0, 0) == "coffee", $"The statement after the second window closed failed: {through.Said}");
                    Assert.True(SshTunnels.Opened == tunnels && SshTunnels.Holds(direct.Id),
                        $"The second window's close left {SshTunnels.Opened - tunnels} tunnels opened since and {(SshTunnels.Holds(direct.Id) ? "one" : "none")} open, where the first served both windows");
                }

                // A found connection takes a client certificate and a tunnel to "inner", ~/.ssh/config's bastion behind its jump host, its files untouched.
                string written = File.ReadAllText(Path.Combine(folder, "appsettings.json"));
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Behind"));
                Assert.True(window.Perform(AppActions.DatabaseConnectionEdit), "Edit Database Connection did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the found connection's settings");
                dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                Assert.False(Field<TextBox>("DatabaseHost").IsEffectivelyVisible, "A found connection's host was offered for changing");
                Field<ComboBox>("DatabaseSsl").SelectedIndex = (int)(kind == DatabaseKind.SqlServer ? SslChoice.VerifyAuthority : SslChoice.VerifyHost);
                Field<TextBox>("DatabaseSslCertificate").Text = Path.Combine(certificates, kind == DatabaseKind.SqlServer ? "server.crt" : "ca.crt");
                if (DatabaseSsl.TakesClientCertificate(kind))
                {
                    Field<TextBox>("DatabaseSslClientCertificate").Text = Path.Combine(certificates, "client.crt");
                    Field<TextBox>("DatabaseSslClientKey").Text = Path.Combine(certificates, "client.key");
                    Field<TextBox>("DatabaseSslKeyPassword").Text = ClientKeyPassword;
                }
                Field<CheckBox>("DatabaseSshTunnel").IsChecked = true;
                Field<TextBox>("DatabaseSshHost").Text = "inner";
                Ui.ClickButton(dialog, "Save and Connect");
                Ui.WaitFor(() => dialog.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible) || !dialog.IsVisible,
                    () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the inner bastion's host key's question", TimeSpan.FromMinutes(1));
                trust = dialog.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
                Assert.Contains("bastion:2222 gives", string.Join(" ", trust.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)), StringComparison.Ordinal);
                Ui.ClickButton(trust, "Trust");
                Ui.WaitFor(() => !dialog.IsVisible, () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the settings kept", TimeSpan.FromMinutes(1));
                DatabaseSource behind = window.Database.Sources.Single(s => s.Name == "Behind");
                Assert.NotNull(behind.Found);
                Assert.Equal(["bastion"], behind.Tunnel!.HostKeys.Select(k => k.Host));
                Assert.Equal(written, File.ReadAllText(Path.Combine(folder, "appsettings.json")));
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Behind"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } opened && opened != console && opened != through, "a console of the found connection");
                SqlConsole jumped = window.EditorArea.ActiveGroup.Console!.Console!;
                Replace(window, kind switch
                {
                    DatabaseKind.Postgres => "SELECT CASE WHEN s.ssl THEN 'encrypted' ELSE 'plain' END || ' as ' || current_user FROM pg_stat_ssl s WHERE s.pid = pg_backend_pid()",
                    DatabaseKind.MySql => "SELECT CONCAT(CASE WHEN LENGTH(VARIABLE_VALUE) > 0 THEN 'encrypted' ELSE 'plain' END, ' as ', SUBSTRING_INDEX(CURRENT_USER(), '@', 1)) "
                        + $"FROM {SessionStatus(image)} WHERE VARIABLE_NAME = 'Ssl_cipher'",
                    _ => "SELECT CASE WHEN encrypt_option = 'TRUE' THEN 'encrypted' ELSE 'plain' END + ' as ' + SUSER_NAME() FROM sys.dm_exec_connections WHERE session_id = @@SPID",
                });
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => !jumped.Running && jumped.Results.Count == 1, () => jumped.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(jumped.Results[0].Error is null, $"{jumped.Said}, running {jumped.Results[0].Statement}");
                Assert.Equal(kind == DatabaseKind.SqlServer ? "encrypted as sa" : "encrypted as certified", jumped.Results[0].Sets[0].Cell(0, 0));

                // A tunnel through ssh's ProxyCommand, its port from the system's file under a Match exec, reaches the server too.
                Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)kind;
                Field<TextBox>("DatabaseConnectionName").Text = "Proxied";
                Field<TextBox>("DatabaseHost").Text = "db";
                Field<TextBox>("DatabaseName").Text = "shop";
                Field<TextBox>("DatabaseUser").Text = kind switch { DatabaseKind.Postgres => "postgres", DatabaseKind.MySql => "root", _ => "sa" };
                Field<TextBox>("DatabasePassword").Text = Password;
                Field<ComboBox>("DatabaseSsl").SelectedIndex = (int)SslChoice.Required;
                Field<CheckBox>("DatabaseSshTunnel").IsChecked = true;
                Field<TextBox>("DatabaseSshHost").Text = "proxied";
                Ui.ClickButton(dialog, "Connect");
                Ui.WaitFor(() => dialog.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible) || !dialog.IsVisible,
                    () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the proxied bastion's host key's question", TimeSpan.FromMinutes(1));
                trust = dialog.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
                Assert.Contains("bastion:2222 gives", string.Join(" ", trust.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)), StringComparison.Ordinal);
                Ui.ClickButton(trust, "Trust");
                Ui.WaitFor(() => !dialog.IsVisible, () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the proxied connection kept", TimeSpan.FromMinutes(1));
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Proxied"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } opened && opened != jumped && opened != through && opened != console, "a console of the proxied connection");
                SqlConsole proxied = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "SELECT name FROM products WHERE id = 2");
                Assert.True(proxied.Results is [{ Error: null }], proxied.Said.English);
                Assert.Equal("coffee", proxied.Results[0].Sets[0].Cell(0, 0));
                window.EditorArea.Activate(window.EditorArea.TabDocuments.Single(d => d.Name == "Behind.sql"));

                // Stop Statement ends a statement through the tunnel on the server, well before it would have ended itself.
                (string sleeping, string running) = kind switch
                {
                    DatabaseKind.Postgres => ("SELECT pg_sleep(120)", "SELECT COUNT(*) FROM pg_stat_activity WHERE query = 'SELECT pg_sleep(120)'"),
                    DatabaseKind.MySql => ("SELECT SLEEP(120)", "SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE INFO = 'SELECT SLEEP(120)'"),
                    _ => ("WAITFOR DELAY '00:02:00'", "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE wait_type = 'WAITFOR'"),
                };
                Replace(window, sleeping);
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                // Pumped, not settled: a settled wait would wait for the statement itself to end.
                Ui.PumpUntil(() => jumped.Running && Said(kind, connection, running) == "1", $"{sleeping} running on the server", TimeSpan.FromSeconds(30));
                Assert.True(window.Perform(AppActions.DatabaseRunStop), "Stop Statement did not run");
                Ui.PumpUntil(() => !jumped.Running && Said(kind, connection, running) == "0", $"{sleeping} stopped on the server", TimeSpan.FromSeconds(20));
                Assert.Equal("Stopped.", jumped.Said.English);

                // The diagram draws tables and foreign keys, zooms, keeps a box where it was dragged, opens a table, and reads again.
                Execute(kind, connection, "CREATE TABLE orders (id int PRIMARY KEY, product_id int, qty int NOT NULL, FOREIGN KEY (product_id) REFERENCES products(id))");
                SchemaDiagramTab diagram = Diagram(window);
                DiagramCanvas canvas = diagram.Shown!;
                Assert.Subset(canvas.Panel.Boxes.Select(b => b.Table.Name).ToHashSet(), new HashSet<string> { "products", "orders", "items" });
                Assert.Contains(canvas.Panel.Lines, l => l.From == "orders" && l.To == "products");
                Assert.True(canvas.Panel.Boxes.Single(b => b.Table.Name == "orders").X > canvas.Panel.Boxes.Single(b => b.Table.Name == "products").X, "orders stands right of products, which it refers to");
                canvas.ZoomIn();
                Assert.True(canvas.Zoom > 1, $"Zoom In left the diagram at {canvas.Zoom}");
                canvas.ActualSize();
                Ui.Settle();
                Rect title = canvas.Shown("orders")!.Value;
                Point grabbed = canvas.TranslatePoint(new Point(title.X + 30, title.Y + 10), window)!.Value;
                Ui.Drag(window, grabbed, grabbed + new Vector(40, 120));
                Ui.Settle();
                Assert.True(canvas.Places.TryGetValue("orders", out (double X, double Y) left), "The orders box dragged was not kept where it was left");
                DiagramBox laid = canvas.Panel.Boxes.Single(b => b.Table.Name == "orders");
                Assert.True((title.X + 40, title.Y + 120) == (laid.X + canvas.Offset.X, laid.Y + canvas.Offset.Y),
                    $"The orders box stands at {laid} with the diagram at {canvas.Offset} × {canvas.Zoom}, dragged from {title} to be left at {left}");
                Assert.Equal(laid.X, canvas.Panel.Lines.Single(l => l.From == "orders").Points[0].X);
                window.EditorArea.Close(diagram.Document);
                diagram = Diagram(window);
                Assert.Equal(left, (diagram.Shown!.Panel.Boxes.Single(b => b.Table.Name == "orders").X, diagram.Shown.Panel.Boxes.Single(b => b.Table.Name == "orders").Y));
                diagram.Shown.Chosen = "orders";
                diagram.Shown.Focus();
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Table.Name: "orders" }, () => window.Database.Said.English);
                window.EditorArea.Activate(diagram.Document);
                Execute(kind, connection, "CREATE TABLE shipments (id int PRIMARY KEY, order_id int, FOREIGN KEY (order_id) REFERENCES orders(id))");
                Ui.Click(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DatabaseDiagramReadAgain"));
                Ui.WaitFor(() => diagram.Shown.Panel.Boxes.Any(b => b.Table.Name == "shipments"), () => window.Database.Said.English);
                Assert.Contains(diagram.Shown.Panel.Lines, l => l.From == "shipments" && l.To == "orders");

                // A second schema compared with it takes the script that makes it the same, objects, keys and defaults too, and is.
                if (image != MySqlImage)
                {
                    Execute(kind, connection, "CREATE SEQUENCE invoice_numbers START WITH 1000");
                }
                Execute(kind, connection, kind switch
                {
                    DatabaseKind.Postgres => "CREATE FUNCTION add_one(x int) RETURNS int LANGUAGE sql AS 'SELECT x + 1'",
                    DatabaseKind.MySql => "CREATE FUNCTION add_one(x int) RETURNS int DETERMINISTIC RETURN x + 1",
                    _ => "CREATE FUNCTION add_one(@x int) RETURNS int AS BEGIN RETURN @x + 1 END",
                });
                Execute(kind, connection, "CREATE TABLE notes (id int NOT NULL, code varchar(10) NOT NULL, flag int DEFAULT 0 NOT NULL, PRIMARY KEY (id))");
                Execute(kind, target, "CREATE TABLE notes (id int NOT NULL, code varchar(10) NOT NULL, flag int DEFAULT 1 NOT NULL, PRIMARY KEY (code))");
                if (kind != DatabaseKind.MySql)
                {
                    // A foreign key to another schema's table, and indexes of a predicate and of an expression, as the source has them.
                    foreach (string on in (string[])[connection, target])
                    {
                        Execute(kind, on, "CREATE SCHEMA shared");
                        Execute(kind, on, "CREATE TABLE shared.customers (id int PRIMARY KEY)");
                    }
                    Execute(kind, connection, "CREATE TABLE invoices (id int PRIMARY KEY, customer_id int, FOREIGN KEY (customer_id) REFERENCES shared.customers(id))");
                    Execute(kind, connection, "CREATE UNIQUE INDEX notes_open ON notes (code) WHERE flag = 0");
                    if (kind == DatabaseKind.Postgres)
                    {
                        Execute(kind, connection, "CREATE INDEX notes_lower ON notes (lower(code))");
                    }
                }
                else if (image == MySqlImage)
                {
                    Execute(kind, connection, "CREATE INDEX notes_lower ON notes ((lower(code)))");
                }
                List<DatabaseSource> kinds = [.. window.Database.Sources.Where(s => s.Kind == kind)];
                SchemaCompareDialog compare = CompareWith(window, kinds.FindIndex(s => s.Name == "Target"));
                Ui.ClickButton(compare, "Compare");
                Ui.WaitFor(() => !window.Database.Busy && window.EditorArea.Active?.Name == "Target.sql" && window.EditorArea.CodeEditor.Document.Snapshot.ToString().Contains("-- Makes", StringComparison.Ordinal),
                    () => window.Database.Said.English, TimeSpan.FromMinutes(1));
                string script = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
                foreach (string made in (string[])["orders", "items", "price", "legacy", "cheap", "note", .. image == MySqlImage ? [] : (string[])["invoice_numbers"], "add_one",
                    "stamp", "PRIMARY KEY", "flag"])
                {
                    Assert.Contains(made, script, StringComparison.Ordinal);
                }
                Assert.True(image != MySqlImage || script.Split('\n').Any(l => l.Contains("notes_lower", StringComparison.Ordinal) && l.Contains("(lower(", StringComparison.Ordinal)),
                    $"MySQL's functional key part was made otherwise: {string.Join("\n", script.Split('\n').Where(l => l.Contains("notes_", StringComparison.Ordinal)))}");
                if (kind != DatabaseKind.MySql)
                {
                    string[] lines = script.Split('\n');
                    Assert.Contains($"REFERENCES {SqlText.QuotedName(kind, "shared")}.{SqlText.QuotedName(kind, "customers")}", script, StringComparison.Ordinal);
                    Assert.Contains(lines, l => l.Contains("notes_open", StringComparison.Ordinal) && l.Contains("WHERE", StringComparison.Ordinal));
                    Assert.True(kind != DatabaseKind.Postgres || lines.Any(l => l.Contains("notes_lower", StringComparison.Ordinal) && l.Contains("lower(", StringComparison.Ordinal)),
                        $"The expression's index was made otherwise: {string.Join("\n", lines.Where(l => l.Contains("notes_", StringComparison.Ordinal)))}");
                }
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the target's console");
                SqlConsole applying = window.EditorArea.ActiveGroup.Console!.Console!;
                // The console's checks read the script's earlier statements as the schema they leave: only a name none makes is marked.
                Passenger.App.Workspace.OpenDocument checking = window.EditorArea.Active!;
                CodeEditor writing = window.EditorArea.CodeEditor;
                writing.Select(new TextRange(script.Length, script.Length));
                window.KeyTextInput("\nSELECT nope FROM products;");
                Ui.WaitFor(() => checking.Markers.Any(m => m.Message.Contains("nope", StringComparison.Ordinal)),
                    () => $"nope marked, where the marks are {string.Join("; ", checking.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
                Assert.True(checking.Markers.All(m => m.Message.Contains("nope", StringComparison.Ordinal)),
                    $"The script's own names were marked: {string.Join("; ", checking.Markers.Select(m => $"{m.Message} at {m.Range.Start}"))} in {checking.Text.Snapshot}");
                writing.Select(new TextRange(script.Length, writing.Document.Snapshot.Length));
                Ui.Press(window, "BACKSPACE");
                writing.Select(new TextRange(0, writing.Document.Snapshot.Length));
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run the script");
                Ui.WaitFor(() => !applying.Running && applying.Results.Count > 0, () => applying.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(applying.Results.All(r => r.Error is null), $"{applying.Said} running {applying.Results.LastOrDefault()?.Statement}");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                compare = CompareWith(window, kinds.FindIndex(s => s.Name == "Target"));
                Ui.ClickButton(compare, "Compare");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Said.English.Contains("holds the same", StringComparison.Ordinal), () => window.Database.Said.English, TimeSpan.FromMinutes(1));

                // A name goes bare in the session's own schema alone, however many tables another holds (MySQL's catalog is one database's).
                if (kind != DatabaseKind.MySql)
                {
                    Execute(kind, connection, "CREATE SCHEMA other");
                    foreach (string table in (string[])["products", .. Enumerable.Range(0, 12).Select(i => $"t{i.ToString(CultureInfo.InvariantCulture)}")])
                    {
                        Execute(kind, connection, $"CREATE TABLE other.{table} (id int)");
                    }
                    window.EditorArea.Activate(sql);
                    Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                    window.EditorArea.CodeEditor.Focus();
                    Run(window, "SELECT 1");
                    string own = kind == DatabaseKind.Postgres ? "public" : "dbo";
                    foreach ((string wanted, string inserted) in (ReadOnlySpan<(string, string)>)[(own, "products"), ("other", "other.products")])
                    {
                        Replace(window, "SELECT * FROM ");
                        window.EditorArea.CodeEditor.Selections = SelectionSet.Single("SELECT * FROM ".Length);
                        window.KeyTextInput("p");
                        Ui.WaitFor(() => window.Assist.CompletionDetails.Count(d => d.Label == "products") == 2,
                            () => $"both schemas' products after {window.EditorArea.CodeEditor.Document.Snapshot} in {window.EditorArea.Active?.Name}, where the list shows "
                                + string.Join(", ", window.Assist.CompletionDetails.Take(8)), TimeSpan.FromMinutes(1));
                        int at = window.Assist.CompletionDetails.ToList().FindIndex(d => d.Label == "products" && d.Detail == wanted);
                        for (int down = 0; down < at; down++)
                        {
                            Ui.Press(window, "DOWN");
                        }
                        Ui.Press(window, "ENTER");
                        Assert.Equal($"SELECT * FROM {inserted}", window.EditorArea.CodeEditor.Document.Snapshot.ToString());
                    }
                }
                if (kind == DatabaseKind.SqlServer)
                {
                    Assert.SkipUnless(vectors, $"The engine lacks {SqlServerVectorsImage}, which this test never pulls, so the vectors' step was not run: pull it to run it");
                    // SQL Server 2022 makes room for 2025's server, which the vectors are read from.
                    Docker.Remove(name);
                    Docker.Run(["run", "-d", "--name", second, "--label", Docker.RunLabel, "-p", $"127.0.0.1::{port}", .. environment.SelectMany(e => new[] { "-e", e }), SqlServerVectorsImage]);
                    Vectors(window, $"Server=127.0.0.1,{Published(second, port)};Initial Catalog=lab;User ID=sa;Password={Password};TrustServerCertificate=True", second, folder, told, tree);
                }
            }
            finally
            {
                window.Close();
            }
            Assert.False(SshTunnels.Holds(tunnelled), "The connection's tunnel was still open once the last window on it closed");
        }
        finally
        {
            Environment.SetEnvironmentVariable(SshFiles.HomeVariable, runsSshHome);
            if (agent is not null)
            {
                ChildProcesses.Kill(agent);
                agent.Dispose();
            }
            File.Delete(agentSocket);
            Docker.Remove(name, ssh, inner, second);
            Docker.Ask(["network", "rm", name]);
        }
    }

    /// <summary>A SQL Server database under Turkish_CI_AS, which distinguishes i from I even without case sensitivity, so
    /// opening a listed table needs the exact names of SQL Server's catalog views and their columns; and a table of
    /// geography, geometry and hierarchyid, whose values SqlClient reads only through an assembly DB Deck doesn't carry.</summary>
    [AvaloniaFact]
    public void A_SQL_Server_table_under_Turkish_CI_AS_takes_an_edit_and_its_geography_geometry_and_hierarchyid_read_as_text()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(Docker.Said("image", "inspect", SqlServerImage) is null, $"The engine lacks {SqlServerImage}, which this test never pulls: pull it to run the test");
        const DatabaseKind Kind = DatabaseKind.SqlServer;
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbturkish";
        try
        {
            Docker.Run("run", "-d", "--pull=never", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::1433",
                "-e", "ACCEPT_EULA=Y", "-e", "MSSQL_SA_PASSWORD=" + Password, SqlServerImage);
            string connection = $"Server=127.0.0.1,{Published(name, 1433)};Initial Catalog=shop;User ID=sa;Password={Password};TrustServerCertificate=True";
            Ui.WaitFor(() => Made(Kind, connection, turkish: true), () => $"{SqlServerImage} to hold the shop, its log ending {Docker.Said("logs", "--tail", "5", name)}",
                TimeSpan.FromMinutes(3));
            Execute(Kind, connection, "CREATE INDEX products_name ON products (name)");
            Execute(Kind, connection, """
                CREATE TABLE places (id INT PRIMARY KEY, area geography NULL, layout geometry NULL, node hierarchyid NULL);
                INSERT places VALUES
                    (1, geography::Point(47.651, -122.349, 4326), geometry::STGeomFromText('LINESTRING (0 0, 3 4)', 0), hierarchyid::Parse('/1/-2.18/')),
                    (2, NULL, geometry::STGeomFromText('POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0))', 0), hierarchyid::GetRoot()),
                    (3, geography::STGeomFromText('LINESTRING (-122.36 47.656, -122.343 47.656)', 4326), NULL, NULL);
                """);
            string folder = TestFolders.Create("database-turkish");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"{{{connection}}}"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), () => window.Database.Said.English);
                Flow.Step("a table under Turkish_CI_AS shows its keys, indexes and DDL and takes an edit", () => TurkishTable(window, connection));
                Flow.Step("a geography, a geometry and a hierarchyid read as their text in a console, a table page and an export, NULLs among them",
                    () => SpatialAndHierarchyValues(window, folder));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    private static void TurkishTable(MainWindow window, string connection)
    {
        const DatabaseKind Kind = DatabaseKind.SqlServer;
        foreach (string row in (string[])["Shop", "shop", "dbo", "Tables", "products", "Columns", "Keys", "Indexes"])
        {
            DatabaseTests.Open(window, row);
        }
        DatabaseExplorer explorer = window.DatabaseExplorer;
        Assert.Contains(explorer.Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "id" && r.Detail.English.Contains("primary key", StringComparison.Ordinal));
        Assert.Contains(explorer.Rows, r => r.Kind == DatabaseNodeKind.Key && r.Title.EndsWith("PRIMARY KEY · id", StringComparison.Ordinal));
        Assert.Contains(explorer.Rows, r => r.Kind == DatabaseNodeKind.Index && r.Title == "products_name · name");
        DatabaseNode products = explorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products");
        explorer.Choose(products);
        Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith("products.sql", StringComparison.Ordinal) == true && !window.Database.Busy, () => window.Database.Said.English);
        string ddl = window.EditorArea.Active!.Text.Snapshot.ToString();
        Assert.Contains("PRIMARY KEY CLUSTERED ([id])", ddl, StringComparison.Ordinal);
        Assert.Contains("INDEX [products_name] ON [dbo].[products] ([name])", ddl, StringComparison.Ordinal);

        explorer.Choose(products);
        Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, () => window.Database.Said.English);
        DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
        Assert.Equal("tea", data.Rows!.Cell(0, 1));
        Write(window, Tab<CellGrid>(window, "DatabaseTabResults"), (0, 1), "green tea");
        Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
        Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English);
        Assert.Equal(["green tea", "coffee", "milk"], Names(Kind, connection));
    }

    /// <summary>The places table's geography, geometry and hierarchyid, each read from its bytes (#3404): the spatial ones as
    /// their Well-Known Text, a hierarchyid as its path, a NULL as none, alike in a console's result, the table's page and
    /// its export to CSV, where SqlClient would read none without Microsoft.SqlServer.Types.</summary>
    private static void SpatialAndHierarchyValues(MainWindow window, string folder)
    {
        string?[][] expected =
        [
            ["POINT (-122.349 47.651)", "LINESTRING (0 0, 3 4)", "/1/-2.18/"],
            [null, "POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0))", "/"],
            ["LINESTRING (-122.36 47.656, -122.343 47.656)", null, null],
        ];
        void Holds(string where, object?[][] rows) => Assert.True(
            rows.Length == 3 && Enumerable.Range(0, 3).All(r => Enumerable.Range(0, 3).All(c => Equals(rows[r][c + 1], expected[r][c]))),
            $"{where} holds [{string.Join("; ", rows.Select(r => string.Join(", ", r.Skip(1).Select(v => v?.ToString() ?? "NULL"))))}]");

        SqlConsole console = DatabaseTests.ConsoleOn(window, "Shop");
        DatabaseTests.Run(window, "SELECT id, area, layout, node FROM places ORDER BY id");
        Assert.True(console.Results is [{ Error: null, Sets: [_] }], $"The console's result: {console.Said.English}");
        Holds("The console's result", console.Results[0].Sets[0].Rows);

        DatabaseNode places = window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "places");
        window.DatabaseExplorer.Choose(places);
        Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, () => window.Database.Said.English);
        Holds("The table's page", window.EditorArea.Active!.DatabaseTable!.Rows!.Rows);

        List<string> told = [];
        window.Actions.Work.Told += (_, outcome) => told.Add(outcome.Said.Shown);
        ListBox tree = window.DatabaseExplorer.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
        window.DatabaseExplorer.Choose(places);
        Ui.ChooseFromMenu(tree, "Export Data…");
        Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseExportDialog>().Any(d => d.IsVisible), "the export dialog");
        DatabaseExportDialog export = window.OwnedWindows.OfType<DatabaseExportDialog>().Single(d => d.IsVisible);
        string exported = Path.Combine(folder, "places.csv");
        export.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportFile").Text = exported;
        Ui.ClickButton(export, "Export");
        Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 3 rows", StringComparison.Ordinal)), () => string.Join("; ", told), TimeSpan.FromMinutes(1));
        Assert.Equal("id,area,layout,node\r\n1,POINT (-122.349 47.651),\"LINESTRING (0 0, 3 4)\",/1/-2.18/\r\n2,,\"POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0))\",/\r\n"
            + "3,\"LINESTRING (-122.36 47.656, -122.343 47.656)\",,\r\n", File.ReadAllText(exported));
    }

    /// <summary>SQL Server 2025's embeddings in a float32 and a float16 vector column: each column's full type said by the
    /// explorer, an agent and its header's tip, its cells shown and copied as their values, as JSON's arrays and as inserts
    /// that write them again, exported as JSON and read by an agent, Enter on a vector and F2 on the key saying why no cell
    /// writes them, and the table made in another database by Compare Schemas' script and by its DDL, each the same.</summary>
    private static void Vectors(MainWindow window, string connection, string server, string folder, List<string> told, ListBox tree)
    {
        // That image's server crashes as it starts now and then, its core dump named in its log.
        bool crashed = false;
        Ui.WaitFor(() => MadeVectors(connection) || (crashed = Docker.Said("logs", server)?.Contains("core.sqlservr.", StringComparison.Ordinal) == true),
            () => $"{SqlServerVectorsImage} to take connections and hold the embeddings, its log ending {Docker.Said("logs", "--tail", "5", server)}", TimeSpan.FromMinutes(3));
        Assert.SkipWhen(crashed, $"{SqlServerVectorsImage} crashed in its container, so the vectors' step was not run; every step before it was");
        string copy = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection) { InitialCatalog = "labcopy" }.ConnectionString;
        MadeByHand(window, DatabaseKind.SqlServer, "Vectors", connection);
        MadeByHand(window, DatabaseKind.SqlServer, "Copy", copy);
        DatabaseNode Row(DatabaseNodeKind kind, string title) => window.DatabaseExplorer.Rows.Single(r => r.Source.Name == "Vectors" && r.Kind == kind && r.Title == title);
        foreach (string title in (string[])["Vectors", "lab", "dbo", "Tables", "embeddings", "Columns"])
        {
            DatabaseNode node = window.DatabaseExplorer.Rows.FirstOrDefault(r => r.Source.Name == "Vectors" && r.Title == title && r.Expands)
                ?? throw new Xunit.Sdk.XunitException($"No row {title} of Vectors among {string.Join(", ", window.DatabaseExplorer.Rows.Where(r => r.Source.Name == "Vectors").Select(r => r.Title))}");
            if (!node.IsExpanded)
            {
                window.DatabaseExplorer.Choose(node);
                Ui.Await(window.DatabaseExplorer.ToggleAsync(node), $"{title} to open");
            }
        }
        Assert.True(Row(DatabaseNodeKind.Column, "v32").Detail.English.StartsWith("vector(3, float32)", StringComparison.Ordinal)
            && Row(DatabaseNodeKind.Column, "v16").Detail.English.StartsWith("vector(3, float16)", StringComparison.Ordinal),
            $"The explorer said the vectors' types as {Row(DatabaseNodeKind.Column, "v32").Detail} and {Row(DatabaseNodeKind.Column, "v16").Detail}");
        Passenger.App.Mcp.PassengerTools tools = new(window);
        Passenger.App.Mcp.DatabaseTableInfo described = Assert.IsType<Passenger.App.Mcp.DatabaseTableInfo>(Ui.Await(tools.Database(connection: "Vectors", table: "embeddings"), "an agent's read of the embeddings"));
        Assert.Equal(["int", "vector(3, float32)", "vector(3, float16)"], described.Columns.Select(c => c.Type));

        window.DatabaseExplorer.Choose(Row(DatabaseNodeKind.Table, "embeddings"));
        Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run on the embeddings");
        Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Table.Name: "embeddings", Rows.RowCount: 2 }, () => window.Database.Said.English);
        DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
        CellGrid grid = window.GetVisualDescendants().OfType<CellGrid>().Single(g => g.Name == "DatabaseTabResults" && g.IsEffectivelyVisible);
        Table shown = grid.Table!;
        (int v32, int v16) = (Array.IndexOf(data.Rows!.Columns, "v32"), Array.IndexOf(data.Rows.Columns, "v16"));
        Assert.True((shown.Cell(0, v32), shown.Cell(1, v32)) == ("[0.5,1.25,-2]", "[0.1,1E-05,3E+38]"),
            $"The float32 vectors were shown as {shown.Cell(0, v32)} and {shown.Cell(1, v32)}, not as their values");
        Assert.True(VectorValues(shown.Cell(0, v16)).SequenceEqual([0.5, 1.25, -2]), $"The float16 vector was shown as {shown.Cell(0, v16)}, not its values");
        Rect arrow = grid.SortArrow(v32);
        Ui.Hover(grid, new Point(arrow.X - 4, arrow.Center.Y));
        Assert.Equal("v32: vector(3, float32)", ToolTip.GetTip(grid) as string);

        // A vector and a key column's cell take no writing, each saying why.
        grid.Focus();
        grid.Choose((0, v32), (0, v32));
        Ui.Press(window, "ENTER");
        Assert.True(grid.Writing is null && data.Said == Refusals.CellOfTypeNotWritten("vector(3, float32)"), $"Enter on a vector's cell said {data.Said}");
        grid.Choose((0, 0), (0, 0));
        Ui.Press(window, "F2");
        Assert.True(grid.Writing is null && data.Said == Refusals.KeyCellNotWritten("id"), $"F2 on the key's cell said {data.Said}");

        grid.Choose((0, v32), (0, v32));
        Assert.Equal("[0.5,1.25,-2]" + Environment.NewLine, grid.CopiedAs(AppActions.CopyAsTsv));
        grid.Choose((0, 0), (1, shown.ColumnCount - 1));
        using (System.Text.Json.JsonDocument copied = System.Text.Json.JsonDocument.Parse(grid.CopiedAs(AppActions.CopyAsJson)!))
        {
            Assert.True(VectorValues(copied.RootElement[1].GetProperty("v32")).SequenceEqual([0.1, 1E-05, 3E+38]) && VectorValues(copied.RootElement[0].GetProperty("v16")).SequenceEqual([0.5, 1.25, -2]),
                $"The vectors were copied as JSON otherwise than as their values: {copied.RootElement}");
        }
        const string Stored = "SELECT STRING_AGG(CAST(v32 AS nvarchar(max)) + ' ' + CAST(v16 AS nvarchar(max)), '; ') WITHIN GROUP (ORDER BY id) FROM embeddings";
        string? stored = Said(DatabaseKind.SqlServer, connection, Stored);
        grid.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
        Ui.Settle();
        Ui.Choose(grid.Menu, "Copy As", "SQL Inserts");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Contains("N'[0.1,1E-05,3E+38]'", StringComparison.Ordinal) == true, () => Ui.Clipboard(window) ?? "nothing on the clipboard");
        Execute(DatabaseKind.SqlServer, connection, "DELETE FROM embeddings");
        window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Vectors"));
        Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run on Vectors");
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } opened } && window.Database.Find(opened)?.Name == "Vectors", "Vectors' console");
        SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Assert.True(window.Perform(EditorActions.Paste), "Paste did not run in the console");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("[embeddings]", StringComparison.Ordinal), () => editor.Document.Snapshot.ToString());
        Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
        // SQL Server runs the inserts as one batch, as no GO line parts them.
        Ui.WaitFor(() => !console.Running && console.Results is [{ Statement: var ran }] && ran.Contains("[embeddings]", StringComparison.Ordinal), () => console.Said.English,
            TimeSpan.FromMinutes(1));
        Assert.True(console.Results.All(r => r.Error is null), console.Said.English);
        Assert.Equal(stored, Said(DatabaseKind.SqlServer, connection, Stored));

        window.DatabaseExplorer.Choose(Row(DatabaseNodeKind.Table, "embeddings"));
        Ui.ChooseFromMenu(tree, "Export Data…");
        Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseExportDialog>().Any(d => d.IsVisible), "the export dialog");
        DatabaseExportDialog export = window.OwnedWindows.OfType<DatabaseExportDialog>().Single(d => d.IsVisible);
        export.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ExportFormat").SelectedIndex = (int)ExportFormat.Json;
        string exported = Path.Combine(folder, "embeddings.json");
        export.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportFile").Text = exported;
        Ui.ClickButton(export, "Export");
        Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 2 rows", StringComparison.Ordinal) && t.Contains("embeddings", StringComparison.Ordinal)), () => string.Join("; ", told),
            TimeSpan.FromMinutes(1));
        using (System.Text.Json.JsonDocument written = System.Text.Json.JsonDocument.Parse(File.ReadAllText(exported)))
        {
            Assert.True(VectorValues(written.RootElement[0].GetProperty("v32")).SequenceEqual([0.5, 1.25, -2]) && VectorValues(written.RootElement[0].GetProperty("v16")).SequenceEqual([0.5, 1.25, -2]),
                $"The vectors were exported otherwise than as their values: {written.RootElement}");
        }
        Passenger.App.Mcp.DatabaseQueryResult answer = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(
            Ui.Await(tools.Database(connection: "Vectors", sql: "SELECT v32 FROM embeddings ORDER BY id"), "an agent's query of the embeddings")));
        Assert.True(answer is { Error: null, Sets: [{ Rows: [[var first], _] }] } && first == "[0.5,1.25,-2]",
            $"An agent read the vectors as {string.Join("; ", answer.Sets.SelectMany(s => s.Rows).Select(r => string.Join(", ", r)))} {answer.Error}");

        // Compare Schemas' script makes the embeddings in another database as they are, and so does their DDL.
        List<DatabaseSource> servers = [.. window.Database.Sources.Where(s => s.Kind == DatabaseKind.SqlServer)];
        void Compared(bool same)
        {
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Vectors"));
            Ui.ClickButton(CompareWith(window, servers.FindIndex(s => s.Name == "Copy")), "Compare");
            Ui.WaitFor(() => !window.Database.Busy && (same ? window.Database.Said.English.Contains("holds the same", StringComparison.Ordinal)
                : window.EditorArea.Active?.Name == "Copy.sql" && window.EditorArea.CodeEditor.Document.Snapshot.ToString().Contains("-- Makes", StringComparison.Ordinal)),
                () => window.Database.Said.English, TimeSpan.FromMinutes(1));
        }
        Compared(same: false);
        string script = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        Assert.True(script.Contains("[v32] vector(3, float32)", StringComparison.Ordinal) && script.Contains("[v16] vector(3, float16)", StringComparison.Ordinal),
            $"Compare Schemas wrote the vectors otherwise: {script}");
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the copy's console");
        SqlConsole applying = window.EditorArea.ActiveGroup.Console!.Console!;
        window.EditorArea.CodeEditor.Select(new TextRange(0, script.Length));
        Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run the script");
        Ui.WaitFor(() => !applying.Running && applying.Results.Count > 0, () => applying.Said.English, TimeSpan.FromMinutes(1));
        Assert.True(applying.Results.All(r => r.Error is null), $"{applying.Said} running {applying.Results.LastOrDefault()?.Statement}");
        Compared(same: true);
        window.DatabaseExplorer.Choose(Row(DatabaseNodeKind.Table, "embeddings"));
        Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith("embeddings.sql", StringComparison.Ordinal) == true && !window.Database.Busy, () => window.Database.Said.English);
        string ddl = window.EditorArea.Active!.Text.Snapshot.ToString();
        Assert.True(ddl.Contains("[v32] vector(3, float32) NULL", StringComparison.Ordinal) && ddl.Contains("[v16] vector(3, float16) NULL", StringComparison.Ordinal),
            $"Show DDL wrote the vectors otherwise: {ddl}");
        Execute(DatabaseKind.SqlServer, copy, "DROP TABLE embeddings");
        foreach (string batch in System.Text.RegularExpressions.Regex.Split(ddl, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline).Where(b => b.Trim().Length > 0))
        {
            Execute(DatabaseKind.SqlServer, copy, batch);
        }
        Compared(same: true);
    }

    /// <summary>Whether SQL Server 2025 takes a connection, making its lab, holding embeddings in vectors of each base type,
    /// and an empty labcopy the first time it does, float16 a preview feature of each.</summary>
    private static bool MadeVectors(string connection)
    {
        Microsoft.Data.SqlClient.SqlConnectionStringBuilder lab = new(connection) { ConnectTimeout = 3 };
        try
        {
            Execute(DatabaseKind.SqlServer, new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(lab.ConnectionString) { InitialCatalog = "master" }.ConnectionString,
                "IF DB_ID('lab') IS NULL CREATE DATABASE lab; IF DB_ID('labcopy') IS NULL CREATE DATABASE labcopy");
            foreach (string database in (string[])["lab", "labcopy"])
            {
                Execute(DatabaseKind.SqlServer, new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(lab.ConnectionString) { InitialCatalog = database }.ConnectionString,
                    "ALTER DATABASE SCOPED CONFIGURATION SET PREVIEW_FEATURES = ON");
            }
            Execute(DatabaseKind.SqlServer, lab.ConnectionString, """
                CREATE TABLE embeddings (id int PRIMARY KEY, v32 vector(3), v16 vector(3, float16));
                INSERT INTO embeddings VALUES (1, '[0.5, 1.25, -2]', '[0.5, 1.25, -2]'), (2, '[0.1, 1e-5, 3e38]', '[0.1, 0.0001, 65504]')
                """);
            return true;
        }
        catch (DbException)
        {
            return false;
        }
    }

    /// <summary>A vector's values from its JSON array, or from text holding one, as a float16 vector the server sends as text.</summary>
    private static double[] VectorValues(System.Text.Json.JsonElement vector) => vector.ValueKind == System.Text.Json.JsonValueKind.String ? VectorValues(vector.GetString()!)
        : [.. vector.EnumerateArray().Select(n => n.GetDouble())];

    private static double[] VectorValues(string vector)
    {
        using System.Text.Json.JsonDocument read = System.Text.Json.JsonDocument.Parse(vector);
        return VectorValues(read.RootElement);
    }

    /// <summary>Where a session's status is read: MySQL's performance_schema, MariaDB's information_schema.</summary>
    private static string SessionStatus(string image) => image == MySqlImage ? "performance_schema.session_status" : "information_schema.SESSION_STATUS";

    /// <summary>Show Schema Diagram on the shop's connection, waited for until its boxes are laid out.</summary>
    private static SchemaDiagramTab Diagram(MainWindow window)
    {
        window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
        Assert.True(window.Perform(AppActions.DatabaseDiagram), "Show Schema Diagram did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTab is SchemaDiagramTab { Shown.Panel.Boxes.Count: > 0 }, () => window.Database.Said.English);
        return (SchemaDiagramTab)window.EditorArea.Active!.DatabaseTab!;
    }

    /// <summary>PostgreSQL's partitioned table stands among its schema's tables alone, its partitions under it in a group of
    /// their own after its others, one in another schema and one partitioned in turn, its partition key and its primary key
    /// of three columns each one row among its keys; completion, an agent and the schema's diagram list it so too, a
    /// statement naming a partition still reading its columns; and its data is every partition's rows.</summary>
    private static void Partitioned(MainWindow window, Passenger.App.Workspace.OpenDocument sql)
    {
        DatabaseExplorer explorer = window.DatabaseExplorer;
        DatabaseNode Row(DatabaseNodeKind kind, string schema, string title) => explorer.Rows.Single(r => r.Kind == kind && r.Schema == schema && r.Title == title);
        DatabaseNode Group(DatabaseNode under, Words said) => under.Children!.Single(r => r.Kind == DatabaseNodeKind.Group && r.Said == said);
        void Open(DatabaseNode node)
        {
            Ui.Await(explorer.ToggleAsync(node), $"{node.Title} to open");
            Assert.True(node.IsExpanded, $"{node.Title} did not open: {window.Database.Said}");
        }
        string[] Tables(DatabaseNode group) => [.. group.Children!.Where(r => r.Kind == DatabaseNodeKind.Table).Select(r => r.Title)];

        foreach (string schema in (string[])["archive", "ledger"])
        {
            Open(Row(DatabaseNodeKind.Schema, schema, schema));
        }
        Assert.DoesNotContain(Row(DatabaseNodeKind.Schema, "archive", "archive").Children!.SelectMany(g => g.Children ?? []), r => r.Kind == DatabaseNodeKind.Table);
        Open(Group(Row(DatabaseNodeKind.Schema, "ledger", "ledger"), DatabaseWords.TablesGroup));
        Assert.Equal(["sales"], Tables(Group(Row(DatabaseNodeKind.Schema, "ledger", "ledger"), DatabaseWords.TablesGroup)));
        DatabaseNode sales = Row(DatabaseNodeKind.Table, "ledger", "sales");
        Open(sales);
        Assert.Equal(DatabaseWords.PartitionsGroup, sales.Children!.Last().Said);
        // Each key once, a key of several columns naming them in its order, the partitions' own keys none of the table's.
        string[] keys = [.. Group(sales, DatabaseWords.KeysGroup).Children!.Where(r => r.Kind == DatabaseNodeKind.Key).Select(r => r.Title)];
        Assert.True(keys.Length == 2 && keys.Count(k => k.StartsWith("sales_pkey ·", StringComparison.Ordinal) && k.EndsWith("id, sold, region", StringComparison.Ordinal)) == 1
            && keys.Count(k => k.EndsWith("RANGE (sold)", StringComparison.Ordinal)) == 1, $"sales' keys are {string.Join("; ", keys)}");
        DatabaseNode partitions = Group(sales, DatabaseWords.PartitionsGroup);
        Open(partitions);
        Assert.Equal([("archive", "sales_2024"), ("ledger", "sales_2025"), ("ledger", "sales_2026")],
            partitions.Children!.Select(r => (r.Schema, r.Object)));
        Assert.All(partitions.Children!, r => Assert.False(r.Detail.IsEmpty, $"{r.Title} shows no bound"));
        DatabaseNode under = partitions.Children!.Single(r => r.Object == "sales_2026");
        Open(under);
        Open(Group(under, DatabaseWords.PartitionsGroup));
        Assert.Equal(["sales_2026_east"], Tables(Group(under, DatabaseWords.PartitionsGroup)));
        // A partition partitioned in turn is made as the server makes it: under its table, by its bound and its own key.
        explorer.Choose(under);
        Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith("sales_2026.sql", StringComparison.Ordinal) == true && !window.Database.Busy, () => window.Database.Said.English);
        string ddl = window.EditorArea.Active!.Text.Snapshot.ToString();
        foreach (string made in (string[])["PARTITION OF ledger.sales", "FOR VALUES FROM", "PARTITION BY LIST (region)"])
        {
            Assert.Contains(made, ddl, StringComparison.Ordinal);
        }
        window.EditorArea.Close(window.EditorArea.Active!);

        // The partitioned table's data is all its partitions' rows.
        explorer.Choose(sales);
        Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Table.Name: "sales", Rows.RowCount: 3 }, () => window.Database.Said.English);
        window.EditorArea.Close(window.EditorArea.Active!);

        // The schema's diagram draws the partitioned table alone.
        explorer.Choose(Row(DatabaseNodeKind.Schema, "ledger", "ledger"));
        Assert.True(window.Perform(AppActions.DatabaseDiagram), "Show Schema Diagram did not run");
        Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTab is SchemaDiagramTab { Shown.Panel.Boxes.Count: > 0 }, () => window.Database.Said.English);
        SchemaDiagramTab diagram = (SchemaDiagramTab)window.EditorArea.Active!.DatabaseTab!;
        Assert.Equal(["sales"], diagram.Shown!.Panel.Boxes.Select(b => b.Table.Name));
        window.EditorArea.Close(diagram.Document);

        // An agent reads them as the tree lists them.
        Passenger.App.Mcp.PassengerTools tools = new(window);
        Passenger.App.Mcp.DatabaseHolds holds = (Passenger.App.Mcp.DatabaseHolds)Ui.Await(tools.Database(connection: "Shop"), "an agent's read of Shop");
        Passenger.App.Mcp.DatabaseSchemaInfo ledger = holds.Schemas.Single(s => s.Schema == "ledger");
        Assert.Equal(["sales"], ledger.Tables ?? []);
        Assert.Equal(["sales"], ledger.Partitioned ?? []);
        Assert.Empty(holds.Schemas.Single(s => s.Schema == "archive").Tables ?? []);
        Passenger.App.Mcp.DatabaseTableInfo described = (Passenger.App.Mcp.DatabaseTableInfo)Ui.Await(tools.Database(connection: "Shop", table: "ledger.sales"), "an agent's read of sales");
        Assert.Equal(["archive.sales_2024", "ledger.sales_2025", "ledger.sales_2026"], (described.Partitions ?? []).Select(p => p.Split(" · ")[0]));
        Assert.Equal("ledger.sales_2026", ((Passenger.App.Mcp.DatabaseTableInfo)Ui.Await(tools.Database(connection: "Shop", table: "ledger.sales_2026_east"),
            "an agent's read of a partition")).PartitionOf);

        // Completion offers the partitioned table alone, and a statement naming a partition reads its columns.
        window.EditorArea.Activate(sql);
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
        Replace(window, "SELECT * FROM ");
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single("SELECT * FROM ".Length);
        window.KeyTextInput("s");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("sales"), () => $"sales offered, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
        Assert.DoesNotContain(window.Assist.CompletionLabels, label => label.StartsWith("sales_", StringComparison.Ordinal));
        Ui.Press(window, "ESCAPE");
        Replace(window, "SELECT nope FROM ledger.sales_2025");
        Ui.WaitFor(() => sql.Markers.Any(m => m.Message.Contains("nope", StringComparison.Ordinal)), () => $"nope marked, where the marks are {string.Join("; ", sql.Markers.Select(m => m.Message))}");
        string named = sql.Text.Snapshot.ToString();
        Assert.All(sql.Markers, m => Assert.Equal("nope", named[m.Range.Start..m.Range.End]));
        foreach (string schema in (string[])["ledger", "archive"])
        {
            Ui.Await(explorer.ToggleAsync(Row(DatabaseNodeKind.Schema, schema, schema)), $"{schema} to close");
        }
    }

    /// <summary>Compare Schemas… on the chosen row, its dialog's target the connection at <paramref name="at"/>.</summary>
    private static SchemaCompareDialog CompareWith(MainWindow window, int at)
    {
        Assert.True(window.Perform(AppActions.DatabaseCompare), "Compare Schemas did not run");
        Ui.WaitFor(() => window.OwnedWindows.OfType<SchemaCompareDialog>().Any(d => d.IsVisible), "the compare dialog");
        SchemaCompareDialog dialog = window.OwnedWindows.OfType<SchemaCompareDialog>().Single(d => d.IsVisible);
        dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "CompareTarget").SelectedIndex = at;
        return dialog;
    }

    private static int Published(string container, int port) =>
        int.Parse(Docker.Run("port", container, port.ToString(CultureInfo.InvariantCulture)).Trim().Split(':')[^1], CultureInfo.InvariantCulture);

    /// <summary>Whether the second schema takes a connection, making its tables the first time it does: products with a name
    /// shorter, no price and a note, and a table the shop lacks.</summary>
    private static bool MadeOtherwise(DatabaseKind kind, string connection)
    {
        try
        {
            if (kind == DatabaseKind.SqlServer)
            {
                Execute(kind, new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection) { InitialCatalog = "master", ConnectTimeout = 3 }.ConnectionString,
                    "IF DB_ID('target') IS NULL CREATE DATABASE target");
            }
            Execute(kind, connection, "CREATE TABLE products (id int PRIMARY KEY, name varchar(20) NOT NULL, note varchar(20))");
            Execute(kind, connection, "CREATE TABLE legacy (id int PRIMARY KEY)");
            return true;
        }
        catch (DbException)
        {
            return false;
        }
    }

    /// <summary>An SSH home of the test's own: ~/.ssh/config naming "outer", the first bastion by its published port under the
    /// key alias "jumphost", "inner", the second, through it, and "proxied", the second through a ProxyCommand of ssh's own
    /// (given the test's configuration, known hosts and key alone), its port from the system's file under a Match exec;
    /// every host's keys from the test's agent; and known_hosts knowing the first bastion's keys.</summary>
    private static string SshHome(int outerPort, string agentSocket, string hostKeys, string keyFile)
    {
        string home = TestFolders.Create("ssh-home");
        string ssh = Directory.CreateDirectory(Path.Combine(home, ".ssh")).FullName;
        string config = Path.Combine(ssh, "config");
        string known = Path.Combine(ssh, "known_hosts");
        File.WriteAllText(config, $"""
            Host outer
              HostName 127.0.0.1
              Port {outerPort}
              User passenger
              HostKeyAlias jumphost
            Host inner
              HostName bastion
              Port 2222
              User passenger
              ProxyJump outer
            Host proxied
              HostName bastion
              User passenger
              ProxyCommand ssh -F "{config}" -o BatchMode=yes -o UserKnownHostsFile="{known}" -o GlobalKnownHostsFile=/dev/null -o IdentitiesOnly=yes -o IdentityFile="{keyFile}.pub" -W %h:%p outer
            Host *
              IdentityAgent "{agentSocket}"

            """);
        File.WriteAllText(Path.Combine(home, "system_ssh_config"), "Match originalhost proxied exec \"test %h = bastion\"\n  Port 2222\n");
        File.WriteAllLines(known, hostKeys.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ')).Select(key => $"jumphost {key[0]} {key[1]}"));
        return home;
    }

    /// <summary>A user only a client certificate signs in as: PostgreSQL's by its certificate's name, MariaDB's requiring one.</summary>
    private static void Certified(DatabaseKind kind, string container, string connection)
    {
        if (kind == DatabaseKind.Postgres)
        {
            Docker.Run("exec", "-u", "postgres", container, "sh", "-c", "sed -i '1i hostssl all certified all cert' \"$PGDATA/pg_hba.conf\"");
            Execute(kind, connection, "CREATE ROLE certified LOGIN");
            Execute(kind, connection, "GRANT SELECT ON ALL TABLES IN SCHEMA public TO certified");
            Execute(kind, connection, "SELECT pg_reload_conf()");
        }
        else if (kind == DatabaseKind.MySql)
        {
            Execute(kind, connection, "CREATE USER 'certified'@'%' REQUIRE X509");
            Execute(kind, connection, "GRANT SELECT ON shop.* TO 'certified'@'%'");
        }
    }

    /// <summary>What docker create runs of a PostgreSQL image for it to take SSL by the certificates copied to /certs (<see cref="Certify"/>).</summary>
    private static string[] PostgresOverSsl(string image) =>
        ["--entrypoint", "sh", image, "-c", "chown postgres /certs/server.key && chmod 600 /certs/server.key && exec docker-entrypoint.sh postgres "
            + "-c ssl=on -c ssl_cert_file=/certs/server.crt -c ssl_key_file=/certs/server.key -c ssl_ca_file=/certs/ca.crt"];

    /// <summary>Starts a PostgreSQL container that takes SSL, its port on this machine's loopback.</summary>
    private static void RunPostgresOverSsl(string name, string image)
    {
        string certificates = TestFolders.Create("database-certificates");
        Certify(certificates);
        Docker.Run(["create", "--name", name, "--label", Docker.RunLabel, "-e", $"POSTGRES_PASSWORD={Password}", "-p", "127.0.0.1::5432", .. PostgresOverSsl(image)]);
        Docker.Run("cp", certificates, $"{name}:/certs");
        Docker.Run("start", name);
    }

    /// <summary>Writes an authority's certificate (ca.crt), a server's for <paramref name="host"/> alone that it signed with its key (server.crt,
    /// server.key), and a client's for the user "certified" with its key encrypted (client.crt, client.key), into a folder.</summary>
    internal static void Certify(string folder, string host = "db")
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using RSA authorityKey = RSA.Create(2048);
        CertificateRequest authorityAsk = new($"CN={StandInSignIn.Authority}", authorityKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        authorityAsk.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        authorityAsk.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using X509Certificate2 authority = authorityAsk.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));
        using RSA serverKey = RSA.Create(2048);
        CertificateRequest serverAsk = new($"CN={host}", serverKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        SubjectAlternativeNameBuilder names = new();
        names.AddDnsName(host);
        serverAsk.CertificateExtensions.Add(names.Build());
        serverAsk.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        serverAsk.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        serverAsk.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using X509Certificate2 server = serverAsk.Create(authority, now.AddDays(-1), now.AddDays(29), RandomNumberGenerator.GetBytes(16));
        using RSA clientKey = RSA.Create(2048);
        CertificateRequest clientAsk = new("CN=certified", clientKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        clientAsk.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        clientAsk.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        clientAsk.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.2")], false));
        using X509Certificate2 client = clientAsk.Create(authority, now.AddDays(-1), now.AddDays(29), RandomNumberGenerator.GetBytes(16));
        File.WriteAllText(Path.Combine(folder, "client.crt"), client.ExportCertificatePem() + "\n");
        File.WriteAllText(Path.Combine(folder, "client.key"), clientKey.ExportEncryptedPkcs8PrivateKeyPem(ClientKeyPassword,
            new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 100_000)) + "\n");
        File.WriteAllText(Path.Combine(folder, "ca.crt"), authority.ExportCertificatePem() + "\n");
        File.WriteAllText(Path.Combine(folder, "server.crt"), server.ExportCertificatePem() + "\n");
        File.WriteAllText(Path.Combine(folder, "server.key"), serverKey.ExportPkcs8PrivateKeyPem() + "\n");
    }

    /// <summary>Writes an RSA private key file as ssh-keygen's PEM does, returning its public key as authorized_keys takes it.</summary>
    private static string SshKey(string file)
    {
        using RSA key = RSA.Create(2048);
        File.WriteAllText(file, key.ExportRSAPrivateKeyPem() + "\n");
        if (!OperatingSystem.IsWindows())
        {
            // ssh-add takes only a key no one else may read.
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        RSAParameters parts = key.ExportParameters(false);
        using MemoryStream blob = new();
        byte[] length = new byte[4];
        foreach (byte[] field in (byte[][])[System.Text.Encoding.ASCII.GetBytes("ssh-rsa"), Unsigned(parts.Exponent!), Unsigned(parts.Modulus!)])
        {
            BinaryPrimitives.WriteInt32BigEndian(length, field.Length);
            blob.Write(length);
            blob.Write(field);
        }
        return "ssh-rsa " + Convert.ToBase64String(blob.ToArray()) + " passenger-test";

        // SSH's mpint: a positive number whose first byte has its high bit set leads with a zero.
        static byte[] Unsigned(byte[] number) => number[0] >= 0x80 ? [0, .. number] : number;
    }

    /// <summary>The window's one control of a name.</summary>
    private static T Tab<T>(MainWindow window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    /// <summary>Writes a cell as the person does: chosen, opened for writing, its text and Enter.</summary>
    private static void Write(MainWindow window, CellGrid grid, (int Row, int Column) cell, string text)
    {
        grid.Choose(cell, cell);
        Assert.True(grid.BeginWriting(), $"The cell {cell} could not be written");
        grid.Writing!.Text = text;
        Ui.Press(window, "ENTER");
    }

    /// <summary>Filters a table tab's rows by a column as the person does: the column and comparison chosen, the words and Enter.</summary>
    private static void Filter(MainWindow window, string column, string comparison, string words)
    {
        Tab<ComboBox>(window, "DatabaseFilterColumn").SelectedItem = column;
        ComboBox comparisons = Tab<ComboBox>(window, "DatabaseFilterOperator");
        Ui.Choose(comparisons, comparison);
        TextBox value = Tab<TextBox>(window, "DatabaseFilterValue");
        value.Text = words;
        value.Focus();
        Ui.Press(window, "ENTER");
    }

    /// <summary>A connection made by hand in New Database Connection from its connection string whole, connected.</summary>
    private static void MadeByHand(MainWindow window, DatabaseKind kind, string name, string connection)
    {
        Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
        Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
        DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
        T Field<T>(string field) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == field);
        Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)kind;
        Field<TextBox>("DatabaseConnectionName").Text = name;
        Field<TextBox>("DatabaseConnectionString").Text = connection;
        Ui.ClickButton(dialog, "Connect");
        Ui.WaitFor(() => !dialog.IsVisible && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == name),
            () => $"{Field<TextBlock>("DatabaseConnectionError").Text} {window.Database.Said}", TimeSpan.FromMinutes(1));
    }

    /// <summary>A console's database drop-down: its rows, the runs and completion that follow the choice, one refused while a
    /// statement runs or a transaction is open, each console keeping its own, and a kept one there as the window opens again.
    /// SQL Server's connection names no database, PostgreSQL's and MySQL's do.</summary>
    [AvaloniaTheory]
    [InlineData(DatabaseKind.Postgres, PostgresImage)]
    [InlineData(DatabaseKind.MySql, MySqlImage)]
    [InlineData(DatabaseKind.MySql, MariaDbImage)]
    [InlineData(DatabaseKind.SqlServer, SqlServerImage)]
    public void A_console_runs_and_completes_in_the_database_its_drop_down_chooses(DatabaseKind kind, string image)
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(Docker.Said("image", "inspect", image) is null, $"The engine lacks {image}, which this test never pulls: pull it to run the test");
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbpick{kind}{(image == MariaDbImage ? "maria" : string.Empty)}".ToLowerInvariant();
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
                _ => $"Server=127.0.0.1,{published};User ID=sa;Password={Password};TrustServerCertificate=True",
            };
            Ui.WaitFor(() => TakesConnections(kind, connection), $"{image} to take connections", TimeSpan.FromMinutes(3));
            // Each database holds one table the other lacks: a console on a server-level connection reads the connection's own.
            foreach (string database in (string[])["alpha", "beta"])
            {
                Execute(kind, connection, $"CREATE DATABASE {database}");
                Execute(kind, InDatabase(kind, connection, database), $"CREATE TABLE {database}_items (id int PRIMARY KEY, label varchar(20))");
            }
            (string current, string own) = kind switch
            {
                DatabaseKind.Postgres => ("SELECT current_database()", "shop"),
                DatabaseKind.MySql => ("SELECT DATABASE()", "shop"),
                _ => ("SELECT DB_NAME()", "master"),
            };
            string ownRow = kind == DatabaseKind.SqlServer ? DatabaseWords.NoConsoleDatabase.Shown : DatabaseWords.ConsoleDatabaseDefault(Words.Verbatim(own)).Shown;

            string folder = TestFolders.Create("database-picker");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Server":"{{{connection}}}"}}""");
            // Two more consoles' files, one for a second console on the connection and one for a connection made by hand.
            TestFolders.Write(folder, "second.sql", string.Empty);
            TestFolders.Write(folder, "hand.sql", string.Empty);
            string state = TestFolders.Create("database-picker-state");
            MainWindow window = Ui.Keeping(folder, state);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Server"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console is not null, "the console with its results under it");
                SqlConsoleView view = window.EditorArea.ActiveGroup.Console!;
                SqlConsole console = view.Console!;
                ComboBox databases = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleDatabase");
                Assert.True(databases.IsVisible, "The database drop-down is not shown for a connection of this server");

                // Before the connection was opened the drop-down holds only the database the connection opens, chosen.
                List<string> Rows(ComboBox box) => [.. box.Items.Select(i => i!.ToString()!)];
                Assert.Equal([ownRow], Rows(databases));
                Assert.Equal(0, databases.SelectedIndex);
                // Opened, it reads the server's databases as the person's own opening of the connection, and lists them below it.
                databases.IsDropDownOpen = true;
                Ui.WaitFor(() => Rows(databases).Contains("beta") && !window.Database.Busy, () => $"{window.Database.Said.English}: {string.Join(", ", Rows(databases))}",
                    TimeSpan.FromMinutes(1));
                databases.IsDropDownOpen = false;
                Assert.Equal(ownRow, Rows(databases)[0]);
                Assert.Contains("alpha", Rows(databases));
                // A connection naming its database lists it only as the first row; one naming none opens master, an ordinary row too.
                int listed = Rows(databases).Count(r => r == own);
                Assert.True(listed == (kind == DatabaseKind.SqlServer ? 1 : 0), $"The database {own} is listed {listed} times below the first row");

                foreach (string database in (string[])["beta", "alpha"])
                {
                    string other = database == "beta" ? "alpha" : "beta";
                    databases.SelectedIndex = Rows(databases).IndexOf(database);
                    Assert.Equal(database, console.Database);
                    Run(window, current);
                    Assert.True(console.Results is [{ Error: null }], console.Said.English);
                    Assert.Equal(database, console.Results[0].Sets[0].Cell(0, 0));
                    // What is said of the run names the database chosen, in its history too.
                    Words nothing = Words.Verbatim(string.Empty);
                    Assert.EndsWith(DatabaseWords.RanWithin(nothing, database).English, console.Said.English, StringComparison.Ordinal);
                    Assert.Equal(database, console.RanOn?.Chosen);
                    // Completion offers this database's table and not the other's, each read through a connection of its own.
                    Replace(window, "SELECT * FROM ");
                    window.KeyTextInput(database[..1]);
                    Ui.WaitFor(() => window.Assist.CompletionLabels.Contains($"{database}_items"), () => $"{database}'s table, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                    Assert.DoesNotContain($"{other}_items", window.Assist.CompletionLabels);
                    Ui.Press(window, "ESCAPE");
                    // The unknown-name marks follow it too: the other database's table is unknown here, this one's is known.
                    Replace(window, $"SELECT * FROM {database}_items; SELECT * FROM {other}_items");
                    Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;
                    Ui.WaitFor(() => file.Markers.Any(m => m.Message.Contains($"{other}_items", StringComparison.Ordinal)),
                        () => $"{other}_items marked unknown in {database}, where the marks are {string.Join("; ", file.Markers.Select(m => m.Message))}");
                    Assert.DoesNotContain(file.Markers, m => m.Message.Contains($"{database}_items", StringComparison.Ordinal));
                }

                // Not while a statement runs: it stays in the database it began in.
                string sleep = kind switch { DatabaseKind.Postgres => "SELECT pg_sleep(30)", DatabaseKind.MySql => "SELECT SLEEP(30)", _ => "WAITFOR DELAY '00:00:30'" };
                Replace(window, sleep);
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => console.Running, "the long statement to run");
                Assert.Equal(Refusals.SqlRunning.English, window.Database.SetDatabase(console, "beta")?.English);
                Assert.Equal("alpha", console.Database);
                console.Stop();
                Ui.WaitFor(() => !console.Running, () => console.Said.English, TimeSpan.FromMinutes(1));

                // Two consoles on one connection, each in a database of its own, keep each to it however they are used in turn.
                DatabaseSource server = window.Database.Sources.Single(s => s.Name == "Server");
                SqlConsole twin = window.Database.Bind(Path.Combine(folder, "second.sql"), server)!;
                Assert.Null(window.Database.SetDatabase(twin, "beta"));
                foreach (SqlConsole each in (SqlConsole[])[console, twin, console, twin])
                {
                    Assert.Null(window.EditorArea.Open(each.Path));
                    Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == each, "the console of the file opened");
                    string chosen = each.Database!;
                    Run(window, current);
                    Assert.Equal(chosen, each.Results[0].Sets[0].Cell(0, 0));
                    Replace(window, "SELECT * FROM ");
                    window.KeyTextInput(chosen[..1]);
                    string rival = chosen == "alpha" ? "beta" : "alpha";
                    Ui.WaitFor(() => window.Assist.CompletionLabels.Contains($"{chosen}_items"), () => $"{chosen}'s table in its console, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                    Assert.DoesNotContain($"{rival}_items", window.Assist.CompletionLabels);
                    Ui.Press(window, "ESCAPE");
                }
                Assert.Equal(("alpha", "beta"), (console.Database, twin.Database));
                Assert.Null(window.EditorArea.Open(console.Path));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == console, "the first console again");

                // The first row returns the console to the database its connection opens.
                databases.SelectedIndex = 0;
                Assert.Null(console.Database);
                Run(window, current);
                Assert.Equal(own, console.Results[0].Sets[0].Cell(0, 0));

                // In manual commit a transaction stays in the database it began in: a change is refused until it ends.
                window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleCommit").SelectedIndex = 1;
                databases.SelectedIndex = Rows(databases).IndexOf("beta");
                Run(window, current);
                Assert.True(console.InTransaction, "A statement in manual commit opened no transaction");
                Assert.Equal(Refusals.TransactionOpen.English, window.Database.SetDatabase(console, "alpha")?.English);
                Assert.Equal("beta", console.Database);
                Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English, TimeSpan.FromMinutes(1));
                databases.SelectedIndex = Rows(databases).IndexOf("alpha");
                Assert.Equal("alpha", console.Database);
                Run(window, current);
                Assert.Equal("alpha", console.Results[0].Sets[0].Cell(0, 0));
                if (kind != DatabaseKind.Postgres)
                {
                    // A USE takes the session held to another, and the drop-down with it: the next statement runs where it says, a server that doesn't tell of it asked.
                    if (kind == DatabaseKind.MySql)
                    {
                        Run(window, "SET SESSION session_track_schema = OFF");
                        Assert.True(console.Results is [{ Error: null }], console.Said.English);
                    }
                    Run(window, "USE beta");
                    Assert.Equal(("beta", "beta"), (console.Database, Rows(databases)[databases.SelectedIndex]));
                    Run(window, current);
                    Assert.Equal("beta", console.Results[0].Sets[0].Cell(0, 0));
                    // Back to the connection's own, which is its first row, the console still runs.
                    Run(window, $"USE {own}");
                    Run(window, current);
                    Assert.Equal(own, console.Results is [{ Sets: [var there] }] ? there.Cell(0, 0) : console.Said.English);
                    Assert.Equal(kind == DatabaseKind.SqlServer ? own : null, console.Database);
                    // And back to where the session was opened, which is a move all the same.
                    Run(window, "USE alpha");
                    Assert.Equal(("alpha", "alpha"), (console.Database, Rows(databases)[databases.SelectedIndex]));
                }
                Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English, TimeSpan.FromMinutes(1));
                // The question asked before a change on production names the database it changes.
                Words nowhere = Words.Verbatim(string.Empty);
                window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleCommit").SelectedIndex = 0;
                if (kind != DatabaseKind.Postgres)
                {
                    // In automatic commit a run that goes to another is said to have ended there, and the next begins in the one chosen.
                    databases.SelectedIndex = Rows(databases).IndexOf("alpha");
                    Replace(window, $"USE beta; {current}");
                    Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                    Ui.WaitFor(() => !console.Running, () => console.Said.English, TimeSpan.FromMinutes(1));
                    Assert.EndsWith(DatabaseWords.RanWithin(nowhere, "beta").English, console.Said.English, StringComparison.Ordinal);
                    Assert.Equal("alpha", console.Database);
                    Run(window, current);
                    Assert.Equal("alpha", console.Results[0].Sets[0].Cell(0, 0));
                }
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Server"));
                Assert.True(window.Perform(AppActions.DatabaseProduction), "Production Connection did not run");
                databases.SelectedIndex = Rows(databases).IndexOf("beta");
                Replace(window, "DELETE FROM beta_items WHERE id = 1");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the question before a change on production");
                ConfirmDialog asked = window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
                Assert.Contains(asked.GetVisualDescendants().OfType<TextBlock>(), b => b.Text?.Contains(DatabaseWords.ConnectionInDatabase("Server", "beta").Shown, StringComparison.Ordinal) == true);
                Ui.Press(asked, "ENTER");
                Ui.WaitFor(() => console.Said == DatabaseWords.NotRun, () => console.Said.English);
                Assert.True(window.Perform(AppActions.DatabaseProduction), "Production Connection did not run");
                // So does the one before every row of a table, its number known or not.
                Replace(window, "DELETE FROM beta_items");
                Execute(kind, InDatabase(kind, connection, "beta"), "INSERT INTO beta_items VALUES (1, 'one')");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the question before every row is deleted");
                asked = window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
                Assert.Contains(asked.GetVisualDescendants().OfType<TextBlock>(), b => b.Text?.Contains(DatabaseWords.EveryRowWithin(nowhere, "beta").Shown.Trim(), StringComparison.Ordinal) == true);
                Ui.Press(asked, "ENTER");
                Ui.WaitFor(() => console.Said == DatabaseWords.NotRun && !asked.IsVisible, () => console.Said.English);

                if (kind == DatabaseKind.SqlServer)
                {
                    // A batch that goes to another database first reaches that one's table, whatever the console's own of the name holds: asked about with no number.
                    Execute(kind, InDatabase(kind, connection, "alpha"), "CREATE TABLE orders (id int)");
                    Execute(kind, InDatabase(kind, connection, "beta"), "CREATE TABLE orders (id int); INSERT INTO orders VALUES (1), (2)");
                    databases.SelectedIndex = Rows(databases).IndexOf("alpha");
                    foreach ((string batch, Words question) in ((string, Words)[])[
                        ("USE beta; DELETE FROM orders", DatabaseWords.EveryRowUncounted("true", "orders")),
                        ("EXEC('SELECT 1'); DELETE FROM beta.dbo.orders", DatabaseWords.EveryRowUncounted("true", "beta.dbo.orders")),
                        ("DELETE FROM beta.dbo.orders", DatabaseWords.EveryRow("true", 2, "beta.dbo.orders")),
                    ])
                    {
                        Replace(window, batch);
                        Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible) || !console.Running && console.Said != DatabaseWords.NotRun, $"the question before {batch}");
                        asked = window.OwnedWindows.OfType<ConfirmDialog>().SingleOrDefault(d => d.IsVisible)!;
                        Assert.True(asked is not null, $"{batch} ran with nothing asked: {console.Said.English}");
                        Assert.Contains(asked.GetVisualDescendants().OfType<TextBlock>(), b => b.Text?.Contains(question.Shown, StringComparison.Ordinal) == true);
                        Ui.Press(asked, "ENTER");
                        Ui.WaitFor(() => console.Said == DatabaseWords.NotRun && !asked.IsVisible, () => console.Said.English);
                    }
                    Assert.Equal("2", Said(kind, InDatabase(kind, connection, "beta"), "SELECT COUNT(*) FROM orders"));
                    databases.SelectedIndex = Rows(databases).IndexOf("beta");
                }

                // The choice is let go as the console moves to another connection, and kept over a restart for one made by hand.
                MadeByHand(window, kind, "Hand", connection);
                string handFile = Path.Combine(folder, "hand.sql");
                DatabaseSource hand = window.Database.Sources.Single(s => s.Name == "Hand");
                SqlConsole kept = window.Database.Bind(handFile, hand)!;
                Assert.Null(window.Database.SetDatabase(kept, "beta"));
                Assert.NotNull(window.Database.Bind(handFile, server));
                Assert.Null(kept.Database);
                Assert.NotNull(window.Database.Bind(handFile, hand));
                Assert.Null(kept.Database);
                Assert.Null(window.Database.SetDatabase(kept, "beta"));
                window.Close();
                window = Ui.Keeping(folder, state);
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Hand"), () => window.Database.Said.English);
                Assert.Equal("beta", window.Database.ConsoleOf(handFile)?.Database);
                Assert.Null(window.EditorArea.Open(handFile));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console?.Path == handFile, "the kept console");
                SqlConsoleView reopened = window.EditorArea.ActiveGroup.Console!;
                ComboBox shown = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleDatabase");
                Assert.Equal("beta", Rows(shown)[shown.SelectedIndex]);
                Run(window, current);
                Assert.Equal("beta", reopened.Console!.Results[0].Sets[0].Cell(0, 0));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>A MySQL or MariaDB server keeping names in lowercase, as on Windows, and a connection that names its database with capitals (#4304): only a
    /// USE of another moves the console, its session held over a Commit, and no question of Passenger's stands between the person's statements.</summary>
    [AvaloniaTheory]
    [InlineData(MySqlImage)]
    [InlineData(MariaDbImage)]
    public void A_console_in_manual_commit_moves_only_by_a_USE_of_another_database_and_asks_nothing_between_its_statements(string image)
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(Docker.Said("image", "inspect", image) is null, $"The engine lacks {image}, which this test never pulls: pull it to run the test");
        string maker = image == MariaDbImage ? "MARIADB" : "MYSQL";
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbcase{maker}".ToLowerInvariant();
        try
        {
            Docker.Run("run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::3306", "-e", $"{maker}_ROOT_PASSWORD={Password}", "-e", $"{maker}_DATABASE=MyShop",
                image, "--lower-case-table-names=1");
            string connection = $"Server=127.0.0.1;Port={Published(name, 3306)};Database=MyShop;User ID=root;Password={Password}";
            Ui.WaitFor(() => TakesConnections(DatabaseKind.MySql, connection), $"{image} to take connections", TimeSpan.FromMinutes(3));
            Execute(DatabaseKind.MySql, connection, "CREATE DATABASE Other");
            string folder = TestFolders.Create("database-case");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Server":"{{{connection}}}"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Server"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console is not null, "the console with its results under it");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleCommit").SelectedIndex = 1;

                Ran("CREATE TEMPORARY TABLE kept (id int)", null);
                Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English, TimeSpan.FromMinutes(1));
                Ran("INSERT INTO kept VALUES (1), (2), (3)", null);
                Ran("SELECT ROW_COUNT()", null);
                Assert.Equal("3", console.Results[0].Sets[0].Cell(0, 0));
                Ran("USE Other", "other");
                Ran("USE MYSHOP", null);
                Ran("SELECT COUNT(*) FROM kept", null);
                Assert.Equal("3", console.Results[0].Sets[0].Cell(0, 0));

                void Ran(string statement, string? within)
                {
                    Run(window, statement);
                    Assert.True(console.Results is [{ Error: null }], $"{statement}: {console.Said.English}");
                    Assert.Equal((statement, within), (statement, console.Database));
                }
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>Whether the server takes a connection, as it does once it has made its own databases.</summary>
    private static bool TakesConnections(DatabaseKind kind, string connection)
    {
        try
        {
            Execute(kind, connection, "SELECT 1");
            return true;
        }
        catch (Exception unready) when (unready is DbException or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The connection's string opening another database of its server.</summary>
    private static string InDatabase(DatabaseKind kind, string connection, string database) => kind switch
    {
        DatabaseKind.Postgres => new Npgsql.NpgsqlConnectionStringBuilder(connection) { Database = database }.ConnectionString,
        DatabaseKind.MySql => new MySqlConnector.MySqlConnectionStringBuilder(connection) { Database = database }.ConnectionString,
        _ => new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection) { InitialCatalog = database }.ConnectionString,
    };

    private static void Replace(MainWindow window, string statement)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
        window.KeyTextInput(statement);
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>ClickHouse in a container of the test's own: its connection found in the folder's settings by its project's
    /// driver, its explorer down to a table's key column with its sorting key, a table's rows and DDL, a console's query run
    /// and explained as a plan's tree, completion of a table's columns, an agent's read; a table's changes, a manual
    /// transaction and an import each refused, saying why, as ClickHouse writes no row by its key and runs each statement alone.</summary>
    private static void ClickHouse()
    {
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbclickhouse";
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::8123", "-e", "CLICKHOUSE_DB=shop", "-e", "CLICKHOUSE_USER=passenger",
                "-e", "CLICKHOUSE_PASSWORD=" + Password, "-e", "CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1", ClickHouseImage]);
            string connection = $"Host=127.0.0.1;Port={Published(name, 8123)};Database=shop;Username=passenger;Password={Password}";
            Ui.WaitFor(() => ClickHouseMade(connection), $"{ClickHouseImage} to take connections and hold the shop's tables", TimeSpan.FromMinutes(3));
            string folder = TestFolders.Create("database-clickhouse");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"ClickHouse.Driver\" Version=\"1.5.0\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"{{{connection}}}"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.ClickHouse, window.Database.Sources.Single(s => s.Name == "Shop").Kind);
                foreach (string row in (string[])["Shop", "shop", "Tables", "products", "Columns"])
                {
                    DatabaseTests.Open(window, row);
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "id" && r.Detail.English.Contains("primary key", StringComparison.Ordinal));
                DatabaseTests.Open(window, "Keys");
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Key && r.Title == "ORDER BY · id");

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, () => $"products' rows ({window.Database.Said})");
                Assert.Equal(Refusals.NoRowEdits("ClickHouse").Shown, window.EditorArea.Active!.DatabaseTable!.WhyNotEdited?.Shown);
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products"));
                Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith("products.sql", StringComparison.Ordinal) == true && !window.Database.Busy, () => window.Database.Said.English);
                Assert.Contains("ENGINE = MergeTree", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Replace(window, "SELECT name, price FROM products WHERE id < 3 ORDER BY id");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => !console.Running && console.Results.Count == 1, () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(console.Results[0].Error is null, console.Said.English);
                Assert.Equal(["tea", "coffee"], Enumerable.Range(0, 2).Select(r => console.Results[0].Sets[0].Cell(r, 0)));
                Assert.DoesNotContain(Password, console.Said.English, StringComparison.Ordinal);
                Assert.True(window.Perform(AppActions.DatabaseExplain), "Explain Plan did not run");
                Ui.WaitFor(() => !console.Running && console.Plan is not null, () => console.Said.English, TimeSpan.FromMinutes(1));
                Assert.Contains(SqlPlans.Each(console.Plan!), step => step.Operation.English.Contains("ReadFromMergeTree", StringComparison.Ordinal));
                Assert.Equal(Refusals.NoTransactions("ClickHouse").English, window.Database.SetManual(console, true)?.English);

                CodeEditor editor = window.EditorArea.CodeEditor;
                Replace(window, "SELECT  FROM products p");
                editor.Selections = SelectionSet.Single("SELECT ".Length);
                window.KeyTextInput("p");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("name") && window.Assist.CompletionLabels.Contains("price"),
                    () => $"products' columns after p., where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");

                // An agent reads with no transaction, which ClickHouse holds none of; an import, which needs one, is refused saying so.
                object counted = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Shop", sql: "SELECT count() FROM products"),
                    "an agent's count of the products", TimeSpan.FromMinutes(1));
                Passenger.App.Mcp.DatabaseQueryResult count = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(counted));
                Assert.True(count.Error is null && count.Sets[0].Rows[0][0] == "3", $"An agent's count answered {count.Error}");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "products"));
                Assert.Equal(Refusals.NoImport("ClickHouse").Shown, window.Actions[AppActions.DatabaseImport]!.WhyNot(window.Actions.Context())?.Shown);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>MongoDB in a container of the test's own: found by its URI, explored to fields and indexes, its documents as rows
    /// with the chosen one's tree; changes submitted, one changed since read refusing them, a write stopped partway keeping the
    /// rest waiting, a number past Int32 and a Decimal128 each read as itself; a console's find and pipeline, completion, a
    /// read-only mark, an agent's count read while its insert is refused, and one made by hand signing in by its URI.</summary>
    private static void Mongo()
    {
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbmongo";
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::27017", "-e", "MONGO_INITDB_ROOT_USERNAME=passenger",
                "-e", "MONGO_INITDB_ROOT_PASSWORD=" + Password, MongoImage]);
            string uri = $"mongodb://passenger:{Uri.EscapeDataString(Password)}@127.0.0.1:{Published(name, 27017)}/shop?authSource=admin";
            Ui.WaitFor(() => MongoMade(uri), $"{MongoImage} to take connections and hold the shop's orders", TimeSpan.FromMinutes(3));
            using MongoDB.Driver.MongoClient client = new(uri);
            MongoDB.Driver.IMongoCollection<MongoDB.Bson.BsonDocument> orders = client.GetDatabase("shop").GetCollection<MongoDB.Bson.BsonDocument>("orders");
            MongoDB.Bson.BsonDocument? Order(string named) =>
                MongoDB.Driver.IFindFluentExtensions.FirstOrDefault(MongoDB.Driver.IMongoCollectionExtensions.Find(orders, new MongoDB.Bson.BsonDocument("name", named)));
            string folder = TestFolders.Create("database-mongo");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"{{{uri}}}"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.MongoDb, window.Database.Sources.Single(s => s.Name == "Shop").Kind);
                foreach (string row in (string[])["Shop", "shop", "Collections", "orders", "Fields"])
                {
                    DatabaseTests.Open(window, row);
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "_id" && r.Detail.English.Contains("primary key", StringComparison.Ordinal));
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "qty" && r.Detail.English.StartsWith("int", StringComparison.Ordinal));
                DatabaseTests.Open(window, "Indexes");
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Index && r.Title.StartsWith("_id_", StringComparison.Ordinal));

                // The documents as rows, the chosen one whole beside them; a field written, one deleted and one added, then submitted.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, () => $"the orders as rows ({window.Database.Said})");
                DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                int named = Array.IndexOf(data.Rows!.Columns, "name");
                int qty = Array.IndexOf(data.Rows.Columns, "qty");
                int Row(string order) => Enumerable.Range(0, data.Rows!.RowCount).Single(r => data.Rows.Cell(r, named) == order);
                int note = Array.IndexOf(data.Rows.Columns, "note");
                Assert.True(data.Shown!.IsAbsent(Row("tea"), note) && !data.Shown.IsAbsent(Row("milk"), note) && data.Shown.Cell(Row("milk"), note) == "NULL",
                    "A field the document lacks reads as NULL does");
                Assert.Equal(["Add Document", "Delete Documents"], new[] { AppActions.DatabaseAddRow, AppActions.DatabaseDeleteRows }
                    .Select(id => window.Actions[id]!.TitleWhere(window.Actions.Context()).English));
                grid.Choose((Row("tea"), named), (Row("tea"), named));
                DocumentTree tree = Tab<DocumentTree>(window, "DatabaseTabDocument");
                Ui.WaitFor(() => tree.Rows.Any(r => r.Name == "address" && r.Value == "1 field"), () => string.Join(", ", tree.Rows.Select(r => $"{r.Name}={r.Value}")));
                Assert.Contains(tree.Rows, r => r.Name == "_id" && r.Kind == "objectId" && r.Value.StartsWith("ObjectId(", StringComparison.Ordinal));
                Write(window, grid, (Row("tea"), qty), "7");
                Write(window, grid, (Row("coffee"), note), "decaf");
                Assert.False(data.Shown.IsAbsent(Row("coffee"), note), "A field written into a document that lacked it reads as missing still");
                grid.Choose((Row("milk"), named), (Row("milk"), named));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Write(window, grid, (data.Shown!.RowCount - 1, named), "water");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("2 documents changed, 1 document deleted, 1 document added")).English, data.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.Equal(MongoDB.Bson.BsonType.Int32, Order("tea")!["qty"].BsonType);
                Assert.Equal(7, Order("tea")!["qty"].AsInt32);
                Assert.Null(Order("milk"));
                Assert.NotNull(Order("water"));
                Assert.Equal("decaf", Order("coffee")!["note"].AsString);
                Assert.False(Order("tea")!.Contains("note"), "A field left missing was written");
                orders.UpdateOne(new MongoDB.Bson.BsonDocument("name", "coffee"), new MongoDB.Bson.BsonDocument("$set", new MongoDB.Bson.BsonDocument("qty", 6)));
                Write(window, grid, (Row("coffee"), qty), "9");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !data.Reading && data.Said.English.Contains("changed since it was read", StringComparison.Ordinal), () => data.Said.English);
                Assert.Equal(6, Order("coffee")!["qty"].AsInt32);
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");

                // A deletion is held to the document as read, so coffee, changed since, stays; while it waits, another sort is refused.
                grid.Choose((Row("coffee"), named), (Row("coffee"), named));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Ui.Click(grid, grid.SortArrow(named).Center);
                Assert.True(data.Said.English == Refusals.DocumentChangesPending.English && data.Rows.OrderedBy is null, $"A sort with a deletion waiting read the page again: {data.Said.English}");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !data.Reading && data.Said.English.Contains("changed since it was read", StringComparison.Ordinal), () => data.Said.English);
                Assert.NotNull(Order("coffee"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");

                // A submission a refused insert stops partway keeps what it did not write waiting, saying what it wrote.
                orders.Indexes.CreateOne(new MongoDB.Driver.CreateIndexModel<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("name", 1),
                    new MongoDB.Driver.CreateIndexOptions { Unique = true, Name = "one_name" }));
                Write(window, grid, (data.Shown!.RowCount - 1, named), "juice");
                Write(window, grid, (data.Shown!.RowCount - 1, named), "tea");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("2 documents added")).English, data.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !data.Reading && data.Said.English.Contains("Written before it: 1 document added", StringComparison.Ordinal), () => data.Said.English);
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("1 document added")).English, data.EditsSaid.English);
                Assert.NotNull(Order("juice"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                orders.DeleteOne(new MongoDB.Bson.BsonDocument("name", "juice"));
                orders.Indexes.DropOne("one_name");

                // A number past Int32's reach matches only itself; a Decimal128 reads and is written as itself, 1E+100 too.
                orders.InsertMany([
                    MongoDB.Bson.BsonDocument.Parse("{ name: 'most', qty: 2147483647 }"),
                    MongoDB.Bson.BsonDocument.Parse("{ name: 'huge', price: NumberDecimal('1E+100') }"),
                    MongoDB.Bson.BsonDocument.Parse("{ name: 'exact', price: NumberDecimal('2.50'), due: ISODate('2026-01-01T00:00:00Z') }"),
                ]);
                Ui.Await(data.ReadAgainAsync(), "the orders read again");
                Ui.WaitFor(() => !data.Reading && data.Rows?.RowCount == 6, () => $"the orders with a Decimal128 of 1E+100 read ({data.Said.English})");
                int price = Array.IndexOf(data.Rows!.Columns, "price");
                Assert.True(price > named && data.Rows.Columns[named] == "name", $"The orders' columns read again as {string.Join(", ", data.Rows.Columns)}");
                Assert.Equal(("1E+100", "2.50"), (data.Rows.Cell(Row("huge"), price), data.Rows.Cell(Row("exact"), price)));
                Filter(window, "qty", "Equals", "2147483648");
                Ui.WaitFor(() => !data.Reading && data.Rows?.RowCount == 0, () => $"no order of qty 2147483648, where {data.Rows?.RowCount} are read ({data.Said.English})");
                Filter(window, "name", "Contains", string.Empty);
                Ui.WaitFor(() => !data.Reading && data.Rows?.RowCount == 6, () => data.Said.English);
                Write(window, grid, (Row("exact"), price), "2.75");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.True(Order("exact")!["price"] is MongoDB.Bson.BsonDecimal128 { Value: var written } && written.ToString() == "2.75",
                    $"A Decimal128 written as {Order("exact")!["price"].BsonType} {Order("exact")!["price"]}");
                // What is typed into a new document is of the kind the others hold there: digits a name, a date a date.
                Write(window, grid, (data.Shown!.RowCount - 1, named), "02134");
                Write(window, grid, (data.Shown.RowCount - 2, Array.IndexOf(data.Rows.Columns, "due")), "2027-01-01");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.Equal(MongoDB.Bson.BsonType.DateTime, Order("02134")?["due"].BsonType);
                orders.DeleteMany(new MongoDB.Bson.BsonDocument("name", new MongoDB.Bson.BsonDocument("$in", new MongoDB.Bson.BsonArray { "most", "huge", "exact", "02134" })));
                Ui.Await(data.ReadAgainAsync(), "the orders read again");

                // A console of MongoDB's shell: a find and a pipeline, the documents' tree beside the rows.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
                Assert.EndsWith(".mongodb", window.EditorArea.Active!.Path, StringComparison.Ordinal);
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "db.orders.find({ qty: { $gt: 1 } }).sort({ qty: -1 })");
                Assert.True(console.Results is [{ Error: null }], console.Said.English);
                DatabaseRows found = console.Results[0].Sets[0];
                Assert.Equal(["tea", "coffee"], Enumerable.Range(0, found.RowCount).Select(r => found.Cell(r, Array.IndexOf(found.Columns, "name"))));
                Ui.WaitFor(() => Tab<DocumentTree>(window, "ConsoleDocument").Rows.Any(r => r.Name == "name" && r.Value == "tea"), "the first document's tree beside the console's rows");
                Run(window, "db.orders.aggregate([{ $group: { _id: null, total: { $sum: \"$qty\" } } }])");
                Assert.True(console.Results is [{ Error: null, Sets: [{ RowCount: 1 } total] }] && total.Cell(0, Array.IndexOf(total.Columns, "total")) == "13", console.Said.English);

                CodeEditor editor = window.EditorArea.CodeEditor;
                Replace(window, "db");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("orders") && window.Assist.CompletionLabels.Contains("getCollectionNames"),
                    () => $"the collections after db., where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                Replace(window, "db.orders");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("find") && window.Assist.CompletionLabels.Contains("aggregate"),
                    () => $"a collection's calls after db.orders., where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");

                // Marked read-only, a delete is refused; an agent reads a count, its insert refused.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                Replace(window, "db.orders.deleteMany({})");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => console.Said.English == Refusals.ReadOnlyConnection("Shop").Shown, () => console.Said.English);
                Assert.Equal(3, orders.CountDocuments(MongoDB.Driver.FilterDefinition<MongoDB.Bson.BsonDocument>.Empty));
                Passenger.App.Mcp.PassengerTools tools = new(window);
                object counted = Ui.Await(tools.Database(connection: "Shop", sql: "db.orders.countDocuments({})"), "an agent's count of the orders", TimeSpan.FromMinutes(1));
                Assert.Equal("3", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(counted)).Sets[0].Rows[0][0]);
                Task<object> inserting = tools.Database(connection: "Shop", sql: "db.orders.insertOne({ name: 'x' })");
                Ui.WaitFor(() => inserting.IsCompleted, "an agent's insert to be refused");
                Assert.True(inserting.Exception?.InnerException?.Message.Contains("changes data", StringComparison.Ordinal) == true, $"An agent's insert answered: {inserting.Status}");
                Assert.DoesNotContain(Password, console.Said.English + window.Database.Said.English, StringComparison.Ordinal);

                // Made by hand, its password inside its URI kept apart, the connection signs in by it where an agent reads through it.
                MadeByHand(window, DatabaseKind.MongoDb, "Hand", uri);
                object handCounted = Ui.Await(tools.Database(connection: "Hand", sql: "db.orders.countDocuments({})"), "an agent's count through the connection made by hand",
                    TimeSpan.FromMinutes(1));
                Passenger.App.Mcp.DatabaseQueryResult hand = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(handCounted));
                Assert.True(hand.Error is null && hand.Sets[0].Rows[0][0] == "3", $"An agent's count through the connection made by hand answered {hand.Error}");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>Whether MongoDB takes connections, the shop's orders put back as the test begins with them once it does.</summary>
    private static bool MongoMade(string uri)
    {
        try
        {
            MongoDB.Driver.MongoClientSettings settings = MongoDB.Driver.MongoClientSettings.FromConnectionString(uri);
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(2);
            using MongoDB.Driver.MongoClient client = new(settings);
            MongoDB.Driver.IMongoCollection<MongoDB.Bson.BsonDocument> orders = client.GetDatabase("shop").GetCollection<MongoDB.Bson.BsonDocument>("orders");
            orders.DeleteMany(MongoDB.Driver.FilterDefinition<MongoDB.Bson.BsonDocument>.Empty);
            orders.InsertMany([
                MongoDB.Bson.BsonDocument.Parse("{ name: 'tea', qty: 2, tags: ['hot'], address: { city: 'Oslo' } }"),
                MongoDB.Bson.BsonDocument.Parse("{ name: 'coffee', qty: 5, tags: ['hot', 'strong'] }"),
                MongoDB.Bson.BsonDocument.Parse("{ name: 'milk', qty: 1, note: null }"),
            ]);
            return true;
        }
        catch (Exception unready) when (unready is MongoDB.Driver.MongoException or TimeoutException)
        {
            return false;
        }
    }

    /// <summary>Cosmos DB's emulator in a container of the test's own: found in the folder's settings, explored to a container's
    /// partition key, its items as rows with the chosen one's tree; items of one id in two partitions, of a null partition
    /// and of none written apart, one changed since refusing its deletion, a write stopped partway keeping the rest waiting,
    /// and a hierarchical key's container written; a console's query, completion of an alias's fields, an agent's count.</summary>
    private static void Cosmos()
    {
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbcosmos";
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::8081", CosmosImage]);
            string endpoint = $"http://127.0.0.1:{Published(name, 8081)}/";
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(() => CosmosMadeAsync(endpoint), TimeSpan.FromMinutes(5))),
                $"{CosmosImage} to take connections and hold the shop's orders", TimeSpan.FromMinutes(6)), $"{CosmosImage} never took connections");
            using Microsoft.Azure.Cosmos.CosmosClient cosmos = new(endpoint, CosmosKey, new Microsoft.Azure.Cosmos.CosmosClientOptions
            {
                ConnectionMode = Microsoft.Azure.Cosmos.ConnectionMode.Gateway, LimitToEndpoint = true,
            });
            Microsoft.Azure.Cosmos.Container orders = cosmos.GetContainer("shop", "orders");
            string folder = TestFolders.Create("database-cosmos");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":"AccountEndpoint={{{endpoint}}};AccountKey={{{CosmosKey}}};Database=shop"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.CosmosDb, window.Database.Sources.Single(s => s.Name == "Shop").Kind);
                foreach (string row in (string[])["Shop", "shop", "Containers", "orders", "Keys"])
                {
                    DatabaseTests.Open(window, row);
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Key && r.Title == "partition key /category");

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 4 }, () => $"the orders as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                int named = Array.IndexOf(data.Rows!.Columns, "name");
                int qty = Array.IndexOf(data.Rows.Columns, "qty");
                int Row(string order) => Enumerable.Range(0, data.Rows!.RowCount).Single(r => data.Rows.Cell(r, named) == order);
                int Qty(string id, string category) => Convert.ToInt32(Ui.Await(orders.ReadItemAsync<Dictionary<string, object>>(id, new Microsoft.Azure.Cosmos.PartitionKey(category)),
                    $"order {id} of {category} as Cosmos DB has it").Resource["qty"], CultureInfo.InvariantCulture);
                grid.Choose((Row("tea"), named), (Row("tea"), named));
                DocumentTree tree = Tab<DocumentTree>(window, "DatabaseTabDocument");
                Ui.WaitFor(() => tree.Rows.Any(r => r.Name == "category" && r.Value == "drink"), () => string.Join(", ", tree.Rows.Select(r => $"{r.Name}={r.Value}")));
                // Tea and toast share an id in two partitions: each is its own row and its own change.
                Write(window, grid, (Row("tea"), qty), "7");
                Write(window, grid, (Row("toast"), qty), "0");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("2 documents changed")).English, data.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.Equal((7, 0), (Qty("1", "drink"), Qty("1", "food")));

                // A deletion is held to the item's _etag as read, so coffee, changed since, stays.
                Ui.Await(orders.UpsertItemAsync(new Dictionary<string, object> { ["id"] = "2", ["category"] = "drink", ["name"] = "coffee", ["qty"] = 6 },
                    new Microsoft.Azure.Cosmos.PartitionKey("drink")), "coffee changed elsewhere");
                grid.Choose((Row("coffee"), named), (Row("coffee"), named));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !data.Reading && data.Said.English.Contains("changed since it was read", StringComparison.Ordinal), () => data.Said.English);
                Assert.Equal(6, Qty("2", "drink"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");

                // A submission an insert's conflict stops partway keeps what it did not write waiting, saying what it wrote.
                int idAt = Array.IndexOf(data.Rows.Columns, "id");
                int categoryAt = Array.IndexOf(data.Rows.Columns, "category");
                foreach ((string key, string item) in (ReadOnlySpan<(string, string)>)[("9", "02134"), ("2", "again")])
                {
                    Write(window, grid, (data.Shown!.RowCount - 1, idAt), key);
                    Write(window, grid, (data.Shown.RowCount - 2, categoryAt), "drink");
                    Write(window, grid, (data.Shown.RowCount - 2, named), item);
                }
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("2 documents added")).English, data.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !data.Reading && data.Said.English.Contains("Written before it: 1 document added", StringComparison.Ordinal), () => data.Said.English);
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("1 document added")).English, data.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                // Digits in a field of names stay the name they are.
                object kept = Ui.Await(orders.ReadItemAsync<Dictionary<string, object>>("9", new Microsoft.Azure.Cosmos.PartitionKey("drink")), "the document written").Resource["name"];
                Assert.Equal("02134", kept);
                Ui.Await(orders.DeleteItemAsync<Dictionary<string, object>>("9", new Microsoft.Azure.Cosmos.PartitionKey("drink")), "it taken out");

                // An item whose partition value is null and one that has none are each found in its own partition.
                Ui.Await(orders.CreateItemAsync(new Dictionary<string, object?> { ["id"] = "n1", ["category"] = null, ["name"] = "nil", ["qty"] = 1 },
                    Microsoft.Azure.Cosmos.PartitionKey.Null), "an order of a null category");
                Ui.Await(orders.CreateItemAsync(new Dictionary<string, object> { ["id"] = "n2", ["name"] = "none", ["qty"] = 1 }, Microsoft.Azure.Cosmos.PartitionKey.None),
                    "an order of no category");
                Ui.Await(data.ReadAgainAsync(), "the orders read again");
                Ui.WaitFor(() => !data.Reading && data.Rows?.RowCount == 6, () => data.Said.English);
                Write(window, grid, (Row("nil"), qty), "0");
                Write(window, grid, (Row("none"), qty), "0");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.Equal((0, 0), (Convert.ToInt32(Ui.Await(orders.ReadItemAsync<Dictionary<string, object>>("n1", Microsoft.Azure.Cosmos.PartitionKey.Null), "nil").Resource["qty"],
                    CultureInfo.InvariantCulture), Convert.ToInt32(Ui.Await(orders.ReadItemAsync<Dictionary<string, object>>("n2", Microsoft.Azure.Cosmos.PartitionKey.None), "none")
                    .Resource["qty"], CultureInfo.InvariantCulture)));

                // A container of a hierarchical partition key is browsed and written by its paths whole.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "lines"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 2, Table.Name: "lines" }, () => $"the lines as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                DatabaseTableTab lines = window.EditorArea.Active!.DatabaseTable!;
                CellGrid lined = Tab<CellGrid>(window, "DatabaseTabResults");
                int region = Array.IndexOf(lines.Rows!.Columns, "region");
                Write(window, lined, (Enumerable.Range(0, 2).Single(r => lines.Rows.Cell(r, region) == "north"), Array.IndexOf(lines.Rows.Columns, "qty")), "4");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => lines.Edits.IsEmpty && !lines.Reading, () => lines.Said.English);
                Microsoft.Azure.Cosmos.PartitionKey north = new Microsoft.Azure.Cosmos.PartitionKeyBuilder().Add("acme").Add("north").Build();
                Assert.Equal(4, Convert.ToInt32(Ui.Await(cosmos.GetContainer("shop", "lines").ReadItemAsync<Dictionary<string, object>>("1", north), "acme's north line")
                    .Resource["qty"], CultureInfo.InvariantCulture));

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "SELECT o.name, o.qty FROM orders o WHERE o.qty > 1");
                Assert.True(console.Results is [{ Error: null }], console.Said.English);
                DatabaseRows found = console.Results[0].Sets[0];
                Assert.Equal(["coffee", "tea"], Enumerable.Range(0, found.RowCount).Select(r => found.Cell(r, Array.IndexOf(found.Columns, "name"))).Order());
                CodeEditor editor = window.EditorArea.CodeEditor;
                Replace(window, "SELECT  FROM orders o");
                editor.Selections = SelectionSet.Single("SELECT ".Length);
                window.KeyTextInput("o");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("qty") && window.Assist.CompletionLabels.Contains("category"),
                    () => $"the orders' fields after o., where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                object counted = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Shop", sql: "SELECT VALUE COUNT(1) FROM orders o"),
                    "an agent's count of the orders", TimeSpan.FromMinutes(1));
                Assert.Equal("6", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(counted)).Sets[0].Rows[0][0]);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>Whether the emulator takes connections, the shop's orders put back as the test begins with them once it does.</summary>
    internal static async Task<bool> CosmosMadeAsync(string endpoint)
    {
        try
        {
            using Microsoft.Azure.Cosmos.CosmosClient cosmos = new(endpoint, CosmosKey, new Microsoft.Azure.Cosmos.CosmosClientOptions
            {
                ConnectionMode = Microsoft.Azure.Cosmos.ConnectionMode.Gateway, LimitToEndpoint = true, RequestTimeout = TimeSpan.FromSeconds(5),
            });
            Microsoft.Azure.Cosmos.Database shop = (await cosmos.CreateDatabaseIfNotExistsAsync("shop")).Database;
            Microsoft.Azure.Cosmos.Container orders = (await shop.CreateContainerIfNotExistsAsync("orders", "/category")).Container;
            foreach (Dictionary<string, object> order in (Dictionary<string, object>[])[
                new() { ["id"] = "1", ["category"] = "drink", ["name"] = "tea", ["qty"] = 2 },
                new() { ["id"] = "2", ["category"] = "drink", ["name"] = "coffee", ["qty"] = 5 },
                new() { ["id"] = "3", ["category"] = "food", ["name"] = "bread", ["qty"] = 1 },
                new() { ["id"] = "1", ["category"] = "food", ["name"] = "toast", ["qty"] = 1 },
            ])
            {
                await orders.UpsertItemAsync(order, new Microsoft.Azure.Cosmos.PartitionKey((string)order["category"]));
            }
            foreach ((string id, Microsoft.Azure.Cosmos.PartitionKey partition) in ((string, Microsoft.Azure.Cosmos.PartitionKey)[])[
                ("n1", Microsoft.Azure.Cosmos.PartitionKey.Null), ("n2", Microsoft.Azure.Cosmos.PartitionKey.None), ("9", new("drink"))])
            {
                using Microsoft.Azure.Cosmos.ResponseMessage gone = await orders.DeleteItemStreamAsync(id, partition);
            }
            Microsoft.Azure.Cosmos.Container lines = (await shop.CreateContainerIfNotExistsAsync(new Microsoft.Azure.Cosmos.ContainerProperties("lines", ["/tenant", "/region"]))).Container;
            foreach ((string id, string region) in ((string, string)[])[("1", "north"), ("1", "south")])
            {
                await lines.UpsertItemAsync(new Dictionary<string, object> { ["id"] = id, ["tenant"] = "acme", ["region"] = region, ["qty"] = 1 },
                    new Microsoft.Azure.Cosmos.PartitionKeyBuilder().Add("acme").Add(region).Build());
            }
            return true;
        }
        catch (Exception unready) when (unready is Microsoft.Azure.Cosmos.CosmosException or System.Net.Http.HttpRequestException or TaskCanceledException or IOException)
        {
            return false;
        }
    }

    /// <summary>Redis (or Valkey) in a container of the test's own: found by its project's client, its keys by type with their
    /// times to live, each type's value written and submitted, one changed since refusing it, a commit Stop came during said
    /// written, a long value and many keys each said cut; a time to live set; a console of its commands, completion, a
    /// read-only mark, an agent's read, and a connection made by hand signing in by its configuration's password.</summary>
    private static void Redis(string image)
    {
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}db{(image == ValkeyImage ? "valkey" : "redis")}";
        string[] volumes = [];
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::6379", image, "--requirepass", Password]);
            volumes = Docker.AnonymousVolumes(name);
            string declared = (Docker.Said("image", "inspect", "--format", "{{json .Config.Volumes}}", image) ?? string.Empty).Trim();
            Assert.True(volumes.Length > 0 == (declared is not ("null" or "{}" or "")), $"{image}'s container holds {volumes.Length} anonymous volumes, where its image declares {declared}");
            string configuration = $"127.0.0.1:{Published(name, 6379)},password={Password}";
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(() => RedisMadeAsync(configuration), TimeSpan.FromMinutes(2))),
                $"{image} to take connections and hold the shop's keys", TimeSpan.FromMinutes(3)), $"{image} never took connections");
            using StackExchange.Redis.ConnectionMultiplexer redis = Ui.Await(StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(configuration + ",allowAdmin=true"),
                "the test's own client");
            StackExchange.Redis.IDatabase keys = redis.GetDatabase();
            string folder = TestFolders.Create("database-redis");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"StackExchange.Redis\" Version=\"3.4.35\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Cache":"{{{configuration}}}"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Cache"), () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.Redis, window.Database.Sources.Single(s => s.Name == "Cache").Kind);
                DatabaseTests.Open(window, "Cache");
                DatabaseTests.Open(window, "db0");
                Assert.Equal(["Strings", "Hashes", "Lists", "Sets", "Sorted sets", "Streams"],
                    window.DatabaseExplorer.Rows.Where(r => r.Kind == DatabaseNodeKind.Group).Select(r => r.Title));
                foreach (string group in (string[])["Strings", "Hashes", "Lists", "Sets", "Sorted sets", "Streams"])
                {
                    DatabaseTests.Open(window, group);
                }
                DatabaseNode Key(string key) => window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == key);
                Assert.StartsWith("expires in", Key("greeting").Detail.English, StringComparison.Ordinal);
                Assert.Equal("no expiry", Key("user:1").Detail.English);

                // Each type's value opened, its changes submitted in one transaction.
                DatabaseTableTab Open(string key, int rows)
                {
                    window.DatabaseExplorer.Choose(Key(key));
                    Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Value of {key} did not run");
                    Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows: { } read } tab && tab.Table.Name == key && read.RowCount == rows,
                        () => $"{key}'s value as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                    return window.EditorArea.Active!.DatabaseTable!;
                }
                void Submit(DatabaseTableTab data)
                {
                    Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                    Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                }
                int RowOf(DatabaseTableTab data, string first) => Enumerable.Range(0, data.Rows!.RowCount).Single(r => data.Rows.Cell(r, 0) == first);
                CellGrid Grid() => Tab<CellGrid>(window, "DatabaseTabResults");

                DatabaseTableTab hash = Open("user:1", 2);
                Write(window, Grid(), (RowOf(hash, "city"), 1), "Bergen");
                Grid().Choose((RowOf(hash, "name"), 0), (RowOf(hash, "name"), 0));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Write(window, Grid(), (hash.Shown!.RowCount - 1, 0), "role");
                Write(window, Grid(), (hash.Shown!.RowCount - 2, 1), "admin");
                Submit(hash);
                Assert.Equal(("Bergen", "admin", false), ((string?)keys.HashGet("user:1", "city"), (string?)keys.HashGet("user:1", "role"), keys.HashExists("user:1", "name")));
                keys.HashSet("user:1", "city", "Paris");
                Write(window, Grid(), (RowOf(hash, "city"), 1), "Rome");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !hash.Reading && hash.Said.English.Contains("changed since it was read", StringComparison.Ordinal), () => hash.Said.English);
                Assert.Equal("Paris", (string?)keys.HashGet("user:1", "city"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");

                // Stop while the transaction waits on the server, writes held until then: what it then commits is said written, none left pending.
                Ui.Await(hash.ReadAgainAsync(), "user:1 read again");
                Write(window, Grid(), (RowOf(hash, "city"), 1), "Turin");
                keys.Execute("CLIENT", "PAUSE", "60000", "WRITE");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.PumpUntil(() => ((string?)keys.Execute("CLIENT", "LIST"))?.Contains(" flags=xb ", StringComparison.Ordinal) == true, "the transaction to wait on the server");
                Ui.Click(Tab<Button>(window, "DatabaseTableCancel"), settle: false);
                keys.Execute("CLIENT", "UNPAUSE");
                Ui.WaitFor(() => !hash.Reading, () => hash.Said.English);
                Assert.True(hash.Edits.IsEmpty && hash.Said.English.Contains("written; stopped before the table was read again", StringComparison.Ordinal)
                    && (string?)keys.HashGet("user:1", "city") == "Turin",
                    $"A transaction committed as Stop came was said: {hash.Said.English}, with {hash.EditsSaid.English}, the city {keys.HashGet("user:1", "city")}");

                DatabaseTableTab list = Open("queue", 3);
                Write(window, Grid(), (1, 1), "B");
                Grid().Choose((2, 0), (2, 0));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Write(window, Grid(), (list.Shown!.RowCount - 1, 1), "d");
                Submit(list);
                Assert.Equal(["a", "B", "d"], keys.ListRange("queue").Select(v => (string?)v));

                // A list longer than a tab reads says so beside its rows.
                DatabaseTableTab longer = Open("long", 100);
                Assert.Contains($"the first {Numbers.Said(10000)} elements of {Numbers.Said(10001)} read", longer.Header?.English, StringComparison.Ordinal);

                DatabaseTableTab set = Open("tags", 2);
                Assert.Equal("set · no expiry", set.Header?.English);
                Grid().Choose((RowOf(set, "blue"), 0), (RowOf(set, "blue"), 0));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Write(window, Grid(), (set.Shown!.RowCount - 1, 0), "green");
                Submit(set);
                Assert.Equal(["green", "red"], keys.SetMembers("tags").Select(v => (string?)v).Order());

                DatabaseTableTab sorted = Open("scores", 2);
                Write(window, Grid(), (RowOf(sorted, "bob"), 1), "7");
                Submit(sorted);
                Assert.Equal(7, keys.SortedSetScore("scores", "bob"));
                // A member is deleted only at the score read, and added only where it is none: ada, changed since, stays; bob added again is refused.
                keys.SortedSetAdd("scores", "ada", 4);
                Grid().Choose((RowOf(sorted, "ada"), 0), (RowOf(sorted, "ada"), 0));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !sorted.Reading && sorted.Said.English == Refusals.KeyChanged("scores").English, () => sorted.Said.English);
                Assert.Equal(4, keys.SortedSetScore("scores", "ada"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                Write(window, Grid(), (sorted.Shown!.RowCount - 1, 0), "bob");
                Write(window, Grid(), (sorted.Shown!.RowCount - 2, 1), "1");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !sorted.Reading && sorted.Said.English == Refusals.KeyChanged("scores").English, () => sorted.Said.English);
                Assert.Equal(7, keys.SortedSetScore("scores", "bob"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");

                DatabaseTableTab stream = Open("events", 1);
                int who = Array.IndexOf(stream.Rows!.Columns, "who");
                Write(window, Grid(), (stream.Shown!.RowCount - 1, who), "bob");
                Submit(stream);
                Assert.Equal(2, keys.StreamLength("events"));

                DatabaseTableTab text = Open("greeting", 1);
                Assert.StartsWith("string · expires in", text.Header?.English, StringComparison.Ordinal);
                Assert.True((text.WhyNotAddRow?.Shown, text.WhyNotDeleteRows?.Shown, text.Shown!.RowCount) == (Refusals.RowsFixed.Shown, Refusals.RowsFixed.Shown, 1),
                    $"A string's one value took a row added or deleted: {text.WhyNotAddRow}, {text.WhyNotDeleteRows}, {text.Shown.RowCount} rows");
                Write(window, Grid(), (0, 1), "hi");
                Submit(text);
                Assert.True((string?)keys.StringGet("greeting") == "hi" && keys.KeyTimeToLive("greeting") is { } kept && kept > TimeSpan.Zero,
                    "Writing a string's value took its time to live away");

                // A key's time to live set, then taken away.
                window.DatabaseExplorer.Choose(Key("tags"));
                Assert.True(window.Perform(AppActions.DatabaseExpire), "Set Time to Live did not run");
                Ui.WaitFor(() => window.Popup is Passenger.App.Vcs.NamePopup, "the time to live's question");
                Passenger.App.Vcs.NamePopup life = (Passenger.App.Vcs.NamePopup)window.Popup!;
                life.Text = "600";
                Task given = life.SubmitAsync();
                Ui.Landed(() => given.IsCompleted, "the time to live given");
                Ui.WaitFor(() => keys.KeyTimeToLive("tags") is { TotalSeconds: > 500 }, () => window.Database.Said.English);
                Ui.WaitFor(() => set.Header?.English.StartsWith("set · expires in", StringComparison.Ordinal) == true, () => $"the set's tab's header says {set.Header?.English}");

                // A console of Redis's commands, its replies as rows and completion of its commands and keys.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Cache"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
                Assert.EndsWith(".redis", window.EditorArea.Active!.Path, StringComparison.Ordinal);
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "HGETALL user:1");
                Assert.True(console.Results is [{ Error: null, Sets: [{ RowCount: 2 } pairs] }] && pairs.Columns is ["name", "value"], console.Said.English);
                Run(window, "ZRANGE scores 0 -1 WITHSCORES");
                Assert.True(console.Results is [{ Error: null, Sets: [{ RowCount: 2 } scored] }] && scored.Cell(0, 0) == "ada" && scored.Cell(1, 1) == "7", console.Said.English);
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
                window.KeyTextInput("H");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("HGETALL"), () => $"the commands, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                Replace(window, "HGETALL ");
                window.KeyTextInput("u");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("user:1"), () => $"the keys, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Cache"));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                Replace(window, "DEL tags");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => console.Said.English == Refusals.ReadOnlyConnection("Cache").Shown, () => console.Said.English);
                Assert.True(keys.KeyExists("tags"), "A read-only connection's DEL deleted the key");
                object read = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Cache", sql: "GET greeting"), "an agent's read of a string", TimeSpan.FromMinutes(1));
                Assert.Equal("hi", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(read)).Sets[0].Rows[0][0]);
                Assert.DoesNotContain(Password, console.Said.English + window.Database.Said.English, StringComparison.Ordinal);

                // A database of more keys than are listed says so under them.
                DatabaseTests.Open(window, "db1");
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Note && r.Title.StartsWith($"Only the first {Numbers.Said(1000)} keys are listed", StringComparison.Ordinal));

                // Made by hand, its password inside its configuration kept apart, the connection signs in by it where an agent reads through it.
                MadeByHand(window, DatabaseKind.Redis, "Hand", configuration);
                object handRead = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Hand", sql: "GET greeting"),
                    "an agent's read through the connection made by hand", TimeSpan.FromMinutes(1));
                Passenger.App.Mcp.DatabaseQueryResult hand = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(handRead));
                Assert.True(hand.Error is null && hand.Sets[0].Rows[0][0] == "hi", $"An agent's read through the connection made by hand answered {hand.Error}");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
        string[] held = Docker.Held(volumes);
        Assert.True(held.Length == 0, $"Removing {image}'s container left its anonymous volumes {string.Join(", ", held)}, which nothing mounts again");
    }

    /// <summary>Whether Redis takes connections, the shop's keys put back as the test begins with them once it does.</summary>
    private static async Task<bool> RedisMadeAsync(string configuration)
    {
        try
        {
            StackExchange.Redis.ConfigurationOptions options = StackExchange.Redis.ConfigurationOptions.Parse(configuration);
            options.ConnectTimeout = 2000;
            await using StackExchange.Redis.ConnectionMultiplexer redis = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(options);
            StackExchange.Redis.IDatabase keys = redis.GetDatabase();
            await keys.KeyDeleteAsync(["greeting", "user:1", "queue", "tags", "scores", "events", "long"]);
            await keys.StringSetAsync("greeting", "hello", TimeSpan.FromHours(1));
            await keys.HashSetAsync("user:1", [new("name", "Ada"), new("city", "Oslo")]);
            await keys.ListRightPushAsync("queue", ["a", "b", "c"]);
            await keys.SetAddAsync("tags", ["red", "blue"]);
            await keys.SortedSetAddAsync("scores", [new("ada", 3), new("bob", 5)]);
            await keys.StreamAddAsync("events", [new("kind", "signup"), new("who", "ada")]);
            await keys.ListRightPushAsync("long", [.. Enumerable.Range(0, 10001).Select(i => (StackExchange.Redis.RedisValue)i)]);
            StackExchange.Redis.IDatabase more = redis.GetDatabase(1);
            KeyValuePair<StackExchange.Redis.RedisKey, StackExchange.Redis.RedisValue>[] many = [.. Enumerable.Range(0, 1001)
                .Select(i => KeyValuePair.Create((StackExchange.Redis.RedisKey)$"k{i.ToString(CultureInfo.InvariantCulture)}", (StackExchange.Redis.RedisValue)i))];
            await more.KeyDeleteAsync([.. many.Select(k => k.Key)]);
            await more.StringSetAsync(many);
            return true;
        }
        catch (Exception unready) when (unready is StackExchange.Redis.RedisException or TimeoutException)
        {
            return false;
        }
    }

    /// <summary>DynamoDB Local in a container of the test's own: found by its project's SDK, explored to a table's keys, its
    /// items as rows with the chosen one's tree; changes submitted in one transaction, one changed since refusing them, keys
    /// of long numbers and of bytes written exactly, more changes than one transaction refused, paging past a sort's 10,000;
    /// a console's PartiQL, completion of a table's attributes, a read-only mark refusing an UPDATE, and an agent's read.</summary>
    private static void Dynamo()
    {
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbdynamo";
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "-p", "127.0.0.1::8000", DynamoImage]);
            string endpoint = $"http://127.0.0.1:{Published(name, 8000)}";
            using Amazon.DynamoDBv2.AmazonDynamoDBClient dynamo = new(new Amazon.Runtime.BasicAWSCredentials("local", "local"),
                new Amazon.DynamoDBv2.AmazonDynamoDBConfig { ServiceURL = endpoint, AuthenticationRegion = "us-east-1", MaxErrorRetry = 0 });
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(() => DynamoMadeAsync(dynamo), TimeSpan.FromMinutes(2))),
                $"{DynamoImage} to take connections and hold the shop's orders", TimeSpan.FromMinutes(3)), $"{DynamoImage} never took connections");
            Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>? Order(string id) =>
                Ui.Await(dynamo.GetItemAsync("orders", new() { ["id"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = id } }), $"order {id}").Item is { Count: > 0 } item ? item : null;
            string folder = TestFolders.Create("database-dynamo");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"AWSSDK.DynamoDBv2\" Version=\"4.1.0.3\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Orders":"ServiceURL={{{endpoint}}};Region=us-east-1;AccessKey=local;SecretKey=local"}}""");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Orders"), () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.DynamoDb, window.Database.Sources.Single(s => s.Name == "Orders").Kind);
                foreach (string row in (string[])["Orders", "us-east-1", "Tables", "orders", "Keys"])
                {
                    DatabaseTests.Open(window, row);
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Key && r.Title == "partition key id (S)");

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Items did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, () => $"the orders as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                int named = Array.IndexOf(data.Rows!.Columns, "name");
                int qty = Array.IndexOf(data.Rows.Columns, "qty");
                int note = Array.IndexOf(data.Rows.Columns, "note");
                int Row(string order) => Enumerable.Range(0, data.Rows!.RowCount).Single(r => data.Rows.Cell(r, named) == order);
                Assert.True(data.Shown!.IsAbsent(Row("coffee"), note) && !data.Shown.IsAbsent(Row("milk"), note), "A missing attribute reads as a null one does");
                Assert.Equal(["Add Item", "Delete Items"], new[] { AppActions.DatabaseAddRow, AppActions.DatabaseDeleteRows }
                    .Select(id => window.Actions[id]!.TitleWhere(window.Actions.Context()).English));
                grid.Choose((Row("tea"), named), (Row("tea"), named));
                DocumentTree tree = Tab<DocumentTree>(window, "DatabaseTabDocument");
                Ui.WaitFor(() => tree.Rows.Any(r => r.Name == "address" && r.Value == "1 field"), () => string.Join(", ", tree.Rows.Select(r => $"{r.Name}={r.Value}")));
                Write(window, grid, (Row("tea"), qty), "7");
                Write(window, grid, (Row("coffee"), note), "decaf");
                grid.Choose((Row("milk"), named), (Row("milk"), named));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Items did not run");
                Write(window, grid, (data.Shown.RowCount - 1, Array.IndexOf(data.Rows.Columns, "id")), "0004");
                Write(window, grid, (data.Shown.RowCount - 2, named), "02134");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("2 items changed, 1 item deleted, 1 item added")).English, data.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.Equal("7", Order("1")!["qty"].N);
                Assert.Equal("decaf", Order("2")!["note"].S);
                Assert.Null(Order("3"));
                Assert.Equal("02134", Order("0004")!["name"].S);
                Ui.Await(dynamo.UpdateItemAsync(new Amazon.DynamoDBv2.Model.UpdateItemRequest
                {
                    TableName = "orders", Key = new() { ["id"] = new Amazon.DynamoDBv2.Model.AttributeValue { S = "2" } }, UpdateExpression = "SET qty = :q",
                    ExpressionAttributeValues = new() { [":q"] = new Amazon.DynamoDBv2.Model.AttributeValue { N = "6" } },
                }), "coffee changed elsewhere");
                Write(window, grid, (Row("coffee"), qty), "9");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !data.Reading && data.Said.English.Contains("changed since it was read", StringComparison.Ordinal), () => data.Said.English);
                Assert.Equal("6", Order("2")!["qty"].N);
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");

                DatabaseTableTab Items(string table, int rows)
                {
                    window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == table));
                    Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Items of {table} did not run");
                    Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: var read } tab && tab.Table.Name == table && read == rows,
                        () => $"{table}'s items as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                    return window.EditorArea.Active!.DatabaseTable!;
                }
                bool Held(string table, string key, Amazon.DynamoDBv2.Model.AttributeValue value) =>
                    Ui.Await(dynamo.GetItemAsync(table, new() { [key] = value }), $"{table}'s item").Item is { Count: > 0 };
                void Submitted(DatabaseTableTab tab)
                {
                    Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                    Ui.WaitFor(() => tab.Edits.IsEmpty && !tab.Reading, () => tab.Said.English);
                }

                // A number key is read and found again by its digits exactly, past a decimal's 28 too: each item deleted is its own.
                DatabaseTableTab ledger = Items("ledger", 4);
                int n = Array.IndexOf(ledger.Rows!.Columns, "n");
                foreach (string number in (string[])["100000000000000000001", "123456789012345678901234567890123"])
                {
                    int at = Enumerable.Range(0, 4).Single(r => ledger.Rows.Cell(r, n) == number);
                    Tab<CellGrid>(window, "DatabaseTabResults").Choose((at, n), (at, n));
                    Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Items did not run");
                }
                Submitted(ledger);
                Assert.Equal([false, true, false, true], ((string[])["100000000000000000001", "100000000000000000000", "123456789012345678901234567890123", "123456789012345678901234567890124"])
                    .Select(number => Held("ledger", "n", new Amazon.DynamoDBv2.Model.AttributeValue { N = number })));

                // A binary key is written as bytes: an item changed and one deleted by the key read, one added by its 0x hex.
                DatabaseTableTab blobs = Items("blobs", 2);
                CellGrid blobbed = Tab<CellGrid>(window, "DatabaseTabResults");
                (int b, int v) = (Array.IndexOf(blobs.Rows!.Columns, "b"), Array.IndexOf(blobs.Rows.Columns, "v"));
                int Blob(string base64) => Enumerable.Range(0, blobs.Rows!.RowCount).Single(r => blobs.Rows.Cell(r, b) == base64);
                Write(window, blobbed, (Blob("AQID"), v), "z");
                blobbed.Choose((Blob("BAUG"), v), (Blob("BAUG"), v));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Items did not run");
                Write(window, blobbed, (blobs.Shown!.RowCount - 1, b), "0x0708");
                Write(window, blobbed, (blobs.Shown.RowCount - 2, v), "c");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("1 item changed, 1 item deleted, 1 item added")).English, blobs.EditsSaid.English);
                Submitted(blobs);
                Amazon.DynamoDBv2.Model.AttributeValue Bytes(params byte[] bytes) => new() { B = new MemoryStream(bytes) };
                Assert.Equal("z", Ui.Await(dynamo.GetItemAsync("blobs", new() { ["b"] = Bytes(1, 2, 3) }), "the first blob").Item["v"].S);
                Assert.Equal((false, true), (Held("blobs", "b", Bytes(4, 5, 6)), Held("blobs", "b", Bytes(7, 8))));

                // More changes than one transaction writes are refused whole; the own order pages past the 10,000 items a sort reads.
                DatabaseTableTab bulk = Items("bulk", 100);
                CellGrid bulked = Tab<CellGrid>(window, "DatabaseTabResults");
                int k = Array.IndexOf(bulk.Rows!.Columns, "k");
                string first = bulk.Rows.Cell(0, k);
                bulked.Choose((0, k), (99, k));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Items did not run");
                Write(window, bulked, (bulk.Shown!.RowCount - 1, k), "extra");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("100 items deleted, 1 item added")).English, bulk.EditsSaid.English);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => !bulk.Reading && bulk.Said.English == Refusals.TooManyItemChanges(101, 100).English, () => bulk.Said.English);
                Assert.Equal((true, false), (Held("bulk", "k", new() { S = first }), Held("bulk", "k", new() { S = "extra" })));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                Ui.Await(bulk.LoadAsync(11900), "the bulk items' last page");
                Ui.WaitFor(() => !bulk.Reading && bulk.Rows is { RowCount: 100, More: false, Offset: 11900 }, () => $"{bulk.Rows?.RowCount} items read past 10,000 ({bulk.Said.English})");
                bulked = Tab<CellGrid>(window, "DatabaseTabResults");
                Ui.Click(bulked, bulked.SortArrow(Array.IndexOf(bulk.Rows!.Columns, "v")).Center);
                Ui.WaitFor(() => !bulk.Reading && bulk.Rows?.OrderedBy is not null, () => bulk.Said.English);
                Assert.Contains($"the first {Numbers.Said(10000)} items read", bulk.Header?.English, StringComparison.Ordinal);

                // A console of PartiQL, completion of a table's attributes, a read-only mark and an agent's read.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Orders"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "SELECT * FROM \"orders\" WHERE qty > 1");
                Assert.True(console.Results is [{ Error: null }], console.Said.English);
                DatabaseRows found = console.Results[0].Sets[0];
                Assert.Equal(["coffee", "tea"], Enumerable.Range(0, found.RowCount).Select(r => found.Cell(r, Array.IndexOf(found.Columns, "name"))).Order());
                CodeEditor editor = window.EditorArea.CodeEditor;
                Replace(window, "SELECT  FROM \"orders\"");
                editor.Selections = SelectionSet.Single("SELECT ".Length);
                window.KeyTextInput("q");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("qty"), () => $"the orders' attributes, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Orders"));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                Replace(window, "UPDATE \"orders\" SET qty = 0 WHERE id = '1'");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => console.Said.English == Refusals.ReadOnlyConnection("Orders").Shown, () => console.Said.English);
                Assert.Equal("7", Order("1")!["qty"].N);
                object read = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Orders", sql: "SELECT name FROM \"orders\" WHERE id = '1'"),
                    "an agent's read of an item", TimeSpan.FromMinutes(1));
                Assert.Equal("tea", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(read)).Sets[0].Rows[0][0]);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>Cassandra in a container of the test's own, its heap held small: its connection found in the folder's settings
    /// by the driver's keys, its explorer down to a table's partition and clustering keys and its index, its rows in the
    /// grid in the table's order, edits refused as CQL's own, a filter among the first rows read saying so; a console of
    /// CQL, completion of a table's columns, a read-only mark refusing an UPDATE, and an agent's read; a connection made by
    /// hand shared with a second window on the folder, whose close leaves it the cluster this window's queries run on.</summary>
    private static void CassandraCluster()
    {
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbcassandra";
        try
        {
            Docker.Run(["run", "-d", "--name", name, "--label", Docker.RunLabel, "--memory", "1.5g", "-e", "MAX_HEAP_SIZE=512M", "-e", "HEAP_NEWSIZE=128M",
                "-p", "127.0.0.1::9042", CassandraImage]);
            int port = Published(name, 9042);
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(() => CassandraMadeAsync(port), TimeSpan.FromMinutes(4))),
                $"{CassandraImage} to answer a query and hold the shop's orders", TimeSpan.FromMinutes(5)), $"{CassandraImage} never answered a query");
            string folder = TestFolders.Create("database-cassandra");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"CassandraCSharpDriver\" Version=\"3.23.0\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Orders":"Contact Points=127.0.0.1;Port={{{port}}};Default Keyspace=shop"}}""");
            // Kept, the folder's state lists a connection made by hand in each window on it by one id.
            string state = TestFolders.Create("database-cassandra-state");
            MainWindow window = Ui.Keeping(folder, state);
            int clusters = CassandraClusters.Made;
            Guid orders;
            Guid kept = Guid.Empty;
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Orders"), () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.Cassandra, window.Database.Sources.Single(s => s.Name == "Orders").Kind);
                orders = window.Database.Sources.Single(s => s.Name == "Orders").Id;
                foreach (string row in (string[])["Orders", "shop", "Tables", "orders", "Keys"])
                {
                    DatabaseTests.Open(window, row);
                }
                string[] keys = [.. window.DatabaseExplorer.Rows.Where(r => r.Kind == DatabaseNodeKind.Key).Select(r => r.Title)];
                Assert.True(keys is ["partition key (customer)", "clustering key (at DESC)"], $"The table's keys read {string.Join(", ", keys)}");
                DatabaseTests.Open(window, "Indexes");
                string[] indexes = [.. window.DatabaseExplorer.Rows.Where(r => r.Kind == DatabaseNodeKind.Index).Select(r => r.Title)];
                Assert.True(indexes is ["orders_name on name"], $"The table's indexes read {string.Join(", ", indexes)}");

                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 }, () => $"the orders as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
                Assert.Equal(["customer", "at", "name", "qty", "tags"], data.Rows!.Columns);
                Assert.Equal(["ann 2 coffee", "ann 1 tea", "bob 1 milk"], Enumerable.Range(0, 3).Select(r => $"{data.Rows.Cell(r, 0)} {data.Rows.Cell(r, 1)} {data.Rows.Cell(r, 2)}")
                    .OrderBy(r => r[..3], StringComparer.Ordinal));
                Assert.Equal("[\"hot\"]", data.Rows.Cell(Enumerable.Range(0, 3).Single(r => data.Rows.Cell(r, 2) == "tea"), 4));
                Assert.Equal(Refusals.NoRowEdits("Cassandra").Shown, data.WhyNotEdited?.Shown);

                // A table filtered here among the rows a tab reads says it read the first 10,000 alone, its pages those of what was read.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "events"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 100, Table.Name: "events" },
                    () => $"the events as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
                DatabaseTableTab events = window.EditorArea.Active!.DatabaseTable!;
                Filter(window, "what", "Equals", "e10000");
                Ui.WaitFor(() => !events.Reading && events.Rows?.RowCount <= 1, () => $"the events filtered ({events.Said})");
                Assert.True(events.Rows is { More: false } && events.Header?.English.Contains($"the first {Numbers.Said(10000)} rows read", StringComparison.Ordinal) == true,
                    $"A filter among the first rows read said {events.Header?.English}, {events.Rows?.RowCount} rows, more: {events.Rows?.More}");

                // A console of CQL, completion of a table's columns, a read-only mark and an agent's read.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Orders"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
                Assert.Equal(Passenger.Languages.Language.Cql, window.EditorArea.Active!.Language);
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "SELECT name, qty FROM orders WHERE customer = 'ann'");
                Assert.True(console.Results is [{ Error: null }], console.Said.English);
                DatabaseRows found = console.Results[0].Sets[0];
                Assert.Equal(["coffee", "tea"], Enumerable.Range(0, found.RowCount).Select(r => found.Cell(r, 0)));
                CodeEditor editor = window.EditorArea.CodeEditor;
                Replace(window, "SELECT  FROM orders");
                editor.Selections = SelectionSet.Single("SELECT ".Length);
                window.KeyTextInput("q");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("qty"), () => $"the orders' columns, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Orders"));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                Replace(window, "UPDATE orders SET qty = 0 WHERE customer = 'ann' AND at = 1");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => console.Said.English == Refusals.ReadOnlyConnection("Orders").Shown, () => console.Said.English);
                object read = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Orders", sql: "SELECT qty FROM orders WHERE customer = 'ann' AND at = 1"),
                    "an agent's read of a row", TimeSpan.FromMinutes(1));
                Assert.Equal("2", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(read)).Sets[0].Rows[0][0]);

                // One cluster, held for the connection, served the explorer, the tables' pages, the console, completion and the agent.
                Assert.True(CassandraClusters.Made == clusters + 1 && CassandraClusters.Holds(orders),
                    $"The connection's work made {CassandraClusters.Made - clusters} clusters, {(CassandraClusters.Holds(orders) ? "one held" : "none held")}, where one held served it all");

                // A second window on the folder, its agent reading on the cluster, closed mid-query leaves this one the cluster.
                MadeByHand(window, DatabaseKind.Cassandra, "Kept", $"Contact Points=127.0.0.1;Port={port};Default Keyspace=shop");
                kept = window.Database.Sources.Single(s => s.Name == "Kept").Id;
                int made = CassandraClusters.Made;
                MainWindow other = Ui.Keeping(folder, state);
                try
                {
                    other.ShowToolWindow(ToolWindowIds.Database);
                    Ui.WaitFor(() => other.Database.Discovered && !other.Database.Busy && other.Database.Find(kept) is not null, () => other.Database.Said.English);
                    object near = Ui.Await(new Passenger.App.Mcp.PassengerTools(other).Database(connection: "Kept", sql: "SELECT name FROM orders WHERE customer = 'bob'"),
                        "the second window's agent's read", TimeSpan.FromMinutes(1));
                    Assert.Equal("milk", Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(near)).Sets[0].Rows[0][0]);
                    window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == kept));
                    Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                    Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } opened && opened != console, "a console of the connection made by hand");
                    Replace(window, "SELECT name FROM orders WHERE customer = 'ann'");
                    Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                }
                finally
                {
                    other.Close();
                }
                SqlConsole shared = window.EditorArea.ActiveGroup.Console!.Console!;
                Ui.WaitFor(() => !shared.Running && shared.Results.Count == 1, () => shared.Said.English, TimeSpan.FromMinutes(1));
                Assert.True(shared.Results[0].Error is null, $"The query run as the second window closed failed: {shared.Said}");
                window.EditorArea.CodeEditor.Focus();
                Run(window, "SELECT qty FROM orders WHERE customer = 'bob'");
                Assert.True(shared.Results is [{ Error: null }] && shared.Results[0].Sets[0].Cell(0, 0) == "1", $"The query after the second window closed failed: {shared.Said}");
                Assert.True(CassandraClusters.Made == made && CassandraClusters.Holds(kept),
                    $"The second window's close left {CassandraClusters.Made - made} clusters made since and {(CassandraClusters.Holds(kept) ? "one" : "none")} held, where its first served both windows");
            }
            finally
            {
                window.Close();
            }
            Assert.False(CassandraClusters.Holds(orders) || CassandraClusters.Holds(kept), "A connection's cluster was still held once the last window on it closed");
        }
        finally
        {
            Docker.Remove(name);
        }
    }

    /// <summary>IBM Netezza on a server of the person's own (NZ_DEV_*; NZ_DEV_SCHEMA its fixture's schema, ADMIN where
    /// it names none), which no container stands in for: a fixture table and view made there when
    /// NZ_DEV_ALLOW_FIXTURE_DDL allows it and dropped after, its connection found in the folder's settings, its explorer
    /// down to the fixture's keys, rows and DDL, a connection made by hand and kept, a console's query and plan,
    /// completion, agents' reads, and a read-only mark refusing an UPDATE. Skipped where NZ_DEV_* are not set.</summary>
    private static void NetezzaServer()
    {
        string? host = Environment.GetEnvironmentVariable("NZ_DEV_HOST");
        string? database = Environment.GetEnvironmentVariable("NZ_DEV_DATABASE");
        string? user = Environment.GetEnvironmentVariable("NZ_DEV_USER");
        string? password = Environment.GetEnvironmentVariable("NZ_DEV_PASSWORD");
        bool ported = int.TryParse(Environment.GetEnvironmentVariable("NZ_DEV_PORT"), out int port);
        Assert.SkipWhen(host is null || database is null || user is null || password is null || !ported,
            "NZ_DEV_HOST, NZ_DEV_PORT, NZ_DEV_DATABASE, NZ_DEV_USER and NZ_DEV_PASSWORD, which name a Netezza server of the person's own, are not set");
        string allow = Environment.GetEnvironmentVariable("NZ_DEV_ALLOW_FIXTURE_DDL") ?? string.Empty;
        Assert.SkipWhen(allow is "" or "0" or "false" or "False" or "FALSE" or "no" or "No",
            "NZ_DEV_ALLOW_FIXTURE_DDL does not allow the fixture table this test makes on the Netezza server");
        string schema = Environment.GetEnvironmentVariable("NZ_DEV_SCHEMA") is { Length: > 0 } named ? named : "ADMIN";
        string connection = new NzConnectionStringBuilder
        {
            Host = host ?? string.Empty, Port = port, Database = database ?? string.Empty,
            UserName = user ?? string.Empty, Password = password ?? string.Empty,
        }.ConnectionString;
        string table = $"PASSENGER_NZ_{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}";
        string view = table + "_V";
        static string Quoted(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        string full = $"{Quoted(schema)}.{Quoted(table)}";
        void Execute(string sql)
        {
            using NzConnection opened = new(connection);
            opened.Open();
            using DbCommand command = opened.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        bool Exists(string name)
        {
            using NzConnection opened = new(connection);
            opened.Open();
            using DbCommand command = opened.CreateCommand();
            command.CommandText = "SELECT count(*) FROM _v_object_data WHERE DBNAME=@db AND UPPER(OBJNAME)=UPPER(@name)";
            foreach ((string parameter, object? value) in (ReadOnlySpan<(string, object?)>)[("@db", database ?? string.Empty), ("@name", name)])
            {
                DbParameter bound = command.CreateParameter();
                bound.ParameterName = parameter;
                bound.Value = value ?? DBNull.Value;
                command.Parameters.Add(bound);
            }
            return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
        }
        // A fixture a failed run left under this run's name goes first; Netezza's DROP takes no IF EXISTS.
        if (Exists(view))
        {
            Execute($"DROP VIEW {Quoted(schema)}.{Quoted(view)}");
        }
        if (Exists(table))
        {
            Execute($"DROP TABLE {full}");
        }
        Execute($"CREATE TABLE {full} (ID INTEGER NOT NULL, CUSTOMER VARCHAR(20) NOT NULL, QTY BIGINT, PRICE NUMERIC(12,2)) DISTRIBUTE ON (ID) ORGANIZE ON (CUSTOMER)");
        Execute($"ALTER TABLE {full} ADD CONSTRAINT {Quoted("PK_" + table)} PRIMARY KEY (ID)");
        // Netezza's INSERT takes one row a statement.
        Execute($"INSERT INTO {full} VALUES (1, 'ann', 2, 9.50)");
        Execute($"INSERT INTO {full} VALUES (2, 'bob', 1, 3.25)");
        Execute($"INSERT INTO {full} VALUES (3, 'ann', 5, 12.00)");
        Execute($"CREATE VIEW {Quoted(schema)}.{Quoted(view)} AS SELECT ID, CUSTOMER FROM {full}");
        string folder = TestFolders.Create("database-netezza");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"JustyBase.NetezzaDriver\" Version=\"1.14.2\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        string written = connection.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings": {"Warehouse": "{{{written}}}"}}""");
        string state = TestFolders.Create("database-netezza-state");
        MainWindow window = Ui.Keeping(folder, state);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Warehouse"), () => window.Database.Said.English);
            Assert.Equal(DatabaseKind.Netezza, window.Database.Sources.Single(s => s.Name == "Warehouse").Kind);
            void OpenRow(string row)
            {
                if (window.DatabaseExplorer.Rows.Any(r => r.Title == row && r.Expands && !r.IsExpanded && r.Source.Name == "Warehouse"))
                {
                    DatabaseNode next = window.DatabaseExplorer.Rows.First(r => r.Title == row && r.Expands && !r.IsExpanded && r.Source.Name == "Warehouse");
                    window.DatabaseExplorer.Choose(next);
                    Ui.Await(window.DatabaseExplorer.ToggleAsync(next), $"{row} to open");
                    Assert.True(next.IsExpanded, $"{row} did not open: {window.Database.Said}");
                }
            }
            foreach (string row in (string[])["Warehouse", database ?? string.Empty, schema, "Tables", "Views", table, "Keys"])
            {
                OpenRow(row);
            }
            string[] laid = [.. window.DatabaseExplorer.Rows.Where(r => r.Kind == DatabaseNodeKind.Key && r.Source.Name == "Warehouse").Select(r => r.Title)];
            Assert.True(laid.SequenceEqual([$"PK_{table} · PRIMARY KEY · ID", "DISTRIBUTION · ID", "ORGANIZE · CUSTOMER"]),
                $"Netezza's table read its keys as {string.Join(", ", laid)}");

            // The table's rows as a page, its changes refused as statements alone write it.
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == table));
            Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
            Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Reading: false, Rows.RowCount: 3 },
                () => $"the fixture as rows ({window.EditorArea.Active?.DatabaseTable?.Said.English})");
            DatabaseTableTab data = window.EditorArea.Active!.DatabaseTable!;
            Assert.Equal(["ID", "CUSTOMER", "QTY", "PRICE"], data.Rows!.Columns);
            Assert.Equal(["ann", "bob", "ann"], Enumerable.Range(0, 3).Select(r => data.Rows.Cell(r, 1)));
            Assert.Equal(Refusals.NoRowEdits(DatabaseKind.Netezza.Engine.Title).Shown, data.WhyNotEdited?.Shown);

            // Its DDL written from its catalog, with its distribution and organization.
            Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
            Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith($"{table}.sql", StringComparison.Ordinal) == true && !window.Database.Busy,
                () => window.Database.Said.English);
            string ddl = window.EditorArea.Active!.Text.Snapshot.ToString();
            Assert.True(ddl.Contains("CREATE TABLE", StringComparison.Ordinal) && ddl.Contains("PRIMARY KEY", StringComparison.Ordinal)
                && ddl.Contains("DISTRIBUTE ON (\"ID\")", StringComparison.Ordinal) && ddl.Contains("ORGANIZE ON (\"CUSTOMER\")", StringComparison.Ordinal),
                $"Netezza's table DDL read otherwise: {ddl}");

            // A connection made by hand through the dialog is kept for the folder, its password in the credential store.
            MadeByHand(window, DatabaseKind.Netezza, "Kept", connection);
            DatabaseSource kept = window.Database.Sources.Single(s => s.Name == "Kept");
            Assert.Equal(DatabaseKind.Netezza, kept.Kind);
            Assert.Contains(password!, SystemCredentials.Read(DatabaseController.CredentialService, kept.Account), StringComparison.Ordinal);
            window.Close();

            // Reopened on the same state, it is there again with its secret kept apart, never in the state file.
            window = Ui.Keeping(folder, state);
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Kept" && s.SecretKept),
                () => window.Database.Said.English);
            string keptState = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(state, "workspaces"), "database.json", SearchOption.AllDirectories)));
            Assert.Contains("Kept", keptState, StringComparison.Ordinal);
            Assert.DoesNotContain(password!, keptState, StringComparison.Ordinal);
            // Its string as kept holds none of its builder's defaults, which the driver reads back as it would.
            Assert.DoesNotContain("MinPoolSize", keptState, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ConnectionIdleTimeout", keptState, StringComparison.OrdinalIgnoreCase);

            // A console's query, completion of the table's columns, its plan from the notice its driver sends, an agent's query refused and its look at the table.
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Warehouse"));
            Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console with its results under it");
            SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
            Run(window, $"SELECT ID, CUSTOMER FROM {table} ORDER BY ID");
            Assert.True(console.Results is [{ Error: null }], console.Said.English);
            Assert.Equal(["ann", "bob", "ann"], Enumerable.Range(0, 3).Select(r => console.Results[0].Sets[0].Cell(r, 1)));
            CodeEditor editor = window.EditorArea.CodeEditor;
            Replace(window, $"SELECT  FROM {table} p");
            editor.Selections = SelectionSet.Single("SELECT ".Length);
            window.KeyTextInput("p");
            window.KeyTextInput(".");
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("CUSTOMER"),
                () => $"the fixture's columns, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
            Ui.Press(window, "ESCAPE");
            Replace(window, $"SELECT CUSTOMER FROM {table} ORDER BY CUSTOMER");
            Assert.True(window.Perform(AppActions.DatabaseExplain), "Explain Plan did not run");
            Ui.WaitFor(() => console.Plan is not null || (!console.Running && console.Said.English.Length > 0), () => console.Said.English, TimeSpan.FromMinutes(1));
            Assert.True(console.Plan is not null && SqlPlans.Each(console.Plan).Any(s => s.Operation.English.Contains("Scan", StringComparison.Ordinal)),
                $"Netezza's plan read as {console.Plan}: {console.Said.English}");
            Task<object> read = new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Warehouse", sql: $"SELECT CUSTOMER FROM {table} WHERE ID = 2");
            Ui.WaitFor(() => read.IsCompleted, "an agent's query to be refused");
            Assert.Equal(Passenger.App.Mcp.HeldReads.WhyNot(DatabaseKind.Netezza), read.Exception?.InnerException?.Message);
            object described = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Kept", table: table), "an agent's look at the table through the kept connection", TimeSpan.FromMinutes(1));
            Assert.Contains(Assert.IsType<Passenger.App.Mcp.DatabaseTableInfo>(described).Columns, c => c.Name == "CUSTOMER");

            // A read-only mark refuses a change, and the view's DDL is its definition.
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Warehouse"));
            Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
            Replace(window, $"UPDATE {table} SET QTY = 0 WHERE ID = 1");
            Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
            Ui.WaitFor(() => console.Said.English == Refusals.ReadOnlyConnection("Warehouse").Shown, () => console.Said.English);
            foreach (string row in (string[])["Warehouse", database ?? string.Empty, schema, "Views"])
            {
                OpenRow(row);
            }
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.View && r.Title == view));
            Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
            Ui.WaitFor(() => window.EditorArea.Active?.Name.EndsWith($"{view}.sql", StringComparison.Ordinal) == true && !window.Database.Busy,
                () => window.Database.Said.English);
            Assert.Contains("CREATE VIEW", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            window.Close();
            Execute($"DROP VIEW {Quoted(schema)}.{Quoted(view)}");
            Execute($"DROP TABLE {full}");
        }
    }

    /// <summary>PostgreSQL signed in to through AWS with no password kept, AWS a stand-in (<see cref="StandInAws"/>): one found
    /// connection by IAM authentication, its token from a credential_process profile, checked as RDS does by a proxy before the
    /// server (<see cref="PostgresIamProxy"/>); one by a Secrets Manager secret through an IAM Identity Center profile, refused
    /// until Sign In opens the device sign-in's page and the person approves it, then read as the secret's user, by an agent
    /// too.</summary>
    private static void AwsSignIns(string image)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The profile's credential_process is a shell script");
        string name = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}dbawspg";
        using StandInAws aws = new();
        Environment.SetEnvironmentVariable(AwsProfiles.EndpointVariable, aws.Root);
        try
        {
            RunPostgresOverSsl(name, image);
            int port = Published(name, 5432);
            string admin = $"Host=127.0.0.1;Port={port};Username=postgres;Password={Password};Database=postgres;Pooling=false";
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(() => AwsUsersMadeAsync(admin), TimeSpan.FromMinutes(2))),
                $"{image} to take connections and hold the users AWS signs in as", TimeSpan.FromMinutes(3)), $"{image} never took connections");
            // RDS's own check stands before the server, which trusts the user an IAM token signs in as.
            Docker.Run("exec", name, "sh", "-c", "sed -i '1i host all iam_user all trust' \"$PGDATA/pg_hba.conf\"");
            Ui.Await(Waiting.Apart(() => AwsUsersMadeAsync(admin, reload: true)), "the server to read its access rules again");
            using PostgresIamProxy rds = new(port, "stand-in-process-secret");
            string home = Path.Combine(AwsProfiles.Home, ".aws");
            Directory.CreateDirectory(home);
            string process = Path.Combine(home, "credentials-of-process");
            File.WriteAllText(process, "#!/bin/sh\nprintf '%s' '{\"Version\": 1, \"AccessKeyId\": \"AKIDSTANDINPROCESS\", \"SecretAccessKey\": \"stand-in-process-secret\"}'\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(process, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            File.WriteAllText(Path.Combine(home, "config"), string.Join('\n', "[profile process]", $"credential_process = \"{process}\"", "region = us-east-1", string.Empty,
                "[profile sso]", "sso_session = shop", "sso_account_id = 111122223333", "sso_role_name = Reader", "region = us-east-1", string.Empty,
                "[sso-session shop]", "sso_start_url = https://shop.awsapps.com/start", "sso_region = us-east-1", "sso_registration_scopes = sso:account:access", string.Empty));
            aws.Secrets["shop/reader"] = new System.Text.Json.Nodes.JsonObject { ["username"] = "reader", ["password"] = "from-secrets-manager", ["engine"] = "postgres" }.ToJsonString();
            string folder = TestFolders.Create("database-aws");
            TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"Npgsql\" Version=\"11.0.0\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
            TestFolders.Write(folder, "appsettings.json", $$$"""
                {"ConnectionStrings": {"Iam": "Host=127.0.0.1;Port={{{rds.Port}}};Database=postgres;Username=iam_user", "Secret": "Host=127.0.0.1;Port={{{port}}};Database=postgres",
                    "Warehouse": "Host=127.0.0.1;Port={{{port}}};Database=postgres;Server Compatibility Mode=Redshift"}}
                """);
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Count(s => s.Name is "Iam" or "Secret" or "Warehouse") == 3,
                    () => window.Database.Said.English);
                Assert.Equal(DatabaseKind.Redshift, window.Database.Sources.Single(s => s.Name == "Warehouse").Kind);
                // Each found connection given its sign-in in its settings, which keep it for the folder.
                void SignIn(string connection, int way, string profile, string? secret = null, string? cluster = null)
                {
                    window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == connection));
                    Assert.True(window.Perform(AppActions.DatabaseConnectionEdit), "Edit Database Connection did not run");
                    Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the found connection's settings");
                    DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                    T Field<T>(string field) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == field);
                    Field<ComboBox>("DatabaseSignIn").SelectedIndex = way;
                    ComboBox profiles = Field<ComboBox>("DatabaseAwsProfile");
                    Ui.WaitFor(() => profiles.Items.Contains(profile), () => $"the profiles listed, where it lists {string.Join(", ", profiles.Items)}");
                    profiles.SelectedItem = profile;
                    Field<TextBox>("DatabaseAwsRegion").Text = "us-east-1";
                    Field<TextBox>("DatabaseAwsSecret").Text = secret;
                    Field<TextBox>("DatabaseAwsCluster").Text = cluster;
                    Ui.ClickButton(dialog, "Save and Connect");
                    Ui.WaitFor(() => !dialog.IsVisible && window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible),
                        () => Field<TextBlock>("DatabaseConnectionError").Text ?? "the question whether the sign-in goes to the file's server, none of AWS's own");
                    Ui.ClickButton(window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible), "Send Sign-In");
                }
                SignIn("Iam", 1, "process");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                foreach (string row in (string[])["Iam", "postgres", "public", "Tables"])
                {
                    // Save and Connect opened the connection itself where it could.
                    if (window.DatabaseExplorer.Rows.Any(r => r.Title == row && r.Expands && !r.IsExpanded))
                    {
                        DatabaseTests.Open(window, row);
                    }
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders");
                Assert.True(!rds.Tokens.IsEmpty && rds.Tokens.All(t => t.Wrong is null),
                    $"The proxy refused an IAM token as RDS would: {string.Join("; ", rds.Tokens.Select(t => t.Wrong))}");
                Assert.Contains("X-Amz-Credential=AKIDSTANDINPROCESS%2F", rds.Tokens.First().Token, StringComparison.Ordinal);

                SignIn("Secret", 2, "sso", "shop/reader");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                DatabaseNode secretRow = window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Secret");
                if (!secretRow.IsExpanded)
                {
                    window.DatabaseExplorer.Choose(secretRow);
                    Ui.Await(window.DatabaseExplorer.ToggleAsync(secretRow), "the secret's connection to be refused");
                }
                Assert.False(secretRow.IsExpanded, "A profile with no IAM Identity Center sign-in opened its connection");
                Assert.Equal(Refusals.AwsSignInNeeded("sso").Shown, window.Database.Said.English);
                window.DatabaseExplorer.Choose(secretRow);
                Assert.True(window.Perform(AppActions.DatabaseSignIn), "Sign In did not run");
                Ui.WaitFor(() => window.Actions.Work.Of(AppActions.DatabaseSignIn) is null && SystemCredentials.Read(AwsSso.CredentialService, "shop") is not null,
                    () => $"the device sign-in approved ({window.Actions.Work.Of(AppActions.DatabaseSignIn)?.Stage.Shown ?? window.Status})", TimeSpan.FromMinutes(1));
                Assert.Contains(new Uri(aws.Verification), window.Browsed);
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.True(window.Database.Sources.Single(s => s.Name == "Secret").SignIn is { Kind: CloudSignInKind.AwsSecret },
                    $"The found connection's sign-in was not kept through the refresh after Sign In: {string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} {s.SignIn}"))}");
                foreach (string row in (string[])["Secret", "postgres", "public", "Tables"])
                {
                    // Save and Connect opened the connection itself where it could.
                    if (window.DatabaseExplorer.Rows.Any(r => r.Title == row && r.Expands && !r.IsExpanded))
                    {
                        DatabaseTests.Open(window, row);
                    }
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders" && r.Source.Name == "Secret");
                Assert.All(aws.Read, read => Assert.Equal(("shop/reader", StandInAws.SsoAccessKey), read));
                object answered = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Secret", sql: "SELECT current_user, count(*) FROM orders"),
                    "an agent's read as the secret's user", TimeSpan.FromMinutes(1));
                Passenger.App.Mcp.DatabaseQueryResult answer = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(answered));
                Assert.True(answer.Error is null, $"An agent's read through the secret failed: {answer.Error}");
                Assert.Equal("reader", answer.Sets[0].Rows[0][0]);
                Assert.Equal("2", answer.Sets[0].Rows[0][1]);
                // Sign Out forgets the session's sign-in Passenger kept, so the connection asks the person again.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Secret"));
                Assert.True(window.Perform(AppActions.DatabaseSignOut), "Sign Out did not run");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Said.English.StartsWith("Signed out of AWS profile sso", StringComparison.Ordinal),
                    () => window.Database.Said.English);
                Assert.Null(SystemCredentials.Read(AwsSso.CredentialService, "shop"));

                // Redshift on PostgreSQL's wire, its system views in catalog_history: signed in by IAM as its cluster's user.
                aws.Clusters["shop-warehouse"] = ("IAM:reader", "from-redshift");
                SignIn("Warehouse", 1, "process", cluster: "shop-warehouse");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                foreach (string row in (string[])["Warehouse", "postgres", "public", "Tables", "orders", "Keys"])
                {
                    if (window.DatabaseExplorer.Rows.Any(r => r.Title == row && r.Expands && !r.IsExpanded && r.Source.Name == "Warehouse"))
                    {
                        DatabaseNode next = window.DatabaseExplorer.Rows.First(r => r.Title == row && r.Expands && !r.IsExpanded && r.Source.Name == "Warehouse");
                        window.DatabaseExplorer.Choose(next);
                        Ui.Await(window.DatabaseExplorer.ToggleAsync(next), $"{row} to open");
                        Assert.True(next.IsExpanded, $"{row} did not open: {window.Database.Said}");
                    }
                }
                string[] laid = [.. window.DatabaseExplorer.Rows.Where(r => r.Kind == DatabaseNodeKind.Key && r.Source.Name == "Warehouse").Select(r => r.Title)];
                Assert.True(laid is ["DISTRIBUTION · KEY(customer)", "SORT KEY · placed"], $"Redshift's table read its keys as {string.Join(", ", laid)}");
                Assert.Equal([("shop-warehouse", "postgres", "AKIDSTANDINPROCESS")], aws.Asked.Distinct());
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Warehouse"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } opened && opened.Connection == window.Database.Sources.Single(s => s.Name == "Warehouse").Id,
                    "a console of the Redshift connection");
                SqlConsole warehouse = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "SELECT current_user, name FROM orders ORDER BY placed");
                Assert.True(warehouse.Results is [{ Error: null }], warehouse.Said.English);
                Assert.Equal("IAM:reader", warehouse.Results[0].Sets[0].Cell(0, 0));
                Assert.Equal(["coffee", "tea"], Enumerable.Range(0, warehouse.Results[0].Sets[0].RowCount).Select(r => warehouse.Results[0].Sets[0].Cell(r, 1)));
                Assert.True(window.Perform(AppActions.DatabaseExplain), "Explain Plan did not run");
                Ui.WaitFor(() => warehouse.Plan is not null || warehouse.Said.English.StartsWith("Explain", StringComparison.Ordinal) && !warehouse.Running, () => warehouse.Said.English);
                Assert.True(warehouse.Plan is { Steps: [{ } scan] } sort && sort.Operation.English == "Sort" && scan.Operation.English == "Seq Scan on orders",
                    $"Redshift's plan read as {warehouse.Plan}: {warehouse.Said.English}");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(AwsProfiles.EndpointVariable, null);
            Docker.Remove(name);
        }
    }

    /// <summary>PostgreSQL and MariaDB signed in to by Microsoft Entra ID tokens as Azure's servers take them, as the password
    /// of the account's own user, Entra and Resource Manager a stand-in (<see cref="StandInEntra"/>): a PostgreSQL connection
    /// made before any account is signed in, opening Entra's page and resuming once the person signs in there as ann;
    /// then a MariaDB connection whose dialog signs bob in, lists the servers his subscription holds and takes his, read as
    /// bob, by an agent too.</summary>
    private static void EntraSignIns()
    {
        string pid = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        string postgres = $"ptest{pid}dbentrapg";
        string maria = $"ptest{pid}dbentramy";
        using StandInEntra entra = new();
        Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, entra.Root);
        try
        {
            RunPostgresOverSsl(postgres, PostgresImage);
            Docker.Run(["run", "-d", "--name", maria, "--label", Docker.RunLabel, "-e", $"MARIADB_ROOT_PASSWORD={Password}", "-e", "MARIADB_DATABASE=shop", "-p", "127.0.0.1::3306",
                MariaDbImage]);
            int postgresPort = Published(postgres, 5432);
            int mariaPort = Published(maria, 3306);
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(() => EntraUsersMadeAsync(postgresPort, mariaPort, made: false), TimeSpan.FromMinutes(2))),
                "both servers to take connections", TimeSpan.FromMinutes(3)), "PostgreSQL or MariaDB never took connections");
            Assert.True(Ui.Await(Waiting.Apart(() => EntraUsersMadeAsync(postgresPort, mariaPort, made: true)), "the accounts' users made"), "The accounts' users could not be made");
            entra.Servers.Enqueue(("Microsoft.DBforPostgreSQL/flexibleServers", "shop-pg", "127.0.0.1"));
            entra.Servers.Enqueue(("Microsoft.DBforMySQL/flexibleServers", "shop-mysql", "127.0.0.1"));
            MainWindow window = Ui.OpenFolder(TestFolders.Create("database-entra"), languageServer: false);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                DatabaseConnectionDialog Add(DatabaseKind kind, string name)
                {
                    Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                    Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                    DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                    Field<ComboBox>(dialog, "DatabaseProvider").SelectedIndex = (int)kind;
                    Field<TextBox>(dialog, "DatabaseConnectionName").Text = name;
                    Ui.Click(Field<Button>(dialog, "DatabaseSignInSection"));
                    Field<ComboBox>(dialog, "DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
                    // What choosing Entra ID starts, the accounts read and their servers listed, lands before the dialog is filled.
                    Ui.Settle();
                    return dialog;
                }
                static T Field<T>(DatabaseConnectionDialog dialog, string field) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == field);
                // Entra's page as the browser opened it once the sign-in began, signed in on as the account given.
                void SignInOnEntra(string account, Action begin)
                {
                    int had = window.Browsed.Count;
                    begin();
                    Ui.PumpUntil(() => window.Browsed.Count > had, "Entra's sign-in page opened in the browser", TimeSpan.FromMinutes(1));
                    Uri page = window.Browsed[^1];
                    Assert.Equal("login.microsoftonline.com", page.Host);
                    Ui.Await(Waiting.Apart(() => StandInEntra.ApproveAsync(page, account)), $"{account}'s sign-in on Entra's page", TimeSpan.FromMinutes(1));
                }

                // Connect itself opens the browser and resumes its original read, with no separate Sign In action.
                DatabaseConnectionDialog first = Add(DatabaseKind.Postgres, "Shop on PostgreSQL");
                Field<TextBox>(first, "DatabaseHost").Text = "127.0.0.1";
                Field<NumericUpDown>(first, "DatabasePort").Value = postgresPort;
                Field<TextBox>(first, "DatabaseName").Text = "postgres";
                Assert.False(Field<TextBox>(first, "DatabasePassword").IsEffectivelyVisible, "The password stayed asked for with Entra ID's sign-in chosen");
                SignInOnEntra("ann", () => Ui.Click(Field<Button>(first, "DatabaseConnectionConnect"), settle: false));
                Ui.WaitFor(() => !first.IsVisible && window.Database.Sources.Any(s => s.Name == "Shop on PostgreSQL"),
                    () => $"the connection kept ({Field<TextBlock>(first, "DatabaseConnectionError").Text}, the dialog shown: {first.IsVisible}); the log ends:\n{string.Join('\n', Ui.IdeLog().Split('\n').TakeLast(15))}");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                DatabaseNode postgresRow = window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop on PostgreSQL");
                Assert.True(postgresRow.IsExpanded, "The original connection did not resume after browser authentication");
                Assert.Contains((StandInEntra.AccountOf("ann"), StandInEntra.Tenant, "ossrdbms"), entra.Issued);
                window.DatabaseExplorer.Choose(postgresRow);
                foreach (string row in (string[])["Shop on PostgreSQL", "postgres", "public", "Tables"])
                {
                    if (window.DatabaseExplorer.Rows.Any(r => r.Title == row && r.Expands && !r.IsExpanded))
                    {
                        DatabaseTests.Open(window, row);
                    }
                }
                Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == DatabaseNodeKind.Table && r.Title == "orders" && r.Source.Name == "Shop on PostgreSQL");
                Assert.Contains((StandInEntra.AccountOf("ann"), StandInEntra.Tenant, "ossrdbms"), entra.Issued);

                // The dialog's own Sign In, its servers listed from the account's subscription, one chosen.
                DatabaseConnectionDialog second = Add(DatabaseKind.MySql, "Shop on MySQL");
                ComboBox accounts = Field<ComboBox>(second, "DatabaseEntraAccount");
                Ui.WaitFor(() => accounts.Items.Contains(StandInEntra.AccountOf("ann")), () => $"ann listed among {string.Join(", ", accounts.Items)}");
                SignInOnEntra("bob", () => Ui.Click(Field<Button>(second, "DatabaseEntraSignIn")));
                Ui.WaitFor(() => accounts.SelectedItem as string == StandInEntra.AccountOf("bob"), () => $"bob chosen, where {accounts.SelectedItem} is");
                ComboBox listed = Field<ComboBox>(second, "DatabaseEntraServer");
                Ui.WaitFor(() => listed.Items.OfType<AzureServer>().Any(), () => $"bob's servers listed: {string.Join(", ", listed.Items)}");
                Assert.Equal(["shop-mysql"], listed.Items.OfType<AzureServer>().Select(s => s.Name));
                listed.SelectedItem = listed.Items.OfType<AzureServer>().Single();
                Assert.Equal("127.0.0.1", Field<TextBox>(second, "DatabaseHost").Text);
                Assert.Equal(StandInEntra.Tenant, Field<TextBox>(second, "DatabaseEntraTenant").Text);
                Field<NumericUpDown>(second, "DatabasePort").Value = mariaPort;
                Field<TextBox>(second, "DatabaseName").Text = "shop";
                Ui.ClickButton(second, "Connect");
                Ui.WaitFor(() => !second.IsVisible && window.Database.Sources.Any(s => s.Name == "Shop on MySQL"), () => Field<TextBlock>(second, "DatabaseConnectionError").Text ?? "the connection kept");
                Assert.Equal(new CloudSignIn(CloudSignInKind.AzureEntra, string.Empty, string.Empty) { Account = StandInEntra.AccountOf("bob"), Tenant = StandInEntra.Tenant },
                    window.Database.Sources.Single(s => s.Name == "Shop on MySQL").SignIn);
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                object answered = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Database(connection: "Shop on MySQL", sql: "SELECT CURRENT_USER(), count(*) FROM orders"),
                    "an agent's read as bob", TimeSpan.FromMinutes(1));
                Passenger.App.Mcp.DatabaseQueryResult answer = Assert.Single(Assert.IsType<Passenger.App.Mcp.DatabaseQueryResult[]>(answered));
                Assert.True(answer.Error is null, $"An agent's read through bob's sign-in failed: {answer.Error}");
                Assert.Equal($"{StandInEntra.AccountOf("bob")}@%", answer.Sets[0].Rows[0][0]);
                Assert.Equal("2", answer.Sets[0].Rows[0][1]);
                Assert.Contains((StandInEntra.AccountOf("bob"), StandInEntra.Tenant, "arm"), entra.Issued);
                Assert.Contains((StandInEntra.AccountOf("bob"), StandInEntra.Tenant, "ossrdbms"), entra.Issued);

                // Sign Out on bob's connection forgets bob's sign-in alone, ann's kept.
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop on MySQL"));
                Assert.True(window.Perform(AppActions.DatabaseSignOut), "Sign Out did not run");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Said.English.StartsWith($"Signed out of Microsoft Entra ID as {StandInEntra.AccountOf("bob")}", StringComparison.Ordinal),
                    () => window.Database.Said.English);
                Assert.Equal([StandInEntra.AccountOf("ann")], Ui.Await(Waiting.Apart(() => AzureSignIn.AccountsAsync()), "the accounts still signed in"));
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, "http://127.0.0.1:9/");
            Docker.Remove(postgres);
            Docker.Remove(maria);
        }
    }

    /// <summary>Whether both servers take connections; or, <paramref name="made"/>, the users Entra ID's accounts sign in as
    /// made, each with its token as its password (ann's on PostgreSQL, bob's on MariaDB) and the orders it reads.</summary>
    private static async Task<bool> EntraUsersMadeAsync(int postgres, int maria, bool made)
    {
        try
        {
            await using (Npgsql.NpgsqlConnection connection = new($"Host=127.0.0.1;Port={postgres};Username=postgres;Password={Password};Database=postgres;Pooling=false"))
            {
                await connection.OpenAsync();
                await using Npgsql.NpgsqlCommand command = connection.CreateCommand();
                command.CommandText = !made ? "SELECT 1" : $"CREATE USER \"{StandInEntra.AccountOf("ann")}\" PASSWORD '{StandInEntra.TokenOf("ann", "ossrdbms")}'; "
                    + "CREATE TABLE orders (id int PRIMARY KEY, name text); INSERT INTO orders VALUES (1, 'tea'), (2, 'coffee'); "
                    + $"GRANT SELECT ON orders TO \"{StandInEntra.AccountOf("ann")}\"";
                await command.ExecuteNonQueryAsync();
            }
            await using (MySqlConnector.MySqlConnection connection = new($"Server=127.0.0.1;Port={maria};User ID=root;Password={Password};Database=shop;Pooling=false"))
            {
                await connection.OpenAsync();
                await using MySqlConnector.MySqlCommand command = connection.CreateCommand();
                command.CommandText = !made ? "SELECT 1" : $"CREATE USER '{StandInEntra.AccountOf("bob")}'@'%' IDENTIFIED BY '{StandInEntra.TokenOf("bob", "ossrdbms")}'; "
                    + "CREATE TABLE orders (id int PRIMARY KEY, name text); INSERT INTO orders VALUES (1, 'tea'), (2, 'coffee'); "
                    + $"GRANT SELECT ON shop.* TO '{StandInEntra.AccountOf("bob")}'@'%'";
                await command.ExecuteNonQueryAsync();
            }
            return true;
        }
        catch (Exception unready) when (unready is Npgsql.NpgsqlException or MySqlConnector.MySqlException or IOException or System.Net.Sockets.SocketException)
        {
            return false;
        }
    }

    /// <summary>Whether PostgreSQL takes connections, the users AWS's sign-ins sign in as made once it does (iam_user with no
    /// password, reader with the secret's) with the orders they read; or, reloading, its access rules read again.</summary>
    private static async Task<bool> AwsUsersMadeAsync(string admin, bool reload = false)
    {
        try
        {
            await using Npgsql.NpgsqlConnection connection = new(admin);
            await connection.OpenAsync();
            await using Npgsql.NpgsqlCommand command = connection.CreateCommand();
            command.CommandText = reload ? "SELECT pg_reload_conf()"
                : "CREATE USER iam_user; CREATE USER reader PASSWORD 'from-secrets-manager'; CREATE USER \"IAM:reader\" PASSWORD 'from-redshift'; "
                    + "CREATE TABLE orders (id int PRIMARY KEY, name text, customer text, placed date); "
                    + "INSERT INTO orders VALUES (1, 'tea', 'ann', '2026-11-02'), (2, 'coffee', 'bob', '2026-11-01'); "
                    + "GRANT SELECT ON orders TO iam_user, reader, \"IAM:reader\"; "
                    // Redshift's own views of its catalog, as Redshift's search path finds them.
                    + "CREATE SCHEMA catalog_history; "
                    + "CREATE VIEW catalog_history.svv_tables AS SELECT table_catalog, table_schema, table_name, table_type FROM information_schema.tables; "
                    + "CREATE VIEW catalog_history.svv_columns AS SELECT table_catalog, table_schema, table_name, column_name, ordinal_position, column_default, is_nullable, "
                    + "data_type FROM information_schema.columns; "
                    + "CREATE VIEW catalog_history.svv_table_info AS SELECT 'public'::text AS \"schema\", 'orders'::text AS \"table\", 'KEY(customer)'::text AS diststyle, "
                    + "'placed'::text AS sortkey1; "
                    + "GRANT USAGE ON SCHEMA catalog_history TO \"IAM:reader\"; GRANT SELECT ON ALL TABLES IN SCHEMA catalog_history TO \"IAM:reader\"; "
                    + "ALTER ROLE \"IAM:reader\" SET search_path = catalog_history, public";
            await command.ExecuteNonQueryAsync();
            return true;
        }
        catch (Exception unready) when (unready is Npgsql.NpgsqlException or IOException or System.Net.Sockets.SocketException)
        {
            return false;
        }
    }

    /// <summary>Whether Cassandra answers a query, not only takes a connection, the shop's orders made once it does.</summary>
    private static async Task<bool> CassandraMadeAsync(int port)
    {
        // Made for one probe, it writes nothing of its own: no heartbeat, and, as DB Deck's client, none of the driver's reports.
        global::Cassandra.Cluster cluster = global::Cassandra.Cluster.Builder().AddContactPoint("127.0.0.1").WithPort(port)
            .WithMetadataSyncOptions(new global::Cassandra.MetadataSyncOptions().SetMetadataSyncEnabled(false))
            .WithPoolingOptions(global::Cassandra.PoolingOptions.Create().SetHeartBeatInterval(0)).WithMonitorReporting(false).Build();
        try
        {
            global::Cassandra.ISession session = await cluster.ConnectAsync();
            await session.ExecuteAsync(new global::Cassandra.SimpleStatement("SELECT release_version FROM system.local"));
            foreach (string cql in (string[])[
                "CREATE KEYSPACE IF NOT EXISTS shop WITH replication = {'class': 'SimpleStrategy', 'replication_factor': 1}",
                "CREATE TABLE IF NOT EXISTS shop.orders (customer text, at int, name text, qty int, tags list<text>, PRIMARY KEY (customer, at)) WITH CLUSTERING ORDER BY (at DESC)",
                "CREATE INDEX IF NOT EXISTS orders_name ON shop.orders (name)",
                "INSERT INTO shop.orders (customer, at, name, qty, tags) VALUES ('ann', 1, 'tea', 2, ['hot'])",
                "INSERT INTO shop.orders (customer, at, name, qty) VALUES ('ann', 2, 'coffee', 5)",
                "INSERT INTO shop.orders (customer, at, name, qty) VALUES ('bob', 1, 'milk', 1)",
                "CREATE TABLE IF NOT EXISTS shop.events (id int PRIMARY KEY, what text)",
            ])
            {
                await session.ExecuteAsync(new global::Cassandra.SimpleStatement(cql));
            }
            // 10,001 rows, one past what a tab filters among.
            global::Cassandra.PreparedStatement insert = await session.PrepareAsync("INSERT INTO shop.events (id, what) VALUES (?, ?)");
            foreach (int[] chunk in Enumerable.Range(0, 10001).Chunk(200))
            {
                await Task.WhenAll(chunk.Select(i => session.ExecuteAsync(insert.Bind(i, $"e{i.ToString(CultureInfo.InvariantCulture)}"))));
            }
            return true;
        }
        catch (global::Cassandra.DriverException)
        {
            return false;
        }
        finally
        {
            await cluster.ShutdownAsync();
        }
    }

    /// <summary>Whether DynamoDB Local takes connections, the shop's orders made once it does.</summary>
    private static async Task<bool> DynamoMadeAsync(Amazon.DynamoDBv2.AmazonDynamoDBClient dynamo)
    {
        try
        {
            if ((await dynamo.ListTablesAsync()).TableNames?.Contains("orders") != true)
            {
                await dynamo.CreateTableAsync(new Amazon.DynamoDBv2.Model.CreateTableRequest
                {
                    TableName = "orders", BillingMode = Amazon.DynamoDBv2.BillingMode.PAY_PER_REQUEST,
                    KeySchema = [new("id", Amazon.DynamoDBv2.KeyType.HASH)],
                    AttributeDefinitions = [new("id", Amazon.DynamoDBv2.ScalarAttributeType.S)],
                });
            }
            foreach (string item in (string[])[
                "{\"id\": \"1\", \"name\": \"tea\", \"qty\": 2, \"tags\": [\"hot\"], \"address\": {\"city\": \"Oslo\"}}",
                "{\"id\": \"2\", \"name\": \"coffee\", \"qty\": 5}",
                "{\"id\": \"3\", \"name\": \"milk\", \"qty\": 1, \"note\": null}",
            ])
            {
                await dynamo.PutItemAsync("orders", Amazon.DynamoDBv2.DocumentModel.Document.FromJson(item).ToAttributeMap());
            }
            List<string> tables = (await dynamo.ListTablesAsync()).TableNames ?? [];
            foreach ((string table, string key, Amazon.DynamoDBv2.ScalarAttributeType type) in ((string, string, Amazon.DynamoDBv2.ScalarAttributeType)[])[
                ("ledger", "n", Amazon.DynamoDBv2.ScalarAttributeType.N), ("blobs", "b", Amazon.DynamoDBv2.ScalarAttributeType.B), ("bulk", "k", Amazon.DynamoDBv2.ScalarAttributeType.S)])
            {
                if (!tables.Contains(table))
                {
                    await dynamo.CreateTableAsync(new Amazon.DynamoDBv2.Model.CreateTableRequest
                    {
                        TableName = table, BillingMode = Amazon.DynamoDBv2.BillingMode.PAY_PER_REQUEST, KeySchema = [new(key, Amazon.DynamoDBv2.KeyType.HASH)],
                        AttributeDefinitions = [new(key, type)],
                    });
                }
            }
            foreach (string number in (string[])["100000000000000000001", "100000000000000000000", "123456789012345678901234567890123", "123456789012345678901234567890124"])
            {
                await dynamo.PutItemAsync("ledger", new() { ["n"] = new() { N = number }, ["v"] = new() { S = number[^3..] } });
            }
            foreach (byte[] bytes in (byte[][])[[1, 2, 3], [4, 5, 6]])
            {
                await dynamo.PutItemAsync("blobs", new() { ["b"] = new() { B = new MemoryStream(bytes) }, ["v"] = new() { S = "a" } });
            }
            await dynamo.DeleteItemAsync("blobs", new() { ["b"] = new() { B = new MemoryStream([7, 8]) } });
            // 12,000 items of a kilobyte each, more than a sort reads and more than one scan's page holds, 25 to a request.
            foreach (int[] chunk in Enumerable.Range(0, 12000).Chunk(25))
            {
                await dynamo.BatchWriteItemAsync(new Dictionary<string, List<Amazon.DynamoDBv2.Model.WriteRequest>>
                {
                    ["bulk"] = [.. chunk.Select(i => new Amazon.DynamoDBv2.Model.WriteRequest(new Amazon.DynamoDBv2.Model.PutRequest(new()
                    {
                        ["k"] = new() { S = $"k{i.ToString("D5", CultureInfo.InvariantCulture)}" }, ["v"] = new() { N = (i % 97).ToString(CultureInfo.InvariantCulture) },
                        ["pad"] = new() { S = new string('x', 1000) },
                    })))],
                });
            }
            return true;
        }
        // Docker's port takes connections before the server listens, so a request may end with no answer meanwhile.
        catch (Exception unready) when (unready is Amazon.Runtime.AmazonServiceException or Amazon.Runtime.AmazonClientException or System.Net.Http.HttpRequestException
            or IOException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>Whether ClickHouse takes connections, its shop's table made and filled once it does.</summary>
    private static bool ClickHouseMade(string connection)
    {
        try
        {
            using ClickHouse.Driver.ADO.ClickHouseConnection made = new(connection);
            made.Open();
            foreach (string statement in (string[])["CREATE TABLE IF NOT EXISTS products (id UInt32, name String, price Float64) ENGINE = MergeTree ORDER BY id",
                "TRUNCATE TABLE products", "INSERT INTO products VALUES (1, 'tea', 2.5), (2, 'coffee', 3), (3, 'milk', 1)"])
            {
                using DbCommand command = made.CreateCommand();
                command.CommandText = statement;
                command.ExecuteNonQuery();
            }
            return true;
        }
        catch (Exception unready) when (unready is DbException or System.Net.Http.HttpRequestException or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void Run(MainWindow window, string statement)
    {
        Replace(window, statement);
        SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
        Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
        Ui.WaitFor(() => !console.Running, () => console.Said.English, TimeSpan.FromMinutes(1));
    }

    /// <summary>A query's one value as text, read on a connection of the test's own.</summary>
    private static string? Said(DatabaseKind kind, string connection, string sql)
    {
        using DbConnection opened = Opened(kind, connection);
        using DbCommand command = opened.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>The products' names in their ids' order, read on a connection of the test's own.</summary>
    private static string[] Names(DatabaseKind kind, string connection)
    {
        using DbConnection opened = Opened(kind, connection);
        using DbCommand command = opened.CreateCommand();
        command.CommandText = "SELECT name FROM products ORDER BY id";
        using DbDataReader reader = command.ExecuteReader();
        List<string> names = [];
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }
        return [.. names];
    }

    /// <summary>A console in manual commit chosen as a deadlock's victim, which its server rolls back whole: it says so, and its
    /// next statement can be taken back as any other.</summary>
    private static void LoseADeadlock(MainWindow window, SqlConsole console, DatabaseKind kind, string connection)
    {
        using DbConnection other = Opened(kind, connection);
        using DbCommand command = other.CreateCommand();
        // MySQL gives up the one that changed the fewest rows, SQL Server the one of lower priority.
        command.CommandText = kind == DatabaseKind.SqlServer ? "SET DEADLOCK_PRIORITY HIGH; BEGIN TRANSACTION; UPDATE products SET price = 9 WHERE id = 1"
            : "CREATE TABLE weight (id int); START TRANSACTION; INSERT INTO weight VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9); UPDATE products SET price = 9 WHERE id = 1";
        command.ExecuteNonQuery();
        Run(window, "UPDATE products SET name = 'lost' WHERE id = 2");
        Assert.True(console.InTransaction, console.Said.English);
        using DbCommand across = other.CreateCommand();
        across.CommandText = "UPDATE products SET price = 9 WHERE id = 2";
        Task<int> crossing = Waiting.Apart(() => across.ExecuteNonQueryAsync());
        Run(window, "UPDATE products SET name = 'lost' WHERE id = 1");
        Assert.True(console.Results[0].Error is not null && !console.InTransaction, $"After a deadlock took its transaction the console says {console.Said.English}");
        Assert.EndsWith(DatabaseWords.EndedInRun(Words.Verbatim(string.Empty), "undone", 1, kind.Engine.Title).English, console.Said.English, StringComparison.Ordinal);
        Ui.Await(crossing, "the other connection's change, once the console's gave way");
        command.CommandText = "ROLLBACK";
        command.ExecuteNonQuery();
        Run(window, "UPDATE products SET name = 'lost' WHERE id = 4");
        Assert.True(console.InTransaction && console.Results is [{ Error: null }], console.Said.English);
        Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
        Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
        if (kind == DatabaseKind.MySql)
        {
            Execute(kind, connection, "DROP TABLE weight");
        }
    }

    /// <summary>Whether the server takes a connection, making the shop's tables in it the first time it does.</summary>
    private static bool Made(DatabaseKind kind, string connection, bool turkish = false)
    {
        string server = kind switch
        {
            DatabaseKind.SqlServer => new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection) { InitialCatalog = "master", ConnectTimeout = 3 }.ConnectionString,
            DatabaseKind.Postgres => new Npgsql.NpgsqlConnectionStringBuilder(connection) { Timeout = 3, Pooling = false }.ConnectionString,
            _ => new MySqlConnector.MySqlConnectionStringBuilder(connection) { ConnectionTimeout = 3, Pooling = false }.ConnectionString,
        };
        try
        {
            if (kind == DatabaseKind.SqlServer)
            {
                Execute(kind, server, "IF DB_ID('shop') IS NULL CREATE DATABASE shop" + (turkish ? " COLLATE Turkish_CI_AS" : string.Empty));
            }
            Execute(kind, connection, """
                CREATE TABLE products (id int PRIMARY KEY, name varchar(40) NOT NULL, price decimal(6,2));
                INSERT INTO products VALUES (1, 'tea', 2.5), (2, 'coffee', 3.5), (3, 'milk', 1.25)
                """);
            Execute(kind, connection, "CREATE VIEW cheap AS SELECT id, name FROM products WHERE price < 3");
            if (kind == DatabaseKind.Postgres)
            {
                // A partitioned table, one partition in another schema and one partitioned in turn, a row in each.
                Execute(kind, connection, """
                    CREATE SCHEMA ledger;
                    CREATE SCHEMA archive;
                    CREATE TABLE ledger.sales (id int, sold date NOT NULL, region text NOT NULL, PRIMARY KEY (id, sold, region)) PARTITION BY RANGE (sold);
                    CREATE TABLE archive.sales_2024 PARTITION OF ledger.sales FOR VALUES FROM ('2024-01-01') TO ('2025-01-01');
                    CREATE TABLE ledger.sales_2025 PARTITION OF ledger.sales FOR VALUES FROM ('2025-01-01') TO ('2026-01-01');
                    CREATE TABLE ledger.sales_2026 PARTITION OF ledger.sales FOR VALUES FROM ('2026-01-01') TO ('2027-01-01') PARTITION BY LIST (region);
                    CREATE TABLE ledger.sales_2026_east PARTITION OF ledger.sales_2026 FOR VALUES IN ('east');
                    INSERT INTO ledger.sales VALUES (1, '2024-03-01', 'east'), (2, '2025-03-01', 'west'), (3, '2026-03-01', 'east')
                    """);
            }
            Execute(kind, connection, kind switch
            {
                DatabaseKind.Postgres => "CREATE FUNCTION keep() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$; "
                    + "CREATE TRIGGER stamp BEFORE UPDATE ON products FOR EACH ROW EXECUTE FUNCTION keep()",
                DatabaseKind.MySql => "CREATE TRIGGER stamp BEFORE UPDATE ON products FOR EACH ROW SET NEW.name = NEW.name",
                _ => "CREATE TRIGGER stamp ON products AFTER UPDATE AS SET NOCOUNT ON",
            });
            return true;
        }
        catch (DbException)
        {
            return false;
        }
    }

    private static void Execute(DatabaseKind kind, string connection, string sql)
    {
        using DbConnection opened = Opened(kind, connection);
        using DbCommand command = opened.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static DbConnection Opened(DatabaseKind kind, string connection)
    {
        DbConnection opened = kind switch
        {
            DatabaseKind.SqlServer => new Microsoft.Data.SqlClient.SqlConnection(connection),
            DatabaseKind.Postgres => new Npgsql.NpgsqlConnection(new Npgsql.NpgsqlConnectionStringBuilder(connection) { Pooling = false }.ConnectionString),
            _ => new MySqlConnector.MySqlConnection(new MySqlConnector.MySqlConnectionStringBuilder(connection) { Pooling = false }.ConnectionString),
        };
        opened.Open();
        return opened;
    }
}
