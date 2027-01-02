using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's answers that grow with the code or the folder held within what its client takes from one result
/// (<see cref="AgentAnswers.MostCharacters"/>), each saying how many it left out and how to ask for them, and that way
/// reaching the rest: a symbol used thousands of times, its callers, a text found thousands of times, a name thousands of
/// methods match, code clones in more groups than the extension lists at once, a file of thousands of members and warnings,
/// a build of them, a file's text before a change, a long history read on past each answer, a commit of a thousand files, a
/// thousand tests, the IDE's actions, and a solution of hundreds of programs, their run configurations and thousands of
/// routes.</summary>
[Collection(Beside.Name)]
public sealed class McpLongAnswersTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpLongAnswersTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    private const int CallFiles = 60;

    private const int CallsEach = 50;

    private const int BigMembers = 2500;

    private const int TwinCopies = 2;

    /// <summary>The methods each copy of the twins writes, a statement each and no two alike: a group of clones each, more
    /// groups than the language server's extension lists at once.</summary>
    private const int TwinMethods = 1100;

    /// <summary>The compound assignment a twin method's statement begins with, by its number's last digit.</summary>
    private static readonly string[] Assignments = ["+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>="];

    /// <summary>The binary operators a twin method's statement goes on with, by its number's other digits.</summary>
    private static readonly string[] Operators = ["+", "-", "*", "/", "%", "&", "|", "^", "<<", ">>"];

    /// <summary>Answers held to their limit run concurrently, each check in an instance of its own: code symbols,
    /// usages, callers, finds and clones, a large file's diagnostics, outline, text, build and local history, a long
    /// history, large commit, many tests and IDE actions, a line longer than an answer cut and rejoined, and wide
    /// solutions of hundreds of projects, routes and run configurations.</summary>
    [Fact]
    public async Task An_agents_answers_hold_to_their_limit_however_large_the_code_saying_what_they_left_out_and_how_to_read_on()
    {
        restored.Expect(2);
        await Flow.ApartAllAsync(3, () => new McpLongAnswersTests(restored),
            ("usages callers finds symbols and clones hold to the limit saying how many they left out and how to read them", t => t.Usages_callers_finds_symbols_and_clones_hold_to_the_limit()),
            ("a large files diagnostics outline text build and local history hold to the limit saying how to read on", t => t.A_large_files_diagnostics_outline_text_build_and_local_history_hold_to_the_limit()),
            ("a workspace of hundreds of projects and thousands of routes holds to the limit and within lists those of a folder or file whole", t => t.A_workspace_of_hundreds_of_projects_and_thousands_of_routes_holds_to_the_limit_and_within_lists_those_of_a_folder_or_file_whole()),
            ("a long history a large commit many tests and the IDEs actions hold to the limit", t => t.A_long_history_a_large_commit_many_tests_and_the_IDEs_actions_hold_to_the_limit()),
            ("a solution of hundreds of programs holds its run configurations and open files to the limit and within lists those of a folder or file whole", t => t.A_solution_of_hundreds_of_programs_holds_its_run_configurations_and_open_files_to_the_limit_and_within_lists_those_of_a_folder_or_file_whole()),
            ("a line longer than an answer is cut saying how to read on and its pieces join whole", t => t.A_line_longer_than_an_answer_is_cut_saying_how_to_read_on_and_its_pieces_join_whole()));
    }

    private async Task Usages_callers_finds_symbols_and_clones_hold_to_the_limit()
    {
        await TakeFolderAsync();
        Write("Much.cs", "static class Much\n{\n    public static int Used(int value) => value;\n}\n");
        for (int file = 0; file < CallFiles; file++)
        {
            Write($"Calls/C{file}.cs", $"static class C{file}\n{{\n{string.Concat(Enumerable.Range(0, CallsEach).Select(m => $"    public static int M{m}() => Much.Used({m});\n"))}}}\n");
        }
        string[] methods = [.. Enumerable.Range(0, TwinMethods).Select(m => $"M{m:0000}")];
        for (int copy = 0; copy < TwinCopies; copy++)
        {
            Write($"Twins/Copy{copy:00}.cs", $"static class Copy{copy:00}\n{{\n{string.Concat(Enumerable.Range(0, TwinMethods).Select(m => $"    static void {methods[m]}(int x, int y)\n    {{\n"
                + $"        x {Assignments[m % 10]} y {Operators[m / 10 % 10]} y {Operators[m / 100 % 10]} y {Operators[m / 1000 % 10]} y;\n    }}\n"))}}}\n");
        }
        await using McpClient client = await Start(["--mcp", Folder]);
        const int Uses = CallFiles * CallsEach;

        // A symbol used thousands of times: every file counted, the first files' places listed, and within a file all of its own.
        JsonElement usages = Json(await Held(client, McpTools.CodeUsages, new() { ["symbol"] = "Much.Used" }));
        JsonElement[] files = [.. usages.GetProperty("files").EnumerateArray()];
        int listed = files.Sum(f => f.TryGetProperty("places", out JsonElement places) ? places.GetArrayLength() : 0);
        int counted = files.Sum(f => f.TryGetProperty("count", out JsonElement count) ? count.GetInt32() : 0);
        Assert.True(usages.GetProperty("count").GetInt32() == Uses && usages.GetProperty("declarations").GetInt32() == 1 && files.Length == CallFiles + 1 && listed > 0 && listed + counted == Uses + 1,
            $"usages of a symbol used {Uses:N0} times and declared once in {CallFiles + 1} files answered {usages.GetProperty("count")} uses, {files.Length} files, {listed} listed and {counted} counted");
        string more = usages.GetProperty("more").GetString()!;
        Assert.True(Numbers(more).SequenceEqual([counted, files.Count(f => f.TryGetProperty("count", out _))]), $"usages said what it counted alone as: {more}");
        await Names(client, McpTools.CodeUsages, more, "within");
        string last = files.Last(f => f.TryGetProperty("count", out _) && f.GetProperty("path").GetString()!.StartsWith("Calls", StringComparison.Ordinal)).GetProperty("path").GetString()!;
        JsonElement within = await Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Much.Used", ["within"] = last });
        Assert.True(Used(within).Count == CallsEach && Used(within).All(u => u.Path == last) && !within.TryGetProperty("more", out _),
            $"usages within {last} answered: {Text(within)[..Math.Min(400, Text(within).Length)]}");
        JsonElement fromLine = await Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Much.Used", ["within"] = last, ["from"] = 10 });
        Assert.True(Used(fromLine).Count == CallsEach - 7 && Used(fromLine).All(u => u.Line >= 10), $"usages within {last} from line 10 answered: {Text(fromLine)[..Math.Min(400, Text(fromLine).Length)]}");
        CallToolResult ofFolder = await Result(client, McpTools.CodeUsages, new() { ["symbol"] = "Much.Used", ["within"] = "Calls", ["from"] = 10 });
        Assert.True(ofFolder.IsError == true, $"usages within a folder from line 10, which no folder has, answered: {Text(ofFolder)[..Math.Min(400, Text(ofFolder).Length)]}");
        await Names(client, McpTools.CodeUsages, Text(ofFolder), "from", "within");

        // Its callers, the same way, and those within a file alone.
        CallToolResult callers = await Held(client, McpTools.CodeUsages, new() { ["direction"] = "callers", ["symbol"] = "Much.Used" });
        await LeftOut(client, McpTools.CodeUsages, callers, Uses, "within");
        Assert.Equal(CallsEach, Json(await Held(client, McpTools.CodeUsages, new() { ["direction"] = "callers", ["symbol"] = "Much.Used", ["within"] = last }, whole: true)).GetArrayLength());

        // A text found thousands of times, a thousand of them asked for.
        JsonElement found = Json(await Held(client, McpTools.CodeFindText, new() { ["text"] = "Much.Used(", ["limit"] = 1000 }));
        string foundMore = found.GetProperty("more").GetString()!;
        Assert.True(found.GetProperty("capped").GetBoolean() && found.GetProperty("matches").GetArrayLength() + Number(foundMore) == found.GetProperty("count").GetInt32(),
            $"code_find_text of {Uses:N0} matches listed {found.GetProperty("matches").GetArrayLength()} of {found.GetProperty("count")}, saying: {foundMore}");
        await Names(client, McpTools.CodeFindText, foundMore, "directory", "mask", "text");

        // Thousands of methods a name matches, more asked for than an answer holds.
        await LeftOut(client, McpTools.CodeFindSymbol, await Held(client, McpTools.CodeFindSymbol, new() { ["query"] = "M", ["kind"] = "method", ["limit"] = 10_000 }), null, "kind", "within", "query");
        Assert.Equal(CallsEach, Json(await Held(client, McpTools.CodeFindSymbol, new() { ["query"] = "M", ["kind"] = "method", ["limit"] = 10_000, ["within"] = last }, whole: true)).GetArrayLength());

        // Code clones in more groups than the extension lists at once, every group read in turns from where the last said to.
        List<string> twins = [];
        int turns = 0;
        for (int group = 1; group > 0; turns++)
        {
            CallToolResult clones = await Held(client, McpTools.CodeDuplicates, new() { ["tokens"] = 8, ["from"] = group });
            int earlier = twins.Count;
            twins.AddRange(Json(clones).EnumerateArray().Select(g => g.GetProperty("clones").EnumerateArray().Select(c => c.GetProperty("member").GetString()!.Split('.')[^1])
                .Distinct().ToArray() is [string one] && g.GetProperty("clones").GetArrayLength() == TwinCopies ? one : g.ToString()));
            string cut = clones.Content.Count == 3 ? ((TextContentBlock)clones.Content[1]).Text : string.Empty;
            group = cut.Length == 0 ? 0 : Given(cut, "from");
            if (group > 0)
            {
                await Names(client, McpTools.CodeDuplicates, cut, "from", "tokens", "within");
            }
            Assert.True(twins.Count > earlier && (cut.Length == 0 || (group == twins.Count + 1 && twins.Count + Number(cut) == methods.Length)),
                $"clones from group {earlier + 1} listed {twins.Count - earlier} of the {methods.Length} groups, saying: {cut}");
        }
        Assert.True(turns > 2 && twins.Order(StringComparer.Ordinal).SequenceEqual(methods),
            $"clones read in {turns} turns listed {twins.Count} groups of the {methods.Length} methods written in each of {TwinCopies} twins: {string.Join("; ", twins.Take(20))}");
    }

    private async Task A_large_files_diagnostics_outline_text_build_and_local_history_hold_to_the_limit()
    {
        await TakeFolderAsync();
        Write("Big.cs", $"static class Big\n{{\n{string.Concat(Enumerable.Range(0, BigMembers).Select(i => $"    static void B{i}()\n    {{\n        int unused{i} = {i};\n    }}\n"))}}}\n");
        await using McpClient client = await Start(["--mcp", Folder]);

        // A file of thousands of members and warnings: its findings, its outline and its text, each read on from where it stopped.
        CallToolResult findings = await Held(client, McpTools.CodeProblems, new() { ["path"] = "Big.cs" });
        await LeftOut(client, McpTools.CodeProblems, findings, null, "severity", "from");
        string findingsMore = ((TextContentBlock)findings.Content[^1]).Text;
        string severity = Regex.Match(findingsMore, @"\bseverity (\w+)").Groups[1].Value;
        JsonElement nextFindings = Json(await Held(client, McpTools.CodeProblems, new() { ["path"] = "Big.cs", ["severity"] = severity, ["from"] = Given(findingsMore, "from") }));
        Assert.Equal(Given(findingsMore, "from"), nextFindings[0].GetProperty("line").GetInt32());
        string outline = Text(await Held(client, McpTools.CodeOutline, new() { ["path"] = "Big.cs" }));
        int outlineFrom = Given(LastLine(outline), "from");
        Assert.True(outlineFrom > 1 && Number(LastLine(outline)) > 0, $"outline of {BigMembers:N0} members ended: {outline[^Math.Min(300, outline.Length)..]}");
        string next = Text(await Held(client, McpTools.CodeOutline, new() { ["path"] = "Big.cs", ["from"] = outlineFrom }));
        Assert.True(Numbers(next.Split('\n')[0]).Contains(outlineFrom), $"outline from {outlineFrom} began: {next.Split('\n')[0]}");
        string text = Text(await Held(client, McpTools.CodeRead, new() { ["path"] = "Big.cs" }));
        int textFrom = Given(LastLine(text), "from");
        Assert.True(textFrom > 1 && textFrom - 1 + Number(LastLine(text)) == File.ReadAllText(Path.Combine(Folder, "Big.cs")).Split('\n').Length,
            $"code_read of {BigMembers * 4:N0} lines ended: {text[^Math.Min(300, text.Length)..]}");
        string read = Text(await Held(client, McpTools.CodeRead, new() { ["path"] = "Big.cs", ["from"] = textFrom }));
        Assert.StartsWith($"{textFrom.ToString(CultureInfo.InvariantCulture),6}\t", read, StringComparison.Ordinal);

        // A build of thousands of warnings, and the Problems window's lists of them.
        JsonElement built = Json(await Held(client, McpTools.ProjectBuild, new()));
        Assert.True(built.GetProperty("warnings").GetInt32() >= BigMembers && built.GetProperty("problems").GetArrayLength() + Number(built.GetProperty("more").GetString()!) == built.GetProperty("warnings").GetInt32(),
            $"A build of {built.GetProperty("warnings")} warnings listed {built.GetProperty("problems").GetArrayLength()}, saying: {built.GetProperty("more")}");
        await Names(client, McpTools.CodeProblems, built.GetProperty("more").GetString()!, "path", "project", "severity");
        Assert.True(Json(await Held(client, McpTools.CodeProblems, new())).TryGetProperty("more", out _), "Problems' lists of thousands of warnings said nothing left out");

        // A file's text before a change, read on from where it stopped.
        await Call(client, McpTools.CodeEdit, new() { ["path"] = "Big.cs", ["oldText"] = "static void B0()", ["newText"] = "static void First()" });
        long set = (await Call(client, McpTools.HistoryList, new() { ["path"] = "Big.cs" })).GetProperty("rows")[0].GetProperty("set").GetInt64();
        JsonElement before = Json(await Held(client, McpTools.HistoryList, new() { ["path"] = "Big.cs", ["set"] = set }));
        string beforeMore = before.GetProperty("more").GetString()!;
        int from = Given(beforeMore, "from");
        Assert.True(from > 1 && Number(beforeMore) > 0 && before.GetProperty("text").GetString()!.Contains("static void B0()", StringComparison.Ordinal),
            $"history_list of Big.cs before set {set} said: {before.GetProperty("more")}");
        JsonElement rest = Json(await Held(client, McpTools.HistoryList, new() { ["path"] = "Big.cs", ["set"] = set, ["from"] = from }));
        Assert.StartsWith(File.ReadAllLines(Path.Combine(Folder, "Big.cs"))[from - 1], rest.GetProperty("text").GetString()!, StringComparison.Ordinal);
    }

    private async Task A_long_history_a_large_commit_many_tests_and_the_IDEs_actions_hold_to_the_limit()
    {
        // A long history, a commit of a thousand files, and a thousand tests, in a folder of their own.
        string tests = await ManyTestsAsync();
        await using McpClient other = await Start(["--mcp", tests], languageServer: false);
        CallToolResult log = await Held(other, McpTools.GitStatus, new() { ["what"] = "log", ["count"] = 500 });
        await LeftOut(other, McpTools.GitStatus, log, 500, "before", "path");
        string[] first = Subjects(log);
        Match readOn = Regex.Match(((TextContentBlock)log.Content[1]).Text, @"\bbefore ([0-9a-f]+)\b");
        Assert.True(readOn.Success && readOn.Groups[1].Value == Json(log)[first.Length - 1].GetProperty("hash").GetString(),
            $"git_status cut short named no before of its last commit to read on from: {((TextContentBlock)log.Content[1]).Text}");
        string[] after = Subjects(await Held(other, McpTools.GitStatus, new() { ["what"] = "log", ["count"] = 500, ["before"] = readOn.Groups[1].Value }));
        Assert.True(after.Length > 0 && Number(after[0]) == Number(first[^1]) - 1,
            $"git_status before the last of {first.Length} commits ({first[^1]}) went on from {(after.Length > 0 ? after[0] : "none")}");
        CallToolResult elsewhere = await Result(other, McpTools.GitStatus, new() { ["what"] = "log", ["path"] = "Many", ["before"] = readOn.Groups[1].Value });
        Assert.True(elsewhere.IsError == true && Text(elsewhere).Contains(readOn.Groups[1].Value, StringComparison.Ordinal),
            $"git_status of a folder before a commit that is none of its history's answered: {Text(elsewhere)[..Math.Min(400, Text(elsewhere).Length)]}");
        JsonElement commit = Assert.Single(Json(await Held(other, McpTools.GitStatus, new() { ["what"] = "log", ["path"] = "Many" }, whole: true)).EnumerateArray());
        Assert.True(commit.GetProperty("changes").GetArrayLength() + Number(commit.GetProperty("more").GetString()!) == ManyFiles,
            $"git_status of a folder whose commit added {ManyFiles} files answered: {Text(commit)[..Math.Min(600, Text(commit).Length)]}");
        await LeftOut(other, McpTools.TestList, await Held(other, McpTools.TestList, new() { ["limit"] = 5000 }), ManyTests, "filter", "state");

        // The IDE's actions, every one, within the limit, or saying how query narrows them.
        CallToolResult actions = await Held(other, McpTools.IdeFind, new());
        if (actions.Content.Count > 1)
        {
            await LeftOut(other, McpTools.IdeFind, actions, null, "query");
        }

        // Each commit's subject, as the history writes them.
        static string[] Subjects(CallToolResult listed) => [.. Json(listed).EnumerateArray().Select(c => c.GetProperty("subject").GetString()!)];
    }

    private const int WidePrograms = 400;

    /// <summary>The launch profiles each of the wide solution's programs has, a run configuration each.</summary>
    private static readonly string[] Profiles = ["Development", "Staging", "Production", "Integration", "Performance"];

    private const int RouteFiles = 20;

    private const int RoutesEach = 100;

    /// <summary>A line longer than an answer holds (a minified script's, a data file's) is cut where the answer runs out, saying how much of
    /// it was left out and the from and column that read on, and read on that way to its end and the line after it, its
    /// pieces joining whole.</summary>
    private async Task A_line_longer_than_an_answer_is_cut_saying_how_to_read_on_and_its_pieces_join_whole()
    {
        string folder = TestFolders.Create("mcp-long-line-");
        DeleteAtEnd(folder);
        string line = string.Concat(Enumerable.Range(0, 14_000).Select(i => $"x{i % 10}=[{i % 7}],\"\";"));
        TestFolders.Write(folder, "long.txt", line + "\nafter\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        StringBuilder read = new();
        int column = 1;
        for (int reads = 1; ; reads++)
        {
            string text = Text(await Held(client, McpTools.CodeRead, new() { ["path"] = "long.txt", ["from"] = 1, ["column"] = column }));
            Assert.StartsWith("     1\t", text, StringComparison.Ordinal);
            string cut = LastLine(text);
            if (!Regex.IsMatch(cut, @"\bcolumn \d"))
            {
                Assert.True(text.EndsWith("\n     2\tafter\n     3\t", StringComparison.Ordinal), $"code_read of long.txt from column {column} ended: {text[^Math.Min(300, text.Length)..]}");
                read.Append(text[7..^"\n     2\tafter\n     3\t".Length]);
                break;
            }
            string piece = text[7..^(cut.Length + 1)];
            int next = Given(cut, "column");
            // How much of the line is left, of how much, and the two lines after it.
            Assert.True(next == column + piece.Length && Given(cut, "from") == 1 && new[] { line.Length - next + 1, line.Length, 2 }.All(Numbers(cut).Contains),
                $"code_read of long.txt from column {column} showed {piece.Length:N0} characters, saying: {cut}");
            read.Append(piece);
            column = next;
            Assert.True(reads < 10, $"code_read read long.txt's line on {reads} times, reaching column {column} of {line.Length:N0}");
        }
        Assert.True(read.ToString() == line, $"The pieces of long.txt's line read on by column made {read.Length:N0} characters other than its {line.Length:N0}");
    }

    private async Task A_workspace_of_hundreds_of_projects_and_thousands_of_routes_holds_to_the_limit_and_within_lists_those_of_a_folder_or_file_whole()
    {
        string wide = await WideSolutionAsync();
        await using McpClient client = await Start(["--mcp", Path.Combine(wide, "Web.slnf")]);
        const int Projects = WidePrograms + 1;
        const int Routes = RouteFiles * RoutesEach;

        // Every project it can named, the first whole, and the first routes, each list given its share of the room.
        JsonElement workspace = Json(await Held(client, McpTools.IdeWorkspace, new() { ["routes"] = true }));
        JsonElement[] projects = [.. workspace.GetProperty("projects").EnumerateArray()];
        int whole = projects.Count(p => p.TryGetProperty("targetFrameworks", out _));
        string more = workspace.GetProperty("more").GetString()!;
        int routes = workspace.GetProperty("routes").GetArrayLength();
        // The projects named alone, those left out and the routes left out, each said where there are any.
        Assert.True(routes > 0 && Numbers(more).SequenceEqual(new[] { projects.Length - whole, Projects - projects.Length, Routes - routes }.Where(count => count > 0)),
            $"workspace of {Projects} projects and {Routes:N0} routes listed {projects.Length} projects ({whole} whole) and {routes} routes, saying: {more}");
        await Names(client, McpTools.IdeWorkspace, more, "within");

        // Within a project's folder that project whole, and within a file of routes all of its routes and no project.
        string lastNamed = projects[^1].GetProperty("path").GetString()!;
        JsonElement program = Json(await Held(client, McpTools.IdeWorkspace, new() { ["within"] = Path.GetDirectoryName(lastNamed) }, whole: true));
        JsonElement only = Assert.Single(program.GetProperty("projects").EnumerateArray());
        Assert.True(only.GetProperty("path").GetString() == lastNamed && only.GetProperty("targetFrameworks").GetArrayLength() == 1 && !program.TryGetProperty("more", out _),
            $"workspace within {Path.GetDirectoryName(lastNamed)} answered: {program}");
        string file = Path.Combine("Web", "Routes", $"R{RouteFiles - 1}.cs");
        JsonElement routesOf = Json(await Held(client, McpTools.IdeWorkspace, new() { ["routes"] = true, ["within"] = file }, whole: true));
        Assert.True(routesOf.GetProperty("projects").GetArrayLength() == 0 && routesOf.GetProperty("routes").GetArrayLength() == RoutesEach
            && routesOf.GetProperty("routes").EnumerateArray().All(r => r.GetProperty("path").GetString() == file),
            $"workspace's routes within {file} answered {routesOf.GetProperty("projects").GetArrayLength()} projects and {routesOf.GetProperty("routes").GetArrayLength()} routes, not its {RoutesEach}");
    }

    private async Task A_solution_of_hundreds_of_programs_holds_its_run_configurations_and_open_files_to_the_limit_and_within_lists_those_of_a_folder_or_file_whole()
    {
        string wide = await WideSolutionAsync();
        await using McpClient client = await Start(["--mcp", Path.Combine(wide, "Wide.slnx")], languageServer: false);
        int configured = WidePrograms * Profiles.Length + 1;
        string tool = Path.Combine("Tools", "Tool7");
        string opened = Path.Combine(tool, "Program.cs");
        string web = Path.Combine("Web", "Program.cs");
        await Held(client, McpTools.IdeOpen, new() { ["path"] = web });
        JsonElement open = Json(await Held(client, McpTools.IdeOpen, new() { ["path"] = opened }));
        Assert.True(open.TryGetProperty("more", out _), $"open's answer of a solution of {WidePrograms + 1} programs said nothing it left out: {open.ToString()[..400]}");

        // Every project it can named and the first run configurations, each list given its share of the room, the open files whole.
        JsonElement workspace = Json(await Held(client, McpTools.IdeWorkspace, new()));
        string more = workspace.GetProperty("more").GetString()!;
        JsonElement[] projects = [.. workspace.GetProperty("projects").EnumerateArray()];
        int whole = projects.Count(p => p.TryGetProperty("targetFrameworks", out _));
        int configurations = workspace.GetProperty("runConfigurations").GetArrayLength();
        string[] files = [.. workspace.GetProperty("openFiles").EnumerateArray().Select(f => f.GetString()!)];
        Assert.True(configurations > 0 && Numbers(more).SequenceEqual(new[] { projects.Length - whole, WidePrograms + 1 - projects.Length, configured - configurations }.Where(count => count > 0))
            && files.Order().SequenceEqual(new[] { opened, web }.Order()),
            $"workspace of {WidePrograms + 1} programs and {configured:N0} run configurations listed {projects.Length} projects ({whole} whole), {configurations} run configurations and the open files {string.Join(", ", files)}, saying: {more}");
        await Names(client, McpTools.IdeWorkspace, more, "within");

        // Within a program's folder that program, its run configurations and its open file whole, and within its project file the program and its run configurations.
        JsonElement within = Json(await Held(client, McpTools.IdeWorkspace, new() { ["within"] = tool }, whole: true));
        Assert.True(Assert.Single(within.GetProperty("projects").EnumerateArray()).GetProperty("name").GetString() == "Tool7"
            && within.GetProperty("runConfigurations").EnumerateArray().Select(c => c.GetString()).Order().SequenceEqual(Profiles.Select(p => $"Tool7: {p}").Order())
            && within.GetProperty("openFiles").EnumerateArray().Select(f => f.GetString()).SequenceEqual([opened]) && !within.TryGetProperty("more", out _),
            $"workspace within {tool} answered: {within}");
        string project = Path.Combine(tool, "Tool7.csproj");
        JsonElement ofProject = Json(await Held(client, McpTools.IdeWorkspace, new() { ["within"] = project }, whole: true));
        Assert.True(ofProject.GetProperty("projects").GetArrayLength() == 1 && ofProject.GetProperty("runConfigurations").GetArrayLength() == Profiles.Length
            && ofProject.GetProperty("openFiles").GetArrayLength() == 0, $"workspace within {project} answered: {ofProject}");
    }

    /// <summary>A solution of hundreds of programs of five launch profiles each, never restored, and a web app of thousands
    /// of routes in files of their own, restored, which a solution filter opens alone.</summary>
    private async Task<string> WideSolutionAsync()
    {
        string wide = PathNames.Canonical(TestFolders.Create("mcp-wide-"));
        DeleteAtEnd(wide);
        StringBuilder solution = new("<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n");
        string profiles = $"{{\n  \"profiles\": {{\n{string.Join(",\n", Profiles.Select(p => $"    \"{p}\": {{ \"commandName\": \"Project\", \"environmentVariables\": {{ \"DOTNET_ENVIRONMENT\": \"{p}\" }} }}"))}\n  }}\n}}\n";
        for (int program = 0; program < WidePrograms; program++)
        {
            TestFolders.Write(wide, $"Tools/Tool{program}/Tool{program}.csproj", TestProjects.Console());
            TestFolders.Write(wide, $"Tools/Tool{program}/Program.cs", $"System.Console.WriteLine(\"Tool {program}\");\n");
            TestFolders.Write(wide, $"Tools/Tool{program}/Properties/launchSettings.json", profiles);
            solution.Append(CultureInfo.InvariantCulture, $"  <Project Path=\"Tools/Tool{program}/Tool{program}.csproj\" />\n");
        }
        TestFolders.Write(wide, "Wide.slnx", solution.Append("</Solution>\n").ToString());
        TestFolders.Write(wide, "Web.slnf", "{\n  \"solution\": {\n    \"path\": \"Wide.slnx\",\n    \"projects\": [ \"Web\\\\Web.csproj\" ]\n  }\n}\n");
        TestFolders.Write(wide, "Web/Web.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(wide, "Web/Program.cs", "WebApplication app = WebApplication.CreateBuilder(args).Build();\n"
            + string.Concat(Enumerable.Range(0, RouteFiles).Select(f => $"Routes{f}.Map(app);\n")) + "app.Run();\n");
        for (int file = 0; file < RouteFiles; file++)
        {
            TestFolders.Write(wide, $"Web/Routes/R{file}.cs", $"static class Routes{file}\n{{\n    public static void Map(WebApplication app)\n    {{\n"
                + string.Concat(Enumerable.Range(0, RoutesEach).Select(r => $"        app.MapGet(\"/files/{file}/routes/{r}/{{id:int}}\", (int id) => id + {r});\n")) + "    }\n}\n");
        }
        await Restore.RunAsync(Path.Combine(wide, "Web", "Web.csproj"));
        return wide;
    }

    private const int ManyFiles = 1000;

    private const int ManyTests = 1000;

    /// <summary>A test project of a thousand tests as written, never restored, in a repository of a commit adding a thousand
    /// files and hundreds after it.</summary>
    private async Task<string> ManyTestsAsync()
    {
        string tests = PathNames.Canonical(TestFolders.Create("mcp-many-"));
        DeleteAtEnd(tests);
        File.WriteAllText(Path.Combine(tests, "Many.Tests.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n  </PropertyGroup>\n"
            + "  <ItemGroup>\n    <PackageReference Include=\"xunit.v3\" Version=\"3.2.2\" />\n  </ItemGroup>\n</Project>\n");
        File.WriteAllText(Path.Combine(tests, "ManyTests.cs"), "using Xunit;\n\nnamespace Many;\n\npublic class ManyTests\n{\n"
            + string.Concat(Enumerable.Range(0, ManyTests).Select(i => $"    [Fact]\n    public void Test_number_{i}_holds_what_it_says() => Assert.True(true);\n\n")) + "}\n");
        await TestGit.RunAsync(tests, "init", "-q", "-b", "main");
        StringBuilder history = new();
        history.Append("commit refs/heads/main\ncommitter Passenger Tests <tests@passenger.invalid> 1700000000 +0000\ndata 10\nMany files\n");
        for (int file = 0; file < ManyFiles; file++)
        {
            history.Append(CultureInfo.InvariantCulture, $"M 644 inline Many/File{file}.txt\ndata 2\n{file % 10}\n");
        }
        for (int commit = 1; commit < 600; commit++)
        {
            string subject = $"Commit {commit} of a long history, its subject saying at some length what it changed";
            history.Append(CultureInfo.InvariantCulture, $"\ncommit refs/heads/main\ncommitter Passenger Tests <tests@passenger.invalid> {1700000000 + commit} +0000\ndata {subject.Length}\n{subject}\n");
        }
        await TestGit.FeedAsync(tests, history.ToString(), "fast-import", "--quiet");
        await TestGit.RunAsync(tests, "reset", "-q", "--hard");
        return tests;
    }

    /// <summary>A tool's answer, held within the limit, a list's words after it where it was cut (none where
    /// <paramref name="whole"/>).</summary>
    private async Task<CallToolResult> Held(McpClient client, string tool, Dictionary<string, object?> arguments, bool whole = false)
    {
        CallToolResult result = await Result(client, tool, arguments);
        string text = Text(result);
        Assert.True(result.IsError != true, $"{tool} failed: {text}{Said()}");
        Assert.True(text.Length <= AgentAnswers.MostCharacters,
            $"{tool} answered {text.Length:N0} characters, past the {AgentAnswers.MostCharacters:N0} an agent's client is to take: {text[..400]}");
        Assert.True(!whole || result.Content.Count == 1, $"{tool} cut an answer that fits: {text[^Math.Min(400, text.Length)..]}");
        return result;
    }

    /// <summary>A list's answer's words after it say how many it left out, which with those listed make <paramref name="all"/>
    /// (where known), and name the arguments of the tool's that read them.</summary>
    private static async Task LeftOut(McpClient client, string tool, CallToolResult held, int? all, params string[] arguments)
    {
        Assert.True(held.Content is [TextContentBlock, TextContentBlock], $"A cut list's answer of {tool} came as {held.Content.Count} parts");
        string words = ((TextContentBlock)held.Content[1]).Text;
        int listed = Json(held).GetArrayLength();
        Assert.True(all is int whole ? listed + Number(words) == whole : Number(words) > 0,
            $"{tool}'s list of {(all is int known ? known.ToString("N0", CultureInfo.InvariantCulture) : "many")} listed {listed}, saying: {words}");
        await Names(client, tool, words, arguments);
    }

    /// <summary>Words of what an answer left out name each of <paramref name="arguments"/>, which the tool takes: an agent told
    /// of one it doesn't, or of none, has no way to the rest.</summary>
    private static async Task Names(McpClient client, string tool, string words, params string[] arguments)
    {
        McpClientTool taking = (await client.ListToolsAsync(cancellationToken: Cancel)).Single(t => t.Name == tool);
        JsonElement taken = taking.JsonSchema.GetProperty("properties");
        Assert.All(arguments, argument =>
        {
            Assert.True(taken.TryGetProperty(argument, out _), $"{tool} takes no {argument}");
            Assert.True(Regex.IsMatch(words, $@"\b{argument}\b"), $"The way {tool} gives to what it left out names no {argument}: {words}");
        });
    }

    /// <summary>The number words give an argument, as "from 120"; 0 where they give it none.</summary>
    private static int Given(string words, string argument) =>
        Regex.Match(words, $@"\b{argument} (\d+)\b") is { Success: true } given ? int.Parse(given.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

    /// <summary>A text answer's last line, where one cut short says what it left out.</summary>
    private static string LastLine(string text) => text[(text.LastIndexOf('\n') + 1)..];

    /// <summary>An answer's JSON, a list's before the words saying what it left out.</summary>
    private static JsonElement Json(CallToolResult result)
    {
        using JsonDocument json = JsonDocument.Parse(((TextContentBlock)result.Content[0]).Text);
        return json.RootElement.Clone();
    }

    /// <summary>The first number words say.</summary>
    private static int Number(string words) => Numbers(words)[0];

    /// <summary>Every number words say, in their order, its thousands set apart by commas.</summary>
    private static int[] Numbers(string words) =>
        [.. Regex.Matches(words, @"\b\d[\d,]*\b").Select(number => int.Parse(number.Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture))];
}
