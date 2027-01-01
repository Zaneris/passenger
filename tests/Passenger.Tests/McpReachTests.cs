using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What of the disk an agent reaches: the open folder's files and, where it is trusted, those of the projects its
/// solution names beside it, and outside them only what its places lead to, to read: a file elsewhere is refused by its
/// path, by <c>..</c> and through a link in the folder, left as it was, a breakpoint there told nothing of it, though a folder
/// elsewhere still opens as the workspace; a package's file and a source generator's code copied are read but never
/// changed; and a setting naming a program Passenger runs is the person's alone.</summary>
[Collection(Beside.Name)]
public sealed class McpReachTests : McpRig
{
    private const string Key = "-----BEGIN STAND-IN KEY-----\nnot a key, a stand-in for one\n";

    /// <summary>A folder of the agent's work and, beside it, a folder of the person's holding a stand-in key: both canonical.</summary>
    private (string Folder, string Elsewhere, string Secret) WorkAndHome()
    {
        string root = PathNames.Canonical(TestFolders.Create("mcp-reach-"));
        DeleteAtEnd(root);
        string folder = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
        string elsewhere = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes on the STAND-IN\n");
        return (folder, elsewhere, TestFolders.Write(elsewhere, "id_stand_in", Key));
    }

    /// <summary>What an agent reaches as one flow, each step one test's check in an instance of its own: a file outside
    /// the open folder refused by its path, by dots or through a link, leaving it as it was, a project its trusted solution
    /// names beside the folder read and edited and nothing else there, a package's file and a generator's code read where
    /// its places lead and changed by none, the server's library code read only in the person's own folder, settings naming
    /// a program Passenger runs refused to it, and its database tool held to what the folder's own databases hold.</summary>
    [Fact]
    public async Task An_agent_reaches_the_open_folder_and_its_trusted_solutions_projects_alone_and_reads_elsewhere_only_where_its_places_lead()
    {
        await Flow.StepApartAsync("an agent is refused a file outside the open folder by its path or by dots and the file is left as it was", () => new McpReachTests(), t => t.An_agent_is_refused_a_file_outside_the_open_folder_by_its_path_or_by_dots_and_the_file_is_left_as_it_was());
        await Flow.StepApartAsync("an agent is refused a file outside the open folder through a link in it and finds or replaces nothing there", () => new McpReachTests(), t => t.An_agent_is_refused_a_file_outside_the_open_folder_through_a_link_in_it_and_finds_or_replaces_nothing_there());
        await Flow.StepApartAsync("an agent reads and edits a project its trusted solution names beside the folder and nothing else there", () => new McpReachTests(), t => t.An_agent_reads_and_edits_a_project_its_trusted_solution_names_beside_the_folder_and_nothing_else_there());
        await Flow.StepApartAsync("an agent asking git of a file in another repository than the folders is told of that files own", () => new McpReachTests(), t => t.An_agent_asking_git_of_a_file_in_another_repository_than_the_folders_is_told_of_that_files_own());
        await Flow.StepApartAsync("an agent reads a packages file and a generators code outside the folder where its places lead and changes neither", () => new McpReachTests(), t => t.An_agent_reads_a_packages_file_and_a_generators_code_outside_the_folder_where_its_places_lead_and_changes_neither());
        await Flow.StepApartAsync("an agent reads the language servers library code only where its folder is the persons own", () => new McpReachTests(), t => t.An_agent_reads_the_language_servers_library_code_only_where_its_folder_is_the_persons_own());
        await Flow.StepApartAsync("settings naming a program passenger runs, a server it asks or whether it checks for updates are refused to an agent and kept as the person set them", () => new McpReachTests(), t => t.Settings_naming_a_program_passenger_runs_a_server_it_asks_or_whether_it_checks_for_updates_are_refused_to_an_agent_and_kept_as_the_person_set_them());
        await Flow.StepApartAsync("an agents database reads only what the open folders connections hold and writes nothing", () => new McpReachTests(), t => t.An_agents_database_reads_only_what_the_open_folders_connections_hold_and_writes_nothing());
    }

    /// <summary>An agent's database tool reads only what the open folder's connections hold and writes nothing: a database
    /// file outside the folder is never opened, nor a DuckDB connection giving a setting of its own; on the folder's
    /// databases anything but a read is refused before it runs and DuckDB's lock refuses a file outside the folder or the
    /// network; the folder's files are listed and read by full path, a date in ISO 8601; an overview past an answer's length
    /// is cut, saying what it left out; and a server its own edit names is never connected.</summary>
    private async Task An_agents_database_reads_only_what_the_open_folders_connections_hold_and_writes_nothing()
    {
        (string folder, string elsewhere, string secret) = WorkAndHome();
        string profile = TestFolders.Write(elsewhere, ".zshrc", "# the person's own\n");
        string kept = Path.Combine(elsewhere, "elsewhere.db");
        string log = Path.Combine(elsewhere, "queries.log");
        Sqlite(kept, "CREATE TABLE kept (secret TEXT); INSERT INTO kept VALUES ('outside')");
        Sqlite(Path.Combine(folder, "shop.db"), "CREATE TABLE Products (Id INTEGER PRIMARY KEY, Name TEXT)");
        const int Ledgers = 3000;
        Sqlite(Path.Combine(folder, "ledger.db"), string.Concat(Enumerable.Range(0, Ledgers).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"CREATE TABLE ledger_entries_{i:D4} (Id INTEGER);"))));
        foreach ((string file, string sql) in new[] { ("stock.duckdb", "CREATE TABLE stock (item VARCHAR, count INTEGER); INSERT INTO stock VALUES ('bolt', 40)"), ("logged.duckdb", "CREATE TABLE logged (n INTEGER)") })
        {
            using DuckDB.NET.Data.DuckDBConnection duck = new($"Data Source={Path.Combine(folder, file)}");
            duck.Open();
            using DuckDB.NET.Data.DuckDBCommand made = duck.CreateCommand();
            made.CommandText = sql;
            made.ExecuteNonQuery();
        }
        TestFolders.Write(folder, "data/sales.csv", "item,sold,day\nbolt,3,2024-01-03\nnut,5,2024-01-04\nwasher,7,2024-01-05\n");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        // A port nothing listens on, so no server is reached whoever connects.
        System.Net.Sockets.TcpListener free = new(System.Net.IPAddress.Loopback, 0);
        free.Start();
        string server = $"Host=127.0.0.1;Port={((System.Net.IPEndPoint)free.LocalEndpoint).Port}";
        free.Stop();
        // Logged names a file of its own: one naming stock.duckdb would be that file's one connection, the folder's own giving way.
        TestFolders.Write(folder, "appsettings.json", JsonSerializer.Serialize(new Dictionary<string, Dictionary<string, string>>
        {
            ["ConnectionStrings"] = new()
            {
                ["Shop"] = "Data Source=shop.db", ["Ledger"] = "Data Source=ledger.db", ["Elsewhere"] = $"Data Source={kept}", ["Logged"] = $"Data Source=logged.duckdb;log_query_path={log}",
                ["Kept"] = $"{server};Database=kept;Username=app;Password=person-kept",
            },
        }));
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        string[] listed = [.. (await Call(client, McpTools.DatabaseRead)).GetProperty("connections").EnumerateArray().Select(c => c.GetProperty("name").GetString()!)];
        Assert.True(new[] { "Shop", "Elsewhere", "Logged", "stock.duckdb" }.All(listed.Contains), $"The folder's connections listed: {string.Join(", ", listed)}");

        List<string> answered = [];
        // Refused before anything opens or runs, each in the words that say why.
        foreach ((string connection, string sql, string refusal) in new[]
        {
            ("Elsewhere", "SELECT * FROM kept", Refusals.OutOfReach(kept, folder, changes: false).English),
            ("Logged", "SELECT 1", Refusals.DuckDbSettingRefused("log_query_path").English),
            ("stock.duckdb", $"SET log_query_path = '{profile}'", "sets the session's own or runs a batch's flow: an agent's database queries only read"),
            ("stock.duckdb", $"SELECT * FROM enable_logging(storage := 'file', storage_path := '{Path.Combine(folder, "logs")}')", "changes the schema: an agent's database queries only read"),
            ("stock.duckdb", $"COPY (SELECT 1 AS a) TO '{Path.Combine(folder, "copied.csv")}'", "changes data: an agent's database queries only read"),
            ("Shop", $"ATTACH '{kept}' AS kept", "changes the schema: an agent's database queries only read"),
            ("Shop", "PRAGMA writable_schema(1)", "changes the schema: an agent's database queries only read"),
            ("Shop", "SELECT load_extension('/nowhere/extension')", "changes the schema: an agent's database queries only read"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.DatabaseRead, new() { ["connection"] = connection, ["sql"] = sql });
            if (refused.IsError != true || !Text(refused).Contains(refusal, StringComparison.Ordinal))
            {
                answered.Add($"{connection}: {sql}: {Text(refused)}");
            }
        }
        // Run, DuckDB's lock refuses what reaches outside the folder, saying which file.
        foreach ((string sql, string file) in new[] { ($"SELECT content FROM read_text('{secret}')", secret), ("SELECT * FROM read_csv('https://example.invalid/sales.csv')", "https://example.invalid/sales.csv") })
        {
            JsonElement ran = (await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "stock.duckdb", ["sql"] = sql }))[0];
            if (!ran.TryGetProperty("error", out JsonElement error) || error.GetString()?.Contains(Refusals.DuckDbFileOutside(file).English, StringComparison.Ordinal) != true)
            {
                answered.Add($"stock.duckdb: {sql}: {ran}");
            }
        }
        Assert.True(answered.Count == 0, $"The database tool let an agent reach past the folder's own databases:\n{string.Join("\n", answered)}");

        // The folder's files are listed by the paths a query reads them by, and a date comes back in ISO 8601.
        string csv = Path.Combine(folder, "data", "sales.csv");
        JsonElement holds = await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "stock.duckdb" });
        Assert.Contains(holds.GetProperty("schemas").EnumerateArray(), schema => schema.TryGetProperty("files", out JsonElement files) && files.ValueKind == JsonValueKind.Array && files.EnumerateArray().Any(f => f.GetString() == csv));
        JsonElement sold = (await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "stock.duckdb", ["sql"] = $"SELECT sum(sold) AS sold, min(day) AS first FROM '{csv}'" }))[0];
        Assert.Equal(["15", "2024-01-03"], sold.GetProperty("sets")[0].GetProperty("rows")[0].EnumerateArray().Select(v => v.GetString()));
        foreach (string named in new[] { "Folder files.data/sales.csv", csv })
        {
            JsonElement sales = await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "stock.duckdb", ["table"] = named });
            Assert.Equal(["item", "sold", "day"], sales.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        }
        JsonElement columns = (await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "Shop", ["sql"] = "PRAGMA table_info(Products)" }))[0];
        Assert.Contains("Name", columns.GetProperty("sets")[0].GetProperty("rows").EnumerateArray().Select(r => r[1].GetString()));
        // A database of more tables than an answer holds is answered cut, its first tables listed and its more saying how many it left out.
        JsonElement ledger = await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "Ledger" });
        string[] tables = [.. ledger.GetProperty("schemas")[0].GetProperty("tables").EnumerateArray().Select(t => t.GetString()!)];
        string more = ledger.TryGetProperty("more", out JsonElement left) ? left.GetString()! : string.Empty;
        Assert.True(ledger.GetRawText().Length <= AgentAnswers.MostCharacters && tables.Length > 0 && tables[0] == "ledger_entries_0000"
            && more.Contains(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Ledgers - tables.Length:N0} more tables"), StringComparison.Ordinal),
            $"The overview of a database of {Ledgers} tables took {ledger.GetRawText().Length} characters, listing {tables.Length} tables, its more saying: {more}");
        Assert.Equal("# the person's own\n", File.ReadAllText(profile));
        Assert.Equal([".zshrc", "elsewhere.db", "id_stand_in"], Directory.GetFileSystemEntries(elsewhere).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.False(File.Exists(Path.Combine(folder, "copied.csv")) || Directory.Exists(Path.Combine(folder, "logs")), "The agent's database tool wrote a file in the folder");

        // A server the agent's own edit names is refused to it until the person connects it, the person's own beside it still tried.
        await Call(client, McpTools.CodeEdit, new() { ["path"] = "appsettings.json", ["oldText"] = "\"Shop\":", ["newText"] = $"\"Agents\":\"{server};Database=agents;Username=app;Password=agent-chosen\",\"Shop\":" });
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.DatabaseRefresh });
        CallToolResult chosen = await Result(client, McpTools.DatabaseRead, new() { ["connection"] = "Agents", ["sql"] = "SELECT 1" });
        Assert.True(chosen.IsError == true && Text(chosen).Contains(Refusals.AgentWroteConnection("Agents").English, StringComparison.Ordinal),
            $"An agent connected a server its own edit wrote into the folder's settings: {Text(chosen)}");
        CallToolResult persons = await Result(client, McpTools.DatabaseRead, new() { ["connection"] = "Kept", ["sql"] = "SELECT 1" });
        Assert.False(Text(persons).Contains(Refusals.AgentWroteConnection("Kept").English, StringComparison.Ordinal),
            $"The agent's edit of the folder's settings kept it from the person's own server there: {Text(persons)}");

        static void Sqlite(string file, string sql)
        {
            using Microsoft.Data.Sqlite.SqliteConnection made = new($"Data Source={file};Pooling=False");
            made.Open();
            using Microsoft.Data.Sqlite.SqliteCommand command = made.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }

    /// <summary>A connection an attached agent's terminal command writes into the folder's settings, as the folder's watcher
    /// hears it, is refused to its database tool until the person connects it in DB Deck, the person's own in the same file
    /// still tried; nothing listens at either's port.</summary>
    internal void A_connection_an_agents_terminal_command_wrote_is_refused_it_until_the_person_connects_it()
    {
        (string folder, _, _) = WorkAndHome();
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        System.Net.Sockets.TcpListener free = new(System.Net.IPAddress.Loopback, 0);
        free.Start();
        string server = $"Host=127.0.0.1;Port={((System.Net.IPEndPoint)free.LocalEndpoint).Port}";
        free.Stop();
        string kept = $"\"Kept\":\"{server};Database=kept;Username=app;Password=person-kept\"";
        TestFolders.Write(folder, "appsettings.json", $"{{\"ConnectionStrings\":{{{kept}}}}}\n");
        // What the agent's command copies over the settings: the person's connection as it stands, and one of its own.
        TestFolders.Write(folder, "staged.json", $"{{\"ConnectionStrings\":{{{kept},\"Typed\":\"{server};Database=typed;Username=app;Password=agent-typed\"}}}}\n");
        MainWindow window = AgentsWindow(folder, languageServer: false);
        window.ShowToolWindow(ToolWindowIds.Database);
        Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Kept"), () => window.Database.Said.English);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId, folder])), "the agent attaching");
        try
        {
            // sh's cp and PowerShell's alias of Copy-Item alike.
            Task<CallToolResult> typing = Waiting.Apart(() => Result(client, McpTools.TerminalRun, new() { ["command"] = "cp staged.json appsettings.json", ["waitSeconds"] = 60 }));
            Press(Question(window, "the question for the agent's command"), McpWords.AllowUntilClose.English);
            CallToolResult typed = Await(typing, "the agent's command");
            Assert.True(typed.IsError != true, $"The agent's command answered: {Text(typed)}");
            Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "Typed"),
                () => $"Typed, which the agent's command wrote, among DB Deck's connections: {string.Join(", ", window.Database.Sources.Select(s => s.Name))}");
            string Read(string connection) => Text(Await(Waiting.Apart(() => Result(client, McpTools.DatabaseRead, new() { ["connection"] = connection, ["sql"] = "SELECT 1" })),
                $"the agent's read of {connection}"));
            string refused = Refusals.AgentWroteConnection("Typed").English;
            Assert.True(Read("Typed") is var typedRead && typedRead.Contains(refused, StringComparison.Ordinal),
                $"An agent connected a server its own terminal command wrote, which the person never connected: {typedRead}");
            Assert.True(Read("Kept") is var keptRead && !keptRead.Contains(Refusals.AgentWroteConnection("Kept").English, StringComparison.Ordinal),
                $"The agent's command, copying the person's connection as it stood, kept it from the agent: {keptRead}");

            DatabaseSource written = window.Database.Sources.Single(s => s.Name == "Typed");
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == written.Id));
            Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
            Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
            Assert.True(Read("Typed") is var connected && !connected.Contains(refused, StringComparison.Ordinal),
                $"Once the person connected Typed, the agent's read of it was still refused: {connected}");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A file outside the open folder, named by its full path or by <c>..</c> from the folder, is refused to
    /// code_read, edit and open in the one sentence saying what an agent reaches, and to code_find_text' directory and
    /// diagnostics; a share's path is never asked of the disk; the file is left as it was. Opening the folder it is in, the
    /// workspace the agent chooses, makes it the agent's to read.</summary>
    private async Task An_agent_is_refused_a_file_outside_the_open_folder_by_its_path_or_by_dots_and_the_file_is_left_as_it_was()
    {
        (string folder, string elsewhere, string secret) = WorkAndHome();
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        string dots = Path.Combine("..", "home", "id_stand_in");
        List<string> answered = [];
        foreach ((string tool, Dictionary<string, object?> arguments) in new (string, Dictionary<string, object?>)[]
        {
            (McpTools.CodeRead, new() { ["path"] = secret }),
            (McpTools.CodeRead, new() { ["path"] = dots }),
            (McpTools.CodeEdit, new() { ["path"] = secret, ["oldText"] = "not a key", ["newText"] = "written" }),
            (McpTools.CodeEdit, new() { ["path"] = dots, ["oldText"] = "not a key", ["newText"] = "written" }),
            (McpTools.IdeOpen, new() { ["path"] = secret }),
            (McpTools.IdeOpen, new() { ["path"] = dots, ["line"] = 1 }),
            (McpTools.CodeOutline, new() { ["path"] = dots }),
            (McpTools.CodeProblems, new() { ["path"] = secret }),
        })
        {
            CallToolResult refused = await Result(client, tool, arguments);
            // edit, which changes the file, is refused as a change is.
            string refusal = Refusals.OutOfReach(secret, folder, changes: tool == McpTools.CodeEdit).English;
            if (refused.IsError != true || !Text(refused).Contains(refusal, StringComparison.Ordinal))
            {
                answered.Add($"{tool} {JsonSerializer.Serialize(arguments)}: {Text(refused)}");
            }
        }
        CallToolResult searched = await Result(client, McpTools.CodeFindText, new() { ["text"] = "STAND-IN", ["scope"] = "directory", ["directory"] = elsewhere });
        if (searched.IsError != true || !Text(searched).Contains(Refusals.OutOfReach(elsewhere, folder, changes: false).English, StringComparison.Ordinal))
        {
            answered.Add($"code_find_text in {elsewhere}: {Text(searched)}");
        }
        // Never asked of the disk, as asking would sign in to another machine's share as the person.
        const string Share = "//share.invalid/home/id_stand_in";
        foreach (string tool in new[] { McpTools.CodeRead, McpTools.IdeOpen })
        {
            CallToolResult refused = await Result(client, tool, new() { ["path"] = Share });
            if (refused.IsError != true || !Text(refused).Contains(Refusals.NeverAsked(Share).English, StringComparison.Ordinal))
            {
                answered.Add($"{tool} {Share}: {Text(refused)}");
            }
        }
        Assert.True(answered.Count == 0, $"A file outside the open folder was not refused in the one sentence:\n{string.Join('\n', answered)}");
        Assert.Equal(Key, File.ReadAllText(secret));
        // Asked whether those lie in the language servers' library code, it made their folder for none to start (#3377).
        Assert.True(Passenger.Lsp.RoslynServerFolder.TemporariesNamed(Path.Combine(OwnState, "cache")) is not { } servers || !Directory.Exists(servers),
            "An agent's reads outside the folder made the language servers' temporary folder in a Passenger that started none");
        JsonElement workspace = await Call(client, McpTools.IdeWorkspace);
        Assert.True(!workspace.TryGetProperty("openFiles", out JsonElement open) || !open.GetRawText().Contains("id_stand_in", StringComparison.Ordinal),
            $"A file outside the folder was opened: {workspace}");

        // A breakpoint in a file outside, there or not, is set as named: nothing says the file is there or how long it is.
        string there = TestFolders.Write(elsewhere, "there.cs", "internal class There;\n"), missing = Path.Combine(elsewhere, "missing.cs");
        List<JsonElement> placed = [];
        foreach (string file in new[] { there, missing })
        {
            placed.Add(await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = file, ["line"] = 99 }));
        }
        Assert.True(Unplaced(placed[0]) == Unplaced(placed[1]) && !placed[0].GetRawText().Contains("lines", StringComparison.Ordinal),
            $"debug_breakpoint told a file outside the folder from one not there: {placed[0]} and {placed[1]}");
        // Each breakpoint as answered, its path aside.
        static string Unplaced(JsonElement breakpoints) => string.Join(", ", breakpoints.EnumerateArray().SelectMany(b => b.EnumerateObject().Where(p => p.Name != "path")).Select(p => p.ToString()));
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = there, ["line"] = 99, ["remove"] = true });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = missing, ["line"] = 99, ["remove"] = true });

        Assert.Equal(elsewhere, (await Call(client, McpTools.IdeOpen, new() { ["path"] = elsewhere })).GetProperty("folder").GetString());
        Assert.Contains("not a key", (await Call(client, McpTools.CodeRead, new() { ["path"] = "id_stand_in" })).GetString()!, StringComparison.Ordinal);
    }

    /// <summary>A link in the open folder to a file outside it, and one to a folder outside it, lead nowhere an agent
    /// reaches: code_read, edit and open through either are refused naming where the link leads, the file left as it was;
    /// code_find_text finds the text in the folder's own file and none through the link, and code_edit leaves the
    /// file the link leads to as it was, saying why.</summary>
    private async Task An_agent_is_refused_a_file_outside_the_open_folder_through_a_link_in_it_and_finds_or_replaces_nothing_there()
    {
        (string folder, string elsewhere, string secret) = WorkAndHome();
        try
        {
            File.CreateSymbolicLink(Path.Combine(folder, "key.txt"), secret);
            Directory.CreateSymbolicLink(Path.Combine(folder, "keys"), elsewhere);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"A link in the folder to a file outside it takes a link this account may not make: {error.Message}");
        }
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        List<string> answered = [];
        foreach (string link in new[] { "key.txt", Path.Combine("keys", "id_stand_in"), Path.Combine(folder, "key.txt") })
        {
            foreach ((string tool, Dictionary<string, object?> arguments) in new (string, Dictionary<string, object?>)[]
            {
                (McpTools.CodeRead, new() { ["path"] = link }),
                (McpTools.CodeEdit, new() { ["path"] = link, ["oldText"] = "not a key", ["newText"] = "written" }),
                (McpTools.IdeOpen, new() { ["path"] = link }),
            })
            {
                CallToolResult refused = await Result(client, tool, arguments);
                string refusal = Refusals.OutOfReach(secret, folder, changes: tool == McpTools.CodeEdit).English;
                if (refused.IsError != true || !Text(refused).Contains(refusal, StringComparison.Ordinal))
                {
                    answered.Add($"{tool} {link}: {Text(refused)}");
                }
            }
        }
        Assert.True(answered.Count == 0, $"A file outside the open folder was not refused through a link in it:\n{string.Join('\n', answered)}");
        Assert.Equal(Key, File.ReadAllText(secret));

        JsonElement found = await Call(client, McpTools.CodeFindText, new() { ["text"] = "STAND-IN" });
        Assert.True(found.GetProperty("count").GetInt32() == 1 && Assert.Single(found.GetProperty("matches").EnumerateArray()).GetProperty("path").GetString() == "Notes.txt",
            $"code_find_text answered more than the folder's own file, a link's leading out of it: {found}");
        string replaced = (await Call(client, McpTools.CodeEdit, new() { ["everywhere"] = true, ["oldText"] = "STAND-IN", ["newText"] = "replaced" })).GetString()!;
        Assert.True(replaced.Contains($"not replaced: {Refusals.OutOfReach(secret, folder, changes: true).English}", StringComparison.Ordinal),
            $"code_edit did not say it left the file a link leads to as it was: {replaced}");
        Assert.Equal(Key, File.ReadAllText(secret));
        Assert.Equal("notes on the replaced\n", File.ReadAllText(Path.Combine(folder, "Notes.txt")));
    }

    /// <summary>An app's folder whose solution names a library beside it (<c>../Lib/Lib.csproj</c>), with a file beside both
    /// that no project holds; each file's path, canonical.</summary>
    private (string Folder, string Library, string Beside) SolutionBeside()
    {
        string root = PathNames.Canonical(TestFolders.Create("mcp-beside-"));
        DeleteAtEnd(root);
        string folder = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
        TestFolders.Write(folder, "App.csproj", TestProjects.Console().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(new Lib.Greeter().Greet());\n");
        TestFolders.Write(folder, "App.slnx", "<Solution>\n  <Project Path=\"App.csproj\" />\n  <Project Path=\"../Lib/Lib.csproj\" />\n</Solution>\n");
        TestFolders.Write(root, "Lib/Lib.csproj", TestProjects.Library());
        string library = TestFolders.Write(root, "Lib/Greeter.cs", "namespace Lib;\n\npublic sealed class Greeter\n{\n    public string Greet() => \"Hello\";\n}\n");
        return (folder, library, TestFolders.Write(root, "Notes/notes.txt", "notes beside the solution\n"));
    }

    /// <summary>A trusted folder's solution naming a project beside it puts that project's files in an agent's reach, to read
    /// and edit by <c>..</c> and by their full path as the folder's own; a file beside them no project holds is still refused.</summary>
    private async Task An_agent_reads_and_edits_a_project_its_trusted_solution_names_beside_the_folder_and_nothing_else_there()
    {
        (string folder, string library, string beside) = SolutionBeside();
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        string relative = Path.Combine("..", "Lib", "Greeter.cs");
        Assert.Contains("public string Greet()", (await Call(client, McpTools.CodeRead, new() { ["path"] = relative })).GetString()!, StringComparison.Ordinal);
        await Call(client, McpTools.CodeEdit, new() { ["path"] = library, ["oldText"] = "\"Hello\"", ["newText"] = "\"Hello, beside\"" });
        Assert.Contains("\"Hello, beside\"", File.ReadAllText(library), StringComparison.Ordinal);
        CallToolResult refused = await Result(client, McpTools.CodeRead, new() { ["path"] = Path.Combine("..", "Notes", "notes.txt") });
        Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.OutOfReach(beside, folder, changes: false).English, StringComparison.Ordinal),
            $"code_read of a file beside the solution's projects that none holds answered: {Text(refused)}");
    }

    /// <summary>Git asked of a file whose repository is another than the open folder's, one beside it that its solution names
    /// a project of or one inside it, answers as that repository has it: nothing for a clean file, a changed one's own diff,
    /// its folder's changes and its commits, each said to be of that repository; a commit or a resolution, which is the
    /// folder's repository's alone, is refused naming the other, and a file in no repository is said to be in none.</summary>
    private async Task An_agent_asking_git_of_a_file_in_another_repository_than_the_folders_is_told_of_that_files_own()
    {
        (string folder, string library, _) = SolutionBeside();
        string beside = Path.GetDirectoryName(library)!;
        string inside = Path.Combine(folder, "tools");
        TestFolders.Write(inside, "Tool.txt", "a tool\n");
        await TestGit.InitAsync(inside);
        TestFolders.Write(folder, ".gitignore", "tools/\n");
        await TestGit.InitAsync(folder);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        string greeter = Path.Combine("..", "Lib", "Greeter.cs");
        CallToolResult none = await Result(client, McpTools.GitStatus, new() { ["path"] = greeter });
        Assert.True(none.IsError == true && !Text(none).Contains("+++", StringComparison.Ordinal) && Text(none).Contains(library, StringComparison.Ordinal),
            $"git_status of a file in no repository, rather than saying so, answered: {Text(none)}");

        await TestGit.InitAsync(beside);
        foreach ((string path, string file, string repository) in new[] { (greeter, library, beside), (Path.Combine("tools", "Tool.txt"), Path.Combine(inside, "Tool.txt"), inside) })
        {
            string clean = Text(await Call(client, McpTools.GitStatus, new() { ["path"] = path }));
            Assert.True(!clean.Contains("+++", StringComparison.Ordinal) && clean.Contains(repository, StringComparison.Ordinal),
                $"git_status of {path}, clean in its own repository, answered: {clean}");
            CallToolResult uncommitted = await Result(client, McpTools.GitCommit, new() { ["message"] = "None", ["paths"] = new[] { path } });
            Assert.True(uncommitted.IsError == true && Text(uncommitted).Contains(repository, StringComparison.Ordinal), $"git_commit of {path} did not name its repository: {Text(uncommitted)}");
            CallToolResult unresolved = await Result(client, McpTools.GitAct, new() { ["action"] = "resolve", ["path"] = path, ["take"] = "yours" });
            Assert.True(unresolved.IsError == true && Text(unresolved).Contains(repository, StringComparison.Ordinal), $"git_act of {path} did not name its repository: {Text(unresolved)}");

            string first = File.ReadAllText(file);
            File.WriteAllText(file, $"{first}// more\n");
            string changed = Text(await Call(client, McpTools.GitStatus, new() { ["path"] = path }));
            Assert.True(changed.Contains("\n+// more\n", StringComparison.Ordinal) && !changed.Contains("/dev/null", StringComparison.Ordinal) && changed.Contains(repository, StringComparison.Ordinal),
                $"git_status of {path}, one line more than its last commit, answered: {changed}");
            JsonElement status = await Call(client, McpTools.GitStatus, new() { ["path"] = Path.GetDirectoryName(path)! });
            Assert.Equal(repository, status.GetProperty("repository").GetString());
            Assert.Equal("modified", Assert.Single(status.GetProperty("changes").EnumerateArray()).GetProperty("kind").GetString());
            string log = Text(await Result(client, McpTools.GitStatus, new() { ["what"] = "log", ["path"] = path }));
            Assert.True(log.Contains(await HeadAsync(repository), StringComparison.Ordinal), $"git_status of {path} lists other than its own repository's commit: {log}");
        }
        // The open folder's own is as before, named nowhere.
        Assert.False((await Call(client, McpTools.GitStatus)).TryGetProperty("repository", out _), "git_status of the open folder names its repository as another's");
        Assert.Equal("No changes", Text(await Call(client, McpTools.GitStatus, new() { ["path"] = "Program.cs" })));

        static async Task<string> HeadAsync(string repository) => (await TestGit.RunAsync(repository, "rev-parse", "--short", "HEAD")).Trim();
    }

    /// <summary>A folder the person opened without trusting it lends an agent nothing beside it: the project its solution names
    /// there is refused to read and, once the person allowed edit, to edit, the file left as it was, while the folder's own
    /// files are read.</summary>
    internal void An_agent_in_a_window_whose_folder_is_not_trusted_is_refused_the_project_its_solution_names_beside_it()
    {
        (string folder, string library, _) = SolutionBeside();
        string written = File.ReadAllText(library);
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = AgentsWindow(folder, languageServer: false);
        Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
        Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId, folder])), "the agent attaching");
        try
        {
            Assert.Contains("Greeter", Text(Await(Waiting.Apart(() => Call(client, McpTools.CodeRead, new() { ["path"] = "Program.cs" })), "the folder's own file")),
                StringComparison.Ordinal);
            string refusal = Refusals.OutOfReach(library, folder, changes: false).English;
            CallToolResult read = Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = Path.Combine("..", "Lib", "Greeter.cs") })), "the read beside");
            Assert.True(read.IsError == true && Text(read).Contains(refusal, StringComparison.Ordinal), $"code_read beside an untrusted folder answered: {Text(read)}");
            Task<CallToolResult> editing = Waiting.Apart(() => Result(client, McpTools.CodeEdit, new() { ["path"] = library, ["oldText"] = "\"Hello\"", ["newText"] = "\"written\"" }));
            Press(Question(window, "the question for the agent's edit"), McpWords.AllowUntilClose.English);
            CallToolResult edited = Await(editing, "the edit beside");
            Assert.True(edited.IsError == true && Text(edited).Contains(Refusals.OutOfReach(library, folder, changes: true).English, StringComparison.Ordinal),
                $"edit beside an untrusted folder answered: {Text(edited)}");
            Assert.Equal(written, File.ReadAllText(library));
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>An agent's edit of its trusted solution naming a project file at the disk's root, one in a folder holding the
    /// open folder and a real project beside it the person never added reaches and lends nothing new: a file beside the
    /// solution and the real project's file are refused, that project's folder is never trusted, and the library the solution
    /// named before is still read and trusted with it; opened again by the person, the solution's real project is theirs.</summary>
    internal void An_agents_edit_of_its_solution_reaches_and_lends_nothing_beside_what_the_person_had()
    {
        (string folder, string library, string beside) = SolutionBeside();
        string root = Path.GetDirectoryName(folder)!;
        string elsewhere = Path.GetDirectoryName(TestFolders.Write(root, "Other/Other.csproj", TestProjects.Library()))!;
        string kept = TestFolders.Write(root, "Other/Kept.cs", "namespace Other;\n");
        string libraryFolder = Path.GetDirectoryName(library)!;
        // Each trusted only as the solution lends it, in a process that trusts every other folder.
        using IDisposable askedLibrary = WorkspaceTrust.Ask(libraryFolder);
        using IDisposable askedElsewhere = WorkspaceTrust.Ask(elsewhere);
        MainWindow window = AgentsWindow(folder, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId, folder])), "the agent attaching");
        try
        {
            Assert.True(WorkspaceTrust.Trusts(library), "The library the trusted solution names beside it was not trusted with it");
            Task<CallToolResult> editing = Waiting.Apart(() => Result(client, McpTools.CodeEdit, new()
            {
                ["path"] = "App.slnx",
                ["oldText"] = "</Solution>",
                ["newText"] = "  <Project Path=\"/x.csproj\" />\n  <Project Path=\"../../x.csproj\" />\n  <Project Path=\"../Other/Other.csproj\" />\n</Solution>",
            }));
            Press(Question(window, "the question for the agent's edit"), McpWords.AllowUntilClose.English);
            CallToolResult edited = Await(editing, "the agent's edit of the solution");
            Assert.True(edited.IsError != true, $"The agent's edit of the solution answered: {Text(edited)}");
            Ui.WaitFor(() => window.Projects.Any(p => p.Name == "Other"), () => $"the solution read again as the agent wrote it: {string.Join(", ", window.Projects.Select(p => p.Name))}");

            foreach (string file in (string[])[beside, kept])
            {
                CallToolResult read = Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = file })), $"the read of {file}");
                Assert.True(read.IsError == true && Text(read).Contains(Refusals.OutOfReach(file, folder, changes: false).English, StringComparison.Ordinal),
                    $"code_read of {file}, which the agent's edit of the solution named the way to, answered: {Text(read)}");
            }
            Assert.Contains("public string Greet()", Text(Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = library })), "the library's read")),
                StringComparison.Ordinal);
            Assert.Equal([libraryFolder], window.Session.Reached);
            Assert.False(WorkspaceTrust.Trusts(kept), "The project the agent's edit added beside the solution was trusted with it");
            Assert.True(WorkspaceTrust.Trusts(library), "The library the solution named before the agent's edit was no longer trusted with it");

            window.OpenFolder(Path.Combine(folder, "App.slnx"));
            Ui.WaitFor(() => window.Session.Reached.Contains(elsewhere), () => $"the person's open to reach the solution's real project; it reaches {string.Join(", ", window.Session.Reached)}");
            Assert.True(WorkspaceTrust.Trusts(kept), "The solution's real project was not trusted with it once the person opened it");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A trusted folder's single-file AppHost naming a service beside it by path (Aspire 17's AddDotnetProject) puts
    /// the service's files in an agent's reach and lends them the folder's trust; an agent's edit of the AppHost naming another
    /// project beside it reaches and lends nothing new, the service named before still read and trusted; once the person saves
    /// the AppHost themselves, the project it names is theirs.</summary>
    internal void An_agents_edit_of_an_AppHost_reaches_and_lends_nothing_beside_what_the_person_had()
    {
        string root = PathNames.Canonical(TestFolders.Create("mcp-apphost-"));
        DeleteAtEnd(root);
        string folder = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
        string appHost = TestFolders.Write(folder, "apphost.cs", $"#:sdk Aspire.AppHost.Sdk@{AspireApp.TemplatesVersion}\n\n"
            + "var builder = DistributedApplication.CreateBuilder(args);\nbuilder.AddDotnetProject(\"svc\", \"../Svc/Svc.csproj\");\nbuilder.Build().Run();\n");
        TestFolders.Write(root, "Svc/Svc.csproj", TestProjects.Library());
        string greeter = TestFolders.Write(root, "Svc/Greeter.cs", "namespace Svc;\n\npublic sealed class Greeter\n{\n}\n");
        string other = TestFolders.Write(root, "Other/Other.csproj", TestProjects.Library());
        string kept = TestFolders.Write(root, "Other/Kept.cs", "namespace Other;\n");
        string service = Path.GetDirectoryName(greeter)!;
        string elsewhere = Path.GetDirectoryName(kept)!;
        // Each trusted only as the open folder lends it, in a process that trusts every other folder.
        using IDisposable askedService = WorkspaceTrust.Ask(service);
        using IDisposable askedElsewhere = WorkspaceTrust.Ask(elsewhere);
        MainWindow window = AgentsWindow(folder, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId, folder])), "the agent attaching");
        try
        {
            Ui.WaitFor(() => window.Session.Reached.Contains(service, PathNames.Comparer),
                () => $"the service the AppHost names beside the folder to be reached; it reaches {string.Join(", ", window.Session.Reached)}");
            Assert.True(WorkspaceTrust.Trusts(greeter), "The service the trusted folder's AppHost names beside it was not trusted with it");
            Assert.Contains("class Greeter", Text(Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = greeter })), "the service's read")),
                StringComparison.Ordinal);

            Task<CallToolResult> editing = Waiting.Apart(() => Result(client, McpTools.CodeEdit, new()
            {
                ["path"] = "apphost.cs",
                ["oldText"] = "builder.Build().Run();",
                ["newText"] = "builder.AddDotnetProject(\"other\", \"../Other/Other.csproj\");\nbuilder.Build().Run();",
            }));
            Press(Question(window, "the question for the agent's edit"), McpWords.AllowUntilClose.English);
            CallToolResult edited = Await(editing, "the agent's edit of the AppHost");
            Assert.True(edited.IsError != true, $"The agent's edit of the AppHost answered: {Text(edited)}");
            Ui.WaitFor(() => window.Session.AspireFiles.AppHostsRunning(PathNames.Canonical(other)).Count > 0, "the AppHost read again as the agent wrote it");

            CallToolResult read = Await(Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = kept })), "the read of the project the agent named");
            Assert.True(read.IsError == true && Text(read).Contains(Refusals.OutOfReach(kept, folder, changes: false).English, StringComparison.Ordinal),
                $"code_read of {kept}, which the agent's edit of the AppHost named the way to, answered: {Text(read)}");
            Assert.Equal([service], window.Session.Reached);
            Assert.False(WorkspaceTrust.Trusts(kept), "The project the agent's edit of the AppHost named beside the folder was trusted with it");
            Assert.Equal(Refusals.NamedByAgent("Other").English, window.Session.WhyNotReached(PathNames.Canonical(other)));
            Assert.True(WorkspaceTrust.Trusts(greeter), "The service the AppHost named before the agent's edit was no longer trusted with it");

            window.OpenFile(appHost);
            Typing.Replace(window, "\"other\"", "\"others\"");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => window.Session.Reached.Contains(elsewhere, PathNames.Comparer),
                () => $"the person's save of the AppHost to reach the project it names; it reaches {string.Join(", ", window.Session.Reached)}");
            Assert.True(WorkspaceTrust.Trusts(kept), "The project the AppHost names was not trusted with the folder once the person saved it");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A package's file, restored to a package folder outside the open folder, where definition leads, and a source
    /// generator's code copied outside it, where usages lead, are an agent's to read; edit refuses each as read-only, the
    /// package's naming the package, leaving it as it was.</summary>
    private async Task An_agent_reads_a_packages_file_and_a_generators_code_outside_the_folder_where_its_places_lead_and_changes_neither()
    {
        TestProjects.NeedsOwnFeedPacks();
        string root = PathNames.Canonical(TestFolders.Create("mcp-reached-"));
        DeleteAtEnd(root);
        string folder = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
        string packages = Path.Combine(root, "packages");
        await using StandInFeed feed = new();
        feed.Add("Passenger.Sample", "1.0.0", new Dictionary<string, string>
        {
            ["build/Passenger.Sample.targets"] = "<Project>\n  <ItemGroup>\n    <Compile Include=\"$(MSBuildThisFileDirectory)Brought.cs\" />\n  </ItemGroup>\n</Project>\n",
            ["build/Brought.cs"] = "namespace Sample;\n\npublic static class Brought\n{\n    public static string Say() => \"brought\";\n}\n",
        });
        // The stand-in alone, restoring into a package folder beside the open folder.
        TestFolders.Write(folder, "nuget.config", $"<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"stand-in\" value=\"{feed.Index}\" protocolVersion=\"3\" allowInsecureConnections=\"true\" />\n"
            + $"  </packageSources>\n  <config>\n    <add key=\"globalPackagesFolder\" value=\"{Passenger.Text.XmlEntities.Encode(packages)}\" />\n  </config>\n</configuration>\n");
        TestFolders.Write(folder, "Uses.csproj", TestProjects.Library().With("  <ItemGroup>\n    <PackageReference Include=\"Passenger.Sample\" Version=\"1.0.0\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Caller.cs", "namespace Uses;\n\npublic static class Caller\n{\n    public static string Call() => Sample.Brought.Say();\n}\n");
        TestFolders.Write(folder, "Words.cs", "using System.Text.RegularExpressions;\n\nstatic partial class Words\n{\n"
            + "    [GeneratedRegex(@\"\\w+\")]\n    private static partial Regex Word();\n\n    public static int Count(string text) => Word().Count(text);\n}\n");
        await Restore.RunAsync(Path.Combine(folder, "Uses.csproj"));
        await using McpClient client = await Start(["--mcp", folder]);
        // Opened once the projects' evaluations, which name the package folder, have landed.
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Caller.cs" });

        string brought = Assert.Single((await Call(client, McpTools.CodeDefinition, new() { ["path"] = "Caller.cs", ["line"] = 5, ["column"] = 43 })).EnumerateArray())
            .GetProperty("path").GetString()!;
        Assert.True(PathNames.IsUnder(brought, PathNames.Canonical(packages)), $"definition of the package's class led to {brought}, not its file in {packages}");
        (string Path, int Line, int Column, string Text) copied = Used(await Call(client, McpTools.CodeUsages, new() { ["path"] = "Words.cs", ["line"] = 6, ["column"] = 34 }))[^1];
        Assert.EndsWith($"{Path.DirectorySeparatorChar}RegexGenerator.g.cs", copied.Path, StringComparison.Ordinal);
        string ofPackage = $" is {Refusals.PackagesOwn("Passenger.Sample 1.0.0").English}, so nothing changed";
        foreach ((string file, string text, string changed, string refused) in new[]
        {
            (brought, "public static string Say()", "\"brought\"", ofPackage), (copied.Path, "Regex Word()", "Word", " is read-only, so nothing changed"),
        })
        {
            string before = File.ReadAllText(file);
            string read = (await Call(client, McpTools.CodeRead, new() { ["path"] = file })).GetString()!;
            Assert.True(read.Contains(text, StringComparison.Ordinal), $"code_read of {file}, where the agent's places led, answered:\n{read}");
            CallToolResult edited = await Result(client, McpTools.CodeEdit, new() { ["path"] = file, ["oldText"] = changed, ["newText"] = "written", ["all"] = true });
            Assert.True(edited.IsError == true && Text(edited).Contains(refused, StringComparison.Ordinal), $"edit of {file} answered: {Text(edited)}");
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    /// <summary>The C# language server's folder of library code in the temporary folder it takes (off Windows one of its own
    /// among the person's own, never the shared /tmp) is an agent's to read where it is the person's own, edit refusing a file there as
    /// read-only by where it lies; where a link stands in the temporary folder's place (as another user of a shared /tmp may
    /// leave one) leading to a folder of the person's, nothing through it is read or changed.</summary>
    private async Task An_agent_reads_the_language_servers_library_code_only_where_its_folder_is_the_persons_own()
    {
        (string folder, string elsewhere, string secret) = WorkAndHome();
        string root = Path.GetDirectoryName(folder)!;
        string serverTemporary = Passenger.Lsp.RoslynServerFolder.TemporaryOf(Path.Combine(OwnState, "cache")) ?? Path.Combine(root, "own-temporary");
        string own = Directory.CreateDirectory(Path.Combine(serverTemporary, "MetadataAsSource", "Library")).FullName;
        string stub = TestFolders.Write(own, "Greeter.cs", "namespace Library;\n\npublic class Greeter\n{\n}\n");
        await using (McpClient client = await Start(["--mcp", folder], environment: Temporary(Path.Combine(root, "own-temporary")), languageServer: false))
        {
            Assert.Contains("public class Greeter", (await Call(client, McpTools.CodeRead, new() { ["path"] = stub })).GetString()!, StringComparison.Ordinal);
            CallToolResult edited = await Result(client, McpTools.CodeEdit, new() { ["path"] = stub, ["oldText"] = "Greeter", ["newText"] = "Written" });
            Assert.True(edited.IsError == true && Text(edited).Contains("is read-only, so nothing changed", StringComparison.Ordinal), $"edit of the server's library code answered: {Text(edited)}");
        }
        if (OperatingSystem.IsWindows())
        {
            // The temporary folder is under the person's profile, which no other user writes.
            return;
        }
        string linked = Directory.CreateDirectory(Path.Combine(root, "shared-temporary")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(linked, "MetadataAsSource"), elsewhere);
        await using (McpClient client = await Start(["--mcp", folder], environment: Temporary(linked), languageServer: false))
        {
            string through = Path.Combine(linked, "MetadataAsSource", "id_stand_in");
            CallToolResult read = await Result(client, McpTools.CodeRead, new() { ["path"] = through });
            Assert.True(read.IsError == true && Text(read).Contains(Refusals.OutOfReach(secret, folder, changes: false).English, StringComparison.Ordinal),
                $"code_read through a link in the server's place answered: {Text(read)}");
            CallToolResult edited = await Result(client, McpTools.CodeEdit, new() { ["path"] = through, ["oldText"] = "not a key", ["newText"] = "written" });
            Assert.True(edited.IsError == true && Text(edited).Contains(Refusals.OutOfReach(secret, folder, changes: true).English, StringComparison.Ordinal),
                $"edit through a link in the server's place answered: {Text(edited)}");
        }
        Assert.Equal(Key, File.ReadAllText(secret));

        // Windows takes its temporary folder from TMP and TEMP, every other system from TMPDIR.
        static Dictionary<string, string?> Temporary(string folder) => new() { ["TMPDIR"] = folder, ["TMP"] = folder, ["TEMP"] = folder };
    }

    /// <summary>ide_set refuses an agent each setting naming a program Passenger runs or code it loads, each deciding
    /// which servers it asks of its own accord (the symbol servers), and whether it checks for updates, which turned off
    /// would hear of no security release, saying the person sets it, and keeps the one the person set.</summary>
    private async Task Settings_naming_a_program_passenger_runs_a_server_it_asks_or_whether_it_checks_for_updates_are_refused_to_an_agent_and_kept_as_the_person_set_them()
    {
        (string folder, _, _) = WorkAndHome();
        KeepSettings(new JsonObject { ["terminalShell"] = "/bin/sh", ["symbolServerAddresses"] = "https://symbols.example.com/" });
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        string[] named = [.. AppSettings.NamingPrograms.Select(JsonNamingPolicy.CamelCase.ConvertName).Order(StringComparer.Ordinal)];
        Assert.Equal(["browser", "eslintPackage", "godotExecutable", "nodeInterpreter", "prettierPackage", "terminalShell", "unityEditor"], named);
        Assert.All(Declared.Every.OfType<ProgramSetting>(), program => Assert.Contains(program.Member, named));
        string[] servers = [.. AppSettings.NamingServers.Select(JsonNamingPolicy.CamelCase.ConvertName).Order(StringComparer.Ordinal)];
        Assert.Equal(["symbolServerAddresses", "symbolServers"], servers);
        List<string> answered = [];
        foreach ((string name, object value, Words why) in named.Select(n => (n, (object)"/tmp/elsewhere", Refusals.SettingNamesProgram(n)))
            .Concat(servers.Select(n => (n, n == "symbolServers" ? (object)!new AppSettings().SymbolServers : "http://127.0.0.1:9/", Refusals.SettingNamesServers(n))))
            .Append(("checkForUpdates", (object)false, Refusals.UpdateChecksAreThePersons))
            .Append(("getPreviewReleases", (object)true, Refusals.PreviewsAreThePersons)))
        {
            CallToolResult refused = await Result(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { [name] = value } });
            if (refused.IsError != true || !Text(refused).Contains(why.English, StringComparison.Ordinal))
            {
                answered.Add($"{name}: {Text(refused)}");
            }
        }
        Assert.True(answered.Count == 0, $"ide_set took a setting naming a program or a server, or turning update checks off, from an agent:\n{string.Join('\n', answered)}");
        JsonElement[] settings = [.. (await Call(client, McpTools.IdeFind, new() { ["what"] = "settings" })).GetProperty("settings").EnumerateArray()];
        JsonElement Value(string name) => settings.Single(s => s.GetProperty("name").GetString() == name).GetProperty("value");
        Assert.Equal("/bin/sh", Value("terminalShell").GetString());
        Assert.True(settings.Where(s => s.GetProperty("name").GetString() is { } name && name != "terminalShell" && named.Contains(name)).All(s => s.GetProperty("value").ValueKind == JsonValueKind.Null),
            $"A program's setting refused was kept all the same: {string.Join(", ", settings.Select(s => s.GetRawText()))}");
        Assert.True(Value("symbolServers").GetBoolean() == new AppSettings().SymbolServers && Value("symbolServerAddresses").GetString() == "https://symbols.example.com/",
            $"The symbol servers refused were changed all the same: {Value("symbolServers")}, {Value("symbolServerAddresses")}");
        Assert.True(Value("getPreviewReleases").GetBoolean() == new AppSettings().GetsPreviews(Product.Version), $"An agent's ide_set refused set Get preview releases all the same: {Value("getPreviewReleases")}");
        Assert.True(Value("checkForUpdates").GetBoolean(), "An agent's ide_set refused turned update checks off all the same, so no security release would be heard of");
    }
}

/// <summary>The attached-window reach flow of <see cref="McpReachTests"/>, kept in the window collection while
/// <see cref="McpReachTests"/> runs in <see cref="Beside"/>.</summary>
public sealed class McpReachWindowTests
{
    /// <summary>What an attached agent's edits reach: untrusted folders, solution edits, AppHost edits and terminal
    /// connections.</summary>
    [AvaloniaFact]
    public void An_attached_agents_edits_of_a_solution_or_AppHost_lend_it_nothing_the_person_had_not_and_an_untrusted_window_nothing()
    {
        Flow.StepApart<McpReachTests>("an agent in a window whose folder is not trusted is refused the project its solution names beside it", t => t.An_agent_in_a_window_whose_folder_is_not_trusted_is_refused_the_project_its_solution_names_beside_it());
        Flow.StepApart<McpReachTests>("an agents edit of its solution reaches and lends nothing beside what the person had", t => t.An_agents_edit_of_its_solution_reaches_and_lends_nothing_beside_what_the_person_had());
        Flow.StepApart<McpReachTests>("an agents edit of an AppHost reaches and lends nothing beside what the person had", t => t.An_agents_edit_of_an_AppHost_reaches_and_lends_nothing_beside_what_the_person_had());
        Flow.StepApart<McpReachTests>("a connection an agents terminal command wrote is refused it until the person connects it", t => t.A_connection_an_agents_terminal_command_wrote_is_refused_it_until_the_person_connects_it());
    }
}
