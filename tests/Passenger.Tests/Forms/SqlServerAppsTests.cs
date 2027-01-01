using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Passenger.Core;
using Passenger.WindowsForms;
using Passenger.WindowsForms.SqlServer;
using Passenger.WindowsForms.SqlServer.Language;
using Passenger.WindowsForms.SqlServer.Store;
using Passenger.WindowsForms.SqlServer.Wire;

namespace Passenger.Tests.Forms;

/// <summary>An app's own code for SQL Server LocalDB, unchanged, over the server that stands for it off Windows: where its data lies, that it
/// stays, and that nothing the server does ends the app.</summary>
[Collection(Beside.Name)]
public sealed class SqlServerAppsTests
{
    public static TheoryData<string> Clients => ["System.Data.SqlClient", "Microsoft.Data.SqlClient"];

    private static DbProviderFactory Client(string name) => name == "System.Data.SqlClient" ? SqlServerRig.Older : SqlServerRig.Newer;

    private static SqlServerRig Rig()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), SqlServerRig.OnWindows);
        return new SqlServerRig();
    }

    /// <summary>tests/ShopApp, as its author on Windows wrote it: its build has turned its connections, and nothing else of it.</summary>
    [Fact]
    public async Task A_Windows_Forms_app_makes_its_database_and_finds_it_again_at_its_next_start()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), SqlServerRig.OnWindows);
        string home = PathNames.Canonical(TestFolders.Create("shop-home-")), app = FormsAppRun.Built("ShopApp");
        // As a person's home has them: .NET names no folder that isn't there.
        Directory.CreateDirectory(Path.Combine(home, "Library", "Application Support"));
        Directory.CreateDirectory(Path.Combine(home, "config"));
        Assert.Equal(["made", "added 1", "Novák 19.99 2024-05-06", "its own string: True"], await RunAsync("Novák"));
        Assert.Equal(["added 1", "Adam 19.99 2024-05-06", "Novák 19.99 2024-05-06", "its own string: True"], await RunAsync("Adam"));
        Assert.Equal(["4060", "2 in Own", "its own string: True"], await RunAsync("--library"));
        // Nothing beside the app, which a person deletes to build it anew.
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(app)!, "*.mdf*", SearchOption.AllDirectories));
        Assert.Single(Directory.GetFiles(home, "master.mdf", SearchOption.AllDirectories));

        async Task<string[]> RunAsync(string customer)
        {
            ProcessStartInfo start = ChildProcesses.FormsCommand(app, [customer]);
            FormsAppRun.AtHome(start, home);
            ChildResult ended = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
            Assert.True(ended.ExitCode == 0, $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
            return ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void A_database_lies_in_the_very_file_the_app_names(string client)
    {
        SqlServerRig rig = Rig();
        string file = Path.Combine(rig.Folder, "own", "Shop.mdf");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (DbConnection master = rig.Open(Client(client), SqlServerRig.LocalServer))
        {
            SqlServerRig.Do(master, $"CREATE DATABASE [Shop] ON PRIMARY (NAME = Shop_Data, FILENAME = '{file}') LOG ON (NAME = Shop_Log, FILENAME = '{file}.ldf')");
            Assert.True(File.Exists(file), "An app that asks File.Exists whether it has made its database would make it at every start");
            Assert.Equal(1801, SqlServerRig.Refused(() => SqlServerRig.Do(master, "CREATE DATABASE Shop")));
        }
        using (DbConnection shop = rig.Open(Client(client), $"{SqlServerRig.LocalServer}AttachDbFilename={file}"))
        {
            SqlServerRig.Do(shop, "CREATE TABLE goods (id int IDENTITY PRIMARY KEY, name nvarchar(20)); INSERT INTO goods(name) VALUES (@name)", ("@name", "žlutá"));
        }
        using DbConnection named = rig.Open(Client(client), $"{SqlServerRig.LocalServer}Initial Catalog=shop");
        Assert.Equal("žlutá", SqlServerRig.Ask(named, "SELECT name FROM goods WHERE name = 'ŽLUTÁ'"));
        Assert.Equal("Shop", named.Database);
    }

    [Fact]
    public void A_file_named_by_its_authors_own_folder_is_found_beside_the_app()
    {
        SqlServerRig rig = Rig();
        using (DbConnection made = rig.Made(SqlServerRig.Newer, "Notes"))
        {
            SqlServerRig.Do(made, "CREATE TABLE notes (text varchar(20)); INSERT INTO notes VALUES ('kept')");
        }
        rig.Rest("Notes");
        File.Move(Path.Combine(rig.Folder, "data", "Notes.mdf"), Path.Combine(rig.Folder, "app", "Notes.mdf"));
        foreach (string path in (string[])[@"C:\Users\author\source\repos\Notes\Notes.mdf", @"|DataDirectory|\Notes.mdf", "/nowhere/Notes.mdf"])
        {
            Assert.True(SqlServerRig.Refused(() => rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}AttachDbFilename={path}").Dispose()) == 0, $"The database of {path} isn't found beside the app");
        }
    }

    [Fact]
    public void What_cannot_be_opened_is_refused_by_a_number_an_app_knows()
    {
        SqlServerRig rig = Rig();
        Assert.Equal(4060, SqlServerRig.Refused(() => rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}Initial Catalog=Nowhere")));
        Assert.Equal(5120, SqlServerRig.Refused(() => rig.Open(SqlServerRig.Newer, $@"{SqlServerRig.LocalServer}AttachDbFilename=C:\nowhere\None.mdf")));
        // One of SQL Server's own is left as it is, and never taken for an empty one.
        string theirs = Path.Combine(rig.Folder, "app", "Theirs.mdf");
        File.WriteAllBytes(theirs, [1, 15, .. new byte[8190]]);
        Assert.Equal(5120, SqlServerRig.Refused(() => rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}AttachDbFilename={theirs}")));
        Assert.Equal(8192, new FileInfo(theirs).Length);
    }

    /// <summary>A procedure is the database's: any connection of either client finds it, and an adapter that asks for its columns alone has nothing
    /// of what it writes done.</summary>
    [Theory]
    [InlineData("System.Data.SqlClient")]
    [InlineData("Microsoft.Data.SqlClient")]
    public void A_procedure_is_called_by_its_name_and_fills_a_table(string client)
    {
        SqlServerRig rig = Rig();
        DbProviderFactory by = client == "System.Data.SqlClient" ? SqlServerRig.Older : SqlServerRig.Newer;
        using (DbConnection made = rig.Made(by, "Shop"))
        {
            SqlServerRig.Do(made, "CREATE TABLE goods (id int IDENTITY PRIMARY KEY, name nvarchar(20) NOT NULL)");
            SqlServerRig.Do(made, "CREATE PROCEDURE AddGoods @name nvarchar(20), @id int OUTPUT AS BEGIN SET NOCOUNT ON; INSERT INTO goods(name) VALUES (@name); SET @id = SCOPE_IDENTITY(); SELECT id, name FROM goods ORDER BY id; RETURN 7 END");
        }
        using DbConnection connection = rig.Again(by, "Shop");
        using DbCommand command = connection.CreateCommand();
        (command.CommandType, command.CommandText) = (CommandType.StoredProcedure, "AddGoods");
        DbParameter name = Given("@name", DbType.String, ParameterDirection.Input), id = Given("@id", DbType.Int32, ParameterDirection.Output), status = Given("@status", DbType.Int32, ParameterDirection.ReturnValue);
        name.Value = "žemle";
        using DbDataAdapter adapter = by.CreateDataAdapter()!;
        adapter.SelectCommand = command;
        using DataTable shape = new(), goods = new();
        adapter.FillSchema(shape, SchemaType.Source);
        Assert.Equal(["id", "name"], shape.Columns.Cast<DataColumn>().Select(each => each.ColumnName));
        Assert.Equal(0, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM goods"));

        adapter.Fill(goods);
        Assert.Equal((1, 7), ((int)id.Value!, (int)status.Value!));
        Assert.Equal("žemle", Assert.Single(goods.Rows.Cast<DataRow>())["name"]);

        DbParameter Given(string called, DbType type, ParameterDirection way)
        {
            DbParameter made = command.CreateParameter();
            (made.ParameterName, made.DbType, made.Direction) = (called, type, way);
            command.Parameters.Add(made);
            return made;
        }
    }

    /// <summary>One with something in it that isn't answered here is kept as it is, for the rest of the app to go on, and a batch that calls it
    /// is refused before anything of it is done.</summary>
    [Fact]
    public void A_procedure_with_a_part_that_is_refused_is_kept_and_refused_as_it_is_called()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE log (what varchar(20))");
        SqlServerRig.Do(connection, "CREATE PROCEDURE ranks AS INSERT INTO log VALUES ('in'); SELECT STRING_AGG(what, N',') FROM log");
        SqlServerRig.Do(connection, "CREATE PROCEDURE calls AS EXEC ranks");
        Assert.Equal(50000, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO log VALUES ('before'); EXEC calls")));
        Assert.Equal(0, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM log"));
        Assert.Equal(2, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM sys.procedures"));
    }

    [Fact]
    public void Databases_that_name_no_file_lie_among_the_persons_own_data()
    {
        Assert.Equal(Path.Combine(Here.Places.Local, "Passenger.WindowsForms", "Databases"), ConnectionText.Folder(null));
        Assert.Equal("/elsewhere", ConnectionText.Folder("/elsewhere"));
        Assert.Throws<InvalidOperationException>(() => ConnectionText.Folder("elsewhere"));
    }

    /// <summary>Two programs of one solution, or one started twice, over the same database: each in a process of its own, and one of them killed
    /// as it writes.</summary>
    [Fact]
    public async Task Two_apps_write_to_one_database_and_one_is_killed_at_it()
    {
        SqlServerRig rig = Rig();
        using (DbConnection made = rig.Made(SqlServerRig.Newer, "Both"))
        {
            SqlServerRig.Do(made, "CREATE TABLE pairs (id int IDENTITY PRIMARY KEY, who varchar(9) NOT NULL, turn int NOT NULL); CREATE INDEX by_turn ON pairs(who, turn); CREATE TABLE turns (who varchar(9) PRIMARY KEY, n int NOT NULL); INSERT INTO turns VALUES ('one', 0), ('other', 0)");
        }
        ConcurrentQueue<string> errors = new();
        (int saved, int others) = (0, 0);
        using Process one = await StartAsync("one", line => Volatile.Write(ref saved, int.Parse(line, CultureInfo.InvariantCulture)));
        using Process other = await StartAsync("other", line => Volatile.Write(ref others, int.Parse(line, CultureInfo.InvariantCulture)));
        await UntilAsync(() => Volatile.Read(ref saved) >= 30 && Volatile.Read(ref others) >= 30);
        ChildProcesses.Kill(one);
        await one.WaitForExitAsync(TestContext.Current.CancellationToken);
        int then = Volatile.Read(ref others);
        await UntilAsync(() => Volatile.Read(ref others) >= then + 30);
        ChildProcesses.Kill(other);
        await other.WaitForExitAsync(TestContext.Current.CancellationToken);

        using DbConnection after = rig.Again(SqlServerRig.Newer, "Both");
        foreach ((string who, int said) in ((string, int)[])[("one", saved), ("other", others)])
        {
            int kept = (int)SqlServerRig.Ask(after, "SELECT n FROM turns WHERE who = @who", ("@who", who))!;
            // The last may have been saved, and its process ended before it could say so.
            Assert.InRange(kept, said, said + 1);
            Assert.Equal((kept * 2, kept), ((int)SqlServerRig.Ask(after, "SELECT COUNT(*) FROM pairs WHERE who = @who", ("@who", who))!, (int)SqlServerRig.Ask(after, "SELECT COUNT(DISTINCT turn) FROM pairs WHERE who = @who", ("@who", who))!));
        }
        using Sqlite beneath = new(rig.File("Both"));
        Scalars.AddTo(beneath);
        Assert.Equal("ok", beneath.One("PRAGMA integrity_check"));

        async Task<Process> StartAsync(string who, Action<string> says)
        {
            ProcessStartInfo start = ChildProcesses.FormsCommand(FormsAppRun.Built("ShopApp"), ["--pairs", who]);
            FormsAppRun.AtHome(start, PathNames.Canonical(TestFolders.Create("pairs-home-")));
            start.Environment[SqlServerRig.FolderVariable] = rig.Data;
            (start.RedirectStandardOutput, start.RedirectStandardError) = (true, true);
            Process started = await ChildProcesses.StartAsync(start);
            _ = ChildProcesses.Hear(started, says, errors.Enqueue);
            return started;
        }

        async Task UntilAsync(Func<bool> isSo) =>
            Assert.True(await Waiting.UntilAsync(isSo, TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken), $"the two came to {saved} and {others}: {string.Join('\n', errors)}");
    }

    /// <summary>What an app has for a server on its author's own Windows machine, at a port where nothing is, or where something listens.</summary>
    [Theory]
    [InlineData("Server=localhost,{port};Database=Shop;Trusted_Connection=True")]
    [InlineData(@"Data Source=.\SQLEXPRESS,{port};Initial Catalog=Shop;Integrated Security=SSPI;MultipleActiveResultSets=True")]
    [InlineData("Address=tcp:(local), {port};Database=Shop;Integrated Security=yes")]
    [InlineData("Server=127.0.0.1,{port};Database=Shop;Integrated Security=true;Encrypt=False")]
    [InlineData("Server={machine},{port};Database=Shop;Integrated Security=true")]
    public void A_server_on_this_machine_is_stood_for_only_where_none_answers(string text)
    {
        SqlServerRig rig = Rig();
        using DbConnection made = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(made, "CREATE TABLE log (id int); INSERT INTO log VALUES (7)");
        using TcpListener taken = new(IPAddress.Loopback, 0), free = new(IPAddress.Loopback, 0);
        taken.Start();
        free.Start();
        (string there, string none) = (At(taken), At(free));
        free.Stop();
        Assert.Same(there, rig.Turned(there));
        foreach (DbProviderFactory client in (DbProviderFactory[])[SqlServerRig.Newer, SqlServerRig.Older])
        {
            using DbConnection connection = rig.Open(client, none);
            Assert.Equal(7, SqlServerRig.Ask(connection, "SELECT id FROM log"));
            Assert.Equal(4060, SqlServerRig.Refused(() => rig.Open(client, none.Replace("Shop", "Nowhere", StringComparison.Ordinal))));
        }
        // One with a sign-in of its own is for a server that knows it.
        string named = $"{none.Split(';')[0]};Database=Shop;User ID=sa;Password=word";
        Assert.Same(named, rig.Turned(named));

        string At(TcpListener listener) => text.Replace("{port}", ((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("{machine}", Environment.MachineName, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Data Source=shop.example.org;Initial Catalog=Shop;User ID=me;Password=word")]
    [InlineData("Server=shop;Database=Shop;Trusted_Connection=True")]
    [InlineData(@"Server=.\SQLEXPRESS;Database=Shop;User ID=sa;Password=word")]
    [InlineData(@"Server=np:\\.\pipe\sql\query;Database=Shop;Integrated Security=True")]
    [InlineData("not a connection string")]
    [InlineData("")]
    public void A_server_of_the_apps_own_is_left_to_its_client(string text) => Assert.Same(text, ConnectionText.Turned(text, new(() => throw new InvalidOperationException("The server was started for a string that isn't its"))));

    [Fact]
    public void Another_kind_of_database_has_just_the_string_its_app_gives_it()
    {
        using DbConnection other = new Microsoft.Data.Sqlite.SqliteConnection();
        string given = $"Data Source={Path.Combine("(LocalDB)", "x.db")}";
        Connections.SetConnectionString(other, given);
        Assert.Equal((given, given), (other.ConnectionString, Connections.GetConnectionString(other)));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void A_data_adapter_and_its_command_builder_read_and_write(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE goods (Id int IDENTITY(1,1) NOT NULL PRIMARY KEY, name nvarchar(100) NULL, price decimal(10,2) NULL, cost money NULL, made datetime NOT NULL DEFAULT GETDATE(), photo varbinary(max) NULL, old image NULL, note ntext NULL, [on] bit NOT NULL DEFAULT 1, code uniqueidentifier NULL)");
        using DbDataAdapter adapter = Client(client).CreateDataAdapter()!;
        adapter.SelectCommand = SqlServerRig.Command(connection, "SELECT * FROM goods");
        using DbCommandBuilder builder = Client(client).CreateCommandBuilder()!;
        builder.DataAdapter = adapter;
        using DataTable goods = new();
        adapter.Fill(goods);
        byte[] photo = new byte[300_000];
        new Random(1).NextBytes(photo);
        for (int i = 0; i < 3; i++)
        {
            DataRow row = goods.NewRow();
            (row["name"], row["price"], row["cost"], row["made"], row["photo"], row["old"], row["note"], row["on"], row["code"]) = ($"p{i}", 0.10m + i, 19.99m, new DateTime(2024, 5, 6, 7, 8, 9, 123), photo, photo[..70_000], new string('ž', 5000), true, new Guid(i, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]));
            goods.Rows.Add(row);
        }
        Assert.Equal(3, adapter.Update(goods));

        using DataTable again = new();
        adapter.Fill(again);
        DataRow second = again.Rows[1];
        Assert.Equal((1.10m, 19.99m, 123, new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]), 5000), ((decimal)second["price"], (decimal)second["cost"], ((DateTime)second["made"]).Millisecond, (Guid)second["code"], ((string)second["note"]).Length));
        Assert.Equal(photo, (byte[])second["photo"]);
        Assert.Equal(photo[..70_000], (byte[])second["old"]);
        again.Rows[0]["price"] = 7.77m;
        again.Rows[1].Delete();
        Assert.Equal(2, adapter.Update(again));
        Assert.Equal(9.87m, SqlServerRig.Ask(connection, "SELECT SUM(price) FROM goods"));

        using DataTable shape = new();
        adapter.FillSchema(shape, SchemaType.Source);
        Assert.Equal(["Id"], shape.PrimaryKey.Select(each => each.ColumnName));
        Assert.True(shape.Columns["Id"]!.AutoIncrement, "A form's grid would ask a person for the number the database gives");

        // Of a table with the same name in another schema: what the builder writes goes by what the server says the table is.
        SqlServerRig.Do(connection, "CREATE SCHEMA Stock");
        SqlServerRig.Do(connection, "CREATE TABLE Stock.goods (Id int NOT NULL PRIMARY KEY, name nvarchar(100) NULL); INSERT INTO Stock.goods VALUES (1, N'theirs'), (2, N'gone')");
        using DbDataAdapter other = Client(client).CreateDataAdapter()!;
        other.SelectCommand = SqlServerRig.Command(connection, "SELECT * FROM Stock.goods");
        using DbCommandBuilder stockBuilder = Client(client).CreateCommandBuilder()!;
        stockBuilder.DataAdapter = other;
        using DataTable stock = new();
        other.Fill(stock);
        stock.Rows[0]["name"] = "changed";
        stock.Rows[1].Delete();
        Assert.Equal(2, other.Update(stock));
        Assert.Equal(("changed", 1, 2), ((string)SqlServerRig.Ask(connection, "SELECT name FROM Stock.goods")!, (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM Stock.goods")!, (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM goods")!));
    }

    /// <summary>Several rows in one message (UpdateBatchSize): each is written and counted by itself, in the app's transaction too, and one that another has changed is told of.</summary>
    [Theory]
    [MemberData(nameof(Clients))]
    public void A_data_adapter_writes_its_rows_several_at_a_time(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE goods (Id int NOT NULL PRIMARY KEY, name nvarchar(100) NULL)");
        using DbDataAdapter adapter = Client(client).CreateDataAdapter()!;
        adapter.SelectCommand = SqlServerRig.Command(connection, "SELECT Id, name FROM goods ORDER BY Id");
        using DbCommandBuilder builder = Client(client).CreateCommandBuilder()!;
        builder.DataAdapter = adapter;
        foreach (DbCommand each in (DbCommand[])[builder.GetInsertCommand(), builder.GetUpdateCommand(), builder.GetDeleteCommand()])
        {
            each.UpdatedRowSource = UpdateRowSource.None;
        }
        using DataTable goods = new();
        adapter.Fill(goods);
        adapter.UpdateBatchSize = 10;
        for (int i = 1; i <= 25; i++)
        {
            goods.Rows.Add(i, $"p{i}");
        }
        Assert.Equal(25, adapter.Update(goods));

        // All that is left in one message, and undone with its transaction.
        adapter.UpdateBatchSize = 0;
        foreach (DataRow row in goods.Rows)
        {
            row["name"] = "changed";
        }
        using (DbTransaction transaction = connection.BeginTransaction())
        {
            Within(transaction);
            using DataTable copy = goods.Copy();
            Assert.Equal(25, adapter.Update(copy));
            Assert.Equal(25, Named("changed", transaction));
            transaction.Rollback();
        }
        Within(null);
        Assert.Equal(0, Named("changed", null));
        SqlServerRig.Do(connection, "UPDATE goods SET name = N'theirs' WHERE Id = 7");
        Assert.Throws<DBConcurrencyException>(() => adapter.Update(goods));
        Assert.Equal((24, 1), (Named("changed", null), Named("theirs", null)));

        void Within(DbTransaction? transaction) => adapter.SelectCommand.Transaction = transaction;

        int Named(string name, DbTransaction? transaction)
        {
            using DbCommand asks = SqlServerRig.Command(connection, "SELECT COUNT(*) FROM goods WHERE name = @name", ("@name", name));
            asks.Transaction = transaction;
            return (int)asks.ExecuteScalar()!;
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void A_typed_data_sets_table_adapter_keeps_its_rows_and_sees_what_another_changed(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), "League");
        SqlServerRig.Do(connection, "CREATE TABLE [dbo].[Teams] ([Id] INT IDENTITY (1, 1) NOT NULL, [name] NVARCHAR (50) NULL, [points] INT NULL, PRIMARY KEY CLUSTERED ([Id] ASC))");
        // The commands as Visual Studio's designer writes them, each followed by the row as the table has it now.
        const string Same = "([Id] = @Original_Id) AND ((@IsNull_name = 1 AND [name] IS NULL) OR ([name] = @Original_name)) AND ((@IsNull_points = 1 AND [points] IS NULL) OR ([points] = @Original_points))";
        using DbDataAdapter adapter = Client(client).CreateDataAdapter()!;
        adapter.TableMappings.Add("Table", "Teams");
        adapter.SelectCommand = SqlServerRig.Command(connection, "SELECT Id, name, points FROM dbo.Teams");
        adapter.InsertCommand = Written("INSERT INTO [dbo].[Teams] ([name], [points]) VALUES (@name, @points);\r\nSELECT Id, name, points FROM Teams WHERE (Id = SCOPE_IDENTITY())", withOriginals: false);
        adapter.UpdateCommand = Written($"UPDATE [dbo].[Teams] SET [name] = @name, [points] = @points WHERE ({Same});\r\nSELECT Id, name, points FROM Teams WHERE (Id = @Id)", withOriginals: true);
        adapter.DeleteCommand = Written($"DELETE FROM [dbo].[Teams] WHERE ({Same})", withOriginals: true);
        using DataSet league = new();
        adapter.FillSchema(league, SchemaType.Mapped);
        DataTable teams = league.Tables["Teams"]!;
        teams.Columns["Id"]!.AutoIncrementSeed = teams.Columns["Id"]!.AutoIncrementStep = -1;
        DataRow first = teams.Rows.Add(null, "Žižkov", 3), second = teams.Rows.Add(null, DBNull.Value, DBNull.Value);
        Assert.Equal(2, adapter.Update(league));
        Assert.Equal((1, 2), ((int)first["Id"], (int)second["Id"]));

        (first["points"], second["name"]) = (4, "named");
        Assert.Equal(2, adapter.Update(league));
        SqlServerRig.Do(connection, "UPDATE Teams SET points = 9 WHERE Id = 1");
        first["name"] = "lost";
        Assert.Throws<DBConcurrencyException>(() => adapter.Update(league));
        Assert.Equal("Žižkov", SqlServerRig.Ask(connection, "SELECT name FROM Teams WHERE points = 9"));
        first.RejectChanges();
        second.Delete();
        Assert.Equal(1, adapter.Update(league));
        Assert.Equal(1, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM Teams"));

        DbCommand Written(string text, bool withOriginals)
        {
            DbCommand command = SqlServerRig.Command(connection, text);
            foreach ((string column, DbType type) in ((string, DbType)[])[("name", DbType.String), ("points", DbType.Int32), ("Id", DbType.Int32)])
            {
                Add(command, $"@{column}", type, column, DataRowVersion.Current, isNullOnly: false);
                if (withOriginals)
                {
                    Add(command, $"@Original_{column}", type, column, DataRowVersion.Original, isNullOnly: false);
                    Add(command, $"@IsNull_{column}", DbType.Int32, column, DataRowVersion.Original, isNullOnly: true);
                }
            }
            return command;
        }

        static void Add(DbCommand command, string name, DbType type, string column, DataRowVersion version, bool isNullOnly)
        {
            DbParameter parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.DbType, parameter.SourceColumn, parameter.SourceVersion, parameter.SourceColumnNullMapping) = (name, type, column, version, isNullOnly);
            command.Parameters.Add(parameter);
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void Transactions_are_kept_undone_and_let_go_of(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20))");
        foreach (bool isKept in (bool[])[false, true])
        {
            using DbTransaction transaction = connection.BeginTransaction();
            using DbCommand command = SqlServerRig.Command(connection, "INSERT INTO log(who) VALUES (@who)", ("@who", isKept ? "kept" : "undone"));
            command.Transaction = transaction;
            command.ExecuteNonQuery();
            // Another connection reads what was saved before, and isn't held up.
            using DbConnection other = rig.Open(Client(client), $"{SqlServerRig.LocalServer}Initial Catalog=Shop");
            Assert.Equal(0, SqlServerRig.Ask(other, "SELECT COUNT(*) FROM log"));
            if (isKept)
            {
                transaction.Commit();
            }
            else
            {
                transaction.Rollback();
            }
        }
        Assert.Equal("kept", SqlServerRig.Ask(connection, "SELECT who FROM log"));
        // Left open as its connection goes back to the pool: the next to have it isn't in it.
        using (DbConnection left = rig.Open(Client(client), $"{SqlServerRig.LocalServer}Initial Catalog=Shop"))
        {
            SqlServerRig.Do(left, "BEGIN TRANSACTION; INSERT INTO log(who) VALUES ('left')");
        }
        using DbConnection next = rig.Open(Client(client), $"{SqlServerRig.LocalServer}Initial Catalog=Shop");
        Assert.Equal((0, 1), ((int)SqlServerRig.Ask(next, "SELECT @@TRANCOUNT")!, (int)SqlServerRig.Ask(next, "SELECT COUNT(*) FROM log")!));
    }

    /// <summary>MultipleActiveResultSets, which Entity Framework's strings have: while one answer is read, another is asked for each of its rows, and what
    /// is written meanwhile isn't seen in it.</summary>
    [Theory]
    [MemberData(nameof(Clients))]
    public void An_answer_is_read_while_others_are_asked_for_over_the_same_connection(string client)
    {
        const int Many = 400;
        SqlServerRig rig = Rig();
        using (DbConnection made = rig.Made(Client(client), "Shop"))
        {
            SqlServerRig.Do(made, $"CREATE TABLE makers (id int PRIMARY KEY, name nvarchar(300)); CREATE TABLE goods (id int IDENTITY PRIMARY KEY, maker int); DECLARE @i int = 0; BEGIN TRAN; WHILE @i < {Many} BEGIN SET @i += 1; INSERT INTO makers VALUES (@i, REPLICATE(N'ž', 300)); INSERT INTO goods(maker) VALUES (@i), (@i) END; COMMIT");
        }
        using DbConnection connection = rig.Again(Client(client), "Shop", "MultipleActiveResultSets=True");
        (int makers, int goods) = (0, 0);
        using (DbTransaction transaction = connection.BeginTransaction())
        {
            using DbCommand all = SqlServerRig.Command(connection, "SELECT id, name FROM makers ORDER BY id");
            all.Transaction = transaction;
            using (DbDataReader reader = all.ExecuteReader())
            {
                while (reader.Read())
                {
                    makers++;
                    Assert.Equal(300, reader.GetString(1).Length);
                    using DbCommand each = SqlServerRig.Command(connection, "UPDATE makers SET name = N'read' WHERE id > @id; SELECT id FROM goods WHERE maker = @id", ("@id", reader.GetInt32(0)));
                    each.Transaction = transaction;
                    using DbDataReader inner = each.ExecuteReader();
                    while (inner.Read())
                    {
                        goods++;
                    }
                }
            }
            transaction.Rollback();
        }
        Assert.Equal((Many, Many * 2), (makers, goods));

        // One that takes too long is stopped while another still waits to be read to its end.
        using DbCommand first = SqlServerRig.Command(connection, "SELECT id, name FROM makers ORDER BY id"), endless = SqlServerRig.Command(connection, "SELECT COUNT(*) FROM makers a, makers b, makers c, makers d");
        using DbDataReader waits = first.ExecuteReader();
        Assert.True(waits.Read(), "The makers are gone");
        endless.CommandTimeout = 1;
        Assert.ThrowsAny<DbException>(() => endless.ExecuteScalar());
        int left = 1;
        while (waits.Read())
        {
            left++;
        }
        Assert.Equal((Many, 1), (left, SqlServerRig.Ask(connection, "SELECT 1")));
    }

    [Fact]
    public void Two_statements_and_an_output_parameter_give_the_new_rows_number()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE [dbo].[Team Players] (Id int IDENTITY(5,1) PRIMARY KEY, name nvarchar(50) NULL, fee decimal(10,2) NULL)");
        // As a typed data set's table adapter sends them.
        using (DbCommand insert = SqlServerRig.Command(connection, "INSERT INTO [dbo].[Team Players] ([name], [fee]) VALUES (@name, @fee);\r\nSELECT Id, name, fee FROM [Team Players] WHERE (Id = SCOPE_IDENTITY())", ("@name", "first"), ("@fee", DBNull.Value)))
        using (DbDataReader reader = insert.ExecuteReader())
        {
            Assert.True(reader.Read() && reader.GetInt32(0) == 5 && reader.IsDBNull(2), "The data set's new row keeps a number of its own making");
        }
        Assert.Equal(1, SqlServerRig.Do(connection, "DELETE FROM [dbo].[Team Players] WHERE (([Id] = @Original_Id) AND ((@IsNull_name = 1 AND [name] IS NULL) OR ([name] = @Original_name)) AND ((@IsNull_fee = 1 AND [fee] IS NULL) OR ([fee] = @Original_fee)))",
            ("@Original_Id", 5), ("@IsNull_name", 0), ("@Original_name", "first"), ("@IsNull_fee", 1), ("@Original_fee", DBNull.Value)));
        using DbCommand output = SqlServerRig.Command(connection, "INSERT INTO [Team Players](name) VALUES ('second'); SET @id = SCOPE_IDENTITY();", ("@id", 0));
        output.Parameters[0].Direction = ParameterDirection.Output;
        output.ExecuteNonQuery();
        Assert.Equal(6, output.Parameters[0].Value);
    }

    [Fact]
    public void An_app_ended_in_the_middle_of_writing_has_all_it_had_saved()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20)); INSERT INTO log(who) VALUES ('saved')");
        using DbTransaction transaction = connection.BeginTransaction();
        using (DbCommand command = SqlServerRig.Command(connection, "INSERT INTO log(who) VALUES ('half'); UPDATE log SET who = 'changed'"))
        {
            command.Transaction = transaction;
            command.ExecuteNonQuery();
        }
        // The files as a process that is ended here leaves them.
        SqlServerRig after = new();
        Directory.CreateDirectory(Path.Combine(after.Folder, "app"));
        foreach (string file in Directory.GetFiles(Path.Combine(rig.Folder, "data"), "Shop.mdf*").Where(each => !each.EndsWith("-shm", StringComparison.Ordinal)))
        {
            File.Copy(file, Path.Combine(after.Folder, "app", Path.GetFileName(file)));
        }
        using DbConnection reopened = after.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}AttachDbFilename=Shop.mdf");
        Assert.Equal((1, "saved"), ((int)SqlServerRig.Ask(reopened, "SELECT COUNT(*) FROM log")!, SqlServerRig.Ask(reopened, "SELECT who FROM log")));
    }

    [Fact]
    public void A_database_at_rest_is_whole_in_its_one_file()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE log (who varchar(20)); INSERT INTO log(who) VALUES ('saved')");
        // With its connection still open, as an app that waits for its person has it.
        rig.Rest("Shop");
        Assert.Equal("saved", SqlServerRig.Ask(connection, "SELECT who FROM log"));
    }

    [Fact]
    public void A_refused_statement_changes_nothing_and_none_before_it_runs()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE log (who varchar(20))");
        Assert.Equal(50000, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO log VALUES ('first'); SELECT STRING_AGG(who, ',') FROM log")));
        Assert.Equal(0, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM log"));
        // Nor where one before it makes the table it is for, or it stands in a block.
        Assert.Equal(50000, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "BEGIN TRANSACTION; CREATE TABLE made (a int); INSERT INTO made VALUES (1); BEGIN CREATE CLUSTERED INDEX by_a ON made(a); END; COMMIT")));
        Assert.Equal((0, 0), ((int)SqlServerRig.Ask(connection, "SELECT @@TRANCOUNT")!, (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM sys.tables WHERE name = 'made'")!));
        // What has no turn is no reason to refuse the rest.
        SqlServerRig.Do(connection, "IF OBJECT_ID('reports', 'P') IS NOT NULL DROP PROCEDURE reports; INSERT INTO log VALUES ('kept')");
        Assert.Equal(1, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM log"));
    }

    [Fact]
    public async Task A_question_given_up_leaves_its_connection_to_the_next()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        SqlServerRig.Do(connection, "CREATE TABLE n (x int)");
        SqlServerRig.Do(connection, $"INSERT INTO n VALUES {string.Join(',', Enumerable.Range(1, 1000).Select(each => $"({each})"))}");
        // Asked asynchronously: over a pipe the clients let a call that waits run on past its time (SniNpHandle.Receive).
        using (DbCommand endless = SqlServerRig.Command(connection, "SELECT COUNT(*) FROM n a, n b, n c WHERE a.x + b.x + c.x = -1"))
        {
            endless.CommandTimeout = 1;
            Microsoft.Data.SqlClient.SqlException late = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => endless.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            Assert.Equal(-2, late.Number);
        }
        Assert.Equal(1000, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM n"));
        // A reader closed before its end, of more rows than are on their way at once.
        using (DbCommand many = SqlServerRig.Command(connection, "SELECT a.x, b.x, REPLICATE('x', 100) FROM n a, n b"))
        using (DbDataReader reader = many.ExecuteReader())
        {
            Assert.True(reader.Read());
            many.Cancel();
        }
        Assert.Equal(7, SqlServerRig.Ask(connection, "SELECT 7"));
    }

    [Fact]
    public void An_app_writes_through_one_connection_while_it_reads_through_another()
    {
        SqlServerRig rig = Rig();
        using DbConnection reads = rig.Made(SqlServerRig.Newer, "Shop"), writes = rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}Initial Catalog=Shop");
        SqlServerRig.Do(reads, $"CREATE TABLE n (x int PRIMARY KEY, y int); INSERT INTO n(x) VALUES {string.Join(',', Enumerable.Range(1, 200).Select(each => $"({each})"))}");
        using (DbCommand all = SqlServerRig.Command(reads, "SELECT x FROM n"))
        using (DbDataReader reader = all.ExecuteReader())
        {
            while (reader.Read())
            {
                SqlServerRig.Do(writes, "UPDATE n SET y = @y WHERE x = @x", ("@x", reader.GetInt32(0)), ("@y", reader.GetInt32(0) * 2));
            }
        }
        Assert.Equal(40_200, SqlServerRig.Ask(reads, "SELECT SUM(y) FROM n"));
    }

    [Fact]
    public void Nothing_a_statement_does_ends_the_app()
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(SqlServerRig.Newer, "Shop");
        Assert.Equal(191, SqlServerRig.Refused(() => SqlServerRig.Ask(connection, $"SELECT {new string('(', 200_000)}1{new string(')', 200_000)}")));
        SqlServerRig.Do(connection, "CREATE TABLE log (who varchar(20))");
        // Its file is no database any more, which nobody foresees.
        rig.Rest("Shop");
        string file = Path.Combine(rig.Folder, "data", "Shop.mdf");
        using (FileStream spoils = new(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            spoils.Write(new byte[8192]);
        }
        Assert.NotEqual(0, SqlServerRig.Refused(() => rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}Initial Catalog=Shop;Pooling=False").Dispose()));
        using DbConnection other = rig.Made(SqlServerRig.Newer, "Other");
        Assert.Equal(7, SqlServerRig.Ask(other, "SELECT 7"));
    }

    [Fact]
    public void Only_the_app_itself_comes_in()
    {
        SqlServerRig rig = Rig();
        string folder = Path.GetDirectoryName(Reached(rig.Door))!;
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(folder));
        }
        string turned = rig.Turned(SqlServerRig.LocalServer);
        Assert.Equal(18456, SqlServerRig.Refused(() =>
        {
            using DbConnection wrong = SqlServerRig.Newer.CreateConnection()!;
            wrong.ConnectionString = turned.Replace(rig.Door.Word, rig.Door.Word[..^1] + "x", StringComparison.Ordinal);
            wrong.Open();
        }));
    }

    [Fact]
    public void A_door_an_ended_app_left_is_cleared_away_and_an_open_one_is_not()
    {
        SqlServerRig rig = Rig();
        string left = Path.Combine("/tmp", $"passenger-sql-{Guid.NewGuid():N}");
        Directory.CreateDirectory(left);
        using (Socket dead = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
        {
            // .NET takes the file away with the socket: one of another name stays, as after a kill.
            dead.Bind(new UnixDomainSocketEndPoint(Path.Combine(left, "bound")));
            File.Move(Path.Combine(left, "bound"), Path.Combine(left, "sql"));
        }
        Assert.True(File.Exists(Path.Combine(left, "sql")), "The stand-in for a killed app's socket is gone by itself");
        _ = new Door("/tmp");
        Assert.False(Directory.Exists(left), "Each app that is killed would leave a folder for good");
        Assert.True(File.Exists(Reached(rig.Door)), "An app that runs would lose its database's door as another starts");
    }

    [Fact]
    public void A_door_open_for_days_looks_used_to_the_system()
    {
        SqlServerRig rig = Rig();
        string socket = Reached(rig.Door);
        DateTime old = DateTime.UtcNow.AddDays(-9);
        File.SetLastWriteTimeUtc(socket, old);
        Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(socket)!, old);
        rig.Door.Freshen();
        Assert.True(File.GetLastWriteTimeUtc(socket) > old && Directory.GetLastWriteTimeUtc(Path.GetDirectoryName(socket)!) > old, "The system would clear away the door of an app that is open for days");
    }

    /// <summary>The socket's file a client is sent to.</summary>
    private static string Reached(Door door) => door.Server[@"np:\\.\pipe\".Length..].Replace('\\', '/');
}
