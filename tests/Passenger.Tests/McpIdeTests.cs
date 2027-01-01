using System.Diagnostics;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.App;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>The IDE's own windows for an agent: Find in Files in the window's scopes and masks, a file's Local History read
/// and reverted, what Problems and the Build window list beyond a build's answer, the person's settings read and changed as
/// Settings changes them, and a Razor component's errors, names and usages. Attach Profiler on a program already running
/// is <see cref="McpIdeProfilingTests"/>'.</summary>
[Collection(Beside.Name)]
[AboutMacOS]
public sealed class McpIdeTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpIdeTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    /// <summary>An agent's state, settings, .editorconfig overrides, local history locking and project evaluation/build
    /// caches run concurrently across independent sessions.</summary>
    [Fact]
    public async Task An_agents_Passenger_keeps_its_settings_local_history_and_project_caches_as_the_state_holds_them()
    {
        restored.Expect(3);
        await Flow.ApartAllAsync(3, () => new McpIdeTests(restored),
            ("an agents passenger started again on its named state takes up the evaluations and builds its first start kept and makes a changed projects again", t => t.An_agents_passenger_started_again_on_its_named_state_takes_up_the_evaluations_and_builds_its_first_start_kept()),
            ("an agents passenger started again after the solutions mapping moved a project evaluates and builds it again", t => t.An_agents_passenger_started_again_after_the_solutions_mapping_moved_a_project_evaluates_and_builds_it_again()),
            ("an agents passenger with no state of its own takes up what the persons state keeps of the folder and writes nothing there", t => t.An_agents_passenger_with_no_state_of_its_own_takes_up_what_the_persons_state_keeps_of_the_folder_and_writes_nothing_there()),
            ("an agents passenger opens on the settings kept in its named state and keeps its changes its own", t => t.An_agents_passenger_opens_on_the_settings_kept_in_its_named_state_and_keeps_its_changes_its_own()),
            ("a label put while another passenger holds local history is answered as waiting and listed once let go", t => t.A_label_put_while_another_passenger_holds_local_history_is_answered_as_waiting_and_listed_once_let_go()),
            ("settings say what the folders editorconfig files set over each setting", t => t.Settings_say_what_the_folders_editorconfig_files_set_over_each_setting()));
    }

    /// <summary>An agent's find/replace, local history revert, Problems and build output, Razor diagnostics and usages,
    /// grammar-waiting and Git IDE actions, and window screenshots run concurrently across independent sessions.</summary>
    [Fact]
    public async Task An_agent_finds_builds_checks_problems_actions_pictures_and_Razor_as_the_window_holds_them()
    {
        restored.Expect(2);
        await Flow.ApartAllAsync(3, () => new McpIdeTests(restored),
            ("an agent finds text in the windows scopes reverts a file through local history and reads problems and the build window", t => t.An_agent_finds_text_in_the_windows_scopes_reverts_a_file_through_local_history_and_reads_problems_and_the_build_window()),
            ("an agent reads a razor components errors names and usages through roslyns razor", t => t.An_agent_reads_a_razor_components_errors_names_and_usages_through_roslyns_razor()),
            ("problems of thousands of warnings answer within the limit errors first and a path or severity reaches the rest", t => t.Problems_of_thousands_of_warnings_answer_within_the_limit_errors_first_and_a_path_or_severity_reaches_the_rest()),
            ("an agents ide action waits for its work and answers what it came to asking nobody", t => t.An_agents_ide_action_waits_for_its_work_and_answers_what_it_came_to_asking_nobody()),
            ("an action waits for the grammar reading the file it asks of", t => t.An_action_waits_for_the_grammar_reading_the_file_it_asks_of()),
            ("an agents picture of passengers window at any scale shows the code and the active tabs name", t => t.An_agents_picture_of_passengers_window_at_any_scale_shows_the_code_and_the_active_tabs_name()),
            ("an agents directory scope inside node modules or bin finds and replaces what its files hold", t => t.An_agents_directory_scope_inside_node_modules_or_bin_finds_and_replaces_what_its_files_hold()));
    }

    /// <summary>A label put while another Passenger on the same state holds Local History past the call's wait is answered as
    /// waiting for it, never as put, and is listed once that Passenger lets go (#1791).</summary>
    private async Task A_label_put_while_another_passenger_holds_local_history_is_answered_as_waiting_and_listed_once_let_go()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-label-"));
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "hello\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        await Call(client, McpTools.HistoryLabel, new() { ["name"] = "first" });
        string root = Path.Combine(Passenger.App.State.ProjectState.FolderOf(OwnState, folder), "localHistory");
        Assert.True(File.Exists(Path.Combine(root, "changes.log")), $"No Local History log at {root} after a label was put");

        string answer;
        using (FileStream holding = new(Path.Combine(root, "changes.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            answer = (await Call(client, McpTools.HistoryLabel, new() { ["name"] = "held" })).GetString()!;
        }
        Assert.True(answer.StartsWith("Label held waits for another Passenger", StringComparison.Ordinal),
            $"A label put while another Passenger held Local History past the call's wait answered \"{answer}\", as if it were kept");
        JsonElement labelled = (await Call(client, McpTools.HistoryList)).GetProperty("rows")[0];
        Assert.True(labelled.GetProperty("title").GetString() == "held" && labelled.GetProperty("label").GetBoolean(),
            $"Once the other Passenger let go, Local History's newest row is {labelled.GetRawText()}, not the label held");
    }

    /// <summary>A grammar takes a moment to read a long file, whose lines inside strings Convert Indentation must know: the action
    /// waits for it, right after the file opens and again after the edit its first conversion made, where each refused the agent.</summary>
    private async Task An_action_waits_for_the_grammar_reading_the_file_it_asks_of()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-grammar-"));
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, "long.py"), string.Concat(Enumerable.Range(0, 6000).Select(i => $"def f{i}(a):\n    if a:\n        return [x for x in a]\n    return None\n\n\n")));
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "long.py" });
        foreach (string action in (string[])[AppActions.ConvertIndentationToTabs, AppActions.ConvertIndentationToSpaces])
        {
            CallToolResult converted = await Result(client, McpTools.IdeAction, new() { ["action"] = action });
            Assert.True(converted.IsError != true, $"{action} answered: {Text(converted)}");
        }
    }

    /// <summary>A solution of thousands of warnings and an error answers Problems' lists within their limit, the error first,
    /// saying how many warnings it left out and how to ask for them: severity error gives the error alone, a folder's path the
    /// lists within it, and each file's path its own, read on from the line its words name past the limit, which together
    /// reach every warning.</summary>
    private async Task Problems_of_thousands_of_warnings_answer_within_the_limit_errors_first_and_a_path_or_severity_reaches_the_rest()
    {
        await TakeFolderAsync();
        const int Files = 12;
        const int Each = 250;
        Write("Bad.cs", "class Bad\n{\n    public int Count = \"none\";\n}\n");
        for (int file = 0; file < Files; file++)
        {
            Write($"Warnings/W{file}.cs", $"static class W{file}\n{{\n    static void M()\n    {{\n{string.Concat(Enumerable.Range(0, Each).Select(i => $"        int v{i} = {i};\n"))}    }}\n}}\n");
        }
        await using McpClient client = await Start(["--mcp", Folder]);
        await Call(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { ["solutionWideAnalysis"] = true } });

        JsonElement answer = await Call(client, McpTools.CodeProblems);
        Assert.True(answer.GetRawText().Length < 64 * 1024, $"Problems' lists of thousands of warnings answered {answer.GetRawText().Length:N0} characters");
        JsonElement[] solution = [.. answer.GetProperty("solution").EnumerateArray()];
        int listed = solution.Length + answer.GetProperty("build").GetArrayLength() + answer.GetProperty("toolset").GetArrayLength();
        Assert.True(listed == AgentAnswers.MostFindings && solution[0].GetProperty("code").GetString() == "CS0029",
            $"The lists held {listed} findings, the solution's first {solution[0].GetRawText()}, where {AgentAnswers.MostFindings} were to be listed, the error first");
        string more = answer.GetProperty("more").GetString()!;
        int warnings = Files * Each;
        System.Text.RegularExpressions.Match said = System.Text.RegularExpressions.Regex.Match(more, @"^([\d,]+) more findings left out: ([\d,]+) warnings; .*severity.*a folder's path");
        int left = said.Success ? int.Parse(said.Groups[1].Value, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture) : 0;
        Assert.True(said.Success && said.Groups[1].Value == said.Groups[2].Value && left + listed - 1 >= warnings,
            $"What the lists left out, every warning past the {listed - 1} listed of at least {warnings}, was said as: {more}");

        JsonElement errors = await Call(client, McpTools.CodeProblems, new() { ["severity"] = "error" });
        Assert.Equal(["CS0029 Bad.cs:3"], errors.GetProperty("solution").EnumerateArray().Select(p => $"{p.GetProperty("code").GetString()} {p.GetProperty("path").GetString()}:{p.GetProperty("line").GetInt32()}"));
        Assert.False(errors.TryGetProperty("more", out _), "The errors alone were said to leave some out");

        JsonElement folder = await Call(client, McpTools.CodeProblems, new() { ["path"] = "Warnings" });
        Assert.True(folder.GetProperty("solution").EnumerateArray().All(p => p.GetProperty("path").GetString()!.StartsWith("Warnings", StringComparison.Ordinal)),
            $"A folder's lists named a file outside it: {folder.GetProperty("solution").GetRawText()[..Math.Min(400, folder.GetProperty("solution").GetRawText().Length)]}");

        // Each file's own, its answer read on from the line its words name where it holds them past the limit.
        int reached = 0;
        for (int file = 0; file < Files; file++)
        {
            for (int? from = null; ;)
            {
                Dictionary<string, object?> asked = new() { ["path"] = $"Warnings/W{file}.cs", ["severity"] = "warning" };
                if (from is int line)
                {
                    asked["from"] = line;
                }
                CallToolResult own = await Result(client, McpTools.CodeProblems, asked);
                using JsonDocument ownJson = JsonDocument.Parse(((TextContentBlock)own.Content[0]).Text);
                reached += ownJson.RootElement.GetArrayLength();
                if (own.Content is not [_, TextContentBlock { Text: var words }])
                {
                    break;
                }
                System.Text.RegularExpressions.Match next = System.Text.RegularExpressions.Regex.Match(words, @"severity warning with from (\d+) lists those from that line on$");
                Assert.True(next.Success, $"W{file}.cs's warnings past the limit were said as: {words}");
                from = int.Parse(next.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        Assert.Equal(warnings, reached);
    }

    /// <summary>An agent's settings say, setting by setting, what the folder's .editorconfig files set over it for the files
    /// their sections name, as Settings does under its rows: GDScript's layout the line length scripts take, XAML's
    /// nothing, set for scripts alone, and the final line break what Markdown files take.</summary>
    private async Task Settings_say_what_the_folders_editorconfig_files_set_over_each_setting()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-editorconfig-"));
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n\n[*.gd]\nmax_line_length = 120\n\n[*.md]\ninsert_final_newline = false\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        JsonElement[] settings = [.. (await Call(client, McpTools.IdeFind, new() { ["what"] = "settings" })).GetProperty("settings").EnumerateArray()];
        JsonElement Named(string name) => settings.Single(s => s.GetProperty("name").GetString() == name);
        string[] said = Named("gdScriptFormat").TryGetProperty("editorConfig", out JsonElement lines) ? [.. lines.EnumerateArray().Select(l => l.GetString()!)] : [];
        Assert.True(said.SequenceEqual(["./.editorconfig sets max_line_length = 120 for *.gd"]),
            $"gdScriptFormat said the folder's .editorconfig sets over it: {string.Join("; ", said)}");
        Assert.False(Named("xamlFormat").TryGetProperty("editorConfig", out JsonElement xaml),
            $"xamlFormat was said to be set over by a max_line_length set for scripts alone: {xaml}");
        Assert.Equal("./.editorconfig sets insert_final_newline = false for *.md", Named("ensureFinalLineBreak").GetProperty("editorConfig")[0].GetString());
    }

    /// <summary>An agent's Passenger whose state PASSENGER_SETTINGS names opens on the settings.json kept there, as a person's
    /// window would: solution-wide analysis on there is on from its start, listing an error of a file nobody opened, and the
    /// settings stay its own, kept nowhere, so a change it makes leaves the file as it was.</summary>
    private async Task An_agents_passenger_opens_on_the_settings_kept_in_its_named_state_and_keeps_its_changes_its_own()
    {
        await TakeFolderAsync();
        Write("Bad.cs", "class Bad\n{\n    public int Count = \"none\";\n}\n");
        string file = Path.Combine(OwnState, global::Passenger.App.State.StateStore.SettingsFile);
        string kept = new System.Text.Json.Nodes.JsonObject { ["version"] = global::Passenger.App.Settings.AppSettings.Upgrades.Count, ["solutionWideAnalysis"] = true }.ToJsonString();
        File.WriteAllText(file, kept);
        McpClient client = await Start(["--mcp", Folder]);

        JsonElement settings = await Call(client, McpTools.IdeFind, new() { ["what"] = "settings" });
        Assert.False(settings.GetProperty("kept").GetBoolean(), "The agent's Passenger said its settings are kept, where they are its own");
        Assert.True(settings.GetProperty("settings").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "solutionWideAnalysis").GetProperty("value").GetBoolean(),
            "The agent's Passenger did not open on solution-wide analysis on, as its state's settings.json keeps it");
        string[] solution = [.. (await Call(client, McpTools.CodeProblems)).GetProperty("solution").EnumerateArray().Select(p => $"{p.GetProperty("code").GetString()} {p.GetProperty("path").GetString()}:{p.GetProperty("line").GetInt32()}")];
        Assert.True(solution.Contains("CS0029 Bad.cs:3"), $"Solution-wide analysis on from the start listed: {string.Join("; ", solution)}");

        await Call(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { ["editorFontSize"] = 17 } });
        await client.DisposeAsync();
        // Ended, it has written all it would keep.
        Assert.True(LastPassenger().WaitForExit(TimeSpan.FromMinutes(1).Scaled()), "The agent's Passenger did not end with its session");
        Assert.Equal(kept, File.ReadAllText(file));
    }

    /// <summary>An agent's Passenger started again on the state PASSENGER_SETTINGS names takes up the evaluations and
    /// design-time builds its first start kept there of the folder, as a person's window does, evaluating and building
    /// none of its projects again, and answers from them; the settings stay unwritten. Started once more after the
    /// project file changed, it takes neither as kept: the project is evaluated and built at design time again.</summary>
    private async Task An_agents_passenger_started_again_on_its_named_state_takes_up_the_evaluations_and_builds_its_first_start_kept()
    {
        await TakeFolderAsync();
        string log = Path.Combine(OwnState, "logs", "passenger.log");
        await SaidFindingTwiceAsync(log);
        Assert.True(Caches(OwnState).All(File.Exists), $"The agent's first Passenger kept no evaluations or design-time builds of its folder: {string.Join(", ", Caches(OwnState))}");

        string[] said = await SaidFindingTwiceAsync(log);
        Assert.True(TookAsKept(said), $"The agent's second Passenger did not take up what its first kept:\n  {Ahead(said)}");
        Assert.False(File.Exists(Path.Combine(OwnState, global::Passenger.App.State.StateStore.SettingsFile)), "An agent's Passenger keeping its folder's caches wrote settings.json");

        string project = Path.Combine(Folder, "Sum.csproj");
        File.WriteAllText(project, File.ReadAllText(project).With("  <PropertyGroup>\n    <RootNamespace>Summed</RootNamespace>\n  </PropertyGroup>\n"));
        said = await SaidFindingTwiceAsync(log);
        Assert.True(said.Any(l => l.Contains($"evaluated 1 projects of {PathNames.Canonical(Folder)} ahead of its window", StringComparison.Ordinal))
            && said.Any(l => l.Contains($"built 1 projects of {PathNames.Canonical(Folder)} at design time ahead of its window", StringComparison.Ordinal)),
            $"The agent's third Passenger took a project changed since as its start before evaluated and built it, so it answers from what the project was:\n  {Ahead(said)}");
    }

    /// <summary>An agent's Passenger started again on its named state after the solution's mapping moved App to Debug2 under
    /// the same solution configuration evaluates and builds App again ahead of its window, taking only Lib's evaluation and
    /// build as its first start kept them: each stands only for what it was given, as the solution maps the project now
    /// (#2927, #2938).</summary>
    private async Task An_agents_passenger_started_again_after_the_solutions_mapping_moved_a_project_evaluates_and_builds_it_again()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-mapping-moved-"));
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library("<Configurations>Debug;Debug2</Configurations>"));
        TestFolders.Write(folder, "Lib/Greeter.cs", "namespace Lib;\n\npublic static class Greeter\n{\n    public static string Greet() => \"hello\";\n}\n");
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Library("<Configurations>Debug;Debug2</Configurations>")
            .With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "App/Uses.cs", "namespace App;\n\npublic static class Uses\n{\n    public static string Twice() => Lib.Greeter.Greet() + Lib.Greeter.Greet();\n}\n");
        TestFolders.Write(folder, "Shop.slnx", McpNavigationTests.Debug2Solution(("App/App.csproj", false), ("Lib/Lib.csproj", true)));
        await Restore.RunAsync(Path.Combine(folder, "Shop.slnx"));
        string log = Path.Combine(OwnState, "logs", "passenger.log");
        await AnsweredAsync();
        Assert.True(Caches(OwnState, folder).All(File.Exists), "The agent's first Passenger kept no evaluations or design-time builds of the solution");

        TestFolders.Write(folder, "Shop.slnx", McpNavigationTests.Debug2Solution(("App/App.csproj", true), ("Lib/Lib.csproj", true)));
        int before = LogLines(log).Length;
        await AnsweredAsync();
        string[] said = [.. LogLines(log).Skip(before)];
        Assert.True(said.Any(l => l.Contains($"evaluated 1 projects of {folder} ahead of its window", StringComparison.Ordinal) && l.Contains(", the other 1 taken as evaluated before", StringComparison.Ordinal)),
            $"The agent's second Passenger did not evaluate App alone again, taking Lib's evaluation as kept, where the solution maps App to Debug2 now:\n  {Ahead(said)}");
        Assert.True(said.Any(l => l.Contains($"built 1 projects of {folder} at design time ahead of its window", StringComparison.Ordinal)),
            $"The agent's second Passenger took App as built before, as the solution mapped it then, where it maps it to Debug2 now:\n  {Ahead(said)}");

        // An agent's Passenger on the folder, ended once App's code is known as its first start's, with all it keeps written.
        async Task AnsweredAsync()
        {
            await using (McpClient client = await Start(["--mcp", folder]))
            {
                JsonElement errors = await Call(client, McpTools.CodeProblems, new() { ["path"] = "App/Uses.cs" });
                Assert.True(errors.GetArrayLength() == 0, $"App's use of Lib was marked: {errors}");
            }
            Assert.True(LastPassenger().WaitForExit(TimeSpan.FromMinutes(1).Scaled()), "The agent's Passenger did not end with its session");
        }
    }

    /// <summary>An agent's Passenger with no state of its own, its state the person's (here the test's own, where the
    /// environment's folders say the person's is), takes up the evaluations and design-time builds that state keeps of the
    /// folder, evaluating and building none of its projects again, and writes nothing there: the caches, the person's
    /// settings, layout and the folder's workspace are as they were, to the byte and the moment written.</summary>
    private async Task An_agents_passenger_with_no_state_of_its_own_takes_up_what_the_persons_state_keeps_of_the_folder_and_writes_nothing_there()
    {
        await TakeFolderAsync();
        string home = PathNames.Canonical(TestFolders.Create("persons-home-"));
        DeleteAtEnd(home);
        (string persons, Dictionary<string, string?> asPersons) = PersonsStateIn(home);
        DeleteAtEnd(McpHost.SocketFolderFor(persons));
        string log = Path.Combine(persons, "logs", "passenger.log");
        // Kept as a person's window keeps them, by a Passenger whose environment does not say this state is the person's.
        await SaidFindingTwiceAsync(log, new() { [global::Passenger.App.State.StateStore.Variable] = persons });
        Assert.True(Caches(persons).All(File.Exists), $"The Passenger standing in for the person's window kept no evaluations or design-time builds: {string.Join(", ", Caches(persons))}");
        string[] choices = [Path.Combine(persons, global::Passenger.App.State.StateStore.SettingsFile), Path.Combine(persons, "layout.json"), Path.Combine(Path.GetDirectoryName(Caches(persons)[0])!, "workspace.json")];
        File.WriteAllText(choices[0], new System.Text.Json.Nodes.JsonObject { ["version"] = global::Passenger.App.Settings.AppSettings.Upgrades.Count, ["editorFontSize"] = 15 }.ToJsonString());
        File.WriteAllText(choices[1], "{\"version\":1}");
        File.WriteAllText(choices[2], "{\"version\":1}");
        Dictionary<string, string> before = Written([.. Caches(persons), .. choices]);

        string[] said = await SaidFindingTwiceAsync(log, asPersons);

        Assert.True(TookAsKept(said), $"An agent's Passenger with no state of its own did not take up what the person's state keeps of the folder:\n  {Ahead(said)}");
        Dictionary<string, string> after = Written([.. Caches(persons), .. choices]);
        string[] changed = [.. before.Where(file => after[file.Key] != file.Value).Select(file => $"{file.Key} ({file.Value}, now {after[file.Key]})")];
        Assert.True(changed.Length == 0, $"An agent's Passenger with no state of its own wrote in the person's state: {string.Join("; ", changed)}");
        string[] aside = [.. Directory.EnumerateFiles(persons, "*.bad", SearchOption.AllDirectories)];
        Assert.True(aside.Length == 0, $"An agent's Passenger with no state of its own set a file of the person's state aside: {string.Join(", ", aside)}");
    }

    /// <summary>The files a state keeps the test's folder's evaluations and design-time builds in.</summary>
    private string[] Caches(string state, string? folder = null)
    {
        string kept = global::Passenger.App.State.ProjectState.FolderOf(state, PathNames.Canonical(folder ?? Folder));
        return [Path.Combine(kept, "projectModels.json"), Path.Combine(kept, "projectBuilds.json")];
    }

    /// <summary>Each file's size, SHA-256 and the moment it was last written, by its path.</summary>
    private static Dictionary<string, string> Written(string[] files) => files.ToDictionary(file => file, file =>
        $"{new FileInfo(file).Length} bytes, {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))[..12]}, written {File.GetLastWriteTimeUtc(file):O}");

    /// <summary>Whether a log's lines say the opening begun ahead took the folder's projects as evaluated and built before.</summary>
    private bool TookAsKept(string[] said) =>
        said.Any(l => l.Contains($"Took the projects of {PathNames.Canonical(Folder)} as evaluated before", StringComparison.Ordinal))
        && said.Any(l => l.Contains($"Took the projects of {PathNames.Canonical(Folder)} as built at design time before", StringComparison.Ordinal));

    /// <summary>What the log of an agent's Passenger said from its start on the folder to its answer to code_find_symbol for Twice;
    /// the Passenger then ended, with all it would keep written.</summary>
    private async Task<string[]> SaidFindingTwiceAsync(string log, Dictionary<string, string?>? environment = null)
    {
        int before = File.Exists(log) ? LogLines(log).Length : 0;
        string[] said;
        await using (McpClient client = await Start(["--mcp", Folder], environment: environment))
        {
            Assert.Contains("Twice", Text(await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Twice" })), StringComparison.Ordinal);
            said = [.. LogLines(log).Skip(before)];
        }
        Assert.True(LastPassenger().WaitForExit(TimeSpan.FromMinutes(1).Scaled()), "The agent's Passenger did not end with its session");
        return said;
    }

    /// <summary>What a log's lines say of the opening begun ahead of the window.</summary>
    private static string Ahead(string[] said) => string.Join("\n  ", said.Where(l => l.Contains("ahead of its window", StringComparison.Ordinal)));

    /// <summary>The lines of a Passenger's log, read while it may still be writing it.</summary>
    private static string[] LogLines(string log)
    {
        using StreamReader reader = new(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd().Split('\n');
    }

    /// <summary>An agent's Passenger on a new state finds text in each scope, reverts a file through Local History and reads
    /// Problems and the Build window; solution-wide analysis is on from its start, as a new state has it, listing the error of
    /// a file nobody opened, and ide_set turning it off stops it, Problems answering no Solution tab. The project builds
    /// an assembly named otherwise, as workspace shows it ("Sum (Summer)"), and is named by its file's name all the same (#2581).</summary>
    private async Task An_agent_finds_text_in_the_windows_scopes_reverts_a_file_through_local_history_and_reads_problems_and_the_build_window()
    {
        await TakeFolderAsync();
        Write("Sum.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AssemblyName>Summer</AssemblyName>"));
        const string helper = "static class Helper\n{\n    public static int Twice(int value)\n    {\n        int unused = 1;\n        return value * 2;\n    }\n}\n";
        Write("Bad.cs", "class Bad\n{\n    public int Count = \"none\";\n}\n");
        Write("Notes.txt", "one two\ntwo three\n");
        // An earlier version wrote off whether or not the person turned it off, so off is left to the default, and on kept.
        foreach ((bool kept, bool stays) in new[] { (true, true), (false, false) })
        {
            System.Text.Json.Nodes.JsonObject earlier = new() { ["solutionWideAnalysis"] = kept };
            global::Passenger.App.Settings.AppSettings.Upgrades[5](earlier);
            Assert.True(earlier.ContainsKey("solutionWideAnalysis") == stays, $"Version 5's solutionWideAnalysis {kept} was {(stays ? "dropped" : "kept")} as it was read");
        }
        // The default as a person's new state has it, not the test run's.
        await using McpClient client = await Start(["--mcp", Folder], environment: new() { [global::Passenger.App.CSharp.CSharpService.SolutionWideVariable] = null });

        JsonElement found = await Call(client, McpTools.CodeFindText, new() { ["text"] = "Twice" });
        Assert.Equal(["Helper.cs:3", "Program.cs:4"], Places(found));
        Assert.Equal(["Helper.cs:3"], Places(await Call(client, McpTools.CodeFindText, new() { ["text"] = "Twice", ["mask"] = "*.cs, !Program.cs" })));
        Assert.Equal(["Program.cs:4"], Places(await Call(client, McpTools.CodeFindText, new() { ["text"] = @"Twice\(\w\)", ["regex"] = true })));
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Helper.cs", ["line"] = 1, ["column"] = 1 });
        Assert.Equal(["Helper.cs:3"], Places(await Call(client, McpTools.CodeFindText, new() { ["text"] = "Twice", ["scope"] = "openFiles" })));
        foreach ((Dictionary<string, object?> arguments, string said) in new (Dictionary<string, object?>, string)[]
        {
            (new() { ["text"] = "(", ["regex"] = true }, "Invalid pattern '('"),
            // A directory given alone is the directory scope's, never passed over for the whole solution's.
            (new() { ["text"] = "Twice", ["directory"] = "nowhere" }, "Directory is not found"),
            (new() { ["text"] = "Twice", ["scope"] = "openFiles", ["directory"] = "." }, "give scope directory, or leave directory out"),
            (new() { ["text"] = "Twice", ["mask"] = "*.cs; *.json" }, "File masks should be comma-separated"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeFindText, arguments);
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"code_find_text {JsonSerializer.Serialize(arguments)} answered: {Text(refused)}");
        }

        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = "/* a */ " });
        await Call(client, McpTools.CodeSaveAll);
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = "/* b */ " });
        await Call(client, McpTools.CodeSaveAll);
        JsonElement[] rows = [.. (await Call(client, McpTools.HistoryList, new() { ["path"] = "Helper.cs" })).GetProperty("rows").EnumerateArray()];
        Assert.True(rows.Length >= 2 && rows[0].GetProperty("title").GetString() == "Change" && rows[1].GetProperty("title").GetString() == "Change",
            $"Helper.cs's history after two saves: {string.Join("; ", rows.Select(r => r.GetRawText()))}");
        JsonElement before = await Call(client, McpTools.HistoryList, new() { ["path"] = "Helper.cs", ["set"] = rows[0].GetProperty("set").GetInt64() });
        Assert.True(before.GetProperty("exists").GetBoolean());
        Assert.Equal("/* a */ " + helper, before.GetProperty("text").GetString());

        Assert.Equal("Label agent was here put", (await Call(client, McpTools.HistoryLabel, new() { ["name"] = "agent was here" })).GetString());
        JsonElement labelled = (await Call(client, McpTools.HistoryList)).GetProperty("rows")[0];
        Assert.Equal(("agent was here", true), (labelled.GetProperty("title").GetString(), labelled.GetProperty("label").GetBoolean()));
        await Call(client, McpTools.HistoryRevert, new() { ["path"] = "Helper.cs", ["set"] = rows[1].GetProperty("set").GetInt64() });
        Assert.Equal(helper, File.ReadAllText(Path.Combine(Folder, "Helper.cs")));
        Assert.EndsWith("\tstatic class Helper", (await Call(client, McpTools.CodeRead, new() { ["path"] = "Helper.cs", ["to"] = 1 })).GetString(), StringComparison.Ordinal);
        string reverted = (await Call(client, McpTools.HistoryList, new() { ["path"] = "Helper.cs" })).GetProperty("rows")[0].GetProperty("title").GetString()!;
        Assert.StartsWith("Revert to ", reverted, StringComparison.Ordinal);
        CallToolResult unknown = await Result(client, McpTools.HistoryRevert, new() { ["path"] = "Helper.cs", ["set"] = 999_999 });
        Assert.True(unknown.IsError == true && Text(unknown).Contains("No change set 999999", StringComparison.Ordinal), $"A revert to no change set answered: {Text(unknown)}");

        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.False(built.GetProperty("succeeded").GetBoolean());
        JsonElement problems = await Call(client, McpTools.CodeProblems);
        string[] build = [.. problems.GetProperty("build").EnumerateArray().Select(p => $"{p.GetProperty("code").GetString()} {p.GetProperty("path").GetString()}:{p.GetProperty("line").GetInt32()}")];
        Assert.True(build.Contains("CS0029 Bad.cs:3") && build.Contains("CS0219 Helper.cs:5"), $"Problems' Build tab, for an agent: {string.Join("; ", build)}");
        // Named as a person names it, by its file's name (with or without .csproj) or as workspace shows it.
        Assert.Equal("Sum (Summer)", (await Call(client, McpTools.IdeWorkspace)).GetProperty("projects")[0].GetProperty("name").GetString());
        foreach (string named in (string[])["Sum", "Sum.csproj", "Sum (Summer)"])
        {
            CallToolResult its = await Result(client, McpTools.CodeProblems, new() { ["project"] = named });
            Assert.True(its.IsError != true && Text(its).Contains("CS0029", StringComparison.Ordinal), $"diagnostics of the project {named} answered: {Text(its)}");
        }
        Assert.Equal(["Helper.cs:3", "Program.cs:4"], Places(await Call(client, McpTools.CodeFindText, new() { ["text"] = "Twice", ["project"] = "Sum" })));
        Assert.Equal(JsonValueKind.Array, problems.GetProperty("toolset").ValueKind);
        string[] analysed = [.. problems.GetProperty("solution").EnumerateArray().Select(p => $"{p.GetProperty("code").GetString()} {p.GetProperty("path").GetString()}:{p.GetProperty("line").GetInt32()}")];
        Assert.True(analysed.Contains("CS0029 Bad.cs:3"), $"Solution-wide analysis, on from a new state's start, listed: {string.Join("; ", analysed)}");
        JsonElement turnedOff = Assert.Single((await Call(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { ["solutionWideAnalysis"] = false } })).EnumerateArray());
        Assert.Equal((true, false), (turnedOff.GetProperty("before").GetBoolean(), turnedOff.GetProperty("after").GetBoolean()));
        Assert.False((await Call(client, McpTools.CodeProblems)).TryGetProperty("solution", out _), "Problems' solution tab was answered with solution-wide analysis turned off");
        string output = (await Call(client, McpTools.RunOutput, new() { ["of"] = "build" })).GetString()!;
        Assert.True(output.Contains("CS0029", StringComparison.Ordinal), $"The Build window's console, for an agent, lacks the build's error:\n{output}");
        // A run refused for a failed build names its errors, so the agent fixes them without a second call to find them.
        CallToolResult notRun = await Result(client, McpTools.RunStart);
        Assert.True(notRun.IsError == true && Text(notRun).Contains("Bad.cs:3:", StringComparison.Ordinal) && Text(notRun).Contains("CS0029", StringComparison.Ordinal),
            $"A run refused for a failed build answered: {Text(notRun)}");
        // The action waits for its build, and says what came of it.
        CallToolResult rebuilt = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.RebuildSolution });
        Assert.True(rebuilt.IsError == true && Text(rebuilt).Contains("Rebuild failed", StringComparison.Ordinal) && Text(rebuilt).Contains("Problems lists them", StringComparison.Ordinal),
            $"Rebuild Solution with an error to find answered: {Text(rebuilt)}");

        JsonElement turnedOn = Assert.Single((await Call(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { ["solutionWideAnalysis"] = true } })).EnumerateArray());
        Assert.Equal((false, true), (turnedOn.GetProperty("before").GetBoolean(), turnedOn.GetProperty("after").GetBoolean()));
        string[] solution = [.. (await Call(client, McpTools.CodeProblems)).GetProperty("solution").EnumerateArray().Select(p => $"{p.GetProperty("code").GetString()} {p.GetProperty("path").GetString()}:{p.GetProperty("line").GetInt32()}")];
        Assert.True(solution.Contains("CS0029 Bad.cs:3"), $"Solution-wide analysis's problems, for an agent: {string.Join("; ", solution)}");
        // A windowless Passenger's settings are its own, kept nowhere.
        Assert.False((await Call(client, McpTools.IdeFind, new() { ["what"] = "settings" })).GetProperty("kept").GetBoolean());

        Assert.Equal("Replaced 2 matches in 1 file: Notes.txt",
            (await Call(client, McpTools.CodeEdit, new() { ["everywhere"] = true, ["oldText"] = "two", ["newText"] = "2", ["mask"] = "*.txt" })).GetString());
        Assert.Equal("one 2\n2 three\n", File.ReadAllText(Path.Combine(Folder, "Notes.txt")));
        Assert.Equal("Replaced 1 match in 1 file: Helper.cs",
            (await Call(client, McpTools.CodeEdit, new() { ["everywhere"] = true, ["oldText"] = "unused", ["newText"] = "spare", ["scope"] = "currentFile" })).GetString());
        Assert.Equal(helper.Replace("unused", "spare", StringComparison.Ordinal), File.ReadAllText(Path.Combine(Folder, "Helper.cs")));

        string edited = Text(await Call(client, McpTools.CodeEdit, new() { ["path"] = "Helper.cs", ["oldText"] = "return value * 2;", ["newText"] = "int twice = value * 2;\n        return twice;" }));
        Assert.Equal("Changed Helper.cs at line 6, saved:\n     6\t        int twice = value * 2;\n     7\t        return twice;", edited);
        string spare = helper.Replace("unused", "spare", StringComparison.Ordinal);
        Assert.Equal(spare.Replace("return value * 2;", "int twice = value * 2;\n        return twice;", StringComparison.Ordinal), File.ReadAllText(Path.Combine(Folder, "Helper.cs")));
        foreach ((Dictionary<string, object?> arguments, string said) in new (Dictionary<string, object?>, string)[]
        {
            (new() { ["path"] = "Helper.cs", ["oldText"] = "value * 3", ["newText"] = "x" }, "Helper.cs has no \"value * 3\" as written"),
            (new() { ["path"] = "Helper.cs", ["oldText"] = "int ", ["newText"] = "long " }, "Helper.cs has \"int \" 4 times (lines 3, 5, 6), so nothing changed: give more of the text around the one to change, or all true"),
        })
        {
            CallToolResult refused = await Result(client, McpTools.CodeEdit, arguments);
            Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"edit {JsonSerializer.Serialize(arguments)} answered: {Text(refused)}");
        }
        Assert.Equal("Changed Helper.cs in 2 places, saved:\n     6\t        int doubled = value * 2;\n     7\t        return doubled;",
            Text(await Call(client, McpTools.CodeEdit, new() { ["path"] = "Helper.cs", ["oldText"] = "twice", ["newText"] = "doubled", ["all"] = true })));
        Assert.Equal(spare.Replace("return value * 2;", "int doubled = value * 2;\n        return doubled;", StringComparison.Ordinal), File.ReadAllText(Path.Combine(Folder, "Helper.cs")));

        // Lines joined by \n are found whatever ends each in the file (#4246), whose breaks stay as they were.
        string mixed = Path.Combine(Folder, "Mixed.txt");
        File.WriteAllText(mixed, "first\r\nsecond\nthird\r\nfourth\r\n");
        Assert.Equal("Changed Mixed.txt at line 2, saved:\n     2\t2nd\n     3\t3rd\n     4\tfourth",
            Text(await Call(client, McpTools.CodeEdit, new() { ["path"] = "Mixed.txt", ["oldText"] = "second\nthird\nfourth", ["newText"] = "2nd\n3rd\nfourth" })));
        Assert.Equal("first\r\n2nd\n3rd\r\nfourth\r\n", File.ReadAllText(mixed));

        // As an agent's own file tools write: the open file must answer with the disk's text at once.
        File.WriteAllText(Path.Combine(Folder, "Helper.cs"), "static class Helper\n{\n    public static int Twice(int value) => value * 3;\n}\n");
        Assert.EndsWith("\t    public static int Twice(int value) => value * 3;",
            (await Call(client, McpTools.CodeRead, new() { ["path"] = "Helper.cs", ["from"] = 3, ["to"] = 3 })).GetString(), StringComparison.Ordinal);
    }

    /// <summary>code_find_text and code_edit in a directory inside a folder the folder's search passes over
    /// (node_modules, bin) search its files all the same, which the solution's search still leaves out.</summary>
    private async Task An_agents_directory_scope_inside_node_modules_or_bin_finds_and_replaces_what_its_files_hold()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-passed-over-"));
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "node_modules/pkg/index.js", "// needle in package\n");
        TestFolders.Write(folder, "bin/Debug/out.txt", "needle in bin\n");
        TestFolders.Write(folder, "src/a.js", "// needle in src\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        Assert.Equal([Path.Combine("src", "a.js") + ":1"], Places(await Call(client, McpTools.CodeFindText, new() { ["text"] = "needle" })));
        foreach ((string directory, string file) in new[] { ("node_modules/pkg", Path.Combine("node_modules", "pkg", "index.js")), ("bin/Debug", Path.Combine("bin", "Debug", "out.txt")) })
        {
            string[] found = Places(await Call(client, McpTools.CodeFindText, new() { ["text"] = "needle", ["scope"] = "directory", ["directory"] = directory }));
            Assert.True(found.SequenceEqual([file + ":1"]), $"code_find_text in the directory {directory} found [{string.Join(", ", found)}], where its {Path.GetFileName(file)} holds needle");
        }
        Assert.Equal($"Replaced 1 match in 1 file: {Path.Combine("bin", "Debug", "out.txt")}", (await Call(client, McpTools.CodeEdit,
            new() { ["everywhere"] = true, ["oldText"] = "needle", ["newText"] = "pin", ["scope"] = "directory", ["directory"] = "bin/Debug" })).GetString());
        Assert.Equal("pin in bin\n", File.ReadAllText(Path.Combine(folder, "bin", "Debug", "out.txt")));
        Assert.Equal("// needle in package\n", File.ReadAllText(Path.Combine(folder, "node_modules", "pkg", "index.js")));
        Assert.Equal("// needle in src\n", File.ReadAllText(Path.Combine(folder, "src", "a.js")));
    }

    /// <summary>ide_action waits for the work its action begins and answers what it came to: Fetch from a remote that is not
    /// there fails with git's words; Abort Rebase in an agent's own IDE, which has nobody to ask, aborts the rebase the
    /// agent's shell began a moment before; Continue Rebase right after the shell's interactive rebase stopped to edit goes
    /// on with it, Git's state read fresh; Edit Configurations…, a dialog nobody is there to answer, is closed and said. Each answered "Ran"
    /// before, the fetch's failure unsaid, the questions left open, and Continue Rebase refused as no rebase was known.</summary>
    private async Task An_agents_ide_action_waits_for_its_work_and_answers_what_it_came_to_asking_nobody()
    {
        string repository = TestFolders.Create("mcp-action-outcome-");
        DeleteAtEnd(repository);
        string notes = Path.Combine(repository, "Notes.txt");
        File.WriteAllText(notes, "one\ntwo\nthree\n");
        await TestGit.InitAsync(repository);
        await TestGit.RunAsync(repository, "remote", "add", "origin", Path.Combine(repository, "gone", "remote.git"));
        await TestGit.RunAsync(repository, "switch", "-q", "-c", "feature");
        File.WriteAllText(notes, "one\nTWO\nthree\n");
        await TestGit.RunAsync(repository, "commit", "-q", "-am", "Two in capitals");
        await TestGit.RunAsync(repository, "switch", "-q", "main");
        File.WriteAllText(notes, "one\nII\nthree\n");
        await TestGit.RunAsync(repository, "commit", "-q", "-am", "Two in Roman");
        await TestGit.RunAsync(repository, "switch", "-q", "feature");
        await using McpClient client = await Start(["--mcp", repository], languageServer: false);
        await Call(client, McpTools.GitStatus);

        CallToolResult fetched = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.Fetch });
        Assert.True(fetched.IsError == true && Text(fetched).Contains("Fetch failed: fatal: ", StringComparison.Ordinal),
            $"Fetch from a remote that is not there answered: {Text(fetched)}");

        string feature = (await TestGit.RunAsync(repository, "rev-parse", "HEAD")).Trim();
        ChildResult rebasing = await ChildProcesses.RunAsync(ChildProcesses.Command("git", ["rebase", "main"], repository), limit: TimeSpan.FromMinutes(1), cancel: Cancel);
        Assert.False(rebasing.Succeeded, $"The rebase was to stop for its conflict: {rebasing.Output}");
        Assert.Equal("Abort rebase succeeded", (await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.AbortRebase })).GetString());
        Assert.False(Directory.Exists(Path.Combine(repository, ".git", "rebase-merge")), "Abort Rebase answered while the rebase was still in progress");
        Assert.Equal(("feature", feature), ((await TestGit.RunAsync(repository, "rev-parse", "--abbrev-ref", "HEAD")).Trim(), (await TestGit.RunAsync(repository, "rev-parse", "HEAD")).Trim()));
        Assert.DoesNotContain(AppTreeWindows.Of(await WindowsAsync(client, "ide")), w => w.Title?.Contains("Abort Rebase", StringComparison.Ordinal) == true);

        ProcessStartInfo editing = ChildProcesses.Command("git", ["rebase", "-i", "HEAD~1"], repository);
        // The list's one step, the commit's pick, made an edit, as a person's editor would.
        editing.Environment[GitVariables.SequenceEditor] = "sed -i.bak -e 1s/^pick/edit/";
        ChildResult stopping = await ChildProcesses.RunAsync(editing, limit: TimeSpan.FromMinutes(1), cancel: Cancel);
        Assert.True(File.Exists(Path.Combine(repository, ".git", "rebase-merge", "amend")), $"The rebase was to stop to edit: {stopping.Error}{stopping.Output}");
        Assert.Equal("Rebase successful", (await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.ContinueRebase })).GetString());
        Assert.False(Directory.Exists(Path.Combine(repository, ".git", "rebase-merge")), "Continue Rebase answered while the rebase was still in progress");

        // Skip Commit as Abort: refused where a solved conflict would go and nobody can agree, else answered once the rebase has ended.
        await ChildProcesses.RunAsync(ChildProcesses.Command("git", ["rebase", "main"], repository), limit: TimeSpan.FromMinutes(1), cancel: Cancel);
        File.WriteAllText(notes, "one\n2\nthree\n");
        await TestGit.RunAsync(repository, "add", "Notes.txt");
        foreach (string action in (string[])[AppActions.SkipRebase, AppActions.AbortRebase])
        {
            CallToolResult refused = await Result(client, McpTools.IdeAction, new() { ["action"] = action });
            Assert.True(refused.IsError == true && File.ReadAllText(notes) == "one\n2\nthree\n" && Directory.Exists(Path.Combine(repository, ".git", "rebase-merge")),
                $"{action} over a solved conflict, with nobody to agree, answered: {Text(refused)}");
        }
        await TestGit.RunAsync(repository, "rebase", "--abort");
        await ChildProcesses.RunAsync(ChildProcesses.Command("git", ["rebase", "main"], repository), limit: TimeSpan.FromMinutes(1), cancel: Cancel);
        Assert.Equal("Rebase successful", (await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.SkipRebase })).GetString());
        Assert.Equal((await TestGit.RunAsync(repository, "rev-parse", "main")).Trim(), (await TestGit.RunAsync(repository, "rev-parse", "HEAD")).Trim());

        CallToolResult configurations = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.EditConfigurations });
        Assert.True(configurations.IsError == true && Text(configurations).Contains("which nobody is at this IDE to answer: it was closed unanswered", StringComparison.Ordinal),
            $"Edit Configurations… in an agent's own IDE answered: {Text(configurations)}");
        Assert.True(await Waiting.UntilAsync(async () => AppTreeWindows.Of(await WindowsAsync(client, "ide")).Count == 1, TimeSpan.FromSeconds(10), Cancel),
            $"Edit Configurations' dialog was left open: {await WindowsAsync(client, "ide")}");
    }

    /// <summary>An agent's picture of Passenger's own window at 2 pixels a unit shows the code and the active tab's name as
    /// at 1, where at any scale but 1 the editor's text and the tab's title and icons were left out: drawn after a clip of
    /// their own, they were scaled twice over, off the picture. Nothing in the window, which nobody sees, moves by itself:
    /// its working ring stands still and its caret stays drawn, whatever the run's stand-in for the system's motion asks.</summary>
    private async Task An_agents_picture_of_passengers_window_at_any_scale_shows_the_code_and_the_active_tabs_name()
    {
        string folder = TestFolders.Create("mcp-picture-");
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, "Shown.cs"),
            string.Concat(Enumerable.Range(0, 40).Select(i => $"public static class Shown{i} {{ public static int Value => {i} * 1024 + {i}; }}\n")));
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Shown.cs" });
        JsonElement ring = (await Call(client, McpTools.UiElement, new() { ["app"] = "ide", ["control"] = "#StatusWorking", ["properties"] = nameof(WorkingRing.Turns) })).GetProperty("properties");
        Assert.True(string.Equals(Set(ring, nameof(WorkingRing.Turns)), "false", StringComparison.OrdinalIgnoreCase),
            $"The working ring of an agent's Passenger, which nobody sees, turns by itself, each turn a frame drawn for nobody: {ring}");
        JsonElement editor = (await Call(client, McpTools.UiElement, new() { ["app"] = "ide", ["control"] = "CodeEditor", ["properties"] = nameof(Passenger.Editor.CodeEditor.CaretBlink) })).GetProperty("properties");
        Assert.True(Set(editor, nameof(Passenger.Editor.CodeEditor.CaretBlink)) == CaretBlink.Steady.ToString(),
            $"The caret of an agent's Passenger, which nobody sees, blinks, each blink a frame drawn for nobody: {editor}");
        foreach (string control in (string[])["CodeEditor", "Border.tab.active"])
        {
            int once = Edges(await PictureAsync(client, control, 1));
            int twice = Edges(await PictureAsync(client, control, 2));
            Assert.True(once > 50 && twice >= once, $"{control} drawn at scale 2 has {twice} edges of glyphs, at scale 1 {once}: what it shows was left out");
        }
    }

    /// <summary>The value ui_element lists a property as set to, or null where it lists none of that name.</summary>
    private static string? Set(JsonElement properties, string name) =>
        properties.EnumerateArray().FirstOrDefault(p => p.GetProperty("name").GetString() == name) is { ValueKind: JsonValueKind.Object } set ? set.GetProperty("value").GetString() : null;

    private async Task<byte[]> PictureAsync(McpClient client, string control, double scale)
    {
        CallToolResult picture = await Result(client, McpTools.UiShow, new() { ["app"] = "ide", ["element"] = control, ["scale"] = scale });
        return Assert.IsType<ImageContentBlock>(picture.Content[0]).DecodedData.ToArray();
    }

    /// <summary>The pixels of a picture whose colour differs sharply from the next to their right: the edges glyphs draw,
    /// which flat fills have only at their ends.</summary>
    private static int Edges(byte[] png)
    {
        using SKBitmap bitmap = SKBitmap.Decode(png);
        SKColor[] pixels = bitmap.Pixels;
        int edges = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = y * bitmap.Width, end = x + bitmap.Width - 1; x < end; x++)
            {
                (SKColor a, SKColor b) = (pixels[x], pixels[x + 1]);
                if (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue) > 96)
                {
                    edges++;
                }
            }
        }
        return edges;
    }

    /// <summary>Razor for an agent: a component's errors, what a name in its markup is, and a method's usages across its
    /// markup and its code block.</summary>
    private async Task An_agent_reads_a_razor_components_errors_names_and_usages_through_roslyns_razor()
    {
        string blazor = PathNames.Canonical(TestFolders.Create("mcp-razor-"));
        DeleteAtEnd(blazor);
        await TestFolders.PrepareAsync(async () =>
        {
            await BlazorApp.CreateAsync(blazor);
            File.WriteAllText(Path.Combine(blazor, "Components", "Sum.razor"),
                "<p>@Total</p>\n\n@code {\n    private int Total => Twice(21);\n\n    private static int Twice(int value) => value * 2;\n}\n");
            File.WriteAllText(Path.Combine(blazor, "Components", "Broken.razor"), "<p>@Missing</p>\n");
            await Restore.RunAsync(blazor);
        }, blazor);
        await using McpClient client = await Start(["--mcp", blazor]);

        JsonElement error = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Components/Broken.razor" })).EnumerateArray(),
            d => d.GetProperty("severity").GetString() == "error");
        Assert.Equal(("CS0103", 1), (error.GetProperty("code").GetString(), error.GetProperty("line").GetInt32()));
        string total = (await Call(client, McpTools.CodeSymbol, new() { ["path"] = "Components/Sum.razor", ["line"] = 1, ["column"] = 6 })).GetString()!;
        Assert.True(total.Contains("Total", StringComparison.Ordinal) && total.Contains("int", StringComparison.Ordinal), $"code_symbol on a Razor component's name said: {total}");
        string[] used = [.. Used(await Call(client, McpTools.CodeUsages, new() { ["path"] = "Components/Sum.razor", ["line"] = 6, ["column"] = 25 }))
            .Select(p => $"{p.Path}:{p.Line}").Order(StringComparer.Ordinal)];
        Assert.Equal([Path.Combine("Components", "Sum.razor") + ":4", Path.Combine("Components", "Sum.razor") + ":6"], used);
    }

    /// <summary>A Find in Files answer's matches as path:line.</summary>
    private static string[] Places(JsonElement found) =>
        [.. found.GetProperty("matches").EnumerateArray().Select(m => $"{m.GetProperty("path").GetString()}:{m.GetProperty("line").GetInt32()}").Order(StringComparer.Ordinal)];
}

/// <summary>The attached-window settings test of <see cref="McpIdeTests"/>, kept in the window collection while
/// <see cref="McpIdeTests"/> runs in <see cref="Beside"/>.</summary>
[AboutMacOS("exercises attached --mcp-attach window settings reads and updates on macOS")]
public sealed class McpIdeWindowTests : McpRig, IClassFixture<RestoredFolders>
{
    public McpIdeWindowTests(RestoredFolders folders)
        : base(folders)
    {
    }

    /// <summary>An agent on the person's window reads their settings and changes them as Settings does, once allowed.</summary>
    [AvaloniaFact]
    public void An_agent_reads_and_changes_the_persons_settings_as_settings_does_once_they_allow_it()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
        window.Show();
        window.KeepSettings();
        TestFolders.Write(Folder, ".passenger/settings.json", "{ \"version\": 1, \"reformatOnSave\": true }\n");
        window.OpenFolder(Folder);
        window.OpenFile(Path.Combine(Folder, "Program.cs"));
        Ui.Settle();
        WaitFor(() => window.Settings.ReformatOnSave, "the repository's settings");
        window.ApplySettings(window.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            JsonElement read = Await(Waiting.Apart(() => Call(client, McpTools.IdeFind, new() { ["what"] = "settings" })), "the agent reading the settings");
            Assert.True(read.GetProperty("kept").GetBoolean(), "The person's window's settings were read as kept nowhere");
            JsonElement repositorys = Setting(read, "reformatOnSave");
            Assert.True(repositorys.GetProperty("value").GetBoolean() && repositorys.TryGetProperty("repository", out JsonElement says) && says.GetString()!.Contains(".passenger/settings.json", StringComparison.Ordinal),
                $"An agent isn't told that the repository sets reformatOnSave: {repositorys}");
            JsonElement font = Setting(read, "editorFontSize");
            Assert.Equal((13.0, 6.0, 48.0), (font.GetProperty("value").GetDouble(), font.GetProperty("min").GetDouble(), font.GetProperty("max").GetDouble()));
            Assert.Equal(["Always", "ForWarningsOrErrors", "ForErrors", "Never"],
                Setting(read, "showBuildResults").GetProperty("choices").EnumerateArray().Select(c => c.GetString()!));

            Task<JsonElement> changing = Waiting.Apart(() => Call(client, McpTools.IdeSet, new()
            {
                ["changes"] = new Dictionary<string, object> { ["editorFontSize"] = 99, ["showBuildResults"] = "always" },
            }));
            Press(Question(window, "the question for the agent's settings change"), McpWords.AllowUntilClose.English);
            JsonElement[] changed = [.. Await(changing, "the agent's settings change").EnumerateArray()];
            JsonElement size = Assert.Single(changed, c => c.GetProperty("name").GetString() == "editorFontSize");
            Assert.Equal((13.0, 48.0), (size.GetProperty("before").GetDouble(), size.GetProperty("after").GetDouble()));
            Assert.Equal("brought into its range, 6 to 48", size.GetProperty("note").GetString());
            Assert.Equal("Always", Assert.Single(changed, c => c.GetProperty("name").GetString() == "showBuildResults").GetProperty("after").GetString());
            Assert.Equal(48, window.Settings.EditorFontSize);
            Assert.Equal(48, window.EditorArea.CodeEditor.FontSize);
            Assert.Equal(global::Passenger.App.Settings.BuildResultsMode.Always, window.Settings.ShowBuildResults);
            WaitFor(() => Ui.Shared(Path.Combine(OwnState, "settings.json")).Contains("\"editorFontSize\": 48", StringComparison.Ordinal), "settings.json to keep the agent's change");

            foreach ((Dictionary<string, object> changes, string said) in new (Dictionary<string, object>, string)[]
            {
                (new() { ["editorFontSise"] = 12, ["editorFontSize"] = 12 }, "Settings has no setting editorFontSise"),
                (new() { ["showBuildResults"] = "Sometimes" }, "showBuildResults is one of Always, ForWarningsOrErrors, ForErrors, Never, not \"Sometimes\""),
                (new() { ["editorFontSize"] = "large" }, "editorFontSize takes a number, not \"large\""),
                (new() { ["displayScale"] = 0.5 }, $"Display scale 50% ({PlacePath.Of("Settings", "Appearance").English}) goes no lower than 75%: below it the smallest words lose their letters' shapes"),
                (new() { ["reformatOnSave"] = false, ["editorFontSize"] = 12 }, Refusals.SetByRepository("reformatOnSave").English),
                (new() { ["mcpServer"] = false }, "Enable MCP server is the person's to change"),
                (new() { ["agentFolders"] = new[] { Folder } }, "The folders agents join unasked are the person's to change"),
                (new() { ["godotExecutable"] = "godot --verbose" }, "godotExecutable names a program Passenger runs, or code it loads: the person sets it in Settings"),
            })
            {
                CallToolResult refused = Await(Waiting.Apart(() => Result(client, McpTools.IdeSet, new() { ["changes"] = changes })), "the refused settings change");
                Assert.True(refused.IsError == true && Text(refused).Contains(said, StringComparison.Ordinal), $"ide_set {JsonSerializer.Serialize(changes)} answered: {Text(refused)}");
            }
            Assert.Equal(48, window.Settings.EditorFontSize);
            Assert.True(window.Settings.McpServer, "An agent turned the person's MCP server off");
        }
        finally
        {
            Gone(client);
            window.Close();
        }

        static JsonElement Setting(JsonElement read, string name) =>
            read.GetProperty("settings").EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);
    }
}
