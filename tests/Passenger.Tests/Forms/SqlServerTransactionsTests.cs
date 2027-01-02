using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using Passenger.WindowsForms.SqlServer;
using Passenger.WindowsForms.SqlServer.Language;
using Passenger.WindowsForms.SqlServer.Store;
using ChildProcesses = Passenger.Core.ChildProcesses;
using Programs = Passenger.Core.Programs;

namespace Passenger.Tests.Forms;

/// <summary>What stands for SQL Server LocalDB off Windows never tells an app that something is saved which isn't: not where the disk is
/// full, a statement is cancelled, or SQLite ends a transaction by itself, nor where another connection changes what one has read.</summary>
[Collection(Beside.Name)]
public sealed class SqlServerTransactionsTests
{
    private const string Shop = "Shop";

    public static TheoryData<string> Clients => ["System.Data.SqlClient", "Microsoft.Data.SqlClient"];

    private static DbProviderFactory Client(string name) => name == "System.Data.SqlClient" ? SqlServerRig.Older : SqlServerRig.Newer;

    private static SqlServerRig Rig()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), SqlServerRig.OnWindows);
        return new SqlServerRig();
    }

    private static object? Ask(DbTransaction transaction, string sql, params (string Name, object Value)[] given)
    {
        using DbCommand command = SqlServerRig.Command(transaction.Connection!, sql, given);
        command.Transaction = transaction;
        return command.ExecuteScalar();
    }

    private static int Count(DbConnection connection) => (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM log")!;

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task A_cancelled_statement_takes_back_itself_alone(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), Shop);
        SqlServerRig.Do(connection, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20)); CREATE TABLE n (x int PRIMARY KEY, y int)");
        SqlServerRig.Do(connection, $"INSERT INTO n(x, y) VALUES {string.Join(',', Enumerable.Range(1, 1000).Select(each => $"({each},{each})"))}");
        const string Endless = "SELECT p.x FROM n p, n q, n r WHERE p.x + q.x + r.x = -1";
        foreach (string slow in (string[])[$"DELETE FROM n WHERE x % 2 = 0 AND y NOT IN ({Endless})", $"UPDATE n SET y = 0 WHERE y NOT IN ({Endless})", $"INSERT INTO log(who) SELECT 'slow' FROM n WHERE x NOT IN ({Endless})"])
        {
            int before = Count(connection);
            using DbTransaction transaction = connection.BeginTransaction();
            _ = Ask(transaction, "INSERT INTO log(who) VALUES ('before')");
            using (DbCommand cancelled = SqlServerRig.Command(connection, $"{slow}; INSERT INTO log(who) VALUES ('same batch')"))
            {
                (cancelled.Transaction, cancelled.CommandTimeout) = (transaction, 1);
                await Assert.ThrowsAnyAsync<DbException>(() => cancelled.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
            }
            Assert.Equal((1, before + 1), ((int)Ask(transaction, "SELECT @@TRANCOUNT")!, (int)Ask(transaction, "SELECT COUNT(*) FROM log")!));
            _ = Ask(transaction, "INSERT INTO log(who) VALUES ('after')");
            transaction.Commit();
            Assert.Equal(before + 2, Count(connection));
            Assert.Equal((1000, 500500), ((int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM n")!, (int)SqlServerRig.Ask(connection, "SELECT SUM(y) FROM n")!));
        }
    }

    /// <summary>A table in a variable is a batch's own: no other batch, connection or start of the app goes on from its numbers, and the database's file keeps none.</summary>
    [Theory]
    [MemberData(nameof(Clients))]
    public void The_numbers_of_a_table_in_a_variable_begin_anew_with_every_connection(string client)
    {
        const string Paged = "DECLARE @t TABLE (id int IDENTITY, v int); INSERT INTO @t (v) VALUES (7), (8), (9); SELECT v FROM @t WHERE id = 2";
        SqlServerRig rig = Rig();
        using (DbConnection connection = rig.Made(Client(client), Shop))
        {
            Assert.Equal(8, SqlServerRig.Ask(connection, Paged));
        }
        foreach (SqlServerRig each in (SqlServerRig[])[rig, new SqlServerRig(rig.Folder)])
        {
            using DbConnection another = each.Again(Client(client), Shop, "Pooling=False");
            Assert.Equal(8, SqlServerRig.Ask(another, Paged));
            SqlServerRig.Do(another, "BEGIN TRANSACTION");
            Assert.Equal(8, SqlServerRig.Ask(another, Paged));
            SqlServerRig.Do(another, "ROLLBACK");
            Assert.Equal(8, SqlServerRig.Ask(another, Paged));
        }
        using Sqlite beneath = new(rig.File(Shop));
        Assert.Equal(0L, beneath.One("SELECT COUNT(*) FROM \"~numbers\""));
    }

    /// <summary>A batch's own table is gone with it, and the transaction it was run in is undone as any other, by the client or by who has the connection next.</summary>
    [Theory]
    [MemberData(nameof(Clients))]
    public void A_transaction_in_which_a_variable_held_a_table_is_undone_too(string client)
    {
        const string Gathers = "DECLARE @t TABLE (id int IDENTITY, v int); INSERT INTO @t (v) VALUES (7); INSERT INTO log(who) SELECT v FROM @t; SELECT COUNT(*) FROM log";
        SqlServerRig rig = Rig();
        using (DbConnection connection = rig.Made(Client(client), Shop))
        {
            SqlServerRig.Do(connection, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20))");
            using (DbTransaction undone = connection.BeginTransaction())
            {
                Assert.Equal(1, Ask(undone, Gathers));
                undone.Rollback();
            }
            SqlServerRig.Do(connection, "INSERT INTO log(who) VALUES ('kept')");
            Assert.Equal(1, Count(connection));
            SqlServerRig.Do(connection, $"BEGIN TRANSACTION; {Gathers}");
        }
        using DbConnection next = rig.Again(Client(client), Shop);
        Assert.Equal((1, 0), (Count(next), (int)SqlServerRig.Ask(next, "SELECT @@TRANCOUNT")!));
    }

    /// <summary>SET SINGLE_USER WITH ROLLBACK IMMEDIATE, by which an app or its script has a database to itself before it drops it: whoever else is in it is ended, at work, reading or idle in a pool.</summary>
    [Theory]
    [MemberData(nameof(Clients))]
    public void A_database_is_taken_from_everybody_else_and_dropped(string client)
    {
        const string Take = "ALTER DATABASE Shop SET SINGLE_USER WITH ROLLBACK IMMEDIATE";
        SqlServerRig rig = Rig();
        using (DbConnection pooled = rig.Made(Client(client), Shop))
        {
            SqlServerRig.Do(pooled, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(max))");
            SqlServerRig.Do(pooled, "INSERT INTO log(who) VALUES (REPLICATE(CAST('x' AS varchar(max)), 4000000))");
        }
        using DbConnection writes = rig.Again(Client(client), Shop, "Pooling=False"), reads = rig.Again(Client(client), Shop, "Pooling=False"), master = rig.Open(Client(client), SqlServerRig.LocalServer);
        using DbTransaction open = writes.BeginTransaction();
        _ = Ask(open, "INSERT INTO log(who) VALUES ('open')");
        using DbCommand half = SqlServerRig.Command(reads, "SELECT who FROM log WITH (NOLOCK)");
        DbDataReader reader = half.ExecuteReader(CommandBehavior.SequentialAccess);
        Assert.True(reader.Read());

        rig.Instance.LeavesWithin = Soon;
        Assert.Equal(5070, SqlServerRig.Refused(() => SqlServerRig.Do(master, "ALTER DATABASE Shop SET SINGLE_USER WITH NO_WAIT")));
        Assert.Equal(5070, SqlServerRig.Refused(() => SqlServerRig.Do(master, "ALTER DATABASE Shop SET SINGLE_USER")));
        Assert.Equal(5011, SqlServerRig.Refused(() => SqlServerRig.Do(master, "ALTER DATABASE Nowhere SET SINGLE_USER")));
        Assert.Equal(3702, SqlServerRig.Refused(() => SqlServerRig.Do(master, "DROP DATABASE Shop")));
        SqlServerRig.Do(master, Take);
        // The older client says so as it lets go of the half it hasn't read.
        _ = Record.Exception(reader.Dispose);
        Assert.NotEqual(0, SqlServerRig.Refused(() => Ask(open, "INSERT INTO log(who) VALUES ('more')")));
        Assert.Equal(ConnectionState.Closed, writes.State);
        Assert.ThrowsAny<Exception>(open.Commit);
        using (DbConnection again = rig.Again(Client(client), Shop))
        {
            Assert.Equal(1, Count(again));
        }

        SqlServerRig.Do(master, $"{Take}; DROP DATABASE Shop");
        Assert.False(File.Exists(rig.File(Shop)));
        SqlServerRig.Do(master, "CREATE DATABASE Shop");
        // The pool's own, which knew the one before.
        using DbConnection anew = rig.Again(Client(client), Shop);
        SqlServerRig.Do(anew, "CREATE TABLE log (id int); INSERT INTO log VALUES (1)");
        Assert.Equal(1, Count(anew));
    }

    /// <summary>How long those who stay in a database are waited for where a test wants to be told of them.</summary>
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(200);

    /// <summary>What wants a database to itself waits for the others in it to leave, as SQL Server does for 20 seconds: an app that closes its connection and drops the
    /// database at once, as its tests do, is not refused for the one it has just closed.</summary>
    [Theory]
    [InlineData("DROP DATABASE Shop")]
    [InlineData("ALTER DATABASE Shop SET SINGLE_USER")]
    [InlineData("ALTER DATABASE Shop SET SINGLE_USER WITH NO_WAIT")]
    public async Task A_database_is_had_alone_once_those_in_it_have_left(string asks)
    {
        SqlServerRig rig = Rig();
        using DbConnection master = rig.Open(SqlServerRig.Newer, SqlServerRig.LocalServer);
        SqlServerRig.Do(master, "CREATE DATABASE Shop");
        // One in a pool would stay in it.
        using DbConnection other = rig.Again(SqlServerRig.Newer, Shop, "Pooling=False");
        Task asking = Waiting.Apart(() => SqlServerRig.Do(master, asks), TestContext.Current.CancellationToken);
        Waiting.For(Soon, "the statement would be refused or done by now if it didn't wait");
        Assert.False(asking.IsCompleted, $"{asks} didn't wait for the other connection: {asking.Exception?.InnerException?.Message ?? "it went through"}");
        other.Close();
        await asking;
        Assert.Equal(asks.StartsWith("DROP", StringComparison.Ordinal), !File.Exists(rig.File(Shop)));
    }

    /// <summary>A database is known by its name however an app has come to have it open, as by SQL Server: by that name, or by its file, with a name given to it or none.</summary>
    [Theory]
    [InlineData("Initial Catalog=Shop")]
    [InlineData("AttachDbFilename={0};Initial Catalog=Shop")]
    [InlineData("AttachDbFilename={0}")]
    [InlineData(@"AttachDbFilename=|DataDirectory|\Shop.mdf;Initial Catalog=Shop")]
    [InlineData(@"AttachDbFilename=|DataDirectory|\Shop.mdf")]
    public void A_database_is_known_by_its_name_however_it_is_open(string by)
    {
        SqlServerRig rig = Rig();
        string file = Path.Combine(rig.Folder, "app", "Shop.mdf"), way = $"{SqlServerRig.LocalServer}Pooling=False;{string.Format(System.Globalization.CultureInfo.InvariantCulture, by, file)}";
        // One that is attached was made on its author's machine, and this server has nothing written of it.
        Make(by.StartsWith("Initial", StringComparison.Ordinal) ? rig : new SqlServerRig(), file);
        using DbConnection master = rig.Open(SqlServerRig.Newer, SqlServerRig.LocalServer);
        string name, quoted;
        using (DbConnection shop = rig.Open(SqlServerRig.Newer, way))
        {
            name = (string)SqlServerRig.Ask(shop, "SELECT DB_NAME()")!;
            quoted = $"[{name}]";
            Assert.Equal(name, shop.Database);
            object? id = SqlServerRig.Ask(shop, "SELECT DB_ID()");
            Assert.IsType<short>(id);
            Assert.All([shop, master], each => Assert.Equal(id, SqlServerRig.Ask(each, $"SELECT DB_ID('{name}')")));
            Assert.Equal(1, SqlServerRig.Ask(master, $"SELECT COUNT(*) FROM sys.databases WHERE name = '{name}'"));
            foreach (string asked in (string[])["CURRENT", quoted])
            {
                using DbConnection other = rig.Open(SqlServerRig.Newer, way);
                using DbTransaction open = other.BeginTransaction();
                _ = Ask(open, "INSERT INTO log VALUES (1)");
                SqlServerRig.Do(shop, $"ALTER DATABASE {asked} SET SINGLE_USER WITH ROLLBACK IMMEDIATE");
                Assert.NotEqual(0, SqlServerRig.Refused(() => Ask(open, "INSERT INTO log VALUES (2)")));
                Assert.Equal(0, Count(shop));
                SqlServerRig.Do(shop, $"ALTER DATABASE {asked} SET MULTI_USER");
            }
            SqlServerRig.Do(shop, $"USE master; USE {quoted}");
            Assert.Equal((name, 0), (shop.Database, Count(shop)));
            Assert.Equal((3702, 1801), (SqlServerRig.Refused(() => SqlServerRig.Do(shop, $"DROP DATABASE {quoted}")), SqlServerRig.Refused(() => SqlServerRig.Do(shop, $"CREATE DATABASE {quoted}"))));
        }
        // And with no connection to it left.
        using (DbConnection named = rig.Again(SqlServerRig.Newer, name, "Pooling=False"))
        {
            Assert.Equal(0, Count(named));
        }
        SqlServerRig.Do(master, $"ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {quoted}");
        Assert.False(File.Exists(file));
        Assert.Equal(DBNull.Value, SqlServerRig.Ask(master, $"SELECT DB_ID('{name}')"));
        Assert.Equal(5011, SqlServerRig.Refused(() => SqlServerRig.Do(master, $"ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE")));
        Assert.Equal(12104, SqlServerRig.Refused(() => SqlServerRig.Do(master, "ALTER DATABASE CURRENT SET SINGLE_USER WITH ROLLBACK IMMEDIATE")));
    }

    /// <summary>The folder of databases is all of a person's apps': what one attaches by a name another's has is its own file, and the other's stays as it is.</summary>
    [Fact]
    public void A_database_attached_by_a_name_another_app_has_used_leaves_that_ones_alone()
    {
        SqlServerRig rig = Rig();
        string file = Path.Combine(rig.Folder, "app", "Own.mdf"), others = Path.Combine(rig.Folder, "Others.mdf");
        Make(new SqlServerRig(rig.Folder), others);
        Make(new SqlServerRig(), file);
        using (DbConnection own = rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}Pooling=False;AttachDbFilename={file};Initial Catalog=Shop"))
        {
            SqlServerRig.Do(own, "INSERT INTO log VALUES (1)");
        }
        using (DbConnection master = rig.Open(SqlServerRig.Newer, SqlServerRig.LocalServer))
        {
            SqlServerRig.Do(master, "DROP DATABASE Shop");
        }
        Assert.Equal((false, true), (File.Exists(file), File.Exists(others)));
        using DbConnection next = new SqlServerRig(rig.Folder).Again(SqlServerRig.Newer, Shop);
        Assert.Equal(0, Count(next));
    }

    /// <summary>SQLite's lock on a file is the whole process's, and gone once anything in it closes that file: another program would then put away what this one still writes to.</summary>
    [Fact]
    public async Task A_file_attached_again_is_still_held_from_other_programs()
    {
        // The bytes SQLite holds of a database that is open, which whoever wants it alone asks for.
        const string Takes = "import fcntl, sys\nwith open(sys.argv[1], 'r+b') as f:\n    try:\n        fcntl.lockf(f, fcntl.LOCK_EX | fcntl.LOCK_NB, 510, 0x40000002)\n    except OSError:\n        sys.exit(3)";
        SqlServerRig rig = Rig();
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to ask for the lock from another program");
        string file = Path.Combine(rig.Folder, "app", "Shop.mdf"), way = $"{SqlServerRig.LocalServer}Pooling=False;AttachDbFilename={file}";
        Make(new SqlServerRig(), file);
        using (DbConnection first = rig.Open(SqlServerRig.Newer, way))
        {
            Assert.Equal(3, await TakenAsync());
            rig.Open(SqlServerRig.Newer, way).Dispose();
            Assert.Equal(3, await TakenAsync());
        }

        async Task<int> TakenAsync() => (await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-c", Takes, file]), cancel: TestContext.Current.CancellationToken)).ExitCode;
    }

    private static void Make(SqlServerRig rig, string file)
    {
        using DbConnection made = rig.Open(SqlServerRig.Newer, $"{SqlServerRig.LocalServer}Pooling=False");
        SqlServerRig.Do(made, $"CREATE DATABASE Shop ON (NAME = Shop, FILENAME = '{file}')");
        SqlServerRig.Do(made, "USE Shop; CREATE TABLE log (id int)");
    }

    /// <summary>What a trigger undoes is all of its app's own transaction, which the client knows is over; the next is one as any other.</summary>
    [Theory]
    [MemberData(nameof(Clients))]
    public void A_transaction_that_a_trigger_undoes_is_over_for_its_app_too(string client)
    {
        const string Trigger = "CREATE TRIGGER guards ON log AFTER INSERT AS IF EXISTS (SELECT 1 FROM inserted WHERE who = 'bad') ROLLBACK ELSE INSERT INTO seen SELECT id FROM inserted";
        SqlServerRig rig = Rig();
        using (DbConnection connection = rig.Made(Client(client), Shop))
        {
            SqlServerRig.Do(connection, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20)); CREATE TABLE seen (id int)");
            SqlServerRig.Do(connection, Trigger);
            using (DbTransaction undone = connection.BeginTransaction())
            {
                _ = Ask(undone, "INSERT INTO log(who) VALUES ('good')");
                Assert.ThrowsAny<DbException>(() => Ask(undone, "INSERT INTO log(who) VALUES ('bad')"));
                Assert.ThrowsAny<Exception>(undone.Commit);
            }
            Assert.Equal(0, Count(connection));
            // By itself, too: nothing is left open where the app opened nothing.
            Assert.ThrowsAny<DbException>(() => SqlServerRig.Do(connection, "INSERT INTO log(who) VALUES ('bad')"));
            using (DbTransaction kept = connection.BeginTransaction())
            {
                _ = Ask(kept, "INSERT INTO log(who) VALUES ('good')");
                kept.Commit();
            }
            Assert.Equal((1, 0), (Count(connection), (int)SqlServerRig.Ask(connection, "SELECT @@TRANCOUNT")!));
        }
        // It is the database's, and there at the app's next start.
        using DbConnection next = new SqlServerRig(rig.Folder).Again(Client(client), Shop);
        SqlServerRig.Do(next, "INSERT INTO log(who) VALUES ('later')");
        Assert.Equal((2, 2), (Count(next), (int)SqlServerRig.Ask(next, "SELECT COUNT(*) FROM seen")!));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void What_a_full_disk_undoes_is_never_said_to_be_saved(string client)
    {
        SqlServerRig rig = Rig();
        rig.Instance.Opening = store => store.Run("PRAGMA max_page_count=400");
        using DbConnection connection = rig.Made(Client(client), Shop);
        SqlServerRig.Do(connection, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20), photo varbinary(max))");
        (string, object) large = ("@photo", new byte[4_000_000]);
        using (DbTransaction transaction = connection.BeginTransaction())
        {
            _ = Ask(transaction, "INSERT INTO log(who) VALUES ('before')");
            Assert.Equal(1105, SqlServerRig.Refused(() => Ask(transaction, "INSERT INTO log(who, photo) VALUES ('large', @photo); INSERT INTO log(who) VALUES ('same batch')", large)));
            Assert.ThrowsAny<Exception>(transaction.Commit);
        }
        Assert.Equal((0, 0), ((int)SqlServerRig.Ask(connection, "SELECT @@TRANCOUNT")!, Count(connection)));

        // As an app that writes its transactions into its statements has it.
        SqlServerRig.Do(connection, "BEGIN TRANSACTION; INSERT INTO log(who) VALUES ('before')");
        Assert.Equal(1105, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO log(who, photo) VALUES ('large', @photo)", large)));
        Assert.Equal(3902, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "COMMIT")));
        Assert.Equal(1105, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO log(who, photo) VALUES ('large', @photo)", large)));
        SqlServerRig.Do(connection, "INSERT INTO log(who) VALUES ('small')");
        using DbConnection other = rig.Again(Client(client), Shop);
        Assert.Equal(1, Count(other));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void A_commit_that_fails_leaves_nothing_open_and_says_so(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), Shop);
        SqlServerRig.Do(connection, "CREATE TABLE log (id int)");
        using (Sqlite beneath = new(rig.File(Shop)))
        {
            // Each row brings one that refers to nothing, which SQLite minds only as it commits.
            beneath.Run("CREATE TABLE \"~none\"(id INTEGER PRIMARY KEY)");
            beneath.Run("CREATE TABLE \"~loose\"(id INTEGER REFERENCES \"~none\"(id) DEFERRABLE INITIALLY DEFERRED)");
            beneath.Run("CREATE TRIGGER \"~spoils\" AFTER INSERT ON log WHEN NEW.id=1 BEGIN INSERT INTO \"~loose\" VALUES (7); END");
        }
        using (DbTransaction transaction = connection.BeginTransaction())
        {
            _ = Ask(transaction, "INSERT INTO log VALUES (1)");
            Assert.ThrowsAny<DbException>(transaction.Commit);
        }
        Assert.NotEqual(0, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "BEGIN TRANSACTION; INSERT INTO log VALUES (1); COMMIT")));
        Assert.Equal(0, SqlServerRig.Ask(connection, "SELECT @@TRANCOUNT"));
        Assert.NotEqual(0, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO log VALUES (1)")));
        SqlServerRig.Do(connection, "INSERT INTO log VALUES (2)");
        // Another connection has its turn, and finds what was saved alone.
        using DbConnection other = rig.Again(Client(client), Shop);
        SqlServerRig.Do(other, "INSERT INTO log VALUES (3)");
        Assert.Equal((2, 5), (Count(other), (int)SqlServerRig.Ask(other, "SELECT SUM(id) FROM log")!));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void A_commit_never_answers_for_a_transaction_that_is_gone(string client)
    {
        SqlServerRig rig = Rig();
        List<Sqlite> stores = [];
        rig.Instance.Opening = stores.Add;
        using DbConnection connection = rig.Made(Client(client), Shop);
        SqlServerRig.Do(connection, "CREATE TABLE log (id int)");
        using (DbTransaction transaction = connection.BeginTransaction())
        {
            _ = Ask(transaction, "INSERT INTO log VALUES (1)");
            stores[^1].Run("ROLLBACK");
            Assert.ThrowsAny<DbException>(transaction.Commit);
        }
        using (DbTransaction transaction = connection.BeginTransaction())
        {
            _ = Ask(transaction, "INSERT INTO log VALUES (2)");
            stores[^1].Run("ROLLBACK");
            // The next write would begin a transaction of its own, which the commit would then save.
            Assert.NotEqual(0, SqlServerRig.Refused(() => Ask(transaction, "INSERT INTO log VALUES (3)")));
            Assert.ThrowsAny<Exception>(transaction.Commit);
        }
        Assert.Equal((0, 0), ((int)SqlServerRig.Ask(connection, "SELECT @@TRANCOUNT")!, Count(connection)));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void A_transaction_that_could_not_begin_is_not_open(string client)
    {
        SqlServerRig rig = Rig();
        rig.Instance.Opening = store => store.Patience = TimeSpan.FromMilliseconds(50);
        using DbConnection writes = rig.Made(Client(client), Shop), waits = rig.Again(Client(client), Shop);
        SqlServerRig.Do(writes, "CREATE TABLE log (id int)");
        using (DbTransaction holds = writes.BeginTransaction())
        {
            _ = Ask(holds, "INSERT INTO log VALUES (1)");
            Assert.Equal(1222, SqlServerRig.Refused(() => waits.BeginTransaction(IsolationLevel.Serializable).Dispose()));
            holds.Commit();
        }
        SqlServerRig.Do(waits, "INSERT INTO log VALUES (2)");
        Assert.Equal(2, Count(writes));
    }

    [Fact]
    public async Task What_one_connection_changes_of_a_table_every_other_knows()
    {
        SqlServerRig rig = Rig();
        using DbConnection changes = rig.Made(SqlServerRig.Newer, Shop), writes = rig.Again(SqlServerRig.Newer, Shop);
        SqlServerRig.Do(changes, "CREATE TABLE goods (id int, state varchar(10) NULL, place varchar(10) NULL)");
        SqlServerRig.Do(writes, "INSERT INTO goods(id) VALUES (1)");
        SqlServerRig.Do(changes, "ALTER TABLE goods ADD CONSTRAINT state_is DEFAULT 'new' FOR state");
        SqlServerRig.Do(writes, "INSERT INTO goods(id) VALUES (2)");
        Assert.Equal("new", SqlServerRig.Ask(writes, "SELECT state FROM goods WHERE id = 2"));

        // One that waits for its turn to write was bound to the table as it was before.
        using DbTransaction holds = changes.BeginTransaction();
        _ = Ask(holds, "ALTER TABLE goods ADD CONSTRAINT place_is DEFAULT 'shelf' FOR place");
        using DbCommand waits = SqlServerRig.Command(writes, "INSERT INTO goods(id) VALUES (3)");
        Task<int> written = waits.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        holds.Commit();
        Assert.Equal(1, await written);
        Assert.Equal("shelf", SqlServerRig.Ask(writes, "SELECT place FROM goods WHERE id = 3"));
    }

    [Fact]
    public void A_table_changed_in_a_transaction_is_as_it_was_once_that_is_undone()
    {
        SqlServerRig rig = Rig();
        using DbConnection changes = rig.Made(SqlServerRig.Newer, Shop), other = rig.Again(SqlServerRig.Newer, Shop);
        SqlServerRig.Do(changes, "CREATE TABLE makers (id int PRIMARY KEY); CREATE TABLE goods (id int NOT NULL CONSTRAINT goods_key PRIMARY KEY, price int NULL, maker int NULL, note varchar(20) NULL); INSERT INTO makers VALUES (1); INSERT INTO goods VALUES (1, 5, 1, 'x'), (2, 7, 9, 'y')");
        const string Changes = "ALTER TABLE goods ADD size int NOT NULL CONSTRAINT size_is DEFAULT 3; ALTER TABLE goods ALTER COLUMN price decimal(9,2) NOT NULL; ALTER TABLE goods ADD CONSTRAINT fair CHECK (price > 0); ALTER TABLE goods DROP CONSTRAINT goods_key";
        foreach (bool isKept in (bool[])[false, true])
        {
            using (DbTransaction transaction = changes.BeginTransaction())
            {
                _ = Ask(transaction, Changes);
                _ = Ask(transaction, "INSERT INTO goods(id, price) VALUES (1, 0.25)");
                (isKept ? (Action)transaction.Commit : transaction.Rollback)();
            }
            // Each through a connection that knew the table as it was before.
            Assert.Equal(isKept ? 0 : 2627, SqlServerRig.Refused(() => SqlServerRig.Do(other, "INSERT INTO goods(id, price) VALUES (1, 4)")));
            Assert.Equal(isKept ? 547 : 0, SqlServerRig.Refused(() => SqlServerRig.Do(other, "UPDATE goods SET price = -1 WHERE id = 2")));
            SqlServerRig.Do(other, "UPDATE goods SET price = 7 WHERE id = 2");
            Assert.Equal(isKept ? 4 : 2, SqlServerRig.Ask(other, "SELECT COUNT(*) FROM goods"));
        }
        Assert.Equal(12, SqlServerRig.Ask(other, "SELECT SUM(size) FROM goods"));
        Assert.Equal(547, SqlServerRig.Refused(() => SqlServerRig.Do(changes, "ALTER TABLE goods ADD CONSTRAINT leads FOREIGN KEY (maker) REFERENCES makers(id)")));
        using Sqlite after = new(rig.File(Shop));
        Scalars.AddTo(after);
        Assert.Equal("ok", after.One("PRAGMA integrity_check"));
    }

    [Fact]
    public async Task What_is_read_to_be_changed_is_nobody_elses_until_then()
    {
        SqlServerRig rig = Rig();
        using DbConnection one = rig.Made(SqlServerRig.Newer, Shop), other = rig.Again(SqlServerRig.Newer, Shop);
        SqlServerRig.Do(one, "CREATE TABLE stock (id int PRIMARY KEY, left_ int); INSERT INTO stock VALUES (1, 10)");
        using DbTransaction first = one.BeginTransaction();
        Assert.Equal(10, Ask(first, "SELECT left_ FROM stock WITH (UPDLOCK, ROWLOCK) WHERE id = 1"));
        using DbCommand second = SqlServerRig.Command(other, "BEGIN TRANSACTION; DECLARE @left int; SELECT @left = left_ FROM stock WITH (UPDLOCK) WHERE id = 1; UPDATE stock SET left_ = @left - 1 WHERE id = 1; COMMIT");
        Task<int> waits = second.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        _ = Ask(first, "UPDATE stock SET left_ = 4 WHERE id = 1");
        first.Commit();
        await waits;
        Assert.Equal(3, SqlServerRig.Ask(one, "SELECT left_ FROM stock"));
    }

    [Fact]
    public void An_identity_goes_on_from_the_furthest_number_given()
    {
        SqlServerRig rig = Rig();
        using DbConnection one = rig.Made(SqlServerRig.Newer, Shop), other = rig.Again(SqlServerRig.Newer, Shop);
        SqlServerRig.Do(one, "CREATE TABLE log (id int IDENTITY PRIMARY KEY, who varchar(20)); CREATE TABLE back (id int IDENTITY(-1,-1) PRIMARY KEY)");
        using (DbTransaction transaction = one.BeginTransaction())
        {
            _ = Ask(transaction, "INSERT INTO log(who) VALUES ('undone'), ('undone')");
            transaction.Rollback();
        }
        SqlServerRig.Do(other, "INSERT INTO log(who) VALUES ('other')");
        SqlServerRig.Do(one, "INSERT INTO log(who) VALUES ('one')");
        Assert.Equal((3, 4), ((int)SqlServerRig.Ask(one, "SELECT MIN(id) FROM log")!, (int)SqlServerRig.Ask(one, "SELECT MAX(id) FROM log")!));

        // As where a transaction that was undone by itself writes its numbers down behind another's.
        using Sqlite store = new(rig.File(Shop));
        Catalog catalog = new(store);
        catalog.KeepNumber("log", 2, 1);
        catalog.KeepNumber("back", -5, -1);
        catalog.KeepNumber("back", -2, -1);
        Assert.Equal((4, -5), (catalog.LastNumber("log"), catalog.LastNumber("back")));
    }

    [Fact]
    public void An_index_written_in_another_order_is_put_in_this_one()
    {
        SqlServerRig rig = Rig();
        using (DbConnection made = rig.Made(SqlServerRig.Newer, Shop))
        {
            SqlServerRig.Do(made, "CREATE TABLE names (name nvarchar(20) PRIMARY KEY, short varchar(20) UNIQUE, town nvarchar(20)); CREATE INDEX towns ON names(town)");
            SqlServerRig.Do(made, $"INSERT INTO names VALUES {string.Join(',', Enumerable.Range(100, 300).Select(each => $"(N'n{each}', 's{each}', N't{each % 7}')"))}");
            Microsoft.Data.SqlClient.SqlConnection.ClearPool((Microsoft.Data.SqlClient.SqlConnection)made);
        }
        using (Sqlite before = new(rig.File(Shop)))
        {
            // As a version leaves it whose letters stood the other way round.
            before.AddOrder("s_wide", static (one, other) => Collation.Compare(other, one, isWide: true));
            before.AddOrder("s_narrow", static (one, other) => Collation.Compare(other, one, isWide: false));
            before.Run("REINDEX");
            before.Run("REINDEX");
            before.Run("UPDATE \"~about\" SET letters=0");
        }
        using (DbConnection now = rig.Again(SqlServerRig.Newer, Shop))
        {
            Assert.Equal((1, 1, 43), ((int)SqlServerRig.Ask(now, "SELECT COUNT(*) FROM names WHERE name = N'N150'")!, (int)SqlServerRig.Ask(now, "SELECT COUNT(*) FROM names WHERE short = 'S399'")!, (int)SqlServerRig.Ask(now, "SELECT COUNT(*) FROM names WHERE town = N'T3'")!));
            Assert.Equal(2627, SqlServerRig.Refused(() => SqlServerRig.Do(now, "INSERT INTO names VALUES (N'n200', 'x', N'x')")));
        }
        using Sqlite after = new(rig.File(Shop));
        Scalars.AddTo(after);
        Assert.Equal((Collation.Version, "ok"), ((long)after.One("SELECT letters FROM \"~about\"")!, (string)after.One("PRAGMA integrity_check")!));
    }

    /// <summary>The order of letters stands in people's files: one that changes has to say so by its number, or nobody writes their indexes anew.</summary>
    [Fact]
    public void An_order_that_changes_has_another_number()
    {
        const string Letters = "aAbzZéÉeßæñžŽоЯ中か゛ー0129 -'_.,\t\u0301\u0302\u0327\u200D\u00AD\uD83D\uDE00";
        using IncrementalHash all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int each = 1; each <= char.MaxValue; each++)
        {
            Add(((char)(each - 1)).ToString(), ((char)each).ToString());
            Add("e" + (char)each, "é");
        }
        Random random = new(1);
        for (int i = 0; i < 50_000; i++)
        {
            Add(Word(), Word());
        }
        Assert.Equal((1L, "ED43B7B20AA4D130"), (Collation.Version, Convert.ToHexString(all.GetHashAndReset())[..16]));

        string Word() => string.Create(random.Next(6), random, static (letters, random) => random.GetItems(Letters, letters));

        void Add(string one, string other) => all.AppendData([(byte)Math.Sign(Collation.Compare(one, other, isWide: true)), (byte)Math.Sign(Collation.Compare(one, other, isWide: false))]);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public void Nothing_is_written_to_a_file_that_is_gone(string client)
    {
        SqlServerRig rig = Rig();
        using DbConnection connection = rig.Made(Client(client), Shop), master = rig.Open(Client(client), SqlServerRig.LocalServer);
        SqlServerRig.Do(connection, "CREATE TABLE log (id int); INSERT INTO log VALUES (1)");
        rig.Instance.LeavesWithin = Soon;
        Assert.Equal(3702, SqlServerRig.Refused(() => SqlServerRig.Do(master, $"DROP DATABASE {Shop}")));
        Assert.Equal(1, Count(connection));
        rig.Rest(Shop);
        File.Delete(rig.File(Shop));
        Assert.NotEqual(0, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO log VALUES (2)")));
    }
}
