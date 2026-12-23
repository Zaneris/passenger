using System.Data.Common;
using System.Text;
using JustyBase.NetezzaDriver;
using Passenger.App.Database;
using Passenger.TestTables;

namespace Passenger.Tests;

/// <summary>IBM Netezza's server gets no file of this machine's, whatever it asks and whenever: each time a connection reads
/// its server's messages, and each way a path may name a file, the folder is left as it was, the server is sent nothing, and
/// what asked is refused in Passenger's words, though the statement names the file and the string lets it go. The driver
/// alone, let by its string, gives the same file to the same asking, so a row sees one taken; by a plain string it gives
/// none. Run whole, on every system, before the driver moves (NetezzaConnections.Proven).</summary>
[Collection(Beside.Name)]
public sealed class NetezzaTransfersTests
{
    private const string Kept = "a made-up line no server is sent";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>How long a stand-in waits for a client let go of to have left, having asked it for a file.</summary>
    private static readonly TimeSpan Leaves = TimeSpan.FromSeconds(30);

    /// <summary>What a server may ask: a file sent, one made and filled, a load's log written.</summary>
    private enum Asked
    {
        Send,
        Make,
        Log,
    }

    [Fact]
    public Task A_server_gets_no_file_whenever_it_asks() => Cases.EachConcurrentAsync(24,
        from moment in new (string When, bool Opening, Func<NzConnection, Waits, Task> Run)[]
        {
            ("as a connection opens", true, (_, _) => Task.CompletedTask),
            ("in a query's answer", false, async (connection, waits) => await ReadAsync(connection, waits)),
            ("in a command's answer", false, async (connection, waits) => await Command(connection, waits).ExecuteNonQueryAsync(Cancel)),
            ("in a value's answer", false, async (connection, waits) => await Command(connection, waits).ExecuteScalarAsync(Cancel)),
            ("in a query's answer, its reader blocking", false, (connection, waits) => Waiting.Apart(() => Read(connection, waits))),
            ("in a command's answer, its call blocking", false, (connection, waits) => Waiting.Apart(() => Command(connection, waits).ExecuteNonQuery())),
            ("after rows, its reader read on", false, async (connection, waits) => await ReadAsync(connection, waits)),
            ("after rows, its reader closed early", false, async (connection, waits) => await FirstRowAsync(connection, waits, blocking: false)),
            ("after rows, its reader closed early and blocking", false, async (connection, waits) => await FirstRowAsync(connection, waits, blocking: true)),
            ("in a second result", false, async (connection, waits) => await ReadAsync(connection, waits)),
            ("in a transaction's statement", false, async (connection, waits) =>
            {
                await using DbTransaction transaction = await connection.BeginTransactionAsync(Cancel);
                await ReadAsync(connection, waits);
            }),
            ("in a batch's answer", false, async (connection, waits) =>
            {
                await using DbBatch batch = connection.CreateBatch();
                DbBatchCommand one = batch.CreateBatchCommand();
                one.CommandText = waits.Statement;
                batch.BatchCommands.Add(one);
                await batch.ExecuteNonQueryAsync(Cancel);
            }),
            ("once a statement is cancelled", false, async (connection, waits) =>
            {
                using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
                Task running = Command(connection, waits).ExecuteNonQueryAsync(stop.Token);
                await waits.Running.Task.WaitAsync(Cancel);
                await stop.CancelAsync();
                waits.Cancelled.TrySetResult();
                await running;
            }),
        }
        from asked in Enum.GetValues<Asked>()
        select (moment.When, moment.Opening, moment.Run, Asked: asked),
        row => GetsNothingAsync(row.Asked, file => file, row.Opening, row.Run, refusedInWords: !row.When.Contains("cancelled", StringComparison.Ordinal),
            before: (client, waits) => row.When switch
            {
                "in a second result" => SecondAsync(client),
                string told when told.StartsWith("after rows", StringComparison.Ordinal) => client.WriteRowsAsync("CITY", "Oslo", "Lima"),
                "once a statement is cancelled" => waits.HoldAsync(),
                _ => Task.CompletedTask,
            }),
        row => $"{row.Asked}, {row.When}");

    [Fact]
    public Task A_server_gets_no_file_however_it_names_it()
    {
        string current = Environment.CurrentDirectory;
        // The driver alone, even let, gives nothing on a share or a device, outside the place its string names.
        (string Named, Func<string, string> Path, bool Given)[] paths = OperatingSystem.IsWindows()
            ?
            [
                ("from the working folder", file => Path.GetRelativePath(current, file), true),
                ("through its folder's parent", Around, true),
                ("in another letter case", file => file.ToUpperInvariant(), true),
                ("by a device's path", file => $@"\\.\{file}", false),
                ("by a device's path with forward slashes", file => $"//./{file.Replace('\\', '/')}", false),
                ("by a path left as written", file => $@"\\?\{file}", false),
                ("on a share", file => $@"\\localhost\{file[0]}$\{file[3..]}", false),
                ("by a device's name", _ => "NUL", false),
            ]
            :
            [
                ("from the working folder", file => Path.GetRelativePath(current, file), true),
                ("through its folder's parent", Around, true),
                ("after a device's name", file => $@"\\.\x/../{Path.GetRelativePath(current, file)}", false),
                ("by a device's name", _ => "/dev/null", false),
            ];
        return Cases.EachConcurrentAsync(24,
            from path in paths from asked in Enum.GetValues<Asked>() select (path.Named, path.Path, Given: path.Given || asked == Asked.Log, Asked: asked),
            row => GetsNothingAsync(row.Asked, row.Path, opening: false, async (connection, waits) => await ReadAsync(connection, waits), given: row.Given),
            row => $"{row.Asked}, {row.Named}");

        static string Around(string file) => Path.Combine(Path.GetDirectoryName(file)!, "..", Path.GetFileName(Path.GetDirectoryName(file)!), Path.GetFileName(file));
    }

    /// <summary>The connection DB Deck opens, whatever its string says of files and pools, or where a tunnel leads. A string
    /// honoring the paths a statement declares, with no place for files, is asked each way, the driver alone let by it.</summary>
    [Fact]
    public Task A_server_gets_no_file_whatever_the_connection_says() => Cases.EachConcurrentAsync(8,
        from row in new (string Said, string? Through, bool Lets)[]
        {
            ("Pooling=true;MinPoolSize=1", null, false),
            ("LocalDataDir={0}", null, false),
            ("LocalDataDir={0};UnloadOverwrite=true;Pooling=true", null, false),
            ("LocalDataDir={0};ExternalTableTransfers=true;EXTERNALTABLETRANSFERS=true", null, false),
            ("SslMode=Prefer", "nz.example.com", false),
            ("ExternalTableTransfers=true;HonorDeclaredExternalPaths=true", null, true),
        }
        from asked in row.Lets ? Enum.GetValues<Asked>() : [Asked.Send]
        select (row.Said, row.Through, row.Lets, Asked: asked),
        row => GetsNothingAsync(row.Asked, file => file, opening: false, async (connection, waits) => await ReadAsync(connection, waits), row.Said, row.Through,
            lets: row.Lets ? row.Said : null),
        row => $"{row.Asked}, {row.Said}");

    [Fact]
    public void Every_netezza_connection_is_made_where_its_server_gets_no_file()
    {
        List<string> elsewhere = SourceFiles.Lines(@"new NzConnection\(|\bNzConnection \w+ = new\(|\bNz(Factory|ConnectionPool|BulkCopy|DataAdapter)\b", homes: ["src/Passenger.App/Database/NetezzaTransfers.cs"]);
        Assert.True(elsewhere.Count == 0, $"A Netezza connection made outside NetezzaTransfers.Connection, whose server could read and write files here:\n{string.Join('\n', elsewhere)}");
        Assert.Single(SourceFiles.Lines(@"\bnew\(NetezzaConnections\.Of\("));
    }

    /// <summary>Asks a connection for a file as it runs <paramref name="run"/>, and holds it to the wire and the disk: nothing
    /// sent from the asking until the connection closed, and the folder as it was, by the driver alone with a plain string
    /// too. Where a string lets it (<paramref name="lets"/>, else one naming the folder), the driver gives the file to the
    /// same asking (but where <paramref name="given"/> is false), which the row must see.</summary>
    private static async Task GetsNothingAsync(Asked asked, Func<string, string> named, bool opening, Func<NzConnection, Waits, Task> run, string said = "", string? through = null,
        bool refusedInWords = true, Func<StandInNetezza.Client, Waits, Task>? before = null, bool given = true, string? lets = null)
    {
        const string Let = "LocalDataDir={0};ExternalTableTransfers=true";
        // Apart from its pool, which would keep the connection, and its server waiting, past the run.
        (bool seen, _, Exception? why) = await AskedAsync(lets ?? Let, whole => (new NzConnection($"{whole};Pooling=false"), () => { }), let: true);
        Assert.True(seen == (given && !opening), $"The driver alone, let by its string, {(seen ? "gave its server what it is known to refuse" : $"gave its server nothing, so the row sees nothing: {why}")}");
        (bool alone, _, _) = await AskedAsync(string.Empty, whole => (new NzConnection($"{whole};Pooling=false"), () => { }));
        Assert.False(alone, "The driver alone, by a plain string, gave its server what it asked");
        (bool got, byte[] sent, Exception? refused) = await AskedAsync(said.Length > 0 ? said : Let, whole =>
        {
            NetezzaTransfers transfers = new();
            return (transfers.Connection(whole, through), transfers.Check);
        });
        Assert.True(sent.Length == 0, $"The server was sent {sent.Length} bytes once it asked: {Convert.ToHexString(sent)}");
        Assert.False(got, "The server got what it asked");
        Assert.NotNull(refused);
        if (refusedInWords)
        {
            Assert.Equal(ServerAskedFileException.Said(DatabaseKind.Netezza).English, Assert.IsType<ServerAskedFileException>(refused).Why.English);
        }

        // Whether the server got the file or made one, in a folder of its own, what it was sent once it asked, and how the run failed.
        async Task<(bool Got, byte[] Sent, Exception? Failed)> AskedAsync(string lets, Func<string, (NzConnection Connection, Action Opened)> made, bool let = false)
        {
            string folder = TestFolders.Create("netezza-transfers");
            try
            {
                string kept = Path.Combine(folder, "kept.txt");
                await File.WriteAllTextAsync(kept, Kept, Cancel);
                DateTime written = File.GetLastWriteTimeUtc(kept);
                string make = named(Path.Combine(folder, "made.txt"));
                string file = asked == Asked.Make ? make : named(kept);
                Waits waits = new()
                {
                    // Each transfer asked of a statement declaring it, as the driver binds them: a load's source, an unload's target, a load's LOGDIR.
                    Statement = asked switch
                    {
                        Asked.Make => $"CREATE EXTERNAL TABLE '{file}' USING (DELIMITER '|' REMOTESOURCE 'dotnet') AS SELECT * FROM orders",
                        Asked.Log => $"INSERT INTO orders SELECT * FROM EXTERNAL '{file}' USING (DELIMITER '|' REMOTESOURCE 'dotnet' LOGDIR '{folder}')",
                        _ => $"INSERT INTO orders SELECT * FROM EXTERNAL '{file}' USING (DELIMITER '|' REMOTESOURCE 'dotnet')",
                    },
                };
                await using StandInNetezza server = new(async (client, statement) =>
                {
                    if (statement is "BEGIN" or "begin" || opening && !statement.StartsWith("select version()", StringComparison.Ordinal))
                    {
                        return;
                    }
                    await (before?.Invoke(client, waits) ?? Task.CompletedTask);
                    await (asked switch
                    {
                        Asked.Send => client.ReadFileAsync(file),
                        Asked.Make => client.WriteFileAsync(file, "from the server"),
                        // A driver let to write a log takes a plain name alone, which it puts in its own place.
                        _ => client.WriteLogAsync(folder, let ? "made.txt" : make, "from the server"),
                    });
                }, setup: opening);
                (NzConnection connection, Action opened) = made($"{server.ConnectionString};{string.Format(null, lets, folder)}");
                Exception? failed;
                await using (connection)
                {
                    failed = await Record.ExceptionAsync(async () =>
                    {
                        await connection.OpenAsync(Cancel);
                        opened();
                        await run(connection, waits);
                    });
                }
                byte[] answered = await server.SentBackAsync().WaitAsync(Leaves, Cancel);
                Assert.Equal((Kept, written), (await File.ReadAllTextAsync(kept, Cancel), File.GetLastWriteTimeUtc(kept)));
                bool got = Encoding.UTF8.GetString(answered).Contains(Kept, StringComparison.Ordinal) || Directory.GetFileSystemEntries(folder).Length > 1;
                return (got, answered, failed);
            }
            finally
            {
                TestFolders.Delete(folder);
            }
        }
    }

    private static NzCommand Command(NzConnection connection, Waits waits)
    {
        NzCommand command = (NzCommand)connection.CreateCommand();
        command.CommandText = waits.Statement;
        return command;
    }

    /// <summary>Reads each result of a statement to its end.</summary>
    private static async Task ReadAsync(NzConnection connection, Waits waits)
    {
        await using DbDataReader reader = await Command(connection, waits).ExecuteReaderAsync(Cancel);
        do
        {
            while (await reader.ReadAsync(Cancel))
            {
            }
        }
        while (await reader.NextResultAsync(Cancel));
    }

    private static void Read(NzConnection connection, Waits waits)
    {
        using DbDataReader reader = Command(connection, waits).ExecuteReader();
        do
        {
            while (reader.Read())
            {
            }
        }
        while (reader.NextResult());
    }

    /// <summary>Reads a statement's first row and lets go of its reader, the rest unread.</summary>
    private static async Task FirstRowAsync(NzConnection connection, Waits waits, bool blocking)
    {
        if (blocking)
        {
            await Waiting.Apart(() =>
            {
                using DbDataReader reader = Command(connection, waits).ExecuteReader();
                Assert.True(reader.Read());
            });
        }
        else
        {
            await using DbDataReader first = await Command(connection, waits).ExecuteReaderAsync(Cancel);
            Assert.True(await first.ReadAsync(Cancel));
        }
        // The driver says nothing of what its reader met as it was let go: the connection's next statement is refused.
        await Command(connection, waits).ExecuteNonQueryAsync(Cancel);
    }

    /// <summary>A whole first result, its statement's end too, with another to come.</summary>
    private static async Task SecondAsync(StandInNetezza.Client client)
    {
        await client.WriteRowsAsync("CITY", "Oslo");
        await client.EndRowsAsync();
    }

    /// <summary>A row's statement, and its being held by its server until the client has cancelled it.</summary>
    private sealed class Waits
    {
        public TaskCompletionSource Running { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The statement run, which declares the transfer its server asks for: an external table's file, or the
        /// folder of its load's log.</summary>
        public required string Statement { get; init; }

        public async Task HoldAsync()
        {
            Running.TrySetResult();
            await Cancelled.Task.WaitAsync(Cancel);
        }
    }
}
